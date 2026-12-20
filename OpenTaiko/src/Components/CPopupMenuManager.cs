using System;
using FDK;

namespace OpenTaiko;

/// <summary>
/// Drives the <c>popup_menu</c> ROActivity (which renders the list popup in Lua) and owns the menu input +
/// navigation — the replacement for the old C# <see cref="CActSelectPopupMenu"/> rendering. One popup shows at a
/// time (the in-game pause menu and the cutscene pause menu never overlap), so a single shared instance suffices,
/// mirroring <see cref="CModalManager"/>.
///
/// The menu MODEL (title + item labels) and the ACTION dispatch (Resume/Restart/Exit/Skip + the 1.5 s retry delay)
/// stay in C# — the caller passes them to <see cref="Open"/>; rendering + the cursor live in Lua.
/// </summary>
internal class CPopupMenuManager {
	private static LuaROActivityWrapper? Script => LuaROActivityWrapper.GetROActivity("popup_menu");

	private bool _active;
	private string[] _items = Array.Empty<string>();
	private string _title = string.Empty;
	private int _fontSize;
	private int _selected;
	private bool _escEnabled;
	private bool _playDecideSound = true;
	private bool _adjusting;         // a value row was decided on: the rims change its value instead of moving the cursor
	private bool _locked;            // a selection that defers (the retry) locks further input, like the old bSelected
	private Action<int>? _onDecide;
	private Action? _onCancel;
	private Action<int, int>? _onAdjust;
	private Action? _onUpdateSub;    // per-frame hook (the play menu's retry timer), mirrors CActSelectPopupMenu.UpdateSub

	// key-repeat runs on a clock of its own: OpenTaiko.Timer stops while the game is paused, and held keys never repeated
	private static readonly CTimer RepeatTimer = new(CTimer.TimerType.GameTimeAtDraw);
	private readonly CCounter _ctRepeatUp = new(0, 0, 0, RepeatTimer);
	private readonly CCounter _ctRepeatDown = new(0, 0, 0, RepeatTimer);
	private readonly CCounter _ctRepeatLeft = new(0, 0, 0, RepeatTimer);
	private readonly CCounter _ctRepeatRight = new(0, 0, 0, RepeatTimer);

	public bool IsActive => _active;

	// ROActivities are reloaded wholesale by the skin loader, so this is a no-op (mirrors CModalManager.RefreshSkin).
	public void RefreshSkin() { }

	/// <summary>Open the popup with a title + item labels. <paramref name="onDecide"/> receives the chosen index;
	/// it should call <see cref="Close"/> (immediate) or <see cref="LockSelection"/> (defer, e.g. the retry delay).
	/// <paramref name="onUpdateSub"/> runs every frame while open (used for the deferred retry).
	/// <paramref name="onCancel"/> runs after the popup has closed, so it may open another one.
	/// An item "name\tvalue" is a value row when <paramref name="onAdjust"/> is given: Left/Right change it at once, and
	/// Decide lets the rims and the menu Left/Right keys change it until the next Decide.</summary>
	public void Open(string title, string[] items, int defaultIndex,
					 Action<int> onDecide, Action? onCancel, bool escEnabled, Action? onUpdateSub = null,
					 Action<int, int>? onAdjust = null, bool playDecideSound = true) {
		_items = items ?? Array.Empty<string>();
		_title = title;
		_selected = (defaultIndex >= 0 && defaultIndex < _items.Length) ? defaultIndex : 0;
		_onDecide = onDecide;
		_onCancel = onCancel;
		_onAdjust = onAdjust;
		_playDecideSound = playDecideSound;
		_onUpdateSub = onUpdateSub;
		_escEnabled = escEnabled;
		_adjusting = false;
		_locked = false;
		_active = true;

		ActivateScript();
	}

	public void RefreshItems(string[] items) {
		_items = items ?? Array.Empty<string>();
		if (_selected >= _items.Length) _selected = Math.Max(0, _items.Length - 1);
		ActivateScript();
	}

	private void ActivateScript() {
		// Push the model to Lua: title, "\n"-joined labels, font size, and every PopupMenu_* position. The panel +
		// cursor sprites are owned by the popup_menu module itself (Modules/ROActivities/popup_menu/Textures/).
		Script?.Activate(
			_title,
			string.Join("\n", _items.Select((item, i) => _adjusting && i == _selected ? HighlightValue(item) : item)),
			_fontSize = OpenTaiko.Skin.PopupMenu_Font_Size,
			OpenTaiko.Skin.PopupMenu_Menu_Title[0], OpenTaiko.Skin.PopupMenu_Menu_Title[1],
			OpenTaiko.Skin.PopupMenu_Title[0], OpenTaiko.Skin.PopupMenu_Title[1],
			OpenTaiko.Skin.PopupMenu_Menu_Highlight[0], OpenTaiko.Skin.PopupMenu_Menu_Highlight[1],
			OpenTaiko.Skin.PopupMenu_MenuItem_Name[0], OpenTaiko.Skin.PopupMenu_MenuItem_Name[1],
			OpenTaiko.Skin.PopupMenu_Move[0], OpenTaiko.Skin.PopupMenu_Move[1],
			// added after 0.7.0: last, so that an older popup_menu script still reads the ones before
			OpenTaiko.Skin.PopupMenu_MenuItem_Value[0], OpenTaiko.Skin.PopupMenu_MenuItem_Value[1]);
	}

