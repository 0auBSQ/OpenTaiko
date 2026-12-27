using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using FDK;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// volumetric fog: a grid along the view, filled by compute
	internal sealed partial class GpuRasterizer {
		private const uint BLOCK_VOLUME = 12;
		private const int UNIT_GRID = 14, MAX_FOGS = 32, FOG_ROWS = 12;
		private const int PROBES_X = 8, PROBES_Y = 5, PROBES_Z = 8;
		private const string VOLUME = "#define AIR_VOLUME\n";
		/// <summary>Test switch: the first picture waits for the programs.</summary>
		internal static bool TestVolumeWait;

		private bool _volOn, _volFailed;   // on: the programs have AIR_VOLUME
		private int _airPhase;             // 0 analytic fog alone, 1 solid objects: only behind the grid, 2 the grid and behind it
		private readonly uint[] _volCells = new uint[2];   // light and density, this frame and the last one
		private uint _volSum, _volProbes, _volBlock;
		private int _volW, _volH, _volN, _volAt, _volUsed, _volFrame = int.MinValue, _volRev, _volAge;
		private double _volReach, _volBright;
		private bool _volOrtho;
		private readonly float[] _volData = new float[(FOG_ROWS + MAX_FOGS * 6) * 4], _volWas = new float[16], _airWide = new float[32];
		private readonly float[] _volLight = new float[PROBES_X * PROBES_Y * PROBES_Z * 4];
		private readonly List<FogVolume> _fogsSeen = new();
		private uint _volProg; private FrameLoc _volLoc;

		private bool WantsVolume(Lua3DScene s) => s._volume != null && !_volFailed && GraphicsInfo.Compute && s_noSoftGl != Gl && Lua3DSceneFunc.Quality() != "low";
		// rows, slices
		private static (int Rows, int Slices) VolumeSize() => Lua3DSceneFunc.Quality() switch { "ultra" => (90, 96), "high" => (72, 64), _ => (54, 48) };
		private static bool TakesGridUnit(Lua3DScene s) {
			foreach (var (key, body) in s._hooks) if (key.Target is "world" or "worldVertex" && body.Contains("sampler2D", StringComparison.Ordinal)) return true;
			return false;
		}

		// ── programs ──
		private sealed class VolumeProgram { internal PendingProgram? Work; internal uint Id; internal bool Failed; }
		private static readonly VolumeProgram?[] s_volume = new VolumeProgram?[3];   // light, light with shadow atlas and cascades, sum
		private static GL? s_volumeGl;
		private string VolumeFragment => Colored(ShaderSources.Get("volume.frag"));

		/// <summary>One kernel. shade: with block Shade.</summary>
		internal static string VolumeSource(bool sum, bool shade) {
			string src = ShaderSources.Full("volume.comp").Replace("gl_FragCoord", "vec4(0.0)");
			return Ascii(src.Insert(src.IndexOf('\n') + 1, sum ? "#define SUM\n" : shade ? "#define SHADE\n" : ""));
		}
		// 0 while it is built
		private uint VolumeProgramOf(int kind, bool wait) {
			if (s_volumeGl != Gl) { Array.Clear(s_volume); s_volumeGl = Gl; }
			var p = s_volume[kind] ??= new();
			if (p.Failed) { _volFailed = true; return 0; }
			if (p.Id != 0) return p.Id;
			try {
				p.Work ??= ShaderHelper.BeginComputeProgram(VolumeSource(kind == 2, kind == 1));
				if (!wait && GraphicsInfo.ParallelCompile && !p.Work.Ready) return 0;
				_counts.Compiles++;
				p.Id = p.Work.Finish();
			} catch (Exception e) {
				p.Failed = _volFailed = true;
				LastShaderError = "volumetric fog: " + e.Message;
				Trace.TraceError("Volumetric fog failed, using the height fog.\n" + e);
			}
			p.Work?.Dispose(); p.Work = null;
			return p.Id;
		}
		// kernels Warm waits for
		private int VolumeLeft() {
			if (!_volOn || _volFailed) return 0;
			int left = (VolumeProgramOf(2, false) == 0 ? 1 : 0) + (VolumeProgramOf(_shade != 0 ? 1 : 0, false) == 0 ? 1 : 0);
			return _volFailed ? 0 : left;
		}
		private void WantVolume(Lua3DScene s) {
			if (!_volOn) return;
			Want(Ascii(VSPOST), VolumeFragment);
			if (!GraphicsInfo.ParallelCompile) return;
			VolumeProgramOf(2, false); VolumeProgramOf(_shade != 0 ? 1 : 0, false);
		}

		// ── rows of the scene programs ──
		private void FillAir(Lua3DScene s, bool linear) {
			s.AirRows(_airRows, linear);
			if (_airPhase == 1) _airRows[6] = Math.Max(_airRows[6], (float)_volReach);
		}
		// after FillAir
		private void FillGridRows(Lua3DScene s, bool linear) {
			_airRows.CopyTo(_airWide, 0);
			var g = _airWide.AsSpan(24, 8);
			g[0] = 1f / s._w; g[1] = 1f / s._h; g[2] = Math.Max(_volN, 1); g[3] = (float)(1 / Math.Max(_volReach, 1e-3));
			g[4] = _airPhase == 2 ? 1 : 0; g[5] = linear ? 0 : 1; g[6] = Math.Max(_airRows[6], (float)_volReach); g[7] = 0;
		}
		private void SendGrid(in FrameLoc l, Lua3DScene s, bool linear) {
			if (l.AirGrid < 0) return;
			Uniform1(l.AirGrid, UNIT_GRID);   // also when off: another kind of sampler is on unit 0
			if (!s.HasAir) return;
			FillGridRows(s, linear);
			Uniform4(l.AirMore, 2u, new ReadOnlySpan<float>(_airWide, 24, 8));
		}

		// ── a frame ──
		// before the first uniforms of the pass
		private void AimVolume(Lua3DScene s) {
			_airPhase = 0;
			if (!_volOn || s._rttPass || _envFace || s._volume is not { } fog) return;
			var seen = _fogsSeen; seen.Clear();
			foreach (var v in s._fogVolumes) {
				var p = v.Now.Position;
				if (v.Now.Visible && v.Now.Density != 0 && _view.SphereInView(p[0], p[1], p[2], v.Reach) && Far(v) < fog.Distance) seen.Add(v);
			}
			double Far(FogVolume v) { double x = v.Now.Position[0] - s._camX, y = v.Now.Position[1] - s._camY, z = v.Now.Position[2] - s._camZ; return Math.Sqrt(x * x + y * y + z * z) - v.Reach; }
			if (seen.Count > MAX_FOGS) { seen.Sort((a, b) => Far(a).CompareTo(Far(b))); seen.RemoveRange(MAX_FOGS, seen.Count - MAX_FOGS); }
			if (fog.Density <= 0 && seen.Count == 0) return;
			bool wait = TestVolumeWait || _frame < 3;
			if (VolumeProgramOf(2, wait) == 0 || VolumeProgramOf(_shade != 0 ? 1 : 0, wait) == 0) return;
			EnsureGrid(s);
			_volReach = fog.Distance;
			_airPhase = 1;
		}

		private void EnsureGrid(Lua3DScene s) {
			var (rows, n) = VolumeSize();
			int w = Math.Clamp((int)Math.Round(rows * (double)s._w / s._h / 8) * 8, 8, 256);
			_volUsed = _frame;
			if (_volSum != 0 && (w, rows, n) == (_volW, _volH, _volN)) return;
			FreeVolume();
			(_volW, _volH, _volN) = (w, rows, n);
			_volCells[0] = GridTexture(w, rows, n); _volCells[1] = GridTexture(w, rows, n); _volSum = GridTexture(w, rows, n);
		}
		private uint GridTexture(int w, int h, int n) {
			uint tex = Gl.GenTexture();
			Gl.ActiveTexture(TextureUnit.Texture0);
			Gl.BindTexture(TextureTarget.Texture3D, tex);
			Gl.TexStorage3D(TextureTarget.Texture3D, 1, SizedInternalFormat.Rgba16f, (uint)w, (uint)h, (uint)n);
			Gl.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
			Gl.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
			foreach (var side in new[] { TextureParameterName.TextureWrapS, TextureParameterName.TextureWrapT, TextureParameterName.TextureWrapR }) Gl.TexParameter(TextureTarget.Texture3D, side, (int)GLEnum.ClampToEdge);
			Gl.BindTexture(TextureTarget.Texture3D, 0);
			_counts.Targets++;
			return tex;
		}

		// shift of a noise, repeats after 256 cells
		private static double Drift(double wind, double time, double size) => -(wind * time / size - 256 * Math.Floor(wind * time / size / 256));

		private void FillVolumeBlock(Lua3DScene s, VolumeFog fog, bool probes) {
			bool ortho = s._orthoHeight > 0;
			bool last = fog.History > 0 && _volFrame == _frame - 1 && _volRev == s._historyRev && _volOrtho == ortho && _volWas[11] == (float)fog.Distance;
			// a cut of the light, not a slow change
			double bright = s._ambR + s._ambG + s._ambB + s._sunR + s._sunG + s._sunB;
			if (Math.Abs(bright - _volBright) > 0.4 * Math.Max(bright, _volBright)) last = false;
			_volBright = bright;
			_volAge = last ? _volAge + 1 : 0;
			var d = _volData; int at = 0;
			void Put(double x, double y, double z, double w) { d[at] = (float)x; d[at + 1] = (float)y; d[at + 2] = (float)z; d[at + 3] = (float)w; at += 4; }
			Put(_volW, _volH, _volN, fog.Distance);
			Put(fog.Density, fog.Y, 1 / fog.Height, fog.Start);
			Put(ToLinear(fog.Color[0]), ToLinear(fog.Color[1]), ToLinear(fog.Color[2]), fog.Anisotropy);
			Put(fog.Ambient, s._useLights ? fog.Sun : 0, s._useLights ? fog.Lamps : 0, Math.Min(_volAge / (_volAge + 1.0), fog.History));
			int turn = _volAge % 64;
			double Turn(int b) => turn == 0 ? 0 : Halton(turn, b) - 0.5;
			Put(Turn(2), Turn(3), Turn(5), HdrOk ? 0 : 1);
			Put(!_worldShadow ? 0 : Cascaded ? 2 : 1, _fogsSeen.Count, probes ? 1 : 0, ortho ? 1 : 0);
			double time = s._shaderTime;
			Put(fog.Noise, 1 / fog.NoiseSize, s._useLights ? 0 : 1, 0);
			Put(Drift(fog.Wind[0], time, fog.NoiseSize), Drift(fog.Wind[1], time, fog.NoiseSize), Drift(fog.Wind[2], time, fog.NoiseSize), 0);
			_volWas.CopyTo(d, at); at += 16;
			foreach (var v in _fogsSeen) {
				var r = v.Rows; var now = v.Now;
				for (int i = 0; i < 12; i += 4) Put(r[i], r[i + 1], r[i + 2], r[i + 3]);
				Put(ToLinear(now.Color[0]), ToLinear(now.Color[1]), ToLinear(now.Color[2]), now.Density);
				Put(now.Ball ? 1 : 0, now.Softness, now.Noise, 1 / now.NoiseSize);
				Put(Drift(now.Wind[0], time, now.NoiseSize), Drift(now.Wind[1], time, now.NoiseSize), Drift(now.Wind[2], time, now.NoiseSize), 0);
			}
			if (_volBlock == 0) _volBlock = Gl.GenBuffer();
			SendBlock(_volBlock, d);
			// for the next frame
			at = 0; d = _volWas;
			Put(s._camX, s._camY, s._camZ, 2.0 * s._scale / s._w);
			Put(s._Rx, s._Ry, s._Rz, -2.0 * s._scale / s._h);
			Put(s._Ux, s._Uy, s._Uz, fog.Distance);
			Put(s._Fx, s._Fy, s._Fz, 0);
			_volFrame = _frame; _volRev = s._historyRev; _volOrtho = ortho;
		}

		// light of the probes at a few places of the view, share as alpha
		private unsafe bool FillProbes(Lua3DScene s, VolumeFog fog) {
			if (s.LightProbes is not { Count: > 0 }) return false;
			bool any = false, ortho = s._orthoHeight > 0;
			double kx = s._w / (2.0 * s._scale), ky = -s._h / (2.0 * s._scale);
			Span<float> rows = stackalloc float[12];
			for (int k = 0, i = 0; k < PROBES_Z; k++) for (int y = 0; y < PROBES_Y; y++) for (int x = 0; x < PROBES_X; x++, i += 4) {
				double z = (k + 0.5) / PROBES_Z, a = ((x + 0.5) / PROBES_X * 2 - 1) * kx, b = ((y + 0.5) / PROBES_Y * 2 - 1) * ky;
				z = fog.Distance * (ortho ? z : z * z);
				if (!ortho) { a *= z; b *= z; }
				var p = new Vector3((float)(s._camX + s._Fx * z + s._Rx * a + s._Ux * b), (float)(s._camY + s._Fy * z + s._Ry * a + s._Uy * b), (float)(s._camZ + s._Fz * z + s._Rz * a + s._Uz * b));
				if (!ProbeLight.At(s, p, rows, out float share)) { _volLight.AsSpan(i, 4).Clear(); continue; }
				any = true;
				for (int c = 0; c < 3; c++) _volLight[i + c] = Math.Max(rows[c * 4 + 3], 0) * share;
				_volLight[i + 3] = share;
			}
			if (!any) return false;
			Gl.ActiveTexture(TextureUnit.Texture0);
			if (_volProbes == 0) _volProbes = GridTexture(PROBES_X, PROBES_Y, PROBES_Z);
			Gl.BindTexture(TextureTarget.Texture3D, _volProbes);
			fixed (float* data = _volLight) Gl.TexSubImage3D(TextureTarget.Texture3D, 0, 0, 0, 0, PROBES_X, PROBES_Y, PROBES_Z, PixelFormat.Rgba, PixelType.Float, data);
			CountTexture(_volLight.Length * 4);
			Gl.BindTexture(TextureTarget.Texture3D, 0);
			return true;
		}

		private void OnVolumeUnit(uint program, string name, int unit, TextureTarget target, uint tex) {
			int loc = Location(program, name);
			if (loc < 0) return;
			Uniform1(loc, unit);
			Gl.ActiveTexture(TextureUnit.Texture0 + unit);
			Gl.BindSampler((uint)unit, 0);
			_counts.Binds++;
			Gl.BindTexture(target, tex);
		}
		private void UseVolumeProgram(uint program) {
			UseProgram(program);
			void Block(string name, uint at) { uint i = Gl.GetUniformBlockIndex(program, name); if (i != uint.MaxValue) Gl.UniformBlockBinding(program, i, at); }
			Block("Volume", BLOCK_VOLUME); Block("View", BLOCK_VIEW); Block("Lights", BLOCK_LIGHTS); Block("Clusters", BLOCK_CLUSTERS);
		}
		private const uint GRID_BARRIER = (uint)(MemoryBarrierMask.ShaderImageAccessBarrierBit | MemoryBarrierMask.TextureFetchBarrierBit);

		// with the world program bound and its uniforms sent, leaves it so
		private void FillVolume(Lua3DScene s) {
			var fog = s._volume!;
			Time(Timed.Screen);
			if (_lookDirty) WriteLookBlocks(s);
			if ((_lookFrame & MatBits.Clusters) == 0) WriteClusters(s);
			bool probes = FillProbes(s, fog);
			FillVolumeBlock(s, fog, probes);
			uint now = _volCells[_volAt ^= 1], past = _volCells[_volAt ^ 1];

			uint p = VolumeProgramOf(_shade != 0 ? 1 : 0, true), sum = VolumeProgramOf(2, true);
			UseVolumeProgram(p);
			Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_VOLUME, _volBlock);
			Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_VIEW, _viewBlock);
			Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_LIGHTS, _lightBlock);
			Gl.BindBufferBase(BufferTargetARB.UniformBuffer, BLOCK_CLUSTERS, _blockUniforms);
			uint maps = _shade != 0 && Cascaded && _worldShadow ? CascadeTexture() : 0, lamps = (_shade & SHADE_LAMPS) != 0 ? AtlasTexture() : 0;
			OnVolumeUnit(p, "uBlockData", 0, TextureTarget.Texture2D, _blockTex);
			OnVolumeUnit(p, "uPast", 1, TextureTarget.Texture3D, past);
			OnVolumeUnit(p, "uSunMap", 2, TextureTarget.Texture2D, _worldShadow && !Cascaded ? _shadowTex : 0);
			OnVolumeUnit(p, "uSunMaps", 3, TextureTarget.Texture2DArray, maps);
			OnVolumeUnit(p, "uLampMap", 4, TextureTarget.Texture2D, lamps);
			OnVolumeUnit(p, "uImages", 5, TextureTarget.Texture2DArray, (_lookFrame & MatBits.Cookies) != 0 ? _cookies.Made?.Tex ?? 0 : 0);
			OnVolumeUnit(p, "uAround", 6, TextureTarget.Texture2DArray, _envTex);
			OnVolumeUnit(p, "uProbes", 8, TextureTarget.Texture3D, probes ? _volProbes : 0);
			Gl.BindImageTexture(0, now, 0, true, 0, GLEnum.WriteOnly, GLEnum.Rgba16f);
			Gl.DispatchCompute((uint)(_volW + 3) / 4, (uint)(_volH + 3) / 4, (uint)(_volN + 3) / 4);
			Gl.MemoryBarrier(GRID_BARRIER);

			UseVolumeProgram(sum);
			Uniform4(Location(sum, "uRay"), (float)(s._w / (2.0 * s._scale)), (float)(-s._h / (2.0 * s._scale)), 0f, 0f);
			Gl.BindImageTexture(0, _volSum, 0, true, 0, GLEnum.WriteOnly, GLEnum.Rgba16f);
			OnVolumeUnit(sum, "uFrom", 1, TextureTarget.Texture3D, now);
			Gl.DispatchCompute((uint)(_volW + 7) / 8, (uint)(_volH + 7) / 8, 1);
			Gl.MemoryBarrier(GRID_BARRIER);
			_counts.FogCells = _volW * _volH * _volN;

			Gl.BindImageTexture(0, 0, 0, false, 0, GLEnum.ReadOnly, GLEnum.R32f);
			foreach (var (unit, target) in s_volumeUnits) { Gl.ActiveTexture(TextureUnit.Texture0 + unit); Gl.BindTexture(target, 0); }
			if (_worldShadow) { Gl.ActiveTexture(TextureUnit.Texture1); BindTexture(_shadowTex); }
			Gl.ActiveTexture(TextureUnit.Texture0);
			UseProgram(WorldProg); UseVao(_vao);
			Time(Timed.World);
		}
		private static readonly (int Unit, TextureTarget Target)[] s_volumeUnits = {
			(0, TextureTarget.Texture2D), (1, TextureTarget.Texture3D), (2, TextureTarget.Texture2D), (3, TextureTarget.Texture2DArray), (4, TextureTarget.Texture2D),
			(5, TextureTarget.Texture2DArray), (6, TextureTarget.Texture2DArray), (8, TextureTarget.Texture3D),
		};

		// over the opaque world and its background; what blends reads the grid from here on
		private void DrawVolume(Lua3DScene s) {
			Time(Timed.Screen);
			uint depth = SoftDepth(s);
			_airPhase = depth != 0 ? 2 : 0;
			if (depth == 0) {
				_volFailed = true;
				Trace.TraceWarning("Depth cannot be copied: height fog in place of volumetric fog");
			} else {
				Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_GRID); Gl.BindSampler(UNIT_GRID, 0); Gl.BindTexture(TextureTarget.Texture3D, _volSum);
				uint p = CachedProg(Ascii(VSPOST), VolumeFragment);
				if (_volProg != p) { _volProg = p; _volLoc = FrameLoc.Of(Gl, p); }
				var l = _volLoc;
				GlPass.FullScreen(Gl);
				Gl.Disable(EnableCap.CullFace);
				Gl.Enable(EnableCap.Blend); GlPass.BlendOver(Gl);
				UseProgram(p); UseVao(_vaoPost);
				SetOut(l.Out, _out);
				SendAir(l.Air, s, LitLinear);
				SendGrid(l, s, LitLinear);
				DepthAB(s, out float a, out float b);
				bool covered = _skyOk || s._blackSky || s._canvas.Opaque;
				Uniform4(Location(p, "uDepthP"), a, b, s._orthoHeight > 0 ? 1f : 0f, covered ? (float)s._volume!.Sky : 0f);
				Uniform1(Location(p, "uSceneDepth"), 0);
				BindOn(0, depth, 0);
				Triangles(ref _counts.Post, 0, 3);
				BindOn(0, 0, 0);
				GlPass.DepthTested(Gl); GlPass.Opaque(Gl);
			}
			UseProgram(WorldProg); UseVao(_vao);
			SendAir(_uFrame.Air, s, LitLinear);
			SendGrid(_uFrame, s, LitLinear);
			if (!_lookDirty) WriteAirBlock(s);
			if (GraphicsInfo.Backend == "gl") DrawNothing();
		}

		private void EndVolume() {
			if (_counts.FogCells > 0) { Gl.ActiveTexture(TextureUnit.Texture0 + UNIT_GRID); Gl.BindTexture(TextureTarget.Texture3D, 0); Gl.ActiveTexture(TextureUnit.Texture0); }
			_airPhase = 0;
		}

		// ── life ──
		private long VolumeBytes() => (_volSum == 0 ? 0 : 24L * _volW * _volH * _volN) + (_volProbes == 0 ? 0 : 8L * PROBES_X * PROBES_Y * PROBES_Z);
		private void PruneVolume() { if (_volSum != 0 && _frame - _volUsed > Lua3DScene.SpareFrames) FreeVolume(); }
		private void FreeVolume() {
			foreach (uint tex in new[] { _volCells[0], _volCells[1], _volSum, _volProbes }) if (tex != 0) Gl.DeleteTexture(tex);
			_volCells[0] = _volCells[1] = _volSum = _volProbes = 0;
			if (_volBlock != 0) { Gl.DeleteBuffer(_volBlock); _volBlock = 0; }
			_volFrame = int.MinValue; _volUsed = _frame; _volProg = 0;
		}
	}
}
