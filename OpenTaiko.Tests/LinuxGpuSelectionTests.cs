using OpenTaiko;
using System;
using System.IO;
using Xunit;

public class LinuxGpuSelectionTests {
	private static readonly LinuxGpuSelection.Device[] Devices = {
		new("0000:03:00.0", "1002:7550"),
		new("0000:07:00.0", "1002:7489")
	};

	[Fact]
	public void SelectsTheRequestedPciDevice() {
		Assert.Equal("pci-0000_07_00_0!", LinuxGpuSelection.PrimeValue("0000:07:00.0", Devices, null));
		Assert.Equal("pci-0000_07_00_0", LinuxGpuSelection.PrimeValue("0000:07:00.0", Devices, null, false));
	}

	[Fact]
	public void MissingDeviceAndDefaultUseDriverDefault() {
		Assert.Null(LinuxGpuSelection.PrimeValue("0000:08:00.0", Devices, null));
		Assert.Null(LinuxGpuSelection.PrimeValue("", Devices, null));
	}

	[Fact]
	public void ExplicitEnvironmentOverrideWins() {
		Assert.Null(LinuxGpuSelection.PrimeValue("0000:07:00.0", Devices, "1"));
	}

	[Fact]
	public void DiscoversOnlyValidPciRenderDevices() {
		string directory = Path.Combine(Path.GetTempPath(), "opentaiko-gpu-test-" + Guid.NewGuid());
		try {
			string device = Path.Combine(directory, "renderD128", "device");
			Directory.CreateDirectory(device);
			File.WriteAllText(Path.Combine(device, "uevent"), "PCI_ID=1002:7489\nPCI_SLOT_NAME=0000:07:00.0\n");
			string invalid = Path.Combine(directory, "renderD129", "device");
			Directory.CreateDirectory(invalid);
			File.WriteAllText(Path.Combine(invalid, "uevent"), "PCI_SLOT_NAME=invalid\nPCI_ID=1002:7489\n");
			Assert.Equal(new LinuxGpuSelection.Device("0000:07:00.0", "1002:7489"), Assert.Single(LinuxGpuSelection.Discover(directory)));
			Assert.Empty(LinuxGpuSelection.Discover(Path.Combine(directory, "missing")));
		} finally {
			Directory.Delete(directory, true);
		}
	}
}