using System;
using System.IO;
using NLua;
using Xunit;

namespace OpenTaiko.Tests;

public class SongSearchDialogTests {
	private static string ScriptPath => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "OpenTaiko", "System", "Open-World Memories", "Modules", "Activities", "sort_search_dialog", "Script.lua"));

	// stand-ins for the dialog's modules and engine objects; capturing/escape drive a text field taking the keys
	private const string Harness = """
			local searchModule = { LEVEL_MAX = 13, DIFF_OPTIONS = {{ value = -1 }} }
			local node = { IsSong = true, IsLocked = false, Genre = '', Title = 'Alpha' }
			written, ready, cancelled, resetCount, snapshotCount = nil, false, false, 0, 0
			capturing, escape = false, false
			INPUT = { KeyboardPressed = function(_, key) return key == 'Escape' and escape end }
			function searchModule.newIndex() return { songs = {}, complete = false } end
			function searchModule.stepIndex(index) index.songs[1] = node; index.complete = true end
			function searchModule.write(_, params) written = params end
			package.preload['SongSearch'] = function() return searchModule end
			package.preload['Songs.Title'] = function() return { of = function(song) return song.Title end, subtitleOf = function() return '' end } end
			local layout = {
			    theme = { colors = { text = {0, 0, 0} } }, close_button = { w = 60, h = 60, inset_right = 62, above = 14, style = {} },
			    muted_color = {}, dim_color = {}, sort = {},
			    search = { row_h = 74, panel_w = 940, header_h = 96, footer_h = 170, margin_x = 40,
			        field_x = 330, rows_y = 90, label_y = 20, label_max_w = 270, chooser_h = 60,
			        slider = { y = 10, h = 40, shorter_by = 90 }, textbox = { y = -4, h = 64 },
			        counter_y = 8, buttons = { w = 280, h = 60, gap = 40, bottom = 90 } },
			}
			package.preload['Core.Config'] = function() return { load = function() return layout end, plain = function(value) return value end } end
			local fields = {}
			package.preload['PopUI'] = function() return { new = function()
			    local ui = { widgets = {} }
			    function ui:button(options) self.widgets[#self.widgets + 1] = options; return options end
			    function ui:textbox(options) fields[#fields + 1] = options; options.onActivate = function() end; return options end
			    function ui:focus() return true end
			    function ui:label(options) options.setText = function() end; return options end
			    function ui:panel() end
			    function ui:chooser() end
			    function ui:slider() end
			    function ui:update() if cancelled then return 'cancel' end end
			    function ui:isCapturing() return capturing end
			    function ui:disposeWidgets() end
			    return ui
			end } end
			THEME = { GetSkinString = function() return '' end }
			SHARED = { GetSharedSound = function() return { Play = function() end } end }
			GetSaveFile = function() return {} end
			SONGSEARCH = { Count = 1 }
			function SONGSEARCH:Reset() resetCount = resetCount + 1 end
			function SONGSEARCH:Begin() self:Reset() end
			function SONGSEARCH:Request(...) self.query = {...} end
			function SONGSEARCH:BeginSlice() end
			function SONGSEARCH:HasSliceTime() return true end
			function SONGSEARCH:AddSong() snapshotCount = snapshotCount + 1 end
			function SONGSEARCH:FinishSnapshot() end
			function SONGSEARCH:Poll() return ready end
			function SONGSEARCH:Result() return node end
			DEACTIVATE = function() deactivate() end
			dofile(scriptPath)
			onStart()
			""";

	private static Lua NewState() {
		var lua = new Lua();
		lua.State.Encoding = System.Text.Encoding.UTF8;
		lua["scriptPath"] = ScriptPath;
		return lua;
	}

	[Fact]
	public void OneEscWhileTypingClosesTheDialog() {
		using var lua = NewState();
		var result = lua.DoString(Harness + """
			activate(0, 'search', {})
			update(0)                       -- the opening frame
			capturing, escape = true, true  -- typing in the field, Esc pressed
			update(1)
			assert(written == nil, 'nothing searched')
			assert(resetCount == 2, 'the running search was reset')   -- Begin, then closing
			return true
			""");
		Assert.Equal(true, result[0]);
	}

	[Fact]
	public void SubmitWaitsForCurrentResultsAndCancelDiscardsSession() {
		using var lua = NewState();
		var result = lua.DoString(Harness + """
			activate(0, 'search', {})
			assert(fields[1].onSubmit('alpha'))
			update(0); update(1)
			assert(written == nil and snapshotCount == 1)
			ready = true
			update(2)
			assert(written.title == 'alpha' and resetCount == 1)
			ready, cancelled = false, true
			activate(0, 'search', {})
			update(3); update(4)
			assert(resetCount == 3)
			return true
			""");
		Assert.Equal(true, result[0]);
	}
}