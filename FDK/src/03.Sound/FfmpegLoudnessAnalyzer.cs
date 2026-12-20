using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using FFmpeg.AutoGen;

namespace FDK;

/// <summary>
/// In-process EBU R128 loudness measurement using the FFmpeg libraries that ship with the game
/// (the same ones the video decoder already loads), so no external ffmpeg or bs1770gain binary
/// is required for loudness scanning. The measurement runs the same libavfilter ebur128 filter
/// the ffmpeg CLI uses, reading the filter's per-frame metadata instead of parsing console output.
/// </summary>
public static unsafe class FfmpegLoudnessAnalyzer {
	private static readonly object ProbeLock = new();
	private static bool _available;

	/// <summary>Whether the bundled FFmpeg libraries can be loaded and provide the ebur128 filter.</summary>
	public static bool IsAvailable() {
		lock (ProbeLock) {
			if (_available) return true;   // a failure is not remembered: the library path may not be set yet
			try {
				_available = ffmpeg.avfilter_get_by_name("ebur128") != null
					&& ffmpeg.avfilter_get_by_name("abuffer") != null
					&& ffmpeg.avfilter_get_by_name("abuffersink") != null;
			} catch (Exception e) {
				Trace.TraceInformation($"{nameof(FfmpegLoudnessAnalyzer)}: the bundled FFmpeg libraries are not loadable here: {e.Message}");
			}
			return _available;
		}
	}

	/// <summary>Measures integrated loudness (LUFS) and true peak (dBFS) of an audio file.</summary>
	/// <exception cref="OperationCanceledException"><paramref name="cancelled"/> returned true.</exception>
	public static (double IntegratedLufs, double TruePeakDbfs) Measure(string audioPath, Func<bool>? cancelled = null) {
		AVFormatContext* format = null;
		AVCodecContext* decoder = null;
		AVFilterGraph* graph = null;
		AVFrame* decoded = ffmpeg.av_frame_alloc();
		AVFrame* filtered = ffmpeg.av_frame_alloc();
		AVPacket* packet = ffmpeg.av_packet_alloc();
		if (decoded == null || filtered == null || packet == null)
			throw new OutOfMemoryException("Could not allocate FFmpeg buffers.");
		try {
			Check(ffmpeg.avformat_open_input(&format, audioPath, null, null), "open the audio file");
			Check(ffmpeg.avformat_find_stream_info(format, null), "read the stream info");
			AVCodec* codec = null;
			int streamIndex = Check(ffmpeg.av_find_best_stream(format, AVMediaType.AVMEDIA_TYPE_AUDIO, -1, -1, &codec, 0), "find an audio stream");
			AVStream* stream = format->streams[streamIndex];

			decoder = ffmpeg.avcodec_alloc_context3(codec);
			if (decoder == null) Check(ffmpeg.AVERROR(ffmpeg.ENOMEM), "allocate the decoder");
			Check(ffmpeg.avcodec_parameters_to_context(decoder, stream->codecpar), "copy the decoder parameters");
			Check(ffmpeg.avcodec_open2(decoder, codec, null), "open the decoder");
			if (decoder->ch_layout.order == AVChannelOrder.AV_CHANNEL_ORDER_UNSPEC)
				ffmpeg.av_channel_layout_default(&decoder->ch_layout, decoder->ch_layout.nb_channels);

			AVFilterContext* source, sink;
			graph = BuildGraph(decoder, stream->time_base, &source, &sink);

			double integrated = double.NaN;
			double truePeakLinear = 0;

			while (ffmpeg.av_read_frame(format, packet) >= 0) {
				if (cancelled?.Invoke() == true) throw new OperationCanceledException();
				if (packet->stream_index == streamIndex) {
					int sent = ffmpeg.avcodec_send_packet(decoder, packet);
					if (sent != ffmpeg.AVERROR_INVALIDDATA) Check(sent, "send audio to the decoder");   // a damaged packet is left out
					DecodePending(decoder, source, sink, decoded, filtered, ref integrated, ref truePeakLinear);
				}
				ffmpeg.av_packet_unref(packet);
			}
			Check(ffmpeg.avcodec_send_packet(decoder, null), "flush the decoder");
			DecodePending(decoder, source, sink, decoded, filtered, ref integrated, ref truePeakLinear);
			Check(ffmpeg.av_buffersrc_add_frame(source, null), "flush the loudness filter");
			DrainSink(sink, filtered, ref integrated, ref truePeakLinear);

			if (!double.IsFinite(integrated))
				throw new InvalidOperationException("The ebur128 filter reported no loudness measurement (the file may be too short or silent).");
			double truePeakDbfs = truePeakLinear > 0 ? 20 * Math.Log10(truePeakLinear) : -99.0;
			return (integrated, truePeakDbfs);
		} finally {
			ffmpeg.av_packet_free(&packet);
			ffmpeg.av_frame_free(&decoded);
			ffmpeg.av_frame_free(&filtered);
			ffmpeg.avfilter_graph_free(&graph);
			if (decoder != null) ffmpeg.avcodec_free_context(&decoder);
			if (format != null) ffmpeg.avformat_close_input(&format);
		}
	}

