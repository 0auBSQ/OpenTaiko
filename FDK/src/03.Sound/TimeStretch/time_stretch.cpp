/*
 * Keep Pitch at other song speeds: a BASS stream that plays another (decoding) stream at a different speed with
 * its pitch kept, using Signalsmith Stretch.
 *
 * BASS_FX's tempo stream does this by joining short pieces of the sound and leaving some out, which sounds choppy
 * at x2.0. Signalsmith Stretch works on the sound's frequencies and stays clean.
 *
 * The stream is a BASS stream procedure in C++, so the mixer never calls .NET to fill it: a .NET garbage
 * collection does not stop the sound. CSound (TimeStretchStream.cs) creates the state and the stream, sets the
 * speed, seeks with the stream locked, and asks where in the source the output is.
 *
 * The mixing thread has well under a millisecond per call (PipeWire asks for 32 frames, 0.67 ms, at a time), so it
 * never starts the stretch itself: starting reads and analyses a whole window (about 1.5 ms). ots_prepare does that
 * on the caller's thread after a seek or a change from x1.000, while the stream plays silence for those moments.
 * The stretch's own steps are spread over several calls (splitComputation).
 *
 * Positions are in sample frames of the source. At x1.000 the source is copied as it is.
 *
 * Build it with build-time-stretch.sh or build-time-stretch.bat: both use zig (https://ziglang.org) and build the
 * Linux and Windows libraries from any of those systems.
 */
#include "signalsmith/signalsmith-stretch.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <new>
#include <vector>

#ifdef _WIN32
#define OTS_EXPORT extern "C" __declspec(dllexport)
#define OTS_CALLBACK __stdcall   /* BASS's CALLBACK and BASSDEF */
#else
#define OTS_EXPORT extern "C" __attribute__((visibility("default")))
#define OTS_CALLBACK
#endif

namespace {

typedef uint32_t(OTS_CALLBACK *GetDataFn)(uint32_t handle, void *buffer, uint32_t length);
typedef int(OTS_CALLBACK *SetPositionFn)(uint32_t handle, uint64_t pos, uint32_t mode);

constexpr uint32_t BASS_DATA_FLOAT = 0x40000000;
constexpr uint32_t BASS_STREAMPROC_END = 0x80000000u;
constexpr uint32_t BASS_POS_BYTE = 0;

constexpr double MinSpeed = 0.25, MaxSpeed = 8.0;
constexpr int ChunkFrames = 2048;               // output frames per step
constexpr int Marks = 256;                      // output→source positions kept for the position query
constexpr double HistorySeconds = 0.15;         // output played and dropped before a start: the stretch settles
constexpr int HistoryStep = 32;                 // output frames per step of it, as PipeWire asks
constexpr double LeadInSeconds = 0.003;         // a start plays this much of the song before its position, faded in

struct Mark {
	int64_t out;        // output frame
	double source;      // source frame heard at that output frame
	double speed;       // source frames per output frame from there on
};

struct State {
	GetDataFn getData;
	SetPositionFn setPosition;
	uint32_t source;
	int channels;
	int sampleRate;
	int64_t sourceBytesPerFrame;
	int64_t sourceFrames;                       // the source's length, for looping

	std::atomic<double> speed{1.0};
	std::atomic<int> loop{0};

	// ots_prepare starts the stretch on its own thread: the mixing thread then only plays silence
	std::atomic<int> preparing{0};
	std::atomic<int> filling{0};

	// the mixing thread's own, and a seek's while the stream is locked
	signalsmith::stretch::SignalsmithStretch<float> stretch{1};   // fixed seed: no std::random_device
	bool stretching = false;                    // the stretch is primed at sourceOut
	double sourceOut = 0;                       // source frame of the next output frame
	int64_t sourceRead = 0;                     // source frame of the next frame to read
	bool sourceEnded = false;
	int64_t sourceEnd = 0;                      // where it ended (source frames)
	double carry = 0;                           // input frames owed to the next step
	int fadeIn = 0, fadeInFrames = 1;           // frames of the fade-in after a start still to come, and its length
	int64_t outFrames = 0;                      // output frames made

	std::vector<float> interleaved;             // source frames as read
	std::vector<std::vector<float>> input, output, preRoll;
	std::vector<float *> inputs, outputs, laterInputs, preRolls;

	Mark marks[Marks];
	std::atomic<int> markCount{0};

	void mark(double speedNow) {
		// only ever appended: a reader on another thread never sees a mark change under it, unless it is a whole
		// ring of steps behind
		int n = markCount.load(std::memory_order_relaxed);
		marks[n % Marks] = {outFrames, sourceOut, speedNow};
		markCount.store(n + 1, std::memory_order_release);
	}

