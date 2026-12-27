using System;
using System.Collections.Generic;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	internal sealed partial class GpuRasterizer {
		// chains of visible instances in submission order
		internal sealed class PropGroups {
			internal const int Peers = 24;
			private readonly record struct Key(GltfModel? Model, int N, int Tag, bool Mirror, bool Smooth, bool Normals, bool Lit, int PostMask, MeshGeometry? Mesh = null, int[]? Parts = null, int[]? Textures = null, bool Flip = false);
			private readonly Dictionary<Key, (int head, int count)> _heads = new();
			internal (int next, bool joined)[] Links = Array.Empty<(int, bool)>();
			internal readonly float[] Models = new float[16 * Peers], Normals = new float[9 * Peers];

			internal void Gather(List<SceneObject> visible, Lua3DScene? s = null) {
				if (Links.Length < visible.Count) Array.Resize(ref Links, visible.Count * 2);
				for (int i = visible.Count - 1; i >= 0; i--) {
					Links[i] = (-1, false);
					var o = visible[i];
					if (o.Transform == null || o.Kind != 2 || o.N <= 0 || o.Pass != 0 || o.A != 255
						|| (!o.UsesMesh && (o.Pose is not { Anim: -1, Route: null, Model: GltfModel } p || p.Version != o.GeomVersion))
						|| o.Overlay || o.AfterOpaque || o.StyleAnchor >= 0 || o.ScreenTex || o.SplatSprite >= 0 || o.HasNormal
						|| o.TintR != 1 || o.TintG != 1 || o.TintB != 1 || o.EmR != 0 || o.EmG != 0 || o.EmB != 0
						|| o.FlatR >= 0 || o.DepthBias != 0 || o.UvDu != 0 || o.UvDv != 0 || o.UvWarp != 0
						|| s != null && ProbeLight.Of(s, o) != null) continue;
					var key = o.UsesMesh
						? new Key(null, o.N, o.Tag, o.MeshMirror, o.MeshShade, o.VnOn, o.Lit, o.PostMask, o.Mesh, o.MeshParts, o.MeshTex, o.Mesh is { } mesh && Array.Exists(mesh.Parts, p => p.Cull) && Mirrors(o.Transform))
						: new Key((GltfModel)o.Pose!.Model!, o.N, o.Tag, o.Pose.Mirror, o.Pose.Smooth, o.VnOn, o.Lit, o.PostMask);
					if (_heads.TryGetValue(key, out var chain) && chain.count <= Peers) {
						Links[chain.head].joined = true;
						Links[i].next = chain.head;
						_heads[key] = (i, chain.count + 1);
					} else _heads[key] = (i, 1);
				}
				_heads.Clear();
			}
		}

		// reject the whole pass on a cutout, stale upload or clip plane
		private bool SolidRoom(Lua3DScene s) {
			if (s._clipOn || s._rttPass || _mergeVis.Count != 0 || _lookObjs.Exists(o => o.PartLooks != null) || !EnsureSolids(s)) return false;
			var loc = _worldShadow ? _locSolidSh : _locSolid;
			bool instances = s._instanceProps && loc.PeerModel >= 0 && loc.PeerNormal >= 0;
			if (instances) (_propGroups ??= new PropGroups()).Gather(_opaque, s);
			for (int i = 0; i < _opaque.Count; i++) {
				var o = _opaque[i];
				if (o.Tag != 0 || (HasOpaque && o.AfterOpaque) || (instances && _propGroups!.Links[i].joined)) continue;
				if (o.SplatSprite >= 0 || !_cache.TryGetValue(o, out var c) || c.Version != o.GeomVersion || !FoldsHold(o, c)) return false;
				foreach (var b in c.Batches) {
					if (b.Pal || b.Plain) continue;
					if (b.Mode != 1 || _views.ContainsKey(b.TexId) || !s._tex.TryGetValue(b.TexId, out var entry)
						|| !_glTex.TryGetValue(b.TexId, out var tex) || tex.Rev != entry.Rev || !tex.Opaque) return false;
				}
			}
			return true;
		}

		private static double ShadeYaw(SceneObject o) => o.UsesMesh ? o.MeshShade ? o.ShadeYaw : 0 : o.Pose!.Yaw;
		// the shade in the buffer is for the first copy's turn: another turn gets its light in the matrix's unused last row
		private static void Turn(Span<float> model, double yaw) {
			ModelPlacement.Light(yaw, out double x, out double y, out double z);
			model[3] = (float)x; model[7] = (float)y; model[11] = (float)z; model[15] = 0;
		}

		private PropGroups? _propGroups;
		private void DrawProps(Lua3DScene s, int litScene, bool opaquePost) {
			var g = _propGroups ??= new PropGroups();
			if (!_worldSolid) g.Gather(_opaque, s);
			for (int i = 0; i < _opaque.Count; i++) {
				var o = _opaque[i];
				if (g.Links[i].joined || (opaquePost && o.AfterOpaque) || (_worldRoom && o.Tag != 0)) continue;
				int peers = 0;
				for (int j = g.Links[i].next; j >= 0; j = g.Links[j].next) {
					var t = _opaque[j].Transform!;
					ModelMatrix(t).CopyTo(g.Models, peers * 16);
					if (ShadeYaw(_opaque[j]) != ShadeYaw(o)) Turn(g.Models.AsSpan(peers * 16), ShadeYaw(_opaque[j]));
					NormalMatrix(t, _nmtx).CopyTo(g.Normals, peers * 9);
					peers++;
				}
				if (peers > 0) {
					UniformMatrix4(_uPeerModel, (uint)peers, false, (ReadOnlySpan<float>)g.Models);
					UniformMatrix3(_uPeerNormal, (uint)peers, false, (ReadOnlySpan<float>)g.Normals);
					_counts.PropPeers += peers;
				}
				DrawObj(s, o, litScene, mark: opaquePost && o.A == 255, instances: peers + 1);
			}
		}

		private void DrawPropBatch(int start, int count, int instances, MeshCache? mesh = null) {
			if (mesh != null) { MeshTriangles(ref _counts.Models, mesh, start, count, instances); return; }
			if (instances == 1) { Triangles(ref _counts.Models, start, count); return; }
			CountDraw(ref _counts.Models, count * instances);
			Gl.DrawArraysInstanced(PrimitiveType.Triangles, start, (uint)count, (uint)instances);
		}
	}
}
