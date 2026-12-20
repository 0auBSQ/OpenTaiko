using System;
using System.IO;
using System.Text.Json;
using NLua;
using Xunit;

namespace OpenTaikoTests;

/// <summary>Drives the settings screen (config_ui on SimpleUI) with a simulated mouse and keyboard.</summary>
public class SettingsFocusTests {
	private static object ToLua(Lua lua, JsonElement element) {
		if (element.ValueKind is JsonValueKind.Object or JsonValueKind.Array) {
			var table = (LuaTable)lua.DoString("return {}")[0];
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
			JsonValueKind.Number => element.TryGetInt64(out long whole) ? whole : element.GetDouble(),
			JsonValueKind.True => true,
			JsonValueKind.False => false,
			_ => null!,
		};
	}

	private const string Harness = """
		package.path = globalLib .. '/?.lua;' .. skinLib .. '/?.lua;' .. skinLib .. '/?/init.lua;' .. package.path
		package.preload['Core.Config'] = function() return {
		    load = function(name) return name:find('layout') and layout or animation end,
		    plain = function(value) return value end,
		} end
		package.preload['PopUI.widgets.coins'] = function() return {} end   -- not on this screen

		local function quiet(fields)
		    return setmetatable(fields or {}, { __index = function() return function() end end })
		end
		COLOR = quiet()
		CANVAS = { CreateCanvas = function(_, w, h) return quiet{ Width = w, Height = h } end }
		local function font()
		    return quiet{ Draw = function(_, s) texts[#texts + 1] = s end, BoxHeight = 40, LineHeight = 30, Measure = function(_, s) return 10 * #tostring(s) end,
		        DrawWrapped = function(_, s) texts[#texts + 1] = s; return 40 end }
		end
		TEXT = { Create = font, CreateGlyphCached = font }
		draws, texts = {}, {}
		SHARED = quiet{
		    GetSharedSound = function() return { Play = function() end } end,
		    GetSharedTexture = function(_, name)
		        return quiet{ Ready = true, Width = 100, Height = 100, Draw = function() draws[name] = (draws[name] or 0) + 1 end }
		    end,
		}

		local mouse = { active = false, x = -1, y = -1, dx = 0, dy = 0, wheel = 0, down = false, pressed = false, released = false }
		local keys = {}
		INPUT = quiet{
		    IsMouseActive = function() return mouse.active end,
		    IsMouseInside = function() return true end,
		    GetMouseXY = function() return mouse.x, mouse.y end,
		    GetMouseDelta = function() local x, y = mouse.dx, mouse.dy; mouse.dx, mouse.dy = 0, 0; return x, y end,
		    GetScrollDelta = function() local w = mouse.wheel; mouse.wheel = 0; return 0, w end,
		    MousePressed = function() return mouse.pressed end,
		    MousePressing = function() return mouse.down end,
		    MouseReleased = function() return mouse.released end,
		    KeyboardPressed = function(_, key) return keys[key] == true end,
		    KeyboardPressing = function(_, key) return keys[key] == true end,
		    CreateTextInput = function(_, text) input = { Text = text, DisplayText = text, Update = function() return keys.Return == true end }; return input end,
		}

		local now, signal = 0, nil
		function frame(count)
		    for _ = 1, count or 1 do now = now + 16; signal = update(now) or signal; draw() end
		end
		function key(name) mouse.active = false; keys[name] = true; frame(); keys[name] = nil; frame() end
		function move(x, y) mouse.active = true; mouse.dx, mouse.dy = x - mouse.x, y - mouse.y; mouse.x, mouse.y = x, y; frame() end
		function press() mouse.active = true; mouse.pressed, mouse.down = true, true; frame(); mouse.pressed = false end
		function release() mouse.down, mouse.released = false, true; frame(); mouse.released = false end
		function click() press(); release(); frame() end
		function wheel(notches) mouse.active = true; mouse.wheel = notches; frame(60) end
		function over(w) move(w.x + w.w * 0.5, w.y + w.h * 0.5) end
		function exited() return signal == 'exit' end
		function focused() return ui:focused() end

		local function list(items) local out = { Count = #items, Length = #items }; for i, v in ipairs(items) do out[i - 1] = v end; return out end
		function toggle(category, name)
		    return { Category = category, Section = '', Kind = 'Toggle', Name = name, Desc = '', On = false,
		        SetOn = function(self, v) self.On = v end, Display = function() return '' end }
		end
		function choice(category, name)
		    return { Category = category, Section = '', Kind = 'Choice', Name = name, Desc = '', Index = 0, ChoiceCount = 4,
		        Choices = list{ 'a', 'b', 'c', 'd' }, SetIndex = function(self, i) self.Index = i end, Display = function() return '' end }
		end
		function number(category, name)
		    return { Category = category, Section = '', Kind = 'Int', TextInput = true, Name = name, Desc = '', Value = 5, Min = 0, Max = 99, Step = 1,
		        SetValue = function(self, v) self.Value = v end, Display = function(self) return tostring(self.Value) end }
		end
		function action(category, name, preview)
		    return { Category = category, Section = '', Kind = 'Action', Name = name, Desc = 'described', IsDrumPreview = preview, Runs = 0,
		        Activate = function(self) self.Runs = self.Runs + 1 end, Display = function() return '' end }
		end
		function open(options, preview)
		    dofile(scriptPath)
		    model = { Options = list(options), Categories = list{ 'one', 'two', 'three' }, CategoryLabels = list{ 'one', 'two', 'three' },
		        CategoryDescs = list{ '', '', '' }, Keys = { IsCapturing = false }, DrumPreview = preview,
		        Search = function(_, query, inDescriptions)
		            local found = {}
		            for _, o in ipairs(options) do
		                local named = o.Name:find(query, 1, true) ~= nil
		                if named ~= inDescriptions and (named or o.Desc:find(query, 1, true)) then found[#found + 1] = o end
		            end
		            return list(found)
		        end }
		    activate(model)
		    frame(2)
		end
		function control(opt) for _, w in ipairs(ui.widgets) do if w._opt == opt then return w end end end
		function tab(i) for _, w in ipairs(ui.widgets) do if w._tab == i then return w end end end
		function manyToggles() local out = {}; for i = 1, 40 do out[i] = toggle('one', 'option ' .. i) end; return out end
		""";

