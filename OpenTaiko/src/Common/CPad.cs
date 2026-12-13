using System.Runtime.InteropServices;
using FDK;

namespace OpenTaiko;

public class CPad {
	// Properties

	internal STHIT detectedDevice;
	[StructLayout(LayoutKind.Sequential)]
	internal struct STHIT {
		public bool Keyboard;
		public bool MIDIIN;
		public bool Joypad;
		public bool Gamepad;
		public bool Mouse;
		public bool this[InputDeviceType type] {
			get => type switch {
				InputDeviceType.Keyboard => Keyboard,
				InputDeviceType.Mouse => Mouse,
				InputDeviceType.Joystick => Joypad,
				InputDeviceType.Gamepad => Gamepad,
				InputDeviceType.MidiIn => MIDIIN,
				_ => throw new IndexOutOfRangeException(),
			};
			set {
				switch (type) {
					case InputDeviceType.Keyboard: Keyboard = value; break;
					case InputDeviceType.Mouse: Mouse = value; break;
					case InputDeviceType.Joystick: Joypad = value; break;
					case InputDeviceType.Gamepad: Gamepad = value; break;
					case InputDeviceType.MidiIn: MIDIIN = value; break;
					default: throw new IndexOutOfRangeException();
				}
			}
		}
		public void Clear() {
			this.Keyboard = false;
			this.MIDIIN = false;
			this.Joypad = false;
			this.Gamepad = false;
			this.Mouse = false;
		}
	}

	// Constructor
	internal CPad(CConfigIni configIni, CInputManager mgrInput) {
		this.rConfigIni = configIni;
		this.inputManager = mgrInput;
		this.detectedDevice.Clear();
	}

	// Methods
	public List<(EPad pad, STInputEvent inputEvent, int order)> GetEvents(EKeyConfigPart part) {
		var stkeyassignArray = this.rConfigIni.KeyAssign[(int)part];
		List<(EPad pad, STInputEvent inputEvent, int order)> list = new();
		// すべての入力デバイスについて…
		foreach (IInputDevice device in this.inputManager.InputDevices) {
			if (device.InputEvents == null || device.InputEvents.Count == 0) {
				continue;
			}

			foreach (STInputEvent event2 in device.InputEvents) {
				var pads = this.InputToPads(device.CurrentType, device.ID, event2.nKey);
				if (pads.Count <= 0)
					continue;
				this.detectedDevice[device.CurrentType] = true;
				for (int index = 0; index < pads.Count; index++)
					list.Add((pads[index], event2, list.Count));
			}
		}
		list.Sort((lhs, rhs) => (lhs.inputEvent.nTimeStamp, lhs.order).CompareTo((rhs.inputEvent.nTimeStamp, rhs.order)));
		return list;
	}

	// Each pad below EPad.Max, and each training key, has separate keybinds for different instruments
	// The System keys (Capture to CycleVideoDisplayMode) have unified System keybinds
	public static EKeyConfigPart ResolveKeyConfigPart(EKeyConfigPart part, EKeyConfigPad pad)
		=> (pad >= EKeyConfigPad.Max) ? EKeyConfigPart.Unknown
			: (pad >= (EKeyConfigPad)EPad.Max && pad < EKeyConfigPad.TrainingIncreaseScrollSpeed) ? EKeyConfigPart.System
			: part;

	public bool HasInput(EKeyConfigPart part, EKeyConfigPad pad, Func<IInputDevice?, int, bool> predicate) {
		if (CStageTransition.BlocksInput)
			return false;
		part = ResolveKeyConfigPart(part, pad);
		if (part == EKeyConfigPart.Unknown)
			return false;

		var device = this.rConfigIni.KeyAssign[(int)part][(int)pad].GetDevice(predicate);
		if (device != null && (device.CurrentType >= 0 && device.CurrentType < InputDeviceType.Total)) {
			this.detectedDevice[device.CurrentType] = true;
			return true;
		}
		return false;
	}

	public bool bPressed(EKeyConfigPart part, EKeyConfigPad pad)
		=> HasInput(part, pad, (device, keyCode) => device?.KeyPressed(keyCode) ?? false);
	public bool bPressed(EKeyConfigPart part, EPad pad) => bPressed(part, (EKeyConfigPad)pad);

