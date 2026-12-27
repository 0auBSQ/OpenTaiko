using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	internal sealed class DecodeBuffers {
		private int[]? _spare;
		internal int[] Rent(int count) {
			var pixels = Interlocked.Exchange(ref _spare, null);
			return pixels?.Length == count ? pixels : new int[count];
		}
		internal void Return(int[]? pixels) {
			if (pixels is { Length: >= 16384 and <= 4194304 }) Interlocked.Exchange(ref _spare, pixels);
		}
		internal void Trim() => Interlocked.Exchange(ref _spare, null);
		internal long Bytes => (_spare?.LongLength ?? 0) * 4;
	}

	internal sealed class TravelAllocations((string Name, string Part)[] groups) {
		internal readonly long Start = GC.GetTotalAllocatedBytes(true);
		internal readonly long Main = GC.GetAllocatedBytesForCurrentThread();
		internal long Worker, Materials, Blocks, Files, Warm, Deferred, Residency, Reads, Discards, Adds, Preloads;
		internal long ResidencyStart;
		internal static long Now => GC.GetAllocatedBytesForCurrentThread();
		// material files, by memory group; any thread
		private readonly long[] _decoded = new long[groups.Length];
		internal void Decoded(string file, long bytes) {
			Interlocked.Add(ref Materials, bytes);
			for (int i = 0; i < groups.Length; i++) if (Lua3DScene.InGroup(file, groups[i].Part)) Interlocked.Add(ref _decoded[i], bytes);
		}
		internal string DecodedText() => string.Concat(groups.Select((g, i) => $"{g.Name}DecodeBytes={_decoded[i]} "));
	}

	public partial class Lua3DScene {
		internal DecodeBuffers? _decodes;
		internal bool _localSprites;
		internal volatile TravelAllocations? _travel;

		/// <summary>opt in to reusable worker buffers and view-limited sprite warming.</summary>
		public void SetTravelStreaming(bool reuse, bool localSprites) {
			_decodes = reuse ? _decodes ?? new() : null;
			_localSprites = localSprites;
		}

		/// <summary>start or finish a diagnostic allocation interval, with nested worker totals in bytes.</summary>
		public string TravelAllocationsReport(bool start, LuaModelFunc? models = null) {
			var a = _travel;
			_travel = start ? new(MemoryGroups()) : null;
			if (models != null) models.Travel = _travel;
			if (start || a == null) return "";
			long total = GC.GetTotalAllocatedBytes(true) - a.Start, main = TravelAllocations.Now - a.Main;
			return $"allocatedBytes={total} mainBytes={main} modelPreloadBytes={a.Preloads} workerBytes={a.Worker} readsN={a.Reads} discardedN={a.Discards} " +
				$"materialBatchBytes={a.Materials} {a.DecodedText()}blockReadBytes={a.Blocks} fileReloadBytes={a.Files} " +
				$"warmSpritesBytes={a.Warm} deferredUploadBytes={a.Deferred} residencyBytes={a.Residency} propAddsN={a.Adds}";
		}

		/// <summary>bracket scenery work during an allocation interval, negative to begin.</summary>
		public void MeasureResidency(int adds) {
			if (_travel is not { } a) return;
			if (adds < 0) a.ResidencyStart = TravelAllocations.Now;
			else { a.Residency += TravelAllocations.Now - a.ResidencyStart; a.Adds += adds; }
		}

		/// <summary>pending image work at a covered transition.</summary>
		public bool TravelImagesReady() => _renderer != _gpuRasterizer || _gpuRasterizer == null || _gpuRasterizer.ImagesReady;

		internal bool _streamImages, _retryOnCover, _warmSprites;
		internal int _imageCover;

		/// <summary>opt in to worker reloads, one outdoor retry per cover and sprite preloading.</summary>
		public void SetImageStreaming(bool stream, bool retry, bool warm) {
			_streamImages = stream;
			_retryOnCover = retry;
			_warmSprites = warm;
		}

		/// <summary>start a new reload interval before placing or building under cover.</summary>
		public void BeginImageCover() {
			_imageCover++;
			if (_decodes != null) _gpuRasterizer?.ResetFringe();
		}

		/// <summary>prepare filtered sprite levels under cover before packing cold pixels.</summary>
		public void WarmSceneSprites() {
			if (!_warmSprites || _disposedValue || _renderer != _gpuRasterizer) return;
			long start = _travel != null ? TravelAllocations.Now : 0;
			_gpuRasterizer.WarmSprites(this);
			if (_travel != null) _travel.Warm += TravelAllocations.Now - start;
		}
	}

	internal sealed partial class GpuRasterizer {
		private sealed record ImageRead(TexEntry Entry, int Id, bool Sprite, int Rev, int Cover, DecodeBuffers? Pool,
			Task<(int[]? pixels, TextureBlocks? blocks, string? error)> Work);
		private readonly List<ImageRead> _reads = new(2);
		private readonly List<(TexEntry entry, int rev, int frame, int id, bool sprite)> _readyImages = new();
		internal bool ImagesReady => _reads.Count == 0 && _readyImages.Count == 0 && _gpuOnlyDue.Count == 0;
		private double _fringe = 1;
		private ViewFrustum _lastView;
		private bool _resetFringe;
		internal void ResetFringe() => _resetFringe = true;

		internal static bool CanPrefetch(Lua3DScene s, TexEntry entry) =>
			s._decodes == null || entry.MissedPrefetch != s._imageCover;

		internal static double Fringe(ViewFrustum last, ViewFrustum current) {
			double dot = last.Fx * current.Fx + last.Fy * current.Fy + last.Fz * current.Fz;
			double dx = last.Ex - current.Ex, dy = last.Ey - current.Ey, dz = last.Ez - current.Ez;
			return Math.Clamp(4 + 4 * Math.Sqrt(dx * dx + dy * dy + dz * dz)
				+ 240 * Math.Sqrt(Math.Max(0, 2 - 2 * dot)), 4, 48);
		}

		internal void RequestImage(Lua3DScene s, int id, TexEntry e, bool sprite) {
			if (_reads.Count >= 2 || e.Dormant || e.Blocks != null || !e.GpuOnly || !e.Reloadable || e.FailedCover == s._imageCover) return;
			foreach (var job in _reads) if (job.Entry == e) return;
			var pool = s._decodes;
			if (pool != null && ((sprite ? _glSprite : _glTex).TryGetValue(id, out var gpu) && gpu.Rev == e.Rev
				|| sprite && id == _atlasKey.id && _atlas.Tex != 0 && _atlas.Rev == e.Rev)) return;
			// workers only see immutable inputs
			var material = e.Material;
			var sizes = e.Sizes;
			var reload = e.Reload;
			var file = e.Fmt == 0 && !e.OnDemand ? e.Source : null;   // ReadFile drops alpha
			int w = e.W, h = e.H;
			var blocks = e.Opaque.HasValue && s._blockFolder != null ? e.ReadBlocks : null;
			(int[]?, TextureBlocks?, string?) Read() {
				var a = s._travel;
				long start = a != null ? TravelAllocations.Now : 0, blockBytes = 0;
				bool decoded = false;
				try {
					if (blocks != null) {
						var cached = blocks();
						if (a != null) blockBytes = TravelAllocations.Now - start;
						if (cached != null) return (null, cached, null);
					}
					decoded = true;
					if (material is { } m)
						return (new GltfModel.MaterialBatch(single: true, pool: pool, travel: a).Read(m.Key, m.Index, sizes), null, null);
					var px = pool != null && file != null ? ReadFile(pool, file, w, h, sprite) : null;
					return (px ?? reload?.Invoke(), null, null);
				} catch (Exception error) { return (null, null, error.Message); }
				finally {
					if (a != null) {
						long bytes = TravelAllocations.Now - start;
						Interlocked.Increment(ref a.Reads);
						Interlocked.Add(ref a.Worker, bytes);
						Interlocked.Add(ref a.Blocks, blockBytes);
						if (decoded && material == null) Interlocked.Add(ref a.Files, bytes - blockBytes);
					}
				}
			}
			_reads.Add(new(e, id, sprite, e.Rev, s._imageCover, file != null || material != null ? pool : null, Task.Run(Read)));
		}

		private static unsafe int[]? ReadFile(DecodeBuffers pool, string file, int w, int h, bool sprite) {
			if (!BitConverter.IsLittleEndian) return null;
			using var stream = System.IO.File.OpenRead(file);
			using var codec = SkiaSharp.SKCodec.Create(stream);
			if (codec == null || codec.Info.Width != w || codec.Info.Height != h) return null;
			var info = new SkiaSharp.SKImageInfo(w, h, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Unpremul);
			var pixels = pool.Rent(checked(w * h));
			fixed (int* ptr = pixels) {
				if (codec.GetPixels(info, (IntPtr)ptr) != SkiaSharp.SKCodecResult.Success) { pool.Return(pixels); return null; }
			}
			if (!sprite) for (int i = 0; i < pixels.Length; i++) pixels[i] &= 0xffffff;
			return pixels;
		}

		internal int FinishReads(Lua3DScene s) {
			// a turn may have put the requested image outside the fringe
			for (int i = _readyImages.Count - 1; i >= 0; i--) {
				var ready = _readyImages[i];
				if (_frame - ready.frame < 4) continue;
				_readyImages.RemoveAt(i);
				var entry = ready.entry;
				if (entry.Rev != ready.rev || entry.Dormant || (entry.Pix == null && entry.Blocks == null)) continue;
				if ((ready.sprite ? _glSprite.ContainsKey(ready.id) : _glTex.Holds(ready.id)) || (ready.sprite && _atlas.Tex != 0 && _atlasKey.id == ready.id)) continue;
				if (s._decodes != null) entry.MissedPrefetch = s._imageCover;
				if (s._travel != null) s._travel.Discards++;
				entry.EvictPixels();
			}
			for (int i = _reads.Count - 1; i >= 0; i--) {
				var job = _reads[i];
				if (!job.Work.IsCompleted) continue;
				_reads.RemoveAt(i);
				var entries = job.Sprite ? s._sprites : s._tex;
				if (job.Cover != s._imageCover || !entries.TryGetValue(job.Id, out var e) || job.Entry != e
					|| e.Rev != job.Rev || !e.GpuOnly || e.Dormant) continue;
				var (pixels, blocks, error) = job.Work.Result;
				if (blocks == null && (pixels == null || pixels.LongLength != (long)e.W * e.H)) {
					e.Fail(job.Cover, error);
					continue;
				}
				e.Pix = pixels;
				e.DecodePool = pixels != null ? job.Pool : null;
				e.Blocks = blocks;
				if (blocks == null) e.GpuOnly = e.Evicted = false;
				_readyImages.Add((e, e.Rev, _frame, job.Id, job.Sprite));
				if (job.Sprite) s._spriteRevision++;
			}
			return _reads.Count;
		}

		internal void WarmSprites(Lua3DScene s) {
			if (Gl == null) return;
			int prior = Gl.GetInteger(GLEnum.TextureBinding2D);
			try {
				foreach (var (id, entry) in s._sprites) {
					if (entry.Filter < 2 || entry.Dormant || id == s._gtAtlas || (_glSprite.TryGetValue(id, out var tex) && tex.Rev == entry.Rev)) continue;
					if (s._localSprites && entry.Outdoor && !_nearSprites.Contains(id)) continue;
					if (s._decodes != null && _reads.Exists(job => job.Entry == entry && job.Cover == s._imageCover)) continue;
					if (entry.Pix == null && entry.Pending == null && !entry.Restore(cover: s._imageCover)) continue;
					if (SpriteFor(s, id) != 0 && entry.Reloadable && entry.CanRelease(s._gpuOnlyMin, s._releasePixels))
						entry.ReleaseUploaded();
				}
			} finally { Gl.BindTexture(TextureTarget.Texture2D, (uint)prior); }
		}
	}
}
