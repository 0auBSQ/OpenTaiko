using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Newtonsoft.Json.Linq;
using OpDk;
using OpDk.Native;

namespace OpDkTests;

// the C functions, called by address as another language does
public unsafe class InterfaceTests {
	private static readonly Dictionary<string, MethodInfo> All = typeof(Exports).GetMethods()
		.Where(m => m.GetCustomAttribute<UnmanagedCallersOnlyAttribute>() != null).ToDictionary(m => m.GetCustomAttribute<UnmanagedCallersOnlyAttribute>().EntryPoint);
	private static nint At(string name) => All[name].MethodHandle.GetFunctionPointer();
	private static byte[] Z(string s) => Encoding.UTF8.GetBytes(s + "\0");

	private static string LastError() {
		var read = (delegate* unmanaged[Cdecl]<byte*, int, int>)At("opdk_last_error");
		var buffer = new byte[read(null, 0) + 1];
		fixed (byte* b = buffer) read(b, buffer.Length);
		return Encoding.UTF8.GetString(buffer, 0, buffer.Length - 1);
	}
	private static ulong Open(string folder, string assets = "") {
		ulong engine;
		fixed (byte* id = Z("test"), user = Z(folder), files = Z(assets)) {
			var info = new Info { struct_size = (uint)sizeof(Info), id = id, user_folder = user, asset_folder = files, width = 160, height = 90, frame_step = 1 / 60.0, hidden = 1, no_sound = 1, no_network = 1 };
			Assert.Equal(0, ((delegate* unmanaged[Cdecl]<Info*, ulong*, int>)At("opdk_create_offscreen"))(&info, &engine));
		}
		return engine;
	}
	private static int Call(string name, ulong a) => ((delegate* unmanaged[Cdecl]<ulong, int>)At(name))(a);
	private static void Frame(ulong e, Action draw = null) {
		double dt;
		Assert.Equal(1, ((delegate* unmanaged[Cdecl]<ulong, double*, int>)At("opdk_begin_frame"))(e, &dt));
		Assert.True(dt == 0 || Math.Abs(dt - 1 / 60.0) < 1e-6);   // 0 in the first frame
		draw?.Invoke();
		Assert.Equal(0, Call("opdk_end_frame", e));
	}

