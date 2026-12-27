using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Linq;
using FDK;

namespace OpenTaiko {
	// memory readouts and trimming
	public partial class Lua3DScene {
		private readonly SortedDictionary<string, string> _memoryGroups = new(StringComparer.Ordinal);
		private (string Name, string Part)[] MemoryGroups() => _memoryGroups.Select(g => (g.Key, g.Value)).ToArray();
		internal static bool InGroup(string? path, string part) => path?.Replace('\\', '/').Contains(part, StringComparison.OrdinalIgnoreCase) == true;
		/// <summary>Count files whose path contains pathPart under their own keys in the memory reports. nil removes the group.</summary>
		public void SetMemoryGroup(string name, string? pathPart) {
			if (string.IsNullOrEmpty(name) || !name.All(char.IsAsciiLetterOrDigit)) throw new ArgumentException($"SetMemoryGroup: name must be letters and digits, got '{name}'");
			if (name == "sound") throw new ArgumentException("SetMemoryGroup: the name 'sound' is taken");
			if (string.IsNullOrEmpty(pathPart)) _memoryGroups.Remove(name);
			else _memoryGroups[name] = pathPart.Replace('\\', '/');
		}

		internal long GpuBytes {
			get {
				if (_disposedValue || _gpuRasterizer == null) return 0;
				var (textures, mips, targets, vertices, shadow) = _gpuRasterizer.Asked();
				return textures + mips + targets + vertices + shadow;
			}
		}

