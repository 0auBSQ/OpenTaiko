using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// The glTF loader on tiny synthetic files written to the temp folder: node order (a child listed before
	// its parent), interleaved accessors, node matrices and a .gltf with its buffer in a data URI.
	public class GltfLoaderTests {
		private static string TwoMaterials(int size) {
			using var bmp = new SkiaSharp.SKBitmap(size, size);
			bmp.Erase(SkiaSharp.SKColors.Red);
			using var png = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
			string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".gltf");
			File.WriteAllText(path, $$$$"""
				{"asset":{"version":"2.0"},"accessors":[],"bufferViews":[],
				 "images":[{"uri":"data:image/png;base64,{{{{Convert.ToBase64String(png.ToArray())}}}}"}],
				 "textures":[{"source":0}],
				 "materials":[{"pbrMetallicRoughness":{"baseColorTexture":{"index":0}}},
				              {"pbrMetallicRoughness":{"baseColorTexture":{"index":0}}}]}
				""");
			return path;
		}

		[Fact]
		public void RestoringLaterMaterialDoesNotRefillEarlierGpuOnlyPixels() {
			using var scene = new Lua3DScene();
			scene.SetMemoryOptions(true, false, false, false);
			scene.SetGpuOnlyPixels(128 * 128);
			string path = TwoMaterials(128);
			try {
				long before = GltfModel.CacheStats().pix;
				var model = GltfModel.Load(path);
				model.Register(scene);
				int id = Lua3DScene.ModelTextureFirst;
				var first = scene._tex[id];
				first.ReleaseUploaded();
				scene.UnregisterTexture(id + 1);
				model.Register(scene);
				Assert.True(first.GpuOnly);
				Assert.Null(first.Pix);
				Assert.Equal(0xff0000, scene._tex[id + 1].Pix![0]);
				Assert.Equal(before, GltfModel.CacheStats().pix);
			} finally { GltfModel.Evict(path); File.Delete(path); }
		}

		[Fact]
		public void DefaultRegistrationReleaseAndRestoreKeepLegacyThresholdAndIds() {
			using var scene = new Lua3DScene();
			Assert.Equal(0, scene._gpuOnlyMin);
			Assert.False(scene._releasePixels);
			Assert.DoesNotContain("gpuTextureBytes", scene.GetMemoryReport());
			scene.SetGpuOnlyPixels(512 * 512);
			string path = TwoMaterials(512);
			try {
				var model = GltfModel.Load(path);
				model.Register(scene);
				int id = Lua3DScene.ModelTextureFirst;
				var entry = scene._tex[id];
				var pixels = entry.Pix;
				Assert.Equal(0xff0000, pixels![0]);
				Assert.True(entry.CanRelease(scene._gpuOnlyMin, scene._releasePixels));
				int rev = entry.Rev;
				entry.ReleaseUploaded();
				model.Register(scene);
				Assert.True(entry.GpuOnly);
				Assert.Null(entry.Pix);
				Assert.True(entry.Restore());
				Assert.Equal(pixels, entry.Pix);
				Assert.Equal(rev, entry.Rev);
				scene.PurgeModelTextures();
				model.Register(scene);
				Assert.Equal(pixels, scene._tex[id].Pix);
				scene.RegisterSprite(1, new int[128 * 128], 128, 128);
				Assert.False(scene._sprites[1].CanRelease(scene._gpuOnlyMin, scene._releasePixels));
				scene.SetGpuOnlyPixels(128 * 128);
				Assert.True(scene._sprites[1].CanRelease(scene._gpuOnlyMin, scene._releasePixels));
			} finally { GltfModel.Evict(path); File.Delete(path); }
		}

		[Theory]
		[InlineData(511, false)]
		[InlineData(512, true)]
		public void GeneratedTexturesAndSpritesKeepLargeImageRelease(int width, bool release) {
			using var scene = new Lua3DScene();
			scene.SetMemoryOptions(true, false, false, false);
			scene.SetGpuOnlyPixels(128 * 128);
			var pixels = new int[width * 512];
			scene.RegisterTexturePixels(1, pixels, width, 512);
			scene.RegisterSprite(1, pixels, width, 512);
			foreach (var entry in new[] { scene._tex[1], scene._sprites[1] }) {
				Assert.Equal(release, entry.CanRelease(scene._gpuOnlyMin, scene._releasePixels));
				if (!release) continue;
				entry.ReleaseUploaded();
				Assert.Null(entry.Pix);
				Assert.False(entry.Restore());
			}
		}

		[Fact]
		public void LivePoseReservesItsTextureIdsAcrossPurge() {
			using var scene = new Lua3DScene();
			scene.SetMemoryOptions(false, false, false, true);
			int first = scene.ModelTextureBase("a", 1);
			scene._objects[1] = new SceneObject { Pose = new PoseStamp() };
			scene.PurgeModelTextures();
			Assert.NotEqual(first, scene.ModelTextureBase("b", 1));
			Assert.Equal(first, scene.ModelTextureBase("a", 1));
			scene._objects[1].Pose = null;
			scene.PurgeModelTextures();
			Assert.Equal(first, scene.ModelTextureBase("c", 1));
		}

		[Fact]
		public void NodeOrderPutsParentsFirstAndCutsCycles() {
			int[] parent = { 2, -1, 1, 0 };   // 1 is the root, then 2, 0, 3
			Assert.Equal(new[] { 1, 2, 0, 3 }, GltfModel.NodeOrder(parent));

			int[] cycle = { 1, 0, -1 };       // 0 and 1 parent each other
			int[] order = GltfModel.NodeOrder(cycle);
			Assert.Equal(3, order.Length);
			Assert.Contains(-1, new[] { cycle[0], cycle[1] });
			foreach (int i in order) if (cycle[i] >= 0) Assert.True(Array.IndexOf(order, cycle[i]) < Array.IndexOf(order, i));
		}

		// one triangle (0,0,0) (1,0,0) (0,1,0) in node 0, placed at z 2 under node 1, which comes after it
		private const string Accessors = @"""accessors"":[{""bufferView"":0,""componentType"":5126,""count"":3,""type"":""VEC3""},
			{""bufferView"":1,""componentType"":5123,""count"":3,""type"":""SCALAR""}],
			""meshes"":[{""primitives"":[{""attributes"":{""POSITION"":0},""indices"":1}]}],""scenes"":[{""nodes"":[1]}]";

		private static byte[] TriangleBin(int stride) {
			var b = new byte[stride * 3 + 8];
			float[] p = { 0, 0, 0, 1, 0, 0, 0, 1, 0 };
			for (int v = 0; v < 3; v++)
				for (int k = 0; k < 3; k++) BitConverter.GetBytes(p[v * 3 + k]).CopyTo(b, v * stride + k * 4);
			for (int i = 0; i < 3; i++) BitConverter.GetBytes((ushort)i).CopyTo(b, stride * 3 + i * 2);
			return b;
		}

		[Fact]
		public void TerrainRestoresExactQuadsWithoutReemittingCollision() {
			using var scene = new Lua3DScene();
			scene.SetResidencyOptions(false, false, true, false, false);
			scene.SetReflectionGpu(true);
			var physics = new PhysicsWorld();
			var map = new LuaHeightmapFunc("");
			int id = scene.NewObject();
			var heights = new LuaHeightfield(new ushort[] { 0, 100, 200, 1000, 1500, 300 }, 3, 2);
			map.BuildTerrain(scene, id, physics, heights, null!, 3, 2, -2, 640, 2.1, 21, 22, 23, 24, 0, 0);
			var floor = scene._objects[id];
			var original = floor.D;
			int count = physics.StaticTriCount();
			scene.TrimGeometry(_ => true);
			Assert.Empty(floor.Data);
			Assert.Equal(original, floor.D);
			Assert.Equal(count, physics.StaticTriCount());
			scene.ObjBegin(id);
			Assert.Null(floor.TerrainData);
			for (int i = 0; i < 9000; i++) physics.AddTri(0, 0, 0, 0, 0, 1, 1, 0, 0);
			physics.FitStaticTriangles();
			Assert.Equal(count + 9000, physics.StaticTriCapacity());
		}

		[Fact]
		public void PackedTerrainMatchesBothFacesAndLaterGroups() {
			var world = new PhysicsWorld();
			world.BeginStatic();
			world.AddQuad(0, 3, 0, 0, 2, 1, 1, 7, 1, 1, 8, 0);
			world.AddQuad(1, 8, 0, 1, 7, 1, 2, 9, 1, 2, 0, 0);
			world.BeginGroup(2);
			world.AddTri(0, 11, 0, 0, 11, 1, 1, 11, 0);
			world.EndStatic();
			var original = new System.Collections.Generic.List<PhysTri>(world.Tris);
			Assert.False(world.PackTerrain(2, 1, 2));
			Assert.True(world.PackTerrain(2, 1, 1));
			Assert.Equal(original, world.Tris);
			Assert.Equal(11, world.GroundYAt(.25, 12, .25, 20), 8);
			world.SetGroupEnabled(2, false);
			Assert.Equal(4, world.GroundYAt(.25, 12, .25, 20), 8);
			world.EndStatic();
			Assert.Equal(4, world.GroundYAt(.25, 12, .25, 20), 8);
			world.ClearStatic();
			Assert.Empty(world.Tris);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public void ColdImagesPreserveLiteralRunsAndAlpha(bool sprite, bool alpha) {
			var px = new int[1000];
			for (int i = 0; i < px.Length; i++) px[i] = i % 100 > 45 ? 0x123456 : i * 251;
			if (alpha) px[2] |= sprite ? 0x7d000000 : int.MinValue;
			var image = PendingImage.Pack(px, sprite);
			Assert.NotNull(image);
			Assert.True(image.Bytes < px.Length * 4);
			Assert.Equal(!alpha, image.Opaque);
			Assert.Equal(px, image.Pixels(px.Length));
			var entry = new TexEntry { W = 100, H = 10, Pending = image };
			Assert.True(entry.Restore());
			Assert.Equal(px, entry.Pix);
			Assert.Null(entry.Pending);
		}

		[Fact]
		public void CliffsRequireShortBoomOnlyForNearbyProps() {
			var field = new LuaHeightfield(new ushort[] { 0, 0, 0, 65535 }, 2, 2);
			Assert.True(ModelImagePlan.NearCliff(field, 4, 30, 0, 0, 60));
			Assert.False(ModelImagePlan.NearCliff(field, 4, 30, 90, 0, 60));
			Assert.False(ModelImagePlan.NearCliff(field, 4, 5, 0, 0, 60));
		}

		[Fact]
		public void ColdUploadsShareOneLruAndRestoreEvictedPixels() {
			using var scene = new Lua3DScene();
			Assert.False(scene._deferUploads);
			Assert.False(scene._reuseTextures);
			Assert.Equal(0L, scene._packedLimit);
			scene.SetUploadOptions(true, true, 1);
			scene.SetGpuOnlyPixels(128 * 128);
			var gpu = new GpuRasterizer();
			var px = new int[512 * 512];
			for (int i = px.Length / 4; i < px.Length; i++) px[i] = i;
			scene.RegisterTexturePixels(3, px, 512, 512);
			scene.RegisterSprite(4, px, 512, 512);
			var tex = scene._tex[3];
			var spr = scene._sprites[4];
			tex.Source = spr.Source = "fixture";
			tex.Reload = spr.Reload = () => px;
			spr.LastUse = 1;
			tex.LastUse = 2;
			Assert.NotNull(PendingImage.Pack(px, true));
			gpu.PackColdImages(scene);
			Assert.NotNull(tex.Pending);
			Assert.True(spr.GpuOnly);
			Assert.Null(spr.Pending);
			Assert.True(spr.Restore());
			Assert.Equal(px, spr.Pix);
			Assert.True(tex.Restore());
			Assert.Equal(px, tex.Pix);
			Assert.Null(PendingImage.Pack(px, false, 128));
			Assert.Equal(1L << 20, scene._packedLimit);
		}

		[Fact]
		public void MaterialReloadCanReadOnlyTheRequestedImage() {
			string file = TwoMaterials(256);
			try {
				var entry = new TexEntry { W = 256, H = 256, Material = (file, 1), GpuOnly = true };
				Assert.True(entry.Restore(new GltfModel.MaterialBatch(single: true)));
				Assert.Equal(0xff0000, entry.Pix![0]);
			} finally { File.Delete(file); }
		}

		[Fact]
		public void PaintedImagesUseSeparateCacheEntriesAndRestoreTheSameMaterial() {
			string stem = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
			string file = stem + ".gltf", original = stem + ".png", alternate = stem + ".paint.png";
			var plan = new ModelImagePlan { Painted = true };
			try {
				using var bitmap = new SkiaSharp.SKBitmap(16, 16);
				void Save(string path, SkiaSharp.SKColor colour) {
					bitmap.Erase(colour);
					using var png = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
					File.WriteAllBytes(path, png.ToArray());
				}
				Save(original, SkiaSharp.SKColors.Red);
				Assert.Equal(original, plan.ImagePath(original));
				Save(alternate, SkiaSharp.SKColors.Blue);
				Assert.Equal(original, new ModelImagePlan().ImagePath(original));
				Assert.Equal(alternate, plan.ImagePath(original));
				File.WriteAllText(file, $$$$"""
					{"asset":{"version":"2.0"},"accessors":[],"bufferViews":[],
					"images":[{"uri":"{{{{Path.GetFileName(original)}}}}"}],
					"textures":[{"source":0}],"materials":[{"extras":{"maxSize":256,"filter":"mipmap"},
					"pbrMetallicRoughness":{"baseColorTexture":{"index":0}}}]}
					""");
				using var scene = new Lua3DScene();
				var plain = GltfModel.Load(file);
				var painted = GltfModel.Load(file, plan);
				Assert.NotSame(plain, painted);
				plain.Register(scene);
				Assert.Equal(0xff0000, Assert.Single(scene._tex).Value.Pix![0] & 0xffffff);
				plain.Unregister(scene);
				painted.Register(scene);
				var image = Assert.Single(scene._tex).Value;
				Assert.Equal(0xff, image.Pix![0] & 0xffffff);
				image.ReleaseUploaded();
				Assert.True(image.Restore());
				Assert.Equal(0xff, image.Pix![0] & 0xffffff);
				painted.Unregister(scene);
			} finally {
				GltfModel.Evict(file, plan); GltfModel.Evict(file);
				File.Delete(file); File.Delete(original); File.Delete(alternate);
			}
		}

		[Fact]
		public void EmbeddedPaintUsesTheSameSourceForSizingAndRestore() {
			string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".glb");
			string alternate = Path.ChangeExtension(file, ".0.paint.png");
			var plan = new ModelImagePlan { Painted = true };
			try {
				using var bitmap = new SkiaSharp.SKBitmap(256, 256);
				bitmap.Erase(SkiaSharp.SKColors.Red);
				using var png = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
				byte[] bin = TriangleBin(12);
				byte[] imageData = png.ToArray();
				Array.Resize(ref bin, 44 + imageData.Length);
				imageData.CopyTo(bin, 44);
				string json = $$$$"""
					{"asset":{"version":"2.0"},"buffers":[{"byteLength":{{{{bin.Length}}}}}],
					"bufferViews":[{"buffer":0,"byteLength":36},{"buffer":0,"byteOffset":36,"byteLength":6},
					{"buffer":0,"byteOffset":44,"byteLength":{{{{imageData.Length}}}}}],
					{{{{Accessors}}}},"nodes":[{"mesh":0},{"children":[0]}],
					"images":[{"bufferView":2,"mimeType":"image/png"}],"textures":[{"source":0}],
					"materials":[{"pbrMetallicRoughness":{"baseColorTexture":{"index":0}}}]}
					""";
				byte[] j = Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) & ~3));
				Array.Resize(ref bin, (bin.Length + 3) & ~3);
				using (var w = new BinaryWriter(File.Create(file))) {
					w.Write(0x46546C67u); w.Write(2u); w.Write(28 + j.Length + bin.Length);
					w.Write(j.Length); w.Write(0x4E4F534Au); w.Write(j);
					w.Write(bin.Length); w.Write(0x004E4942u); w.Write(bin);
				}
				bitmap.Erase(SkiaSharp.SKColors.Blue);
				using var blue = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
				File.WriteAllBytes(alternate, blue.ToArray());
				plan.Include(file, 1, 720, 30, 30, 128);
				using var scene = new Lua3DScene();
				var painted = GltfModel.Load(file, plan);
				painted.Register(scene);
				var image = Assert.Single(scene._tex).Value;
				Assert.Equal(128, image.W);
				image.ReleaseUploaded();
				Assert.True(image.Restore());
				Assert.Equal(0xff, image.Pix![0] & 0xffffff);
				painted.Unregister(scene);
				var plain = GltfModel.Load(file);
				plain.Register(scene);
				Assert.Equal(0xff0000, Assert.Single(scene._tex).Value.Pix![0] & 0xffffff);
				plain.Unregister(scene);
			} finally {
				GltfModel.Evict(file, plan); GltfModel.Evict(file);
				File.Delete(file); File.Delete(alternate);
			}
		}

		[Fact]
		public void SharedImagePlanUsesLargestPlacementAndPreservesDefaultDecode() {
			string stem = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
			string a = stem + "a.glb", b = stem + "b.glb";
			using var bitmap = new SkiaSharp.SKBitmap(256, 256);
			bitmap.Erase(SkiaSharp.SKColors.Red);
			using var png = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
			File.WriteAllBytes(stem + ".png", png.ToArray());
			var plan = new ModelImagePlan();
			try {
				var bin = TriangleBin(12);
				string attributes = Accessors.Replace("\"count\":3", "\"count\":3,\"min\":[0,0,0],\"max\":[1,1,0]");
				string json = $$$$"""
					{"asset":{"version":"2.0"},"buffers":[{"byteLength":44}],
					"bufferViews":[{"buffer":0,"byteLength":36},{"buffer":0,"byteOffset":36,"byteLength":6}],
					{{{{attributes}}}},"nodes":[{"mesh":0},{"children":[0]}],"images":[{"uri":"{{{{Path.GetFileName(stem)}}}}.png"}],
					"textures":[{"source":0}],"materials":[{"extras":{"maxSize":256,"filter":"mipmap"},
					"pbrMetallicRoughness":{"baseColorTexture":{"index":0}}}]}
					""";
				var j = Encoding.UTF8.GetBytes(json + new string(' ', (4 - json.Length % 4) % 4));
				using (var w = new BinaryWriter(File.Create(a))) {
					w.Write(0x46546C67u); w.Write(2u); w.Write(28 + j.Length + bin.Length);
					w.Write(j.Length); w.Write(0x4E4F534Au); w.Write(j);
					w.Write(bin.Length); w.Write(0x004E4942u); w.Write(bin);
				}
				File.Copy(a, b);
				var capped = new ModelImagePlan();
				capped.Include(a, 3, 720, 30, 30, 64);
				capped.Include(b, 3, 720, 30, 30, 96);
				string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png.ToArray()));
				Assert.Equal(96, capped.Size(hash, 256));
				plan.Include(a, 1, 720, 30, 30);
				plan.Include(b, 2, 720, 30, 30);
				int size = ModelImagePlan.Limit(Math.Sqrt(8), 720, 30, 30);
				Assert.InRange(size, 126, 128);
				using var scene = new Lua3DScene();
				var first = GltfModel.Load(a, plan);
				first.Register(scene);
				var second = GltfModel.Load(b, plan);
				second.Register(scene);
				var tex = Assert.Single(scene._tex).Value;
				Assert.Equal(size, tex.W);
				tex.ReleaseUploaded();
				Assert.True(tex.Restore());
				Assert.Equal(size * size, tex.Pix!.Length);
				first.Unregister(scene);
				Assert.Single(scene._tex);
				second.Unregister(scene);
				Assert.Empty(scene._tex);
				GltfModel.Load(a).Register(scene);
				Assert.Equal(256, Assert.Single(scene._tex).Value.W);
			} finally {
				GltfModel.Evict(a, plan); GltfModel.Evict(b, plan); GltfModel.Evict(a);
				File.Delete(a); File.Delete(b); File.Delete(stem + ".png");
			}
		}

		private static string BindPoseFile(bool pair = false) {
			string nodes = pair ? """[{"mesh":0},{"children":[0,2]},{"mesh":0}]""" : """[{"mesh":0},{"children":[0]}]""";
			string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".gltf");
			string attributes = Accessors.Replace("\"POSITION\":0", "\"POSITION\":0,\"NORMAL\":0");
			File.WriteAllText(path, $$$$"""
				{"asset":{"version":"2.0"},
				"buffers":[{"byteLength":44,"uri":"data:application/octet-stream;base64,{{{{Convert.ToBase64String(TriangleBin(12))}}}}"}],
				"bufferViews":[{"buffer":0,"byteLength":36},{"buffer":0,"byteOffset":36,"byteLength":6}],
				{{{{attributes}}}},"nodes":{{{{nodes}}}}}
				""");
			return path;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void CpuReflectionsRestoreAllPosesAndPreventRelease(bool failure) {
			using var scene = new Lua3DScene();
			string path = BindPoseFile();
			try {
				var model = GltfModel.Load(path);
				scene.SetMemoryOptions(false, true, false, false);
				scene.SetResidencyOptions(false, false, true, false, false);
				scene.SetIndexedProps(true);
				int a = scene.NewObject(), b = scene.NewObject();
				model.SetSmoothShading(true);
				model.Pose(scene, a, -1, 0, 0, 0, 0, 13, 1);
				model.SetSmoothShading(false);
				model.Pose(scene, b, -1, 0, 0, 0, 0, 89, -1);
				var one = scene._objects[a]; var two = scene._objects[b];
				var first = one.Data; var normals = one.VN; var second = two.Data;
				scene.TrimGeometry(_ => true);
				Assert.Same(first, one.Data);
				scene.SetReflectionGpu(true);
				for (int i = 0; i < 32; i++) {
					scene.TrimGeometry(o => o == two);
					Assert.Empty(one.Data);
					Assert.Empty(two.Data);
					Parallel.Invoke(new ParallelOptions { MaxDegreeOfParallelism = 2 },
						() => Assert.Equal(first, one.D), () => Assert.Equal(second, two.D));
					Assert.Equal(normals, one.VN);
					Assert.Null(two.VN);
				}
				scene.TrimGeometry(o => o == two);
				if (failure) scene.ReflectGpuFailed(new IOException("test"));
				else scene.SetReflectionGpu(false);
				Assert.Equal(first, one.Data);
				Assert.Equal(normals, one.VN);
				Assert.Equal(second, two.Data);
				Assert.Null(one.Indexed);
				if (failure) scene.SetReflectionGpu(true);
				scene.TrimGeometry(o => o == two);
				Assert.Null(one.ReloadGeometry);
				Assert.Null(two.ReloadGeometry);
			} finally { GltfModel.Evict(path); File.Delete(path); }
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		private static WeakReference ReleasePose(Lua3DScene scene, int id, string path) {
			var model = GltfModel.Load(path);
			model.SetSmoothShading(true);
			model.Pose(scene, id, -1, 0, 0, 0, 0, 13, 1);
			scene.TrimGeometry(_ => true);
			model.Pose(scene, id, -1, 0, 0, 0, 0, 27, 1);
			var obj = scene._objects[id];
			Assert.Equal(PrimLayout.TexTriStride, obj.Data.Length);
			Assert.Equal(12, obj.VN!.Length);
			scene.TrimGeometry(_ => true);
			GltfModel.Evict(path);
			return new WeakReference(model);
		}

		[Fact]
		public void ReleasedPoseCanReloadAfterModelCollection() {
			using var scene = new Lua3DScene();
			string path = BindPoseFile();
			try {
				scene.SetMemoryOptions(false, true, false, false);
				scene.SetResidencyOptions(false, false, true, false, false);
				scene.SetReflectionGpu(true);
				int id = scene.NewObject();
				var weak = ReleasePose(scene, id, path);
				GC.Collect();
				Assert.False(weak.IsAlive);
				var obj = scene._objects[id];
				Assert.Empty(obj.Data);
				Assert.Equal(1.0, obj.D[5]);
				Assert.NotNull(obj.VN);
			} finally { GltfModel.Evict(path); File.Delete(path); }
		}

		[Fact]
		public void SeparatePartsRecoverTheirOwnIndexedPoses() {
			using var scene = new Lua3DScene();
			string path = BindPoseFile(true);
			try {
				scene.SetMemoryOptions(true, true, true, true);
				scene.SetResidencyOptions(true, true, true, false, false);
				scene.SetReflectionGpu(true);
				scene.SetIndexedProps(true);
				var model = GltfModel.Load(path);
				model.SetSmoothShading(true);
				Assert.Equal(2, model.PartCount());
				var original = new int[] { scene.NewObject(), scene.NewObject() };
				var indexed = new int[] { scene.NewObject(), scene.NewObject() };
				model.SetPartObject(1, original[1]);
				model.Pose(scene, original[0], -1, 0, 1, 2, 3, 25, 1.6);
				scene.SetBindProps(true);
				model.SetPartObject(1, indexed[1]);
				model.Pose(scene, indexed[0], -1, 0, 1, 2, 3, 25, 1.6);
				model.SetPartObject(1, -1);
				for (int i = 0; i < 2; i++) {
					var a = scene._objects[original[i]];
					var b = scene._objects[indexed[i]];
					Assert.Equal(a.N, b.N);
					Assert.Single(b.Indexed!);
					Assert.Equal(indexed, b.Pose!.Route);
					Assert.Equal(a.Data, b.D);
					Assert.Equal(a.VN, b.VN);
				}
			} finally { GltfModel.Evict(path); File.Delete(path); }
		}

		[Fact]
		public void IndexedBindPosesMatchUploadedVerticesBoundsAndCpuFallback() {
			using var scene = new Lua3DScene();
			string path = BindPoseFile();
			try {
				scene.SetMemoryOptions(true, true, true, true);
				scene.SetResidencyOptions(true, true, true, false, false);
				scene.SetReflectionGpu(true);
				scene.SetIndexedProps(true);
				var model = GltfModel.Load(path);
				model.SetSmoothShading(true);
				for (int i = 0; i < 32; i++) {
					scene.SetBindProps(false);
					int first = scene.NewObject(), second = scene.NewObject();
					double yaw = 77.3 * i - 220;
					model.Pose(scene, first, -1, 0, 1, 2, 3, yaw, 1.6);
					scene.SetBindProps(true);
					model.Pose(scene, second, -1, 0, 1, 2, 3, yaw, 1.6);
					var a = scene._objects[first];
					var b = scene._objects[second];
					Assert.Null(a.Indexed);
					Assert.NotNull(b.Indexed);
					Assert.Empty(b.Data);
					Assert.Equal(a.N, b.N);
					Assert.Equal(a.GeomVersion, b.GeomVersion);
					Assert.Equal(a.Transform, b.Transform);
					Assert.Equal((a.MinX, a.MinY, a.MinZ, a.MaxX, a.MaxY, a.MaxZ, a.Radius),
						(b.MinX, b.MinY, b.MinZ, b.MaxX, b.MaxY, b.MaxZ, b.Radius));
					var full = new GpuRasterizer.Batcher { Batches = new(), Dst = new(), Mode = -1 };
					var packed = new GpuRasterizer.Batcher { Batches = new(), Dst = new(), Mode = -1 };
					GpuRasterizer.Walk(a, ref full);
					packed.Indexed(b.Indexed!);
					full.Flush();
					packed.Flush();
					Assert.Equal(full.Dst, packed.Dst);
					Assert.Equal(full.Batches, packed.Batches);
					Assert.Equal(a.Data, b.D);
					Assert.Equal(a.VN, b.VN);
					Assert.Null(b.Indexed);
				}
				int id = scene.NewObject();
				model.Pose(scene, id, -1, 0, 1, 1, 1, 4, -1);
				Assert.Null(scene._objects[id].Indexed);
				id = scene.NewObject();
				model.Pose(scene, id, -1, 0, 1, 1, 1, 4, 1);
				Assert.NotNull(scene._objects[id].Indexed);
				scene.SetReflectionGpu(false);
				Assert.NotEmpty(scene._objects[id].Data);
			} finally { GltfModel.Evict(path); File.Delete(path); }
		}

		[Fact]
		public void CulledPosesKeepExactGpuVerticesAndCanStillBeEdited() {
			using var scene = new Lua3DScene();
			string path = BindPoseFile();
			try {
				scene.SetMemoryOptions(true, true, true, true);
				scene.SetResidencyOptions(true, true, true, false, false);
				scene.SetReflectionGpu(true);
				scene.SetIndexedProps(true);
				var model = GltfModel.Load(path);
				model.SetSmoothShading(true);
				int id = scene.NewObject(), other = scene.NewObject();
				model.SetPartObject(0, id);
				model.Pose(scene, scene.NewObject(), -1, 0, 1, 1, 1, 13, 1);
				model.ClearPartObjects();
				model.Pose(scene, other, -1, 0, 0, 0, 0, 89, 1);
				var obj = scene._objects[id];
				var original = obj.Data;
				var full = new GpuRasterizer.Batcher { Batches = new(), Dst = new(), Mode = -1 };
				GpuRasterizer.Walk(obj, ref full);
				full.Flush();
				scene.TrimGeometry(_ => false);
				Assert.Empty(obj.Data);
				Assert.Same(obj.Indexed![0].Normal, scene._objects[other].Indexed![0].Normal);
				var packed = new GpuRasterizer.Batcher { Batches = new(), Dst = new(), Mode = -1 };
				packed.Indexed(obj.Indexed);
				packed.Flush();
				Assert.Equal(full.Dst, packed.Dst);
				Assert.Equal(full.Batches, packed.Batches);
				Assert.Contains("indexed=", scene.GetResidencyReport(3));
				Assert.Equal(original, obj.D);
				scene.ObjBegin(other);
				Assert.Null(scene._objects[other].Indexed);
				Assert.Empty(scene._objects[other].D);
			} finally { GltfModel.Evict(path); File.Delete(path); }
		}

		[Fact]
		public void IdenticalBindPosesShareUntilOneIsEdited() {
			using var scene = new Lua3DScene();
			string path = BindPoseFile();
			try {
				var model = GltfModel.Load(path);
				model.SetSmoothShading(true);
				int a = scene.NewObject(), b = scene.NewObject(), c = scene.NewObject();
				model.Pose(scene, a, -1, 0, 0, 0, 0, 30, 1);
				model.Pose(scene, b, -1, 0, 1, 2, 3, 30, 2);
				model.Pose(scene, c, -1, 0, 0, 0, 0, 60, 1);
				var one = scene._objects[a]; var two = scene._objects[b];
				scene.TrimGeometry(_ => true);
				Assert.NotSame(one.D, two.D);
				scene.SetResidencyOptions(true, true, false, false, false);
				scene.TrimGeometry(null);
				Assert.Same(one.D, two.D);
				Assert.NotNull(one.VN);
				Assert.Same(one.VN, two.VN);
				Assert.NotSame(one.D, scene._objects[c].D);
				Assert.Contains(path, scene.GetResidencyReport(2));
				scene.ObjBegin(b);
				model.Pose(scene, b, -1, 0, 1, 2, 3, 0, -1);
				Assert.NotSame(one.D, two.D);
				Assert.Equal(1.0, one.D[5]);
				Assert.Equal(-1.0, two.D[5]);
			} finally { GltfModel.Evict(path); File.Delete(path); }
		}

		[Fact]
		public void UploadedRoutedPoseReloadsFromCacheWithoutChangingPlacementOrVersion() {
			using var scene = new Lua3DScene();
			string path = BindPoseFile();
			try {
				var model = GltfModel.Load(path);
				scene.SetMemoryOptions(true, true, true, true);
				scene.SetResidencyOptions(true, true, true, true, true);
				scene.SetReflectionGpu(true);
				int root = scene.NewObject(), id = scene.NewObject();
				model.SetPartObject(0, id);
				model.SetSmoothShading(true);
				model.Pose(scene, root, -1, 0, 4, 3, 2, 90, -2);
				var obj = scene._objects[id];
				var data = obj.D; var normals = obj.VN; var transform = obj.Transform;
				int version = obj.GeomVersion;
				Assert.NotNull(normals);
				scene.TrimGeometry(_ => false);
				Assert.Same(data, obj.D);
				scene.TrimGeometry(_ => true);
				Assert.Empty(obj.Data);
				Assert.Null(obj.VN);
				Assert.Equal(0.0, scene.GetObjectBytes(id));
				Assert.Contains("privateBytes=", scene.GetMemoryReport());
				Assert.Empty(obj.Data);
				model.ClearPartObjects();
				model.SetSmoothShading(false);
				File.Delete(path);
				Assert.Equal(data, obj.D);
				Assert.Equal(normals, obj.VN);
				Assert.Equal(version, obj.GeomVersion);
				Assert.Same(transform, obj.Transform);
				scene.TrimGeometry(_ => true);
				scene.ObjBegin(id);
				Assert.Null(obj.ReloadGeometry);
				Assert.Empty(obj.D);
			} finally { GltfModel.Evict(path); File.Delete(path); }
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void FailedOutdoorRestoreRetriesOnCoverOrDraw(bool draw) {
			using var scene = new Lua3DScene();
			int reads = 0;
			var entry = scene._tex[7] = new TexEntry {
				W = 2, H = 1, Pix = new[] { 1, 2 }, Outdoor = true,
				Reload = () => ++reads == 1 ? throw new IOException("test") : new[] { 1, 2 }
			};
			scene.SetOutdoorImages(false);
			scene.SetOutdoorImages(true);
			Assert.True(scene.NeedsTextureReload());
			Assert.True(entry.Dormant);
			Assert.Null(entry.Pix);
			if (draw) Assert.True(GpuRasterizer.RestoreOutdoor(entry));
			else scene.SetOutdoorImages(true);
			Assert.Equal(new[] { 1, 2 }, entry.Pix);
			Assert.False(entry.Dormant);
			Assert.False(entry.GpuOnly);
			Assert.False(scene.NeedsTextureReload());
			scene.SetOutdoorImages(true);
			Assert.Equal(2, reads);
			scene.SetOutdoorImages(false);
			Assert.Null(entry.Pix);
		}

		[Theory]
		[InlineData(true, 16, 8)]
		[InlineData(false, 32, 16)]
		public void FileTextureSizingAndOutdoorRestoreKeepDimensionsAndPixels(bool fit, int width, int height) {
			using var scene = new Lua3DScene();
			scene.SetResidencyOptions(true, false, false, fit, false);
			using var bmp = new SkiaSharp.SKBitmap(32, 16);
			bmp.Erase(SkiaSharp.SKColors.Red);
			using var png = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
			string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".png");
			File.WriteAllBytes(path, png.ToArray());
			try {
				var textures = new LuaTextureFunc(new(), Path.GetDirectoryName(path)!);
				var (ok, w, h) = textures.RegisterSceneImage(scene, 2, Path.GetFileName(path), false, true, 16);
				Assert.True(ok);
				Assert.Equal((width, height), (w, h));
				Assert.True(scene.RegisterFileImage(path, 3, true, false, 64, out w, out h));
				Assert.Equal((32, 16), (w, h));
				var entry = scene._tex[2];
				int[]? before = entry.Pix;
				Assert.Equal(0xff0000, before![0]);
				scene.SetOutdoorImages(false);
				Assert.Null(entry.Pix);
				Assert.Equal(unchecked((int)0xffff0000), scene._sprites[3].Pix![0]);
				scene.SetOutdoorImages(true);
				Assert.Equal(before, entry.Pix);
				Assert.False(entry.GpuOnly);
				Assert.Equal(png.ToArray(), File.ReadAllBytes(path));
			} finally { File.Delete(path); }
		}

		[Fact]
		public void CaptureReportsOnlyAllocatedMipLevelsAndOptsInPerScene() {
			Assert.Equal(0L, GpuRasterizer.MipBytes(2048, 2048, 0));
			Assert.Equal(24L, GpuRasterizer.MipBytes(8, 2, 2));
			Assert.Equal(28L, GpuRasterizer.MipBytes(8, 2, 32));
			using var scene = new Lua3DScene();
			Assert.Empty(scene.GetResidencyReport(10));
			scene.SetResidencyOptions(true, false, false, false, false);
			Assert.Contains("soundQueuedBytes=", scene.GetMemoryReport());
			Assert.Contains("skiaResourceBytes=", scene.GetMemoryReport());
			Assert.Contains("fdk bytes", scene.GetResidencyReport(10));
		}

		private static (double, double, double, double, double, double) Bounds(string ext, byte[] content) {
			string path = Path.Combine(Path.GetTempPath(), "gltf-test-" + Guid.NewGuid().ToString("N") + ext);
			File.WriteAllBytes(path, content);
			try { return GltfModel.Load(path).GetBounds(); }
			finally { File.Delete(path); }
		}

		[Fact]
		public void ChildBeforeParentIsPlacedByItsParent() {
			var bin = TriangleBin(12);
			string json = @"{""asset"":{""version"":""2.0""},""buffers"":[{""byteLength"":" + bin.Length + @"}],
				""bufferViews"":[{""buffer"":0,""byteOffset"":0,""byteLength"":36},{""buffer"":0,""byteOffset"":36,""byteLength"":6}],"
				+ Accessors + @",""nodes"":[{""mesh"":0,""translation"":[0,0,2]},{""translation"":[10,0,0],""children"":[0]}]}";
			var j = Encoding.UTF8.GetBytes(json + new string(' ', (4 - json.Length % 4) % 4));
			var glb = new MemoryStream();
			var w = new BinaryWriter(glb);
			w.Write(0x46546C67u); w.Write(2u); w.Write((uint)(28 + j.Length + bin.Length));
			w.Write((uint)j.Length); w.Write(0x4E4F534Au); w.Write(j);
			w.Write((uint)bin.Length); w.Write(0x004E4942u); w.Write(bin);
			w.Flush();

			Assert.Equal((10.0, 0.0, 2.0, 11.0, 1.0, 2.0), Bounds(".glb", glb.ToArray()));
		}

		[Fact]
		public void GltfWithDataUriInterleavedPositionsAndMatrixNode() {
			// positions every 16 bytes (4 unused), parent matrix = translate (10,0,0) * rotate 90 deg about Y * scale 2
			var bin = TriangleBin(16);
			string json = @"{""asset"":{""version"":""2.0""},
				""buffers"":[{""byteLength"":" + bin.Length + @",""uri"":""data:application/octet-stream;base64," + Convert.ToBase64String(bin) + @"""}],
				""bufferViews"":[{""buffer"":0,""byteOffset"":0,""byteLength"":48,""byteStride"":16},{""buffer"":0,""byteOffset"":48,""byteLength"":6}],"
				+ Accessors + @",""nodes"":[{""mesh"":0,""translation"":[0,0,2]},
				{""matrix"":[0,0,-2,0, 0,2,0,0, 2,0,0,0, 10,0,0,1],""children"":[0]}]}";

			var (x0, y0, z0, x1, y1, z1) = Bounds(".gltf", Encoding.UTF8.GetBytes(json));
			Assert.Equal(14, x0, 9); Assert.Equal(0, y0, 9); Assert.Equal(-2, z0, 9);
			Assert.Equal(14, x1, 9); Assert.Equal(2, y1, 9); Assert.Equal(0, z1, 9);
		}
	}
}
