using System;
using System.Linq;
using System.Numerics;
using NLua;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// places of a bake, light modes and probes, without GL
	public sealed class BakeShowTests : IDisposable {
		private readonly Lua _lua = new();
		private readonly Lua3DScene _s = new();
		public BakeShowTests() {
			_lua["s"] = _s;
			Run("""
				function card(z) local id = s:NewObject(); s:ObjAddQuadTex(id, 0, 0, z, 0, 1, z, 1, 1, z, 1, 0, z, 1, 1, 1, 1); return id end
				function at(id, x) s:ObjSetTransform16(id, 1, 0, 0, x, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1) end
				a = card(1); b = card(2)
				""");
		}
		public void Dispose() { _s.Dispose(); _lua.Dispose(); }
		private void Run(string code) => _lua.DoString(code);
		private string Fails(string code) { var e = Assert.ThrowsAny<Exception>(() => Run(code)); while (e.InnerException != null) e = e.InnerException; return e.Message; }
		private int Id(string name) => Convert.ToInt32(_lua[name]);
		private SceneObject Obj(string name) => _s._objects[Id(name)];
		private int[] Both => new[] { Id("a"), Id("b") };

		// ── places ──
		[Fact]
		public void ShowMoveBackAndHide() {
			var (a, b) = (Obj("a"), Obj("b"));
			int looks = _s._liveLooks;
			Assert.True(b.MergeCandidate);
			var bake = _s.Show(HandBake.Page(_s, Vector3.One, Both));
			Assert.True(a.OnPage && b.OnPage && a.HasLook);
			Assert.NotNull(a.BakeLooks);
			Assert.False(b.MergeCandidate);
			Assert.Equal(looks + 1, _s._liveLooks);
			int revision = _s._bakeRevision;
			_s.CheckBake();
			Assert.Equal(revision, _s._bakeRevision);
			Run("at(a, .5)"); _s.CheckBake();
			Assert.False(a.OnPage); Assert.True(b.OnPage); Assert.True(a.HasLook);
			Assert.NotEqual(revision, _s._bakeRevision);
			Run("at(a, 1 / 1024)"); _s.CheckBake();
			Assert.True(a.OnPage);
			Run("at(a, 1 / 256)"); _s.CheckBake();
			Assert.False(a.OnPage);
			Run("at(a, 0)"); _s.CheckBake();
			Assert.True(a.OnPage);
			_s.End(bake);
			Assert.Null(_s._bakeShown);
			Assert.True(a.Baked == null && a.BakeLooks == null && b.Baked == null && b.BakeLooks == null);
			Assert.Equal((looks, true, false), (_s._liveLooks, b.MergeCandidate, a.HasLook));
		}

		[Fact]
		public void PlaceOfTheFileCounts() {
			var bake = HandBake.Page(_s, Vector3.One, Both);
			Run("at(a, 3)");
			_s.Show(bake);
			Assert.False(Obj("a").OnPage);
			Run("at(a, 0)"); _s.CheckBake();
			Assert.True(Obj("a").OnPage);
		}

		[Fact]
		public void OtherShapesAreLeftOut() {
			var bake = HandBake.Page(_s, Vector3.One, Both);
			Run("s:ObjAddQuadTex(a, 0, 0, 5, 0, 1, 5, 1, 1, 5, 1, 0, 5, 1, 1, 1, 1); s:DeleteObject(b)");
			_s.Show(bake);
			Assert.Null(Obj("a").Baked);
		}
		[Theory]
		[InlineData("s:ObjSetLit(a, false)")]
		[InlineData("s:ObjSetPass(a, 1, 255, 255, 255, 128)")]
		[InlineData("s:ObjSetMaterial(a, s:CreateMaterial { alphaMode = 'blend', opacity = .5 })")]
		public void ObjectsThatTakeNoPage(string code) {
			Run(code);
			_s.Show(HandBake.Page(_s, Vector3.One, Both));
			Assert.Null(Obj("a").Baked);
			Assert.True(Obj("b").OnPage);
		}
		[Fact]
		public void NewShapeLeavesThePage() {
			_s.Show(HandBake.Page(_s, Vector3.One, Both));
			Run("s:ObjAddQuadTex(a, 0, 0, 5, 0, 1, 5, 1, 1, 5, 1, 0, 5, 1, 1, 1, 1)"); _s.CheckBake();
			Assert.False(Obj("a").OnPage);
		}
		[Fact]
		public void MaterialKeepsThePlace() {
			_s.Show(HandBake.Page(_s, Vector3.One, Both));
			Run("s:ObjSetMaterial(a, s:CreateMaterial { roughness = .5 })"); _s.CheckBake();
			Assert.True(Obj("a").OnPage);
		}
		[Fact]
		public void TheOtherBakeComesBack() {
			var one = _s.Show(HandBake.Page(_s, Vector3.One, Both)); var two = _s.Show(HandBake.Page(_s, Vector3.Zero, new[] { Id("b") }));
			Assert.Same(two, _s._bakeShown); Assert.Null(Obj("a").Baked); Assert.Same(two, Obj("b").Baked!.Bake);
			_s.End(two);
			Assert.Same(one, _s._bakeShown); Assert.Same(one, Obj("b").Baked!.Bake); Assert.True(Obj("a").OnPage);
			_s.End(one);
			Assert.Null(_s._bakeShown);
		}

		[Fact]
		public void ProbeLightFitsInACopy() {
			var rows = new float[] { 1.2f, -0.4f, 0.03f, 0.7f, 0, 9, -9, 3, 0.001f, 0, 0, 0, 0.6f, 0, 0, 0 }; var d = new float[32];
			GpuRasterizer.PackProbe(rows, d);
			static (float, float) Two(float v) { float a = MathF.Floor(v / 4096); return ((a - 2048) / 1023.5f, (v - a * 4096 - 2048) / 1023.5f); }
			var ((rx, ry), (rz, gx), (gy, gz), (bx, by), (bz, _)) = (Two(d[17]), Two(d[18]), Two(d[20]), Two(d[21]), Two(d[22]));
			Assert.Equal(new[] { 0.7f, 3, 0, 0.6f }, new[] { d[12], d[13], d[14], d[16] });
			var got = new[] { rx * 0.7f, ry * 0.7f, rz * 0.7f, gx * 3, gy * 3, gz * 3, bx, by, bz }; var want = new[] { 1.2f, -0.4f, 0.03f, 0, 6, -6, 0, 0, 0 };   // at most twice w
			for (int i = 0; i < 9; i++) Assert.InRange(got[i] - want[i], -0.003f, 0.003f);
			foreach (int free in new[] { 15, 19, 23 }) Assert.Equal(0, d[free]);
		}

		[Fact]
		public void CornersToVertices() {
			ushort[] quad = { 0, 1, 2, 3, 4, 5, 6, 7 }, two = quad.Concat(quad.Select(v => (ushort)(v + 10))).ToArray();
			ushort[] want = { 0, 1, 2, 3, 4, 5, 0, 1, 4, 5, 6, 7 };
			Assert.Equal(want.Concat(want.Select(v => (ushort)(v + 10))), GpuRasterizer.BakeCorners(two, 4));
			Assert.Equal(two, GpuRasterizer.BakeCorners(two, 3));
		}

		[Fact]
		public void CoverComparesHighBits() {
			const MatBits std = MatBits.Lit | MatBits.Spec;
			var ready = new MatKey[] { new((ulong)std, 0), new((ulong)(std | MatBits.Lmap), 0), new((ulong)(std | MatBits.Probes), 0) };
			Assert.True((ulong)MatBits.Probes > uint.MaxValue && (ulong)MatBits.EnvBox > uint.MaxValue);
			Assert.Equal(ready[1], MaterialKeys.Cover(new((ulong)(std | MatBits.Lmap), 0), ready[..2]));
			Assert.Null(MaterialKeys.Cover(new((ulong)(std | MatBits.Lmap), 0), ready[..1]));
			Assert.Null(MaterialKeys.Cover(new((ulong)(std | MatBits.Probes), 0), ready[..2]));
		}

		// ── modes ──
		[Fact]
		public void ModesOfLampsAndSun() {
			Run("l = s:CreateLight { position = { 1, 2, 3 } }; m = s:CreateLight { mode = 'mixed', size = .2 }; s:AddLight(5, 0, 0, 1, 1, 1, 1)");
			Assert.Equal((LightMode.Baked, 0.0), (_s._lights[0].Mode, _s._lights[0].Size));
			Assert.Equal((LightMode.Mixed, .2), (_s._lights[1].Mode, _s._lights[1].Size));
			Assert.Equal((LightMode.Mixed, 1.0), (_s._sunMode, _s._sunSize));
			Run("m:Set('mode', 'live'); s:SetSunMode('baked', 3)");
			Assert.Equal((LightMode.Live, LightMode.Baked, 3.0), (_s._lights[1].Mode, _s._sunMode, _s._sunSize));
			Assert.Equal("SetSunMode: 'live', 'mixed' or 'baked' expected, got 'on'", Fails("s:SetSunMode('on')"));
			Assert.StartsWith("SetSunMode: degrees", Fails("s:SetSunMode('live', -1)"));
			Assert.StartsWith("SetSunMode: degrees", Fails("s:SetSunMode('live', 0/0)"));
			Assert.Equal("CreateLight: 'mode' must be 'live', 'mixed' or 'baked', got 'on'", Fails("s:CreateLight { mode = 'on' }"));
			Assert.Equal((LightMode.Baked, 3.0, 3), (_s._sunMode, _s._sunSize, _s._lights.Count));
		}

		[Fact]
		public void OnlyListedLampsAreInTheBake() {
			Run("l = s:CreateLight { position = { 1, 2, 3 } }; s:CreateLight { position = { 1, 2, 4 } }; s:CreateLight { position = { 1, 2, 3 }, mode = 'mixed' }; s:SetSunMode('baked')");
			bool[] In() => _s._lights.Select(l => _s.InBake(l)).ToArray();
			Assert.Equal(new[] { false, false, false }, In()); Assert.Equal(1, _s.SunShare);
			var bake = HandBake.Page(_s, Vector3.One, Both);
			bake.Data.Lamps.Add(new(1, 2, 3)); bake.Data.SunBaked = true;
			_s.Show(bake);
			Assert.Equal(new[] { true, false, false }, In());
			Assert.Equal(0, _s.SunShare);
			Run("l:Set('position', { 1, 2.5, 3 }); s:SetSunMode('mixed')");
			Assert.Equal(new[] { false, false, false }, In());
			Assert.Equal(1, _s.SunShare);
			Run("l:Set('position', { 1, 2, 3 })");
			_s.End(bake);
			Assert.Equal(new[] { false, false, false }, In());
		}

		[Fact]
		public void RoomAroundTheEnvironment() {
			Run("s:SetEnvironment { from = 'scene', position = { 0, 1, 0 }, box = { -2, 0, -3, 2, 4, 3 } }");
			var box = _s._environment!.Box!.Value;
			Assert.Equal((new Vector3(-2, 0, -3), new Vector3(2, 4, 3)), (box.Min, box.Max));
			Run("s:SetEnvironment { strength = .5 }");
			Assert.Equal(box, _s._environment.Box);
			foreach (string bad in new[] { "{ 0, 0, 0, 1, 1 }", "{ 0, 0, 0, 1, 1, 0 }", "{ 0, 0, 0, 1, 1, 'a' }", "5" })
				Assert.Contains("'box'", Fails($"s:SetEnvironment {{ from = 'scene', box = {bad} }}"));
			Assert.Contains("'box' needs from = 'scene'", Fails("s:SetEnvironment { from = 'sky', box = { 0, 0, 0, 1, 1, 1 } }"));
			Assert.Equal(box, _s._environment.Box);
		}

		// ── probes ──
		private static (Vector3 Light, float Weight) Light(Vector3 at, params ProbeBox[] boxes) {
			var rows = new float[12];
			ProbeLight.At(boxes.ToList(), at, rows, out float weight);
			return (new(rows[3], rows[7], rows[11]), weight);
		}
		private static void Near(Vector3 want, Vector3 got) => Assert.True(Vector3.Distance(want, got) < 2e-3, $"{want} expected, got {got}");

		[Fact]
		public void BetweenProbes() {
			var box = HandBake.Box(Vector3.Zero, Vector3.One, 3, 2, 2, i => new(i % 3, i / 3 % 2, i / 6));
			foreach (var p in new Vector3[] { new(0, 0, 0), new(1, 1, 1), new(.25f, .5f, .75f), new(1.5f, .1f, .9f), new(2, 1, 1) }) {
				var (light, weight) = Light(p, box);
				Near(p, light); Assert.Equal(1, weight);
			}
		}
		[Fact]
		public void FadesOutside() {
			var box = HandBake.Box(Vector3.Zero, Vector3.One, 2, 2, 2, _ => Vector3.One);
			foreach (var (away, want) in new[] { (.1f, 1f), (.25f, 1f), (.5f, .5f), (.7f, .1f), (.76f, 0f), (9f, 0f) })
				Assert.Equal(want, Light(new(1 + away, .5f, .5f), box).Weight, 3);
		}
		[Fact]
		public void ProbesInWallsAreLeftOut() {
			var box = HandBake.Box(Vector3.Zero, Vector3.One, 2, 1, 1, i => i == 0 ? Vector3.One : new(50, 50, 50));
			box.Valid[1] = 0;
			Near(Vector3.One, Light(new(.9f, 0, 0), box).Light); Near(Vector3.One, Light(new(1, 0, 0), box).Light);
			box.Valid[0] = 0;
			Assert.Equal((Vector3.Zero, 0f), Light(new(.9f, 0, 0), box));
		}
		[Fact]
		public void TwoBoxesMeetWithoutAStep() {
			var a = HandBake.Box(Vector3.Zero, new(1), 3, 3, 3, _ => Vector3.Zero); var b = HandBake.Box(new(1, 0, 0), new(1), 3, 3, 3, _ => Vector3.One);
			float last = 0;
			for (float x = 0; x <= 3; x += .02f) {
				float v = Light(new(x, 1, 1), a, b).Light.X;
				Assert.InRange(v - last, -1e-4, .06); last = v;
			}
			Assert.Equal(1, last, 3);
		}
		[Fact]
		public void ObjectsLookAgainWhenTheyMove() {
			_s.Show(HandBake.Probes(HandBake.Box(new(0, 0, 0), new(4, 4, 4), 2, 2, 2, i => new(i % 2, 0, 0))));
			var spot = ProbeLight.Of(_s, Obj("a"))!;
			Assert.Equal(.125, spot.Rows[3], 3);
			Run("at(a, 1)");
			Assert.Equal(.375, ProbeLight.Of(_s, Obj("a"))!.Rows[3], 3);
			Run("at(a, 40)");
			Assert.Null(ProbeLight.Of(_s, Obj("a")));
			_s.End(_s._bakeShown!);
			Assert.Null(ProbeLight.Of(_s, Obj("b")));
		}
		[Fact]
		public void SharedExponentRoundTrip() {
			foreach (var c in new Vector3[] { new(.2f, .4f, .8f), new(100, 3, 0), new(.999f, 1, .001f) }) {
				uint v = HandBake.Shared(c); float k = MathF.Pow(2, (int)(v >> 27) - 24);
				Assert.True(Vector3.Distance(c, new Vector3(v & 511, v >> 9 & 511, v >> 18 & 511) * k) < c.Length() / 300);
			}
		}
	}
}
