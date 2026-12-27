using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading;

namespace OpenTaiko {
	// light of a scene's surfaces and probes, computed on the CPU
	internal sealed class RtBaker : IBakeWork {
		/// <summary>Number of this way to bake, part of a file. Grows when the same inputs give other light.</summary>
		internal const int BAKER = 2;
		/// <summary>Off in tests: light may cross walls.</summary>
		internal static bool Guards = true;
		internal static int Threads;               // of the next jobs, 0 = half of the cores

		private const int BATCH = 1 << 16;         // samples a worker takes at once
		private const float NEAR = 0.05f;          // least distance of a probe to a surface

		private readonly BakeSettings _set;
		private readonly Raytracer _tracer;
		private readonly List<(int Id, SceneObject O)> _lit = new();
		private readonly Dictionary<int, BakeTag> _tags = new();
		private readonly bool[] _mapped;           // object with a normal map, by place in _lit
		private readonly int _samples, _threads;
		private volatile bool _stop, _done;
		private volatile string _stage = "charts";
		private double _progress;
		private long _taken, _finished, _all = 1;
		private Exception? _error;
		private readonly object _lock = new();

		public BakeData Result { get; } = new();
		public string Stage => _stage;
		public double Progress => Volatile.Read(ref _progress);

		/// <summary>Copies the inputs and starts the work. For the main thread.</summary>
		internal static IBakeWork Start(Lua3DScene s, BakeSettings set) => new RtBaker(s, set);

		private RtBaker(Lua3DScene s, BakeSettings set) {
			_set = set; _samples = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Clamp(set.Samples, 1, 1 << 16));
			_threads = Threads > 0 ? Threads : Math.Max(Environment.ProcessorCount / 2, 1);
			Result.Settings = set; Result.Baker = BAKER;

			var copy = new Lua3DScene { _linearLight = true, _skyStrength = 0 };
			var pick = set.Objects == null ? null : new HashSet<int>(set.Objects);
			var ids = new Dictionary<SceneObject, int>();
			foreach (var (id, o) in s._objects.OrderBy(x => x.Key)) {
				if (!o.Visible || o.N <= 0 || o.Kind is < 0 or > 2 || o.Overlay || o.ScreenTex || o.SurfaceSrc != null) continue;
				if (o.Pass != 0 && o.A < 128) continue;   // a decal would shade the floor below
				var c = Copy(o);
				copy._objects[id] = c; ids[c] = id;
				if (!set.Lightmap || pick != null && !pick.Contains(id) || !LightCharts.Takes(o)) continue;
				_lit.Add((id, c)); _tags[id] = BakeHash.Tag(o);
			}
			copy._materials.AddRange(s._materials);
			_mapped = _lit.Select(x => Mapped(s, s._objects[x.Id])).ToArray();
			CopyTextures(s, copy);
			int late = Lights(s, copy);
			var dark = Dark(copy);
			_tracer = Raytracer.ForBake(copy, dark, Math.Clamp(set.Bounces, 0, 7), set.Glow, late, s._sunMode == LightMode.Mixed, s._sunSize);
			var rays = _tracer.Rays;
			for (int i = 0; i < rays.NumTri; i++) rays.Geo[rays.TriOff + i * RtScene.TRI + 11] = 1;   // shade given by hand is not a colour
			var open = copy._lights.Select(l => new Vector3((float)l.X, (float)l.Y, (float)l.Z)).ToList();
			foreach (var b in set.Boxes) open.Add((b.Min + b.Max) / 2);
			if (set.Room is { Length: 6 } r) open.Add(new((float)(r[0] + r[3]) / 2, (float)(r[1] + r[4]) / 2, (float)(r[2] + r[5]) / 2));
			var kept = _lit.Select(x => x.O).ToHashSet();
			foreach (var o in copy._objects.Values) if (!kept.Contains(o)) { o.DropExpanded(); if (o.Mesh == null) o.Data = Array.Empty<double>(); }
			Worker(() => Run(open), "bake").Start();
		}

