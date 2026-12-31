using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using OpDk.UI;

namespace OpDk.Native;

public enum VideoId : ulong { None }

public static unsafe partial class Exports {
	// ---- texts in several languages: lang/en.json, lang/fr.json ... in the asset folder

	/// <summary>The text of a key in the language in use, in English, or the key itself. A text inside another one: "menu.start". The first of a list: "tips.1".</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_text", CallConvs = [typeof(CallConvCdecl)])]
	public static int text(EngineId engine, byte* key, byte* buffer, int size) { try { return Copy(Open(engine).Languages.Text(Text(key)), buffer, size); } catch (Exception x) { return Fail(x); } }
	/// <summary>1 when a language in use, or English, has this key.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_text_exists", CallConvs = [typeof(CallConvCdecl)])]
	public static int text_exists(EngineId engine, byte* key) { try { return Open(engine).Languages.Has(Text(key)) ? 1 : 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>How many texts a list has.</summary>
	[Number]
	[UnmanagedCallersOnly(EntryPoint = "opdk_text_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int text_count(EngineId engine, byte* key) { try { return Open(engine).Languages.Count(Text(key)); } catch (Exception x) { return Fail(x); } }
	/// <summary>The language in use, "en" for example.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_language", CallConvs = [typeof(CallConvCdecl)])]
	public static int language(EngineId engine, byte* buffer, int size) { try { return Copy(Open(engine).Languages.Id, buffer, size); } catch (Exception x) { return Fail(x); } }
	/// <summary>Every language with texts, with spaces between them.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_languages", CallConvs = [typeof(CallConvCdecl)])]
	public static int languages(EngineId engine, byte* buffer, int size) { try { return Copy(string.Join(' ', Open(engine).Languages.Ids), buffer, size); } catch (Exception x) { return Fail(x); } }
	/// <summary>Changes the language and keeps it in the settings. 0 when there is no such language or it is in use already.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_set_language", CallConvs = [typeof(CallConvCdecl)])]
	public static int set_language(EngineId engine, byte* id) { try { return Open(engine).Languages.Use(Text(id)) ? 1 : 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>The variant of a file for the language in use, "title_fr.png" for "title.png", or the name itself.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_language_file", CallConvs = [typeof(CallConvCdecl)])]
	public static int language_file(EngineId engine, byte* file, byte* buffer, int size) { try { return Copy(Open(engine).Languages.FileFor(Text(file), Files(engine).Exists), buffer, size); } catch (Exception x) { return Fail(x); } }

	// ---- menus

	/// <summary>1 when a key for menus was pressed, or is held long enough to count again: left, right, up, down, accept, cancel, next, previous. opdk_bind gives them other keys as ui_left and so on.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_menu", CallConvs = [typeof(CallConvCdecl)])]
	public static int menu(EngineId engine, byte* way) { try { return Open(engine).Input.Menu(Text(way)) ? 1 : 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>A binding as the player reads it: "Enter" for "key:Return".</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_binding_name", CallConvs = [typeof(CallConvCdecl)])]
	public static int binding_name(byte* binding, byte* buffer, int size) { try { return Copy(Input.NameOf(Text(binding)), buffer, size); } catch (Exception x) { return Fail(x); } }
	/// <summary>Text of the clipboard.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_clipboard", CallConvs = [typeof(CallConvCdecl)])]
	public static int clipboard(EngineId engine, byte* buffer, int size) { try { return Copy(Open(engine).Input.Clipboard, buffer, size); } catch (Exception x) { return Fail(x); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_set_clipboard", CallConvs = [typeof(CallConvCdecl)])]
	public static int set_clipboard(EngineId engine, byte* text) { try { Open(engine).Input.Clipboard = Text(text); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>Buttons, sliders, lists and so on. Call opdk_ui_update and opdk_ui_draw once per frame.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_ui_create", CallConvs = [typeof(CallConvCdecl)])]
	public static int ui_create(EngineId engine, [Out] UiId* ui) { try { Need(ui); *ui = (UiId)Add(Files(engine).Own(new Ui(Open(engine)))); return 0; } catch (Exception x) { return Fail(x); } }

	// ---- curves and colours

	/// <summary>A curve from 0 to 1 at t: "in_quad", "out_back", "inout_sine", "smooth", "linear" ... Shapes: sine, quad, cubic, quart, quint, expo, circ, elastic, back, bounce.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_ease", CallConvs = [typeof(CallConvCdecl)])]
	public static int ease(byte* curve, double t, [Out] double* value) { try { *Need(value) = Ease.At(Text(curve), t); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>The colour between two others: t 0 the first, 1 the second.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_colour_mix", CallConvs = [typeof(CallConvCdecl)])]
	public static int colour_mix(uint a, uint b, float t, [Out] uint* colour) { try { *Need(colour) = ColorMath.ToNumber(ColorMath.Mix(Colour(a), Colour(b), t)); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>Lighter for an amount above 0, up to white at 1. Darker below 0, down to black at -1.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_colour_lighten", CallConvs = [typeof(CallConvCdecl)])]
	public static int colour_lighten(uint a, float amount, [Out] uint* colour) { try { *Need(colour) = ColorMath.ToNumber(amount < 0 ? ColorMath.Darken(Colour(a), -amount) : ColorMath.Lighten(Colour(a), amount)); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>Stronger for a factor above 1, 0 is grey.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_colour_saturate", CallConvs = [typeof(CallConvCdecl)])]
	public static int colour_saturate(uint a, float factor, [Out] uint* colour) { try { *Need(colour) = ColorMath.ToNumber(ColorMath.Saturate(Colour(a), factor)); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>A colour from hue, saturation, value and cover, each 0 to 1.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_colour_from_hsv", CallConvs = [typeof(CallConvCdecl)])]
	public static int colour_from_hsv(float h, float s, float v, [Usual(1)] float cover, [Out] uint* colour) { try { *Need(colour) = ColorMath.ToNumber(ColorMath.FromHsv(h, s, v, cover)); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>Hue, saturation and value of a colour.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_colour_to_hsv", CallConvs = [typeof(CallConvCdecl)])]
	public static int colour_to_hsv(uint a, [Out] float* values3) { try { (Need(values3)[0], values3[1], values3[2]) = ColorMath.ToHsv(Colour(a)); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>A rectangle with round corners. soft: width of its smooth border, 1 for a clean edge, more for a shadow.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_draw_rounded", CallConvs = [typeof(CallConvCdecl)])]
	public static int draw_rounded(EngineId engine, float x, float y, float width, float height, float radius, uint top, uint bottom, [Usual(1)] float soft) { try { Open(engine).Painter.Rounded(x, y, width, height, radius, Colour(top), Colour(bottom), soft); return 0; } catch (Exception e) { return Fail(e); } }
	/// <summary>A font file of the asset folder in a size, or the built-in font for "". styles as for opdk_font_create.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_font_load", CallConvs = [typeof(CallConvCdecl)])]
	public static int font_load(EngineId engine, byte* file, int size, byte* styles, [Out] FontId* font) {
		try { Need(font); *font = (FontId)Add(Files(engine).GlyphFont(Text(file), size, Text(styles).Split(' ', StringSplitOptions.RemoveEmptyEntries))); return 0; } catch (Exception x) { return Fail(x); }
	}
	/// <summary>Moves a volume group to a part of its volume, such as "music" to 0.3 while a message speaks, and with 1 back again.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_duck", CallConvs = [typeof(CallConvCdecl)])]
	public static int duck(EngineId engine, byte* group, double level, [Usual(0.35)] double seconds) { try { Open(engine).Volume.Duck(Text(group), level, seconds); return 0; } catch (Exception x) { return Fail(x); } }

	// ---- online rooms

	private static readonly ConditionalWeakTable<Rooms, NetEvent> _roomEvents = new();
	/// <summary>Rooms where players of the game meet over the internet or a local network. Leave the room before the end.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_open", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_open(EngineId engine, [Out] RoomsId* rooms) { try { Need(rooms); *rooms = (RoomsId)Add(Files(engine).Own(new RoomsEnd(new Rooms())).Rooms); return 0; } catch (Exception x) { return Fail(x); } }
	private sealed class RoomsEnd(Rooms rooms) : IDisposable {
		internal Rooms Rooms => rooms;
		public void Dispose() => rooms.Leave();
	}
	/// <summary>Own servers where players find each other, "address:port" with spaces between them, the same for all players. "" for none, before opdk_rooms_create_room.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_use_servers", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_use_servers(byte* servers) { try { MeetingServers.Use(Text(servers).Split(' ', StringSplitOptions.RemoveEmptyEntries)); return 0; } catch (Exception x) { return Fail(x); } }
	// a code that didn't fit is given again, without another room
	private static readonly ConditionalWeakTable<Rooms, Tuple<string, string, int, string>> _codes = new();
	/// <summary>Opens a room and gives the code with which other players join it. stage_id names the game or its mode, payload is for the game. max_players: how many can join.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_create_room", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_create_room(RoomsId rooms, byte* stage_id, byte* payload, [Usual(8)] int max_players, byte* buffer, int size) {
		try {
			var from = Get<Rooms>((ulong)rooms);
			var (stage, more) = (Text(stage_id), Text(payload));
			string? code = from.IsHost() && _codes.TryGetValue(from, out var had) && (had.Item1, had.Item2, had.Item3) == (stage, more, max_players) ? had.Item4 : null;
			_codes.Remove(from);
			code ??= from.CreateRoom(stage, more, max_players) ?? throw new InvalidOperationException("The room can't be opened: online play is off or the port is in use");
			int need = Copy(code, buffer, size);
			if (buffer == null || size <= need) _codes.Add(from, Tuple.Create(stage, more, max_players, code));
			return need;
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>1 with the next event, 0 when there is none. peer: the player it is about. Its kind, channel and text: opdk_rooms_event_kind and so on.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_next_event", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_next_event(RoomsId rooms, [Out] int* peer) {
		try {
			var from = Get<Rooms>((ulong)rooms);
			Need(peer);
			if (from.Poll() is not { } ev) return 0;
			_roomEvents.AddOrUpdate(from, ev);
			*peer = ev.Peer;
			return 1;
		} catch (Exception x) { return Fail(x); }
	}
	private static NetEvent Last(RoomsId rooms) => _roomEvents.TryGetValue(Get<Rooms>((ulong)rooms), out var ev) ? ev : new();
	/// <summary>Kind of the last event: connected, joined, left, message, hostrole, roomclosed or error.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_event_kind", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_event_kind(RoomsId rooms, byte* buffer, int size) { try { return Copy(Last(rooms).Type, buffer, size); } catch (Exception x) { return Fail(x); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_event_channel", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_event_channel(RoomsId rooms, byte* buffer, int size) { try { return Copy(Last(rooms).Channel, buffer, size); } catch (Exception x) { return Fail(x); } }
	/// <summary>What was sent, or the text of an error.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_event_data", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_event_data(RoomsId rooms, byte* buffer, int size) { try { return Copy(Last(rooms).Data, buffer, size); } catch (Exception x) { return Fail(x); } }

	// ---- videos, only in the library made with -p:OpDkVideo=true

#if VIDEO
	private static readonly HashSet<Video> _videos = [];
	private static bool _checked;
	private static readonly ConditionalWeakTable<Video, Texture> _frames = new();
	// it belongs to the video, also when its number is freed
	private static bool IsFrame(object thing) => _frames.Any(f => ReferenceEquals(f.Value, thing));
	private static Video Film(VideoId video) => Get<Video>((ulong)video) is { Failed: { } why } ? throw new IOException("The video can't be played: " + why) : Get<Video>((ulong)video);
#else
	private static bool IsFrame(object thing) => false;
	private const string NoVideo = "This opdk library has no videos, use the one that has";
#endif
	/// <summary>1 when this library can play videos.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_has_video", CallConvs = [typeof(CallConvCdecl)])]
	public static int has_video(EngineId engine) {
		try {
			Open(engine);
#if VIDEO
			return Ready() == null ? 1 : 0;
#else
			return 0;
#endif
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>A video of the asset folder. sound: 1 plays its own sound too. It opens in the background, opdk_video_play starts it. When it can't be played, the other functions give the error.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_video_open", CallConvs = [typeof(CallConvCdecl)])]
	public static int video_open(EngineId engine, byte* file, int sound, [Out] VideoId* video) {
		try {
			Need(video);
#if VIDEO
			var files = Files(engine);
			if (Ready() is { } missing) throw new IOException($"{missing} is missing or can't be loaded");
			if (!files.Exists(Text(file))) throw new FileNotFoundException($"No file '{Text(file)}'");
			*video = (VideoId)Add(files.Own(new Videos(_videos, files.Folder).CreateVideoFromAbsolutePath(Path.GetFullPath(Path.Combine(files.Folder, Text(file))), sound != 0)));
			return 0;
#else
			throw new NotSupportedException(NoVideo);
#endif
		} catch (Exception x) { return Fail(x); }
	}
#if VIDEO
	private static string? _missing;
	private static string? Ready() {
		if (_checked) return _missing;
		_checked = true;
		return _missing = VideoLibrary.Check();
	}
#endif
	/// <summary>Starts a video, goes on after opdk_video_pause, or starts again after its end.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_video_play", CallConvs = [typeof(CallConvCdecl)])]
	public static int video_play(VideoId video) {
		try {
#if VIDEO
			Film(video).Play();
			return 0;
#else
			throw new NotSupportedException(NoVideo);
#endif
		} catch (Exception x) { return Fail(x); }
	}
	[UnmanagedCallersOnly(EntryPoint = "opdk_video_pause", CallConvs = [typeof(CallConvCdecl)])]
	public static int video_pause(VideoId video) {
		try {
#if VIDEO
			Film(video).Halt();
			return 0;
#else
			throw new NotSupportedException(NoVideo);
#endif
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>The picture of this moment, for opdk_draw_picture. Call it once per frame; 0 until the video is ready.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_video_picture", CallConvs = [typeof(CallConvCdecl)])]
	public static int video_picture(VideoId video, [Out] PictureId* picture) {
		try {
			Need(picture);
#if VIDEO
			var v = Film(video);
			var now = v.Texture;
			// one number for as long as the picture is the same one
			if (_frames.TryGetValue(v, out var had) && ReferenceEquals(had._texture, now._texture)) now = had;
			else _frames.AddOrUpdate(v, now);
			*picture = now._texture == null ? PictureId.None : (PictureId)Add(now, (ulong)video);
			return 0;
#else
			throw new NotSupportedException(NoVideo);
#endif
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>Where it is and how long it is, in seconds.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_video_time", CallConvs = [typeof(CallConvCdecl)])]
	public static int video_time(VideoId video, [Out] double* seconds, [Out] double* length) {
		try {
			Need(seconds);
			Need(length);
#if VIDEO
			var v = Film(video);
			(*seconds, *length) = (v.GetPlayPosition(), v.Duration);
			return 0;
#else
			throw new NotSupportedException(NoVideo);
#endif
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>1 when all of it was shown.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_video_ended", CallConvs = [typeof(CallConvCdecl)])]
	public static int video_ended(VideoId video) {
		try {
#if VIDEO
			return Film(video).IsFinished() ? 1 : 0;
#else
			throw new NotSupportedException(NoVideo);
#endif
		} catch (Exception x) { return Fail(x); }
	}
	[UnmanagedCallersOnly(EntryPoint = "opdk_video_set_time", CallConvs = [typeof(CallConvCdecl)])]
	public static int video_set_time(VideoId video, double seconds) {
		try {
#if VIDEO
			Film(video).SetPlayPosition(seconds);
			return 0;
#else
			throw new NotSupportedException(NoVideo);
#endif
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>speed: 1 normal. volume: 0 to 1, for its own sound.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_video_set", CallConvs = [typeof(CallConvCdecl)])]
	public static int video_set(VideoId video, double speed, double volume) {
		try {
#if VIDEO
			Film(video).SetSpeed(speed);
			Film(video).SetVolumePercent(volume * 100);
			return 0;
#else
			throw new NotSupportedException(NoVideo);
#endif
		} catch (Exception x) { return Fail(x); }
	}
}
