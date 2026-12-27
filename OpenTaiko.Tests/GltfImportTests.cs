using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using NLua;
using OpenTaiko;
using SkiaSharp;
using Xunit;

namespace OpenTaikoTests {
	[CollectionDefinition("model cache", DisableParallelization = true)]
	public class ModelCacheCollection { }

	// what the glTF loader reads, on files written here
	[Collection("model cache")]
	public class GltfImportTests : IDisposable {
		private readonly string _dir = Directory.CreateTempSubdirectory("gltf-import-").FullName;
		public void Dispose() { GltfModel.PurgeFileCache(); Directory.Delete(_dir, true); }

		// ---- a small writer ----
		private sealed class Gltf {
			private readonly List<byte> _bin = new();
			private readonly List<string> _views = new(), _accessors = new();
			public int View(byte[] data) {
				while (_bin.Count % 4 != 0) _bin.Add(0);
				_views.Add($"{{\"buffer\":0,\"byteOffset\":{_bin.Count},\"byteLength\":{data.Length}}}");
				_bin.AddRange(data);
				return _views.Count - 1;
			}
			public static byte[] Raw<T>(params T[] v) where T : struct => MemoryMarshal.AsBytes(v.AsSpan()).ToArray();
			public int Add<T>(string type, T[] v, string extra = "") where T : struct {
				int comps = type switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, _ => 16 };
				return Add(v.Length / comps, type, typeof(T) == typeof(float) ? 5126 : typeof(T) == typeof(ushort) ? 5123 : typeof(T) == typeof(uint) ? 5125 : 5121, $"\"bufferView\":{View(Raw(v))}{extra}");
			}
			public int Add(int count, string type, int component, string rest) {
				_accessors.Add($"{{\"count\":{count},\"type\":\"{type}\",\"componentType\":{component}{(rest == "" ? "" : "," + rest)}}}");
				return _accessors.Count - 1;
			}
			// rest: the top level fields after accessors
			public string Json(string rest, bool glb = false) => $"{{\"asset\":{{\"version\":\"2.0\"}},\"buffers\":[{{\"byteLength\":{_bin.Count}"
				+ (glb ? "" : $",\"uri\":\"data:application/octet-stream;base64,{Convert.ToBase64String(_bin.ToArray())}\"")
				+ $"}}],\"bufferViews\":[{string.Join(",", _views)}],\"accessors\":[{string.Join(",", _accessors)}]{(rest == "" ? "" : "," + rest)}}}";
			public byte[] Glb(string rest) {
				var j = Encoding.UTF8.GetBytes(Json(rest, true)); while (j.Length % 4 != 0) j = [.. j, 32];
				while (_bin.Count % 4 != 0) _bin.Add(0);
				return [.. Raw(0x46546C67u, 2u, (uint)(28 + j.Length + _bin.Count), (uint)j.Length, 0x4E4F534Au), .. j, .. Raw((uint)_bin.Count, 0x004E4942u), .. _bin];
			}
		}

		private int _files;
		private string Write(Gltf g, string rest) { string p = Path.Combine(_dir, $"m{_files++}.gltf"); File.WriteAllText(p, g.Json(rest)); return p; }
		private GltfModel Load(Gltf g, string rest, ModelOptions? options = null) => GltfModel.Load(Write(g, rest), null, options);
		private static ModelOptions Options(string table, int limit = 4096) { using var lua = new Lua(); return ModelOptions.Read((LuaTable)lua.DoString("return " + table)[0], "Load", limit); }

