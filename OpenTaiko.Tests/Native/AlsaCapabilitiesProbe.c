#include <alsa/asoundlib.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

int main(int argc, char **argv) {
	const char *name = argc > 1 ? argv[1] : "default";
	snd_pcm_t *pcm = NULL;
	int error = snd_pcm_open(&pcm, name, SND_PCM_STREAM_PLAYBACK, SND_PCM_NONBLOCK);
	if (error < 0) {
		fprintf(stderr, "Cannot open ALSA device %s: %s\n", name, snd_strerror(error));
		return 1;
	}
	snd_pcm_hw_params_t *params;
	snd_pcm_hw_params_alloca(&params);
	if ((error = snd_pcm_hw_params_any(pcm, params)) < 0 ||
		(error = snd_pcm_hw_params_set_access(pcm, params, SND_PCM_ACCESS_RW_INTERLEAVED)) < 0 ||
		(error = snd_pcm_hw_params_set_format(pcm, params, SND_PCM_FORMAT_S16_LE)) < 0 ||
		(error = snd_pcm_hw_params_set_channels(pcm, params, 2)) < 0) {
		fprintf(stderr, "Cannot query stereo PCM capabilities: %s\n", snd_strerror(error));
		snd_pcm_close(pcm);
		return 1;
	}
	unsigned int rates[] = { 44100, 48000, 88200, 96000, 176400, 192000, 352800, 384000, 705600, 768000 };
	snd_pcm_uframes_t buffers[] = { 32, 64, 128, 256, 512, 1024, 2048, 4096, 8192 };
	if (argc == 4) {
		unsigned int rate = (unsigned int)strtoul(argv[2], NULL, 10);
		snd_pcm_uframes_t frames = (snd_pcm_uframes_t)strtoul(argv[3], NULL, 10);
		if (rate < 8000 || rate > 768000 || frames == 0 || frames > 65536 ||
			(error = snd_pcm_hw_params_set_rate(pcm, params, rate, 0)) < 0 ||
			(error = snd_pcm_hw_params_set_buffer_size(pcm, params, frames)) < 0 ||
			(error = snd_pcm_hw_params(pcm, params)) < 0 ||
			(error = snd_pcm_prepare(pcm)) < 0) {
			fprintf(stderr, "Cannot configure ALSA stream: %s\n", snd_strerror(error));
			snd_pcm_close(pcm);
			return 1;
		}
		unsigned int actual_rate = 0;
		snd_pcm_uframes_t actual_buffer = 0, actual_period = 0;
		snd_pcm_hw_params_get_rate(params, &actual_rate, NULL);
		snd_pcm_hw_params_get_buffer_size(params, &actual_buffer);
		snd_pcm_hw_params_get_period_size(params, &actual_period, NULL);
		printf("ALSA %s: requested %u Hz / %lu buffer frames; negotiated %u Hz / %lu buffer frames / %lu period frames\n",
			name, rate, (unsigned long)frames, actual_rate, (unsigned long)actual_buffer, (unsigned long)actual_period);
		snd_pcm_close(pcm);
		return actual_rate == rate && actual_buffer == frames ? 0 : 1;
	}
	if (argc != 1 && argc != 2) {
		fprintf(stderr, "Usage: %s [device [rate buffer_frames]]\n", argv[0]);
		snd_pcm_close(pcm);
		return 2;
	}
	printf("ALSA device: %s; stereo S16_LE\n", name);
	for (size_t rate_index = 0; rate_index < sizeof(rates) / sizeof(rates[0]); rate_index++) {
		snd_pcm_hw_params_t *rate_params;
		snd_pcm_hw_params_alloca(&rate_params);
		snd_pcm_hw_params_copy(rate_params, params);
		if (snd_pcm_hw_params_set_rate(pcm, rate_params, rates[rate_index], 0) < 0) continue;
		printf("%u Hz: buffer frames", rates[rate_index]);
		for (size_t buffer_index = 0; buffer_index < sizeof(buffers) / sizeof(buffers[0]); buffer_index++)
			if (snd_pcm_hw_params_test_buffer_size(pcm, rate_params, buffers[buffer_index]) == 0)
				printf(" %lu", (unsigned long)buffers[buffer_index]);
		printf("\n");
	}
	snd_pcm_close(pcm);
	return 0;
}