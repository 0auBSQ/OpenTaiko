using System.Diagnostics;

namespace OpDk {
	public interface ISeekableInMs : ISeekable {
		bool IsFinished();
		double DurationMs { get; }
		double GetTimestampMs();
		double GetSpeed();
		void SetTimestampMs(double ms);
		void SetSpeed(double speed);
	}

	public class Sound : IDisposable, ISeekableInMs, ILoopable {
		internal ILoadedSound? _sound;
		internal HashSet<Sound>? _disposeList = null;
		internal bool HoldExempt;   // a transition's sound: never held back

		// State set on the stub before the deferred sound is built (async-load path) — applied on LoadDeferred,
		// so e.g. SetLoop(true)/Play() called in onStart aren't lost while the BASS stream is still being created.
		private bool? _pendingLoop;
		private double? _pendingVolume;
		private float? _pendingPan;
		private long? _pendingTimestamp;
		private double? _pendingSpeed;
		private bool _pendingPlay;

		public string Path { get; private set; } = "";
		public Sound() {
			_sound = null;
		}
		public Sound(string path, ESoundGroup group) {
			Path = path;
			_sound = EngineHost.Current.Sound()?.Load(path, group, false);
		}

		// Build the underlying sound in-place (async-load path: created empty, filled on the render thread).
		// Until this runs, every method is a harmless no-op.
		internal void LoadDeferred(string path, ESoundGroup group) {
			if (_disposedValue) return;   // disposed while still queued: don't resurrect an unowned native sound
			Path = path;
			var s = EngineHost.Current.Sound()?.Load(path, group, HoldExempt);
			if (s == null) return;
			_sound = s;
			// Apply anything set on the stub while it was still loading. Play BEFORE the buffered seek:
			// tPlay -> PlayStart rewinds the stream to 0, so a pending SetTimestamp must land AFTER it —
			// the same Play-then-SetTimestamp discipline live callers follow (song-select preview, the
			// myroom jukebox starting mid-track for late-joining guests).
			if (_pendingLoop.HasValue) s.Loop = _pendingLoop.Value;
			if (_pendingVolume.HasValue) s.Volume = _pendingVolume.Value;
			if (_pendingPan.HasValue) s.Pan = _pendingPan.Value;
			if (_pendingSpeed.HasValue) s.Speed = _pendingSpeed.Value;
			if (_pendingPlay) s.Play();
			if (_pendingTimestamp.HasValue) s.Position = _pendingTimestamp.Value;
			_pendingLoop = null; _pendingVolume = null; _pendingPan = null; _pendingTimestamp = null; _pendingSpeed = null; _pendingPlay = false;
		}

		// a volume group: the sound's own volume times the group's
		private VolumeGroup? _group;
		private double _own = 100;
		internal void SetGroup(string name) {
			_group = VolumeGroup.Of(name);
			_group.Add(this);
			ApplyGroup();
		}
		internal void ApplyGroup() => Apply(_own * _group!.Total);
		private void Apply(double vol) {
			if (_sound != null) _sound.Volume = vol; else _pendingVolume = vol;
		}

		#region Sound
		public void Play() { if (_sound != null) _sound.Play(); else _pendingPlay = true; }
		public void Start() => Play();
		public void Resume() { if (_sound != null) _sound.Resume(); else _pendingPlay = true; }
		public void Pause() { if (_sound != null) _sound.Pause(); else _pendingPlay = false; }
		public void Stop() { if (_sound != null) _sound.Stop(); else _pendingPlay = false; }
		public void Reset() => SetTimestamp(0);

		#endregion
		#region Gets
		public bool Loaded => _sound != null;
		public bool IsPlaying => _sound?.Playing ?? false;
		public bool GetLoop() => _sound?.Loop ?? false;
		public float GetPan() => _sound?.Pan ?? 0;
		/// <summary>Returns the total duration of the sound in milliseconds, or 0 if not loaded.</summary>
		public double DurationMs => _sound?.Length ?? 0;
		public double GetDurationMs() => DurationMs; // permanent alias of DurationMs
		/// <summary>Returns the current playback position in milliseconds.</summary>
		public double GetTimestampMs() => _sound?.Position ?? 0;

		public double GetVolumePercent() => _group != null ? _own : _sound?.Volume ?? 100;

		public double GetSpeed() => _sound?.Speed ?? 1;

