using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// solid picture before the colour: depth, normal, motion, object number
	internal sealed partial class GpuRasterizer {
		[Flags] private enum Screen { None = 0, Prepass = 1, Motion = 2, Ids = 4, Ao = 8, Contact = 16, Plain = 32, Taa = 64, Shine = 128, Up = 256, Blur = 512 }
		private Screen _screen;      // what the scene needs
		private bool _plainAo;       // the old programs read the screen picture
		private bool _prepass;       // the running draws are the prepass
		private bool _screenOn;      // the running draws are in the prepass picture
		private bool Screens(Screen part) => (_screen & part) != 0;
		private const Screen LIGHTING = Screen.Ao | Screen.Contact;

		private bool _toldMotion;
		private Screen ScreenOf(Lua3DScene s) {
			var w = Screen.None;
			if (s._ao != null) w |= Screen.Ao;
			if (s._contact != null && s._useLights && s._sunR + s._sunG + s._sunB > 0) w |= Screen.Contact;
			if (s._ao?.Plain == true || (w & Screen.Contact) != 0 && s._contact!.Plain) w |= Screen.Plain;
			w |= RayScreens(s);
			if (s.Taa) w |= Screen.Taa | Screen.Motion;
			if (s.Upscales) w |= Screen.Up | Screen.Motion;
			if (s._blur != null && HdrOk) w |= Screen.Blur | Screen.Motion;
			if (WantsShine(s)) w |= Screen.Shine | Screen.Motion;
			foreach (var p in s._effects) if (p.Enabled) foreach (var r in p.Reads)
				w |= r.From switch { "normal" => Screen.Prepass, "motion" => Screen.Motion, "objectId" => Screen.Ids, _ => 0 };
			if ((w & Screen.Motion) != 0 && !HdrOk) {
				w = w & ~(Screen.Motion | Screen.Taa) | Screen.Prepass;
				if (!_toldMotion) Trace.TraceInformation("No float targets: motion stays empty");
				_toldMotion = true;
			}
			return w == 0 ? w : w | Screen.Prepass;
		}
		// before any program of the scene is asked for
		private void UseScreen(Lua3DScene s) {
			LatchRays(s);
			_screen = ScreenOf(s);
			bool plain = Screens(Screen.Plain), shine = plain && Screens(Screen.Shine);
			if (plain == _plainAo && shine == _plainShine) return;
			_plainAo = plain; _plainShine = shine;
			_prog = _progShadow = 0; ResetCopyPrograms();
			_styleRevision = -1;
		}
		// source of an old lit program
		private string Screened(string src) {
			if (!_plainAo) return src;
			int top = src.IndexOf('\n') + 1;
			return src[..top] + (_plainShine ? "#define SCREEN_AO\n#define SHINE\n" : "#define SCREEN_AO\n") + src[top..].Replace("// style globals", "#define uAmb (uAmb * gScreen.x)\n// style globals");
		}

		// ── targets ──
		private sealed class ScreenTargets {
			internal PassTarget? Normal, Motion, Ids;         // the framebuffer of Normal has all three
			internal PassTarget? Half, Smooth, Light;         // occlusion and contact shadow
			internal PassTarget? Solid;                       // picture before the see-through draws
			internal PassTarget? Move, Tiles, TilesAround;    // motion of every pixel, longest per tile
			internal PassTarget? Seen, Ray, RayWide;          // last picture, reflections
			internal ScreenLayers? Layers;                    // in place of Light
			internal int MoveFrame = int.MinValue, SeenFrame = int.MinValue;
			internal readonly PassTarget?[] Past = new PassTarget?[2];
			internal int At, PastFrame = int.MinValue, Used;
			internal (uint, uint, uint) Attached;
			internal IEnumerable<PassTarget?> All => new[] { Normal, Motion, Ids, Half, Smooth, Light, Solid, Past[0], Past[1], Move, Tiles, TilesAround, Seen, Ray, RayWide };
		}
		private void Keep(ref PassTarget? t, bool want, InternalFormat format, bool half = false, bool smooth = false) {
			if (t != null && (!want || t.Asked != format)) { FreeTarget(t); t = null; }
			if (!want || t != null) return;
			Gl.ActiveTexture(TextureUnit.Texture0);
			t = MakeComplete(half ? (_size.W + 1) / 2 : _size.W, half ? (_size.H + 1) / 2 : _size.H, format);
			int filter = (int)(smooth ? GLEnum.Linear : GLEnum.Nearest);
			SetSampling(t, filter, filter);
		}
		private unsafe ScreenTargets EnsureScreen() {
			var t = _size.Screen ??= new();
			t.Used = _frame;
			var motion = t.Motion; var ids = t.Ids;
			Keep(ref t.Normal, true, InternalFormat.Rgba8);
			Keep(ref motion, Screens(Screen.Motion), InternalFormat.Rgba16f);
			Keep(ref ids, Screens(Screen.Ids), InternalFormat.Rgba8);
			if (t.Motion != motion || t.Ids != ids) t.Attached = default;
			t.Motion = motion; t.Ids = ids;
			bool light = Screens(LIGHTING), march = light && Marches(_scene!);
			Keep(ref t.Half, march, InternalFormat.Rgba8, half: true);
			Keep(ref t.Smooth, march, InternalFormat.Rgba8, half: true);
			Keep(ref t.Light, light && !Screens(Screen.Shine), RayOn(Lua3DScene.RAY_LAMP) ? InternalFormat.Rgba8 : InternalFormat.RG8);
			if (!Screens(Screen.Taa)) { Keep(ref t.Past[0], false, 0); Keep(ref t.Past[1], false, 0); }
			if (!Screens(Screen.Taa | Screen.Up | Screen.Blur)) Keep(ref t.Solid, false, 0);
			KeepMoves(t); KeepShine(t);
			var now = (_size.Depth, motion?.Texture ?? 0, ids?.Texture ?? 0);
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, t.Normal!.Fbo);
			if (t.Attached == now) return t;
			t.Attached = now;
			AttachDepth();
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment1, TextureTarget.Texture2D, now.Item2, 0);
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment2, TextureTarget.Texture2D, now.Item3, 0);
			var draw = stackalloc GLEnum[] { GLEnum.ColorAttachment0, motion != null ? GLEnum.ColorAttachment1 : GLEnum.None, ids != null ? GLEnum.ColorAttachment2 : GLEnum.None };
			Gl.DrawBuffers(3, draw);
			return t;
		}
		private void FreeScreen(SizeTargets size) {
			if (size.Screen is not { } t) return;
			foreach (var p in t.All) if (p != null) FreeTarget(p);
			FreeLayers(t);
			size.Screen = null;
		}
		private void PruneScreen() {
			foreach (var size in _sizes) if (size.Screen != null && _frame - size.Screen.Used > Lua3DScene.SpareFrames) FreeScreen(size);
			if (_up != null && _frame - _up.Frame > Lua3DScene.SpareFrames) FreeUp();
		}
		private static long ScreenBytes(SizeTargets size) {
			long bytes = 0;
			if (size.Screen != null) { foreach (var t in size.Screen.All) bytes += BytesOf(t); bytes += size.Screen.Seen is { } seen ? BytesOf(seen) / 3 : 0; bytes += size.Screen.Layers?.Bytes ?? 0; }
			return bytes;
		}

		// ── the last frame ──
		private readonly float[] _wasView = new float[20], _nowView = new float[20];
		private readonly Dictionary<string, (float X, float Y, float Z, float W)> _wasInputs = new();
		private int _wasFrame = int.MinValue, _wasRev;
		private SizeTargets? _wasSize;
		private bool _wasOk;         // there is a last frame to compare with
		private float _shiftX, _shiftY;   // of this pass, in clip space
		private bool _taa;

		private static double Halton(int i, int b) {
			double f = 1, r = 0;
			for (; i > 0; i /= b) { f /= b; r += f * (i % b); }
			return r;
		}
		// before the frame's camera is sent
		private void AimScreen(Lua3DScene s) {
			_screenOn = false;
			_shiftX = _shiftY = 0;
			_taa = Screens(Screen.Taa | Screen.Up) && !s._rttPass;
			if (_screen == 0 || s._rttPass) return;
			bool ortho = s._orthoHeight > 0;
			_wasOk = _wasFrame == _frame - 1 && (_wasSize == _size || RayScreen || Screens(Screen.Up) && _wasShown == s._shown) && _wasRev == s._historyRev && _wasView[15] > 0 == ortho;
			var v = _nowView;
			void Put(int at, double x, double y, double z, double w) { v[at] = (float)x; v[at + 1] = (float)y; v[at + 2] = (float)z; v[at + 3] = (float)w; }
			Put(0, s._camX, s._camY, s._camZ, s._shaderTime);
			Put(4, s._Rx, s._Ry, s._Rz, 2.0 * s._scale / s._w);
			Put(8, s._Ux, s._Uy, s._Uz, -2.0 * s._scale / s._h);
			Put(12, s._Fx, s._Fy, s._Fz, ortho ? 1 : 0);   // w: for the test above
			if (!_wasOk) { v.CopyTo(_wasView, 0); KeepInputs(s); }
			if (_taa) {
				int i = _frame % ShiftSteps(s) + 1;
				_shiftX = (float)((Halton(i, 2) - 0.5) * 2 / s._w); _shiftY = (float)((Halton(i, 3) - 0.5) * 2 / s._h);
			}
			_wasView[16] = _shiftX; _wasView[17] = _shiftY;
		}
		// the camera of this pass, a part of a pixel aside
		private (Vector3 Cam, Vector3 Right, Vector3 Up) ShiftedCamera(Lua3DScene s) {
			var cam = new Vector3((float)s._camX, (float)s._camY, (float)s._camZ);
			var right = new Vector3((float)s._Rx, (float)s._Ry, (float)s._Rz); var up = new Vector3((float)s._Ux, (float)s._Uy, (float)s._Uz);
			if (_shiftX == 0 && _shiftY == 0) return (cam, right, up);
			float x = (float)(_shiftX * s._w / (2 * s._scale)), y = (float)(-_shiftY * s._h / (2 * s._scale));
			if (s._orthoHeight > 0) return (cam - right * x - up * y, right, up);
			var ahead = new Vector3((float)s._Fx, (float)s._Fy, (float)s._Fz);
			return (cam, right + ahead * x, up + ahead * y);
		}
		private void KeepInputs(Lua3DScene s) {
			_wasInputs.Clear();
			if (Screens(Screen.Motion)) foreach (var (name, v) in s._styleInputs.Values) _wasInputs[name] = (v.X, v.Y, v.Z, v.W);
		}
		private void KeepFrame(Lua3DScene s) {
			_nowView.CopyTo(_wasView, 0);
			KeepInputs(s);
			_wasFrame = _frame; _wasSize = _size; _wasRev = s._historyRev; _wasShown = s._shown;
		}
		// place in the last frame; a new object stands still
		private float[] WasModel(SceneObject o) {
			if (o.LastFrame == _frame) return o.WasModel ?? _ident;
			bool drawn = _wasOk && o.LastFrame == _frame - 1;
			o.LastFrame = _frame;
			if (o.Transform == null && o.LastModel == null) return _ident;
			var now = ModelMatrix(o.Transform);
			o.WasModel ??= new float[16];
			(drawn ? o.LastModel ?? _ident : now).CopyTo(o.WasModel, 0);
			now.CopyTo(o.LastModel ??= new float[16], 0);
			return o.WasModel;
		}

		// ── programs ──
		private enum Shape { World, Unbent, Cells, Skinned, Copies, FadingCopies }
		private sealed class PreProgram { internal uint Id; internal WLoc Loc; internal SkinLoc Skin; internal int WasView, WasModel, WasWind, WasOn, ObjId, Stamp = -1; }
		private readonly Dictionary<(Shape, bool Motion, bool Peers), PreProgram?> _pre = new();   // null: failed
		private PreProgram? _preNow;     // the world program of the running prepass

		private const string MOTION_NAMES = """
			uniform vec4 uWasView[5]; uniform mat4 uWasModel; uniform vec4 uWasWind;
			out vec3 vWas; out vec3 vNow;
			#define uCam (gWas ? uWasView[0].xyz : uCam)
			#define uTime (gWas ? uWasView[0].w : uTime)
			#define uR (gWas ? uWasView[1].xyz : uR)
			#define uSx (gWas ? uWasView[1].w : uSx)
			#define uU (gWas ? uWasView[2].xyz : uU)
			#define uSy (gWas ? uWasView[2].w : uSy)
			#define uF (gWas ? uWasView[3].xyz : uF)
			#define uModel (gWas ? uWasModel : uModel)

			""";
		private const string MOTION_MAIN = """

			void main(){
			    gWas = true; mainBody(); vWas = gl_Position.xyw;
			    gWas = false; mainBody(); vNow = gl_Position.xyw - vec3(uWasView[4].xy * gl_Position.w, 0.0);
			}

			""";
		/// <summary>A vertex source that also gives the place in the last frame. names: where the uniforms are declared.</summary>
		internal static string WithMotion(string src, string names) {
			src = src.Replace("\r", "");
			string own = src.Contains("uSpriteWind;") ? "#define uSpriteWind (gWas ? uWasWind : uSpriteWind)\n" : "";
			if (!src.Contains("bool gWas;")) own = "bool gWas;\n" + own;
			return (src.Replace(names, own.Replace("\r", "") + MOTION_NAMES.Replace("\r", "") + names).Replace("void main(){", "void mainBody(){") + MOTION_MAIN).Replace("\r", "");
		}
		private static readonly Regex s_input = new(@"\buniform\s+(?:highp\s+|mediump\s+|lowp\s+)?(float|vec[234])\s+(\w+)\s*;", RegexOptions.CultureInvariant);
		// hook uniforms, with their value of the last frame
		private static string InputsWithMotion(Lua3DScene s, string src) =>
			s_input.Replace(src, m => s._styleInputs.Values.ContainsKey(m.Groups[2].Value)
				? $"{m.Value} uniform {m.Groups[1].Value} {m.Groups[2].Value}_was;\n#define {m.Groups[2].Value} (gWas ? {m.Groups[2].Value}_was : {m.Groups[2].Value})\n" : m.Value);

		private bool Bent(Lua3DScene s) { foreach (var key in s._hooks.Keys) if (key.Target == "worldVertex") return true; return false; }
		private bool Hooked(Lua3DScene s, Shape shape) => shape is Shape.World or Shape.Skinned && Bent(s);
		private (string Vs, string Fs) PreSource(Lua3DScene s, Shape shape, bool motion, bool peers) {
			string vs = shape == Shape.Cells ? CellVertex : ShaderSources.Full("world.vert"), fs = ShaderSources.Full(shape == Shape.Cells ? "prepass_cells.frag" : "prepass.frag");
			string defines = (motion ? "#define MOTION\n" : "") + (peers && shape == Shape.World ? $"#define PROP_PEERS {PropGroups.Peers}\n" : "")
				+ shape switch { Shape.Skinned => "#define SKINNED\n", Shape.Copies => "#define PREPASS\n#define INSTANCED\n", Shape.FadingCopies => "#define PREPASS\n#define INSTANCED\n#define FADE\n", _ => "" };
			string With(string src) { int top = src.IndexOf('\n') + 1; return src[..top] + defines + src[top..]; }
			vs = With(vs); fs = With(fs);
			if (motion) vs = WithMotion(vs, shape == Shape.Cells ? "void main(){" : "// style globals");
			if (Hooked(s, shape)) {
				vs = ShaderSources.Compose(s, "worldVertex", vs);
				if (motion) vs = InputsWithMotion(s, vs);
			}
			return (Ascii(vs), Ascii(fs));
		}
		private PreProgram? PreFor(Lua3DScene s, Shape shape) {
			if (shape == Shape.Unbent && !Bent(s)) shape = Shape.World;
			var key = (shape, Screens(Screen.Motion), shape == Shape.World && s._instanceProps && !Screens(Screen.Motion | Screen.Ids));
			if (_pre.TryGetValue(key, out var p)) return p;
			var (vs, fs) = PreSource(s, shape, key.Item2, key.Item3);
			try {
				uint id;
				if (!Hooked(s, shape)) id = CachedProg(vs, fs);
				else if (!_styles.TryGetValue((vs, fs), out id)) {
					id = OwnProgram(vs, fs);
					_customStyles.Add(id);
					_styles.Add((vs, fs), id);
				}
				int g(string n) => Gl.GetUniformLocation(id, n);
				p = new() { Id = id, Loc = QueryWLoc(id), WasView = g("uWasView[0]"), WasModel = g("uWasModel"), WasWind = g("uWasWind"), WasOn = g("uWasOn"), ObjId = g("uObjId") };
				if (shape == Shape.Skinned) p.Skin = SkinLoc.Of(Gl, id);
			} catch (Exception e) {
				LastShaderError = $"prepass {shape}: {e.Message}";
				Trace.TraceError(LastShaderError);
			}
			return _pre[key] = p;
		}

		private const MatBits SHAPE = MatBits.Foliage | MatBits.NormalMap | MatBits.OrmMap | MatBits.Cutout | MatBits.Dither | MatBits.OneSide | MatBits.Uvx | MatBits.Tangents | MatBits.Uv2 | MatBits.VColor
			| MatBits.Displace | MatBits.Masks | MatBits.Flow | MatBits.Ground | MatBits.Scatter | MatBits.Impostor
			| MatBits.Layers | MatBits.Detail | MatBits.Height | MatBits.Frame | MatBits.Peers | MatBits.Skinned | MatBits.Instanced | MatBits.Morphed | MatBits.Fade;
		private MatKey PreKey(MatKey main) => main with {
			Bits = main.Bits & (ulong)((Screens(Screen.Motion | Screen.Ids) ? SHAPE & ~MatBits.Peers : SHAPE) | (Screens(Screen.Shine) ? MatBits.Coat : 0)) | (ulong)(MatBits.Prepass | (Screens(Screen.Motion) ? MatBits.Motion : 0) | (Screens(Screen.Shine) ? MatBits.Shine : 0))
		};
		// null: left out, also while the program of the colour is another one
		private LookProgram? PreLookFor(Material m, MatKey main) {
			var code = m.Snippets;
			if (LookProgramFor(m, main) is not { } colour || colour.Key.Code != main.Code || code != null && code.Slots[2].Contains("discard")) return null;
			var p = LookEntry(PreKey(main), code);
			if (p.Id != 0) return p;
			if (p.Failed || code?.Error is { Length: > 0 }) return null;
			string source = SourceKey(p.Vs, p.Fs);
			if (GraphicsInfo.ParallelCompile && (code != null || !IsBuilt(source))) {
				var builds = code != null ? _builds : SharedBuilds;
				if (!builds.TryGetValue(source, out var build)) builds[source] = build = new(p.Vs, p.Fs);
				if (!build.Ready) { build.Start(); return null; }
			}
			try {
				p.Id = code != null ? OwnProgram(p.Vs, p.Fs) : CachedProg(p.Vs, p.Fs);
				Locate(p);
				CountLook(p);
				return p;
			} catch (Exception e) {
				p.Failed = true; p.Id = 0; p.Log = e.Message;
				Trace.TraceWarning($"prepass {p.Key}: {e.Message}");
				return null;
			}
		}
		private void WantPreLook(MatKey main, MaterialCode? code) {
			var p = LookEntry(PreKey(main), code);
			if (p.Id == 0 && !p.Failed) Want(p.Vs, p.Fs, own: code != null);
		}
		private void WantScreen(Lua3DScene s, bool cells) {
			void Shaped(Shape shape) {
				var (vs, fs) = PreSource(s, shape, Screens(Screen.Motion), s._instanceProps && !Screens(Screen.Motion | Screen.Ids));
				bool own = Hooked(s, shape);
				if (!own || !_styles.ContainsKey((vs, fs))) Want(vs, fs, own);
			}
			Shaped(Shape.World);
			if (cells) Shaped(Shape.Cells);
			if (AnySkins(s) && !_skinFailed) Shaped(Shape.Skinned);
			void Pass(string name) => Want(Ascii(VSPOST), ScreenSource(name));
			if (Screens(Screen.Motion)) Pass("motion_sky");
			if (Screens(LIGHTING)) { Pass("gtao"); Pass("gtao_blur"); Pass("gtao_up"); }
			if (Screens(Screen.Taa)) { Pass("taa"); Pass("taa_out"); }
			if (Screens(Screen.Up | Screen.Blur)) Pass("move");
			if (Screens(Screen.Up)) { Pass("upscale_join"); Pass("taa_out"); }
			if (Screens(Screen.Blur)) { Pass("blur_tile"); Pass("blur_move"); }
			if (Screens(Screen.Shine)) { Pass("shine_keep"); Pass("shine_trace"); Pass("shine_blur"); Pass("shine_up"); }
		}

		// ── drawing ──
		private const float PUSH_SLOPE = 1f, PUSH = 8f;   // the colour pass draws the same places nearer
		private void Bias(float own) {
			Gl.Enable(EnableCap.PolygonOffsetFill);
			Gl.PolygonOffset(own + (_prepass ? PUSH_SLOPE : 0f), own + (_prepass ? PUSH : 0f));
		}
		private void NoBias() { if (_prepass) Bias(0f); else Gl.Disable(EnableCap.PolygonOffsetFill); }

		private void SendId(int loc, int id) => Uniform4(loc, (id & 255) / 255f, (id >> 8 & 255) / 255f, (id >> 16 & 255) / 255f, 1f);
		private void SendWas(int view) { if (view >= 0) Uniform4(view, 5u, (ReadOnlySpan<float>)_wasView); }
		private void PreObject(PreProgram p, SceneObject o) {
			if (p.WasModel >= 0) UniformMatrix4(p.WasModel, 1, false, (ReadOnlySpan<float>)WasModel(o));
			SendId(p.ObjId, o.Id);
		}
		private void PreObject(SceneObject o) => PreObject(_preNow!, o);
		private void PreLookObject(LookProgram p, SceneObject o) {
			SendWas(p.WasView);
			if (p.WasModel >= 0) UniformMatrix4(p.WasModel, 1, false, (ReadOnlySpan<float>)WasModel(o));
			SendId(p.ObjId, o.Id);
		}
		private void PreWind(float amp, float speed) {
			var s = _scene!;
			float time = _wasView[3];
			Uniform4(_preNow!.WasWind, amp, s._fieldWind ? time : speed * time, s._fieldWind ? speed : 0f, s._heldFlutter ? 1f : 0f);
		}
		private void PreView(PreProgram p, Lua3DScene s) {
			if (p.Stamp == _passSerial) return;
			p.Stamp = _passSerial;
			SetCamera(p.Loc.Frame, s);
			SendWas(p.WasView);
			Uniform4(p.Loc.Unpack, 0f, 0f, 0f, 0f);
			Uniform1(p.WasOn, 0);
		}
		// ground with splat or baked maps: no holes
		private void PreSplat(Lua3DScene s, SceneObject o, ObjCache c) {
			if (TexFor(s, o.LayerTex1) == 0 || SpriteFor(s, o.SplatSprite) == 0) return;
			var p = c.Cells ? PreFor(s, Shape.Cells) : o.TerrainMaps && !_terrFailed ? PreFor(s, Shape.Unbent) : _preNow;
			if (p == null) return;
			if (p != _preNow) {
				UseProgram(p.Id);
				PreView(p, s);
				UniformMatrix4(p.Loc.Model, 1, false, (ReadOnlySpan<float>)ModelMatrix(o.Transform));
				UniformMatrix3(p.Loc.NormalMat, 1, false, (ReadOnlySpan<float>)(o.Transform == null ? _ident3 : NormalMatrix(o.Transform, _nmtx)));
				PreObject(p, o);
				Uniform1(p.Loc.Mode, 5);
				if (GraphicsInfo.Backend == "gl") DrawNothing();
			} else UMode(5);
			if (!c.Cells) Bind3D(c.Vbo);
			DrawTerrainRanges(o, c, false);
			UseProgram(WorldProg);
		}

		private void BindPre(Lua3DScene s, PreProgram p, bool skins = false) {
			_preNow = p;
			BindWorldProgram(false, skins: skins); UseVao(_vao);
			p.Stamp = -1;
			PreView(p, s);
			Uniform1(_uTex, 0); Uniform1(_uTimeW, (float)s._shaderTime); Uniform1(p.Loc.SprNear, s._spriteNear);
			Uniform4(p.WasWind, 0f, 0f, 0f, 0f);
			BindStyle(s, p.Id);
			foreach (var (name, v) in _wasInputs) {
				int loc = Location(p.Id, name + "_was");
				if (loc < 0) continue;
				switch (s._styleInputs.Values.TryGetValue(name, out var now) ? now.Size : 0) {
					case 1: Uniform1(loc, v.X); break;
					case 2: Uniform2(loc, v.X, v.Y); break;
					case 3: Uniform3(loc, v.X, v.Y, v.Z); break;
					case 4: Uniform4(loc, v.X, v.Y, v.Z, v.W); break;
				}
			}
			if (GraphicsInfo.Backend == "gl") DrawNothing();
		}
		private void PreCopies(Lua3DScene s, bool opaquePost) {
			var world = _preNow!;
			for (int step = 0; step < 2; step++) {
				bool fade = step == 1;
				if (!_copyGroups.Exists(g => !g.Look && Range(g, fade).Count > 0) || PreFor(s, fade ? Shape.FadingCopies : Shape.Copies) is not { } p) continue;
				BindPre(s, p);
				foreach (var g in _copyGroups) if (!g.Look) DrawGroup(s, g, 0, opaquePost, fade);
			}
			if (_preNow != world) BindPre(s, world);
		}

		private void RunPrepass(Lua3DScene s, bool shadows) {
			var world = PreFor(s, Shape.World);
			if (world == null) { _taa = false; _shiftX = _shiftY = 0; SetFrameUniforms(s); return; }
			Time(Timed.Screen);
			uint frame = (uint)Gl.GetInteger(GLEnum.DrawFramebufferBinding);
			_screenOn = Screens(LOOKUP);
			if (_lookObjs.Count + _groundsSeen.Count + _plantDraws.Count > 0 || _copyGroups.Exists(g => g.Look)) WriteLookBlocks(s);   // the lights are those of the colour pass
			UnbindShadowCmp();
			var t = EnsureScreen();
			GlPass.Target(Gl, t.Normal!.Fbo, s._w, s._h);
			if (_samples > 0) GlPass.ClearDepth(Gl);
			if (Screens(Screen.Motion)) SkyMotion(s);
			else { Gl.ClearColor(0f, 0f, 0f, 0f); Gl.Clear((uint)ClearBufferMask.ColorBufferBit); }
			_prepass = true;
			try {
				GlPass.DepthTested(Gl); GlPass.Opaque(Gl); Gl.Disable(EnableCap.CullFace);
				BindPre(s, world);
				Bias(0f);
				PreMerged(s);
				DrawCopies(s, 0, HasOpaque);
				if (s._instanceProps && _uPeerModel >= 0 && _uPeerNormal >= 0) DrawProps(s, 0, HasOpaque);
				else foreach (var o in _opaque) if (!(HasOpaque && o.AfterOpaque)) DrawObj(s, o, 0);
				DrawSkinned(s, 0, HasOpaque);
				DrawLooks(s, s._useLights ? 1 : 0, HasOpaque);
				DrawGrounds(s, s._useLights ? 1 : 0, HasOpaque);
				DrawCopyLooks(s, s._useLights ? 1 : 0, HasOpaque);
				DrawScatters(s, s._useLights ? 1 : 0, HasOpaque);
				PreSprites(s);
			} finally {
				_prepass = false;
				Gl.Disable(EnableCap.PolygonOffsetFill);
			}
			if (Screens(LIGHTING)) DrawScreenLight(s, t);
			if (Screens(Screen.Shine)) DrawShine(s, t);

			RunRays(s, t);
			// solid pixels of the colour pass are found by the depth that is already there
			bool shared = _samples == 0 && !HasOpaque && !(s._earlyXray && _gtRuns.Count > 0) && !OtherHoles(s);
			_counts.Prepass = shared ? 2 : 1;
			GlPass.Target(Gl, frame, s._w, s._h);
			if (!shared && _samples == 0) GlPass.ClearDepth(Gl);
			GlPass.DepthTested(Gl); Gl.DepthMask(true); Gl.Disable(EnableCap.CullFace);
			Time(Timed.World);
			BindWorldProgram(shadows, main: true); UseVao(_vao);
			SetFrameUniforms(s);
		}
		// hooks of the colour that may cut other holes
		private static bool OtherHoles(Lua3DScene s) {
			foreach (var (key, body) in s._hooks)
				if (key.Target is "world" or "terrain" && (key.Hook == "UV" || body.Contains("discard"))) return true;
			return false;
		}

		private void PreMerged(Lua3DScene s) {
			UMode(1); UCutout(0); UAlpha(1f); UModel(null);
			if (_preNow!.WasModel >= 0) UniformMatrix4(_preNow.WasModel, 1, false, (ReadOnlySpan<float>)_ident);
			SendId(_preNow.ObjId, 0);
			foreach (var (tex, mb) in _mergeVis) {
				if (IsArray(tex)) { UMode(PICTURES); if (Screens(Screen.Ids)) DrawMergedIds(mb); else DrawMerged(mb); UMode(1); continue; }   // no holes
				Gl.ActiveTexture(TextureUnit.Texture0);
				uint gt = TexFor(s, tex);
				if (gt == 0) { if (!DrawAverage(s, tex)) continue; } else { Gl.ActiveTexture(TextureUnit.Texture0); BindTexture(gt); }
				if (Screens(Screen.Ids)) DrawMergedIds(mb); else DrawMerged(mb);
				UMode(1);
			}
		}
		private struct IndexCount : IPrimSink {
			internal int Tex, Count; private bool _on;
			public bool Use(int mode, int tex) => _on = mode != 0 && tex == Tex;
			public void Quad(double[] d, int k, double uM, double vM, double sh, double nx, double ny, double nz) { if (_on) Count += 6; }
			public void Tri(double[] d, int k, double sh, double nx, double ny, double nz) { if (_on) Count += 3; }
			public void TriV(double[] d, int k, double[] vn, int j) { if (_on) Count += 3; }
		}
		// parts of a joined buffer by object, in the order they were added
		private readonly Dictionary<uint, (int Rev, List<(int Id, int First, int Count)> Parts)> _mergeIds = new();
		private unsafe void DrawMergedIds(in MergeBuf mb) {
			if (!_mergeIds.TryGetValue(mb.Vbo, out var known) || known.Rev != mb.Rev) {
				known = (mb.Rev, new());
				foreach (var (key, buffer) in _merge) {
					if (buffer.Vbo != mb.Vbo) continue;
					int at = 0;
					if (_buckets.TryGetValue((key.bx, key.bz), out var members)) foreach (int tex in TexturesOf(key.tex)) foreach (var o in members) {
						var sink = new IndexCount { Tex = tex };
						Walk(o, ref sink);
						if (sink.Count == 0) continue;
						known.Parts.Add((o.Id, at, sink.Count));
						at += sink.Count;
					}
					if (at != mb.Count) known.Parts.Clear();   // changed since
					break;
				}
				_mergeIds[mb.Vbo] = known;
			}
			if (known.Parts.Count == 0) { DrawMerged(mb); return; }
			Bind3D(mb.Vbo);
			Gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, mb.Ebo);
			foreach (var (id, first, count) in known.Parts) {
				SendId(_preNow!.ObjId, id);
				CountDraw(ref _counts.Merged, count);
				Gl.DrawElements(PrimitiveType.Triangles, (uint)count, DrawElementsType.UnsignedInt, (void*)((nint)first * sizeof(uint)));
			}
			SendId(_preNow!.ObjId, 0);
		}

		// ── sprites: corners of this and the last frame ──
		private readonly List<float> _sprNow = new(), _sprWas = new(), _sprLast = new();   // xyz per vertex
		private Dictionary<SceneObject, (int Start, int Count)> _sprAt = new(), _sprAtLast = new();
		private uint _sprWasVbo, _sprWasVao;
		private void PreSprites(Lua3DScene s) {
			bool any = false;
			foreach (var bt in _sprBatches) any |= bt.Pass == 0 && !bt.Obj.AfterPost;
			if (!any) { _sprLast.Clear(); _sprAtLast.Clear(); return; }
			if (_preNow!.WasOn >= 0) { SendSpritePlaces(); Uniform1(_preNow.WasOn, 1); }
			else Bind3D(_spriteVbo);
			if (_preNow.WasModel >= 0) UniformMatrix4(_preNow.WasModel, 1, false, (ReadOnlySpan<float>)_ident);
			foreach (var bt in _sprBatches) {
				if (bt.Pass != 0 || bt.Obj.AfterPost) continue;
				SendId(_preNow.ObjId, bt.Obj.Id);
				DrawSprite(bt);
			}
			if (_preNow.WasOn >= 0) Uniform1(_preNow.WasOn, 0);
			UseVao(_vao);
		}
		private unsafe void SendSpritePlaces() {
			int n = _sprVerts.Count / STRIDE;
			CollectionsMarshal.SetCount(_sprNow, n * 3); CollectionsMarshal.SetCount(_sprWas, n * 3);
			Span<float> verts = CollectionsMarshal.AsSpan(_sprVerts), now = CollectionsMarshal.AsSpan(_sprNow), was = CollectionsMarshal.AsSpan(_sprWas), last = CollectionsMarshal.AsSpan(_sprLast);
			for (int i = 0; i < n; i++) verts.Slice(i * STRIDE, 3).CopyTo(now.Slice(i * 3, 3));
			now.CopyTo(was);
			_sprAt.Clear();
			foreach (var bt in _sprBatches) {
				if (bt.Pass != 0) continue;
				_sprAt[bt.Obj] = _sprAt.TryGetValue(bt.Obj, out var at) ? (at.Start, bt.Start + bt.Count - at.Start) : (bt.Start, bt.Count);
			}
			if (_wasOk) foreach (var (o, at) in _sprAt) {
				if (!_sprAtLast.TryGetValue(o, out var old) || old.Count != at.Count) continue;
				for (int i = 0; i < at.Count; i += 6) {
					var a = now.Slice((at.Start + i) * 3, 18); var b = last.Slice((old.Start + i) * 3, 18);
					// another card took the place
					float dx = a[0] - b[0], dy = a[1] - b[1], dz = a[2] - b[2], w = a[6] - a[0], h = a[7] - a[1], d = a[8] - a[2];
					if (dx * dx + dy * dy + dz * dz <= 4 * (w * w + h * h + d * d)) b.CopyTo(was.Slice((at.Start + i) * 3, 18));
				}
			}
			if (_sprWasVao == 0) {
				_sprWasVbo = Gl.GenBuffer(); _sprWasVao = Gl.GenVertexArray();
				Gl.BindVertexArray(_sprWasVao);
				Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _spriteVbo);
				nint from = 0;
				for (uint i = 0; i < MeshFormat.Length; i++) {
					Gl.EnableVertexAttribArray(i);
					Gl.VertexAttribPointer(i, MeshFormat[i], VertexAttribPointerType.Float, false, STRIDE * sizeof(float), (void*)from);
					from += MeshFormat[i] * sizeof(float);
				}
				Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _sprWasVbo);
				Gl.EnableVertexAttribArray(7);
				Gl.VertexAttribPointer(7, 3, VertexAttribPointerType.Float, false, 3 * sizeof(float), (void*)0);
				ForgetVao();
			}
			Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _sprWasVbo);
			UploadBuffer<float>(BufferTargetARB.ArrayBuffer, (ReadOnlySpan<float>)was, BufferUsageARB.StreamDraw);
			CollectionsMarshal.SetCount(_sprLast, n * 3);
			now.CopyTo(CollectionsMarshal.AsSpan(_sprLast));
			(_sprAt, _sprAtLast) = (_sprAtLast, _sprAt);
			UseVao(_sprWasVao);
		}

		private void ClearScreen(bool all) {
			_wasFrame = int.MinValue; _wasSize = null; _wasInputs.Clear();
			_sprLast.Clear(); _sprAt.Clear(); _sprAtLast.Clear(); _mergeIds.Clear();
			if (!all) return;
			_pre.Clear(); _preNow = null;
			if (_sprWasVao != 0) { Gl.DeleteVertexArray(_sprWasVao); Gl.DeleteBuffer(_sprWasVbo); _sprWasVao = _sprWasVbo = 0; }
		}
	}
}
