using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using FDK;

namespace OpenTaiko;

internal enum SettingsDrumCueKind { Don, Ka, Clap, DonKa, Bomb, Roll, Po, Pa }
internal enum SettingsDrumPreviewMode { Taiko, Konga }

internal static class SettingsDrumCueKindMap {
	internal static SettingsDrumCueKind? ForChannel(int channel, SettingsDrumPreviewMode mode) => (mode, channel) switch {
		(SettingsDrumPreviewMode.Taiko, 0x11 or 0x13 or 0x1A) => SettingsDrumCueKind.Don,
		(SettingsDrumPreviewMode.Taiko, 0x12 or 0x14 or 0x1B) => SettingsDrumCueKind.Ka,
		(SettingsDrumPreviewMode.Taiko, 0x101) => SettingsDrumCueKind.DonKa,
		(SettingsDrumPreviewMode.Konga, 0x11) => SettingsDrumCueKind.Po,
		(SettingsDrumPreviewMode.Konga, 0x12) => SettingsDrumCueKind.Pa,
		(SettingsDrumPreviewMode.Konga, 0x13 or 0x1A) => SettingsDrumCueKind.DonKa,
		(SettingsDrumPreviewMode.Konga, 0x14 or 0x1B) => SettingsDrumCueKind.Clap,
		(SettingsDrumPreviewMode.Konga, 0x101) => SettingsDrumCueKind.DonKa,
		(_, 0x1C) => SettingsDrumCueKind.Bomb,
		(_, 0x15 or 0x16 or 0x17 or 0x19 or 0x1D or 0x20 or 0x21) => SettingsDrumCueKind.Roll,
		_ => null,
	};
}

internal readonly record struct SettingsDrumCue(double TimeMs, SettingsDrumCueKind Kind);
internal readonly record struct SettingsPreviewHitSound(string Name, string FolderName, string Don, string Ka, string Clap);

internal sealed class SettingsDrumChart {
	internal Difficulty Difficulty { get; private init; }
	internal int Level { get; private init; }
	internal string AudioPath { get; private init; } = "";
	internal SettingsDrumCue[] Cues { get; private init; } = [];
	internal SettingsDrumPreviewMode? ChartMode { get; private init; }

