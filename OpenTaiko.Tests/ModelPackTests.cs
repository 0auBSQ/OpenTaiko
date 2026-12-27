using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// models as packed meshes beside the same models as floats
	[Collection("model cache")]
	public class ModelPackTests : IDisposable {
		private readonly string _path = WriteModel();
		private readonly Lua3DScene _scene = new();
		public void Dispose() { _scene.Dispose(); GltfModel.PurgeFileCache(); File.Delete(_path); }

		// three closed cubes: textured on a turning node, one colour, moved by a joint
		internal static string WriteModel(string node = "") {
			var pos = new List<float>(); var nrm = new List<float>(); var uv = new List<float>(); var idx = new List<ushort>();
			for (int axis = 0; axis < 3; axis++) foreach (int side in new[] { -1, 1 }) {
				int first = pos.Count / 3;
				foreach (var (a, b) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }) {
					var p = new float[3]; var n = new float[3];
					n[axis] = side; p[axis] = side * .5f; p[(axis + 1) % 3] = a * side * .5f; p[(axis + 2) % 3] = b * .5f;
					pos.AddRange(p); nrm.AddRange(n); uv.AddRange(new[] { a * .75f, b * 1.3f });
				}
				idx.AddRange(new[] { 0, 1, 2, 0, 2, 3 }.Select(i => (ushort)(first + i)));
			}
			var bin = new List<byte>(); var views = new List<string>(); var accessors = new List<string>();
			int Add<T>(string type, int size, int component, T[] v) where T : struct {
				while (bin.Count % 4 != 0) bin.Add(0);
				var data = MemoryMarshal.AsBytes(v.AsSpan()).ToArray();
				views.Add($"{{\"buffer\":0,\"byteOffset\":{bin.Count},\"byteLength\":{data.Length}}}"); bin.AddRange(data);
				accessors.Add($"{{\"bufferView\":{views.Count - 1},\"count\":{v.Length / size},\"type\":\"{type}\",\"componentType\":{component}}}");
				return accessors.Count - 1;
			}
			int P = Add("VEC3", 3, 5126, pos.ToArray()), N = Add("VEC3", 3, 5126, nrm.ToArray()), U = Add("VEC2", 2, 5126, uv.ToArray()), I = Add("SCALAR", 1, 5123, idx.ToArray());
			int J = Add("VEC4", 4, 5121, new byte[24 * 4]), W = Add("VEC4", 4, 5126, Enumerable.Range(0, 96).Select(i => i % 4 == 0 ? 1f : 0).ToArray());
			int T = Add("SCALAR", 1, 5126, new[] { 0f, 1 }), Q = Add("VEC4", 4, 5126, new[] { 0f, 0, 0, 1, 0, .70710678f, 0, .70710678f }), M = Add("VEC3", 3, 5126, new[] { 0f, 1.5f, 0, 0, 2.5f, .3f });
			using var bmp = new SkiaSharp.SKBitmap(16, 16);
			for (int i = 0; i < 256; i++) bmp.SetPixel(i % 16, i / 16, new SkiaSharp.SKColor((byte)(i * 37 | 64), (byte)(i * 91 | 64), (byte)(i * 53 | 64)));
			using var png = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
			string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".gltf");
			File.WriteAllText(path, $$$$"""
				{"asset":{"version":"2.0"},"buffers":[{"byteLength":{{{{bin.Count}}}},"uri":"data:application/octet-stream;base64,{{{{Convert.ToBase64String(bin.ToArray())}}}}"}],
				"bufferViews":[{{{{string.Join(",", views)}}}}],"accessors":[{{{{string.Join(",", accessors)}}}}],
				"images":[{"uri":"data:image/png;base64,{{{{Convert.ToBase64String(png.ToArray())}}}}"}],"textures":[{"source":0}],
				"materials":[{"pbrMetallicRoughness":{"baseColorTexture":{"index":0}}},{"pbrMetallicRoughness":{"baseColorFactor":[0.8,0.3,0.1,1]}}],
				"meshes":[{"primitives":[{"attributes":{"POSITION":{{{{P}}}},"NORMAL":{{{{N}}}},"TEXCOORD_0":{{{{U}}}}},"indices":{{{{I}}}},"material":0}]},
				{"primitives":[{"attributes":{"POSITION":{{{{P}}}},"NORMAL":{{{{N}}}}},"indices":{{{{I}}}},"material":1}]},
				{"primitives":[{"attributes":{"POSITION":{{{{P}}}},"NORMAL":{{{{N}}}},"TEXCOORD_0":{{{{U}}}},"JOINTS_0":{{{{J}}}},"WEIGHTS_0":{{{{W}}}}},"indices":{{{{I}}}},"material":0}]}],
				"nodes":[{"mesh":0{{{{node}}}}},{"mesh":1,"translation":[1.6,0,0.2]},{"mesh":2,"skin":0},{"translation":[0,1.5,0]}],"skins":[{"joints":[3]}],
				"animations":[{"samplers":[{"input":{{{{T}}}},"output":{{{{Q}}}}},{"input":{{{{T}}}},"output":{{{{M}}}}}],
				"channels":[{"sampler":0,"target":{"node":0,"path":"rotation"}},{"sampler":1,"target":{"node":3,"path":"translation"}}]}]}
				""");
			return path;
		}

		private static void Near(double want, double got, double by, string what) => Assert.True(Math.Abs(want - got) <= by, $"{what}: {want} {got}");
		private static void Same(SceneObject floats, SceneObject packed) {
			Assert.Null(floats.Mesh); Assert.NotNull(packed.Mesh);
			Assert.Equal((floats.N, floats.VnOn, floats.Kind), (packed.N, packed.VnOn, packed.Kind));
			Assert.Equal(floats.Transform, packed.Transform);
			double step = packed.Mesh!.Grid.Step * .51;
			double[] a = floats.D, b = packed.D;
			for (int t = 0; t < floats.N; t++) {
				int k = t * PrimLayout.TexTriStride;
				for (int c = 0; c < 15; c++) Near(a[k + c], b[k + c], c % 5 < 3 ? step : 1e-4, $"triangle {t} number {c}");
				Near(a[k + PrimLayout.TexTriShade], b[k + PrimLayout.TexTriShade], 1e-3, $"shade {t}");
				Assert.Equal(a[k + PrimLayout.TexTriTex], b[k + PrimLayout.TexTriTex]);
			}
			if (floats.VN != null) for (int i = 0; i < floats.N * 12; i++) Near(floats.VN[i], packed.VN![i], 1e-3, $"normal {i}");
		}

		[Theory]
		[InlineData(-1, false, 1.0, false)]
		[InlineData(-1, true, -1.5, false)]
		[InlineData(-1, true, 2.0, true)]
		[InlineData(0, false, -0.7, true)]
		[InlineData(0, true, 1.0, false)]
		public void PackedPosesMatchFloats(int anim, bool smooth, double scale, bool routed) {
			var m = GltfModel.Load(_path);
			m.Register(_scene); m.SetSmoothShading(smooth);
			var ids = Enumerable.Range(0, 4).Select(_ => _scene.NewObject()).ToArray();
			foreach (double yaw in new[] { 0.0, 73.3, 200 }) {
				for (int k = 0; k < 2; k++) {
					m.PackLimit = k == 0 ? 0 : 256;
					if (routed) m.SetPartObject(1, ids[k + 2]);
					m.Pose(_scene, ids[k], anim, .4, 1, 2, 3, yaw, scale);
				}
				Same(_scene._objects[ids[0]], _scene._objects[ids[1]]);
				if (routed) Same(_scene._objects[ids[2]], _scene._objects[ids[3]]);
				// reading the triangles keeps the mesh out: pose anew
				foreach (int id in ids) _scene.ObjBegin(id);
			}
		}

		[Fact]
		public void TurnsAndMovesKeepTheMesh() {
			var m = GltfModel.Load(_path); m.Register(_scene);
			int a = _scene.NewObject(), b = _scene.NewObject();
			m.Pose(_scene, a, -1, 0, 0, 0, 0, 10, 1); m.Pose(_scene, b, -1, 0, 4, 0, 0, 90, -2);
			var one = _scene._objects[a]; var two = _scene._objects[b];
			Assert.Same(one.Mesh, two.Mesh); Assert.Same(one.MeshTex, two.MeshTex);
			Assert.Equal((false, true, 10.0, 90.0), (one.MeshMirror, two.MeshMirror, one.ShadeYaw, two.ShadeYaw));
			int version = one.GeomVersion;
			m.Pose(_scene, a, -1, 0, 1, 1, 1, 55, 1);
			Assert.Equal((version, 55.0), (one.GeomVersion, one.ShadeYaw));
		}

		[Fact]
		public void ClipsWriteIntoTheSameMesh() {
			var m = GltfModel.Load(_path); m.Register(_scene); m.SetSmoothShading(true);
			int a = _scene.NewObject(), b = _scene.NewObject();
			m.Pose(_scene, a, 0, .1, 0, 0, 0, 0, 1); m.Pose(_scene, b, 0, .2, 0, 0, 0, 0, 1);
			var one = _scene._objects[a]; var mesh = one.Mesh!; int version = one.GeomVersion, written = mesh.Version;
			Assert.NotSame(mesh, _scene._objects[b].Mesh);
			Assert.Same(mesh.Index16, _scene._objects[b].Mesh!.Index16);
			m.Pose(_scene, a, 0, .9, 0, 0, 0, 0, 1);
			Assert.Same(mesh, one.Mesh);
			Assert.True(one.GeomVersion > version && mesh.Version > written && one.MaxY > 2.8);
			m.Pose(_scene, a, -1, 0, 0, 0, 0, 0, 1);
			Assert.NotSame(mesh, one.Mesh);
		}

		[Fact]
		public void JointPosesMatchFloats() {
			using var lua = new NLua.Lua();
			var m = GltfModel.Load(_path); m.Register(_scene);
			int a = _scene.NewObject(), b = _scene.NewObject();
			foreach (double y in new[] { 1.0, 3 }) {
				var at = (NLua.LuaTable)lua.DoString($"return {{0.5, {y}, 0}}")[0];
				m.PackLimit = 0; m.PoseJoints(_scene, a, -1, 0, at, 0, 1, 2, 40, 1);
				m.PackLimit = 256; m.PoseJoints(_scene, b, -1, 0, at, 0, 1, 2, 40, 1);
				Same(_scene._objects[a], _scene._objects[b]);
				_scene.ObjBegin(b);
			}
		}

		[Fact]
		public void DroppedBindBytesAreMadeAgain() {
			var m = GltfModel.Load(_path); m.Register(_scene); m.SetSmoothShading(true);
			int id = _scene.NewObject();
			m.Pose(_scene, id, -1, 0, 0, 0, 0, 0, 1);
			var mesh = _scene._objects[id].Mesh!; var bytes = mesh.Packed!;
			mesh.Packed = null;
			Assert.Equal(bytes, mesh.Bytes());
		}

		[Fact]
		public void MirroringNodesTurnTheirParts() {
			string path = WriteModel(",\"scale\":[-1,1,1],\"children\":[1]");
			try {
				var m = GltfModel.Load(path); m.Register(_scene);
				int id = _scene.NewObject();
				m.Pose(_scene, id, -1, 0, 0, 0, 0, 0, 1);
				Assert.Equal(new[] { true, true, false }, _scene._objects[id].Mesh!.Parts.Select(p => p.Turned));
			} finally { File.Delete(path); }
		}

		[Fact]
		public void ABadVertexKeepsTheOthers() {
			string path = WriteModel(), text = File.ReadAllText(path);
			string head = "base64,"; int at = text.IndexOf(head) + head.Length, end = text.IndexOf('"', at);
			var bin = Convert.FromBase64String(text[at..end]);
			BitConverter.TryWriteBytes(bin.AsSpan(0), float.NaN);
			try {
				File.WriteAllText(path, text[..at] + Convert.ToBase64String(bin) + text[end..]);
				var m = GltfModel.Load(path); m.Register(_scene); m.SetSmoothShading(true);
				int id = _scene.NewObject();
				m.Pose(_scene, id, -1, 0, 0, 0, 0, 0, 1);
				var o = _scene._objects[id]; var g = o.Mesh!;
				Assert.True(o.MinX is > -.6 and < -.4 && o.MaxX is > 2 and < 2.2, $"{o.MinX} {o.MaxX}");
				Assert.True(g.Grid.X < -.4, $"{g.Grid.X}");
			} finally { File.Delete(path); }
		}

		[Fact]
		public void TrianglesCanBeAddedAfterAPose() {
			var m = GltfModel.Load(_path); m.Register(_scene);
			int id = _scene.NewObject();
			m.Pose(_scene, id, 0, .5, 0, 0, 0, 0, 1);
			var o = _scene._objects[id]; int n = o.N;
			_scene.ObjAddTriTex(id, 0, 0, 0, 0, 0, 1, 0, 0, 1, 0, 1, 1, 0, 0, 1, 1, 1);
			Assert.Equal((n + 1, false), (o.N, o.UsesMesh));
			m.Pose(_scene, id, 0, .5, 0, 0, 0, 0, 1);
			Assert.Equal((n, true), (o.N, o.UsesMesh));
		}

		[Fact]
		public void VeryLargeModelsStayFloats() {
			var m = GltfModel.Load(_path); m.Register(_scene);
			int id = _scene.NewObject();
			m.Pose(_scene, id, -1, 0, 0, 0, 0, 0, 1000);
			Assert.Null(_scene._objects[id].Mesh);
			m.Pose(_scene, id, -1, 0, 0, 0, 0, 0, 1);
			Assert.NotNull(_scene._objects[id].Mesh);
		}
	}
}
