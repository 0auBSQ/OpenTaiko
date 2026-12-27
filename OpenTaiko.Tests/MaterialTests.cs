using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NLua;
using OpenTaiko;
using Xunit;
using Xunit.Abstractions;

namespace OpenTaikoTests {
	// materials without GL: keys, messages, block, program keys, files, reflection table
	public class MaterialTests {
		private readonly ITestOutputHelper _output;
		public MaterialTests(ITestOutputHelper output) { _output = output; }

		private sealed class Lines : TraceListener {
			private readonly ConcurrentQueue<string> _all = new();
			public override void Write(string? message) { }
			public override void WriteLine(string? message) => _all.Enqueue(message ?? "");
			public string[] With(string part) => _all.Where(l => l.Contains(part)).ToArray();
		}
		// other tests trace at the same time: look for one name only
		private static string[] Traced(string part, Action act) {
			var lines = new Lines();
			Trace.Listeners.Add(lines);
			try { act(); } finally { Trace.Listeners.Remove(lines); }
			return lines.With(part);
		}

		private static Material Make(params (string Key, object? Value)[] values) {
			var m = new Material(null, 3);
			m.Apply("CreateMaterial", values.Select(v => new KeyValuePair<string, object?>(v.Key, v.Value)), true);
			return m;
		}
		private static object?[] List(params object?[] v) => v;
		private static Dictionary<string, object?> Table(params (string, object?)[] v) => v.ToDictionary(e => e.Item1, e => e.Item2);
		private static string Error(Action act) => Assert.Throws<ArgumentException>(act).Message;
		private static string Error(params (string, object?)[] values) => Error(() => Make(values));

		// ── keys ──
		private static object? Example(MaterialKeys.Key k) => k.Kind switch {
			MaterialKeys.Kind.Number => Math.Clamp(0.4, k.Min, k.Max),
			MaterialKeys.Kind.Flag => k.Default![0] == 0,
			MaterialKeys.Kind.Color => List(0.25, 0.5, 0.75),
			MaterialKeys.Kind.Pair => List(50.0, 60.0),
			MaterialKeys.Kind.Word => k.Words![1],
			MaterialKeys.Kind.Map => 7.0,
			MaterialKeys.Kind.Name => "drum",
			MaterialKeys.Kind.Params => Table(("uSpeed", 4.0)),
			MaterialKeys.Kind.Textures => Table(("uMask", 9.0)),
			MaterialKeys.Kind.Code => Table(("surface", "s.metal = 1.0;")),
			_ => List("clearcoat"),
		};

		[Fact]
		public void EveryKeyIsReadAndGivenBack() {
			foreach (var k in MaterialKeys.All) {
				var m = Make((k.Name, Example(k)));
				switch (k.Kind) {
					case MaterialKeys.Kind.Color: Assert.Equal((0.25, 0.5, 0.75), m.Get(k.Name)); break;
					case MaterialKeys.Kind.Pair: Assert.Equal((50.0, 60.0), m.Get(k.Name)); break;
					case MaterialKeys.Kind.Map: Assert.Equal(7, m.Get(k.Name)); Assert.Equal(7, m.Maps[k.Slot].Tex); break;
					case MaterialKeys.Kind.Params: Assert.Equal(4.0, m.Get("uSpeed")); break;
					case MaterialKeys.Kind.Textures: Assert.Equal(9, m.Get("uMask")); Assert.Equal(9, m.Maps[13].Tex); break;
					case MaterialKeys.Kind.Code: Assert.Equal("s.metal = 1.0;", m.Code[1]); break;
					case MaterialKeys.Kind.Features: Assert.NotEqual(MatBits.None, m.WantWarm & MatBits.Coat); break;
					default: Assert.Equal(Example(k), m.Get(k.Name)); break;
				}
				// nil goes back to the default
				m.Set(k.Name, null);
				if (k.Kind is MaterialKeys.Kind.Params or MaterialKeys.Kind.Textures or MaterialKeys.Kind.Code or MaterialKeys.Kind.Features) {
					Assert.Equal((0, 0, "", MapUse.None), (m.Params.Count, m.TexNames.Length, string.Concat(m.Code), m.Maps[13]));
					Assert.Equal((0, "", ""), (m.UserBytes, m.ParamGlsl(), m.TextureGlsl()));
					if (k.Name == "warm") Assert.Equal(m.Want, m.WantWarm);
					continue;
				}
				Assert.Equal(new Material(null, 3).Get(k.Name), m.Get(k.Name));
			}
		}

		[Fact]
		public void TheKeysArePlanned() {
			// chapter 2.1 of the plan, and the four of 2.2
			const string planned = "model color opacity colorMap alphaMode alphaCutoff doubleSided normalMap normalScale normalGreenDown ormMap roughness metalness occlusionStrength emissive "
				+ "emissiveStrength emissiveMap vertexColor detailMap detailNormalMap detailScale detailStrength heightMap heightScale specular specularColor specularMap ior clearcoat clearcoatRoughness "
				+ "clearcoatMap clearcoatNormalMap sheenColor sheenRoughness sheenMap anisotropy anisotropyRotation anisotropyMap iridescence iridescenceThickness iridescenceIor iridescenceMap transmission "
				+ "transmissionMap attenuationColor attenuationDistance flowMap flowSpeed "
				+ "thickness thicknessMap bentNormalMap maskMap displacementMap displacementScale params textures code rayColor rayEmissive rayPattern name use warm";
			Assert.Equal(planned.Split(' ').Order(StringComparer.Ordinal), MaterialKeys.All.Select(k => k.Name).Order(StringComparer.Ordinal));
			Assert.Equal(Enumerable.Range(0, 13).Concat(Enumerable.Range(15, 6)), MaterialKeys.All.Where(k => k.Slot >= 0).Select(k => k.Slot));
		}

		[Fact]
		public void DefaultsAndModels() {
			var m = new Material();
			Assert.Equal((1.0, 0.0, 1.0, 1.0, 1.5, 0.5), (m.Rough, m.Metal, m.Opacity, m.Specular, m.Ior, m.Cutoff));
			Assert.Equal(MatBits.Lit | MatBits.Spec, m.Want);
			Assert.Equal(MatBits.Lit, Make(("specular", 0.0)).Want);
			Assert.Equal(MatBits.None, Make(("model", "unlit"), ("clearcoat", 1.0), ("metalness", 1.0)).Want);
			Assert.Equal(MatBits.Lit | MatBits.Spec | MatBits.Foliage, Make(("model", "foliage")).Want);
			Assert.Equal(MatBits.Lit | MatBits.Spec | MatBits.Skin, Make(("model", "skin")).Want);
			var cloth = Make(("model", "cloth"));
			Assert.Equal(((0.3, 0.3, 0.3), 0.5), (cloth.Get("sheenColor"), cloth.Get("specular")));
			Assert.Equal(MatBits.Lit | MatBits.Spec | MatBits.Sheen, cloth.Want);
			// a given value wins over the one of the model
			Assert.Equal(1.0, Make(("specular", 1.0), ("model", "cloth")).Get("specular"));
			Assert.Equal((200.0, 200.0), Make(("iridescenceThickness", 200.0)).Get("iridescenceThickness"));
		}

