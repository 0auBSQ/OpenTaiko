using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenTaiko;

internal sealed record PipeWireSink(string Name, string Description);

internal sealed record PipeWireCapabilities(int[] Rates, int[] Quantums, int GraphRate, PipeWireSink[] Sinks) {
	internal int[] StreamFrames(int streamRate) {
		if (GraphRate <= 0 || streamRate <= 0) return [];
		return Quantums.Select(quantum => ((long)quantum * streamRate + GraphRate / 2) / GraphRate)
			.Where(frames => frames is >= 1 and <= 65536)
			.Select(frames => (int)frames).Distinct().ToArray();
	}

	internal static PipeWireCapabilities Query(string? target = null) {
		if (!OperatingSystem.IsLinux()) return new([], [], 0, []);
		try {
			using var process = new Process {
				StartInfo = new ProcessStartInfo("pw-dump") {
					UseShellExecute = false,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					CreateNoWindow = true,
				}
			};
			if (!process.Start()) return new([], [], 0, []);
			var output = process.StandardOutput.ReadToEndAsync();
			var errors = process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(2000)) {
				process.Kill(entireProcessTree: true);
				process.WaitForExit();
				return new([], [], 0, []);
			}
			if (process.ExitCode != 0) return new([], [], 0, []);
			_ = errors.GetAwaiter().GetResult();
			return Parse(output.GetAwaiter().GetResult(), System.IO.File.ReadAllText, target);
		} catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException or JsonException) {
			return new([], [], 0, []);
		}
	}

	internal static PipeWireCapabilities Parse(string dump, Func<string, string> readFile, string? target = null) {
		using var document = JsonDocument.Parse(dump);
		string? sinkName = null;
		int minimum = 0, maximum = 0, forced = 0, graphRate = 0, forcedRate = 0;
		foreach (var entry in document.RootElement.EnumerateArray()) {
			if (!entry.TryGetProperty("props", out var props) || !props.TryGetProperty("metadata.name", out var name) ||
				!entry.TryGetProperty("metadata", out var metadata) || metadata.ValueKind != JsonValueKind.Array) continue;
			foreach (var item in metadata.EnumerateArray()) {
				if (!item.TryGetProperty("key", out var keyElement) || !item.TryGetProperty("value", out var value)) continue;
				string? key = keyElement.GetString();
				if (name.GetString() == "default" && key == "default.audio.sink" && value.ValueKind == JsonValueKind.Object && value.TryGetProperty("name", out var sink))
					sinkName = sink.GetString();
				if (name.GetString() != "settings" || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int number)) continue;
				switch (key) {
					case "clock.rate": graphRate = number; break;
					case "clock.force-rate": forcedRate = number; break;
					case "clock.min-quantum": minimum = number; break;
					case "clock.max-quantum": maximum = number; break;
					case "clock.force-quantum": forced = number; break;
				}
			}
		}
		var sinks = new List<PipeWireSink>();
		foreach (var entry in document.RootElement.EnumerateArray()) {
			if (!entry.TryGetProperty("info", out var info) || !info.TryGetProperty("props", out var props) ||
				!props.TryGetProperty("media.class", out var mediaClass) || mediaClass.GetString() != "Audio/Sink" ||
				!props.TryGetProperty("node.name", out var name) || name.ValueKind != JsonValueKind.String) continue;
			string? nodeName = name.GetString();
			if (string.IsNullOrEmpty(nodeName)) continue;
			string description = props.TryGetProperty("node.description", out var descriptionValue) && descriptionValue.ValueKind == JsonValueKind.String
				? descriptionValue.GetString() ?? nodeName : nodeName;
			sinks.Add(new(nodeName, description));
		}
		if (!string.IsNullOrEmpty(target)) sinkName = target;
		int[] rates = [];
		if (sinkName != null) {
			foreach (var entry in document.RootElement.EnumerateArray()) {
				if (!entry.TryGetProperty("info", out var info) || !info.TryGetProperty("props", out var props) ||
					!props.TryGetProperty("node.name", out var nodeName) || nodeName.GetString() != sinkName ||
					!props.TryGetProperty("device.api", out var api) || api.GetString() != "alsa" ||
					!props.TryGetProperty("alsa.card", out var card) || !props.TryGetProperty("alsa.device", out var device) ||
					!card.TryGetInt32(out int cardNumber) || !device.TryGetInt32(out int deviceNumber) || cardNumber < 0 || deviceNumber < 0) continue;
				try { rates = ParseUsbPlaybackRates(readFile($"/proc/asound/card{cardNumber}/stream{deviceNumber}")); }
				catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
				break;
			}
		}
		var quantums = new List<int>();
		if (minimum > 0 && maximum >= minimum && maximum <= 65536) {
			if (forced >= minimum && forced <= maximum) quantums.Add(forced);
			else if (forced == 0)
				for (int quantum = 1; quantum <= maximum; quantum *= 2)
					if (quantum >= minimum) quantums.Add(quantum);
		}
		return new(rates, quantums.ToArray(), forcedRate > 0 ? forcedRate : graphRate, sinks.OrderBy(sink => sink.Description, StringComparer.CurrentCulture).ToArray());
	}

	internal static int[] ParseUsbPlaybackRates(string descriptor) {
		var rates = new SortedSet<int>();
		bool playback = false, stereo = false, pcm = false;
		foreach (string rawLine in descriptor.Split('\n')) {
			string line = rawLine.Trim();
			if (line == "Playback:") { playback = true; continue; }
			if (line == "Capture:") { playback = false; continue; }
			if (!playback) continue;
			if (line.StartsWith("Altset ", StringComparison.Ordinal)) { stereo = false; pcm = false; }
			if (line.StartsWith("Format:", StringComparison.Ordinal)) {
				string format = line[7..].Trim();
				pcm = Regex.IsMatch(format, @"^(?:[SU](?:8|16|20|24|24_3|32)(?:_?(?:LE|BE))?|FLOAT(?:64)?_(?:LE|BE))$");
			}
			if (line.StartsWith("Channels:", StringComparison.Ordinal)) stereo = int.TryParse(line[9..].Trim(), out int channels) && channels >= 2;
			if (!pcm || !stereo || !line.StartsWith("Rates:", StringComparison.Ordinal)) continue;
			string values = line[6..].Trim();
			if (!Regex.IsMatch(values, @"^\d+(\s*,\s*\d+)*$")) continue;
			foreach (string value in values.Split(','))
				if (int.TryParse(value.Trim(), out int rate) && rate >= 8000 && rate <= 768000) rates.Add(rate);
		}
		return rates.ToArray();
	}
}