	internal static SettingsDrumChart Load(string chartPath, SettingsDrumPreviewMode mode = SettingsDrumPreviewMode.Taiko) {
		string fullPath = Path.GetFullPath(chartPath);
		string text = CJudgeTextEncoding.ReadTextFile(fullPath) ?? throw new InvalidDataException("Chart is empty.");
		Match wave = Regex.Match(text, @"^[ \t]*WAVE[ \t]*:[ \t]*([^\r\n]*)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
		if (!wave.Success) throw new InvalidDataException("Chart has no WAVE header.");
		string waveName = wave.Groups[1].Value.Split("//", 2)[0].Trim()
			.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
		if (waveName.Length == 0) throw new InvalidDataException("Chart has an empty WAVE header.");
		text = Regex.Replace(text, @"^[ \t]*WAVE[ \t]*:[^\r\n]*", "", RegexOptions.IgnoreCase | RegexOptions.Multiline);

		CTja metadata = Parse(fullPath, text, Difficulty.Oni, false);
		Difficulty selected = Difficulty.Oni;
		while (selected >= Difficulty.Easy && !metadata.bChartExists[(int)selected]) selected--;
		metadata.DeActivate();
		if (selected < Difficulty.Easy) throw new InvalidDataException("No normal difficulty found.");

		CTja chart = Parse(fullPath, text, selected, true);
		try {
			CChip bgm = chart.listChip.FirstOrDefault(chip => chip.nChannelNo == 0x01)
				?? throw new InvalidDataException("Chart has no BGM chip.");
			string resolvedName = CDTXCompanionFileFinder.FindFileName(chart.strFolderPath, chart.strFileName, waveName);
			string audioFolder = string.IsNullOrEmpty(chart.PATH_WAV) ? chart.strFolderPath : Path.GetFullPath(chart.PATH_WAV, chart.strFolderPath);
			string audioPath = Path.GetFullPath(Path.Combine(audioFolder, resolvedName));
			if (!File.Exists(audioPath)) throw new FileNotFoundException("Chart audio is missing.", audioPath);

			var cues = new List<SettingsDrumCue>();
			foreach (CChip chip in chart.listChip) {
                                if (!chip.IsEndedBranching && chip.nBranch != CTja.ECourse.eNormal) continue;
                                SettingsDrumCueKind? kind = SettingsDrumCueKindMap.ForChannel(chip.nChannelNo, mode);
                                if (kind == null) continue;
                                if (kind == SettingsDrumCueKind.Roll) {
                                        double endTime = chip.end.dbSoundTimems;
                                        if (chip.nChannelNo is 0x17 or 0x19 or 0x1D && chip.nBalloon > 0)
                                                endTime = Math.Min(endTime, chip.dbSoundTimems + chip.nBalloon * 125.0);
                                        for (double time = chip.dbSoundTimems; time < endTime; time += 125)
                                                cues.Add(new SettingsDrumCue(time - bgm.dbSoundTimems, SettingsDrumCueKind.Roll));
                                } else {
                                        cues.Add(new SettingsDrumCue(chip.dbSoundTimems - bgm.dbSoundTimems, kind.Value));
                                }
                        }
			SettingsDrumPreviewMode? chartMode = chart.SongListCourseMetadata[(int)selected].GameType switch {
				EGameType.Konga => SettingsDrumPreviewMode.Konga,
				EGameType.Taiko => SettingsDrumPreviewMode.Taiko,
				_ => null,
			};
			return new SettingsDrumChart {
				Difficulty = selected,
				Level = chart.SongListCourseMetadata[(int)selected].LEVELtaiko,
				AudioPath = audioPath,
				Cues = cues.Where(cue => cue.TimeMs >= 0).OrderBy(cue => cue.TimeMs).ToArray(),
				ChartMode = chartMode,
			};
		} finally {
			chart.DeActivate();
		}
	}

	private static CTja Parse(string path, string text, Difficulty difficulty, bool loadChart) {
		CultureInfo culture = Thread.CurrentThread.CurrentCulture;
		CTja? chart = null;
		bool activated = false;
		try {
			chart = new CTja();
			chart.Activate(loadChart);   // with loadChart, also the lyric font #LYRIC draws with
			activated = true;
			chart.strFullPath = path;
			chart.strFileName = Path.GetFileName(path);
			chart.strFolderPath = Path.GetDirectoryName(path)! + Path.DirectorySeparatorChar;
			chart.nPlayerSide = 0;
			chart.tProcessAllText(text, difficulty, 0);
			return chart;
		} catch {
			if (activated) chart!.DeActivate();
			throw;
		} finally {
			Thread.CurrentThread.CurrentCulture = culture;
		}
	}
}

internal interface ISettingsPreviewSound : IDisposable {
	long PositionMs { get; }
	long DurationMs { get; }
	bool Finished { get; }
	void Play();
	void Pause();
	void Resume();
	void Stop();
}

internal sealed class SettingsPreviewSound(CSound sound) : ISettingsPreviewSound {
	public long PositionMs => sound.tGetPositionWallTimeMs();
	public long DurationMs => (long)Math.Ceiling(sound.dbTotalPlayTime);
	public bool Finished => sound.IsFinishedPlaying;
	public void Play() => sound.PlayStart();
	public void Pause() => sound.Pause();
	public void Resume() => sound.Resume(false);
	public void Stop() => sound.StopReset();
	public void Dispose() => sound.tDispose(true);
}

public sealed class SettingsDrumPreview : IDisposable {
	private const int VoicesPerHit = 4;
	private const double MaxCueLatenessMs = 200;
	private SettingsDrumSongDeck? songDeck;
	private SettingsPreviewHitSound[] hitSounds = [];
	private int selectedHitSoundIndex;
	private string donPath;
	private string kaPath;
	private string clapPath;
	private readonly Func<string, ESoundGroup, ISettingsPreviewSound> createSound;
	private readonly Timer? updateTimer;
	private readonly ISettingsPreviewSound?[] dons = new ISettingsPreviewSound?[VoicesPerHit];
	private readonly ISettingsPreviewSound?[] kas = new ISettingsPreviewSound?[VoicesPerHit];
	private readonly ISettingsPreviewSound?[] claps = new ISettingsPreviewSound?[VoicesPerHit];
	private string chartPath;
	private string songTitle;
	private string chartAudioPath = "";
	private long rhythmSpanMs;
	private bool chartPrepared;
	private ISettingsPreviewSound? song;
	private bool songStarted;
	private SettingsDrumCue[] cues = [];
	private int nextCue;
	private int donVoice;
	private int kaVoice;
	private int clapVoice;
	private bool rightHand;
	private bool paused;
	private bool disposed;
	private volatile bool isPlaying;
	private double lastHitMs = double.NegativeInfinity;
	private long positionMs;
	private SettingsDrumPreviewMode drumMode = SettingsDrumPreviewMode.Taiko;
	private bool drumModeManuallySelected;

