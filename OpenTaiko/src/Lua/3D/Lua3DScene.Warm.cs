using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NLua;

namespace OpenTaiko {
	// loading ahead of the first frame
	public partial class Lua3DScene {
		internal enum WarmKind { Model, Texture, Mesh, Object, Bake }
		// one row of the list
		internal sealed class WarmItem(WarmKind kind) {
			internal readonly WarmKind Kind = kind;
			internal string File = "";
			internal ModelOptions Options = ModelOptions.None;
			internal ModelImagePlan? Sizes;
			internal int Id;
			internal MeshGeometry? Mesh;
			internal LoadedBake? Bake;
			internal List<int>? Textures;   // of a model, null until it is read
			internal ModelLooks? Looks; internal MeshGeometry? Bind;   // of a model
			internal bool Started, Done;
			internal bool Same(WarmItem o) => Kind == o.Kind && Id == o.Id && Mesh == o.Mesh && Bake == o.Bake && File == o.File && Options.Suffix == o.Options.Suffix;
		}
		private readonly Dictionary<string, MeshGeometry> _modelBinds = new(StringComparer.OrdinalIgnoreCase);   // sent ahead, by file key
		private const int WarmReads = 4;   // model files read at a time
		internal readonly List<WarmItem> _warmItems = new();
		private double _warmItemsShown;
		private readonly Dictionary<string, (WeakReference<GltfModel> model, int[] ids)> _warmModels = new(StringComparer.OrdinalIgnoreCase);   // by file key: registered here, not yet by the script
		internal LuaModelFunc? _models;

		/// <summary>Load a list ahead: {model = path, options = {}}, {texture = id}, {mesh = mesh}, {object = id} or {bake = bake} each.
		/// Returns the number of open items. Call WarmProgress every frame until it returns 1.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public int Warm(object? items) {
			if (items == null) return Warm();
			if (items is not LuaTable list) throw new ArgumentException("Warm: a list of items expected");
			if (_disposedValue) return 0;
			var added = new List<WarmItem>();
			for (int i = 1; list[i] is { } row; i++) added.Add(ReadWarmItem(row, i));
			if (added.Count == 0 && list.Keys.Count > 0) throw new ArgumentException("Warm: a list of items expected");
			if (_warmItems.TrueForAll(i => i.Done)) { _warmItems.Clear(); _warmItemsShown = 0; }
			foreach (var item in added) {
				if (_warmItems.Find(item.Same) is not { } old) _warmItems.Add(item);
				else if (old.Kind != WarmKind.Model || old.Textures != null) old.Done = false;   // may have changed since
			}
			Warm();
			return StepWarmItems();
		}

		private WarmItem ReadWarmItem(object row, int at) {
			string call = $"Warm: item {at}";
			if (row is not LuaTable t) throw new ArgumentException(call + " is not a table");
			var o = new Options(call, t, "model", "options", "texture", "mesh", "object", "bake");
			var kinds = new[] { "model", "texture", "mesh", "object", "bake" }.Where(k => t[k] != null).ToArray();
			if (kinds.Length != 1) throw new ArgumentException(call + " needs one of model, texture, mesh, object, bake");
			if (t["options"] != null && kinds[0] != "model") throw new ArgumentException(call + ": options belong to a model");
			switch (kinds[0]) {
				case "model":
					string path = o.Text("model", "");
					if (path == "" || path.Contains('\0')) throw new ArgumentException(call + ": 'model' must be a path");
					if (t["options"] is not (null or LuaTable)) throw new ArgumentException(call + ": 'options' must be a table");
					return new(WarmKind.Model) { File = StageFiles.Any(_dir, path), Options = ModelOptions.Read(t["options"] as LuaTable, "Warm"), Sizes = _models?.Sizes };
				case "mesh":
					if (t["mesh"] is not SceneMesh mesh) throw new ArgumentException(call + ": 'mesh' must be a mesh");
					mesh.CheckOwner(this);
					if (mesh.Textures[0] == WHITE_TEX) NeedWhite();
					return new(WarmKind.Mesh) { Mesh = mesh.Geometry, Id = mesh.Textures[0] };
				case "bake":
					if (t["bake"] is not SceneBake bake || !bake.In(this)) throw new ArgumentException(call + ": 'bake' must be a bake of this scene");
					return new(WarmKind.Bake) { Bake = bake.Loaded };
				default:
					return new(kinds[0] == "texture" ? WarmKind.Texture : WarmKind.Object) { Id = (int)o.Number(kinds[0], 0, int.MinValue, int.MaxValue) };
			}
		}

