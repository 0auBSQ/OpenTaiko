namespace FDK;

internal static class SdlVideoDriverList {
	internal static bool ContainsWayland(string? drivers) {
		if (drivers == null) return false;
		foreach (string driver in drivers.Split(',')) {
			if (driver.Trim().Equals("wayland", StringComparison.OrdinalIgnoreCase)) return true;
		}
		return false;
	}
}