		/// <summary>"key=value" pairs, megabytes unless the key ends in N. Takes milliseconds: not every frame.</summary>
		public string GetMemoryReport() {
			var sb = new StringBuilder(512);
			void Mb(string k, long bytes) => sb.Append(k).Append('=').Append((bytes / 1048576.0).ToString("F1", CultureInfo.InvariantCulture)).Append(' ');
			void N(string k, long n) => sb.Append(k).Append('=').Append(n.ToString(CultureInfo.InvariantCulture)).Append(' ');
			AppendProcess(sb, _memoryTotals);
			if (_disposedValue) return sb.ToString().TrimEnd();
			long geom = 0, vn = 0;
			var seen = new HashSet<double[]>();   // resting copies share an array
			var meshes = MeshList();
			long packed = MeshBytes(meshes);
			geom += packed;
			foreach (var o in _objects.Values) {
				if (seen.Add(o.Data)) geom += (long)o.Data.Length * 8;
				if (o.VN != null && seen.Add(o.VN)) vn += (long)o.VN.Length * 8;
			}
			if (_decodes != null) N("decodePoolBytes", _decodes.Bytes);
			Mb("objGeom", geom); Mb("objNormals", vn); N("objN", _objects.Count);
			if (meshes.Count > 0) { N("sceneMeshN", meshes.Count); N("sceneMeshBytes", packed); }
			long tb = 0, sp = 0; int tn = 0, sn = 0;
			foreach (var e in _tex.Values) if (e.Pix != null) { tn++; tb += (long)e.Pix.Length * 4; }
			foreach (var e in _sprites.Values) if (e.Pix != null) { sn++; sp += (long)e.Pix.Length * 4; }
			long blocks = _tex.Values.Sum(e => (long)(e.Blocks?.Data.Length ?? 0));
			tb += blocks + _tex.Values.Sum(e => 2L * (e.Half?.Length ?? 0));
			if (_blockFolder != null) {
				N("pendingBlockBytes", blocks);
				if (_blockWarnings != null) {
					foreach (string warning in _blockWarnings) sb.Append(warning).Append(' ');
					_blockWarnings.Clear();
				}
			}
			long pendingTex = _tex.Values.Sum(e => (long)(e.Pending?.Bytes ?? 0));
			long pendingSprite = _sprites.Values.Sum(e => (long)(e.Pending?.Bytes ?? 0));
			if (_memoryDetails) { N("packedTexBytes", pendingTex); N("packedSpriteBytes", pendingSprite); }
			tb += pendingTex; sp += pendingSprite;
			if (pendingTex > 0) tn += _tex.Values.Count(e => e.Pending != null);
			if (pendingSprite > 0) sn += _sprites.Values.Count(e => e.Pending != null);
			Mb("sceneTex", tb); N("sceneTexN", tn); Mb("sceneSprite", sp); N("sceneSpriteN", sn);
			if (_gpuRasterizer != null) sb.Append(_gpuRasterizer.MemoryReport(_memoryTotals)).Append(' ');
			if (_gpuRasterizer != null) {
				var (textures, mips, targets, vertices, shadow) = _gpuRasterizer.Asked();
				targets += 4L * _canvas._w * _canvas._h + (_shown != null ? 4L * _shown._w * _shown._h : 0) + _spareSizes.Sum(z => 4L * z.Canvas._w * z.Canvas._h) + _rttCanvases.Values.Sum(c => 4L * c._w * c._h);
				sb.Append("backend=").Append(GraphicsInfo.Backend.Length > 0 ? GraphicsInfo.Backend : "unknown").Append(' ');
				Mb("askedTextures", textures); Mb("askedMips", mips); Mb("askedTargets", targets);
				Mb("askedVertices", vertices); Mb("askedShadow", shadow);
				Mb("askedTotal", textures + mips + targets + vertices + shadow);
			}
			if (_bakes.Count > 0) {
				N("bakeN", _bakes.Count); N("bakeBytes", _bakes.Sum(BakeCpuBytes)); N("bakeGpuBytes", _gpuRasterizer?.BakeBytes() ?? 0);
			}
			if (_memoryTotals) {
				var (bytes, count) = _gpuRasterizer?.TextureTotals() ?? (0L, 0);
				N("gpuTextureBytes", bytes + CTexture.s_gpuTextureBytes);
				N("gpuTextureN", count + CTexture.s_gpuTextureCount);
			}
			if (_memoryDetails) {
				var (mips, targets) = _gpuRasterizer?.ExtraStorage() ?? (0L, 0L);
				N("cpuDepthBytes", _depth.LongLength * 4);
				N("mipBytes", mips); N("targetEstimateBytes", targets);
				N("spareSizesN", _spareSizes.Count); N("spareSizeBytes", _spareSizes.Sum(z => 4L * z.Canvas._w * z.Canvas._h + 4L * z.Depth.Length));
				long queued = 0, pinned = 0, decoded = 0;
				var groups = MemoryGroups();
				var sounds = new (int n, long queued, long pinned)[groups.Length];
				foreach (var sound in CSound.GetAllSoundsSnapshot()) {
					var size = sound.StreamBytes();
					queued += size.queued; pinned += size.pinned; decoded += size.decoded;
					for (int i = 0; i < groups.Length; i++) if (InGroup(sound.FileName, groups[i].Part)) {
						sounds[i].n++; sounds[i].queued += size.queued; sounds[i].pinned += size.pinned;
					}
				}
				N("soundQueuedBytes", queued); N("soundPinnedBytes", pinned); N("soundLengthBytes", decoded);
				for (int i = 0; i < groups.Length; i++) {
					var (name, part) = groups[i];
					N(name + "SoundsN", sounds[i].n); N(name + "QueuedBytes", sounds[i].queued); N(name + "PinnedBytes", sounds[i].pinned);
					N(name + "FdkBytes", CTexture.UploadSnapshot().Where(t => InGroup(t.owner, part)).Sum(t => t.bytes));
					if (_bakes.Count > 0) N(name + "BakeBytes", _bakes.Where(b => InGroup(b.File, part)).Sum(b => BakeCpuBytes(b) + BakePageBytes(b)));
				}
				N("skiaResourceBytes", (long)SkiaSharp.SKGraphics.GetResourceCacheTotalBytesUsed());
				N("skiaFontBytes", (long)SkiaSharp.SKGraphics.GetFontCacheUsed());
			}
			var (files, mg, mp) = GltfModel.CacheStats();
			N("modelFilesN", files); Mb("modelGeom", mg); Mb("modelPix", mp);
			return sb.ToString().TrimEnd();
		}