		public bool Step(double ms) {
			if (_error != null) throw new InvalidOperationException(_stage, _error);
			return _done;
		}
		public void Dispose() => _stop = true;

		// ── inputs ──
		private static SceneObject Copy(SceneObject o) {
			var c = new SceneObject {
				Kind = o.Kind, N = o.N, Transform = (double[]?)o.Transform?.Clone(), Material = o.Material, Look = o.Look, PartLooks = (Material?[]?)o.PartLooks?.Clone(), FileLooks = o.FileLooks,
				R = o.R, G = o.G, B = o.B, A = o.A, TintR = o.TintR, TintG = o.TintG, TintB = o.TintB, FlatR = o.FlatR, FlatG = o.FlatG, FlatB = o.FlatB, EmR = o.EmR, EmG = o.EmG, EmB = o.EmB,
				HasNormal = o.HasNormal, Nx = o.Nx, Ny = o.Ny, Nz = o.Nz, VnOn = o.VnOn, Lit = o.Lit, Pass = o.Pass, AfterOpaque = o.AfterOpaque, SplatSprite = o.SplatSprite, Pose = o.Mesh == null ? o.Pose : null,
				ShadeYaw = o.ShadeYaw, MeshMirror = o.MeshMirror, MeshShade = o.MeshShade, GeomVersion = o.GeomVersion,
			};
			if (o.Mesh is { } m) {
				var bytes = m.Bytes();
				c.Mesh = new MeshGeometry {
					Vertices = m.Vertices, Version = m.Version, Grid = m.Grid, Index16 = m.Index16, Index32 = m.Index32, Has = m.Has,
					Packed = m.Moves ? (byte[])bytes.Clone() : bytes, Parts = (MeshPart[])m.Parts.Clone(),
				};
				c.MeshParts = (int[]?)o.MeshParts?.Clone(); c.MeshTex = (int[]?)o.MeshTex?.Clone();
			} else {
				var d = o.D;   // reads released geometry again
				c.Data = o.Shared ? d : (double[])d.Clone(); c.VN = o.Shared ? o.VN : (double[]?)o.VN?.Clone();
			}
			return c;
		}

		private static bool Mapped(Lua3DScene s, SceneObject o) {
			bool Has(Material? m) => m != null && (m.Maps[1].Tex >= 0 || (m.Want & MatBits.Detail) != 0);
			if (Has(o.Look) || o.PartLooks?.Any(Has) == true || o.FileLooks?.Any(Has) == true) return true;
			return Textures(o).Any(id => s._tex.TryGetValue(id, out var t) && t.Normal >= 0);
		}
		private static IEnumerable<int> Textures(SceneObject o) {
			if (o.Mesh != null) return o.MeshTex ?? Array.Empty<int>();
			int at = PrimLayout.TexAt(o.Kind), stride = PrimLayout.Stride(o.Kind);
			var found = new HashSet<int>();
			if (at >= 0) { var d = o.D; for (int i = 0; i < o.N; i++) found.Add((int)d[i * stride + at]); }
			return found;
		}