	public SettingsDrumPreview() {
		updateTimer = new Timer(_ => UpdateInBackground(), null, Timeout.Infinite, Timeout.Infinite);
		songDeck = SettingsDrumSongCatalog.CreateDefaultDeck();
		chartPath = songDeck?.Current.ChartPath ?? "";
		songTitle = songDeck?.Current.Title ?? "";
		donPath = OpenTaiko.ResolveAssetPath(Path.Combine(OpenTaiko.strEXEFolder, "Global", "HitSounds", "Taiko", "dong.wav"));
		kaPath = OpenTaiko.ResolveAssetPath(Path.Combine(OpenTaiko.strEXEFolder, "Global", "HitSounds", "Taiko", "ka.wav"));
		clapPath = OpenTaiko.ResolveAssetPath(Path.Combine(OpenTaiko.strEXEFolder, "Global", "HitSounds", "Taiko", "clap.ogg"));
		var available = OpenTaiko.Skin.hsHitSoundsInformations;
		if (available != null) {
			hitSounds = Enumerable.Range(0, available.Count)
				.Select(index => {
					string don = available.GetDonPath(index);
					string clap = Path.Combine(Path.GetDirectoryName(don) ?? "", "clap");
					return new SettingsPreviewHitSound(available.names[index]?.GetString("???") ?? available.GetFolderName(index),
						available.GetFolderName(index), don, available.GetKaPath(index), File.Exists(clap + ".ogg") ? clap + ".ogg" : clap + ".wav");
				})
				.Where(entry => File.Exists(entry.Don) && File.Exists(entry.Ka)).ToArray();
			int selected = Array.FindIndex(hitSounds, entry => string.Equals(entry.FolderName,
				OpenTaiko.SaveFileInstances[0]?.data?.SelectedHitsounds, StringComparison.OrdinalIgnoreCase));
			if (hitSounds.Length > 0) {
				selectedHitSoundIndex = Math.Max(0, selected);
				var entry = hitSounds[selectedHitSoundIndex];
				donPath = entry.Don;
				kaPath = entry.Ka;
				clapPath = entry.Clap;
			}
		}
		createSound = (path, group) => new SettingsPreviewSound(OpenTaiko.SoundManager.tCreateSound(path, group)
			?? throw new InvalidOperationException("Could not load sound: " + path));
		PrepareFirstWorkingSong();
	}