	// reads up to `frames` source frames into `interleaved`; loops if asked; returns how many it read
	int read(int frames) {
		size_t need = size_t(frames) * channels;
		if (interleaved.size() < need) interleaved.resize(need);   // only grows for a larger request than ever
		int got = 0;
		while (got < frames) {
			if (sourceEnded) break;
			uint32_t bytes = uint32_t(frames - got) * channels * sizeof(float);
			uint32_t r = getData(source, interleaved.data() + size_t(got) * channels, bytes | BASS_DATA_FLOAT);
			int n = (r == 0xFFFFFFFFu) ? 0 : int(r / (channels * sizeof(float)));
			got += n;
			sourceRead += n;
			if (n == 0) {
				if (loop.load(std::memory_order_relaxed) && sourceFrames > 0 && setPosition(source, 0, BASS_POS_BYTE)) {
					sourceRead = 0;
					continue;
				}
				sourceEnded = true;
				sourceEnd = sourceRead;
			}
		}
		return got;
	}

	void toPlanar(int frames, int at = 0) {
		for (int c = 0; c < channels; c++) {
			float *dst = input[c].data() + at;
			for (int i = 0; i < frames; i++) dst[i] = interleaved[size_t(i) * channels + c];
		}
	}

	void ensureInput(int frames) {
		if (int(input[0].size()) < frames)
			for (auto &ch : input) ch.resize(frames);
		for (int c = 0; c < channels; c++) inputs[c] = input[c].data();
	}

	// moves the source to where the output is (after stretching, it was read ahead)
	void sourceTo(double frame) {
		int64_t f = int64_t(std::floor(frame));
		if (sourceFrames > 0 && f >= sourceFrames) f %= sourceFrames;
		sourceEnded = false;
		if (setPosition(source, uint64_t(f) * sourceBytesPerFrame, BASS_POS_BYTE)) {
			sourceRead = f;
			sourceOut = double(f);
		} else {
			sourceEnded = true;
			sourceEnd = sourceRead;
		}
	}

	// x1.000: the source as it is
	int copy(float *out, int frames) {
		if (stretching) {
			stretching = false;
			sourceTo(sourceOut);
		}
		mark(1.0);
		int got = read(frames);
		std::memcpy(out, interleaved.data(), size_t(got) * channels * sizeof(float));
		sourceOut = double(sourceRead);
		outFrames += got;
		return got;
	}

	// The output from here on starts exactly at sourceOut, as if the stretch had been playing up to there: it plays
	// what comes before (the song, or silence before its start) in steps as the mixer would, and that output is
	// dropped. Signalsmith's outputSeek instead starts afresh and adds its pre-roll back reversed: a hit right at the
	// start came out twice as loud and early, and the next ones faint (each loop of a preview that starts on a beat).
	// Played in one piece, Signalsmith would skip all but the last window of it, as a seek; in larger steps the first
	// hit still came out at two thirds of its level.
	// The caller's thread (ots_prepare): it may allocate and take a few milliseconds.
	void start(double speedNow) {
		// The stretch smears a hit a few milliseconds ahead of it. Started right on a hit, the output began mid-wave: a
		// jump from silence, which the speakers play as a click. So it starts a little earlier and fades in over that.
		// That much later the song comes and ends (the loop of a preview), as it would if the start came that late.
		int lead = int(LeadInSeconds * sampleRate);
		sourceOut -= lead * speedNow;   // before the song's start, the position query says 0
		int64_t at = int64_t(std::floor(sourceOut));
		int ahead = stretch.inputLatency();
		int heard = int(std::ceil(HistorySeconds * sampleRate));          // output frames of history, dropped
		int64_t before = std::llround(heard * speedNow);                 // the same in source frames
		int dropped = heard + stretch.outputLatency();
		int length = int(before) + stretch.outputSeekLength(float(speedNow));
		ensureInput(length);
		if (int(preRoll[0].size()) < HistoryStep)
			for (auto &ch : preRoll) ch.resize(HistoryStep);
		for (int c = 0; c < channels; c++) preRolls[c] = preRoll[c].data();

		int64_t from = std::max<int64_t>(0, at - before);
		int silent = int(from - (at - before));   // before the song's start
		sourceEnded = false;
		if (!setPosition(source, uint64_t(from) * sourceBytesPerFrame, BASS_POS_BYTE)) from = sourceRead;
		sourceRead = from;
		for (int c = 0; c < channels; c++) std::fill(input[c].begin(), input[c].begin() + silent, 0.0f);
		int got = read(length - silent);
		toPlanar(got, silent);
		for (int c = 0; c < channels; c++) std::fill(input[c].begin() + silent + got, input[c].begin() + length, 0.0f);

		stretch.reset();
		stretch.seek(inputs, ahead, speedNow);
		int total = length - ahead, used = 0;
		for (int out = 0; out < dropped;) {
			int n = std::min(HistoryStep, dropped - out);
			out += n;
			int upTo = int(int64_t(total) * out / dropped);
			for (int c = 0; c < channels; c++) laterInputs[c] = input[c].data() + ahead + used;
			stretch.process(laterInputs, upTo - used, preRolls, n);
			used = upTo;
		}
		stretching = true;
		carry = 0;
		fadeInFrames = std::max(1, lead);
		fadeIn = fadeInFrames;
	}