		private static long BakeCpuBytes(LoadedBake b) => b.Data.Images.Sum(i => i.Bytes?.LongLength ?? 0)
			+ b.Data.Objects.Sum(o => 2L * (o.Uv2?.Length ?? 0)) + b.Data.Probes.Sum(p => 2L * p.Sh.Length + p.Valid.Length);
		// size of the texture once it is on the card
		private static long BakePageBytes(LoadedBake b) => b.Stage != BakeStage.Ready ? 0
			: b.Data.Images.Sum(i => (long)i.W * i.H * i.Layers * (i.Format == BakeFormat.Rgb9E5 ? 4 : 8));

		/// <summary>Largest textures and sprites, one per line: kind, id, WxH, MB in memory, MB on the card, file or model and material.</summary>
		public string GetTextureReport(int top) {
			var rows = new List<(long bytes, string line)>();
			var card = _gpuRasterizer?.CardTextures() ?? new();
			void Add(string kind, int id, TexEntry e) {
				long cpu = 4L * (e.Pix?.Length ?? 0) + (e.Pending?.Bytes ?? 0) + (e.Blocks?.Data.Length ?? 0) + 2L * (e.Half?.Length ?? 0) + (e.Small?.Data.Length ?? 0);
				bool there = card.TryGetValue((kind, id), out var gpu);
				if (cpu + gpu.bytes == 0) return;
				string shown = there && gpu.w > 0 && (gpu.w < e.W || gpu.h < e.H) ? $" (now {gpu.w}x{gpu.h})" : "";
				rows.Add((cpu + gpu.bytes, FormattableString.Invariant($"{kind} {id} {e.W}x{e.H} {cpu / 1048576.0:F1} {gpu.bytes / 1048576.0:F1} {TextureName(e, id)}{shown}")));
			}
			foreach (var (id, e) in _tex) Add("tex", id, e);
			foreach (var (id, e) in _sprites) Add("sprite", id, e);
			rows.Sort((a, b) => b.bytes.CompareTo(a.bytes));
			var sb = new StringBuilder();
			for (int i = 0; i < rows.Count && i < Math.Max(1, top); i++) sb.Append(rows[i].line).Append((char)10);
			return sb.ToString();
		}
		private string TextureName(TexEntry e, int id) {
			if (e.Material is { } m) return $"{System.IO.Path.GetFileName(ModelOptions.Split(m.Key).Item1)} #{m.Index}{(_sharedModelTex.ContainsValue(id) ? " shared" : "")}";
			if (e.Source == null) return "generated";
			string path = System.IO.Path.GetRelativePath(_dir, e.Source).Replace('\\', '/');
			return path.StartsWith("..", StringComparison.Ordinal) || System.IO.Path.IsPathRooted(path) ? System.IO.Path.GetFileName(e.Source) : path;
		}

