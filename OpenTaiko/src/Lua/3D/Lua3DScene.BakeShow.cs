using System;
using System.Collections.Generic;

namespace OpenTaiko {
	// baked light in the scene: places, looks, light modes
	public partial class Lua3DScene {
		private readonly List<SceneObject> _placed = new();            // objects with a spot
		private readonly Dictionary<int, Material> _matte = new();     // by normal map, -1 none
		private readonly HashSet<LoadedBake> _bakesMet = new();

		/// <summary>Shows a bake whose page is on the card. Another one goes.</summary>
		internal void ShowBake(LoadedBake bake) {
			if (_disposedValue) return;
			Unplace();
			_bakeShown = bake;
			var share = bake.Share ??= new();
			share.DropLooks();
			if (bake.Data.Images.Exists(i => i.Name == "light"))
				foreach (var (id, row) in bake.Rows) {
					if (!_objects.TryGetValue(id, out var o) || (uint)row >= (uint)bake.Data.Objects.Count) continue;
					if (bake.Shapes.TryGetValue(id, out int shape) && shape != o.ShapeVersion) continue;   // rebuilt since
					var from = bake.Data.Objects[row];
					var uv2 = from.Uv2 is { Length: > 0 } own ? share.Uv2(row, own) : null;
					int triangles = o.Kind == 2 ? o.N : o.N * 2;
					if (from.Tag.Triangles != triangles || !TakesPage(o, uv2)) continue;
					bool was = o.MergeCandidate;
					o.Baked = new() { Bake = bake, Place = from.Place, Uv2 = uv2, Transform = Array.ConvertAll(from.Tag.Place, v => (double)v), GeomVersion = o.GeomVersion };
					o.Baked.On = SamePlace(o.Transform, o.Baked.Transform);
					o.BakeLooks = share.Looks(MatteLooks(o, id));
					_placed.Add(o);
					MergeFlip(o, was);
				}
			BakeChanged();
		}

		/// <summary>Back to live light, or to the last other bake that is ready. Take a bake that ends out of _bakes first.</summary>
		internal void HideBake(LoadedBake bake) {
			if (!_bakes.Contains(bake)) _bakesMet.Remove(bake);
			if (_bakeShown == bake) {
				Unplace();
				_bakeShown = null;
				if (_bakes.FindLast(b => b != bake && b.Stage == BakeStage.Ready) is { } other) { ShowBake(other); return; }
				BakeChanged();
			}
			if (_bakes.Count > 0) return;
			foreach (var m in _matte.Values) {
				m.Dispose();
				_gpuRasterizer?.DropLook(m);
				_liveLooks--; _lookRevision++;
			}
			_matte.Clear();
		}
		private void BakeChanged() { _bakeRevision++; _lookRevision++; _envRefreshRev++; }
		private void Unplace() {
			foreach (var o in _placed) {
				bool was = o.MergeCandidate;
				o.Baked = null; o.BakeLooks = null;
				_gpuRasterizer?.DropBakeUv(o);
				MergeFlip(o, was);
			}
			_placed.Clear();
		}

		/// <summary>Before a frame: moved objects leave their place, objects put back take it again.</summary>
		internal void CheckBake() {
			if (_bakes.Count == 0) return;
			foreach (var b in _bakes) {
				if (b.Stage != BakeStage.Read || !_bakesMet.Add(b)) continue;
				foreach (int id in b.Rows.Keys) if (_objects.TryGetValue(id, out var o) && !o.OwnShader) MatteLooks(o);
				_lookRevision++;   // its programs are asked for ahead
			}
			foreach (var o in _placed) {
				var spot = o.Baked!;
				bool on = o.GeomVersion == spot.GeomVersion && SamePlace(o.Transform, spot.Transform);
				if (on != spot.On) { spot.On = on; _bakeRevision++; }
			}
		}
		/// <summary>Whether its programs are asked for.</summary>
		internal bool HasMet(LoadedBake bake) => _bakesMet.Contains(bake);
		// rows of 4, null: not moved
		private static bool SamePlace(double[]? a, double[]? b) {
			for (int i = 0; i < 12; i++) {
				double still = i % 5 == 0 ? 1 : 0;
				if (!(Math.Abs((a?[i] ?? still) - (b?[i] ?? still)) <= (i % 4 == 3 ? 1 / 512.0 : 1e-3))) return false;
			}
			return true;
		}
		// a change of parts that leaves the triangles as they are
		private static void KeepSpot(SceneObject o, int before) {
			o.GeomSame += o.GeomVersion - before;
			if (o.Baked is { } b && b.GeomVersion == before) b.GeomVersion = o.GeomVersion;
		}

