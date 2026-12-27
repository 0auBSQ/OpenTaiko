using System;
using System.Collections.Generic;

namespace OpenTaiko {
	// terrain with layers and levels of detail
	public partial class Lua3DScene {
		internal readonly List<SceneObject> _grounds = new();
		private Material? _groundLook;

		/// <summary>An object with a height map and up to 8 layers. The values are a table, an unknown key is an error.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public int CreateTerrain(object? values) {
			var ground = new Ground();
			ground.Apply("CreateTerrain", Material.Values("CreateTerrain", values), out _, out var look, out var physics);
			look?.CheckOwner(this);
			if (_disposedValue) return 0;
			int id = NewObject();
			var o = _objects[id];
			o.Ground = ground; o.Kind = 0;
			_grounds.Add(o);
			PlaceGround(o);
			ObjSetMaterial(id, look);
			if (physics != null) ground.AddTo(physics);
			return id;
		}
		/// <summary>Changes the given values of a terrain, the others stay.</summary>
		public void SetTerrain(int id, object? values) {
			if (Obj(id) is not { } o) return;
			if (o.Ground is not { } ground) throw new ArgumentException($"SetTerrain: object {id} is no terrain of CreateTerrain");
			var given = Material.Values("SetTerrain", values);
			ground.Apply("SetTerrain", given, out bool hasLook, out var look, out var physics);
			if (hasLook) { look?.CheckOwner(this); ObjSetMaterial(id, look); }
			PlaceGround(o);
			if (physics != null) ground.AddTo(physics);
		}
		/// <summary>Height of a terrain at a place of the world, nil beside it.</summary>
		public double? TerrainHeight(int id, double x, double z) {
			if (!_objects.TryGetValue(id, out var o) || o.Ground is not { } ground) return null;
			if (o.Transform is not { } t) return ground.HeightAt(x, z);
			// a tilted one is searched along the vertical
			bool level = t[1] == 0 && t[4] == 0 && t[6] == 0 && t[9] == 0;
			double y = t[7];
			for (int i = level ? 1 : 12; i > 0; i--) {
				if (!o.ToLocal(x, y, z, out double lx, out _, out double lz) || ground.HeightAt(lx, lz) is not { } h) return null;
				y = t[4] * lx + t[5] * h + t[6] * lz + t[7];
			}
			return y;
		}

		private void PlaceGround(SceneObject o) {
			var g = o.Ground!;
			o.N = g.CoarseCount;
			o.Data = Array.Empty<double>();
			o.ReloadGeometry = () => { o.Data = g.Coarse(); o.ReloadGeometry = null; };   // for the other renderers
			o.GeomVersion++; _lookRevision++;
			if (!o.BoundsSet) {
				(o.MinX, o.MinY, o.MinZ, o.MaxX, o.MaxY, o.MaxZ) = (0, g.Low, 0, g.SizeX, g.High, g.SizeZ);
				o.HasBounds = true;
				o.SetSphere();
			}
			RtEdit();
		}
		// one material for every terrain without its own
		internal void GiveGroundLook(SceneObject o) {
			if (o.Look != null) return;
			if (_groundLook == null || !_looks.Contains(_groundLook)) {
				var m = NewLook();
				m.Apply("CreateMaterial", new Dictionary<string, object?>(), true);
				_groundLook = Keep(m);
			}
			SetLook(o, o.Id, _groundLook, null);
		}
		/// <summary>The terrains that are left.</summary>
		internal List<SceneObject> Grounds() {
			for (int i = _grounds.Count - 1; i >= 0; i--)
				if (_grounds[i].Ground == null || !_objects.TryGetValue(_grounds[i].Id, out var o) || o != _grounds[i]) _grounds.RemoveAt(i);
			return _grounds;
		}
	}
}