	// the stream holds still: the source does not move on
	int silence(float *out, int frames) {
		mark(0.0);
		std::memset(out, 0, size_t(frames) * channels * sizeof(float));
		outFrames += frames;
		return frames;
	}

	int stretchFrames(float *out, int frames, double speedNow) {
		if (!stretching) return silence(out, frames);   // until ots_prepare has started it
		mark(speedNow);
		double wanted = frames * speedNow + carry;
		int inFrames = int(wanted);
		carry = wanted - inFrames;
		ensureInput(inFrames);
		int got = read(inFrames);
		toPlanar(got);
		for (int c = 0; c < channels; c++) std::fill(input[c].begin() + got, input[c].begin() + inFrames, 0.0f);
		stretch.process(inputs, inFrames, outputs, frames);

		// past the source's end the output is the stretch's tail; it ends where the source ended
		int keep = frames;
		if (sourceEnded) {
			double left = (double(sourceEnd) - sourceOut) / speedNow;
			keep = std::clamp(int(std::ceil(left)), 0, frames);
		}
		for (int i = 0; i < keep; i++)
			for (int c = 0; c < channels; c++) out[size_t(i) * channels + c] = output[c][i];
		for (int i = 0; i < keep && fadeIn > 0; i++, fadeIn--) {
			float gain = float(0.5 - 0.5 * std::cos(3.14159265358979 * (fadeInFrames - fadeIn) / fadeInFrames));
			for (int c = 0; c < channels; c++) out[size_t(i) * channels + c] *= gain;
		}
		sourceOut += inFrames;
		if (loop.load(std::memory_order_relaxed) && sourceFrames > 0 && sourceOut >= double(sourceFrames))
			sourceOut -= double(sourceFrames);
		outFrames += keep;
		if (keep < frames) {
			// the last output frame is the source's last: the position query says so exactly
			sourceOut = double(sourceEnd);
			mark(speedNow);
		}
		return keep;
	}

	uint32_t fill(float *buffer, uint32_t length) {
		int frames = int(length / (channels * sizeof(float)));
		filling.store(1);
		if (preparing.load()) {
			filling.store(0);
			// only the output count and the marks, which ots_prepare does not touch
			silence(buffer, frames);
			return uint32_t(frames) * channels * sizeof(float);
		}
		int done = 0;
		while (done < frames) {
			int n = std::min(ChunkFrames, frames - done);
			double speedNow = speed.load(std::memory_order_relaxed);
			int made = (speedNow == 1.0)
				? copy(buffer + size_t(done) * channels, n)
				: stretchFrames(buffer + size_t(done) * channels, n, speedNow);
			done += made;
			if (made < n) {
				filling.store(0);
				uint32_t bytes = uint32_t(done) * channels * sizeof(float);
				return bytes | BASS_STREAMPROC_END;
			}
		}
		filling.store(0);
		return uint32_t(done) * channels * sizeof(float);
	}
};

} // namespace