		/// <summary>largest live allocations by owner, in bytes, during an opted-in capture.</summary>
		public string GetResidencyReport(int top) {
			if (!_memoryDetails || _disposedValue) return "";
			var sb = new StringBuilder();
			top = Math.Max(top, 1);
			var owners = new Dictionary<uint, string>();
			void Owner(CTexture? t, string name) {
				if (t != null && t.Pointer != 0) owners[t.Pointer] = name;
			}
			foreach (var script in CLuaScript.listScripts.ToArray()) {
				string label = script.strScriptShort;
				foreach (var tex in script.TextureList) Owner(tex._texture, label + " TextureList");
				foreach (var cv in script.CanvasList) Owner(cv._texture, label + " CanvasList");
				foreach (var video in script.VideoList) Owner(video._tmpTex, label + " VideoList");
				foreach (var scene in script.Scene3DList) {
					Owner(scene._canvas?._texture, label + " Scene3DList color");
					foreach (var pair in scene._rttCanvases) Owner(pair.Value._texture, label + " reflection " + pair.Key);
				}
			}
			if (_canvas != null) {
				foreach (var field in typeof(TextureLoader).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)) {
					if (field.FieldType == typeof(CTexture)) Owner(field.GetValue(OpenTaiko.Tx) as CTexture, "Tx." + field.Name);
					else if (field.FieldType == typeof(CTexture[]) && field.GetValue(OpenTaiko.Tx) is CTexture[] list)
						for (int i = 0; i < list.Length; i++) Owner(list[i], $"Tx.{field.Name}[{i}]");
				}
				Owner(_canvas._texture, "active scene color");
				Owner(_shown?._texture, "active scene color, full size");
			}
			var uploads = CTexture.UploadSnapshot(owners).OrderByDescending(t => t.bytes).ToArray();
			sb.AppendLine("fdk bytes, owner");
			foreach (var t in uploads.Where((t, i) => i < top || (t.bytes >= 4194304 && t.owner.StartsWith("generated #", StringComparison.Ordinal)))) sb.Append(t.bytes).Append(' ').AppendLine(t.owner);
			foreach (var (name, part) in MemoryGroups()) {
				sb.Append(name).AppendLine(" fdk bytes, owner");
				foreach (var t in uploads.Where(t => InGroup(t.owner, part)).Take(top)) sb.Append(t.bytes).Append(' ').AppendLine(t.owner);
			}
			sb.AppendLine("audio queued, pinned, decoded length (not residency), owner");
			foreach (var (size, name) in CSound.GetAllSoundsSnapshot().Select(s => (s.StreamBytes(), s.FileName))
				.OrderByDescending(t => t.Item1.queued + t.Item1.pinned).ThenByDescending(t => t.Item1.decoded).Take(top))
				sb.Append(size.queued).Append(' ').Append(size.pinned).Append(' ').Append(size.decoded).Append(' ').AppendLine(name);
			if (_gpuRasterizer != null) {
				foreach (var group in _gpuRasterizer.UploadedImages().GroupBy(t => t.kind)) {
					sb.Append(group.Key).AppendLine(" id, size, base bytes, mip bytes, owner");
					foreach (var t in group.OrderByDescending(t => t.bytes).Take(top)) {
						var entries = t.kind == "texture" ? _tex : _sprites;
						entries.TryGetValue(t.id, out var e);
						sb.Append(t.id).Append(' ').Append(t.w).Append('x').Append(t.h).Append(' ').Append(t.bytes)
							.Append(' ').Append(t.mips).Append(' ').AppendLine(e?.Source ?? e?.Material?.Key ?? "generated");
					}
				}
			}
			if (_bakes.Count > 0) sb.AppendLine("bake cpu bytes, page bytes, state, file");
			foreach (var b in _bakes) sb.AppendLine($"{BakeCpuBytes(b)} {BakePageBytes(b)} {b.Stage} {b.File}");
			var gpu = _gpuRasterizer?.UploadedImages().Where(t => t.kind == "texture").ToDictionary(t => t.id) ?? new();
			sb.AppendLine("cpu image id, bytes including packed, packed bytes, owner");
			foreach (var (id, e) in _tex.Concat(_sprites).Where(p => p.Value.Pix != null || p.Value.Pending != null)
				.OrderByDescending(p => CpuBytes(p.Value)).Take(top))
				sb.AppendLine($"{id} {CpuBytes(e)} {e.Pending?.Bytes ?? 0} {e.Source ?? e.Material?.Key ?? "generated"}");
			sb.AppendLine("model bytes before, after, cpu, gl base, gl mips, shared after, file (shared ids counted once per file)");
			var distinct = new HashSet<int>();
			long before = 0, after = 0;
			static long CpuBytes(TexEntry e) => 4L * (e.Pix?.Length ?? 0) + (e.Pending?.Bytes ?? 0);
			var textures = new List<(long size, string line)>();
			foreach (var (file, ids) in _modelShared) {
				if (!_modelTexBlocks.TryGetValue(file, out var block)) continue;
				long original = 0, size = 0, cpu = 0, gl = 0, mip = 0, shared = 0;
				foreach (int id in ids.Concat(Enumerable.Range(block.first, block.count)).Distinct()) {
					if (!_tex.TryGetValue(id, out var e)) continue;
					long bytes = 4L * e.W * e.H, raw = e.OriginalBytes > 0 ? e.OriginalBytes : bytes;
					original += raw; size += bytes; cpu += CpuBytes(e);
					if (gpu.TryGetValue(id, out var t)) { gl += t.bytes; mip += t.mips; }
					if (_sharedRefs.GetValueOrDefault(id) > 1) shared += bytes;
					if (distinct.Add(id)) { before += raw; after += bytes; }
				}
				textures.Add((size, $"{original} {size} {cpu} {gl} {mip} {shared} {file}"));
			}
			foreach (var row in textures.OrderByDescending(r => r.size)) sb.AppendLine(row.line);
			sb.AppendLine($"unique model texture bytes before={before} after={after}");
			sb.AppendLine("cached pixels bytes, first model referencing each array");
			foreach (var item in GltfModel.CachedImages()) sb.AppendLine($"{item.bytes} {item.file}");
			sb.AppendLine("objects count, geometry bytes, normal and shade bytes, released count, state counts, kind or model");
			var seen = new HashSet<Array>();
			long Unique(Array? a) => a != null && seen.Add(a) ? Buffer.ByteLength(a) : 0;
			string State(SceneObject o) => o.Mesh != null ? "mesh" : o.ReloadGeometry != null ? "uploaded" :
				o.N == 0 ? "empty" : o.Pose == null ? "custom" : o.Pose.Version != o.GeomVersion ? "edited" :
				o.Pose.Anim != -1 ? "animated" : o.GeomBusy ? "busy" : o.BoundsSet ? "bounds" : o.Pass != 0 ? "transparent" :
				o.Shared ? "shared" : _renderer != _gpuRasterizer ? "cpu" : _gpuRasterizer.Uploaded(o) ? "resident" : "unuploaded";
			var rows = new List<(long bytes, string line)>();
			foreach (var group in _objects.Values.GroupBy(o => o.Pose?.Model is GltfModel g
				? g.FileKey : o.TerrainColumns > 0 ? "terrain" : o.Kind switch {
					0 => "textured quad", 1 => "flat quad", 2 => "triangle", 3 => "billboard", 4 => "sprite quad", _ => "empty"
				})) {
				long geom = group.Sum(o => Unique(o.Data) + Unique(o.Mesh?.Packed) + Unique(o.Mesh?.Indices));
				long vn = group.Sum(o => Unique(o.VN));
				string states = string.Join(",", group.GroupBy(State).Select(g => $"{g.Key}={g.Count()}"));
				rows.Add((geom + vn, $"{group.Count()} {geom} {vn} {group.Count(o => o.ReloadGeometry != null || o.Mesh is { Packed: null })} {states} {group.Key}"));
			}
			foreach (var row in rows.OrderByDescending(r => r.bytes)) sb.AppendLine(row.line);
			return sb.ToString();
		}

