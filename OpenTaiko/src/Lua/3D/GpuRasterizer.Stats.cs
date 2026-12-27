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
			=> (_opaque.Count + _skinObjs.Count, _trans.Count, _mergeVis.Count, _pN, _stUploads, _stUploadVerts);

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
			public int Room, RoomTagged, RoomSolids, SurfaceCompiles, HiddenSurfaces, DryTerrain, GrassLight, GrassTrim, LightCount, PropPeers, Copies, CopyDraws, Plants, PlantDraws, LookDraws, LookWaits, Programs, Binds, Compiles, Hits, Redraws, Repairs, Rects, RepairArea, StaticMaps;
			public int Groups, Rejected, Live, Submitted, Cells, Overflow, LightSlots, CellCm;
			public int Targets;      // render targets made
			public int MergedBack;   // merged buckets drawn in the reverse order
			public int FogCells;     // of the volumetric fog
			public int EnvSteps;     // steps of the environment picture
			public int Late;         // new textures and buffers after Warm(list)
			public int Hdr;          // linear target: 0 none, 1 r11f, 2 rgba16f
			public int Samples;      // per pixel, 0 without msaa
			public int GroundNodes;  // blocks of terrains, all passes
			public int CascadeDraws, LampTiles, LampViews;   // maps drawn, tiles drawn, tiles in use
			public int SceneCopies;  // of the solid scene, for see-through materials
			public int Prepass, Taa, Upscaled, Blurred, Shine; // Prepass: 2 when its depth is kept for the colour
			public long CanvasBytes, RetainedBytes, StreamBytes, TextureBytes, CasterBytes;
			public int Uniforms, Uploads;
			public long Triangles;
			public readonly long UploadBytes => RetainedBytes + StreamBytes + TextureBytes;
			public readonly int Calls => Merged.Calls + Terrain.Calls + Models.Calls + Sprites.Calls + Grass.Calls + Particles.Calls
				+ Surfaces.Calls + Sky.Calls + Post.Calls + Reflections.Calls + Shadows.Calls;
		}
		private Counters _counts, _last;
		private uint _countedProgram;
		// largest single frame since the renderer started or its caches were dropped
		private long _peakUploadBytes;
		private int _peakUploads;

		// reflection work accumulates until the next main pass
		private void CountDraw(ref DrawCount category, int count, int triangles = -1) {
			_counts.Triangles += triangles < 0 ? count / 3 : triangles;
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
			if (_shade != 0) ShadeProgram(program);
		}
		private unsafe void UploadBuffer<T>(BufferTargetARB target, ReadOnlySpan<T> data, BufferUsageARB usage) where T : unmanaged {
			long bytes = (long)data.Length * sizeof(T);
			if (usage == BufferUsageARB.StreamDraw) _counts.StreamBytes += bytes;
			else _counts.RetainedBytes += bytes;
			_counts.Uploads++;
			Gl.BufferData<T>(target, data, usage);
		}
		private void CountTexture(long bytes) {
			_counts.TextureBytes += bytes;
			_counts.Uploads++;
		}
		private void CloseCounts() {
			_targetsMade += _counts.Targets;
			_peakUploadBytes = Math.Max(_peakUploadBytes, _counts.UploadBytes);
			_peakUploads = Math.Max(_peakUploads, _counts.Uploads);
			_last = _counts;
			_counts = default;
			_warmBytes = 0;
		}

		// uniforms the program does not have are skipped
		private bool Sends(int loc) {
			if (loc < 0) return false;
			_counts.Uniforms++;
			return true;
		}
		private void Uniform1(int loc, int x) { if (Sends(loc)) Gl.Uniform1(loc, x); }
		private void Uniform1(int loc, float x) { if (Sends(loc)) Gl.Uniform1(loc, x); }
		private void Uniform2(int loc, float x, float y) { if (Sends(loc)) Gl.Uniform2(loc, x, y); }
		private void Uniform3(int loc, float x, float y, float z) { if (Sends(loc)) Gl.Uniform3(loc, x, y, z); }
		private void Uniform4(int loc, float x, float y, float z, float w) { if (Sends(loc)) Gl.Uniform4(loc, x, y, z, w); }
		private void Uniform3(int loc, uint count, ReadOnlySpan<float> v) { if (Sends(loc)) Gl.Uniform3(loc, count, v); }
		private void Uniform4(int loc, uint count, ReadOnlySpan<float> v) { if (Sends(loc)) Gl.Uniform4(loc, count, v); }
		private void UniformMatrix3(int loc, uint count, bool transpose, ReadOnlySpan<float> v) { if (Sends(loc)) Gl.UniformMatrix3(loc, count, transpose, v); }
		private void UniformMatrix4(int loc, uint count, bool transpose, ReadOnlySpan<float> v) { if (Sends(loc)) Gl.UniformMatrix4(loc, count, transpose, v); }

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
				+ $"uploadBytes={c.UploadBytes} retainedBytes={c.RetainedBytes} streamBytes={c.StreamBytes} textureBytes={c.TextureBytes} casterBytes={c.CasterBytes} "
				+ $"shadowHits={c.Hits} shadowRedraws={c.Redraws} shadowRepairs={c.Repairs} staticMaps={c.StaticMaps} repairRects={c.Rects} repairTexels={c.RepairArea} "
				+ (c.Objects > 0 ? $"prepSpritesUs={c.PrepSprites} prepMergedUs={c.PrepMerged} prepObjectsUs={c.PrepObjects} prepQueueUs={c.PrepQueue} prepFieldUs={c.PrepField} prepShadowUs={c.PrepShadow} objects={c.Objects} candidates={c.Candidates} " : "")
				+ (c.OpaqueUs > 0 ? $"opaqueUs={c.OpaqueUs} opaquePostUs={c.OpaquePostUs} foliageUs={c.FoliageUs} spriteUs={c.SpriteUs} transparentUs={c.TransparentUs} " : "")
				+ $"passLights={c.LightCount} "
				+ (c.Hdr > 0 ? $"hdr={(c.Hdr == 2 ? "rgba16f" : "r11f")} " : "")
				+ (c.FogCells > 0 ? $"fogCells={c.FogCells} " : "")
				+ (c.EnvSteps > 0 ? $"envSteps={c.EnvSteps} " : "")
				+ (c.Prepass > 0 ? $"prepass=1 depthKept={c.Prepass - 1} " : "")
				+ (c.Taa > 0 ? "taa=1 " : "")
				+ (c.SceneCopies > 0 ? $"sceneCopies={c.SceneCopies} " : "")
				+ (c.Upscaled > 0 ? "upscaled=1 " : "") + (c.Shine > 0 ? "shine=1 " : "") + (c.Blurred > 0 ? "blurred=1 " : "")
				+ RayCounters()
				+ (c.Samples > 0 ? $"msaa={c.Samples} " : "")
				+ (c.CascadeDraws > 0 ? $"cascadeDraws={c.CascadeDraws} " : "")
				+ (c.LampViews > 0 ? $"lampViews={c.LampViews} lampTiles={c.LampTiles} " : "")
				+ (c.GroundNodes > 0 ? $"groundNodes={c.GroundNodes} " : "")
				+ (_countLate ? $"lateUploads={c.Late} " : "")
				+ (c.DryTerrain > 0 ? "dryTerrain=1 " : "")
				+ (c.HiddenSurfaces > 0 ? $"hiddenSurfaces={c.HiddenSurfaces} " : "")
				+ (c.SurfaceCompiles > 0 ? $"surfaceCompiles={c.SurfaceCompiles} " : "")
				+ (c.GrassTrim > 0 ? "grassTrim=1 " : "")
				+ (c.GrassLight > 0 ? "grassLight=1 " : "")
				+ (c.RoomSolids > 0 ? "roomSolids=1 " : "")
				+ (c.Room > 0 ? $"roomShader=1 roomTagged={c.RoomTagged} " : "")
				+ (c.PropPeers > 0 ? $"propPeers={c.PropPeers} " : "")
				+ (c.CopyDraws > 0 ? $"copies={c.Copies} copyDraws={c.CopyDraws} " : "")
				+ (c.PlantDraws > 0 ? $"plants={c.Plants} plantDraws={c.PlantDraws} " : "")
				+ (c.LookDraws > 0 ? $"matDraws={c.LookDraws} matProgs={_lookLinked} matWaits={c.LookWaits} " : "")
				+ (c.CellCm > 0 ? $"lightSlots={c.LightSlots} cellCm={c.CellCm} " : "")
				+ $"spriteGroups={c.Groups} rejectedGroups={c.Rejected} liveParticles={c.Live} submittedParticles={c.Submitted} lightCells={c.Cells} lightOverflows={c.Overflow} "
				+ $"canvasBytes={c.CanvasBytes} targetsMade={c.Targets} targetsTotal={_targetsMade} mergedBack={c.MergedBack} "
				+ $"drawCalls={c.Calls} triangles={c.Triangles} uniformCalls={c.Uniforms} "
				+ $"uploadCount={c.Uploads} uploadPeakBytes={_peakUploadBytes} uploadPeakCount={_peakUploads}";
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
			long targets = 4L * SHADOW_SIZE * SHADOW_SIZE * ((_shadowTex == 0 ? 0 : 1) + (_shadowStaticTex == 0 ? 0 : 1));
			foreach (var size in _sizes) {
				targets += 4L * size.W * size.H * ((size.DepthRb == 0 && size.Depth == 0 ? 0 : 1) + (size.Temp == 0 ? 0 : 1));
				targets += BytesOf(size.Hdr) + BytesOf(size.HdrTemp) + BytesOf(size.DispA) + BytesOf(size.DispB) + BytesOf(size.Ms, size) + ScreenBytes(size);
				if (size.SoftDepth != 0) targets += 4L * size.W * size.H;
				targets += SceneCopyBytes(size);
				foreach (var t in size.Passes) targets += BytesOf(t);
			}
			targets += NamedBytes() + UpBytes();
			foreach (var v in _views.Values) targets += (4L + Layout(v.Format).Bytes) * v.W * v.H;
			foreach (var v in _spareViews) targets += (4L + Layout(v.Format).Bytes) * v.W * v.H;
			targets += EnvironmentBytes() + ShadeBytes() + CardBytes() + VolumeBytes() + RayBytes();
			return (mips, targets);
		}

		// bytes asked for, without driver copies or padding
		internal (long textures, long mips, long targets, long vertices, long shadow) Asked() {
			long textures = TextureTotals().bytes;
			if (_palTex != 0) textures += _palette.Rgba.Length;
			if (_noiseTex != 0) textures += 4 * NOISE * NOISE;
			textures += LookTextureBytes() + BakeBytes() + GroundTextureBytes() + ArrayBytes();
			if (_lgTex != 0) textures += _lgBuf.Length;
			if (_gtHeightTex != 0 && _scene?._gtHeights is { } heights) textures += 4L * heights.Length;
			long shadow = 4L * SHADOW_SIZE * SHADOW_SIZE * ((_shadowTex == 0 ? 0 : 1) + (_shadowStaticTex == 0 ? 0 : 1)) + ShadeBytes();
			var (mips, targets) = ExtraStorage();
			long floats = (long)_grassN * GRASS_STRIDE + _sprVerts.Count + _partAll.Count + _emN * EM_STRIDE + _emTrailN * TRAIL_STRIDE;
			if (_gtVbo != 0) foreach (var cell in _gtCellList) floats += (long)cell.Count * GT_STRIDE;
			long vertices = floats * sizeof(float);
			foreach (var c in _cache.Values) vertices += (long)c.Bytes * (c.Ring?.Length ?? 1);
			vertices += MeshStorage() + LookBlockBytes() + _copyBytes + GroundBufferBytes() + PlantBytes();
			foreach (var c in _spriteCasters.Values) if (c.Vbo != 0) vertices += (long)c.Vertices.Count * sizeof(float);
			foreach (var m in _merge.Values) vertices += m.Bytes;
			return (textures, mips, targets - shadow, vertices, shadow);
		}

		internal IEnumerable<(string kind, int id, int w, int h, long bytes, long mips)> UploadedImages() {
			foreach (var (id, t) in _glTex) yield return ("texture", id, t.W, t.H, BaseBytes(t), Mips(t));
			foreach (var (id, t) in _glSprite) yield return ("sprite", id, t.W, t.H, BaseBytes(t), Mips(t));
			if (_atlas.Tex != 0) yield return ("atlas", _atlasKey.id, _atlas.W, _atlas.H, BaseBytes(_atlas), MipBytes(_atlas.W, _atlas.H, _atlas.Levels));
		}

		/// <summary>Bytes with mips by kind and id, and the size on the card. A layer of an array counts for its texture.</summary>
		internal Dictionary<(string, int), (long bytes, int w, int h)> CardTextures() {
			var all = new Dictionary<(string, int), (long, int, int)>();
			foreach (var (id, t) in _glTex) all[("tex", id)] = (Storage(t), t.W, t.H);
			foreach (var (id, t) in _glSprite) all[("sprite", id)] = (Storage(t), t.W, t.H);
			if (_atlas.Tex != 0) all[("sprite", _atlasKey.id)] = (Storage(_atlas), _atlas.W, _atlas.H);
			foreach (var (id, at) in _arrayOf) all.TryAdd(("tex", id), (at.Of.Bytes / at.Of.Ids.Length, at.Of.Kind.W, at.Of.Kind.H));
			return all;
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
			vbo += MeshStorage();
			foreach (var c in _spriteCasters.Values) if (c.Vbo != 0) vbo += (long)c.Vertices.Count * sizeof(float);
			foreach (var m in _merge.Values) mrg += m.Bytes;
			var inv = System.Globalization.CultureInfo.InvariantCulture;
			return string.Format(inv, "glTex={0:F1} glTexN={1} glSprite={2:F1} glSpriteN={3} vbo={4:F1} vboN={5} merge={6:F1} mergeN={7}",
				tex / 1048576.0, _glTex.Count, spr / 1048576.0, _glSprite.Count + (_atlas.Tex == 0 ? 0 : 1), vbo / 1048576.0, _cache.Count + _spriteCasters.Count, mrg / 1048576.0, _merge.Count)
				+ (totals ? $" vboBytes={vbo} mergeBytes={mrg}" : "")
				+ (totals && _scene?._blockFolder != null ? $" compressedBytes={CompressedBytes()}" : "")
				+ (totals && _scene?._reuseTextures == true ? $" poolBytes={_spareBytes} reusedN={_reuseCount}" : "")
				+ (_meshes.Count + _skinMeshes.Count > 0 ? $" meshN={_meshes.Count + _skinMeshes.Count} meshBytes={MeshStorage()}" : "")
				+ LookReport() + ArrayReport() + (_scene != null ? StreamReport(_scene) : "");
		}
	}
}