	private static void Run(string scenario) {
		string modules = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko"));
		string skin = Path.Combine(modules, "System", "Open-World Memories", "Modules");
		string screen = Path.Combine(skin, "ROActivities", "config_ui");
		using var lua = new Lua();
		lua.State.Encoding = System.Text.Encoding.UTF8;
		foreach (string name in new[] { "layout", "animation" }) {
			using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(screen, "Config", name + ".json")));
			lua[name] = ToLua(lua, json.RootElement);
		}
		lua["globalLib"] = Path.Combine(modules, "Global", "Modules", "Lib").Replace('\\', '/');
		lua["skinLib"] = Path.Combine(skin, "Lib").Replace('\\', '/');
		lua["scriptPath"] = Path.Combine(screen, "Script.lua").Replace('\\', '/');
		lua.DoString(Harness);
		lua.DoString(scenario);
	}

	[Fact]
	public void MovingTheMouseUpNeverScrollsTheList() => Run("""
		local options = manyToggles()
		open(options)
		move(1000, 600); wheel(-12)
		local row = control(options[16])
		local before = row.y
		assert(before > 0, 'row is not on screen')
		for _, x in ipairs{ 1015, 1084 } do   -- over the controls, then over the scrollbar
		    for y = 1020, 20, -7 do move(x, y) end
		    frame(60)
		    assert(row.y == before, 'the list scrolled by ' .. (row.y - before) .. ' at x ' .. x)
		end
		""");

	[Fact]
	public void KeyboardStillScrollsToTheFocusedRow() => Run("""
		local options = manyToggles()
		open(options)
		over(control(options[3])); click()
		wheel(-12)
		key('DownArrow'); frame(60)
		local w = focused()
		assert(w.y >= layout.pane.y and w.y + w.h <= 1080 - layout.pane.bottom_margin, 'focused row is off the pane: ' .. w.y)
		""");

	[Fact]
	public void RowsScrolledUnderTheTabsDoNotTakeTheirClicks() => Run("""
		local options = manyToggles()
		options[41] = toggle('two', 'other')
		open(options)
		move(1000, 600)
		for step = 1, 12 do
		    wheel(-1)
		    -- a row under the header, pretending the tab reaches over it
		    for i = 1, 40 do
		        local w = control(options[i])
		        if w.y + w.h > 0 and w.y + w.h <= layout.pane.y then
		            over(w); click()
		            assert(focused() ~= w, 'a hidden row took the focus')
		        end
		    end
		    move(1000, 600)
		end
		""");

	[Fact]
	public void ArrowKeysContinueFromTheClickedTab() => Run("""
		open{ toggle('one', 'a'), toggle('two', 'b'), toggle('three', 'c') }
		over(tab(2)); click()
		key('RightArrow')
		assert(focused() == tab(3), 'went to tab ' .. tostring(focused()._tab))
		over(tab(2)); click()
		key('DownArrow'); key('DownArrow')   -- past the search box
		assert(focused()._opt and focused()._opt.Name == 'b', 'did not enter the page of the clicked tab')
		""");

	[Fact]
	public void ArrowKeysWorkAfterClickingAChoice() => Run("""
		local song, after = choice('one', 'song'), toggle('one', 'after')
		open{ toggle('one', 'before'), song, after }
		local w = control(song)
		over(w); click()
		assert(focused() == w)
		key('RightArrow'); assert(song.Index == 1, 'right')
		key('LeftArrow'); assert(song.Index == 0, 'left')
		key('DownArrow'); assert(focused() == control(after), 'down')
		key('UpArrow'); assert(focused() == w, 'up')
		""");

	[Fact]
	public void FocusBorderStaysWhenTheMouseLeavesTheControl() => Run("""
		local song = choice('one', 'song')
		open{ song, toggle('one', 'after') }
		local w = control(song)
		over(w); click()
		move(300, 1000); frame(30)
		assert(focused() == w and w:isHighlighted() and w._hiCur > 0.9, 'no focus border')
		local lit = 0
		for _, other in ipairs(ui.widgets) do if other.focusable and other:isHighlighted() then lit = lit + 1 end end
		assert(lit == 1, lit .. ' controls have a focus border')
		""");

	[Fact]
	public void OneEscapeLeavesAfterEditingWithMouseOrArrows() {
		foreach (string edit in new[] { "over(w); move(w.x + w.w - 20, w.y + w.h / 2); click()", "over(w); click()", "over(w); click(); key('RightArrow')" })
			Run($$"""
				local song = choice('one', 'song')
				open{ song }
				local w = control(song)
				{{edit}}
				key('Escape')
				assert(exited(), 'the first Escape did not leave')
				""");
	}

	[Fact]
	public void DecideStillTogglesEditModeForPads() => Run("""
		local song = choice('one', 'song')
		open{ song }
		key('Return'); key('Return')
		assert(control(song).capturing)
		key('Escape')
		assert(not control(song).capturing and not exited())
		""");

	[Fact]
	public void TypingInABoxDoesNotSwallowTheNextClickOrArrow() => Run("""
		local box, run = number('one', 'box'), action('one', 'run')
		open{ box, run }
		over(control(box)); click()
		assert(ui:isCapturing())
		over(control(run)); click()
		assert(not ui:isCapturing() and run.Runs == 1, 'the click only ended the typing')
		over(control(box)); click()
		assert(ui:isCapturing())
		key('DownArrow')
		assert(not ui:isCapturing() and focused() == control(run), 'down did not leave the box')
		""");

	[Fact]
	public void HoveringNeverMovesTheFocus() => Run("""
		local a, b = toggle('one', 'a'), toggle('one', 'b')
		open{ a, b, toggle('two', 'c') }
		over(control(a)); click()
		assert(focused() == control(a) and a.On)
		over(control(b))
		assert(focused() == control(a) and control(a):isHighlighted(), 'hovering a control moved the focus')
		assert(not control(b):isHighlighted(), 'the hovered control has a focus border')
		move(layout.pane.x + 80, control(b).y + control(b).h / 2)
		assert(focused() == control(a), 'hovering a name moved the focus')
		over(tab(2))
		assert(focused() == control(a), 'hovering a tab moved the focus')
		key('DownArrow')
		assert(focused() == control(b), 'the arrows did not continue from the focused control')
		move(layout.pane.x + 80, control(a).y + control(a).h / 2); click()
		assert(focused() == control(a) and a.On, 'clicking a name must focus without changing the value')
		""");

	[Fact]
	public void PanelDescribesThePointedSettingWithoutMovingTheFocus() => Run("""
		local song, play, other, game = choice('one', 'song'), action('one', 'play'), toggle('one', 'other'), toggle('two', 'game')
		for _, option in ipairs{ song, play, other, game } do option.Thumbnails, option.Desc = { Length = 0 }, 'about-' .. option.Name end
		open{ song, play, other, game }
		local function shows(text) draws, texts = {}, {}; frame(); for _, t in ipairs(texts) do if t == text then return true end end return false end
		local function point(opt) local w = control(opt); move(layout.pane.x + 80, w.y + w.h / 2) end
		point(play); click()
		assert(focused() == control(play) and shows('about-play'))
		point(other)
		assert(shows('about-other') and not shows('about-play'), 'the pointed setting has no description')
		assert(focused() == control(play), 'pointing moved the focus')
		move(300, 5)
		assert(shows('about-other'), 'the description jumped back when the mouse left the list')
		key('UpArrow')
		assert(focused() == control(song) and shows('about-song'), 'the keys did not take the panel back')
		point(other)
		assert(shows('about-other'), 'the pointed setting has no description after the keys')
		over(tab(2)); click()
		assert(not shows('about-other') and not shows('about-song') and not shows('about-play'), 'text of the old page')
		point(game)
		assert(shows('about-game'), 'no description on the next page')
		""");

	private const string SearchSetup = """
		local volume, vsync, music, other = number('three', 'volume'), toggle('two', 'vsync'), toggle('three', 'volume of music'), toggle('one', 'other')
		other.Desc = 'the volume button'
		open{ other, vsync, volume, music }
		local function shown(opt) local w = control(opt); return w ~= nil and w.visible and w.y >= layout.pane.y end
		local pressing = INPUT.KeyboardPressing
		local function hold(name, what) INPUT.KeyboardPressing = function(_, k) return k == name end; key(what); INPUT.KeyboardPressing = pressing end
		local function search(text) hold('LeftControl', 'F'); assert(ui:isCapturing(), 'Ctrl+F did not open the search'); input.Text = text; frame(2) end

		""";

	[Fact]
	public void SearchListsTheSettingsOfEveryTab() => Run(SearchSetup + """
		search('volume')
		assert(shown(volume) and shown(music) and not shown(vsync), 'wrong results')
		assert(control(other).y > control(music).y, 'a setting that only mentions the word comes last')
		assert(ui:isCapturing(), 'the results ended the typing')
		key('DownArrow'); assert(focused() == control(volume), 'down did not enter the results')
		key('DownArrow'); assert(focused() == control(music))
		key('Return'); assert(music.On, 'a result cannot be changed')
		local w = control(music)
		key('Escape'); assert(not exited(), 'Escape left the settings instead of the search')
		assert(shown(other) and not shown(volume) and focused() == tab(1), 'not back on the tab')
		over(tab(3)); click()
		assert(control(music) == w and w.value == true, 'the tab shows another value than the results')
		local function middle(w) return math.floor(w.y + w.h / 2) end
		assert(middle(control(music)) - middle(control(volume)) == layout.pane.row_h, 'the rows are not where the tab has them')   -- rows touch inside a card (#1006)
		search('music'); local alone = control(music).y
		key('Escape'); key('Escape')
		assert(shown(volume) and control(music).y > alone, 'the rows stayed where the results had them')
		""");

	[Fact]
	public void SearchFollowsTheTypingAndATabEndsIt() => Run(SearchSetup + """
		search('v'); assert(shown(vsync) and shown(volume))
		input.Text = 'vs'; frame(2); assert(shown(vsync) and not shown(volume))
		input.Text = 'vsx'; texts = {}; frame(2)
		assert(not shown(vsync), 'old results stay')
		local told = false; for _, t in ipairs(texts) do told = told or t == 'No settings found' end
		assert(told, 'nothing says that there are no results')
		input.Text = ''; frame(2); assert(shown(other) and ui:isCapturing(), 'an empty search shows the tab')
		input.Text = 'volume'; frame(2); assert(shown(volume))
		over(tab(2)); click()
		assert(shown(vsync) and not shown(volume) and not ui:isCapturing(), 'the tab did not open')
		key('Escape'); assert(exited(), 'the search is still there')
		""");

	[Fact]
	public void ReloadKeepsTheSearchAndTheTyping() => Run(SearchSetup + """
		search('volume')
		reload(model); frame(2)
		assert(shown(volume) and not shown(vsync) and ui:isCapturing() and input.Text == 'volume', 'the search is gone')
		key('DownArrow'); key('DownArrow')
		reload(model); frame(2)
		assert(focused() == control(music), 'the focus moved')
		over(control(volume)); click(); assert(ui:isCapturing())
		reload(model); frame(2)
		assert(ui:isCapturing() and focused() == control(volume), 'the number box lost the typing')
		""");
}