		// model file -> shared image ids; shared id -> user count
		private readonly System.Collections.Generic.Dictionary<string, int[]> _modelShared = new(StringComparer.OrdinalIgnoreCase);
		private readonly System.Collections.Generic.Dictionary<int, int> _sharedRefs = new();
		internal void ModelRegistered(string key, System.Collections.Generic.List<int>? shared) {
			if (_disposedValue || _modelShared.ContainsKey(key)) return;
			var ids = shared == null ? Array.Empty<int>() : shared.ToArray();
			_modelShared[key] = ids;
			foreach (int id in ids) _sharedRefs[id] = (_sharedRefs.TryGetValue(id, out int n) ? n : 0) + 1;
		}
		internal bool HasModel(string key) => _modelShared.ContainsKey(key);
		internal bool HoldsTexture(int id, int w, int h)
			=> _tex.TryGetValue(id, out var e) && e.W == w && e.H == h && (e.Pix != null || e.Pending != null || e.GpuOnly);
		private void ForgetSharedId(int id) {
			foreach (var kv in _sharedModelTex) if (kv.Value == id) { GltfModel.ForgetShared(kv.Key); break; }
		}
		internal void ModelUnregistered(string key) {
			if (_disposedValue) return;
			DropModelLooks(key);
			if (_modelTexBlocks.TryGetValue(key, out var b))
				for (int i = 0; i < b.count; i++) if (_tex.ContainsKey(b.first + i)) UnregisterTexture(b.first + i);
			if (_modelShared.Remove(key, out var ids))
				foreach (int id in ids) {
					int n = (_sharedRefs.TryGetValue(id, out int have) ? have : 1) - 1;
					if (n > 0) _sharedRefs[id] = n;
					else { _sharedRefs.Remove(id); if (_tex.ContainsKey(id)) UnregisterTexture(id); ForgetSharedId(id); }
				}
		}
		/// <summary>Frees all model textures; only with no model objects left. Register restores them.</summary>
		public void PurgeModelTextures() {
			if (_disposedValue) return;
			var ids = new System.Collections.Generic.List<int>();
			foreach (int id in _tex.Keys) if (id >= ModelTextureFirst && id < TargetTextureFirst) ids.Add(id);
			foreach (int id in ids) UnregisterTexture(id);
			foreach (var kv in _sharedModelTex) GltfModel.ForgetShared(kv.Key);
			_modelShared.Clear(); _sharedRefs.Clear();
			foreach (string key in new System.Collections.Generic.HashSet<string>(_modelLooks.Keys.Concat(_modelBinds.Keys))) DropModelLooks(key);
			if (_clearMapCaches) {
				foreach (var obj in _objects.Values) if (obj.Pose != null) return;
				_modelTexBlocks.Clear(); _sharedModelTex.Clear(); _nextModelTex = ModelTextureFirst;
			}
		}

