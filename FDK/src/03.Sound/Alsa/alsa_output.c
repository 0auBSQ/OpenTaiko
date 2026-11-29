#define _POSIX_C_SOURCE 200809L
#include <alsa/asoundlib.h>
#include <alloca.h>
#include <errno.h>
#include <limits.h>
#include <pthread.h>
#include <stdatomic.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

/*
 * ABI: oa_open(device, rate, buffer_frames, fill, user) returns an opaque
 * handle or NULL. fill(user, buffer, bytes) returns the number of bytes
 * produced; negative, oversized, and incomplete-frame results are silenced.
 * Format is interleaved stereo S16_LE. The callback may run before oa_open
 * returns and must not call oa_stop or oa_close. It must return promptly.
 *
 * oa_stop is repeatable and joins the worker. oa_close(NULL) is a no-op;
 * otherwise close consumes the handle exactly once. The caller must prevent
 * concurrent close, or any use of the handle after close. Getters are safe
 * during playback and stop, and return zero (latency -1) for NULL. Latency
 * is ALSA's reported delay in microseconds, or -1 when unavailable/stopped;
 * plugin delay need not represent the complete physical output latency.
 */
typedef int (*oa_fill_callback)(void *, void *, uint32_t);

struct oa_output {
	snd_pcm_t *pcm;
	pthread_t thread;
	pthread_mutex_t stop_mutex;
	int thread_started;
	atomic_int stopping;
	atomic_int_fast64_t latency_us;
	uint32_t rate;
	uint32_t buffer_frames;
	uint32_t period_frames;
	oa_fill_callback fill;
	void *user;
	uint8_t *buffer;
	atomic_uint recoveries;
};

static void oa_update_latency(struct oa_output *output) {
	snd_pcm_sframes_t delay;
	int64_t latency = -1;
	if (snd_pcm_state(output->pcm) == SND_PCM_STATE_RUNNING &&
		snd_pcm_delay(output->pcm, &delay) == 0) {
		if (delay < 0)
			delay = 0;
		latency = (int64_t)((uint64_t)delay / output->rate * 1000000ULL +
			((uint64_t)delay % output->rate) * 1000000ULL / output->rate);
	}
	atomic_store_explicit(&output->latency_us, latency, memory_order_relaxed);
}

static int oa_recover(struct oa_output *output, int error) {
	if (error == -EINTR || error == -EAGAIN)
		return 0;
	if (error != -EPIPE && error != -ESTRPIPE) {
		fprintf(stderr, "ALSA output error: %s\n", snd_strerror(error));
		return -1;
	}
	atomic_store_explicit(&output->latency_us, -1, memory_order_relaxed);
	unsigned int recoveries = atomic_fetch_add_explicit(&output->recoveries, 1, memory_order_relaxed) + 1;
	if (recoveries == 1 || recoveries % 100 == 0)
		fprintf(stderr, "ALSA output recovery %u: %s\n", recoveries, snd_strerror(error));
	int result = error == -ESTRPIPE ? snd_pcm_prepare(output->pcm) :
		snd_pcm_recover(output->pcm, error, 1);
	if (result < 0) {
		fprintf(stderr, "ALSA output recovery failed: %s\n", snd_strerror(result));
		return -1;
	}
	return 0;
}

static void *oa_worker(void *arg) {
	struct oa_output *output = arg;
	const uint32_t bytes = output->period_frames * 4U;
	uint32_t written = 0;
	int pending = 0;
	while (!atomic_load_explicit(&output->stopping, memory_order_acquire)) {
		int ready = snd_pcm_wait(output->pcm, 100);
		if (ready < 0) {
			if (oa_recover(output, ready) < 0)
				break;
			continue;
		}
		if (ready == 0)
			continue;
		snd_pcm_sframes_t available = snd_pcm_avail_update(output->pcm);
		if (available < 0) {
			if (oa_recover(output, (int)available) < 0)
				break;
			continue;
		}
		oa_update_latency(output);
		if (!pending) {
			if ((snd_pcm_uframes_t)available < output->period_frames)
				continue;
			memset(output->buffer, 0, bytes);
			int filled = output->fill(output->user, output->buffer, bytes);
			if (filled < 0 || (uint32_t)filled > bytes)
				filled = 0;
			filled -= filled % 4;
			memset(output->buffer + filled, 0, bytes - (uint32_t)filled);
			written = 0;
			pending = 1;
		}
		if (atomic_load_explicit(&output->stopping, memory_order_acquire))
			break;
		snd_pcm_sframes_t result = snd_pcm_writei(output->pcm, output->buffer + written * 4U,
			output->period_frames - written);
		if (result < 0) {
			if (oa_recover(output, (int)result) < 0)
				break;
			continue;
		}
		written += (uint32_t)result;
		if (written == output->period_frames)
			pending = 0;
		oa_update_latency(output);
	}
	atomic_store_explicit(&output->latency_us, -1, memory_order_relaxed);
	snd_pcm_drop(output->pcm);
	return NULL;
}

void oa_stop(void *handle) {
	struct oa_output *output = handle;
	if (output == NULL)
		return;
	pthread_mutex_lock(&output->stop_mutex);
	atomic_store_explicit(&output->stopping, 1, memory_order_release);
	if (output->thread_started) {
		pthread_join(output->thread, NULL);
		output->thread_started = 0;
	}
	pthread_mutex_unlock(&output->stop_mutex);
}