		[Fact]
		public void VertexColorAndAlphaModes() {
			foreach (var (given, mode, back) in new (object, int, object)[] { (true, 0, "color"), (false, -1, false), ("color", 0, "color"), ("occlusion", 1, "occlusion"), ("data", 2, "data") }) {
				var m = Make(("vertexColor", given));
				Assert.Equal(mode, m.VertexColor);
				Assert.Equal(back, m.Get("vertexColor"));
				Assert.Equal(mode >= 0, (m.Want & MatBits.VColor) != 0);
			}
			const MatBits all = MatBits.Cutout | MatBits.Blend | MatBits.Dither;
			foreach (var (mode, solid, holes) in new (string, MatBits, MatBits)[] { ("auto", MatBits.None, MatBits.Cutout), ("opaque", 0, 0), ("cut", MatBits.Cutout, MatBits.Cutout), ("blend", MatBits.Blend, MatBits.Blend), ("dither", MatBits.Dither, MatBits.Dither) }) {
				var m = Make(("alphaMode", mode));
				Assert.Equal((solid, holes), ((MatBits)m.Key(0, 0, false).Bits & all, (MatBits)m.Key(0, 0, true).Bits & all));
			}
			var glass = Make(("transmission", 1.0), ("opacity", 0.5));
			Assert.True(glass.Blends);
			Assert.Equal(MatBits.Blend, (MatBits)glass.Key(0, 0, true).Bits & all);
			Assert.Equal(0.1f, glass.Block[3], 6);
			var cut = Make(("transmission", 1.0), ("opacity", 0.5), ("alphaMode", "cut"));
			Assert.False(cut.Blends);
			Assert.Equal(0.5f, cut.Block[3]);
		}

		[Fact]
		public void GlassAndWater() {
			var glass = Make(("transmission", 1.0), ("ior", 1.33), ("thickness", 2.0), ("attenuationDistance", 4.0), ("attenuationColor", List(1.0, 0.5, 0.0)), ("transmissionMap", 3.0), ("detailMap", 4.0));
			int row = 4 * (12 + 2 * MaterialKeys.MAPS);
			Assert.Equal(new[] { 1f, 1.33f, 2f, 0.1f }, glass.Block[row..(row + 4)]);
			Assert.Equal(0f, glass.Block[row + 4]);
			Assert.Equal(-Math.Log(MaterialKeys.Linear(0.5)) / 4, glass.Block[row + 5], 5);
			Assert.True(float.IsFinite(glass.Block[row + 6]) && glass.Block[row + 6] > 1);
			// layers in the order of the maps
			Assert.Equal((0f, 1f, -1f), (glass.Block[36], glass.Block[row + 11], glass.Block[row + 7]));
			Assert.Equal(MatBits.None, glass.Want & MatBits.Thick);
			Assert.True(glass.ReadsScene);
			Assert.False(Make(("transmission", 1.0), ("alphaMode", "opaque")).ReadsScene);
			Assert.False(Make(("alphaMode", "blend"), ("opacity", 0.5)).ReadsScene);
			Assert.Equal(MatBits.None, Make(("transmission", 1.0), ("alphaMode", "opaque")).Want & MatBits.Transmit);

			Material Code(string glsl, string mode = "blend") => Make(("alphaMode", mode), ("code", Table(("surface", glsl))));
			Assert.True(Code("s.color = sceneColor(s.uv);").ReadsScene);
			Assert.True(Code("s.opacity = min(waterDepth (), 1.);").ReadsScene);
			Assert.False(Code("s.color = sceneColor(s.uv);", "opaque").ReadsScene);
			Assert.False(Code("s.color *= mySceneColor(s.uv);").ReadsScene);
			// a function of the stage with the same name stays its own
			Assert.False(Make(("alphaMode", "blend"), ("code", Table(("globals", "float waterDepth(){ return 1.; }"), ("surface", "s.opacity = waterDepth();")))).ReadsScene);
			var code = Code("s.color = sceneColor(s.uv);").Snippets!;
			Assert.Contains("#define SLOT_SCENE\n", code.Insert(ShaderSources.Full("material.frag"), true));
			Assert.DoesNotContain("SLOT_SCENE\n#", code.Insert(ShaderSources.Full("material.vert"), false));

			// the units of the copy are free then
			var copy = MaterialKeys.Clean(MatBits.Lit | MatBits.Blend | MatBits.SceneCopy | MatBits.ScreenAo | MatBits.Decals);
			Assert.Equal(MatBits.Lit | MatBits.Blend | MatBits.SceneCopy, copy);
			Assert.Equal(new[] { (0, "uTex"), (11, "uSceneDepth"), (13, "uSceneColor") }, MaterialKeys.UnitsOf(new MatKey((ulong)copy, 0)));
			Assert.Equal(MatBits.Lit, MaterialKeys.Clean(MatBits.Lit | MatBits.SceneCopy));
		}

		// ── messages ──
		[Fact]
		public void WrongCallsSaySo() {
			Assert.Equal("CreateMaterial: unknown key 'roughnes'. Did you mean 'roughness'?", Error(("roughnes", 1.0)));
			Assert.Equal("CreateMaterial: unknown key 'normalmap'. Did you mean 'normalMap'?", Error(("normalmap", 1.0)));
			Assert.Equal("CreateMaterial: unknown key 'metal'", Error(("metal", 1.0)));
			Assert.Equal("CreateMaterial: 'color' needs 3 numbers, got a string", Error(("color", "red")));
			Assert.Equal("CreateMaterial: 'color' needs 3 numbers, got 2 values", Error(("color", List(1.0, 1.0))));
			Assert.Equal("CreateMaterial: 'color' needs 3 numbers, got 3 values, not all of them numbers", Error(("color", List(1.0, "a", 1.0))));
			Assert.Equal("CreateMaterial: 'color' needs 3 numbers, got a number", Error(("color", 1.0)));
			Assert.Equal("CreateMaterial: 'roughness' needs a number, got true or false", Error(("roughness", true)));
			Assert.Equal("CreateMaterial: 'doubleSided' needs true or false, got a number", Error(("doubleSided", 1.0)));
			Assert.Equal("CreateMaterial: 'model' needs standard, unlit, cloth, foliage, skin, got 'metal'", Error(("model", "metal")));
			Assert.Equal("CreateMaterial: 'alphaMode' needs auto, opaque, cut, blend, dither, got a number", Error(("alphaMode", 2.0)));
			Assert.Equal("CreateMaterial: 'roughness' is not a number", Error(("roughness", double.NaN)));
			Assert.Equal("CreateMaterial: 'detailScale' is not a number", Error(("detailScale", double.PositiveInfinity)));
			Assert.Equal("CreateMaterial: 'color' is not a number", Error(("color", List(1.0, double.NaN, 0.0))));
			Assert.Equal("CreateMaterial: 'normalMap' needs a texture id or {tex = id}, got a string", Error(("normalMap", "a.png")));
			Assert.Equal("CreateMaterial: 'normalMap' needs a whole number as texture id, got 1.5", Error(("normalMap", 1.5)));
			Assert.Equal("CreateMaterial: unknown key 'normalMap.sclae'. Did you mean 'scale'?", Error(("normalMap", Table(("tex", 1.0), ("sclae", 2.0)))));
			Assert.Equal("CreateMaterial: 'normalMap.uv' needs 0 or 1", Error(("normalMap", Table(("tex", 1.0), ("uv", 2.0)))));
			Assert.Equal("CreateMaterial: 'use' knows no feature 'clearcote'. Did you mean 'clearcoat'?", Error(("use", List("clearcote"))));
			Assert.Equal("CreateMaterial: 'name' needs a string, got a number", Error(("name", 1.0)));
			Assert.Equal("Set: unknown key 'roughnes'. Did you mean 'roughness'?", Error(() => new Material().Set("roughnes", 1.0)));
			Assert.Equal("Get: unknown key 'roughnes'. Did you mean 'roughness'?", Error(() => new Material().Get("roughnes")));
			Assert.Equal("Set: a table expected, got a number", Error(() => new Material().Set(3.0)));
		}

