#define _GNU_SOURCE
#include <pipewire/pipewire.h>
#include <spa/param/audio/format-utils.h>
#include <stdatomic.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>

typedef int (*opw_fill_callback)(void *user, void *buffer, uint32_t bytes);
/* BASS_ChannelGetData: called straight from the PipeWire thread, so a .NET garbage collection (which holds
   every thread that wants to run managed code) cannot hold the audio */
typedef uint32_t (*opw_get_data)(uint32_t handle, void *buffer, uint32_t length);

struct opw_output {
	struct pw_thread_loop *loop;
	struct pw_stream *stream;
	opw_fill_callback fill;
	void *user;
	opw_get_data get_data;
	uint32_t get_data_handle;
	uint32_t rate;
	enum pw_stream_state state;
	bool loop_started;
	bool was_streaming;
	atomic_bool failed;
	atomic_int_fast64_t latency_us;
	atomic_uint graph_rate;
	atomic_uint callback_frames;
	/* what was played up to the last callback, for the game clock; written by the PipeWire thread only,
	   read as one consistent set through the sequence number (odd while it is being written) */
	atomic_uint timing_sequence;
	_Atomic uint64_t timing_bytes;      /* bytes handed out before the last callback */
	atomic_int_fast64_t timing_latency_us;
	_Atomic uint64_t timing_time_ns;    /* CLOCK_MONOTONIC when the last callback ran */
	_Atomic uint64_t bytes_total;
	_Atomic uint64_t max_gap_ns;        /* longest time between two callbacks */
	/* the output limiter (MasterOutputLimiter's, run here so that it needs no .NET code either):
	   set by the game, the gain is the PipeWire thread's own */
	atomic_bool limiter_enabled;
	_Atomic float limiter_ceiling;
	_Atomic float limiter_release;
	bool limiter_running;
	float limiter_gain;
};

/* turns a peak down at once and recovers with the release coefficient, without delay (MasterOutputLimiter) */
static void limit(struct opw_output *output, float *samples, uint32_t frames) {
	float ceiling = atomic_load_explicit(&output->limiter_ceiling, memory_order_relaxed);
	float release = atomic_load_explicit(&output->limiter_release, memory_order_relaxed);
	float gain = output->limiter_gain;
	for (uint32_t frame = 0; frame < frames; frame++) {
		float *sample = samples + 2 * frame;
		float left = sample[0] < 0 ? -sample[0] : sample[0];
		float right = sample[1] < 0 ? -sample[1] : sample[1];
		float peak = left > right ? left : right;
		float recovered = 1.0f - (1.0f - gain) * release;
		gain = peak * recovered > ceiling ? ceiling / peak : recovered;
		sample[0] *= gain;
		sample[1] *= gain;
	}
	output->limiter_gain = gain;
}

static uint64_t monotonic_ns(void) {
	struct timespec now;
	if (clock_gettime(CLOCK_MONOTONIC, &now) != 0)
		return 0;
	return (uint64_t)now.tv_sec * SPA_NSEC_PER_SEC + (uint64_t)now.tv_nsec;
}

static void on_state_changed(void *user, enum pw_stream_state old_state,
		enum pw_stream_state state, const char *error) {
	struct opw_output *output = user;
	(void)old_state;
	(void)error;
	if (state == PW_STREAM_STATE_STREAMING)
		output->was_streaming = true;
	else if (state == PW_STREAM_STATE_ERROR || (state == PW_STREAM_STATE_UNCONNECTED && output->was_streaming))
		atomic_store_explicit(&output->failed, true, memory_order_release);
	output->state = state;
	pw_thread_loop_signal(output->loop, false);
}

