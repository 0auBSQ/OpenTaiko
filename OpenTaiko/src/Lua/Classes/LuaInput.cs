
namespace OpenTaiko {
	public class LuaInputFunc : DeviceInput {
		// General inputs
		public override bool Pressed(string input)
			=> Enum.TryParse<EKeyConfigPad>(input, true, out var pad)
				&& OpenTaiko.Pad.bPressed(EKeyConfigPart.Taiko, pad);
		public override bool Pressing(string input)
			=> Enum.TryParse<EKeyConfigPad>(input, true, out var pad)
				&& OpenTaiko.Pad.IsPressing(EKeyConfigPart.Taiko, pad);

		public override bool Released(string input)
			=> Enum.TryParse<EKeyConfigPad>(input, true, out var pad)
				&& OpenTaiko.Pad.IsReleased(EKeyConfigPart.Taiko, pad);
		public override bool Releasing(string input)
			=> Enum.TryParse<EKeyConfigPad>(input, true, out var pad)
				&& OpenTaiko.Pad.IsReleasing(EKeyConfigPart.Taiko, pad);

		// each key config part's inputs in pad order (name as Pressed takes it, player or -1)
		private static readonly (EKeyConfigPad pad, string name, int player)[][] _partPads = PartPads();
		private static (EKeyConfigPad, string, int)[][] PartPads() {
			var parts = new List<(EKeyConfigPad, string, int)>[(int)EKeyConfigPart.Total];
			for (int i = 0; i < parts.Length; ++i)
				parts[i] = new();
			for (var pad = EKeyConfigPad.Cancel; pad < EKeyConfigPad.Max; ++pad) {
				// drum-kit pads
				if (pad > EKeyConfigPad.Decide && pad < EKeyConfigPad.LRed)
					continue;
				// values shared with drum-kit names
				string name = pad switch {
					EKeyConfigPad.Cancel => nameof(EKeyConfigPad.Cancel),
					EKeyConfigPad.Decide => nameof(EKeyConfigPad.Decide),
					_ => pad.ToString(),
				};
				int player = NotesManager.GetPadPlayer((EPad)pad);
				parts[(int)CPad.ResolveKeyConfigPart(EKeyConfigPart.Taiko, pad)].Add((pad, name, player == int.MaxValue ? -1 : player));
			}
			return parts.Select(list => list.ToArray()).ToArray();
		}

		// a part by name, Taiko for none; -1 for an unknown name
		private static int PartIndex(string? part) {
			if (string.IsNullOrEmpty(part))
				return (int)EKeyConfigPart.Taiko;
			for (var p = (EKeyConfigPart)0; p < EKeyConfigPart.Total; ++p)
				if (string.Equals(p.ToString(), part, StringComparison.OrdinalIgnoreCase))
					return (int)p;
			return -1;
		}

		private static bool IsBound(CConfigIni.CKeyAssign.STKEYASSIGN[] binds, IInputDevice device, int key) {
			foreach (var b in binds)
				if (b.InputDevice == device.CurrentType && b.ID == device.ID && b.Code == key)
					return true;
			return false;
		}

		// this frame's presses and releases of a key config part's inputs (the play screen's events)
		public override KeyEvent[] GetEvents(string? part = "Taiko") {
			int p = PartIndex(part);
			var devices = OpenTaiko.InputManager?.InputDevices;
			if (p < 0 || Blocked || devices == null)
				return [];
			var binds = OpenTaiko.ConfigIni.KeyAssign[p];
			List<(STInputEvent ev, string name, int player)>? found = null;
			foreach (var device in devices) {
				if (device.InputEvents is not { Count: > 0 } events)
					continue;
				foreach (var ev in events)
					foreach (var (pad, name, player) in _partPads[p])
						if (IsBound(binds[(int)pad], device, ev.nKey))
							(found ??= new()).Add((ev, name, player));
			}
			return Timed(found);
		}

		// What the player bound to a general input in the key config, for showing it (in the order of the key config)
		private static List<CConfigIni.CKeyAssign.STKEYASSIGN> Bindings(string input) {
			var list = new List<CConfigIni.CKeyAssign.STKEYASSIGN>();
			if (!Enum.TryParse<EKeyConfigPad>(input, true, out var pad) || pad < 0) return list;
			var part = CPad.ResolveKeyConfigPart(EKeyConfigPart.Taiko, pad);
			if (part == EKeyConfigPart.Unknown) return list;
			foreach (var k in OpenTaiko.ConfigIni.KeyAssign[(int)part][(int)pad])
				if (k.InputDevice != InputDeviceType.Unknown) list.Add(k);
			return list;
		}
		public override int GetBindingCount(string input) => Bindings(input).Count;
		// "Keyboard", "Gamepad", "Joystick", "MidiIn" or "Mouse"; "" out of range
		public override string GetBindingDevice(string input, int index) {
			var list = Bindings(input);
			return (index >= 0 && index < list.Count) ? list[index].InputDevice.ToString() : "";
		}
		// a keyboard key as KeyboardPressed takes it ("Return"), the device's button name, a MIDI note, or a mouse
		// button as MousePressed takes it; "" out of range
		public override string GetBindingName(string input, int index) {
			var list = Bindings(input);
			if (index < 0 || index >= list.Count) return "";
			var k = list[index];
			switch (k.InputDevice) {
				case InputDeviceType.Keyboard:
					return KeyName(k.Code);
				case InputDeviceType.MidiIn:
					return CInputMIDI.GetButtonName(k.Code);
				case InputDeviceType.Mouse:
					return k.Code switch { 0 => "left", 1 => "right", 2 => "middle", 3 => "button4", 4 => "button5", _ => k.Code.ToString() };
				default:
					var device = OpenTaiko.InputManager.FindDevice(k.InputDevice, k.ID);
					return device?.GetButtonName(k.Code) ?? $"Button{k.Code}";
			}
		}
	}
}
