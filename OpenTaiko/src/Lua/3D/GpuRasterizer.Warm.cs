using System;
using System.Collections.Generic;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// uploads ahead of the first frame
	internal sealed partial class GpuRasterizer {
		private const long UPLOAD_BYTES = 6L << 20;   // per frame, shared with UploadApproaching
		private const int UPLOADS = 4;
		private long _warmBytes;       // sent since the last frame
		private long _warmLeft; private int _warmSlots;
		private int _warmFrame = int.MinValue;
		private bool _warming;
		private readonly List<int> _warmIds = new();
		private bool _countLate;
		internal void CountLate(bool on) => _countLate = on;
		// a texture or buffer that was not on the card before
		private void NewUpload() { if (_countLate) _counts.Late++; }

		// one step: what the last frame drew counts first
		internal void WarmItems(Lua3DScene s, List<Lua3DScene.WarmItem> items) {
			if (Gl == null || (!GraphicsInfo.ParallelCompile && _warm.Count > 0) || !items.Exists(i => !i.Done)) return;
			EnsureGL();
			End2D();
			_countLate = false;
			_warmLeft = UPLOAD_BYTES - (_frame != _warmFrame ? _last.RetainedBytes + _last.TextureBytes : 0);
			_warmSlots = UPLOADS;
			_warmFrame = _frame;
			_scene = s;
			_warming = true;
			var kept = _counts;
			var pass = GlPass.Begin(Gl); ForgetVao();
			try {
				Gl.ActiveTexture(TextureUnit.Texture0);
				if (_reads.Count > 0 || _readyImages.Count > 0) FinishReads(s);
				if (s._texLimit > 0) StepStreams(s);
				foreach (var item in items) if (!item.Done) item.Done = Send(s, item);
				if (_palette.Dirty) PaletteTex();
			} finally {
				_warming = false;
				pass.End(Gl); _countedProgram = 0;
				_warmBytes += _counts.RetainedBytes + _counts.TextureBytes - kept.RetainedBytes - kept.TextureBytes;
				_counts = kept;
			}
		}

		// the first item of a step always goes, a large one then goes alone
		private bool TakeUpload(long bytes) {
			if (_warmSlots == 0 || (bytes > _warmLeft && _warmSlots < UPLOADS)) return false;
			_warmLeft -= bytes;
			_warmSlots--;
			return true;
		}

		// true: nothing left to send
		private bool Send(Lua3DScene s, Lua3DScene.WarmItem item) {
			switch (item.Kind) {
				case Lua3DScene.WarmKind.Model:
					if (item.Textures == null) return false;   // still being read
					bool all = true;
					var looks = item.Looks;
					foreach (int id in item.Textures) {
						if (looks == null || !looks.Mapped.Contains(id) && !looks.Layers.Contains(id) || looks.Plain.Contains(id)) { if (!SolidUv(s, id, out _, out _, out _, out _)) all &= SendTexture(s, id); }
						if (looks?.Mapped.Contains(id) == true) all &= SendImage(s, id, true);
					}
					if (looks != null) foreach (var made in looks.Made) all &= SendLayers(s, made.Look);
					if (item.Bind is { } bind) {
						if (!SendMeshBuffer(bind)) return false;
						_meshes[bind].Keep = true;
					}
					return all;
				case Lua3DScene.WarmKind.Texture: return SendTexture(s, item.Id);
				case Lua3DScene.WarmKind.Mesh: return SendMeshItem(s, item.Mesh!, item.Id);
				case Lua3DScene.WarmKind.Bake:
					var bake = item.Bake!;
					if (bake.Stage is not (BakeStage.Ready or BakeStage.Failed) && s._bakes.Contains(bake)) StepBakes(s); else return true;
					return bake.Stage is BakeStage.Ready or BakeStage.Failed;
				default: return !s._objects.TryGetValue(item.Id, out var o) || SendObject(s, o);
			}
		}

		// with its normal map
		private bool SendTexture(Lua3DScene s, int id) =>
			SendImage(s, id, false) & (!s._tex.TryGetValue(id, out var e) || SendImage(s, e.Normal, false));

		// map: the copy materials read
		private bool SendImage(Lua3DScene s, int id, bool map) {
			if (_views.ContainsKey(id) || !s._tex.TryGetValue(id, out var e)) return true;
			if ((map && !e.Data ? _glTex.Srgb : _glTex).TryGetValue(id, out var t) && t.Rev == e.Rev) return true;
			if (Streaming(s, id)) { if (map) MapFor(s, id, out _); else TexFor(s, id); return true; }   // the small copy, the rest by size on screen
			if (_reads.Exists(r => r.Entry == e) || !TakeUpload(ImageBytes(e))) return false;
			return (map ? MapFor(s, id, out _) : TexFor(s, id)) != 0 || !WillRead(s, e);
		}
		private bool SendSprite(Lua3DScene s, int id) {
			if (!s._sprites.TryGetValue(id, out var e)) return true;
			bool normal = SendImage(s, e.Normal, false);
			if (_glSprite.TryGetValue(id, out var t) && t.Rev == e.Rev) return normal;
			if (_reads.Exists(r => r.Entry == e) || !TakeUpload(ImageBytes(e))) return false;
			return (SpriteFor(s, id) != 0 || !WillRead(s, e)) && normal;
		}
		private static long ImageBytes(TexEntry e) =>
			e.Blocks?.Data.LongLength ?? (e.Fmt == 2 ? 2 : 1) * (4L * e.W * e.H + (e.Filter >= 2 ? MipBytes(e.W, e.H, 32) : 0));
		// a worker still brings it, or takes it when one is free
		private bool WillRead(Lua3DScene s, TexEntry e) => _reads.Exists(r => r.Entry == e)
			|| (_reads.Count >= 2 && s._streamImages && e.GpuOnly && e.Reloadable && !e.Dormant && e.FailedCover != s._imageCover);

		private bool SendMeshItem(Lua3DScene s, MeshGeometry g, int texture) {
			if (g.Parts.Length == 0 || (g.Packed == null && g.Restore == null && !_meshes.ContainsKey(g))) return true;   // no vertices yet
			bool sent = SendMeshBuffer(g);
			if (sent) _meshes[g].Keep = true;
			return (Array.TrueForAll(g.Parts, p => p.Solid) || SendTexture(s, texture)) && sent;
		}
		private bool SendMeshBuffer(MeshGeometry g) {
			if (_meshes.TryGetValue(g, out var m) && m.Version == g.Version) return true;
			if (!TakeUpload((long)g.Vertices * VertexPack.Bytes + (g.Index16?.LongLength * 2 ?? 0) + (g.Index32?.LongLength * 4 ?? 0))) return false;
			EnsureMesh(g);
			return true;
		}

		private bool SendObject(Lua3DScene s, SceneObject o) {
			if (o.N <= 0) return true;
			bool all = true;
			if (o.Kind is 3 or 4) {
				int stride = o.Kind == 3 ? PrimLayout.SpriteStride : PrimLayout.SpriteQuadStride, at = o.Kind == 3 ? PrimLayout.SpriteId : PrimLayout.SpriteQuadId;
				var d = o.D; _warmIds.Clear();
				for (int i = 0; i < o.N; i++) if ((int)d[i * stride + at] is var id && !_warmIds.Contains(id)) _warmIds.Add(id);
				foreach (int id in _warmIds) all &= SendSprite(s, id);
				return all;
			}
			if (o.Kind < 0) return true;
			if (o.Ground != null) return SendGround(s, o);
			_warmIds.Clear();
			if (StaticMerged(o)) {
				// every changed bucket of the scene at once
				if (!_mergeCache.TryGetValue(o, out var em) || em.Version != o.GeomVersion || s._geomRevision != _mergeRevSeen) {
					if (!TakeUpload(1L << 40)) return false;
					UseVao(_vao);
					UpdateMerged(s);
				}
				TexIds(o, _warmIds);
			} else {
				if (o.TerrainMaps && s._terrainCells && _warm.Count > 0) return false;   // its layout needs the program
				if (!_cache.TryGetValue(o, out var c) || c.Version != o.GeomVersion || !FoldsHold(o, c)) {
					if (o.Mesh is { } g ? !(CanSkin(o) ? SendSkinBuffers(s, g) : SendMeshBuffer(g)) : !TakeUpload((o.Kind is 0 or 1 ? 6L : 3L) * o.N * STRIDE * sizeof(float))) return false;
					c = EnsureObj(o);
				}
				foreach (var b in c.Batches) if (!b.Pal && !b.Plain && LookOf(o, b) == null && !_warmIds.Contains(b.TexId)) _warmIds.Add(b.TexId);
			}
			if (o.SplatSprite >= 0) {
				all &= SendSprite(s, o.SplatSprite);
				_warmIds.AddRange(new[] { o.LayerTex1, o.LayerTex2, o.LayerTex3, o.LayerTex4, o.TerrNormalTex, o.TerrTintTex });
			}
			if (o.SurfaceTex2 >= 0) _warmIds.Add(o.SurfaceTex2);
			foreach (int id in _warmIds) all &= SendTexture(s, id);
			if (!o.HasLook) return all;
			foreach (bool colours in new[] { false, true }) {
				_warmIds.Clear();
				MaterialMaps(o, _warmIds, colours);
				foreach (int id in _warmIds) all &= SendImage(s, id, colours);
			}
			foreach (var b in EnsureObj(o).Batches) if (LookOf(o, b) is { } m) all &= SendLayers(s, m);
			return all;
		}
		// texture ids of the maps of the object's materials, as BindLook reads them
		private void MaterialMaps(SceneObject o, List<int> ids, bool colours) {
			void Add(int id) { if (!ids.Contains(id)) ids.Add(id); }
			foreach (var b in EnsureObj(o).Batches) {
				if (LookOf(o, b) is not { } m) continue;
				if (!colours) { for (int i = 1; i <= 2; i++) if (m.MapOn(i)) Add(m.Maps[i].Tex); continue; }
				if (!b.Pal && !b.Plain) Add(m.MapOn(0) ? m.Maps[0].Tex : b.TexId);
				if (m.MapOn(3)) Add(m.Maps[3].Tex);
			}
		}
		// reflection table and layer array of a material. False while one is missing
		private bool SendLayers(Lua3DScene s, Material m) {
			if (!SendPictures(s, out bool area)) return false;
			if ((_reflectionLut == 0 || area && _lutLayers < 2) && LookKey(m, 0, 0, false, s._useLights).Has(MatBits.Spec)) {
				if (!TakeUpload(8 * ReflectionTable.SIZE * ReflectionTable.SIZE)) return false;
				ReflectionLut(area);
			}
			long bytes = 0;
			foreach (int i in MaterialKeys.LayerMaps)
				if (m.MapOn(i) && s._tex.TryGetValue(m.Maps[i].Tex, out var e)) bytes += 4L * e.W * e.H;
			if (bytes == 0) return true;
			var d = DataFor(m);
			if (d.MapRev == m.MapRev && d.TexRev == s._texRevision) return true;
			if (d.Layers == null && !TakeUpload(bytes + bytes / 3)) return false;
			Gl.ActiveTexture(TextureUnit.Texture0);
			LayersFor(s, m, d);
			return true;
		}
	}
}
