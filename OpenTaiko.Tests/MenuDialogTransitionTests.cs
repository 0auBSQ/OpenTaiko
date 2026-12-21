using System;
using System.IO;
using System.Text.Json;
using NLua;
using Xunit;

namespace OpenTaikoTests;

public class MenuDialogTransitionTests {
	private static object ToLua(Lua lua, JsonElement element) {
		if (element.ValueKind is JsonValueKind.Object or JsonValueKind.Array) {
			var table = (LuaTable)lua.DoString("return {} ")[0];
			if (element.ValueKind == JsonValueKind.Object) {
				foreach (var property in element.EnumerateObject()) table[property.Name] = ToLua(lua, property.Value);
			} else {
				int index = 1;
				foreach (var item in element.EnumerateArray()) table[index++] = ToLua(lua, item);
			}
			return table;
		}
		return element.ValueKind switch {
			JsonValueKind.String => element.GetString()!,
			JsonValueKind.Number => element.GetDouble(),
			JsonValueKind.True => true,
			JsonValueKind.False => false,
			_ => null!,
		};
	}

	[Theory]
	[InlineData("mod_select_dialog", "0", false, false)]
	[InlineData("mod_select_dialog", "1", true, false)]
	[InlineData("mod_select_dialog", "1", true, true)]
	[InlineData("mod_select_dialog", "0", false, true)]
	[InlineData("customize_dialog", "0", false, false)]
	[InlineData("customize_dialog", "1", true, false)]
	[InlineData("customize_dialog", "1", true, true)]
	[InlineData("customize_dialog", "0", false, true)]
	public void DialogActivationAndExitRespectTransitionSetting(string dialog, string setting, bool skip, bool confirm) {
		string folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko", "System", "Open-World Memories", "Modules", "Activities", dialog));
		using var lua = new Lua();
		foreach (string name in new[] { "layout", "animation" }) {
			using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "Config", name + ".json")));
			lua[name] = ToLua(lua, json.RootElement);
		}
		lua["scriptPath"] = Path.Combine(folder, "Script.lua");
		lua["setting"] = setting;
		lua["skip"] = skip;
		lua["confirm"] = confirm;
		lua["isModDialog"] = dialog == "mod_select_dialog";
		lua["keyRepeatPath"] = Path.Combine(AppContext.BaseDirectory, "System", "Open-World Memories", "Modules", "Lib", "KeyRepeat.lua").Replace('\\', '/');
		var result = lua.DoString("""
			package.preload["KeyRepeat"] = function() fps = fps or { deltaTime = 0 }; return dofile(keyRepeatPath) end   -- the key repeat of #1003
			local nav = setmetatable({ cancel = function() return not confirm end, decide = function() return confirm end },
			    { __index = function() return function() return false end end })
			package.loaded['NavInput'] = { p = { nav } }
			package.loaded['Core.Config'] = { load = function(file)
			    return file == 'Config/layout.json' and layout or animation
			end }
			THEME = { GetThemeSetting = function() return setting end }
			local sound = { Play = function() end }
			SHARED = { GetSharedSound = function() return sound end }
			GetSaveFile = function() return { Name = '' } end
			local closed = 0
			local saved = 0
			DEACTIVATE = function() closed = closed + 1 end
			dofile(scriptPath)
			local function setUpvalue(func, wanted, value)
			    for index = 1, math.huge do
			        local name = debug.getupvalue(func, index)
			        assert(name, 'missing upvalue: ' .. wanted)
			        if name == wanted then debug.setupvalue(func, index, value); return end
			    end
			end
			local counterName, counterStart, counterEnd, counterFinish
			local function startCounter(name, start, finish, interval, mode, callback, onFinish)
			    if name ~= 'sine' then counterName, counterStart, counterEnd, counterFinish = name, start, finish, onFinish end
			end
			setUpvalue(update, 'startCounter', startCounter)
			if isModDialog then
			    setUpvalue(activate, 'loadStrings', function() end)
			    setUpvalue(activate, 'loadOptions', function() end)
			    setUpvalue(update, 'saveOptions', function() saved = saved + 1 end)
			    activate(0, false)
			    if confirm then
			        local index = 1
			        while true do
			            local name, value = debug.getupvalue(update, index)
			            assert(name)
			            if name == 'OK_INDEX' then setUpvalue(update, 'selectedIndex', value); break end
			            index = index + 1
			        end
			    end
			    if skip then
			        assert(counterName == nil)
			    else
			        assert(counterName == 'screen_transition' and counterStart > counterEnd)
			    end
			else
			    for _, name in ipairs({ 'loadStrings', 'buildCharacterList', 'buildPuchiList', 'buildNameplateList',
			        'buildDanList', 'buildHitsoundList', 'buildPaletteList', 'applyPreviewPalette' }) do
			        setUpvalue(activate, name, function() end)
			    end
			    for _, name in ipairs({ 'findCharSubIdx', 'findPuchiSubIdx', 'findNpSubIdx', 'findDanSubIdx', 'findHsSubIdx' }) do
			        setUpvalue(activate, name, function() return 0 end)
			    end
			    activate(0)
			    if skip then
			        assert(counterName == nil)
			    else
			        assert(counterName == 'enter' and counterStart > counterEnd)
			    end
			    setUpvalue(update, 'sounds', { Cancel = sound, Decide = sound })
			    setUpvalue(update, 'applyChanges', function() saved = saved + 1 end)
			    if confirm then setUpvalue(update, 'mainIdx', 8) end
			end
			counterName, counterFinish = nil, nil
			setUpvalue(update, 'reactive', true)
			update()
			if skip then
			    assert(closed == 1 and counterName == nil)
			else
			    assert(closed == 0 and counterName == (isModDialog and 'screen_transition' or 'exit'))
			    assert(counterStart == 0 and counterEnd > counterStart)
			    counterFinish()
			    assert(closed == 1)
			end
			assert(saved == (confirm and 1 or 0))
			return true
			""");
		Assert.Equal(true, result[0]);
	}
}
