using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace OpDk.Native;

/// <summary>What the engine needs to know at the start. Set struct_size, leave the rest 0 for the usual values.</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct Info {
	public uint struct_size;
	/// <summary>Size the game draws in.</summary>
	public int width, height;
	/// <summary>Size of the window, 0 for the game's own.</summary>
	public int window_width, window_height;
	/// <summary>0 window, 1 fullscreen, 2 borderless.</summary>
	public int window_kind;
	/// <summary>0 the usual one, 1 OpenGL, 2 OpenGL ES, 3 Direct3D 11, 4 Vulkan, 5 Metal.</summary>
	public int graphics;
	/// <summary>1: no window on the screen and nothing heard.</summary>
	public int hidden;
	public int no_vsync, frame_limit;
	public int no_sound, no_network;
	/// <summary>Short name without spaces, needed.</summary>
	public byte* id;
	public byte* title;
	/// <summary>Folder of the game's files; "assets" beside the program without it.</summary>
	public byte* asset_folder;
	/// <summary>Folder for settings and saves; the system's own place without it.</summary>
	public byte* user_folder;
	/// <summary>Folder of the other native files; the one of this library without it.</summary>
	public byte* native_folder;
	/// <summary>Seconds of every frame whatever the clock says, for tests and recordings.</summary>
	public double frame_step;
}

/// <summary>A picture on the screen. Set struct_size, scale_x, scale_y and tint.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct SpriteData {
	public uint struct_size;
	/// <summary>0xRRGGBBAA</summary>
	public uint tint;
	public PictureId picture;
	public float x, y, scale_x, scale_y;
	/// <summary>In degrees, counterclockwise.</summary>
	public float angle;
	/// <summary>Point of the picture that lies on x, y: 0, 0 top left, 0.5, 0.5 centre.</summary>
	public float origin_x, origin_y;
	/// <summary>Part of the picture in its pixels, all of it when 0.</summary>
	public float part_x, part_y, part_width, part_height;
	/// <summary>0 normal, 1 add, 2 screen, 3 multiply, 4 subtract.</summary>
	public int blend;
	/// <summary>1 left and right swapped, 2 top and bottom, 3 both.</summary>
	public int flip;
}

public static unsafe partial class Exports {
	private static readonly Queue<(int kind, string text)> _events = new();
	private static string _eventText = "";
	private static readonly Queue<(string level, string text)> _log = new();
	private static (byte[] rgba, int w, int h)? _picture;

	// ---- start and end

	[DllImport("kernel32", ExactSpelling = true)] private static extern int GetModuleHandleExW(uint flags, nint address, out nint module);
	[DllImport("kernel32", ExactSpelling = true)] private static extern uint GetModuleFileNameW(nint module, char* name, uint size);
	private struct DlInfo { public byte* Name; public nint Base; public byte* Symbol; public nint Address; }
	[DllImport("libc", EntryPoint = "dladdr", ExactSpelling = true)] private static extern int Dladdr(nint address, DlInfo* info);

	// folder of this library, not of the program
	private static string OwnFolder() {
		nint here = (nint)(delegate* unmanaged[Cdecl]<byte*>)&version;
		if (!OperatingSystem.IsWindows()) {
			DlInfo info;
			return Dladdr(here, &info) != 0 ? Path.GetDirectoryName(Path.GetFullPath(Text(info.Name))) ?? "" : AppContext.BaseDirectory;
		}
		const uint fromAddress = 4, keepCount = 2;
		if (GetModuleHandleExW(fromAddress | keepCount, here, out nint module) == 0) return AppContext.BaseDirectory;
		char* name = stackalloc char[2048];
		uint n = GetModuleFileNameW(module, name, 2048);
		return Path.GetDirectoryName(new string(name, 0, (int)n)) ?? "";
	}

	private static GameInfo Read(Info* given) {
		Info i = default;
		uint size = Need(given)->struct_size;
		if (size < 8 || size > 4096) throw new ArgumentException("struct_size of the info is not set");
		Buffer.MemoryCopy(given, &i, sizeof(Info), Math.Min(size, (uint)sizeof(Info)));
		return new GameInfo(Text(i.id), i.width > 0 ? i.width : 1280, i.height > 0 ? i.height : 720) {
			Title = TextOrNull(i.title) ?? Text(i.id), WindowWidth = i.window_width, WindowHeight = i.window_height,
			Window = (WindowKind)i.window_kind, Graphics = (GraphicsKind)i.graphics, Hidden = i.hidden != 0,
			VSync = i.no_vsync == 0, FrameLimit = i.frame_limit, Network = i.no_network == 0, FrameStep = i.frame_step,
			AssetFolder = Text(i.asset_folder), UserFolder = Text(i.user_folder), ErrorScreen = false,
			NativeFolder = i.native_folder != null ? Text(i.native_folder) : RuntimeFeature.IsDynamicCodeSupported ? "" : OwnFolder(),
			Sound = i.no_sound != 0 ? null : BassSound.Start, Log = (level, text) => {
				lock (_log) {
					if (_log.Count >= 1000) _log.Dequeue();
					_log.Enqueue((level, text));
				}
			},
		};
	}

