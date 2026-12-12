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

struct opw_output {
	struct pw_thread_loop *loop;
	struct pw_stream *stream;
	opw_fill_callback fill;
	void *user;
	uint32_t rate;
	enum pw_stream_state state;
	bool loop_started;
	bool was_streaming;
	atomic_bool failed;
	atomic_int_fast64_t latency_us;
	atomic_uint graph_rate;
	atomic_uint callback_frames;
};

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
	const uint32_t stride = 2 * sizeof(int16_t);
	uint32_t frames = data->maxsize / stride;
	if (buffer->requested > 0 && buffer->requested < frames)
		frames = (uint32_t)buffer->requested;
	uint32_t bytes = frames * stride;
	int filled = output->fill(output->user, data->data, bytes);
	if (filled < 0 || (uint32_t)filled > bytes)
		filled = 0;
	filled -= filled % (int)stride;
	if ((uint32_t)filled < bytes)
		memset((uint8_t *)data->data + filled, 0, bytes - (uint32_t)filled);
	data->chunk->offset = 0;
	data->chunk->stride = (int32_t)stride;
	data->chunk->size = bytes;
	buffer->size = frames;

	struct pw_time timing;
	if (pw_stream_get_time_n(output->stream, &timing, sizeof(timing)) == 0 && timing.rate.denom != 0) {
		if (timing.rate.num != 0)
			atomic_store_explicit(&output->graph_rate, timing.rate.denom / timing.rate.num, memory_order_relaxed);
		int64_t delay = timing.delay > 0 ? timing.delay : 0;
		int64_t graph_us = (int64_t)((double)delay * timing.rate.num * 1000000.0 / timing.rate.denom);
		struct timespec current_time;
		uint64_t now = 0;
		if (clock_gettime(CLOCK_MONOTONIC, &current_time) == 0)
			now = (uint64_t)current_time.tv_sec * SPA_NSEC_PER_SEC + (uint64_t)current_time.tv_nsec;
		if (timing.now > 0 && now > (uint64_t)timing.now) {
			int64_t elapsed_us = (int64_t)((now - (uint64_t)timing.now) / 1000);
			graph_us = graph_us > elapsed_us ? graph_us - elapsed_us : 0;
		}
		int64_t queued_us = (int64_t)(((double)timing.queued + timing.buffered) * 1000000.0 / output->rate);
		atomic_store_explicit(&output->latency_us, graph_us + queued_us, memory_order_relaxed);
	}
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

/* no_answer (may be NULL): set when the server accepted the connection but never replied, i.e. it is frozen */
struct opw_output *opw_open(uint32_t rate, uint32_t quantum, const char *target, int force_graph_rate, opw_fill_callback fill, void *user, int *no_answer) {
	if (no_answer != NULL)
		*no_answer = 0;
	if (rate < 8000 || rate > 768000 || quantum == 0 || quantum > 65536 || fill == NULL)
		return NULL;
	struct opw_output *output = calloc(1, sizeof(*output));
	if (output == NULL)
		return NULL;
	output->rate = rate;
	output->fill = fill;
	output->user = user;
	output->state = PW_STREAM_STATE_UNCONNECTED;
	atomic_init(&output->failed, false);
	atomic_init(&output->latency_us, -1);
	atomic_init(&output->graph_rate, 0);
	atomic_init(&output->callback_frames, 0);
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
		.format = SPA_AUDIO_FORMAT_S16_LE,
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
