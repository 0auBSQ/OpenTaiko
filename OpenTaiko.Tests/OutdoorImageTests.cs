using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	public class OutdoorImageTests {
		[Fact]
		public void OnlyParkedFilesResumeOncePerCover() {
			for (int i = 0; i < 64; i++) {
				int reads = 0;
				var e = new TexEntry {
					Outdoor = (i & 1) != 0, Dormant = (i & 2) != 0, GpuOnly = (i & 4) != 0, W = 1, H = 1,
					Reload = (i & 8) != 0 ? () => { reads++; return new[] { 7 }; } : null,
					Source = (i & 16) != 0 ? "image" : null, FailedCover = (i & 32) != 0 ? 4 : 5
				};
				bool dormant = e.Dormant;
				bool woke = Lua3DScene.WakeFile(e, 5);
				Assert.Equal(i == 63, woke);
				Assert.Equal(!woke && dormant, e.Dormant);
				Assert.Equal(woke, e.Evicted);
				Assert.False(Lua3DScene.WakeFile(e, 5));
				Assert.Equal(0, reads);
				if (woke) {
					Assert.True(e.Restore(cover: 5));
					Assert.False(e.Evicted);
					Assert.Equal(1, reads);
					Assert.Equal(7, e.Pix![0]);
				}
			}
		}
	}
}