	internal SettingsDrumPreview(string chartPath, string donPath, string kaPath, Func<string, ESoundGroup, ISettingsPreviewSound> createSound, bool backgroundUpdates = false, SettingsPreviewHitSound[]? availableHitSounds = null) {
		if (backgroundUpdates) updateTimer = new Timer(_ => UpdateInBackground(), null, Timeout.Infinite, Timeout.Infinite);
		this.chartPath = chartPath;
		this.songTitle = Path.GetFileNameWithoutExtension(chartPath);
		this.donPath = donPath;
		this.kaPath = kaPath;
		this.clapPath = Path.Combine(Path.GetDirectoryName(donPath) ?? "", "clap.ogg");
		this.createSound = createSound;
		hitSounds = availableHitSounds ?? [];
		PrepareSelectedChart();
		PrepareSongStream();
	}

	internal SettingsDrumPreview(SettingsDrumSongDeck songDeck, string donPath, string kaPath, Func<string, ESoundGroup, ISettingsPreviewSound> createSound, bool backgroundUpdates = false) {
		if (backgroundUpdates) updateTimer = new Timer(_ => UpdateInBackground(), null, Timeout.Infinite, Timeout.Infinite);
		this.songDeck = songDeck;
		chartPath = songDeck.Current.ChartPath;
		songTitle = songDeck.Current.Title;
		this.donPath = donPath;
		this.kaPath = kaPath;
		this.clapPath = Path.Combine(Path.GetDirectoryName(donPath) ?? "", "clap.ogg");
		this.createSound = createSound;
		PrepareFirstWorkingSong();
	}

	public bool IsPlaying { get => isPlaying; private set => isPlaying = value; }
	public bool IsPaused => paused;
	public string[] SongChoices => songDeck?.ChoiceLabels ?? [];
	public int SelectedSongIndex => songDeck?.CurrentIndex ?? 0;
	public int SongChoiceCount => songDeck?.ChoiceLabels.Length ?? 0;
	public string Status { get; private set; } = "Stopped";
	public string SongDetails { get; private set; } = "";
	public string Hit { get; private set; } = "";
	public double HitAgeMs => double.IsNegativeInfinity(lastHitMs) ? -1 : Math.Max(0, positionMs - lastHitMs);
	public int HitBrightness {
		get {
			if (HitAgeMs < 0) return 0;
			int brightness = 8 - (int)Math.Floor(HitAgeMs / 20.0);
			return Math.Clamp(brightness, 0, 8);
		}
	}
	public bool SimpleMode => OpenTaiko.ConfigIni.SimpleMode;
	public long DurationMs { get; private set; }
	public long ElapsedMs => Math.Clamp(positionMs, 0, DurationMs);
	public long RemainingMs => Math.Max(0, DurationMs - ElapsedMs);
	public double Progress => DurationMs > 0 ? (double)ElapsedMs / DurationMs : 0;
	public float[] RhythmProfile { get; private set; } = [];
	public double RhythmProgress {
		get {
			long span = DurationMs > 0 ? DurationMs : rhythmSpanMs;
			return span > 0 ? Math.Clamp((double)ElapsedMs / span, 0, 1) : 0;
		}
	}
	public string[] DrumModes => ["Taiko", "Konga"];
	public string[] HitSoundChoices => hitSounds.Select(entry => entry.Name).ToArray();
	public int SelectedHitSoundIndex => selectedHitSoundIndex;
	public int SelectedDrumModeIndex => (int)drumMode;
	public bool IsKongaPreview => drumMode == SettingsDrumPreviewMode.Konga;

	[MethodImpl(MethodImplOptions.Synchronized)]
	internal void SetUnavailable(string message) {
		Stop();
		Status = "Preview unavailable: " + message;
	}

