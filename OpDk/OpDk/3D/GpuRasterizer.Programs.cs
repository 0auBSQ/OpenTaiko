using System;
using System.Collections.Generic;
using System.Diagnostics;
using Silk.NET.OpenGLES;

namespace OpDk {
	// shader start-up
	internal sealed partial class GpuRasterizer {
		// one program being built, holding its result until it is taken
		private sealed class Build(string vs, string fs) {
			private PendingProgram? _work;
			private uint _program;
			private Exception? _error;
			internal bool Done { get; private set; }
			internal bool Ready => Done || _work?.Ready == true;
			internal bool Kept { get; private set; }   // came from the disk

			internal void Start() {
				if (!Done) _work ??= ShaderHelper.BeginProgram(vs, fs);
			}
			// waits for the driver
			internal void Settle() {
				if (Done) return;
				try {
					Start();
					_program = _work!.Finish();
					Kept = _work.FromCache;
				} catch (Exception e) { _error = e; }
				Close();
			}
			internal uint Take() {
				Settle();
				if (_error != null) throw _error;
				uint program = _program;
				_program = 0;
				return program;
			}
			internal void Drop() {
				Close();
				if (_program != 0) Game.Gl.DeleteProgram(_program);
				_program = 0;
			}
			private void Close() {
				_work?.Dispose();
				_work = null;
				Done = true;
			}
		}

		// programs on their way into s_progCache, for every scene
		private static readonly Dictionary<string, Build> s_builds = new();
		private static GL? s_buildGl;
		private static Dictionary<string, Build> SharedBuilds {
			get {
				if (s_buildGl != Game.Gl) { s_builds.Clear(); s_progCache.Clear(); s_buildGl = Game.Gl; }   // new context
				return s_builds;
			}
		}
		// programs of this scene alone (hooks, sky, effects, surfaces)
		private readonly Dictionary<string, Build> _builds = new();
		private readonly List<Build> _wanted = new(), _warm = new();
		private double _warmShown;
		private ProgramNeeds? _gathered;
		private bool _sawViews;   // stays on, SetReflectionGpu may change within a frame
		private int _passesSeen = -1;
		private double _waitMs, _startMs;
		private int _waits;

		private static string SourceKey(string vs, string fs) => vs + "\0" + fs;

		private uint OwnProgram(string vs, string fs) {
			return Take(_builds, SourceKey(vs, fs), vs, fs);
		}
		// counted unless it was built ahead
		private uint Take(Dictionary<string, Build> builds, string key, string vs, string fs) {
			if (!builds.Remove(key, out var build)) build = new(vs, fs);
			if (!build.Done) _counts.Compiles++;
			long at = Stopwatch.GetTimestamp();
			try { return build.Take(); }
			finally { _waits++; _waitMs += Stopwatch.GetElapsedTime(at).TotalMilliseconds; }
		}

		private void Want(string vs, string fs, bool own = false) {
			string key = SourceKey(vs, fs);
			if (!own && IsBuilt(key)) return;
			var builds = own ? _builds : SharedBuilds;
			if (!builds.TryGetValue(key, out var build)) builds[key] = build = new(vs, fs);
			if (!_wanted.Contains(build)) _wanted.Add(build);
		}
		private void WantStyle(Scene3D s, string target, string vs, string fs) {
			if (!Styled(s, target, vs, fs, out string vertex, out string fragment)) Want(vs, fs);
			else if (!_styles.ContainsKey((vertex, fragment))) Want(Ascii(vertex), Ascii(fragment), own: true);
		}
		private void WantRoom(Scene3D s, string defines, bool shadow) {
			WantStyle(s, "world", WorldVertex(s._instanceProps), RoomFragment(defines, shadow));
			WantStyle(s, "world", WorldVertex(s._instanceProps), RoomFragment(defines, !shadow));
		}
		private void WantSurface(string? src, bool linear = false) {
			if (!string.IsNullOrEmpty(src) && !_surfProgs.ContainsKey((src, linear))) Want(Ascii(VS), SurfaceSource(src, linear), own: true);
		}