		private static byte[] Picture(int w, int h, Func<int, int, SKColor> color, SKEncodedImageFormat format = SKEncodedImageFormat.Png) {
			using var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul));
			var px = new byte[w * h * 4];
			for (int i = 0; i < w * h; i++) { var c = color(i % w, i / w); (px[i * 4], px[i * 4 + 1], px[i * 4 + 2], px[i * 4 + 3]) = (c.Red, c.Green, c.Blue, c.Alpha); }
			Marshal.Copy(px, 0, bmp.GetPixels(), px.Length);
			using var data = bmp.Encode(format, 100);
			return data.ToArray();
		}
		private static string Uri(byte[] picture, string type = "image/png") => $"\"uri\":\"data:{type};base64,{Convert.ToBase64String(picture)}\"";
		private static readonly string Red = Uri(Picture(2, 2, (_, _) => SKColors.Red));

		// corners of an object: x, y, z, u, v
		private static (double, double, double, double, double)[] Corners(Lua3DScene scene, int id) {
			var o = scene._objects[id];
			return Enumerable.Range(0, o.N * 3).Select(c => { int p = c / 3 * PrimLayout.TexTriStride + c % 3 * 5; return (o.D[p], o.D[p + 1], o.D[p + 2], o.D[p + 3], o.D[p + 4]); }).ToArray();
		}
		private static double[] Xs(GltfModel m, int part = -1) {
			using var scene = new Lua3DScene();
			int rest = scene.NewObject(), one = scene.NewObject();
			if (part >= 0) m.SetPartObject(part, one);
			m.Pose(scene, rest, -1, 0, 0, 0, 0, 0, 1);
			m.ClearPartObjects();
			return Corners(scene, part >= 0 ? one : rest).Select(c => c.Item1).ToArray();
		}
		private static void Same<T>(T[] want, T[]? got) => Assert.Equal<T>(want, got);
		private static readonly float[] Tri = [0, 0, 0, 1, 0, 0, 0, 1, 0];
		private const string Quad = "\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0},\"indices\":1,\"material\":0}]}],\"nodes\":[{\"mesh\":0}]";

		// ---- parts and triangles ----
		[Fact]
		public void PartsWithoutIndicesComeAfterAllOthers() {
			var g = new Gltf();
			int pos = g.Add("VEC3", Tri), idx = g.Add("SCALAR", new ushort[] { 0, 1, 2 });
			string P(int mat, bool indexed, int mode = 4) => $"{{\"attributes\":{{\"POSITION\":{pos}}},\"material\":{mat},\"mode\":{mode}{(indexed ? ",\"indices\":" + idx : "")}}}";
			var m = Load(g, $"\"materials\":[{{}},{{}},{{}},{{}},{{}}],\"meshes\":[{{\"primitives\":[{P(0, true)},{P(1, false)},{P(2, true)},{P(3, true, 1)},{P(4, false, 0)}]}}],"
				+ "\"nodes\":[{\"mesh\":0},{\"mesh\":0,\"translation\":[10,0,0]}]");
			Assert.Equal([0, 2, 3, 0, 2, 3, 1, 1], Enumerable.Range(0, m.PartCount()).Select(m.PartMaterial));
			Same([0, 1, 0], Xs(m, 1));
			Assert.Empty(Xs(m, 2));
			Same([10, 11, 10], Xs(m, 4));
			Same([0, 1, 0], Xs(m, 6));
			Same([10, 11, 10], Xs(m, 7));
			Assert.Equal((0.0, 0.0, 0.0, 11.0, 1.0, 0.0), m.GetBounds());
			Assert.Contains("points and lines: not drawn (mode 0, 1)", m.Warnings().Split('\n'));

			// no node uses the mesh
			var loose = Load(g, $"\"materials\":[{{}},{{}}],\"meshes\":[{{\"primitives\":[{P(1, false)}]}},{{\"primitives\":[{P(0, true)}]}}]");
			Assert.Equal([0, 1], Enumerable.Range(0, 2).Select(loose.PartMaterial));
		}

		[Fact]
		public void StripsAndFansBecomeTriangles() {
			var g = new Gltf();
			int pos = g.Add("VEC3", Enumerable.Range(0, 6).SelectMany(i => new float[] { i, i * i, 0 }).ToArray());
			int strip = g.Add("SCALAR", new byte[] { 0, 1, 2, 3, 3, 4 }), fan = g.Add("SCALAR", new uint[] { 5, 0, 1, 1, 2 });
			var m = Load(g, $"\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{pos}}},\"indices\":{strip},\"mode\":5}},{{\"attributes\":{{\"POSITION\":{pos}}},\"indices\":{fan},\"mode\":6}},{{\"attributes\":{{\"POSITION\":{pos}}},\"mode\":5}}]}}]");
			Same([0, 1, 2, 1, 3, 2], Xs(m, 0));             // 2 3 3 and 3 3 4 have no area
			Same([0, 1, 5, 1, 2, 5], Xs(m, 1));
			Same([0, 1, 2, 1, 3, 2, 2, 3, 4, 3, 5, 4], Xs(m, 2));
			Assert.Equal("", m.Warnings());
		}

		[Fact]
		public void SparseValuesReplaceTheBase() {
			var g = new Gltf();
			string Sparse(int[] at, byte[] values) => $"\"sparse\":{{\"count\":{at.Length},\"indices\":{{\"bufferView\":{g.View(at.Select(i => (byte)i).ToArray())},\"componentType\":5121}},\"values\":{{\"bufferView\":{g.View(values)}}}}}";
			int full = g.Add(3, "VEC3", 5126, $"\"bufferView\":{g.View(Gltf.Raw(Tri))},{Sparse([1], Gltf.Raw(7f, 0, 0))}");
			int empty = g.Add(3, "VEC3", 5126, Sparse([0, 2], Gltf.Raw(4f, 1, 0, 5, 2, 0)));
			int uv = g.Add(3, "VEC2", 5121, "\"normalized\":true," + Sparse([2], [255, 51]));
			int idx = g.Add(3, "SCALAR", 5123, $"\"bufferView\":{g.View(Gltf.Raw<ushort>(0, 1, 2))},{Sparse([0], Gltf.Raw<ushort>(2))}");
			var m = Load(g, $"\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{full}}},\"indices\":{idx}}},{{\"attributes\":{{\"POSITION\":{empty},\"TEXCOORD_0\":{uv}}}}}]}}]");
			Same([0, 7, 0], Xs(m, 0));
			Same([4, 0, 5], Xs(m, 1));
			Same([0f, 0, 0, 0, 1, 0.2f], m._prims[1].Uv);
			Same([2, 1, 2], m._prims[0].Idx);
			Assert.Equal("", m.Warnings());

			var bad = new Gltf();
			int broken = bad.Add(3, "VEC3", 5126, $"\"sparse\":{{\"count\":1,\"indices\":{{\"bufferView\":{bad.View([3])},\"componentType\":5121}},\"values\":{{\"bufferView\":{bad.View(new byte[12])}}}}}");
			Assert.Contains("does not have", Assert.Throws<InvalidDataException>(() => Load(bad, $"\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{broken}}}}}]}}]")).Message);
		}

		// ---- vertex data ----
		[Fact]
		public void TangentsSecondUvAndColoursAreRead() {
			var g = new Gltf();
			int pos = g.Add("VEC3", Tri), nrm = g.Add("VEC3", new float[] { 0, 0, 1, 0, 0, 1, 0, 0, 1 });
			int tan = g.Add("VEC4", new float[] { 1, 0, 0, -0.5f, 0, 1, 0, 1, 1, 0, 0, 3 }), uv1 = g.Add("VEC2", new ushort[] { 0, 65535, 0, 0, 65535, 0 }, ",\"normalized\":true");
			int rgb = g.Add("VEC3", new float[] { 0.21586f, 0, 1, 1, 1, 1, 0.5f, 2, -1 }), rgba = g.Add("VEC4", new byte[] { 255, 0, 128, 64, 255, 255, 255, 255, 0, 0, 0, 0 }, ",\"normalized\":true");
			int white = g.Add("VEC3", Enumerable.Repeat(1f, 9).ToArray()), zero = g.Add("VEC4", new float[] { 1, 0, 0, 1, 0, 0, 0, 1, 1, 0, 0, 1 });
			string rest = $"\"materials\":[{{\"pbrMetallicRoughness\":{{\"metallicFactor\":0}}}}],\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{pos},\"NORMAL\":{nrm},\"TANGENT\":{tan},\"TEXCOORD_1\":{uv1},\"COLOR_0\":{rgb}}}}},"
				+ $"{{\"attributes\":{{\"POSITION\":{pos},\"NORMAL\":{nrm},\"TANGENT\":{zero},\"COLOR_0\":{rgba}}}}},{{\"attributes\":{{\"POSITION\":{pos},\"TANGENT\":{tan},\"COLOR_0\":{white}}}}}]}}]";
			var m = Load(g, rest);
			Same([1f, 0, 0, -1, 0, 1, 0, 1, 1, 0, 0, 1], m._prims[0].Tan);
			Same([0f, 1, 0, 0, 1, 0], m._prims[0].Uv2);
			Same([0xFFFF0080u, 0xFFFFFFFFu, 0xFF00FFBCu], m._prims[0].Col);   // linear 0.216 = 128, 0.5 = 188
			Same([0x40BC00FFu, 0xFFFFFFFFu, 0u], m._prims[1].Col);
			Assert.Null(m._prims[1].Tan);   // one is zero
			Assert.Null(m._prims[2].Tan);   // no normals
			Assert.Null(m._prims[2].Col);
			Assert.Null(m.PartImport(0));
			Assert.Equal("vertex colours: only with {vertexColor = true}", m.Warnings());

			var followed = Load(g, rest, Options("{vertexColor = true}"));
			Assert.Equal("", followed.Warnings());
			Assert.Equal("color", followed.PartImport(0)!.VertexColor);
			Assert.Null(followed.PartImport(2));
			var data = Load(g, rest, Options("{vertexColor = 'occlusion'}"));
			Same([0xFFFF0037u, 0xFFFFFFFFu, 0xFF00FF80u], data._prims[0].Col);
			Assert.Equal("occlusion", data.PartImport(1)!.VertexColor);
		}

		[Fact]
		public void TheFourStrongestOfEightJointsStay() {
			var g = new Gltf();
			int pos = g.Add("VEC3", Tri), j0 = g.Add("VEC4", new byte[] { 0, 1, 2, 3, 0, 0, 0, 0, 0, 1, 2, 3 }), j1 = g.Add("VEC4", new byte[] { 4, 5, 6, 7, 0, 0, 0, 0, 4, 5, 6, 7 });
			int w0 = g.Add("VEC4", new float[] { .1f, .05f, .2f, .05f, 1, 0, 0, 0, .25f, .25f, .25f, .25f }), w1 = g.Add("VEC4", new float[] { .3f, .1f, .15f, .05f, 0, 0, 0, 0, 0, 0, 0, 0 });
			string joints = string.Join(",", Enumerable.Repeat("{}", 8));
			var m = Load(g, $"\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{pos},\"JOINTS_0\":{j0},\"WEIGHTS_0\":{w0},\"JOINTS_1\":{j1},\"WEIGHTS_1\":{w1}}}}}]}}],\"nodes\":[{joints}],\"skins\":[{{\"joints\":[0,1,2,3,4,5,6,7]}}]");
			var p = m._prims[0];
			Same([4, 2, 6, 0], p.Jt[..4]);
			var expected = new[] { .3, .2, .15, .1 }.Select(w => w / .75).ToArray();
			for (int k = 0; k < 4; k++) Assert.Equal(expected[k], p.Wt[k], 5);
			Same([1f, 0, 0, 0, .25f, .25f, .25f, .25f], p.Wt[4..]);
			Same([0, 1, 2, 3], p.Jt[8..]);
			Assert.Equal("more than 4 joints per vertex: the 4 strongest are used", m.Warnings());
		}

		[Fact]
		public void MorphTargetsAreKept() {
			var g = new Gltf();
			int pos = g.Add("VEC3", Tri), idx = g.Add("SCALAR", new ushort[] { 0, 1, 2 }), a = g.Add("VEC3", Enumerable.Range(0, 9).Select(i => (float)i).ToArray()), b = g.Add(3, "VEC3", 5126, "");
			int times = g.Add("SCALAR", new float[] { 0, 2 }), weights = g.Add("SCALAR", new float[] { 0, 1, .5f, .25f });
			var m = Load(g, $"\"meshes\":[{{\"weights\":[0.5,0],\"primitives\":[{{\"attributes\":{{\"POSITION\":{pos}}},\"indices\":{idx},\"targets\":[{{\"POSITION\":{a}}},{{\"POSITION\":{b},\"NORMAL\":{a}}}]}}]}}],"
				+ "\"nodes\":[{\"mesh\":0},{\"mesh\":0,\"weights\":[0,1]}],\"animations\":[{\"channels\":[{\"sampler\":0,\"target\":{\"node\":1,\"path\":\"weights\"}}],\"samplers\":[{\"input\":" + times + ",\"output\":" + weights + "}]}]");
			Assert.Equal(Enumerable.Range(0, 9).Select(i => (float)i), m._prims[0].Morphs![0].Pos!);
			Assert.Equal(new float[9], m._prims[0].Morphs![1].Pos!);
			Assert.Equal(9, m._prims[0].Morphs![1].Nrm!.Length);
			Same([.5f, 0], m._prims[0].MorphWeights);
			Same([0f, 1], m._prims[1].MorphWeights);
			var (node, keys) = Assert.Single(m._anims[0].Morphs!);
			Assert.Equal((1, 2, 2.0), (node, keys.Stride, m.Duration(0)));
			Same([0f, 1, .5f, .25f], keys.Vals);
			Same([0, 2.5, 3, 0, 1, 0], Xs(m));
			Assert.Equal((2, "morph0", "morph1", ""), (m.MorphCount(), m.MorphName(0), m.MorphName(1), m.MorphName(2)));
			Assert.Equal("", m.Warnings());
		}

		// ---- uv ----
		[Fact]
		public void BaseTextureUsesItsSetAndTransform() {
			var g = new Gltf();
			float[] a = [0, 0, 1, 0, 0, 1], b = [0, 0, .5f, 0, 0, .25f];
			int pos = g.Add("VEC3", Tri), set0 = g.Add("VEC2", a), set1 = g.Add("VEC2", b);
			string File(string slot, string more = "") => $"\"images\":[{{{Red}}}],\"textures\":[{{\"source\":0}}],\"materials\":[{{{more}\"pbrMetallicRoughness\":{{\"metallicFactor\":0,\"baseColorTexture\":{{\"index\":0{slot}}}}}}}],"
				+ $"\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{pos},\"TEXCOORD_0\":{set0},\"TEXCOORD_1\":{set1}}},\"material\":0}}]}}]";
			string Move(string values) => ",\"extensions\":{\"KHR_texture_transform\":{" + values + "}}";
			void Near(float[] want, float[] got) { Assert.Equal(want.Length, got.Length); for (int i = 0; i < want.Length; i++) Assert.Equal(want[i], got[i], 5); }

			Assert.Equal(a, Load(g, File(""))._prims[0].Uv);
			Assert.Equal(b, Load(g, File(",\"texCoord\":1"))._prims[0].Uv);
			Assert.Equal(b, Load(g, File(Move("\"texCoord\":1")))._prims[0].Uv);
			Assert.Equal(a, Load(g, File(",\"texCoord\":2"))._prims[0].Uv);
			// the example of the extension text: lower left quarter, a quarter turn
			var turned = Load(g, File(Move("\"offset\":[0,1],\"rotation\":1.57079632679,\"scale\":[0.5,0.5]")));
			Near([0, 1, 0, .5f, .5f, 1], turned._prims[0].Uv);
			Assert.Null(turned._prims[0].Set0);
			Assert.Null(turned.PartImport(0));
			Assert.Equal("", turned.Warnings());

			// with maps the file's own set stays beside it
			var maps = Load(g, File(Move("\"scale\":[2,2]"), "\"occlusionTexture\":{\"index\":0,\"texCoord\":1,\"strength\":0.5},"));
			Near([0, 0, 2, 0, 0, 2], maps._prims[0].Uv);
			Assert.Equal(a, maps._prims[0].Set0);
			var im = maps.PartImport(0)!;
			Assert.Equal((2f, 1, 0.5f), (im.Base!.Su, im.Occlusion!.TexCoord, im.Occlusion.Scale));
			Assert.Equal("", maps.Warnings());
		}

		[Fact]
		public void ManyRepeatsBesideASecondSetWarn() {
			var g = new Gltf();
			int pos = g.Add("VEC3", Tri), set0 = g.Add("VEC2", new float[] { -10, 0, 30, 0, 0, 1 }), set1 = g.Add("VEC2", new float[6]);
			string rest = $"\"images\":[{{{Red}}}],\"textures\":[{{\"source\":0}}],\"materials\":[{{\"occlusionTexture\":{{\"index\":0,\"texCoord\":1}},\"pbrMetallicRoughness\":{{\"metallicFactor\":0}}}}],"
				+ $"\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{pos},\"TEXCOORD_0\":{set0},\"TEXCOORD_1\":{set1}}},\"material\":0}}]}}]";
			Assert.Equal("uv covers 40 repeats: less exact", Load(g, rest).Warnings());
			Assert.Equal("", Load(g, rest.Replace("\"texCoord\":1", "\"texCoord\":0")).Warnings());
		}

		[Fact]
		public void ANormalMapMakesTangents() {
			var g = new Gltf();
			// two quads that share an edge, the second one with mirrored u
			int pos = g.Add("VEC3", new float[] { 0, 0, 0, 1, 0, 0, 2, 0, 0, 0, 1, 0, 1, 1, 0, 2, 1, 0 }), nrm = g.Add("VEC3", Enumerable.Range(0, 6).SelectMany(_ => new float[] { 0, 0, 2 }).ToArray());
			int uv = g.Add("VEC2", new float[] { 0, 1, 1, 1, 0, 1, 0, 0, 1, 0, 0, 0 }), idx = g.Add("SCALAR", new ushort[] { 0, 1, 4, 0, 4, 3, 1, 2, 5, 1, 5, 4 });
			string File(string attributes, string slot = "") => $"\"images\":[{{{Red}}}],\"textures\":[{{\"source\":0}}],\"materials\":[{{\"normalTexture\":{{\"index\":0{slot}}},\"pbrMetallicRoughness\":{{\"metallicFactor\":0}}}}],"
				+ $"\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{pos},\"TEXCOORD_0\":{uv}{attributes}}},\"indices\":{idx},\"material\":0}}]}}]";
			var m = Load(g, File($",\"NORMAL\":{nrm}"));
			var p = m._prims[0];
			Assert.Equal((8, 32, 12), (p.Pos.Length / 3, p.Tan!.Length, p.Idx.Length));   // the two seam vertices split
			for (int c = 0; c < 12; c++) {
				int v = p.Idx[c]; float turn = c < 6 ? 1 : -1;
				Assert.Equal((turn, 0f, 0f, turn), (p.Tan[v * 4], p.Tan[v * 4 + 1], p.Tan[v * 4 + 2], p.Tan[v * 4 + 3]));
			}
			var plain = Load(g, File($",\"NORMAL\":{nrm}"), Options("{maps = false}"));
			Assert.Null(plain._prims[0].Tan);
			Assert.Equal(Xs(plain), Xs(m));
			// a transform that mirrors u turns the tangent
			var mirrored = Load(g, File($",\"NORMAL\":{nrm}", ",\"extensions\":{\"KHR_texture_transform\":{\"scale\":[-1,1]}}"))._prims[0];
			Assert.Equal(-1, mirrored.Tan![mirrored.Idx[0] * 4]);
			// no normals: those of the faces
			var flat = Load(g, File(""))._prims[0];
			Assert.Equal((12, 48), (flat.Pos.Length / 3, flat.Tan!.Length));
			Same([0f, 0, 1], flat.Nrm![..3]);
			Same([0f, 1, 1], new[] { flat.Uv[0], flat.Uv[1], flat.Uv[2] });
		}

		// ---- skins ----
		private static (Gltf, string) TwoSkins() {
			var g = new Gltf();
			int pos = g.Add("VEC3", Tri), idx = g.Add("SCALAR", new ushort[] { 0, 1, 2 }), joints = g.Add("VEC4", new byte[12]), weights = g.Add("VEC4", new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 });
			int inverse = g.Add("MAT4", new float[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, -1, 0, 0, 1 });
			// joints: 2 at x 1 and 3 at y 5 under it, 4 at z 7 on its own
			string rest = $"\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{pos},\"JOINTS_0\":{joints},\"WEIGHTS_0\":{weights}}},\"indices\":{idx}}}]}}],"
				+ "\"nodes\":[{\"mesh\":0,\"skin\":0},{\"mesh\":0,\"skin\":1},{\"translation\":[1,0,0],\"children\":[3]},{\"translation\":[0,5,0]},{\"translation\":[0,0,7]},{\"mesh\":0,\"skin\":2},{\"mesh\":0,\"skin\":3}],"
				+ $"\"skins\":[{{\"joints\":[2],\"inverseBindMatrices\":{inverse}}},{{\"joints\":[3]}},{{\"joints\":[4]}},{{\"joints\":[2],\"inverseBindMatrices\":{inverse}}}]";
			return (g, rest);
		}

		[Fact]
		public void EverySkinMovesItsOwnParts() {
			var (g, rest) = TwoSkins();
			var m = Load(g, rest);
			Assert.Equal((1, 4), (m.JointCount(), m.PartCount()));
			using var scene = new Lua3DScene();
			for (int i = 1; i <= 4; i++) { scene.NewObject(); m.SetPartObject(i - 1, i); }
			m.Pose(scene, 1, -1, 0, 0, 0, 0, 0, 1);
			Assert.Equal((0.0, 0.0, 0.0), At(scene, 1));
			Assert.Equal((1.0, 5.0, 0.0), At(scene, 2));   // no inverse matrices
			Assert.Equal((0.0, 0.0, 7.0), At(scene, 3));
			Assert.Equal((0.0, 0.0, 0.0), At(scene, 4));
			Assert.Equal("", m.Warnings());

			// the joint of skin 0 goes to x 4: the joint below follows, the other stays
			using var lua = new Lua();
			m.PoseJoints(scene, 1, -1, 0, (LuaTable)lua.DoString("return {4, 0, 0}")[0], 0, 0, 0, 0, 1);
			Assert.Equal((3.0, 0.0, 0.0), At(scene, 1));
			Assert.Equal((4.0, 5.0, 0.0), At(scene, 2));
			Assert.Equal((0.0, 0.0, 7.0), At(scene, 3));
			Assert.Equal((3.0, 0.0, 0.0), At(scene, 4));
			static (double, double, double) At(Lua3DScene s, int id) { var c = Corners(s, id)[0]; return (Math.Round(c.Item1, 9), Math.Round(c.Item2, 9), Math.Round(c.Item3, 9)); }
		}

		// ---- lights and materials ----
		[Fact]
		public void LightsAreListedInModelSpace() {
			var g = new Gltf();
			var m = Load(g, "\"extensions\":{\"KHR_lights_punctual\":{\"lights\":[{\"type\":\"point\",\"color\":[1,0.5,0.25],\"intensity\":3,\"range\":4,\"name\":\"bulb\"},{\"type\":\"spot\",\"spot\":{\"outerConeAngle\":0.5}}]}},"
				+ "\"nodes\":[{\"translation\":[1,2,3],\"children\":[1,2]},{\"name\":\"low\",\"translation\":[0,-1,0],\"extensions\":{\"KHR_lights_punctual\":{\"light\":0}}},"
				+ "{\"name\":\"beam\",\"rotation\":[0,0.70710678,0,0.70710678],\"extensions\":{\"KHR_lights_punctual\":{\"light\":1}}},{\"extensions\":{\"KHR_lights_punctual\":{\"light\":9}}}]");
			var l = m.Lights();
			Assert.Equal(2, l.Length);
			Assert.Equal(("point", "bulb", 1.0, .5, .25, 3.0, 4.0, 1), (l[0].type, l[0].name, l[0].r, l[0].g, l[0].b, l[0].intensity, l[0].range, l[0].node));
			Assert.Equal((1.0, 1.0, 3.0, 0.0, 0.0, -1.0), (l[0].x, l[0].y, l[0].z, l[0].dx, l[0].dy, l[0].dz));
			Assert.Equal(("spot", "beam", 1.0, 1.0, 0.0), (l[1].type, l[1].name, l[1].r, l[1].intensity, l[1].range));
			Assert.Equal(-1, l[1].dx, 6); Assert.Equal(0, l[1].dz, 6);
			Assert.Equal((0.0, .5 * 180 / Math.PI), (l[1].inner, l[1].outer));
			Assert.Equal("lights: listed by Lights(), they light nothing", m.Warnings());
			using var lua = LuaState(); lua["m"] = m;
			Assert.Equal("bulb 2 4", lua.DoString("local l = m:Lights() return l[0].name .. ' ' .. l.Length .. ' ' .. math.floor(l[0].range)")[0]);
			Assert.Empty(Load(g, "\"nodes\":[{}]").Lights());
		}

		[Fact]
		public void MaterialsAreRecorded() {
			var g = new Gltf();
			g.Add("VEC3", Tri); g.Add("SCALAR", new ushort[] { 0, 1, 2 });
			const string layers = "\"extensions\":{\"KHR_materials_clearcoat\":{\"clearcoatFactor\":0.5,\"clearcoatTexture\":{\"index\":0},\"clearcoatNormalTexture\":{\"index\":0,\"scale\":2}},\"KHR_materials_sheen\":{\"sheenColorFactor\":[0.1,0.2,0.3]},"
				+ "\"KHR_materials_anisotropy\":{\"anisotropyStrength\":0.4,\"anisotropyRotation\":1.5707963},\"KHR_materials_iridescence\":{\"iridescenceThicknessMaximum\":300},\"KHR_materials_ior\":{\"ior\":1.4},\"KHR_materials_emissive_strength\":{\"emissiveStrength\":5},\"KHR_materials_volume\":{\"thicknessFactor\":2}}";
			string rest = $"\"images\":[{{{Red}}}],\"samplers\":[{{\"wrapS\":33071,\"magFilter\":9729,\"minFilter\":9987}}],\"textures\":[{{\"source\":0,\"sampler\":0}}],"
				+ "\"materials\":[{\"name\":\"a\",\"doubleSided\":true,\"alphaMode\":\"MASK\",\"alphaCutoff\":0.3,\"emissiveFactor\":[1,0.5,0],\"normalTexture\":{\"index\":0,\"scale\":0.5},"
				+ "\"pbrMetallicRoughness\":{\"baseColorFactor\":[0.5,0.25,1,0],\"metallicFactor\":0.7,\"roughnessFactor\":0.2,\"baseColorTexture\":{\"index\":0}}," + layers + "}]," + Quad;
			var m = Load(g, rest);
			var im = m.PartImport(0)!;
			// a default load leaves the look alone
			Same([1f, 1, 1, 1], im.Color);
			Assert.Equal((0f, .2f, -1, .5f, true, ""), (im.Metal, im.Rough, im.Alpha, im.Cutoff, im.DoubleSided, im.VertexColor));
			Assert.Equal(new float[3], im.Emissive);
			Assert.Equal((.5f, 10497, 9729, 9987), (im.Normal!.Scale, im.Normal.WrapS, im.Normal.Mag, im.Normal.Min));
			Assert.Equal((.5f, 0f), (im.Extra["clearcoat"][0], im.Extra["clearcoatRoughness"][0]));
			Same([.1f, .2f, .3f], im.Extra["sheenColor"]);
			Assert.Equal((.4f, 90f), (im.Extra["anisotropy"][0], MathF.Round(im.Extra["anisotropyRotation"][0], 3)));
			Same([100f, 300], im.Extra["iridescenceThickness"]);
			Assert.Equal((1.4f, 2f, 5f), (im.Extra["ior"][0], im.Extra["thickness"][0], im.EmissiveStrength));
			Assert.Equal(["clearcoat", "clearcoatNormal"], im.ExtraMaps.Keys.Order());
			Assert.Equal(2, im.ExtraMaps["clearcoatNormal"].Scale);

			var all = Load(g, rest, Options("{metal = true, emissive = true, alpha = true, cull = true, colorFactor = true, samplers = true}")).PartImport(0)!;
			Same([.5f, .25f, 1, 0], all.Color);
			Same([1f, .5f, 0], all.Emissive);
			Assert.Equal((.7f, 1, .3f, true, 33071, 10497, "mipmap"), (all.Metal, all.Alpha, all.Cutoff, all.DoubleSided, all.Normal!.WrapS, all.Normal.WrapT, all.Filter));
			Assert.Equal(0, Load(g, rest, Options("{alpha = true}")).PartImport(0)!.Color[3]);
			Assert.Null(Load(g, rest, Options("{maps = false}")).PartImport(0));

			var info = m.MaterialInfo(0)!;
			Assert.Equal(("a", .5f, 0.0, .7f, "mask", .3f, true, false), (info.name, (float)info.r, info.a, (float)info.metal, info.alpha, (float)info.cutoff, info.doubleSided, info.unlit));
			Assert.Equal((true, true, false, false, false, 5.0), (info.baseMap, info.normalMap, info.ormMap, info.occlusionMap, info.emissiveMap, info.emissiveStrength));
			Assert.Null(m.MaterialInfo(1));
		}

		[Theory]
		[InlineData("", "", false)]
		[InlineData("\"extensions\":{\"KHR_materials_unlit\":{}}", "", false)]
		[InlineData("\"extensions\":{\"KHR_materials_ior\":{\"ior\":1.2},\"KHR_materials_specular\":{\"specularFactor\":0}}", "", false)]
		[InlineData("\"extensions\":{\"KHR_materials_clearcoat\":{\"clearcoatFactor\":0}}", "", false)]
		[InlineData("\"extensions\":{\"KHR_materials_clearcoat\":{\"clearcoatFactor\":1}}", "", true)]
		[InlineData("\"extensions\":{\"KHR_materials_transmission\":{\"transmissionFactor\":1}}", "", true)]
		[InlineData("\"occlusionTexture\":{\"index\":0}", "", true)]
		[InlineData("\"emissiveTexture\":{\"index\":0}", "", true)]
		[InlineData("\"emissiveTexture\":{\"index\":0},\"extensions\":{\"KHR_materials_unlit\":{}}", "", false)]
		[InlineData("\"emissiveTexture\":{\"index\":7}", "", false)]
		[InlineData("\"emissiveFactor\":[0,1,0]", "", false)]
		[InlineData("\"emissiveFactor\":[0,1,0]", "emissive", true)]
		[InlineData("", "metal", true)]
		[InlineData("", "alpha", false)]
		[InlineData("\"alphaMode\":\"BLEND\"", "alpha", true)]
		[InlineData("\"alphaMode\":\"MASK\"", "alpha", false)]
		[InlineData("\"alphaMode\":\"MASK\",\"alphaCutoff\":0.2", "alpha", true)]
		[InlineData("\"doubleSided\":false", "cull", false)]
		public void OnlySomePartsNeedAMaterial(string material, string option, bool needs) {
			var g = new Gltf();
			g.Add("VEC3", Tri); g.Add("SCALAR", new ushort[] { 0, 1, 2 });
			var m = Load(g, $"\"images\":[{{{Red}}}],\"textures\":[{{\"source\":0}}],\"materials\":[{{{material}}}]," + Quad, option == "" ? null : Options($"{{{option} = true}}"));
			Assert.Equal(needs, m.PartImport(0) != null);
		}

		[Fact]
		public void GlassIsImported() {
			var g = new Gltf();
			g.Add("VEC3", Tri); g.Add("SCALAR", new ushort[] { 0, 1, 2 });
			var m = Load(g, $"\"images\":[{{{Red}}}],\"textures\":[{{\"source\":0}}],\"materials\":[{{\"extensions\":{{\"KHR_materials_transmission\":{{\"transmissionFactor\":0.5,\"transmissionTexture\":{{\"index\":0}}}},"
				+ "\"KHR_materials_volume\":{\"thicknessFactor\":2,\"thicknessTexture\":{\"index\":0},\"attenuationDistance\":3,\"attenuationColor\":[1,0.214041,0]}}}]," + Quad, Options("{alpha = true}"));
			var plan = Assert.Single(m.LookPlans);
			Assert.Equal(("auto", 0.5, 2.0, 3.0), (plan.Values["alphaMode"], plan.Values["transmission"], plan.Values["thickness"], plan.Values["attenuationDistance"]));
			Assert.Equal(0.5, (double)((object?[])plan.Values["attenuationColor"]!)[1]!, 3);
			Assert.Contains(plan.Maps, p => p.Key == "transmissionMap");
			Assert.Contains(plan.Maps, p => p.Key == "thicknessMap");
			Assert.DoesNotContain("volume", m.Warnings());
		}

		[Fact]
		public void SizeAndFilterReachMapsWithoutABaseTexture() {
			var g = new Gltf();
			g.Add("VEC3", Tri); g.Add("SCALAR", new ushort[] { 0, 1, 2 });
			string File(string extras) => $"\"images\":[{{{Red}}}],\"samplers\":[{{\"magFilter\":9729,\"minFilter\":9729}}],\"textures\":[{{\"source\":0,\"sampler\":0}}],\"materials\":[{{\"normalTexture\":{{\"index\":0}}{extras}}}]," + Quad;
			(int, string?) Of(string extras, string options) { var im = Load(g, File(extras), Options(options)).PartImport(0)!; return (im.MaxSize, im.Filter); }
			Assert.Equal((512, null), Of("", "{}"));
			Assert.Equal((1024, "linear"), Of("", "{maxSize = 1024, samplers = true}"));
			Assert.Equal((512, "aniso8"), Of("", "{filter = 'aniso8', samplers = true}"));
			Assert.Equal((3000, null), Of(",\"extras\":{\"maxSize\":3000,\"filter\":\"nearest\"}", "{maxSize = 64, filter = 'mipmap'}"));
		}

		// ---- images ----
		private static byte[] Ktx(int vk, byte[] data, int w = 4, int h = 4) {
			var head = new byte[104];
			new byte[] { 0xAB, 0x4B, 0x54, 0x58, 0x20, 0x32, 0x30, 0xBB, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(head, 0);
			Gltf.Raw(vk, 1, w, h, 0, 0, 1, 1, 0).CopyTo(head, 12);
			Gltf.Raw(104L, (long)data.Length, (long)data.Length).CopyTo(head, 80);
			return [.. head, .. data];
		}

		[Fact]
		public void WebpAndKtx2AreRead() {
			var g = new Gltf();
			g.Add("VEC3", Tri); g.Add("SCALAR", new ushort[] { 0, 1, 2 });
			var blue = Enumerable.Range(0, 16).SelectMany(i => new byte[] { 0, 0, 255, (byte)(i == 5 ? 0 : 255) }).ToArray();
			string Base(int t) => $"{{\"pbrMetallicRoughness\":{{\"metallicFactor\":0,\"baseColorFactor\":[0,1,0,1],\"baseColorTexture\":{{\"index\":{t}}}}}}}";
			var m = Load(g, $"\"images\":[{{{Uri(Picture(4, 4, (_, _) => SKColors.Red, SKEncodedImageFormat.Webp), "image/webp")}}},{{{Uri(Ktx(37, blue), "image/ktx2")}}},{{{Uri(Ktx(145, new byte[16]), "image/ktx2")}}},{{{Red}}}],"
				+ "\"textures\":[{\"extensions\":{\"EXT_texture_webp\":{\"source\":0}}},{\"source\":1},{\"source\":2},{\"source\":3,\"extensions\":{\"EXT_texture_webp\":{\"source\":0}}}],\"extensionsRequired\":[\"EXT_texture_webp\"],"
				+ $"\"materials\":[{Base(0)},{Base(1)},{Base(2)},{Base(3)}]," + Quad);
			using var scene = new Lua3DScene();
			m.Register(scene);
			var tex = Enumerable.Range(0, 4).Select(i => scene._tex[Lua3DScene.ModelTextureFirst + i]).ToArray();
			Assert.Equal((4, 0xFF0000), (tex[0].W, tex[0].Pix![0]));
			Assert.Equal((4, 0x0000FF), (tex[1].W, tex[1].Pix![0]));
			Assert.True(tex[1].Pix![5] < 0);
			Assert.Equal((2, 0x00FF00), (tex[2].W, tex[2].Pix![0]));   // packed blocks have no pixels
			Assert.Equal((2, 0xFF0000), (tex[3].W, tex[3].Pix![0]));   // the plain image where the file has both
			Assert.Contains("textures that could not be read: replaced by the flat colour (1)", m.Warnings());
			Assert.DoesNotContain("extensions", m.Warnings());
		}

		[Fact]
		public void MapsAreFoundInEveryKindOfFile() {
			var pixels = Picture(8, 4, (x, y) => new SKColor((byte)(x * 30), (byte)(y * 60), 10, (byte)(x == 0 ? 0 : 255)));
			var g = new Gltf();
			g.Add("VEC3", Tri); g.Add("SCALAR", new ushort[] { 0, 1, 2 });
			int view = g.View(pixels), blocks = g.View(Ktx(145, new byte[16]));
			File.WriteAllBytes(Path.Combine(_dir, "a b.png"), pixels);
			string rest = $"\"images\":[{{\"bufferView\":{view},\"mimeType\":\"image/png\"}},{{\"uri\":\"a%20b.png\"}},{{{Uri(pixels)}}},{{\"bufferView\":{blocks}}},{{\"uri\":\"gone.png\"}}],"
				+ "\"textures\":[{\"source\":0},{\"source\":1},{\"source\":2},{\"source\":3},{\"source\":4}],\"materials\":[{\"normalTexture\":{\"index\":0},\"occlusionTexture\":{\"index\":1},\"emissiveTexture\":{\"index\":2},"
				+ "\"pbrMetallicRoughness\":{\"metallicRoughnessTexture\":{\"index\":3}},\"extensions\":{\"KHR_materials_clearcoat\":{\"clearcoatTexture\":{\"index\":4}}}}]," + Quad;
			string glb = Path.Combine(_dir, "maps.glb");
			File.WriteAllBytes(glb, g.Glb(rest));
			foreach (var m in new[] { Load(g, rest), GltfModel.Load(glb) }) {
				var im = m.PartImport(0)!;
				Assert.Empty(im.ExtraMaps);
				Assert.Contains("textures that could not be read: replaced by the flat colour (1)", m.Warnings());
				foreach (var map in new[] { im.Normal!, im.Occlusion!, im.Glow! }) {
					var image = m.ReadImage(map.Image, 4096, out string error)!;
					Assert.Equal((8, 4, ""), (image.Width, image.Height, error));
					Assert.Equal(0x000A3C00u, image.Rgba![8]);   // colour under alpha 0 stays
					Assert.Equal(0xFF0AB4D2u, image.Rgba[31]);
					var small = m.ReadImage(map.Image, 4, out _)!;
					Assert.Equal((4, 2, 8), (small.Width, small.Height, small.Rgba!.Length));
				}
				Assert.Equal("bc7", m.ReadImage(im.Orm!.Image, 4096, out _)!.Blocks!.Format.Name);
				Assert.Null(m.ReadImage(4, 4096, out string why));
				Assert.Equal("no such image", why);
			}
		}

		// ---- options ----
		private static Lua LuaState() => global::OpenTaiko.Tests.LuaLibraryTrimTests.NewState();

		[Theory]
		[InlineData("{cul = true}", "MODEL:Load: unknown option 'cul'")]
		[InlineData("{true}", "MODEL:Load: unknown option '1'")]
		[InlineData("{cull = 1}", "MODEL:Load: 'cull' needs true or false")]
		[InlineData("{maxSize = 'big'}", "MODEL:Load: 'maxSize' needs a number")]
		[InlineData("{maxSize = 0/0}", "MODEL:Load: 'maxSize' needs a number")]
		[InlineData("{filter = 'soft'}", "MODEL:Load: 'filter' needs one of nearest, linear, mipmap")]
		[InlineData("{vertexColor = 'tint'}", "MODEL:Load: 'vertexColor' needs true, false,")]
		public void WrongOptionsThrow(string table, string text) {
			using var lua = LuaState();
			lua["MODEL"] = new LuaModelFunc(_dir);
			// the engine logs the inner message
			string Said(string call) => Assert.Throws<NLua.Exceptions.LuaScriptException>(() => lua.DoString($"MODEL:{call}('none.glb', {table})")).InnerException!.Message;
			Assert.Contains(text, Said("Load"));
			foreach (string call in new[] { "Preload", "IsReady", "Evict" }) Assert.StartsWith($"MODEL:{call}: ", Said(call));
		}

		[Fact]
		public void EverySetOfOptionsIsAModelOfItsOwn() {
			var g = new Gltf();
			g.Add("VEC3", Tri); g.Add("SCALAR", new ushort[] { 0, 1, 2 });
			var noise = Picture(1500, 750, (x, y) => new SKColor((byte)(x / 8), (byte)(y / 4), 77));
			string name = Path.GetFileName(Write(g, $"\"images\":[{{{Uri(noise)}}}],\"samplers\":[{{\"magFilter\":9729}}],\"textures\":[{{\"source\":0,\"sampler\":0}}],\"materials\":[{{\"pbrMetallicRoughness\":{{\"metallicFactor\":0,\"baseColorTexture\":{{\"index\":0}}}}}}]," + Quad));
			using var lua = LuaState();
			lua["MODEL"] = new LuaModelFunc(_dir); lua["f"] = name;
			GltfModel Get(string arguments) => (GltfModel)lua.DoString($"return MODEL:Load({arguments})")[0];
			var plain = Get("f");
			Assert.Same(plain, Get("f, nil")); Assert.Same(plain, Get("f, {}")); Assert.Same(plain, Get("f, {cull = false, maps = true, maxSize = 512}"));
			var large = GltfModel.Load(Path.Combine(_dir, name), null, Options("{maxSize = 1024, filter = 'aniso4'}"));
			Assert.NotSame(plain, large);
			Assert.Same(large, GltfModel.Load(Path.Combine(_dir, name), null, Options("{filter = 'aniso4', maxSize = 1024, alpha = false}")));
			Assert.Same(Get("f, {smooth = true}"), Get("f, {smooth = true}"));
			Assert.True(Get("f, {smooth = true}").GetSmoothShading());
			Assert.False(Get("f, {smooth = false}").GetSmoothShading());

			// both in one scene, each with its own texture; released pixels come back in the asked size
			using var scene = new Lua3DScene();
			plain.Register(scene); large.Register(scene);
			var sizes = scene._tex.Values.Select(t => (t.W, t.H, t.Filter)).ToArray();
			Same([(512, 256, 0), (1024, 512, 34)], sizes);
			foreach (var t in scene._tex.Values) {
				var before = t.Pix;
				t.ReleaseUploaded();
				Assert.True(t.Restore());
				Assert.Equal(before, t.Pix);
			}
			Assert.Equal(1, scene._tex.Values.Count(t => t.Material!.Value.Key.EndsWith("|filter=aniso4;maxSize=1024")));
			var followed = Get("f, {samplers = true}");
			followed.Register(scene);
			Assert.Equal(2, scene._tex.Values.Last().Filter);
			Assert.Equal("", followed.Warnings().Replace("textures over 512 pixels: scaled down (largest 1500x750), set \"maxSize\" in the material's extras or load with {maxSize = 1024}", ""));

			// the cache calls take the options too
			Assert.Equal(true, lua.DoString("return MODEL:IsReady(f, {samplers = true})")[0]);
			Assert.Equal(false, lua.DoString("return MODEL:IsReady(f, {cull = true})")[0]);
			lua.DoString("MODEL:Evict(f, {samplers = true})");
			Assert.Equal(false, lua.DoString("return MODEL:IsReady(f, {samplers = true})")[0]);
			Assert.Equal(true, lua.DoString("return MODEL:IsReady(f)")[0]);
			Assert.Equal(true, lua.DoString("return MODEL:Preload(f, {cull = true})")[0]);
			Assert.True(SpinWait.SpinUntil(() => (bool)lua.DoString("return MODEL:IsReady(f, {cull = true})")[0], 20000));
		}

		[Fact]
		public void MaxSizeFollowsTheQuality() {
			Assert.Equal([512, 1024, 2048, 4096], new[] { "low", "medium", "high", "ultra" }.Select(q => ModelOptions.SizeLimit(q, 16384)));
			Assert.Equal(2048, ModelOptions.SizeLimit("ultra", 2048));
			Assert.Equal(1024, Options("{maxSize = 4096}", 1024).MaxSize);
			Assert.Equal(4096, Options("{maxSize = 1e9}").MaxSize);
			Assert.Equal(200, Options("{maxSize = 200}", 512).MaxSize);
			Assert.Equal(16, Options("{maxSize = -4}").MaxSize);
			Assert.Equal(4096, ModelImagePlan.Limit(0, 720, 30, 30));
		}

		[Fact]
		public void ADefaultLoadIgnoresMetal() {
			var g = new Gltf();
			g.Add("VEC3", Tri); g.Add("SCALAR", new ushort[] { 0, 1, 2 });
			using var scene = new Lua3DScene();
			var made = new List<(double[], int)>();
			foreach (int metal in new[] { 0, 1 }) {
				var m = Load(g, $"\"materials\":[{{\"emissiveFactor\":[{metal},0,0],\"pbrMetallicRoughness\":{{\"baseColorFactor\":[0.5,0.5,0.5,1],\"metallicFactor\":{metal}}}}}]," + Quad);
				int id = scene.NewObject();
				m.Register(scene); m.Pose(scene, id, -1, 0, 0, 0, 0, 20, 1);
				var d = scene._objects[id].D[..PrimLayout.TexTriStride];
				Assert.Null(m.PartImport(0));
				made.Add((d.Where((_, i) => i != PrimLayout.TexTriTex).ToArray(), scene._tex[(int)d[PrimLayout.TexTriTex]].Pix![0]));
			}
			Assert.Equal(made[0].Item1, made[1].Item1);
			Assert.Equal((0x7F7F7F, 0x7F7F7F), (made[0].Item2, made[1].Item2));
		}

		// ---- broken files ----
		[Fact]
		public void BrokenExtrasLeaveTheModel() {
			var g = new Gltf();
			g.Add("VEC3", Tri); g.Add("SCALAR", new ushort[] { 0, 1, 2 });
			int nrm = g.Add("VEC3", new float[] { 0, 0, 1, 0, 0, 1, 0, 0, 1 }), joints = g.Add("VEC4", new byte[12]), weights = g.Add("VEC4", Enumerable.Repeat(.25f, 12).ToArray());
			int past = g.Add(9999, "VEC4", 5126, "\"bufferView\":0"), none = 77;
			string Prim(string attributes, string more = "") => $"\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":0,\"NORMAL\":{nrm},\"JOINTS_0\":{joints},\"WEIGHTS_0\":{weights}{attributes}}},\"indices\":1,\"material\":0{more}}}]}}]";
			const string node = ",\"nodes\":[{\"mesh\":0}]";
			var files = new List<string> {
				Prim(",\"NOTHING\":0", ",\"targets\":[{\"POSITION\":" + past + "},{\"NORMAL\":" + none + "},5]") + node,
				Prim("") + ",\"nodes\":[{\"mesh\":0,\"weights\":[\"x\"],\"extensions\":7},{\"extensions\":{\"KHR_lights_punctual\":{\"light\":\"x\"}}},{\"extensions\":{\"KHR_lights_punctual\":{\"light\":0}}}],\"extensions\":{\"KHR_lights_punctual\":{\"lights\":[{\"type\":5,\"color\":[1,2,\"x\"],\"spot\":3}]}}",
				Prim("") + ",\"nodes\":[{\"mesh\":0,\"skin\":1},{}],\"skins\":[{\"joints\":[1]},{\"joints\":[9]},{\"joints\":[1],\"inverseBindMatrices\":0}]",
				Prim("") + node + ",\"animations\":[{\"channels\":[{\"sampler\":0,\"target\":{\"node\":0,\"path\":\"weights\"}}],\"samplers\":[{\"input\":1,\"output\":" + past + "}]}]",
			};
			foreach (string name in new[] { "TEXCOORD_1", "TANGENT", "COLOR_0", "WEIGHTS_1", "JOINTS_1" })
				foreach (int accessor in new[] { past, none }) files.Add(Prim($",\"WEIGHTS_1\":{weights},\"JOINTS_1\":{joints}".Replace($"\"{name}\":", "\"X\":") + $",\"{name}\":{accessor}") + node);
			foreach (string material in new[] { "\"normalTexture\":4", "\"normalTexture\":{\"index\":\"x\"}", "\"normalTexture\":{\"index\":0}", "\"normalTexture\":{\"index\":1}", "\"normalTexture\":{\"index\":2}", "\"extensions\":3",
				"\"extensions\":{\"KHR_materials_sheen\":4,\"KHR_materials_ior\":{\"ior\":\"x\"}}", "\"extensions\":{\"KHR_materials_sheen\":{\"sheenColorFactor\":[1,\"x\",0]}}", "\"extras\":{\"maxSize\":0.5}", "\"occlusionTexture\":{\"index\":3,\"strength\":[],\"extensions\":{\"KHR_texture_transform\":{\"offset\":[1,{}],\"scale\":[1]}}}" })
				files.Add($"\"images\":[{{\"bufferView\":99}},{{\"bufferView\":0,\"uri\":5}},{{\"uri\":\"data:x\"}},{{{Red}}}],\"textures\":[{{\"source\":0}},{{\"source\":\"x\"}},{{\"source\":2}},{{\"source\":3,\"sampler\":\"x\"}}],\"materials\":[{{{material}}}]," + Prim("") + node);
			foreach (string file in files) Same([0, 1, 0], Xs(Load(g, file)));
		}

		[Fact]
		public void BrokenGeometryIsAnErrorOfLoad() {
			var g = new Gltf();
			g.Add("VEC3", Tri); int idx = g.Add("SCALAR", new ushort[] { 0, 1, 3 }), empty = g.Add(int.MaxValue / 4, "VEC3", 5126, "");
			void Fails(string rest, string part) => Assert.Contains(part, Assert.Throws<InvalidDataException>(() => Load(g, rest)).Message);
			Fails($"\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":0}},\"indices\":{idx}}}]}}]", "vertex 3 of 3");
			Fails($"\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{empty}}}}}]}}]", "has no data");
			Fails("\"nodes\":[{}],\"skins\":[{\"joints\":[1]}]", "node 1 of 1");
			Fails("\"nodes\":[{}],\"skins\":[{\"joints\":[0,0,0,0],\"inverseBindMatrices\":0}]", "too few matrices");
		}

		[Fact]
		public void AHugePictureIsRefused() {
			var png = Picture(2, 2, (_, _) => SKColors.Red);
			(png[16], png[17], png[18], png[19]) = (0, 1, 0, 0);   // width 65536
			uint crc = 0xFFFFFFFF;
			foreach (byte b in png[12..29]) { crc ^= b; for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1; }
			crc = ~crc;
			(png[29], png[30], png[31], png[32]) = ((byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc);
			Assert.Null(ImportedImage.Read(png, 512, out string error));
			Assert.Equal("picture of 65536x2 is over 16384", error);
		}

		// ---- errors and warnings ----
		[Fact]
		public void AMissingFeatureIsNamed() {
			var g = new Gltf();
			g.Add("VEC3", Tri); g.Add("SCALAR", new ushort[] { 0, 1, 2 });
			string Named(string list) => Path.GetFileName(Write(g, $"\"extensionsRequired\":[{list}]," + Quad));
			string draco = Named("\"KHR_materials_ior\",\"KHR_draco_mesh_compression\",\"KHR_texture_basisu\""), avatar = Named("\"VRMC_vrm\",\"KHR_mesh_quantization\"");
			using var lua = LuaState();
			lua["MODEL"] = new LuaModelFunc(_dir); lua["f"] = draco; lua["v"] = avatar;
			Assert.Equal("", lua.DoString("return MODEL:LastError()")[0]);
			Assert.Null(lua.DoString("return MODEL:Load(f)")[0]);
			string text = $"MODEL {draco}: needs KHR_draco_mesh_compression, KHR_texture_basisu, not supported";
			Assert.Equal(text, lua.DoString("return MODEL:LastError()")[0]);
			Assert.Null(lua.DoString("MODEL:Preload(f) return MODEL:Load(f, {cull = true})")[0]);
			Assert.Equal(text, lua.DoString("return MODEL:LastError()")[0]);
			var ok = (GltfModel)lua.DoString("return MODEL:Load(v)")[0];
			Assert.Equal("extensions: ignored (VRMC_vrm required)", ok.Warnings());
			Assert.Equal("", lua.DoString("return MODEL:LastError()")[0]);
			Assert.Null(lua.DoString("return MODEL:Load('gone.glb')")[0]);
			Assert.StartsWith("MODEL load failed: ", (string)lua.DoString("return MODEL:LastError()")[0]);
			Assert.Null(lua.DoString("return MODEL:Load('a.fbx')")[0]);
			Assert.Equal("MODEL: unsupported model extension '.fbx'", lua.DoString("return MODEL:LastError()")[0]);
		}

		private static readonly string Holes = Uri(Picture(4, 4, (x, _) => x == 0 ? SKColors.Transparent : SKColors.Red));
		private static readonly string Big = Uri(Picture(600, 2, (_, _) => SKColors.Red));
		private const string Pbr = "\"pbrMetallicRoughness\":{\"metallicFactor\":0,\"baseColorTexture\":{\"index\":0}}";
		// materials, image, options that end the warning, the line
		public static TheoryData<string, string, string, string> Lines() => new() {
			{ "{\"normalTexture\":{\"index\":0},\"occlusionTexture\":{\"index\":0},\"emissiveTexture\":{\"index\":0},\"pbrMetallicRoughness\":{\"metallicRoughnessTexture\":{\"index\":0}}}", "", "", "" },
			{ "{\"pbrMetallicRoughness\":{\"metallicFactor\":0.5}}", "", "metal", "metal value without a map: only with {metal = true}" },
			{ "{}", "", "metal", "metal value without a map: only with {metal = true}" },
			{ "{\"emissiveFactor\":[1,0,0]," + Pbr + "}", "", "emissive", "emissive value without a map: only with {emissive = true}" },
			{ "{\"pbrMetallicRoughness\":{\"metallicFactor\":0,\"baseColorFactor\":[1,0.5,1,1],\"baseColorTexture\":{\"index\":0}}}", "", "colorFactor", "base colour factor on a textured material: only with {colorFactor = true}" },
			{ "{\"alphaMode\":\"BLEND\"," + Pbr + "}", "holes", "alpha", "alpha mode BLEND: a texel is solid or cut out, blends with {alpha = true}" },
			{ "{\"alphaMode\":\"MASK\",\"alphaCutoff\":0.2," + Pbr + "}", "holes", "alpha", "alpha cutoff: always 0.5, follows the file with {alpha = true}" },
			{ "{" + Pbr + "}", "holes", "alpha", "alpha mode OPAQUE: texels under half alpha are cut out, solid with {alpha = true}" },
			{ "{" + Pbr + "},{\"doubleSided\":true," + Pbr + "}", "", "cull", "single sided materials: drawn on both sides, culled with {cull = true}" },
			{ "{" + Pbr.Replace(":0}}", ":1}}") + "}", "", "samplers", "texture wrap mode clamp: textures always repeat, follows the file with {samplers = true}" },
			{ "{" + Pbr.Replace(":0}}", ":2}}") + "}", "", "samplers", "linear texture filter: drawn as nearest, set \"filter\" in the material's extras or load with {samplers = true}" },
			{ "{" + Pbr + "}", "big", "maxSize", "textures over 512 pixels: scaled down (largest 600x2), set \"maxSize\" in the material's extras or load with {maxSize = 1024}" },
			{ "{\"extensions\":{\"KHR_materials_unlit\":{},\"KHR_materials_volume\":{},\"X_y\":{}}}", "", "", "extensions: ignored (KHR_materials_unlit, KHR_materials_volume, X_y)" },
			{ "{" + Pbr.Replace("\"index\":0", "\"index\":0,\"texCoord\":3") + "}", "", "", "a texture on the third uv set or later: read with the first one" },
			{ "{" + Pbr.Replace(":0}}", ":9}}") + "}", "", "", "textures that could not be read: replaced by the flat colour (1)" },
		};

		[Theory]
		[MemberData(nameof(Lines))]
		public void WarningsNameTheirOption(string materials, string image, string option, string line) {
			var g = new Gltf();
			int pos = g.Add("VEC3", Tri), uv = g.Add("VEC2", new float[] { 0, 0, 3, 0, 0, 3 });
			string rest = $"\"images\":[{{{(image == "holes" ? Holes : image == "big" ? Big : Red)}}}],\"samplers\":[{{\"wrapS\":33071}},{{\"magFilter\":9729}}],\"textures\":[{{\"source\":0}},{{\"source\":0,\"sampler\":0}},{{\"source\":0,\"sampler\":1}}],"
				+ $"\"materials\":[{materials}],\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{pos},\"TEXCOORD_0\":{uv}}},\"material\":0}}]}}]";
			Assert.Equal(line, Load(g, rest).Warnings());
			if (option != "") Assert.Equal("", Load(g, rest, Options(option == "maxSize" ? "{maxSize = 1024}" : $"{{{option} = true}}")).Warnings());
		}

		[Fact]
		public void WithoutMapsTheOldLinesReturn() {
			var g = new Gltf();
			g.Add("VEC3", Tri); g.Add("SCALAR", new ushort[] { 0, 1, 2 });
			var uvs = Enumerable.Range(0, 3).Select(_ => g.Add("VEC2", new float[6])).ToArray();
			string rest = $"\"images\":[{{{Red}}}],\"textures\":[{{\"source\":0}}],\"materials\":[{{\"normalTexture\":{{\"index\":0}},\"occlusionTexture\":{{\"index\":0}},\"emissiveTexture\":{{\"index\":0}},\"pbrMetallicRoughness\":{{\"metallicFactor\":0,\"metallicRoughnessTexture\":{{\"index\":0}}}}}}],"
				+ $"\"scenes\":[{{}},{{}}],\"cameras\":[{{}}],\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":0,\"TEXCOORD_0\":{uvs[0]},\"TEXCOORD_1\":{uvs[1]},\"TEXCOORD_2\":{uvs[2]}}},\"indices\":1,\"material\":0}}]}}]";
			const string scene = "\nseveral scenes: all are drawn\ncameras: ignored";
			Assert.Equal("extra uv sets: only the first two of 3 are loaded" + scene, Load(g, rest).Warnings());
			Assert.Equal("extra uv sets: only the first two of 3 are loaded\nnormal textures: ignored\nmetal and roughness textures: ignored\nocclusion textures: ignored\nemissive textures: ignored" + scene,
				Load(g, rest, Options("{maps = false}")).Warnings());
		}
	}
}
