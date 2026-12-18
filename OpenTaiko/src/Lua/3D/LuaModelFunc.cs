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

		private string Full(string relPath) => Path.IsPathRooted(relPath) ? relPath : Path.Combine(_dir, relPath);
		private static bool IsGltf(string full) { string ext = Path.GetExtension(full).ToLowerInvariant(); return ext == ".glb" || ext == ".gltf"; }

		/// <summary>Worker-thread read ahead of Load; false for non-glTF files.</summary>
		public bool Preload(string relPath) {
			try { string full = Full(relPath); return IsGltf(full) && File.Exists(full) && GltfModel.Preload(full, _sizes, Travel); }
			catch (Exception) { return false; }
		}

		/// <summary>opt in to verified compressed mip chains from the stage texture cache.</summary>
		public void SetCompressedImages(Lua3DScene scene, bool enabled) {
			scene._formats = enabled && FDK.Game.Gl != null ? TextureBlocks.Probe(FDK.Game.Gl) : [];
			scene._blockFolder = enabled ? Full("texture-cache") : null;
			if (enabled) System.Diagnostics.Trace.TraceInformation("3d texture formats: " + string.Join(", ", scene._formats));
		}

		internal TravelAllocations? Travel;
		private ModelImagePlan? _sizes;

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
				int cap = value is null or false ? 2048 : Math.Clamp(Convert.ToInt32(value), 16, 2048);
				plan.Include(Full(row.Key), row.Value, height, distance, fov, cap, density && value is false);
			}
			_sizes = plan;
		}

		public bool IsReady(string relPath) {
			try { string full = Full(relPath); return IsGltf(full) && GltfModel.CacheState(full, _sizes) == 2; }
			catch (Exception) { return false; }
		}

		/// <summary>Drop a glTF file from the cache; delete its objects and Unregister first.</summary>
		public void Evict(string relPath) {
			try { string full = Full(relPath); if (IsGltf(full)) GltfModel.Evict(full, _sizes); }
			catch (Exception) { }
		}

		public IModel? Load(string relPath) {
			try {
				string full = Path.IsPathRooted(relPath) ? relPath : Path.Combine(_dir, relPath);
				string ext = Path.GetExtension(full).ToLowerInvariant();
				switch (ext) {
					case ".glb":
					case ".gltf":
						return GltfModel.Load(full, _sizes);
					case ".obj":
						return ObjModel.Load(full);
					default:
						System.Diagnostics.Trace.TraceWarning("MODEL: unsupported model extension '" + ext + "'");
						return null;
				}
			} catch (Exception e) {
				System.Diagnostics.Trace.TraceWarning("MODEL load failed: " + e.Message);
				return null;
			}
		}
	}
}
