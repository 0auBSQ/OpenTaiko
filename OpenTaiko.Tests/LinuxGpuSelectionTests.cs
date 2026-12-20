using OpenTaiko;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Xunit;

namespace OpenTaikoTests;

public class LinuxGpuSelectionTests {
	private static readonly LinuxGpuSelection.Device[] Devices = {
		new("0000:03:00.0", "1002:7550", "Radeon RX 9070 XT"),
		new("0000:07:00.0", "1002:7489", "Radeon Pro W7500")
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
	public void MenuShowsTheAddressOnlyForEqualNames() {
		Assert.Equal(new[] { "Radeon RX 9070 XT", "Radeon Pro W7500" }, LinuxGpuSelection.Labels(Devices));
		LinuxGpuSelection.Device[] twins = { Devices[0], Devices[0] with { PciAddress = "0000:07:00.0" } };
		Assert.Equal(new[] { "Radeon RX 9070 XT (0000:03:00.0)", "Radeon RX 9070 XT (0000:07:00.0)" }, LinuxGpuSelection.Labels(twins));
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
			string proprietary = Path.Combine(directory, "renderD130", "device");
			Directory.CreateDirectory(proprietary);
			File.WriteAllText(Path.Combine(proprietary, "uevent"), "DRIVER=nvidia\nPCI_ID=10DE:2684\nPCI_SLOT_NAME=0000:08:00.0\n");
			LinuxGpuSelection.Device deviceFound = Assert.Single(LinuxGpuSelection.Discover(directory));
			Assert.Equal("0000:07:00.0", deviceFound.PciAddress);
			Assert.Equal("1002:7489", deviceFound.PciId);
			Assert.Equal("AMD GPU (1002:7489)", deviceFound.Name);   // no lspci call for its model name
			Assert.Empty(LinuxGpuSelection.Discover(Path.Combine(directory, "missing")));
		} finally {
			Directory.Delete(directory, true);
		}
	}

	[Fact]
	public void ParsesGpuModelAndPrefersSpecificSubsystemName() {
		Assert.Equal("Radeon Pro W7500", LinuxGpuSelection.ParseLspciName(
			"0000:07:00.0 \"VGA compatible controller\" \"Advanced Micro Devices, Inc. [AMD/ATI]\" \"Navi 33 [Radeon Pro W7500]\" -p00 \"Advanced Micro Devices, Inc. [AMD/ATI]\" \"Device 0e0d\"",
			"AMD GPU (1002:7489)"));
		Assert.Equal("Radeon RX 9070 XT 16GB", LinuxGpuSelection.ParseLspciName(
			"0000:03:00.0 \"VGA compatible controller\" \"Advanced Micro Devices, Inc. [AMD/ATI]\" \"Navi 48 [Radeon RX 9070 XT]\" -p00 \"Tul Corporation / PowerColor\" \"Radeon RX 9070 XT 16GB\"",
			"AMD GPU (1002:7550)"));
		Assert.Equal("AMD GPU (1002:7550)", LinuxGpuSelection.ParseLspciName("", "AMD GPU (1002:7550)"));
	}

	[DllImport("libc")]
	private static extern nint getenv(string name);

	[Fact]
	public void StartedProgramsDoNotInheritTheSelection() {
		if (!OperatingSystem.IsLinux()) return;
		const string name = "OPENTAIKO_TEST_GPU_SELECTION";
		LinuxGpuSelection.SetForThisProcess(name, "pci-0000_07_00_0");
		Assert.Equal("pci-0000_07_00_0", Marshal.PtrToStringUTF8(getenv(name)));   // what Mesa reads
		using var child = Process.Start(new ProcessStartInfo("env") { RedirectStandardOutput = true })!;
		string output = child.StandardOutput.ReadToEnd();
		child.WaitForExit();
		Assert.NotEmpty(output);
		Assert.DoesNotContain(name, output);
	}
}