		// what decides the program set, besides the objects
		private readonly record struct ProgramNeeds(int Styles, int Sky, int Post, bool Peers, bool Ext, bool Shadow, bool Room, bool Solids,
			bool BlackSky, bool Mirror, bool Dry, bool Cells, bool Cards, bool RootLight, bool Blades, int Color, int Resolve, int ToneRev, int Looks = 0, bool Skins = false, int Screen = 0);
		private ProgramNeeds NeedsOf(Scene3D s) => new(s._styleRevision, s._skySrcRev, s._postSrcRev, s._instanceProps,
			WantsExt(s), _shadowOk && CastsShadows(s), s._roomShader && s._wetness == 0, s._roomSolids, s._blackSky, _sawViews |= s.GpuViews || s._environment?.Source.From == EnvFrom.Scene,
			s._dryTerrain && s._wetness == 0, s._terrainCells, s._gtOn, s._grassLight && s._blendGrass, s._grassSprite >= 0 && s._grass.Count > 0, ColorOf(s) | (s.HasAir ? 1 << 8 : 0) | s.EmitterKinds << 9 | (_volOn ? 1 << 11 : 0),
			SceneHdr(s) ? ResolveKey(s) : -1, s._tone == Scene3D.CustomCurve ? s._toneRev : 0, LookState(s), AnySkins(s), (int)_screen);

		private static bool CastsShadows(Scene3D s) => s._shadows && s._useLights && s._sunR + s._sunG + s._sunB > 0.0 && s.SunShare > 0;

		// missing programs, first frame's first
		private void Gather(Scene3D s, ProgramNeeds n) {
			_gathered = n;
			ResetStyles(s);
			_wanted.Clear();
			bool cells = GatherWorld(s, n);
			if (n.Blades) WantStyle(s, "blade", Ascii(VSGRASS), BladeFragment);
			if (!n.BlackSky && _skyRev != n.Sky && !string.IsNullOrEmpty(s._skySrc)) Want(Ascii(VSSKY), SkySource(s._skySrc, s._skyLinear), own: true);
			if (_userPostRev != n.Post && !string.IsNullOrEmpty(s._postSrc)) Want(Ascii(VSPOST), PostSource(s._postSrc), own: true);
			WantPasses(s, true);
			if (n.Shadow) GatherShadow(s);
			if (n.Skins && !_skinFailed) WantSkins(s, n.Ext && _extOk, n.Shadow, n.Mirror);
			if (n.Screen != 0) WantScreen(s, cells);
			GatherLooks(s, n.Shadow); GatherPending(s);
			if (n.Resolve >= 0) {
				if (!_resolves.ContainsKey(n.Resolve) || _ownToneRev != n.ToneRev) Want(Ascii(VSPOST), ResolveSource(s, n.Resolve), own: (n.Resolve & 7) == Scene3D.CustomCurve);
				Want(Ascii(VSPOST), ConvertSource);
				if ((n.Resolve & METERED) != 0) { Want(Ascii(VSPOST), Ascii(MeterSource)); Want(Ascii(VSPOST), Ascii(AdaptSource)); }
			}
			if (s._shown != null) Want(Ascii(VSPOST), UpscaleSource);

			// the rest of the engine's own set
			Want(ParticleVertex, ParticleFragment);
			if (_airOn && !n.BlackSky && !string.IsNullOrEmpty(s._skySrc)) Want(Ascii(VSSKY), AirSkySource);
			WantVolume(s);
			WantEmitters(s);
			Want(Ascii(VSPOST), Ascii(FSPOST));
			Want(Ascii(VSPOST), Ascii(FSDIORAMA));
			Want(Ascii(VSPOST), Ascii(FSOUTLINE));
			Want(VS2D, FS2D);
			WantDepth();
			Want(Ascii(VS), PlainFragment(false));
			Want(Ascii(VS), PlainFragment(true));
			WantPasses(s, false);

			List<string>? unused = null;
			foreach (var (key, build) in _builds) if (!_wanted.Contains(build)) (unused ??= new()).Add(key);
			if (unused != null) foreach (string key in unused) { _builds[key].Drop(); _builds.Remove(key); }
		}
		private void GatherShadow(Scene3D s) {
			if (s.BendsShadows) { WantStyle(s, "depth", VSD, FSD); WantStyle(s, "depth", VSDS, FSDS); }
			WantDepth(); WantGround(s);
			if (s._liveLooks > 0) Want(LookDepthVertex, Ascii(ShaderSources.Full("depth_mat.frag")));
		}
		// true: terrain with cells
		private bool GatherWorld(Scene3D s, ProgramNeeds n) {
			if (n.Ext && _extOk) {
				if (!_extMade || _progExt == 0 || _progExtSh == 0) {
					WantStyle(s, "world", WorldVertex(n.Peers), ExtFragment(n.Shadow));
					WantStyle(s, "world", WorldVertex(n.Peers), ExtFragment(!n.Shadow));
				}
				if (n.Room && _room == 0 && !_roomFailed) WantRoom(s, "", n.Shadow);
				if (n.Room && n.Solids && _solidProg == 0 && !_solidProgFailed) WantRoom(s, SOLIDS, n.Shadow);
			} else Want(Ascii(VS), PlainFragment(n.Shadow));
			GatherCopies(s, n.Ext && _extOk, n.Shadow);

			bool terrain = false, cells = false;
			int surfaces = _surfProgs.Count;
			foreach (var o in s._objects.Values) {
				if (o.TerrainMaps && o.SplatSprite >= 0) {
					if (n.Cells && o.Kind == 0 && o.TerrainColumns > 0) cells = true;
					else terrain = true;
				}
				if (o.ScreenTex && o.SurfaceSrc != null && surfaces < SURF_CAP) {
					int before = _wanted.Count;
					WantSurface(o.SurfaceSrc, o.SurfaceLinear);
					surfaces += _wanted.Count - before;
				}
			}
			void Terrain(bool cell) {
				if (_terrFailed || (cell && _cellsFailed)) return;
				WantStyle(s, "terrain", TerrainVertex(cell), TerrainFragment(n.Shadow, n.Dry && !_terrDryFailed));
				if (n.Mirror) WantStyle(s, "terrain", TerrainVertex(cell), TerrainFragment(false, false));
			}
			if (terrain) Terrain(false);
			if (cells) { Terrain(true); Want(CellDepthVertex, Ascii(FSD)); }
			if (n.Cards && !_gtFailed) {
				bool root = n.RootLight && !_gtRootFailed;
				WantStyle(s, "card", CardVertex(n.Shadow, root), CardFragment(n.Shadow, root));
			}
			return cells;
		}
		private void WantPasses(Scene3D s, bool enabled) {
			_passesSeen = s._postRevision;
			foreach (var p in s._effects)
				if (p.Enabled == enabled && (!p.Linear || HdrOk) && PassKey(p) is var key && !_passPrograms.ContainsKey(key)) Want(Ascii(VSPOST), PassSource(key.Source, key.Limited), own: true);
		}
		private void WantDepth() {
			Want(VSD, FSD);
			Want(VSDS, FSDS);
		}