static void on_process(void *user) {
	struct opw_output *output = user;
	struct pw_buffer *buffer = pw_stream_dequeue_buffer(output->stream);
	if (buffer == NULL)
		return;
	struct spa_buffer *spa_buffer = buffer->buffer;
	if (spa_buffer->n_datas == 0 || spa_buffer->datas[0].data == NULL || spa_buffer->datas[0].chunk == NULL) {
		pw_stream_queue_buffer(output->stream, buffer);
		return;
	}
	struct spa_data *data = &spa_buffer->datas[0];
	const uint32_t stride = 2 * sizeof(float);
	uint32_t frames = data->maxsize / stride;
	if (buffer->requested > 0 && buffer->requested < frames)
		frames = (uint32_t)buffer->requested;
	uint32_t bytes = frames * stride;
	uint64_t callback_ns = monotonic_ns();
	int filled;
	if (output->get_data != NULL) {
		uint32_t got = output->get_data(output->get_data_handle, data->data, bytes);
		filled = got == UINT32_MAX ? 0 : (int)got;   /* BASS returns -1 on an error */
	} else
		filled = output->fill(output->user, data->data, bytes);
	if (filled < 0 || (uint32_t)filled > bytes)
		filled = 0;
	filled -= filled % (int)stride;
	bool limiting = atomic_load_explicit(&output->limiter_enabled, memory_order_acquire);
	if (limiting && !output->limiter_running)
		output->limiter_gain = 1.0f;
	output->limiter_running = limiting;
	if (limiting)
		limit(output, data->data, (uint32_t)filled / stride);
	if ((uint32_t)filled < bytes)
		memset((uint8_t *)data->data + filled, 0, bytes - (uint32_t)filled);
	data->chunk->offset = 0;
	data->chunk->stride = (int32_t)stride;
	data->chunk->size = bytes;
	buffer->size = frames;

	int64_t latency_us = atomic_load_explicit(&output->latency_us, memory_order_relaxed);
	struct pw_time timing;
	if (pw_stream_get_time_n(output->stream, &timing, sizeof(timing)) == 0 && timing.rate.denom != 0) {
		if (timing.rate.num != 0)
			atomic_store_explicit(&output->graph_rate, timing.rate.denom / timing.rate.num, memory_order_relaxed);
		int64_t delay = timing.delay > 0 ? timing.delay : 0;
		int64_t graph_us = (int64_t)((double)delay * timing.rate.num * 1000000.0 / timing.rate.denom);
		uint64_t now = monotonic_ns();
		if (timing.now > 0 && now > (uint64_t)timing.now) {
			int64_t elapsed_us = (int64_t)((now - (uint64_t)timing.now) / 1000);
			graph_us = graph_us > elapsed_us ? graph_us - elapsed_us : 0;
		}
		int64_t queued_us = (int64_t)(((double)timing.queued + timing.buffered) * 1000000.0 / output->rate);
		latency_us = graph_us + queued_us;
		atomic_store_explicit(&output->latency_us, latency_us, memory_order_relaxed);
	}

	uint64_t played = atomic_load_explicit(&output->bytes_total, memory_order_relaxed);
	uint64_t previous_ns = atomic_load_explicit(&output->timing_time_ns, memory_order_relaxed);
	if (previous_ns != 0 && callback_ns > previous_ns) {
		uint64_t gap = callback_ns - previous_ns;
		if (gap > atomic_load_explicit(&output->max_gap_ns, memory_order_relaxed))
			atomic_store_explicit(&output->max_gap_ns, gap, memory_order_relaxed);
	}
	unsigned sequence = atomic_load_explicit(&output->timing_sequence, memory_order_relaxed);
	atomic_store_explicit(&output->timing_sequence, sequence + 1, memory_order_relaxed);
	atomic_thread_fence(memory_order_release);
	atomic_store_explicit(&output->timing_bytes, played, memory_order_relaxed);
	atomic_store_explicit(&output->timing_latency_us, latency_us, memory_order_relaxed);
	atomic_store_explicit(&output->timing_time_ns, callback_ns, memory_order_relaxed);
	atomic_store_explicit(&output->timing_sequence, sequence + 2, memory_order_release);
	atomic_store_explicit(&output->bytes_total, played + bytes, memory_order_relaxed);

	pw_stream_queue_buffer(output->stream, buffer);
	if (atomic_exchange_explicit(&output->callback_frames, frames, memory_order_relaxed) == 0)
		pw_thread_loop_signal(output->loop, false);
}

static const struct pw_stream_events stream_events = {
	PW_VERSION_STREAM_EVENTS,
	.state_changed = on_state_changed,
	.process = on_process,
};

int opw_close(struct opw_output *output) {
	if (output == NULL)
		return 1;
	int disconnected = output->stream == NULL || output->state == PW_STREAM_STATE_UNCONNECTED;
	if (output->loop != NULL && output->stream != NULL && output->loop_started) {
		pw_thread_loop_lock(output->loop);
		pw_stream_disconnect(output->stream);
		if (output->state != PW_STREAM_STATE_UNCONNECTED) {
			struct timespec deadline;
			int result = pw_thread_loop_get_time(output->loop, &deadline, SPA_NSEC_PER_SEC);
			while (result == 0 && output->state != PW_STREAM_STATE_UNCONNECTED)
				result = pw_thread_loop_timed_wait_full(output->loop, &deadline);
		}
		disconnected = output->state == PW_STREAM_STATE_UNCONNECTED;
		pw_stream_destroy(output->stream);
		output->stream = NULL;
		pw_thread_loop_unlock(output->loop);
	} else if (output->stream != NULL) {
		pw_stream_destroy(output->stream);
		output->stream = NULL;
	}
	if (output->loop != NULL && output->loop_started)
		pw_thread_loop_stop(output->loop);
	if (output->loop != NULL)
		pw_thread_loop_destroy(output->loop);
	free(output);
	return disconnected;
}

