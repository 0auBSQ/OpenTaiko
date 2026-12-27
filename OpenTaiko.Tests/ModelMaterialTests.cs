using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using NLua;
using OpenTaiko;
using SkiaSharp;
using Xunit;

namespace OpenTaikoTests {
	/// <summary>small glTF files with maps. The picture n of a material is images[n].</summary>
	internal static class MappedModel {
		internal static byte[] Png(int w, int h, Func<int, int, SKColor> color) {
			using var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul));
			var px = new byte[w * h * 4];
			for (int i = 0; i < w * h; i++) { var c = color(i % w, i / w); (px[i * 4], px[i * 4 + 1], px[i * 4 + 2], px[i * 4 + 3]) = (c.Red, c.Green, c.Blue, c.Alpha); }
			Marshal.Copy(px, 0, bmp.GetPixels(), px.Length);
			using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
			return data.ToArray();
		}
		internal static byte[] Plain(byte r, byte g, byte b, byte a = 255) => Png(4, 4, (_, _) => new(r, g, b, a));

		// one square per material, side by side from x = -1, normals to the camera at -z; uv2: half the uv, turned around
		internal static string Write(string path, string[] materials, byte[][] images, bool uv2 = false, bool colors = false, string node = "", bool clip = false) {
			var bin = new List<byte>(); var views = new List<string>(); var acc = new List<string>();
			int Add(string type, int count, int component, byte[] data, string extra = "") {
				while (bin.Count % 4 != 0) bin.Add(0);
				views.Add($"{{\"buffer\":0,\"byteOffset\":{bin.Count},\"byteLength\":{data.Length}}}"); bin.AddRange(data);
				acc.Add($"{{\"bufferView\":{views.Count - 1},\"count\":{count},\"type\":\"{type}\",\"componentType\":{component}{extra}}}");
				return acc.Count - 1;
			}
			static byte[] Raw<T>(params T[] v) where T : struct => MemoryMarshal.AsBytes(v.AsSpan()).ToArray();
			var parts = new List<string>();
			for (int m = 0; m < materials.Length; m++) {
				float x = m * 2.2f - 1;
				string a = $"\"POSITION\":{Add("VEC3", 4, 5126, Raw(x, -1f, 0, x, 1f, 0, x + 2, 1f, 0, x + 2, -1f, 0))},\"NORMAL\":{Add("VEC3", 4, 5126, Raw(0f, 0, -1, 0, 0, -1, 0, 0, -1, 0, 0, -1))},\"TEXCOORD_0\":{Add("VEC2", 4, 5126, Raw(0f, 1, 0, 0, 1, 0, 1, 1))}";
				if (uv2) a += $",\"TEXCOORD_1\":{Add("VEC2", 4, 5126, Raw(.5f, 0, .5f, .5f, 0, .5f, 0, 0))}";
				if (colors) a += $",\"COLOR_0\":{Add("VEC4", 4, 5121, Enumerable.Repeat(new byte[] { 255, 128, 64, 255 }, 4).SelectMany(c => c).ToArray(), ",\"normalized\":true")}";
				parts.Add($"{{\"attributes\":{{{a}}},\"indices\":{Add("SCALAR", 6, 5123, Raw<ushort>(0, 1, 2, 0, 2, 3))},\"material\":{m}}}");
			}
			string moves = "";
			if (clip) {
				int t = Add("SCALAR", 2, 5126, Raw(0f, 1f)), v = Add("VEC3", 2, 5126, Raw(0f, 0, 0, 0, 1f, 0));
				moves = $",\"animations\":[{{\"samplers\":[{{\"input\":{t},\"output\":{v}}}],\"channels\":[{{\"sampler\":0,\"target\":{{\"node\":0,\"path\":\"translation\"}}}}]}}]";
			}
			File.WriteAllText(path, $"{{\"asset\":{{\"version\":\"2.0\"}},\"buffers\":[{{\"byteLength\":{bin.Count},\"uri\":\"data:application/octet-stream;base64,{Convert.ToBase64String(bin.ToArray())}\"}}],"
				+ $"\"bufferViews\":[{string.Join(",", views)}],\"accessors\":[{string.Join(",", acc)}],\"images\":[{string.Join(",", images.Select(i => $"{{\"uri\":\"data:image/png;base64,{Convert.ToBase64String(i)}\"}}"))}],"
				+ $"\"textures\":[{string.Join(",", images.Select((_, i) => $"{{\"source\":{i}}}"))}],\"materials\":[{string.Join(",", materials)}],\"meshes\":[{{\"primitives\":[{string.Join(",", parts)}]}}],\"nodes\":[{{\"mesh\":0{node}}}]{moves}}}");
			return path;
		}
		internal static ModelOptions Options(string table) { using var lua = new Lua(); return ModelOptions.Read((LuaTable)lua.DoString("return " + table)[0], "Load", 4096); }
	}

	// materials of model files, without a graphics card
	public class ModelMaterialTests : IDisposable {
		private readonly string _dir = Directory.CreateTempSubdirectory("model-mat-").FullName;
		private readonly Lua3DScene _scene = new();
		private int _files;
		public void Dispose() { _scene.Dispose(); GltfModel.PurgeFileCache(); Directory.Delete(_dir, true); }

		private static readonly byte[] Base = MappedModel.Plain(200, 100, 50), Bump = MappedModel.Plain(128, 128, 255), Orm = MappedModel.Plain(10, 20, 30), Occ = MappedModel.Plain(40, 50, 60);
		private const string BASE = "\"baseColorTexture\":{\"index\":0}";
		private GltfModel Load(string[] materials, byte[][] images, string options = "", bool uv2 = false, bool colors = false, string node = "", bool clip = false) =>
			GltfModel.Load(MappedModel.Write(Path.Combine(_dir, $"m{_files++}.gltf"), materials, images, uv2, colors, node, clip), null, options == "" ? null : MappedModel.Options(options));
		private SceneObject Posed(GltfModel m, int anim = -1) { m.Register(_scene); int id = _scene.NewObject(); m.Pose(_scene, id, anim, 0, 0, 0, 0, 0, 1); return _scene._objects[id]; }
		private int[] Pixels(Material m, int slot) { Assert.True(_scene.TryTex(m.Maps[slot].Tex, out var e)); return e!.Pix!; }

		[Fact]
		public void OnlyPartsWithMapsGetAMaterial() {
			var o = Posed(Load([$"{{\"pbrMetallicRoughness\":{{{BASE}}},\"emissiveFactor\":[1,1,1],\"doubleSided\":false,\"alphaMode\":\"BLEND\"}}", $"{{\"pbrMetallicRoughness\":{{{BASE},\"baseColorFactor\":[1,1,1,0]}},\"normalTexture\":{{\"index\":1,\"scale\":2}}}}"], [Base, Bump]));
			Assert.Null(o.LookOf(0));
			var m = o.LookOf(1)!;
			Assert.Equal((2.0, 0.0, 1.0, 0, true, false), (m.NormalScale, m.Metal, m.Opacity, m.Alpha, m.DoubleSided, m.GreenDown));
			Assert.Equal((MatBits.Tangents, (MatBits)0), (o.Mesh!.Has, o.Mesh.Parts[1].Lacks & MatBits.Tangents));
			Assert.True(o.Mesh.Parts[0].Flat && !o.Mesh.Parts[1].Flat);
			Assert.True(_scene._tex[m.Maps[1].Tex].Data);

			var plain = Posed(Load([$"{{\"pbrMetallicRoughness\":{{{BASE}}},\"normalTexture\":{{\"index\":1}}}}"], [Base, Bump], "{maps = false}"));
			Assert.False(plain.HasLook);
			Assert.Equal((MatBits)0, plain.Mesh!.Has);
			Assert.False(Posed(Load(["{\"emissiveFactor\":[1,0,0]}"], [])).HasLook);
		}

		[Fact]
		public void ValuesOfTheFileArriveAtTheMaterial() {
			var o = Posed(Load(["""
				{"pbrMetallicRoughness":{"baseColorFactor":[0.5,0.25,1,0.5],"metallicFactor":0.75,"roughnessFactor":0.5,"metallicRoughnessTexture":{"index":0}},"emissiveFactor":[1,0.5,0],"alphaMode":"MASK","alphaCutoff":0.25,
				"extensions":{"KHR_materials_clearcoat":{"clearcoatFactor":1,"clearcoatRoughnessFactor":0.5},"KHR_materials_iridescence":{"iridescenceFactor":0.5,"iridescenceThicknessMaximum":300},"KHR_materials_emissive_strength":{"emissiveStrength":3}}}
				"""], [Orm], "{colorFactor = true, alpha = true, cull = true, emissive = true, vertexColor = 'occlusion'}", colors: true));
			var m = o.LookOf(0)!;
			// no base texture: the colour is in the picture of the part
			Assert.Equal(new[] { 1f, 1f, 1f }, m.Color);
			Assert.Equal((.5, .75, .5, 2, .25, false, 1), (m.Opacity, m.Metal, m.Rough, m.Alpha, m.Cutoff, m.DoubleSided, m.VertexColor));
			Assert.Equal((1.0, .5), (m.Coat, m.CoatRough));
			Assert.Equal(3f, m.Emissive[0], 1e-4f);
			Assert.True((o.Mesh!.Has & MatBits.VColor) != 0);

			// numbers no float holds leave the part drawn
			Assert.Equal(1.0, Posed(Load(["{\"pbrMetallicRoughness\":{\"roughnessFactor\":1e60,\"metallicRoughnessTexture\":{\"index\":0}}}"], [Orm])).LookOf(0)!.Rough);
		}

		[Theory]
		[InlineData("\"metallicRoughnessTexture\":{\"index\":0}", "", 0x0A141E, 0)]
		[InlineData("\"metallicRoughnessTexture\":{\"index\":0}", ",\"occlusionTexture\":{\"index\":0,\"strength\":0.5}", 0x0A141E, .5)]
		[InlineData("\"metallicRoughnessTexture\":{\"index\":0}", ",\"occlusionTexture\":{\"index\":1}", 0x28141E, 1)]
		[InlineData("", ",\"occlusionTexture\":{\"index\":1}", 0x28FFFF, 1)]
		[InlineData("\"metallicRoughnessTexture\":{\"index\":0}", ",\"occlusionTexture\":{\"index\":1,\"extensions\":{\"KHR_texture_transform\":{\"scale\":[2,2]}}}", 0xFF141E, 0)]
		public void OcclusionMovesIntoTheRedChannel(string pbr, string occlusion, int texel, double strength) {
			var m = Posed(Load([$"{{\"pbrMetallicRoughness\":{{{pbr}}}{occlusion}}}"], [Orm, Occ])).LookOf(0)!;
			Assert.Equal(texel, Pixels(m, 2)[0]);
			Assert.Equal(strength, (double)m.Get("occlusionStrength")!, 1e-6);
		}

		[Fact]
		public void LayerMapsAreJoined() {
			var m = Posed(Load(["""
				{"extensions":{"KHR_materials_clearcoat":{"clearcoatFactor":1,"clearcoatTexture":{"index":0},"clearcoatRoughnessTexture":{"index":1}},
				"KHR_materials_sheen":{"sheenColorFactor":[1,1,1],"sheenColorTexture":{"index":0},"sheenRoughnessTexture":{"index":2}},
				"KHR_materials_iridescence":{"iridescenceFactor":0,"iridescenceTexture":{"index":0}}}}
				"""], [Orm, MappedModel.Png(8, 2, (_, _) => new(1, 2, 3)), MappedModel.Plain(9, 9, 9, 77)])).LookOf(0)!;
			Assert.Equal(0x0A02FF, Pixels(m, 8)[0]);
			Assert.Equal((8, 4), (_scene._tex[m.Maps[8].Tex].W, _scene._tex[m.Maps[8].Tex].H));   // the larger side of each
			Assert.Equal(0x0A141E | (77 ^ 128) << 24, Pixels(m, 10)[0]);
			Assert.False(_scene._tex[m.Maps[10].Tex].Data);
			Assert.Equal(-1, m.Maps[12].Tex);   // the layer is off
		}

		[Theory]
		// base, map: set and scale; then uv slot, scale and what the second slot holds
		[InlineData(0, 1, 0, 1, 0, 1, -1)]
		[InlineData(0, 1, 0, 3, 0, 3, -1)]
		[InlineData(0, 1, 1, 3, 1, 3, 1)]
		[InlineData(0, 2, 0, 2, 0, 1, -1)]
		[InlineData(0, 2, 0, 1, 1, 1, 0)]
		[InlineData(1, 1, 1, 1, 0, 1, -1)]
		[InlineData(1, 1, 0, 1, 1, 1, 0)]
		public void MapsFindTheirUv(int baseSet, int baseScale, int mapSet, int mapScale, int slot, float scale, int second) {
			static string At(int image, int set, int s) => $"{{\"index\":{image},\"texCoord\":{set}{(s != 1 ? $",\"extensions\":{{\"KHR_texture_transform\":{{\"scale\":[{s},{s}]}}}}" : "")}}}";
			var model = Load([$"{{\"pbrMetallicRoughness\":{{\"baseColorTexture\":{At(0, baseSet, baseScale)}}},\"normalTexture\":{At(1, mapSet, mapScale)}}}"], [Base, Bump], uv2: true);
			var o = Posed(model); var use = o.LookOf(0)!.Maps[1];
			Assert.Equal((slot, scale, scale), (use.Uv, use.Su, use.Sv));
			Assert.Equal(second >= 0, (o.Mesh!.Has & MatBits.Uv2) != 0);
			if (second < 0) return;
			var part = o.Mesh.Parts[0]; var bytes = o.Mesh.Bytes(); var raw = second == 1 ? model._prims[0].Uv2! : model._prims[0].Set0 ?? model._prims[0].Uv;
			for (int v = 0; v < o.Mesh.Vertices; v++) {
				var (x, y) = VertexPack.Uv(part.Uv2, BitConverter.ToUInt64(bytes, VertexPack.AttrAt(o.Mesh.Vertices, v)) >> 32);
				Assert.Equal(raw[v * 2], x, 1e-3); Assert.Equal(raw[v * 2 + 1], y, 1e-3);
			}
		}

		[Theory]
		// base, normal map: set and scale; then what the second slot holds, -1 none
		[InlineData(false, 0, 1, 1)]
		[InlineData(true, 0, 1, 1)]
		[InlineData(true, 1, 3, 1)]
		[InlineData(true, 0, 2, 0)]
		public void LightmapOptionKeepsTheSecondUv(bool maps, int set, int scale, int second) {
			string normal = maps ? $",\"normalTexture\":{{\"index\":1,\"texCoord\":{set}}}" : "";
			string moved = scale != 1 ? $",\"extensions\":{{\"KHR_texture_transform\":{{\"scale\":[{scale},{scale}]}}}}" : "";
			string[] materials = [$"{{\"pbrMetallicRoughness\":{{\"baseColorTexture\":{{\"index\":0{moved}}}}}{normal}}}", "{}"];
			var model = Load(materials, [Base, Bump], "{lightmap = true}", uv2: true);
			var o = Posed(model); var mesh = o.Mesh!; var bytes = mesh.Bytes();
			Assert.NotEqual((MatBits)0, mesh.Has & MatBits.Uv2);
			for (int p = 0; p < 2; p++) {   // the second part has no picture
				ref var part = ref mesh.Parts[p]; var prim = model._prims[p];
				Assert.Equal((MatBits)0, part.Lacks & MatBits.Uv2);
				Assert.False(part.Wide);
				var raw = p == 1 || second == 1 ? prim.Uv2! : prim.Set0 ?? prim.Uv;
				for (int k = 0; k < part.Count; k++) {
					int v = mesh.VertexAt(part.First + k); var (x, y) = VertexPack.Uv(part.Uv2, BitConverter.ToUInt64(bytes, VertexPack.AttrAt(mesh.Vertices, v)) >> 32);
					int from = prim.Idx[k];
					Assert.Equal(raw[from * 2], x, 1e-3); Assert.Equal(raw[from * 2 + 1], y, 1e-3);
				}
			}
			Assert.Equal(maps, o.LookOf(0) != null);
			// same picture and shape without the option, only the slot is free
			var plain = Posed(Load(materials, [Base, Bump], uv2: true)).Mesh!;
			Assert.Equal(plain.Vertices, mesh.Vertices);
			Assert.Equal(!maps || second == 1 && set == 0, (plain.Has & MatBits.Uv2) == 0);
			if (scale == 1) Assert.Equal((MatBits)0, Posed(Load(materials, [Base, Bump], "{lightmap = true}")).Mesh!.Has & MatBits.Uv2);
		}

		[Fact]
		public void StageMaterialsStandOverTheFile() {
			var model = Load([$"{{\"normalTexture\":{{\"index\":1}}}}", "{}"], [Base, Bump], clip: true);
			model.Register(_scene);
			int id = _scene.NewObject();
			model.Pose(_scene, id, -1, 0, 0, 0, 0, 0, 1);
			using var lua = new Lua();
			var o = _scene._objects[id]; var file = o.LookOf(0)!; var own = _scene.CreateMaterial(lua.DoString("return {roughness = .5}")[0]);
			Assert.Equal(0, own.Id);   // materials of files take no number
			_scene.ObjSetMaterial(id, own);
			Assert.Equal((own, own), (o.LookOf(0), o.LookOf(1)));
			_scene.ObjSetMaterial(id, -1);
			Assert.Equal((file, null), (o.LookOf(0), o.LookOf(1)));
			_scene.ObjSetMaterial(id, own, 0);
			model.Pose(_scene, id, 0, .5, 0, 0, 0, 0, 1);   // another mesh
			Assert.Equal(own, o.LookOf(0));
			_scene.ObjSetMaterial(id, null, 0);
			model.Pose(_scene, id, 0, .75, 0, 0, 0, 0, 1);
			Assert.Equal(file, o.LookOf(0));
			_scene.ClearRaytraceModel();
			Assert.True(file.Id >= 0 && o.LookOf(0) == file && own.Id < 0);
			_scene.ObjBegin(id);
			Assert.False(o.HasLook);
		}

		[Fact]
		public void UnregisterFreesMaterialsAndMaps() {
			var model = Load([$"{{\"normalTexture\":{{\"index\":1}}}}"], [Base, Bump]);
			model.Register(_scene); model.Register(_scene);
			int id = _scene.NewObject(); model.Pose(_scene, id, -1, 0, 0, 0, 0, 0, 1);
			var m = _scene._objects[id].LookOf(0)!; int tex = m.Maps[1].Tex;
			Assert.Equal(1, _scene._liveLooks);
			_scene.DeleteObject(id); model.Unregister(_scene);
			Assert.Equal((-1, 0, false), (m.Id, _scene._liveLooks, _scene._tex.ContainsKey(tex)));
			var again = Posed(model).LookOf(0)!;
			Assert.True(again.Id >= 0 && _scene._tex.ContainsKey(again.Maps[1].Tex));

			// two files with the same image share its texture
			var other = Posed(Load([$"{{\"normalTexture\":{{\"index\":1}}}}"], [Orm, Bump])).LookOf(0)!;
			Assert.Equal(again.Maps[1].Tex, other.Maps[1].Tex);
			model.Unregister(_scene);
			Assert.True(_scene._tex.ContainsKey(other.Maps[1].Tex));
		}

		[Fact]
		public void NormalsStandOnStretchedAndMirroredNodes() {
			string node = ",\"scale\":[-1,1,4],\"rotation\":[0,0.3826834,0,0.9238795]";
			var o = Posed(Load([$"{{\"normalTexture\":{{\"index\":1}}}}"], [Base, Bump], node: node));
			var mesh = o.Mesh!; var bytes = mesh.Bytes();
			double[] c = new double[9];
			for (int k = 0; k < 3; k++) mesh.Corner(0, k, out c[k * 3], out c[k * 3 + 1], out c[k * 3 + 2]);
			double ax = c[3] - c[0], ay = c[4] - c[1], az = c[5] - c[2], bx = c[6] - c[0], by = c[7] - c[1], bz = c[8] - c[2];
			double x = ay * bz - az * by, y = az * bx - ax * bz, z = ax * by - ay * bx, l = Math.Sqrt(x * x + y * y + z * z);
			var n = VertexPack.Normal(BitConverter.ToUInt32(bytes, VertexPack.AttrAt(mesh.Vertices, 0) + 8));
			Assert.True(Math.Abs(n.X * x + n.Y * y + n.Z * z) / l > .999);
		}
	}
}
