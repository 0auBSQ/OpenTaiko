#define _POSIX_C_SOURCE 200809L
#include <pthread.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>

struct opw_output;
struct opw_output *opw_open(uint32_t rate, uint32_t quantum, const char *target, int force_graph_rate, int (*fill)(void *, void *, uint32_t), void *user, int *no_answer);
int64_t opw_latency_us(const struct opw_output *output);
int opw_close(struct opw_output *output);

struct test_state {
	pthread_mutex_t mutex;
	pthread_cond_t condition;
	unsigned int callbacks;
};

static int fill_silence(void *user, void *buffer, uint32_t bytes) {
	struct test_state *state = user;
	memset(buffer, 0, bytes);
	pthread_mutex_lock(&state->mutex);
	state->callbacks++;
	pthread_cond_signal(&state->condition);
	pthread_mutex_unlock(&state->mutex);
	return (int)bytes;
}

int main(int argc, char **argv) {
	uint32_t rate = argc > 1 ? (uint32_t)strtoul(argv[1], NULL, 10) : 48000;
	uint32_t quantum = argc > 2 ? (uint32_t)strtoul(argv[2], NULL, 10) : 256;
	struct test_state state = { PTHREAD_MUTEX_INITIALIZER, PTHREAD_COND_INITIALIZER, 0 };
	struct opw_output *output = opw_open(rate, quantum, argc > 3 ? argv[3] : NULL, argc > 4 ? atoi(argv[4]) : 0, fill_silence, &state, NULL);
	if (output == NULL) {
		fprintf(stderr, "Could not open PipeWire stream\n");
		return 1;
	}
	struct timespec deadline;
	clock_gettime(CLOCK_REALTIME, &deadline);
	deadline.tv_sec += 3;
	pthread_mutex_lock(&state.mutex);
	while (state.callbacks < 4) {
		if (pthread_cond_timedwait(&state.condition, &state.mutex, &deadline) != 0)
			break;
	}
	unsigned int callbacks = state.callbacks;
	pthread_mutex_unlock(&state.mutex);
	int64_t latency = opw_latency_us(output);
	opw_close(output);
	pthread_cond_destroy(&state.condition);
	pthread_mutex_destroy(&state.mutex);
	printf("Requested: %u Hz, %u frames; callbacks: %u; reported latency: %.3f ms\n", rate, quantum, callbacks, latency / 1000.0);
	return callbacks >= 4 && latency >= 0 ? 0 : 1;
}
