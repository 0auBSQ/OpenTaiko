using System;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests;

public class SettingsPreviewBackendTests {
	[Theory]
	[InlineData(0, "Bass")]
	[InlineData(1, "ASIO")]
	[InlineData(2, "Exclusive WASAPI")]
	[InlineData(3, "Shared WASAPI")]
	public void SelectedBackendIsAccepted(int selected, string actual) {
		CStageConfig.ValidatePreviewBackend(selected, actual);
	}

	[Theory]
	[InlineData(1, "ASIO")]
	[InlineData(2, "Exclusive WASAPI")]
	[InlineData(3, "Shared WASAPI")]
	public void SilentBassFallbackIsRejected(int selected, string expected) {
		var error = Assert.Throws<InvalidOperationException>(() => CStageConfig.ValidatePreviewBackend(selected, "Bass"));
		Assert.Contains(expected, error.Message);
	}
}