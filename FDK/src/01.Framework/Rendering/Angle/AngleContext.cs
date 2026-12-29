using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenTK.Graphics.Egl; //OpenTKさん ありがとう!
using Silk.NET.Core.Contexts;
using Silk.NET.GLFW;
using Silk.NET.Windowing;

namespace FDK;

public class AngleContext : IGLContext {
	private nint Display;
	private nint Context;
	private nint Surface;
	private nint _wlEglWindow;   // Wayland only: the wl_egl_window wrapping the wl_surface (see below)

	// On Wayland, EGL (ANGLE, Mesa) takes a wl_egl_window as its EGLNativeWindowType — the bare
	// wl_surface is rejected (EGL_BAD_NATIVE_WINDOW). libwayland-egl creates/sizes/destroys it.
	[DllImport("libwayland-egl.so.1")] private static extern nint wl_egl_window_create(nint surface, int width, int height);
	[DllImport("libwayland-egl.so.1")] private static extern void wl_egl_window_resize(nint eglWindow, int width, int height, int dx, int dy);
	[DllImport("libwayland-egl.so.1")] private static extern void wl_egl_window_destroy(nint eglWindow);

	// which window system the handles below belong to: without it, ANGLE takes Linux handles as X11 ones
	private const int EGL_PLATFORM_ANGLE_NATIVE_PLATFORM_TYPE_ANGLE = 0x348F;
	private const int EGL_PLATFORM_X11_EXT = 0x31D5;
	private const int EGL_PLATFORM_WAYLAND_EXT = 0x31D8;

	public AngleContext(AnglePlatformType anglePlatformType, IWindow window, string flag_override = "") {
		try {
			Initialize(anglePlatformType, window, flag_override);
		} catch {
			Dispose();
			throw;
		}
	}

