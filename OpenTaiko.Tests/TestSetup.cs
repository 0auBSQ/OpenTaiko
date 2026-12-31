using System.Runtime.CompilerServices;

namespace OpenTaikoTests {
	// the game's engine setup, also for tests that only touch the engine
	internal static class TestSetup {
		[ModuleInitializer]
		internal static void Run() => RuntimeHelpers.RunModuleConstructor(typeof(OpenTaiko.OpenTaiko).Module.ModuleHandle);
	}
}
