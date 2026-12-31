using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenTK.Graphics.Egl; //OpenTKさん ありがとう!
using Silk.NET.Core.Contexts;
using Silk.NET.GLFW;
using Silk.NET.Windowing;

namespace OpDk;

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
	private const int EGL_SURFACE_TYPE = 0x3033, EGL_WINDOW_BIT = 4, EGL_PBUFFER_BIT = 1, EGL_WIDTH = 0x3057, EGL_HEIGHT = 0x3056, EGL_DEPTH_SIZE = 0x3025;
	[DllImport("libEGL")] private static extern nint eglCreatePbufferSurface(nint dpy, nint config, int[] attribs);

	public AngleContext(AnglePlatformType anglePlatformType, IWindow window, string flag_override = "") {
		nint windowHandle;
		nint display;
		int nativePlatform = 0;
		NativeWindowFlags selectedflag; // For logging

		bool flag_has_override = !string.IsNullOrWhiteSpace(flag_override);
		if ((window.Native!.Kind.HasFlag(NativeWindowFlags.Win32) && !flag_has_override) || flag_override == "win32") {
			selectedflag = NativeWindowFlags.Win32;
			windowHandle = window.Native.Win32!.Value.Hwnd;
			display = window.Native.Win32!.Value.HDC;
			Trace.TraceInformation("Handle set to Win32");
		} else if ((window.Native.Kind.HasFlag(NativeWindowFlags.X11) && !flag_has_override) || flag_override == "x11") {
			selectedflag = NativeWindowFlags.X11;
			windowHandle = (nint)window.Native.X11!.Value.Window;
			// Temporary fix for the segfaults
			// Note than X11 Display number is NOT always 0, it can be 1, 2 and so on for example in cases of user switching
			display = 0;// Egl.GetDisplay(window.Native.X11.Value.Display);
			nativePlatform = EGL_PLATFORM_X11_EXT;
			Trace.TraceInformation("Handle set to X11");
		} else if ((window.Native.Kind.HasFlag(NativeWindowFlags.Cocoa) && !flag_has_override) || flag_override == "cocoa") {
			selectedflag = NativeWindowFlags.Cocoa;
			windowHandle = window.Native.Cocoa!.Value;
			display = 0;
			Trace.TraceInformation("Handle set to Cocoa");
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
				Trace.TraceWarning("libwayland-egl.so.1 not found — Wayland rendering may fail. Install it (e.g. libwayland-egl1), or run under XWayland / force X11 (-w glfw or SDL_VIDEODRIVER=x11).");
			}
			Trace.TraceInformation("Handle set to Wayland");
		} else {
			if (flag_has_override) throw new Exception("Override flag provided is invalid, please check for spelling errors or remove your argument.");
			throw new Exception("Window not found");
		}

		Source = window;
		Create(anglePlatformType, windowHandle, display, nativePlatform, 0, 0, $"{window.Native.Kind} (Selected {selectedflag})");
	}

	/// <summary>A context on a window of another program part, or without a window (window 0) on a picture of w x h.</summary>
	internal AngleContext(AnglePlatformType anglePlatformType, nint window, nint display, bool wayland, int w, int h) {
		int native = window != 0 && OperatingSystem.IsLinux() ? wayland ? EGL_PLATFORM_WAYLAND_EXT : EGL_PLATFORM_X11_EXT : 0;
		if (window != 0 && wayland) window = _wlEglWindow = wl_egl_window_create(window, Math.Max(1, w), Math.Max(1, h));
		Create(anglePlatformType, window, display, native, w, h, window != 0 ? "given" : "none");
	}
	internal void Resize(int w, int h) {
		if (_wlEglWindow != 0) wl_egl_window_resize(_wlEglWindow, w, h, 0, 0);
	}

	private void Create(AnglePlatformType anglePlatformType, nint windowHandle, nint display, int nativePlatform, int w, int h, string windowName) {
		// a context without a window draws to a pbuffer
		int surfaceKind = windowHandle != 0 ? EGL_WINDOW_BIT : EGL_PBUFFER_BIT;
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

		Egl.Initialize(Display, out int major, out int minor);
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
			EGL_SURFACE_TYPE, surfaceKind,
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
				EGL_SURFACE_TYPE, surfaceKind,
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
		Trace.TraceInformation($"GLES context created: {ContextMajor}.{ContextMinor}" + (ContextMajor >= 3 && ContextMinor >= 1 ? " (compute shaders available)" : " (no compute shaders)"));

		//Surface = Egl.CreatePlatformWindowSurfaceEXT(Display, configs[0], windowHandle, null);
		Surface = windowHandle != 0 ? Egl.CreateWindowSurface(Display, configs[0], windowHandle, 0)
			: eglCreatePbufferSurface(Display, configs[0], [EGL_WIDTH, w, EGL_HEIGHT, h, Egl.NONE]);

		var error = Egl.GetError();
		if (error != OpenTK.Graphics.Egl.ErrorCode.SUCCESS) {
			Trace.TraceError("Ran into an error while setting up the window surface. Nothing may be drawn." +
				$"\nEgl Error: {error}" +
				$"\nWindow Flags: {windowName}" +
				$"\nAnglePlatformType: {anglePlatformType}" +
				$"\nDisplay: {Display}" +
				$"\nContext: {Context}" +
				$"\nSurface: {Surface}");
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
		Egl.MakeCurrent(Display, Surface, Surface, Context);
	}

	public void Clear() {
	}

	public void Dispose() {
		Egl.MakeCurrent(Display, 0, 0, 0);   // a current context outlives its end
		Egl.DestroyContext(Display, Context);
		Egl.DestroySurface(Display, Surface);
		Egl.Terminate(Display);
		if (_wlEglWindow != 0) { try { wl_egl_window_destroy(_wlEglWindow); } catch { } _wlEglWindow = 0; }
	}
}
