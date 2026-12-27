using System;
using System.Collections.Generic;
using System.Linq;
using FDK;

namespace OpenTaiko {
	/// <summary>One layer of a terrain.</summary>
	internal sealed class GroundLayer {
		internal int Color = -1, Normal = -1, Orm = -1, Height = -1;
		internal double Size = 4, Roughness = 1, Metalness = 0, NormalScale = 1;
		internal double[] Tint = { 1, 1, 1 };
		internal bool Steep;                    // seen from the sides where the ground is steep
		internal double[]? Slope, Altitude;     // from, to, fade
		internal int Channel = -1;              // of the weight maps, 0 to 7, -1 none
		internal bool Rule => Slope != null || Altitude != null;
	}

	/// <summary>Column, row, step in cells, range of its level. One instance of the grid.</summary>
	internal readonly record struct GroundNode(float X, float Z, float Step, float Range);

	/// <summary>Where the levels of detail are measured from, in the space of the map.</summary>
	internal struct GroundEye {
		internal double X, Z, Over2;   // Over2: squared height over the highest place
		internal double Flat;          // the same distance everywhere, below 0: none
		internal double Range;         // end of level 0
	}

	// height map with layers of CreateTerrain, without OpenGL
	internal sealed class Ground {
		internal const int NODE = 16, LAYERS = 8;
		internal const double LEAST = 4.5;                          // first range in nodes, below it the levels would tear
		internal const double MORPH_FROM = 0.83, MORPH_TO = 0.97;   // of the range, as in ground_vertex.glsl
		internal const float ENDLESS = 1e30f;

		internal static readonly string[] Keys = { "heights", "cell", "minY", "maxY", "layers", "weights", "blend", "reads", "detail", "textureSize", "material", "physics" };
		private static readonly string[] s_layerKeys = { "color", "normal", "orm", "height", "size", "tint", "roughness", "metalness", "normalScale", "steep", "slope", "altitude", "weight" };

		private struct Values {
			internal ushort[] Heights = Array.Empty<ushort>();
			internal int W, H;
			internal double Cell = 1, MinY = 0, MaxY = 1, Blend = 0.5, Detail = 1;
			internal GroundLayer[] Layers = { new() { Channel = 0 } };
			internal byte[][] Weights = Array.Empty<byte[]>();
			internal int Ww, Wh, Reads, TextureSize;
			public Values() { }
		}
		private Values _now = new();
		internal ushort[] Heights => _now.Heights;
		internal int W => _now.W;
		internal int H => _now.H;
		internal double Cell => _now.Cell;
		internal double MinY => _now.MinY;
		internal double HeightStep => (_now.MaxY - _now.MinY) / 65535.0;
		internal double Blend => _now.Blend;
		internal double Detail => _now.Detail;
		internal int Reads => _now.Reads;               // 0: by quality
		internal int TextureSize => _now.TextureSize;   // 0: by quality
		internal GroundLayer[] Layers => _now.Layers;
		internal byte[][] Weights => _now.Weights;
		internal (int W, int H) WeightSize => (_now.Ww, _now.Wh);
		internal double SizeX => (W - 1) * Cell;
		internal double SizeZ => (H - 1) * Cell;
		internal double Low, High;                      // least and largest height
		internal int HeightRev, WeightRev, Rev;         // Rev: any change

