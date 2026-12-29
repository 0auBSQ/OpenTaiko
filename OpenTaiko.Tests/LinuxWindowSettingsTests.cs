using System;
using System.IO;
using System.Text;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests;

public class LinuxWindowSettingsTests {
	[Fact]
	public void XWaylandIsTheDefaultAndTheChoicesAreSaved() {
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Assert.False(new CConfigIni().bUseWayland);
		var config = new CConfigIni { bUseWayland = true, LinuxGpuPciAddress = "0000:07:00.0" };
		string path = Path.Combine(Path.GetTempPath(), $"opentaiko-window-{Guid.NewGuid():N}.ini");
		try {
			config.tExport(path);
			var loaded = new CConfigIni();
			loaded.LoadFromFile(path);
			Assert.True(loaded.bUseWayland);
			Assert.Equal("0000:07:00.0", loaded.LinuxGpuPciAddress);
		} finally {
			File.Delete(path);
		}
	}
}
