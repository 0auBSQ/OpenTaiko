#define _POSIX_C_SOURCE 200809L
#include <pthread.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <time.h>

void *oa_open(const char *device, uint32_t rate, uint32_t buffer_frames,
	int (*fill)(void *, void *, uint32_t), void *user);
void oa_close(void *handle);
void oa_stop(void *handle);
int64_t oa_latency_us(void *handle);
uint32_t oa_rate(void *handle);
uint32_t oa_buffer_frames(void *handle);
uint32_t oa_period_frames(void *handle);

struct test_state {
	pthread_mutex_t mutex;
	pthread_cond_t condition;
	unsigned int callbacks;
	unsigned int bad_sizes;
	unsigned int nonzero_initial_buffers;
	uint32_t chunk_bytes;
};

static int fill_silence(void *user, void *buffer, uint32_t bytes) {
	struct test_state *state = user;
	const unsigned char *samples = buffer;
	int nonzero = 0;
	for (uint32_t index = 0; index < bytes; index++)
		if (samples[index] != 0)
			nonzero = 1;
	memset(buffer, 0, bytes);
	pthread_mutex_lock(&state->mutex);
	state->callbacks++;
	if (state->chunk_bytes == 0)
		state->chunk_bytes = bytes;
	if (bytes == 0 || bytes % 4 != 0 || bytes != state->chunk_bytes)
		state->bad_sizes++;
	state->nonzero_initial_buffers += (unsigned int)nonzero;
	unsigned int callback_number = state->callbacks;
	pthread_cond_signal(&state->condition);
	pthread_mutex_unlock(&state->mutex);
	switch (callback_number % 5) {
	case 0: return (int)bytes - 1;
	case 1: return -1;
	case 2: return 0;
	case 3: return (int)bytes + 4;
	default: return (int)bytes;
	}
}

int main(int argc, char **argv) {
	struct test_state state = { PTHREAD_MUTEX_INITIALIZER, PTHREAD_COND_INITIALIZER, 0, 0, 0, 0 };
	if (oa_latency_us(NULL) != -1 || oa_rate(NULL) != 0 || oa_buffer_frames(NULL) != 0 ||
		oa_period_frames(NULL) != 0 || oa_open(NULL, 48000, 256, NULL, &state) != NULL)
		return 1;
	oa_stop(NULL);
	void *invalid = oa_open("opentaiko-invalid-device-that-does-not-exist", 48000, 256, fill_silence, &state);
	if (invalid != NULL) {
		fprintf(stderr, "Invalid device unexpectedly opened\n");
		oa_close(invalid);
		return 1;
	}
	void *output = oa_open(argc > 1 ? argv[1] : NULL, 48000, 256, fill_silence, &state);
	if (output == NULL) {
		fprintf(stderr, "Could not open default ALSA output\n");
		return 1;
	}
	struct timespec deadline;
	clock_gettime(CLOCK_REALTIME, &deadline);
	deadline.tv_sec += 3;
	pthread_mutex_lock(&state.mutex);
	while (state.callbacks < 5) {
		if (pthread_cond_timedwait(&state.condition, &state.mutex, &deadline) != 0)
			break;
	}
	unsigned int callbacks = state.callbacks;
	unsigned int bad_sizes = state.bad_sizes;
	unsigned int nonzero_initial_buffers = state.nonzero_initial_buffers;
	uint32_t chunk_bytes = state.chunk_bytes;
	pthread_mutex_unlock(&state.mutex);
	int64_t latency = oa_latency_us(output);
	uint32_t actual_rate = oa_rate(output);
	uint32_t actual_buffer = oa_buffer_frames(output);
	uint32_t period = oa_period_frames(output);
	oa_stop(output);
	unsigned int stopped_callbacks = state.callbacks;
	oa_stop(output);
	int stopped = oa_latency_us(output) == -1 && state.callbacks == stopped_callbacks;
	oa_close(output);
	oa_close(NULL);
	pthread_cond_destroy(&state.condition);
	pthread_mutex_destroy(&state.mutex);
	printf("ALSA: %u Hz, %u buffer frames, %u period frames, %u callbacks, latency %lld us\n",
		actual_rate, actual_buffer, period, callbacks, (long long)latency);
	return callbacks >= 5 && bad_sizes == 0 && nonzero_initial_buffers == 0 && latency >= 0 && stopped &&
		actual_rate == 48000 && actual_buffer == 256 && period > 0 && period <= actual_buffer &&
		chunk_bytes == period * 4U ? 0 : 1;
}