		/// <summary>capture only, sample private bytes around one 64 MiB upload and deletion on the render thread.</summary>
		public string ProbeTextureMemory() => !_disposedValue && _renderer == _gpuRasterizer
			? _gpuRasterizer.ProbeTextureMemory() : "texture probe unavailable";

		private bool _memoryTotals;
		internal bool _releasePixels, _fitModelBuffers, _trimUploads, _clearMapCaches;

		/// <summary>opt in to file pixel release, fitted model arrays, upload trimming and map cache cleanup.</summary>
		public void SetMemoryOptions(bool pixels, bool models, bool uploads, bool maps) {
			_memoryTotals = true;
			_releasePixels = pixels; _fitModelBuffers = models; _trimUploads = uploads; _clearMapCaches = maps;
		}

		internal bool _memoryDetails, _shareGeometry, _releaseGeometry, _fitTextures, _compactEntry;

		/// <summary>opt in per scene to capture, pose sharing, geometry release, texture sizing and aggressive compaction.</summary>
		public void SetResidencyOptions(bool details, bool share, bool release, bool fit, bool compact) {
			_compactEntry = compact; _memoryDetails = details; _shareGeometry = share; _fitTextures = fit;
			if (_releaseGeometry && !release) RestoreGeometry();
			_releaseGeometry = release;
		}

		private void RestoreGeometry() {
			if (_releaseGeometry) foreach (var obj in _objects.Values) obj.ReloadGeometry?.Invoke();
		}