	public bool IsPressing(EKeyConfigPart part, EKeyConfigPad pad)
		=> HasInput(part, pad, (device, keyCode) => device?.KeyPressing(keyCode) ?? false);
	public bool IsPressing(EKeyConfigPart part, EPad pad) => IsPressing(part, (EKeyConfigPad)pad);

	public bool IsReleased(EKeyConfigPart part, EKeyConfigPad pad)
		=> HasInput(part, pad, (device, keyCode) => device?.KeyReleased(keyCode) ?? false);
	public bool IsReleased(EKeyConfigPart part, EPad pad) => IsReleased(part, (EKeyConfigPad)pad);

	public bool IsReleasing(EKeyConfigPart part, EKeyConfigPad pad) {
		part = ResolveKeyConfigPart(part, pad);
		if (part == EKeyConfigPart.Unknown)
			return false;

		var availables = this.rConfigIni.KeyAssign[(int)part][(int)pad].GetAllInputs((device, code) => device?.KeyAvailable(code) ?? false);
		if (!availables.Any())
			return false;
		foreach (var (device, code) in availables) {
			if (device!.CurrentType >= 0 && device.CurrentType < InputDeviceType.Total) {
				this.detectedDevice[device.CurrentType] = true;
				if (device.KeyPressing(code))
					return false;
			}
		}
		return true;
	}

	public bool IsReleasing(EKeyConfigPart part, EPad pad) => IsReleasing(part, (EKeyConfigPad)pad);

	public void InvalidateInputToPadCache() => inputToPadCacheValid = false;

	public bool IsUsedByPlayer(InputDeviceType device, int id, int key, int iPlayer) {
		var pads = this.InputToPads(device, id, key);
		for (int index = 0; index < pads.Count; index++)
			if (NotesManager.GetPadPlayer(pads[index]) == iPlayer) return true;
		return false;
	}

	public bool IsUsedByPlayer(IInputDevice? device, int key, int iPlayer)
		=> (device != null) && IsUsedByPlayer(device.CurrentType, device.ID, key, iPlayer);

	internal bool IsUsedByPlayer(ref CConfigIni.CKeyAssign.STKEYASSIGN keyAssign, int iPlayer)
		=> IsUsedByPlayer(keyAssign.InputDevice, keyAssign.ID, keyAssign.Code, iPlayer);

	#region [ private ]
	//-----------------
	private CConfigIni rConfigIni;
	private CInputManager inputManager;

	private static readonly List<EPad> emptyPadSet = new();
	private readonly Dictionary<(InputDeviceType type, int id, int key), List<EPad>> inputToPadCache = new();
	private bool inputToPadCacheValid = false;

	private IReadOnlyList<EPad> InputToPads(InputDeviceType type, int id, int key) {
		var cacheKey = (type, id, key);
		if (!this.inputToPadCacheValid)
			this.RebuildInputToPadCache();
		if (this.inputToPadCache.TryGetValue(cacheKey, out var res))
			return res;
		return emptyPadSet;
	}

	private void RebuildInputToPadCache() {
		this.inputToPadCache.Clear();
		// Only the gameplay parts feed this cache — System keys (Capture, volume, …) must never map to
		// a gameplay pad. EKeyConfigPart.System is the first non-gameplay part, so it is the exclusive bound.
		for (EKeyConfigPart part = 0; part < EKeyConfigPart.System; ++part) {
			for (EPad pad = 0; pad < EPad.Max; ++pad) {
				var keyAssigns = this.rConfigIni.KeyAssign[(int)part][(int)pad];
				for (int i = 0; i < keyAssigns.Length; ++i) {
					if (keyAssigns[i].InputDevice == InputDeviceType.Unknown)
						continue;
					var cacheKey = (keyAssigns[i].InputDevice, keyAssigns[i].ID, keyAssigns[i].Code);
					if (!this.inputToPadCache.TryGetValue(cacheKey, out var pads)) {
						pads = [];
						this.inputToPadCache.Add(cacheKey, pads);
					}
					if (!pads.Contains(pad)) pads.Add(pad);
				}
			}
		}
		foreach (var pads in inputToPadCache.Values) pads.Sort();
		// Keep the cache valid until bindings change, so lookups do not rebuild it every time.
		inputToPadCacheValid = true;
	}
	//-----------------
	#endregion
}
