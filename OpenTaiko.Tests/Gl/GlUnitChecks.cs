using System;
using System.Diagnostics;
using System.IO;
using Xunit;

namespace OpenTaikoTests.Gl {
	// texture units of the shadow maps, shared by every program
	internal static partial class GlMaterialChecks {
		// floor, balls over it, sun and lamp from the side
		private const string Shaded = """
			function shaded()
				if s then s:Dispose() end
				s = new(); s:SetAmbient(.15, .15, .2); s:SetSun(-.5, .7, -.4, .5, .5, .5); s:SetShadows(true); s:SetShadowFocus(0, 0, 4); s:SetShadowArea(12); s:SetLampShadows { tiles = 12 }
				s:CreateLight { position = { 2.5, 2, 3 }, color = { 1, .8, .6 }, intensity = 1.5, range = 14, shadow = true }
				unlit = function() return s:CreateMaterial { model = "unlit", color = { .9, .2, .1 } } end
				local mesh = ball(s)
				for i = 0, 2 do put(s, mesh, i * 2 - 2, -.4, 4 + i, .5) end
			end
			function lit() local m = s:CreateMaterial { specular = 0 }; s:ObjSetMaterial(floor(s, -1.5), m) end
			function sign(m) local id = card(s, -5, 2.4, -4, 3.4, 5); s:ObjSetCastShadow(id, false); if m then s:ObjSetMaterial(id, m) end return id end
			function side() local id = card(s, 4, 2.4, 5, 3.4, 5); s:ObjSetCastShadow(id, false); s:ObjSetMaterial(id, s:CreateMaterial { specular = 0 }) end
			""";
		private static readonly (string Name, string Set)[] Suns = {
			("one map", ""), ("cascades", "s:SetShadowCascades(3)"), ("cascades and contact", "s:SetShadowCascades { count = 3, contact = true }; s:SetLampShadows { tiles = 12, contact = true }"),
			("lamp alone", "s:SetShadows(false)"),
		};

		/// <summary>The order of the materials does not change the shadows.</summary>
		public static void ShadowUnits() {
			using var stage = new Stage(Shaded);
			foreach (var (sun, set) in Suns)
				foreach (var (kind, other) in new[] {
					("unlit", "unlit()"), ("no material", "nil"), ("blended", "s:CreateMaterial { model = 'unlit', alphaMode = 'blend', opacity = .5 }"),
					("own textures", "s:CreateMaterial { model = 'unlit', textures = { uOne = 1, uTwo = 2 }, code = { surface = 's.color = texture(uOne, s.uv).rgb * texture(uTwo, s.uv).rgb;' } }"),
				}) {
					stage.Do($"shaded(); {set}; sign({other}); side(); lit()");
					var first = stage.Ready().Picture();
					stage.Do($"shaded(); {set}; side(); sign({other}); lit()");
					Same(first, stage.Ready().Picture(), 1, 0, $"{sun}, {kind} between the lit ones");
					stage.Do("s:SetShadows(false); s:SetLampShadows { tiles = 0 }");
					int dark = Darker(first, stage.Ready().Picture(), 6);
					Assert.True(dark > 150, $"{sun}, {kind}: {dark} pixels in shadow");
				}
		}

		/// <summary>A mirror drawn before the view does not change it, also when it is the first thing a scene draws.</summary>
		public static void ShadowsAfterMirror() {
			using var stage = new Stage(Shaded + "\nfunction mirror() s:SetReflectionGpu(true); s:RenderViewReflect(50, 0, 0, 9, 0, 0, -1, 40, 60, 90) end");
			foreach (var (sun, set) in Suns)
				foreach (string floor in new[] { "lit()", "floor(s, -1.5)", "lit(); floor(s, -1.6)" }) {
					string scene = $"shaded(); {set}; sign(unlit()); side(); {floor}";
					stage.Do(scene);
					var alone = stage.Ready().Picture();
					stage.Do("mirror()");
					Same(alone, stage.Picture(1), 1, 0, $"{sun}, {floor}: a later mirror");
					stage.Do($"{scene}; mirror()");
					stage.Ready().Picture(1);
					for (int i = 0; i < 8; i++) { stage.Do("mirror()"); stage.Picture(1); }
					stage.Do("mirror()");
					Same(alone, stage.Picture(1), 1, 0, $"{sun}, {floor}: mirror first");
				}
		}

		/// <summary>The program warning counts mixes, not their prepass programs.</summary>
		public static void ProgramWarning() {
			using var text = new StringWriter();
			using var log = new TextWriterTraceListener(text);
			Trace.Listeners.Add(log);
			try {
				using var stage = new Stage("""
					s = new(); s:SetSun(-.5, .7, -.4, .5, .5, .5); s:SetShadows(true); s:SetAmbientOcclusion { radius = 1, strength = 1 }
					local mesh, n = ball(s), 0
					function more(count)
						for _ = 1, count do
							s:ObjSetMaterial(put(s, mesh, n % 8 - 3.5, n // 8 - 2, 6, .4), s:CreateMaterial { model = "unlit", code = { surface = "s.color = vec3(" .. n / 40 .. ", .5, .2);" } })
							n = n + 1
						end
					end
					more(20)
					""");
				stage.Ready().Picture(2);
				Assert.InRange(stage.Counter("matProgs"), 33, 60);
				Assert.DoesNotContain("material programs", text.ToString());
				stage.Do("more(12)"); stage.Ready().Picture(2);
				Assert.DoesNotContain("material programs", text.ToString());
				stage.Do("more(1)"); stage.Ready().Picture(2);
				Assert.Contains("33 material programs", text.ToString());
			} finally { Trace.Listeners.Remove(log); }
		}
	}
}
