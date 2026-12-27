using System;
using System.Collections.Generic;

namespace OpenTaiko {
	// plants of CreateScatter
	public partial class Lua3DScene {
		internal readonly List<Scatter> _scatters = new();

		/// <summary>Many plants of one kind: on a list of points, or spread over an area by a seed.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public Scatter CreateScatter(object? values) {
			var s = new Scatter(this);
			s.Apply("CreateScatter", Scatter.Given("CreateScatter", values));
			if (!_disposedValue) _scatters.Add(s);
			return s;
		}
		internal void DropScatter(Scatter s) {
			if (_scatters.Remove(s)) _gpuRasterizer?.DropPlants(s);
		}
		private void ClearScatters() { foreach (var s in _scatters.ToArray()) s.Dispose(); }

		// a mesh got new vertices or is gone
		private void PlantMeshChanged(MeshGeometry geometry, bool empty) {
			foreach (var card in _impostors) {
				if (card.Stand.Mesh != geometry) continue;
				if (empty) card.Stand.SetMesh(null, null);   // the pictures stay
				else { card.Stand.MeshChanged(); if (!card.ready && card.Measure()) card.Rev++; }
			}
			foreach (var s in _scatters) {
				bool any = false;
				foreach (var l in s.Levels) {
					if (l.Stand.Mesh != geometry) continue;
					any = true;
					if (empty) l.Stand.SetMesh(null, null); else l.Stand.MeshChanged();
				}
				if (any) s.Measure();
			}
		}
		private void PlantLookGone(Material look) {
			if (_disposedValue) return;
			void Free(SceneObject o) {
				if (o.Look == look) o.Look = PlainLook();
				if (o.FileLooks != null && Array.IndexOf(o.FileLooks, look) >= 0) o.FileLooks = Array.ConvertAll(o.FileLooks, m => m == look ? PlainLook() : m);
			}
			foreach (var card in _impostors) Free(card.Stand);
			foreach (var s in _scatters) { s.LookGone(look); foreach (var l in s.Levels) Free(l.Stand); }
		}
	}
}
