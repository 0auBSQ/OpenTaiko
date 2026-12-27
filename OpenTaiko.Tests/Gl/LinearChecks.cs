using System;
using System.Collections.Generic;
using System.Linq;
using FDK;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests.Gl {
	// SetLinearLight
	internal static partial class HdrChecks {
		private const double Amb = 0.3, Sun = 0.4;
		private static readonly double[] Ramp = { 0.1, 0.3, 0.5, 0.7, 0.9 };
		private static double Light(double c) => LightConvert.ToLinear(c);

		// five columns, display greys g[1..5]; each kind fills its column at z = 4
		private const string Kinds = """
			g = { 0.1, 0.3, 0.5, 0.7, 0.9 }
			function lit() local s = new(); s:SetLighting(true); s:SetAmbient(0.3, 0.3, 0.3); s:SetSun(0, 0, -1, 0.4, 0.4, 0.4); s:SetLinearLight(true); return s end
			function wall(s, i, shade)
				local id, x = s:NewObject(), -4 + 1.6 * (i - 1)
				s:ObjAddQuadTex(id, x, -4, 4, x, 4, 4, x + 1.6, 4, 4, x + 1.6, -4, 4, 1, 1, 1, shade or 1)
				s:ObjSetTint(id, g[i], g[i], g[i])
				return id
			end
			function walls(s, shade) local t = {} for i = 1, 5 do t[i] = wall(s, i, shade) end return t end
			function ground(s)
				s:SetTerrainParam("detail", 0.137, 0, 0, 0); s:SetTerrainParam("maps", 0, 0, 0, 0)
				for _, id in ipairs(walls(s)) do s:ObjSetTerrainSplat(id, 1, 1, 1, 1, 1, 32, 32, 1); s:ObjSetTerrainMaps(id, -1, 1, 32) end
			end
			function sprites(s, light) for i = 1, 5 do
				local id = s:NewObject(); s:ObjAddSprite(id, -3.2 + 1.6 * (i - 1), -4, 4, 1.6, 8, 1, 0, 1); s:ObjSetTint(id, g[i], g[i], g[i]); s:ObjSetSpriteLight(id, light)
			end end
			-- one blade over the whole picture; the engine moves its foot by up to 0.22
			function blade(s) s:GrassSprite(1); s:GrassFade(50, 60); s:GrassAdd(0, -4, 4, 120, 0, g[3]) end
			-- one grey on every card, no wind
			function cards(s, grey)
				local p = {} for i = 1, 16 do p[i] = 0xFF000000 + grey * 0x10101 end s:SetSpriteRGBA(7, p, 4, 4)
				s:SetSun(0, 1, 0, 0.4, 0.4, 0.4); s:SetCameraPosition(16, 3, 8); s:SetCameraAngles(0, -20)
				s:SetStyleHook("cardVertex", "Wind", "gust = 0.; sway = 0.;")
				s:GrassTileMaps(1, 32, 32, 1, 1, -1, -1, 32, 7); s:GrassTileFocus(16, 12)
				for k, v in pairs { density = { 8, 1, 1, 11 }, range = { 30, 60, 0, 0 }, size = { 1, 1, 1, 1 }, wind = { 1, 0, 0, 24 }, wind2 = { 0, 0, 0.5, 0 }, kind = { 0, 26, 40, 0 },
					atlas = { 1, 1, 1, 0 }, tip = { 1, 1, 1, 1 }, dry = { 1, 1, 1, 1 }, ground = { 0, 10, 0.1, 0 }, layers = { 1, 1, 1, 1 } } do s:GrassTileParam(k, table.unpack(v)) end
				s:GrassTileCell(0, 1, 1); s:GrassTileEnable(true)
			end
			""";

		// the picture as it is, then through the float target
		private static void BothTargets(Stage stage, Action<string, byte[], int> body) {
			body("canvas", stage.Picture(frames: 4), 1);
			Assert.Equal("", Format(stage.Scene()));   // linear light alone needs no float target
			if (!GraphicsInfo.HalfFloatTargets) return;
			stage.Do("s:SetToneMap{hdr = true, alpha = true}");
			body("float target", stage.Picture(frames: 4), 2);
			Assert.Equal("rgba16f", Format(stage.Scene()));
		}
		private static void Columns(byte[] px, Func<int, double> want, double by, string what) {
			for (int i = 0; i < 5; i++) { var c = At(px, i, 5); for (int k = 0; k < 3; k++) Near(want(i) * 255, c[k], by, $"{what}, grey {Ramp[i]}"); }
		}

		public static void LinearRamp() {
			foreach (var (script, light) in new[] {
				("walls(s)", Amb + Sun), ("walls(s, 0.25)", (Amb + Sun) * 0.25), ("walls(s); s:SetShadowFilter(1, 0)", Amb + Sun), ("ground(s)", Amb + Sun),
				("sprites(s, 1)", Amb * 1.36 + Sun * 0.35), ("sprites(s, 0)", 1.0), ("sprites(s, 0); s:SetShadowFilter(1, 0)", 1.0),
			}) {
				using var stage = new Stage(Kinds + "\ns = lit(); " + script);
				BothTargets(stage, (target, px, by) => Columns(px, i => Display(Light(Ramp[i]) * light), by + 0.5, $"{script}, {target}"));
				Assert.Equal("", stage.Scene().GetShaderError());
			}
			double low = 0.35 + 0.45 * 4 / 120;   // sun share where the camera looks
			foreach (double c in Ramp) {
				using var stage = new Stage(Kinds + FormattableString.Invariant($"\ns = lit(); g[3] = {c}; blade(s)"));
				BothTargets(stage, (target, px, by) => Columns(px, _ => Display(Light(c) * (Amb + Sun * low * low)), by + 0.5, $"blade of {c}, {target}"));
			}
			foreach (int grey in new[] { 60, 128, 200 }) {
				using var stage = new Stage(Kinds + $"\ns = lit(); cards(s, {grey})");
				stage.Scene().GrassTileHeights(new LuaHeightfield(new ushort[33 * 33], 33, 33), 0, 1, 1);
				double want = Display(Light(grey / 255.0) * (Amb + Sun)) * 255;
				BothTargets(stage, (target, px, by) => {
					int hits = Enumerable.Range(0, px.Length / 4).Count(i => Math.Abs(px[i * 4] - want) <= by + 0.5 && px[i * 4] == px[i * 4 + 1] && px[i * 4] == px[i * 4 + 2]);
					Assert.True(hits > Size * Size / 10, $"cards of {grey}, {target}: {hits} pixels show {want:0}");
				});
				Assert.Equal("", stage.Scene().GetShaderError());
			}
		}

		// inverse square with a soft end, on walls and ground
		public static void LinearLamps() {
			foreach (string kind in new[] { "walls(s)", "walls(s); s:SetShadowFilter(1, 0)", "ground(s)" }) foreach (int range in new[] { 0, 8 }) {
				using var stage = new Stage(Kinds + $"\ns = lit(); {kind}; s:SetAmbient(0, 0, 0); s:SetSun(0, 0, -1, 0, 0, 0); " + (range == 0 ? "s:AddLight(0, 0, 0, 1, 1, 1, 6)" : $"s:AddLightRanged(0, 0, 0, 1, 1, 1, 6, {range})"));
				BothTargets(stage, (target, px, by) => Columns(px, i => {
					double x = -3.2 + 1.6 * i, d2 = x * x + 16, w = Math.Max(1 - Math.Pow(d2 / (range * range + 1e-9), 2), 0);
					double fall = range == 0 ? 1 / (d2 + 1) : w * w / (1 + 32 * d2 / (range * range));
					return Display(Light(Ramp[i]) * 6 * fall * 4 / Math.Sqrt(d2));
				}, by + 1, $"{kind}, range {range}, {target}"));
			}
		}

		// half way between .2 and .8: .6 in linear light, .5 without
		public static void LinearFog() {
			foreach (string kind in new[] { "walls", "sprites", "blade", "ground" }) foreach (string sky in new[] { "", "s:SetShadowFilter(1, 0); s:SetFogSky(0, 0.8, 0.8, 0.8, 1); s:SetFogSky(1, 0.8, 0.8, 0.8, 1); s:SetFogSky(2, 0.8, 0.8, 0.8, 0.1); s:SetFogSky(3, 0, 0, 0, 1)" }) {
				// blades have the flat colour only
				using var stage = new Stage(Kinds + $"\ns = lit(); g = {{ 0.2, 0.2, 0.2, 0.2, 0.2 }}; s:SetAmbient(1, 1, 1); s:SetSun(0, 0, -1, 0, 0, 0); {kind}(s, 1); s:SetFog(true, 204, 204, 204, 0, 8); {sky}");
				double light = kind == "sprites" ? 1.36 : 1, more = kind == "blade" ? 5 : 0;
				BothTargets(stage, (target, px, by) => Columns(px, _ => Display((Light(0.2) * light + Light(0.8)) / 2), by + 0.5 + more, $"{kind}, {target}, {sky}"));
				stage.Do("s:SetToneMap{hdr = false, alpha = false}; s:SetLinearLight(false)");
				Columns(stage.Picture(), _ => (0.2 * (kind == "sprites" ? 1.15 : 1) + 0.8) / 2, 1.5 + more, $"{kind}, off, {sky}");
			}
		}

		public static void LinearHooks() {
			// the cel hooks of the World library, at strength 0
			const string cel = """

				s:SetStyleHook("world", "globals", "uniform float uCel;")
				s:SetStyleHook("world", "WorldSun", "float sd = max(dot(N, uSunDir), 0.0) * 3.0, sf = floor(sd); l = e * (uAmb + mix(sd / 3.0, (sf + smoothstep(0.30, 0.70, sd - sf)) / 3.0, uCel) * uSunCol * shf);")
				s:SetStyleHook("terrain", "globals", "uniform float uCel; float cel(float x){ float s = x * 3.0, f = floor(s); return mix(x, (f + smoothstep(0.30, 0.70, s - f)) / 3.0, uCel); }")
				s:SetStyleHook("terrain", "TerrainSun", "l = mix(uAmb * uTerr[4].rgb, sky, N.y * 0.5 + 0.5) + cel(ndl) * uSunCol * sh;")
				s:SetStyleUniform("uCel", 0)
				""";
			foreach (string kind in new[] { "walls(s, 0.6)", "ground(s)" }) {
				using var stage = new Stage(Kinds + "\ns = lit(); " + kind);
				var plain = stage.Picture(frames: 2);
				stage.Do(cel);
				Same(plain, stage.Picture(), 1, kind + " with cel hooks");
				Assert.Equal("", stage.Scene().GetShaderError());
			}
			// hooks see linear colours and can call the curve
			foreach (var (script, want) in new (string, Func<double, double>)[] {
				("walls(s); s:SetStyleHook('world', 'WorldSun', 'l = base;')", c => Display(Light(c) * Light(c))),
				("walls(s); s:SetStyleHook('world', 'Material', 'base = base * .5;')", c => Display(Light(c * 0.5) * (Amb + Sun))),
				("walls(s); s:SetStyleHook('world', 'Output', 'color.rgb = toLinear(vec3(.5));')", _ => 0.5),
				("ground(s); s:SetStyleHook('terrain', 'TerrainFinish', 'col = base;')", c => c),
				("blade(s); s:SetStyleHook('blade', 'Blade', 'col = base;')", _ => 1),
				("sprites(s, 1); s:SetStyleHook('world', 'SpriteFinish', 'col = base;')", c => c),
			}) {
				using var stage = new Stage(Kinds + "\ns = lit(); " + script);
				BothTargets(stage, (target, px, by) => Columns(px, i => want(Ramp[i]), by + 0.5, $"{script}, {target}"));
				Assert.Equal("", stage.Scene().GetShaderError());
			}
			using (var stage = new Stage(Kinds + "\ns = lit(); cards(s, 128); s:SetStyleHook('card', 'Card', 'col *= 1.;')")) {
				stage.Scene().GrassTileHeights(new LuaHeightfield(new ushort[33 * 33], 33, 33), 0, 1, 1);
				BothTargets(stage, (target, px, by) => {
					int hits = Enumerable.Range(0, px.Length / 4).Count(i => Math.Abs(px[i * 4] - 128) <= by + 0.5 && px[i * 4] == px[i * 4 + 1] && px[i * 4] == px[i * 4 + 2]);
					Assert.True(hits > Size * Size / 10, $"card hook, {target}: {hits} pixels keep the colour");
				});
				Assert.Equal("", stage.Scene().GetShaderError());
			}
		}

		// a view shows a lit wall as the camera does, as a texture and as a mirror
		public static void LinearViews() {
			foreach (string mirror in new[] { "", "s:ObjSetScreenTex(pane, true)" }) {
				using var stage = new Stage(Kinds + $"""

					s = lit(); s:SetSun(0, 0, -1, 0, 0, 0)
					local back = card(s, -9, -9, 9, 9, -3); s:ObjSetLit(back, true); s:ObjSetTint(back, 0.7, 0.7, 0.7)
					pane = card(s, -4, -4, 4, 4, 4, 21); {mirror}
					function view() s:RenderView(21, 0, 0, 0, 180, 0, 90, 0, 0, 0, 0) end
					view()
					""");
				Assert.True((bool)stage.Get("s:GetReflectionGpu()"));
				BothTargets(stage, (target, px, by) => {
					Near(Display(Light(0.7) * Amb) * 255, At(px, 0, 1)[0], by + 1, $"view, {target}, {mirror}");
					stage.Do("view()");
				});
			}
			if (!GraphicsInfo.HalfFloatTargets) return;
			// ground brighter than white, seen at a quarter of the exposure
			using var bright = new Stage(Kinds + """

				s = lit(); s:SetAmbient(4, 4, 4); s:SetSun(0, 0, -1, 0, 0, 0); s:SetToneMap{hdr = true, alpha = true}; s:SetExposure(0.25)
				s:SetTerrainParam("detail", 0.137, 0, 0, 0); s:SetTerrainParam("maps", 0, 0, 0, 0)
				local back = card(s, -9, -9, 9, 9, -3); s:ObjSetTint(back, 0.7, 0.7, 0.7)
				s:ObjSetTerrainSplat(back, 1, 1, 1, 1, 1, 32, 32, 1); s:ObjSetTerrainMaps(back, -1, 1, 32)
				card(s, -4, -4, 4, 4, 4, 21)
				s:RenderView(21, 0, 0, 0, 180, 0, 90, 0, 0, 0, 0)
				""");
			Near(0.7 * 255, At(bright.Picture(frames: 4), 0, 1)[0], 3, "bright ground in a view");
		}

		public static void LinearUnlit() {
			using var stage = new Stage(Colours + """

				local pane = s:NewObject(); s:ObjAddSprite(pane, -2, -1, 3, 2, 3, 2, 0, 0); s:ObjSetPass(pane, 1, 255, 255, 255, 160); s:ObjSetTint(pane, 0.4, 0.8, 1)
				local late = s:NewObject(); s:ObjAddSprite(late, 2, -2, 3, 1, 1, 1, 0, 1); s:ObjSetTint(late, 0.6, 0.2, 0.4); s:ObjSetAfterPost(late, true)
				local ps = s:NewParticleSystem(); s:PsSetSprite(ps, 2)
				for i = 0, 5 do s:PsEmit(ps, -3 + i, 1, 3, 0, 0, 0, 255, 160, 60, 0.7, 0.6, 0.6, 9, 0, 0, i % 2) end
				s:SetSkyShader("void main(){ frag = vec4(gl_FragCoord.xy / uRes, .3, 1.); }")
				""");
			var plain = stage.Picture(frames: 3);
			stage.Do("s:SetLinearLight(true)");
			Same(plain, stage.Picture(), 1, "unlit things");
		}

		// off = a scene that never asked
		public static void LinearSwitching() {
			string[] states = { "s:SetLinearLight(false)", "s:SetLinearLight(true)", "s:SetLinearLight(true); s:SetToneMap('neutral')", "s:SetLinearLight(false); s:SetToneMap('neutral')" };
			const string reset = "s:SetToneMap('none'); ";
			var fresh = states.Select((state, i) => { using var one = new Stage("s = new(); full(s); " + (i == 0 ? "" : state)); return one.Picture(frames: 3); }).ToArray();
			for (int i = 1; i < states.Length; i++) Other(fresh[0], fresh[i], states[i]);
			using var stage = new Stage("s = new(); full(s); " + states[0]);
			stage.Picture(frames: 3);
			object r = Renderer(stage.Scene());
			Assert.Equal(0, Part(r, "_color"));
			int made = Targets(stage.Scene());
			stage.Do(states[1]);
			Same(fresh[1], stage.Picture(frames: 2), 0, "on");
			Assert.Equal((3, made, ""), ((int)Part(r, "_color")!, Targets(stage.Scene()), Format(stage.Scene())));
			for (int round = 0; round < 3; round++) for (int i = 0; i < states.Length; i++) {
				stage.Do(reset + states[i]);
				Same(fresh[i], stage.Picture(frames: 2), 0, $"round {round}, {states[i]}");
			}
			Assert.Equal("", stage.Scene().GetShaderError());
			// and with the curve in the shaders
			WithoutFloats(() => {
				byte[] Shot(string state) { using var one = new Stage("s = new(); full(s); " + state); return one.Picture(frames: 3); }
				Other(Shot(states[3]), Shot(states[2]), "without float targets");
			});
		}
	}
}