	private static void DecodePending(AVCodecContext* decoder, AVFilterContext* source, AVFilterContext* sink,
		AVFrame* decoded, AVFrame* filtered, ref double integrated, ref double truePeakLinear) {
		while (true) {
			int ret = ffmpeg.avcodec_receive_frame(decoder, decoded);
			if (ret == ffmpeg.AVERROR(ffmpeg.EAGAIN) || ret == ffmpeg.AVERROR_EOF || ret == ffmpeg.AVERROR_INVALIDDATA) return;
			Check(ret, "decode audio");
			Check(ffmpeg.av_buffersrc_add_frame(source, decoded), "feed the loudness filter");
			ffmpeg.av_frame_unref(decoded);
			DrainSink(sink, filtered, ref integrated, ref truePeakLinear);
		}
	}

	private static void DrainSink(AVFilterContext* sink, AVFrame* filtered, ref double integrated, ref double truePeakLinear) {
		while (true) {
			int ret = ffmpeg.av_buffersink_get_frame(sink, filtered);
			if (ret == ffmpeg.AVERROR(ffmpeg.EAGAIN) || ret == ffmpeg.AVERROR_EOF) return;
			Check(ret, "read a filtered frame");
			ReadFrameMetadata(filtered, ref integrated, ref truePeakLinear);
			ffmpeg.av_frame_unref(filtered);
		}
	}