	internal static float[] CreateRhythmProfile(IReadOnlyList<SettingsDrumCue> cues, long durationMs, int binCount = 48) {
		if (durationMs <= 0 || binCount <= 0) return [];
		var counts = new int[binCount];
		foreach (SettingsDrumCue cue in cues) {
			if (cue.TimeMs < 0) continue;
			int bin = Math.Clamp((int)(cue.TimeMs / durationMs * binCount), 0, binCount - 1);
			counts[bin]++;
		}
		int busiestBin = counts.Max();
		return busiestBin == 0 ? new float[binCount] : counts.Select(count => (float)count / busiestBin).ToArray();
	}

	// The player has not chosen a song yet: one with a broken chart or audio must not make the test unavailable while
	// others work. A few are tried; when none works, the first one stays with its error.
	private const int MaximumSongsToTry = 10;

	private void PrepareFirstWorkingSong() {
		if (PrepareSelectedChart() && PrepareSongStream() || songDeck == null) return;
		int first = songDeck.CurrentIndex;
		for (int tried = 1; tried < Math.Min(MaximumSongsToTry, SongChoiceCount); tried++) {
			UseSong(songDeck.Select((first + tried) % SongChoiceCount));
			if (PrepareSelectedChart() && PrepareSongStream()) return;
		}
		UseSong(songDeck.Select(first));
		if (PrepareSelectedChart()) PrepareSongStream();
	}

	private void UseSong(SettingsDrumSong selected) {
		ReleaseSounds(clearChart: true, releaseSong: true);
		chartPath = selected.ChartPath;
		songTitle = selected.Title;
	}

	private bool PrepareSelectedChart() {
		if (chartPath == "") {
			Status = "Preview unavailable: no song with an Oni chart was found.";
			return false;
		}
		try {
			SettingsDrumChart chart = SettingsDrumChart.Load(chartPath, drumMode);
			if (!drumModeManuallySelected && chart.ChartMode.HasValue)
				drumMode = chart.ChartMode.Value;
			if (drumMode == SettingsDrumPreviewMode.Konga)
				chart = SettingsDrumChart.Load(chartPath, drumMode);
			if (chart.Cues.Length == 0) throw new InvalidDataException("Chart has no playable cues.");
			cues = chart.Cues;
			chartAudioPath = chart.AudioPath;
			rhythmSpanMs = Math.Max(1, (long)Math.Ceiling(cues[^1].TimeMs));
			SongDetails = $"{songTitle} - {chart.Difficulty} {chart.Level}";
			RhythmProfile = CreateRhythmProfile(cues, rhythmSpanMs);
			chartPrepared = true;
			Status = "Ready";
			return true;
		} catch (Exception exception) {
			chartPrepared = false;
			cues = [];
			RhythmProfile = [];
			SongDetails = $"{songTitle} - Oni";
			Status = "Preview unavailable: " + exception.Message;
			return false;
		}
	}

	private bool PrepareSongStream() {
		if (!chartPrepared) return false;
		if (song != null && DurationMs > 0) return true;
		try {
			if (!File.Exists(chartAudioPath)) throw new FileNotFoundException("Chart audio is missing.", chartAudioPath);
			song = createSound(chartAudioPath, ESoundGroup.SongPlayback);
			DurationMs = song.DurationMs;
			if (DurationMs <= 0) throw new InvalidDataException("Song duration is unavailable.");
			RhythmProfile = CreateRhythmProfile(cues, DurationMs);
			Status = "Ready";
			return true;
		} catch (Exception exception) {
			try { song?.Dispose(); } catch { }
			song = null;
			DurationMs = 0;
			Status = "Preview unavailable: " + exception.Message;
			return false;
		}
	}

