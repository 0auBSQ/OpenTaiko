using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// baked light on the card: pages, places, probes
	internal sealed partial class GpuRasterizer {
		private sealed class BakePage {
			internal Lua3DScene Scene = null!;
			internal uint Tex;               // 0: probes only
			internal int W, H, Layers, Row;
			internal long Bytes, Sent;       // Sent: time, 0 until all rows are on the card
		}
		private readonly Dictionary<LoadedBake, BakePage> _bakePages = new();
		private readonly Dictionary<LoadedBake, Build[]> _bakeBuilds = new();   // programs it is drawn with, until it is shown
		private const int BAKE_SIDE = 2048, BAKE_WAIT = 30;   // seconds, for its programs
		private const MatBits BAKED = MatBits.Lmap | MatBits.Probes;

		// ── from file to picture ──
		private void StepBakes(Lua3DScene s) {
			for (int i = 0; i < s._bakes.Count; i++) {
				var b = s._bakes[i];
				if (b.Stage == BakeStage.Read && s.HasMet(b)) OpenPage(s, b);
				if (b.Stage != BakeStage.Sending || !_bakePages.TryGetValue(b, out var page) || !SendPage(b, page)) continue;
				if (page.Sent == 0) page.Sent = Stopwatch.GetTimestamp();
				if ((BuildsLooks() || BuildsNext(_bakeBuilds.GetValueOrDefault(b))) && Stopwatch.GetElapsedTime(page.Sent).TotalSeconds < BAKE_WAIT) continue;
				_bakeBuilds.Remove(b);
				b.Stage = BakeStage.Ready;
				s.ShowBake(b);
			}
		}
		private static BakeImage? PageOf(LoadedBake b) => b.Data.Images.Find(i => i.Name == "light");
		private static int TexelBytes(BakeFormat f) => f == BakeFormat.Rgb9E5 ? 4 : 8;

		private void OpenPage(Lua3DScene s, LoadedBake b) {
			DropPage(b);
			var page = new BakePage { Scene = s };
			if (PageOf(b) is { } image) {
				(page.W, page.H, page.Layers) = (image.W, image.H, image.Layers);
				page.Bytes = (long)image.W * image.H * image.Layers * TexelBytes(image.Format);
				if (image.W is < 1 or > BAKE_SIDE || image.H is < 1 or > BAKE_SIDE || image.Layers is < 1 or > 3 || image.Layers > (b.Data.Shaded.Count > 0 ? 3 : 2) || b.Data.Shaded.Count > 3 || image.Bytes == null || image.Bytes.LongLength < page.Bytes) {
					FailBake(b, $"a page of {image.W}x{image.H}x{image.Layers} cannot be shown");
					return;
				}
				page.Tex = Gl.GenTexture();
				Gl.ActiveTexture(TextureUnit.Texture0);
				Gl.BindTexture(TextureTarget.Texture2DArray, page.Tex);
				var format = image.Format == BakeFormat.Rgb9E5 ? InternalFormat.Rgb9E5 : InternalFormat.Rgba16f;
				Gl.TexStorage3D(TextureTarget.Texture2DArray, 1, (SizedInternalFormat)format, (uint)image.W, (uint)image.H, (uint)image.Layers);
				void Set(TextureParameterName name, GLEnum value) => Gl.TexParameter(TextureTarget.Texture2DArray, name, (int)value);
				Set(TextureParameterName.TextureMinFilter, GLEnum.Linear); Set(TextureParameterName.TextureMagFilter, GLEnum.Linear);
				Set(TextureParameterName.TextureWrapS, GLEnum.ClampToEdge); Set(TextureParameterName.TextureWrapT, GLEnum.ClampToEdge);
				Gl.BindTexture(TextureTarget.Texture2DArray, 0);
				NewUpload();
			}
			_bakePages[b] = page;
			b.Stage = BakeStage.Sending;
			if (GraphicsInfo.ParallelCompile && _bakeBuilds.ContainsKey(b)) return;
			GatherPending(s);
			if (GraphicsInfo.ParallelCompile) foreach (var build in _wanted) build.Start();
			_wanted.Clear();
		}
		private void FailBake(LoadedBake b, string why) {
			DropBake(b);
			b.Stage = BakeStage.Failed;
			Trace.TraceError($"bake {b.File}: {why}");
		}

		// true: all rows are on the card
		private unsafe bool SendPage(LoadedBake b, BakePage page) {
			if (page.Tex == 0 || page.Row == page.H * page.Layers) return true;
			var image = PageOf(b)!;
			int bytes = page.W * TexelBytes(image.Format);
			long room = UPLOAD_BYTES - _counts.RetainedBytes - _counts.TextureBytes - _warmBytes;
			int left = (int)Math.Min(Math.Max(room / bytes, 16), page.H * page.Layers);
			bool shared = image.Format == BakeFormat.Rgb9E5;
			Gl.ActiveTexture(TextureUnit.Texture0);
			Gl.BindTexture(TextureTarget.Texture2DArray, page.Tex);
			fixed (byte* p = image.Bytes)
				while (left > 0 && page.Row < page.H * page.Layers) {
					int y = page.Row % page.H, rows = Math.Min(left, page.H - y);
					Gl.TexSubImage3D(TextureTarget.Texture2DArray, 0, 0, y, page.Row / page.H, (uint)page.W, (uint)rows, 1,
						shared ? PixelFormat.Rgb : PixelFormat.Rgba, shared ? PixelType.UnsignedInt5999Rev : PixelType.HalfFloat, p + (long)page.Row * bytes);
					page.Row += rows; left -= rows;
					CountTexture((long)rows * bytes);
				}
			Gl.BindTexture(TextureTarget.Texture2DArray, 0);
			if (page.Row < page.H * page.Layers) return false;
			if (b.Reread != null) image.Bytes = null;
			return true;
		}

		/// <summary>Takes the page of a bake off the card.</summary>
		internal void DropBake(LoadedBake b) { _bakeBuilds.Remove(b); DropPage(b); }
		private void DropPage(LoadedBake b) {
			if (_bakePages.Remove(b, out var page) && page.Tex != 0) Gl.DeleteTexture(page.Tex);
		}
		// again: the files are read again, live light until then
		private void ForgetBakes(bool again) {
			if (_bakePages.Count == 0) return;
			var gone = _bakePages.ToArray();
			foreach (var (b, page) in gone) {
				DropBake(b);
				if (!again) continue;
				if (b.Reread != null) b.Reread();
				else b.Stage = PageOf(b) is { Bytes: null } ? BakeStage.Failed : BakeStage.Read;
			}
			if (again) foreach (var (b, page) in gone) page.Scene.HideBake(b);
		}
		internal long BakeBytes() { long n = 0; foreach (var p in _bakePages.Values) n += p.Bytes; return n; }
		private uint BakeTexture(Lua3DScene s) => s._bakeShown is { } b && _bakePages.TryGetValue(b, out var page) ? page.Tex : 0;

		// ── block and uniforms ──
		private readonly float[] _bakeData = new float[28];
		private uint _bakeBlock;
		private void WriteBakeBlock(Lua3DScene s) {
			var box = s._environment?.Box;
			if (BakeTexture(s) == 0 && box == null) return;
			var d = _bakeData;
			Array.Clear(d);
			if (s._bakeShown is { } b && _bakePages.TryGetValue(b, out var page)) {
				var shaded = b.Data.Shaded; int layers = page.Layers - (shaded.Count > 0 ? 1 : 0);
				d[0] = layers - 1;
				if (page.Tex != 0 && layers > 0) for (int i = 0; i < shaded.Count; i++) { d[1] = layers; shaded[i].CopyTo(d, 16 + i * 4); d[19 + i * 4] = 1; }
			}
			if (box is { } room && _env is { Front: not 0, FrontAt: { W: > 0 } at }) {
				room.Min.CopyTo(d, 4); room.Max.CopyTo(d, 8); at.CopyTo(d, 12);
			}
			if (_bakeBlock == 0) _bakeBlock = Gl.GenBuffer();
			SendBlock(_bakeBlock, d);
		}
		// has: attributes of the batch
		private static MatBits BakeBits(Lua3DScene s, SceneObject o, MatBits has) {
			if (o.OnPage && (o.UsesMesh ? (has & MatBits.Uv2) != 0 : o.Baked!.Uv2 != null)) return MatBits.Lmap;
			return ProbeLight.Of(s, o) != null ? MatBits.Probes : MatBits.None;
		}
		private void SendBaked(Lua3DScene s, SceneObject o, LookProgram p) {
			if (p.LmAt >= 0 && o.Baked is { } spot) Uniform4(p.LmAt, spot.Place.OffsetU, spot.Place.OffsetV, spot.Place.Scale, 0f);
			if (p.Probe >= 0 && ProbeLight.Of(s, o) is { } light) Uniform4(p.Probe, 4u, (ReadOnlySpan<float>)light.Rows);
		}

		// ambient of the world program for the next draw: from the probes or the scene's own
		private bool _probed;   // the bound program holds that of an object
		private Vector3 _ambSent;
		private void UAmb(Lua3DScene s, SceneObject o) {
			if (s.LightProbes == null && !_probed) return;
			if (ProbeLight.Of(s, o) is not { } p) {
				if (_probed) Uniform3(_uAmb, (float)s._ambR, (float)s._ambG, (float)s._ambB);
				_probed = false;
				return;
			}
			var amb = AmbOf(s, p);
			if (_probed && amb == _ambSent) return;
			Uniform3(_uAmb, amb.X, amb.Y, amb.Z);
			_probed = true; _ambSent = amb;
		}
		// without a direction, in the values of the world program
		private Vector3 AmbOf(Lua3DScene s, ProbeSpot p) {
			bool linear = LitLinear;
			float Mix(int row, double ambient) {
				double v = p.Rows[row * 4 + 3] * p.Weight + (linear ? ambient : LightConvert.ToLinear(ambient)) * (1 - p.Weight);
				return (float)(linear ? v : LightConvert.ToDisplay(v));
			}
			return new Vector3(Mix(0, s._ambR), Mix(1, s._ambG), Mix(2, s._ambB));
		}

		// ── second uv of quads and triangles ──
		private uint _vaoBaked;   // as _vao, attribute 4 from binding 1
		private void BindBakeUv(SceneObject o, ObjCache c) {
			if (_vaoBaked == 0) BakeLayout(_vaoBaked = MakeVao(MeshFormat, 0));
			PointBakeUv(_vaoBaked, o, c);
		}
		private void BakeLayout(uint vao) {
			UseVao(vao);
			Gl.EnableVertexAttribArray(4);
			if (_splitFormat) { Gl.VertexAttribFormat(4, 2, VertexAttribType.UnsignedShort, true, 0); Gl.VertexAttribBinding(4, 1); }
		}
		private unsafe void PointBakeUv(uint vao, SceneObject o, ObjCache c) {
			var spot = o.Baked!;
			if (c.BakeOf != spot) {
				if (c.BakeVbo == 0) c.BakeVbo = Gl.GenBuffer();
				c.BakeOf = spot;
				Gl.BindBuffer(BufferTargetARB.ArrayBuffer, c.BakeVbo);
				UploadBuffer<ushort>(BufferTargetARB.ArrayBuffer, BakeCorners(spot.Uv2!, o.Kind == 2 ? 3 : 4), BufferUsageARB.StaticDraw);
			}
			UseVao(vao);
			BindVertices(MeshFormat, c.Vbo, 0, STRIDE);
			if (_splitFormat) { Gl.BindVertexBuffer(1, c.BakeVbo, 0, 4); return; }
			Gl.BindBuffer(BufferTargetARB.ArrayBuffer, c.BakeVbo);
			Gl.VertexAttribPointer(4, 2, VertexAttribPointerType.UnsignedShort, true, 4, (void*)0);
		}
		/// <summary>uv pairs per corner to pairs per vertex, in the order of Batcher.</summary>
		internal static ushort[] BakeCorners(ushort[] uv, int corners) {
			if (corners == 3) return uv;
			ReadOnlySpan<int> order = [0, 1, 2, 0, 2, 3];
			var to = new ushort[uv.Length / 8 * 12];
			for (int q = 0, n = 0; q + 8 <= uv.Length; q += 8)
				foreach (int k in order) { to[n++] = uv[q + k * 2]; to[n++] = uv[q + k * 2 + 1]; }
			return to;
		}
		internal void DropBakeUv(SceneObject o) { if (_cache.TryGetValue(o, out var c)) DropBakeUv(c); }
		private void DropBakeUv(ObjCache c) {
			if (c.BakeVbo != 0) Gl.DeleteBuffer(c.BakeVbo);
			c.BakeVbo = 0; c.BakeOf = null;
		}

		// ── programs ahead ──
		// those of a bake on its way, as if it was shown
		private void GatherPending(Lua3DScene s) {
			foreach (var b in s._bakes) {
				if (b.Stage is BakeStage.Ready or BakeStage.Failed || !s.HasMet(b)) continue;
				var shown = s._bakeShown;
				var before = _wanted.ToArray();
				_wanted.Clear();
				bool shaded = _shadowOk && CastsShadows(s);
				s._bakeShown = b; s._bakeRevision++;
				try {
					var needs = NeedsOf(s);
					if (needs.Shadow == shaded) GatherCopies(s, needs.Ext && _extOk, needs.Shadow);
					else {   // it holds the sun
						GatherWorld(s, needs);
						if (needs.Skins && !_skinFailed) WantSkins(s, needs.Ext && _extOk, needs.Shadow, needs.Mirror);
					}
					if (needs.Shadow) GatherShadow(s);
					GatherLooks(s, needs.Shadow);
				}
				finally { s._bakeShown = shown; s._bakeRevision++; }
				var own = _bakeBuilds[b] = _wanted.ToArray();
				_wanted.Clear(); _wanted.AddRange(before);
				foreach (var build in own) if (!_wanted.Contains(build)) _wanted.Add(build);
			}
		}
		// with a page and with probes: a thing may move
		private void WantBaked(Lua3DScene s, Action<Material, MatBits, int, bool, bool, bool> add) {
			var bake = s._bakeShown;
			if (bake == null && !s.LiveBounce || !s._useLights) return;
			bool probes = s.LiveBounce || bake!.Data.Probes.Count > 0, pages = bake != null && PageOf(bake) != null;
			foreach (var (id, o) in s._objects) {
				if (!o.Lit || o.OwnShader || o.Kind < 0) continue;
				bool place = pages && bake!.Rows.ContainsKey(id);
				if (!place && !(probes && o.HasLook)) continue;
				var many = ManyBits(o);
				void Want(Material m, MatBits batch, int texture, bool solid) {
					batch &= ~BAKED;
					add(m, batch, texture, true, solid, o.Overlay);
					if (place) add(m, batch | MatBits.Lmap, texture, true, solid, o.Overlay);
					if (probes) add(m, batch | MatBits.Probes, texture, true, solid, o.Overlay);
					if (many == 0) return;
					if (place) add(m, batch | MatBits.Lmap | many, texture, true, solid, o.Overlay);
					if (probes) add(m, batch | MatBits.Probes | many, texture, true, solid, o.Overlay);
				}
				if (o.UsesMesh) {
					for (int i = 0; i < (o.MeshParts?.Length ?? o.Mesh!.Parts.Length); i++) {
						int at = o.MeshParts?[i] ?? i;
						ref var part = ref o.Mesh!.Parts[at];
						int texture = TexOfPart(o, part);
						if ((o.LookOf(at) ?? (place ? s.MatteLook(texture) : null)) is { } m) Want(m, BatchBits(s, o, part.Solid, part.Lacks), part.Solid ? 0 : texture, part.Solid);
					}
				} else if ((LookOf(o, default) ?? (place ? s.MatteLooks(o)[0] : null)) is { } m) {
					if (o.Kind is 0 or 2) TexIds(o, _foldIds); else _foldIds.Clear();
					if (_foldIds.Count == 0) Want(m, BatchBits(s, o, false), 0, false);
					foreach (int tex in _foldIds) Want(m, BatchBits(s, o, false), tex, false);
				}
			}
		}
		// true: some are not built. Takes one at each call
		private static bool BuildsNext(Build[]? builds) {
			bool left = false;
			foreach (var build in builds ?? Array.Empty<Build>()) {
				if (build.Done) continue;
				left = true;
				if (GraphicsInfo.ParallelCompile && !build.Ready) continue;
				build.Settle();
				break;
			}
			return left;
		}
		// true: programs are still on their way. Without parallel compile one is built at each call
		private bool BuildsLooks() {
			foreach (var p in _lookPrograms.Values) {
				if (p.Id != 0 || p.Failed || p.Key.Code != 0) continue;
				string source = SourceKey(p.Vs, p.Fs);
				if (IsBuilt(source) || GraphicsInfo.ParallelCompile && !SharedBuilds.ContainsKey(source)) continue;
				if (GraphicsInfo.ParallelCompile) return true;
				try { p.Id = CachedProg(p.Vs, p.Fs); Locate(p); CountLook(p); }
				catch (Exception e) { p.Id = 0; p.Failed = true; p.Log = e.Message; Trace.TraceError($"{p.Key}\n{e}"); }
				return true;
			}
			return GraphicsInfo.ParallelCompile && SharedBuilds.ContainsKey(SourceKey(LookDepthVertex, Ascii(ShaderSources.Full("depth_mat.frag"))));
		}
	}
}
