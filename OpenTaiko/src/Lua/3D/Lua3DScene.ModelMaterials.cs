using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using FDK;

namespace OpenTaiko {
	// materials that come with model files
	public partial class Lua3DScene {
		/// <summary>of one model file and its options.</summary>
		internal sealed class ModelLooks {
			internal WeakReference<GltfModel> Owner = null!;
			internal Material?[] Parts = Array.Empty<Material?>();   // by part number
			internal readonly List<MadeLook> Made = new();
			internal readonly HashSet<int> Mapped = new(), Layers = new(), Plain = new();   // texture ids: read by materials, in layer arrays, read without a material
		}
		// Has, Texture: of the parts, for programs built ahead
		internal sealed record MadeLook(Material Look, GltfModel.LookPlan Plan, int Texture) { internal MatBits[] Has = Array.Empty<MatBits>(); }
		private const int FILE_LOOK = 1 << 28;   // ids behind those of the scene's list
		internal readonly Dictionary<string, ModelLooks> _modelLooks = new(StringComparer.OrdinalIgnoreCase);
		private int _fileLooks;
		internal ModelLooks? ModelLooksOf(string key) => _modelLooks.GetValueOrDefault(key);

		internal void AddModelLooks(GltfModel model, string key, IReadOnlyList<GltfModel.LookPlan> plans, int parts, Func<int, int> textureOf) {
			if (_disposedValue) return;
			var looks = ModelLooksOf(key);
			bool same = looks != null && looks.Owner == model.Weak;
			if (!same) {
				DropModelLooks(key);
				_modelLooks[key] = looks = new() { Owner = model.Weak, Parts = new Material?[parts] };
			}
			var ids = new HashSet<int>();
			foreach (var plan in plans) {
				var values = new Dictionary<string, object?>(plan.Values);
				foreach (var (name, picture, use) in plan.Maps) {
					int id = -1;
					try { id = MapTexture(picture); }
					catch (Exception e) when (e is not OutOfMemoryException) { Trace.TraceWarning($"{picture.Source}: {e.Message}"); }
					if (id < 0) continue;
					ids.Add(id);
					values[name] = new Dictionary<string, object?>(use) { ["tex"] = (double)id };
					int slot = MaterialKeys.All[MaterialKeys.Index(name)].Slot;
					(MaterialKeys.IsLayer(slot) ? looks!.Layers : looks!.Mapped).Add(id);
				}
				if (same) continue;
				var m = new Material(this, FILE_LOOK + _fileLooks++) { FromFile = true };
				try { m.Apply("model material", values, true); }
				catch (ArgumentException e) { Trace.TraceWarning($"MODEL {System.IO.Path.GetFileName(key)}: {e.Message}"); continue; }
				_liveLooks++; _lookRevision++;
				looks!.Made.Add(new(m, plan, textureOf(plan.Mat)) { Has = plan.Parts.Select(model.HasOf).Distinct().ToArray() });
				looks.Mapped.Add(textureOf(plan.Mat));
				foreach (int p in plan.Parts) looks.Parts[p] = m;
			}
			if (!same) for (int p = 0; p < parts; p++) if (looks!.Parts[p] == null) looks.Plain.Add(textureOf(model.PartMaterial(p)));
			// freed with the model
			if (!_modelShared.TryGetValue(key, out var shared)) return;
			ids.ExceptWith(shared);
			if (ids.Count == 0) return;
			_modelShared[key] = shared.Concat(ids).ToArray();
			foreach (int id in ids) _sharedRefs[id] = _sharedRefs.GetValueOrDefault(id) + 1;
		}

		// kept while an object shows them
		private void DropModelLooks(string key) {
			if (_modelBinds.Remove(key, out var bind)) _gpuRasterizer?.DropMesh(bind);
			if (!_modelLooks.TryGetValue(key, out var looks)) return;
			foreach (var o in _objects.Values) if (o.FileLooks == looks.Parts) return;
			_modelLooks.Remove(key);
			foreach (var made in looks.Made) {
				made.Look.Dispose();
				_gpuRasterizer?.DropLook(made.Look);
				_liveLooks--; _lookRevision++;
			}
		}

		// -1: cannot be shown
		private int MapTexture(GltfModel.MapPicture p) {
			int id = SharedTextureId(p.Key);
			if (HoldsTexture(id, p.Width, p.Height)) { p.Drop(); return id; }
			string[] wraps = { "repeat", "clamp", "mirror" };
			var options = new TextureOptions(new MapFile("", p.Data, wraps[p.WrapU], wraps[p.WrapV], p.Filter, 0));
			if (p.Blocks != null || p.ReadBlocks != null) {
				if (p.TakeBlocks() is not { } k) return -1;
				string? wrong = k.Format.Block > 1 && _gpuRasterizer != null && !(_card ??= TextureBlocks.Probe(Game.Gl)).Contains((BlockFormat)k.Format.Gl) ? $"this graphics card cannot read {k.Format.Name}"
					: k.Format.Block > 1 && (k.Width % 4 != 0 || k.Height % 4 != 0) ? $"{k.Format.Name} needs sides that are multiples of 4, not {k.Width}x{k.Height}" : null;
				if (wrong != null) { Trace.TraceWarning($"{p.Source}: {wrong}"); return -1; }
				var f = k.Format; int w = k.Width, h = k.Height, levels = k.Levels; bool data = p.Data;
				var read = p.ReadBlocks!;
				Ktx2? Again() => read() is { } n && n.Format == f && n.Width == w && n.Height == h && n.Levels == levels ? n : null;
				var b = FileEntry(id, p.Source, null, w, h, f.Hdr ? 2 : 1, options);
				b.Packed = f; b.TwoChannel = f.TwoChannel; b.Opaque = true;
				b.Blocks = new((BlockFormat)f.Gl, k.Data) { Levels = levels };
				b.ReadBlocks = () => Again() is { } n ? new((BlockFormat)f.Gl, n.Data) { Levels = levels } : null;
				b.Reload = () => Again() is { } n ? KtxPixels(n, data) : null;
			} else {
				if (p.Take() is not { } px) { Trace.TraceWarning($"{p.Source}: no picture"); return -1; }
				var e = FileEntry(id, p.Source, px, p.Width, p.Height, p.Alpha ? 1 : 0, options);
				e.Reload = p.Read;
				e.OnDemand = true;
			}
			RtEdit();
			return id;
		}
	}
}