		[Fact]
		public void WrongParamsTexturesAndSlots() {
			Assert.Equal("CreateMaterial: parameter 'uTime' is a name of the engine", Error(("params", Table(("uTime", 1.0)))));
			Assert.Equal("CreateMaterial: texture 'uTex' is a name of the engine", Error(("textures", Table(("uTex", 1.0)))));
			Assert.Equal("CreateMaterial: parameter 'speed' needs a name like uSpeed", Error(("params", Table(("speed", 1.0)))));
			Assert.Equal("CreateMaterial: 3 textures given, at most 2", Error(("textures", Table(("uA1", 1.0), ("uB1", 2.0), ("uC1", 3.0)))));
			Assert.Equal("CreateMaterial: 17 params given, at most 16", Error(("params", Enumerable.Range(0, 17).ToDictionary(i => "uP" + i, i => (object?)1.0))));
			Assert.Equal("CreateMaterial: 'uWet' needs 1 to 4 numbers, got 5 values", Error(("params", Table(("uWet", List(1.0, 1.0, 1.0, 1.0, 1.0))))));
			Assert.Equal("CreateMaterial: 'uWet' is a parameter and a texture", Error(("params", Table(("uWet", 1.0))), ("textures", Table(("uWet", 1.0)))));
			Assert.Equal("SetCode: unknown slot 'surfase' (position, surface, light, output, globals)", Error(() => new Material().SetCode("surfase", "")));
			Assert.Equal("CreateMaterial: unknown slot 'surfase' (position, surface, light, output, globals)", Error(("code", Table(("surfase", "")))));

			var m = Make(("params", Table(("uWet", 1.0), ("uGlowCol", List(1.0, 0.5, 0.0)))));
			Assert.Equal("ObjSetParam: material of object 12 has no parameter 'uTeam'", Error(() => m.ObjectParam(12, "uTeam", 1)));
			Assert.Equal("ObjSetParam: 'uWet' has 1 number, got 2", Error(() => m.ObjectParam(12, "uWet", 1, 2)));
			Assert.Equal("ObjSetParam: 'uWet' is not a number", Error(() => m.ObjectParam(12, "uWet", double.NaN)));
			Assert.Null(m.ObjectParam(12, "uWet"));
			Assert.Equal(new[] { 1f, 2f, 3f }, m.ObjectParam(12, "uGlowCol", 1, 2, 3));
			Assert.Equal("Set: 'uGlowCol' has 3 numbers, got 1", Error(() => m.Set("uGlowCol", 1.0)));
			Assert.Equal("Set: 18 params given, at most 16", Error(() => m.Apply("Set", Table(("params", Enumerable.Range(0, 16).ToDictionary(i => "uP" + i, i => (object?)1.0))))));
			Assert.Equal("Set: 'uWet' is a parameter and a texture", Error(() => m.Apply("Set", Table(("textures", Table(("uWet", 1.0)))))));
		}

		[Fact]
		public void OwnersAreChecked() {
			using var a = new Lua3DScene(); using var b = new Lua3DScene();
			var m = new Material(a, 0);
			m.CheckOwner(a);
			Assert.Equal("ObjSetMaterial: this material belongs to another scene", Error(() => m.CheckOwner(b)));
			var seen = new List<MatChange>();
			m.Changed = (_, c) => seen.Add(c);
			m.Dispose(); m.Dispose();
			Assert.Equal(new[] { MatChange.Disposed }, seen);
			Assert.Equal("ObjSetMaterial: material #0 is disposed", Error(() => m.CheckOwner(a)));
			m.Set("roughness", 0.5).SetCode("surface", "x");
			Assert.Equal(1.0, m.Rough);
		}

		[Fact]
		public void LimitsAreToldOnce() {
			Material m = null!;
			var lines = Traced("material limits_wood", () => {
				m = Make(("roughness", 3.0), ("name", "limits_wood"), ("ior", 0.5), ("color", List(2.0, -1.0, 0.0)));
				m.Set("roughness", 4.0);
			});
			Assert.Equal(new[] { "material limits_wood: roughness 3 limited to 1", "material limits_wood: ior 0.5 limited to 1", "material limits_wood: color -1 limited to 0" }, lines);
			Assert.Equal((1.0, 1.0), (m.Rough, m.Ior));
			Assert.Equal((2.0, 0.0, 0.0), m.Get("color"));
			Assert.Equal(-4.0, Make(("normalScale", -9.0)).NormalScale);
		}

		[Fact]
		public void MissingTexturesAreLeftOut() {
			var m = Make(("name", "missing_wood"), ("normalMap", 17.0), ("heightMap", 5.0), ("sheenMap", 6.0), ("textures", Table(("uMask", 8.0))));
			var there = new Dictionary<int, TexKind> { [5] = TexKind.Color, [6] = TexKind.Color };
			TexKind Kind(int id) => there.GetValueOrDefault(id, TexKind.Missing);
			var lines = Traced("material missing_wood", () => {
				Assert.True(m.CheckMaps(Kind)); Assert.False(m.CheckMaps(Kind));
			});
			// sheen holds a colour, so only the height map is told
			Assert.Equal(new[] { "material missing_wood: normalMap 17 is not a texture yet", "material missing_wood: heightMap 5 was loaded as \"color\", it needs kind = \"data\"",
				"material missing_wood: uMask 8 is not a texture yet" }, lines);
			Assert.False(m.MapOn(1)); Assert.True(m.MapOn(6));
			int rev = m.MapRev;
			there[17] = TexKind.Unknown; there.Remove(5);
			Assert.True(m.CheckMaps(Kind));
			Assert.True(m.MapOn(1)); Assert.Equal(rev + 1, m.MapRev);
			// the sheen layer moves up when the height map goes
			Assert.Equal((-1f, 0f), (m.Block[38], m.Block[42]));
			Assert.Equal(MatBits.NormalMap | MatBits.Height, m.Want & (MatBits.NormalMap | MatBits.Height));
		}

		[Fact]
		public void CompileErrorsNameSlotAndLine() {
			Assert.Equal("material wood, surface, line 7: 'emissve' : no such field in structure", MaterialKeys.CompileError("wood", "ERROR: 2:7: 'emissve' : no such field in structure\nERROR: 1 compilation errors.\n"));
			Assert.Equal("material wood, position, line 2: syntax error", MaterialKeys.CompileError("wood", "1:2(14): error: syntax error"));
			Assert.Equal("material wood, globals, line 1: 'x' : undeclared identifier", MaterialKeys.CompileError("wood", "WARNING: 0:3: something\nERROR: 5:1: 'x' : undeclared identifier\r\n"));
			Assert.Equal("material wood: shader line 40: bad", MaterialKeys.CompileError("wood", "ERROR: 0:40: bad"));
			Assert.Equal("material wood: link failed", MaterialKeys.CompileError("wood", "link failed\nmore"));
		}

