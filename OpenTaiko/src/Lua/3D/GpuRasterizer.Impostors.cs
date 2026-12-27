using System;
using System.Collections.Generic;
using System.Diagnostics;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// draws the pictures of CreateImpostor
	internal sealed partial class GpuRasterizer {
		private sealed class CardAtlas {
			internal Impostor Of = null!;
			internal int Rev = -1, FailedRev = -1, Size;
			internal int WaitRev = -1, Waited;           // frames spent on its textures
			internal uint ColorTex, MoreTex;             // colour and cover, normal and depth
			internal uint Color => Rev >= 0 ? ColorTex : 0;
			internal uint More => Rev >= 0 ? MoreTex : 0;
		}
		private readonly Dictionary<int, CardAtlas> _cards = new();
		private readonly Dictionary<MatKey, LookProgram> _captures = new();
		private bool _capture;       // the running draws go into an atlas
		private LookProgram? _captureLate;   // being built, no atlas is made before it is ready

		private CardAtlas? CardOf(int texture) => _cards.TryGetValue(texture, out var card) && card.Rev >= 0 ? card : null;
		internal bool CardReady(Impostor card) => CardOf(card.Texture) != null;
		private void SendCard(int texture, int card, int ball) {
			if (!_cards.TryGetValue(texture, out var a)) return;
			var i = a.Of;
			Uniform4(card, (float)i.Views, i.Half ? 1f : 0f, (float)(i.Size / i.Views), 0f);
			Uniform4(ball, i.X, i.Y, i.Z, i.Radius);
		}

		// ── programs ──
		private const MatBits CAPTURE = MatBits.Lit | MatBits.Foliage | MatBits.NormalMap | MatBits.OrmMap | MatBits.Cutout | MatBits.Dither | MatBits.OneSide | MatBits.Uvx | MatBits.Tangents | MatBits.Uv2 | MatBits.VColor
			| MatBits.Layers | MatBits.Detail | MatBits.Height | MatBits.Frame | MatBits.Displace | MatBits.Masks;
		private const string CARD_OUT = """
			layout(location=0) out vec4 frag; layout(location=1) out vec4 oMore;
			void cardOut(vec3 color, vec3 normal){
			    frag = vec4(max(color, vec3(0.0)), 1.0);
			    oMore = vec4(normal * 0.5 + 0.5, clamp(-vCamZ * uA, -1.0, 1.0) * 0.5 + 0.5);
			}

			""";
		/// <summary>A material fragment source that writes the pictures of an impostor in place of the light.</summary>
		internal static string CaptureSource(string fragment) =>
			fragment.Replace("out vec4 frag;", CARD_OUT.Replace("\r", "")).Replace("    slotSurface(s);", "    slotSurface(s); cardOut(s.color * max(s.shade, 0.0), unit(s.normal, N0)); return;");
		private LookProgram? CaptureFor(Material m, MatKey key) {
			var code = m.Snippets is { Error: "" } fine ? fine : null;
			key = new MatKey(key.Bits & (ulong)CAPTURE, code != null ? key.Code : 0);
			if (!_captures.TryGetValue(key, out var p))
				_captures[key] = p = new LookProgram { Key = key, Code = code, Vs = LookSource("material.vert", key, code), Fs = CaptureSource(LookSource("material.frag", key, code)) };
			if (p.Id != 0) return p;
			if (p.Failed) throw new InvalidOperationException(p.Log);
			if (Waits(SharedBuilds, p.Vs, p.Fs, ref p.Asked)) { _captureLate = p; return null; }
			try { p.Id = CachedProg(p.Vs, p.Fs); Locate(p); return p; }
			catch (Exception e) { p.Failed = true; p.Id = 0; p.Log = e.Message; throw; }
		}

		// ── pictures ──
		// before the frame: a missing atlas, one per frame at most after the first
		private void StepImpostors(Lua3DScene s) {
			if (s._impostors.Count == 0) return;
			bool drew = false;
			foreach (var card in s._impostors) {
				if (!_cards.TryGetValue(card.Texture, out var a)) _cards[card.Texture] = a = new CardAtlas { Of = card };
				if (a.Rev == card.Rev || a.FailedRev == card.Rev || drew && _frame > 2) continue;
				if (card.Radius <= 0 && !card.Measure() || card.Stand.N == 0) continue;
				_scene = s;
				try { drew |= DrawCard(s, card, a); }
				catch (Exception e) {
					a.FailedRev = card.Rev;
					LastShaderError = "impostor: " + e.Message;
					Trace.TraceError("The pictures of an impostor could not be made.\n" + e);
				}
			}
		}
		private const int CARD_WAIT = 600;   // frames, for textures that never come
		private bool CardWaits(Lua3DScene s, Impostor card, CardAtlas a) {
			var o = card.Stand; bool waits = false; int tile = card.Size / card.Views;
			if (a.WaitRev != card.Rev) (a.WaitRev, a.Waited) = (card.Rev, 0);
			if (s._texLimit > 0) NoteBatches(s, o, tile / (2.0 * card.Radius) * (o.Transform == null ? 1 : SceneObject.MaxStretch(o.Transform)), tile);
			foreach (var bt in EnsureObj(o).Batches) {
				if (LookOf(o, bt) is not { } m) continue;
				int id = m.MapOn(0) ? m.Maps[0].Tex : bt.Plain || bt.Pal ? -1 : bt.TexId;
				Gl.ActiveTexture(TextureUnit.Texture0);
				if (id >= 0) waits |= MapWaits(s, id, true);
				for (int i = 1; i <= 2; i++) if (m.MapOn(i)) waits |= MapWaits(s, m.Maps[i].Tex, false);
			}
			return waits && ++a.Waited < CARD_WAIT;
		}
		// still loading, or with fewer levels than planned
		private bool MapWaits(Lua3DScene s, int id, bool colour) {
			if ((colour ? MapFor(s, id, out _) : TexFor(s, id)) == 0) return HasTex(s, id) || s._tex.TryGetValue(id, out var e) && e.W > 0;
			return Streaming(s, id) && (_streams.TryGetValue((id, colour), out var t) || _streams.TryGetValue((id, false), out t)) && !t.Whole && !t.Failed && t.Skip > t.Goal;
		}
		private unsafe uint CardTexture(InternalFormat format, int size, int levels) {
			uint tex = Gl.GenTexture();
			BindTexture(tex);
			Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)format, (uint)size, (uint)size, 0, PixelFormat.Rgba, PixelType.UnsignedByte, (void*)0);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.LinearMipmapLinear);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMaxLevel, levels);   // smaller ones mix the views
			return tex;
		}
		// mip levels of an atlas, a view keeps 8 pixels
		private static int CardLevels(int pixels) => Math.Max(0, System.Numerics.BitOperations.Log2((uint)Math.Max(pixels / 8, 1)));

		private bool DrawCard(Lua3DScene s, Impostor card, CardAtlas a) {
			var o = card.Stand;
			if (CardWaits(s, card, a)) return false;
			if (_captureLate is { Id: 0, Failed: false } late && Waits(SharedBuilds, late.Vs, late.Fs, ref late.Asked)) return false;
			int tile = card.Size / card.Views;
			uint fbo = Gl.GenFramebuffer(), depth = Gl.GenRenderbuffer(), view = Gl.GenBuffer(), lights = Gl.GenBuffer(), color = 0, more = 0;
			var (shade, screenOn, frame, flip, copies) = (_shade, _screenOn, _lookFrame, _lookFlip, _copies);
			bool done = false;
			HoldTime(true);
			try {
				Gl.ActiveTexture(TextureUnit.Texture0);
				color = CardTexture(InternalFormat.Srgb8Alpha8, card.Size, CardLevels(tile));
				more = CardTexture(InternalFormat.Rgba8, card.Size, CardLevels(tile));
				BindTexture(0);
				Gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, depth);
				Gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.DepthComponent24, (uint)card.Size, (uint)card.Size);
				GlPass.Target(Gl, fbo, card.Size, card.Size);
				Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, color, 0);
				Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment1, TextureTarget.Texture2D, more, 0);
				Gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, depth);
				Gl.DrawBuffers(2, stackalloc GLEnum[] { GLEnum.ColorAttachment0, GLEnum.ColorAttachment1 });
				if (Gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != GLEnum.FramebufferComplete) throw new InvalidOperationException($"no target of {card.Size} pixels");
				Gl.ClearColor(0f, 0f, 0f, 0f); Gl.DepthMask(true);
				Gl.Clear((uint)(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit));
				GlPass.DepthTested(Gl); GlPass.Opaque(Gl); Gl.Disable(EnableCap.CullFace);

				_shade = 0; _screenOn = false; _lookFrame = 0; _lookFlip = false; _copies = null; _capture = true;
				_lookProg = null; _lookMat = null; _lookUnits = 0; _lookUser = 0;
				var v = new float[_viewData.Length];
				SendBlock(lights, new float[_lightData.Length]);
				_copyLate = false;
				for (int y = 0; y < card.Views && !_copyLate; y++) for (int x = 0; x < card.Views && !_copyLate; x++) {
					CardView(v, card, x, y);
					SendBlock(view, v);
					Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_VIEW, view);
					Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_LIGHTS, lights);
					Gl.Viewport(x * tile, y * tile, (uint)tile, (uint)tile);
					DrawLookBatches(s, o, 1, LookPart.Opaque, 0, int.MaxValue, false, 0);
				}
				if (_copyLate) return false;   // programs are still building
				Gl.ActiveTexture(TextureUnit.Texture0);
				foreach (uint tex in stackalloc[] { color, more }) { BindTexture(tex); Gl.GenerateMipmap(TextureTarget.Texture2D); }
				BindTexture(0);
				if (a.ColorTex != 0) { Gl.DeleteTexture(a.ColorTex); Gl.DeleteTexture(a.MoreTex); }
				(a.ColorTex, a.MoreTex, a.Rev, a.Size) = (color, more, card.Rev, card.Size);
				return done = true;
			} finally {
				(_shade, _screenOn, _lookFrame, _lookFlip, _copies, _capture) = (shade, screenOn, frame, flip, copies, false);
				_lookProg = null; _lookMat = null; _lookUnits = 0; _lookDirty = true;
				Gl.ActiveTexture(TextureUnit.Texture0);
				UseProgram(0); UseVao(_vao);
				Gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
				Gl.DeleteFramebuffer(fbo); Gl.DeleteRenderbuffer(depth); Gl.DeleteBuffer(view); Gl.DeleteBuffer(lights);
				if (!done) { if (color != 0) Gl.DeleteTexture(color); if (more != 0) Gl.DeleteTexture(more); }
				HoldTime(false);
			}
		}
		// the View block of one picture: parallel rays, the ball fills it
		private static void CardView(float[] v, Impostor card, int x, int y) {
			var d = Impostor.Way(x / (card.Views - 1.0), y / (card.Views - 1.0), card.Half);
			void Put(int at, double a, double b, double c, double w) { v[at] = (float)a; v[at + 1] = (float)b; v[at + 2] = (float)c; v[at + 3] = (float)w; }
			double l = Math.Sqrt(d.X * d.X + d.Z * d.Z), one = 1.0 / card.Radius, pixels = card.Size / card.Views;
			var r = Math.Abs(d.Y) > 0.9999 ? (X: 1.0, Y: 0.0, Z: 0.0) : (X: d.Z / l, Y: 0.0, Z: -d.X / l);
			Put(0, card.X, card.Y, card.Z, 0);
			Put(4, r.X, r.Y, r.Z, one);
			Put(8, d.Y * r.Z - d.Z * r.Y, d.Z * r.X - d.X * r.Z, d.X * r.Y - d.Y * r.X, one);
			Put(12, -d.X, -d.Y, -d.Z, one);
			Put(16, 0, 0, 0, -1e30);
			Put(52, pixels, pixels, 1 / pixels, 1 / pixels);
			Put(56, 0, 1, 0, 0);
		}

		// ── life ──
		internal void DropCard(int texture) {
			if (!_cards.Remove(texture, out var a) || a.ColorTex == 0) return;
			Gl.DeleteTexture(a.ColorTex); Gl.DeleteTexture(a.MoreTex);
		}
		private void FreeCards() {
			foreach (int id in new List<int>(_cards.Keys)) DropCard(id);
			_captures.Clear(); _plantDepth[0] = _plantDepth[1] = null;   // the programs stay in s_progCache
		}
		private long CardBytes() {
			long bytes = 0;
			foreach (var a in _cards.Values) if (a.ColorTex != 0) bytes += 2 * 4L * a.Size * a.Size * 4 / 3;
			return bytes;
		}
	}
}
