using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace OpenTaiko;

internal static class LinuxGpuSelection {
	internal record Device(string PciAddress, string PciId, string Name);
	private static readonly Regex QuotedField = new("\"((?:\\\\.|[^\"\\\\])*)\"", RegexOptions.Compiled);

	internal static IReadOnlyList<Device> Discover(string drmPath = "/sys/class/drm") {
		var devices = new Dictionary<string, Device>(StringComparer.OrdinalIgnoreCase);
		try {
			foreach (string renderNode in Directory.EnumerateDirectories(drmPath, "renderD*")) {
				try {
					string[] lines = File.ReadAllLines(Path.Combine(renderNode, "device", "uevent"));
					string? address = lines.FirstOrDefault(line => line.StartsWith("PCI_SLOT_NAME=", StringComparison.Ordinal))?[14..];
					string? id = lines.FirstOrDefault(line => line.StartsWith("PCI_ID=", StringComparison.Ordinal))?[7..];
					if (address != null && id != null && Regex.IsMatch(address, @"\A[0-9a-fA-F]{4}:[0-9a-fA-F]{2}:[0-9a-fA-F]{2}\.[0-7]\z") && Regex.IsMatch(id, @"\A[0-9a-fA-F]{4}:[0-9a-fA-F]{4}\z"))
						devices[address] = new Device(address, id, ReadDisplayName(address, id));
				} catch (IOException) { } catch (UnauthorizedAccessException) { }
			}
		} catch (IOException) { } catch (UnauthorizedAccessException) { }
		return devices.Values.OrderBy(device => device.PciAddress, StringComparer.OrdinalIgnoreCase).ToArray();
	}

	internal static string ParseLspciName(string output, string fallback) {
		MatchCollection fields = QuotedField.Matches(output);
		if (fields.Count < 3) return fallback;
		string deviceName = Unescape(fields[2].Groups[1].Value);
		if (fields.Count >= 5) {
			string subsystemName = Unescape(fields[^1].Groups[1].Value);
			if (!string.IsNullOrWhiteSpace(subsystemName) && !subsystemName.StartsWith("Device ", StringComparison.OrdinalIgnoreCase))
				deviceName = subsystemName;
		}
		return string.IsNullOrWhiteSpace(deviceName) ? fallback : deviceName;
	}

	private static string ReadDisplayName(string address, string pciId) {
		string fallback = pciId[..4].ToLowerInvariant() switch {
			"1002" => $"AMD GPU ({pciId})",
			"10de" => $"NVIDIA GPU ({pciId})",
			"8086" => $"Intel GPU ({pciId})",
			_ => $"GPU ({pciId})"
		};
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

	internal static string? PrimeValue(string? selected, IEnumerable<Device> devices, string? existingPrime, bool vulkan = true) {
		if (string.IsNullOrEmpty(selected) || !string.IsNullOrEmpty(existingPrime)) return null;
		Device? device = devices.FirstOrDefault(candidate => string.Equals(candidate.PciAddress, selected, StringComparison.OrdinalIgnoreCase));
		return device == null ? null : "pci-" + device.PciAddress.Replace(':', '_').Replace('.', '_') + (vulkan ? "!" : "");
	}

	internal static void Apply(string? selected, bool vulkan) {
		if (!OperatingSystem.IsLinux()) return;
		string? prime = PrimeValue(selected, Discover(), Environment.GetEnvironmentVariable("DRI_PRIME"), vulkan);
		if (prime == null) return;
		Environment.SetEnvironmentVariable("DRI_PRIME", prime);
		setenv("DRI_PRIME", prime, 1);
	}

	[DllImport("libc", SetLastError = true)]
	private static extern int setenv(string name, string value, int overwrite);
}