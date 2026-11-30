using System.Diagnostics;
using System.Threading;
using ManagedBass;

namespace FDK;

public sealed class MasterOutputLimiter : IDisposable {
	private sealed record Settings(bool Enabled, float Ceiling, int ReleaseMs);
	private static Settings _settings = new(false, 0.95f, 120);

	private int _channel;
	private int _sampleRate;
	private int _channels;
	private bool _floatingPoint;
	private DSPProcedure _procedure = null!;
	private int _dspHandle;
	private float _gain = 1f;
	private Settings? _cachedSettings;
	private float _releaseCoefficient = 1f;

	public static void Configure(bool enabled, int ceilingPercent, int releaseMs) {
		var settings = new Settings(enabled, Math.Clamp(ceilingPercent, 50, 100) / 100f, Math.Clamp(releaseMs, 10, 500));
		Volatile.Write(ref _settings, settings);
	}

	public MasterOutputLimiter(int channel) {
		if (channel == 0) throw new ArgumentOutOfRangeException(nameof(channel));
		var info = Bass.ChannelGetInfo(channel);
		Initialize(info.Frequency, info.Channels, (info.Flags & BassFlags.Float) != 0);
		_channel = channel;
		_dspHandle = Bass.ChannelSetDSP(_channel, _procedure, IntPtr.Zero, 0);
		if (_dspHandle == 0)
			Trace.TraceWarning($"Could not attach the master output limiter: {Bass.LastError}; audio will continue without limiting.");
	}

	internal MasterOutputLimiter(int sampleRate, int channels, bool floatingPoint)
		=> Initialize(sampleRate, channels, floatingPoint);

	private void Initialize(int sampleRate, int channels, bool floatingPoint) {
		if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
		if (channels <= 0) throw new ArgumentOutOfRangeException(nameof(channels));
		_sampleRate = sampleRate;
		_channels = channels;
		_floatingPoint = floatingPoint;
		_procedure = ProcessCallback;
	}

	private void ProcessCallback(int handle, int channel, IntPtr buffer, int length, IntPtr user)
		=> ProcessBuffer(buffer, length);

	internal unsafe void ProcessBuffer(IntPtr buffer, int length) {
		if (buffer == IntPtr.Zero || length <= 0) return;
		Settings settings = Volatile.Read(ref _settings);
		if (!settings.Enabled) {
			_gain = 1f;
			return;
		}
		if (!ReferenceEquals(settings, _cachedSettings)) {
			_cachedSettings = settings;
			_releaseCoefficient = (float)Math.Exp(-1.0 / (settings.ReleaseMs * 0.001 * _sampleRate));
		}

		if (_floatingPoint)
			ProcessFloat((float*)buffer, length / sizeof(float), settings);
		else
			ProcessPcm16((short*)buffer, length / sizeof(short), settings);
	}

	private unsafe void ProcessFloat(float* samples, int sampleCount, Settings settings) {
		int frames = sampleCount / _channels;
		for (int frame = 0; frame < frames; frame++) {
			int offset = frame * _channels;
			float peak = 0f;
			for (int channel = 0; channel < _channels; channel++) {
				float sample = samples[offset + channel];
				if (!float.IsFinite(sample)) {
					samples[offset + channel] = 0f;
					continue;
				}
				peak = Math.Max(peak, Math.Abs(sample));
			}
			UpdateGain(peak, settings.Ceiling);
			for (int channel = 0; channel < _channels; channel++)
				samples[offset + channel] *= _gain;
		}
	}

	private unsafe void ProcessPcm16(short* samples, int sampleCount, Settings settings) {
		int frames = sampleCount / _channels;
		for (int frame = 0; frame < frames; frame++) {
			int offset = frame * _channels;
			float peak = 0f;
			for (int channel = 0; channel < _channels; channel++)
				peak = Math.Max(peak, Math.Abs(samples[offset + channel] / 32768f));
			UpdateGain(peak, settings.Ceiling);
			for (int channel = 0; channel < _channels; channel++) {
				int limited = (int)MathF.Round(samples[offset + channel] * _gain);
				samples[offset + channel] = (short)Math.Clamp(limited, short.MinValue, short.MaxValue);
			}
		}
	}

	private void UpdateGain(float peak, float ceiling) {
		float targetGain = peak > ceiling ? ceiling / peak : 1f;
		_gain = targetGain < _gain
			? targetGain
			: 1f - (1f - _gain) * _releaseCoefficient;
	}

	public void Dispose() {
		int dspHandle = Interlocked.Exchange(ref _dspHandle, 0);
		if (dspHandle != 0 && _channel != 0)
			Bass.ChannelRemoveDSP(_channel, dspHandle);
	}
}