		internal void TrimGeometry(Func<SceneObject, bool>? uploaded) {
			bool release = _releaseGeometry && _reflectGpu && !_reflectGpuFailed;
			var trimmed = new HashSet<GltfModel>();
			var poses = new Dictionary<(GltfModel, double, bool, bool, int), SceneObject>();
			foreach (var (id, o) in _objects) {
				if (release && o.TerrainData is { } grid && o.TerrainColumns > 0 && !o.BoundsSet
					&& o.ReloadGeometry == null && uploaded?.Invoke(o) == true) {
					o.Data = Array.Empty<double>();
					o.ReloadGeometry = () => { o.Data = grid(); o.ReloadGeometry = null; };
					continue;
				}
				if (o.Pose is not { Model: GltfModel model } p) continue;
				if (_releaseGeometry) p.Model = model.Weak;
				if (o.Mesh != null) { if (_releaseGeometry && trimmed.Add(model)) model.TrimBindScratch(); continue; }
				if (o.Kind != 2 || o.N == 0 || o.ReloadGeometry != null || p.Anim != -1
					|| p.Version != o.GeomVersion || o.GeomBusy) continue;
				if (_releaseGeometry && trimmed.Add(model)) model.TrimBindScratch();
				if (release && !o.BoundsSet && o.Pass == 0 && uploaded?.Invoke(o) == true) {
					o.Shared = false;
					o.Data = Array.Empty<double>();
					o.VN = null;
					o.ReloadGeometry = model.BindReload(this, id, o, p);
					continue;
				}
				if (!_shareGeometry) continue;
				var key = (model, p.Yaw, p.Smooth, p.Mirror, o.N);
				if (poses.TryAdd(key, o)) continue;
				var other = poses[key];
				if (o.VnOn != other.VnOn || !o.Data.AsSpan().SequenceEqual(other.Data)
					|| !o.VN.AsSpan().SequenceEqual(other.VN)) continue;
				o.Data = other.Data; o.VN = other.VN;
				o.Shared = other.Shared = true;
			}
		}

		/// <summary>compact pending uploads and release duplicate preload references under the loading cover.</summary>
		public void PackColdImages() {
			if (_disposedValue || _renderer != _gpuRasterizer || !_releasePixels || _gpuOnlyMin <= 0) return;
			if (!_rttPass) _depth = Array.Empty<float>();
			GltfModel.DropRegisteredPixels(_sharedModelTex, this);
			_gpuRasterizer.PackColdImages(this);
			_decodes?.Trim();
		}

		internal bool _deferUploads, _reuseTextures;
		internal long _packedLimit;
		internal bool _boundPackedImages;

		/// <summary>opt in to view-based uploads, rgba8 reuse and a shared packed image limit in mib (zero disables).</summary>
		public void SetUploadOptions(bool defer, bool reuse, int packedMiB) => SetUploadOptions(defer, reuse, packedMiB, false);

		/// <summary>opt in to trimming existing packed images and packing only reloadable sources.</summary>
		public void SetUploadOptions(bool defer, bool reuse, int packedMiB, bool boundPackedImages) {
			_boundPackedImages = boundPackedImages && packedMiB > 0;
			_deferUploads = defer;
			_reuseTextures = reuse;
			_packedLimit = (long)Math.Max(0, packedMiB) << 20;
			if (_boundPackedImages) GpuRasterizer.LimitPacked(_tex.Values.Concat(_sprites.Values).Where(e => e.Pending != null).ToList(), _packedLimit);
			if (!reuse) _gpuRasterizer?.TrimTexturePool(0);
		}

		internal bool _mergeQuads = true;
		/// <summary>Join consecutive see-through quads with matching render state. On by default, same picture.</summary>
		public void SetMergeQuads(bool enabled) => _mergeQuads = enabled;
		internal bool _instanceProps;
		/// <summary>Batch matching opaque bind poses in the extended world pass. Opt in before the first render.</summary>
		public void SetInstanceProps(bool enabled) => _instanceProps = enabled;

		/// <summary>No effect: models are always packed.</summary>
		public void SetBindProps(bool enabled) { }
		/// <summary>No effect: models are always packed.</summary>
		public void SetIndexedProps(bool enabled) { }

		internal int _gpuOnlyMin;
		/// <summary>drop CPU pixels two frames after GPU upload at or above minPixels (0 disables). reload on renderer switch.</summary>
		public void SetGpuOnlyPixels(int minPixels) { _gpuOnlyMin = _reflectGpuFailed ? 0 : Math.Max(0, minPixels); }

