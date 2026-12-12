using System.Runtime.InteropServices;
using ImGuiNET;
using Silk.NET.Core.Contexts;
using Silk.NET.GLFW;
using Silk.NET.Input;

namespace FDK;

// imgui copy and paste through the window's clipboard (silk's controller leaves them unset)
// imgui calls these on the game thread; the windowing backend allows its clipboard on the window thread only
internal static class ImGuiClipboard {
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint GetTextFn(nint userData);
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetTextFn(nint userData, nint text);

	// referenced for as long as ImGui may call them
	private static GetTextFn? _get;
	private static SetTextFn? _set;
	private static nint _text;   // utf-8 text handed to ImGui, valid until its next read

	private const int ReadTimeoutMs = 250;   // the window thread answers within a pass; longer only while it shuts down

	public static void Attach(ImGuiIOPtr io, IKeyboard keyboard, INativeWindowSource? window = null) {
		AttachGlfwUtf8(window);
		_get = _ => {
			string text = Read(keyboard) ?? "";
			if (_text != 0) Marshal.FreeCoTaskMem(_text);
			_text = Marshal.StringToCoTaskMemUTF8(text);
			return _text;
		};
		_set = (_, text) => {
			string value = Marshal.PtrToStringUTF8(text) ?? "";
			Game.RunOnWindowThread(() => {
				if (!TrySetGlfwUtf8(value))
					keyboard.ClipboardText = value;
			});
		};
		io.GetClipboardTextFn = Marshal.GetFunctionPointerForDelegate(_get);
		io.SetClipboardTextFn = Marshal.GetFunctionPointerForDelegate(_set);
	}

	// paste waits for the window thread's answer
	private static string? Read(IKeyboard keyboard) {
		string? text = null;
		var done = new ManualResetEventSlim();   // not disposed: a late window thread may still set it
		Game.RunOnWindowThread(() => {
			try { text = TryGetGlfwUtf8(out string? glfwText) ? glfwText : keyboard.ClipboardText; }
			finally { done.Set(); }
		});
		return done.Wait(ReadTimeoutMs) ? text : null;
	}

	// GLFW hands its clipboard over as UTF-8, but Silk's GLFW binding marshals glfwGetClipboardString and
	// glfwSetClipboardString as ANSI strings. Where ANSI is not UTF-8 (Windows), non-ASCII text such as Japanese
	// turns into mojibake, so the GLFW functions are called directly and converted as UTF-8 here.
	private static unsafe delegate* unmanaged[Cdecl]<nint, byte*> _glfwGetClipboardString;
	private static unsafe delegate* unmanaged[Cdecl]<nint, byte*, void> _glfwSetClipboardString;
	private static nint _glfwWindow;

	private static unsafe void AttachGlfwUtf8(INativeWindowSource? window) {
		if (window?.Native?.Glfw is not nint handle || handle == 0)
			return; // not a GLFW window (SDL converts as UTF-8 already)
		try {
			var context = GlfwProvider.GLFW.Value.Context;
			nint get = context.GetProcAddress("glfwGetClipboardString");
			nint set = context.GetProcAddress("glfwSetClipboardString");
			if (get == 0 || set == 0)
				return;
			_glfwGetClipboardString = (delegate* unmanaged[Cdecl]<nint, byte*>)get;
			_glfwSetClipboardString = (delegate* unmanaged[Cdecl]<nint, byte*, void>)set;
			_glfwWindow = handle;
		} catch (Exception e) {
			System.Diagnostics.Trace.TraceWarning($"GLFW clipboard falls back to Silk's ANSI conversion: {e.Message}");
		}
	}

	// window thread only, like every GLFW clipboard call
	private static unsafe bool TryGetGlfwUtf8(out string? text) {
		text = null;
		if (_glfwWindow == 0) return false;
		byte* utf8 = _glfwGetClipboardString(_glfwWindow);
		text = (utf8 == null) ? null : Marshal.PtrToStringUTF8((nint)utf8);
		return true;
	}

	private static unsafe bool TrySetGlfwUtf8(string value) {
		if (_glfwWindow == 0) return false;
		nint utf8 = Marshal.StringToCoTaskMemUTF8(value);
		try {
			_glfwSetClipboardString(_glfwWindow, (byte*)utf8);
		} finally {
			Marshal.FreeCoTaskMem(utf8);
		}
		return true;
	}
}