	// abuffer -> ebur128=peak=true:metadata=1 -> abuffersink; format conversion is auto-inserted.
	private static AVFilterGraph* BuildGraph(AVCodecContext* decoder, AVRational timeBase, AVFilterContext** source, AVFilterContext** sink) {
		AVFilterGraph* graph = ffmpeg.avfilter_graph_alloc();
		if (graph == null) Check(ffmpeg.AVERROR(ffmpeg.ENOMEM), "allocate the filter graph");
		graph->nb_threads = 1;   // it would start one per CPU core, for a filter that uses only one
		try {
			AVFilter* abuffer = ffmpeg.avfilter_get_by_name("abuffer");
			if (abuffer == null) Check(ffmpeg.AVERROR_FILTER_NOT_FOUND, "find the abuffer filter");
			AVFilterContext* sourceContext = ffmpeg.avfilter_graph_alloc_filter(graph, abuffer, "src");
			if (sourceContext == null) Check(ffmpeg.AVERROR(ffmpeg.ENOMEM), "allocate the abuffer filter");
			AVBufferSrcParameters* sourceParameters = ffmpeg.av_buffersrc_parameters_alloc();
			if (sourceParameters == null) Check(ffmpeg.AVERROR(ffmpeg.ENOMEM), "allocate the abuffer parameters");
			try {
				sourceParameters->format = (int)decoder->sample_fmt;
				sourceParameters->time_base = timeBase;
				sourceParameters->sample_rate = decoder->sample_rate;
				Check(ffmpeg.av_channel_layout_copy(&sourceParameters->ch_layout, &decoder->ch_layout), "copy the channel layout");
				Check(ffmpeg.av_buffersrc_parameters_set(sourceContext, sourceParameters), "set the abuffer parameters");
				Check(ffmpeg.avfilter_init_str(sourceContext, null), "initialize the abuffer filter");
			} finally {
				ffmpeg.av_free(sourceParameters);
			}

			AVFilterContext* ebur128Context = null, sinkContext = null;
			AVFilter* ebur128 = ffmpeg.avfilter_get_by_name("ebur128");
			if (ebur128 == null) Check(ffmpeg.AVERROR_FILTER_NOT_FOUND, "find the ebur128 filter");
			Check(ffmpeg.avfilter_graph_create_filter(&ebur128Context, ebur128, "loudness", "peak=true:metadata=1", null, graph), "create the ebur128 filter");
			AVFilter* abuffersink = ffmpeg.avfilter_get_by_name("abuffersink");
			if (abuffersink == null) Check(ffmpeg.AVERROR_FILTER_NOT_FOUND, "find the abuffersink filter");
			Check(ffmpeg.avfilter_graph_create_filter(&sinkContext, abuffersink, "sink", null, null, graph), "create the abuffersink filter");

			Check(ffmpeg.avfilter_link(sourceContext, 0, ebur128Context, 0), "link the loudness filter");
			Check(ffmpeg.avfilter_link(ebur128Context, 0, sinkContext, 0), "link the sink");
			Check(ffmpeg.avfilter_graph_config(graph, null), "configure the filter graph");

			*source = sourceContext;
			*sink = sinkContext;
			AVFilterGraph* configured = graph;
			graph = null;   // ownership transferred to the caller
			return configured;
		} finally {
			ffmpeg.avfilter_graph_free(&graph);
		}
	}

	// The ebur128 filter stamps cumulative values on each frame at 100 ms block boundaries:
	// lavfi.r128.I in LUFS, lavfi.r128.<mode>_peaks_ch%d as linear amplitudes (FFmpeg 5.1
	// libavfilter/f_ebur128.c). The last stamped frame carries the final measurement.
	// <mode> is "true", except in builds where <stdbool.h> defines `true` (Apple clang): the
	// filter's stringify macro then spells it "1". Only true-peak mode is enabled, so every
	// "_peaks_ch" key is a true peak.
	private static void ReadFrameMetadata(AVFrame* frame, ref double integrated, ref double truePeakLinear) {
		AVDictionaryEntry* entry = ffmpeg.av_dict_get(frame->metadata, "lavfi.r128.I", null, 0);
		if (entry != null &&
			double.TryParse(Marshal.PtrToStringAnsi((IntPtr)entry->value), NumberStyles.Float, CultureInfo.InvariantCulture, out double i))
			integrated = i;

		entry = null;
		while ((entry = ffmpeg.av_dict_get(frame->metadata, "lavfi.r128.", entry, ffmpeg.AV_DICT_IGNORE_SUFFIX)) != null) {
			if (Marshal.PtrToStringAnsi((IntPtr)entry->key) is { } key && key.Contains("_peaks_ch", StringComparison.Ordinal) &&
				double.TryParse(Marshal.PtrToStringAnsi((IntPtr)entry->value), NumberStyles.Float, CultureInfo.InvariantCulture, out double peak))
				truePeakLinear = Math.Max(truePeakLinear, Math.Abs(peak));
		}
	}

	private static int Check(int error, string what) {
		if (error < 0) {
			byte* buffer = stackalloc byte[1024];
			ffmpeg.av_strerror(error, buffer, 1024);
			throw new InvalidOperationException($"Could not {what}: {Marshal.PtrToStringAnsi((IntPtr)buffer)} ({error})");
		}
		return error;
	}
}
