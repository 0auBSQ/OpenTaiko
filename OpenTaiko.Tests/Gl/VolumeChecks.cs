using System;
using System.Linq;
using System.Text.RegularExpressions;
using FDK;
using OpenTaiko;
using Xunit;
using static OpenTaikoTests.Gl.HdrChecks;

namespace OpenTaikoTests.Gl {
	// volumetric fog
	internal static class VolumeChecks {
		private const string Grey = "s:SetVolumetricFog{ density = .1733, height = 1e6, y = 1e5, color = { .8, .8, .8 }, sun = 0, lamps = 0, history = 0 }; ";
		private const string Lit = "s:SetLighting(true); s:SetAmbient(0, 0, 0); s:SetSun(0, 1, 0, 0, 0, 0); ";
		private static int Middle(byte[] px) => At(px, 1, 3)[0];
		private static int Cells(Lua3DScene s) => Regex.Match(s.GetRenderCounters(), @"\bfogCells=(\d+)") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;
		private static void With(Action body) {
			if (!GraphicsInfo.Compute || Lua3DSceneFunc.Quality() == "low") throw new GlSkip("no volumetric fog here");
			GpuRasterizer.TestVolumeWait = true;
			try { body(); } finally { GpuRasterizer.TestVolumeWait = false; }
		}

		public static void SameAsHeightFog() => With(() => {
			foreach (string camera in new[] { "", "s:SetCameraOrtho(8)" }) foreach (string values in new[] { "density = .15, height = 1e6, y = 1e5", "density = .6, height = 1.5, y = -1", "density = .3, height = 2, start = 2", "density = .1, height = 4, distance = 3" }) {
				using var stage = new Stage($"s = new(); s:SetCameraPosition(0, 1, 0); {camera}; card(s, -9, -9, 9, 9, 6, 1); local id = card(s, -4, -1, 0, 3, 4, 1); s:ObjSetTint(id, 0, 0, 0)");
				stage.Do($"s:SetHeightFog{{ {values.Replace(", distance = 3", "")}, color = {{ 1, 1, 1 }}, sun = 0 }}");
				var plain = stage.Picture(frames: 3);
				stage.Do($"s:SetHeightFog(nil); s:SetVolumetricFog{{ {values} }}");
				Same(plain, stage.Picture(frames: 4), 5, camera + values);
				Assert.True(Cells(stage.Scene()) > 0); Assert.Equal("", stage.Scene().GetShaderError());
			}
		});

		public static void OnEveryKind() => With(() => {
			const string kinds = """
				function grey(id) s:ObjSetTint(id, .2, .2, .2) end
				kinds = {
					world = function() grey(card(s, -4, -4, 4, 4, 4)) end,
					pane = function() grey(card(s, -4, -4, 4, 4, 4)); local id = card(s, -4, -4, 4, 4, 4); grey(id); s:ObjSetPass(id, 1, 0, 0, 0, 254) end,
					glass = function() local id = card(s, -4, -4, 4, 4, 4); s:ObjSetMaterial(id, s:CreateMaterial{ color = { .2, .2, .2 }, alphaMode = "blend", model = "unlit" }) end,
					sprite = function() local id = s:NewObject(); s:ObjAddSprite(id, 0, -2, 4, 4, 4, 1, 1, 1); s:ObjSetLit(id, false); grey(id) end,
					particle = function() local p = s:NewParticleSystem(); s:PsEmit(p, 0, 0, 4, 0, 0, 0, 51, 51, 51, 1, 4, 4, 100, 0, 0, 0) end,
					emitter = function() local e = s:CreateEmitter{ position = { 0, 0, 4 }, speed = 0, life = 100, alphaOver = 1, size = 4, color = { .2, .2, .2 } }; e:Emit(1) end,
					surface = function() local id = card(s, -4, -4, 4, 4, 4); s:ObjSetScreenTex(id, true); s:ObjSetSurfaceShader(id, "void main(){ frag = vec4(addAir(vec3(.2), vWorld), 1.); }") end,
				}
				""";
			foreach (string state in new[] { "", "s:SetLinearLight(true)", "s:SetAntialias('msaa4')", "s:SetToneMap{ hdr = true }" }) foreach (string kind in new[] { "world", "pane", "glass", "sprite", "particle", "emitter", "surface" }) {
				if (state.Contains("Linear") && kind != "world" && kind != "emitter") continue;
				using var stage = new Stage(kinds + $"s = new(); {state}; " + Grey + $"kinds.{kind}()");
				int got = Middle(stage.Picture(frames: 6));
				Assert.Equal("", stage.Scene().GetShaderError());
				if (state.Contains("Linear")) Assert.True(got is > 110 and < 215, $"{state}, {kind}: {got}"); else Near(state.Contains("hdr") && kind is "world" or "sprite" or "surface" ? 153 : (51 + 204) / 2.0, got, 5, state + kind);   // 153: mixed in linear light
			}
		});