		// parallel compile: start all before waiting
		private void StartPrograms(Scene3D s) {
			UseColor(s); UseScreen(s); UseShade(s);
			s.CheckBake(); s.CheckLooks(_rttRev, _views.ContainsKey);
			if (!GraphicsInfo.ParallelCompile) return;
			StartEnvironment(s);
			var needs = NeedsOf(s);
			long at = Stopwatch.GetTimestamp();
			bool all = _gathered != needs;
			if (all || _passesSeen != s._postRevision) {
				if (all) Gather(s, needs);
				else { WantPasses(s, true); WantPasses(s, false); }
				foreach (var build in _wanted) build.Start();
				_wanted.Clear();
				_startMs += Stopwatch.GetElapsedTime(at).TotalMilliseconds;
			} else if (SharedBuilds.Count > 0) {
				string? ready = null;
				foreach (var (key, build) in s_builds) if (build.Ready) { ready = key; break; }
				if (ready != null) Share(ready);
			}
		}
		// failures are rebuilt at use, for the error text
		private static void Share(string key) {
			if (!s_builds.Remove(key, out var build)) return;
			try { s_progCache[key] = build.Take(); }
			catch (Exception e) { Trace.TraceWarning("Shader built ahead failed: " + e.Message); }
		}

		internal int Warm(Scene3D s) {
			if (Gl == null) return 0;
			UseColor(s); UseScreen(s); UseShade(s);
			s.CheckBake(); s.CheckLooks(_rttRev, _views.ContainsKey);
			_lookWarm = true;
			Gather(s, NeedsOf(s));
			_lookWarm = false;
			if (s._liveLooks > 0) ReflectionTable.Get();
			WantEnvironment(s);
			foreach (var build in _wanted) {
				if (!build.Done && !_warm.Contains(build)) _warm.Add(build);
				if (GraphicsInfo.ParallelCompile) build.Start();
			}
			_wanted.Clear();
			return StepWarm();
		}
		internal double WarmProgress() {
			int left = StepWarm();
			if (left == 0) return 1;
			return _warmShown = Math.Max(_warmShown, 1 - left / (double)Math.Max(_warm.Count, left));
		}
		// takes finished builds for about 4 ms; without parallel compile builds one
		private int StepWarm() {
			int left = VolumeLeft();
			if (_warm.Count == 0) return left;
			long start = Stopwatch.GetTimestamp();
			bool busy = false;
			foreach (var build in _warm) {
				if (build.Done) continue;
				if (busy || !build.Ready && GraphicsInfo.ParallelCompile) { left++; continue; }
				build.Settle();
				busy = !GraphicsInfo.ParallelCompile && !build.Kept || Stopwatch.GetElapsedTime(start).TotalMilliseconds > 4;
			}
			List<string>? done = null;
			foreach (var (key, build) in SharedBuilds) if (build.Done) (done ??= new()).Add(key);
			if (done != null) foreach (string key in done) Share(key);
			if (left == 0) { _warm.Clear(); _warmShown = 0; }
			return left;
		}

