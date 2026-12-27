using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using FDK;
using Silk.NET.Core.Contexts;
using Silk.NET.Maths;
using Silk.NET.OpenGLES;

namespace OpenTaikoTests.Gl {
	// egl context on a pbuffer, no window
	internal sealed class PbufferContext : IGLContext {
		private const string Dll = "libEGL";
		[DllImport(Dll)] private static extern nint eglGetPlatformDisplayEXT(int platform, nint native, int[] attribs);
		[DllImport(Dll)] private static extern int eglInitialize(nint dpy, out int major, out int minor);
		[DllImport(Dll)] private static extern int eglBindAPI(int api);
		[DllImport(Dll)] private static extern int eglChooseConfig(nint dpy, int[] attribs, nint[] configs, int size, out int n);
		[DllImport(Dll)] private static extern nint eglCreateContext(nint dpy, nint config, nint share, int[] attribs);
		[DllImport(Dll)] private static extern nint eglCreatePbufferSurface(nint dpy, nint config, int[] attribs);
		[DllImport(Dll)] private static extern int eglMakeCurrent(nint dpy, nint draw, nint read, nint ctx);
		[DllImport(Dll)] private static extern nint eglGetProcAddress([MarshalAs(UnmanagedType.LPStr)] string name);
		[DllImport(Dll)] private static extern int eglDestroyContext(nint dpy, nint ctx);
		[DllImport(Dll)] private static extern int eglDestroySurface(nint dpy, nint surface);
		[DllImport(Dll)] private static extern int eglTerminate(nint dpy);

		private readonly nint _dpy, _ctx, _surface;

		static PbufferContext() => NativeLibrary.SetDllImportResolver(typeof(PbufferContext).Assembly, (name, _, _) => name == Dll ? LoadAngle() : 0);

		// the game copies Libs/<system> beside its exe; a test output only has the Libs folder
		private static nint LoadAngle() {
			string os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
			string file = Dll + (OperatingSystem.IsWindows() ? ".dll" : OperatingSystem.IsMacOS() ? ".dylib" : ".so");
			string libs = Path.Combine(AppContext.BaseDirectory, "Libs", $"{os}-{RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()}");
			foreach (string dir in new[] { AppContext.BaseDirectory, libs })
				if (NativeLibrary.TryLoad(Path.Combine(dir, file), out nint lib)) return lib;
			throw new DllNotFoundException($"{file} is neither in {AppContext.BaseDirectory} nor in {libs}");
		}

		public PbufferContext(string backend, int minor) {
			int type = backend switch { "d3d11" or "warp" => 0x3208, "gl" => 0x320D, "vulkan" => 0x3450, _ => throw new ArgumentException(backend) };
			// warp: the software device of Direct3D 11
			_dpy = eglGetPlatformDisplayEXT(0x3202, 0, backend == "warp" ? new[] { 0x3203, type, 0x3209, 0x320B, 0x3038 } : new[] { 0x3203, type, 0x3038 });
			if (_dpy == 0 || eglInitialize(_dpy, out _, out _) == 0) throw new NotSupportedException("no display: " + backend);
			eglBindAPI(0x30A0);
			var cfg = new nint[1];
			eglChooseConfig(_dpy, new[] { 0x3040, 0x40, 0x3033, 1, 0x3024, 8, 0x3023, 8, 0x3022, 8, 0x3021, 8, 0x3038 }, cfg, 1, out int n);
			if (n == 0) throw new NotSupportedException("no config: " + backend);
			_ctx = eglCreateContext(_dpy, cfg[0], 0, new[] { 0x3098, 3, 0x30FB, minor, 0x3038 });
			_surface = eglCreatePbufferSurface(_dpy, cfg[0], new[] { 0x3057, 16, 0x3056, 16, 0x3038 });
			if (_ctx == 0 || _surface == 0) throw new NotSupportedException($"no ES 3.{minor} context: {backend}");
		}

		public nint Handle => _ctx;
		public IGLContextSource? Source => null;
		public bool IsCurrent => true;
		public nint GetProcAddress(string proc, int? slot = null) => eglGetProcAddress(proc);
		public bool TryGetProcAddress(string proc, out nint addr, int? slot = null) => (addr = eglGetProcAddress(proc)) != 0;
		public void SwapInterval(int interval) { }
		public void SwapBuffers() { }
		public void MakeCurrent() { if (eglMakeCurrent(_dpy, _surface, _surface, _ctx) == 0) throw new InvalidOperationException("eglMakeCurrent"); }
		public void Clear() { }
		public void Dispose() { eglMakeCurrent(_dpy, 0, 0, 0); eglDestroyContext(_dpy, _ctx); eglDestroySurface(_dpy, _surface); eglTerminate(_dpy); }
	}

	/// <summary>The engine's GL set-up without a window. One backend per process.</summary>
	public sealed class GlHost : IDisposable {
		private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
		private readonly PbufferContext _context;

		public GlHost(string backend, int minor = 1) {
			_context = new PbufferContext(backend, minor);
			_context.MakeCurrent();
			Set("Context", _context);
			Set("Gl", GL.GetApi(_context));
			Set("MainThreadID", Environment.CurrentManagedThreadId);
			var detect = typeof(Game).GetMethod("DetectGraphics", Any)!;
			detect.Invoke(null, null);
			// what the game sets before the first frame
			Game.Camera = Matrix4X4<float>.Identity;
			Game.ViewPortSize = new(1280, 720);
			Game.Gl.Enable(GLEnum.Blend);
			BlendHelper.SetBlend(BlendType.Normal);
			CTexture.Init();
		}

		private static void Set(string name, object value) => typeof(Game).GetProperty(name, Any)!.SetValue(null, value);

		public void Dispose() => _context.Dispose();

		public string Error() { var e = Game.Gl.GetError(); return e == GLEnum.NoError ? "" : e.ToString(); }
	}
}
