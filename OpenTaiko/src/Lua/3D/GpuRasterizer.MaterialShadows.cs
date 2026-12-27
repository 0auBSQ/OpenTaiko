using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// shadows of objects with a material
	internal sealed partial class GpuRasterizer {
		private sealed class LookDepth { internal uint Id; internal int LightVP, Model, NormalMat, UvA, UvB, Time, Unpack, UvUnpack, Uv2Unpack, ShadeL, Tex, Cut; internal FrameLoc Frame; internal SkinLoc Skin; internal uint User = uint.MaxValue, Mat = uint.MaxValue; internal int Layers = -1; internal bool SeesCamera => Frame.Cam >= 0 || Frame.R >= 0 || Frame.U >= 0 || Frame.F >= 0; }
		private LookDepth? _lookDepth;

		private enum Casts { Nothing, Solid, Cut }
		private Casts CastOf(Lua3DScene s, SceneObject o, in OBatch bt, out Material? m, out int texture, out float opacity, out float cutoff) {
			m = LookOf(o, bt); opacity = 1; cutoff = 0;
			texture = bt.Plain || bt.Pal ? -1 : m?.MapOn(0) == true ? m.Maps[0].Tex : bt.TexId;
			if (m == null) {
				cutoff = 0.5f;
				if (!bt.Plain && !bt.Pal && !HasTex(s, bt.TexId)) return Casts.Nothing;
				return texture >= 0 && HasHoles(s, texture) ? Casts.Cut : Casts.Solid;
			}
			if (m.Blends && !o.CastAsked) return Casts.Nothing;
			if (m.Alpha == 1) return Casts.Solid;
			if (m.Alpha is 0 or 2) { opacity = (float)m.Opacity; cutoff = (float)m.Cutoff; }
			if (m.Blends) { opacity = 1; cutoff = 0.5f; }
			else if (m.Alpha == 4) { opacity = (float)m.Opacity; cutoff = 0.5f; }
			bool holes = texture >= 0 && HasHoles(s, texture);
			if (m.Alpha == 0 && !holes) return Casts.Solid;
			if (holes) return HasTex(s, texture) ? Casts.Cut : Casts.Nothing;   // still loading
			return opacity < cutoff ? Casts.Nothing : Casts.Solid;
		}

		private (Vector4 A, Vector4 B) DepthUv(Lua3DScene s, SceneObject o, Material? m) {
			var (a, b) = m?.MapOn(0) == true ? Material.Rows(m.Maps[0]) : (new Vector4(1, 0, 0, 0), new Vector4(0, 1, 0, 0));
			// the scroll moves the uv in front of the map's own place
			float u = (float)(o.UvDu * s._shaderTime), v = (float)(o.UvDv * s._shaderTime);
			a.Z += a.X * u + a.Y * v; b.Z += b.X * u + b.Y * v;
			return (a, b);
		}

		private ulong LookHash(Lua3DScene s, SceneObject o, ObjCache c, ulong h) {
			static uint Bits(float f) => (uint)BitConverter.SingleToInt32Bits(f);
			foreach (var bt in c.Batches) {
				var casts = CastOf(s, o, bt, out var m, out int texture, out float opacity, out float cutoff);
				h = Mix(h, (uint)casts);
				if (casts != Casts.Nothing && MovedDepth(m, out var code, c.Mesh is SkinMesh) is { } moved) h = MovedHash(s, o, m!, code, moved, h);
				if (casts != Casts.Cut) continue;
				var (a, b) = DepthUv(s, o, m);
				h = Mix(Mix(h, Bits(opacity)), Bits(cutoff));
				for (int i = 0; i < 4; i++) h = Mix(Mix(h, Bits(a[i])), Bits(b[i]));
				if (s._tex.TryGetValue(texture, out var e)) h = Mix(Mix(h, (uint)RuntimeHelpers.GetHashCode(e)), (uint)e.Rev);
			}
			return h;
		}

		// in the plain depth program (bound), its model matrix is sent
		private void DepthLookSolid(Lua3DScene s, SceneObject o, ObjCache c) {
			int first = 0, count = 0;
			if (c.Mesh != null) { BindMesh(c.Mesh, true); SendUnpack(_uDUnpack, o); } else Bind3D(c.Vbo);
			void Flush() {
				if (count > 0) { if (c.Mesh != null) MeshTriangles(ref _counts.Shadows, c.Mesh, first, count); else Triangles(ref _counts.Shadows, first, count); }
				count = 0;
			}
			foreach (var bt in c.Batches) {
				if (CastOf(s, o, bt, out var m, out _, out _, out _) != Casts.Solid || MovedDepth(m, out _) != null) continue;
				if (count > 0 && first + count != bt.Start) Flush();
				if (count == 0) first = bt.Start;
				count += bt.Count;
			}
			Flush();
			if (c.Mesh != null) Uniform4(_uDUnpack, 0f, 0f, 0f, 0f);
		}

		private LookDepth? _lookDepthSkin;
		private LookDepth? DepthProgram(bool skinned = false) {
			ref var kept = ref skinned ? ref _lookDepthSkin : ref _lookDepth;
			if (kept != null) return kept.Id == 0 ? null : kept;
			var d = kept = new LookDepth();
			try { d.Id = CachedProg(skinned ? Skinned(LookDepthVertex) : LookDepthVertex, Ascii(ShaderSources.Full("depth_mat.frag"))); }
			catch (Exception e) {
				LastShaderError = "material shadow: " + e.Message;
				System.Diagnostics.Trace.TraceError("The shadow program of materials failed to compile: " + e);
				return null;
			}
			LocateDepth(d);
			return d;
		}
		private void LocateDepth(LookDepth d) {
			int g(string n) => Gl.GetUniformLocation(d.Id, n);
			d.Skin = SkinLoc.Of(Gl, d.Id);
			d.Frame = FrameLoc.Of(Gl, d.Id); d.User = Gl.GetUniformBlockIndex(d.Id, "User");
			d.Mat = Gl.GetUniformBlockIndex(d.Id, "Mat"); d.Layers = g("uLayers");
			d.LightVP = g("uLightVP"); d.Model = g("uModel"); d.NormalMat = g("uNormalMat"); d.UvA = g("uUvA"); d.UvB = g("uUvB"); d.Time = g("uTime");
			d.Unpack = g("uUnpack"); d.UvUnpack = g("uUvUnpack"); d.Uv2Unpack = g("uUv2Unpack"); d.ShadeL = g("uShadeL"); d.Tex = g("uTex"); d.Cut = g("uCut");
		}
		private static string LookDepthVertex => Ascii(ShaderSources.Full("depth_mat.vert"));

		// what the plain depth program cannot draw: holes, moved vertices, and everything while it holds a Bend hook
		private void DepthLooks(Lua3DScene s, bool statics, bool dynamics) {
			LookDepth? now = null; Material? map = null;
			_lookUser = 0;
			void All(List<(SceneObject o, ObjCache c, bool solid)> objs) {
				foreach (var (o, c, _) in objs) {
					if (!o.HasLook) continue;
					LookDepth? sent = null;
					foreach (var bt in c.Batches) {
						var casts = CastOf(s, o, bt, out var m, out int texture, out float opacity, out float cutoff);
						if (casts == Casts.Nothing) continue;
						bool skinned = c.Mesh is SkinMesh;
						var moved = MovedDepth(m, out var code, skinned);
						if (casts == Casts.Solid && !_bent && moved == null) continue;
						if ((moved ?? DepthProgram(skinned)) is not { } d) continue;
						if (d != now) {
							if (now == null && GraphicsInfo.Backend == "gl") DrawNothing();   // the program before may not have drawn
							now = d;
							UseProgram(d.Id);
							if (d.User != uint.MaxValue) Gl.UniformBlockBinding(d.Id, d.User, BLOCK_USER);
							if (d.Mat != uint.MaxValue) { Gl.UniformBlockBinding(d.Id, d.Mat, BLOCK_MAT); Uniform1(d.Layers, 4); }
							UniformMatrix4(d.LightVP, 1, false, (ReadOnlySpan<float>)_lightVP);
							Uniform1(d.Tex, 0); Uniform1(d.Time, (float)s._shaderTime);
							Uniform4(d.ShadeL, 0f, 0f, 0f, 0f);
							if (moved != null) SetCamera(d.Frame, s);
						}
						if (moved != null && code != null) BindUser(o, c, m!, code);
						if (d.Mat != uint.MaxValue && map != m) BindPushed(s, map = m!);
						Gl.ActiveTexture(TextureUnit.Texture0);
						uint tex = casts != Casts.Cut ? 0 : m != null ? MapFor(s, texture, out _) : AlphaFor(s, texture);   // one copy, the material's
						if (tex == 0) { tex = WhiteTex(); opacity = 1; cutoff = 0; }
						if (sent != d) {
							sent = d;
							UniformMatrix4(d.Model, 1, false, (ReadOnlySpan<float>)ModelMatrix(o.Transform));
							UniformMatrix3(d.NormalMat, 1, false, (ReadOnlySpan<float>)(o.Transform == null ? _ident3 : NormalMatrix(o.Transform, _nmtx)));
							if (c.Mesh != null) { BindMesh(c.Mesh, false); SendUnpack(d.Unpack, o); }
							else { Bind3D(c.Vbo); Uniform4(d.Unpack, 0f, 0f, 0f, 0f); Uniform4(d.UvUnpack, 0f, 0f, 0f, 0f); Uniform4(d.Uv2Unpack, 0f, 0f, 0f, 0f); }
						}
						if (c.Mesh != null) {
							ref var p = ref o.Mesh!.Parts[bt.Part];
							SendUv(d.UvUnpack, p); Uniform4(d.Uv2Unpack, p.U2o, p.V2o, p.Uv2Step, 0f);
							if (skinned) SendSkin(d.Skin, o, bt.Part);
						}
						var (a, b) = DepthUv(s, o, m);
						Uniform4(d.UvA, a.X, a.Y, a.Z, a.W); Uniform4(d.UvB, b.X, b.Y, b.Z, 0f);
						Uniform2(d.Cut, opacity, cutoff);
						BindTexture(tex);
						if (c.Mesh != null) MeshTriangles(ref _counts.Shadows, c.Mesh, bt.Start, bt.Count); else Triangles(ref _counts.Shadows, bt.Start, bt.Count);
					}
				}
			}
			if (statics) All(_shadowObjs);
			if (dynamics) All(_shadowDyn);
		}
	}
}