		public static void Light() => With(() => {
			// a lamp in front of black
			using var stage = new Stage("s = new(); " + Lit + "local w = card(s, -9, -9, 9, 9, 8); s:ObjSetTint(w, 0, 0, 0); s:SetVolumetricFog{ density = .1, height = 1e6, y = 1e5, history = 0 }");
			Assert.True(Middle(stage.Picture(frames: 4)) < 3, "dark without light");
			stage.Do("l = s:CreateLight{ position = { 0, 0, 4 }, range = 6, color = { 1, 1, 1 }, intensity = 20 }");
			int lamp = Middle(stage.Picture(frames: 3)); Assert.True(lamp > 25, $"lamp: {lamp}");
			stage.Do("s:SetVolumetricFog{ lamps = 0 }"); Assert.True(Middle(stage.Picture(frames: 3)) < 3, "lamps off");
			// towards the sun, away from it
			stage.Do("l:Dispose(); s:SetVolumetricFog{ lamps = 1, anisotropy = .7 }; s:SetSun(0, 0, 1, 2, 2, 2)"); int front = Middle(stage.Picture(frames: 3));
			stage.Do("s:SetSun(0, 0, -1, 2, 2, 2)"); int back = Middle(stage.Picture(frames: 3));
			Assert.True(front > back + 30, $"{front} towards the sun, {back} away from it");
			// two scenes in turn
			var one = stage.Picture(frames: 2);
			stage.Do("b = new(); b:SetVolumetricFog{ density = .5 }; draw(b, 2); draw(s, 1); draw(b, 1)"); Same(one, stage.Picture(), 1, "after another scene");
			Assert.Equal("", stage.Scene().GetShaderError());
		});

		public static void Local() => With(() => {
			using var stage = new Stage("s = new(); local w = card(s, -9, -9, 9, 9, 8); s:ObjSetTint(w, 0, 0, 0); s:SetVolumetricFog{ density = 0, history = 0 }");
			var dark = stage.Picture(frames: 3); Assert.True(Middle(dark) < 3); Assert.Equal(0, Cells(stage.Scene()));
			foreach (string shape in new[] { "box", "sphere" }) {
				stage.Do($"v = s:CreateFogVolume{{ shape = '{shape}', position = {{ 0, 0, 4 }}, size = 2, density = 2, softness = .1, rotation = 30 }}");
				var px = stage.Picture(frames: 3); Assert.True(Middle(px) > 200, shape); Assert.True(px[(2 * Size + 2) * 4] < 3, shape + ": corner");
				stage.Do("v:MoveTo(50, 0, 4)"); Assert.True(Middle(stage.Picture(frames: 2)) < 3, shape + " moved"); stage.Do("v:Dispose()");
			}
			// a hole in thick fog
			stage.Do("s:SetVolumetricFog{ density = 1, height = 1e6, y = 1e5 }"); int full = Middle(stage.Picture(frames: 3));
			stage.Do("s:CreateFogVolume{ position = { 0, 0, 4 }, size = 9, density = -1, softness = 0 }"); int hole = Middle(stage.Picture(frames: 3));
			Assert.True(full > 240 && hole < 5, $"{full}, {hole}");
			stage.Do("s:ClearObjects()"); Assert.Empty(stage.Scene()._fogVolumes);
		});

		public static void States() => With(() => {
			using var stage = new Stage("s = new(); full(s)");
			var plain = stage.Picture(frames: 3); int made = Targets(stage.Scene());
			object r = Renderer(stage.Scene());
			Assert.Equal(0u, Part(r, "_volSum"));
			stage.Do("s:SetVolumetricFog(true)"); stage.Picture(frames: 4); Assert.NotEqual(0u, Part(r, "_volSum"));
			foreach (string state in new[] { "s:SetAntialias('taa')", "s:SetAmbientOcclusion{}", "s:SetShadowCascades('auto')", "s:SetPostPass('p', 'void main(){ frag = texelFetch(uTex, ivec2(gl_FragCoord.xy), 0); }')", "s:SetScale(2, 2)" }) {
				stage.Do(state); stage.Picture(frames: 3); Assert.Equal("", stage.Scene().GetShaderError()); Assert.True(Cells(stage.Scene()) > 0, state);
			}
			using var plainAgain = new Stage("s = new(); full(s); s:SetVolumetricFog(true); draw(s, 4); s:SetVolumetricFog(nil)");
			Same(plain, plainAgain.Picture(frames: 3), 0, "off again"); Assert.Equal(0, Cells(plainAgain.Scene()));
			plainAgain.Picture(frames: Lua3DScene.SpareFrames + 130); Assert.Equal(0u, Part(Renderer(plainAgain.Scene()), "_volSum"));
			Assert.True(made >= 0);
		});

		public static void Arguments() {
			using var stage = new Stage("s = new()");
			void Fails(string script, string part) => Assert.Contains(part, stage.Error(script));
			Fails("s:SetVolumetricFog{ densty = 1 }", "density"); Fails("s:SetVolumetricFog(5)", "a table expected"); Fails("s:SetVolumetricFog{ color = 1 }", "3 numbers");
			Fails("s:CreateFogVolume{ shape = 'cone' }", "needs one of"); Fails("s:CreateFogVolume{ size = { 1, 2 } }", "1 or 3 numbers"); Fails("s:CreateFogVolume(5)", "a table expected");
			stage.Do("v = s:CreateFogVolume{ density = 3 }"); Fails("v:Set{ density = 1, shape = 1 }", "needs one of"); Assert.Equal(3, ((FogVolume)stage.Get("v")).Now.Density);
			stage.Do("v:Set('density', nil)"); Assert.Equal(.2, ((FogVolume)stage.Get("v")).Now.Density);
			stage.Do("s:SetMode('raster_cpu'); s:SetVolumetricFog{ density = 1 }"); stage.Picture(); stage.Do("s:ClearObjects(); v:MoveTo(1, 2, 3); v:Dispose(); v:Dispose()");
		}
	}
}
