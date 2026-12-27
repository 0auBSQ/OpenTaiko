using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// the names are the file endings of cached pictures
	internal enum BlockFormat {
		bc7 = 0x8E8C, bc1 = 0x83F0, bc3 = 0x83F3, etc2 = 0x9274, astc = 0x93B0,
		bc4 = 0x8DBB, bc5 = 0x8DBD, bc6h = 0x8E8F, etc2a = 0x9278, eac1 = 0x9270, eac2 = 0x9272, rgba8 = 0x8058, rgba16f = 0x881A
	}

	internal sealed record TextureBlocks(BlockFormat Format, byte[] Data) {
		internal int Levels { get; init; }   // 0: all down to 1x1
		internal KtxFormat Info => Array.Find(KtxFormat.All, f => f.Gl == (uint)Format)!;

		internal static int Bytes(BlockFormat format, int w, int h) => format switch {
			BlockFormat.rgba8 => checked(w * h * 4),
			BlockFormat.rgba16f => checked(w * h * 8),
			_ => checked(((w + 3) / 4) * ((h + 3) / 4) * (format is BlockFormat.bc1 or BlockFormat.etc2 or BlockFormat.bc4 or BlockFormat.eac1 ? 8 : 16))
		};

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
				|| (!es && major * 10 + minor >= 42)) { list.Add(BlockFormat.bc7); list.Add(BlockFormat.bc6h); }
			if (ext.Contains("GL_KHR_texture_compression_astc_ldr") || (es && major * 10 + minor >= 32)) list.Add(BlockFormat.astc);
			bool s3tc = ext.Contains("GL_EXT_texture_compression_s3tc");
			if (s3tc || ext.Contains("GL_ANGLE_texture_compression_dxt5")) list.Add(BlockFormat.bc3);
			if (s3tc || ext.Contains("GL_EXT_texture_compression_dxt1")) list.Add(BlockFormat.bc1);
			if (ext.Contains("GL_EXT_texture_compression_rgtc") || ext.Contains("GL_ARB_texture_compression_rgtc")
				|| (!es && major >= 3)) { list.Add(BlockFormat.bc5); list.Add(BlockFormat.bc4); }
			if (es && major >= 3) { list.Add(BlockFormat.etc2a); list.Add(BlockFormat.eac2); list.Add(BlockFormat.eac1); }
			if ((es && major >= 3) || ext.Contains("GL_OES_compressed_ETC2_RGB8_texture")) list.Add(BlockFormat.etc2);
			return list.ToArray();
		}

		private static readonly BlockFormat[] s_colour = [BlockFormat.bc7, BlockFormat.astc, BlockFormat.bc3, BlockFormat.bc1, BlockFormat.etc2a, BlockFormat.etc2],
			s_data = [BlockFormat.bc5, BlockFormat.eac2, BlockFormat.bc7, BlockFormat.astc, BlockFormat.bc4, BlockFormat.eac1], s_hdr = [BlockFormat.bc6h];
		/// <summary>cached formats to look for, best first. opaque: no texel with alpha.</summary>
		internal static BlockFormat[] Order(BlockFormat[] card, bool data, bool hdr, bool opaque) =>
			(hdr ? s_hdr : data ? s_data : s_colour).Where(f => card.Contains(f) && (opaque || f is not (BlockFormat.bc1 or BlockFormat.etc2))).ToArray();

		internal static BlockFormat[] Probe(GL gl) {
			try {
				var ext = new HashSet<string>();
				int count = gl.GetInteger(GLEnum.NumExtensions);
				for (uint i = 0; i < count; i++) ext.Add(gl.GetStringS(StringName.Extensions, i));
				return Supported(ext, gl.GetStringS(StringName.Version).StartsWith("OpenGL ES", StringComparison.Ordinal),
					gl.GetInteger(GLEnum.MajorVersion), gl.GetInteger(GLEnum.MinorVersion));
			} catch (Exception) { return []; }
		}

		/// <summary>the cached copy at w x h, or the lower levels of one at the size of the file.</summary>
		internal static TextureBlocks? Read(string key, BlockFormat[] formats, int w, int h, bool data = false, int fullW = 0, int fullH = 0) {
			int skip = 0;
			for (int i = 1; i < 16 && skip == 0; i++) if (Math.Max(1, fullW >> i) == w && Math.Max(1, fullH >> i) == h) skip = i;
			foreach (var format in formats)
				if ((Load(key, format, w, h, data, 0) ?? (skip > 0 ? Load(key, format, fullW, fullH, data, skip) : null)) is { } blocks) return blocks;
			return null;
		}

		private static TextureBlocks? Load(string key, BlockFormat format, int w, int h, bool data, int skip) {
			try {
				string path = $"{key}-{w}x{h}{(data ? "-data" : "")}.{format}";
				if (!File.Exists(path)) return null;
				int size = Chain(format, w, h);
				using var stream = File.OpenRead(path);
				if (stream.Length != size + 32L) return null;
				var blocks = new byte[size];
				stream.ReadExactly(blocks);
				var digest = new byte[32];
				stream.ReadExactly(digest);
				if (!SHA256.HashData(blocks).AsSpan().SequenceEqual(digest)) return null;
				int first = 0;
				for (int i = 0; i < skip; i++) first += Bytes(format, Math.Max(1, w >> i), Math.Max(1, h >> i));
				return new(format, first == 0 ? blocks : blocks[first..]);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or OverflowException) { return null; }
		}
	}

	public partial class Lua3DScene {
		internal string? _blockFolder;
		internal BlockFormat[] _formats = [];

		private HashSet<string>? _reportedBlocks;
		private List<string>? _blockWarnings;

		// fullW, fullH: size of the source picture, 0 when it was not made smaller
		internal void CacheBlocks(TexEntry entry, string? hash, int fullW = 0, int fullH = 0) {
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
				bool opaque = entry.Fmt == 0 && (entry.Opaque ?? (entry.Pix != null && !Array.Exists(entry.Pix, p => p < 0))), data = entry.Data;
				var formats = TextureBlocks.Order(_formats, data, entry.Fmt == 2, opaque);
				entry.Blocks = TextureBlocks.Read(key, formats, w, h, data, fullW, fullH);
				entry.ReadBlocks = entry.Blocks == null ? null : () => TextureBlocks.Read(key, formats, w, h, data, fullW, fullH);
			}
			bool aligned = w % 4 == 0 && h % 4 == 0;
			if (aligned && entry.Blocks != null) return;
			string owner = entry.Source ?? (entry.Material is { } m ? $"{m.Key}#{m.Index}" : "unknown");
			string request = $"{hash ?? owner}-{w}x{h}{(entry.Data ? "-data" : "")}";
			if (!(_reportedBlocks ??= new()).Add(request)) return;
			string reason = aligned ? "miss" : entry.Blocks == null ? "unaligned+miss" : "unaligned";
			string? name = hash == null ? null : entry.Sizes?.ImageName(hash);
			(_blockWarnings ??= new()).Add($"blockWarning=[{reason} {request} {name ?? Path.GetFileName(owner)}]");
		}
	}

	internal sealed partial class GpuRasterizer {
		// srgb: the card decodes the colours. Without such a format a KTX2 file keeps display values
		private bool UploadBlocks(TextureBlocks blocks, TexEntry entry, bool srgb, out GlTex result) {
			result = default;
			// an earlier error: a KTX2 file has no other source, so it goes on
			bool clean = Gl.GetError() == GLEnum.NoError;
			for (int i = 0; i < 8 && !clean && entry.Packed != null; i++) clean = Gl.GetError() == GLEnum.NoError;
			if (!clean) return false;
			var info = blocks.Info;
			if (blocks.Format == BlockFormat.rgba16f && !srgb && !entry.Data) {
				var shown = Lua3DScene.DisplayHalf(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ushort>(blocks.Data));
				blocks = blocks with { Data = System.Runtime.InteropServices.MemoryMarshal.AsBytes<ushort>(shown).ToArray() };
			}
			bool decoded = srgb && info.GlSrgb != 0;
			if (decoded && UploadLevels(blocks, info.GlSrgb, entry, out result)) return true;
			if ((decoded && entry.Packed == null) || !UploadLevels(blocks, info.Gl, entry, out result)) return false;
			result.Display = decoded;
			return true;
		}

		private unsafe bool UploadLevels(TextureBlocks blocks, uint format, TexEntry entry, out GlTex result) {
			result = default;
			int w = entry.W, h = entry.H, offset = 0, level = 0, filter = entry.Filter;
			var info = blocks.Info;
			uint tex = Gl.GenTexture();
			try {
				BindTexture(tex);
				bool partial = false;
				fixed (byte* ptr = blocks.Data) {
					while (true) {
						int count = TextureBlocks.Bytes(blocks.Format, w, h);
						if (info.Block > 1) Gl.CompressedTexImage2D(TextureTarget.Texture2D, level, (InternalFormat)format, (uint)w, (uint)h, 0, (uint)count, ptr + offset);
						else Gl.TexImage2D(TextureTarget.Texture2D, level, (int)format, (uint)w, (uint)h, 0, PixelFormat.Rgba, info.Hdr ? PixelType.HalfFloat : PixelType.UnsignedByte, ptr + offset);
						if (Gl.GetError() != GLEnum.NoError) return false;
						offset += count;
						if (filter < 2 || (w == 1 && h == 1)) break;
						if (blocks.Levels > 0 && level + 1 >= blocks.Levels) { partial = true; break; }
						w = Math.Max(1, w / 2); h = Math.Max(1, h / 2);
						level++;
					}
				}
				if (partial) Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMaxLevel, level);
				int mag = (int)(filter == 0 ? GLEnum.Nearest : GLEnum.Linear);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, mag);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, filter >= 2 && !(partial && level == 0) ? (int)GLEnum.LinearMipmapLinear : mag);
				Wrap(entry);
				// old shaders: blue of a normal map points out, one channel is grey
				if (info.TwoChannel) Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureSwizzleB, (int)GLEnum.One);
				else if (info.Name is "bc4" or "eac1") {
					Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureSwizzleG, (int)GLEnum.Red);
					Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureSwizzleB, (int)GLEnum.Red);
				}
				SetAniso(AnisoOf(filter));
				if (Gl.GetError() != GLEnum.NoError) return false;
				CountTexture(offset);
				NewUpload();
				result = new GlTex { Tex = tex, W = entry.W, H = entry.H, Rev = entry.Rev, Levels = level, Format = format, Filter = filter,
					Opaque = entry.Opaque ?? !Array.Exists(entry.Pix!, p => p < 0),
					BlockBase = TextureBlocks.Bytes(blocks.Format, entry.W, entry.H), BlockTotal = offset };
				entry.Opaque ??= result.Opaque;
				entry.TwoChannel = info.TwoChannel;
				return true;
			} finally {
				if (result.Tex == 0) Gl.DeleteTexture(tex);
			}
		}
	}
}