static struct opw_output *open_output(uint32_t rate, uint32_t quantum, const char *target, int force_graph_rate,
		opw_fill_callback fill, void *user, opw_get_data get_data, uint32_t get_data_handle, int *no_answer) {
	if (no_answer != NULL)
		*no_answer = 0;
	if (rate < 8000 || rate > 768000 || quantum == 0 || quantum > 65536 || (fill == NULL && get_data == NULL))
		return NULL;
	struct opw_output *output = calloc(1, sizeof(*output));
	if (output == NULL)
		return NULL;
	output->rate = rate;
	output->fill = fill;
	output->user = user;
	output->get_data = get_data;
	output->get_data_handle = get_data_handle;
	output->state = PW_STREAM_STATE_UNCONNECTED;
	atomic_init(&output->failed, false);
	atomic_init(&output->latency_us, -1);
	atomic_init(&output->graph_rate, 0);
	atomic_init(&output->callback_frames, 0);
	atomic_init(&output->timing_sequence, 0);
	atomic_init(&output->timing_bytes, 0);
	atomic_init(&output->timing_latency_us, -1);
	atomic_init(&output->timing_time_ns, 0);
	atomic_init(&output->bytes_total, 0);
	atomic_init(&output->max_gap_ns, 0);
	atomic_init(&output->limiter_enabled, false);
	atomic_init(&output->limiter_ceiling, 1.0f);
	atomic_init(&output->limiter_release, 0.0f);
	output->limiter_gain = 1.0f;
	pw_init(NULL, NULL);
	output->loop = pw_thread_loop_new("OpenTaiko audio", NULL);
	if (output->loop == NULL)
		goto fail;
	char latency[48];
	snprintf(latency, sizeof(latency), "%u/%u", quantum, rate);
	char graph_rate[32];
	snprintf(graph_rate, sizeof(graph_rate), "1/%u", rate);
	struct pw_properties *properties = pw_properties_new(
		PW_KEY_MEDIA_TYPE, "Audio",
		PW_KEY_MEDIA_CATEGORY, "Playback",
		PW_KEY_MEDIA_ROLE, "Game",
		PW_KEY_NODE_NAME, "opentaiko-audio",
		PW_KEY_NODE_LATENCY, latency,
		PW_KEY_NODE_RATE, graph_rate,
		NULL);
	if (properties == NULL)
		goto fail;
	if (force_graph_rate) {
		char forced_rate[16];
		snprintf(forced_rate, sizeof(forced_rate), "%u", rate);
		if (pw_properties_set(properties, PW_KEY_NODE_FORCE_RATE, forced_rate) < 0) {
			pw_properties_free(properties);
			goto fail;
		}
	}
	if (target != NULL && target[0] != '\0') {
		pw_properties_set(properties, PW_KEY_TARGET_OBJECT, target);
		pw_properties_set(properties, "node.dont-fallback", "true");
		pw_properties_set(properties, "node.dont-move", "true");
	}
	output->stream = pw_stream_new_simple(pw_thread_loop_get_loop(output->loop),
		"OpenTaiko", properties, &stream_events, output);
	if (output->stream == NULL)
		goto fail;
	uint8_t pod_buffer[1024];
	struct spa_pod_builder builder = SPA_POD_BUILDER_INIT(pod_buffer, sizeof(pod_buffer));
	struct spa_audio_info_raw audio = SPA_AUDIO_INFO_RAW_INIT(
		.format = SPA_AUDIO_FORMAT_F32_LE,
		.rate = rate,
		.channels = 2,
		.position = { SPA_AUDIO_CHANNEL_FL, SPA_AUDIO_CHANNEL_FR });
	const struct spa_pod *params[1] = { spa_format_audio_raw_build(&builder, SPA_PARAM_EnumFormat, &audio) };
	if (pw_stream_connect(output->stream, PW_DIRECTION_OUTPUT, PW_ID_ANY,
		PW_STREAM_FLAG_AUTOCONNECT | PW_STREAM_FLAG_MAP_BUFFERS, params, 1) < 0)
		goto fail;
	if (pw_thread_loop_start(output->loop) < 0)
		goto fail;
	output->loop_started = true;
	pw_thread_loop_lock(output->loop);
	struct timespec deadline;
	int result = pw_thread_loop_get_time(output->loop, &deadline, 3 * SPA_NSEC_PER_SEC);
	while (result == 0 && output->state != PW_STREAM_STATE_ERROR &&
		(output->state != PW_STREAM_STATE_STREAMING || atomic_load_explicit(&output->callback_frames, memory_order_relaxed) == 0))
		result = pw_thread_loop_timed_wait_full(output->loop, &deadline);
	bool ready = output->state == PW_STREAM_STATE_STREAMING && atomic_load_explicit(&output->callback_frames, memory_order_relaxed) > 0;
	if (!ready && no_answer != NULL)
		*no_answer = output->state == PW_STREAM_STATE_CONNECTING;
	pw_thread_loop_unlock(output->loop);
	if (!ready)
		goto fail;
	return output;

fail:
	opw_close(output);
	return NULL;
}

