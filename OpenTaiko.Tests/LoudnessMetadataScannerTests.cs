using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using FDK;
using Xunit;

public class LoudnessMetadataScannerTests {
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
	public void BackgroundWorkersCompleteQueuedBatchAndStop() {
		if (!OperatingSystem.IsLinux()) return;
		string directory = Path.Combine(Path.GetTempPath(), "opentaiko-loudness-workers-" + Guid.NewGuid());
		Directory.CreateDirectory(directory);
		for (int index = 0; index < 6; index++) WriteToneWav(Path.Combine(directory, $"tone-{index}.wav"));
		try {
			LoudnessMetadataScanner.StartBackgroundScanning();
			Assert.Equal(6, LoudnessMetadataScanner.QueueDirectory(directory));
			Assert.True(SpinWait.SpinUntil(
				() => Directory.GetFiles(directory, "*.bs1770gain.xml").Length == 6,
				TimeSpan.FromSeconds(30)), "Background scanner did not finish the queued batch.");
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
	public void LinuxFfmpegScanCreatesMetadataForAudioFile() {
		if (!OperatingSystem.IsLinux()) return;
		try {
			using var probe = Process.Start(new ProcessStartInfo("ffmpeg") {
				ArgumentList = { "-version" },
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false
			});
			if (probe == null || !probe.WaitForExit(5000) || probe.ExitCode != 0) return;
		} catch (System.ComponentModel.Win32Exception) {
			return;
		}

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
