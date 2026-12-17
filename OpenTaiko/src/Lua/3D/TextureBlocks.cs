using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	internal enum BlockFormat { bc7 = 0x8E8C, bc1 = 0x83F0, bc3 = 0x83F3, etc2 = 0x9274, astc = 0x93B0 }

	internal sealed record TextureBlocks(BlockFormat Format, byte[] Data) {
		internal static int Bytes(BlockFormat format, int w, int h) =>
			checked(((w + 3) / 4) * ((h + 3) / 4) * (format is BlockFormat.bc1 or BlockFormat.etc2 ? 8 : 16));

		internal static int Chain(BlockFormat format, int w, int h) {
			int bytes = 0;
			while (true) {
				bytes = checked(bytes + Bytes(format, w, h));
				if (w == 1 && h == 1) return bytes;
				w = Math.Max(1, w / 2); h = Math.Max(1, h / 2);
			}
		}

		internal static BlockFormat[] Supported(HashSet<string> ext, bool es, int major, int minor) {
			var list = new List<BlockFormat>();
			if (ext.Contains("GL_EXT_texture_compression_bptc") || ext.Contains("GL_ARB_texture_compression_bptc")
				|| (!es && major * 10 + minor >= 42)) list.Add(BlockFormat.bc7);
			if (ext.Contains("GL_KHR_texture_compression_astc_ldr") || (es && major * 10 + minor >= 32)) list.Add(BlockFormat.astc);
			bool s3tc = ext.Contains("GL_EXT_texture_compression_s3tc");
			if (s3tc || ext.Contains("GL_ANGLE_texture_compression_dxt5")) list.Add(BlockFormat.bc3);
			if (s3tc || ext.Contains("GL_EXT_texture_compression_dxt1")) list.Add(BlockFormat.bc1);
			if ((es && major >= 3) || ext.Contains("GL_OES_compressed_ETC2_RGB8_texture")) list.Add(BlockFormat.etc2);
			return list.ToArray();
		}

		internal static BlockFormat[] Probe(GL gl) {
			try {
				var ext = new HashSet<string>();
				int count = gl.GetInteger(GLEnum.NumExtensions);
				for (uint i = 0; i < count; i++) ext.Add(gl.GetStringS(StringName.Extensions, i));
				return Supported(ext, gl.GetStringS(StringName.Version).StartsWith("OpenGL ES", StringComparison.Ordinal),
					gl.GetInteger(GLEnum.MajorVersion), gl.GetInteger(GLEnum.MinorVersion));
			} catch (Exception) { return []; }
		}

		internal static TextureBlocks? Read(string key, BlockFormat[] formats, int w, int h) {
			foreach (var format in formats) {
				try {
					string path = $"{key}-{w}x{h}.{format}";
					if (!File.Exists(path)) continue;
					int size = Chain(format, w, h);
					using var stream = File.OpenRead(path);
					if (stream.Length != size + 32L) continue;
					var blocks = new byte[size];
					stream.ReadExactly(blocks);
					var digest = new byte[32];
					stream.ReadExactly(digest);
					if (SHA256.HashData(blocks).AsSpan().SequenceEqual(digest)) return new(format, blocks);
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException or OverflowException) { }
			}
			return null;
		}
	}

	public partial class Lua3DScene {
		internal string? _blockFolder;
		internal BlockFormat[] _formats = [];

		private HashSet<string>? _reportedBlocks;
		private List<string>? _blockWarnings;

		internal void CacheBlocks(TexEntry entry, string? hash) {
			if (_blockFolder == null) return;
			int w = entry.W, h = entry.H;
			if (hash == null && entry.Source is string path) {
				try {
					using var input = File.OpenRead(path);
					hash = Convert.ToHexString(SHA256.HashData(input));
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
			}
			if (hash != null && _gpuRasterizer != null && _renderer == _gpuRasterizer && _formats.Length > 0 && (long)w * h >= 16384) {
				string key = Path.Combine(_blockFolder, hash);
				var formats = _formats;
				entry.Blocks = TextureBlocks.Read(key, formats, w, h);
				entry.ReadBlocks = entry.Blocks == null ? null : () => TextureBlocks.Read(key, formats, w, h);
			}
			bool aligned = w % 4 == 0 && h % 4 == 0;
			if (aligned && entry.Blocks != null) return;
			string owner = entry.Source ?? (entry.Material is { } m ? $"{m.Key}#{m.Index}" : "unknown");
			string request = $"{hash ?? owner}-{w}x{h}";
			if (!(_reportedBlocks ??= new()).Add(request)) return;
			string reason = aligned ? "miss" : entry.Blocks == null ? "unaligned+miss" : "unaligned";
			string? name = hash == null ? null : entry.Sizes?.ImageName(hash);
			(_blockWarnings ??= new()).Add($"blockWarning=[{reason} {request} {name ?? Path.GetFileName(owner)}]");
		}
	}

	internal sealed partial class GpuRasterizer {
		private unsafe bool UploadBlocks(TextureBlocks blocks, TexEntry entry, out GlTex result) {
			result = default;
			if (Gl.GetError() != GLEnum.NoError) return false;
			int w = entry.W, h = entry.H, offset = 0, level = 0, filter = entry.Filter;
			uint tex = Gl.GenTexture();
			try {
				BindTexture(tex);
				fixed (byte* ptr = blocks.Data) {
					while (true) {
						int count = TextureBlocks.Bytes(blocks.Format, w, h);
						Gl.CompressedTexImage2D(TextureTarget.Texture2D, level, (InternalFormat)blocks.Format, (uint)w, (uint)h, 0, (uint)count, ptr + offset);
						if (Gl.GetError() != GLEnum.NoError) return false;
						offset += count;
						if (filter < 2 || (w == 1 && h == 1)) break;
						w = Math.Max(1, w / 2); h = Math.Max(1, h / 2);
						level++;
					}
				}
				int mag = (int)(filter == 0 ? GLEnum.Nearest : GLEnum.Linear);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, mag);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, filter >= 2 ? (int)GLEnum.LinearMipmapLinear : mag);
				if (filter >= 3 && MaxAniso() > 1) Gl.TexParameter(TextureTarget.Texture2D, (TextureParameterName)0x84FE,
					Math.Clamp(filter == 3 ? 8f : filter - 30f, 1f, MaxAniso()));
				if (Gl.GetError() != GLEnum.NoError) return false;
				_counts.TextureBytes += offset;
				result = new GlTex { Tex = tex, W = entry.W, H = entry.H, Rev = entry.Rev, Levels = level,
					Opaque = entry.Opaque ?? !Array.Exists(entry.Pix!, p => p < 0),
					BlockBase = TextureBlocks.Bytes(blocks.Format, entry.W, entry.H), BlockTotal = offset };
				entry.Opaque ??= result.Opaque;
				return true;
			} finally {
				if (result.Tex == 0) Gl.DeleteTexture(tex);
			}
		}
	}
}