OTS_EXPORT void *ots_create(GetDataFn getData, SetPositionFn setPosition, uint32_t source, int32_t channels,
	int32_t sampleRate, int64_t sourceBytesPerFrame, int64_t sourceFrames) {
	if (channels < 1 || channels > 8 || sampleRate <= 0 || sourceBytesPerFrame <= 0) return nullptr;
	State *s = new State();   // a failed allocation ends the program, as everywhere in the game
	{
		s->getData = getData;
		s->setPosition = setPosition;
		s->source = source;
		s->channels = channels;
		s->sampleRate = sampleRate;
		s->sourceBytesPerFrame = sourceBytesPerFrame;
		s->sourceFrames = sourceFrames;
		// Signalsmith's default (a 120 ms window every 30 ms) loses short sounds such as drum hits above x2.0: the
		// windows are then 30 ms × speed apart in the song, and a hit between two of them comes out faint. A window
		// every 10 ms keeps them up to x4.0, for about three times the (small) work. Each step's work is spread over
		// the calls until the next (10 ms more latency, which outputSeek takes into account).
		s->stretch.configure(channels, int(sampleRate * 0.12), int(sampleRate * 0.01), true);
		// room for the longest step and the longest start, so that the mixing thread does not allocate
		int most = std::max(int(std::ceil(ChunkFrames * MaxSpeed)) + 2, s->stretch.outputSeekLength(float(MaxSpeed)) + 2);
		s->interleaved.resize(size_t(most) * channels);
		s->input.assign(channels, std::vector<float>(most));
		s->output.assign(channels, std::vector<float>(ChunkFrames));
		s->inputs.resize(channels);
		s->outputs.resize(channels);
		for (int c = 0; c < channels; c++) {
			s->inputs[c] = s->input[c].data();
			s->outputs[c] = s->output[c].data();
		}
		s->laterInputs.resize(channels);
		s->preRoll.assign(channels, std::vector<float>(s->stretch.outputLatency()));
		s->preRolls.resize(channels);
		for (int c = 0; c < channels; c++) s->preRolls[c] = s->preRoll[c].data();
		s->mark(1.0);
	}
	return s;
}

OTS_EXPORT void ots_destroy(void *state) {
	delete static_cast<State *>(state);
}

/* the stream procedure: BASS_StreamCreate(rate, channels, BASS_SAMPLE_FLOAT | BASS_STREAM_DECODE, ots_proc, state) */
OTS_EXPORT uint32_t OTS_CALLBACK ots_proc(uint32_t, void *buffer, uint32_t length, void *state) {
	return static_cast<State *>(state)->fill(static_cast<float *>(buffer), length);
}

/* Changing from x1.000 to another speed, call ots_prepare after this. */
OTS_EXPORT void ots_set_speed(void *state, double speed) {
	if (!std::isfinite(speed)) return;
	if (std::fabs(speed - 1.0) < 1e-9) speed = 1.0;
	static_cast<State *>(state)->speed.store(std::clamp(speed, MinSpeed, MaxSpeed), std::memory_order_relaxed);
}

OTS_EXPORT void ots_set_loop(void *state, int32_t loop) {
	static_cast<State *>(state)->loop.store(loop != 0, std::memory_order_relaxed);
}

/* Call with the mixer (or the stream) locked, after setting the source's position to `sourceFrame`, and reset the
 * stream's position in the mixer before unlocking: the output from here on starts at that frame, and its output
 * frames count from 0 again, as BASS counts them after the reset. */
OTS_EXPORT void ots_seek(void *state, int64_t sourceFrame) {
	State *s = static_cast<State *>(state);
	s->stretching = false;
	s->sourceEnded = false;
	s->sourceRead = sourceFrame;
	s->sourceOut = double(sourceFrame);
	s->carry = 0;
	s->outFrames = 0;
	s->markCount.store(0, std::memory_order_relaxed);
	s->mark(s->speed.load(std::memory_order_relaxed));
}

/* After a seek (with the stream unlocked again) and after a change from x1.000: starts the stretch here, not on the
 * mixing thread. Until it has, the stream plays silence. The thread that seeks and sets the speed. */
OTS_EXPORT void ots_prepare(void *state) {
	State *s = static_cast<State *>(state);
	s->preparing.store(1);
	while (s->filling.load()) {}   // a call already filling finishes first: within the mixer's period
	double speedNow = s->speed.load(std::memory_order_relaxed);
	if (!s->stretching && speedNow != 1.0) s->start(speedNow);
	s->preparing.store(0);
}

/* The source frame heard at output frame `outFrame` (as BASS_Mixer_ChannelGetPosition counts the stream's output),
 * or -1 if that is not known (any more). Any thread. */
OTS_EXPORT double ots_source_frame(void *state, int64_t outFrame) {
	State *s = static_cast<State *>(state);
	int n = s->markCount.load(std::memory_order_acquire);
	for (int k = n - 1; k >= 0 && k >= n - Marks + 1; k--) {
		Mark m = s->marks[k % Marks];
		if (m.out <= outFrame) {
			double frame = m.source + double(outFrame - m.out) * m.speed;
			if (s->loop.load(std::memory_order_relaxed) && s->sourceFrames > 0)
				frame = std::fmod(frame, double(s->sourceFrames));
			return std::max(frame, 0.0);
		}
	}
	return -1;
}

OTS_EXPORT int32_t ots_version(void) {
	return 2;
}
