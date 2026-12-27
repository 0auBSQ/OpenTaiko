using System;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// another filter for a copy whose pixels are gone
	internal sealed partial class GpuRasterizer {
		private void Resample(ref GlTex t, TexEntry e) {
			int filter = e.Filter; bool packed = t.BlockBase > 0, mips = packed ? t.BlockTotal > t.BlockBase : t.Levels > 0;
			t.Filter = filter;
			if (filter >= 2 && !mips && packed) {
				// the smaller levels are in the file
				if (e.ReadBlocks?.Invoke() is { } blocks && UploadBlocks(blocks, e, t.Format == blocks.Info.GlSrgb && t.Format != 0, out var all)) {
					all.Rev = t.Rev;
					Retire(t);
					t = all;
					return;
				}
			}
			BindTexture(t.Tex);
			if (filter >= 2 && !mips && !packed && (t.Format != HALF4 || GraphicsInfo.HalfFloatTargets)) {
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMaxLevel, 1000);
				Gl.GenerateMipmap(TextureTarget.Texture2D);
				t.Levels = 32; mips = true;
			}
			int mag = (int)(filter == 0 ? GLEnum.Nearest : GLEnum.Linear);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, filter >= 2 && mips ? (int)GLEnum.LinearMipmapLinear : mag);
			Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, mag);
			SetAniso(AnisoOf(filter));
		}
	}
}