		// shared ones go on for the other scenes
		private void DropBuilds() {
			foreach (var build in _builds.Values) build.Drop();
			_builds.Clear();
			_wanted.Clear(); _warm.Clear();
			_warmShown = 0;
			_gathered = null;
		}

		// the engine's own programs, each made on first use
		private void EnsurePlain(bool shadow) {
			if (!shadow) {
				if (_prog != 0) return;
				_prog = CachedProg(Ascii(VS), PlainFragment(false));
				_locDef = QueryWLoc(_prog);
			} else if (_progShadow == 0 && _shadowOk) {
				try {
					_progShadow = CachedProg(Ascii(VS), PlainFragment(true));
					_locSh = QueryWLoc(_progShadow);
				} catch (Exception e) { ShadowsFailed(e); }
			}
		}
		private void EnsureDepth() {
			if (_progDepthSpr != 0 || !_shadowOk) return;
			try {
				_progDepth = CachedProg(VSD, FSD);
				_uDLightVP = Gl.GetUniformLocation(_progDepth, "uLightVP"); _uDModel = Gl.GetUniformLocation(_progDepth, "uModel");
				_uDUnpack = Gl.GetUniformLocation(_progDepth, "uUnpack");
				_progDepthSpr = CachedProg(VSDS, FSDS);
				_uDSLightVP = Gl.GetUniformLocation(_progDepthSpr, "uLightVP"); _uDSTex = Gl.GetUniformLocation(_progDepthSpr, "uTex");
				_uDSModel = Gl.GetUniformLocation(_progDepthSpr, "uModel");
				_uDSUnpack = Gl.GetUniformLocation(_progDepthSpr, "uUnpack"); _uDSUvUnpack = Gl.GetUniformLocation(_progDepthSpr, "uUvUnpack");
			} catch (Exception e) { ShadowsFailed(e); }
		}
		private void ShadowsFailed(Exception e) {
			Trace.TraceError("Shadow programs failed: " + e);
			_shadowOk = false;
		}
		private void Ensure2D() {
			if (_prog2d != 0) return;
			_prog2d = CachedProg(VS2D, FS2D);
			_uRes2d = Gl.GetUniformLocation(_prog2d, "uRes"); _uColor2d = Gl.GetUniformLocation(_prog2d, "uColor");
		}
		private void EnsureParticles() {
			if (_progP != 0) return;
			_progP = CachedProg(ParticleVertex, ParticleFragment);
			_pFrame = FrameLoc.Of(Gl, _progP);
			_pTextured = Gl.GetUniformLocation(_progP, "uTextured"); _pTex = Gl.GetUniformLocation(_progP, "uTex"); _pAdd = Gl.GetUniformLocation(_progP, "uAdd"); _pGain = Gl.GetUniformLocation(_progP, "uGain");
		}
		private void EnsurePost() {
			if (_progPost != 0) return;
			_progPost = CachedProg(Ascii(VSPOST), Ascii(FSPOST));
			_postTex = Gl.GetUniformLocation(_progPost, "uTex"); _postMode = Gl.GetUniformLocation(_progPost, "uMode"); _postRes = Gl.GetUniformLocation(_progPost, "uRes");
		}
		private void EnsureDiorama() {
			if (_progDiorama != 0) return;
			_progDiorama = CachedProg(Ascii(VSPOST), Ascii(FSDIORAMA));
			_hTex = Gl.GetUniformLocation(_progDiorama, "uTex"); _hRes = Gl.GetUniformLocation(_progDiorama, "uRes");
			_hTilt = Gl.GetUniformLocation(_progDiorama, "uTilt"); _hSat = Gl.GetUniformLocation(_progDiorama, "uSat"); _hVig = Gl.GetUniformLocation(_progDiorama, "uVig");
			_hBloom = Gl.GetUniformLocation(_progDiorama, "uBloom");
			_hExp = Gl.GetUniformLocation(_progDiorama, "uExposure"); _hGrade = Gl.GetUniformLocation(_progDiorama, "uGrade");
		}
		private void EnsureOutline() {
			if (_progOutline != 0) return;
			_progOutline = CachedProg(Ascii(VSPOST), Ascii(FSOUTLINE));
			_oTex = Gl.GetUniformLocation(_progOutline, "uTex"); _oRes = Gl.GetUniformLocation(_progOutline, "uRes");
			_oColor = Gl.GetUniformLocation(_progOutline, "uColor"); _oThick = Gl.GetUniformLocation(_progOutline, "uThick");
		}

