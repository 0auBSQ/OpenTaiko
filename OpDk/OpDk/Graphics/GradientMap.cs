
namespace OpDk {
	/// <summary>Lua wrapper around a cached <see cref="CGradientMap"/> texture.</summary>
	public class GradientMap : IDisposable {
		internal CGradientMap? _gradientMap;
		internal HashSet<GradientMap>? _disposeList;
		/// <summary>0 = no effect, 1 = full replacement, 0.5 = 50% blend with original colours.</summary>
		public float BlendStrength { get; internal set; } = 1.0f;

		internal GradientMap(CGradientMap? gm, HashSet<GradientMap>? list) {
			_gradientMap = gm;
			_disposeList = list;
		}

		private bool _disposed;
		public void Dispose() {
			if (!_disposed) {
				// The CGradientMap belongs to GradientCache's global cache — do NOT dispose it.
				_gradientMap = null;
				_disposeList?.Remove(this);
				_disposed = true;
			}
		}
	}

	/// <summary>
	/// Exposed to Lua as the <c>GRADIENT</c> global.
	/// </summary>
	public class GradientMaps {
		private readonly HashSet<GradientMap> _gradients;

		public GradientMaps(HashSet<GradientMap> gradients) {
			_gradients = gradients;
		}

		/// <summary>
		/// Returns a gradient for the given stops and blend, reusing a cached GPU texture if
		/// the same stops+blend were used before anywhere in the program.
		/// Each stop: <c>{ position 0–1, r 0–255, g 0–255, b 0–255 [, a 0–255] }</c>.
		/// At least 2 stops are required.
		/// </summary>
		/// <param name="blend">0 = no effect, 1 = full replacement, 0.5 = 50% blend.</param>
		public GradientMap Create(object? stops, float blend = 1.0f) {
			var t = Table.Need(stops, "GRADIENT:Create");
			var list = GradientCache.Stops(t);
			if (list.Count < 2)
				throw new InvalidOperationException("GRADIENT:Create requires at least 2 colour stops.");
			string key   = GradientCache.BuildCacheKey(list, blend);
			var   entry  = GradientCache.GetOrCreate(key, list, blend);
			var   lua_gm = new GradientMap(entry?.Map, _gradients) { BlendStrength = Math.Clamp(blend, 0f, 1f) };
			_gradients.Add(lua_gm);
			return lua_gm;
		}

		/// <summary>
		/// Applies <paramref name="gm"/> to every texture draw until <see cref="ClearActive"/> is called.
		/// </summary>
		public void SetActive(GradientMap gm) {
			CTexture.ActiveGradientMapId    = gm._gradientMap?.TextureId ?? 0;
			CTexture.ActiveGradientMapBlend = gm.BlendStrength;
		}

		/// <summary>Removes the global active gradient map.</summary>
		public void ClearActive() {
			CTexture.ActiveGradientMapId    = 0;
			CTexture.ActiveGradientMapBlend = 1.0f;
		}
	}
}