		// ── block ──
		[Fact]
		public void BlockEqualsTheWrittenOne() {
			var m = Make(("color", List(1.0, 0.5, 0.0)), ("opacity", 0.25), ("roughness", 0.4), ("metalness", 0.75), ("occlusionStrength", 0.5), ("alphaCutoff", 0.3),
				("emissive", List(0.0, 1.0, 0.5)), ("emissiveStrength", 4.0), ("normalScale", 2.0), ("normalGreenDown", true),
				("specularColor", List(0.5, 1.0, 1.0)), ("specular", 0.8), ("ior", 2.0), ("clearcoat", 0.9), ("clearcoatRoughness", 0.1),
				("sheenColor", List(1.0, 0.0, 0.5)), ("sheenRoughness", 0.6), ("anisotropy", 0.7), ("anisotropyRotation", 90.0), ("heightScale", 0.05),
				("iridescence", 0.2), ("iridescenceThickness", List(200.0, 300.0)), ("iridescenceIor", 1.4), ("detailScale", 8.0), ("detailStrength", 0.5),
				("heightMap", 3.0), ("clearcoatMap", 4.0), ("iridescenceMap", 5.0),
				("colorMap", Table(("tex", 1.0), ("scale", 2.0), ("offset", List(0.25, 0.5)))),
				("normalMap", Table(("tex", 2.0), ("uv", 1.0), ("scale", List(2.0, 3.0)), ("rotate", 90.0))));
			const float half = 0.21404114f;
			float[] want = new float[228];
			new[] {
				1, half, 0, 0.25f,
				0.4f, 0.75f, 0.5f, 0.3f,
				0, 4, 4 * half, -2,
				half, 1, 1, 0.8f,
				1 / 9f, 0.9f, 0.1f, 2,
				1, 0, half, 0.6f,
				0.7f, 0, 1, 0.05f,
				0.2f, 200, 300, 1.4f,
				8, 0.5f, 0.5f, 0,
				-1, -1, 0, -1,
				1, -1, -1, -1,
				2, -1, -1, -1,
				2, 0, 0.25f, 0,
				0, 2, 0.5f, 0,
				0, 3, 0, 1,
				-2, 0, 0, 0,
			}.CopyTo(want, 0);
			for (int i = 2; i < 21; i++) { want[48 + i * 8] = 1; want[48 + i * 8 + 5] = 1; }
			new[] { 0, 2, 0, 0.1f, 0, 0, 0, -1, 0, 0.1f, -1, -1 }.CopyTo(want, 216);
			Assert.Equal(912, m.Block.Length * 4);
			for (int i = 0; i < want.Length; i++) Assert.True(Math.Abs(want[i] - m.Block[i]) <= 1e-6f * Math.Max(1, Math.Abs(want[i])), $"float {i}: {m.Block[i]}, expected {want[i]}");
			m.SetTwoChannel(true);
			Assert.Equal(1, m.Block[35]);
			// a scale of 0 keeps the green direction
			m.Set("normalScale", 0.0);
			Assert.True(m.Block[11] < 0 && m.Block[11] > -1e-5);
			m.Set("normalScale", -1.0);
			Assert.Equal((1f, -1f), (m.Block[11], m.Block[19]));
		}

		[Fact]
		public void ColoursUseTheExactCurve() {
			Assert.Equal(0, MaterialKeys.Linear(0));
			Assert.Equal(1, MaterialKeys.Linear(1), 12);
			Assert.Equal(0.04 / 12.92, MaterialKeys.Linear(0.04), 12);
			Assert.Equal(0.2140411, MaterialKeys.Linear(0.5), 7);
			Assert.Equal(-1 / 12.92, MaterialKeys.Linear(-1), 12);
			Assert.Equal(Math.Pow(3.055 / 1.055, 2.4), MaterialKeys.Linear(3), 12);
			Assert.All(Make(("color", List(10000.0, 10000.0, 10000.0)), ("emissive", List(10000.0, 0.0, 0.0)), ("emissiveStrength", 10000.0)).Block, v => Assert.True(float.IsFinite(v)));
		}

		[Fact]
		public void OnlyWhatChangedIsReported() {
			var m = Make(("roughness", 0.5), ("normalMap", 1.0));
			var seen = new List<MatChange>();
			m.Changed = (who, c) => { Assert.Same(m, who); seen.Add(c); };
			MatChange After(Action act) { seen.Clear(); act(); return seen.Count == 0 ? MatChange.None : Assert.Single(seen); }
			int block = m.BlockRev, maps = m.MapRev;
			Assert.Equal(MatChange.None, After(() => m.Set("roughness", 0.5)));
			Assert.Equal((block, maps), (m.BlockRev, m.MapRev));
			Assert.Equal(MatChange.Block | MatChange.Traced, After(() => m.Set("roughness", 0.4)));
			Assert.Equal(block + 1, m.BlockRev);
			Assert.Equal(MatChange.Block, After(() => m.Set("heightScale", 0.1)));
			Assert.Equal(MatChange.Block | MatChange.Bits | MatChange.Traced, After(() => m.Set("clearcoat", 0.4)));
			// back to 0: the same program
			Assert.Equal(MatChange.Block | MatChange.Traced, After(() => m.Set("clearcoat", 0.0)));
			Assert.Equal(MatChange.Maps | MatChange.Traced, After(() => m.Set("normalMap", 2.0)));
			Assert.Equal(maps + 1, m.MapRev);
			Assert.Equal(MatChange.Maps | MatChange.Traced, After(() => m.Set("normalMap", null)));
			Assert.NotEqual(MatBits.None, m.Want & MatBits.NormalMap);
			Assert.Equal(MatChange.Traced, After(() => m.Set("rayPattern", "wood")));
			// another program or uVColor, the same Want
			Assert.Equal(MatChange.Bits | MatChange.Traced, After(() => m.Set("alphaMode", "opaque")));
			Assert.Equal(MatChange.Bits, After(() => m.Set("vertexColor", true)));
			Assert.Equal(MatChange.Bits, After(() => m.Set("vertexColor", "occlusion")));
			Assert.Equal(MatChange.None, After(() => m.Set("vertexColor", "occlusion")));
			Assert.Equal(MatChange.Bits, After(() => m.Set("warm", "sheenColor")));
			Assert.Equal(MatChange.None, After(() => m.Set("params", null)));
			m.Apply("Set", Table(("params", Table(("uWet", 1.0), ("uDry", 2.0))), ("textures", Table(("uMask", 1.0))), ("code", Table(("light", "x"), ("output", "y")))));
			Assert.Equal(MatChange.Params | MatChange.Code, After(() => m.Set("params", null)));
			Assert.Equal(MatChange.Maps | MatChange.Code, After(() => m.Set("textures", null)));
			Assert.Equal(MatChange.Code, After(() => m.Set("code", null)));
			Assert.Equal(0, m.CodeId);
			// an error changes nothing
			block = m.BlockRev;
			Assert.Throws<ArgumentException>(() => m.Apply("Set", Table(("roughness", 0.1), ("nothing", 1.0))));
			Assert.Equal((0.4, block), (m.Rough, m.BlockRev));
			// made again: kept bits are gone
			m.Apply("LoadMaterial", Table(("roughness", 0.4)), true);
			Assert.Equal(MatBits.Lit | MatBits.Spec, m.Want);
		}

