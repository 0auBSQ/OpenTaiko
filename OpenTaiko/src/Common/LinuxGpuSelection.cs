using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace OpenTaiko;

internal static class LinuxGpuSelection {
	internal record Device(string PciAddress, string PciId, string Name);
	private static readonly Regex QuotedField = new("\"((?:\\\\.|[^\"\\\\])*)\"", RegexOptions.Compiled);

	// the GPUs Mesa can render with, read from sysfs. Names need one lspci call per GPU: only the menu asks for them.
	internal static IReadOnlyList<Device> Discover(string drmPath = "/sys/class/drm", bool withNames = false) {
		var devices = new Dictionary<string, Device>(StringComparer.OrdinalIgnoreCase);
		try {
			foreach (string renderNode in Directory.EnumerateDirectories(drmPath, "renderD*")) {
				try {
					string[] lines = File.ReadAllLines(Path.Combine(renderNode, "device", "uevent"));
					string? address = lines.FirstOrDefault(line => line.StartsWith("PCI_SLOT_NAME=", StringComparison.Ordinal))?[14..];
					string? id = lines.FirstOrDefault(line => line.StartsWith("PCI_ID=", StringComparison.Ordinal))?[7..];
					// DRI_PRIME does nothing for the proprietary NVIDIA driver
					if (lines.Contains("DRIVER=nvidia")) continue;
					if (address != null && id != null && Regex.IsMatch(address, @"\A[0-9a-fA-F]{4}:[0-9a-fA-F]{2}:[0-9a-fA-F]{2}\.[0-7]\z") && Regex.IsMatch(id, @"\A[0-9a-fA-F]{4}:[0-9a-fA-F]{4}\z"))
						devices[address] = new Device(address, id, withNames ? ReadDisplayName(address, id) : FallbackName(id));
				} catch (IOException) { } catch (UnauthorizedAccessException) { }
			}
		} catch (IOException) { } catch (UnauthorizedAccessException) { }
		return devices.Values.OrderBy(device => device.PciAddress, StringComparer.OrdinalIgnoreCase).ToArray();
	}

	// the menu's list: the settings are built several times, the GPUs stay the same
	internal static IReadOnlyList<Device> NamedDevices => _namedDevices.Value;
	private static readonly Lazy<IReadOnlyList<Device>> _namedDevices = new(() => Discover(withNames: true));

	internal static string ParseLspciName(string output, string fallback) {
		MatchCollection fields = QuotedField.Matches(output);
		if (fields.Count < 3) return fallback;
		// "Navi 33 [Radeon Pro W7500]": chip and model, the menu has room for the model
		string deviceName = Unescape(fields[2].Groups[1].Value);
		Match model = Regex.Match(deviceName, @"\[([^\[\]]+)\]\s*\z");
		if (model.Success) deviceName = model.Groups[1].Value;
		if (fields.Count >= 5) {
			string subsystemName = Unescape(fields[^1].Groups[1].Value);
			if (!string.IsNullOrWhiteSpace(subsystemName) && !subsystemName.StartsWith("Device ", StringComparison.OrdinalIgnoreCase))
				deviceName = subsystemName;
		}
		return string.IsNullOrWhiteSpace(deviceName) ? fallback : deviceName;
	}

	private static string FallbackName(string pciId) => pciId[..4].ToLowerInvariant() switch {
		"1002" => $"AMD GPU ({pciId})",
		"10de" => $"NVIDIA GPU ({pciId})",
		"8086" => $"Intel GPU ({pciId})",
		_ => $"GPU ({pciId})"
	};

	private static string ReadDisplayName(string address, string pciId) {
		string fallback = FallbackName(pciId);
		try {
			using var process = Process.Start(new ProcessStartInfo("lspci") {
				ArgumentList = { "-D", "-mm", "-s", address },
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
				CreateNoWindow = true
			});
			if (process == null) return fallback;
			if (!process.WaitForExit(2000)) {
				process.Kill(entireProcessTree: true);
				return fallback;
			}
			return process.ExitCode == 0 ? ParseLspciName(process.StandardOutput.ReadToEnd(), fallback) : fallback;
		} catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) {
			return fallback;
		}
	}

	private static string Unescape(string value) => value.Replace("\\\"", "\"").Replace("\\\\", "\\");

	/// <summary>The names for the menu, with the PCI address where two GPUs have the same one.</summary>
	internal static string[] Labels(IReadOnlyList<Device> devices) => devices
		.Select(device => devices.Count(other => other.Name == device.Name) > 1 ? $"{device.Name} ({device.PciAddress})" : device.Name)
		.ToArray();

	// Vulkan needs the "!" (show only this GPU): ANGLE takes the first discrete GPU Mesa lists, so a chosen
	// integrated one would be passed over. OpenGL must not have it: Mesa then ignores the choice.
	internal static string? PrimeValue(string? selected, IEnumerable<Device> devices, string? existingPrime, bool vulkan = true) {
		if (string.IsNullOrEmpty(selected) || !string.IsNullOrEmpty(existingPrime)) return null;
		Device? device = devices.FirstOrDefault(candidate => string.Equals(candidate.PciAddress, selected, StringComparison.OrdinalIgnoreCase));
		return device == null ? null : "pci-" + device.PciAddress.Replace(':', '_').Replace('.', '_') + (vulkan ? "!" : "");
	}

	internal static void Apply(string? selected, bool vulkan) {
		if (!OperatingSystem.IsLinux() || string.IsNullOrEmpty(selected)) return;
		string? existing = Environment.GetEnvironmentVariable("DRI_PRIME");
		if (!string.IsNullOrEmpty(existing)) return;
		string? prime = PrimeValue(selected, Discover(), existing, vulkan);
		if (prime != null) SetForThisProcess("DRI_PRIME", prime);
	}

	// for the native libraries of the game only. .NET starts programs with its own copy of the environment, taken
	// here before the change, so they do not inherit the variable.
	internal static void SetForThisProcess(string name, string value) {
		Environment.GetEnvironmentVariables();
		setenv(name, value, 1);
	}

	[DllImport("libc", SetLastError = true)]
	private static extern int setenv(string name, string value, int overwrite);
}
