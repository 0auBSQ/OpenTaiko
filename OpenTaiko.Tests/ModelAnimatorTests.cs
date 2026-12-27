using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using NLua;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// clips, layers, joints and morph targets of a glTF character
	[Collection("model cache")]
	public class ModelAnimatorTests : IDisposable {
		private readonly string _path = WriteModel();
		private readonly Lua3DScene _scene = new();
		private readonly Lua _lua = new();
		private readonly GltfModel _m;
		public ModelAnimatorTests() { _m = GltfModel.Load(_path); }
		public void Dispose() { _scene.Dispose(); _lua.Dispose(); GltfModel.PurgeFileCache(); File.Delete(_path); }
		private LuaTable T(string table) => (LuaTable)_lua.DoString("return " + table)[0];

		// a skinned bar (hips, chest, hand) with two targets, a box on a node of its own.
		// move: hips walk 2 along z in 1 s, turn 90 degrees, chest bends; nod: chest turns about x in 2 s; talk: smile 0 to 1
		internal static string WriteModel(string node = "") {
			var pos = new List<float>(); var nrm = new List<float>(); var uv = new List<float>(); var joints = new List<ushort>(); var weights = new List<float>(); var idx = new List<ushort>();
			for (int side = 0; side < 4; side++) for (int row = 0; row < 7; row++) for (int k = 0; k < 2; k++) {
				double a = (side + k) * Math.PI / 2, n = (side + .5) * Math.PI / 2; float y = row * .5f;
				pos.AddRange(new[] { (float)Math.Cos(a) * .4f, y, (float)Math.Sin(a) * .4f }); nrm.AddRange(new[] { (float)Math.Cos(n), 0, (float)Math.Sin(n) }); uv.AddRange(new[] { k * 1f, y / 3 });
				int low = Math.Min(1, (int)y); float w = Math.Clamp(y - low, 0, 1);
				joints.AddRange(new[] { (ushort)low, (ushort)(low + 1), (ushort)0, (ushort)0 }); weights.AddRange(new[] { 1 - w, w, 0, 0 });
				if (row == 6 || k == 1) continue;
				int i = (side * 7 + row) * 2;
				idx.AddRange(new[] { i, i + 2, i + 3, i, i + 3, i + 1 }.Select(x => (ushort)x));
			}
			int count = pos.Count / 3;
			var bin = new List<byte>(); var views = new List<string>(); var accessors = new List<string>();
			int Add<V>(string type, int size, int component, V[] v) where V : struct {
				while (bin.Count % 4 != 0) bin.Add(0);
				var data = MemoryMarshal.AsBytes(v.AsSpan()).ToArray();
				views.Add($"{{\"buffer\":0,\"byteOffset\":{bin.Count},\"byteLength\":{data.Length}}}"); bin.AddRange(data);
				accessors.Add($"{{\"bufferView\":{views.Count - 1},\"count\":{v.Length / size},\"type\":\"{type}\",\"componentType\":{component}}}");
				return accessors.Count - 1;
			}
			int F(string type, int size, params float[] v) => Add(type, size, 5126, v);
			float[] Bump(int axis, float by) => Enumerable.Range(0, count * 3).Select(i => i % 3 == axis && pos[i / 3 * 3 + 1] > 2 ? by : 0).ToArray();
			float s = MathF.Sqrt(.5f);
			int P = F("VEC3", 3, pos.ToArray()), N = F("VEC3", 3, nrm.ToArray()), U = F("VEC2", 2, uv.ToArray()), J = Add("VEC4", 4, 5123, joints.ToArray()), W = F("VEC4", 4, weights.ToArray()), I = Add("SCALAR", 1, 5123, idx.ToArray());
			int M0 = F("VEC3", 3, Bump(0, .5f)), M1 = F("VEC3", 3, Bump(1, .75f));
			int B = F("MAT4", 16, Enumerable.Range(0, 3).SelectMany(j => new float[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, -j, 0, 1 }).ToArray());
			int T1 = F("SCALAR", 1, 0, 1), T2 = F("SCALAR", 1, 0, 2), Walk = F("VEC3", 3, 0, 0, 0, 0, 0, 2), Turn = F("VEC4", 4, 0, 0, 0, 1, 0, s, 0, s), Bend = F("VEC4", 4, 0, 0, 0, 1, 0, 0, s, s), Nod = F("VEC4", 4, 0, 0, 0, 1, s, 0, 0, s), Talk = F("SCALAR", 1, 0, 0, 1, 0);
			string Clip(string name, params (int Times, int Values, int Node, string Path)[] c) => $"{{\"name\":\"{name}\",\"samplers\":[{string.Join(",", c.Select(x => $"{{\"input\":{x.Times},\"output\":{x.Values}}}"))}],"
				+ $"\"channels\":[{string.Join(",", c.Select((x, i) => $"{{\"sampler\":{i},\"target\":{{\"node\":{x.Node},\"path\":\"{x.Path}\"}}}}"))}]}}";
			string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".gltf"), at = $"\"POSITION\":{P},\"NORMAL\":{N},\"TEXCOORD_0\":{U}";
			File.WriteAllText(path, $"{{\"asset\":{{\"version\":\"2.0\"}},\"buffers\":[{{\"byteLength\":{bin.Count},\"uri\":\"data:application/octet-stream;base64,{Convert.ToBase64String(bin.ToArray())}\"}}],"
				+ $"\"bufferViews\":[{string.Join(",", views)}],\"accessors\":[{string.Join(",", accessors)}],\"materials\":[{{\"pbrMetallicRoughness\":{{\"baseColorFactor\":[0.9,0.5,0.2,1]}}}}],"
				+ $"\"meshes\":[{{\"extras\":{{\"targetNames\":[\"smile\",\"tall\"]}},\"primitives\":[{{\"attributes\":{{{at},\"JOINTS_0\":{J},\"WEIGHTS_0\":{W}}},\"indices\":{I},\"material\":0,\"targets\":[{{\"POSITION\":{M0}}},{{\"POSITION\":{M1}}}]}}]}},"
				+ $"{{\"primitives\":[{{\"attributes\":{{{at}}},\"indices\":{I},\"material\":0}}]}}],"
				+ $"\"nodes\":[{{\"mesh\":0,\"skin\":0}},{{\"name\":\"hips\",\"children\":[2]}},{{\"name\":\"chest\",\"translation\":[0,1,0],\"children\":[3]}},{{\"name\":\"hand\",\"translation\":[0,1,0]}},{{\"name\":\"box\",\"translation\":[1.2,0,0],\"children\":[5]}},{{\"mesh\":1{node}}}],"
				+ $"\"skins\":[{{\"joints\":[1,2,3],\"inverseBindMatrices\":{B}}}],\"animations\":["
				+ Clip("move", (T1, Walk, 1, "translation"), (T1, Turn, 1, "rotation"), (T1, Bend, 2, "rotation")) + "," + Clip("nod", (T2, Nod, 2, "rotation")) + "," + Clip("talk", (T1, Talk, 0, "weights")) + "]}");
			return path;
		}

		private static double[] N(ITuple t) => Enumerable.Range(0, t.Length).Select(i => Convert.ToDouble(t[i])).ToArray();
		private static void Near(double[] want, double[] got, double by = 1e-6) {
			Assert.Equal(want.Length, got.Length);
			for (int i = 0; i < want.Length; i++) Assert.True(Math.Abs(want[i] - got[i]) <= by, $"number {i}: {want[i]} {got[i]}");
		}
		private static double[] Place(ModelAnimator a, string joint) { var m = N(a.JointMatrix(joint)); return new[] { m[3], m[7], m[11] }; }

		[Fact]
		public void OneClipIsThePoseOfTheModel() {
			var a = new ModelAnimator(_m);
			Assert.True(a.Play("move"));
			a.Update(.4);
			foreach (int limit in new[] { 256, 0 }) foreach (double scale in new[] { 1.5, -1 }) {
				_m.PackLimit = limit;
				int one = _scene.NewObject(), two = _scene.NewObject();
				_m.Pose(_scene, one, 0, .4, 1, 2, 3, 40, scale); a.Pose(_scene, two, 1, 2, 3, 40, scale);
				var (x, y) = (_scene._objects[one], _scene._objects[two]);
				Assert.Equal((x.N, x.UsesMesh), (y.N, y.UsesMesh));
				Near(x.D.Take(x.N * PrimLayout.TexTriStride).ToArray(), y.D.Take(y.N * PrimLayout.TexTriStride).ToArray(), 1e-3);
				Assert.Equal(x.Transform, y.Transform);
			}
			Near(N(_m.JointMatrix(0, .4, 2)), N(a.JointMatrix("hand")));
			Near(N(a.JointMatrix(2L)), N(a.JointMatrix("hand")));
		}

		// the vertices the shader makes, when the CPU asks
		[Fact]
		public void VerticesFollowTheJointsLater() {
			int a = _scene.NewObject(), b = _scene.NewObject();
			_m.Pose(_scene, a, 0, .7, 0, 0, 0, 0, 1);
			var mesh = _scene._objects[a].Mesh!;
			Assert.True(mesh.Behind); Assert.NotNull(mesh.Skin);
			_m.Pose(_scene, b, 0, .2, 0, 0, 0, 0, 1);   // the model has another pose by now
			_m.PackLimit = 0;
			int floats = _scene.NewObject();
			_m.Pose(_scene, floats, 0, .7, 0, 0, 0, 0, 1);
			var want = _scene._objects[floats]; var got = _scene._objects[a];
			double[] Corners(SceneObject o) => Enumerable.Range(0, o.N * 9).Select(i => o.D[i / 9 * PrimLayout.TexTriStride + i % 9 / 3 * 5 + i % 3]).ToArray();
			Assert.Equal(want.N, got.N); Near(Corners(want), Corners(got), 1e-3);
			Assert.False(mesh.Behind);
			foreach (var p in mesh.Parts) if (p.Count > 0) Assert.True(p.MaxX >= p.MinX && p.MaxY >= p.MinY);
			for (int t = 0; t < want.N; t++) for (int k = 0; k < 3; k++) {
				double x = want.D[t * PrimLayout.TexTriStride + k * 5], y = want.D[t * PrimLayout.TexTriStride + k * 5 + 1], z = want.D[t * PrimLayout.TexTriStride + k * 5 + 2];
				Assert.Contains(mesh.Parts, p => p.Count > 0 && x >= p.MinX - 1e-3 && x <= p.MaxX + 1e-3 && y >= p.MinY - 1e-3 && y <= p.MaxY + 1e-3 && z >= p.MinZ - 1e-3 && z <= p.MaxZ + 1e-3);
			}
		}

		[Fact]
		public void FadesMasksAndWeights() {
			var a = new ModelAnimator(_m);
			a.Play("move", T("{loop = false}")); a.SetSpeed(0); a.SetTime(1);
			Near(new[] { 0.0, 1, 2 }, Place(a, "chest"));
			a.Play("nod", T("{fade = 0.5}"));
			a.Update(.25);
			Near(new[] { 0.0, 1, 1 }, Place(a, "chest"));
			a.Update(.25);
			Near(new[] { 0.0, 1, 0 }, Place(a, "chest"));
			Assert.Equal("nod", a.Clip());
			// the upper body only
			a.SetLayer(2, T("{mask = {'chest'}}"));
			a.Play("move", T("{layer = 2, loop = false}")); a.SetTime(2, 1);
			Near(new[] { 0.0, 1, 0 }, Place(a, "chest"));
			Near(new[] { -1.0, 1, 0 }, Place(a, "hand"));
			a.SetWeight(2, 0);
			Near(new[] { 0.0, 2, 0 }, Place(a, "hand"));
			a.SetWeight(2, 1); a.Stop(2);
			Near(new[] { 0.0, 2, 0 }, Place(a, "hand"));
			a.SetLayer(3, T("{without = {'chest'}}"));
			a.Play("move", T("{layer = 3, loop = false}")); a.SetTime(3, 1);
			Near(new[] { 0.0, 1, 2 }, Place(a, "chest")); Near(new[] { 0.0, 2, 2 }, Place(a, "hand"));
		}

		[Fact]
		public void AdditiveClipsComeOnTop() {
			var a = new ModelAnimator(_m);
			a.SetSpeed(0);
			a.Play("move", T("{loop = false}")); a.SetTime(1);
			var under = Place(a, "hand");
			a.Play("nod", T("{layer = 2, additive = true, loop = false}"));
			Near(under, Place(a, "hand"));
			a.SetTime(2, 2);
			Assert.NotEqual(under[2], Place(a, "hand")[2], 2);
			// alone: as the clip
			a.Stop(); Near(N(_m.JointMatrix(1, 2, 2)), N(a.JointMatrix("hand")));
			a.SetWeight(2, .5); Near(N(_m.JointMatrix(1, 1, 2)), N(a.JointMatrix("hand")));
		}

		[Fact]
		public void EventsByTime() {
			var a = new ModelAnimator(_m);
			Assert.True(a.AddEvent("move", .5, "left")); Assert.True(a.AddEvent("move", 0, "start")); Assert.True(a.AddEvent("move", 1, "end"));
			Assert.False(a.AddEvent("none", 0, "x"));
			string All() { string s = ""; while (a.NextEvent() is { } e) s += $"{e.name} {e.clip} {e.layer},"; return s; }
			a.Play("move"); a.Update(.5);
			Assert.Equal("start move 1,", All());
			a.Update(.4); Assert.Equal("left move 1,", All());
			a.Update(.7); Assert.Equal("end move 1,start move 1,left move 1,", All());
			a.SetTime(.2); a.Update(.1); Assert.Equal("", All());
			a.Play("move", T("{loop = false, restart = true}")); a.Update(3);
			Assert.Equal("start move 1,left move 1,end move 1,", All());
			Assert.True(a.Done()); Assert.Equal(1, a.Time());
			a.Update(1); Assert.Equal("", All());
		}

		[Fact]
		public void RootMotionLeavesTheBodyInPlace() {
			var a = new ModelAnimator(_m);
			a.SetRootMotion("hips"); a.Play("move");
			double x = 0, z = 0, yaw = 0;
			for (int i = 0; i < 40; i++) {
				a.Update(.05);
				var (dx, dy, dz, dyaw) = a.RootMotion(yaw, 1);
				Assert.Equal(0, dy); x += dx; z += dz; yaw += dyaw;
				Near(new[] { 0.0, 1, 0 }, Place(a, "chest"), 1e-5);
			}
			// two rounds: 2 along z, then 2 along x
			Near(new[] { 2.0, 2, 180 }, new[] { x, z, Math.Abs(yaw) }, 1e-3);
			Near(new double[4], N(a.RootMotion()));
			// one long step is the same way
			var b = new ModelAnimator(_m);
			b.SetRootMotion("hips"); b.Play("move"); b.Update(2);
			Near(new[] { 2.0, 0, 2 }, N(b.RootMotion()).Take(3).ToArray(), 1e-3);
		}

		[Fact]
		public void JointsCanBeSet() {
			var a = new ModelAnimator(_m);
			a.SetJointMatrix("chest", 1, 0, 0, 5, 0, 1, 0, 6, 0, 0, 1, 7, 0, 0, 0, 1);
			Near(new[] { 5.0, 7, 7 }, Place(a, "hand"));
			a.SetJointMatrix("chest", null);
			Near(new[] { 0.0, 2, 0 }, Place(a, "hand"));
			a.SetJointMatrix("chest", T("{1,0,0,5, 0,1,0,6, 0,0,1,7, 0,0,0,1}"));
			Near(new[] { 5.0, 7, 7 }, Place(a, "hand"));
			a.Update(.1);
			Near(new[] { 0.0, 2, 0 }, Place(a, "hand"));
			Assert.Throws<ArgumentException>(() => a.JointMatrix("tail"));
			Assert.Throws<ArgumentException>(() => a.Play("move", T("{fad = 1}")));
		}

		[Fact]
		public void ObjectsHangOnJoints() {
			var a = new ModelAnimator(_m);
			int body = _scene.NewObject(), sword = _scene.NewObject();
			a.Attach(_scene, sword, "hand", T("{1,0,0,0, 0,1,0,1, 0,0,1,0, 0,0,0,1}"));
			a.Pose(_scene, body, 10, 0, 0, 90, 2);
			var m = _scene._objects[sword].Transform!;
			Near(new[] { 10.0, 6, 0 }, new[] { (double)m[3], m[7], m[11] }, 1e-5);
			a.Detach(_scene, sword); a.Pose(_scene, body, 0, 0, 0, 0, 1);
			Near(new[] { 10.0, 6, 0 }, new[] { (double)_scene._objects[sword].Transform![3], _scene._objects[sword].Transform![7], _scene._objects[sword].Transform![11] }, 1e-5);
		}

		[Fact]
		public void MorphTargetsMoveTheVertices() {
			Assert.Equal((2, "smile", "tall"), (_m.MorphCount(), _m.MorphName(0), _m.MorphName(1)));
			var a = new ModelAnimator(_m);
			double Top() {
				int id = _scene.NewObject(); a.Pose(_scene, id, 0, 0, 0, 0, 1);
				var o = _scene._objects[id];
				return Enumerable.Range(0, o.N).SelectMany(t => new[] { 1, 6, 11 }.Select(k => o.D[t * PrimLayout.TexTriStride + k])).Max();
			}
			Assert.Equal(3, Top(), 3);
			Assert.True(a.SetMorph("tall", 1.0)); Assert.Equal(3.75, Top(), 3);
			Assert.True(a.SetMorph(1L, .5)); Assert.Equal(3.375, Top(), 3);
			Assert.True(a.SetMorph("tall", null)); Assert.Equal(3, Top(), 3);
			Assert.False(a.SetMorph("frown", 1.0));
			double Right() {
				int id = _scene.NewObject(); a.Pose(_scene, id, 0, 0, 0, 0, 1);
				return _scene._objects[id].Mesh!.Parts[0].MaxX;
			}
			a.Play("talk"); a.SetSpeed(0); double shut = Right();
			a.SetTime(.999); Assert.True(Right() > shut + .3);
		}

		[Fact]
		public void ScriptsReadTheTuples() {
			using var lua = new Lua();
			lua["MODEL"] = new LuaModelFunc(Path.GetDirectoryName(_path)!); lua["file"] = Path.GetFileName(_path);
			var got = lua.DoString("""
				local a = MODEL:CreateAnimator(MODEL:Load(file))
				a:Play("move", {loop = false}); a:AddEvent("move", 0.5, "step"); a:Update(1)
				local m = {a:JointMatrix("chest")}
				local name, clip, layer = a:NextEvent()
				return #m, m[12], name, clip, layer, a:NextEvent() == nil, MODEL:CreateAnimator(nil) == nil, MODEL:LastError()
				""");
			Assert.Equal(new object?[] { 16L, 2.0, "step", "move", 1L, true, true }, got.Take(7).Select(v => v is double d ? Math.Round(d, 6) : v));
			Assert.NotEqual("", got[7]);
		}
	}
}