		// uv2 null: the mesh has its own
		private static bool TakesPage(SceneObject o, ushort[]? uv2) {
			if (o.Kind is < 0 or > 2 || o.N <= 0 || !o.Lit || o.Pass != 0 || o.Overlay || o.OwnShader || o.LookBlends || o.Mesh != null && !o.UsesMesh) return false;
			return uv2 == null ? o.UsesMesh && (o.Mesh!.Has & MatBits.Uv2) != 0 : !o.UsesMesh && uv2.Length == o.N * PrimLayout.Corners(o.Kind) * 2;
		}

		// ── looks of objects without a material ──
		/// <summary>One per part of a mesh, else one.</summary>
		internal Material?[] MatteLooks(SceneObject o, int id = -1) {
			if (o.UsesMesh) {
				var parts = o.Mesh!.Parts; var looks = new Material?[parts.Length];
				for (int i = 0; i < parts.Length; i++) looks[i] = MatteLook(o.MeshTex != null && (uint)parts[i].Texture < (uint)o.MeshTex.Length ? o.MeshTex[parts[i].Texture] : -1);
				return looks;
			}
			// one normal map for the whole object, or none
			int normal = -1, at = PrimLayout.TexAt(o.Kind), step = PrimLayout.Stride(o.Kind);
			var d = o.D;
			if (at >= 0) for (int i = 0; i < o.N; i++) {
				int n = NormalOf((int)d[i * step + at]);
				if (i == 0) normal = n; else if (n != normal) {
					normal = -1;
					if (id >= 0) System.Diagnostics.Trace.TraceInformation($"bake: object {id} has textures with different normal maps, it is drawn without them");
					break;
				}
			}
			return new Material?[] { Matte(normal) };
		}
		internal Material MatteLook(int texture) => Matte(NormalOf(texture));
		private int NormalOf(int texture) => _tex.TryGetValue(texture, out var e) ? e.Normal : -1;
		private Material Matte(int normal) {
			if (_matte.TryGetValue(normal, out var m)) return m;
			_matte[normal] = m = new Material(this, FILE_LOOK + _fileLooks++) { FromFile = true };
			var values = new Dictionary<string, object?> { ["specular"] = 0.0 };
			if (normal >= 0) { values["normalMap"] = new Dictionary<string, object?> { ["tex"] = (double)normal }; values["normalGreenDown"] = true; }
			m.Apply("bake", values, true);
			_liveLooks++; _lookRevision++;
			return m;
		}
		private void CheckMatte(Func<int, TexKind> kind) {
			foreach (var m in _matte.Values) m.CheckMaps(id => kind(id) == TexKind.Color ? TexKind.Unknown : kind(id));
		}

		// ── light modes ──
		private static readonly string[] ModeNames = { "baked", "mixed", "live" };
		internal static bool ModeOf(object? name, out LightMode mode) {
			int i = Array.IndexOf(ModeNames, name as string);
			mode = (LightMode)Math.Max(i, 0);
			return i >= 0;
		}

		/// <summary>What bakes hold of the sun: "mixed" (bounced light, default), "baked" (all of it) or "live" (nothing).
		/// degrees: its size, softness of baked shadows.</summary>
		public void SetSunMode(string mode, double degrees = 1) {
			if (!ModeOf(mode, out var m)) throw new ArgumentException($"SetSunMode: 'live', 'mixed' or 'baked' expected, got '{mode ?? "nil"}'");
			if (!(degrees >= 0 && degrees <= 90)) throw new ArgumentException("SetSunMode: degrees must be a number from 0 to 90");
			if (m != _sunMode || degrees != _sunSize) RtEdit();
			(_sunMode, _sunSize) = (m, degrees);
		}

		/// <summary>The shown bake holds all light of this lamp.</summary>
		internal bool InBake(in SceneLight l) {
			if (_bakeShown == null || l.Mode != LightMode.Baked) return false;
			foreach (var p in _bakeShown.Data.Lamps)
				if (Math.Abs(p.X - l.X) <= 0.01 && Math.Abs(p.Y - l.Y) <= 0.01 && Math.Abs(p.Z - l.Z) <= 0.01) return true;
			return false;
		}
		/// <summary>Factor of the live sun: 0 when the shown bake holds it.</summary>
		internal double SunShare => _bakeShown is { Data.SunBaked: true } && _sunMode == LightMode.Baked ? 0 : 1;
	}
}
