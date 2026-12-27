using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// lamps and decals of materials, per block of the view
	internal sealed partial class GpuRasterizer {
		private const uint BLOCK_CLUSTERS = 4;
		private const int UNIT_BLOCKS = 5, UNIT_COOKIES = 12, UNIT_DECALS = 13;
		private const int BLOCK_WIDTH = 1024;    // texels, as in clusters.glsl
		private const int ITEM = 6;              // texels of a lamp or decal
		private const int MAX_LAMPS = 1024, MAX_DECALS = 1024;
		private const int COOKIE_SIZE = 512, DECAL_SIZE = 1024;   // most texels a side, quality medium
		private const long PICTURE_BYTES = 128L << 20;   // of one array

		private LightBlocks? _blocks;
		private uint _blockTex, _blockUniforms;
		private int _blockRows;
		private float[] _blockData = Array.Empty<float>(), _blockSent = Array.Empty<float>();
		private int _blockLength;                // floats the texture holds
		private readonly float[] _blockValues = new float[16];
		private readonly List<SceneLight> _lampsSeen = new();
		private readonly List<Decal> _decalsSeen = new();
		private readonly int[] _lampPick = new int[MAX_LAMPS];
		private bool _blocksFull;

		private sealed class PictureArray {
			internal readonly List<int> Ids = new();
			internal readonly List<(TexEntry? Of, int Rev)> Took = new();   // state of each id when the array was made
			internal LayerArray? Made;
			internal int Rev = -1, TexRev = -1;
			internal int LayerOf(int id) => id < 0 || Made == null ? -1 : Ids.IndexOf(id);
		}
		private readonly PictureArray _cookies = new(), _decalMaps = new();

		// a state of the scene, not of the view: programs must not change while the camera turns
		private static MatBits BlockBits(Lua3DScene s) {
			if (!s._useLights) return 0;
			var all = CollectionsMarshal.AsSpan(s._lights);
			var bits = MatBits.None;
			bool need = false; int ranged = 0, count = 0;
			foreach (ref readonly var l in all) {
				if (s.InBake(l)) continue;
				if (++count > MAXL) need = true;
				if (l.Range > 0) ranged++;
				if (l.Kind != 0 || l.Skip != 0 || l.Shadow) need = true;
				if (l.Kind == 2) bits |= MatBits.Area;
				if (l.Image > 0) bits |= MatBits.Cookies;
			}
			if (s._decals.Count > 0) { need = true; bits |= MatBits.Decals; }
			return need || s._lightGrid && ranged >= LG_MIN ? bits | MatBits.Clusters : 0;
		}

		private static LightBlocks NewBlocks() => Lua3DSceneFunc.Quality() == "low" ? new(12, 7, 16) : new(16, 9, 24);

		// ── one pass ──
		private void WriteClusters(Lua3DScene s) {
			Gl.ActiveTexture(TextureUnit.Texture0);
			if ((_lookFrame & MatBits.Cookies) != 0) SetPictures(s, _cookies, COOKIE_SIZE);
			if ((_lookFrame & MatBits.Decals) != 0) SetPictures(s, _decalMaps, DECAL_SIZE);
			var b = _blocks ??= NewBlocks();

			// lamps without a range first, else the order of the scene
			var lights = LightsInView(s, true);
			_lampsSeen.Clear();
			int always = 0;
			for (int pass = 0; pass < 2; pass++) {
				foreach (ref readonly var l in CollectionsMarshal.AsSpan(lights))
					if (l.Range > 0 == (pass == 1) && (l.R != 0 || l.G != 0 || l.B != 0)) _lampsSeen.Add(l);
				if (pass == 0) always = _lampsSeen.Count;
			}
			int lamps = PickLights(_lampsSeen, s._camX, s._camY, s._camZ, MAX_LAMPS, _lampPick, ref _lightKey, ref _lightIdx);
			_decalsSeen.Clear();
			foreach (var d in s._decals) if (d.Opacity > 0 && _view.SphereInView(d.X, d.Y, d.Z, d.Reach)) _decalsSeen.Add(d);
			if (_decalsSeen.Count > MAX_DECALS) _decalsSeen.RemoveRange(0, _decalsSeen.Count - MAX_DECALS);

			b.Begin(new() {
				Ex = s._camX, Ey = s._camY, Ez = s._camZ, Rx = s._Rx, Ry = s._Ry, Rz = s._Rz, Ux = s._Ux, Uy = s._Uy, Uz = s._Uz, Fx = s._Fx, Fy = s._Fy, Fz = s._Fz,
				Sx = 2.0 * s._scale / s._w, Sy = -2.0 * s._scale / s._h, Near = s._near, Far = _far, Ortho = s._orthoHeight > 0,
			});
			int lampAt = b.X * b.Y * b.Z, decalAt = lampAt + lamps * ITEM, listAt = decalAt + _decalsSeen.Count * ITEM;
			Room(listAt * 4);
			bool linear = (_color & 2) != 0;
			int free = 0;
			for (int i = 0; i < lamps; i++) {
				var l = _lampsSeen[_lampPick[i]];
				if (_lampPick[i] < always) free++;
				else if (l.Kind == 1) b.Cone(i, l.X, l.Y, l.Z, l.Range, l.Dx, l.Dy, l.Dz, l.CosOut);
				else if (l.Kind == 2) b.Front(i, l.X, l.Y, l.Z, l.Range, l.Dx, l.Dy, l.Dz);
				else b.Ball(i, l.X, l.Y, l.Z, l.Range);
				PutLamp(s, (lampAt + i * ITEM) * 4, l, linear);
			}
			for (int i = 0; i < _decalsSeen.Count; i++) {
				var d = _decalsSeen[i];
				b.Box(i, d.X, d.Y, d.Z, d.Axes, d.Hx, d.Hy, d.Hz);
				PutDecal((decalAt + i * ITEM) * 4, d);
			}
			b.Build();
			if (b.Lost > 0 && !_blocksFull) { _blocksFull = true; Trace.TraceWarning($"GpuRasterizer: the lamps and decals of this view need more than {LightBlocks.MOST} list entries, some are not drawn. Give them a shorter range"); }
			int length = (listAt + (b.Count + 3) / 4) * 4;
			Room(length);
			b.Heads.AsSpan().CopyTo(_blockData);
			b.List.AsSpan(0, b.Count).CopyTo(_blockData.AsSpan(listAt * 4));
			SendBlocks(length);

			var v = _blockValues;
			static float Whole(int i) => BitConverter.Int32BitsToSingle(i);
			(v[0], v[1], v[2], v[3]) = (b.X, b.Y, b.Z, s._orthoHeight > 0 ? 0 : 1);
			(v[4], v[5]) = ((float)b.Scale, (float)b.Offset);
			(v[8], v[9], v[10], v[11]) = (Whole(0), Whole(listAt), Whole(lampAt), Whole(decalAt));
			v[12] = Whole(free);
			if (_blockUniforms == 0) _blockUniforms = Gl.GenBuffer();
			SendBlock(_blockUniforms, v);
			if (!s._rttPass) {
				_counts.LightCount = lamps;
				_counts.Cells = b.Used; _counts.LightSlots = b.Count; _counts.Overflow = b.Lost;
			}
		}

		private void Room(int floats) { if (_blockData.Length < floats) Array.Resize(ref _blockData, Math.Max(floats + 4 * BLOCK_WIDTH, _blockData.Length * 2)); }
		private void Put(int at, double x, double y, double z, double w) {
			var to = _blockData.AsSpan(at, 4);
			to[0] = (float)x; to[1] = (float)y; to[2] = (float)z; to[3] = (float)w;
		}
		private void PutLamp(Lua3DScene s, int at, in SceneLight l, bool linear) {
			double Lamp(double a, double c) => linear ? c : LightConvert.Lamp(a, c);
			float range = (float)l.Range;
			int layer = l.Image > 0 ? _cookies.LayerOf(l.Image - 1) : -1;
			int flags = l.Kind | (l.ShadowTile > 0 ? 4 : 0) | (layer >= 0 ? 8 : 0) | (l.Skip != 0 ? 16 : 0);
			Put(at, l.X, l.Y, l.Z, range > 0 ? 1 / (range * range) : 0);
			if (l.Linear) Put(at + 4, l.R, l.G, l.B, flags); else Put(at + 4, Lamp(s._ambR, l.R), Lamp(s._ambG, l.G), Lamp(s._ambB, l.B), flags);
			Put(at + 8, l.Dx, l.Dy, l.Dz, l.ShadowTile - 1);
			// right of the picture: seen along a spot, or seen by who looks at a rectangle
			double w = l.Kind == 2 ? -l.HalfW : l.CosOut / Math.Sqrt(Math.Max(1 - l.CosOut * l.CosOut, 1e-9)), h = l.Kind == 2 ? l.HalfH : w;
			Put(at + 12, (l.Uy * l.Dz - l.Uz * l.Dy) * w, (l.Uz * l.Dx - l.Ux * l.Dz) * w, (l.Ux * l.Dy - l.Uy * l.Dx) * w, layer);
			Put(at + 16, l.Ux * h, l.Uy * h, l.Uz * h, 0);
			var (scale, offset) = l.Cone; uint on = ~l.Skip;
			Put(at + 20, scale, offset, on & 0xffff, on >> 16);
		}
		private void PutDecal(int at, Decal d) {
			for (int i = 0; i < 3; i++) {
				double k = 0.5 / (i == 0 ? d.Hx : i == 1 ? d.Hy : d.Hz), x = d.Axes[i * 3] * k, y = d.Axes[i * 3 + 1] * k, z = d.Axes[i * 3 + 2] * k;
				Put(at + i * 4, x, y, z, -(x * d.X + y * d.Y + z * d.Z));
			}
			int colour = _decalMaps.LayerOf(d.Texture), normal = _decalMaps.LayerOf(d.NormalMap), orm = _decalMaps.LayerOf(d.Orm);
			Put(at + 12, colour, normal, orm, colour >= 0 ? colour : orm >= 0 ? orm : normal);
			Put(at + 16, d.Opacity, d.FadeScale, d.AngleScale, d.AngleOffset);
			Put(at + 20, d.Layers & 0xffff, d.Layers >> 16, 0, 0);
		}

		// ── texture ──
		private unsafe void SendBlocks(int length) {
			var data = _blockData.AsSpan(0, length);
			if (_blockTex != 0 && length == _blockLength && data.SequenceEqual(_blockSent.AsSpan(0, length))) return;
			int rows = (length / 4 + BLOCK_WIDTH - 1) / BLOCK_WIDTH;
			Room(rows * BLOCK_WIDTH * 4);
			bool fresh = _blockTex == 0;
			if (fresh) _blockTex = Gl.GenTexture();
			BindTexture(_blockTex);
			if (fresh) {
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
				Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
			}
			if (rows > _blockRows) {
				_blockRows = Math.Max(16, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)rows));
				Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba32f, BLOCK_WIDTH, (uint)_blockRows, 0, PixelFormat.Rgba, PixelType.Float, null);
			}
			CountTexture(rows * BLOCK_WIDTH * 16);
			fixed (float* p = _blockData) Gl.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, BLOCK_WIDTH, (uint)rows, PixelFormat.Rgba, PixelType.Float, p);
			(_blockData, _blockSent) = (_blockSent, _blockData);
			_blockLength = length;
		}

		// ── images of lamps, maps of decals: one array each, all layers of one size ──
		private void SetPictures(Lua3DScene s, PictureArray a, int most) {
			if (a.Rev == s._pictureRev && a.TexRev == s._texRevision) return;
			a.Rev = s._pictureRev; a.TexRev = s._texRevision;
			var ids = PictureIds(s, a);
			(TexEntry? Of, int Rev) Now(int id) => s._tex.TryGetValue(id, out var e) ? (e, e.Rev) : (null, 0);
			bool Same(int id) => a.Ids.IndexOf(id) is >= 0 and var i && a.Took[i] == Now(id);
			if (a.Made != null && ids.Count > 0 && ids.TrueForAll(Same)) return;
			most = Lua3DSceneFunc.Quality() switch { "low" => most / 2, "high" => most * 3 / 2, "ultra" => most * 2, _ => most };
			// pictures without a user stay while there is room
			if (ids.Count > 0) foreach (int id in a.Ids)
				if (ids.Count < 256 && (ids.Count + 1) * 16L * most * most / 3 <= PICTURE_BYTES && !ids.Contains(id) && s._tex.ContainsKey(id) && Same(id)) ids.Add(id);
			while (most > 64 && ids.Count * 16L * most * most / 3 > PICTURE_BYTES) most /= 2;
			DropPictures(a);
			a.Ids.AddRange(ids);
			foreach (int id in ids) a.Took.Add(Now(id));
			if (ids.Count == 0) return;
			a.Made = MakeLayers(s, ids, "", most);
			ArraySampling(GLEnum.LinearMipmapLinear, GLEnum.ClampToEdge);
		}
		// Warm: false while it has to wait
		private bool SendPictures(Lua3DScene s, out bool area) {
			var bits = BlockBits(s);
			area = (bits & MatBits.Area) != 0;
			bool Send(MatBits bit, PictureArray a, int most, IEnumerable<int> ids) {
				if ((bits & bit) == 0 || a.Rev == s._pictureRev && a.TexRev == s._texRevision) return true;
				long bytes = 0;
				foreach (int id in ids) if (s._tex.TryGetValue(id, out var e)) bytes += 4L * e.W * e.H;
				if (bytes > 0 && !TakeUpload(bytes)) return false;
				Gl.ActiveTexture(TextureUnit.Texture0);
				SetPictures(s, a, most);
				return true;
			}
			return Send(MatBits.Cookies, _cookies, COOKIE_SIZE, PictureIds(s, _cookies)) && Send(MatBits.Decals, _decalMaps, DECAL_SIZE, PictureIds(s, _decalMaps));
		}
		private List<int> PictureIds(Lua3DScene s, PictureArray a) {
			var ids = new List<int>();
			void Add(int id) { if (id >= 0 && ids.Count < 256 && !ids.Contains(id)) ids.Add(id); }
			if (a == _cookies) foreach (var l in s._lights) Add(l.Image - 1);
			else foreach (var d in s._decals) { Add(d.Texture); Add(d.NormalMap); Add(d.Orm); }
			return ids;
		}
		// box filter, down to less than twice the size
		private static (int[] Pix, int W, int H) Halved((int[] Pix, int W, int H) p, int w, int h) {
			int fx = p.W >= 2 * w ? 2 : 1, fy = p.H >= 2 * h ? 2 : 1, tw = p.W / fx, th = p.H / fy;
			var to = new int[tw * th];
			for (int y = 0; y < th; y++) for (int x = 0; x < tw; x++) {
				int a = 0, r = 0, g = 0, b = 0, n = fx * fy;
				for (int j = 0; j < fy; j++) for (int i = 0; i < fx; i++) {
					int c = p.Pix[(y * fy + j) * p.W + x * fx + i];
					a += (c >>> 24) ^ 128; r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255;
				}
				int Mean(int v) => (v + n / 2) / n;
				to[y * tw + x] = (Mean(a) ^ 128) << 24 | Mean(r) << 16 | Mean(g) << 8 | Mean(b);
			}
			return (to, tw, th);
		}
		private void DropPictures(PictureArray a) {
			if (a.Made != null) Gl.DeleteTexture(a.Made.Tex);
			a.Made = null; a.Ids.Clear(); a.Took.Clear();
		}

		private void FreeClusters() {
			DropPictures(_cookies); DropPictures(_decalMaps);
			_cookies.Rev = _decalMaps.Rev = -1;
			if (_blockTex != 0) Gl.DeleteTexture(_blockTex);
			if (_blockUniforms != 0) Gl.DeleteBuffer(_blockUniforms);
			_blockTex = _blockUniforms = 0; _blockRows = _blockLength = 0;
		}
		private long ClusterBytes() => 16L * BLOCK_WIDTH * _blockRows + (_cookies.Made?.Bytes ?? 0) + (_decalMaps.Made?.Bytes ?? 0);
	}
}
