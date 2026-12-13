using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using FDK;
using OpenTaiko;
using IMouse = Silk.NET.Input.IMouse;
using ScrollWheel = Silk.NET.Input.ScrollWheel;
using Xunit;

namespace OpenTaikoTests;

[CollectionDefinition("input allocation", DisableParallelization = true)]
public class InputAllocationCollection { }

[Collection("input allocation")]
public class InputDeviceLookupTests {
	public class MouseProxy : DispatchProxy {
		public Vector2 Position;
		protected override object? Invoke(MethodInfo? method, object?[]? args) => method?.Name switch {
			"get_Name" => "test mouse",
			"get_Position" => Position,
			_ => null,
		};
	}

	[Fact]
	public void OnlyActualMovementOrScrollRestoresMouseOwnership() {
		var device = DispatchProxy.Create<IMouse, MouseProxy>();
		var proxy = (MouseProxy)device;
		using var mouse = new CInputMouse(device);
		var keyboard = new TestDevice(InputDeviceType.Keyboard, 0, "keyboard");
		using var manager = new CInputManager(new IInputDevice[] { keyboard, mouse });
		var move = typeof(CInputMouse).GetMethod("Mouse_MouseMove", BindingFlags.Instance | BindingFlags.NonPublic)!;
		var scroll = typeof(CInputMouse).GetMethod("Mouse_Scroll", BindingFlags.Instance | BindingFlags.NonPublic)!;

		proxy.Position = new Vector2(50, 50);
		move.Invoke(mouse, new object[] { device, proxy.Position });
		manager.Polling();
		Assert.False(manager.MouseActive);
		proxy.Position = new Vector2(60, 50);
		move.Invoke(mouse, new object[] { device, proxy.Position });
		manager.Polling();
		Assert.True(manager.MouseActive);
		keyboard.InputEvents.Add(new STInputEvent { Pressed = true });
		manager.Polling();
		keyboard.InputEvents.Clear();
		move.Invoke(mouse, new object[] { device, proxy.Position });
		manager.Polling();
		Assert.False(manager.MouseActive);
		foreach (float x in new[] { 61, 63, 60, 57 }) {   // a nudge leaves the focus to the keys
			proxy.Position = new Vector2(x, 50);
			move.Invoke(mouse, new object[] { device, proxy.Position });
			manager.Polling();
			Assert.False(manager.MouseActive);
		}
		proxy.Position = new Vector2(68, 50);
		move.Invoke(mouse, new object[] { device, proxy.Position });
		manager.Polling();
		Assert.True(manager.MouseActive);
		keyboard.InputEvents.Add(new STInputEvent { Pressed = true });
		manager.Polling();
		keyboard.InputEvents.Clear();
		Assert.False(manager.MouseActive);
		scroll.Invoke(mouse, new object[] { device, new ScrollWheel(0, 1) });
		manager.Polling();
		Assert.True(manager.MouseActive);
		Assert.Equal((0.0, 1.0), mouse.TakeScroll());
		Assert.Equal((0.0, 0.0), mouse.TakeScroll());
	}

	private sealed class TestDevice(InputDeviceType type, int id, string guid) : IInputDevice {
		public InputDeviceType CurrentType => type;
		public string GUID => guid;
		public int ID { get; set; } = id;
		public string Name => guid;
		public bool Available { get; set; }
		public bool Pressing { get; set; }
		public List<STInputEvent> InputEvents { get; } = new();
		public void Polling(bool accumulate = false) { }
		public bool KeyAvailable(int key) => Available;
		public bool KeyPressed(int key) => key == 7;
		public bool KeyPressing(int key) => Pressing;
		public bool KeyReleased(int key) => false;
		public void Dispose() { }
	}

	private static void AssertNoAllocations(Action action) {
		for (int index = 0; index < 1000; index++) action();
		long before = GC.GetAllocatedBytesForCurrentThread();
		for (int index = 0; index < 10000; index++) action();
		Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
	}

