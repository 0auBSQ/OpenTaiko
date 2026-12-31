using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace OpDk.Native;

public static unsafe partial class Exports {
	private static Color4 Colour(uint c) => new((c >> 24) / 255f, (c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f);
	private static Rgba Letters(uint c) => new((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c);
	private static BlendType Blend(int b) => b is >= 0 and <= 4 ? (BlendType)b : throw new ArgumentException($"No blend has the number {b}");

	// ---- 2D drawing between opdk_begin_frame and opdk_end_frame, in the size of the game

	/// <summary>Draws pictures, the first one lowest.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_draw", CallConvs = [typeof(CallConvCdecl)])]
	public static int draw(EngineId engine, SpriteData* sprites, int count) {
		try {
			var p = Open(engine).Painter;
			if (count <= 0) return 0;
			uint size = Need(sprites)->struct_size;
			if (size < 32 || size > 4096) throw new ArgumentException("struct_size of the sprite is not set");
			for (int i = 0; i < count; i++) {
				SpriteData d = default;
				Buffer.MemoryCopy((byte*)sprites + (long)i * size, &d, sizeof(SpriteData), Math.Min(size, (uint)sizeof(SpriteData)));
				p.Draw(new Sprite(GetOrNull<Texture>((ulong)d.picture), d.x, d.y) {
					ScaleX = d.scale_x, ScaleY = d.scale_y, Angle = d.angle, OriginX = d.origin_x, OriginY = d.origin_y,
					Part = new(d.part_x, d.part_y, d.part_width, d.part_height), Tint = Colour(d.tint), Blend = Blend(d.blend),
					FlipX = (d.flip & 1) != 0, FlipY = (d.flip & 2) != 0,
				});
			}
			return 0;
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>One picture as it is.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_draw_picture", CallConvs = [typeof(CallConvCdecl)])]
	public static int draw_picture(EngineId engine, PictureId picture, float x, float y) { try { Open(engine).Painter.Draw(Get<Texture>((ulong)picture), x, y); return 0; } catch (Exception e) { return Fail(e); } }
	/// <summary>The picture of a 3D scene after opdk_scene_render.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_draw_scene", CallConvs = [typeof(CallConvCdecl)])]
	public static int draw_scene(EngineId engine, SceneId scene, float x, float y) { try { Open(engine).Painter.Draw(Get<Scene3D>((ulong)scene), x, y); return 0; } catch (Exception e) { return Fail(e); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_draw_rectangle", CallConvs = [typeof(CallConvCdecl)])]
	public static int draw_rectangle(EngineId engine, float x, float y, float width, float height, uint colour) { try { Open(engine).Painter.Rectangle(x, y, width, height, Colour(colour)); return 0; } catch (Exception e) { return Fail(e); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_draw_frame", CallConvs = [typeof(CallConvCdecl)])]
	public static int draw_frame(EngineId engine, float x, float y, float width, float height, float thickness, uint colour) { try { Open(engine).Painter.Frame(x, y, width, height, thickness, Colour(colour)); return 0; } catch (Exception e) { return Fail(e); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_draw_line", CallConvs = [typeof(CallConvCdecl)])]
	public static int draw_line(EngineId engine, float x0, float y0, float x1, float y1, float thickness, uint colour) { try { Open(engine).Painter.Line(x0, y0, x1, y1, thickness, Colour(colour)); return 0; } catch (Exception e) { return Fail(e); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_draw_circle", CallConvs = [typeof(CallConvCdecl)])]
	public static int draw_circle(EngineId engine, float x, float y, float radius, uint colour) { try { Open(engine).Painter.Circle(x, y, radius, Colour(colour)); return 0; } catch (Exception e) { return Fail(e); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_draw_ring", CallConvs = [typeof(CallConvCdecl)])]
	public static int draw_ring(EngineId engine, float x, float y, float radius, float thickness, uint colour) { try { Open(engine).Painter.Ring(x, y, radius, thickness, Colour(colour)); return 0; } catch (Exception e) { return Fail(e); } }
	/// <summary>A filled shape without dents: x and y of every point.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_draw_polygon", CallConvs = [typeof(CallConvCdecl)])]
	public static int draw_polygon(EngineId engine, float* points, int points_count, uint colour) {
		try { Open(engine).Painter.Polygon(MemoryMarshal.Cast<float, Vector2>(Span(points, points_count)), Colour(colour)); return 0; } catch (Exception x) { return Fail(x); }
	}
	/// <summary>Cuts off everything outside of this rectangle until opdk_clear_clip.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_clip", CallConvs = [typeof(CallConvCdecl)])]
	public static int clip(EngineId engine, float x, float y, float width, float height) { try { Open(engine).Painter.Clip(x, y, width, height); return 0; } catch (Exception e) { return Fail(e); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_clear_clip", CallConvs = [typeof(CallConvCdecl)])]
	public static int clear_clip(EngineId engine) { try { Open(engine).Painter.ClearClip(); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>What is drawn next is seen by a camera with x, y in the middle of the screen, until opdk_clear_view.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_view", CallConvs = [typeof(CallConvCdecl)])]
	public static int view(EngineId engine, float x, float y, float zoom, float angle) { try { Open(engine).Painter.View(x, y, zoom, angle); return 0; } catch (Exception e) { return Fail(e); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_clear_view", CallConvs = [typeof(CallConvCdecl)])]
	public static int clear_view(EngineId engine) { try { Open(engine).Painter.ClearView(); return 0; } catch (Exception x) { return Fail(x); } }

	// ---- pictures

	/// <summary>Loads a picture of the asset folder. Its size is known at once, its pixels may come a few frames later.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_load", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_load(EngineId engine, byte* file, [Out] PictureId* picture) { try { Need(picture); *picture = (PictureId)Add(Files(engine).Texture(Text(file))); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>A picture made of RGBA bytes from the top left.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_create", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_create(EngineId engine, int width, int height, byte* rgba, [Out] CanvasId* picture) {
		try {
			Need(picture);
			if (width < 1 || height < 1 || (long)width * height > 1 << 28) throw new ArgumentException($"{width} x {height} is no size for a picture");
			var c = Files(engine).Canvas(width, height);
			*picture = (CanvasId)Add(c);
			if (rgba != null) Pixels(c, new(rgba, width * height * 4));
			return 0;
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>New RGBA bytes for a picture of opdk_picture_create, all of them.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_update", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_update(PictureId picture, byte* rgba, int rgba_size) { try { Pixels(Get<Canvas>((ulong)picture), Span(rgba, rgba_size)); return 0; } catch (Exception x) { return Fail(x); } }
	private static void Pixels(Canvas c, ReadOnlySpan<byte> rgba) {
		if (rgba.Length != c._w * c._h * 4) throw new ArgumentException($"{c._w * c._h * 4} bytes are needed, not {rgba.Length}");
		rgba.CopyTo(c._buf);
		c.MarkDirty(0, 0, c._w - 1, c._h - 1);
		c.Upload();
	}

	// ---- text

	/// <summary>The built-in font in a size. styles: "", "bold", "italic" or both with a space.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_font_create", CallConvs = [typeof(CallConvCdecl)])]
	public static int font_create(EngineId engine, int size, byte* styles, [Out] FontId* font) {
		try { Need(font); *font = (FontId)Add(Files(engine).GlyphFont(size, Text(styles).Split(' ', StringSplitOptions.RemoveEmptyEntries))); return 0; } catch (Exception x) { return Fail(x); }
	}
	/// <summary>Text with an outline (0 in its last two digits: none). anchor: topleft, top, topright, left, center, right, bottomleft, bottom, bottomright. max_width 0: as wide as it is.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_draw_text", CallConvs = [typeof(CallConvCdecl)])]
	public static int draw_text(EngineId engine, FontId font, byte* text, float x, float y, uint colour, uint outline, byte* anchor, float scale, float max_width, float angle) {
		try { Open(engine).Painter.Text(Get<GlyphFont>((ulong)font), Text(text), x, y, Letters(colour), Letters(outline), TextOrNull(anchor) ?? "topleft", scale > 0 ? scale : 1, max_width, angle, (colour & 255) / 255f); return 0; } catch (Exception e) { return Fail(e); }
	}
	/// <summary>Width of a text and height of one line at scale 1.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_font_measure", CallConvs = [typeof(CallConvCdecl)])]
	public static int font_measure(FontId font, byte* text, [Out] double* width, [Out] double* line) {
		try { var f = Get<GlyphFont>((ulong)font); *Need(width) = f.Measure(Text(text)); if (line != null) *line = f.LineHeight; return 0; } catch (Exception x) { return Fail(x); }
	}

	// ---- sound

	/// <summary>Loads a sound of the asset folder into a volume group such as "sound" or "music".</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_load", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_load(EngineId engine, byte* file, byte* group, [Out] SoundId* sound) { try { Need(sound); *sound = (SoundId)Add(Files(engine).Sound(Text(file), TextOrNull(group) ?? "sound")); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>Volume of a group from 0 to 1; "master" for all.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_set_volume", CallConvs = [typeof(CallConvCdecl)])]
	public static int set_volume(EngineId engine, byte* group, double volume) {
		try { var v = Open(engine).Volume; if (Text(group) == "master") v.Master = volume; else v[Text(group)] = volume; return 0; } catch (Exception x) { return Fail(x); }
	}

	// ---- 3D

	/// <summary>A 3D scene with a picture of this size.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_create", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_create(EngineId engine, int width, int height, [Out] SceneId* scene) { try { Need(scene); *scene = (SceneId)Add(Files(engine).Scene3D(width, height)); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>Places many objects at once: 16 numbers each, row by row, the way of the object in its last column.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_matrices", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_matrices(SceneId scene, int* ids, float* m16, int count) {
		try {
			var s = Get<Scene3D>((ulong)scene);
			if (count < 0 || count > 0 && (ids == null || m16 == null)) throw new ArgumentException("ids and matrices are needed");
			for (int i = 0; i < count; i++, m16 += 16)
				s.ObjSetTransform16(ids[i], m16[0], m16[1], m16[2], m16[3], m16[4], m16[5], m16[6], m16[7], m16[8], m16[9], m16[10], m16[11], m16[12], m16[13], m16[14], m16[15]);
			return 0;
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>Places of many bodies at once: x, y, z each.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_positions", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_positions(BodyId* bodies, double* xyz, int count) {
		try {
			if (count < 0 || count > 0 && (bodies == null || xyz == null)) throw new ArgumentException("bodies and places are needed");
			for (int i = 0; i < count; i++, xyz += 3) Get<PhysicsBody>((ulong)bodies[i]).GetPos(out xyz[0], out xyz[1], out xyz[2]);
			return 0;
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>Loads a model of the asset folder (glTF, GLB or OBJ). options_json may be NULL.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_load", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_load(EngineId engine, byte* file, byte* options_json, [Out] ModelId* model) {
		try {
			Need(model);
			var files = Files(engine);
			if (!files.Exists(Text(file))) throw new FileNotFoundException($"No file '{Text(file)}'");
			var m = files.Models.Load(Text(file), Json(options_json)) ?? throw new IOException($"'{Text(file)}' can't be read, see the log");
			*model = (ModelId)Handles.AddShared(m);
			return 0;
		} catch (Exception x) { return Fail(x); }
	}
	/// <summary>Loads a picture of the asset folder as sprite id of the scene, for particles and ObjAddSprite. max_size: longest side in pixels, 0 for its own.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_load_sprite", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_load_sprite(SceneId scene, int id, byte* file, int max_size) {
		try {
			var s = Get<Scene3D>((ulong)scene);
			string path = _assets!.Path(Text(file));
			if (!File.Exists(path)) throw new FileNotFoundException($"No file '{Text(file)}'");
			if (!s.RegisterFileImage(path, id, true, false, max_size, out _, out _)) throw new IOException($"'{Text(file)}' can't be read");
			return 0;
		} catch (Exception x) { return Fail(x); }
	}

	// ---- files

	/// <summary>Bytes of a file of the asset folder; returns how many there are.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_file_read", CallConvs = [typeof(CallConvCdecl)])]
	public static int file_read(EngineId engine, byte* file, byte* buffer, int size) { try { return Copy(Files(engine).Bytes(Text(file)), buffer, size); } catch (Exception x) { return Fail(x); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_file_exists", CallConvs = [typeof(CallConvCdecl)])]
	public static int file_exists(EngineId engine, byte* file) { try { return Files(engine).Exists(Text(file)) ? 1 : 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>A number of the settings, or the given one.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_setting_number", CallConvs = [typeof(CallConvCdecl)])]
	public static int setting_number(EngineId engine, byte* key, double otherwise, [Out] double* value) { try { *Need(value) = Open(engine).Settings.Get(Text(key), otherwise); return 0; } catch (Exception x) { return Fail(x); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_setting_text", CallConvs = [typeof(CallConvCdecl)])]
	public static int setting_text(EngineId engine, byte* key, byte* otherwise, byte* buffer, int size) { try { return Copy(Open(engine).Settings.Get(Text(key), Text(otherwise)), buffer, size); } catch (Exception x) { return Fail(x); } }
	/// <summary>Settings are written at the end of the program or by opdk_settings_save.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_set_setting_number", CallConvs = [typeof(CallConvCdecl)])]
	public static int set_setting_number(EngineId engine, byte* key, double value) { try { Open(engine).Settings.Set(Text(key), value); return 0; } catch (Exception x) { return Fail(x); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_set_setting_text", CallConvs = [typeof(CallConvCdecl)])]
	public static int set_setting_text(EngineId engine, byte* key, byte* value) { try { Open(engine).Settings.Set(Text(key), Text(value)); return 0; } catch (Exception x) { return Fail(x); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_settings_save", CallConvs = [typeof(CallConvCdecl)])]
	public static int settings_save(EngineId engine) { try { Open(engine).Settings.Save(); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>Writes a saved game; the one before stays as a spare.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_save_write", CallConvs = [typeof(CallConvCdecl)])]
	public static int save_write(EngineId engine, byte* slot, byte* text) { try { Open(engine).Saves.Write(Text(slot), Text(text)); return 0; } catch (Exception x) { return Fail(x); } }
	/// <summary>The text of a saved game. Look with opdk_save_exists first: a missing one is an error.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_save_read", CallConvs = [typeof(CallConvCdecl)])]
	public static int save_read(EngineId engine, byte* slot, byte* buffer, int size) {
		try { return Copy(Open(engine).Saves.Read(Text(slot)) ?? throw new IOException($"There is no save '{Text(slot)}' that can be read"), buffer, size); } catch (Exception x) { return Fail(x); }
	}
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_save_exists", CallConvs = [typeof(CallConvCdecl)])]
	public static int save_exists(EngineId engine, byte* slot) { try { return Open(engine).Saves.Exists(Text(slot)) ? 1 : 0; } catch (Exception x) { return Fail(x); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_save_delete", CallConvs = [typeof(CallConvCdecl)])]
	public static int save_delete(EngineId engine, byte* slot) { try { Open(engine).Saves.Delete(Text(slot)); return 0; } catch (Exception x) { return Fail(x); } }
}
