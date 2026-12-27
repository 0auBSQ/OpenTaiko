using System;
using System.Collections.Generic;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// light copies are drawn with
	internal enum CopyLight : byte { Scene, Page, Probes }

	// one array for equal values: copies compare references
	internal sealed class BakeShare {
		private const int NEAR = 2, MOST = 64;   // of 65535; arrays of one length
		private readonly Dictionary<int, List<ushort[]>> _uvs = new();
		private readonly Dictionary<int, ushort[]> _byRow = new();
		private readonly List<Material?[]> _looks = new();

		/// <summary>Second uv of an object of the file.</summary>
		internal ushort[] Uv2(int row, ushort[] own) {
			if (_byRow.TryGetValue(row, out var known)) return known;
			if (!_uvs.TryGetValue(own.Length, out var list)) _uvs[own.Length] = list = new();
			var same = list.Find(a => Near(a, own));
			if (same == null) { same = own; if (list.Count < MOST) list.Add(own); }
			return _byRow[row] = same;
		}
		internal static bool Near(ushort[] a, ushort[] b) {
			if (a.Length != b.Length) return false;
			for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > NEAR) return false;
			return true;
		}
		internal void DropLooks() => _looks.Clear();
		internal Material?[] Looks(Material?[] own) {
			if (_looks.Find(a => a.AsSpan().SequenceEqual(own)) is { } same) return same;
			if (_looks.Count < MOST) _looks.Add(own);
			return own;
		}
	}

	// baked light in the data of copies
	internal sealed partial class GpuRasterizer {
		private uint _vaoCopyBake;   // copies with a second uv of their own

		// null: draw it alone
		private CopyLight? LightOf(SceneObject o, bool level) {
			if (_scene is not { } s || s._bakeShown == null && s._liveProbes == null) return CopyLight.Scene;
			if (level && (o.Baked != null || o.BakeLooks != null)) return null;
			if (!o.Lit) return CopyLight.Scene;
			if (!o.OnPage) return ProbeLight.Of(s, o) != null ? CopyLight.Probes : CopyLight.Scene;
			if (!o.UsesMesh) return o.Baked!.Uv2 != null ? CopyLight.Page : null;
			return Array.Exists(o.Mesh!.Parts, p => (p.Lacks & MatBits.Uv2) != 0) ? null : CopyLight.Page;
		}
		private static MatBits BitOf(CopyLight light) => light switch { CopyLight.Page => MatBits.Lmap, CopyLight.Probes => MatBits.Probes, _ => MatBits.None };
		private static void TakeLight(CopyGroup g) {
			var o = g.Stand;
			o.BakeLooks = g.Key.BakeLooks;
			o.Baked = g.Key.Light == CopyLight.Page ? new() { Uv2 = g.Key.Uv2, On = true, GeomVersion = o.GeomVersion } : null;
		}
		// a part without a material, or one with snippets
		private static bool Unfit(SceneObject o) {
			for (int i = (o.FileLooks ?? o.BakeLooks)!.Length - 1; i >= 0; i--) if (o.LookOf(i) is not { Snippets: null }) return true;
			return false;
		}

		// in place of the normal matrix, see instance.glsl
		private void WriteLight(Span<float> d, SceneObject o, CopyGroup g) {
			d[27] += 128;
			if (g.Key.Light == CopyLight.Page) {
				var place = o.Baked!.Place;
				d[12] = place.OffsetU; d[13] = place.OffsetV; d[14] = place.Scale;
				return;
			}
			if (ProbeLight.Of(_scene!, o) is not { } p) return;
			if (g.Look) { PackProbe(p.Rows, d); return; }
			var amb = AmbOf(_scene!, p);
			d[12] = amb.X; d[13] = amb.Y; d[14] = amb.Z;
		}
		/// <summary>xyzw of three colours and a share into the free numbers of a copy: w and share as they are, xyz against w in 12 bits.</summary>
		internal static void PackProbe(ReadOnlySpan<float> rows, Span<float> d) {
			Span<int> r = stackalloc int[10];
			for (int c = 0; c < 3; c++) {
				float w = rows[c * 4 + 3];
				d[12 + c] = w;
				for (int i = 0; i < 3; i++) r[c * 3 + i] = w > 1e-6f ? (int)MathF.Round(Math.Clamp(rows[c * 4 + i] / w, -2f, 2f) * 1023.5f) + 2048 : 2048;
			}
			r[9] = 2048;
			d[16] = rows[12];
			d[17] = r[0] * 4096 + r[1]; d[18] = r[2] * 4096 + r[3];
			d[20] = r[4] * 4096 + r[5]; d[21] = r[6] * 4096 + r[7]; d[22] = r[8] * 4096 + r[9];
		}

		private void BindBakedCopies(SceneObject o, ObjCache c, int first) {
			if (_vaoCopyBake == 0) { CopyLayout(_vaoCopyBake = MakeVao(MeshFormat, 0)); BakeLayout(_vaoCopyBake); }
			PointBakeUv(_vaoCopyBake, o, c);
			PointCopies(_copyVbo, first);
		}
		// a bake with probes is shown or on its way
		private static bool ProbesNear(Lua3DScene s) => s._bakeShown?.Data.Probes.Count > 0 || s._bakes.Exists(b => b.Data.Probes.Count > 0 && b.Stage is not (BakeStage.Reading or BakeStage.Failed));
	}
}