/* no_answer (may be NULL): set when the server accepted the connection but never replied, i.e. it is frozen */
struct opw_output *opw_open(uint32_t rate, uint32_t quantum, const char *target, int force_graph_rate, opw_fill_callback fill, void *user, int *no_answer) {
	if (fill == NULL)
		return NULL;
	return open_output(rate, quantum, target, force_graph_rate, fill, user, NULL, 0, no_answer);
}

/* Like opw_open, but the PipeWire thread reads the sound straight from a BASS channel (get_data is
   BASS_ChannelGetData), and never calls back into the game */
struct opw_output *opw_open_direct(uint32_t rate, uint32_t quantum, const char *target, int force_graph_rate, opw_get_data get_data, uint32_t channel, int *no_answer) {
	if (get_data == NULL)
		return NULL;
	return open_output(rate, quantum, target, force_graph_rate, NULL, NULL, get_data, channel, no_answer);
}

uint64_t opw_now_ns(void) {
	return monotonic_ns();
}

/* The bytes handed out before the last callback, the latency then, and when it ran (CLOCK_MONOTONIC),
   all from the same callback. Returns 0 while there has been none. */
int opw_timing(const struct opw_output *output, uint64_t *bytes, int64_t *latency_us, uint64_t *time_ns) {
	if (output == NULL)
		return 0;
	struct opw_output *timing = (struct opw_output *)output;
	for (;;) {
		unsigned before = atomic_load_explicit(&timing->timing_sequence, memory_order_acquire);
		if (before & 1u)
			continue;
		uint64_t read_bytes = atomic_load_explicit(&timing->timing_bytes, memory_order_relaxed);
		int64_t read_latency = atomic_load_explicit(&timing->timing_latency_us, memory_order_relaxed);
		uint64_t read_time = atomic_load_explicit(&timing->timing_time_ns, memory_order_relaxed);
		atomic_thread_fence(memory_order_acquire);
		if (atomic_load_explicit(&timing->timing_sequence, memory_order_relaxed) != before)
			continue;
		if (read_time == 0)
			return 0;
		*bytes = read_bytes;
		*latency_us = read_latency;
		*time_ns = read_time;
		return 1;
	}
}

/* Turns the output limiter on or off: ceiling as a sample value, release as the per-frame recovery coefficient */
void opw_set_limiter(struct opw_output *output, int enabled, float ceiling, float release) {
	if (output == NULL)
		return;
	atomic_store_explicit(&output->limiter_ceiling, ceiling, memory_order_relaxed);
	atomic_store_explicit(&output->limiter_release, release, memory_order_relaxed);
	atomic_store_explicit(&output->limiter_enabled, enabled != 0, memory_order_release);
}

/* The longest time between two callbacks since the last call, in microseconds */
int64_t opw_take_max_gap_us(struct opw_output *output) {
	if (output == NULL)
		return -1;
	return (int64_t)(atomic_exchange_explicit(&output->max_gap_ns, 0, memory_order_relaxed) / 1000);
}

int64_t opw_latency_us(const struct opw_output *output) {
	return output == NULL ? -1 : atomic_load_explicit(&output->latency_us, memory_order_relaxed);
}

int opw_failed(const struct opw_output *output) {
	return output == NULL || atomic_load_explicit(&output->failed, memory_order_acquire);
}

uint32_t opw_graph_rate(const struct opw_output *output) {
	return output == NULL ? 0 : atomic_load_explicit(&output->graph_rate, memory_order_relaxed);
}

uint32_t opw_callback_frames(const struct opw_output *output) {
	return output == NULL ? 0 : atomic_load_explicit(&output->callback_frames, memory_order_relaxed);
}
