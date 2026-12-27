using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using NLua;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// Bake, its job and LoadBake from Lua, with a job that traces nothing
	public sealed class BakeArgumentTests : IDisposable {
		private readonly string _dir = Directory.CreateTempSubdirectory("bake-args-").FullName;
		private readonly Lua _lua = new();
		private readonly Lua3DScene _s = new();
		private BakeSettings? _set; private FakeBake? _work; private string? _error;
		public BakeArgumentTests() {
			_s._dir = _dir;
			_s._bakeWork = (s, set) => _work = new FakeBake(s, _set = set, 4, _error);
			_lua["s"] = _s;
			Do("function wall(x) local id = s:NewObject(); s:ObjAddQuadTex(id, x, 0, 2, x, 1, 2, x + 1, 1, 2, x + 1, 0, 2, 1, 1, 1, 1); return id end; a = wall(0); b = wall(1)");
		}
		public void Dispose() { _s.Dispose(); _lua.Dispose(); for (int i = 0; ; i++) try { Directory.Delete(_dir, true); return; } catch (IOException) when (i < 20) { Thread.Sleep(20); } }

		private object[] Do(string code) => _lua.DoString(code);
		private T Get<T>(string value) => (T)_lua.DoString("return " + value)[0];
		private string Fails(string code) { var e = Assert.ThrowsAny<Exception>(() => Do(code)); while (e.InnerException != null) e = e.InnerException; return e.Message; }

		private sealed class Lines : TraceListener {
			internal readonly List<string> Text = new();
			internal Lines() => Trace.Listeners.Add(this);
			public override void Write(string? m) { }
			public override void WriteLine(string? m) { }
			public override void TraceEvent(TraceEventCache? c, string s, TraceEventType type, int id, string? m) { lock (Text) Text.Add($"{type}: {m}"); }
			internal bool Has(string part) { lock (Text) return Text.Exists(t => t.Contains(part)); }
			protected override void Dispose(bool on) { Trace.Listeners.Remove(this); base.Dispose(on); }
		}

		// ── options ──
		[Fact]
		public void ValuesArrive() {
			Do("""
				s:Bake{ kind = {'lightmap', 'probes'}, objects = {b, a}, probes = { {min = {0, 0, 0}, max = {8, 3, 6}, spacing = 2}, {min = {8, 0, 0}, max = {12, 3, 6}} },
					texelsPerUnit = 8.5, maxSize = 512, samples = 300, bounces = 2, room = {0, 0, 0, 8, 3, 6}, glow = 0 }
				""");
			Assert.Equal((true, true, 8.5, 512, 512, 2, 0.0), (_set!.Lightmap, _set.Probes, _set.TexelsPerUnit, _set.MaxSize, _set.Samples, _set.Bounces, _set.Glow));
			Assert.Equal(new[] { Convert.ToInt32(_lua["b"]), Convert.ToInt32(_lua["a"]) }, _set.Objects);
			Assert.Equal(new[] { new ProbeAsk(Vector3.Zero, new(8, 3, 6), 2), new ProbeAsk(new(8, 0, 0), new(12, 3, 6), 1) }, _set.Boxes);
			Assert.Equal(new double[] { 0, 0, 0, 8, 3, 6 }, _set.Room);
			Do("s:Bake{}");
			Assert.Equal((true, false, 16.0, 1024, 512, 3, 1.0), (_set.Lightmap, _set.Probes, _set.TexelsPerUnit, _set.MaxSize, _set.Samples, _set.Bounces, _set.Glow));
			Assert.True(_set.Objects == null && _set.Room == null && _set.Boxes.Length == 0);
			Do("s:Bake{ probes = { {min = {0, 0, 0}, max = {1, 1, 1}} } }");
			Assert.True(_set.Lightmap && _set.Probes);
			Do("s:Bake{ kind = 'probes', probes = { {min = {0, 0, 0}, max = {1, 1, 1}} } }");
			Assert.True(!_set.Lightmap && _set.Probes);
			Do("s:Bake(nil)");
		}

		[Fact]
		public void LongListsArriveWhole() {
			Do("local l = {} for i = 1, 200 do l[i] = wall(i * 2) end; s:Bake{ objects = l }; first, last = l[1], l[200]");
			Assert.Equal(200, _set!.Objects!.Length);
			Assert.Equal((Convert.ToInt32(_lua["first"]), Convert.ToInt32(_lua["last"])), (_set.Objects[0], _set.Objects[^1]));
		}

		[Theory]
		[InlineData("5", "a table of options")]
		[InlineData("'x'", "a table of options")]
		[InlineData("{1, 2}", "a table of options")]
		[InlineData("{sample = 4}", "unknown key 'sample'. Did you mean 'samples'?")]
		[InlineData("{1, samples = 64}", "a list has the name 'samples'")]
		[InlineData("{texelsPerUnit = 0}", "'texelsPerUnit' must be a number from 1 to 64")]
		[InlineData("{texelsPerUnit = 0/0}", "'texelsPerUnit'")]
		[InlineData("{maxSize = 255}", "'maxSize' must be a whole number from 256 to 2048")]
		[InlineData("{maxSize = 4096}", "'maxSize'")]
		[InlineData("{samples = 8}", "'samples' must be a whole number from 16 to 4096")]
		[InlineData("{samples = 'many'}", "'samples'")]
		[InlineData("{bounces = 1.5}", "'bounces' must be a whole number from 0 to 7")]
		[InlineData("{bounces = 8}", "'bounces'")]
		[InlineData("{glow = -1}", "'glow' must be a number from 0 to 100")]
		[InlineData("{kind = 'reflection'}", "'kind' must be 'lightmap', 'probes'")]
		[InlineData("{kind = {'lightmap', 1}}", "'kind'")]
		[InlineData("{kind = {}}", "'kind'")]
		[InlineData("{kind = 'probes'}", "needs 'probes', a list of boxes")]
		[InlineData("{objects = {}}", "'objects' is empty")]
		[InlineData("{objects = a}", "'objects' must be a list")]
		[InlineData("{objects = {a, 977}}", "'objects[2]': no object 977")]
		[InlineData("{objects = {a + .5}}", "no object")]
		[InlineData("{objects = {'wall'}}", "'objects[1]' must be an object id")]
		[InlineData("{objects = {[1] = a, [3] = b}}", "a list has a gap")]
		[InlineData("{room = {0, 0, 0, 1, 1}}", "'room' must be 6 numbers")]
		[InlineData("{room = {0, 0, 0, 1, -1, 1}}", "the lower corner first")]
		[InlineData("{probes = 1}", "'probes' must be a list")]
		[InlineData("{probes = {min = {0, 0, 0}, max = {1, 1, 1}}}", "'probes' must be a list")]
		[InlineData("{probes = {5}}", "'probes[1]' must be a table")]
		[InlineData("{probes = {{min = {0, 0, 0}}}}", "'probes[1].max' must be 3 numbers")]
		[InlineData("{probes = {{min = {0, 0, 0}, max = {1, 1}}}}", "'probes[1].max' must be 3 numbers")]
		[InlineData("{probes = {{min = {0, 0, 0}, max = {1, 0, 1}}}}", "'probes[1].max' must be above min")]
		[InlineData("{probes = {{min = {0, 0, 0}, max = {1, 1, 1}, spacing = 0}}}", "'probes[1].spacing' must be a number above 0")]
		[InlineData("{probes = {{min = {0, 0, 0}, max = {1, 1, 1}, step = 1}}}", "unknown key 'probes[1].step'")]
		[InlineData("{probes = {{min = {0, 0, 0}, max = {100, 100, 100}, spacing = .1}}}", "at most 262144")]
		public void WrongValuesAreNamed(string options, string text) {
			string error = Fails($"s:Bake({options})");
			Assert.StartsWith("Bake: ", error);
			Assert.Contains(text, error);
			Assert.Null(_set);   // nothing started
		}

		// ── job ──
		[Fact]
		public void JobRunsAndSaves() {
			Do("j = s:Bake{}");
			var seen = new List<double> { Get<double>("j:Progress()") };
			Assert.Equal("tracing", Get<string>("j:Status()"));
			Assert.False(Get<bool>("j:Save('bake/room')"));
			Assert.False(File.Exists(Path.Combine(_dir, "bake", "room.bake")));
			for (int i = 0; i < 3; i++) { Assert.False(Get<bool>("j:Step(8)")); seen.Add(Get<double>("j:Progress()")); }
			Assert.True(Get<bool>("j:Step(8)")); seen.Add(Get<double>("j:Progress()"));
			Assert.Equal(seen.Order(), seen); Assert.Equal(1.0, seen[^1]);
			Assert.Equal("done", Get<string>("j:Status()"));
			using (var lines = new Lines()) {
				Assert.True(Get<bool>("j:Save('bake/room')"));
				Assert.True(lines.Has(Path.Combine(_dir, "bake", "room.bake")));
			}
			Assert.True(Get<bool>("j:Step(8)"));
			Assert.Equal(new[] { "room.bake" }, Directory.GetFiles(Path.Combine(_dir, "bake")).Select(Path.GetFileName));
			Assert.Equal("", BakeHash.Changed(BakeFile.ReadHead(Path.Combine(_dir, "bake", "room.bake"), out _)!.Inputs, BakeHash.Inputs(_s, new())));
			Do("j:Dispose(); j:Dispose()");
			Assert.True(_work!.Disposed);
			Assert.False(Get<bool>("j:Save('bake/room')"));
			Assert.Equal("disposed", Get<string>("j:Status()"));
		}

		[Fact]
		public void ErrorsEndTheJobNotTheStage() {
			_error = "no rays today";
			using var lines = new Lines();
			Do("j = s:Bake{}");
			Assert.False(Get<bool>("j:Step(8)"));
			Assert.True(Get<bool>("j:Step(8)"));
			Assert.Equal("no rays today", Get<string>("j:Status()"));
			Assert.True(_work!.Disposed && lines.Has("no rays today"));
			Assert.False(Get<bool>("j:Save('x')"));
			Assert.InRange(Get<double>("j:Progress()"), 0, .99);
			// it cannot even start
			_s._bakeWork = (_, _) => throw new InvalidOperationException("no start");
			Do("j = s:Bake{}");
			Assert.Equal("no start", Get<string>("j:Status()"));
			Assert.True(Get<bool>("j:Step(8)"));
		}

		[Fact]
		public void DisposeInTheMiddle() {
			Do("j = s:Bake{}; j:Step(1); j:Dispose()");
			Assert.True(_work!.Disposed);
			Assert.True(Get<bool>("j:Step(1)"));
			var s = new Lua3DScene { _dir = _dir }; FakeBake? work = null;
			s._bakeWork = (x, set) => work = new FakeBake(x, set);
			var job = s.Bake(null)!; job.Step(1);
			s.Dispose();
			Assert.True(work!.Disposed);
			Assert.False(job.Save("x"));
			Assert.Null(s.Bake(null)); Assert.Null(s.LoadBake("x"));
			job.Dispose();
		}

		[Theory, InlineData("../x"), InlineData("C:/x"), InlineData(""), InlineData("bake/"), InlineData("a/../../x"), InlineData("Script.lua")]
		public void PathsStayInTheStage(string path) {
			Do("j = s:Bake{}; for i = 1, 4 do j:Step(1) end");
			if (path == "C:/x" && !OperatingSystem.IsWindows()) return;
			Assert.Contains($"\"{path}\"", Fails($"j:Save('{path}')"));
			Assert.Contains($"\"{path}\"", Fails($"s:LoadBake('{path}')"));
		}

		[Fact]
		public void ReadOnlyModulesDoNotSave() {
			Do("j = s:Bake{}; for i = 1, 4 do j:Step(1) end");
			var running = typeof(CLuaScript).GetField("_running", BindingFlags.NonPublic | BindingFlags.Static)!;
			running.SetValue(null, RuntimeHelpers.GetUninitializedObject(typeof(CLuaROActivityScript)));
			try { Assert.False(Get<bool>("j:Save('room')")); } finally { running.SetValue(null, null); }
			Assert.False(File.Exists(Path.Combine(_dir, "room.bake")));
			Assert.True(Get<bool>("j:Save('room')"));
		}

		// ── files ──
		private void Save(string name, string options = "{}") => Do($"local j = s:Bake({options}); for i = 1, 4 do j:Step(1) end; assert(j:Save('{name}')); j:Dispose()");
		private void Wait(string bake = "k") { for (int i = 0; i < 500 && Get<string>(bake + ":State()") == "loading"; i++) Thread.Sleep(10); }

		[Fact]
		public void FilesAreLoadedAndLeft() {
			Save("room");
			using var lines = new Lines();
			Do("s:SetLighting(true); k = s:LoadBake('room')");
			Wait();
			Assert.Equal("ready", Get<string>("k:State()"));   // the CPU renderer draws none
			Assert.False(lines.Has("objects found") || lines.Has("SetLighting"));
			var loaded = _s._bakes.Single();
			Assert.Equal(2, loaded.Rows.Count);
			Assert.Equal(8 * 8 * 4, loaded.Data.Images[0].Bytes!.Length);
			Assert.Equal("", Get<string>("k:Check()")); Assert.Equal("", Get<string>("k:Check{}"));
			Assert.Equal("settings", Get<string>("k:Check{samples = 1024}"));
			Assert.Contains("unknown key", Fails("k:Check{nope = 1}"));
			Do("s:ObjSetTint(a, 1, 0, 0)");
			Assert.Equal("materials", Get<string>("k:Check()"));

			// the memory report has its keys only while a bake is there
			string report = _s.GetMemoryReport();
			Assert.Contains($" bakeN=1 bakeBytes={8 * 8 * 4 + 2 * 16} bakeGpuBytes=0 ", report);
			_s.SetResidencyOptions(true, false, false, false, false); _s.SetMemoryGroup("mine", Path.GetFileName(_dir));
			Assert.Contains($" mineBakeBytes={8 * 8 * 4 + 2 * 16} ", _s.GetMemoryReport() + " ");
			Assert.Contains("room.bake", _s.GetResidencyReport(3));
			Do("k:Dispose(); k:Dispose()");
			Assert.Empty(_s._bakes); Assert.Null(loaded.Reread);
			Assert.Equal(("failed", ""), (Get<string>("k:State()"), Get<string>("k:Check()")));
			Assert.DoesNotContain("ake", _s.GetMemoryReport());
		}

		[Fact]
		public void MissingAndBrokenFilesGiveNil() {
			using var lines = new Lines();
			Assert.Null(Do("return s:LoadBake('nowhere')")[0]);
			Assert.True(lines.Has("LoadBake nowhere: not found"));
			File.WriteAllText(Path.Combine(_dir, "bad.bake"), "no light in here at all");
			Assert.Null(Do("return s:LoadBake('bad')")[0]);
			Assert.True(lines.Has("not a bake file"));
			// a good head, broken pixels
			Save("room");
			var bytes = File.ReadAllBytes(Path.Combine(_dir, "room.bake")); bytes[^1] ^= 1;
			File.WriteAllBytes(Path.Combine(_dir, "room.bake"), bytes);
			Do("k = s:LoadBake('room')"); Wait();
			Assert.Equal("failed", Get<string>("k:State()"));
			Assert.True(lines.Has("SetLighting is off"));
			Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
		}

		[Fact]
		public void TheSameFileIsOnlyMatchedAgain() {
			Save("room");
			Do("k = s:LoadBake('room')"); Wait();
			var first = _s._bakes.Single();
			using (var lines = new Lines()) {
				Do("s:DeleteObject(b); again = s:LoadBake('room.bake')");
				Assert.True(lines.Has("1 of 2 objects found"));
			}
			Assert.True(Get<bool>("rawequal(k, again) or k == again"));
			Assert.Same(first, _s._bakes.Single());
			Assert.Single(first.Rows);
			Do("b = wall(1); s:LoadBake('room')");
			Assert.Equal(2, first.Rows.Count);
			// a new file under the name takes its place
			Save("room", "{samples = 64}");
			Do("again = s:LoadBake('room')"); Wait("again");
			Assert.NotSame(first, _s._bakes.Single());
			Assert.Equal(("failed", "ready"), (Get<string>("k:State()"), Get<string>("again:State()")));
			// two files stay side by side
			Save("other"); Do("o = s:LoadBake('other')"); Wait("o");
			Assert.Equal(2, _s._bakes.Count);
		}

		[Fact]
		public void PixelsAreReadAgain() {
			Save("room");
			Do("k = s:LoadBake('room')"); Wait();
			var bake = _s._bakes.Single();
			bake.Data.Images[0].Bytes = null;
			bake.Stage = BakeStage.Ready;
			bake.Reread!(); bake.Reread!();
			Assert.Equal("loading", bake.Stage == BakeStage.Reading ? Get<string>("k:State()") : "loading");
			Wait();
			Assert.Equal((BakeStage.Read, 256), (bake.Stage, bake.Data.Images[0].Bytes!.Length));
			File.Delete(Path.Combine(_dir, "room.bake"));
			bake.Reread!(); Wait();
			Assert.Equal("failed", Get<string>("k:State()"));
		}

		[Fact]
		public void WarmTakesABake() {
			Save("room");
			Do("k = s:LoadBake('room'); s:Warm{ {bake = k} }");
			for (int i = 0; i < 500 && _s.WarmProgress() < 1; i++) Thread.Sleep(10);
			Assert.Equal((1.0, "ready"), (_s.WarmProgress(), Get<string>("k:State()")));
			Assert.Contains("a bake of this scene", Fails("s:Warm{ {bake = a} }"));
			Do("k:Dispose()");
			Assert.Contains("a bake of this scene", Fails("s:Warm{ {bake = k} }"));
		}
	}
}