	private bool IsValueRow(int index) => _onAdjust != null && index >= 0 && index < _items.Length && _items[index].Contains('\t');

	private static string HighlightValue(string item) => item.Replace("\t", "\t<c.#ffd84a>") + "</c>";

	private void SetAdjusting(bool adjusting) {
		if (_adjusting == adjusting) return;
		_adjusting = adjusting;
		ActivateScript();
	}

	public void Close() {
		_active = false;
		Script?.Deactivate();
	}

	/// <summary>Stop processing input but keep the popup open (the action defers — e.g. the retry's 1.5 s wait).</summary>
	public void LockSelection() => _locked = true;

	private void Prev() {
		SetAdjusting(false);
		OpenTaiko.Skin.soundCursorMoveSound.tPlay();
		if (--_selected < 0) _selected = _items.Length - 1;
	}

	private void Next() {
		SetAdjusting(false);
		OpenTaiko.Skin.soundCursorMoveSound.tPlay();
		if (++_selected >= _items.Length) _selected = 0;
	}

	public void Update() {
		if (!_active) return;
		RepeatTimer.Update();

		if (!_locked) {
			// Cancel is enabled selectively by the active menu.
			if ((OpenTaiko.InputManager.Keyboard.KeyPressed((int)SlimDXKeys.Key.Escape)
				 || OpenTaiko.Pad.bPressed(EKeyConfigPart.Taiko, EPad.FT))
				&& _escEnabled) {
				OpenTaiko.Skin.soundCancelSFX.tPlay();
				var onCancel = _onCancel;
				Close();
				onCancel?.Invoke();
				return;
			}

			// Decide
			if (OpenTaiko.Pad.bPressed(EKeyConfigPart.Taiko, EPad.Decide)
				|| OpenTaiko.Pad.bPressed(EKeyConfigPart.Taiko, EPad.RD)
				|| OpenTaiko.Pad.bPressed(EKeyConfigPart.Taiko, EPad.LC)
				|| OpenTaiko.Pad.bPressed(EKeyConfigPart.Taiko, EPad.LRed)
				|| OpenTaiko.Pad.bPressed(EKeyConfigPart.Taiko, EPad.RRed)
				|| (OpenTaiko.ConfigIni.bEnterIsNotUsedInKeyAssignments && OpenTaiko.InputManager.Keyboard.KeyPressed((int)SlimDXKeys.Key.Return))) {
				if (_playDecideSound) OpenTaiko.Skin.soundDecideSFX.tPlay();
				if (IsValueRow(_selected)) SetAdjusting(!_adjusting);
				_onDecide?.Invoke(_selected);
			}

			// the menu Left/Right keys are the rims by default, which move the cursor outside of adjusting
			bool adjusting = _adjusting;
			bool left = adjusting && (OpenTaiko.Pad.bPressed(EKeyConfigPart.Taiko, EPad.LBlue) || OpenTaiko.Pad.bPressed(EKeyConfigPart.Taiko, EPad.LeftChange));
			bool right = adjusting && (OpenTaiko.Pad.bPressed(EKeyConfigPart.Taiko, EPad.RBlue) || OpenTaiko.Pad.bPressed(EKeyConfigPart.Taiko, EPad.RightChange));

			// Left/Right arrows (key-repeat, as Up/Down)
			this._ctRepeatLeft.KeyIntervalFunc(OpenTaiko.InputManager.Keyboard.KeyPressing((int)SlimDXKeys.Key.LeftArrow), () => _onAdjust?.Invoke(_selected, -1));
			this._ctRepeatRight.KeyIntervalFunc(OpenTaiko.InputManager.Keyboard.KeyPressing((int)SlimDXKeys.Key.RightArrow), () => _onAdjust?.Invoke(_selected, 1));

			// Up (arrow with key-repeat, plus pads)
			this._ctRepeatUp.KeyIntervalFunc(OpenTaiko.InputManager.Keyboard.KeyPressing((int)SlimDXKeys.Key.UpArrow), new CCounter.KeyProcess(this.Prev));
			if (OpenTaiko.Pad.bPressed(EKeyConfigPart.Taiko, EPad.SD) || (!adjusting && OpenTaiko.Pad.bPressed(EKeyConfigPart.Taiko, EPad.LBlue)))
				this.Prev();

			// Down (arrow with key-repeat, plus pads)
			this._ctRepeatDown.KeyIntervalFunc(OpenTaiko.InputManager.Keyboard.KeyPressing((int)SlimDXKeys.Key.DownArrow), new CCounter.KeyProcess(this.Next));
			if (OpenTaiko.Pad.bPressed(EKeyConfigPart.Taiko, EPad.LT) || (!adjusting && OpenTaiko.Pad.bPressed(EKeyConfigPart.Taiko, EPad.RBlue)))
				this.Next();

			if (left != right) _onAdjust?.Invoke(_selected, left ? -1 : 1);
		}

		_onUpdateSub?.Invoke();
	}

	public void Draw() {
		if (!_active) return;
		Script?.Draw(_selected);
	}
}