void oa_close(void *handle) {
	struct oa_output *output = handle;
	if (output == NULL)
		return;
	oa_stop(output);
	if (output->pcm != NULL)
		snd_pcm_close(output->pcm);
	pthread_mutex_destroy(&output->stop_mutex);
	free(output->buffer);
	free(output);
}

void *oa_open(const char *device, uint32_t rate, uint32_t buffer_frames,
		oa_fill_callback fill, void *user) {
	if (rate < 8000 || rate > 768000 || buffer_frames < 4 ||
		buffer_frames > 65536 || fill == NULL)
		return NULL;
	struct oa_output *output = calloc(1, sizeof(*output));
	if (output == NULL)
		return NULL;
	if (pthread_mutex_init(&output->stop_mutex, NULL) != 0) {
		free(output);
		return NULL;
	}
	atomic_init(&output->stopping, 0);
	atomic_init(&output->latency_us, -1);
	atomic_init(&output->recoveries, 0);
	output->fill = fill;
	output->user = user;
	int result = snd_pcm_open(&output->pcm, device == NULL || device[0] == '\0' ? "default" : device,
		SND_PCM_STREAM_PLAYBACK, SND_PCM_NONBLOCK);
	if (result < 0)
		goto fail;
	snd_pcm_hw_params_t *hw;
	snd_pcm_hw_params_alloca(&hw);
	unsigned int actual_rate = rate;
	snd_pcm_uframes_t actual_buffer = buffer_frames;
	snd_pcm_uframes_t period = buffer_frames / 4U;
	int direction = 0;
	if ((result = snd_pcm_hw_params_any(output->pcm, hw)) < 0 ||
		(result = snd_pcm_hw_params_set_access(output->pcm, hw, SND_PCM_ACCESS_RW_INTERLEAVED)) < 0 ||
		(result = snd_pcm_hw_params_set_format(output->pcm, hw, SND_PCM_FORMAT_S16_LE)) < 0 ||
		(result = snd_pcm_hw_params_set_channels(output->pcm, hw, 2)) < 0 ||
		(result = snd_pcm_hw_params_set_rate(output->pcm, hw, rate, 0)) < 0 ||
		(result = snd_pcm_hw_params_set_buffer_size(output->pcm, hw, buffer_frames)) < 0 ||
		(result = snd_pcm_hw_params_set_period_size_near(output->pcm, hw, &period, &direction)) < 0 ||
		(result = snd_pcm_hw_params(output->pcm, hw)) < 0 ||
		(result = snd_pcm_hw_params_current(output->pcm, hw)) < 0 ||
		(result = snd_pcm_hw_params_get_rate(hw, &actual_rate, &direction)) < 0 ||
		(result = snd_pcm_hw_params_get_buffer_size(hw, &actual_buffer)) < 0 ||
		(result = snd_pcm_hw_params_get_period_size(hw, &period, &direction)) < 0)
		goto fail;
	if (actual_rate != rate || actual_buffer != buffer_frames || period == 0 ||
		period > actual_buffer || period > INT_MAX / 4) {
		result = -EINVAL;
		goto fail;
	}
	output->rate = actual_rate;
	output->buffer_frames = (uint32_t)actual_buffer;
	output->period_frames = (uint32_t)period;
	snd_pcm_sw_params_t *sw;
	snd_pcm_sw_params_alloca(&sw);
	if ((result = snd_pcm_sw_params_current(output->pcm, sw)) < 0 ||
		(result = snd_pcm_sw_params_set_start_threshold(output->pcm, sw, period)) < 0 ||
		(result = snd_pcm_sw_params_set_avail_min(output->pcm, sw, period)) < 0 ||
		(result = snd_pcm_sw_params(output->pcm, sw)) < 0 ||
		(result = snd_pcm_prepare(output->pcm)) < 0)
		goto fail;
	output->buffer = malloc((size_t)period * 4U);
	if (output->buffer == NULL) {
		result = -ENOMEM;
		goto fail;
	}
	result = pthread_create(&output->thread, NULL, oa_worker, output);
	if (result != 0) {
		result = -result;
		goto fail;
	}
	output->thread_started = 1;
	return output;

fail:
	fprintf(stderr, "ALSA output open failed: %s\n", snd_strerror(result));
	oa_close(output);
	return NULL;
}

int64_t oa_latency_us(void *handle) {
	struct oa_output *output = handle;
	return output == NULL ? -1 : atomic_load_explicit(&output->latency_us, memory_order_relaxed);
}

uint32_t oa_rate(void *handle) {
	struct oa_output *output = handle;
	return output == NULL ? 0 : output->rate;
}

uint32_t oa_buffer_frames(void *handle) {
	struct oa_output *output = handle;
	return output == NULL ? 0 : output->buffer_frames;
}

uint32_t oa_period_frames(void *handle) {
	struct oa_output *output = handle;
	return output == NULL ? 0 : output->period_frames;
}

uint32_t oa_recoveries(void *handle) {
	struct oa_output *output = handle;
	return output == NULL ? 0 : atomic_load_explicit(&output->recoveries, memory_order_relaxed);
}