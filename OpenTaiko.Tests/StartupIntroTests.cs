using System;
using System.IO;
using NLua;
using Xunit;

namespace OpenTaikoTests;

public class StartupIntroTests {
	[Theory]
	[InlineData("full", false, 1, 1, false)]
	[InlineData("none", false, 0, 0, true)]
	[InlineData("none", true, 0, 0, false)]
	[InlineData("short", false, 1, 1, false)]   // saved before Short was dropped: the intro plays, as with Full
	[InlineData(null, false, 1, 1, false)]   // the setting cannot be read: the intro plays
	public void IntroSettingPreservesFirstRunSetup(string? setting, bool firstRun, int expectedCreated, int expectedStarted, bool expectedExit) {
		string script = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko", "System", "Open-World Memories", "Modules", "Stages", "_boot", "Script.lua"));
		using var lua = new Lua();
		lua["bootPath"] = script;
		lua["skipSetting"] = setting;
		lua["firstRun"] = firstRun;
		lua.DoString("""
			local dummy = {}
			setmetatable(dummy, { __index = function(_, key) if type(key) ~= "number" then return dummy end end })
			package.preload["Core.Config"] = function() return { load = function() return dummy end, color = function() return {} end } end
			local action = nil
			package.preload["NavInput"] = function()
			    return { upOrPadLeft = function() return false end, downOrPadRight = function() return action == "down" end,
			        decide = function() return action == "decide" end, cancel = function() return false end }
			end
			local texture = { SetColor = function() end, SetOpacity = function() end, DrawAtAnchor = function() prompts = prompts + 1 end }
			TEXTURE = { CreateTexture = function() return texture end }
			TEXT = { Create = function() return { GetText = function() return texture end } end }
			THEME = { GetSkinString = function() return "Press Enter" end, GetThemeSetting = function() return skipSetting or error("no setting") end }
			LANG = {
			    GetLanguageId = function() return "en" end,
			    ChangeLanguage = function() end,
			    GetString = function() return "Language" end,
			    GetAvailableLanguages = function()
			        local iterator = { Current = { Key = "en", Value = "English" }, count = 0 }
			        function iterator:MoveNext() self.count = self.count + 1; return self.count == 1 end
			        return { GetEnumerator = function() return iterator end }
			    end,
			}
			created, started, prompts = 0, 0, 0
			VIDEO = { CreateVideo = function()
			    created = created + 1
			    return { Start = function() started = started + 1 end, IsFinished = function() return false end, Duration = 0,
			        Texture = { Draw = function() end } }
			end }
			local sound = { Play = function() end, Stop = function() end, SetLoop = function() end }
			SHARED = setmetatable({ GetSharedSound = function() return sound end }, { __index = function() return function() end end })
			SOUND = { CreateBGM = function() return sound end }
			COUNTER = { CreateCounter = function() return { Tick = function() end, Start = function() end, SetBounce = function() end } end }
			CONFIG = { ConfigIsNew = firstRun }
			DATABASE = { OpenGlobalDatabase = function()
			    return { Read = function() return firstRun and "true" or "false" end, Write = function() end }
			end }
			Exit = function(stage) return stage end
			dofile(bootPath)
			onStart()
			activate()
			exitStage = update()
			if not firstRun then draw() end
			if firstRun then
			    action = "decide"; update()
			    action = "down"; for index = 1, 4 do update() end
			    action = "decide"; update()
			    action = nil; afterSetup = update()
			end
			""");
		Assert.Equal(expectedCreated, Convert.ToInt32(lua["created"]));
		Assert.Equal(expectedStarted, Convert.ToInt32(lua["started"]));
		Assert.Equal(expectedExit ? "title" : null, lua["exitStage"]);
		if (!firstRun) Assert.Equal(expectedExit ? 0 : 1, Convert.ToInt32(lua["prompts"]));   // "Press Enter" only over the intro
		if (firstRun) Assert.Equal("title", lua["afterSetup"]);
	}
}
