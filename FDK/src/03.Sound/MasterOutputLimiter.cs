using System.Diagnostics;
using System.Runtime.InteropServices;
using ManagedBass;

namespace FDK;

/// <summary>
/// Optional peak limiter on the last mixer of a sound device, after the master volume. It turns a peak down at once
/// and recovers over <see cref="ReleaseMs"/>, without adding delay. While it is off, nothing is attached to the mixer.
/// BASS runs it on its audio thread. When the opentaiko-limiter library (Native/output_limiter.c) is next to the game,
/// that thread runs the same limiter in C instead of this one, so a .NET garbage collection does not stop the sound.
/// </summary>
public sealed class MasterOutputLimiter : IDisposable {
	public const float Ceiling = 0.95f;
	public const float ReleaseMs = 50;

	private static readonly object Lock = new();
	private static readonly List<MasterOutputLimiter> Attached = [];
	private static bool _enabled;

	public static bool Enabled {
		get => _enabled;
		set {
			lock (Lock) {
				_enabled = value;
				foreach (var limiter in Attached) limiter.Update();
			}
		}
	}

	private readonly int _channel;
	private readonly int _channels;
	private readonly bool _floatingPoint;
	private readonly float _releaseCoefficient;
	private readonly DSPProcedure _procedure;   // kept: BASS calls it
	private readonly Action<bool>? _apply;
	private bool _applied;
	private int _dspHandle;
	private float _gain = 1f;
	private readonly IntPtr _nativeState;   // the C limiter's state, when it runs instead (Native.Dsp is set)

	public MasterOutputLimiter(int channel) : this(Bass.ChannelGetInfo(channel)) {
		_channel = channel;
		if (Native.Dsp != IntPtr.Zero) _nativeState = Marshal.AllocHGlobal(Marshal.SizeOf<Native.State>());
		lock (Lock) {
			Attached.Add(this);
			Update();
		}
	}

	/// <summary>A limiter that runs elsewhere (in the PipeWire bridge): <paramref name="apply"/> turns it on or off
	/// with the setting, instead of a DSP on a BASS channel.</summary>
	public MasterOutputLimiter(Action<bool> apply) {
		_apply = apply;
		_procedure = (_, _, _, _, _) => { };
		lock (Lock) {
			Attached.Add(this);
			Update();
		}
	}

	/// <summary>The per-frame recovery factor that gives <see cref="ReleaseMs"/> at this rate.</summary>
	public static float ReleaseCoefficient(int sampleRate) => MathF.Exp(-1000f / (ReleaseMs * sampleRate));

	private MasterOutputLimiter(ChannelInfo info) : this(info.Frequency, info.Channels, (info.Flags & BassFlags.Float) != 0) { }

	public MasterOutputLimiter(int sampleRate, int channels, bool floatingPoint) {
		_channels = channels;
		_floatingPoint = floatingPoint;
		_releaseCoefficient = ReleaseCoefficient(sampleRate);
		_procedure = (_, _, buffer, length, _) => Process(buffer, length);
	}

	private void Update() {
		if (_apply != null) {
			if (_applied == _enabled) return;
			_applied = _enabled;
			_apply(_enabled);
			return;
		}
		if (_enabled == (_dspHandle != 0)) return;
		if (_enabled) {
			_gain = 1f;
			if (_nativeState != IntPtr.Zero) {
				Marshal.StructureToPtr(new Native.State {
					Channels = _channels, FloatingPoint = _floatingPoint ? 1 : 0, Ceiling = Ceiling, Release = _releaseCoefficient, Gain = 1f,
				}, _nativeState, false);
				_dspHandle = Native.SetDsp(_channel, _nativeState);
			} else {
				_dspHandle = Bass.ChannelSetDSP(_channel, _procedure, IntPtr.Zero, 0);
			}
			if (_dspHandle == 0)
				Trace.TraceWarning($"Could not attach the output limiter: {Bass.LastError}. Audio continues without it.");
		} else {
			Bass.ChannelRemoveDSP(_channel, _dspHandle);
			_dspHandle = 0;
		}
	}

