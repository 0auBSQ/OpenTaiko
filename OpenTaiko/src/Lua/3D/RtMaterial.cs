using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;

namespace OpenTaiko {
	// what the path tracers read of a material
	internal struct RtMaterial {
		internal const int Surface = 0, Glass = 2, Glow = 3, Unlit = 4;
		public int Kind;                       // Glass: part of the light goes through. Glow: only shines, lamps shine through it
		public float R, G, B;                  // linear
		public float Rough, Ior, Through, F90, Metal, F0R, F0G, F0B, Coat, CoatRough, NormalScale;
		public float ER, EG, EB;
		public int Map, NormalMap, RoughMap, GlowMap;   // texture ids, -1 = none
		public int Pattern;                    // 0 none, 1 wood, 2 perlin, 3 waves
		public bool GreenDown, Clear;          // Clear: light goes straight on, without colour
		public bool Old;                       // from NewMaterial: a texture replaces the colour, own colour curve of the scene
		public bool Solid;                     // no holes
		public bool Moves; public Vector4 U, V;   // uv rows
		public float Cut => Solid ? -1 : 0.5f;
		public readonly bool Mirror => Metal >= 1 && Rough <= 0 && Coat <= 0 && RoughMap < 0;
		public readonly bool Shines => Kind < Glow && Through < 1 && (F90 > 0 || Metal > 0 || Coat > 0 || RoughMap >= 0) && !Mirror || Kind == Glass && !Clear && Rough > 0;

		internal static RtMaterial From(Material m) {
			var c = m.RayColor ?? m.Color; var e = m.RayEmissive ?? m.Emissive;
			bool old = m.RayKind >= 0;
			var s = new RtMaterial {
				R = c[0], G = c[1], B = c[2], ER = e[0], EG = e[1], EB = e[2], Old = old,
				Rough = (float)m.Rough, Metal = (float)m.Metal, Ior = (float)m.Ior, F90 = (float)m.Specular, Coat = (float)m.Coat, CoatRough = (float)m.CoatRough,
				Map = m.Maps[0].Tex, NormalMap = m.Maps[1].Tex, RoughMap = m.Maps[2].Tex, GlowMap = m.Maps[3].Tex, Pattern = m.Pattern,
				NormalScale = (float)m.NormalScale, GreenDown = m.GreenDown, Solid = m.Alpha == 1, U = new(1, 0, 0, 0), V = new(0, 1, 0, 0),
			};
			double r = (m.Ior - 1) / (m.Ior + 1); r *= r;
			(s.F0R, s.F0G, s.F0B) = (F0(0), F0(1), F0(2));
			float F0(int i) => (float)(Math.Min(r * m.SpecularColor[i], 1) * m.Specular);
			if (m.Transmission > 0) s.Through = (float)(m.Transmission * (1 - m.Metal));
			else if (m.Opacity < 1 && (m.Blends || m.Alpha == 4)) { s.Through = (float)(1 - m.Opacity); s.Clear = true; }
			for (int i = 0; i < 4 && !s.Moves; i++) if (m.Maps[i].Tex >= 0 && m.Maps[i].Moves) { s.Moves = true; (s.U, s.V) = Material.Rows(m.Maps[i]); }
			s.Kind = m.Unlit ? Unlit : m.RayKind == Glow || !old && s.ER + s.EG + s.EB > 0 && s.R + s.G + s.B == 0 && s.Through == 0 ? Glow : s.Through > 0 ? Glass : Surface;
			return s;
		}

		/// <summary>Layout: raytrace.comp. slot: texture id to slot.</summary>
		internal readonly void Pack(Span<float> f, Func<int, int> slot) {
			f[0] = R; f[1] = G; f[2] = B; f[3] = Kind;
			f[4] = Rough; f[5] = Ior; f[6] = Through; f[7] = F90;
			f[8] = ER; f[9] = EG; f[10] = EB; f[11] = slot(GlowMap);
			f[12] = slot(Map); f[13] = slot(NormalMap); f[14] = Pattern + (Old ? 4 : 0) + (Clear ? 8 : 0); f[15] = slot(RoughMap);
			f[16] = F0R; f[17] = F0G; f[18] = F0B; f[19] = Coat;
			// 0 would lose the green direction
			float scale = NormalScale == 0 ? 1e-6f : NormalScale;
			f[20] = CoatRough; f[21] = 0; f[22] = GreenDown ? -scale : scale; f[23] = Metal;
			f[24] = U.X; f[25] = U.Y; f[26] = U.Z; f[27] = 0; f[28] = V.X; f[29] = V.Y; f[30] = V.Z; f[31] = 0;
		}

