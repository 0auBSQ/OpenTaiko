using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenTaiko {
	// rays added to the normal picture, from Lua
	public partial class Lua3DScene {
		internal const int RAY_AO = 0, RAY_SUN = 1, RAY_LAMP = 2, RAY_SHINE = 3, RAY_BOUNCE = 4;
		private static readonly string[] RayNames = { "occlusion", "shadow", "lampShadow", "reflection", "bounce" };
		private static readonly string[][] RayKeys = {
			new[] { "quality", "budgetMs", "radius", "strength", "plain" }, new[] { "quality", "budgetMs", "length", "size", "strength", "plain" }, new[] { "quality", "budgetMs", "size", "strength" },
			new[] { "quality", "budgetMs", "length", "roughness", "strength" }, new[] { "quality", "budgetMs", "length", "probes" },
		};
		/// <summary>Quality, Budget: null = by the player's quality. Length 0: no end. Size: degrees for the sun, radius for lamps.</summary>
		internal sealed record RayEffect(string? Quality, double? Budget, double Length, double Strength, double Size, double Rough, bool Plain, ProbeAsk[] Boxes) {
			internal string Level => Quality ?? Lua3DSceneFunc.Quality();
			internal double Ms => Budget ?? Level switch { "low" => 1, "high" => 3, "ultra" => 5, _ => 2 };
		}
		internal readonly RayEffect?[] _rays = new RayEffect?[5];
		internal bool AnyRays => Array.Exists(_rays, r => r != null);

		// light of the bounce effect, laid out as baked probes
		internal List<ProbeBox>? _liveProbes;
		internal int _liveRev;
		// live ones lack the direct light of baked lamps and of a baked sun
		internal List<ProbeBox>? LightProbes => _bakeShown is { Data.Probes.Count: > 0 } b && (b.Data.SunBaked || b.Data.Lamps.Count > 0) ? b.Data.Probes : _liveProbes ?? _bakeShown?.Data.Probes;
		internal int ProbeRevision => unchecked(_bakeRevision + _liveRev * 4099);
		internal bool LiveBounce => _rays[RAY_BOUNCE] != null && FDK.GraphicsInfo.Compute && _renderer is GpuRasterizer;

		/// <summary>Rays for one part of the light: "occlusion", "shadow", "lampShadow", "reflection" or "bounce". Options:
		/// quality, budgetMs and those of the effect. nil or false: off. Without compute shaders nothing changes.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public void SetRayEffect(string effect, object? options = null) {
			int i = Array.IndexOf(RayNames, effect);
			if (i < 0) throw new ArgumentException($"SetRayEffect: 'occlusion', 'shadow', 'lampShadow', 'reflection' or 'bounce' expected, got '{effect ?? "nil"}'");
			var was = _rays[i];
			string call = $"SetRayEffect('{effect}')";
			if (TableOf(call, options) is not { } table) _rays[i] = null;
			else {
				var o = new Options(call, table, RayKeys[i]);
				double budget = o.Number("budgetMs", 0, 0, 33);
				var boxes = Array.Empty<ProbeAsk>();
				if (i == RAY_BOUNCE && Tree(call, table["probes"]) is { } probes) {
					boxes = ReadBakeOptions(call, new Dictionary<string, object?> { ["probes"] = probes }).Boxes;
					if (boxes.Length > 4) throw o.Wrong("probes", "at most 4 boxes");
					if (was != null && was.Boxes.SequenceEqual(boxes)) boxes = was.Boxes;
				}
				_rays[i] = new(QualityOf(o), budget > 0 ? budget : null,
					i switch { RAY_AO => o.Number("radius", 0.8, 0.01, 100), RAY_SUN => o.Number("length", 0, 0, 1e6), RAY_SHINE => o.Number("length", 30, 0.1, 1e6), RAY_BOUNCE => o.Number("length", 50, 0.1, 1e6), _ => 0 },
					i switch { RAY_AO => o.Number("strength", 1, 0, 8), RAY_BOUNCE => 1, _ => o.Number("strength", 1, 0, 1) },
					i switch { RAY_SUN => o.Number("size", 0.5, 0, 20), RAY_LAMP => o.Number("size", 0.05, 0, 10), _ => 0 },
					i == RAY_SHINE ? o.Number("roughness", 0.5, 0.01, 1) : 0, i < RAY_LAMP && o.Flag("plain", false), boxes);
			}
			if (i == RAY_BOUNCE && was == null != (_rays[i] == null)) _lookRevision++;
			if (i == RAY_BOUNCE && _rays[i] == null) DropLiveProbes();
		}
		internal void DropLiveProbes() {
			if (_liveProbes == null) return;
			_liveProbes = null; _liveRev++;
		}
	}
}