	private void Initialize(AnglePlatformType anglePlatformType, IWindow window, string flag_override) {
		nint windowHandle;
		nint display;
		int nativePlatform = 0;
		NativeWindowFlags selectedflag; // For logging

		bool flag_has_override = !string.IsNullOrWhiteSpace(flag_override);
		if ((window.Native!.Kind.HasFlag(NativeWindowFlags.Win32) && !flag_has_override) || flag_override == "win32") {
			selectedflag = NativeWindowFlags.Win32;
			windowHandle = window.Native.Win32!.Value.Hwnd;
			display = window.Native.Win32!.Value.HDC;
			Console.WriteLine("Handle set to Win32");
		} else if ((window.Native.Kind.HasFlag(NativeWindowFlags.X11) && !flag_has_override) || flag_override == "x11") {
			selectedflag = NativeWindowFlags.X11;
			windowHandle = (nint)window.Native.X11!.Value.Window;
			// Temporary fix for the segfaults
			// Note than X11 Display number is NOT always 0, it can be 1, 2 and so on for example in cases of user switching
			display = 0;// Egl.GetDisplay(window.Native.X11.Value.Display);
			nativePlatform = EGL_PLATFORM_X11_EXT;
			Console.WriteLine("Handle set to X11");
		} else if ((window.Native.Kind.HasFlag(NativeWindowFlags.Cocoa) && !flag_has_override) || flag_override == "cocoa") {
			selectedflag = NativeWindowFlags.Cocoa;
			windowHandle = window.Native.Cocoa!.Value;
			display = 0;
			Console.WriteLine("Handle set to Cocoa");
		} else if ((window.Native.Kind.HasFlag(NativeWindowFlags.Wayland) && !flag_has_override) || flag_override == "wayland") {
			selectedflag = NativeWindowFlags.Wayland;
			display = window.Native.Wayland!.Value.Display;
			nativePlatform = EGL_PLATFORM_WAYLAND_EXT;
			nint wlSurface = window.Native.Wayland!.Value.Surface;
			// Wrap the wl_surface in a wl_egl_window; eglCreateWindowSurface needs THIS, not the raw
			// surface. Size it to the window (matching the viewport math, which is driven by Size, not
			// the framebuffer), keep it in sync on resize, and free it on dispose.
			int w = Math.Max(1, window.Size.X), h = Math.Max(1, window.Size.Y);
			try { _wlEglWindow = wl_egl_window_create(wlSurface, w, h); } catch (DllNotFoundException) { _wlEglWindow = 0; }
			if (_wlEglWindow != 0) {
				windowHandle = _wlEglWindow;
				window.Resize += sz => { if (_wlEglWindow != 0 && sz.X > 0 && sz.Y > 0) wl_egl_window_resize(_wlEglWindow, sz.X, sz.Y, 0, 0); };
			} else {
				// libwayland-egl missing: fall back to the raw surface (likely won't render, but no
				// worse than before) and tell the user how to recover.
				windowHandle = wlSurface;
				Trace.TraceWarning("libwayland-egl.so.1 not found — Wayland rendering may fail. Install it (e.g. libwayland-egl1), or use XWayland (-w sdl, or the Window System setting).");
			}
			Console.WriteLine("Handle set to Wayland");
		} else {
			if (flag_has_override) throw new Exception("Override flag provided is invalid, please check for spelling errors or remove your argument.");
			throw new Exception("Window not found");
		}

		Source = window;
		
		int platform = 0;
		switch (anglePlatformType) {
			case AnglePlatformType.OpenGL:
				platform = Egl.PLATFORM_ANGLE_TYPE_OPENGL_ANGLE;
				break;
			case AnglePlatformType.OpenGLES:
				platform = Egl.PLATFORM_ANGLE_TYPE_OPENGLES_ANGLE;
				break;
			case AnglePlatformType.D3D9:
				platform = Egl.PLATFORM_ANGLE_TYPE_D3D9_ANGLE;
				break;
			case AnglePlatformType.D3D11:
				platform = Egl.PLATFORM_ANGLE_TYPE_D3D11_ANGLE;
				break;
			case AnglePlatformType.Vulkan:
				platform = Egl.PLATFORM_ANGLE_TYPE_VULKAN_ANGLE;
				break;
			case AnglePlatformType.Metal:
				platform = Egl.PLATFORM_ANGLE_TYPE_METAL_ANGLE;
				break;
		}
		int[] platformAttributes = nativePlatform != 0
			? new int[] { Egl.PLATFORM_ANGLE_TYPE_ANGLE, platform, EGL_PLATFORM_ANGLE_NATIVE_PLATFORM_TYPE_ANGLE, nativePlatform, Egl.NONE }
			: new int[] { Egl.PLATFORM_ANGLE_TYPE_ANGLE, platform, Egl.NONE };

		//getEGLNativeDisplay
		Display = Egl.GetPlatformDisplayEXT(Egl.PLATFORM_ANGLE_ANGLE, display, platformAttributes);

		if (Display == 0 || !Egl.Initialize(Display, out int major, out int minor)) {
			throw new EglException($"ANGLE could not initialize the EGL display: {Egl.GetError()}");
		}
		Egl.BindAPI(RenderApi.ES);

		// 8-bit color channels MUST be requested explicitly: with no size constraints, eglChooseConfig sorts
		// smaller buffers first, and on the D3D11 backend a 16-bit (RGB565) config wins — visible banding on
		// gradients. Requesting nonzero R/G/B flips the sort to prefer the deepest matching config (8888).
		IntPtr[] configs = new IntPtr[1];
		int[] configAttributes = new int[]
		{
			Egl.RENDERABLE_TYPE, Egl.OPENGL_ES2_BIT,
			Egl.RED_SIZE, 8,
			Egl.GREEN_SIZE, 8,
			Egl.BLUE_SIZE, 8,
			Egl.BUFFER_SIZE, 0,
			Egl.NONE
		};
		unsafe {
			Egl.ChooseConfig(Display, configAttributes, configs, configs.Length, out int num_config);
		}

		// 3.1 (compute shaders), then 3.0 (3D on the GPU), then 2.0.
		// OPENTAIKO_FORCE_GLES2=1 forces 2.0, OPENTAIKO_FORCE_GLES30=1 skips 3.1.
		const int OPENGL_ES3_BIT_KHR = 0x00000040;
		bool preferES3 = Environment.GetEnvironmentVariable("OPENTAIKO_FORCE_GLES2") != "1";
		Context = 0;
		if (preferES3) {
			IntPtr[] configs3 = new IntPtr[1];
			int num3 = 0;
			int[] configAttributes3 = new int[]
			{
				Egl.RENDERABLE_TYPE, OPENGL_ES3_BIT_KHR,
				Egl.RED_SIZE, 8,
				Egl.GREEN_SIZE, 8,
				Egl.BLUE_SIZE, 8,
				Egl.BUFFER_SIZE, 0,
				Egl.NONE
			};
			unsafe { Egl.ChooseConfig(Display, configAttributes3, configs3, configs3.Length, out num3); }
			if (num3 > 0 && configs3[0] != 0) {
				int first = Environment.GetEnvironmentVariable("OPENTAIKO_FORCE_GLES30") == "1" ? 0 : 1;
				for (int minorVersion = first; minorVersion >= 0 && Context == 0; minorVersion--) {
					int[] ctx3 = { Egl.CONTEXT_MAJOR_VERSION, 3, Egl.CONTEXT_MINOR_VERSION, minorVersion, Egl.NONE };
					try { Context = Egl.CreateContext(Display, configs3[0], 0, ctx3); } catch (EglException) { Context = 0; }
					if (Context != 0) { configs[0] = configs3[0]; ContextMajor = 3; ContextMinor = minorVersion; }
				}
			}
		}
		if (Context == 0) {
			int[] contextAttributes = { Egl.CONTEXT_MAJOR_VERSION, 2, Egl.CONTEXT_MINOR_VERSION, 0, Egl.NONE };
			Context = Egl.CreateContext(Display, configs[0], 0, contextAttributes);
			ContextMajor = 2; ContextMinor = 0;
		}
		Console.WriteLine($"GLES context created: {ContextMajor}.{ContextMinor}" + (ContextMajor >= 3 && ContextMinor >= 1 ? " (compute shaders available)" : " (no compute shaders)"));

		int[] surfaceAttributes = new int[]
		{
			Egl.NONE
		};

		//Surface = Egl.CreatePlatformWindowSurfaceEXT(Display, configs[0], windowHandle, null);
		Surface = Egl.CreateWindowSurface(Display, configs[0], windowHandle, 0);

		var error = Egl.GetError();
		if (Surface == 0 || Context == 0 || error != OpenTK.Graphics.Egl.ErrorCode.SUCCESS) {
			Trace.TraceError("Ran into an error while setting up the window surface. OpenTaiko might be broken... :^(" +
				$"\nEgl Error: {error}" +
				$"\nWindow Flags: {window.Native.Kind} (Selected {selectedflag})" +
				$"\nAnglePlatformType: {anglePlatformType}" +
				$"\nDisplay: {Display}" +
				$"\nContext: {Context}" +
				$"\nSurface: {Surface}");
			// without one of them nothing can be drawn; with both, an error code alone may be a stale one
			if (Surface == 0 || Context == 0)
				throw new EglException($"ANGLE could not create the EGL context and window surface: {error}");
		}
	}

