using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// SetTextureArrays: small textures of one size and filter in one array
	internal sealed partial class GpuRasterizer {
		private const int ARRAY_FIRST = -1000000, ARRAY_IDS = 1000000;   // ids of arrays, in place of a texture id
		private const int ARRAY_SIDE = 256, ARRAY_LAYERS = 256;
		private const int ARRAY_SAVES = 8;      // draws an array has to save
		private const int ARRAY_REST = 30;      // frames without a change until the arrays are planned again
		private const int ARRAY_EDITS = 3;      // a texture that changes more often stays out
		private const int UNIT_ARRAY = 3, PICTURES = 7;   // uTexs, beside the 2D texture of that unit; uMode

		private sealed class TexArray {
			internal int Key; internal uint Tex;
			internal (int W, int H, int Filter, int U, int V) Kind;
			internal int[] Ids = Array.Empty<int>();   // ascending, the place is the layer
			internal (TexEntry Entry, int Rev)[] Seen = Array.Empty<(TexEntry, int)>();
			internal readonly Dictionary<int, int[]> Slots = new();   // texture lists for meshes with n slots
			internal long Bytes => (4L * Kind.W * Kind.H + (Kind.Filter >= 2 ? MipBytes(Kind.W, Kind.H, 32) : 0)) * Ids.Length;
		}
		private readonly List<TexArray> _arrays = new();
		private readonly Dictionary<int, (TexArray Of, int Layer)> _arrayOf = new();   // by texture id
		private readonly Dictionary<int, int> _arrayEdits = new();
		private int _arrayKeys, _arrayObjects, _arrayTexRev, _arrayGeomRev, _arrayRttRev, _arrayRestAt;
		private bool _arraySeen, _arrayPlanned, _arrayFailed;
		private readonly CopyProgram?[] _arrayPrograms = new CopyProgram?[4];
		private uint _vaoArray;

		internal static bool IsArray(int id) => id <= ARRAY_FIRST && id > ARRAY_FIRST - ARRAY_IDS;
		private TexArray? ArrayAt(int key) => _arrays.Find(a => a.Key == key);
		// what the merge puts a texture under
		private int KeyOf(int tex) => _arrays.Count > 0 && _arrayOf.TryGetValue(tex, out var at) ? at.Of.Key : tex;
		private long ArrayBytes() { long sum = 0; foreach (var a in _arrays) sum += a.Bytes; return sum; }
		private string ArrayReport() => _arrays.Count == 0 ? "" : $" texArrayN={_arrays.Count} texArrayLayers={_arrays.Sum(a => a.Ids.Length)} texArrayBytes={ArrayBytes()}";

		// ── plan ──
		// before the merge of a pass
		private void UpdateArrays(Lua3DScene s) {
			if (!CopiesOn(s) || _arrayFailed) { if (_arrays.Count > 0) FreeArrays(true); return; }
			bool stale = false;   // a texture no longer belongs in its array
			if (!_arraySeen || s._texRevision != _arrayTexRev || s._geomRevision != _arrayGeomRev || _rttRev != _arrayRttRev || s._objects.Count != _arrayObjects) {
				bool textures = _arraySeen && (s._texRevision != _arrayTexRev || _rttRev != _arrayRttRev);
				_arrayRestAt = _arraySeen ? _frame + ARRAY_REST : _frame;
				_arraySeen = true; _arrayPlanned = false;
				_arrayTexRev = s._texRevision; _arrayGeomRev = s._geomRevision; _arrayRttRev = _rttRev; _arrayObjects = s._objects.Count;
				if (textures && _arrays.Count > 0 && !KeepLayers(s)) { stale = true; _arrayRestAt = _frame; }
			}
			if (_arrayPlanned || _frame < _arrayRestAt) return;
			if (ArrayProgram(_worldExt, _worldShadow, false) == null) { if (stale) FreeArrays(true); return; }   // still being built
			var plan = PlanArrays(s);
			_arrayPlanned = true;
			if (!stale && plan.Count == _arrays.Count && plan.TrueForAll(p => _arrays.Exists(a => a.Kind == p.Kind && a.Ids.AsSpan().SequenceEqual(p.Ids)))) return;
			var old = _arrays.ToArray();   // layers that stay are copied from here
			if (old.Length > 0 || _merge.Count > 0) { ClearMerge(); DropCopies(false); }
			_arrays.Clear(); _arrayOf.Clear();
			foreach (var a in plan) if (Fill(s, a, old)) {
				_arrays.Add(a);
				for (int i = 0; i < a.Ids.Length; i++) _arrayOf[a.Ids[i]] = (a, i);
			}
			foreach (var a in old) Gl.DeleteTexture(a.Tex);
		}
		private bool Fits(int id, TexEntry e) => id >= 0 && e.W <= ARRAY_SIDE && e.H <= ARRAY_SIDE && e.W > 0 && e.H > 0 && e.Fmt is 0 or 1 && Uncut(e)
			&& e.Packed == null && e.ReadBlocks == null && e.SubRev == 0 && e.Normal < 0 && !e.Outdoor && !_views.ContainsKey(id)
			&& (e.Pix != null || e.OnDemand && e.Reloadable) && _arrayEdits.GetValueOrDefault(id) <= ARRAY_EDITS;
		private static bool Uncut(TexEntry e) {
			if (e.Pix != null) e.Opaque ??= !Array.Exists(e.Pix, p => p < 0);
			return e.Opaque == true;
		}
		private static (int, int, int, int, int) KindOf(TexEntry e) => (e.W, e.H, e.Filter, e.WrapU, e.WrapV);
		// the one texture of a mesh, -1 for several
		private static int OnlyTexture(int[]? textures) {
			if (textures is not { Length: > 0 }) return -1;
			foreach (int t in textures) if (t != textures[0]) return -1;
			return textures[0];
		}
		private List<TexArray> PlanArrays(Lua3DScene s) {
			var cells = new HashSet<(int, int, int id)>();
			var meshes = new Dictionary<(MeshGeometry, int id), int>();
			var ids = new List<int>();
			foreach (var o in s._objects.Values) {
				if (o.MergeCandidate) {
					if (o.GeomBusy) continue;
					var texs = ids;
					if (_mergeCache.TryGetValue(o, out var em) && em.Version == o.GeomVersion) texs = em.Texs; else TexIds(o, ids);
					foreach (int id in texs) cells.Add(((int)Math.Floor(o.CenX / BS), (int)Math.Floor(o.CenZ / BS), id));
				} else if (o.Mesh != null && !o.HasLook && Joins(o) && OnlyTexture(o.MeshTex) is >= 0 and var id)
					CollectionsMarshal.GetValueRefOrAddDefault(meshes, (o.Mesh, id), out _)++;
			}
			var kinds = new Dictionary<(int, int, int, int, int), SortedSet<int>>();
			foreach (int id in cells.Select(c => c.id).Concat(meshes.Keys.Select(m => m.id)).Distinct()) {
				if (!s._tex.TryGetValue(id, out var e) || !Fits(id, e)) continue;
				var kind = KindOf(e);
				if (!kinds.TryGetValue(kind, out var set)) kinds[kind] = set = new();
				set.Add(id);
			}
			var plan = new List<TexArray>();
			foreach (var (kind, set) in kinds)
				foreach (var part in set.Chunk(ARRAY_LAYERS)) {
					var own = new HashSet<int>(part);
					int saves = cells.Where(c => own.Contains(c.id)).GroupBy(c => (c.Item1, c.Item2)).Sum(g => g.Count() - 1);
					foreach (var g in meshes.Where(m => own.Contains(m.Key.id)).GroupBy(m => m.Key.Item1)) {
						int all = g.Sum(m => m.Value);
						if (all >= COPIES) saves += g.Sum(m => m.Value >= COPIES ? 1 : m.Value) - 1;
					}
					if (part.Length > 1 && saves >= ARRAY_SAVES) plan.Add(new TexArray { Kind = kind, Ids = part });
				}
			return plan;
		}

		// ── layers ──
		private unsafe void SendLayer(TexArray a, int layer, int[] px, int fmt) {
			int w = a.Kind.W, h = a.Kind.H;
			var b = StreamPicture.Of(px, w, h, fmt, 0, false).Data;
			fixed (byte* p = b) Gl.TexSubImage3D(TextureTarget.Texture2DArray, 0, 0, 0, layer, (uint)w, (uint)h, 1, PixelFormat.Rgba, PixelType.UnsignedByte, p);
			CountTexture(b.Length);
		}
		private static int[]? PixelsOf(TexEntry e, GltfModel.MaterialBatch files, out bool read) {
			read = e.Pix == null;
			return read && !e.Restore(files) ? null : e.Pix;
		}
		private void CopyLayer(TexArray from, int at, TexArray to, int layer) {
			int w = to.Kind.W, h = to.Kind.H;
			uint back = (uint)Gl.GetInteger(GLEnum.FramebufferBinding), read = Gl.GenFramebuffer(), draw = Gl.GenFramebuffer();
			Gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, read);
			Gl.FramebufferTextureLayer(FramebufferTarget.ReadFramebuffer, FramebufferAttachment.ColorAttachment0, from.Tex, 0, at);
			Gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, draw);
			Gl.FramebufferTextureLayer(FramebufferTarget.DrawFramebuffer, FramebufferAttachment.ColorAttachment0, to.Tex, 0, layer);
			Gl.BlitFramebuffer(0, 0, w, h, 0, 0, w, h, (uint)ClearBufferMask.ColorBufferBit, GLEnum.Nearest);
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, back);
			Gl.DeleteFramebuffer(read); Gl.DeleteFramebuffer(draw);
		}
		private bool Fill(Lua3DScene s, TexArray a, TexArray[] old) {
			var (w, h, filter, u, v) = a.Kind;
			a.Tex = Gl.GenTexture(); a.Key = ARRAY_FIRST - _arrayKeys++ % ARRAY_IDS;
			a.Seen = new (TexEntry, int)[a.Ids.Length];
			Gl.ActiveTexture(TextureUnit.Texture0);
			Gl.BindTexture(TextureTarget.Texture2DArray, a.Tex);
			Gl.TexStorage3D(TextureTarget.Texture2DArray, (uint)(filter >= 2 ? StreamPicture.LevelsOf(w, h) : 1), SizedInternalFormat.Rgba8, (uint)w, (uint)h, (uint)a.Ids.Length);
			bool whole = true;
			var files = new GltfModel.MaterialBatch();   // a model file is read once
			for (int i = 0; i < a.Ids.Length && whole; i++) {
				var e = s._tex[a.Ids[i]];
				int at = -1;
				if (Array.Find(old, o => o.Kind == a.Kind && (at = Array.IndexOf(o.Seen, (e, e.Rev))) >= 0) is { } from) { CopyLayer(from, at, a, i); a.Seen[i] = (e, e.Rev); continue; }
				if (PixelsOf(e, files, out bool read) is not { } px) { whole = false; _arrayEdits[a.Ids[i]] = ARRAY_EDITS + 1; break; }
				SendLayer(a, i, px, e.Fmt);
				a.Seen[i] = (e, e.Rev);
				if (read) e.EvictPixels();
			}
			if (filter >= 2) Gl.GenerateMipmap(TextureTarget.Texture2DArray);
			int mag = (int)(filter == 0 ? GLEnum.Nearest : GLEnum.Linear);
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, filter >= 2 ? (int)GLEnum.LinearMipmapLinear : mag);
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, mag);
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, WrapMode(u));
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, WrapMode(v));
			float max = FDK.GraphicsInfo.MaxAnisotropy;
			if (max > 1f) Gl.TexParameter(TextureTarget.Texture2DArray, (TextureParameterName)0x84FE, Math.Clamp((float)AnisoOf(filter), 1f, max));
			Gl.BindTexture(TextureTarget.Texture2DArray, 0);
			NewUpload();
			if (!whole) { Gl.DeleteTexture(a.Tex); return false; }
			// other users of a texture send it again
			foreach (int id in a.Ids) if (_glTex.Remove(id, out var copy)) Retire(copy);
			return true;
		}
		// sends changed layers; false: a texture no longer belongs here
		private bool KeepLayers(Lua3DScene s) {
			var files = new GltfModel.MaterialBatch();
			foreach (var a in _arrays) {
				bool sent = false;
				for (int i = 0; i < a.Ids.Length; i++) {
					int id = a.Ids[i];
					if (!s._tex.TryGetValue(id, out var e) || _views.ContainsKey(id) || e.Normal >= 0) return false;
					if (a.Seen[i] == (e, e.Rev)) continue;
					_arrayEdits[id] = _arrayEdits.GetValueOrDefault(id) + 1;
					if (KindOf(e) != a.Kind || !Fits(id, e) || PixelsOf(e, files, out bool read) is not { } px) return false;
					Gl.ActiveTexture(TextureUnit.Texture0);
					Gl.BindTexture(TextureTarget.Texture2DArray, a.Tex);
					SendLayer(a, i, px, e.Fmt);
					a.Seen[i] = (e, e.Rev); sent = true;
					if (read) e.EvictPixels();
				}
				if (!sent) continue;
				if (a.Kind.Filter >= 2) Gl.GenerateMipmap(TextureTarget.Texture2DArray);
				Gl.BindTexture(TextureTarget.Texture2DArray, 0);
			}
			return true;
		}
		/// <summary>merged: the geometry that names the arrays goes too.</summary>
		internal void FreeArrays(bool merged) {
			foreach (var a in _arrays) Gl.DeleteTexture(a.Tex);
			bool any = _arrays.Count > 0;
			_arrays.Clear(); _arrayOf.Clear();
			_arrayPlanned = false;
			if (merged) { if (any || _merge.Count > 0) { ClearMerge(); DropCopies(false); } return; }
			_arraySeen = _arrayFailed = false; _arrayEdits.Clear();
			if (_vaoArray != 0) { Gl.DeleteVertexArray(_vaoArray); _vaoArray = 0; }
		}

		// ── merged buffers ──
		private readonly MergeScratch _arrayJoined = new();
		private readonly List<float> _arrayLayers = new();
		// the lists the textures of an array are collected in
		private void OpenLayers(int key) {
			foreach (int id in ArrayAt(key)!.Ids) {
				if (!_scratch.TryGetValue(id, out var sc)) _scratch[id] = sc = new MergeScratch();
				sc.V.Clear(); sc.I.Clear(); _emitInto[id] = sc;
			}
		}
		private MergeScratch JoinLayers(int key) {
			var to = _arrayJoined; var a = ArrayAt(key)!;
			to.V.Clear(); to.I.Clear(); _arrayLayers.Clear();
			for (int i = 0; i < a.Ids.Length; i++) {
				var sc = _emitInto[a.Ids[i]];
				if (sc.I.Count == 0) continue;
				uint first = (uint)(to.V.Count / STRIDE);
				to.V.AddRange(sc.V);
				foreach (uint n in sc.I) to.I.Add(first + n);
				for (int n = sc.V.Count / STRIDE; n > 0; n--) _arrayLayers.Add(i);
			}
			return to;
		}
		private void SendLayerNumbers(ref MergeBuf mb) {
			if (mb.Lbo == 0) mb.Lbo = Gl.GenBuffer();
			Gl.BindBuffer(BufferTargetARB.ArrayBuffer, mb.Lbo);
			UploadBuffer<float>(BufferTargetARB.ArrayBuffer, (ReadOnlySpan<float>)CollectionsMarshal.AsSpan(_arrayLayers), BufferUsageARB.DynamicDraw);
			mb.Bytes += _arrayLayers.Count * sizeof(float);
		}
		private int[] TexturesOf(int key) => IsArray(key) ? ArrayAt(key)?.Ids ?? Array.Empty<int>() : new[] { key };

		// ── programs ──
		private CopyProgram? ArrayProgram(bool ext, bool shadow, bool must) {
			ref var p = ref _arrayPrograms[(ext ? 1 : 0) | (shadow ? 2 : 0)];
			p ??= new CopyProgram { Vs = WithArrays(Ascii(VS)), Fs = Colored(Screened("#version 300 es\n#define TEX_ARRAY\n" + ShadeDefines(shadow) + (ext ? "#define EXT\n" : "") + FS)) };
			return BuildArrays(p, must);
		}
		private static string WithArrays(string vertex) => vertex.Replace("#version 300 es", "#version 300 es\n#define TEX_ARRAY");
		private CopyProgram? BuildArrays(CopyProgram p, bool must) {
			if (p.Id != 0) return p;
			if (p.Failed || !must && Waits(SharedBuilds, p.Vs, p.Fs, ref p.Asked)) return null;
			try {
				p.Id = CachedProg(p.Vs, p.Fs); p.Loc = QueryWLoc(p.Id);
				p.Texs = Gl.GetUniformLocation(p.Id, "uTexs");
				return p;
			} catch (Exception e) {
				p.Failed = _arrayFailed = true; LastShaderError = "texture arrays: " + e.Message;
				System.Diagnostics.Trace.TraceError("The world program of texture arrays failed, drawing the textures one by one: " + e);
				return null;
			}
		}
		private void WantArrays(bool ext, bool shadow) =>
			Want(WithArrays(Ascii(VS)), Colored(Screened("#version 300 es\n#define TEX_ARRAY\n" + ShadeDefines(shadow) + (ext ? "#define EXT\n" : "") + FS)));

		// ── drawing ──
		private void BindArray(int key) {
			Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_ARRAY);
			_counts.Binds++;
			Gl.BindTexture(TextureTarget.Texture2DArray, ArrayAt(key)?.Tex ?? 0);
			Gl.ActiveTexture(TextureUnit.Texture0);
		}
		private void UnbindArray() {
			Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_ARRAY);
			Gl.BindTexture(TextureTarget.Texture2DArray, 0);
			Gl.ActiveTexture(TextureUnit.Texture0);
		}
		// the program of the whole merged loop, when an array is in view
		private bool BeginArrays(Lua3DScene s) {
			if (_arrays.Count == 0 || _prepass || !_mergeVis.Exists(m => IsArray(m.tex)) || ArrayProgram(_worldExt, _worldShadow, true) is not { } p) return false;
			BindArrayProgram(s, p);
			return true;
		}
		private void BindArrayProgram(Lua3DScene s, CopyProgram p) {
			_worldCopies = p;
			BindWorldProgram(_worldShadow);
			Uniform1(p.Texs, UNIT_ARRAY);   // before the first draw: two kinds of texture on one unit are an error
			SetFrameUniforms(s);
		}
		private void EndArrays() {
			UnbindArray();
			_worldCopies = null;
			BindWorldProgram(_worldShadow); UseVao(_vao);
			if (FDK.GraphicsInfo.Backend == "gl") DrawNothing();
		}
		// layer number: attribute 4 from binding 1
		private unsafe void DrawArrayMerged(int tex, in MergeBuf mb, bool back) {
			if (_worldCopies == null) return;   // no program
			if (_vaoArray == 0) {
				_vaoArray = MakeVao(MeshFormat, 0);
				UseVao(_vaoArray);
				Gl.EnableVertexAttribArray(4);
				if (_splitFormat) { Gl.VertexAttribFormat(4, 1, VertexAttribType.Float, false, 0); Gl.VertexAttribBinding(4, 1); }
			}
			UNormOn(0); UMode(PICTURES); BindArray(tex);
			UseVao(_vaoArray);
			BindVertices(MeshFormat, mb.Vbo, 0, STRIDE);
			if (_splitFormat) Gl.BindVertexBuffer(1, mb.Lbo, 0, sizeof(float));
			else {
				Gl.BindBuffer(BufferTargetARB.ArrayBuffer, mb.Lbo);
				Gl.VertexAttribPointer(4, 1, VertexAttribPointerType.Float, false, sizeof(float), (void*)0);
			}
			Gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, mb.Ebo);
			CountDraw(ref _counts.Merged, mb.Count);
			Gl.DrawElements(PrimitiveType.Triangles, (uint)mb.Count, DrawElementsType.UnsignedInt, (void*)(back ? (nint)mb.Count * sizeof(uint) : 0));
			UMode(1);
		}

		// ── copies ──
		private CopyProgram? LayeredCopies(CopyProgram p) {
			if (p.Texs == -1 && p.Id == 0) { p.Vs = WithArrays(p.Vs); p.Fs = WithArrays(p.Fs); }
			return BuildArrays(p, true);
		}
		// the list all meshes with one texture of the array share
		private int[]? LayeredTextures(int[]? textures, out int layer) {
			layer = 0;
			if (OnlyTexture(textures) is not (>= 0 and var id) || !_arrayOf.TryGetValue(id, out var at)) return textures;
			layer = at.Layer;
			if (!at.Of.Slots.TryGetValue(textures!.Length, out var same)) { at.Of.Slots[textures.Length] = same = new int[textures.Length]; Array.Fill(same, at.Of.Key); }
			return same;
		}
		private static float LayerOf(CopyGroup g, SceneObject o) {
			if (o.Lods is not { } l) return o.Copy?.Layer ?? 0;
			foreach (var slot in l.Slots) if (slot?.Group == g) return slot.Layer;
			return 0;
		}
	}
}
