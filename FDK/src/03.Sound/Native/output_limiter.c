/*
 * The output limiter (MasterOutputLimiter.cs) as a BASS DSP in C.
 *
 * BASS, BASSWASAPI and BASSASIO run a DSP on their own audio thread. A DSP written in C# makes that thread run .NET
 * code, and a .NET garbage collection stops every such thread until it is done, which stops the sound. This one is
 * plain C, so the audio thread never waits for a collection.
 *
 * It needs no C library: MasterOutputLimiter allocates the state, sets it, and hands it to BASS as the DSP's user
 * pointer. Build it with build-output-limiter.sh (Linux, macOS) or build-output-limiter.bat (Windows).
 */
#include <stdint.h>

#ifdef _WIN32
#define OTL_EXPORT __declspec(dllexport)
#define OTL_CALLBACK __stdcall   /* BASS's CALLBACK */
#else
#define OTL_EXPORT __attribute__((visibility("default")))
#define OTL_CALLBACK
#endif

/* Mirrored by MasterOutputLimiter.NativeState */
struct otl_state {
	int32_t channels;
	int32_t floating_point;   /* 0: 16-bit samples */
	float ceiling;
	float release;            /* per-sample recovery coefficient */
	float gain;
};

OTL_EXPORT int32_t otl_state_size(void) {
	return (int32_t)sizeof(struct otl_state);
}

/* the same steps as MasterOutputLimiter.NextGain, so that both sound alike */
static float next_gain(struct otl_state *state, float peak) {
	float recovered = 1.0f - (1.0f - state->gain) * state->release;
	state->gain = peak * recovered > state->ceiling ? state->ceiling / peak : recovered;
	return state->gain;
}

static float magnitude(float sample) {
	return sample < 0 ? -sample : sample;
}

/* BASS's DSPPROC */
OTL_EXPORT void OTL_CALLBACK otl_dsp(uint32_t handle, uint32_t channel, void *buffer, uint32_t length, void *user) {
	(void)handle;
	(void)channel;
	struct otl_state *state = user;
	uint32_t channels = state->channels > 0 ? (uint32_t)state->channels : 1;
	if (state->floating_point) {
		float *samples = buffer;
		uint32_t count = length / sizeof(float);
		for (uint32_t i = 0; i + channels <= count; i += channels) {
			float peak = 0.0f;
			for (uint32_t c = 0; c < channels; c++) {
				float m = magnitude(samples[i + c]);
				if (m > peak) peak = m;
			}
			float gain = next_gain(state, peak);
			for (uint32_t c = 0; c < channels; c++) samples[i + c] *= gain;
		}
	} else {
		int16_t *samples = buffer;
		uint32_t count = length / sizeof(int16_t);
		for (uint32_t i = 0; i + channels <= count; i += channels) {
			float peak = 0.0f;
			for (uint32_t c = 0; c < channels; c++) {
				float m = magnitude(samples[i + c] / 32768.0f);
				if (m > peak) peak = m;
			}
			float gain = next_gain(state, peak);
			for (uint32_t c = 0; c < channels; c++) samples[i + c] = (int16_t)(samples[i + c] * gain);
		}
	}
}
