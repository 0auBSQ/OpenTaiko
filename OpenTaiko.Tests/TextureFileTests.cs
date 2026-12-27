using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NLua;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// scene:LoadTexture without a graphics context
	public class TextureFileTests : IDisposable {
		private readonly string _dir = Path.Combine(Path.GetTempPath(), "texfile-" + Guid.NewGuid().ToString("N"));
		private readonly Lua _lua = new();
		private readonly Lua3DScene _scene = new();
		public TextureFileTests() {
			Directory.CreateDirectory(_dir);
			_scene._dir = _dir;
			_lua["scene"] = _scene;
		}
		public void Dispose() { _scene.Dispose(); _lua.Dispose(); Directory.Delete(_dir, true); }

		private void Png(string name, int w, int h, Func<int, SkiaSharp.SKColor> f) {
			using var bmp = new SkiaSharp.SKBitmap(w, h, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Unpremul);
			for (int i = 0; i < w * h; i++) bmp.SetPixel(i % w, i / w, f(i));
			using var png = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
			File.WriteAllBytes(Path.Combine(_dir, name), png.ToArray());
		}
		private bool Lua(string code) => (bool)_lua.DoString("return " + code)[0];

		private sealed class Lines : TraceListener {
			internal readonly List<string> Text = new();
			public override void Write(string? m) { }
			public override void WriteLine(string? m) { }
			public override void TraceEvent(TraceEventCache? c, string s, TraceEventType type, int id, string? m) { lock (Text) Text.Add(m ?? ""); }
		}
		private string Warning(Action body) {
			var lines = new Lines();
			Trace.Listeners.Add(lines);
			try { body(); } finally { Trace.Listeners.Remove(lines); }
			lock (lines.Text) return Assert.Single(lines.Text, l => l.StartsWith("LoadTexture ") );
		}

		[Fact]
		public void OptionsReachTheEntry() {
			Png("a.png", 4, 2, i => new((byte)(i * 30), 10, 20));
			Assert.True(Lua("scene:LoadTexture(1, 'a.png')"));
			var e = _scene._tex[1];
			Assert.Equal((0, false, 0, 0, 2, 4, 2), (e.Fmt, e.Data, e.WrapU, e.WrapV, e.Filter, e.W, e.H));
			Assert.Equal(new[] { 0x000A14, 0x1E0A14 }, e.Pix![..2]);
			Assert.True(Lua("scene:LoadTexture(1, 'a.png', {kind = 'data', wrap = {'mirror', 'clamp'}, filter = 'aniso4', maxSize = 64})"));
			Assert.Equal((0, true, 2, 1, 34), (e.Fmt, e.Data, e.WrapU, e.WrapV, e.Filter));
			// registering again: an ordinary texture
			Assert.True(Lua("scene:LoadTexture(1, 'a.png', {kind = 'data', wrap = 'clamp'})"));
			_scene.RegisterTexturePixels(1, new[] { 5 }, 1, 1);
			Assert.Equal((0, false, 0, 0), (e.Fmt, e.Data, e.WrapU, e.WrapV));
			// a full path works too
			Assert.True(_scene.LoadTexture(2, Path.Combine(_dir, "a.png")));
		}

		[Fact]
		public void AlphaStaysAndCpuRenderersSeeHoles() {
			Png("b.png", 256, 1, i => new(200, 100, 50, (byte)i));
			Assert.True(_scene.LoadTexture(1, "b.png"));
			var e = _scene._tex[1];
			Assert.Equal(1, e.Fmt);
			for (int i = 0; i < 256; i++) {
				int p = e.Pix![i];
				Assert.Equal(i, (byte)((p >> 24) ^ 128));
				Assert.Equal(i < 128, p < 0);
				if (i > 0) Assert.Equal(0xC86432, p & 0xffffff);
			}
			e.ReleaseUploaded();
			Assert.True(e.Restore());
			Assert.Equal(e.Pix!, Lua3DScene.ImageRgba(e.Pix!.SelectMany(p => new[] { (byte)(p >> 16), (byte)(p >> 8), (byte)p, (byte)((p >> 24) ^ 128) }).ToArray()));
		}

		[Fact]
		public void HdrAndKtxAreReadForTheCpu() {
			File.WriteAllBytes(Path.Combine(_dir, "sky.hdr"), [.. "#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 1 +X 2\n"u8, 128, 64, 0, 128, 255, 255, 255, 140]);
			Assert.True(_scene.LoadTexture(1, "sky.hdr"));
			Assert.True(_scene.TryTex(1, out var e));
			Assert.Equal((2, 2, 1), (e.Fmt, e.W, e.H));
			Assert.Equal(new[] { 0x7F000000 | 188 << 16 | 137 << 8, 0x7FFFFFFF }, e.Pix);
			var red = Enumerable.Repeat(new byte[] { 255, 0, 0, 100 }, 8).SelectMany(p => p).ToArray();
			File.WriteAllBytes(Path.Combine(_dir, "a.ktx2"), Ktx2Tests.File(43, 4, 2, [red]));
			Assert.True(_scene.LoadTexture(2, "a.ktx2"));
			Assert.True(_scene.TryTex(2, out e));
			Assert.Equal(unchecked((int)0xE4FF0000), e.Pix![7]);
		}

		[Fact]
		public void FailuresLogAndKeepTheOldTexture() {
			_scene.RegisterTexturePixels(1, new[] { 77 }, 1, 1);
			File.WriteAllText(Path.Combine(_dir, "text.png"), "not a picture");
			File.WriteAllText(Path.Combine(_dir, "bad.hdr"), "#?RADIANCE\nFORMAT=32-bit_rle_xyze\n\n-Y 1 +X 1\n");
			File.WriteAllBytes(Path.Combine(_dir, "bad.ktx2"), Ktx2Tests.File(145, 4, 4, [new byte[16]], 2));
			File.WriteAllText(Path.Combine(_dir, "text.ktx2"), "short");
			foreach (var (file, reason) in new[] { ("none.png", "file not found"), ("text.png", "not a picture"), ("bad.hdr", "32-bit_rle_xyze"), ("bad.ktx2", "Zstandard"), ("text.ktx2", "not a KTX2 file"), ("", "") }) {
				string line = Warning(() => Assert.False(_scene.LoadTexture(1, file)));
				Assert.StartsWith($"LoadTexture {file}: ", line);
				Assert.Contains(reason, line);
				Assert.Equal(new[] { 77 }, _scene._tex[1].Pix);
			}
			Assert.False(_scene.LoadTexture(9, "none.png"));
			Assert.False(_scene._tex.ContainsKey(9));
			Assert.Contains("marked linear, read as color", Warning(() => {
				File.WriteAllBytes(Path.Combine(_dir, "lin.ktx2"), Ktx2Tests.File(37, 1, 1, [new byte[4]]));
				Assert.True(_scene.LoadTexture(3, "lin.ktx2"));
			}));
		}

		[Theory]
		[InlineData("knd = 'data'", "unknown key 'knd'")]
		[InlineData("kind = 'normal'", "'kind' has no value 'normal'")]
		[InlineData("filter = 'soft'", "'filter' has no value 'soft'")]
		[InlineData("wrap = {'clamp'}", "'wrap' has no value 'nil'")]
		[InlineData("maxSize = 'big'", "'maxSize' is not a number")]
		public void WrongOptionsAreErrors(string options, string text) {
			Png("a.png", 1, 1, _ => SkiaSharp.SKColors.Red);
			var e = Assert.ThrowsAny<Exception>(() => _lua.DoString($"return scene:LoadTexture(1, 'a.png', {{{options}}})"));
			Assert.Contains(text, (e.InnerException ?? e).Message);
		}

		[Fact]
		public void SizeFollowsTheQualityLevel() {
			Assert.Equal(new[] { 512, 1024, 2048, 4096 }, new[] { "low", "medium", "high", "ultra" }.Select(q => Lua3DScene.TextureLimit(q, 0)));
			Assert.Equal((2048, 1024), (Lua3DScene.TextureLimit("ultra", 2048), Lua3DScene.TextureLimit("medium", 16384)));
			Png("wide.png", 5000, 2, _ => SkiaSharp.SKColors.Red);
			Png("small.png", 300, 200, _ => SkiaSharp.SKColors.Red);
			var ini = typeof(OpenTaiko.OpenTaiko).GetProperty("ConfigIni");
			// other tests hold on to this object at the same time: only the one value changes
			if (OpenTaiko.OpenTaiko.ConfigIni == null) ini!.SetValue(null, new CConfigIni());
			var config = OpenTaiko.OpenTaiko.ConfigIni!;
			int before = config.nQuality3D;
			try {
				for (int q = 1; q <= 4; q++) {
					config.nQuality3D = q;
					Assert.True(_scene.LoadTexture(1, "wide.png"));
					Assert.Equal(256 << q, _scene._tex[1].W);
					Assert.True(Lua("scene:LoadTexture(2, 'wide.png', {maxSize = 700})"));
					Assert.Equal(Math.Min(700, 256 << q), _scene._tex[2].W);
					Assert.True(_scene.LoadTexture(3, "small.png"));
					Assert.Equal((300, 200), (_scene._tex[3].W, _scene._tex[3].H));
				}
			} finally { config.nQuality3D = before; }
			_scene.RegisterTexturePixels(4, new int[5000], 5000, 1);   // not a file: no limit
			Assert.Equal(5000, _scene._tex[4].W);
		}

		[Fact]
		public void StageFolderAndCacheFolder() {
			using var scene = new Lua3DScene { _dir = _dir };
			scene.SetTextureCache("small");
			Assert.Equal(Path.Combine(_dir, "small"), scene._blockFolder);
			scene.SetTextureCache(null);
			Assert.Null(scene._blockFolder);
			new LuaModelFunc(_dir).SetCompressedImages(scene, true);
			Assert.Equal(Path.Combine(_dir, "texture-cache"), scene._blockFolder);
			new LuaModelFunc(_dir).SetCompressedImages(scene, false);
			Assert.Null(scene._blockFolder);
		}
	}
}
