using System;
using System.Runtime.CompilerServices;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// shadows of displaced meshes
	internal sealed partial class GpuRasterizer {
		private LookDepth? _pushDepth, _pushDepthSkin;   // without code

		private static string PushedVertex {
			get {
				string src = LookDepthVertex;
				int at = src.IndexOf('\n') + 1;
				return src[..at] + "#define DISPLACE\n" + src[at..];
			}
		}
		private LookDepth? PushedDepth(Material m, bool skinned) {
			ref var kept = ref skinned ? ref _pushDepthSkin : ref _pushDepth;
			if (kept != null) return kept.Id == 0 ? null : kept;
			var d = kept = new LookDepth();
			try {
				d.Id = CachedProg(skinned ? Skinned(PushedVertex) : PushedVertex, ShadowFragment);
				LocateDepth(d);
			} catch (Exception e) { LookFailed(m, e.Message, " (shadow)"); return null; }
			return d;
		}

		// block and layers of the material
		private void BindPushed(Lua3DScene s, Material m) {
			var d = DataFor(m);
			UpdateBlock(m, d);
			Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_MAT, d.Block);
			Gl.ActiveTexture(TextureUnit.Texture0);
			uint tex = LayersFor(s, m, d);
			Gl.ActiveTexture(TextureUnit.Texture4);
			Gl.BindTexture(TextureTarget.Texture2DArray, tex);
			Gl.ActiveTexture(TextureUnit.Texture0);
		}

		private static ulong PushedHash(Lua3DScene s, Material m, ulong h) {
			if (!m.Displaces) return h;
			static uint Bits(float f) => (uint)BitConverter.SingleToInt32Bits(f);
			var map = m.Maps[18];
			if (s._tex.TryGetValue(map.Tex, out var e)) h = Mix(Mix(h, (uint)RuntimeHelpers.GetHashCode(e)), (uint)e.Rev);
			var (u, v) = Material.Rows(map);
			for (int i = 0; i < 4; i++) h = Mix(Mix(h, Bits(u[i])), Bits(v[i]));
			return Mix(h, Bits(m.Block[(14 + 2 * MaterialKeys.MAPS) * 4 + 1]));   // mMore.y
		}
	}
}
