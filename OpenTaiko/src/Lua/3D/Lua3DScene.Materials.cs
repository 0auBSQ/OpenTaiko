using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace OpenTaiko {
	// materials of the scene
	public partial class Lua3DScene {
		// same numbers as _materials, null for NewMaterial
		internal readonly List<Material?> _looks = new();
		internal int _liveLooks;
		internal int _lookRevision;   // features or maps changed
		private (int, int, int) _lookStamp;

		private const int MAP_FIRST = 0x40000000;   // texture ids of material files
		private readonly Dictionary<MapFile, int> _mapIds = new();
		private int _mapNext = MAP_FIRST;

		/// <summary>A material from a table of values. An unknown key or a wrong value is an error.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public Material CreateMaterial(object? values) {
			var given = Material.Values("CreateMaterial", values);
			var m = NewLook();
			m.Apply("CreateMaterial", given, true);
			return Keep(m);
		}

		/// <summary>A material from a JSON file of the stage. nil with a log line when the file is missing.</summary>
		public Material? LoadMaterial(string path) {
			var m = NewLook();
			return ReadLook(m, path ?? "", false) ? Keep(m) : null;
		}

		/// <summary>Reads the file of a material and its pictures again. False when the file is missing.</summary>
		public bool ReloadMaterial(Material material) {
			if (material == null) throw new ArgumentException("ReloadMaterial: a material expected, got nil");
			if (material.Id < 0) return false;
			if (material.Scene != this) throw new ArgumentException("ReloadMaterial: this material belongs to another scene");
			return ReadLook(material, material.File ?? throw new ArgumentException($"ReloadMaterial: material {material.Name} was not loaded from a file"), true);
		}

		private Material NewLook() => new(this, _disposedValue ? -1 : _materials.Count);
		private Material Keep(Material m) {
			if (m.Id < 0) return m;
			_materials.Add(m); _looks.Add(m);
			_liveLooks++; _lookRevision++;
			m.Changed += LookChanged;
			RtEdit();
			return m;
		}

		private bool ReadLook(Material m, string path, bool again) {
			var read = new HashSet<int>();
			int Texture(MapFile map) {
				if (!_mapIds.TryGetValue(map, out int id)) _mapIds[map] = id = _mapNext++;
				else if (!again && _tex.ContainsKey(id)) return id;
				if (!read.Add(id)) return id;
				string error;
				try { error = ReadTexture(id, StageFiles.Any(_dir, map.Path), new TextureOptions(map)); }
				catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { error = e.Message; }
				if (error != "") Trace.TraceWarning($"LoadMaterial {path}: {map.Path}: {error}");
				return id;
			}
			string? Code(string file) => StageFiles.Text(_dir, file);
			if (_disposedValue) return false;
			try { return MaterialFile.Load(m, StageFiles.Any(_dir, path), path, Texture, Code); }
			catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				Trace.TraceError($"LoadMaterial {path}: {e.Message}");
				return false;
			} finally { FreeMaps(m); }
		}
		// pictures of material files no material shows any more. also: one that is not in the list yet
		private void FreeMaps(Material? also = null) {
			if (_mapIds.Count == 0 || _disposedValue) return;
			var used = new HashSet<int>();
			foreach (var m in _looks) if (m != null) foreach (var map in m.Maps) used.Add(map.Tex);
			if (also != null) foreach (var map in also.Maps) used.Add(map.Tex);
			foreach (var (map, id) in _mapIds) {
				if (used.Contains(id)) continue;
				_mapIds.Remove(map);
				if (_tex.ContainsKey(id)) UnregisterTexture(id);
			}
		}

		private void LookChanged(Material m, MatChange change) {
			if ((change & MatChange.Disposed) != 0) { DropLook(m); return; }
			if ((change & (MatChange.Bits | MatChange.Maps | MatChange.Code)) != 0) _lookRevision++;
			if ((change & MatChange.Traced) != 0) RtEdit();
		}
		private void DropLook(Material m) {
			int at = _looks.IndexOf(m);
			if (at < 0) return;
			_looks[at] = null; _materials[at] = OldLook(at);
			_liveLooks--; _lookRevision++;
			foreach (var o in _objects.Values) {
				bool was = o.MergeCandidate; int geom = o.GeomVersion;
				if (o.Look == m || o.PartLooks != null) Touch(o);   // displacement widens the bounds
				if (o.Look == m) { o.Look = null; o.Material = -1; }
				if (o.PartLooks != null) {
					for (int i = 0; i < o.PartLooks.Length; i++) if (o.PartLooks[i] == m) o.PartLooks[i] = null;
					if (!Array.Exists(o.PartLooks, x => x != null)) { o.PartLooks = null; o.GeomVersion++; }
				}
				KeepSpot(o, geom);
				MergeFlip(o, was);
			}
			PlantLookGone(m);
			_gpuRasterizer?.DropLook(m);
			FreeMaps();
			RtEdit();
		}
		private void ClearLooks() {
			foreach (var m in _looks.ToArray()) m?.Dispose();
			_looks.Clear(); _oldMaterials.Clear();
		}

		// ── objects ──
		/// <summary>Give an object a material: a number or what CreateMaterial returned. -1 or nil: none, or what its model file has.</summary>
		public void ObjSetMaterial(int id, int matId) {
			var o = Obj(id); if (o == null) return;
			SetLook(o, id, LookAt(matId), null);
			if (o.Material != matId) _rtRevision++;
			o.Material = matId;
		}
		public void ObjSetMaterial(int id, Material? material) {
			var o = Obj(id); if (o == null) return;
			SetLook(o, id, material, null);
			int matId = material?.Id ?? -1;
			if (o.Material != matId) _rtRevision++;
			o.Material = matId;
		}
		/// <summary>The same for one part of a mesh, counted from 0.</summary>
		public void ObjSetMaterial(int id, int matId, int part) { if (Obj(id) is { } o) SetLook(o, id, LookAt(matId), part); }
		public void ObjSetMaterial(int id, Material? material, int part) { if (Obj(id) is { } o) SetLook(o, id, material, part); }
		private Material? LookAt(int id) => (uint)id < (uint)_looks.Count ? _looks[id] : null;

		private void SetLook(SceneObject o, int id, Material? m, int? part) {
			if (m != null) {
				m.CheckOwner(this);
				if (o.OwnShader) throw new ArgumentException($"ObjSetMaterial: object {id} is drawn by its own shader");
			}
			bool was = o.MergeCandidate; int geom = o.GeomVersion;
			if (part is { } p) {
				int parts = o.Mesh?.Parts.Length ?? 0;
				if ((uint)p >= (uint)parts) throw new ArgumentException($"ObjSetMaterial: object {id} has no part {p}");
				if (m == null && o.PartLooks == null) return;
				if (o.PartLooks == null || o.PartLooks.Length < parts) { Array.Resize(ref o.PartLooks, parts); o.GeomVersion++; }
				if (o.PartLooks[p] != m) RtEdit();
				o.PartLooks[p] = m;
				if (!Array.Exists(o.PartLooks, x => x != null)) { o.PartLooks = null; o.GeomVersion++; }
			} else {
				if (o.PartLooks != null) { o.PartLooks = null; o.GeomVersion++; RtEdit(); }
				o.Look = m;
			}
			KeepSpot(o, geom);
			MergeFlip(o, was);
		}

		/// <summary>One value of the material's params for this object alone: 1 to 4 numbers, or a table of them. None: back to the material's.</summary>
		public void ObjSetParam(int id, string name, object? x = null, object? y = null, object? z = null, object? w = null) {
			var o = Obj(id); if (o == null) return;
			object? given = x is NLua.LuaTable ? Material.Plain(x) : new[] { x, y, z, w }.TakeWhile(v => v != null).ToArray();
			double[] numbers;
			try { numbers = given is object?[] { Length: 0 } ? Array.Empty<double>() : Material.Numbers(name ?? "nil", given, 1, 4, "1 to 4 numbers"); }
			catch (MaterialError e) { throw new ArgumentException("ObjSetParam: " + e.Message); }
			var looks = (o.PartLooks ?? Array.Empty<Material?>()).Append(o.Look).OfType<Material>().Distinct().ToList();
			if (looks.Count == 0) throw new ArgumentException($"ObjSetParam: object {id} has no material");
			float[]? value = null;
			foreach (var m in looks.Exists(m => m.Params.ContainsKey(name!)) ? looks.Where(m => m.Params.ContainsKey(name!)) : looks) value = m.ObjectParam(id, name!, numbers);
			if (value == null) {
				if (o.Params?.Remove(name!) != true) return;
				if (o.Params.Count == 0) o.Params = null;
			} else {
				o.Params ??= new();
				if (o.Params.TryGetValue(name!, out var old) && old.AsSpan().SequenceEqual(value)) return;
				o.Params[name!] = value;
			}
			o.ParamRev++;
		}

		/// <summary>Text of a file of the stage folder, for SetCode and the shader calls. nil with a log line when it is missing.</summary>
		public string? LoadShaderFile(string path) {
			string? text = null;
			try { text = StageFiles.Text(_dir, path); }
			catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Trace.TraceError($"LoadShaderFile {path}: {e.Message}"); return null; }
			if (text == null) Trace.TraceError($"LoadShaderFile {path}: file not found");
			return text;
		}

		// ── maps ──
		/// <summary>Before a frame: maps whose texture came or went. views: revision of the live targets.</summary>
		internal void CheckLooks(int views, Func<int, bool>? isView = null) {
			if (_liveLooks == 0 || _lookStamp == (_texRevision, _lookRevision, views)) return;
			TexKind Kind(int id) => isView?.Invoke(id) == true ? TexKind.Unknown
				: !_tex.TryGetValue(id, out var e) || e.W <= 0 ? TexKind.Missing
				: e.Data ? TexKind.Data : e.Source != null ? TexKind.Color : TexKind.Unknown;
			foreach (var m in _looks) m?.CheckMaps(Kind);
			CheckMatte(Kind);
			foreach (var looks in _modelLooks.Values) foreach (var made in looks.Made) made.Look.CheckMaps(Kind);
			_lookStamp = (_texRevision, _lookRevision, views);
		}
	}
}