	[Fact]
	public void MouseOwnershipPersistsUntilAnotherDeviceIsUsed() {
		var mouse = new TestDevice(InputDeviceType.Mouse, 0, "mouse");
		var keyboard = new TestDevice(InputDeviceType.Keyboard, 0, "keyboard");
		using var manager = new CInputManager(new IInputDevice[] { keyboard, mouse });

		Assert.False(manager.MouseActive);
		mouse.InputEvents.Add(new STInputEvent { Pressed = true });
		manager.Polling();
		Assert.True(manager.MouseActive);
		mouse.InputEvents.Clear();
		keyboard.InputEvents.Add(new STInputEvent { Pressed = true });
		manager.Polling();
		Assert.False(manager.MouseActive);
		keyboard.InputEvents.Clear();
		manager.Polling();
		manager.Polling();
		Assert.False(manager.MouseActive);
		mouse.InputEvents.Add(new STInputEvent { Pressed = true });
		manager.Polling();
		Assert.True(manager.MouseActive);
	}

	[Fact]
	public void FindDeviceReturnsFirstMatchingTypeAndIdentity() {
		var first = new TestDevice(InputDeviceType.Keyboard, 1, "keyboard");
		var duplicate = new TestDevice(InputDeviceType.Keyboard, 1, "keyboard");
		var other = new TestDevice(InputDeviceType.Gamepad, 1, "gamepad");
		using var manager = new CInputManager(new IInputDevice[] { first, duplicate, other });

		Assert.Same(first, manager.FindDevice(InputDeviceType.Keyboard, 1));
		Assert.Same(first, manager.FindDevice(InputDeviceType.Keyboard, "keyboard"));
		Assert.Same(other, manager.FindDevice(InputDeviceType.Gamepad, 1));
		Assert.Null(manager.FindDevice(InputDeviceType.Gamepad, 2));
		Assert.Null(manager.FindDevice(InputDeviceType.Keyboard, "gamepad"));
		AssertNoAllocations(() => manager.FindDevice(InputDeviceType.Keyboard, 1));
	}

	[Fact]
	public void DeviceAndReleaseQueriesAvoidIteratorAllocations() {
		var keyboard = new TestDevice(InputDeviceType.Keyboard, 9786, "keyboard") { Available = true };
		using var manager = new CInputManager(new IInputDevice[] { keyboard });
		var config = new CConfigIni();
		var pad = new CPad(config, manager);
		var bindings = new[] {
			new CConfigIni.CKeyAssign.STKEYASSIGN(InputDeviceType.Keyboard, 9786, 7),
		};
		var playerBindings = config.KeyAssign[(int)EKeyConfigPart.Taiko][(int)EPad.LRed];
		playerBindings[0] = bindings[0];
		Func<IInputDevice?, int, bool> alwaysTrue = static (_, _) => true;

		Assert.Same(keyboard, StKeyAssignExtension.GetDevice(bindings, manager));
		Assert.Same(keyboard, StKeyAssignExtension.GetDevice(bindings, manager, alwaysTrue));
		Assert.True(StKeyAssignExtension.IsReleasing(bindings, manager));
		Assert.False(StKeyAssignExtension.IsReleasingExcludePlayer(bindings, 0, manager, pad));
		Assert.True(StKeyAssignExtension.IsReleasingExcludePlayer(bindings, null, manager, pad));
		keyboard.Pressing = true;
		Assert.False(StKeyAssignExtension.IsReleasing(bindings, manager));

		AssertNoAllocations(() => StKeyAssignExtension.GetDevice(bindings, manager));
		AssertNoAllocations(() => StKeyAssignExtension.GetDevice(bindings, manager, alwaysTrue));
		AssertNoAllocations(() => StKeyAssignExtension.IsReleasing(bindings, manager));
		AssertNoAllocations(() => StKeyAssignExtension.IsReleasingExcludePlayer(bindings, null, manager, pad));
	}

	[Fact]
	public void KeyAssignmentCheckPreservesOrderAndMissingDevices() {
		var keyboard = new TestDevice(InputDeviceType.Keyboard, 1, "keyboard");
		using var manager = new CInputManager(new IInputDevice[] { keyboard });
		var bindings = new[] {
			new CConfigIni.CKeyAssign.STKEYASSIGN(InputDeviceType.Gamepad, 2, 4),
			new CConfigIni.CKeyAssign.STKEYASSIGN(InputDeviceType.Keyboard, 1, 7),
			new CConfigIni.CKeyAssign.STKEYASSIGN(InputDeviceType.Keyboard, 1, 8),
		};
		var calls = new List<(IInputDevice? device, int code)>();
		bool matched = StKeyAssignExtension.IsInput(bindings, manager, (device, code) => {
			calls.Add((device, code));
			return device?.KeyPressed(code) ?? false;
		});

		Assert.True(matched);
		Assert.Equal(new[] { ((IInputDevice?)null, 4), (keyboard, 7) }, calls);
		Assert.False(StKeyAssignExtension.IsInput(bindings, null, (_, _) => throw new Exception()));
		Assert.True(StKeyAssignExtension.IsInput(bindings, manager, (device, _) => device == null));
		Func<IInputDevice?, int, bool> predicate = static (device, code) => device?.KeyPressed(code) ?? false;
		AssertNoAllocations(() => StKeyAssignExtension.IsInput(bindings, manager, predicate));
	}

