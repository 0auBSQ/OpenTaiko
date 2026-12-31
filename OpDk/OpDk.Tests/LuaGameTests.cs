using OpDk;

namespace OpDkTests;

// Lua games outside OpenTaiko
public class LuaGameTests {
	private static string Make(string script, params (string file, string text)[] more) {
		string folder = Shared.NewFolder();
		foreach (var (file, text) in more.Append(("main.lua", script)).Append(("opdk.json", """{ "id": "test", "version": "2.5", "width": 160, "height": 90 }"""))) {
			Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, file)));
			File.WriteAllText(Path.Combine(folder, file), text);
		}
		return folder;
	}

	private static void Play(string folder, Action<Engine> then, string user = null, bool reload = false) {
		using var game = new LuaGame(GameProject.Read(folder)) { ReloadOnSave = reload };
		using var e = Shared.Open(user: user, assets: folder, log: new());
		e.Scenes.Push(game.First());
		for (int i = 0; i < 4; i++) e.Frame();
		then(e);
	}
	private static string Saved(Engine e, string file) => Path.Combine(e.UserFolder, "files", file) is var path && File.Exists(path) ? File.ReadAllText(path) : null;

	[Fact]
	public void RunsTheFunctionsInTheirOrder() => Play(Make("""
		local calls, steps, frames = {}, 0, 0
		function onStart() calls[#calls + 1] = "start" end
		function activate() calls[#calls + 1] = "activate" end
		function fixedUpdate(dt) steps = steps + dt * 60 end
		function update(ts)
			frames = frames + 1
			if frames == 30 then
				STORAGE:WriteText("out/calls.txt", table.concat(calls, " ") .. " " .. math.floor(steps + 0.5))
			end
		end
		function draw() DRAW:Rect(0, 0, 160, 90, 255, 0, 0) end
		"""), e => {
		for (int i = 0; i < 40; i++) e.Frame();
		Assert.Null(e.Failure);
		Assert.Equal((255, 0, 0), e.Picture(null)(80, 45));
		string[] said = Saved(e, "out/calls.txt").Split(' ');
		Assert.Equal("start activate", string.Join(' ', said[..2]));
		Assert.InRange(int.Parse(said[2]), 28, 30);
	});

	[Fact]
	public void KnowsTheEngineButNotOpenTaiko() => Play(Make("""
		function activate()
			local out = {}
			for _, n in ipairs({ "TEXTURE", "SOUND", "TEXT", "SCENE3D", "PHYSICS", "INPUT", "STORAGE", "LANG", "SETTINGS", "SAVES", "GAME", "DRAW", "SHARED", "ROACTIVITY",
				"CONFIG", "THEME", "NAMEPLATE", "CHARACTER", "SONGMOUNT", "GetSaveFile", "RequestSongList", "NET", "SQL", "io" }) do
				out[#out + 1] = _G[n] == nil and "-" or "+"
			end
			local util = EASE:At("linear", 1) == 1 and {}
			STORAGE:WriteText("names.txt", table.concat(out) .. type(util) .. info.gameVersion .. tostring(info.standalone))
		end
		"""), e => {
		Assert.Null(e.Failure);
		Assert.Equal("++++++++++++++----------table2.5true", Saved(e, "names.txt"));
	});

	[Fact]
	public void KeysOfATableAreExact() {
		using var lua = new NLua.Lua();
		LuaValues.Install();
		var t = Table.Of(lua.DoString("return { ['a/b.glb'] = 512, a = { b = 1 }, ['a.b'] = false, 7 }")[0]);
		Assert.Equal(512L, t["a/b.glb"]);
		Assert.Equal(false, t["a.b"]);
		Assert.Equal(7L, t[1]);
		Assert.Equal(1L, ((Table)t["a"])["b"]);
		Assert.Null(t["a.c"]);
	}

	[Fact]
	public void MissingPixelsAreIgnored() => Play(Make("""
		local done
		function update()
			if done then return end
			done = true
			local s = SCENE3D:CreateScene(16, 16)
			s:RegisterTexture(1, nil, 2, 2); s:SetSpriteRGBA(1, nil, 2, 2)
			STORAGE:WriteText("out.txt", tostring(pcall(function() s:SetSpriteRGBA(1, 5, 2, 2) end)))
			s:Dispose()
		end
		"""), e => {
		Assert.Null(e.Failure);
		Assert.Equal("false", Saved(e, "out.txt"));
	});

	[Fact]
	public void ActivitiesOfTheGame() => Play(Make("""
		function activate()
			ROACTIVITY:GetROActivity("menu"):Activate("a")
			ACTIVITY:GetActivity("pad"):Activate("b")
			STORAGE:WriteText("out.txt", SHARED:GetSharedString("menu") .. SHARED:GetSharedString("pad") .. tostring(ROACTIVITY:GetROActivity("none")))
		end
		""", ("Modules/ROActivities/menu/Script.lua", "local n\nfunction onStart() n = 'ready ' end\nfunction activate(x) SHARED:SetSharedString('menu', n .. x) end"),
		("Modules/Activities/pad/Script.lua", "function activate(x) SHARED:SetSharedString('pad', x) end")), e => {
		Assert.Null(e.Failure);
		Assert.Equal("ready abnil", Saved(e, "out.txt"));
	});

	[Fact]
	public void ModulesEndWithTheGameAndTheirErrorsShow() {
		string user = Shared.NewFolder();
		string folder = Make("", ("Modules/Activities/pad/Script.lua", "function onDestroy() STORAGE:WriteText('end.txt', 'saved') end"));
		Play(folder, e => Assert.Null(e.Failure), user);
		Assert.Single(Directory.GetFiles(user, "end.txt", SearchOption.AllDirectories));
		Play(Make("", ("Modules/Activities/pad/Script.lua", "function onStart() error('of the pad') end")), e => Assert.Contains("of the pad", e.Failure?.Message));
	}

	[Fact]
	public void OneGameRunsTwice() {
		string folder = Make("function activate() STORAGE:WriteText('has.txt', tostring(ACTIVITY:GetActivity('pad') ~= nil)) end", ("Modules/Activities/pad/Script.lua", ""));
		using var game = new LuaGame(GameProject.Read(folder));
		for (int run = 0; run < 2; run++) {
			using var e = Shared.Open(assets: folder);
			e.Scenes.Push(game.First());
			for (int i = 0; i < 4; i++) e.Frame();
			Assert.Equal("true", Saved(e, "has.txt"));
		}
	}

	[Fact]
	public void AMistakeInTheKeysCanBeMended() {
		string folder = Make("function activate() STORAGE:WriteText('ok.txt', 'ok') end", ("input.json", """{ "Jump": ["key:Spce"] }"""));
		Play(folder, e => {
			Assert.NotNull(e.Failure);
			File.WriteAllText(Path.Combine(folder, "input.json"), """{ "Jump": ["key:Space"] }""");
			for (int i = 0; i < 300 && Saved(e, "ok.txt") == null; i++) { Thread.Sleep(10); e.Frame(); }
			Assert.Null(e.Failure);
			Assert.Equal("ok", Saved(e, "ok.txt"));
		}, reload: true);
	}

	[Fact]
	public void TheScreenCameraMovesThePicture() => Play(Make("""
		function activate() GLOBALCAMERA:SetOffset(640, 0); GLOBALCAMERA:Update(0) end
		function draw() DRAW:Rect(0, 0, 80, 90, 255, 0, 0) end
		"""), e => {
		var at = e.Picture(null);
		Assert.Null(e.Failure);
		Assert.Equal(((0, 0, 0), (255, 0, 0)), (at(20, 45), at(60, 45)));
	});

	[Fact]
	public void AScriptThatFailsAtItsStartIsFreed() {
		int before = CLuaScript.listScripts.Count;
		string folder = Make("error('early')");
		Play(folder + Path.DirectorySeparatorChar, e => Assert.Contains("early", e.Failure?.Message));
		Assert.Equal(before, CLuaScript.listScripts.Count);
	}

	[Fact]
	public void SqlOutsideOpenTaiko() {
		using var e = Shared.Open();
		var sql = new SqlDatabases(Shared.NewFolder(), true);
		var db = sql.OpenSQLDatabase("x.db");
		db.Query("CREATE TABLE t (n INTEGER)");
		db.Query("INSERT INTO t VALUES (42)");
		Assert.Contains("42", Newtonsoft.Json.JsonConvert.SerializeObject(db.Query("SELECT n FROM t")));
	}

	[Fact]
	public void KeepsWhatThePlayerWritesOutsideTheGame() {
		string user = Shared.NewFolder(), folder = Make("""
			function activate()
				local before = STORAGE:ReadText("notes.txt")
				STORAGE:WriteText("notes.txt", "mine")
				SETTINGS:Set("speed", (SETTINGS:Get("speed", 1)) * 2)
				STORAGE:WriteText("seen.txt", before .. " " .. SETTINGS:Get("speed", 1) .. " " .. SETTINGS:Get("name", "none")
					.. " " .. tostring(STORAGE:WriteText("../../out.txt", "x")) .. " " .. tostring(STORAGE:ReadText("../opdk.json")) .. " " .. INPUT:GetAxis("go"))
			end
			""", ("notes.txt", "game"), ("input.json", """{ "go": ["key:Right"] }"""));
		Play(folder, e => Assert.Equal("game 2.0 none false nil 0.0", Saved(e, "seen.txt")), user);
		Play(folder, e => Assert.Equal("mine 4.0 none false nil 0.0", Saved(e, "seen.txt")), user);
		Assert.Equal("game", File.ReadAllText(Path.Combine(folder, "notes.txt")));
	}

	[Fact]
	public void ExitOpensAStageOfTheGameOrEndsIt() => Play(Make("""
		local n = 0
		function update() n = n + 1; if n == 3 then return Exit("stage", SHARED:GetSharedString("been") == "yes" and "nowhere" or "two") end end
		""", ("Modules/Stages/two/Script.lua", """
		function activate() SHARED:SetSharedString("been", "yes"); STORAGE:WriteText("two.txt", "here") end
		function update() return Exit("title") end
		""")), e => {
		int left = 100;
		while (left-- > 0 && e.BeginFrame()) e.EndFrame();
		Assert.True(left > 0);   // it ended by itself
		Assert.Equal("here", Saved(e, "Modules/Stages/two/two.txt"));
	});

	[Fact]
	public void ShowsAnErrorAndStartsAgainWhenTheFileIsMended() {
		string folder = Make("function update() local x = nil + 1 end");
		Play(folder, e => {
			Assert.Contains("main.lua\"]:1", e.Failure?.Message);
			File.WriteAllText(Path.Combine(folder, "main.lua"), "function activate() STORAGE:WriteText(\"ok.txt\", \"ok\") end");
			for (int i = 0; i < 300 && Saved(e, "ok.txt") == null; i++) { Thread.Sleep(10); e.Frame(); }
			Assert.Null(e.Failure);
			Assert.Equal("ok", Saved(e, "ok.txt"));
		}, reload: true);
	}

	[Fact]
	public void TextsFollowTheLanguage() => Play(Make("""
		function reloadLanguage(id) STORAGE:WriteText("again.txt", id .. LANG:GetString("hi", "Ko")) end
		function activate()
			LANG:ChangeLanguage("en")
			local was = LANG:GetString("hi", "Ko") .. LANG:GetString("only") .. LANG:GetString("none")
			LANG:ChangeLanguage("fr")
			STORAGE:WriteText("texts.txt", was .. LANG:GetString("hi", "Ko") .. LANG:GetString("only"))
		end
		""", ("lang/en.json", """{ "hi": "Hi {0}.", "only": "Only." }"""), ("lang/fr.json", """{ "hi": "Salut {0}." }""")), e => {
		Assert.Null(e.Failure);
		Assert.Equal("Hi Ko.Only.noneSalut Ko.Only.", Saved(e, "texts.txt"));
		Assert.Equal("frSalut Ko.", Saved(e, "again.txt"));
	});

	[Theory]
	[InlineData("""{ "id": "a b/c" }""", "a b/c")]
	[InlineData("""{ "id": "a", "addons": ["sund"] }""", "sund")]
	[InlineData("""{ "id": "a", "start": "../main.lua" }""", "outside")]
	[InlineData("""{ "id": "a", "width": "wide" }""", "width")]
	[InlineData("""{ "id": """, "opdk.json")]
	public void SaysWhatIsWrongInTheProjectFile(string json, string said) {
		string folder = Make("");
		File.WriteAllText(Path.Combine(folder, "opdk.json"), json);
		Assert.Contains(said, Assert.ThrowsAny<Exception>(() => GameProject.Read(folder)).Message);
	}
}