		/// <summary>What the material asks for and the tracers leave out.</summary>
		internal static string Missing(Material m) {
			var names = new List<string>();
			foreach (var (bit, name) in s_left) if ((m.Want & bit) != 0) names.Add(name);
			if (m.Maps[7].Tex >= 0) names.Add("specularMap");
			if (m.Maps[8].Tex >= 0 || m.Maps[9].Tex >= 0) names.Add("clearcoat maps");
			if (m.CodeId != 0) names.Add("code");
			MapUse? first = null;
			for (int i = 0; i < 4; i++) {
				var map = m.Maps[i];
				if (map.Tex < 0) continue;
				if (map.Uv != 0 && !names.Contains("uv 1")) names.Add("uv 1");
				var place = map with { Tex = 0, Uv = 0 };
				if (first is { } f && f != place && !names.Contains("a place per map")) names.Add("a place per map");
				first ??= place;
			}
			return string.Join(", ", names);
		}
		private static readonly (MatBits, string)[] s_left = { (MatBits.Detail, "detail maps"), (MatBits.Height, "heightMap"), (MatBits.Sheen, "sheen"), (MatBits.Aniso, "anisotropy"), (MatBits.Film, "iridescence") };
	}

	internal sealed partial class RtScene {
		/// <summary>The materials as the tracers read them; numbers of the scene.</summary>
		internal RtMaterial[] Surfaces = Array.Empty<RtMaterial>();
		private RtMaterial None = new() { Map = -1, NormalMap = -1, RoughMap = -1, GlowMap = -1, Old = true, Ior = 1.5f };
		internal ref RtMaterial SurfaceOf(int m) { if (m >= 0 && m < NumMat) return ref Surfaces[m]; return ref None; }

		/// <summary>A material has a clear coat / maps for roughness or glow / moved maps.</summary>
		internal bool HasCoat, HasMaps, HasMoves;
		private readonly HashSet<Material> _told = new();

		private bool ReadMaterials(List<Material> mats) {
			NumMat = mats.Count;
			if (Surfaces.Length < NumMat || Surfaces.Length > 2 * NumMat + 64) Surfaces = new RtMaterial[NumMat + NumMat / 2];
			bool nmaps = HasPatterns = HasGlass = HasRoughMetal = HasCoat = HasMaps = HasMoves = false;
			for (int i = 0; i < NumMat; i++) {
				var s = Surfaces[i] = RtMaterial.From(mats[i]);
				nmaps |= s.NormalMap >= 0; HasPatterns |= s.Pattern != 0; HasGlass |= s.Kind == RtMaterial.Glass;
				HasRoughMetal |= s.Shines; HasCoat |= s.Coat > 0; HasMaps |= s.RoughMap >= 0 || s.GlowMap >= 0; HasMoves |= s.Moves;
				if (!s.Old && !_told.Contains(mats[i]) && RtMaterial.Missing(mats[i]) is { Length: > 0 } left) {
					_told.Add(mats[i]);
					Trace.TraceInformation($"path tracer: material {mats[i].Name} is drawn without {left}");
				}
			}
			if (FillCompare(ref Mats, NumMat * MTL, f => { for (int i = 0; i < NumMat; i++) Surfaces[i].Pack(f.AsSpan(i * MTL, MTL), SlotOf); })) MatsChanged = true;
			return nmaps;
		}

		// ── parts of a mesh with materials of their own ──
		private const int Whole = -2;   // group of an object with one material; else the number of the material
		private static bool Parted(SceneObject o) => o.PartLooks != null && o.Mesh != null && o.Kind == 2;
		private static int PartCount(SceneObject o) => o.MeshParts?.Length ?? o.Mesh!.Parts.Length;
		private static int PartMaterial(SceneObject o, int i) {
			int part = o.MeshParts?[i] ?? i;
			return (uint)part < (uint)o.PartLooks!.Length && o.PartLooks[part] is { } m ? m.Id : o.Material;
		}
		private readonly SortedDictionary<int, List<int>> _groups = new();
		// shown parts by material
		private SortedDictionary<int, List<int>> Groups(SceneObject o) {
			_groups.Clear();
			for (int i = 0, n = PartCount(o); i < n; i++) {
				int m = PartMaterial(o, i);
				if (!_groups.TryGetValue(m, out var list)) _groups[m] = list = new();
				list.Add(i);
			}
			return _groups;
		}
		private static int PartTris(SceneObject o, int i) => o.Mesh!.Parts[o.MeshParts?[i] ?? i].Count / 3;
		// triangles of D that belong to the parts
		private static int[] TrisOf(SceneObject o, List<int> parts, int n) {
			var tris = new int[n]; int at = 0, first = 0, next = 0;
			for (int i = 0, all = PartCount(o); i < all; i++) {
				int c = PartTris(o, i);
				if (next < parts.Count && parts[next] == i) { next++; for (int k = 0; k < c; k++) tris[at++] = first + k; }
				first += c;
			}
			return tris;
		}
	}
}