	[MethodImpl(MethodImplOptions.Synchronized)]
	public bool Start() {
		if (disposed) { Status = "Disposed"; return false; }
		if (IsPlaying) return true;
		if (!chartPrepared && !PrepareSelectedChart()) return false;
		try {
			if (!File.Exists(donPath)) throw new FileNotFoundException("Don sound is missing.", donPath);
			if (!File.Exists(kaPath)) throw new FileNotFoundException("Ka sound is missing.", kaPath);
			if (!File.Exists(chartAudioPath)) throw new FileNotFoundException("Chart audio is missing.", chartAudioPath);
			if (!PrepareSongStream() || song == null) throw new InvalidOperationException(Status);
			for (int index = 0; index < VoicesPerHit; index++) {
				dons[index] = createSound(donPath, ESoundGroup.SoundEffect);
				kas[index] = createSound(kaPath, ESoundGroup.SoundEffect);
				if (File.Exists(clapPath))
					claps[index] = createSound(clapPath, ESoundGroup.SoundEffect);
			}
			song.Play();
			songStarted = true;
			paused = false;
			IsPlaying = true;
			Status = "Playing";
			updateTimer?.Change(0, 5);
			return true;
		} catch (Exception exception) {
			ReleaseSounds(clearChart: false, releaseSong: true);
			Status = "Preview unavailable: " + exception.Message;
			return false;
		}
	}

	[MethodImpl(MethodImplOptions.Synchronized)]
	public bool SelectHitSound(int index) {
		if (index < 0 || index >= hitSounds.Length) return false;
		var entry = hitSounds[index];
		if (!SelectHitSounds(entry.Don, entry.Ka, entry.Clap)) return false;
		selectedHitSoundIndex = index;
		return true;
	}

	[MethodImpl(MethodImplOptions.Synchronized)]
	internal bool SelectHitSounds(string newDonPath, string newKaPath, string newClapPath) {
		if (disposed) return false;
		var newDons = new ISettingsPreviewSound?[VoicesPerHit];
		var newKas = new ISettingsPreviewSound?[VoicesPerHit];
		var newClaps = new ISettingsPreviewSound?[VoicesPerHit];
		try {
			if (!File.Exists(newDonPath)) throw new FileNotFoundException("Don sound is missing.", newDonPath);
			if (!File.Exists(newKaPath)) throw new FileNotFoundException("Ka sound is missing.", newKaPath);
			if (songStarted) {
				for (int index = 0; index < VoicesPerHit; index++) {
					newDons[index] = createSound(newDonPath, ESoundGroup.SoundEffect);
					newKas[index] = createSound(newKaPath, ESoundGroup.SoundEffect);
					if (File.Exists(newClapPath)) newClaps[index] = createSound(newClapPath, ESoundGroup.SoundEffect);
				}
				for (int index = 0; index < VoicesPerHit; index++) {
					try { dons[index]?.Dispose(); } catch { }
					try { kas[index]?.Dispose(); } catch { }
					try { claps[index]?.Dispose(); } catch { }
					dons[index] = newDons[index];
					kas[index] = newKas[index];
					claps[index] = newClaps[index];
				}
			}
			donPath = newDonPath;
			kaPath = newKaPath;
			clapPath = newClapPath;
			Status = IsPaused ? "Paused" : IsPlaying ? "Playing" : chartPrepared ? "Ready" : "Stopped";
			return true;
		} catch (Exception exception) {
			foreach (var sound in newDons.Concat(newKas).Concat(newClaps)) {
				try { sound?.Dispose(); } catch { }
			}
			Status = "Preview unavailable: " + exception.Message;
			return false;
		}
	}

	[MethodImpl(MethodImplOptions.Synchronized)]
	internal bool RefreshSongDeck(SettingsDrumSongDeck? updated) {
		if (disposed) return false;
		if (updated == null) {   // no song is left
			if (songDeck == null || IsPlaying || IsPaused) return false;
			songDeck = null;
			UseSong(new SettingsDrumSong("", "", 0));
			PrepareSelectedChart();
			SongDetails = "";
			return true;
		}
		if (songDeck != null && (IsPlaying || IsPaused || (song != null && File.Exists(chartPath)))) {
			songDeck = updated.WithCurrent(songDeck.Current);
		} else {
			songDeck = updated;
			UseSong(updated.Current);
			PrepareFirstWorkingSong();
		}
		return true;
	}