		// ── values ──
		/// <summary>All or none. material and physics are for the caller.</summary>
		internal void Apply(string call, IEnumerable<KeyValuePair<string, object?>> given, out bool hasLook, out Material? look, out PhysicsWorld? physics) {
			var to = _now; var none = new Values();
			hasLook = false; look = null; physics = null;
			bool heights = false, weights = false;
			double One(string key, object? v, double least, double most) => Math.Clamp(Material.Numbers(key, v, 1, 1, "a number")[0], least, most);
			try {
				foreach (var (key, v) in given) switch (key) {
					case "heights":
						if (v is not LuaHeightfield field) throw new MaterialError(key, $"'heights' needs a height map of HEIGHTMAP:Load, got {Material.What(v)}");
						if (field.W() < 2 || field.H() < 2) throw new MaterialError(key, "'heights' is an empty height map");
						int most = GraphicsInfo.MaxTextureSize;
						if (most > 0 && Math.Max(field.W(), field.H()) > most) throw new MaterialError(key, $"'heights' is over the {most} points of this graphics card");
						(to.Heights, to.W, to.H) = (field.Data, field.W(), field.H());
						heights = true;
						break;
					case "cell":
						to.Cell = v == null ? none.Cell : Material.Numbers(key, v, 1, 1, "a number")[0];
						if (to.Cell <= 0) throw new MaterialError(key, "'cell' must be above 0");
						break;
					case "minY": to.MinY = v == null ? none.MinY : Material.Numbers(key, v, 1, 1, "a number")[0]; break;
					case "maxY": to.MaxY = v == null ? none.MaxY : Material.Numbers(key, v, 1, 1, "a number")[0]; break;
					case "blend": to.Blend = v == null ? none.Blend : One(key, v, 0, 1); break;
					case "detail": to.Detail = v == null ? none.Detail : One(key, v, 0.1, 8); break;
					case "reads": to.Reads = v == null ? 0 : (int)One(key, v, 1, 4); break;
					case "textureSize": to.TextureSize = v == null ? 0 : (int)One(key, v, 16, 4096); break;
					case "layers":
						to.Layers = v == null ? none.Layers : ReadLayers(v);
						break;
					case "weights":
						(to.Weights, to.Ww, to.Wh) = v == null ? (none.Weights, 0, 0) : ReadWeights(v);
						weights = true;
						break;
					case "material":
						if (v is not (null or Material)) throw new MaterialError(key, $"'material' needs a material of CreateMaterial, got {Material.What(v)}");
						hasLook = true; look = v as Material;
						break;
					case "physics":
						physics = v is null or PhysicsWorld ? v as PhysicsWorld : throw new MaterialError(key, $"'physics' needs a physics world, got {Material.What(v)}");
						break;
					default: throw new MaterialError(key, $"unknown key '{key}'" + MaterialKeys.Hint(key, Keys));
				}
				if (to.W == 0) throw new MaterialError("heights", "'heights' is missing");
			} catch (MaterialError e) { throw new ArgumentException($"{call}: {e.Message}"); }
			_now = to;
			Rev++;
			if (heights) { HeightRev++; Measure(); }
			if (weights) WeightRev++;
			double a = MinY + HeightStep * _raw.Low, b = MinY + HeightStep * _raw.High;
			(Low, High) = (Math.Min(a, b), Math.Max(a, b));
		}