		/// <summary>Shrinks emptied arrays, then collects above minSlackMb of slack. MB freed; call under a cover.</summary>
		public double TrimMemory(double minSlackMb) {
			if (!_disposedValue && _trimUploads) _gpuRasterizer?.TrimUploads();
			if (!_disposedValue)
				foreach (var o in _objects.Values) {
					if (o.Mesh != null) { o.DropExpanded(); continue; }
					int need = o.N * PrimLayout.Stride(o.Kind);
					if (o.Data.Length > need + need / 4 + 256) { if (need == 0) o.Data = Array.Empty<double>(); else Array.Resize(ref o.Data, need); }
					if (o.VN != null && !o.VnOn) o.VN = null;
				}
			if (!_disposedValue && (_shareGeometry || _releaseGeometry))
				TrimGeometry(_gpuRasterizer != null && _renderer == _gpuRasterizer ? _gpuRasterizer.Uploaded : null);
			long before = GC.GetGCMemoryInfo().TotalCommittedBytes;
			if (before - GC.GetTotalMemory(false) < minSlackMb * 1048576.0) return 0;
			GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: false);
			return Math.Max(0, (before - GC.GetGCMemoryInfo().TotalCommittedBytes) / 1048576.0);
		}

		/// <summary>Compacting TrimMemory, no threshold: seconds on a paged-out heap, map unload only. MB freed.</summary>
		public double TrimMemoryCompacting() {
			_decodes?.Trim();
			TrimMemory(double.MaxValue);   // the emptied arrays only
			long before = GC.GetGCMemoryInfo().TotalCommittedBytes;
			System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
			GC.Collect(GC.MaxGeneration, _compactEntry ? GCCollectionMode.Aggressive : GCCollectionMode.Forced, blocking: true, compacting: true);
			return Math.Max(0, (before - GC.GetGCMemoryInfo().TotalCommittedBytes) / 1048576.0);
		}

		public void CollectInBackground() {
			GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false, compacting: false);
		}

		internal bool _worldTimings;
		/// <summary>Split the world pass into microsecond counters during profiling. Off by default.</summary>
		public void SetWorldTimings(bool enabled) => _worldTimings = enabled;

		internal bool _profileSync = true;
		/// <summary>true (default): SetProfile waits for the GPU per pass; false: CPU submit time only.</summary>
		public void SetProfileSync(bool on) { _profileSync = on; }

		/// <summary>GetMemoryReport's process keys only.</summary>
		public static string ProcessReport() {
			var sb = new StringBuilder(256);
			AppendProcess(sb);
			return sb.ToString().TrimEnd();
		}
		private static void AppendProcess(StringBuilder sb, bool exact = false) {
			void Mb(string k, long bytes) => sb.Append(k).Append('=').Append((bytes / 1048576.0).ToString("F1", CultureInfo.InvariantCulture)).Append(' ');
			void N(string k, long n) => sb.Append(k).Append('=').Append(n.ToString(CultureInfo.InvariantCulture)).Append(' ');
			try {
				using var proc = Process.GetCurrentProcess();
				long bytes = proc.PrivateMemorySize64; Mb("private", bytes); if (exact) N("privateBytes", bytes); Mb("workingSet", proc.WorkingSet64);
			} catch (Exception) { }
			Mb("managed", GC.GetTotalMemory(false)); Mb("gcCommitted", GC.GetGCMemoryInfo().TotalCommittedBytes);
			Mb("tex2dGpu", CTexture.s_gpuTextureBytes); Mb("tex2dLive", CTexture.LiveBytes); N("tex2dN", CTexture.LiveCount);
			N("soundsN", CSound.SoundInstances.Count);
		}

		private HashSet<MeshGeometry> MeshList() => _objects.Values.Where(o => o.Mesh != null).Select(o => o.Mesh!).ToHashSet();
		// indices shared by several meshes count once
		private static long MeshBytes(IEnumerable<MeshGeometry> meshes) =>
			meshes.SelectMany(m => new Array?[] { m.Packed, m.Indices }).Where(a => a != null).Distinct().Sum(a => (long)Buffer.ByteLength(a!));

		/// <summary>CPU bytes of the object's primitives and normals, or of the mesh it shows; 0 = unknown id.</summary>
		public double GetObjectBytes(int objId) {
			if (_disposedValue || !_objects.TryGetValue(objId, out var o)) return 0;
			return (double)o.Data.Length * 8 + (o.VN != null ? (double)o.VN.Length * 8 : 0)
				+ (o.Mesh != null ? MeshBytes(new[] { o.Mesh }) : 0);
		}
	}
}