	[MethodImpl(MethodImplOptions.Synchronized)]
	public bool SelectSong(int index) {
		if (disposed) { Status = "Disposed"; return false; }
		if (songDeck == null) { Status = "Song selection is unavailable."; return false; }
		int selectedIndex = Math.Clamp(index, 0, songDeck.ChoiceLabels.Length - 1);
		if (selectedIndex == songDeck.CurrentIndex) return true;
		bool wasPlaying = IsPlaying;
		bool wasPaused = paused;
		UseSong(songDeck.Select(selectedIndex));
		if (!PrepareSelectedChart() || !PrepareSongStream()) return false;
		if (wasPlaying) return Start();
		paused = wasPaused;
		Status = wasPaused ? "Paused" : "Ready";
		return true;
	}

	[MethodImpl(MethodImplOptions.Synchronized)]
	public bool SelectDrumMode(int index) {
		if (disposed) return false;
		SettingsDrumPreviewMode selected = index == 1 ? SettingsDrumPreviewMode.Konga : SettingsDrumPreviewMode.Taiko;
		if (drumMode == selected) return true;

		drumMode = selected;
		drumModeManuallySelected = true;

		try {
			SettingsDrumChart chart = SettingsDrumChart.Load(chartPath, drumMode);
			cues = chart.Cues;
			rhythmSpanMs = Math.Max(1, (long)Math.Ceiling(cues.Length == 0 ? rhythmSpanMs : cues[^1].TimeMs));
			RhythmProfile = CreateRhythmProfile(cues, DurationMs > 0 ? DurationMs : rhythmSpanMs);

			long current = song?.PositionMs ?? positionMs;
			nextCue = Array.FindIndex(cues, cue => cue.TimeMs >= current);
			if (nextCue < 0) nextCue = cues.Length;

			Status = IsPaused ? "Paused" : IsPlaying ? "Playing" : chartPrepared ? "Ready" : "Stopped";
			return true;
		} catch (Exception exception) {
			drumMode = drumMode == SettingsDrumPreviewMode.Konga ? SettingsDrumPreviewMode.Taiko : SettingsDrumPreviewMode.Konga;
			drumModeManuallySelected = false;
			Status = "Preview unavailable: " + exception.Message;
			return false;
		}
	}

	[MethodImpl(MethodImplOptions.Synchronized)]
	public void Pause() {
		if (!IsPlaying || song == null) return;
		try {
			positionMs = Math.Max(0, song.PositionMs);
			song.Pause();
			foreach (ISettingsPreviewSound? sound in dons) sound?.Stop();
			foreach (ISettingsPreviewSound? sound in kas) sound?.Stop();
			foreach (ISettingsPreviewSound? sound in claps) sound?.Stop();
			IsPlaying = false;
			paused = true;
			Status = "Paused";
			updateTimer?.Change(Timeout.Infinite, Timeout.Infinite);
		} catch (Exception exception) { Fail(exception); }
	}

	[MethodImpl(MethodImplOptions.Synchronized)]
	public bool Resume() {
		if (disposed) { Status = "Disposed"; return false; }
		if (IsPlaying) return true;
		if (!paused) { Status = "Preview is not paused"; return false; }
		if (song == null || !songStarted) return Start();
		try {
			song.Resume();
			paused = false;
			IsPlaying = true;
			Status = "Playing";
			updateTimer?.Change(0, 5);
			return true;
		} catch (Exception exception) { Fail(exception); return false; }
	}

	private void UpdateInBackground() {
		if (!Monitor.TryEnter(HitSoundOnArrival.Gate)) return;
		try {
			if (!Monitor.TryEnter(this)) return;
			try { Update(); } finally { Monitor.Exit(this); }
		} finally { Monitor.Exit(HitSoundOnArrival.Gate); }
	}

