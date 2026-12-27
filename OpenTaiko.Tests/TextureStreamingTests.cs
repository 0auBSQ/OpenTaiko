using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	public class TextureStreamingTests {
		[Fact]
		public void FoliageNormalsAreOptInAndClearedOnSpriteReuse() {
			using var scene = new Lua3DScene();
			scene.SetSpriteNormalMap(7, 42);
			Assert.False(scene._sprites.ContainsKey(7));
			scene.RegisterSprite(7, [1], 1, 1);
			scene.SetTextureNormalMap(7, 19);
			Assert.Equal(-1, scene._sprites[7].Normal);
			scene.SetSpriteNormalMap(7, 42);
			Assert.True(scene._spriteLitUsed);
			Assert.Equal(42, scene._sprites[7].Normal);
			Assert.Equal(19, scene._tex[7].Normal);
			scene.SetSpriteNormalMap(7, -1);
			Assert.Equal(-1, scene._sprites[7].Normal);
			scene.SetSpriteNormalMap(7, 42);
			scene.RegisterSprite(7, [2], 1, 1);
			Assert.Equal(-1, scene._sprites[7].Normal);
		}

		[Fact]
		public void DesktopAndMobileFormatSelectionRequiresSupport() {
			Assert.Empty(TextureBlocks.Supported(new(), false, 2, 1));
			Assert.Equal(new[] { BlockFormat.bc7, BlockFormat.bc6h, BlockFormat.bc5, BlockFormat.bc4 }, TextureBlocks.Supported(new(), false, 4, 2));
			Assert.Equal(new[] { BlockFormat.astc, BlockFormat.etc2a, BlockFormat.eac2, BlockFormat.eac1, BlockFormat.etc2 }, TextureBlocks.Supported(new(), true, 3, 2));
			var ext = new HashSet<string> { "GL_EXT_texture_compression_bptc", "GL_EXT_texture_compression_dxt1", "GL_ANGLE_texture_compression_dxt5" };
			var card = TextureBlocks.Supported(ext, true, 3, 1);
			Assert.Equal(new[] { BlockFormat.bc7, BlockFormat.bc3, BlockFormat.bc1, BlockFormat.etc2a, BlockFormat.etc2 }, TextureBlocks.Order(card, false, false, true));
			Assert.Equal(new[] { BlockFormat.bc7, BlockFormat.bc3, BlockFormat.etc2a }, TextureBlocks.Order(card, false, false, false));
			Assert.Equal(new[] { BlockFormat.eac2, BlockFormat.bc7, BlockFormat.eac1 }, TextureBlocks.Order(card, true, false, true));
			Assert.Equal(new[] { BlockFormat.bc6h }, TextureBlocks.Order(card, false, true, true));
		}

		[Fact]
		public void BlocksHaveCompleteMipTailsAndRejectCorruption() {
			string key = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
			string file = key + "-7x5.bc7";
			BlockFormat[] formats = [BlockFormat.bc7];
			Assert.Equal(48, TextureBlocks.Chain(BlockFormat.bc1, 7, 5));
			Assert.Equal(96, TextureBlocks.Chain(BlockFormat.bc7, 7, 5));
			try {
				var bytes = new byte[96];
				File.WriteAllBytes(file, [.. bytes, .. SHA256.HashData(bytes)]);
				Assert.Equal(bytes, TextureBlocks.Read(key, formats, 7, 5)!.Data);
				Assert.Null(TextureBlocks.Read(key, formats, 5, 7));
				Assert.Null(TextureBlocks.Read(key, [], 7, 5));
				File.WriteAllBytes(file, new byte[128]);
				Assert.Null(TextureBlocks.Read(key, formats, 7, 5));
				File.WriteAllBytes(file, bytes);
				Assert.Null(TextureBlocks.Read(key, formats, 7, 5));
			} finally { File.Delete(file); }
		}

		[Fact]
		public void DensityUsesNarrowIslandsClosestBoomAndHeight() {
			double atlas = ModelImagePlan.Stretch(1, 0, 0, 0, 1, 0, 0.125, 0, 0, 1);
			Assert.True(atlas >= 8);
			Assert.True(double.IsInfinity(ModelImagePlan.Stretch(1, 0, 0, 0, 1, 0, 1, 1, 2, 2)));
			int room = ModelImagePlan.Limit(atlas, 1, 2, 1080, 20, 20);
			Assert.True(room > 1024);
			Assert.True(ModelImagePlan.Limit(atlas, 1, 2, 1080, 12, 20) > room);
			Assert.True(ModelImagePlan.Limit(atlas, 1, 2, 2160, 20, 20) > room);
			Assert.Equal(int.MaxValue, ModelImagePlan.Limit(atlas, 1, 12, 1080, 12, 20));
		}

		[Fact]
		public void SharedAtlasFitsEachImageAndKeepsUncappedOrTransformedUses() {
			string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".glb");
			string hash = Convert.ToHexString(SHA256.HashData(new byte[] { 1, 2, 3 }));
			void Make(string transform) {
				string json = $$$$"""
					{"asset":{"version":"2.0"},"buffers":[{"byteLength":60}],
					 "bufferViews":[{"buffer":0,"byteLength":60,"byteStride":20}],
					 "accessors":[{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3","min":[0,0,0],"max":[1,1,0]},
					 {"bufferView":0,"byteOffset":12,"componentType":5126,"count":3,"type":"VEC2"}],
					 "nodes":[{"mesh":0{{{{transform}}}}}],"images":[{"uri":"data:image/png;base64,AQID"}],
					 "textures":[{"source":0}],"materials":[{"pbrMetallicRoughness":{"baseColorTexture":{"index":0}}}],
					 "meshes":[{"primitives":[{"material":0,"attributes":{"POSITION":0,"TEXCOORD_0":1}}]}]}
					""";
				var chunk = System.Text.Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) & ~3));
				using var writer = new BinaryWriter(File.Create(file));
				writer.Write(0x46546C67u); writer.Write(2); writer.Write(88 + chunk.Length);
				writer.Write(chunk.Length); writer.Write(0x4E4F534A); writer.Write(chunk);
				writer.Write(60); writer.Write(0x004E4942);
				foreach (float v in new float[] { 0,0,0,0,0, 1,0,0,1,0, 0,1,0,0,1 }) writer.Write(v);
			}
			try {
				Make("");
				var plan = new ModelImagePlan(true);
				plan.Include(file, 1, 1080, 12, 20);
				int bar = ModelImagePlan.Limit(1, 1, Math.Sqrt(2), 1080, 12, 20);
				Assert.InRange(bar, 360, 365);
				Assert.Equal(bar, plan.Size(hash, 2048, 2048, 2048));
				Assert.Equal(bar * 2, plan.Size(hash, 2048, 2048, 1024));
				int side = plan.Size(hash, 2048, 2048, 1040);
				Assert.True(side * 1040 / 2048 >= bar);
				var free = new ModelImagePlan(true);
				free.Include(file, 1, 1080, 12, 20, native: true);
				Assert.True(free.Contains(file));
				Assert.Equal(2048, free.Size(hash, 2048, 2048, 2048));
				Make(",\"scale\":[2,2,2]");
				plan.Include(file, 1, 1080, 12, 20);
				Assert.Equal(2048, plan.Size(hash, 2048, 2048, 2048));
			} finally { File.Delete(file); }
		}

		[Fact]
		public void AverageRequiresKnownOpaqueEvictionAndUsesObjectTint() {
			var entry = new TexEntry { AvR = 1, AvG = .5f, AvB = .25f };
			var obj = new SceneObject { TintR = .25, TintG = .5, TintB = 2 };
			entry.EvictPixels();
			Assert.Null(GpuRasterizer.ReloadColour(entry, obj));
			entry.Opaque = false;
			Assert.Null(GpuRasterizer.ReloadColour(entry, obj));
			Assert.Null(GpuRasterizer.ReloadColour(entry, null));
			entry.Opaque = true;
			Assert.Equal((.25f, .25f, .5f), GpuRasterizer.ReloadColour(entry, obj)!.Value);
			Assert.Equal((1f, .5f, .25f), GpuRasterizer.ReloadColour(entry, null)!.Value);
			entry.Evicted = false;
			Assert.Null(GpuRasterizer.ReloadColour(entry, obj));
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task KnownOpacityLetsWorkerReadBlocksWithoutDecodingPixels(bool opaque) {
			using var scene = new Lua3DScene();
			scene.SetImageStreaming(true, false, false);
			scene._blockFolder = "fixture";
			var gpu = new GpuRasterizer();
			var blocks = new TextureBlocks(BlockFormat.bc7, new byte[16]);
			var entry = scene._tex[3] = new TexEntry {
				W = 1, H = 1, Opaque = opaque, ReadBlocks = () => blocks, Reload = () => throw new InvalidOperationException()
			};
			entry.EvictPixels();
			gpu.RequestImage(scene, 3, entry, false);
			for (int i = 0; i < 500 && gpu.FinishReads(scene) > 0; i++) await Task.Delay(10);
			Assert.Same(blocks, entry.Blocks);
			Assert.Null(entry.Pix);
			Assert.Equal(opaque, entry.Opaque);
		}

		[Fact]
		public void PackedTrimIsOptInAndNeverExpandsTheOnlyCopy() {
			using var scene = new Lua3DScene();
			var pixels = new int[512 * 512];
			for (int i = 0; i < pixels.Length; i++) pixels[i] = i;
			var packed = PendingImage.Pack(pixels, false);
			Assert.NotNull(packed);
			var pinned = scene._tex[1] = new TexEntry { Pending = packed, LastUse = 1 };
			var file = scene._sprites[2] = new TexEntry { Pending = packed, Reload = () => pixels, LastUse = 2 };
			scene.SetUploadOptions(true, false, 1);
			Assert.False(scene._boundPackedImages);
			Assert.Same(packed, file.Pending);
			scene.SetUploadOptions(true, false, 1, true);
			Assert.Same(packed, pinned.Pending);
			Assert.Null(pinned.Pix);
			Assert.False(pinned.Evicted);
			Assert.True(file.Evicted);
			Assert.Null(file.Pending);
			scene.SetUploadOptions(true, false, 0, true);
			Assert.False(scene._boundPackedImages);
		}

		[Fact]
		public void CacheWarningsAreOptInAndAppearOncePerImageAndSize() {
			using var scene = new Lua3DScene();
			var entry = new TexEntry { W = 128, H = 128, Source = "atlas.png" };
			scene.CacheBlocks(entry, "abc");
			Assert.DoesNotContain("blockWarning", scene.GetMemoryReport());
			scene._blockFolder = "fixture";
			scene.CacheBlocks(entry, "abc");
			scene.CacheBlocks(entry, "abc");
			entry.W = 127;
			scene.CacheBlocks(entry, "abc");
			var report = scene.GetMemoryReport();
			Assert.Equal(3, report.Split("blockWarning=").Length);
			Assert.Contains("miss abc-128x128 atlas.png", report);
			Assert.Contains("unaligned+miss abc-127x128", report);
			scene.CacheBlocks(entry, "abc");
			Assert.DoesNotContain("blockWarning", scene.GetMemoryReport());
		}

		[Fact]
		public void CoverRetriesOnceAndInvalidatesSpriteCasters() {
			using var scene = new Lua3DScene();
			Assert.False(scene._streamImages || scene._retryOnCover || scene._warmSprites);
			Assert.Null(scene._blockFolder);
			scene.SetImageStreaming(true, true, true);
			int count = 0;
			scene.RegisterSprite(1, [7], 1, 1);
			var sprite = scene._sprites[1];
			sprite.Outdoor = true;
			sprite.Reload = () => ++count < 3 ? throw new IOException() : [7];
			int rev = scene._spriteRevision;
			scene.SetOutdoorImages(false);
			Assert.True(scene._spriteRevision > rev);
			for (int i = 1; i <= 3; i++) {
				scene.BeginImageCover();
				scene.SetOutdoorImages(true);
				scene.SetOutdoorImages(true);
				Assert.Equal(i, count);
				Assert.True(sprite.Reported);
			}
			Assert.Equal(7, sprite.Pix![0]);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task WorkerDoesNotBlockAndDiscardsReplacedImages(bool replace) {
			using var scene = new Lua3DScene();
			scene.SetImageStreaming(true, true, true);
			var gpu = new GpuRasterizer();
			using var gate = new ManualResetEventSlim();
			int reads = 0;
			var entry = scene._tex[4] = new TexEntry { W = 1, H = 1, Reload = () => {
				Interlocked.Increment(ref reads);
				return gate.Wait(5000) ? [42] : null;
			} };
			entry.EvictPixels();
			gpu.RequestImage(scene, 4, entry, false);
			gpu.RequestImage(scene, 4, entry, false);
			Assert.Equal(1, gpu.FinishReads(scene));
			Assert.Null(entry.Pix);
			if (replace) scene.RegisterTexturePixels(4, [9], 1, 1);
			gate.Set();
			for (int i = 0; i < 500 && gpu.FinishReads(scene) > 0; i++) await Task.Delay(10);
			Assert.Equal(1, reads);
			Assert.Equal(replace ? 9 : 42, entry.Pix![0]);
			Assert.False(entry.Evicted);
		}

		[Fact]
		public void TravelBuffersAndShadowFastPathAreOptIn() {
			using var scene = new Lua3DScene();
			var entry = scene._tex[2] = new TexEntry { Material = ("model", 1), Opaque = true, MissedPrefetch = 0 };
			Assert.Null(scene._decodes);
			Assert.False(GpuRasterizer.SolidMaterial(scene, 2));
			Assert.True(GpuRasterizer.CanPrefetch(scene, entry));
			scene.SetTravelStreaming(true, true);
			Assert.True(GpuRasterizer.SolidMaterial(scene, 2));
			entry.Opaque = false;
			Assert.False(GpuRasterizer.SolidMaterial(scene, 2));
			Assert.False(GpuRasterizer.CanPrefetch(scene, entry));
			scene.BeginImageCover();
			Assert.True(GpuRasterizer.CanPrefetch(scene, entry));
			var pool = scene._decodes!;
			entry.DecodePool = pool;
			var pixels = entry.Pix = pool.Rent(65536);
			entry.ReleaseUploaded();
			Assert.Equal(262144L, pool.Bytes);
			Assert.Same(pixels, pool.Rent(65536));
			Assert.NotSame(pixels, pool.Rent(65536));
			pool.Return(pixels);
			pool.Trim();
			Assert.Equal(0L, pool.Bytes);
		}

		[Fact]
		public void SingleMaterialSkipsUnrelatedBinaryAndReusesItsDestination() {
			string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".glb");
			try {
				using var bmp = new SkiaSharp.SKBitmap(128, 128);
				bmp.Erase(SkiaSharp.SKColors.Red);
				bmp.SetPixel(0, 0, SkiaSharp.SKColors.Transparent);
				using var png = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
				const int padding = 8 << 20;
				var json = System.Text.Encoding.UTF8.GetBytes($$$$"""
					{"asset":{"version":"2.0"},"accessors":[],"buffers":[{"byteLength":{{{{padding + png.Size}}}}}],
					 "bufferViews":[{"buffer":0,"byteOffset":{{{{padding}}}},"byteLength":{{{{png.Size}}}}}],
					 "images":[{"bufferView":0}],"textures":[{"source":0}],
					 "materials":[{},{"pbrMetallicRoughness":{"baseColorTexture":{"index":0}}}]}
					""");
				using (var output = new BinaryWriter(File.Create(path))) {
					output.Write(0x46546C67); output.Write(2); output.Write(28 + json.Length + padding + (int)png.Size);
					output.Write(json.Length); output.Write(0x4E4F534A); output.Write(json);
					output.Write(padding + (int)png.Size); output.Write(0x004E4942);
					output.BaseStream.Position += padding;
					output.Write(png.ToArray());
				}
				var pool = new DecodeBuffers();
				var pixels = pool.Rent(128 * 128);
				pool.Return(pixels);
				long before = GC.GetAllocatedBytesForCurrentThread();
				var result = new GltfModel.MaterialBatch(single: true, pool: pool).Read(path, 1);
				long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
				Assert.Same(pixels, result);
				Assert.True(bytes < padding);
				Assert.True(pixels[0] < 0);
				Assert.Equal(0xff0000, pixels[1]);
			} finally { File.Delete(path); }
		}

		[Fact]
		public async Task TravelWindowIncludesWorkerAndResets() {
			using var scene = new Lua3DScene();
			var gpu = new GpuRasterizer();
			var e = scene._tex[7] = new TexEntry { W = 256, H = 256, Reload = () => new int[65536] };
			e.EvictPixels();
			scene.TravelAllocationsReport(true);
			scene.MeasureResidency(-1);
			gpu.RequestImage(scene, 7, e, false);
			scene.MeasureResidency(2);
			for (int i = 0; i < 500 && gpu.FinishReads(scene) > 0; i++) await Task.Delay(10);
			var report = scene.TravelAllocationsReport(false);
			Assert.Contains("readsN=1", report);
			Assert.Contains("propAddsN=2", report);
			Assert.DoesNotContain("fileReloadBytes=0", report);
			Assert.Empty(scene.TravelAllocationsReport(false));
		}

		[Fact]
		public void TurnWidensPrefetch() {
			var v = new ViewFrustum { Fz = 1 };
			Assert.True(GpuRasterizer.Fringe(v, v) > 1);
			Assert.True(GpuRasterizer.Fringe(v, new ViewFrustum { Fx = 1 }) > GpuRasterizer.Fringe(v, v));
		}
	}
}
