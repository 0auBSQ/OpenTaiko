using System;
using System.IO;
using System.Linq;
using System.Threading;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests.Gl {
	// bake files on real GL
	internal static partial class GlWarmChecks {
		// room.bake for the objects of fill
		private static Stage BakedStage(int size = 64) {
			var t = new Stage("fill(s); s:SetLighting(true); s:SetAmbient(.4, .4, .5); s:SetSun(.4, .8, -.4, .9, .8, .7); s:SetShadows(true)");
			BakeFile.Write(Path.Combine(t.Dir, "room.bake"), FakeBake.Of(t.Scene, new() { Probes = true, Boxes = [new(new(-5, -5, 0), new(5, 5, 8), 8)] }, size));
			return t;
		}
		private static void DrawUntilReady(Stage t) {
			for (int i = 0; i < 600 && (string)t.Get("k:State()") == "loading"; i++) { t.Do("draw(s)"); Thread.Sleep(5); }
			Assert.Equal("ready", t.Get("k:State()"));
		}
		private static long Reported(Stage t, string key) => t.Scene.GetMemoryReport().Split(' ').Select(p => p.Split('=')).Where(p => p[0] == key).Select(p => long.Parse(p[1])).DefaultIfEmpty(-1).First();

		// a file arrives between frames, and again after another renderer
		public static void BakeLoads() {
			using var t = BakedStage();
			t.Do("draw(s)");
			Assert.Equal(-1, Reported(t, "bakeN"));
			t.Do("k = s:LoadBake('room')");
			Assert.Equal("loading", t.Get("k:State()"));
			DrawUntilReady(t);
			var bake = t.Scene._bakes.Single();
			Assert.Same(bake, t.Scene._bakeShown);
			Assert.Equal((1L, 64L * 64 * 4), (Reported(t, "bakeN"), Reported(t, "bakeGpuBytes")));
			Assert.Null(bake.Data.Images[0].Bytes);   // only the card has it
			t.Do("s:SetMode('raster_cpu'); draw(s); s:SetMode('raster'); draw(s)");
			DrawUntilReady(t);
			Assert.Same(bake, t.Scene._bakeShown);
			t.Do("k:Dispose(); draw(s)");
			Assert.Equal((-1L, null), (Reported(t, "bakeN"), t.Scene._bakeShown));
		}

		// no program is built in the frame that shows it
		public static void BakeAhead() {
			using var t = BakedStage(1024);
			t.Do("s:Warm(list())"); t.Finish();
			t.Do("draw(s); k = s:LoadBake('room'); s:Warm{ {bake = k}, {texture = 1} }");
			t.Finish();
			Assert.Equal("ready", t.Get("k:State()"));
			for (int i = 0; i < 3; i++) {
				t.Do("draw(s)");
				Assert.Equal((i, 0), (i, t.Counter("programCompiles"))); Assert.InRange(t.Counter("textureBytes"), 0, 4096);   // the table of the lamps
			}
			// a lost file and one that goes while it is waited for
			t.Do("gone = s:LoadBake('nowhere'); s:Warm{ {bake = gone, texture = 1} }"); t.Finish();
			File.Copy(Path.Combine(t.Dir, "room.bake"), Path.Combine(t.Dir, "other.bake"));
			t.Do("o = s:LoadBake('other'); s:Warm{ {bake = o} }; o:Dispose()"); t.Finish();
			t.Do("draw(s)");
			Assert.Same(t.Scene._bakes.Single(), t.Scene._bakeShown);
		}

		// the option adds an attribute, the picture stays
		public static void ModelKeepsItsPicture() {
			byte[] Draw(string options) {
				using var t = new Stage("s:SetLighting(true); s:SetAmbient(.4, .4, .5); s:SetSun(.4, .8, -.4, .9, .8, .7); s:SetShadows(true)");
				MappedModel.Write(Path.Combine(t.Dir, "m.gltf"), new[] {
					"{\"pbrMetallicRoughness\":{\"baseColorFactor\":[0.8,0.4,0.2,1]}}", "{\"pbrMetallicRoughness\":{\"baseColorTexture\":{\"index\":0}}}",
					"{\"pbrMetallicRoughness\":{\"baseColorTexture\":{\"index\":0}},\"normalTexture\":{\"index\":1}}",
				}, new[] { MappedModel.Png(8, 8, (x, y) => new((byte)(x * 30), (byte)(y * 30), 90)), MappedModel.Png(4, 4, (x, _) => new((byte)(100 + x * 20), 128, 240)) }, uv2: true);
				t.Do($"m = MODEL:Load('m.gltf', {options}); m:Register(s); o = s:NewObject(); m:Pose(s, o, -1, 0, -2, 0, 4, .3, 1); p = s:NewObject(); m:Pose(s, p, -1, 0, -2, 2, 5, 0, 1)");
				return t.Picture();
			}
			byte[] with = Draw("{lightmap = true}");
			Assert.Contains(with, v => v != with[0]);
			Assert.Equal(Draw("{}"), with);
		}

		public static void BakesComeAndGo() {
			using var t = BakedStage();
			t.Do("draw(s)");
			int looks = t.Scene._liveLooks; byte[] before = t.Picture();
			for (int i = 0; i < 20; i++) {
				t.Do("k = s:LoadBake('room')");
				if (i % 3 != 0) DrawUntilReady(t);   // some go before they are shown
				t.Do("k:Dispose()");
				Assert.Equal((i, -1L, looks), (i, Reported(t, "bakeN"), t.Scene._liveLooks));
			}
			Assert.Equal(before, t.Picture());
			t.Do("k = s:LoadBake('room')"); DrawUntilReady(t);
			var bake = t.Scene._bakes.Single();
			t.Do("s:Dispose()");
			Assert.True(t.Scene._bakes.Count == 0 && bake.Reread == null);
		}
	}
}