	private static int Opened(Engine e, [Out] EngineId* engine) {
		_events.Clear();
		_makers.Clear();
		_picture = null;
		_assets = new Assets(e.AssetFolder);
		e.FocusChanged += on => _events.Enqueue((on ? 1 : 2, ""));
		e.FilesDropped += files => { foreach (string f in files) _events.Enqueue((3, f)); };
		e.CloseRequested += () => _events.Enqueue((4, ""));
		*engine = (EngineId)Add(e);
		return 0;
	}

	/// <summary>Opens the window. One engine per program at a time; all calls come from the thread that opened it.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_create", CallConvs = [typeof(CallConvCdecl)])]
	public static int create(Info* info, [Out] EngineId* engine) { try { Need(engine); return Opened(Engine.Open(Read(info)), engine); } catch (Exception x) { return Fail(x); } }
	/// <summary>No window: pictures come from opdk_captured.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_create_offscreen", CallConvs = [typeof(CallConvCdecl)])]
	public static int create_offscreen(Info* info, [Out] EngineId* engine) { try { Need(engine); return Opened(Engine.OpenOffscreen(Read(info)), engine); } catch (Exception x) { return Fail(x); } }
	/// <summary>Draws into a window of the program. window: HWND, X11 window or wl_surface; display: HDC, wl_display or NULL for X11.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_create_on", CallConvs = [typeof(CallConvCdecl)])]
	public static int create_on(Info* info, void* window, void* display, int width, int height, int wayland, [Out] EngineId* engine) {
		try { Need(engine); return Opened(Engine.OpenOn(Read(info), (nint)window, (nint)display, width, height, wayland != 0), engine); } catch (Exception x) { return Fail(x); }
	}
	/// <summary>Draws with an OpenGL ES 3 context of the program into one of its framebuffers. get_address finds a GL function by name, make_current makes the context current; both get user.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_create_with", CallConvs = [typeof(CallConvCdecl)])]
	public static int create_with(Info* info, delegate* unmanaged[Cdecl]<void*, byte*, void*> get_address, delegate* unmanaged[Cdecl]<void*, void> make_current, void* user, int width, int height, uint framebuffer, [Out] EngineId* engine) {
		try {
			Need(engine);
			if (get_address == null || make_current == null) throw new ArgumentException("get_address and make_current are needed");
			nint Address(string name) {
				byte* text = (byte*)Marshal.StringToCoTaskMemUTF8(name);
				try { return (nint)get_address(user, text); } finally { Marshal.FreeCoTaskMem((nint)text); }
			}
			return Opened(Engine.OpenWith(Read(info), Address, () => make_current(user), width, height, framebuffer), engine);
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>Ends the engine and frees everything made with it.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_destroy", CallConvs = [typeof(CallConvCdecl)])]
	public static int destroy(EngineId engine) {
		try {
			var e = Open(engine);
			try {
				_assets?.Dispose();
				Handles.Clear();
			} finally {
				_assets = null;
				_makers.Clear();
				e.Dispose();
			}
			return 0;
		} catch (Exception x) { return Fail(x); }
	}

	// ---- frame

	/// <summary>Starts a frame: 1 go on, 0 the game wants to end. dt: seconds of game time since the last one, may be NULL.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_begin_frame", CallConvs = [typeof(CallConvCdecl)])]
	public static int begin_frame(EngineId engine, [Out] double* dt) {
		try {
			var e = Open(engine);
			if (!e.BeginFrame()) return 0;
			if (dt != null) *dt = e.Delta;
			return 1;
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>Shows what was drawn since opdk_begin_frame.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_end_frame", CallConvs = [typeof(CallConvCdecl)])]
	public static int end_frame(EngineId engine) { try { Open(engine).EndFrame(); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>The next opdk_begin_frame returns 0.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_quit", CallConvs = [typeof(CallConvCdecl)])]
	public static int quit(EngineId engine) { try { Open(engine).Quit(); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>Keeps the picture of the next frame for opdk_captured. Call it before opdk_begin_frame.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_capture", CallConvs = [typeof(CallConvCdecl)])]
	public static int capture(EngineId engine) { try { _picture = null; Open(engine).Capture((rgba, w, h) => _picture = (rgba, w, h)); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>The kept picture as RGBA bytes from the top left. Returns their number, 0 when there is none yet.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_captured", CallConvs = [typeof(CallConvCdecl)])]
	public static int captured(EngineId engine, [Out] int* width, [Out] int* height, byte* rgba, int size) {
		try {
			Open(engine);
			if (_picture is not { } p) return 0;
			if (width != null) *width = p.w;
			if (height != null) *height = p.h;
			return Copy(p.rgba, rgba, size);
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>Writes the next frame as a new PNG file.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_capture_png", CallConvs = [typeof(CallConvCdecl)])]
	public static int capture_png(EngineId engine, byte* path) { try { Open(engine).Capture(Text(path)); return 0; } catch (Exception x) { return Fail(x); } }

	/// <summary>Game time since the start in seconds.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_time", CallConvs = [typeof(CallConvCdecl)])]
	public static int time(EngineId engine, [Out] double* seconds) { try { *Need(seconds) = Open(engine).Time; return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>Game time runs at this speed: 1 normal, 0 stopped.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_set_speed", CallConvs = [typeof(CallConvCdecl)])]
	public static int set_speed(EngineId engine, float speed) { try { Open(engine).Speed = speed; return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>Frames of the last second.</summary>
	[Number]
	[UnmanagedCallersOnly(EntryPoint = "opdk_frames_per_second", CallConvs = [typeof(CallConvCdecl)])]
	public static int frames_per_second(EngineId engine) { try { return Open(engine).FramesPerSecond; } catch (Exception x) { return Fail(x); } }

	// ---- window

	[UnmanagedCallersOnly(EntryPoint = "opdk_set_title", CallConvs = [typeof(CallConvCdecl)])]
	public static int set_title(EngineId engine, byte* title) { try { Open(engine).Title = Text(title); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>0 window, 1 fullscreen, 2 borderless.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_set_window", CallConvs = [typeof(CallConvCdecl)])]
	public static int set_window(EngineId engine, int kind) { try { Open(engine).Window = kind is >= 0 and <= 2 ? (WindowKind)kind : throw new ArgumentException("0, 1 or 2 is needed"); return 0; } catch (Exception x) { return Fail(x); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_set_vsync", CallConvs = [typeof(CallConvCdecl)])]
	public static int set_vsync(EngineId engine, int on) { try { Open(engine).VSync = on != 0; return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>Most frames per second without vsync, 0: no limit.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_set_frame_limit", CallConvs = [typeof(CallConvCdecl)])]
	public static int set_frame_limit(EngineId engine, int limit) { try { Open(engine).FrameLimit = limit; return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>3D quality: "auto" (by the graphics card), "low", "medium", "high" or "ultra". Scenes made before keep some parts of the old one.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_set_quality", CallConvs = [typeof(CallConvCdecl)])]
	public static int set_quality(EngineId engine, byte* quality) {
		try {
			int at = System.Array.IndexOf(["auto", "low", "medium", "high", "ultra"], Text(quality));
			Open(engine).Quality3D = at >= 0 ? at : throw new ArgumentException($"No quality is called '{Text(quality)}'");
			return 0;
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>The 3D quality in use, "low" to "ultra".</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_quality", CallConvs = [typeof(CallConvCdecl)])]
	public static int quality(EngineId engine, byte* buffer, int size) { try { Open(engine); return Copy(new Scenes3D([]).GetQuality(), buffer, size); } catch (Exception x) { return Fail(x); } }
	/// <summary>What the graphics card and driver can do.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_graphics", CallConvs = [typeof(CallConvCdecl)])]
	public static int graphics(EngineId engine, [Out] CapsId* made) { try { Open(engine); *Need(made) = (CapsId)Add(new Scenes3D([]).GetCaps()); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>New size of the window given to opdk_create_on or opdk_create_with.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_resize", CallConvs = [typeof(CallConvCdecl)])]
	public static int resize(EngineId engine, int width, int height) { try { Open(engine).Resize(width, height); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>Colour of the empty screen, 0xRRGGBBAA.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_set_background", CallConvs = [typeof(CallConvCdecl)])]
	public static int set_background(EngineId engine, uint colour) { try { Open(engine).Background = Colour(colour); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>1: closing the window only sends event 4.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_ask_before_closing", CallConvs = [typeof(CallConvCdecl)])]
	public static int ask_before_closing(EngineId engine, int on) { try { Open(engine).AskBeforeClosing = on != 0; return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>1 with the next event, 0 when there is none. Kinds: 1 window active, 2 not active, 3 a file was dropped (opdk_event_text has its path), 4 the window should close.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_next_event", CallConvs = [typeof(CallConvCdecl)])]
	public static int next_event(EngineId engine, [Out] int* kind) {
		try {
			Open(engine);
			Need(kind);
			if (!_events.TryDequeue(out var ev)) return 0;
			(*kind, _eventText) = ev;
			return 1;
		} catch (Exception x) { return Fail(x); }
	}
	[UnmanagedCallersOnly(EntryPoint = "opdk_event_text", CallConvs = [typeof(CallConvCdecl)])]
	public static int event_text(EngineId engine, byte* buffer, int size) { try { Open(engine); return Copy(_eventText, buffer, size); } catch (Exception x) { return Fail(x); } }
	private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModelAnimator, string> _clipEvents = new();
	/// <summary>The next event of the clips as { "name", "clip", "layer" }, taken out when it fits into the buffer. 0 when there is none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_next_event", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_next_event(AnimatorId animator, byte* buffer, int size) {
		try {
			var from = Get<ModelAnimator>((ulong)animator);
			if (!_clipEvents.TryGetValue(from, out string? text)) {
				if (from.NextEvent() is not { } ev) return 0;
				_clipEvents.Add(from, text = new Newtonsoft.Json.Linq.JObject { ["name"] = ev.name, ["clip"] = ev.clip, ["layer"] = ev.layer }.ToString(Newtonsoft.Json.Formatting.None));
			}
			int length = Copy(text, buffer, size);
			if (buffer != null && length < size) _clipEvents.Remove(from);
			return length;
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>The oldest line of the log as "level: text", taken out when it fits into the buffer. 0 when there is none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_next_log", CallConvs = [typeof(CallConvCdecl)])]
	public static int next_log(byte* buffer, int size) {
		try {
			lock (_log) {
				if (!_log.TryPeek(out var line)) return 0;
				int n = Copy($"{line.level}: {line.text}", buffer, size);
				if (buffer != null && size > n) _log.Dequeue();
				return n;
			}
		} catch (Exception x) { return Fail(x); }
	}

	// ---- input. Names as in the documentation: Space, Left, A ...; left, right, middle; pads count from 0

	/// <summary>Bits of a key or button: 1 it is down, 2 it went down this frame, 4 it was let go this frame.</summary>
	[Number]
	[UnmanagedCallersOnly(EntryPoint = "opdk_key", CallConvs = [typeof(CallConvCdecl)])]
	public static int key(EngineId engine, byte* name) {
		try { var i = Open(engine).Input; return i.KeyBits(Text(name)); } catch (Exception x) { return Fail(x); }
	}
	/// <summary>The same bits for a mouse button.</summary>
	[Number]
	[UnmanagedCallersOnly(EntryPoint = "opdk_mouse_button", CallConvs = [typeof(CallConvCdecl)])]
	public static int mouse_button(EngineId engine, byte* name) {
		try { var i = Open(engine).Input; string n = Text(name); return Bits(i.MousePressing(n), i.MousePressed(n), i.MouseReleased(n)); } catch (Exception x) { return Fail(x); }
	}
	private static int Bits(bool down, bool pressed, bool released) => (down ? 1 : 0) | (pressed ? 2 : 0) | (released ? 4 : 0);
	/// <summary>The mouse in the size of the game. Returns 1 while it is inside the picture.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_mouse", CallConvs = [typeof(CallConvCdecl)])]
	public static int mouse(EngineId engine, [Out] double* x, [Out] double* y) {
		try { var i = Open(engine).Input; (*Need(x), *Need(y)) = i.GetMouseXY(); return i.IsMouseInside() ? 1 : 0; } catch (Exception e) { return Fail(e); }
	}
	/// <summary>Movement of the mouse in pixels and of its wheel since the last call.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_mouse_moved", CallConvs = [typeof(CallConvCdecl)])]
	public static int mouse_moved(EngineId engine, [Out] double* x, [Out] double* y, [Out] double* wheel) {
		try { var i = Open(engine).Input; (*Need(x), *Need(y)) = i.GetMouseDelta(); if (wheel != null) *wheel = i.GetScrollDelta().Item2; return 0; } catch (Exception e) { return Fail(e); }
	}
	/// <summary>1 hides the mouse and keeps it in the window.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_lock_mouse", CallConvs = [typeof(CallConvCdecl)])]
	public static int lock_mouse(EngineId engine, int on) { try { Open(engine).Input.SetMouseLocked(on != 0); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>Text typed since the last frame.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_typed", CallConvs = [typeof(CallConvCdecl)])]
	public static int typed(EngineId engine, byte* buffer, int size) { try { return Copy(Open(engine).Input.Typed, buffer, size); } catch (Exception x) { return Fail(x); } }

	/// <summary>Gives an action its bindings, with spaces between them: "key:Space pad:A", "-key:Left key:Right pad:LeftX".</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_bind", CallConvs = [typeof(CallConvCdecl)])]
	public static int bind(EngineId engine, byte* action, byte* bindings) {
		try { Open(engine).Input.Bind(Text(action), Text(bindings).Split(' ', StringSplitOptions.RemoveEmptyEntries)); return 0; } catch (Exception x) { return Fail(x); }
	}
	[UnmanagedCallersOnly(EntryPoint = "opdk_bindings", CallConvs = [typeof(CallConvCdecl)])]
	public static int bindings(EngineId engine, byte* action, byte* buffer, int size) { try { return Copy(string.Join(' ', Open(engine).Input.Bindings(Text(action))), buffer, size); } catch (Exception x) { return Fail(x); } }
	/// <summary>The bits of an action, as for keys.</summary>
	[Number]
	[UnmanagedCallersOnly(EntryPoint = "opdk_action", CallConvs = [typeof(CallConvCdecl)])]
	public static int action(EngineId engine, byte* action) {
		try { var i = Open(engine).Input; string n = Text(action); return Bits(i.Pressing(n), i.Pressed(n), i.Released(n)); } catch (Exception x) { return Fail(x); }
	}
	/// <summary>The value of an action from -1 to 1.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_axis", CallConvs = [typeof(CallConvCdecl)])]
	public static int axis(EngineId engine, byte* action, [Out] float* value) { try { *Need(value) = Open(engine).Input.Axis(Text(action)); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>The binding of what was pressed this frame, for a screen where the player picks keys. "" for nothing.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_any_pressed", CallConvs = [typeof(CallConvCdecl)])]
	public static int any_pressed(EngineId engine, byte* buffer, int size) { try { return Copy(Open(engine).Input.AnyPressed(), buffer, size); } catch (Exception x) { return Fail(x); } }
	[Number]
	[UnmanagedCallersOnly(EntryPoint = "opdk_pad_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int pad_count(EngineId engine) { try { return Open(engine).Input.PadCount; } catch (Exception x) { return Fail(x); } }
	/// <summary>LeftX, LeftY, RightX, RightY from -1 to 1, LeftTrigger, RightTrigger from 0 to 1.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_pad_axis", CallConvs = [typeof(CallConvCdecl)])]
	public static int pad_axis(EngineId engine, int pad, byte* axis, [Out] float* value) { try { *Need(value) = Open(engine).Input.PadAxis(pad, Text(axis)); return 0; } catch (Exception x) { return Fail(x); } }

	/// <summary>Input of a program with its own window, or none: key, mouse, button, wheel and text.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_feed_key", CallConvs = [typeof(CallConvCdecl)])]
	public static int feed_key(EngineId engine, byte* name, int down) { try { Open(engine).Input.FeedKey(Text(name), down != 0); return 0; } catch (Exception x) { return Fail(x); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_feed_text", CallConvs = [typeof(CallConvCdecl)])]
	public static int feed_text(EngineId engine, byte* text) { try { Open(engine).Input.FeedText(Text(text)); return 0; } catch (Exception x) { return Fail(x); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_feed_mouse", CallConvs = [typeof(CallConvCdecl)])]
	public static int feed_mouse(EngineId engine, float x, float y) { try { Open(engine).Input.FeedMouse(x, y); return 0; } catch (Exception e) { return Fail(e); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_feed_mouse_button", CallConvs = [typeof(CallConvCdecl)])]
	public static int feed_mouse_button(EngineId engine, byte* name, int down) { try { Open(engine).Input.FeedMouseButton(Text(name), down != 0); return 0; } catch (Exception x) { return Fail(x); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_feed_wheel", CallConvs = [typeof(CallConvCdecl)])]
	public static int feed_wheel(EngineId engine, float x, float y) { try { Open(engine).Input.FeedWheel(x, y); return 0; } catch (Exception e) { return Fail(e); } }
}
