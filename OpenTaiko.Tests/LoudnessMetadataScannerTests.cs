using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using FDK;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests;

public class LoudnessMetadataScannerTests : IDisposable {
	private readonly string directory = Directory.CreateTempSubdirectory("opentaiko-loudness-").FullName;

	static LoudnessMetadataScannerTests() {
		// the bundled libraries, as Program.cs sets them up
		string os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
		string arch = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
		for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent) {
			string candidate = Path.Combine(dir.FullName, "OpenTaiko", "FFmpeg", $"{os}-{arch}");
			if (Directory.Exists(candidate)) {
				FFmpeg.AutoGen.ffmpeg.RootPath = candidate + Path.DirectorySeparatorChar;
				if (OperatingSystem.IsLinux()) FFmpeg.AutoGen.ffmpeg.GetOrLoadLibrary = Program.LoadFFmpegLibrary;
				bundled = true;
				break;
			}
		}
	}
	private static readonly bool bundled;

	// false: this platform has no bundled libraries. With them, not being able to use them is a failure
	private static bool HasAnalyzer() {
		if (bundled) Assert.True(FfmpegLoudnessAnalyzer.IsAvailable());
		return bundled;
	}

	public void Dispose() {
		LoudnessMetadataScanner.StopBackgroundScanning(joinImmediately: true);
		LoudnessMetadataScanner.UseBundledFfmpeg = false;
		Directory.Delete(directory, recursive: true);
	}

	[Fact]
	public void MeasuringIsOffByDefaultAndTheLoudnessSettingsStayAsTheyWere() {
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		var config = new CConfigIni();
		Assert.False(config.ScanSongLoudness);
		Assert.True(config.ApplyLoudnessMetadata);
		Assert.Equal(-7.4, config.TargetLoudness);
		config.ScanSongLoudness = true;
		config.TargetLoudness = -9.5;
		string path = Path.Combine(directory, "Config.ini");
		config.tExport(path);
		var loaded = new CConfigIni();
		loaded.LoadFromFile(path);
		Assert.True(loaded.ScanSongLoudness);
		Assert.Equal(-9.5, loaded.TargetLoudness);
	}

	[Fact]
	public void WrittenMetadataIsReadBack() {
		string audio = Path.Combine(directory, "track.ogg");
		LoudnessMetadataScanner.WriteMetadata(Path.Combine(directory, "track.bs1770gain.xml"), -11.13, 1.52);
		var metadata = LoudnessMetadataScanner.LoadForAudioPath(audio);
		Assert.Equal(-11.13, metadata!.Value.Integrated.ToDouble(), 2);
		Assert.Equal(1.52, metadata.Value.TruePeak!.Value.ToDouble(), 2);
	}

	[Theory]
	[InlineData(double.NaN, 0)]
	[InlineData(double.NegativeInfinity, 0)]
	[InlineData(-70, -99)]   // silence
	[InlineData(-10, 13)]
	public void UnusableMeasurementsAreNotSaved(double integrated, double truePeak) {
		Assert.Throws<FormatException>(() => LoudnessMetadataScanner.WriteMetadata(Path.Combine(directory, "track.bs1770gain.xml"), integrated, truePeak));
		Assert.Empty(Directory.GetFiles(directory));
	}

	[Fact]
	public void MeasuresATone() {
		if (!HasAnalyzer()) return;
		string audio = Path.Combine(directory, "tone.wav");
		WriteTone(audio, 3);
		var (integrated, truePeak) = FfmpegLoudnessAnalyzer.Measure(audio);
		// a sine in both channels at a quarter of full scale: -12.04 dBFS peak, and R128 gives it nearly that in LUFS
		Assert.Equal(-12.04, truePeak, 0.1);
		Assert.InRange(integrated, -13.5, -11.5);
	}

	[Fact]
	public void ACancelledMeasurementStops() {
		if (!HasAnalyzer()) return;
		string audio = Path.Combine(directory, "tone.wav");
		WriteTone(audio, 3);
		Assert.Throws<OperationCanceledException>(() => FfmpegLoudnessAnalyzer.Measure(audio, () => true));
	}

	[Fact]
	public void RequestedSongsAreScannedInTheBackground() {
		if (!HasAnalyzer()) return;
		string[] songs = Enumerable.Range(0, 4).Select(i => Path.Combine(directory, $"tone-{i}.wav")).ToArray();
		foreach (string song in songs) WriteTone(song, 1);
		LoudnessMetadataScanner.UseBundledFfmpeg = true;
		LoudnessMetadataScanner.StartBackgroundScanning();
		foreach (string song in songs) Assert.Null(LoudnessMetadataScanner.LoadForAudioPath(song));
		Assert.True(SpinWait.SpinUntil(() => Directory.GetFiles(directory, "*.bs1770gain.xml").Length == songs.Length, TimeSpan.FromSeconds(30)));
		Assert.All(songs, song => Assert.True(LoudnessMetadataScanner.LoadForAudioPath(song).HasValue));
	}

	[Fact]
	public void AScanThatWasStoppedGoesOnAfterARestart() {
		if (!HasAnalyzer()) return;
		string[] songs = Enumerable.Range(0, 3).Select(i => Path.Combine(directory, $"long-{i}.wav")).ToArray();
		foreach (string song in songs) WriteTone(song, 60);
		LoudnessMetadataScanner.UseBundledFfmpeg = true;
		LoudnessMetadataScanner.StartBackgroundScanning();
		foreach (string song in songs) LoudnessMetadataScanner.LoadForAudioPath(song);
		for (int i = 0; i < 20; i++) {   // as when songs are started and left quickly
			LoudnessMetadataScanner.StopBackgroundScanning(joinImmediately: false);
			LoudnessMetadataScanner.StartBackgroundScanning();
			Thread.Sleep(5);
		}
		Assert.True(SpinWait.SpinUntil(() => Directory.GetFiles(directory, "*.bs1770gain.xml").Length == songs.Length, TimeSpan.FromSeconds(60)));
		LoudnessMetadataScanner.StopBackgroundScanning(joinImmediately: true);
		Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
	}

	private static void WriteTone(string path, int seconds) {
		const int rate = 48000;
		using var writer = new BinaryWriter(File.Create(path));
		writer.Write("RIFF"u8); writer.Write(36 + rate * seconds * 4); writer.Write("WAVEfmt "u8);
		writer.Write(16); writer.Write((short)1); writer.Write((short)2); writer.Write(rate); writer.Write(rate * 4); writer.Write((short)4); writer.Write((short)16);
		writer.Write("data"u8); writer.Write(rate * seconds * 4);
		for (int i = 0; i < rate * seconds; i++) {
			short sample = (short)(Math.Sin(2 * Math.PI * 1000 * i / rate) * short.MaxValue * 0.25);
			writer.Write(sample); writer.Write(sample);
		}
	}
}