		public bool IsFinished() => _sound?.Finished ?? false;
		#endregion
		#region Sets
		public void SetLoop(bool loop) {
			if (_sound != null) _sound.Loop = loop; else _pendingLoop = loop;
		}
		public void SetPan(float panning) {
			if (_sound != null) _sound.Pan = panning; else _pendingPan = panning;
		}

		public void SetTimestampMs(double ms) {
			if (_sound != null) _sound.Position = (long)ms; else _pendingTimestamp = (long)ms;
		}
		public void SetTimestamp(double ms) => SetTimestampMs(ms); // permanent alias of SetTimestampMs

		public void SetVolumePercent(double vol) {
			_own = vol;
			Apply(_group != null ? vol * _group.Total : vol);
		}
		public void SetVolume(double vol) => SetVolumePercent(vol); // permanent alias of SetVolumePercent

		/// <summary>Sets the playback speed multiplier (1.0 = normal).</summary>
		public void SetSpeed(double speed) {
			if (_sound != null) _sound.Speed = speed; else _pendingSpeed = speed;
		}

		#endregion
		#region Dispose
		private bool _disposedValue;
		protected virtual void Dispose(bool disposing) {
			if (!_disposedValue) {
				if (disposing) {
					Path = string.Empty;
				}
				_sound?.Dispose();
				_sound = null;
				_disposeList?.Remove(this);

				_disposedValue = true;
			}
		}

		public void Dispose() {
			Dispose(disposing: true);
			GC.SuppressFinalize(this);
		}
		#endregion
	}
	public class Sounds {
		private HashSet<Sound> _all;
		private string DirPath;
		internal bool HoldExempt;   // set for a transition's scripts

		public Sounds(HashSet<Sound> sounds, string dirPath) {
			_all = sounds;
			DirPath = dirPath;
		}

		public Sound CreateSFX(string path) => CreateSound(path, ESoundGroup.SoundEffect);
		public Sound CreateVoice(string path) => CreateSound(path, ESoundGroup.Voice);
		public Sound CreateBGM(string path) => CreateSound(path, ESoundGroup.SongPlayback);
		public Sound CreatePreview(string path) => CreateSound(path, ESoundGroup.SongPreview);
		public Sound CreateSFXFromAbsolutePath(string path) => CreateSoundFromAbsolutePath(path, ESoundGroup.SoundEffect);
		public Sound CreateVoiceFromAbsolutePath(string path) => CreateSoundFromAbsolutePath(path, ESoundGroup.Voice);
		public Sound CreateBGMFromAbsolutePath(string path) => CreateSoundFromAbsolutePath(path, ESoundGroup.SongPlayback);
		public Sound CreatePreviewFromAbsolutePath(string path) => CreateSoundFromAbsolutePath(path, ESoundGroup.SongPreview);
		internal Sound CreateSound(string path, ESoundGroup group, bool autoDispose = true)
			=> CreateSoundFromAbsolutePath($@"{DirPath}{Path.DirectorySeparatorChar}{path}", group, autoDispose);

		internal Sound CreateSoundFromAbsolutePath(string path, ESoundGroup group, bool autoDispose = true) {
			string full_path = $@"{path.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)}";
			if (EngineHost.Current.LogAllocations()) Trace.TraceInformation($"[ALLOC_SND] {full_path}");

			// Return an empty stub + create the BASS stream non-blocking on the render thread (BASS is sync-
			// critical, so it is NOT moved off-thread — just spread across frames). Until it's built every method
			// is a harmless no-op and Play/Set* are buffered, so the sound simply starts working when ready.
			Sound sound = new() { HoldExempt = HoldExempt };
			_all.Add(sound);
			if (autoDispose)
				sound._disposeList = this._all;
			if (VolumeGroup.ForScripts) sound.SetGroup(group switch { ESoundGroup.SoundEffect => "sound", ESoundGroup.Voice => "voice", _ => "music" });
			Action build = () => {
				try { sound.LoadDeferred(full_path, group); }
				catch (Exception e) { EngineHost.Current.Error($"Lua Sound failed to load: {e}"); }
			};
			if (CAsyncLoad.ShouldDefer)
				CAsyncLoad.TrackRenderThread(build);   // in a load phase → also counts toward the loading bar
			else
				Game.AsyncActions.Enqueue(build);      // runtime → just the per-frame finalize budget, non-blocking
			return sound;
		}
	}
}