		// ── programs ──
		private static readonly string[] Defines = ("LIT SPEC NORMALMAP ORMMAP EMISMAP CUTOUT BLEND DITHER ONESIDE UVX TANGENTS UV2 VCOLOR LAYERS DETAIL HEIGHT COAT SHEEN ANISO FILM FOLIAGE SKIN FRAME THICK BENT DISPLACE MASKS "
			+ "SHADOWS ENV ENV8 GRID FOG_LIN FOG_SKY SLOT_OUTPUT TONE PROP_PEERS TRANSMIT FLOW").Split(' ');
		// left needs right
		private static readonly (string, string)[] Needs = {
			("NORMALMAP", "FRAME"), ("DETAIL", "LAYERS"), ("HEIGHT", "LAYERS FRAME"), ("COAT", "SPEC"), ("SHEEN", "SPEC"), ("ANISO", "SPEC FRAME"), ("FILM", "SPEC"), ("SPEC", "LIT"), ("FOLIAGE", "LIT"), ("SKIN", "LIT"),
			("ENV8", "ENV"), ("ENV", "LIT"), ("SHADOWS", "LIT"), ("GRID", "LIT"), ("TANGENTS", "FRAME"), ("UV2", "UVX"), ("TRANSMIT", "LIT BLEND"), ("FLOW", "LAYERS"),
			("THICK", "LIT"), ("BENT", "LIT LAYERS FRAME"), ("DISPLACE", "LAYERS"), ("MASKS", "LAYERS"),
		};

		private static void CheckKey(MatKey key, string[] textures, HashSet<ulong> seen) {
			if (!seen.Add(key.Bits)) return;
			var lines = key.Defines(24, true, true).Split('\n', StringSplitOptions.RemoveEmptyEntries);
			Assert.All(lines, l => Assert.Matches(@"^#define ([A-Z0-9_]+|TONE [0-4]|PROP_PEERS 24)$", l));
			var on = lines.Select(l => l.Split(' ')[1]).ToHashSet();
			Assert.Equal(lines.Length, on.Count);
			Assert.Empty(on.Except(Defines));
			foreach (var (left, right) in Needs) if (on.Contains(left)) Assert.True(on.IsSupersetOf(right.Split(' ')), $"{left} without {right}: {key}");
			Assert.True(new[] { "CUTOUT", "BLEND", "DITHER" }.Count(on.Contains) <= 1);
			Assert.False(on.Contains("FOLIAGE") && on.Contains("SKIN"));
			var units = MaterialKeys.UnitsOf(key, textures);
			Assert.Equal(units.Count, units.Select(u => u.Unit).Distinct().Count());
			Assert.All(units, u => Assert.InRange(u.Unit, 0, 15));
			Assert.Null(MaterialKeys.UnitError("water", units));
			foreach (var (define, unit) in new[] { ("NORMALMAP", 1), ("ORMMAP", 2), ("EMISMAP", 3), ("LAYERS", 4), ("ENV", 7), ("SPEC", 9), ("SHADOWS", 10), ("GRID", 12) })
				Assert.Equal(on.Contains(define), units.Any(u => u.Unit == unit));
		}

		[Fact]
		public void NoSetOfKeysGivesAnUnknownProgram() {
			var tables = Table(("uMask", 1.0), ("uDirt", 2.0));
			var features = new (string, object?)[][] {
				new[] { ("normalMap", (object?)1.0) }, new[] { ("ormMap", (object?)1.0), ("metalness", 1.0) }, new[] { ("emissiveMap", (object?)1.0) }, new[] { ("detailMap", (object?)1.0) },
				new[] { ("detailNormalMap", (object?)1.0) }, new[] { ("heightMap", (object?)1.0) }, new[] { ("clearcoat", (object?)1.0) }, new[] { ("clearcoatNormalMap", (object?)1.0) },
				new[] { ("sheenColor", (object?)List(1.0, 1.0, 1.0)) }, new[] { ("anisotropy", (object?)1.0), ("transmission", 1.0) }, new[] { ("iridescence", (object?)1.0) },
				new[] { ("colorMap", (object?)Table(("tex", 1.0), ("uv", 1.0))) }, new[] { ("specular", (object?)0.0) }, new[] { ("vertexColor", (object?)true), ("doubleSided", false) },
			};
			var frames = new[] { MatBits.None, MatBits.Shadows, MatBits.Shadows | MatBits.Env | MatBits.Grid | MatBits.FogLin | MatBits.FogSky | (MatBits)(3u << 28), (MatBits)(5u << 28) | MatBits.Grid };
			var batches = new[] { MatBits.None, MatBits.Tangents | MatBits.Uv2 | MatBits.VColor, MatBits.Uvx | MatBits.Peers | MatBits.Tangents };
			var seen = new HashSet<ulong>(); int sets = 0;
			for (int set = 0; set < 1 << features.Length; set++) {
				var values = features.Where((_, i) => (set >> i & 1) != 0).SelectMany(f => f).ToList();
				foreach (var (i, key) in new[] { "thicknessMap", "bentNormalMap", "maskMap", "displacementMap" }.Index()) if ((set * (2 * i + 3) >> 3 & 1) != 0) values.Add((key, 1.0));
				// models and alpha modes take turns, every pair comes up often
				values.Add(("model", MaterialKeys.All[MaterialKeys.Index("model")].Words![set * 7 % 5]));
				values.Add(("alphaMode", MaterialKeys.All[MaterialKeys.Index("alphaMode")].Words![set * 3 / 5 % 5]));
				var m = Make(values.ToArray());
				foreach (var f in frames) foreach (var b in batches) CheckKey(m.Key(f, b, (set & 1) != 0), new[] { "uDirt", "uMask" }, seen);
				sets++;
			}
			// each key alone, and all at once
			foreach (var k in MaterialKeys.All) CheckKey(Make((k.Name, Example(k))).Key(frames[2], batches[1], true), Array.Empty<string>(), seen);
			CheckKey(Make(MaterialKeys.All.Where(k => k.Name != "model").Select(k => (k.Name, Example(k))).ToArray()).Key(frames[2], batches[1] | batches[2], true, true), new[] { "uDirt", "uMask" }, seen);
			_output.WriteLine($"{sets} sets of keys, {seen.Count} programs");
			Assert.True(seen.Count > 10000);
		}

		[Fact]
		public void TooManyUnitsAreNamed() {
			var units = Enumerable.Range(0, 17).Select(i => (i, "uT" + i)).ToList();
			Assert.Equal($"material water: 17 texture units needed, 16 available: {string.Join(", ", units.Select(u => u.Item2))}. Remove a map", MaterialKeys.UnitError("water", units));
			Assert.Equal((15, 14), (MaterialKeys.UserUnit(0), MaterialKeys.UserUnit(1)));
		}

