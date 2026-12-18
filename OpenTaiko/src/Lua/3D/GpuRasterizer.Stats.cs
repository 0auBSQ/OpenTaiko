using System;
using System.Collections.Generic;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// What the last frame drew and uploaded, for a stage's performance readout.
	internal sealed partial class GpuRasterizer {
		// objects whose vertex buffer was rebuilt and uploaded since the last Render began, and their vertices
		private int _stUploads, _stUploadVerts;

		/// <summary>The last main pass: opaque objects drawn one by one, transparent objects, merged static buckets in view,
		/// particles, and the objects (and their vertices) re-uploaded this frame because their geometry changed.</summary>
		internal (int opaque, int transparent, int merged, int particles, int uploads, int uploadVerts) FrameStats
			=> (_opaque.Count, _trans.Count, _mergeVis.Count, _pN, _stUploads, _stUploadVerts);

		private struct DrawCount {
			public int Calls;
			public long Vertices;
			public void Add(int count) { Calls++; Vertices += count; }
			public readonly string Pair(string name) => $"{name}Draws={Calls} {name}Vertices={Vertices}";
		}
		private struct Counters {
			public DrawCount Merged, Terrain, Models, Sprites, Grass, Particles, Surfaces, Sky, Post, Reflections, Shadows, ShadowTerrain, ShadowSprites;
			public int PrepSprites, PrepMerged, PrepObjects, PrepQueue, PrepField, PrepShadow, Objects, Candidates;
			public int OpaqueUs, OpaquePostUs, FoliageUs, SpriteUs, TransparentUs;
			public int Room, RoomTagged, RoomSolids, SurfaceCompiles, HiddenSurfaces, DryTerrain, GrassLight, GrassTrim, LightCount, PropPeers, Programs, Binds, Compiles, Hits, Redraws, Repairs, Rects, RepairArea, StaticMaps;
			public int Groups, Rejected, Live, Submitted, Cells, Overflow, LightSlots, CellCm;
			public long RetainedBytes, StreamBytes, TextureBytes, CasterBytes;
		}
		private Counters _counts, _last;
		private uint _countedProgram;

		// reflection work accumulates until the next main pass
		private void CountDraw(ref DrawCount category, int count) {
			if (_scene!._rttPass) _counts.Reflections.Add(count);
			else category.Add(count);
		}
		private void Triangles(ref DrawCount category, int start, int count) {
			CountDraw(ref category, count);
			Gl.DrawArrays(PrimitiveType.Triangles, start, (uint)count);
		}
		private void BindTexture(uint tex) {
			_counts.Binds++;
			Gl.BindTexture(TextureTarget.Texture2D, tex);
		}
		private void UseProgram(uint program) {
			if (program != _countedProgram) { _counts.Programs++; _countedProgram = program; }
			Gl.UseProgram(program);
		}
		private unsafe void UploadBuffer<T>(BufferTargetARB target, ReadOnlySpan<T> data, BufferUsageARB usage) where T : unmanaged {
			long bytes = (long)data.Length * sizeof(T);
			if (usage == BufferUsageARB.StreamDraw) _counts.StreamBytes += bytes;
			else _counts.RetainedBytes += bytes;
			Gl.BufferData<T>(target, data, usage);
		}

		private int WorldTime(Lua3DScene s, ref long start) {
			if (s._profileSync) Gl.Finish();
			return PrepTime(ref start);
		}
		private static int PrepTime(ref long start) {
			long now = System.Diagnostics.Stopwatch.GetTimestamp();
			int us = (int)((now - start) * 1e6 / System.Diagnostics.Stopwatch.Frequency);
			start = now;
			return us;
		}

		internal string RenderCounters() {
			ref var c = ref _last;
			return $"{c.Merged.Pair("merged")} {c.Terrain.Pair("terrain")} {c.Models.Pair("model")} {c.Sprites.Pair("sprite")} "
				+ $"{c.Grass.Pair("grass")} {c.Particles.Pair("particle")} {c.Surfaces.Pair("surface")} {c.Sky.Pair("sky")} "
				+ $"{c.Post.Pair("post")} {c.Reflections.Pair("reflection")} {c.Shadows.Pair("shadow")} "
				+ $"{c.ShadowTerrain.Pair("shadowTerrain")} {c.ShadowSprites.Pair("shadowSprite")} "
				+ $"programChanges={c.Programs} textureBinds={c.Binds} programCompiles={c.Compiles} "
				+ $"uploadBytes={c.RetainedBytes + c.StreamBytes + c.TextureBytes} retainedBytes={c.RetainedBytes} streamBytes={c.StreamBytes} textureBytes={c.TextureBytes} casterBytes={c.CasterBytes} "
				+ $"shadowHits={c.Hits} shadowRedraws={c.Redraws} shadowRepairs={c.Repairs} staticMaps={c.StaticMaps} repairRects={c.Rects} repairTexels={c.RepairArea} "
				+ (c.Objects > 0 ? $"prepSpritesUs={c.PrepSprites} prepMergedUs={c.PrepMerged} prepObjectsUs={c.PrepObjects} prepQueueUs={c.PrepQueue} prepFieldUs={c.PrepField} prepShadowUs={c.PrepShadow} objects={c.Objects} candidates={c.Candidates} " : "")
				+ (c.OpaqueUs > 0 ? $"opaqueUs={c.OpaqueUs} opaquePostUs={c.OpaquePostUs} foliageUs={c.FoliageUs} spriteUs={c.SpriteUs} transparentUs={c.TransparentUs} " : "")
				+ $"passLights={c.LightCount} "
				+ (c.DryTerrain > 0 ? "dryTerrain=1 " : "")
				+ (c.HiddenSurfaces > 0 ? $"hiddenSurfaces={c.HiddenSurfaces} " : "")
				+ (c.SurfaceCompiles > 0 ? $"surfaceCompiles={c.SurfaceCompiles} " : "")
				+ (c.GrassTrim > 0 ? "grassTrim=1 " : "")
				+ (c.GrassLight > 0 ? "grassLight=1 " : "")
				+ (c.RoomSolids > 0 ? "roomSolids=1 " : "")
				+ (c.Room > 0 ? $"roomShader=1 roomTagged={c.RoomTagged} " : "")
				+ (c.PropPeers > 0 ? $"propPeers={c.PropPeers} " : "")
				+ (c.CellCm > 0 ? $"lightSlots={c.LightSlots} cellCm={c.CellCm} " : "")
				+ $"spriteGroups={c.Groups} rejectedGroups={c.Rejected} liveParticles={c.Live} submittedParticles={c.Submitted} lightCells={c.Cells} lightOverflows={c.Overflow}";
		}

		internal (long bytes, int count) TextureTotals() {
			long bytes = BaseBytes(_atlas);
			foreach (var e in _glTex.Values) bytes += BaseBytes(e);
			foreach (var e in _glSprite.Values) bytes += BaseBytes(e);
			foreach (var e in _spareTextures) bytes += BaseBytes(e);
			return (bytes, _glTex.Count + _glSprite.Count + _spareTextures.Count + (_atlas.Tex == 0 ? 0 : 1));
		}

		internal (long mips, long targets) ExtraStorage() {
			long mips = MipBytes(_atlas.W, _atlas.H, _atlas.Levels);
			foreach (var t in _glTex.Values) mips += Mips(t);
			foreach (var t in _glSprite.Values) mips += Mips(t);
			foreach (var t in _spareTextures) mips += Mips(t);
			// depth24 estimated at four bytes per pixel
			long targets = (_depthRb == 0 && _sceneDepth == 0 ? 0 : 4L * _fboW * _fboH) + (_fxaaTex == 0 ? 0 : 4L * _fxaaW * _fxaaH)
				+ 4L * _rttW * _rttH * (_rttColor.Count + _rttDepth.Count)
				+ 4L * SHADOW_SIZE * SHADOW_SIZE * ((_shadowTex == 0 ? 0 : 1) + (_shadowStaticTex == 0 ? 0 : 1));
			foreach (var t in _targets) targets += 4L * t.Width * t.Height;
			return (mips, targets);
		}

		internal IEnumerable<(string kind, int id, int w, int h, long bytes, long mips)> UploadedImages() {
			foreach (var (id, t) in _glTex) yield return ("texture", id, t.W, t.H, BaseBytes(t), Mips(t));
			foreach (var (id, t) in _glSprite) yield return ("sprite", id, t.W, t.H, BaseBytes(t), Mips(t));
			if (_atlas.Tex != 0) yield return ("atlas", _atlasKey.id, _atlas.W, _atlas.H, BaseBytes(_atlas), MipBytes(_atlas.W, _atlas.H, _atlas.Levels));
		}

		private long CompressedBytes() {
			long total = 0;
			foreach (var e in _glTex.Values) total += e.BlockTotal;
			return total;
		}

		internal string MemoryReport(bool totals = false) {
			long tex = 0, spr = (long)_atlas.W * _atlas.H * 4, vbo = 0, mrg = 0;
			foreach (var e in _glTex.Values) tex += BaseBytes(e);
			foreach (var e in _glSprite.Values) spr += (long)e.W * e.H * 4;
			foreach (var c in _cache.Values) vbo += (long)c.Bytes * (c.Ring == null ? 1 : RING);
			foreach (var c in _spriteCasters.Values) if (c.Vbo != 0) vbo += (long)c.Vertices.Count * sizeof(float);
			foreach (var m in _merge.Values) mrg += m.Bytes;
			var inv = System.Globalization.CultureInfo.InvariantCulture;
			return string.Format(inv, "glTex={0:F1} glTexN={1} glSprite={2:F1} glSpriteN={3} vbo={4:F1} vboN={5} merge={6:F1} mergeN={7}",
				tex / 1048576.0, _glTex.Count, spr / 1048576.0, _glSprite.Count + (_atlas.Tex == 0 ? 0 : 1), vbo / 1048576.0, _cache.Count + _spriteCasters.Count, mrg / 1048576.0, _merge.Count)
				+ (totals ? $" vboBytes={vbo} mergeBytes={mrg}" : "")
				+ (totals && _scene?._blockFolder != null ? $" compressedBytes={CompressedBytes()}" : "")
				+ (totals && _scene?._reuseTextures == true ? $" poolBytes={_spareBytes} reusedN={_reuseCount}" : "");
		}
	}
}