	public unsafe void Process(IntPtr buffer, int length) {
		if (_floatingPoint) {
			var samples = new Span<float>((void*)buffer, length / sizeof(float));
			for (int i = 0; i + _channels <= samples.Length; i += _channels) {
				var frame = samples.Slice(i, _channels);
				float peak = 0f;
				foreach (float sample in frame) peak = Math.Max(peak, Math.Abs(sample));
				float gain = NextGain(peak);
				foreach (ref float sample in frame) sample *= gain;
			}
		} else {
			var samples = new Span<short>((void*)buffer, length / sizeof(short));
			for (int i = 0; i + _channels <= samples.Length; i += _channels) {
				var frame = samples.Slice(i, _channels);
				float peak = 0f;
				foreach (short sample in frame) peak = Math.Max(peak, Math.Abs(sample / 32768f));
				float gain = NextGain(peak);
				foreach (ref short sample in frame) sample = (short)(sample * gain);
			}
		}
	}

	private float NextGain(float peak) {
		float recovered = 1f - (1f - _gain) * _releaseCoefficient;
		return _gain = peak * recovered > Ceiling ? Ceiling / peak : recovered;
	}

	public void Dispose() {
		lock (Lock) {
			if (!Attached.Remove(this)) return;
			if (_apply != null) {
				if (_applied) _apply(false);
				_applied = false;
				return;
			}
			if (_dspHandle != 0) {
				Bass.ChannelRemoveDSP(_channel, _dspHandle);   // BASS no longer calls it when this returns
				_dspHandle = 0;
			}
			if (_nativeState != IntPtr.Zero) Marshal.FreeHGlobal(_nativeState);
		}
	}

	/// <summary>Whether BASS runs the limiter in C (the opentaiko-limiter library was found).</summary>
	public static bool RunsNatively => Native.Dsp != IntPtr.Zero;

	// output_limiter.c, and BASS_ChannelSetDSP called with its function rather than a .NET delegate
	private static unsafe class Native {
		[StructLayout(LayoutKind.Sequential)]
		public struct State {   // struct otl_state
			public int Channels;
			public int FloatingPoint;
			public float Ceiling;
			public float Release;
			public float Gain;
		}

		public static readonly IntPtr Dsp;
		private static readonly delegate* unmanaged<int, IntPtr, IntPtr, int, int> ChannelSetDSP;

		static Native() {
			try {
				if (!NativeLibrary.TryLoad("opentaiko-limiter", typeof(MasterOutputLimiter).Assembly, null, out IntPtr library)) {
					Trace.TraceInformation("The output limiter runs in .NET: the opentaiko-limiter library is not there.");
					return;
				}
				var size = (delegate* unmanaged[Cdecl]<int>)NativeLibrary.GetExport(library, "otl_state_size");
				if (size() != sizeof(State)) {
					Trace.TraceWarning($"The output limiter runs in .NET: opentaiko-limiter does not match ({size()} bytes of state, not {sizeof(State)}).");
					return;
				}
				IntPtr bass = NativeLibrary.Load("bass", typeof(Bass).Assembly, null);   // as ManagedBass finds it
				ChannelSetDSP = (delegate* unmanaged<int, IntPtr, IntPtr, int, int>)NativeLibrary.GetExport(bass, "BASS_ChannelSetDSP");
				Dsp = NativeLibrary.GetExport(library, "otl_dsp");
			} catch (Exception e) {
				Trace.TraceWarning($"The output limiter runs in .NET: {e.Message}");
				Dsp = IntPtr.Zero;
			}
		}

		public static int SetDsp(int channel, IntPtr state) => ChannelSetDSP(channel, Dsp, state, 0);
	}
}