	[MethodImpl(MethodImplOptions.Synchronized)]
	public void Update() {
		if (!IsPlaying || song == null) return;
		try {
			if (song.Finished) {
				song.Play();
				nextCue = 0;
				positionMs = 0;
				lastHitMs = double.NegativeInfinity;
				Hit = "";
			}
			long current = song.PositionMs;
			if (current < 0) throw new InvalidOperationException("Song playback position is unavailable.");
			positionMs = current;
			while (nextCue < cues.Length && cues[nextCue].TimeMs <= current) {
				SettingsDrumCue cue = cues[nextCue++];
				if (current - cue.TimeMs > MaxCueLatenessMs) continue;
				if (cue.Kind == SettingsDrumCueKind.Bomb) continue;
				if (cue.Kind == SettingsDrumCueKind.Clap) {
					ISettingsPreviewSound? clap = claps[clapVoice++ % VoicesPerHit];
					if (clap != null) clap.Play();
					Hit = "Clap";
				} else if (cue.Kind == SettingsDrumCueKind.Po) {
					dons[donVoice++ % VoicesPerHit]!.Play();
					Hit = "Po";
				} else if (cue.Kind == SettingsDrumCueKind.Pa) {
					kas[kaVoice++ % VoicesPerHit]!.Play();
					Hit = "Pa";
				} else if (cue.Kind == SettingsDrumCueKind.DonKa) {
					dons[donVoice++ % VoicesPerHit]!.Play();
					kas[kaVoice++ % VoicesPerHit]!.Play();
					Hit = "DonKa";
				} else {
					bool isKa = cue.Kind == SettingsDrumCueKind.Ka;
					ISettingsPreviewSound sound = isKa ? kas[kaVoice++ % VoicesPerHit]! : dons[donVoice++ % VoicesPerHit]!;
					sound.Play();
					Hit = isKa ? (rightHand ? "KaRight" : "KaLeft") : (rightHand ? "DonRight" : "DonLeft");
				}
				rightHand = !rightHand;
				lastHitMs = cue.TimeMs;
			}
		} catch (Exception exception) { Fail(exception); }
	}

	[MethodImpl(MethodImplOptions.Synchronized)]
	public void Stop() {
		if (disposed) return;
		ReleaseSounds(clearChart: false, releaseSong: true);
		Status = disposed ? "Disposed" : chartPrepared ? "Ready" : "Stopped";
	}

	[MethodImpl(MethodImplOptions.Synchronized)]
	public void Dispose() {
		if (disposed) return;
		disposed = true;
		ReleaseSounds(clearChart: true, releaseSong: true);
		updateTimer?.Dispose();
		Status = "Disposed";
	}

	private void Fail(Exception exception) {
		ReleaseSounds(clearChart: false, releaseSong: true);
		Status = "Preview unavailable: " + exception.Message;
	}

	private void ReleaseSounds(bool clearChart, bool releaseSong) {
		updateTimer?.Change(Timeout.Infinite, Timeout.Infinite);
		IsPlaying = false;
		paused = false;
		songStarted = false;
		try { song?.Stop(); } catch { }
		if (releaseSong) {
			try { song?.Dispose(); } catch { }
			song = null;
			if (clearChart) DurationMs = 0;
		}
		for (int index = 0; index < VoicesPerHit; index++) {
			try { dons[index]?.Dispose(); } catch { }
			try { kas[index]?.Dispose(); } catch { }
			try { claps[index]?.Dispose(); } catch { }
			dons[index] = null;
			kas[index] = null;
			claps[index] = null;
		}
		nextCue = donVoice = kaVoice = clapVoice = 0;
		rightHand = false;
		positionMs = 0;
		lastHitMs = double.NegativeInfinity;
		Hit = "";
		if (clearChart) {
			cues = [];
			chartAudioPath = "";
			rhythmSpanMs = 0;
			chartPrepared = false;
			RhythmProfile = [];
			SongDetails = "";
		}
	}
}