		// small copies of the colours, without normal maps
		private static void CopyTextures(Lua3DScene s, Lua3DScene to) {
			var ids = new HashSet<int>();
			foreach (var o in to._objects.Values) ids.UnionWith(Textures(o));
			foreach (var m in s._materials) { ids.Add(m.Maps[0].Tex); ids.Add(m.Maps[3].Tex); }
			var files = new GltfModel.MaterialBatch();
			foreach (int id in ids.Where(i => i >= 0).Order()) {
				if (!s._tex.TryGetValue(id, out var t) || t.W <= 0 || t.H <= 0) continue;
				var pix = Pixels(t, files); int w = t.W, h = t.H;
				if (pix == null || pix.Length < (long)w * h) {
					if (!t.GpuOnly) continue;
					static int Byte(float v) => (int)Math.Clamp(v * 255 + 0.5f, 0, 255);
					pix = new[] { Byte(t.AvR) << 16 | Byte(t.AvG) << 8 | Byte(t.AvB) }; w = h = 1;
				}
				to._tex[id] = Small(pix, w, h);
			}
			if (s._environment is not { Strength: > 0 } env) return;
			if (env.Source.From == EnvFrom.Image) {
				if (!s._tex.TryGetValue(env.Source.Texture, out var t)) return;
				int free = -1;   // no object names it
				to._tex[free] = new TexEntry { W = t.W, H = t.H, Fmt = t.Fmt, Data = t.Data, Half = t.Half, ReadHalf = t.ReadHalf, Pix = t.Fmt == 2 ? null : Pixels(t, files) };
				to._environment = env with { Source = env.Source with { Texture = free } };
			} else if (env.Source.From == EnvFrom.Gradient) to._environment = env;
			else Trace.TraceInformation("bake: SetEnvironment from 'sky' and 'scene' is left out, the flat ambient stands in");
		}
		// the pixels, the entry stays as it is
		internal static int[]? Pixels(TexEntry t, GltfModel.MaterialBatch files) {
			if (t.Pix != null) return t.Pix;
			try {
				if (t.Pending is { } p) return p.Pixels(t.W * t.H);
				return t.Material is { } m ? files.Read(m.Key, m.Index, t.Sizes) : t.Reload?.Invoke();
			} catch (Exception e) { Trace.TraceWarning($"bake: a texture could not be read: {e.Message}"); return null; }
		}
		internal static TexEntry Small(int[] pix, int w, int h) {
			const int most = 128;
			int W = Math.Min(w, most), H = Math.Min(h, most); var to = new int[W * H];
			if (W == w && H == h) Array.Copy(pix, to, to.Length);
			else for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) {
				double r = 0, g = 0, b = 0; int n = 0, holes = 0;   // below 0: a hole
				for (int j = (int)((long)y * h / H); j < (y + 1L) * h / H; j++) for (int i = (int)((long)x * w / W); i < (x + 1L) * w / W; i++) {
					int p = pix[j * w + i];
					if (p < 0) { holes++; continue; }
					r += Linear[p >> 16 & 255]; g += Linear[p >> 8 & 255]; b += Linear[p & 255]; n++;
				}
				static int Byte(double v) => (int)Math.Clamp(LightConvert.ToDisplay(v) * 255 + 0.5, 0, 255);
				to[y * W + x] = (n == 0 ? 0 : Byte(r / n) << 16 | Byte(g / n) << 8 | Byte(b / n)) | (holes > n ? int.MinValue : 0);
			}
			return new TexEntry { Pix = to, W = W, H = H };
		}
		private static readonly double[] Linear = Enumerable.Range(0, 256).Select(i => LightConvert.ToLinear(i / 255.0)).ToArray();

		// baked lamps first, then mixed ones. Gives the number of the baked
		private int Lights(Lua3DScene s, Lua3DScene to) {
			var lamps = new Vector3[s._lights.Count]; LinearLight flat;
			if (s._linearLight) {
				for (int i = 0; i < lamps.Length; i++) lamps[i] = new((float)s._lights[i].R, (float)s._lights[i].G, (float)s._lights[i].B);
				flat = new() { Ambient = new((float)s._ambR, (float)s._ambG, (float)s._ambB), Sun = new((float)s._sunR, (float)s._sunG, (float)s._sunB) };
			} else flat = s.LinearLights(lamps, s._lights);
			int late = 0;
			foreach (var mode in new[] { LightMode.Baked, LightMode.Mixed }) for (int i = 0; i < lamps.Length; i++) {
				var l = s._lights[i];
				if (l.Mode != mode || !l.Reaches(1)) continue;   // other layers stay live
				(l.R, l.G, l.B, l.Handle, l.Linear) = (lamps[i].X, lamps[i].Y, lamps[i].Z, null, true);
				to._lights.Add(l);
				if (mode == LightMode.Mixed && _set.Lightmap && Result.Shaded.Count < SHADED) Result.Shaded.Add(new((float)l.X, (float)l.Y, (float)l.Z));
				if (mode == LightMode.Baked) { late++; Result.Lamps.Add(new((float)l.X, (float)l.Y, (float)l.Z)); }
			}
			(to._ambR, to._ambG, to._ambB) = (flat.Ambient.X, flat.Ambient.Y, flat.Ambient.Z);
			(to._sunX, to._sunY, to._sunZ) = (s._sunX, s._sunY, s._sunZ);
			if (s._sunMode != LightMode.Live) (to._sunR, to._sunG, to._sunB) = (flat.Sun.X, flat.Sun.Y, flat.Sun.Z);
			Result.SunBaked = s._sunMode == LightMode.Baked;
			_late = late;
			return late;
		}

		// glowing things around a lamp give no light, the lamp does. Small ones let it out
		private Dictionary<SceneObject, float> Dark(Lua3DScene s) {
			var dark = new Dictionary<SceneObject, float>();
			if (s._lights.Count == 0) return dark;
			Vector3 low = new(float.MaxValue), high = new(float.MinValue);
			foreach (var (_, o) in _lit) { var (a, b) = Box(o); low = Vector3.Min(low, a); high = Vector3.Max(high, b); }
			foreach (var b in _set.Boxes) { low = Vector3.Min(low, b.Min); high = Vector3.Max(high, b.Max); }
			float room = Most(high - low);
			foreach (var o in s._objects.Values) {
				if (!Glows(s, o)) continue;
				var (a, b) = Box(o); var more = (b - a) * 0.025f + new Vector3(1e-4f);
				if (s._lights.Exists(l => l.X >= a.X - more.X && l.Y >= a.Y - more.Y && l.Z >= a.Z - more.Z && l.X <= b.X + more.X && l.Y <= b.Y + more.Y && l.Z <= b.Z + more.Z))
					dark[o] = Most(b - a) <= room / 4 ? -2 : -1;
			}
			return dark;
			static float Most(Vector3 v) => Math.Max(v.X, Math.Max(v.Y, v.Z));
		}
		private static bool Glows(Lua3DScene s, SceneObject o) {
			bool Shines(Material? m) => m != null && RtMaterial.From(m) is var t && (t.ER + t.EG + t.EB > 0 || t.Kind >= RtMaterial.Glow);
			return o.EmR > 0 || o.EmG > 0 || o.EmB > 0 || o.PartLooks?.Any(Shines) == true || (uint)o.Material < (uint)s._materials.Count && Shines(s._materials[o.Material]);
		}
		private static (Vector3, Vector3) Box(SceneObject o) {
			Vector3 low = new(float.MaxValue), high = new(float.MinValue);
			var d = o.D; int stride = PrimLayout.Stride(o.Kind), step = PrimLayout.CornerStep(o.Kind); var t = o.Transform;
			for (int i = 0; i < o.N; i++) for (int c = 0; c < PrimLayout.Corners(o.Kind); c++) {
				int k = i * stride + c * step; double x = d[k], y = d[k + 1], z = d[k + 2];
				var p = t == null ? new Vector3((float)x, (float)y, (float)z)
					: new((float)(t[0] * x + t[1] * y + t[2] * z + t[3]), (float)(t[4] * x + t[5] * y + t[6] * z + t[7]), (float)(t[8] * x + t[9] * y + t[10] * z + t[11]));
				low = Vector3.Min(low, p); high = Vector3.Max(high, p);
			}
			return (low, high);
		}

		// ── work ──
		private Thread Worker(Action body, string name) => new(() => {
			try { body(); } catch (Exception e) { Fail(e); }
		}) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = name, CurrentCulture = CultureInfo.InvariantCulture };
		private void Fail(Exception e) {
			lock (_lock) {
				if (_error != null || _stop && !_done) { _stop = true; return; }
				_stop = true; _stage = e.Message; _error = e;
			}
			Trace.TraceError($"bake: {e}");
		}

		private void Run(List<Vector3> open) {
			var time = Stopwatch.StartNew(); var rays = _tracer.Rays;
			rays.Flatten(); rays.MarkSolids(open);
			ChartMap? map = null; float[] sums = Array.Empty<float>(); var work = new List<int>();
			if (_lit.Count > 0) {
				map = LightCharts.Build(_lit, rays, _set);
				if (map.Objects.Count == 0) map = null;
			}
			if (map != null) {
				sums = new float[map.Width * map.Height * 16];
				if (Result.Shaded.Count > 0) _shade = new byte[map.Width * map.Height * 3];
				for (int t = 0; t < map.Width * map.Height; t++) if (map.First[t + 1] > map.First[t]) work.Add(t);
			} else if (_set.Lightmap) Trace.TraceWarning("bake: no surface that takes a lightmap");
			var probes = new List<(ProbeBox Box, float[] Sums)>(); int count = 0;
			if (_set.Probes) foreach (var ask in _set.Boxes) {
				var (nx, ny, nz) = (Axis(ask.Max.X - ask.Min.X), Axis(ask.Max.Y - ask.Min.Y), Axis(ask.Max.Z - ask.Min.Z));
				int Axis(float l) => Math.Max((int)Math.Round(l / Math.Max(ask.Spacing, 1e-3)) + 1, 2);
				long n = (long)nx * ny * nz; if (n > 1 << 18) throw new InvalidOperationException($"{n} probes, at most {1 << 18}");
				var step = (ask.Max - ask.Min) / new Vector3(nx - 1, ny - 1, nz - 1);
				var box = new ProbeBox { Min = ask.Min, Step = step, Nx = nx, Ny = ny, Nz = nz, Sh = new Half[n * 12], Valid = new byte[n] };
				probes.Add((box, new float[n * 16])); Result.Probes.Add(box); count += (int)n;
			}
			_all = Math.Max(work.Count + count, 1); _stage = "tracing";
			int batch = Math.Clamp(BATCH / _samples, 16, 4096);
			Together(() => {
				Span<LightPoint> four = stackalloc LightPoint[4]; Span<Vector2> places = stackalloc Vector2[4];
				while (!_stop) {
					long from = Interlocked.Add(ref _taken, batch) - batch, to = Math.Min(from + batch, _all);
					if (from >= _all) return;
					for (long i = from; i < to && !_stop; i++) {
						if (i < work.Count) Surface(map!, work[(int)i], sums, four, places);
						else {
							int k = (int)i - work.Count, b = 0;
							while (b < probes.Count && k >= probes[b].Box.Valid.Length) k -= probes[b++].Box.Valid.Length;
							if (b < probes.Count) Air(probes[b].Box, k, (uint)(i - work.Count), probes[b].Sums);
						}
					}
					lock (_lock) { _finished += to - from; Volatile.Write(ref _progress, 0.97 * _finished / _all); }
				}
			});
			if (_stop) return;
			double traced = time.Elapsed.TotalSeconds;
			_stage = "finishing";
			foreach (var (box, light) in probes) Probes(box, light);
			if (map != null) {
				LightFilter.Denoise(sums, map); if (_stop) return;
				LightFilter.Fill(sums, map); if (_stop) return;
				Page(map, sums);
				if (Result.Shaded.Count > 0) Shades(map, sums);
			} else Result.Shaded.Clear();
			Trace.TraceInformation(string.Create(CultureInfo.InvariantCulture, $"bake: {work.Count} texels and {count} probes, {_samples} samples, {rays.NumTri} triangles, {_threads} threads, {traced:0.0} s and {time.Elapsed.TotalSeconds - traced:0.0} s"));
			lock (_lock) { Volatile.Write(ref _progress, 1); _stage = "done"; _done = true; }
		}
		private void Together(Action body) {
			var more = Enumerable.Range(1, _threads - 1).Select(i => Worker(body, "bake")).ToList();
			foreach (var t in more) t.Start();
			try { body(); } finally { foreach (var t in more) t.Join(); }
		}

		private void Surface(ChartMap map, int texel, float[] sums, Span<LightPoint> four, Span<Vector2> places) {
			int n = LightCharts.Points(map, texel, four, places), kept = 0; Vector2 mid = default; Vector3 way = default;
			for (int i = 0; i < n; i++) {
				if (Guards && _tracer.Rays.Inside(four[i].At, four[i].Flat)) continue;
				mid += places[i]; way += four[i].Normal; four[kept++] = four[i];
			}
			if (kept == 0) return;
			for (int i = kept; i < 4; i++) four[i] = four[i - kept];
			map.Kept[texel] = mid / kept; map.Facing[texel] = way.LengthSquared() > 1e-8f ? Vector3.Normalize(way) : four[0].Normal;
			_tracer.Gather(four, (uint)texel, 0, _samples, _samples, sums.AsSpan(texel * 16, 16));
			for (int i = 0; i < Result.Shaded.Count; i++) _shade[texel * 3 + i] = (byte)Math.Round(_tracer.Reached(_late + i, four, (uint)texel) * 255);
		}

		private void Air(ProbeBox b, int k, uint number, float[] sums) {
			var at = b.Min + b.Step * new Vector3(k % b.Nx, k / b.Nx % b.Ny, k / b.Nx / b.Ny);
			if (!Free(b, at, out var p)) return;
			b.Valid[k] = 1;
			Span<LightPoint> one = stackalloc LightPoint[1]; one[0] = new(p, default, default);
			_tracer.Gather(one, 0x5b3a0000u + number, 0, _samples, _samples, sums.AsSpan(k * 16, 16));
		}
		// the place itself or one a quarter of the way to the neighbours: sides, then edges and corners
		private bool Free(ProbeBox b, Vector3 at, out Vector3 p) {
			var end = b.Min + b.Step * new Vector3(b.Nx - 1, b.Ny - 1, b.Nz - 1); p = at;
			if (Clear(at)) return true;
			for (int axes = 1; axes <= 3; axes++) for (int i = 0; i < 27; i++) {
				Vector3 d = new(i % 3 - 1, i / 3 % 3 - 1, i / 9 - 1);
				if (Math.Abs(d.X) + Math.Abs(d.Y) + Math.Abs(d.Z) != axes) continue;
				p = at + d * b.Step / 4;
				if (Vector3.Clamp(p, b.Min - new Vector3(1e-4f), end + new Vector3(1e-4f)) == p && Clear(p)) return true;
			}
			return false;
		}
		private bool Clear(Vector3 p) {
			if (_tracer.Rays.Inside(p, default)) return false;
			for (int i = 0; i < 27; i++) {
				if (i == 13) continue;
				var d = Vector3.Normalize(new Vector3(i % 3 - 1, i / 3 % 3 - 1, i / 9 - 1));
				if (_tracer.Rays.AnyTri(p.X, p.Y, p.Z, d.X, d.Y, d.Z, 0, NEAR, false)) return false;
			}
			return true;
		}

		private static void Probes(ProbeBox b, float[] sums) {
			int n = b.Valid.Length; var v = new float[n * 12]; var known = new bool[n]; int left = 0;
			for (int k = 0; k < n; k++) {
				if (b.Valid[k] == 0) { left++; continue; }
				known[k] = true; float count = sums[k * 16 + 15];
				for (int c = 0; c < 3; c++) {
					for (int a = 0; a < 3; a++) v[k * 12 + c * 4 + a] = 2 * sums[k * 16 + 4 + c * 4 + a] / count;
					v[k * 12 + c * 4 + 3] = sums[k * 16 + c] / count;
				}
			}
			for (bool again = left < n; again && left > 0;) {   // the mean of the neighbours, ring by ring
				again = false; var next = (bool[])known.Clone();
				for (int k = 0; k < n; k++) {
					if (known[k]) continue;
					int x = k % b.Nx, y = k / b.Nx % b.Ny, z = k / b.Nx / b.Ny, m = 0;
					void Take(int i) { if (!known[i]) return; for (int a = 0; a < 12; a++) v[k * 12 + a] += v[i * 12 + a]; m++; }
					if (x > 0) Take(k - 1); if (x < b.Nx - 1) Take(k + 1);
					if (y > 0) Take(k - b.Nx); if (y < b.Ny - 1) Take(k + b.Nx);
					if (z > 0) Take(k - b.Nx * b.Ny); if (z < b.Nz - 1) Take(k + b.Nx * b.Ny);
					if (m == 0) continue;
					for (int a = 0; a < 12; a++) v[k * 12 + a] /= m;
					next[k] = again = true; left--;
				}
				known = next;
			}
			for (int i = 0; i < v.Length; i++) b.Sh[i] = (Half)Math.Clamp(v[i], -65504f, 65504f);
		}

		// ── shadows of mixed lamps ──
		private const int SHADED = 3;              // lamps, one colour of a layer each
		private byte[] _shade = Array.Empty<byte>(); private int _late;
		// one more layer. Takes the place of the sums
		private void Shades(ChartMap map, float[] sums) {
			int n = map.Width * map.Height;
			for (int t = 0; t < n; t++) {
				var s = sums.AsSpan(t * 16, 16); bool known = map.Kept[t] != default;
				s.Clear();
				if (!known) continue;
				for (int i = 0; i < 3; i++) s[i] = _shade[t * 3 + i] / 255f;
				s[15] = 1;
			}
			LightFilter.Fill(sums, map);
			var image = Result.Images[^1]; int at = image.Bytes!.Length; var to = new byte[at + n * 4];
			image.Bytes.CopyTo(to, 0);
			var word = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(to.AsSpan(at));
			for (int t = 0; t < n; t++) { var s = sums.AsSpan(t * 16, 16); word[t] = s[15] > 0 ? LightFilter.Pack(s[0] / s[15], s[1] / s[15], s[2] / s[15]) : LightFilter.Pack(1, 1, 1); }
			(image.Bytes, image.Layers) = (to, image.Layers + 1);
		}

		// colour, then the direction it comes from when an object has a normal map
		private void Page(ChartMap map, float[] sums) {
			bool ways = false;
			for (int i = 0; i < _lit.Count; i++) if (_mapped[i] && map.Objects.Exists(o => o.Id == _lit[i].Id)) ways = true;
			int n = map.Width * map.Height; var to = new byte[n * (ways ? 8 : 4)];
			var word = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(to.AsSpan());
			uint none = LightFilter.Pack(0.5f, 0.5f, 0.5f);
			for (int t = 0; t < n; t++) {
				var s = sums.AsSpan(t * 16, 16); float count = s[15];
				if (count > 0) word[t] = LightFilter.Pack(s[0] / count, s[1] / count, s[2] / count);
				if (!ways) continue;
				word[n + t] = none;
				float all = 0.2126f * s[0] + 0.7152f * s[1] + 0.0722f * s[2]; if (!(all > 0)) continue;
				var d = new Vector3(0.2126f * s[4] + 0.7152f * s[8] + 0.0722f * s[12], 0.2126f * s[5] + 0.7152f * s[9] + 0.0722f * s[13], 0.2126f * s[6] + 0.7152f * s[10] + 0.0722f * s[14]) / all;
				float l = d.Length(); if (l > 1) d /= l;
				word[n + t] = LightFilter.Pack(d.X * 0.5f + 0.5f, d.Y * 0.5f + 0.5f, d.Z * 0.5f + 0.5f);
			}
			Result.Images.Add(new BakeImage { Name = "light", Format = BakeFormat.Rgb9E5, W = map.Width, H = map.Height, Layers = ways ? 2 : 1, Bytes = to });
			foreach (var o in map.Objects) { o.Tag = _tags[o.Id]; Result.Objects.Add(o); }
		}
	}
}
