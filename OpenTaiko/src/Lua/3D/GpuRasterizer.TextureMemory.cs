using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// SetTextureMemory: levels on the card by size on screen
	internal sealed partial class GpuRasterizer {
		private const int STREAM_JOBS = 2, STREAM_EVERY = 4, STREAM_HOLD = 60;   // files at a time; frames between plans, frames without growing after a cut
		private const double STREAM_SLACK = 1.4;   // parts of a surface that show the picture larger than its average

		private sealed class TexStream {
			internal int Id; internal bool Srgb;
			internal TexEntry Entry = null!;
			internal int Rev;
			internal KtxFormat? Info; internal int Levels;   // of the file, once read
			internal int Skip = -1;        // levels left out on the card, -1 nothing there
			internal int Want, Goal, Used = int.MinValue, Hold;
			internal int Size;             // power of two of the pixels on screen
			internal bool Whole, Failed;   // Whole: goes the usual way
			internal bool Busy;            // read or sent now
			internal int Most => StreamPicture.SkipTo(Entry.W, Entry.H, StreamPicture.SMALL, Info is { Block: > 1 }, Info == null ? 32 : Levels);
			internal long Bytes(int skip) => skip < 0 ? 0 : StreamPicture.BytesOf(Info, Entry.W, Entry.H, skip, Levels);
			internal void Is(StreamPicture p) { Info = p.Info; Levels = p.Levels + p.Skip; }
		}
		private sealed class StreamUpload { internal TexStream Of = null!; internal StreamPicture Picture = null!; internal uint Tex, Format; internal int Level, Row, At; }
		private readonly Dictionary<(int id, bool srgb), TexStream> _streams = new();
		private readonly List<(TexStream Of, int Skip, Task<StreamPicture?> Work)> _streamJobs = new(STREAM_JOBS);
		private readonly Queue<(TexStream Of, StreamPicture Picture)> _streamReady = new();
		private StreamUpload? _streamUp;
		private readonly List<TexStream> _streamSeen = new(), _streamIdle = new();
		private readonly Dictionary<int, (int Plan, double U, double V)> _streamNotes = new();   // pixels a repeat of the texture covers
		private int _streamPlan, _streamHoles;   // holes: counts new copies with cut-out texels, for the shadow maps
		private bool _streamQuiet;               // shadow passes do not ask for levels

		// ── use ──
		// false: the usual way. tex 0: a worker still brings it
		private bool StreamFor(Lua3DScene s, int id, TexEntry te, bool srgb, out uint tex) {
			tex = 0;
			var copies = srgb ? _glTex.Srgb : _glTex;
			bool had = copies.TryGetValue(id, out var e);
			if (!_streams.TryGetValue((id, srgb), out var t) || t.Entry != te || t.Rev != te.Rev) {
				_streams[(id, srgb)] = t = new TexStream { Id = id, Srgb = srgb, Entry = te, Rev = te.Rev };
				if (te.Small != null) t.Is(te.Small);
				if (had && e.Rev == te.Rev && e.W == te.W && e.H == te.H) t.Skip = 0;
				else if (had) { copies.Remove(id); DropStreamCopy(e); had = false; }
			}
			if (t.Whole) return false;
			if (!_streamQuiet && !_warming) t.Used = _frame;
			if (had) { tex = e.Tex; return true; }
			if (te.Small == null) s.StreamIn(id);
			if (te.Small == null) {
				t.Whole = te.Blocks != null || te.Pix != null;   // one level
				return !t.Whole && !t.Failed;
			}
			tex = PutSmall(s, t);
			return true;
		}
		internal bool OnCard(int id, int rev) => _glTex.Holds(id, rev);
		private bool Streaming(Lua3DScene s, int id) => s._texLimit > 0 && s._tex.TryGetValue(id, out var e) && s.Streamed(e);

		// ── size on screen ──
		/// <summary>World units per repeat of a picture, over the triangles of a surface.</summary>
		internal struct UvSize {
			private double _area, _u, _v;
			internal void Add(double ax, double ay, double az, double au, double av, double bx, double by, double bz, double bu, double bv, double cx, double cy, double cz, double cu, double cv) {
				double e1x = bx - ax, e1y = by - ay, e1z = bz - az, e2x = cx - ax, e2y = cy - ay, e2z = cz - az;
				double a = e1x * e1x + e1y * e1y + e1z * e1z, b = e1x * e2x + e1y * e2y + e1z * e2z, c = e2x * e2x + e2y * e2y + e2z * e2z, det = a * c - b * b;
				if (!(det > 1e-20)) return;
				double Slope(double d1, double d2) => (d1 * d1 * c - 2 * d1 * d2 * b + d2 * d2 * a) / det;
				double u = Slope(bu - au, cu - au), v = Slope(bv - av, cv - av), area = Math.Sqrt(det);
				if (!(u > 1e-12) || !(v > 1e-12)) return;
				_area += area; _u += area / u; _v += area / v;
			}
			internal readonly (float U, float V) Size => _area > 0 ? ((float)(Math.Sqrt(_u / _area) * STREAM_SLACK), (float)(Math.Sqrt(_v / _area) * STREAM_SLACK)) : (0, 0);
		}
		// vertices of STRIDE floats
		private static (float U, float V) SizeOf(ReadOnlySpan<float> v, ReadOnlySpan<uint> index) {
			var size = new UvSize();
			int n = index.Length > 0 ? index.Length : v.Length / STRIDE;
			for (int i = 0; i + 2 < n; i += 3) {
				int a = (index.Length > 0 ? (int)index[i] : i) * STRIDE, b = (index.Length > 0 ? (int)index[i + 1] : i + 1) * STRIDE, c = (index.Length > 0 ? (int)index[i + 2] : i + 2) * STRIDE;
				size.Add(v[a], v[a + 1], v[a + 2], v[a + 3], v[a + 4], v[b], v[b + 1], v[b + 2], v[b + 3], v[b + 4], v[c], v[c + 1], v[c + 2], v[c + 3], v[c + 4]);
			}
			return size.Size;
		}
		private void SizeBatches(List<OBatch> batches, ReadOnlySpan<float> v) {
			if (_scene?._texLimit is not > 0) return;
			for (int i = 0; i < batches.Count; i++) {
				var b = batches[i];
				if (b.Pal || b.Plain) continue;
				(b.Su, b.Sv) = SizeOf(v.Slice(b.Start * STRIDE, b.Count * STRIDE), default);
				batches[i] = b;
			}
		}
		// by part of a packed mesh, null without a limit
		private (float U, float V)[]? SizeParts(MeshGeometry g, byte[] bytes) {
			if (_scene?._texLimit is not > 0) return null;
			var sizes = new (float, float)[g.Parts.Length];
			for (int k = 0; k < sizes.Length; k++) {
				var p = g.Parts[k];
				if (p.Solid) continue;
				var size = new UvSize();
				(float X, float Y, float Z, float U, float V) At(int i) {
					int n = g.VertexAt(i);
					var (x, y, z) = VertexPack.ReadPosition(bytes.AsSpan(n * VertexPack.PosBytes), g.Grid);
					var (u, v) = VertexPack.Uv((p.Uo, p.Vo, p.UvStep, p.Wide), System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(VertexPack.AttrAt(g.Vertices, n))));
					return (x, y, z, u, v);
				}
				for (int i = p.First; i + 2 < p.First + p.Count; i += 3) {
					var a = At(i); var b = At(i + 1); var c = At(i + 2);
					size.Add(a.X, a.Y, a.Z, a.U, a.V, b.X, b.Y, b.Z, b.U, b.V, c.X, c.Y, c.Z, c.U, c.V);
				}
				sizes[k] = size.Size;
			}
			return sizes;
		}

		private void Note(int id, double u, double v) {
			if (id < 0) return;
			if (_streamNotes.TryGetValue(id, out var n) && n.Plan == _streamPlan) { u = Math.Max(u, n.U); v = Math.Max(v, n.V); }
			_streamNotes[id] = (_streamPlan, u, v);
		}
		private void NoteWithNormal(Lua3DScene s, int id, double u, double v) {
			Note(id, u, v);
			if (s._tex.TryGetValue(id, out var e) && e.Normal >= 0) Note(e.Normal, u, v);
		}
		// pixels per world unit at a distance
		private double PixelsAt(Lua3DScene s, double distance) => _view.Ortho ? s._scale : s._scale / Math.Max(distance, s._near);
		// (px: pixels per unit of the nearest point, span: pixels across the object)
		private (double Px, double Span) NearestPixels(Lua3DScene s, SceneObject o) {
			if (!CullBounds(s, o, out double x, out double y, out double z, out double r, out _)) { double near = PixelsAt(s, 0); return (near, near * 1e3); }
			double px = PixelsAt(s, Math.Sqrt(_view.DistSq(x, y, z)) - r);
			return (px * (o.Transform == null ? 1 : SceneObject.MaxStretch(o.Transform)), px * 2 * r);
		}
		private void NoteBatches(Lua3DScene s, SceneObject o, double px, double span) {
			if (o.SplatSprite >= 0) {   // under the camera
				foreach (int id in new[] { o.LayerTex1, o.LayerTex2, o.LayerTex3, o.LayerTex4 }) Note(id, 1e9, 1e9);
				return;
			}
			foreach (var bt in EnsureObj(o).Batches) {
				if (bt.Pal || bt.Plain) continue;
				double u = bt.Su > 0 ? bt.Su * px : 2 * span, v = bt.Sv > 0 ? bt.Sv * px : 2 * span;
				if (LookOf(o, bt) is not { } m) { NoteWithNormal(s, bt.TexId, u, v); continue; }
				if (!m.MapOn(0)) Note(bt.TexId, u, v);
				foreach (var map in m.Maps) {
					if (map.Tex < 0) continue;
					if (map.Uv != 0) { Note(map.Tex, 1e9, 1e9); continue; }
					double most = Math.Max(1e-6, map.Rot == 0 ? 0 : Math.Min(Math.Abs(map.Su), Math.Abs(map.Sv)));
					Note(map.Tex, u / (map.Rot == 0 ? Math.Max(1e-6, Math.Abs(map.Su)) : most), v / (map.Rot == 0 ? Math.Max(1e-6, Math.Abs(map.Sv)) : most));
				}
			}
		}
		// after the objects of a pass are gathered
		private void NoteUses(Lua3DScene s) {
			if (s._texLimit == 0 || !s._rttPass && _frame % STREAM_EVERY != 0) return;
			void All(List<SceneObject> objects) { foreach (var o in objects) { var (px, span) = NearestPixels(s, o); NoteBatches(s, o, px, span); } }
			All(_opaque); All(_trans); All(_lookObjs); All(_skinObjs); All(_overlay);
			foreach (var g in _copyGroups) {
				double most = 0, wide = 0;
				for (int i = 0; i < g.N; i++) { var (px, span) = NearestPixels(s, g.Items[i]); most = Math.Max(most, px); wide = Math.Max(wide, span); }
				NoteBatches(s, g.Stand, most, wide);
			}
			foreach (var (tex, mb) in _mergeVis) {
				double px = PixelsAt(s, Math.Sqrt(_view.BoxDistSq(mb.Cx, mb.Cy, mb.Cz, mb.Hx, mb.Hy, mb.Hz))), span = 4 * px * Math.Sqrt(mb.Hx * mb.Hx + mb.Hy * mb.Hy + mb.Hz * mb.Hz);
				NoteWithNormal(s, tex, mb.Su > 0 ? mb.Su * px : span, mb.Sv > 0 ? mb.Sv * px : span);
			}
		}
		/// <summary>Levels a w x h picture can do without where a repeat covers u x v pixels.</summary>
		internal static int SkipFor(int w, int h, double u, double v, bool aniso) {
			double a = Math.Log2(w / Math.Max(u, 1e-3)), b = Math.Log2(h / Math.Max(v, 1e-3));
			return (int)Math.Clamp(Math.Floor(aniso ? Math.Min(a, b) : Math.Max(a, b)), 0, 30);
		}

		// ── plan ──
		private long TexturesNow() {
			long sum = ArrayBytes() + LookTextureBytes() + BakeBytes() + GroundTextureBytes();
			foreach (var t in _glTex.Values) sum += Storage(t);
			foreach (var t in _glSprite.Values) sum += Storage(t);
			return sum;
		}
		private void PlanStreams(Lua3DScene s) {
			long limit = s.TextureLimitNow(), total = TexturesNow(), mine = 0, want = 0, rest = 0;
			_streamSeen.Clear(); _streamIdle.Clear();
			List<(int, bool)>? gone = null;
			foreach (var (key, t) in _streams) {
				if (!s._tex.TryGetValue(key.id, out var te) || te != t.Entry || !s.Streamed(te)) { (gone ??= new()).Add(key); continue; }
				if (t.Whole || t.Failed) continue;
				mine += t.Bytes(t.Skip);
				if (t.Used < _frame - 1) { _streamIdle.Add(t); rest += t.Bytes(t.Skip); continue; }
				// drawn without a note: whole
				t.Want = _streamNotes.TryGetValue(key.id, out var n) && n.Plan == _streamPlan ? Math.Min(SkipFor(te.W, te.H, n.U, n.V, AnisoOf(te.Filter) > 1), t.Most) : 0;
				t.Size = n.Plan == _streamPlan ? (int)Math.Log2(Math.Max(1, n.U * n.V)) : 64;
				_streamSeen.Add(t); want += t.Bytes(t.Want);
			}
			_streamPlan++;
			if (gone != null) foreach (var key in gone) _streams.Remove(key);
			long room = limit - (total - mine);
			if (want + rest > room) {   // the ones not seen for longest give way first
				_streamIdle.Sort((a, b) => a.Used.CompareTo(b.Used));
				int cuts = 0;
				foreach (var t in _streamIdle) {
					if (want + rest <= room || cuts == 8) break;
					if (t.Busy || t.Skip < 0 || t.Entry.Small is not { } small || small.Skip <= t.Skip) continue;
					long had = t.Bytes(t.Skip);
					PutSmall(s, t);
					rest -= had - t.Bytes(t.Skip); total -= had - t.Bytes(t.Skip);
					cuts++;
				}
			}
			int less = 0;
			for (; less < 14 && want + rest > room; less++) {
				want = 0;
				foreach (var t in _streamSeen) want += t.Bytes(Math.Min(t.Want + less + 1, t.Most));
			}
			bool over = total > limit;
			foreach (var (t, skip, _) in _streamJobs) total += Math.Max(0, t.Bytes(skip) - t.Bytes(t.Skip));
			foreach (var t in _streamSeen) t.Goal = Math.Min(t.Want + less, t.Most);
			if (less > 0) {   // what is left over: a level back for the largest ones, first those that have it
				_streamSeen.Sort((a, b) => a.Size != b.Size ? b.Size.CompareTo(a.Size) : (a.Skip <= a.Goal - 1) != (b.Skip <= b.Goal - 1) ? (a.Skip <= a.Goal - 1 ? -1 : 1) : a.Id.CompareTo(b.Id));
				foreach (var t in _streamSeen) {
					if (t.Goal != t.Want + less) continue;
					long more = t.Bytes(t.Goal - 1) - t.Bytes(t.Goal);
					if (want + rest + more > room) continue;
					want += more; t.Goal--;
				}
			}
			bool tight = over || _streamSeen.Exists(t => !t.Busy && t.Goal < t.Skip && total + t.Bytes(t.Goal) - t.Bytes(t.Skip) > limit);
			while (_streamJobs.Count < STREAM_JOBS && _streamReady.Count < 2) {
				TexStream? next = null; int gain = 0;
				foreach (var t in _streamSeen) {
					if (t.Busy || t.Goal == t.Skip) continue;
					int by = t.Skip < 0 ? 100 : t.Goal > t.Skip ? tight ? 50 + t.Goal - t.Skip : 0
						: _frame >= t.Hold && total + t.Bytes(t.Goal) - t.Bytes(t.Skip) <= limit ? t.Skip - t.Goal : 0;
					if (by > gain) { gain = by; next = t; }
				}
				if (next == null) break;
				if (next.Skip >= 0 && next.Goal > next.Skip) next.Hold = _frame + STREAM_HOLD;
				total += Math.Max(0, next.Bytes(next.Goal) - next.Bytes(next.Skip));
				StartRead(next, next.Goal);
			}
		}
		private void StartRead(TexStream t, int skip) {
			t.Busy = true;
			var source = StreamPicture.Source.Of(t.Entry); bool srgb = t.Srgb;
			_streamJobs.Add((t, skip, Task.Run(() => {
				try { return StreamPicture.Read(source, skip, srgb); }
				catch (Exception e) { Trace.TraceWarning($"SetTextureMemory: {e.Message}"); return null; }
			})));
		}

		// ── uploads ──
		private bool Current(TexStream t) => _streams.TryGetValue((t.Id, t.Srgb), out var now) && now == t && t.Rev == t.Entry.Rev;
		// at the start of a frame or a step of Warm
		private void StepStreams(Lua3DScene s) {
			long left = _warming ? _warmLeft : UPLOAD_BYTES - _warmBytes;
			for (int i = _streamJobs.Count - 1; i >= 0; i--) {
				var (t, _, work) = _streamJobs[i];
				if (!work.IsCompleted) continue;
				_streamJobs.RemoveAt(i);
				if (!Current(t)) continue;
				if (work.Result is not { } p) { t.Busy = false; t.Failed = true; t.Entry.Fail(-1, "no picture"); }
				else if (p.Whole) { t.Busy = false; t.Whole = true; }
				else _streamReady.Enqueue((t, p));
			}
			while (left > 0) {
				if (_streamUp != null && !Current(_streamUp.Of)) DropStreamUpload();
				if (_streamUp == null) {
					if (!_streamReady.TryDequeue(out var ready)) break;
					if (!Current(ready.Of)) continue;
					var te = ready.Of.Entry;
					if (ready.Picture.Small is { } small) { small.Opaque ??= ready.Picture.Opaque; te.Small = small; }
					te.Opaque ??= ready.Picture.Opaque;
					ready.Of.Is(ready.Picture);
					_streamUp = BeginUpload(ready.Of, ready.Picture);
				}
				left -= SendRows(_streamUp, left, out bool done);
				if (!done) continue;
				var up = _streamUp; _streamUp = null;
				up.Of.Busy = false;
				if (!EndUpload(s, up)) up.Of.Whole = true;
			}
			if (_warming) _warmLeft = left;
			else if (_frame % STREAM_EVERY == 1) PlanStreams(s);
		}
		// the small copy in place of what is there
		private uint PutSmall(Lua3DScene s, TexStream t) {
			var small = t.Entry.Small!;
			small.Opaque ??= t.Entry.Opaque;
			if (!t.Srgb && !t.Entry.Data) small.Show();
			else if (small.Shown && t.Entry.ReadBlocks?.Invoke() is { } again && StreamPicture.TailOf(again, t.Entry.W, t.Entry.H, small.Opaque) is { } linear) t.Entry.Small = small = linear;
			t.Is(small);
			var up = BeginUpload(t, small);
			SendRows(up, long.MaxValue, out _);
			if (!EndUpload(s, up)) { t.Whole = true; return 0; }
			return (t.Srgb ? _glTex.Srgb : _glTex)[t.Id].Tex;
		}
		private StreamUpload BeginUpload(TexStream t, StreamPicture p) {
			for (int i = 0; i < 8 && Gl.GetError() != GLEnum.NoError; i++) { }
			uint format = p.Info == null ? t.Srgb ? SRGB8 : (uint)InternalFormat.Rgba8 : t.Srgb && p.Info.GlSrgb != 0 ? p.Info.GlSrgb : p.Info.Gl;
			var up = new StreamUpload { Of = t, Picture = p, Tex = Gl.GenTexture(), Format = format, At = p.At };
			Gl.ActiveTexture(TextureUnit.Texture0);
			BindTexture(up.Tex);
			Gl.TexStorage2D(TextureTarget.Texture2D, (uint)(p.Info == null ? StreamPicture.LevelsOf(p.W, p.H) : p.Levels), (SizedInternalFormat)format, (uint)p.W, (uint)p.H);
			NewUpload();
			return up;
		}
		// whole rows within `most` bytes, at least one
		private unsafe long SendRows(StreamUpload up, long most, out bool done) {
			var p = up.Picture; var info = p.Info;
			int block = info?.Block > 1 ? 4 : 1;
			long sent = 0;
			Gl.ActiveTexture(TextureUnit.Texture0);
			BindTexture(up.Tex);
			fixed (byte* data = p.Data)
				while (up.Level < p.Levels && (sent == 0 || sent < most)) {
					int w = Math.Max(1, p.W >> up.Level), h = Math.Max(1, p.H >> up.Level), rows = (h + block - 1) / block;
					int row = info == null ? 4 * w : TextureBlocks.Bytes((BlockFormat)info.Gl, w, h) / rows;
					int n = (int)Math.Clamp((most - sent) / row, 1, rows - up.Row), y = up.Row * block, high = Math.Min(n * block, h - y);
					if (block > 1) Gl.CompressedTexSubImage2D(TextureTarget.Texture2D, up.Level, 0, y, (uint)w, (uint)high, (InternalFormat)up.Format, (uint)(n * row), data + up.At);
					else Gl.TexSubImage2D(TextureTarget.Texture2D, up.Level, 0, y, (uint)w, (uint)high, PixelFormat.Rgba, info is { Hdr: true } ? PixelType.HalfFloat : PixelType.UnsignedByte, data + up.At);
					up.At += n * row; up.Row += n; sent += (long)n * row;
					if (up.Row >= rows) { up.Row = 0; up.Level++; }
				}
			CountTexture(sent);
			done = up.Level >= p.Levels;
			return sent;
		}
		// false: this card does not take it, the texture goes the usual way
		private bool EndUpload(Lua3DScene s, StreamUpload up) {
			var t = up.Of; var p = up.Picture; var te = t.Entry; var info = p.Info;
			Gl.ActiveTexture(TextureUnit.Texture0);
			BindTexture(up.Tex);
			if (info == null) Gl.GenerateMipmap(TextureTarget.Texture2D);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.LinearMipmapLinear);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
			Wrap(te);
			SetAniso(AnisoOf(te.Filter));
			if (info?.TwoChannel == true) Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureSwizzleB, (int)GLEnum.One);
			else if (info?.Name is "bc4" or "eac1") {
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureSwizzleG, (int)GLEnum.Red);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureSwizzleB, (int)GLEnum.Red);
			}
			if (Gl.GetError() is var error and not GLEnum.NoError) {
				Trace.TraceWarning($"SetTextureMemory: {te.Source ?? te.Material?.Key} stays whole, {error}");
				Gl.DeleteTexture(up.Tex);
				return false;
			}
			var copies = t.Srgb ? _glTex.Srgb : _glTex;
			bool had = copies.TryGetValue(t.Id, out var old), opaque = te.Opaque ?? p.Opaque ?? true;
			copies[t.Id] = new GlTex {
				Tex = up.Tex, Rev = t.Rev, W = p.W, H = p.H, Opaque = opaque, Fixed = true,
				Levels = info == null ? 32 : p.Levels - 1, Format = info == null ? t.Srgb ? SRGB8 : 0 : up.Format,
				BlockBase = info == null ? 0 : TextureBlocks.Bytes((BlockFormat)info.Gl, p.W, p.H), BlockTotal = info == null ? 0 : (int)StreamPicture.BytesOf(info, p.W, p.H, 0, p.Levels),
			};
			if (had) DropStreamCopy(old);
			t.Skip = p.Skip;
			te.TwoChannel = info?.TwoChannel == true;
			if (!opaque || !had) { _streamHoles++; _shadowValid = _shadowStaticValid = false; }
			return true;
		}
		private void DropStreamCopy(GlTex t) { if (t.Fixed) Gl.DeleteTexture(t.Tex); else Retire(t); }
		private void DropStreamUpload() {
			if (_streamUp == null) return;
			_streamUp.Of.Busy = false;
			Gl.DeleteTexture(_streamUp.Tex);
			_streamUp = null;
		}

		// ── end ──
		private void ForgetStream(int id) { if (_streams.Count > 0) { _streams.Remove((id, false)); _streams.Remove((id, true)); } }
		// the copies are freed by the caller
		private void ForgetStreams() {
			DropStreamUpload();
			_streams.Clear(); _streamJobs.Clear(); _streamReady.Clear(); _streamNotes.Clear(); _streamSeen.Clear(); _streamIdle.Clear();
		}
		/// <summary>The limit is off: shrunk copies go, the next draw reads the files.</summary>
		internal void EndStreams(Lua3DScene s) {
			if (_streams.Count == 0) { ForgetStreams(); return; }   // an upload may be left
			foreach (var ((id, srgb), t) in _streams)
				if (t.Skip != 0 && (srgb ? _glTex.Srgb : _glTex).Remove(id, out var e)) DropStreamCopy(e);
			ForgetStreams();
			foreach (var e in s._tex.Values) e.Small = null;
			_streamHoles++; _shadowValid = _shadowStaticValid = false;
		}
		private string StreamReport(Lua3DScene s) {
			if (s._texLimit == 0) return "";
			int waits = 0, less = 0; long kept = 0;
			foreach (var t in _streams.Values) { if (t.Busy) waits++; if (t.Skip > 0) less++; }
			foreach (var e in s._tex.Values) kept += e.Small?.Data.Length ?? 0;
			return FormattableString.Invariant($" texLimit={s._texLimit / 1048576.0:F0} texOnCard={TexturesNow() / 1048576.0:F1} texStreamN={_streams.Count} texSmallerN={less} texWaitN={waits} texKept={kept / 1048576.0:F1}");
		}
	}
}
