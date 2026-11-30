using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace OpenTaiko;

internal static class LinuxGpuSelection {
	internal record Device(string PciAddress, string PciId);

	internal static IReadOnlyList<Device> Discover(string drmPath = "/sys/class/drm") {
		var devices = new Dictionary<string, Device>(StringComparer.OrdinalIgnoreCase);
		try {
			foreach (string renderNode in Directory.EnumerateDirectories(drmPath, "renderD*")) {
				try {
					string[] lines = File.ReadAllLines(Path.Combine(renderNode, "device", "uevent"));
					string? address = lines.FirstOrDefault(line => line.StartsWith("PCI_SLOT_NAME=", StringComparison.Ordinal))?[14..];
					string? id = lines.FirstOrDefault(line => line.StartsWith("PCI_ID=", StringComparison.Ordinal))?[7..];
					if (address != null && id != null && Regex.IsMatch(address, @"\A[0-9a-fA-F]{4}:[0-9a-fA-F]{2}:[0-9a-fA-F]{2}\.[0-7]\z") && Regex.IsMatch(id, @"\A[0-9a-fA-F]{4}:[0-9a-fA-F]{4}\z"))
						devices[address] = new Device(address, id);
				} catch (IOException) { } catch (UnauthorizedAccessException) { }
			}
		} catch (IOException) { } catch (UnauthorizedAccessException) { }
		return devices.Values.OrderBy(device => device.PciAddress, StringComparer.OrdinalIgnoreCase).ToArray();
	}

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