		[Fact]
		public void KeyFollowsTheBatch() {
			var m = Make(("normalMap", Table(("tex", 1.0), ("uv", 1.0))), ("vertexColor", true));
			var none = m.Key(0, 0, false); var full = m.Key(0, MatBits.Tangents | MatBits.Uv2 | MatBits.VColor, false);
			Assert.False(none.Has(MatBits.Tangents) || none.Has(MatBits.Uv2) || none.Has(MatBits.VColor));
			Assert.True(none.Has(MatBits.Uvx) && full.Has(MatBits.Tangents | MatBits.Uv2 | MatBits.VColor));
			var plain = new Material();
			Assert.False(plain.Key(0, MatBits.Tangents | MatBits.Uv2 | MatBits.VColor, false).Has(MatBits.Tangents));
			Assert.True(plain.Key(0, MatBits.Uvx, false).Has(MatBits.Uvx));
			Assert.True(plain.Key(0, MatBits.Skinned, false).Has(MatBits.Skinned));
			Assert.Equal("#define LIT\n#define SPEC\n#define TONE 0\n", plain.Key((MatBits)(1u << 28), 0, false).Defines());
			Assert.Equal("Lit Spec", plain.Key(0, 0, false).ToString());
			Assert.Equal(plain.Key(0, 0, false), new Material().Key(0, 0, false));
		}

		[Fact]
		public void WarmAndUseAddBits() {
			var m = Make(("warm", List("clearcoat", "normalMap")));
			Assert.Equal(MatBits.Lit | MatBits.Spec, m.Want);
			var later = m.Key(0, 0, false, true);
			m.Apply("Set", Table(("clearcoat", 0.5), ("normalMap", 4.0)));
			Assert.Equal(later, m.Key(0, 0, false));
			Assert.NotEqual(MatBits.None, Make(("use", "clearcoat")).Want & MatBits.Coat);
		}

		[Fact]
		public void MapsBeyondTheFirstOnes() {
			// bits over 31 are kept through a table of values
			Assert.NotEqual(MatBits.None, Make(("use", List("thickness", "clearcoat"))).Want & MatBits.Thick);
			Assert.NotEqual(MatBits.None, Make(("use", "maskMap")).Want & MatBits.Masks);
			Assert.Equal(MatBits.None, Make(("use", "maskMap")).Want & MatBits.Thick);
			Assert.NotEqual(MatBits.None, Make(("warm", "displacementMap")).WantWarm & MatBits.Displace);
			Assert.Equal(MatBits.None, Make(("warm", "displacementMap")).Want & MatBits.Displace);
			// a map alone counts as thickness 1
			int more = 4 * (14 + 2 * MaterialKeys.MAPS);
			Assert.Equal((0f, 0.5f), (Make().Block[more], Make(("thickness", 0.5)).Block[more]));
			Assert.Equal((1f, 0.5f), (Make(("thicknessMap", 3.0)).Block[more], Make(("thicknessMap", 3.0), ("thickness", 0.5)).Block[more]));
			Assert.Equal(MatBits.None, Make(("model", "unlit"), ("thickness", 1.0), ("bentNormalMap", 2.0)).Want & (MatBits.Thick | MatBits.Bent));
			var m = Make(("displacementMap", 4.0), ("displacementScale", -0.25), ("maskMap", 5.0));
			Assert.Equal((-0.25f, true), (m.Block[more + 1], m.Displaces));
			Assert.Equal(0.25, m.Reach, 6);
			Assert.Equal((0f, false), ((float)Make(("displacementScale", 2.0)).Reach, Make(("displacementScale", 2.0)).Displaces));
			// layers in the order of the maps
			Assert.Equal(1, m.Block[more + 2]);
			m.Set("maskMap", null);
			Assert.Equal(0, m.Block[more + 2]);
		}

		[Fact]
		public void CoverTakesTheNearestProgram() {
			MatKey K(MatBits b, int code = 0) => new((ulong)b, code);
			const MatBits std = MatBits.Lit | MatBits.Spec;
			var ready = new[] { K(std | MatBits.Coat | MatBits.Sheen), K(std | MatBits.Coat), K(std, 4), K(MatBits.Lit), K(std | MatBits.Cutout) };
			Assert.Equal(ready[1], MaterialKeys.Cover(K(std), ready));
			Assert.Equal(ready[4], MaterialKeys.Cover(K(std | MatBits.Cutout), ready));
			Assert.Null(MaterialKeys.Cover(K(std | MatBits.Film), ready));
			Assert.Null(MaterialKeys.Cover(K(std, 4), ready));
		}

		[Fact]
		public void CodeGivesAProgramOfItsOwn() {
			var a = Make(("params", Table(("uSpeed", 4.0)))); var b = Make(("params", Table(("uSpeed", 4.0))));
			Assert.Equal(0, a.CodeId);   // values alone need none
			a.SetCode("surface", "s.metal = uSpeed;"); b.SetCode("surface", "s.metal = uSpeed;");
			Assert.True(a.CodeId > 0);
			Assert.Equal(a.CodeId, b.CodeId);
			int rev = a.CodeRev, values = a.ParamRev;
			a.Set("uSpeed", 5.0);
			Assert.Equal((rev, values + 1), (a.CodeRev, a.ParamRev));
			a.Apply("Set", Table(("params", Table(("uSpeed", List(1.0, 2.0))))));
			Assert.NotEqual(a.CodeId, b.CodeId);
			b.SetCode("light", "s.metal = uSpeed;").SetCode("surface", "");
			Assert.NotEqual(0, b.CodeId);
			b.SetCode("light", null);
			Assert.Equal(0, b.CodeId);
		}

		[Fact]
		public void ParamsFollowStd140() {
			var m = Make(("params", Table(("uE", 9.0), ("uA1", 1.0), ("uB1", List(2.0, 3.0, 4.0)), ("uC1", 5.0), ("uD1", List(6.0, 7.0)))), ("textures", Table(("uMask", 3.0), ("uDirt", 4.0))));
			Assert.Equal("layout(std140) uniform User { float uA1; vec3 uB1; float uC1; vec2 uD1; float uE; };\n", m.ParamGlsl());
			Assert.Equal(new[] { 0, 16, 28, 32, 40 }, m.Params.Values.Select(p => p.Offset));
			Assert.Equal(48, m.UserBytes);
			Assert.Equal(new float[] { 1, 0, 0, 0, 2, 3, 4, 5, 6, 7, 9, 0 }, m.UserBlock());
			Assert.Equal(new float[] { 1, 0, 0, 0, 8, 8, 8, 5, 6, 7, 9, 0 }, m.UserBlock(new Dictionary<string, float[]> { ["uB1"] = new float[] { 8, 8, 8 }, ["uE"] = new float[2] }));
			Assert.Equal("uniform sampler2D uDirt;\nuniform sampler2D uMask;\n", m.TextureGlsl());
			Assert.Equal((4, 3), (m.Maps[13].Tex, m.Maps[14].Tex));
			Assert.Equal(256, Make(("params", Enumerable.Range(0, 16).ToDictionary(i => "uP" + i, i => (object?)List(1.0, 1.0, 1.0, 1.0)))).UserBytes);
			Assert.Equal(("", 0), (new Material().ParamGlsl(), new Material().UserBytes));
		}

		[Fact]
		public void MapsTurnLikeModelFiles() {
			// scale, turn, offset; a positive turn moves u towards smaller v
			var (u, v) = Material.Rows(new MapUse(1, 0, 2, 3, 0.1f, 0.2f, 30));
			double c = Math.Cos(Math.PI / 6), s = 0.5, x = 0.3, y = 0.7;
			var p = new Vector4((float)x, (float)y, 1, 0);
			Assert.Equal(c * 2 * x + s * 3 * y + 0.1, Vector4.Dot(u, p), 6);
			Assert.Equal(c * 3 * y - s * 2 * x + 0.2, Vector4.Dot(v, p), 6);
		}

