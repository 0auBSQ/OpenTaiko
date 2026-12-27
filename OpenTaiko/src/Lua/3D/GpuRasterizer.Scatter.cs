using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// draws CreateScatter: one buffer per scatter, blocks of plants as ranges of it
	internal sealed partial class GpuRasterizer {
		private const uint BLOCK_SCATTER = 11;
		private const int PLANT_RUN = 8;      // blocks drawn at once, at most

		private sealed class PlantLevel {
			internal Scatter.Level Of = null!;
			internal uint Block;
			internal readonly float[] Sent = new float[Scatter.FLOATS]; internal bool Known;
			internal readonly List<(int First, int Count)> Whole = new(), Fading = new(), Cast = new();
		}
		private sealed class PlantSet {
			internal uint Vbo; internal int Rev = -1; internal long Bytes;
			internal PlantLevel[] Levels = Array.Empty<PlantLevel>();
			internal readonly float[] Now = new float[Scatter.POINTS * 4], Was = new float[Scatter.POINTS * 4];
			internal int NowCount, WasCount;
		}
		private readonly Dictionary<Scatter, PlantSet> _plantSets = new();
		private readonly List<(PlantSet Set, PlantLevel Level)> _plantDraws = new();
		private readonly List<(Scatter Of, PlantSet Set, PlantLevel Level)> _plantCasts = new();
		private readonly CopyGroup _plantGroup = new();        // stands for the copies in DrawLookBatches
		private List<(int First, int Count)>? _plants;         // the ranges DrawLookBatches draws
		private readonly List<(double Near, int Blocks, int First, int Count)> _plantRuns = new(), _plantFades = new();
		private uint _plantVbo, _vaoPlants;
		private readonly float[] _plantBlock = new float[Scatter.FLOATS];

		// plants have no baked light and no place of their own in the prop groups
		private static MatBits PlantBits(MatBits batch) => batch & ~(MatBits.Peers | MatBits.Probes | MatBits.Lmap) | MatBits.Scatter;

		// ── ranges of a pass ──
		private PlantSet SetOf(Scatter s, bool view) {
			if (!_plantSets.TryGetValue(s, out var set)) _plantSets[s] = set = new();
			if (set.Rev != s.FieldRev) {
				set.Rev = s.FieldRev;
				if (set.Vbo == 0) { set.Vbo = Gl.GenBuffer(); NewUpload(); }
				Gl.BindBuffer(BufferTargetARB.ArrayBuffer, set.Vbo);
				UploadBuffer<Plant>(BufferTargetARB.ArrayBuffer, s.Field.Plants, BufferUsageARB.StaticDraw);
				set.Bytes = (long)s.Field.Plants.Length * Plant.Bytes;
			}
			if (set.Levels.Length != s.Levels.Length || set.Levels.Length > 0 && set.Levels[0].Of != s.Levels[0]) {
				foreach (var l in set.Levels) if (l.Block != 0) Gl.DeleteBuffer(l.Block);
				set.Levels = Array.ConvertAll(s.Levels, l => new PlantLevel { Of = l, Block = Gl.GenBuffer() });
			}
			if (!view) {
				(set.NowCount, set.WasCount) = (s.Pushes, set.NowCount);
				set.Now.CopyTo(set.Was, 0); s.Push.CopyTo(set.Now, 0);
			}
			for (int i = 0; i < set.Levels.Length; i++) {
				var l = set.Levels[i];
				s.Fill(i, _plantBlock, set.Was, set.WasCount);
				if (l.Known && _plantBlock.AsSpan().SequenceEqual(l.Sent)) continue;
				_plantBlock.CopyTo(l.Sent, 0); l.Known = true;
				SendBlock(l.Block, _plantBlock);
			}
			return set;
		}
		private static void AddRun(List<(double Near, int Blocks, int First, int Count)> runs, double near, int first, int count) {
			if (runs.Count > 0 && runs[^1] is var r && r.First + r.Count == first && r.Blocks < PLANT_RUN) runs[^1] = (Math.Min(r.Near, near), r.Blocks + 1, r.First, r.Count + count);
			else runs.Add((near, 1, first, count));
		}
		private static void PutRuns(List<(double Near, int Blocks, int First, int Count)> runs, List<(int First, int Count)> to) {
			runs.Sort((a, b) => a.Near.CompareTo(b.Near));
			foreach (var r in runs) to.Add((r.First, r.Count));
			runs.Clear();
		}
		private void GatherScatters(Lua3DScene s) {
			_plantDraws.Clear();
			if (s._scatters.Count == 0) { if (_plantSets.Count > 0 || _vaoPlants != 0) FreePlants(); return; }
			foreach (var sc in s._scatters) {
				if (!sc.Visible || sc.Field.Blocks.Length == 0 || sc.Levels.Length == 0) continue;
				var set = SetOf(sc, s._rttPass);
				if ((sc.Layers & s._cameraLayers) == 0) continue;
				int top = sc.Last;
				for (int i = 0; i < set.Levels.Length; i++) {
					var l = set.Levels[i];
					l.Whole.Clear(); l.Fading.Clear();
					if (l.Of.Stand.N == 0 || !l.Of.Ready) continue;
					bool last = i == top;
					double start = i == 0 ? 0 : sc.Levels[i - 1].End, end = last ? sc.Distance : sc.Levels[i].End, before = start * sc.Fade, own = sc.Distance * (1 - sc.Thin) - sc.Distance * sc.Fade;
					foreach (ref readonly var b in sc.Field.Blocks.AsSpan()) {
						var (near, far) = b.Distance(_view.Ex, _view.Ey, _view.Ez);
						if (near >= end || far <= start - before) continue;
						double r = sc.Around * b.Size * 1.3;
						if (!_view.BoxInView(b.X, b.Y, b.Z, b.Hx + r, b.Hy + r, b.Hz + r)) continue;
						if (_mirrorWindow is { } window && !window.BoxInView(b.X, b.Y, b.Z, b.Hx + r, b.Hy + r, b.Hz + r)) continue;
						int n = b.Shown(near, sc.Distance, sc.Thin);
						if (n == 0) continue;
						bool whole = (i == 0 || near >= start) && (last || far <= end - end * sc.Fade) && far <= own;
						AddRun(whole ? _plantRuns : _plantFades, near, b.First, n);
						Reach(_view.FarDepth(b.X, b.Y, b.Z, b.Hx + r, b.Hy + r, b.Hz + r));
					}
					PutRuns(_plantRuns, l.Whole); PutRuns(_plantFades, l.Fading);
					if (l.Whole.Count + l.Fading.Count > 0) _plantDraws.Add((set, l));
				}
			}
		}

		// ── drawing ──
		private void DrawScatters(Lua3DScene s, int litScene, bool opaquePost) {
			if (_plantDraws.Count == 0) return;
			BeginLooks(s);
			_copies = _plantGroup;
			try {
				foreach (var (set, l) in _plantDraws) {
					Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_SCATTER, l.Block);
					_plantVbo = set.Vbo;
					for (int step = 0; step < 2; step++) {
						_plants = step == 0 ? l.Whole : l.Fading; _copyFade = step == 1;
						if (_plants.Count > 0) DrawLookBatches(s, l.Of.Stand, litScene, LookPart.Opaque, 0, int.MaxValue, opaquePost, 0);
					}
				}
			} finally { _copies = null; _plants = null; }
			EndLooks();
		}
		private static readonly (int Size, GLEnum Type, bool Unit, uint At)[] PlantFormat = { (4, GLEnum.Float, false, 0), (4, GLEnum.Short, true, 16), (4, GLEnum.UnsignedByte, true, 24) };
		private void BindPlants(ObjCache c) {
			if (_vaoPlants == 0) {
				Gl.BindVertexArray(_vaoPlants = MakePackedVao(true));
				for (uint i = 0; i < 3; i++) {
					var (size, type, unit, at) = PlantFormat[i];
					Gl.EnableVertexAttribArray(8 + i);
					if (_splitFormat) { Gl.VertexAttribFormat(8 + i, size, (VertexAttribType)type, unit, at); Gl.VertexAttribBinding(8 + i, 2); }
					else Gl.VertexAttribDivisor(8 + i, 1);
				}
				if (_splitFormat) Gl.VertexBindingDivisor(2, 1);
				Gl.BindVertexArray(0);
				_boundVao = 0;
			}
			BindMesh(c.Mesh!, false, _vaoPlants);
		}
		private unsafe void DrawPlants(ref DrawCount category, ObjCache c, int start, int count, List<(int First, int Count)> ranges) {
			var m = c.Mesh!;
			if (!_splitFormat) Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _plantVbo);
			foreach (var (first, n) in ranges) {
				nint offset = (nint)first * Plant.Bytes;
				if (_splitFormat) Gl.BindVertexBuffer(2, _plantVbo, offset, Plant.Bytes);
				else for (uint i = 0; i < 3; i++) {
					var (size, type, unit, at) = PlantFormat[i];
					Gl.VertexAttribPointer(8 + i, size, (VertexAttribPointerType)type, unit, Plant.Bytes, (void*)(offset + (nint)at));
				}
				CountDraw(ref category, count * n);
				_counts.Plants += n; _counts.PlantDraws++;
				if (m.IndexBytes > 0) Gl.DrawElementsInstanced(PrimitiveType.Triangles, (uint)count, m.IndexSize == 2 ? DrawElementsType.UnsignedShort : DrawElementsType.UnsignedInt, (void*)((nint)start * m.IndexSize), (uint)n);
				else Gl.DrawArraysInstanced(PrimitiveType.Triangles, start, (uint)count, (uint)n);
			}
		}

		// ── shadows ──
		// ranges of the blocks in the light box, by their distance to the camera
		private ulong CastPlants(Lua3DScene s, bool map = false) {
			_plantCasts.Clear();
			ulong sum = 0;
			foreach (var sc in s._scatters) {
				if (!sc.Visible || !sc.Shadows || !_plantSets.TryGetValue(sc, out var set) || set.Rev != sc.FieldRev || set.Levels.Length != sc.Levels.Length) continue;
				foreach (var l in set.Levels) l.Cast.Clear();
				double reach = Math.Min(sc.ShadowDistance, sc.Distance);
				bool any = false;
				foreach (ref readonly var b in sc.Field.Blocks.AsSpan()) {
					var (near, far) = b.Distance(s._camX, s._camY, s._camZ);
					if (near >= reach) continue;
					double r = sc.Around * b.Size * 1.3;
					if (!BoxInLight(b.X, b.Y, b.Z, b.Hx + r, b.Hy + r, b.Hz + r)) continue;
					int level = 0;
					while (level < sc.Levels.Length - 1 && (near + far) / 2 >= sc.Levels[level].End) level++;
					while (level > 0 && !sc.Levels[level].Ready) level--;
					int n = b.Shown(near, sc.Distance, sc.Thin);
					if (n == 0 || sc.Levels[level].Stand.N == 0) continue;
					var to = set.Levels[level].Cast;
					if (to.Count > 0 && to[^1] is var last && last.First + last.Count == b.First) to[^1] = (last.First, last.Count + n);
					else to.Add((b.First, n));
					any = true;
				}
				if (!any) continue;
				ulong h = Mix(set.Vbo, (uint)set.Rev);
				foreach (var l in set.Levels) {
					if (l.Cast.Count == 0) continue;
					_plantCasts.Add((sc, set, l));
					var o = l.Of.Stand; var c = EnsureObj(o);
					h = LookHash(s, o, c, Mix(Mix(h, l.Block), (uint)c.Serial));
					if (o.Mesh != null) h = Mix(h, (uint)o.Mesh.Version);
					foreach (var (first, n) in l.Cast) h = Mix(h, (ulong)first << 32 | (uint)n);
				}
				foreach (float f in set.Levels[0].Sent.AsSpan(8, 8)) h = Mix(h, (uint)BitConverter.SingleToInt32Bits(f));
				if (sc.Moves) {
					h = Mix(h, (uint)BitConverter.SingleToInt32Bits((float)s._shaderTime));
					for (int i = 0; i < sc.Pushes * 4; i++) h = Mix(h, (uint)BitConverter.SingleToInt32Bits(sc.Push[i]));
				}
				sum += h;
				if (!map) continue;
				if (sc.Moves) _sigDyn = Mix(_sigDyn, h); else _sigStatic = Mix(_sigStatic, h);
				if (sc.Moves) { _dynRects.Clear(); _dynRects.Add(new SRect { X1 = SHADOW_SIZE, Y1 = SHADOW_SIZE }); }
			}
			return sum;
		}
		private void GatherPlantCasts(Lua3DScene s) { if (s._scatters.Count > 0) CastPlants(s, true); else _plantCasts.Clear(); }

		private sealed class PlantDepth { internal readonly LookDepth D = new(); internal uint Block = uint.MaxValue; internal int Card, CardBall, CardEye; internal bool Asked, Failed; internal string Vs = "", Fs = ""; }
		private readonly PlantDepth?[] _plantDepth = new PlantDepth?[2];
		internal static (string Vs, string Fs) PlantDepthSource(bool card) {
			static string With(string src, string defines) { int top = src.IndexOf('\n') + 1; return src[..top] + defines + src[top..]; }
			string far = card ? "#define IMPOSTOR\n" : "";
			return (With(LookDepthVertex, "#define INSTANCED\n#define SCATTER\n" + far), With(Ascii(ShaderSources.Full("depth_mat.frag")), far));
		}
		private PlantDepth? PlantDepthFor(bool card) {
			ref var p = ref _plantDepth[card ? 1 : 0];
			if (p == null) { p = new(); (p.Vs, p.Fs) = PlantDepthSource(card); }
			if (p.D.Id != 0) return p;
			if (p.Failed || Waits(SharedBuilds, p.Vs, p.Fs, ref p.Asked)) return null;
			try {
				uint id = p.D.Id = CachedProg(p.Vs, p.Fs);
				LocateDepth(p.D);
				p.Block = Gl.GetUniformBlockIndex(id, "Scatter");
				p.Card = Gl.GetUniformLocation(id, "uCard"); p.CardBall = Gl.GetUniformLocation(id, "uCardBall"); p.CardEye = Gl.GetUniformLocation(id, "uCardEye");
				return p;
			} catch (Exception e) {
				p.Failed = true; p.D.Id = 0;
				LastShaderError = "shadows of plants: " + e.Message;
				Trace.TraceError("The shadow program of plants failed: " + e);
				return null;
			}
		}
		// place of the lamp, or with w 0 the way to the sun
		private Vector4 LightEye() {
			var m = _lightVP;
			if (!Matrix4x4.Invert(new Matrix4x4(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]), out var back)) return new(0, 1, 0, 0);
			var e = Vector4.Transform(new Vector4(0, 0, 1, 0), back);
			var way = new Vector3(e.X, e.Y, e.Z);
			return Math.Abs(e.W) > 1e-6f * way.Length() ? new(way / e.W, 1) : new(-Vector3.Normalize(way), 0);
		}
		private void DepthPlants(Lua3DScene s, bool statics, bool dynamics) {
			if (_plantCasts.Count == 0) return;
			PlantDepth? now = null;
			Vector4 eye = default;
			foreach (var (sc, set, l) in _plantCasts) {
				if (sc.Moves ? !dynamics : !statics) continue;
				var o = l.Of.Stand; var c = EnsureObj(o);
				PlantDepth? bound = null;
				foreach (var bt in c.Batches) {
					var casts = CastOf(s, o, bt, out var m, out int texture, out float opacity, out float cutoff);
					if (casts == Casts.Nothing || m == null) continue;
					Gl.ActiveTexture(TextureUnit.Texture0);
					uint tex = casts == Casts.Cut ? MapFor(s, texture, out _) : 0;
					if (tex == 0) { if (l.Of.Card != null) continue; tex = WhiteTex(); opacity = 1; cutoff = 0; }
					if (PlantDepthFor(l.Of.Card != null) is not { } p) break;
					var d = p.D;
					if (p != now) {
						if (now == null && GraphicsInfo.Backend == "gl") DrawNothing();   // the program before may not have drawn
						now = p;
						UseProgram(d.Id);
						if (p.Block != uint.MaxValue) Gl.UniformBlockBinding(d.Id, p.Block, BLOCK_SCATTER);
						UniformMatrix4(d.LightVP, 1, false, (ReadOnlySpan<float>)_lightVP);
						Uniform1(d.Tex, 0); Uniform1(d.Time, (float)s._shaderTime);
						Uniform4(d.ShadeL, 0f, 0f, 0f, 0f);
						if (p.CardEye >= 0) { eye = LightEye(); Uniform4(p.CardEye, eye.X, eye.Y, eye.Z, eye.W); }
					}
					if (bound != p) {
						bound = p;
						Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_SCATTER, l.Block);
						_plantVbo = set.Vbo;
						BindPlants(c);
						UniformMatrix4(d.Model, 1, false, (ReadOnlySpan<float>)ModelMatrix(o.Transform));
						UniformMatrix3(d.NormalMat, 1, false, (ReadOnlySpan<float>)(o.Transform == null ? _ident3 : NormalMatrix(o.Transform, _nmtx)));
						SendUnpack(d.Unpack, o);
						if (p.Card >= 0) SendCard(texture, p.Card, p.CardBall);
					}
					ref var part = ref o.Mesh!.Parts[bt.Part];
					SendUv(d.UvUnpack, part); Uniform4(d.Uv2Unpack, part.U2o, part.V2o, part.Uv2Step, 0f);
					var (a, b) = DepthUv(s, o, m);
					Uniform4(d.UvA, a.X, a.Y, a.Z, a.W); Uniform4(d.UvB, b.X, b.Y, b.Z, 0f);
					Uniform2(d.Cut, opacity, cutoff);
					BindTexture(tex);
					DrawPlants(ref _counts.Shadows, c, bt.Start, bt.Count, l.Cast);
				}
			}
			if (now != null) UseVao(_vao);
		}

		// ── start-up ──
		private void WantPlants(Lua3DScene s, bool shadows, Action<Material, MatBits, int, bool, bool> add) {
			bool cards = false, plants = false;
			foreach (var sc in s._scatters) foreach (var l in sc.Levels) {
				var o = l.Stand;
				if (o.Mesh == null) continue;
				if (l.Card != null) cards = true; else plants = true;
				for (int i = 0; i < (o.MeshParts?.Length ?? o.Mesh.Parts.Length); i++) {
					int at = o.MeshParts?[i] ?? i;
					ref var part = ref o.Mesh.Parts[at];
					if (o.LookOf(at) is not { Blends: false } m) continue;
					var batch = PlantBits(BatchBits(s, o, part.Solid, part.Lacks)) | MatBits.Instanced;
					int texture = part.Solid ? 0 : TexOfPart(o, part);
					bool lit = s._useLights && o.Lit;
					add(m, batch, texture, lit, part.Solid); add(m, batch | MatBits.Fade, texture, lit, part.Solid);
				}
			}
			foreach (var card in s._impostors) {
				add(card.material, MatBits.Impostor | MatBits.Instanced, card.Texture, s._useLights, false);
				add(card.material, MatBits.Impostor | MatBits.Instanced | MatBits.Fade, card.Texture, s._useLights, false);
			}
			if (!shadows) return;
			if (plants) { var (vs, fs) = PlantDepthSource(false); Want(vs, fs); }
			if (cards) { var (vs, fs) = PlantDepthSource(true); Want(vs, fs); }
		}

		// ── life ──
		private static IEnumerable<SceneObject> PlantStands(Lua3DScene s) {
			foreach (var sc in s._scatters) foreach (var l in sc.Levels) yield return l.Stand;
			foreach (var card in s._impostors) yield return card.Stand;
		}
		private void FreeSet(PlantSet set) {
			if (set.Vbo != 0) Gl.DeleteBuffer(set.Vbo);
			foreach (var l in set.Levels) if (l.Block != 0) Gl.DeleteBuffer(l.Block);
		}
		internal void DropPlants(Scatter s) {
			if (_plantSets.Remove(s, out var set)) FreeSet(set);
			_plantDraws.Clear(); _plantCasts.Clear();
		}
		private void FreePlants() {
			foreach (var set in _plantSets.Values) FreeSet(set);
			_plantSets.Clear(); _plantDraws.Clear(); _plantCasts.Clear();
			if (_vaoPlants != 0) { Gl.DeleteVertexArray(_vaoPlants); _vaoPlants = 0; ForgetVao(); }
		}
		private long PlantBytes() {
			long bytes = 0;
			foreach (var set in _plantSets.Values) bytes += set.Bytes + 4L * Scatter.FLOATS * set.Levels.Length;
			return bytes;
		}
	}
}
