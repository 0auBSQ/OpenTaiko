using System.Runtime.CompilerServices;

namespace OpenTaiko;

/// <summary>What the game decides for the engine and its Lua scripts.</summary>
internal static class EngineSetup {
	[ModuleInitializer]
	internal static void Install() {
		EngineHost.Current = new EngineHost {
			Running = () => OpenTaiko.app != null,
			Quality3D = () => OpenTaiko.ConfigIni?.nQuality3D ?? 0,
			DeltaTime = () => OpenTaiko.FPS.DeltaTime,
			FramesPerSecond = () => OpenTaiko.FPS.NowFPS,
			Input = () => OpenTaiko.InputManager,
			// no keys or mouse while a transition reveals the stage (CPad blocks the pad)
			InputBlocked = () => CStageTransition.BlocksInput,
			InputClock = () => SoundManager.PlayTimer?.msGetPreciseNowSoundTimerTime() ?? 0,
			Sound = () => Sounds,
			NetworkAllowed = () => OpenTaiko.ConfigIni?.bAllowLuaNetworkingConnections ?? true,
			AppFolder = () => OpenTaiko.strEXEFolder,
			WritePath = OpenTaiko.ResolveWritePath,
			SharedDataPath = DataPath.GetAbsoluteDataPath,
			MainFont = HPrivateFastFont.tInstantiateMainFont,
			BoxFont = HPrivateFastFont.tInstantiateBoxFont,
			NamedFont = HPrivateFastFont.tInstantiateFont,
			Error = LogNotification.PopError,
			Warning = LogNotification.PopWarning,
			LogAllocations = () => OpenTaiko.TraceAllocations,
			WriteBlocked = CLuaScript.BlockedInReadOnly,
			ShareTexture = ShareTexture,
			TextureOwners = TextureOwners,
		};
		LuaHost.Current = new LuaHost {
			Globals = GameGlobals.Register,
			Refresh = GameGlobals.Refresh,
			ModulePath = CSkin.Path,
			GlobalModulePath = CSkin.GlobalModulePath,
			IsGlobalModule = CSkin.IsGlobalModuleFolder,
			Library = () => $"{OpenTaiko.ConfigIni.strSystemSkinSubfolderFullName}Modules/Lib/?.lua",
			GlobalLibrary = GlobalLibrary,
			Stores = () => OpenTaiko.GlobalStores,
			Stages = (ns, fromGlobal) => LuaStageWrapper.GetStagesInNamespace(ns, fromGlobal)
				.Select(s => (s.customStageName!, s.IsGlobal, s.NamespaceInfo)),
		};
	}

	private static readonly BassSound Sounds = new() {
		Manager = () => OpenTaiko.SoundManager,
		FullPath = CSkin.Path,
		HoldsNewMusic = () => CStageTransition.HoldsNewBgm,
	};

	// Global/Modules/Lib, then the one in the app bundle
	private static IEnumerable<string> GlobalLibrary() {
		yield return Path.Combine(CSkin.GlobalModulesFolder("Lib"), "?.lua").Replace('\\', '/');
		if (OpenTaiko.strBundleFolder != null)
			yield return Path.Combine(OpenTaiko.strBundleFolder, "Global", "Modules", "Lib", "?.lua").Replace('\\', '/');
	}

	private static void ShareTexture(string key, Texture texture) {
		var store = OpenTaiko.GlobalStores.SharedTextures;
		if (!store.TryGetValue(key, out var shared)) store[key] = shared = new LuaSharedResource<Texture>();
		shared.Adopt(texture);
	}

	private static IEnumerable<(CTexture? texture, string owner)> TextureOwners() {
		foreach (var script in CLuaScript.listScripts.ToArray()) {
			string label = script.strScriptShort;
			foreach (var tex in script.TextureList) yield return (tex._texture, label + " TextureList");
			foreach (var cv in script.CanvasList) yield return (cv._texture, label + " CanvasList");
			foreach (var video in script.All<Video>()) yield return (video._tmpTex, label + " VideoList");
			foreach (var scene in script.Scene3DList) {
				yield return (scene._canvas?._texture, label + " Scene3DList color");
				foreach (var pair in scene._rttCanvases) yield return (pair.Value._texture, label + " reflection " + pair.Key);
			}
		}
		if (OpenTaiko.Tx == null) yield break;
		foreach (var field in typeof(TextureLoader).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)) {
			if (field.FieldType == typeof(CTexture)) yield return (field.GetValue(OpenTaiko.Tx) as CTexture, "Tx." + field.Name);
			else if (field.FieldType == typeof(CTexture[]) && field.GetValue(OpenTaiko.Tx) is CTexture[] list)
				for (int i = 0; i < list.Length; i++) yield return (list[i], $"Tx.{field.Name}[{i}]");
		}
	}
}