		private static GroundLayer[] ReadLayers(object v) {
			if (v is not object?[] list || !Array.TrueForAll(list, l => l is Dictionary<string, object?>)) throw new MaterialError("layers", $"'layers' needs a list of tables, got {Material.What(v)}");
			if (list.Length > LAYERS) throw new MaterialError("layers", $"'layers' takes up to {LAYERS} layers, got {list.Length}");
			return list.Select((l, i) => ReadLayer((Dictionary<string, object?>)l!, i)).ToArray();
		}
		private static GroundLayer ReadLayer(Dictionary<string, object?> given, int index) {
			var to = new GroundLayer();
			string group = $"layers[{index + 1}].";
			bool own = false;
			double One(string key, object? v, double least, double most) => Math.Clamp(Material.Numbers(key, v, 1, 1, "a number")[0], least, most);
			int Map(string key, object? v) => v is null or false ? -1 : Material.TexId(group, key, Material.Numbers(key, v, 1, 1, "a texture id")[0]);
			double[]? Span(string key, object? v, double fade) {
				if (v is null or false) return null;
				var n = Material.Numbers(key, v, 2, 3, "2 or 3 numbers");
				if (n[1] < n[0]) throw new MaterialError(key, $"'{key}' ends before it begins");
				return new[] { n[0], n[1], n.Length > 2 ? Math.Max(n[2], 1e-3) : fade };
			}
			try {
				foreach (var (key, v) in given) switch (key) {
					case "color": to.Color = Map(key, v); break;
					case "normal": to.Normal = Map(key, v); break;
					case "orm": to.Orm = Map(key, v); break;
					case "height": to.Height = Map(key, v); break;
					case "size":
						to.Size = Material.Numbers(key, v, 1, 1, "a number")[0];
						if (to.Size <= 0) throw new MaterialError(key, "'size' must be above 0");
						break;
					case "tint":
						var c = Material.Numbers(key, v, 1, 3, "1 or 3 numbers");
						if (c.Length == 2) throw new MaterialError(key, "'tint' needs 1 or 3 numbers, got 2 values");
						to.Tint = (c.Length == 1 ? new[] { c[0], c[0], c[0] } : c).Select(x => Math.Clamp(x, 0, 16)).ToArray();
						break;
					case "roughness": to.Roughness = One(key, v, 0, 1); break;
					case "metalness": to.Metalness = One(key, v, 0, 1); break;
					case "normalScale": to.NormalScale = One(key, v, -4, 4); break;
					case "steep": to.Steep = v is bool on ? on : throw new MaterialError(key, $"'steep' needs true or false, got {Material.What(v)}"); break;
					case "slope": to.Slope = Span(key, v, 8); break;
					case "altitude": to.Altitude = Span(key, v, 1); break;
					case "weight":
						own = true;
						if (v is null or false) { to.Channel = -1; break; }
						double n = Material.Numbers(key, v, 1, 1, "a number from 1 to 8")[0];
						to.Channel = n >= 1 && n <= LAYERS && n == Math.Floor(n) ? (int)n - 1 : throw new MaterialError(key, "'weight' needs a whole number from 1 to 8");
						break;
					default: throw new MaterialError(key, $"unknown key '{key}'" + MaterialKeys.Hint(key, s_layerKeys));
				}
			} catch (MaterialError e) { throw new MaterialError("layers", $"layer {index + 1}: {e.Message}"); }
			if (!own && !to.Rule) to.Channel = index;
			return to;
		}
		private static (byte[][], int, int) ReadWeights(object v) {
			var list = v as object?[] ?? new[] { v };
			if (list.Length > 2 || !Array.TrueForAll(list, x => x is LuaSplatmap)) throw new MaterialError("weights", $"'weights' needs 1 or 2 maps of HEIGHTMAP:LoadSplat, got {Material.What(v)}");
			var maps = list.Cast<LuaSplatmap>().Where(m => m.W() > 0).ToArray();   // an empty one: the file was not read
			if (maps.Length == 0) return (Array.Empty<byte[]>(), 0, 0);
			if (maps[^1].W() != maps[0].W() || maps[^1].H() != maps[0].H()) throw new MaterialError("weights", "'weights': both maps need the same size");
			return (maps.Select(m => m.Channels).ToArray(), maps[0].W(), maps[0].H());
		}

