using FDK;
using Xunit;

public class SdlVideoDriverListTests {
	[Theory]
	[InlineData(null, false)]
	[InlineData("", false)]
	[InlineData("x11", false)]
	[InlineData("wayland", true)]
	[InlineData("wayland,x11", true)]
	[InlineData("x11,wayland", true)]
	[InlineData(" x11, wayland ", true)]
	[InlineData(",,wayland,,", true)]
	[InlineData("WAYLAND", true)]
	[InlineData("notwayland,x11", false)]
	public void FindsWaylandOnlyAsACompleteDriver(string? drivers, bool expected) {
		Assert.Equal(expected, SdlVideoDriverList.ContainsWayland(drivers));
	}
}