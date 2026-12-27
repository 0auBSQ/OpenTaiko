using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// blocks, layer arrays and neutral textures of materials
	internal sealed partial class GpuRasterizer {
		private sealed class LayerArray { internal uint Tex; internal long Bytes; internal int Users; internal string Key = ""; internal bool Display; }   // Display: colours in display values
		private sealed class LookData {
			internal uint Block;
			internal int BlockRev = -1, MapRev = -1, TexRev = -1;
			internal LayerArray? Layers;
			internal UserBlock? User;
			internal MaterialCode? Good;   // last snippets that worked
			internal int BadCode;          // the newest ones do not
		}
		private readonly Dictionary<Material, LookData> _lookData = new();
		private readonly Dictionary<string, LayerArray> _layerArrays = new();
		private uint _viewBlock, _lightBlock, _whiteTex, _flatTex;
		private const int LAYER_MAX = 2048;

		private LookData DataFor(Material m) {
			if (!_lookData.TryGetValue(m, out var d)) _lookData[m] = d = new LookData { Block = Gl.GenBuffer() };
			return d;
		}
		private void SendBlock(uint buffer, ReadOnlySpan<float> data) {
			Gl.BindBuffer(BufferTargetARB.UniformBuffer, buffer);
			UploadBuffer(BufferTargetARB.UniformBuffer, data, BufferUsageARB.DynamicDraw);
		}
		private void UpdateBlock(Material m, LookData d) {
			if (d.BlockRev == m.BlockRev) return;
			d.BlockRev = m.BlockRev;
			SendBlock(d.Block, m.Block);
		}

		// unit 0 is active
		private uint WhiteTex() => _whiteTex != 0 ? _whiteTex : _whiteTex = OneTexel(255, 255, 255);
		private uint FlatTex() => _flatTex != 0 ? _flatTex : _flatTex = OneTexel(128, 128, 255);

		private void ArraySampling(GLEnum min, GLEnum wrap) {
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)min);
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)wrap);
			Gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)wrap);
		}

		// ── layer maps: one array of the largest size ──
		private uint LayersFor(Lua3DScene s, Material m, LookData d) {
			if (d.MapRev == m.MapRev && d.TexRev == s._texRevision) return d.Layers?.Tex ?? 0;
			d.MapRev = m.MapRev; d.TexRev = s._texRevision;
			var name = new StringBuilder(); var ids = new List<int>();
			foreach (int i in MaterialKeys.LayerMaps) {
				if (!m.MapOn(i)) continue;
				int id = m.Maps[i].Tex;
				ids.Add(id);
				if (s._tex.TryGetValue(id, out var e)) name.Append(id).Append('.').Append(RuntimeHelpers.GetHashCode(e)).Append('.').Append(e.Rev - e.FilterRev).Append(' ');   // layers have their own filter
				else name.Append(id).Append(' ');
			}
			string key = name.ToString();
			if (d.Layers?.Key == key) return d.Layers.Tex;
			LayerArray? next = null;
			if (ids.Count > 0) {
				if (!_layerArrays.TryGetValue(key, out next)) _layerArrays[key] = next = MakeLayers(s, ids, key);
				next.Users++;
			}
			DropLayers(d);
			d.Layers = next;
			return next?.Tex ?? 0;
		}
		private void DropLayers(LookData d) {
			if (d.Layers is not { } a) return;
			d.Layers = null;
			if (--a.Users > 0) return;
			Gl.DeleteTexture(a.Tex);
			_layerArrays.Remove(a.Key);
		}
		private unsafe LayerArray MakeLayers(Lua3DScene s, List<int> ids, string key, int most = LAYER_MAX) {
			int w = 1, h = 1;
			var pictures = new List<(int[] Pix, int W, int H)>();
			foreach (int id in ids) {
				bool had = s._tex.TryGetValue(id, out var e) && e.Pix != null;
				if (e is { Pix: null, FileOnly: false, OnDemand: false }) e.Restore();   // packed or on the card only
				if (s.TryTex(id, out var t) && t.Pix is { } px) {
					// the top byte of Fmt 0 is no alpha
					if (t.Fmt == 0) px = Array.ConvertAll(px, p => p & 0xFFFFFF | (p < 0 ? 128 : 127) << 24);
					pictures.Add((px, t.W, t.H));
					w = Math.Max(w, t.W); h = Math.Max(h, t.H);
					if ((t.OnDemand || !had && (t.FileOnly || t.Reloadable)) && !s.NeedsPixels) t.EvictPixels();
				} else pictures.Add((new[] { 0x7FFFFFFF }, 1, 1));
			}
			w = Math.Min(w, most); h = Math.Min(h, most);
			if (most < LAYER_MAX) for (int i = 0; i < pictures.Count; i++) while (pictures[i].W >= 2 * w || pictures[i].H >= 2 * h) pictures[i] = Halved(pictures[i], w, h);
			int levels = System.Numerics.BitOperations.Log2((uint)Math.Max(w, h)) + 1;
			var a = new LayerArray { Tex = Gl.GenTexture(), Key = key, Bytes = (4L * w * h + MipBytes(w, h, 32)) * ids.Count };
			Gl.BindTexture(TextureTarget.Texture2DArray, a.Tex);
			Gl.TexStorage3D(TextureTarget.Texture2DArray, (uint)levels, SizedInternalFormat.Rgba8, (uint)w, (uint)h, (uint)ids.Count);
			for (int i = 0; i < pictures.Count; i++) {
				var bytes = Resized(pictures[i].Pix, pictures[i].W, pictures[i].H, w, h);
				fixed (byte* p = bytes) Gl.TexSubImage3D(TextureTarget.Texture2DArray, 0, 0, 0, i, (uint)w, (uint)h, 1, PixelFormat.Rgba, PixelType.UnsignedByte, p);
			}
			ArraySampling(GLEnum.LinearMipmapLinear, GLEnum.Repeat);
			Gl.GenerateMipmap(TextureTarget.Texture2DArray);
			CountTexture(a.Bytes);
			NewUpload();
			return a;
		}
		/// <summary>Pixels as rgba bytes in another size, linear between texels, repeating at the sides.</summary>
		internal static byte[] Resized(int[] px, int w, int h, int tw, int th) {
			var to = new byte[4 * tw * th];
			static int Channel(int p, int c) => c == 3 ? (p >>> 24) ^ 128 : p >> (16 - 8 * c) & 255;
			if (w == tw && h == th) {
				for (int i = 0; i < px.Length; i++) for (int c = 0; c < 4; c++) to[i * 4 + c] = (byte)Channel(px[i], c);
				return to;
			}
			for (int y = 0; y < th; y++) {
				double v = (y + .5) * h / th - .5; int y0 = (int)Math.Floor(v); double fy = v - y0;
				int r0 = (y0 + h) % h * w, r1 = (y0 + 1) % h * w;
				for (int x = 0; x < tw; x++) {
					double u = (x + .5) * w / tw - .5; int x0 = (int)Math.Floor(u); double fx = u - x0;
					int c0 = (x0 + w) % w, c1 = (x0 + 1) % w;
					int a = px[r0 + c0], b = px[r0 + c1], c = px[r1 + c0], d = px[r1 + c1];
					for (int k = 0; k < 4; k++)
						to[(y * tw + x) * 4 + k] = (byte)((Channel(a, k) * (1 - fx) + Channel(b, k) * fx) * (1 - fy) + (Channel(c, k) * (1 - fx) + Channel(d, k) * fx) * fy + .5);
				}
			}
			return to;
		}

		// ── end of life ──
		internal void DropLook(Material m) {
			_lookData.Remove(m, out var d);
			DropUsers(m, d);
			if (d == null) return;
			DropLayers(d);
			Gl.DeleteBuffer(d.Block);
		}
		private void ClearLooks() { DropCode(_ => true); _lookPrograms.Clear(); _lookLinked = _lookMixes = 0; }
		private void FreeLooks() {
			foreach (var d in _lookData.Values) { DropLayers(d); Gl.DeleteBuffer(d.Block); if (d.User != null) Gl.DeleteBuffer(d.User.Buffer); }
			_lookData.Clear();
			void Buffer(ref uint b) { if (b != 0) Gl.DeleteBuffer(b); b = 0; }
			void Texture(ref uint t) { if (t != 0) Gl.DeleteTexture(t); t = 0; }
			Buffer(ref _viewBlock); Buffer(ref _lightBlock); Buffer(ref _bakeBlock);
			Texture(ref _whiteTex); Texture(ref _flatTex);
			FreeClusters(); FreeGrounds();
			ClearLooks(); _lookDepth = _lookDepthSkin = _pushDepth = _pushDepthSkin = null;   // the programs stay in s_progCache
			_lookObjs.Clear();
		}
		private long LookTextureBytes() {
			long bytes = 0;
			foreach (var a in _layerArrays.Values) bytes += a.Bytes;
			bytes += ClusterBytes();
			return bytes + (_whiteTex != 0 ? 4 : 0) + (_flatTex != 0 ? 4 : 0);
		}
		private long LookBlockBytes() => 4L * Material.BLOCK * _lookData.Count + (_viewBlock != 0 ? 4 * (_viewData.Length + _lightData.Length) : 0) + (_blockUniforms != 0 ? 4 * _blockValues.Length : 0) + (_bakeBlock != 0 ? 4 * _bakeData.Length : 0);
		private string LookReport() => _viewBlock == 0 ? "" :
			$" matN={_lookData.Count} matProgs={_lookLinked} matArrays={_layerArrays.Count} matBytes={LookTextureBytes() + LookBlockBytes()}";
	}
}
