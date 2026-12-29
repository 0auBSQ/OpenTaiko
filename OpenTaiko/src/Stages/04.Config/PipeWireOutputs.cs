using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenTaiko;

/// <param name="Name">PipeWire's node name. Two devices of the same model can swap theirs.</param>
/// <param name="Port">Where the device is plugged in, and its profile; "" when PipeWire does not tell.</param>
internal sealed record PipeWireOutput(string Name, string Description, string Port);

/// <summary>The outputs PipeWire has, as <c>pw-dump</c> lists them. It runs on another thread and the game never
/// waits for it: until it is done, the list is the one of the time before.</summary>
internal static class PipeWireOutputs {
	private const int TimeoutMs = 3000;
	private static Task<PipeWireOutput[]?>? _query;

	public static PipeWireOutput[] Known { get; private set; } = [];

	public static void StartQuery() => _query ??= Task.Run(Query);

	/// <summary>How old the list may get on a screen that shows it.</summary>
	public const int RefreshMs = 2000;
	private static long _lastRefreshMs = long.MinValue;

	/// <summary>For a screen that shows the list, every frame: queries again once the list is
	/// <see cref="RefreshMs"/> old, so that outputs plugged in, unplugged or renamed meanwhile show up.</summary>
	public static void Refresh(long nowMs) {
		if (!RefreshDue(_lastRefreshMs, nowMs)) return;
		_lastRefreshMs = nowMs;
		StartQuery();
	}

	internal static bool RefreshDue(long lastMs, long nowMs) => lastMs == long.MinValue || nowMs - lastMs >= RefreshMs;

	/// <summary>True once after each query that worked. Call from the game's thread.</summary>
	public static bool TakeResult() {
		if (_query is not { IsCompleted: true }) return false;
		var outputs = _query.IsCompletedSuccessfully ? _query.Result : null;
		_query = null;
		if (outputs == null) return false;
		Known = outputs;
		return true;
	}

	private static async Task<PipeWireOutput[]?> Query() {
		try {
			using var process = Process.Start(new ProcessStartInfo("pw-dump") { RedirectStandardOutput = true, RedirectStandardError = true });
			if (process == null) return null;
			using var timeout = new CancellationTokenSource(TimeoutMs);
			try {
				_ = process.StandardError.ReadToEndAsync(timeout.Token);
				string dump = await process.StandardOutput.ReadToEndAsync(timeout.Token);
				return Parse(dump);
			} catch (OperationCanceledException) {
				process.Kill();
				throw;
			}
		} catch (Exception e) {
			Trace.TraceInformation($"The PipeWire outputs could not be listed: {e.Message}");
			return null;
		}
	}

	internal static PipeWireOutput[] Parse(string dump) {
		using var document = JsonDocument.Parse(dump);
		var ports = new Dictionary<int, string>();   // by device
		var sinks = new List<(string Name, string Description, int Device, string Profile)>();
		foreach (var entry in document.RootElement.EnumerateArray()) {
			if (!entry.TryGetProperty("info", out var info) || info.ValueKind != JsonValueKind.Object
				|| !info.TryGetProperty("props", out var props) || props.ValueKind != JsonValueKind.Object) continue;
			string Text(string key) => props.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
			switch (Text("media.class")) {
				case "Audio/Device" when entry.TryGetProperty("id", out var id):
					ports[id.GetInt32()] = Text("device.bus-path");
					break;
				case "Audio/Sink" when Text("node.name") is { Length: > 0 } name:
					int device = props.TryGetProperty("device.id", out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : -1;
					sinks.Add((name, Text("node.description") is { Length: > 0 } description ? description : name, device, Text("device.profile.name")));
					break;
			}
		}
		return sinks
			.Select(sink => new PipeWireOutput(sink.Name, sink.Description,
				ports.GetValueOrDefault(sink.Device, "") is { Length: > 0 } port ? $"{port}/{sink.Profile}" : ""))
			.OrderBy(output => output.Description, StringComparer.OrdinalIgnoreCase).ThenBy(output => output.Name, StringComparer.Ordinal)
			.ToArray();
	}

	/// <summary>Descriptions, with the USB port or a number in front where several outputs have the same one.</summary>
	internal static string[] Labels(PipeWireOutput[] outputs) {
		var labels = outputs.Select(output => {
			if (outputs.Count(other => other.Description == output.Description) == 1) return output.Description;
			var usb = Regex.Match(output.Port, @"-usb-\d+:([\d.]+):");
			return usb.Success ? $"USB {usb.Groups[1].Value}: {output.Description}" : output.Description;
		}).ToArray();
		return labels.Select((label, i) => labels.Count(other => other == label) == 1 ? label
			: $"{labels.Take(i + 1).Count(other => other == label)}: {label}").ToArray();
	}

	/// <summary>The name that the output chosen as <paramref name="name"/> at <paramref name="port"/> has now.</summary>
	internal static string CurrentName(PipeWireOutput[] outputs, string name, string port) {
		if (port == "") return name;
		var there = outputs.Where(output => output.Port == port).ToArray();
		return there.Length == 1 ? there[0].Name : name;
	}
}
