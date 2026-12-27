using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests.Gl {
	// SetTextureMemory and SetTextureArrays
	internal static unsafe partial class GlMeshChecks {
		private const int BIG = 10;
		private sealed class Folder : IDisposable {
			internal readonly string Dir = Path.Combine(Path.GetTempPath(), "OpenTaiko.Tests", "memory-" + Guid.NewGuid().ToString("N"));
			internal Folder() => Directory.CreateDirectory(Dir);
			internal string Png(string name, int w, int h) {
				using var bmp = new SkiaSharp.SKBitmap(w, h, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Unpremul);
				for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) bmp.SetPixel(x, y, new((byte)(x * 255 / w), (byte)(y * 255 / h), (byte)((x / 32 + y / 32) % 2 * 200)));
				using var png = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
				return Write(name, png.ToArray());
			}
			internal string Ktx(string name, int side) => Write(name, Ktx2Tests.File(43, side, side, Enumerable.Range(0, 11).Where(i => side >> i > 0).Select(i => {
				int n = side >> i;
				var b = new byte[4 * n * n];
				for (int k = 0; k < b.Length; k += 4) { b[k] = (byte)(k / 4 % n * 255 / n); b[k + 1] = (byte)(k / 4 / n * 255 / n); b[k + 2] = 90; b[k + 3] = 255; }
				return b;
			}).ToArray()));
			private string Write(string name, byte[] data) { File.WriteAllBytes(Path.Combine(Dir, name), data); return name; }
			public void Dispose() { try { Directory.Delete(Dir, true); } catch (IOException) { } }
		}
		private static double Report(Lua3DScene s, string name) =>
			Regex.Match(s.GetMemoryReport(), $@"\b{name}=([\d.]+)") is { Success: true } m ? double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : -1;
		private static int OnCard(Lua3DScene s, int id) => Renderer(s).UploadedImages().Where(i => i.kind == "texture" && i.id == id).Select(i => i.w).FirstOrDefault();
		private static byte[] Until(Lua3DScene s, Func<bool> done, string what) {
			byte[] px = Draw(s, 5);
			for (int i = 0; i < 400 && !done(); i++) { Thread.Sleep(5); px = Draw(s, 2); }
			Assert.True(done(), $"{what}: {s.GetMemoryReport()}");
			return px;
		}

		public static void TexturesFollowTheirSize() {
			using var files = new Folder();
			int whole = Math.Min(1024, Lua3DScene.TextureLimit());   // 512 at low quality
			foreach (string file in new[] { files.Png("a.png", 1024, 1024), files.Ktx("a.ktx2", 1024) }) {
				Lua3DScene Made(bool limit) {
					var s = Lit();
					s._dir = files.Dir;
					if (limit) s.SetTextureMemory(64L);
					Assert.True(s.LoadTexture(BIG, file));
					Quad(s, s.NewObject(), -3, 0, 0, 6, 5, .1, BIG, 1);
					return s;
				}
				using var plain = Made(false); using var s = Made(true);
				var want = Draw(plain, 6);
				Assert.Equal(-1, Report(plain, "texLimit"));
				Assert.Null(s._tex[BIG].Pix);
				// something is there in the first frame
				Draw(s);
				Assert.InRange(OnCard(s, BIG), 1, 64);
				s.SetCameraPosition(0, 2.5, -3.5); s.SetCameraAngles(0, 0);   // 183 x 219 pixels a repeat, slack included
				Until(s, () => OnCard(s, BIG) == 256 && Report(s, "texWaitN") == 0, file + " grows");
				Draw(s, 12);
				Assert.True(OnCard(s, BIG) == 256, "more levels than the screen shows");
				// close: every level, the same picture
				foreach (var x in new[] { plain, s }) { x.SetCameraPosition(0, 2, -.6); x.SetCameraAngles(0, 0); }
				want = Draw(plain, 3);
				var got = Until(s, () => OnCard(s, BIG) == whole, file + " whole");
				Assert.True(want.AsSpan().SequenceEqual(got), file + ": another picture");
				// far and too much: fewer levels
				s.SetCameraPosition(0, 6, -60);
				s._texLimit = 3L * whole * whole;
				Until(s, () => OnCard(s, BIG) > 0 && OnCard(s, BIG) < whole, file + " shrinks");
				// out of sight: the small copy
				s.SetCameraPosition(0, 2, -.6); s._texLimit = 64 << 20;
				Until(s, () => OnCard(s, BIG) == whole, file + " whole again");
				s.SetCameraPosition(0, 6, -60); s.SetCameraAngles(180, 0); s._texLimit = 1 << 14;
				Until(s, () => OnCard(s, BIG) <= 64, file + " unseen");
				// off: as without the call
				s.SetCameraPosition(0, 2, -.6); s.SetCameraAngles(0, 0);
				s.SetTextureMemory(null);
				got = Draw(s, 3);
				Assert.Equal(whole, OnCard(s, BIG));
				Assert.True(want.AsSpan().SequenceEqual(got), file + ": another picture without the limit");
				Assert.Equal(-1, Report(s, "texLimit"));
				Assert.Null(s._tex[BIG].Small);
			}
		}
		// ids used again, a file that goes away, a second scene
		public static void StreamsSurviveChanges() {
			using var files = new Folder();
			files.Png("a.png", 512, 512); files.Png("b.png", 1024, 512);
			using var s = Lit(); using var other = Lit();
			foreach (var x in new[] { s, other }) { x._dir = files.Dir; x.SetTextureMemory(64L); Assert.True(x.LoadTexture(BIG, "a.png")); Quad(x, x.NewObject(), -3, 0, -9, 6, 5, .1, BIG, 1); }
			for (int i = 0; i < 12; i++) {   // new pictures while a worker reads
				Assert.True(s.LoadTexture(BIG, i % 2 == 0 ? "b.png" : "a.png"));
				Draw(s, i % 5 + 1); Draw(other);
			}
			Until(s, () => Report(s, "texWaitN") == 0 && OnCard(s, BIG) > 64, "loaded again");
			s.UnregisterTexture(BIG); Draw(s, 3);
			Assert.Equal(0, OnCard(s, BIG));
			s.RegisterTexturePixels(BIG, Enumerable.Repeat(0x204060, 512 * 512).ToArray(), 512, 512);
			Draw(s, 6);
			Assert.Equal(512, OnCard(s, BIG));   // no file: stays whole
			Until(other, () => Report(other, "texWaitN") == 0 && OnCard(other, BIG) == 256, "second scene");
			other.ClearRenderCaches();
			File.Delete(Path.Combine(files.Dir, "a.png"));
			Draw(other, 12);
			Assert.Equal(256, OnCard(other, BIG));   // textures stay on the card
			other.SetTextureFilter(BIG, "mipmap");   // new revision, uploaded again
			Draw(other, 12);
			var px = Until(other, () => Report(other, "texWaitN") == 0, "missing file");
			Assert.InRange(OnCard(other, BIG), 1, 64);   // the copy in memory
			Assert.Equal(px, Draw(other, 2));
			s.SetMode("raster_cpu"); s.SetTextureMemory("auto"); s.SetTextureArrays(true);
			s.FillRect(0, 0, W, H, 0, 0, 0, 255); s.Render(); s.Upload();
		}

		private static Lua3DScene Town(bool arrays) {
			var s = Lit();
			if (arrays) s.SetTextureArrays(true);
			for (int t = 0; t < 12; t++) s.RegisterTexturePixels(20 + t, Enumerable.Range(0, 32 * 32).Select(i => (i * 7919 * (t + 3) & 0x7F7F7F) + 0x203040 + t * 0x080400).ToArray(), 32, 32);
			for (int i = 0; i < 90; i++) Quad(s, s.NewObject(), i % 15 * .8 - 6, 0, i / 15 * 1.7 - 4, .7, 1.3, .1, 20 + i % 12, 1, .9);
			var m = RingMesh(s, 0, 1, 0, 20, 2);
			var pictures = Enumerable.Range(20, 8).Select(t => new[] { t }).ToArray();   // as models with one shape do
			for (int i = 0; i < 80; i++) { int id = s.NewObject(); s.SetMesh(s._objects[id], m.Geometry, pictures[i % 8]); Put(s, id, i, .25); }
			return s;
		}
		public static void ArraysSamePicture() {
			using var one = Town(false); using var many = Town(true);
			var want = Draw(one, 80);
			Until(many, () => Report(many, "texArrayN") > 0, "no array");
			var got = Draw(many, 80);
			int Draws(Lua3DScene s) => Counter(s, "mergedDraws") + Together(s).Draws;
			Assert.True(Draws(many) < Draws(one), $"{Draws(one)} to {Draws(many)}");
			int off = 0;
			for (int i = 0; i < want.Length; i++) if (Math.Abs(want[i] - got[i]) > 1) off++;
			Assert.True(off == 0, $"{off} values differ");
			// a changed picture reaches its layer
			foreach (var s in new[] { one, many }) s.RegisterTexturePixels(22, Enumerable.Repeat(0xF02010, 32 * 32).ToArray(), 32, 32);
			want = Draw(one, 40); got = Draw(many, 40);
			off = 0;
			for (int i = 0; i < want.Length; i++) if (Math.Abs(want[i] - got[i]) > 1) off++;
			Assert.True(off == 0, $"{off} values differ after a change");
			many.SetTextureArrays(false);
			Assert.True(want.AsSpan().SequenceEqual(Draw(many, 40)));
			Assert.Equal(-1, Report(many, "texArrayN"));
		}
		public static void NoCallNoArray() {
			using var s = Town(false);
			Draw(s, 40);
			var g = Renderer(s);
			Assert.Equal(0u, Field(g, "_vaoArray"));
			Assert.DoesNotContain("texArray", s.GetMemoryReport());
			Assert.DoesNotContain("texLimit", s.GetMemoryReport());
		}
	}
}
