using System;
using System.IO;

namespace OpenTaiko {
	/// <summary>Lua-facing model loader: <c>MODEL:Load("models/foo.glb")</c> → <see cref="IModel"/>
	/// (or nil). The concrete parser is chosen by file extension, so new formats are added here without
	/// changing any caller. Supported: <c>.glb</c>/<c>.gltf</c> (skinned), <c>.obj</c> (static).</summary>
	public class LuaModelFunc {
		private readonly string _dir;
		public LuaModelFunc(string dir) { _dir = dir; }

		/// <summary>Drop the process-wide model file caches (GLB and OBJ; stage exit). Worlds that keep running
		/// must reload their models afterwards — OWM3d calls this from World:dispose() only.</summary>
		public void PurgeCache() { _sizes = null; GltfModel.PurgeFileCache(); ObjModel.PurgeFileCache(); }

		/// <summary>Process memory as "key=megabytes" pairs, without a scene.</summary>
		public string MemoryReport() => Lua3DScene.ProcessReport();

		private string Full(string relPath) => StageFiles.Any(_dir, relPath);
		internal static bool IsGltf(string full) { string ext = Path.GetExtension(full).ToLowerInvariant(); return ext == ".glb" || ext == ".gltf"; }

		/// <summary>Worker-thread read ahead of Load; false for non-glTF files.</summary>
		public bool Preload(string relPath) => Preload(relPath, ModelOptions.None);
		/// <summary>Preload with the options of the later Load.</summary>
		public bool Preload(string relPath, NLua.LuaTable? options) => Preload(relPath, ModelOptions.Read(options, "Preload"));
		private bool Preload(string relPath, ModelOptions options) {
			try { string full = Full(relPath); return IsGltf(full) && File.Exists(full) && GltfModel.Preload(full, _sizes, Travel, options); }
			catch (Exception) { return false; }
		}

		/// <summary>opt in to verified compressed mip chains from the stage texture cache.</summary>
		public void SetCompressedImages(Lua3DScene scene, bool enabled) => scene.UseTextureCache(enabled ? Full("texture-cache") : null);

		internal TravelAllocations? Travel;
		private ModelImagePlan? _sizes;
		internal ModelImagePlan? Sizes => _sizes;

		/// <summary>prefer adjacent .paint.png base colours.</summary>
		public void SetPaintedImages(bool enabled) => _sizes = enabled ? new ModelImagePlan { Painted = true } : null;

		/// <summary>plan shared atlas sizes before streaming static scenery, with maximum scale per model file.</summary>
		public void PlanModelImages(NLua.LuaTable placements, int height, double distance, double shortest, double fov,
			LuaHeightfield? terrain, double cell, double range) {
			bool density = placements["density"] is true;
			var plan = new ModelImagePlan(density) { Painted = _sizes?.Painted == true, StreamFiles = placements["streamFiles"] is true };
			var scales = new System.Collections.Generic.Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
			for (int i = 1; placements[i] is string file; i += 4) {
				double scale = Convert.ToDouble(placements[i + 1]);
				double x = Convert.ToDouble(placements[i + 2]), z = Convert.ToDouble(placements[i + 3]);
				if (ModelImagePlan.NearCliff(terrain, cell, range, x, z, distance * 2)) scale *= distance / shortest;
				if (!scales.TryGetValue(file, out double prior) || scale > prior) scales[file] = scale;
			}
			foreach (var row in scales) {
				// false keeps the image shared at its material resolution
				object? value = placements[(object)row.Key];
				int cap = value is null or false ? 4096 : Math.Clamp(Convert.ToInt32(value), 16, 4096);
				plan.Include(Full(row.Key), row.Value, height, distance, fov, cap, density && value is false);
			}
			_sizes = plan;
		}

		public bool IsReady(string relPath) => IsReady(relPath, ModelOptions.None);
		public bool IsReady(string relPath, NLua.LuaTable? options) => IsReady(relPath, ModelOptions.Read(options, "IsReady"));
		private bool IsReady(string relPath, ModelOptions options) {
			try { string full = Full(relPath); return IsGltf(full) && GltfModel.CacheState(full, _sizes, options) == 2; }
			catch (Exception) { return false; }
		}

		/// <summary>Drop a glTF file from the cache; delete its objects and Unregister first.</summary>
		public void Evict(string relPath) => Evict(relPath, ModelOptions.None);
		/// <summary>Drop only what was loaded with these options.</summary>
		public void Evict(string relPath, NLua.LuaTable? options) => Evict(relPath, ModelOptions.Read(options, "Evict"));
		private void Evict(string relPath, ModelOptions options) {
			try { string full = Full(relPath); if (IsGltf(full)) GltfModel.Evict(full, _sizes, options); }
			catch (Exception) { }
		}

		/// <summary>Plays the clips of a glTF model for one character; nil for another kind of model, LastError says why.</summary>
		public ModelAnimator? CreateAnimator(IModel? model) {
			_error = "";
			if (model is GltfModel g) return new(g);
			Fail(model == null ? "MODEL:CreateAnimator needs a model" : "MODEL:CreateAnimator needs a glTF model");
			return null;
		}

		private string _error = "";
		/// <summary>Why the last Load gave nil, "" when it gave a model.</summary>
		public string LastError() => _error;
		private IModel? Fail(string text, bool error = false) {
			_error = text;
			if (error) System.Diagnostics.Trace.TraceError(text); else System.Diagnostics.Trace.TraceWarning(text);
			return null;
		}

		public IModel? Load(string relPath) => Load(relPath, ModelOptions.None);
		/// <summary>Load a glTF file with options such as {maxSize = 1024, cull = true}; an unknown one is an error. Each set of
		/// options is a model of its own.</summary>
		public IModel? Load(string relPath, NLua.LuaTable? options) => Load(relPath, ModelOptions.Read(options, "Load"));
		private IModel? Load(string relPath, ModelOptions options) {
			_error = "";
			try {
				string full = Full(relPath);
				string ext = Path.GetExtension(full).ToLowerInvariant();
				switch (ext) {
					case ".glb":
					case ".gltf":
						return GltfModel.Load(full, _sizes, options);
					case ".obj":
						return ObjModel.Load(full);
					default:
						return Fail("MODEL: unsupported model extension '" + ext + "'");
				}
			} catch (GltfModel.NeedsException e) {
				return Fail($"MODEL {Path.GetFileName(relPath)}: {e.Message}", true);
			} catch (Exception e) {
				return Fail("MODEL load failed: " + e.Message);
			}
		}
	}
}