	[Fact]
	public void PadCacheIsReusedAndRebuiltAfterInvalidation() {
		var config = new CConfigIni();
		using var manager = new CInputManager(Array.Empty<IInputDevice>());
		var pad = new CPad(config, manager);
		var bindings = config.KeyAssign[(int)EKeyConfigPart.Taiko][(int)EPad.LRed];
		bindings[0] = new CConfigIni.CKeyAssign.STKEYASSIGN(InputDeviceType.Keyboard, 9786, 345);

		Assert.True(pad.IsUsedByPlayer(InputDeviceType.Keyboard, 9786, 345, 0));
		bindings[0].Code = 346;
		Assert.True(pad.IsUsedByPlayer(InputDeviceType.Keyboard, 9786, 345, 0));
		Assert.False(pad.IsUsedByPlayer(InputDeviceType.Keyboard, 9786, 346, 0));

		pad.InvalidateInputToPadCache();
		Assert.False(pad.IsUsedByPlayer(InputDeviceType.Keyboard, 9786, 345, 0));
		Assert.True(pad.IsUsedByPlayer(InputDeviceType.Keyboard, 9786, 346, 0));
		AssertNoAllocations(() => pad.IsUsedByPlayer(InputDeviceType.Keyboard, 9786, 346, 0));
	}

	[Fact]
	public void SharedKeyMappingsAreUniqueAndSorted() {
		var config = new CConfigIni();
		var keyboard = new TestDevice(InputDeviceType.Keyboard, 9786, "keyboard");
		keyboard.InputEvents.Add(new STInputEvent { nKey = 7, Pressed = true, nTimeStamp = 10 });
		using var manager = new CInputManager(new IInputDevice[] { keyboard });
		var pad = new CPad(config, manager);
		var left = config.KeyAssign[(int)EKeyConfigPart.Taiko][(int)EPad.LRed];
		var right = config.KeyAssign[(int)EKeyConfigPart.Taiko][(int)EPad.RRed];
		left[0] = left[1] = right[0] = new CConfigIni.CKeyAssign.STKEYASSIGN(InputDeviceType.Keyboard, 9786, 7);

		var events = pad.GetEvents(EKeyConfigPart.Taiko);
		Assert.Equal(2, events.Count);
		Assert.Equal(EPad.LRed, events[0].pad);
		Assert.Equal(EPad.RRed, events[1].pad);
	}

	[Fact]
	public void ExcludingPlayerSkipsTheirBindingsWithoutAllocating() {
		var config = new CConfigIni();
		var keyboard = new TestDevice(InputDeviceType.Keyboard, 9786, "keyboard");
		using var manager = new CInputManager(new IInputDevice[] { keyboard });
		var pad = new CPad(config, manager);
		var gameplay = config.KeyAssign[(int)EKeyConfigPart.Taiko][(int)EPad.LRed];
		gameplay[0] = new CConfigIni.CKeyAssign.STKEYASSIGN(InputDeviceType.Keyboard, 9786, 7);
		var bindings = new[] { gameplay[0] };
		Func<IInputDevice?, int, bool> predicate = static (device, code) => device?.KeyPressed(code) ?? false;

		Assert.False(StKeyAssignExtension.IsInputExcludePlayer(bindings, 0, manager, pad, predicate));
		Assert.True(StKeyAssignExtension.IsInputExcludePlayer(bindings, null, manager, pad, predicate));
		Assert.True(StKeyAssignExtension.IsInputExcludePlayer(bindings, 1, manager, pad, predicate));
		AssertNoAllocations(() => StKeyAssignExtension.IsInputExcludePlayer(bindings, 0, manager, pad, predicate));
	}
}
