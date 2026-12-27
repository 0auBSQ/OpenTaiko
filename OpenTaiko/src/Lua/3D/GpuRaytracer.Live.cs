using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// rays for the rasterizer: the scene on the card, their programs
	internal sealed partial class GpuRaytracer {
		private static readonly string[] LiveNames = { "LIVE_AO", "LIVE_SUN", "LIVE_LAMP", "LIVE_SHINE", "LIVE_BOUNCE" };
		private const int Glass = 128, Environment = 16384;
		internal const int LiveUnits = Units, LiveBuffers = 4;   // texture units of the scene, buffer bindings

		private int _liveRev = -1, _liveBake;
		private bool _liveEnv, _liveNews;
		private readonly double[] _liveCam = new double[8];
		private Vector3 _liveSun, _liveAmb;
		/// <summary>The first lamps, those the shown bake does not hold.</summary>
		internal int LiveLamps { get; private set; }
		/// <summary>Grows with every edit of the scene.</summary>
		internal int LiveEdits { get; private set; }
		/// <summary>Other when the sun, the ambient light, a lamp or the environment is.</summary>
		internal int LiveLight { get; private set; }

		/// <summary>Brings the scene on the card up to date. env: with the picture of the environment.</summary>
		internal void StepLive(Lua3DScene s, bool env) {
			if (s_gl != Game.Gl) { s_programs.Clear(); s_pending.Clear(); s_uniforms.Clear(); s_gl = Game.Gl; }
			_liveStarted = false; _liveScene = s;
			int rev = s._rtRevision & (Lua3DScene.CAMERA_EDIT - 1);
			Span<double> cam = stackalloc double[8] { s._Rx, s._Ry, s._Rz, s._Ux, s._Uy, s._Uz, s._Lx, s._Lz };
			bool turned = _liveRev >= 0 && !cam.SequenceEqual(_liveCam) && _rt.Turns;
			bool edited = rev != _liveRev || s._bakeRevision != _liveBake || env != _liveEnv || _liveNews || _rt.TreesReady;
			if (edited || turned) {
				if (edited) LiveEdits++;
				_liveRev = rev; _liveBake = s._bakeRevision; _liveEnv = env; _liveNews = false;
				cam.CopyTo(_liveCam);
				_rt.Poses = _poseOk;
				_rt.Update(s._objects, s._primitives, s._materials, LampsOf(s), _liveTex, _liveSprites, cam, true, true);
				if (env) _env.Update(s);
				PlaceTrees();
				if (ReadShapes(s)) Array.Fill(_liveHas, -1);
				FindImages(s);
			}
			StepImages(s);
			ForgetPoses();
			UploadScene();
			StepPoses(s);
		}

		private List<SceneLight> LampsOf(Lua3DScene s) {
			var from = s.TracedLights(); var rgb = new Vector3[from.Count]; LinearLight flat;
			if (s._linearLight) {
				for (int i = 0; i < rgb.Length; i++) rgb[i] = new((float)from[i].R, (float)from[i].G, (float)from[i].B);
				flat = new() { Ambient = new((float)s._ambR, (float)s._ambG, (float)s._ambB), Sun = new((float)s._sunR, (float)s._sunG, (float)s._sunB) };
			} else flat = s.LinearLights(rgb, from);
			(_liveSun, _liveAmb) = (flat.Sun, flat.Ambient);
			var light = new HashCode();
			light.Add(_liveSun); light.Add(_liveAmb); light.Add((s._sunX, s._sunY, s._sunZ)); light.Add(s._environment);
			for (int i = 0; i < rgb.Length; i++) { light.Add(rgb[i]); light.Add((from[i].X, from[i].Y, from[i].Z)); }
			LiveLight = light.ToHashCode();
			var to = new List<SceneLight>(from.Count);
			for (int step = 0; step < 2; step++) {
				for (int i = 0; i < rgb.Length; i++) {
					var l = from[i];
					if (s.InBake(l) != (step == 1)) continue;
					(l.R, l.G, l.B) = (rgb[i].X, rgb[i].Y, rgb[i].Z);
					to.Add(l);
				}
				if (step == 0) LiveLamps = to.Count;
			}
			return to;
		}

		// ── small copies of the images in use, one at a time ──
		private readonly Dictionary<int, TexEntry> _liveTex = new(), _liveSprites = new();
		private readonly Dictionary<(bool Sprite, int Id), (TexEntry From, int Rev)> _liveKnown = new();
		private readonly List<(bool Sprite, int Id)> _liveUsed = new();
		private readonly Queue<(bool Sprite, int Id)> _liveWait = new();
		private Task<TexEntry?>? _liveRead;
		private (bool Sprite, int Id, TexEntry From, int Rev) _liveReads;

		private void FindImages(Lua3DScene s) {
			_rt.UsedImages(_liveUsed);
			_liveWait.Clear();
			foreach (var key in _liveUsed) {
				var to = key.Sprite ? _liveSprites : _liveTex;
				if (!(key.Sprite ? s._sprites : s._tex).TryGetValue(key.Id, out var e) || e.W <= 0 || e.H <= 0) { _liveNews |= to.Remove(key.Id); _liveKnown.Remove(key); continue; }
				if (_liveKnown.TryGetValue(key, out var known) && known.From == e && known.Rev == e.Rev) continue;
				if (!key.Sprite && to.TryAdd(key.Id, Mean(e))) _liveNews = true;
				_liveWait.Enqueue(key);
			}
		}
		private static TexEntry Mean(TexEntry e) {
			static int Byte(float v) => (int)Math.Clamp(v * 255 + 0.5f, 0, 255);
			return new() { Pix = new[] { Byte(e.AvR) << 16 | Byte(e.AvG) << 8 | Byte(e.AvB) }, W = 1, H = 1 };
		}
		private void StepImages(Lua3DScene s) {
			if (_liveRead is { IsCompleted: true } done) {
				_liveRead = null;
				var (sprite, id, from, rev) = _liveReads;
				_liveKnown[(sprite, id)] = (from, rev);
				if (done.IsCompletedSuccessfully && done.Result is { } made) { (sprite ? _liveSprites : _liveTex)[id] = made; _liveNews = true; }
			}
			while (_liveRead == null && _liveWait.TryDequeue(out var key)) {
				if (!(key.Sprite ? s._sprites : s._tex).TryGetValue(key.Id, out var e)) continue;
				_liveReads = (key.Sprite, key.Id, e, e.Rev);
				bool sprite = key.Sprite; int w = e.W, h = e.H;
				_liveRead = Task.Run(() => {
					if (e.Fmt == 2) return null;
					var pix = RtBaker.Pixels(e, new GltfModel.MaterialBatch());
					if (pix == null || pix.Length < (long)w * h) return null;
					if (sprite) return SmallSprite(pix, w, h);
					var small = RtBaker.Small(pix, w, h);
					small.Filter = 1;
					return small;
				});
			}
		}
		private static TexEntry SmallSprite(int[] pix, int w, int h) {
			int W = Math.Min(w, 64), H = Math.Min(h, 64); var to = new int[W * H];
			for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) {
				long a = 0, r = 0, g = 0, b = 0; int n = 0;
				for (int j = (int)((long)y * h / H); j < (y + 1L) * h / H; j++) for (int i = (int)((long)x * w / W); i < (x + 1L) * w / W; i++) {
					uint p = (uint)pix[j * w + i]; uint k = p >> 24;
					a += k; r += (p >> 16 & 255) * k; g += (p >> 8 & 255) * k; b += (p & 255) * k; n++;
				}
				long all = Math.Max(a, 1);
				to[y * W + x] = (int)((uint)(a / Math.Max(n, 1)) << 24 | (uint)(r / all) << 16 | (uint)(g / all) << 8 | (uint)(b / all));
			}
			return new() { Pix = to, W = W, H = H };
		}

		// ── programs ──
		private readonly uint[] _liveProg = new uint[5];
		private readonly int[] _liveHas = { -1, -1, -1, -1, -1 };
		private static readonly HashSet<string> s_liveBad = new();
		private static readonly Dictionary<string, string> s_tools = new();
		/// <summary>Of a kernel that does not compile.</summary>
		internal string LiveError = "";
		private bool _liveStarted;   // without parallel compile: one build a frame

		private int LiveFeatures(int job) {
			bool hits = job >= Lua3DScene.RAY_SHINE;
			int f = (_rt.HasSdf ? 1 : 0) | (_rt.HasCutout ? 4 : 0) | (_rt.NumPrim > 0 ? 16 : 0) | LinearLight;
			if (hits || _rt.HasCutout) f |= _rt.HasMoves ? Moved : 0;
			if (job is Lua3DScene.RAY_SUN or Lua3DScene.RAY_LAMP && _rt.HasGlass) f |= Glass;
			if (hits) f |= (_rt.HasTextures ? 8 : 0) | (_rt.NormOff > 0 ? 1024 : 0) | (_rt.HasMaps ? 4096 : 0);
			if (job == Lua3DScene.RAY_BOUNCE && _env.On) f |= Environment;
			return f;
		}
		/// <summary>The kernel of a live effect. Features as in Source.</summary>
		internal static string LiveSource(int job, int features) {
			var defs = new StringBuilder("#define LIVE\n#define ").Append(LiveNames[job]).Append('\n');
			if (job >= Lua3DScene.RAY_SHINE) defs.Append("#define LIVE_HIT\n");
			if ((features & 4) != 0) features |= 8;
			for (int i = 0; i < FeatureNames.Length; i++) if ((features >> i & 1) != 0) defs.Append("#define ").Append(FeatureNames[i]).Append('\n');
			string kernel = ShaderSources.Full("raytrace.comp");
			return kernel.Insert(kernel.IndexOf('\n') + 1, defs.ToString());
		}
		/// <summary>Program of an effect, 0 while the first one builds or when it does not compile.</summary>
		internal uint LiveProgram(int job) {
			int need = LiveFeatures(job), has = _liveHas[job];
			if (has >= 0 && (need & ~has) == 0 && _liveProg[job] != 0) return _liveProg[job];
			int all = has < 0 ? need : need | has;
			string cs = LiveSource(job, all);
			uint p = Kernel((all & 1) != 0 ? WithShapes(cs, _shapes) : cs);
			if (p != 0) { _liveProg[job] = p; _liveHas[job] = all; }
			return _liveProg[job];
		}
		/// <summary>One of the small kernels by file name, 0 while it builds.</summary>
		internal uint Tool(string name) {
			if (!s_tools.TryGetValue(name, out string? cs)) s_tools[name] = cs = ShaderSources.Full(name + ".comp");
			return Kernel(cs);
		}
		private uint Kernel(string cs) {
			if (s_programs.TryGetValue(cs, out uint p) && Gl.IsProgram(p)) return p;
			if (s_liveBad.Contains(cs)) return 0;
			if (!s_pending.TryGetValue(cs, out var build)) {
				if (_liveStarted && !GraphicsInfo.ParallelCompile) return 0;
				_liveStarted = true;
				s_pending[cs] = build = ShaderHelper.BeginComputeProgram(cs);
			}
			if (!build.Ready) return 0;
			s_pending.Remove(cs);
			try { return s_programs[cs] = build.Finish(); }
			catch (Exception e) { s_liveBad.Add(cs); LiveError = e.Message; Trace.TraceError("A ray effect stays off, its kernel failed: " + e.Message); return 0; }
		}

		// the scene for the bound kernel p
		internal void AimLive(uint p) {
			Gl.Uniform1(U(p, "uAtlas"), 0); SetTables(p); SetSheets(p);
			Gl.Uniform1(U(p, "uPrimOff"), _auxLen / 4); Gl.Uniform1(U(p, "uInstOff"), (_auxLen + _rt.InstOff) / 4);
			Gl.Uniform1(U(p, "uNumPrim"), _rt.NumPrim); Gl.Uniform1(U(p, "uNumMat"), _rt.NumMat); Gl.Uniform1(U(p, "uNumLight"), _rt.NumLight);
			Gl.Uniform1(U(p, "uNumRect"), _nRect); Gl.Uniform1(U(p, "uLightOff"), _lightOff / 4); Gl.Uniform1(U(p, "uRectOff"), _rectOff / 4);
			Gl.Uniform3(U(p, "uSunDir"), (float)_liveScene._sunX, (float)_liveScene._sunY, (float)_liveScene._sunZ);
			Gl.Uniform3(U(p, "uSunCol"), _liveSun.X, _liveSun.Y, _liveSun.Z); Gl.Uniform3(U(p, "uAmb"), _liveAmb.X, _liveAmb.Y, _liveAmb.Z);
			Gl.BindBufferBase(BufferTargetARB.ShaderStorageBuffer, 1, _topSsbo);
			BindTables(); BindSheets();
		}
		private Lua3DScene _liveScene = null!;

		/// <summary>Bytes on the card.</summary>
		internal long LiveBytes => 16L * SheetW * (_nodeSheet.Rows + _triSheet.Rows + _uvSheet.Rows + _itemSheet.Rows) + 4L * _topCap + (_pageTex == 0 ? 0 : 4L * _pages.Size * _pages.Size * _pages.Count) + PoseBytes();
		/// <summary>Every tree is there.</summary>
		internal bool LiveSettled => _settled |= !_rt.Building;
		private bool _settled;

		internal void DropLive() {
			FreePoses();
			_liveRev = -1; _settled = false; _liveTex.Clear(); _liveSprites.Clear(); _liveKnown.Clear(); _liveWait.Clear(); _liveRead = null;
			Dispose();
		}
	}
}