		private const string SOLIDS = "#define ROOM_SOLIDS\n";
		// an engine fragment source for the scene's colour state
		private string Colored(string src, bool linear = true) => Ascii(Toned(ShaderSources.Expand(ShaderSources.ColorOut(WithAir(src), _color, linear && (_color & 2) != 0))));
		private string Toned(string src) => _toneText == "" ? src : src.Replace(ToneMark, _toneText);
		// a stage fragment source, giving display or linear values; the prelude goes in front of one without #version
		private string StageFragment(string prelude, string src, bool linear) {
			int color = _color | (linear ? 1 : 0);
			if (src.Contains("#version")) prelude = "";
			else if ((color & 1) != 0) prelude += "#line 1\n";
			return Ascii(Toned(ShaderSources.ColorOut(prelude + src, color, linear, userCode: true)));
		}
		// a stage source without an output to convert is drawn as it is
		private void CheckStage(string kind, string fragment) {
			if (_color == 0 || _scene?.AsksHdr == false || fragment.Contains("#define COLOR_OUT")) return;
			LastShaderError = kind + ": no 'out vec4' to convert, its colours are used as linear ones";
			Trace.TraceWarning(LastShaderError);
		}
		private string PlainFragment(bool shadow) => Colored(Screened("#version 300 es\n" + ShadeDefines(shadow) + FS));
		private string ExtFragment(bool shadow) => Colored(Screened("#version 300 es\n" + ShadeDefines(shadow) + "#define EXT\n" + FS));
		private string RoomFragment(string defines, bool shadow) =>
			Colored(Screened("#version 300 es\n#define EXT\n#define ROOM\n" + defines + ShadeDefines(shadow) + FS));
		private static string TerrainVertex(bool cells) => Ascii(cells ? CellVertex : VS);
		private string TerrainFragment(bool shadow, bool dry) =>
			Colored(Screened("#version 300 es\n" + ShadeDefines(shadow) + (dry ? "#define DRY_TERRAIN\n" : "") + FSTERRAIN));
		private static string CellDepthVertex => Ascii(CellVertex.Replace("#version 300 es", "#version 300 es\n#define CELL_DEPTH"));
		private string CardHead(bool shadow, bool root) => "#version 300 es\n" + ShadeDefines(shadow, false) + (root ? "#define ROOT_LIGHT\n" : "");
		private string CardVertex(bool shadow, bool root) => Ascii(LitLinear ? ShaderSources.LinearVertex(CardHead(shadow, root) + VSGT) : CardHead(shadow, root) + VSGT);
		private string CardFragment(bool shadow, bool root) => Colored(CardHead(shadow, root) + FSGT);
		private string BladeFragment => Colored(FSGRASS);
		private string ParticleFragment => Colored(FSP, linear: false);   // never lit
		private string SurfaceSource(string src, bool linear) => StageFragment(SurfacePrelude, src, linear);
		private string SkySource(string src, bool linear) => StageFragment("#version 300 es\nprecision highp float;\nuniform vec2 uRes; uniform float uTime; uniform vec4 uUser[8];\nout vec4 frag;\n", src, linear);
		private static string PassSource(string src, bool limited) {
			if (!src.Contains("#version")) src = PassPrelude + (src.Contains("surfaceNormal(") && !src.Contains("vec3 surfaceNormal(") ? ShaderSources.Get("surface_normal.glsl") + "\n" : "") + "#line 1\n" + src;
			return Ascii(limited ? ShaderSources.Limited(src) : src);
		}
		private static string PostSource(string src) => Ascii(src.Contains("#version") ? src
			: "#version 300 es\nprecision highp float;\nuniform sampler2D uTex; uniform vec2 uRes; uniform float uTime; uniform vec4 uUser[4];\nout vec4 frag;\n" + src);
	}
}
