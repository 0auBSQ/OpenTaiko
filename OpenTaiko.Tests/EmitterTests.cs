using System;
using System.Collections.Generic;
using System.Linq;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// simulation of emitters
	public class EmitterTests {
		private static Emitter Make(Lua3DScene scene, params (string Key, object? Value)[] values) {
			var e = new Emitter(scene);
			return e.Apply("CreateEmitter", values.Append(("max", 1000.0)).Append(("share", 1.0)).Select(v => new KeyValuePair<string, object?>(v.Item1, v.Item2)));
		}
		private static object?[] L(params double[] v) => v.Cast<object?>().ToArray();

		[Theory, InlineData(1 / 60.0), InlineData(1 / 7.0), InlineData(1.0)]
		public void RateAndBurstsDoNotDependOnTheStep(double dt) {
			using var scene = new Lua3DScene();
			var e = Make(scene, ("rate", 30.0), ("life", 100.0), ("bursts", new object?[] { L(0, 5), L(1, 10, 1, 3) }));
			double t = 0; while (t < 5 - 1e-9) { double d = Math.Min(dt, 5 - t); e.Update(d); t += d; }
			Assert.InRange(e.Count, 5 + 30 + 149, 5 + 30 + 151);
		}
		[Fact]
		public void DurationStopsAndStartRepeats() {
			using var scene = new Lua3DScene();
			var e = Make(scene, ("rate", 100.0), ("life", 100.0), ("duration", 0.5));
			for (int i = 0; i < 60; i++) e.Update(1 / 60.0);
			Assert.InRange(e.Count, 49, 51); Assert.False(e.Running);
			e.Start(); Assert.True(e.Running);
			for (int i = 0; i < 60; i++) e.Update(1 / 60.0);
			Assert.InRange(e.Count, 98, 102);
			e.Stop(); int n = e.Count; e.Update(.1); Assert.Equal(n, e.Count);
		}
		[Fact]
		public void ParticlesDieAndTheLimitHolds() {
			using var scene = new Lua3DScene();
			var e = Make(scene, ("rate", 100.0), ("life", L(.2, .4)));
			for (int i = 0; i < 100; i++) { e.Update(1 / 30.0); for (int k = 0; k < e.Count; k++) Assert.True(e.Parts[k].Age < e.Parts[k].Life); }
			Assert.InRange(e.Count, 20, 41);
			e.Set("max", 7.0); Assert.Equal(7, e.Count); e.Emit(500); Assert.Equal(7, e.Count);
			e.Clear(); Assert.Equal(0, e.Count);
		}
		[Fact]
		public void FallsLikeAStone() {
			using var scene = new Lua3DScene();
			var e = Make(scene, ("life", 100.0), ("speed", 0.0), ("gravity", 10.0));
			e.Emit(1); for (int i = 0; i < 60; i++) e.Update(1 / 60.0);
			Assert.InRange(e.Parts[0].Y, -5.3, -4.8);
		}
		[Fact]
		public void BouncesOnAPlaneAndStaysOver() {
			using var scene = new Lua3DScene();
			var e = Make(scene, ("position", L(0, 3, 0)), ("life", 100.0), ("speed", 1.0), ("spread", 60.0), ("gravity", 10.0), ("collide", new Dictionary<string, object?> { ["y"] = 1.0, ["bounce"] = .5, ["radius"] = .1 }));
			e.Emit(50); bool up = false;
			for (int i = 0; i < 300; i++) { e.Update(1 / 60.0); for (int k = 0; k < e.Count; k++) { Assert.True(e.Parts[k].Y > 1.0999f); up |= i > 60 && e.Parts[k].VY > .5; } }
			Assert.True(up);
			e = Make(scene, ("position", L(0, 3, 0)), ("life", 100.0), ("speed", 0.0), ("gravity", 10.0), ("collide", new Dictionary<string, object?> { ["y"] = 1.0, ["die"] = true }));
			e.Emit(5); for (int i = 0; i < 60; i++) e.Update(1 / 60.0);
			Assert.Equal(0, e.Count);
		}
		[Fact]
		public void FollowsAHeightMap() {
			using var scene = new Lua3DScene();
			// a slope up along x
			var map = new LuaHeightfield(Enumerable.Range(0, 81).Select(i => (ushort)(i % 9 * 8000)).ToArray(), 9, 9);
			var e = Make(scene, ("position", L(4, 6, 4)), ("life", 100.0), ("speed", 0.0), ("gravity", 10.0), ("collide", new Dictionary<string, object?> { ["heights"] = map, ["scale"] = 4.0, ["bounce"] = 0.0, ["friction"] = 0.0 }));
			e.Emit(1); for (int i = 0; i < 90; i++) { e.Update(1 / 60.0); if (e.Parts[0].X > 0) Assert.True(e.Parts[0].Y > map.Sample(e.Parts[0].X, 4) * 4 - .05); }
			Assert.True(e.Parts[0].X < 3.5, "it does not slide down");
		}
		[Fact]
		public void TheSameSeedGivesTheSameParticles() {
			using var scene = new Lua3DScene();
			Emitter One() { var e = Make(scene, ("rate", 50.0), ("spread", 180.0), ("shape", "sphere"), ("area", 2.0), ("trail", .5), ("seed", 9.0)); for (int i = 0; i < 90; i++) e.Update(1 / 60.0); return e; }
			var a = One(); var b = One();
			Assert.Equal(a.Count, b.Count);
			for (int i = 0; i < a.Count; i++) Assert.Equal((a.Parts[i].X, a.Parts[i].Y, a.Parts[i].Z), (b.Parts[i].X, b.Parts[i].Y, b.Parts[i].Z));
		}
		[Fact]
		public void TrailsStayWithTheirParticle() {
			using var scene = new Lua3DScene();
			var e = Make(scene, ("rate", 60.0), ("life", L(.2, 1)), ("speed", 2.0), ("spread", 180.0), ("trail", .2));
			for (int i = 0; i < 200; i++) e.Update(1 / 60.0);
			int points = e.Spec.TrailPoints;
			for (int i = 0; i < e.Count; i++) for (int k = 0; k < e.Parts[i].Points; k++) {
				int at = (i * points + (e.Parts[i].Head - k + points) % points) * 3;
				var d = Math.Sqrt(Math.Pow(e.Trails[at] - e.Parts[i].X, 2) + Math.Pow(e.Trails[at + 1] - e.Parts[i].Y, 2) + Math.Pow(e.Trails[at + 2] - e.Parts[i].Z, 2));
				Assert.True(d < 2 * .25, $"{d}");
			}
		}
		[Fact]
		public void NoMemoryPerFrame() {
			using var scene = new Lua3DScene();
			var e = Make(scene, ("rate", 300.0), ("life", 1.0), ("trail", .3), ("gravity", 5.0), ("collide", new Dictionary<string, object?> { ["y"] = -1.0 }), ("sizeOver", L(1, 0)));
			for (int i = 0; i < 300; i++) e.Update(1 / 60.0);
			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++) e.Update(1 / 60.0);
			Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1000);
		}
		[Fact]
		public void CurvesGoThroughTheirPoints() {
			using var scene = new Lua3DScene();
			var e = Make(scene, ("sizeOver", L(0, 1, 0)), ("alphaOver", new object?[] { L(0, 1), L(.25, 0), L(1, .5) }), ("colorOver", new object?[] { L(0, 1, 0, 0), L(1, 0, 0, 1, .5) }));
			var s = e.Spec;
			Assert.Equal(0, Emitter.At(s.SizeOver!, 0), 4); Assert.Equal(1, Emitter.At(s.SizeOver!, .5f), 4); Assert.Equal(.5, Emitter.At(s.SizeOver!, .25f), 4);
			Assert.Equal(1, Emitter.At(s.AlphaOver, 0), 4); Assert.Equal(0, Emitter.At(s.AlphaOver, .25f), 4); Assert.Equal(.5, Emitter.At(s.AlphaOver, .9999f), 2);
			Assert.Equal(new[] { 1f, 0, 0, 1 }, s.ColorOver![..4]); Assert.Equal(new[] { 0f, 0, 1, .5f }, s.ColorOver![^4..]);
			e.Set("sizeOver", null); Assert.Null(e.Spec.SizeOver); e.Set("alphaOver", null); Assert.Equal(1, e.Spec.AlphaOver[0]);
		}
		[Fact]
		public void HeightFogKeepsItsValues() {
			using var scene = new Lua3DScene();
			Assert.Null(scene._air); scene.SetHeightFog(true); Assert.Equal(.03, scene._air!.Density);
			scene.SetHeightFog(null); Assert.Null(scene._air);
			Assert.Throws<ArgumentException>(() => scene.SetHeightFog(5.0));
		}
		[Fact]
		public void VolumetricFogAsHeightFog() {
			using var scene = new Lua3DScene();
			scene.SetVolumetricFog(new Dictionary<string, object?> { ["density"] = .2, ["y"] = 3.0, ["height"] = 5.0, ["start"] = 1.0 });
			var air = scene.Air!;
			Assert.Equal((.2, 3.0, 5.0, 1.0, 0.0), (air.Density, air.Y, air.Height, air.Start, air.Sun));
			Assert.Equal(1, air.Color![0], 6);   // no lights: the colour itself
			scene.SetLighting(true); scene.SetAmbient(.4, .4, .4); scene.SetSun(0, 1, 0, 1, .8, .6);
			air = scene.Air!;
			Assert.Equal(1, air.Sun); Assert.True(air.SunColor![0] > air.SunColor[2] && air.SunColor[2] > air.Color![0]); Assert.InRange(air.SunPower, 1, 20);
			scene.SetHeightFog(true); Assert.Equal(.2, scene.Air!.Density);
			scene.SetVolumetricFog(false); Assert.Equal(.03, scene.Air!.Density);
			Assert.Throws<ArgumentException>(() => scene.SetVolumetricFog(5.0));
		}
		[Fact]
		public void PhaseHasTheMeanOne() {
			foreach (double g in new[] { -.6, 0, .4, .8 }) {
				var fog = new VolumeFog { Anisotropy = g }; double sum = 0;
				for (int i = 0; i < 20000; i++) sum += fog.Phase((i + .5) / 10000 - 1) / 20000;
				Assert.Equal(1, sum, 3);
			}
		}
		[Fact]
		public void FogBoxFollowsItsPlace() {
			using var scene = new Lua3DScene();
			var box = scene.CreateFogVolume(new Dictionary<string, object?> { ["position"] = new object?[] { 1.0, 2.0, 3.0 }, ["size"] = new object?[] { 2.0, 4.0, 6.0 }, ["rotation"] = 90.0 });
			double At(int row, double x, double y, double z) => box.Rows[row * 4] * x + box.Rows[row * 4 + 1] * y + box.Rows[row * 4 + 2] * z + box.Rows[row * 4 + 3];
			Assert.Equal(0, At(0, 1, 2, 3), 6); Assert.Equal(1, At(1, 1, 4, 3), 6); Assert.Equal(1, At(2, 4, 2, 3), 6);
			box.MoveTo(0, 0, 0); Assert.Equal(1, At(2, 3, 0, 0), 6);
			scene.ClearObjects(); Assert.Empty(scene._fogVolumes); box.Dispose();
		}
	}
}
