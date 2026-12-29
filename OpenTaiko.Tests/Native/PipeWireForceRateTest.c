#define _POSIX_C_SOURCE 200809L
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <time.h>

struct opw_output;
struct opw_output *opw_open(uint32_t rate, uint32_t quantum, const char *target, int force_graph_rate, int (*fill)(void *, void *, uint32_t), void *user, int *no_answer);
uint32_t opw_graph_rate(const struct opw_output *output);
int64_t opw_latency_us(const struct opw_output *output);
int opw_failed(const struct opw_output *output);
int opw_close(struct opw_output *output);

static int fill_silence(void *user, void *buffer, uint32_t bytes) {
	(void)user;
	memset(buffer, 0, bytes);
	return (int)bytes;
}

static int expect_rate(const char *label, struct opw_output *output, uint32_t expected) {
	struct timespec interval = { 0, 10000000 };
	uint32_t actual = 0;
	for (int attempt = 0; attempt < 200; attempt++) {
		actual = opw_graph_rate(output);
		if (actual == expected) break;
		nanosleep(&interval, NULL);
	}
	printf("%s: expected %u Hz, observed %u Hz\n", label, expected, actual);
	return actual == expected;
}

static int measure_latency(uint32_t rate, uint32_t frames, int force_graph_rate) {
	struct opw_output *output = opw_open(rate, frames, NULL, force_graph_rate, fill_silence, NULL, NULL);
	if (output == NULL) return -1;
	struct timespec interval = { 0, 10000000 };
	int64_t latency = -1;
	for (int attempt = 0; attempt < 100; attempt++) {
		latency = opw_latency_us(output);
		if (latency >= 0) break;
		nanosleep(&interval, NULL);
	}
	printf("Latency request %u Hz / %u frames%s: %.3f ms reported\n", rate, frames,
		force_graph_rate ? " (forced graph)" : "", latency / 1000.0);
	opw_close(output);
	return latency < 0 ? -1 : (int)(latency > INT32_MAX ? INT32_MAX : latency);
}

int main(void) {
	int success = 0;
	int no_answer = 0;
	struct opw_output *baseline = opw_open(48000, 256, NULL, 0, fill_silence, NULL, NULL);
	struct opw_output *test = NULL;
	struct opw_output *other = NULL;
	if (baseline == NULL || !expect_rate("baseline", baseline, 48000)) goto done;
	int latencies[4];
	for (uint32_t frames = 32, index = 0; frames <= 256; frames *= 2, index++) {
		latencies[index] = measure_latency(48000, frames, 0);
		if (latencies[index] < 0) goto done;
	}
	if (latencies[0] >= latencies[3]) goto done;
	int forced_latency = measure_latency(192000, 128, 1);
	if (forced_latency < 0) goto done;
	test = opw_open(192000, 256, NULL, 0, fill_silence, NULL, NULL);
	if (test == NULL || !expect_rate("force disabled", test, 48000)) goto done;
	opw_close(test);
	test = opw_open(192000, 256, NULL, 1, fill_silence, NULL, NULL);
	if (test == NULL || !expect_rate("force enabled", baseline, 192000)) goto done;
	opw_close(test);
	test = NULL;
	if (!expect_rate("force released", baseline, 48000)) goto done;
	other = opw_open(96000, 256, NULL, 1, fill_silence, NULL, NULL);
	if (other == NULL || !expect_rate("other force", baseline, 96000)) goto done;
	test = opw_open(192000, 256, NULL, 1, fill_silence, NULL, NULL);
	if (test == NULL || !expect_rate("newer force", baseline, 192000)) goto done;
	opw_close(test);
	test = NULL;
	if (!expect_rate("other force restored", baseline, 96000)) goto done;
	opw_close(other);
	other = NULL;
	if (!expect_rate("all forces released", baseline, 48000)) goto done;
	test = opw_open(192000, 128, "isolated-sink", 1, fill_silence, NULL, NULL);
	if (test == NULL) { fprintf(stderr, "Explicit default sink failed to open.\n"); goto done; }
	struct timespec interval = { 0, 500000000 };
	nanosleep(&interval, NULL);
	if (opw_failed(test)) { fprintf(stderr, "Explicit default sink disconnected.\n"); goto done; }
	if (!expect_rate("explicit default sink", test, 192000)) goto done;
	int disconnected = opw_close(test);
	test = NULL;
	if (!disconnected) { fprintf(stderr, "Explicit sink disconnect was not acknowledged.\n"); goto done; }
	test = opw_open(48000, 128, "isolated-sink-2", 0, fill_silence, NULL, NULL);
	if (test == NULL || !expect_rate("switched output", test, 48000)) goto done;
	disconnected = opw_close(test);
	test = NULL;
	if (!disconnected) { fprintf(stderr, "Switched sink disconnect was not acknowledged.\n"); goto done; }
	test = opw_open(48000, 128, "missing-test-sink", 0, fill_silence, NULL, &no_answer);
	if (test != NULL) { fprintf(stderr, "Missing explicit sink unexpectedly opened.\n"); goto done; }
	if (no_answer) { fprintf(stderr, "A missing sink was taken for a frozen server.\n"); goto done; }
	success = 1;
done:
	opw_close(test);
	opw_close(other);
	opw_close(baseline);
	return success ? 0 : 1;
}