	public nint Handle { get; set; }

	/// <summary>The GLES version actually granted (3.1 enables compute shaders; otherwise 2.0).</summary>
	public int ContextMajor { get; private set; }
	public int ContextMinor { get; private set; }

	public IGLContextSource? Source { get; set; }

	public bool IsCurrent { get; set; } = true;

	public nint GetProcAddress(string proc, int? slot = null) {
		nint addr = Egl.GetProcAddress(NameOf(proc));
		return addr;
	}

	public bool TryGetProcAddress(string proc, out nint addr, int? slot = null) {
		addr = Egl.GetProcAddress(NameOf(proc));
		return addr != 0;
	}

	// ES 2.0 has vertex arrays as an extension
	private string NameOf(string proc) => ContextMajor == 2 && proc is ("glGenVertexArrays" or "glBindVertexArray" or "glDeleteVertexArrays" or "glIsVertexArray") ? proc + "OES" : proc;

	public void SwapInterval(int interval) {
		Egl.SwapInterval(Display, interval);
	}

	public void SwapBuffers() {
		Egl.SwapBuffers(Display, Surface);
	}

	public void MakeCurrent() {
		if (!Egl.MakeCurrent(Display, Surface, Surface, Context))
			throw new EglException($"ANGLE could not make the EGL context current: {Egl.GetError()}");
	}

	public void Clear() {
	}

	public void Dispose() {
		if (Display != 0) {
			if (Context != 0) Egl.DestroyContext(Display, Context);
			if (Surface != 0) Egl.DestroySurface(Display, Surface);
			Egl.Terminate(Display);
		}
		Display = Context = Surface = 0;
		if (_wlEglWindow != 0) { try { wl_egl_window_destroy(_wlEglWindow); } catch { } _wlEglWindow = 0; }
	}
}