	[Fact]
	public void TheFilesForOtherLanguagesMatchTheLibrary() {
		var list = (JObject)JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "opdk_api.json")))["functions"];
		Assert.Equal(All.Keys.Order(StringComparer.Ordinal), list.Properties().Select(p => p.Name).Order(StringComparer.Ordinal));
		foreach (var (name, m) in All) {
			int count = list[name]["arguments"].Sum(a => (string)a["role"] is "buffer" or "bytes" or "numbers" ? 2 : 1);
			Assert.True(count == m.GetParameters().Length, name + ": make the files of OpDk/bindings again");
		}
	}

	// declared once, used once: C only declares
	[Theory]
	[InlineData("opdk.h", 1), InlineData("opdk.py", 2), InlineData("opdk.lua", 2), InlineData("lib.rs", 2)]
	public void EveryLanguageHasEveryFunction(string file, int least) {
		var words = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "languages", file)), @"\bopdk_\w+").GroupBy(m => m.Value).ToDictionary(g => g.Key, g => g.Count());
		// opdk_create_with takes functions of C
		Assert.Empty(All.Keys.Where(n => n != "opdk_create_with" && words.GetValueOrDefault(n) < least));
	}

	[Fact]
	public void DrawsAndGivesThePictureBack() {
		ulong e = Open(Shared.NewFolder());
		try {
			var rectangle = (delegate* unmanaged[Cdecl]<ulong, float, float, float, float, uint, int>)At("opdk_draw_rectangle");
			Frame(e);
			Assert.Equal(0, Call("opdk_capture", e));
			Frame(e, () => Assert.Equal(0, rectangle(e, 10, 20, 30, 10, 0xFF8000FF)));
			int w, h;
			var captured = (delegate* unmanaged[Cdecl]<ulong, int*, int*, byte*, int, int>)At("opdk_captured");
			int size = captured(e, &w, &h, null, 0);
			Assert.Equal(160 * 90 * 4, size);
			var rgba = new byte[size];
			fixed (byte* p = rgba) Assert.Equal(size, captured(e, &w, &h, p, size));
			int at = (25 * w + 20) * 4;
			Assert.Equal((255, 128, 0), (rgba[at], rgba[at + 1], rgba[at + 2]));
			Assert.Equal(0, rgba[(5 * w + 5) * 4]);
		} finally {
			Assert.Equal(0, Call("opdk_destroy", e));
		}
	}

	[Fact]
	public void WrongHandlesAndValuesAreErrorsWithAText() {
		ulong e = Open(Shared.NewFolder());
		try {
			ulong scene, material;
			Assert.Equal(0, ((delegate* unmanaged[Cdecl]<ulong, int, int, ulong*, int>)At("opdk_scene_create"))(e, 32, 32, &scene));
			var render = (delegate* unmanaged[Cdecl]<ulong, int>)At("opdk_scene_render");
			Assert.Equal(0, render(scene));
			var make = (delegate* unmanaged[Cdecl]<ulong, byte*, ulong*, int>)At("opdk_scene_create_material");
			fixed (byte* good = Z("{\"roughness\": 0.5}"), broken = Z("{\"roughness\": ")) {
				Assert.Equal(0, make(scene, good, &material));
				Assert.True(make(scene, broken, &material) < 0);
				Assert.NotEqual("", LastError());
				Assert.True(make(scene, good, null) < 0);
			}
			Assert.True(render(material) < 0);   // another kind of object
			Assert.True(render(0) < 0);
			Assert.True(render(scene ^ 1UL << 33) < 0);
			Assert.Equal(1, Call("opdk_exists", scene));
			Assert.Equal(0, Call("opdk_free", scene));
			Assert.Equal(0, Call("opdk_exists", scene));
			Assert.True(render(scene) < 0);
			Assert.True(Call("opdk_free", scene) < 0);
		} finally {
			Call("opdk_destroy", e);
		}
		Assert.True(Call("opdk_end_frame", e) < 0);
		// a second engine after the first
		ulong next = Open(Shared.NewFolder());
		Assert.NotEqual(e, next);
		Frame(next);
		Assert.Equal(0, Call("opdk_destroy", next));
	}

	[Fact]
	public void PartsEndWithTheirSceneAndSharedModelsWithTheirLastUser() {
		string folder = Shared.NewFolder();
		File.WriteAllText(Path.Combine(folder, "one.obj"), "v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");
		ulong e = Open(folder, folder);
		try {
			ulong scene, material, again, model, same;
			Assert.Equal(0, ((delegate* unmanaged[Cdecl]<ulong, int, int, ulong*, int>)At("opdk_scene_create"))(e, 32, 32, &scene));
			var make = (delegate* unmanaged[Cdecl]<ulong, byte*, ulong*, int>)At("opdk_scene_create_material");
			var get = (delegate* unmanaged[Cdecl]<ulong, byte*, byte*, int, int>)At("opdk_material_get");
			var load = (delegate* unmanaged[Cdecl]<ulong, byte*, byte*, ulong*, int>)At("opdk_model_load");
			var text = new byte[64];
			fixed (byte* values = Z("{\"roughness\": 0.5, \"color\": {\"1\": 1, \"2\": 0.5, \"3\": 0}}"), rough = Z("roughness"), color = Z("color"), file = Z("one.obj"), to = text) {
				Assert.True(make(scene, values, &material) == 0, LastError());
				int n = get(material, rough, to, text.Length);
				Assert.Equal("0.5", Encoding.UTF8.GetString(text, 0, n));
				n = get(material, color, to, text.Length);
				Assert.Equal("[1.0,0.5,0.0]", Encoding.UTF8.GetString(text, 0, n));
				Assert.Equal(0, make(scene, values, &again));
				Assert.Equal(0, Call("opdk_free", scene));
				Assert.Equal((0, 0), (Call("opdk_exists", material), Call("opdk_exists", again)));

				Assert.True(load(e, file, null, &model) == 0, LastError());
				Assert.Equal(0, load(e, file, null, &same));
				Assert.Equal(model, same);
				Assert.Equal((0, 1), (Call("opdk_free", model), Call("opdk_exists", model)));
				Assert.Equal((0, 0), (Call("opdk_free", model), Call("opdk_exists", model)));
			}
		} finally {
			Call("opdk_destroy", e);
		}
	}

	[Fact]
	public void FreedBodiesLeaveTheirWorld() {
		ulong e = Open(Shared.NewFolder());
		try {
			ulong world, body, car;
			Assert.Equal(0, ((delegate* unmanaged[Cdecl]<ulong, ulong*, int>)At("opdk_physics_new_world"))(e, &world));
			var bodies = (List<PhysicsBody>)typeof(PhysicsWorld).GetField("_bodies", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(Handles.Find(world));
			for (int i = 0; i < 3; i++) {
				Assert.Equal(0, ((delegate* unmanaged[Cdecl]<ulong, double, double, ulong*, int>)At("opdk_world_new_rigid"))(world, 1, 1, &body));
				Assert.Equal(0, ((delegate* unmanaged[Cdecl]<ulong, double, double, ulong*, int>)At("opdk_world_new_vehicle"))(world, 1, 1, &car));
				Assert.Equal((2, 2), (bodies.Count, Handles.PartsOf(world)));
				Assert.Equal((0, 0), (Call("opdk_free", body), Call("opdk_free", car)));
				Assert.Equal((0, 0), (bodies.Count, Handles.PartsOf(world)));
			}
		} finally {
			Call("opdk_destroy", e);
		}
	}

	[Fact]
	public void MenusTextsAndRooms() {
		string folder = Shared.NewFolder();
		Directory.CreateDirectory(Path.Combine(folder, "lang"));
		File.WriteAllText(Path.Combine(folder, "lang", "en.json"), "{ \"go\": \"Go!\" }");
		ulong e = Open(folder, folder);
		try {
			ulong made_, root, inside, button, same, rooms;
			int peer;
			var made = (delegate* unmanaged[Cdecl]<ulong, ulong*, int>)At("opdk_ui_create");
			var add = (delegate* unmanaged[Cdecl]<ulong, byte*, float, float, float, float, ulong*, int>)At("opdk_panel_add_button");
			var panel = (delegate* unmanaged[Cdecl]<ulong, byte*, float, float, float, float, ulong*, int>)At("opdk_panel_add_panel");
			var feed = (delegate* unmanaged[Cdecl]<ulong, byte*, int, int>)At("opdk_feed_key");
			var words = (delegate* unmanaged[Cdecl]<ulong, byte*, byte*, int, int>)At("opdk_text");
			var room = stackalloc byte[64];
			Assert.True(made(e, &made_) == 0, LastError());
			ulong ui = made_;
			Assert.Equal(0, ((delegate* unmanaged[Cdecl]<ulong, ulong*, int>)At("opdk_ui_get_root"))(ui, &root));
			fixed (byte* column = Z("column"), go = Z("go"), down = Z("Down"), enter = Z("Return")) {
				Assert.Equal(3, words(e, go, room, 64));
				Assert.Equal(0, panel(root, column, 0, 0, 100, 0, &inside));
				Assert.Equal(0, add(inside, room, 0, 0, 0, 0, &button));
				Frame(e, () => Call("opdk_ui_update", ui));
				foreach (nint key in new[] { (nint)down, (nint)enter }) {
					feed(e, (byte*)key, 1);
					Frame(e, () => { Assert.True(Call("opdk_ui_update", ui) == 0, LastError()); Assert.Equal(0, Call("opdk_ui_draw", ui)); });
				}
				Assert.Equal(1, Call("opdk_element_get_clicked", button));
				Assert.Equal(0, ((delegate* unmanaged[Cdecl]<ulong, int, ulong*, int>)At("opdk_panel_item"))(inside, 0, &same));
				Assert.Equal(button, same);
				Assert.Equal(0, Call("opdk_free", inside));
				Assert.Equal((0, 1), (Call("opdk_exists", button), Call("opdk_exists", root)));
				Frame(e, () => Call("opdk_ui_update", ui));
				Assert.Equal((0, 0), (Call("opdk_free", ui), Call("opdk_exists", root)));
			}
			Assert.Equal(0, ((delegate* unmanaged[Cdecl]<ulong, ulong*, int>)At("opdk_rooms_open"))(e, &rooms));
			Assert.Equal(0, ((delegate* unmanaged[Cdecl]<ulong, int*, int>)At("opdk_rooms_next_event"))(rooms, &peer));
			Assert.Equal((0, 0), (Call("opdk_rooms_connected", rooms), Call("opdk_free", rooms)));
			Assert.Equal(0, Call("opdk_has_video", e));
		} finally {
			Call("opdk_destroy", e);
		}
	}

	[Fact]
	public void AGapInAListKeepsTheLaterPlaces() {
		fixed (byte* list = Z("{\"v\": [1, null, 3]}")) {
			var v = (Options)((Options)Exports.Json(list))["v"];
			Assert.Equal((1L, null, 3L), (v[(object)1], v[(object)2], v[(object)3]));
		}
	}

	[Fact]
	public void EndsInTheMiddleOfAFrame() {
		ulong e = Open(Shared.NewFolder());
		double dt;
		Assert.Equal(1, ((delegate* unmanaged[Cdecl]<ulong, double*, int>)At("opdk_begin_frame"))(e, &dt));
		Assert.True(Call("opdk_destroy", e) == 0, LastError());
		ulong next = Open(Shared.NewFolder());
		Frame(next);
		Assert.Equal(0, Call("opdk_destroy", next));
	}

	[Fact]
	public void InputSavesAndTexts() {
		ulong e = Open(Shared.NewFolder());
		try {
			var bind = (delegate* unmanaged[Cdecl]<ulong, byte*, byte*, int>)At("opdk_bind");
			var feed = (delegate* unmanaged[Cdecl]<ulong, byte*, int, int>)At("opdk_feed_key");
			var action = (delegate* unmanaged[Cdecl]<ulong, byte*, int>)At("opdk_action");
			var write = (delegate* unmanaged[Cdecl]<ulong, byte*, byte*, int>)At("opdk_save_write");
			var read = (delegate* unmanaged[Cdecl]<ulong, byte*, byte*, int, int>)At("opdk_save_read");
			fixed (byte* jump = Z("jump"), keys = Z("key:Space pad:A"), space = Z("Space"), slot = Z("one"), text = Z("día 3"), odd = Z("nothing")) {
				Assert.Equal(0, bind(e, jump, keys));
				Frame(e);
				Assert.Equal(0, feed(e, space, 1));
				Frame(e);
				Assert.Equal(3, action(e, jump));
				Frame(e);
				Assert.Equal(1, action(e, jump));
				Assert.Equal(0, feed(e, space, 0));
				Frame(e);
				Assert.Equal(4, action(e, jump));
				Assert.True(action(e, odd) < 0);
				Assert.Contains("nothing", LastError());

				Assert.Equal(0, write(e, slot, text));
				var small = stackalloc byte[3];
				small[0] = 7;
				Assert.Equal(6, read(e, slot, small, 3));   // too small: the length and an empty text
				Assert.Equal(0, small[0]);
				var room = stackalloc byte[7];
				Assert.Equal(6, read(e, slot, room, 7));
				Assert.Equal("día 3", Encoding.UTF8.GetString(room, 6));
			}
		} finally {
			Call("opdk_destroy", e);
		}
	}
}
