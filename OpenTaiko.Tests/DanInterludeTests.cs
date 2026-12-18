using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using FDK;
using FFmpeg.AutoGen;
using OpenTaiko;
using Xunit;

namespace OpenTaiko.Tests;

// #NEXTSONG field 10: a video before that song's door, as a gap of its length with a chip at its start
[Collection("tja")]
public class DanInterludeTests : IDisposable, IClassFixture<OpenTaikoTests.TjaFixture> {
	private readonly string dir = Path.Combine(Path.GetTempPath(), "optk-interlude-" + Guid.NewGuid().ToString("N"));

	public DanInterludeTests(OpenTaikoTests.TjaFixture _) {
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);   // #NEXTSONG's file lookup reads Shift_JIS
		Directory.CreateDirectory(dir);
	}

	public void Dispose() => Directory.Delete(dir, true);

	// a clip made with the ffmpeg CLI and the game's FFmpeg libraries loaded; null where either is missing
	private string? MakeClip(string name, string args) {
		string libs = Path.Combine(AppContext.BaseDirectory, "FFmpeg", "win-x64");
		if (!OperatingSystem.IsWindows() || !Directory.Exists(libs)) return null;
		string clip = Path.Combine(dir, name);
		try {
			var p = Process.Start(new ProcessStartInfo("ffmpeg", $"-y -v error {args} \"{clip}\"") {
				UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true });
			if (p == null) return null;
			p.WaitForExit(60000);
			if (p.ExitCode != 0 || !File.Exists(clip)) return null;
		} catch (Exception) {
			return null;   // no ffmpeg CLI on this machine
		}
		FFmpeg.AutoGen.ffmpeg.RootPath = libs + Path.DirectorySeparatorChar;
		return clip;
	}

	private string? FourSecondClip() => this.MakeClip("boss.mp4",
		"-f lavfi -i testsrc=size=64x64:rate=30 -f lavfi -i sine=frequency=997:sample_rate=48000 -t 4 -c:v libx264 -pix_fmt yuv420p -c:a aac -ac 2 -shortest");

	// the second song's #NEXTSONG carries `video` in field 10
	private CTja Load(string video) {
		string path = Path.Combine(dir, "dan.tja");
		File.WriteAllText(path, "TITLE:Dan\nBPM:120\n\nCOURSE:Dan\nLEVEL:10\n\n#START\n"
			+ "#NEXTSONG One,,,one.ogg,300,120,10,3\n1000,\n"
			+ $"#NEXTSONG Two,,,two.ogg,300,120,10,3,false,{video}\n1000,\n#END\n");
		return new CTja(path, CTja.ETjaCompat.OOS, Difficulty.Dan, 0, loadChart: false);
	}

	private static double DoorMs(CTja tja, int song) => tja.listChip.First(c => c.nChannelNo == 0x9B && c.nIntValue_InternalNumber == song).dbSoundTimems;

	[Fact]
	public void Video_AddsItsChipAndAGapOfItsLengthBeforeTheDoor() {
		if (this.FourSecondClip() == null) return;
		var plain = this.Load("");
		var withVideo = this.Load("boss.mp4");
		try {
			var interlude = withVideo.listChip.Single(c => c.nChannelNo == 0xE5);
			Assert.Equal(1, interlude.nIntValue_InternalNumber);   // checked as the second song's door is
			Assert.NotNull(interlude.danInterlude);
			Assert.Equal(4000, interlude.danInterlude!.MsLength, tolerance: 50.0);
			// the door comes after the video; the first song is untouched
			Assert.Equal(interlude.dbSoundTimems + interlude.danInterlude.MsLength, DoorMs(withVideo, 1), tolerance: 1.0);
			Assert.Equal(DoorMs(plain, 0), DoorMs(withVideo, 0), tolerance: 1.0);
			Assert.Equal(DoorMs(plain, 1) + interlude.danInterlude.MsLength, DoorMs(withVideo, 1), tolerance: 1.0);
		} finally {
			plain.DeActivate();
			withVideo.DeActivate();
		}
	}

	[Fact]
	public void NoVideo_LeavesTheChartAsItWas() {
		var tja = this.Load("");
		try {
			Assert.DoesNotContain(tja.listChip, c => c.nChannelNo == 0xE5);
		} finally {
			tja.DeActivate();
		}
	}

	[Fact]
	public void MissingVideo_AddsNoGap() {
		var plain = this.Load("");
		var missing = this.Load("nothere.mp4");
		try {
			Assert.DoesNotContain(missing.listChip, c => c.nChannelNo == 0xE5);
			Assert.Equal(DoorMs(plain, 1), DoorMs(missing, 1), tolerance: 1.0);
		} finally {
			plain.DeActivate();
			missing.DeActivate();
		}
	}

	// WebM has no frame count: the length comes from the container
	[Fact]
	public void ProbeDuration_ReadsAWebmWithAlpha() {
		string? clip = this.MakeClip("alpha.webm",
			"-f lavfi -i color=c=red@0.5:size=64x64:rate=25,format=yuva420p -t 3 -c:v libvpx-vp9 -pix_fmt yuva420p -auto-alt-ref 0");
		if (clip == null) return;
		Assert.Equal(3.0, CVideoDecoder.ProbeDuration(clip), tolerance: 0.1);
	}

	// the stream says yuv420p, libvpx outputs yuva420p: the converter follows the frame, keeping the alpha
	[Fact]
	public unsafe void FrameConverter_KeepsTheAlphaLibvpxDecodes() {
		string? clip = this.MakeClip("half.webm",
			"-f lavfi -i color=c=red@0.5:size=64x64:rate=25,format=yuva420p -t 1 -c:v libvpx-vp9 -pix_fmt yuva420p -auto-alt-ref 0");
		if (clip == null) return;
		AVFormatContext* format = null;
		AVCodecContext* codec = null;
		AVPacket* packet = ffmpeg.av_packet_alloc();
		AVFrame* frame = ffmpeg.av_frame_alloc();
		IntPtr rgba = IntPtr.Zero;
		CFrameConverter? conv = null;
		try {
			Assert.Equal(0, ffmpeg.avformat_open_input(&format, clip, null, null));
			Assert.True(ffmpeg.avformat_find_stream_info(format, null) >= 0);
			AVStream* stream = format->streams[0];
			codec = ffmpeg.avcodec_alloc_context3(ffmpeg.avcodec_find_decoder_by_name("libvpx-vp9"));
			ffmpeg.avcodec_parameters_to_context(codec, stream->codecpar);
			Assert.Equal(0, ffmpeg.avcodec_open2(codec, codec->codec, null));
			conv = new CFrameConverter(new System.Drawing.Size(64, 64), codec->pix_fmt);
			bool got = false;
			while (!got && ffmpeg.av_read_frame(format, packet) >= 0) {
				ffmpeg.avcodec_send_packet(codec, packet);
				ffmpeg.av_packet_unref(packet);
				got = ffmpeg.avcodec_receive_frame(codec, frame) == 0;
			}
			Assert.True(got);
			rgba = System.Runtime.InteropServices.Marshal.AllocHGlobal(conv.BufferSize);
			conv.Convert(frame, rgba);
			byte alpha = ((byte*)rgba)[3];
			Assert.InRange(alpha, 100, 155);
		} finally {
			conv?.Dispose();
			if (rgba != IntPtr.Zero) System.Runtime.InteropServices.Marshal.FreeHGlobal(rgba);
			ffmpeg.av_frame_free(&frame);
			ffmpeg.av_packet_free(&packet);
			if (codec != null) ffmpeg.avcodec_free_context(&codec);
			if (format != null) ffmpeg.avformat_close_input(&format);
		}
	}
}