		// ── heights ──
		private (ushort Low, ushort High) _raw;
		private (int W, int H, ushort[] Low, ushort[] High)[] _boxes = Array.Empty<(int, int, ushort[], ushort[])>();   // per level
		internal int Levels => _boxes.Length;
		private void Measure() {
			var levels = new List<(int, int, ushort[], ushort[])>();
			int w = (W - 2) / NODE + 1, h = (H - 2) / NODE + 1;
			ushort[] low = new ushort[w * h], high = new ushort[w * h];
			for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) {
				ushort a = ushort.MaxValue, b = 0;
				for (int z = j * NODE; z <= Math.Min((j + 1) * NODE, H - 1); z++) for (int x = i * NODE; x <= Math.Min((i + 1) * NODE, W - 1); x++) {
					ushort v = Heights[z * W + x];
					a = Math.Min(a, v); b = Math.Max(b, v);
				}
				low[j * w + i] = a; high[j * w + i] = b;
			}
			levels.Add((w, h, low, high));
			while (w > 1 || h > 1) {
				var (pw, ph, pl, pt) = levels[^1];
				w = (pw + 1) / 2; h = (ph + 1) / 2;
				low = new ushort[w * h]; high = new ushort[w * h];
				for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) {
					ushort a = ushort.MaxValue, b = 0;
					for (int z = j * 2; z < Math.Min(j * 2 + 2, ph); z++) for (int x = i * 2; x < Math.Min(i * 2 + 2, pw); x++) { a = Math.Min(a, pl[z * pw + x]); b = Math.Max(b, pt[z * pw + x]); }
					low[j * w + i] = a; high[j * w + i] = b;
				}
				levels.Add((w, h, low, high));
			}
			_boxes = levels.ToArray();
			_raw = (low[0], high[0]);
		}
		private double Y(int x, int z) => MinY + Heights[z * W + x] * HeightStep;
		/// <summary>Height on the triangles of the finest level, null outside.</summary>
		internal double? HeightAt(double x, double z) {
			double fx = x / Cell, fz = z / Cell;
			if (!(fx >= 0 && fz >= 0 && fx <= W - 1 && fz <= H - 1)) return null;
			int ix = Math.Min((int)fx, W - 2), iz = Math.Min((int)fz, H - 2);
			double tx = fx - ix, tz = fz - iz, a = Y(ix, iz), c = Y(ix + 1, iz + 1);
			if (tz >= tx) { double b = Y(ix, iz + 1); return a + (b - a) * tz + (c - b) * tx; }
			double d = Y(ix + 1, iz);
			return a + (d - a) * tx + (c - d) * tz;
		}
		internal (double X, double Y, double Z) NormalAt(int x, int z, int step = 1) {
			int x0 = Math.Max(x - step, 0), x1 = Math.Min(x + step, W - 1), z0 = Math.Max(z - step, 0), z1 = Math.Min(z + step, H - 1);
			double nx = (Y(x0, z) - Y(x1, z)) / ((x1 - x0) * Cell), nz = (Y(x, z0) - Y(x, z1)) / ((z1 - z0) * Cell), l = Math.Sqrt(nx * nx + nz * nz + 1);
			return (nx / l, 1 / l, nz / l);
		}

		// ── levels of detail ──
		/// <summary>The blocks to draw. sees: centre and half size of a box in the space of the map.</summary>
		internal void Select(in GroundEye eye, Func<double, double, double, double, double, double, bool> sees, List<GroundNode> into) => Visit(eye, sees, into, Levels - 1, 0, 0);
		private void Visit(in GroundEye eye, Func<double, double, double, double, double, double, bool> sees, List<GroundNode> into, int level, int i, int j) {
			ref var boxes = ref _boxes[level];
			if (i >= boxes.W || j >= boxes.H) return;
			double side = (NODE << level) * Cell;
			double x0 = i * side, z0 = j * side, x1 = Math.Min(x0 + side, SizeX), z1 = Math.Min(z0 + side, SizeZ);
			double a = MinY + boxes.Low[j * boxes.W + i] * HeightStep, b = MinY + boxes.High[j * boxes.W + i] * HeightStep;
			if (!sees((x0 + x1) / 2, (a + b) / 2, (z0 + z1) / 2, (x1 - x0) / 2, Math.Abs(b - a) / 2, (z1 - z0) / 2)) return;
			if (level == 0 || Distance(eye, x0, z0, x1, z1) >= eye.Range * (1 << level - 1)) {
				int step = 1 << level;
				into.Add(new(i * NODE * step, j * NODE * step, step, level == Levels - 1 ? ENDLESS : (float)(eye.Range * step)));
				return;
			}
			for (int k = 0; k < 4; k++) Visit(eye, sees, into, level - 1, i * 2 + (k & 1), j * 2 + (k >> 1));
		}
		private static double Distance(in GroundEye e, double x0, double z0, double x1, double z1) {
			if (e.Flat >= 0) return e.Flat;
			double dx = Math.Max(Math.Max(x0 - e.X, e.X - x1), 0), dz = Math.Max(Math.Max(z0 - e.Z, e.Z - z1), 0);
			return Math.Sqrt(dx * dx + dz * dz + e.Over2);
		}
		/// <summary>Place of a corner of the grid, as ground_vertex.glsl puts it.</summary>
		internal (double X, double Y, double Z) Corner(in GroundEye e, in GroundNode n, int i, int j) {
			int step = (int)n.Step, x = Math.Min((int)n.X + i * step, W - 1), z = Math.Min((int)n.Z + j * step, H - 1);
			int qx = Math.Min((int)n.X + i / 2 * 2 * step, W - 1), qz = Math.Min((int)n.Z + j / 2 * 2 * step, H - 1);
			double k = Math.Clamp((Distance(e, x * Cell, z * Cell, x * Cell, z * Cell) / n.Range - MORPH_FROM) / (MORPH_TO - MORPH_FROM), 0, 1);
			return ((x + (qx - x) * k) * Cell, Y(x, z) + (Y(qx, qz) - Y(x, z)) * k, (z + (qz - z) * k) * Cell);
		}

		// ── layers ──
		// scale and offset of the rise, of the fall
		internal static (double A, double B, double C, double D) Ramp(double[]? span, double open = double.NegativeInfinity, double shut = double.PositiveInfinity) {
			if (span == null) return (0, 1, 0, 1);
			double k = 1 / span[2];
			var rise = span[0] <= open ? (0.0, 1.0) : (k, 0.5 - span[0] * k);
			var fall = span[1] >= shut ? (0.0, 1.0) : (-k, 0.5 + span[1] * k);
			return (rise.Item1, rise.Item2, fall.Item1, fall.Item2);
		}
		private static double At((double A, double B, double C, double D) r, double v) => Math.Clamp(v * r.A + r.B, 0, 1) * Math.Clamp(v * r.C + r.D, 0, 1);
		internal static (double, double, double, double) SlopeRamp(GroundLayer l) => Ramp(l.Slope, 0, 90);
		internal static (double, double, double, double) AltitudeRamp(GroundLayer l) => Ramp(l.Altitude);
		private double Painted(int channel, double u, double v) {
			if (channel < 0) return 1;
			if (channel >> 2 >= Weights.Length) return 0;
			var map = Weights[channel >> 2];
			double x = Math.Clamp(u * _now.Ww - 0.5, 0, _now.Ww - 1), y = Math.Clamp(v * _now.Wh - 0.5, 0, _now.Wh - 1);
			int x0 = (int)x, y0 = (int)y, x1 = Math.Min(x0 + 1, _now.Ww - 1), y1 = Math.Min(y0 + 1, _now.Wh - 1);
			double Texel(int i, int j) => map[(j * _now.Ww + i) * 4 + (channel & 3)] / 255.0;
			double top = Texel(x0, y0) + (Texel(x1, y0) - Texel(x0, y0)) * (x - x0), low = Texel(x0, y1) + (Texel(x1, y1) - Texel(x0, y1)) * (x - x0);
			return top + (low - top) * (y - y0);
		}
		/// <summary>Share of every layer before the blend by height, as in ground.glsl. slope in degrees.</summary>
		internal double[] Shares(double x, double z, double y, double slope) {
			var w = new double[Layers.Length];
			double u = x / SizeX, v = z / SizeZ, sum = 0, left = 1;
			int first = Math.Max(Array.FindIndex(Layers, l => !l.Rule), 0);
			for (int i = 0; i < w.Length; i++) if (!Layers[i].Rule) sum += w[i] = Layers[i].Channel < 0 ? 0 : Painted(Layers[i].Channel, u, v);
			for (int i = w.Length - 1; i >= 0; i--) {
				if (!Layers[i].Rule) { w[i] = sum > 0 ? w[i] / sum * left : 0; continue; }
				double k = At(SlopeRamp(Layers[i]), slope) * At(AltitudeRamp(Layers[i]), y) * Painted(Layers[i].Channel, u, v);
				w[i] = left * k; left *= 1 - k;
			}
			if (sum <= 0) w[first] += left;
			double all = w.Sum();
			for (int i = 0; i < w.Length; i++) w[i] /= all;
			return w;
		}

		// ── other renderers ──
		private const int COARSE = 128;
		private int CoarseStep => Math.Max(1, (Math.Max(W, H) - 2) / COARSE + 1);
		internal int CoarseCount => ((W - 2) / CoarseStep + 1) * ((H - 2) / CoarseStep + 1);
		/// <summary>The map as textured quads (PrimLayout), one layer each.</summary>
		internal double[] Coarse() {
			int step = CoarseStep, at = 0;
			var d = new double[CoarseCount * PrimLayout.TexQuadStride];
			for (int z0 = 0; z0 < H - 1; z0 += step) for (int x0 = 0; x0 < W - 1; x0 += step) {
				int x1 = Math.Min(x0 + step, W - 1), z1 = Math.Min(z0 + step, H - 1);
				void Put(int i, int x, int z) { d[at + i * 3] = x * Cell; d[at + i * 3 + 1] = Y(x, z); d[at + i * 3 + 2] = z * Cell; }
				Put(0, x0, z0); Put(1, x0, z1); Put(2, x1, z1); Put(3, x1, z0);
				var shares = Shares((x0 + x1) * Cell / 2, (z0 + z1) * Cell / 2, Y((x0 + x1) / 2, (z0 + z1) / 2), Math.Acos(Math.Min(NormalAt((x0 + x1) / 2, (z0 + z1) / 2, step).Y, 1)) * 180 / Math.PI);
				var layer = Layers[Array.IndexOf(shares, shares.Max())];
				d[at + PrimLayout.TexQuadTex] = layer.Color;
				d[at + PrimLayout.TexQuadUMax] = (x1 - x0) * Cell / layer.Size; d[at + PrimLayout.TexQuadVMax] = (z1 - z0) * Cell / layer.Size;
				d[at + PrimLayout.TexQuadShade] = 1;
				at += PrimLayout.TexQuadStride;
			}
			return d;
		}
		/// <summary>The ground and four walls around it, as HEIGHTMAP:BuildTerrain adds them.</summary>
		internal void AddTo(PhysicsWorld world) {
			for (int z = 0; z < H - 1; z++) for (int x = 0; x < W - 1; x++) {
				double x0 = x * Cell, z0 = z * Cell, x1 = x0 + Cell, z1 = z0 + Cell;
				world.AddQuad(x0, Y(x, z), z0, x0, Y(x, z + 1), z1, x1, Y(x + 1, z + 1), z1, x1, Y(x + 1, z), z0);
			}
			double bw = SizeX, bd = SizeZ, lo = Math.Min(MinY, _now.MaxY) - 3, hi = Math.Max(MinY, _now.MaxY) + 6;
			world.AddQuad(0, lo, 0, bw, lo, 0, bw, hi, 0, 0, hi, 0);
			world.AddQuad(0, lo, bd, bw, lo, bd, bw, hi, bd, 0, hi, bd);
			world.AddQuad(0, lo, 0, 0, lo, bd, 0, hi, bd, 0, hi, 0);
			world.AddQuad(bw, lo, 0, bw, lo, bd, bw, hi, bd, bw, hi, 0);
		}
	}
}
