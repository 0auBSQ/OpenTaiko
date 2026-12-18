#define _POSIX_C_SOURCE 200809L
#include <signal.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>

struct opw_output;
struct opw_output *opw_open(uint32_t rate, uint32_t quantum, const char *target, int force_graph_rate, int (*fill)(void *, void *, uint32_t), void *user, int *no_answer);
int opw_failed(const struct opw_output *output);
int opw_close(struct opw_output *output);

static int fill_silence(void *user, void *buffer, uint32_t bytes) {
	(void)user;
	memset(buffer, 0, bytes);
	return (int)bytes;
}

int main(int argc, char **argv) {
	if (argc != 2) return 1;
	struct opw_output *output = opw_open(48000, 256, NULL, 0, fill_silence, NULL, NULL);
	if (output == NULL) return 1;
	if (opw_failed(output) || kill((pid_t)strtol(argv[1], NULL, 10), SIGTERM) != 0) {
		opw_close(output);
		return 1;
	}
	struct timespec interval = { 0, 10000000 };
	for (int attempt = 0; attempt < 300 && !opw_failed(output); attempt++)
		nanosleep(&interval, NULL);
	int failed = opw_failed(output);
	opw_close(output);
	printf("Server disconnect detected: %s\n", failed ? "yes" : "no");
	return failed ? 0 : 1;
}
