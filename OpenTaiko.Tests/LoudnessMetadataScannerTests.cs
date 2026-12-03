using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using FDK;
using Xunit;

public class LoudnessMetadataScannerTests {
	static LoudnessMetadataScannerTests() {
		// Point FFmpeg.AutoGen at the repository's bundled libraries so the in-process analyzer
		// is exercised the same way the game loads them (Program.cs sets the same RootPath shape).
		string os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
		string arch = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
		for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent) {
			string candidate = Path.Combine(dir.FullName, "OpenTaiko", "FFmpeg", $"{os}-{arch}");
			if (Directory.Exists(candidate) && Directory.EnumerateFiles(candidate).Any()) {
				FFmpeg.AutoGen.ffmpeg.RootPath = candidate + Path.DirectorySeparatorChar;
				break;
			}
		}
	}

	private const string FfmpegOutput = @"
[Parsed_ebur128_0 @ 0x1234] Summary:

  Integrated loudness:
    I:         -11.1 LUFS
    Threshold: -21.4 LUFS

  Loudness range:
    LRA:         9.4 LU

  True peak:
    Peak:        1.5 dBFS
";
	[Fact]
	public void ParsesIntegratedLoudnessAndTruePeak() {
		var (integrated, truePeak) = LoudnessMetadataScanner.ParseFfmpegEbur128(FfmpegOutput);
		Assert.Equal(-11.1, integrated, 1);
		Assert.Equal(1.5, truePeak, 1);
	}

	[Theory]
	[InlineData(1, 1)]
	[InlineData(2, 1)]
	[InlineData(4, 1)]
	[InlineData(8, 2)]
	[InlineData(16, 3)]
	[InlineData(64, 3)]
	public void ScanWorkersScaleConservativelyWithCpuCount(int logicalProcessors, int expectedWorkers) {
		Assert.Equal(expectedWorkers, LoudnessMetadataScanner.CalculateWorkerCount(logicalProcessors));
	}

	[Fact]
	public void WritesSidecarConsumedByExistingMetadataLoader() {
		string directory = Path.Combine(Path.GetTempPath(), "opentaiko-loudness-" + Guid.NewGuid());
		Directory.CreateDirectory(directory);
		string audioPath = Path.Combine(directory, "track.ogg");
		string metadataPath = Path.Combine(directory, "track.bs1770gain.xml");
		try {
			File.WriteAllBytes(audioPath, Array.Empty<byte>());
			LoudnessMetadataScanner.WriteFfmpegMetadata(metadataPath, FfmpegOutput);
			LoudnessMetadata? metadata = LoudnessMetadataScanner.LoadForAudioPath(audioPath);
			Assert.True(metadata.HasValue);
			Assert.Equal(-11.1, metadata.Value.Integrated.ToDouble(), 1);
			Assert.Equal(1.5, metadata.Value.TruePeak!.Value.ToDouble(), 1);
		} finally {
			Directory.Delete(directory, recursive: true);
		}
	}

	[Fact]
	public void RejectsFfmpegOutputWithoutMeasurements() {
		Assert.Throws<FormatException>(() => LoudnessMetadataScanner.ParseFfmpegEbur128("scan failed"));
	}

	[Fact]
	public void BatchDiscoveryFindsNestedSupportedAudioOnly() {
		string directory = Path.Combine(Path.GetTempPath(), "opentaiko-loudness-batch-" + Guid.NewGuid());
		string nested = Path.Combine(directory, "album", "track");
		Directory.CreateDirectory(nested);
		try {
			string ogg = Path.Combine(nested, "song.ogg");
			string flac = Path.Combine(directory, "voice.flac");
			File.WriteAllBytes(ogg, Array.Empty<byte>());
			File.WriteAllBytes(flac, Array.Empty<byte>());
			File.WriteAllText(Path.Combine(nested, "cover.png"), "not audio");
			string[] found = LoudnessMetadataScanner.EnumerateAudioFiles(directory).OrderBy(path => path).ToArray();
			Assert.Equal(new[] { flac, ogg }.OrderBy(path => path), found);
		} finally {
			Directory.Delete(directory, recursive: true);
		}
	}

	[Fact]
	public void ScannerSelectionPrefersBuiltInThenFfmpegThenBs1770gain() {
		// The in-process scan through the bundled libraries wins everywhere.
		Assert.Equal("bundled FFmpeg libraries", LoudnessMetadataScanner.SelectScanner(true, true, false, _ => false));
		Assert.Equal("bundled FFmpeg libraries", LoudnessMetadataScanner.SelectScanner(true, false, true, _ => false));
		Assert.Equal("bundled FFmpeg libraries", LoudnessMetadataScanner.SelectScanner(true, false, false, _ => false));
		// Linux fallback: ffmpeg only.
		Assert.Equal("ffmpeg", LoudnessMetadataScanner.SelectScanner(false, true, false, exe => exe == "ffmpeg"));
		Assert.Null(LoudnessMetadataScanner.SelectScanner(false, true, false, exe => exe == "bs1770gain.exe"));
		// Windows fallback: ffmpeg preferred, then bs1770gain.
		Assert.Equal("ffmpeg", LoudnessMetadataScanner.SelectScanner(false, false, true, _ => true));
		Assert.Equal("bs1770gain.exe", LoudnessMetadataScanner.SelectScanner(false, false, true, exe => exe == "bs1770gain.exe"));
		Assert.Null(LoudnessMetadataScanner.SelectScanner(false, false, true, _ => false));
		// Other desktop platforms: bs1770gain only.
		Assert.Null(LoudnessMetadataScanner.SelectScanner(false, false, false, exe => exe == "ffmpeg"));
		Assert.Equal("bs1770gain.exe", LoudnessMetadataScanner.SelectScanner(false, false, false, exe => exe == "bs1770gain.exe"));
	}

	[Fact]
	public void BundledFfmpegLibrariesMeasureToneLoudness() {
		if (!FfmpegLoudnessAnalyzer.IsAvailable()) return;
		string directory = Path.Combine(Path.GetTempPath(), "opentaiko-builtin-scan-" + Guid.NewGuid());
		Directory.CreateDirectory(directory);
		string audioPath = Path.Combine(directory, "tone.wav");
		string metadataPath = Path.Combine(directory, "tone.bs1770gain.xml");
		try {
			WriteToneWav(audioPath);
			var (integrated, truePeak) = FfmpegLoudnessAnalyzer.Measure(audioPath);
			Assert.InRange(integrated, -16, -8);
			Assert.InRange(truePeak, -15, -7);
			LoudnessMetadataScanner.WriteMeasuredMetadata(metadataPath, integrated, truePeak);
			LoudnessMetadata? metadata = LoudnessMetadataScanner.LoadForAudioPath(audioPath);
			Assert.True(metadata.HasValue);
			Assert.Equal(integrated, metadata.Value.Integrated.ToDouble(), 1);
			Assert.Equal(truePeak, metadata.Value.TruePeak!.Value.ToDouble(), 1);
		} finally {
			Directory.Delete(directory, recursive: true);
		}
	}

	[Fact]
	public void BackgroundWorkersCompleteQueuedBatchAndStop() {
		// macOS has no ffmpeg CLI fallback: only the bundled libraries can scan there.
		bool cliFallback = (OperatingSystem.IsLinux() || OperatingSystem.IsWindows()) && IsFfmpegAvailableForTest();
		if (!FfmpegLoudnessAnalyzer.IsAvailable() && !cliFallback) return;
		string directory = Path.Combine(Path.GetTempPath(), "opentaiko-loudness-workers-" + Guid.NewGuid());
		Directory.CreateDirectory(directory);
		for (int index = 0; index < 6; index++) WriteToneWav(Path.Combine(directory, $"tone-{index}.wav"));
		try {
			LoudnessMetadataScanner.StartBackgroundScanning();
			Assert.Equal(6, LoudnessMetadataScanner.QueueDirectory(directory));
			Assert.True(SpinWait.SpinUntil(
				() => Directory.GetFiles(directory, "*.bs1770gain.xml").Length == 6,
				TimeSpan.FromSeconds(120)), "Background scanner did not finish the queued batch.");
		} finally {
			LoudnessMetadataScanner.StopBackgroundScanning(joinImmediately: true);
			Directory.Delete(directory, recursive: true);
		}
	}

	[Fact]
	public void ConfiguredRootsResolveRelativeAndAbsolutePaths() {
		string directory = Path.Combine(Path.GetTempPath(), "opentaiko-song-roots-" + Guid.NewGuid());
		Directory.CreateDirectory(directory);
		try {
			string absolute = Path.Combine(directory, "custom-songs");
			string[] roots = LoudnessMetadataScanner.GetConfiguredSongRoots($"Songs;{absolute}", directory).ToArray();
			Assert.Equal(new[] { Path.Combine(directory, "Songs"), absolute }, roots);
		} finally {
			Directory.Delete(directory, recursive: true);
		}
	}

	[Fact]
	public void RecommendedTargetUsesLibraryMedianAndSafetyCeiling() {
		string directory = Path.Combine(Path.GetTempPath(), "opentaiko-loudness-recommend-" + Guid.NewGuid());
		Directory.CreateDirectory(directory);
		try {
			WriteMetadata(directory, "loud.ogg", -6, 2);
			WriteMetadata(directory, "medium.ogg", -8, 1);
			WriteMetadata(directory, "quiet.ogg", -10, -1);
			Assert.Equal(-14, LoudnessMetadataScanner.RecommendTargetLoudness(new[] { directory }));

			string quietDirectory = Path.Combine(directory, "quiet-library");
			Directory.CreateDirectory(quietDirectory);
			WriteMetadata(quietDirectory, "very-quiet.ogg", -20, -14);
			WriteMetadata(quietDirectory, "quietest.ogg", -22, -16);
			Assert.Equal(-21, LoudnessMetadataScanner.RecommendTargetLoudness(new[] { quietDirectory }));
			Assert.Equal(-14, LoudnessMetadataScanner.RecommendTargetLoudness(new[] { Path.Combine(directory, "empty") }));
		} finally {
			Directory.Delete(directory, recursive: true);
		}
	}

	private static void WriteMetadata(string directory, string fileName, double integrated, double truePeak) {
		string audioPath = Path.Combine(directory, fileName);
		File.WriteAllBytes(audioPath, Array.Empty<byte>());
		string output = $@"
Integrated loudness:
  I: {integrated.ToString("F1", CultureInfo.InvariantCulture)} LUFS
True peak:
  Peak: {truePeak.ToString("F1", CultureInfo.InvariantCulture)} dBFS
";
		LoudnessMetadataScanner.WriteFfmpegMetadata(
			Path.Combine(directory, Path.GetFileNameWithoutExtension(fileName) + ".bs1770gain.xml"), output);
	}

	[Fact]
	public void FfmpegScanCreatesMetadataForAudioFile() {
		if (!(OperatingSystem.IsLinux() || OperatingSystem.IsWindows())) return;
		if (!IsFfmpegAvailableForTest()) return;

		string directory = Path.Combine(Path.GetTempPath(), "opentaiko-ffmpeg-scan-" + Guid.NewGuid());
		Directory.CreateDirectory(directory);
		string audioPath = Path.Combine(directory, "tone.wav");
		string metadataPath = Path.Combine(directory, "tone.bs1770gain.xml");
		try {
			WriteToneWav(audioPath);
			LoudnessMetadataScanner.ScanWithFfmpeg(audioPath, metadataPath);
			LoudnessMetadata? metadata = LoudnessMetadataScanner.LoadForAudioPath(audioPath);
			Assert.True(metadata.HasValue);
			Assert.InRange(metadata.Value.Integrated.ToDouble(), -16, -8);
			Assert.InRange(metadata.Value.TruePeak!.Value.ToDouble(), -15, -7);

			string? selectedTracks = Environment.GetEnvironmentVariable("OPENTAIKO_LOUDNESS_SCAN_FILES");
			if (!string.IsNullOrWhiteSpace(selectedTracks)) {
				foreach (string selectedPath in selectedTracks.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)) {
					if (!File.Exists(selectedPath)) continue;
					string selectedMetadata = Path.Combine(Path.GetDirectoryName(selectedPath)!, Path.GetFileNameWithoutExtension(selectedPath) + ".bs1770gain.xml");
					if (!File.Exists(selectedMetadata)) LoudnessMetadataScanner.ScanWithFfmpeg(selectedPath, selectedMetadata);
					LoudnessMetadata? selected = LoudnessMetadataScanner.LoadForAudioPath(selectedPath);
					Assert.True(selected.HasValue, $"Could not reload scanned metadata for {selectedPath}");
				}
			}
		} finally {
			Directory.Delete(directory, recursive: true);
		}
	}

	private static bool IsFfmpegAvailableForTest() {
		try {
			using var probe = Process.Start(new ProcessStartInfo("ffmpeg") {
				ArgumentList = { "-version" },
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false
			});
			return probe != null && probe.WaitForExit(5000) && probe.ExitCode == 0;
		} catch (System.ComponentModel.Win32Exception) {
			return false;
		}
	}

	private static void WriteToneWav(string path) {
		const int sampleRate = 48000;
		const short channels = 2;
		const short bitsPerSample = 16;
		const int frames = sampleRate;
		const int dataBytes = frames * channels * (bitsPerSample / 8);
		using var stream = File.Create(path);
		using var writer = new BinaryWriter(stream);
		writer.Write("RIFF"u8);
		writer.Write(36 + dataBytes);
		writer.Write("WAVEfmt "u8);
		writer.Write(16);
		writer.Write((short)1);
		writer.Write(channels);
		writer.Write(sampleRate);
		writer.Write(sampleRate * channels * bitsPerSample / 8);
		writer.Write((short)(channels * bitsPerSample / 8));
		writer.Write(bitsPerSample);
		writer.Write("data"u8);
		writer.Write(dataBytes);
		for (int frame = 0; frame < frames; frame++) {
			short sample = (short)(Math.Sin(2 * Math.PI * 440 * frame / sampleRate) * short.MaxValue * 0.25);
			writer.Write(sample);
			writer.Write(sample);
		}
	}
}