		// ── Lua ──
		[Fact]
		public void LuaValuesArrive() {
			using var lua = new Lua();
			var m = new Material(null, 1);
			lua["m"] = m;
			lua.DoString("m:Set('color', {1, .5, 0}) m:Set('roughness', 1) m:Set{roughness = .25, normalMap = {tex = 4, scale = {2, 3}}, params = {uWet = 1, uGlowCol = {1, 2, 3}}, use = {'clearcoat'}}");
			lua.DoString("m:SetCode('surface', 's.metal = 1.0;'):Set('uWet', 2):Set('doubleSided', false):Set('vertexColor', 'data')");
			Assert.Equal((1.0, 0.5, 0.0), m.Get("color"));
			Assert.Equal((0.25, 4, 2f, 3f, 2.0), (m.Rough, m.Maps[1].Tex, m.Maps[1].Su, m.Maps[1].Sv, m.Get("uWet")));
			Assert.False(m.DoubleSided);
			var got = lua.DoString("local r, g, b = m:Get('color') local u, v, w = m:Get('uGlowCol') return r, g, b, u, v, w, m:Get('roughness'), m:Get('colorMap'), m:Get('normalMap'), m:Get('vertexColor')");
			Assert.Equal(new object?[] { 1.0, 0.5, 0.0, 1.0, 2.0, 3.0, 0.25, null, 4L, "data" }, got.Select(v => v is double d ? Math.Round(d, 6) : v));
			lua.DoString("m:Set('normalMap', nil) m:Set('color', nil) m:Set{}");
			Assert.Null(m.Get("normalMap"));
			Assert.Equal((1.0, 1.0, 1.0), m.Get("color"));
			string? Fail(string code) => Assert.ThrowsAny<Exception>(() => lua.DoString(code)).InnerException?.Message;
			Assert.Equal("Set: 'color' needs 3 numbers, got an empty table", Fail("m:Set('color', {})"));
			Assert.Equal("Set: unknown key 'colour'. Did you mean 'color'?", Fail("m:Set{colour = {1, 1, 1}}"));
			Assert.Equal("Set: a table expected, got a number", Fail("m:Set(5)"));
			Assert.Equal("Set: names and values expected, got a list", Fail("m:Set{1, 2}"));
			lua.DoString("m:Dispose() m:Dispose()");
			Assert.Equal(-1, m.Id);
		}

		// ── files ──
		private static Material FromJson(string json, List<MapFile>? files = null, Material? into = null, string shown = "props/drum.json") {
			var m = into ?? new Material(null, 5);
			MaterialFile.Read(m, Encoding.UTF8.GetBytes(json), shown, f => { files?.Add(f); return f.Path.EndsWith("none.png") ? -1 : 100 + (files?.Count ?? 0); }, f => f.EndsWith("worn.glsl") ? "// " + f : null);
			return m;
		}

		[Fact]
		public void FileHasTheSameKeys() {
			var files = new List<MapFile>();
			var m = FromJson("""
				{
				  "color": [1, 0.5, 0], "roughness": 0.4, "clearcoat": 1, "colorMap": "wood.png", "model": "skin", "doubleSided": false,
				  "normalMap": {"file": "wood_n.png", "uv": 1, "wrap": "clamp", "filter": "linear", "scale": [2, 2], "maxSize": 1024},
				  "detailMap": {"file": "../fine.png", "wrap": ["repeat", "mirror"]}, "sheenMap": "none.png",
				  "params": {"uWet": 0.5}, "textures": {"uMask": {"file": "mask.png", "kind": "data"}, "uDirt": "dirt.png"}, "code": {"surface": "look/worn.glsl"}, "emissive": null
				}
				""", files);
			Assert.Equal("drum", m.Name);
			Assert.Equal((0.4, 1.0, false), (m.Rough, m.Coat, m.DoubleSided));
			Assert.Equal(new[] {
				new MapFile("props/wood.png", false, null, null, null, 0), new MapFile("props/wood_n.png", true, "clamp", "clamp", "linear", 1024), new MapFile("props/../fine.png", false, "repeat", "mirror", null, 0),
				new MapFile("props/none.png", false, null, null, null, 0), new MapFile("props/mask.png", true, null, null, null, 0), new MapFile("props/dirt.png", false, null, null, null, 0),
			}, files);
			Assert.Equal(new MapUse(102, 1, 2, 2), m.Maps[1]);
			Assert.Equal((-1, 106, 105), (m.Maps[10].Tex, m.Maps[13].Tex, m.Maps[14].Tex));
			Assert.Equal("// props/look/worn.glsl", m.Code[1]);
			Assert.Equal("glass", FromJson("{\"name\": \"glass\"}").Name);
			Assert.Equal("wood.png", Files("{\"colorMap\": \"wood.png\"}", "drum.json")[0].Path);
		}
		private static List<MapFile> Files(string json, string shown) { var f = new List<MapFile>(); FromJson(json, f, null, shown); return f; }

		[Fact]
		public void FileErrorsNameTheLine() {
			string Fail(string json) => Error(() => FromJson(json));
			Assert.Equal("LoadMaterial props/drum.json, line 4: unknown key 'metal'", Fail("{\n\"roughness\": 1,\r\n\n\"metal\": 1 }"));
			Assert.Equal("LoadMaterial props/drum.json, line 2: 'color' needs 3 numbers, got a string", Fail("{\n\"color\": \"red\"}"));
			Assert.Equal("LoadMaterial props/drum.json, line 3: unknown key 'normalMap.wrp'. Did you mean 'wrap'?", Fail("{\"normalMap\": {\n\"file\": \"a.png\",\n\"wrp\": 1}}"));
			Assert.Equal("LoadMaterial props/drum.json, line 3: 'normalMap.uv' needs 0 or 1", Fail("{\"normalMap\": {\n\"file\": \"a.png\",\n\"uv\": 3}}"));
			Assert.Equal("LoadMaterial props/drum.json, line 2: 'normalMap.wrap' needs repeat, clamp, mirror, got 'clmp'", Fail("{\"normalMap\": {\"file\": \"a.png\",\n\"wrap\": \"clmp\"}}"));
			Assert.Equal("LoadMaterial props/drum.json, line 1: 'normalMap' needs a file name or {\"file\": name}, got a number", Fail("{\"normalMap\": 4}"));
			Assert.Equal("LoadMaterial props/drum.json, line 2: parameter 'uTime' is a name of the engine", Fail("{\"params\": {\n\"uTime\": 1}}"));
			Assert.Equal("LoadMaterial props/drum.json, line 2: shader file 'x.glsl' not found", Fail("{\"code\": {\n\"light\": \"x.glsl\"}}"));
			Assert.Equal("LoadMaterial props/drum.json, line 2: unknown slot 'lihgt' (position, surface, light, output, globals)", Fail("{\"code\": {\n\"lihgt\": \"worn.glsl\"}}"));
			Assert.Equal("LoadMaterial props/drum.json, line 2: 'roughness' is given twice", Fail("{\"roughness\": 1,\n\"roughness\": 1}"));
			Assert.Equal("LoadMaterial props/drum.json, line 1: 'roughness' is not a number", Fail("{\"roughness\": 1e999}"));
			Assert.Equal("LoadMaterial props/drum.json: an object { } expected", Fail("[1]"));
			Assert.Equal("LoadMaterial props/drum.json, line 1: 3 textures given, at most 2", Fail("{\"textures\": {\"uA1\": \"a\", \"uB1\": \"b\", \"uC1\": \"c\"}}"));
			// comments and broken text
			Assert.StartsWith("LoadMaterial props/drum.json, line 2: '/' is", Fail("{\n// note\n\"roughness\": 1}"));
			Assert.StartsWith("LoadMaterial props/drum.json, line 3: ", Fail("{\"roughness\": 1,\n\n"));
			Assert.StartsWith("LoadMaterial props/drum.json, line 1: ", Fail(""));
			Assert.StartsWith("LoadMaterial props/drum.json, line 1: ", Fail("{} {}"));
			var latin = Encoding.Latin1.GetBytes("{\n\"colorMap\": \"gr\u00fcn.png\"}");
			Assert.Equal("LoadMaterial props/drum.json, line 2: the text is not UTF-8", Error(() => MaterialFile.Read(new Material(), latin, "props/drum.json", _ => 1, _ => null)));
		}

