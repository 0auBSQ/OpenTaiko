using System;
using System.Collections.Generic;
using NLua;

namespace OpenTaiko {
	// meshes of an object by its size in the picture
	internal sealed class LodSet {
		private const double BAND = 0.1;     // fade from 10 % below to 10 % above a size
		internal readonly SceneMesh[] Meshes;
		internal readonly double[] Sizes;    // smallest share of the picture height, falling
		internal readonly CopySlot?[] Slots;
		internal int Shown;                  // level the object's own mesh is at
		private readonly SceneObject _box = new();
		private int _version = int.MinValue;

		internal LodSet(SceneMesh[] meshes, double[] sizes) { Meshes = meshes; Sizes = sizes; Slots = new CopySlot?[meshes.Length]; }

		/// <summary>Diameter of the first level over the picture height.</summary>
		internal double Share(Lua3DScene s, SceneObject o) {
			var g = Meshes[0].Geometry;
			if (_version != g.Version) {
				_version = g.Version;
				g.Box(_box, out _box.MinX, out _box.MinY, out _box.MinZ, out _box.MaxX, out _box.MaxY, out _box.MaxZ);
				_box.SetSphere();
			}
			var b = o.BoundsSet ? o : _box;
			GpuRasterizer.XfPt(o.Transform, b.CenX, b.CenY, b.CenZ, out double x, out double y, out double z);
			double size = 2 * b.Radius * (o.Transform == null ? 1 : SceneObject.MaxStretch(o.Transform)) * s._scale / s._h;
			if (s._orthoHeight > 0) return size;
			x -= s._camX; y -= s._camY; z -= s._camZ;
			return size / Math.Max(Math.Sqrt(x * x + y * y + z * z), s._near);
		}
		/// <summary>The level for a size, -1 none.</summary>
		internal int At(double share) {
			for (int i = 0; i < Sizes.Length; i++) if (Sizes[i] <= 0 || share >= Sizes[i]) return i;
			return -1;
		}
		/// <summary>Level a, and near a size the level b behind it (-1 none). fade: share of the pixels a keeps, 0 = all of them.</summary>
		internal static void Choose(double[] sizes, double share, out int a, out float fade, out int b) {
			a = b = -1; fade = 0;
			for (int i = 0; i < sizes.Length; i++) {
				double low = sizes[i] * (1 - BAND), high = sizes[i] * (1 + BAND);
				if (sizes[i] <= 0 || share >= high) { a = i; return; }
				if (share <= low) continue;
				a = i; b = i + 1 < sizes.Length ? i + 1 : -1;
				fade = Math.Clamp((float)((share - low) / (high - low)), 0.001f, 0.999f);
				return;
			}
		}
		/// <summary>The last level with triangles of its own, from a level on.</summary>
		internal int Solid(int level) { while (level > 0 && Meshes[level].Card != null) level--; return level; }
		/// <summary>The level in front of an impostor without pictures yet.</summary>
		internal void Wait(ref int a, ref float fade, ref int b) {
			if (b >= 0 && Meshes[b].Card is { ready: false }) { b = -1; fade = 0; }
			while (a > 0 && Meshes[a].Card is { ready: false }) { a--; b = -1; fade = 0; }
		}
		/// <summary>The levels whose mesh is still there, null without any.</summary>
		internal LodSet? Without(MeshGeometry gone) {
			var meshes = new List<SceneMesh>(); var sizes = new List<double>();
			for (int i = 0; i < Meshes.Length; i++) if (Meshes[i].Geometry != gone) { meshes.Add(Meshes[i]); sizes.Add(Sizes[i]); }
			return meshes.Count == Meshes.Length ? this : meshes.Count == 0 ? null : new LodSet(meshes.ToArray(), sizes.ToArray());
		}
	}

	public partial class Lua3DScene {
		/// <summary>Meshes of an object by its size in the picture: mesh, size, mesh, size and so on, the finest first. A mesh
		/// shows from its size on (share of the picture height). An impostor may follow a mesh. Last size 0: the last mesh always shows. nil: keeps its mesh.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public void ObjSetLods(int id, object? lods) {
			if (lods == null) { if (Obj(id) is { } old) old.Lods = null; return; }
			if (lods is not LuaTable list) throw new ArgumentException("ObjSetLods: list of meshes and sizes expected");
			var meshes = new List<SceneMesh>(); var sizes = new List<double>();
			for (int i = 1; list[i] is { } item; i += 2) {
				if (item is Impostor far) {
					if (meshes.Count == 0) throw new ArgumentException("ObjSetLods: an impostor needs a mesh in front of it");
					far.CheckOwner(this); item = far.Card;
				}
				if (item is not SceneMesh mesh) throw new ArgumentException($"ObjSetLods: entry {i} is not a mesh");
				mesh.CheckOwner(this);
				if (!IsNumber(list[i + 1], out double size) || size < 0 || double.IsInfinity(size)) throw new ArgumentException($"ObjSetLods: entry {i + 1} is not a size");
				if (sizes.Count > 0 && size >= sizes[^1]) throw new ArgumentException($"ObjSetLods: size {size} is not smaller than the one before");
				meshes.Add(mesh); sizes.Add(size);
			}
			if (meshes.Count == 0) throw new ArgumentException("ObjSetLods: no mesh");
			SetLods(id, new LodSet(meshes.ToArray(), sizes.ToArray()));
		}
		internal void SetLods(int id, LodSet lods) {
			var o = Obj(id); if (o == null) return;
			foreach (var mesh in lods.Meshes) if (mesh.Textures[0] == WHITE_TEX) NeedWhite();
			ObjSetMesh(id, lods.Meshes[0]);
			o.Lods = lods;
		}
		// one mesh at a time, where copies are drawn alone
		internal void ShowLod(SceneObject o, int level) {
			var l = o.Lods!;
			level = l.Solid(level);
			if (level < 0 || l.Shown == level && o.Mesh == l.Meshes[level].Geometry) return;
			l.Shown = level;
			o.SetMesh(l.Meshes[level].Geometry, l.Meshes[level].Textures);
			Touch(o); RtEdit();
		}
	}
}