		// open items after one step
		private int StepWarmItems() {
			ReadWarmModels();
			var gpu = _renderer as GpuRasterizer;
			if (gpu != null) {
				try {
					// its objects draw with other programs
					foreach (var item in _warmItems) if (item.Bake is { Stage: BakeStage.Read } && !item.Started) { item.Started = true; gpu.Warm(this); }
					gpu.WarmItems(this, _warmItems);
				}
				catch (Exception e) {   // Render has the fallback
					Trace.TraceError("Warm: the rest loads at first use. " + e);
					foreach (var item in _warmItems) item.Done = true;
				}
			} else foreach (var item in _warmItems) if (item.Kind == WarmKind.Model ? item.Textures != null : item.Bake is not { Stage: BakeStage.Reading } b || !_bakes.Contains(b)) item.Done = true;
			int open = _warmItems.Count(i => !i.Done);
			gpu?.CountLate(open == 0);
			return open;
		}

		// done share of shaders and items, 1 when both are through
		private double WarmShare(double shaders) {
			if (_warmItems.Count == 0 || _disposedValue) return shaders;
			int open = StepWarmItems();
			if (open == 0 && shaders >= 1) { _warmItems.Clear(); _warmItemsShown = 0; return 1; }
			return _warmItemsShown = Math.Max(_warmItemsShown, 0.5 * shaders + 0.5 * (1 - open / (double)_warmItems.Count));
		}

		// files on workers, about 4 ms of registering here
		private void ReadWarmModels() {
			long start = Stopwatch.GetTimestamp();
			int reading = 0;
			foreach (var item in _warmItems) {
				if (item.Kind != WarmKind.Model || item.Done || item.Textures != null) continue;
				if (reading >= WarmReads || Stopwatch.GetElapsedTime(start).TotalMilliseconds > 4) return;
				bool gltf = LuaModelFunc.IsGltf(item.File);
				try {
					if (!item.Started) {
						item.Started = true;
						if (!File.Exists(item.File)) throw new FileNotFoundException("file not found");
						if (gltf) GltfModel.Preload(item.File, item.Sizes, _travel, item.Options);
						else if (!item.File.EndsWith(".obj", StringComparison.OrdinalIgnoreCase)) throw new NotSupportedException("unsupported model extension");
					}
					int state = gltf ? GltfModel.CacheState(item.File, item.Sizes, item.Options) : 2;
					if (state == 1) { reading++; continue; }
					if (state == 0) { item.Done = true; continue; }   // the loader has said why
					if (gltf) RegisterWarmed(item, GltfModel.Load(item.File, item.Sizes, item.Options));
					else { ObjModel.Load(item.File)?.Register(this); item.Textures = new(); }   // colours only, drawn from the palette
				} catch (Exception e) {
					Trace.TraceWarning($"Warm {item.File}: {e.Message}");
					item.Done = true;
				}
			}
		}
		private void RegisterWarmed(WarmItem item, GltfModel model) {
			string key = model.FileKey;
			bool here = !HasModel(key);
			if (here) model.Register(this);
			var ids = new HashSet<int>();
			if (_modelTexBlocks.TryGetValue(key, out var block)) for (int i = 0; i < block.count; i++) ids.Add(block.first + i);
			if (_modelShared.TryGetValue(key, out var shared)) ids.UnionWith(shared);
			ids.RemoveWhere(id => !_tex.ContainsKey(id));
			item.Textures = ids.ToList();
			if (here) _warmModels[key] = (model.Weak, ids.ToArray());
			item.Looks = ModelLooksOf(key);
			item.Bind = model.BindAhead();
			if (item.Bind == null) return;
			if (_modelBinds.TryGetValue(key, out var old) && old != item.Bind) _gpuRasterizer?.DropMesh(old);
			_modelBinds[key] = item.Bind;
		}
		/// <summary>True once after Warm registered the model: registering again would send its textures again.</summary>
		internal bool TakeWarmed(GltfModel model) =>
			_warmModels.Remove(model.FileKey, out var sent) && sent.model == model.Weak && HasModel(model.FileKey) && Array.TrueForAll(sent.ids, _tex.ContainsKey);
	}
}