		[Fact]
		public void FileIsReadAgain() {
			var m = FromJson("{\"roughness\": 0.5, \"clearcoat\": 1, \"colorMap\": \"a.png\", \"params\": {\"uWet\": 1}}");
			Assert.Throws<ArgumentException>(() => FromJson("{\"roughness\": 0.2, \"x\": 1}", null, m, "other.json"));
			Assert.Equal((0.5, 1.0, "drum"), (m.Rough, m.Coat, m.Name));
			FromJson("{\"roughness\": 0.2}", null, m);
			Assert.Equal((0.2, 0.0, 0, MatBits.Lit | MatBits.Spec), (m.Rough, m.Coat, m.Params.Count, m.Want));
			Assert.Null(m.Get("colorMap"));
		}

		[Fact]
		public void MissingFileIsOneLine() {
			string dir = Path.Combine(Path.GetTempPath(), "mat_" + Guid.NewGuid().ToString("N"));
			var m = new Material();
			var lines = Traced("props/gone.json", () => Assert.False(MaterialFile.Load(m, Path.Combine(dir, "gone.json"), "props/gone.json", _ => 1, _ => null)));
			Assert.Equal(new[] { "LoadMaterial props/gone.json: file not found" }, lines);
			Directory.CreateDirectory(dir);
			try {
				File.WriteAllBytes(Path.Combine(dir, "a.json"), Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("{\"roughness\": 0.5}")).ToArray());
				Assert.True(MaterialFile.Load(m, Path.Combine(dir, "a.json"), "a.json", _ => 1, _ => null));
				Assert.Equal((0.5, "a"), (m.Rough, m.Name));
			} finally { Directory.Delete(dir, true); }
		}

		// ── reflection table ──
		// D V sums over all light directions
		private static (double A, double B, double Sheen) Sums(double nv, double rough) {
			const int N = 1500, M = 300;
			double a2 = Math.Pow(rough, 4), sheen = Math.Max(rough * rough, 0.0049), vx = Math.Sqrt(1 - nv * nv), A = 0, B = 0, C = 0;
			for (int i = 0; i < N; i++) {
				var (sin, nl) = Math.SinCos((i + 0.5) / N * Math.PI / 2);
				for (int j = 0; j < M; j++) {
					// finer around the mirror direction, the lobe is narrow at grazing angles
					double t = (j + 0.5) / M, inv = 1 / Math.Sqrt(2 + 2 * (sin * Math.Cos(Math.PI * (1 - t * t)) * vx + nl * nv)), nh = (nl + nv) * inv, vh = 0.5 / inv, k = nl * sin * 2 * t, f = Math.Pow(1 - vh, 5);
					double w = ReflectionTable.Ggx(nh, a2) * ReflectionTable.Smith(nl, nv, a2) * k;
					A += w * (1 - f); B += w * f;
					C += ReflectionTable.Charlie(nh, sheen) * ReflectionTable.SheenV(nl, nv) * k;
				}
			}
			// D and V carry pi, so the sum is over directions / pi
			double step = Math.PI / N / M;
			return (A * step, B * step, C * step);
		}

		[Fact]
		public void TableEqualsTheSums() {
			ReflectionTable.Build();   // compiled
			var watch = Stopwatch.StartNew();
			var table = ReflectionTable.Build();
			_output.WriteLine($"table: {watch.Elapsed.TotalMilliseconds:0.0} ms");
			Assert.Equal(64 * 64 * 4, table.Length);
			Assert.Same(ReflectionTable.Get(), ReflectionTable.Get());
			Assert.True(ReflectionTable.Get().AsSpan().SequenceEqual(table));

			double worst = 0, grazing = 0, sharp = 0, sheen = 0;
			foreach (int row in new[] { 13, 19, 32, 50, 63 }) foreach (int col in new[] { 3, 6, 13, 19, 32, 50, 63 }) {
				int at = (row * 64 + col) * 4; double r = row / 63.0, nv = col / 63.0;
				var (A, B, C) = Sums(nv, r);
				double off = Math.Max(Math.Abs(A - (double)table[at]), Math.Abs(B - (double)table[at + 1])), cloth = Math.Abs(C - (double)table[at + 2]);
				if (r < 0.5) sharp = Math.Max(sharp, off); else if (nv <= 0.21) grazing = Math.Max(grazing, off); else worst = Math.Max(worst, off);
				sheen = Math.Max(sheen, cloth);
				_output.WriteLine($"roughness {r:0.00} n.v {nv:0.00}: {(double)table[at]:0.0000} {(double)table[at + 1]:0.0000} off {off:0.00000}, sheen {(double)table[at + 2]:0.0000} off {cloth:0.00000}");
			}
			_output.WriteLine($"largest difference: {worst:0.00000}, grazing {grazing:0.00000}, roughness under .5 {sharp:0.00000}, sheen {sheen:0.00000}");
			Assert.InRange(worst, 0, 0.002);
			Assert.InRange(grazing, 0, 0.003);
			Assert.InRange(sharp, 0, 0.004);
			Assert.InRange(sheen, 0, 0.005);
			for (int i = 0; i < table.Length; i += 4) {
				double e = (double)table[i] + (double)table[i + 1];
				Assert.True(e > 0.3 && e < 1.01, $"row {i / 256} column {i / 4 % 64}: {e}");
				// the sheen formula itself goes above 1 at grazing angles, the shader limits it
				Assert.True((double)table[i + 2] is >= 0 and < 6 && table[i + 3] == (Half)0, $"sheen, row {i / 256} column {i / 4 % 64}: {table[i + 2]}");
			}
		}

		[Fact]
		public void SettingANumberIsCheap() {
			var m = Make(("params", Table(("uWet", 0.0))), ("clearcoat", 1.0));
			m.SetCode("surface", new string('x', 4000));
			int code = m.CodeRev; var key = m.Key(0, 0, false);
			for (int i = 0; i < 1000; i++) m.Set("clearcoat", i % 2 / 2.0);
			long before = GC.GetAllocatedBytesForCurrentThread();
			var watch = Stopwatch.StartNew();
			for (int i = 0; i < 1000; i++) { m.Set("roughness", i / 1000.0); m.Set("uWet", (double)i); }
			_output.WriteLine($"2000 Set: {watch.Elapsed.TotalMilliseconds:0.00} ms, {(GC.GetAllocatedBytesForCurrentThread() - before) / 2000} bytes each");
			Assert.Equal((code, key), (m.CodeRev, m.Key(0, 0, false)));
		}
	}
}
