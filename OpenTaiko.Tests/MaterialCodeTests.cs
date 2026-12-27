using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLua;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// snippets, their files, params of objects and lamps, without GL
	public sealed class MaterialCodeTests : IDisposable {
		private readonly string _dir = Path.Combine(Path.GetTempPath(), "OpenTaiko.Tests", "code-" + Guid.NewGuid().ToString("N"));
		private readonly Lua _lua = new();
		private readonly HashSet<Lua3DScene> _scenes = new();
		public MaterialCodeTests() {
			Directory.CreateDirectory(Path.Combine(_dir, "look"));
			File.WriteAllText(Path.Combine(_dir, "look", "noise.glsl"), "#include \"look/more.glsl\"\nfloat noise(vec2 p){ return more(p); }\n");
			File.WriteAllText(Path.Combine(_dir, "look", "more.glsl"), "float more(vec2 p){ return p.x; }");
			var scene = new Lua3DScene { _dir = _dir };
			_scenes.Add(scene); _lua["s"] = scene;
		}
		public void Dispose() { foreach (var s in _scenes.ToList()) s.Dispose(); _lua.Dispose(); Directory.Delete(_dir, true); }
		private Lua3DScene Scene => (Lua3DScene)_lua["s"];
		private object[] Run(string code) => _lua.DoString(code);
		private string Fails(string code) { var e = Assert.ThrowsAny<Exception>(() => Run(code)); while (e.InnerException != null) e = e.InnerException; return e.Message; }
		private static Material Coded(params (string Slot, string Text)[] code) { var m = new Material(null, 3); foreach (var (slot, text) in code) m.SetCode(slot, text); return m; }

		private const string Shader = "a\n// slot params\n// slot globals\nvoid slotPosition(inout Vertex v){\n// slot position\n}\nlast";

		[Fact]
		public void SnippetsGoToTheirPlaces() {
			var m = Coded(("position", "one;\ntwo;"));
			m.Apply("Set", new[] { new KeyValuePair<string, object?>("params", new Dictionary<string, object?> { ["uK"] = 1.0 }) });
			Assert.Equal("a\nlayout(std140) uniform User { float uK; };\n\n// slot globals\nvoid slotPosition(inout Vertex v){\n#line 1 1\none;\ntwo;\n}\n#line 7 0\nlast", m.Snippets!.Insert(Shader, false));
			Assert.NotEqual(0, m.Snippets.ShadowId);
			Assert.Empty(m.Snippets.Moving);
			// the vertex stage stays as it is
			m = Coded(("surface", "s.metal = 1.0;"), ("globals", "float x;"));
			Assert.Equal(Shader, m.Snippets!.Insert(Shader, false));
			Assert.Equal(0, m.Snippets.ShadowId);
			Assert.Null(Coded(("surface", "x"), ("surface", "")).Snippets);
		}

		[Fact]
		public void OnlyTheShapeCountsForTheShadow() {
			var a = Coded(("position", "v.world.y += 1.0;"), ("surface", "s.metal = 1.0;")); var b = Coded(("position", "v.world.y += 1.0;"));
			Assert.NotEqual(a.CodeId, b.CodeId);
			Assert.Equal(a.Snippets!.ShadowId, b.Snippets!.ShadowId);
			Assert.NotEqual(b.Snippets.ShadowId, Coded(("position", "v.world.y += 2.0;")).Snippets!.ShadowId);
		}

		[Theory]
		[InlineData("if (a) {\n  b;\n", "ERROR: 2:1: '{' is not closed")]
		[InlineData("a;\n}", "ERROR: 2:2: '}' without '{'")]
		[InlineData("a; // {\n/* { \n { */ {}", "")]
		[InlineData("#ifdef LIT\n{\n#else\n{\n#endif\n}", "")]
		public void MissingBracesAreFound(string code, string error) => Assert.Equal(error, Coded(("surface", code)).Snippets!.Error);

		[Fact]
		public void ErrorsOfRealLogs() {
			Assert.Equal("material wood, surface, line 7: 'x' : undeclared identifier", MaterialKeys.CompileError("wood", "FragmentShader failed to compile:ERROR: 2:7: 'x' : undeclared identifier\nERROR: 2:9: other\n"));
			// one in the engine's text comes after a snippet's
			Assert.Equal("material wood, light, line 2: bad", MaterialKeys.CompileError("wood", "ERROR: 0:40: later\nERROR: 3:2: bad"));
		}

		[Fact]
		public void FilesAreIncludedOnce() {
			string text = MaterialCode.Include("a;\n#include \"look/noise.glsl\"\nb;\n#include \"look/more.glsl\"\nc;", 4, _dir);
			Assert.Equal(1, text.Split("float more").Length - 1);
			Assert.Contains("float noise", text);
			Assert.EndsWith("\n#line 3 5\nb;\n\nc;", text);
			int line = text[..text.IndexOf("float noise", StringComparison.Ordinal)].LastIndexOf("#line 2 ", StringComparison.Ordinal);
			int source = int.Parse(text[(line + 8)..].Split('\n')[0]);
			Assert.Equal("look/noise.glsl", MaterialCode.SourceName(source));
			Assert.Equal("material wood, look/noise.glsl, line 2: bad", MaterialKeys.CompileError("wood", $"ERROR: {source}:2: bad"));
			Assert.Equal("SetCode: surface, line 2: shader file 'look/none.glsl' not found", Fails("s:CreateMaterial {}:SetCode('surface', '\\n#include \"look/none.glsl\"')"));
			Assert.Contains("CreateMaterial: globals, line 1: ", Fails("s:CreateMaterial { code = { globals = '#include \"../x.glsl\"' } }"));
		}

		[Fact]
		public void LoadShaderFile() {
			Assert.Equal("float more(vec2 p){ return p.x; }", Run("return s:LoadShaderFile('look/more.glsl')")[0]);
			Assert.Null(Run("return s:LoadShaderFile('look/none.glsl')")[0]);
			Assert.Contains("../x.glsl", Fails("s:LoadShaderFile('../x.glsl')"));
		}

		[Fact]
		public void ParamsOfOneObject() {
			Run("m = s:CreateMaterial { params = { uTeam = { 1, 0, 0 }, uK = 2 } }; id = s:NewObject(); s:ObjSetMaterial(id, m)");
			var o = Scene._objects[Convert.ToInt32(_lua["id"])];
			Run("s:ObjSetParam(id, 'uTeam', 0, .5, 1); s:ObjSetParam(id, 'uK', { 4 })");
			Assert.Equal(new[] { 0f, .5f, 1f }, o.Params!["uTeam"]); Assert.Equal(new[] { 4f }, o.Params["uK"]);
			int rev = o.ParamRev;
			Run("s:ObjSetParam(id, 'uK', 4)"); Assert.Equal(rev, o.ParamRev);
			Run("s:ObjSetParam(id, 'uK'); s:ObjSetParam(id, 'uTeam')"); Assert.Null(o.Params);
			Run("s:ObjSetParam(999, 'uK', 1)");
			Assert.Equal("ObjSetParam: 'uTeam' has 3 numbers, got 1", Fails("s:ObjSetParam(id, 'uTeam', 1)"));
			Assert.Contains("has no parameter 'uTeem'", Fails("s:ObjSetParam(id, 'uTeem', 1)"));
			Assert.Contains("'uK' needs 1 to 4 numbers", Fails("s:ObjSetParam(id, 'uK', 'x')"));
			Assert.Contains("has no material", Fails("s:ObjSetParam(s:NewObject(), 'uK', 1)"));
			Assert.Null(o.Params);
		}

		// ── lamps ──
		[Fact]
		public void HandlesAndNumbersOfLamps() {
			Run("s:AddLight(1, 0, 0, 1, 1, 1, 1); a = s:CreateLight { position = { 2, 0, 0 }, color = { 1, .5, 0 }, intensity = 4 }; s:AddLightRanged(3, 0, 0, 1, 1, 1, 1, 5)");
			var l = Scene._lights;
			Assert.Equal(new[] { 1.0, 2, 3 }, l.Select(x => x.X));
			Assert.Equal((4.0, 2.0, 0.0, 8.0, true), (l[1].R, l[1].G, l[1].B, l[1].Range, l[1].Linear));
			// only lamps of AddLight are counted
			Run("s:SetLightColor(1, 0, 1, 0, 7); s:SetLightColor(2, 9, 9, 9, 9); s:SetLightColor(-1, 9, 9, 9, 9)");
			Assert.Equal((4.0, 7.0, 1.0), (l[1].R, l[2].G, l[0].R));
			Run("s:ClearLights()");
			Assert.Equal(2.0, Assert.Single(l).X);
			Run("s:AddLight(5, 0, 0, 1, 1, 1, 1); s:SetLightColor(0, 0, 0, 3, 1); a:Set('position', { 6, 1, 2 }); a:Set { range = 0, intensity = 1 }");
			Assert.Equal((6.0, 0.0, 1.0, 3.0), (l[0].X, l[0].Range, l[0].R, l[1].B));
			Run("a:Dispose(); a:Dispose(); a:Set('range', 3)");
			Assert.Equal(5.0, Assert.Single(l).X);
			Run("s:ClearLights()"); Assert.Empty(l);
		}

		[Fact]
		public void WrongLampValues() {
			Assert.Equal("CreateLight: unknown key 'colour'. Did you mean 'color'?", Fails("s:CreateLight { colour = { 1, 1, 1 } }"));
			Assert.Equal("CreateLight: unknown type 'cone' (point, spot, rect)", Fails("s:CreateLight { type = 'cone' }"));
			Assert.Empty(Scene._lights);
			Run("a = s:CreateLight { type = 'point' }");
			Assert.StartsWith("Set: 'position' needs 3 numbers", Fails("a:Set { range = 2, position = { 1, 2 } }"));
			Assert.Equal(8.0, Scene._lights[0].Range);
			Assert.StartsWith("CreateLight: ", Fails("s:CreateLight(3)"));
			Assert.Equal("CreateLight: 'direction' has no length", Fails("s:CreateLight { direction = { 0, 0, 0 } }"));
			Assert.StartsWith("CreateLight: 'shadow' needs true or false", Fails("s:CreateLight { shadow = 1 }"));
			Assert.StartsWith("CreateLight: 'layers' needs a whole number", Fails("s:CreateLight { layers = -1 }"));
			Assert.Contains("needs a whole number as texture id", Fails("s:CreateLight { image = 1.5 }"));
		}

		[Fact]
		public void KindsOfLamps() {
			Run("a = s:CreateLight { type = 'spot', direction = { 0, 0, 2 }, inner = 60, outer = 30, image = 4, layers = 5, shadow = true }; b = s:CreateLight { type = 'rect', size = { 4, 2 } }; c = s:CreateLight { image = 4 }");
			var l = Scene._lights;
			Assert.Equal((1, 5, ~5u, true), (l[0].Kind, l[0].Image, l[0].Skip, l[0].Shadow));
			Assert.Equal((0.0, 0.0, 1.0, 0.0, 1.0, 0.0), (l[0].Dx, l[0].Dy, l[0].Dz, l[0].Ux, l[0].Uy, l[0].Uz));
			Assert.Equal(Math.Cos(Math.PI / 6), l[0].CosOut, 12); Assert.Equal(l[0].CosOut, l[0].CosIn);   // never wider inside
			Assert.True(l[0].Reaches(4) && l[0].Reaches(3) && !l[0].Reaches(2));
			Assert.Equal((2, 2.0, 1.0, 0), (l[1].Kind, l[1].HalfW, l[1].HalfH, l[1].Image));
			// straight down: an up of its own
			Assert.Equal(1, l[1].Ux * l[1].Ux + l[1].Uy * l[1].Uy + l[1].Uz * l[1].Uz, 12); Assert.Equal(0, l[1].Uy, 12);
			Assert.Equal((0, 0u), (l[2].Image, l[2].Skip));   // a point has no picture
			l[0] = l[0] with { ShadowTile = 3 };
			int rev = Scene._pictureRev;
			Run("a:Set('range', 3)"); Assert.Equal((3.0, 3), (l[0].Range, l[0].ShadowTile)); Assert.Equal(rev, Scene._pictureRev);
			Run("a:Set('image', nil)"); Assert.Equal(0, l[0].Image); Assert.NotEqual(rev, Scene._pictureRev);
			Run("a:Set { type = 'point', layers = 2 }"); Assert.Equal(0, l[0].Kind);
			Assert.Equal(2, Scene.TracedLights().Count);
		}

		// ── decals ──
		[Fact]
		public void Decals() {
			Run("a = s:CreateDecal { texture = 3, position = { 1, 2, 3 }, size = { 2, 4 }, layers = 2 }; b = s:CreateDecal { orm = 5, rotation = { 90, 0, 0 } }");
			var d = Scene._decals;
			Assert.Equal((3, -1, -1, 2u, 1.0, 1.0, 2.0, 0.25), (d[0].Texture, d[0].NormalMap, d[0].Orm, d[0].Layers, d[0].Opacity, d[0].Hx, d[0].Hy, d[0].Hz));
			void Axes(int i, params double[] want) { for (int k = 0; k < 9; k++) Assert.Equal(want[k], d[i].Axes[k], 12); }
			Axes(0, 1, 0, 0, 0, 0, 1, 0, 1, 0);      // on the floor
			Axes(1, 1, 0, 0, 0, 1, 0, 0, 0, -1);     // on a wall
			Run("a:Set('rotation', 90)"); Axes(0, 0, 0, -1, 1, 0, 0, 0, 1, 0);
			Run("b:Set('rotation', { 90, 0, 90 })"); Axes(1, 0, -1, 0, 1, 0, 0, 0, 0, -1);
			Assert.Equal("CreateDecal: unknown key 'textur'. Did you mean 'texture'?", Fails("s:CreateDecal { textur = 1 }"));
			Assert.StartsWith("Set: 'rotation' needs 1 or 3 numbers", Fails("a:Set { opacity = 0, rotation = { 1, 2 } }"));
			Assert.Equal(1.0, d[0].Opacity);
			Run("a:Dispose(); a:Dispose(); a:Set('opacity', .5)");
			Assert.Equal(5, Assert.Single(d).Orm);
		}
	}
}
