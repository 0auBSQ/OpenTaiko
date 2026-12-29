using System;
using System.Collections.Generic;
using System.IO;
using FDK;

namespace OpenTaiko;

/// <summary>
/// Builds the <see cref="CLuaConfigModel"/> (the option schema) for the Lua config_ui ROActivity, mirroring the
/// fields + side effects of the old <c>CActConfigList.tConfigIniRecord_*</c>. Each option's mutator writes the
/// <c>OpenTaiko.ConfigIni</c> field LIVE (plus immediate effects: language re-localize, deadzone, broadcasting,
/// window/vsync flags, time-stretch). Skin/render-resolution/sound-device changes are written live but their
/// heavy reload/rebuild is deferred to <see cref="CStageConfig.DeActivate"/> (snapshot compare). Saving to disk
/// happens on stage exit via the existing <c>tExport</c>.
/// </summary>
public static class CConfigOptionBuilder {
	// Set by the iOS host to open the native touch drum shape editor.
	public static Action? iOSTouchShapeEditor;

	// Settings strings come from the global game translations (Lang/*/lang.json). Anything NOT defined there
	// (e.g. settings strings authored per-skin) falls back to the active skin's theme translations
	// (System/<skin>/Locales/<lang>/ via CSkinLocaleManager), so a skin can localize its own settings.
	internal static string L(string k) {
		var lang = CLangManager.LangInstance;
		if (lang != null && lang.HasString(k)) return lang.GetString(k);
		var skin = OpenTaiko.Databases?.SkinLocaleManager;
		if (skin != null) {
			string s = skin.GetString(k);
			if (s != null && !s.StartsWith("[LOCALE NOT FOUND", StringComparison.Ordinal)) return s;
		}
		return lang != null ? lang.GetString(k) : k;
	}

	/// <summary>Like <see cref="L(string)"/> but, when neither the global Lang nor the active skin locale defines
	/// <paramref name="k"/>, returns the English <paramref name="fallback"/> (instead of a "KEY NOT FOUND" placeholder).
	/// Used for the menu chrome — section/group headers and value words — that lives in the SKIN locale, so a skin
	/// without those keys still shows readable English rather than a raw key.</summary>
	internal static string L(string k, string fallback) {
		var lang = CLangManager.LangInstance;
		if (lang != null && lang.HasString(k)) return lang.GetString(k);
		var skin = OpenTaiko.Databases?.SkinLocaleManager;
		if (skin != null) {
			string s = skin.GetString(k);
			if (s != null && !s.StartsWith("[LOCALE NOT FOUND", StringComparison.Ordinal)) return s;
		}
		return fallback;
	}

	public sealed class Hooks {
		public Action Refresh = () => { }; // any other settings or texts changed → rebuild model + push reload to Lua
		public Action<Action?> Calibration = onDone => { }; // launch the C# calibration tap-test
		public Action ReloadSongs = () => { };
		public Action ApplyPipeWire = () => { }; // reopen the sound device soon
		public Action HardReloadSongs = () => { };
		public Action ImportScore = () => { };
	}

	// the sorted skin subfolder list parallel to the skin chooser's choices (so index → folder)
	private static string[] _skinSubFolders = Array.Empty<string>();

	private static void AddPipeWireOptions(List<CLuaConfigOption> options, string section, CConfigIni cfg, Hooks hooks) {
		var outputs = PipeWireOutputs.Known;
		var names = outputs.Select(output => output.Name).Prepend("").ToList();
		var labels = PipeWireOutputs.Labels(outputs).Prepend(L("SETTINGS_SYSTEM_PIPEWIREOUTPUT_DEFAULT")).ToList();
		if (!names.Contains(cfg.sPipeWireTarget)) {   // not plugged in, or not listed yet
			names.Add(cfg.sPipeWireTarget);
			labels.Add(cfg.sPipeWireTarget);
		}
		int current = names.IndexOf(cfg.sPipeWireTarget);
		options.Add(CLuaConfigOption.Choice_("System", section, L("SETTINGS_SYSTEM_PIPEWIREOUTPUT"),
			$"{L("SETTINGS_SYSTEM_PIPEWIREOUTPUT_DESC")}\n\n{labels[current]}",   // too small to read in the option itself
			labels.ToArray(), current, idx => {
				cfg.sPipeWireTarget = names[idx];
				cfg.sPipeWireTargetPort = outputs.FirstOrDefault(output => output.Name == names[idx])?.Port ?? "";
				hooks.Refresh();   // the description names it
				hooks.ApplyPipeWire();
			}));

		int[] rates = PipeWireRates(cfg.nPipeWireSampleRate);
		options.Add(CLuaConfigOption.Choice_("System", section, L("SETTINGS_SYSTEM_PIPEWIRERATE"), L("SETTINGS_SYSTEM_PIPEWIRERATE_DESC"),
			rates.Select(rate => $"{rate} Hz").ToArray(), Array.IndexOf(rates, cfg.nPipeWireSampleRate), idx => {
				cfg.nPipeWireQuantum = SameLengthBuffer(cfg.nPipeWireQuantum, cfg.nPipeWireSampleRate, rates[idx]);
				cfg.nPipeWireSampleRate = rates[idx];
				hooks.Refresh();   // the buffers are shown in ms
				hooks.ApplyPipeWire();
			}));

		int[] buffers = PipeWireBuffers(cfg.nPipeWireSampleRate, cfg.nPipeWireQuantum);
		options.Add(CLuaConfigOption.Choice_("System", section, L("SETTINGS_SYSTEM_PIPEWIREBUFFER"), L("SETTINGS_SYSTEM_PIPEWIREBUFFER_DESC"),
			buffers.Select(frames => FormattableString.Invariant($"{frames * 1000.0 / cfg.nPipeWireSampleRate:0.0#} ms ({frames})")).ToArray(),
			Array.IndexOf(buffers, cfg.nPipeWireQuantum), idx => { cfg.nPipeWireQuantum = buffers[idx]; hooks.ApplyPipeWire(); }));

		options.Add(CLuaConfigOption.Toggle_("System", section, L("SETTINGS_SYSTEM_PIPEWIREFORCERATE"), L("SETTINGS_SYSTEM_PIPEWIREFORCERATE_DESC"),
			cfg.bPipeWireForceGraphRate, v => { cfg.bPipeWireForceGraphRate = v; hooks.ApplyPipeWire(); }));
	}

	internal static int[] PipeWireRates(int current)
		=> new[] { 44100, 48000, 88200, 96000, 176400, 192000, 352800, 384000, 705600, 768000, current }.Distinct().Order().ToArray();

	// powers of two from about 0.5 to 43 ms, and what Config.ini has
	internal static int[] PipeWireBuffers(int rate, int current) {
		int smallest = 32;
		while (smallest * 2000L < rate) smallest *= 2;
		return Enumerable.Range(0, 7).Select(i => smallest << i).Append(current).Distinct().Order().ToArray();
	}

	internal static int SameLengthBuffer(int frames, int oldRate, int newRate)
		=> PipeWireBuffers(newRate, 32).Where(size => size * 4000L >= newRate).MinBy(size => Math.Abs((double)size / newRate - (double)frames / oldRate));

	public static CLuaConfigModel Build(Hooks hooks) {
		var m = new CLuaConfigModel {
			Keys = new CLuaKeyConfigService(),
			Categories = new List<string> { "System", "Game", "Theme" },
			CategoryLabels = new List<string> { L("SETTINGS_SYSTEM"), L("SETTINGS_GAME"), L("SETTINGS_THEME") },
			CategoryDescs = new List<string> { L("SETTINGS_SYSTEM_DESC"), L("SETTINGS_GAME_DESC"), L("SETTINGS_THEME_DESC") },
		};
		var cfg = OpenTaiko.ConfigIni;
		var O = m.Options;

		// Localized SECTION headers. The Section string is BOTH the on-screen group header AND the Lua grouping key,
		// so we resolve it once here (skin locale via L(key, englishFallback)); options keep landing in the right
		// group because the resolved label is identical for every option in that section.
		string secSongs   = L("SETTINGS_SECTION_SONGS", "Songs & Maintenance");
		string secLang    = L("SETTINGS_SECTION_LANGUAGE", "Language");
		string secDisplay = L("SETTINGS_SECTION_DISPLAY", "Display & Window");
		string secBg      = L("SETTINGS_SECTION_BACKGROUND", "Background & Video");
		string secAudio   = L("SETTINGS_SECTION_AUDIO", "Audio");
		string secVolume  = L("SETTINGS_SECTION_VOLUME", "Volume");
		string secChars   = L("SETTINGS_SECTION_CHARACTERS", "Characters & HUD");
		string secIntegr  = L("SETTINGS_SECTION_INTEGRATIONS", "Integrations & Advanced");
		string secInput   = L("SETTINGS_SECTION_INPUT", "Input");
		string secGameplay = L("SETTINGS_SECTION_GAMEPLAY", "Gameplay");
		string secFeedback = L("SETTINGS_SECTION_FEEDBACK", "Display & Feedback");
		string secTiming  = L("SETTINGS_SECTION_TIMING", "Timing");
		string secAutoAi  = L("SETTINGS_SECTION_AUTOAI", "Auto & AI");
		string secUnlock  = L("SETTINGS_SECTION_UNLOCKABLES", "Unlockables");
		string secTraining = L("SETTINGS_SECTION_TRAINING", "Training");

		// ── SYSTEM ──────────────────────────────────────────────────────────────────
		const string SYS = "System";
		// Appearance: the skin/theme selector goes first (live-set, heavy reload deferred to exit).
		BuildSkinChooser(O, cfg);

		// Songs & Maintenance
		O.Add(CLuaConfigOption.Action_(SYS, secSongs,L("SETTINGS_SYSTEM_RELOADSONG"), L("SETTINGS_SYSTEM_RELOADSONG_DESC"), hooks.ReloadSongs));
		O.Add(CLuaConfigOption.Action_(SYS, secSongs,L("SETTINGS_SYSTEM_RELOADSONGCACHE"), L("SETTINGS_SYSTEM_RELOADSONGCACHE_DESC"), hooks.HardReloadSongs));
		O.Add(CLuaConfigOption.Action_(SYS, secSongs,L("SETTINGS_SYSTEM_IMPORTSCOREINI"), L("SETTINGS_SYSTEM_IMPORTSCOREINI_DESC"), hooks.ImportScore));
		if (OperatingSystem.IsIOS() || OperatingSystem.IsAndroid())
			O.Add(CLuaConfigOption.Action_(SYS, secSongs,
				L("SETTINGS_SYSTEM_RESETSOUNDTRACK", "Reset Soundtrack Download Choice"),
				L("SETTINGS_SYSTEM_RESETSOUNDTRACK_DESC", "Clear the saved \"Never\" choice. The soundtrack prompt will return on the next launch."),
				() => SoundtrackDownloader.ClearDeclinedState(OpenTaiko.strEXEFolder)));

		// Language (player count moved to Game; random-subfolder + dan/tower-hide are handled by the Lua song list now)
		O.Add(CLuaConfigOption.Choice_(SYS, secLang,L("SETTINGS_SYSTEM_LANGUAGE"), L("SETTINGS_SYSTEM_LANGUAGE_DESC"),
			CLangManager.Languages, CLangManager.langToInt(cfg.sLang), idx => {
				cfg.sLang = CLangManager.intToLang(idx);
				CLangManager.langAttach(cfg.sLang);
				hooks.Refresh();
			}));

		// Display & Window
		string[] graphics = AvailableGraphicsDevices();
		O.Add(CLuaConfigOption.Choice_(SYS, secDisplay,L("SETTINGS_SYSTEM_GRAPHICSAPI"), L("SETTINGS_SYSTEM_GRAPHICSAPI_DESC"),
			graphics, Math.Max(0, Array.IndexOf(graphics, GraphicsName(cfg.nGraphicsDeviceType))),
			idx => cfg.nGraphicsDeviceType = GraphicsInt(graphics[idx])));
		O.Add(CLuaConfigOption.Choice_(SYS, secDisplay,L("SETTINGS_SYSTEM_WINDOWMODE"), L("SETTINGS_SYSTEM_WINDOWMODE_DESC"),
			new[] { L("SETTINGS_SYSTEM_WINDOWMODE_WINDOWED"), L("SETTINGS_SYSTEM_WINDOWMODE_FULLSCREEN"), L("SETTINGS_SYSTEM_WINDOWMODE_BORDERLESS") },
			cfg.nWindowMode, idx => { cfg.nWindowMode = idx; OpenTaiko.app.bSwitchFullScreenAtNextFrame = true; }));
		// Render resolution (from the current skin's Resolutions)
		{
			var res = OpenTaiko.Skin.Resolutions;
			var labels = new string[res.Count];
			int cur = 0;
			for (int i = 0; i < res.Count; i++) {
				int rw = (int)Math.Round(OpenTaiko.Skin.Resolution[0] * res[i].val);
				int rh = (int)Math.Round(OpenTaiko.Skin.Resolution[1] * res[i].val);
				labels[i] = res[i].label + " (" + rw + "x" + rh + ")";
				if (Math.Abs(res[i].val - cfg.fRenderScale) < 1e-4) cur = i;
			}
			O.Add(CLuaConfigOption.Choice_(SYS, secDisplay,L("SETTINGS_SYSTEM_RESOLUTION"), L("SETTINGS_SYSTEM_RESOLUTION_DESC"),
				labels, cur, idx => { idx = Math.Clamp(idx, 0, res.Count - 1); cfg.fRenderScale = (float)res[idx].val; }));
		}
		O.Add(CLuaConfigOption.Choice_(SYS, secDisplay,L("SETTINGS_SYSTEM_QUALITY3D"), L("SETTINGS_SYSTEM_QUALITY3D_DESC"),
			new[] { L("SETTINGS_SYSTEM_QUALITY3D_AUTO"), L("SETTINGS_SYSTEM_QUALITY3D_LOW"), L("SETTINGS_SYSTEM_QUALITY3D_MEDIUM"), L("SETTINGS_SYSTEM_QUALITY3D_HIGH"), L("SETTINGS_SYSTEM_QUALITY3D_ULTRA") },
			cfg.nQuality3D, idx => cfg.nQuality3D = idx));
		// One framerate control per platform: iOS caps FPS (60 vs the display's max), desktop toggles VSync.
		if (OperatingSystem.IsIOS() || OperatingSystem.IsAndroid())
			O.Add(CLuaConfigOption.Choice_(SYS, secDisplay,L("SETTINGS_SYSTEM_FRAMERATE"), L("SETTINGS_SYSTEM_FRAMERATE_DESC"),
				new[] { "60 FPS", "Unlimited" }, cfg.biOSUnlimitedFrameRate ? 1 : 0,
				idx => cfg.biOSUnlimitedFrameRate = idx == 1));
		else
			O.Add(CLuaConfigOption.Toggle_(SYS, secDisplay,L("SETTINGS_SYSTEM_VSYNC"), L("SETTINGS_SYSTEM_VSYNC_DESC"),
				cfg.bEnableVSync, v => { cfg.bEnableVSync = v; OpenTaiko.app.bSwitchVSyncAtTheNextFrame = true; }));
		// iOS only: resize the on-screen Don drum circle (radius as % of screen width).
		if (OperatingSystem.IsIOS() || OperatingSystem.IsAndroid())
			O.Add(CLuaConfigOption.Int_(SYS, secDisplay,L("SETTINGS_SYSTEM_TOUCHDRUMSIZE", "Touch Drum Size"), L("SETTINGS_SYSTEM_TOUCHDRUMSIZE_DESC", "Radius of the Don drum circle as % of screen width."),
				cfg.nTouchDrumVisual, 10, 50, 1, v => cfg.nTouchDrumVisual = v));
		// iOS only: fade or hide the on-screen drum overlay.
		if (OperatingSystem.IsIOS())
			O.Add(CLuaConfigOption.Int_(SYS, secDisplay,L("SETTINGS_SYSTEM_TOUCHDRUMOPACITY", "Touch Drum Opacity"), L("SETTINGS_SYSTEM_TOUCHDRUMOPACITY_DESC", "Opacity of the on-screen drum overlay as a percentage. 100 is solid, 0 hides it."),
				cfg.nTouchDrumOpacity, 0, 100, 5, v => cfg.nTouchDrumOpacity = v));
		// iOS only: draw custom touch drum areas instead of using the circle.
		if (OperatingSystem.IsIOS())
			O.Add(CLuaConfigOption.Action_(SYS, secDisplay,L("SETTINGS_SYSTEM_TOUCHDRUMSHAPE", "Touch Drum Shape"), L("SETTINGS_SYSTEM_TOUCHDRUMSHAPE_DESC", "Draw custom Don areas for the touch drum. Everything outside them is Ka."),
				() => iOSTouchShapeEditor?.Invoke()));
		O.Add(CLuaConfigOption.Int_(SYS, secDisplay,L("SETTINGS_SYSTEM_LANEOPACITY"), L("SETTINGS_SYSTEM_LANEOPACITY_DESC"),
			cfg.nBackgroundTransparency, 0, 255, 5, v => cfg.nBackgroundTransparency = v));
		O.Add(CLuaConfigOption.Toggle_(SYS, secDisplay,L("SETTINGS_SYSTEM_FASTRENDER"), L("SETTINGS_SYSTEM_FASTRENDER_DESC"),
			cfg.FastRender, v => cfg.FastRender = v));
		O.Add(CLuaConfigOption.Toggle_(SYS, secDisplay,L("SETTINGS_SYSTEM_SIMPLEMODE"), L("SETTINGS_SYSTEM_SIMPLEMODE_DESC"),
			cfg.SimpleMode, v => cfg.SimpleMode = v));

		// Background & Video
		O.Add(CLuaConfigOption.Toggle_(SYS, secBg,L("SETTINGS_SYSTEM_BGMOVIE"), L("SETTINGS_SYSTEM_BGMOVIE_DESC"),
			cfg.bEnableAVI, v => cfg.bEnableAVI = v));
		O.Add(CLuaConfigOption.Choice_(SYS, secBg,L("SETTINGS_SYSTEM_BGMOVIEDISPLAY"), L("SETTINGS_SYSTEM_BGMOVIEDISPLAY_DESC"),
			new[] { L("SETTINGS_SYSTEM_BGMOVIEDISPLAY_NONE"), L("SETTINGS_SYSTEM_BGMOVIEDISPLAY_FULL"), L("SETTINGS_SYSTEM_BGMOVIEDISPLAY_MINI"), L("SETTINGS_SYSTEM_BGMOVIEDISPLAY_BOTH") },
			(int)cfg.eClipDispType, idx => cfg.eClipDispType = (EClipDispType)idx));
		O.Add(CLuaConfigOption.Toggle_(SYS, secBg,L("SETTINGS_SYSTEM_BGA"), L("SETTINGS_SYSTEM_BGA_DESC"),
			cfg.bEnableBGA, v => cfg.bEnableBGA = v));

		// Audio on Linux: BASS or PipeWire, and PipeWire's own settings (no other output is offered there)
		if (SoundManager.IsPipeWireAvailable)
			O.Add(CLuaConfigOption.Choice_(SYS, secAudio, L("SETTINGS_SYSTEM_LINUXAUDIO"), L("SETTINGS_SYSTEM_LINUXAUDIO_DESC"),
				new[] { "BASS", "PipeWire" }, cfg.bUsePipeWire ? 1 : 0, idx => { cfg.bUsePipeWire = idx == 1; hooks.Refresh(); hooks.ApplyPipeWire(); }));
		if (OpenTaiko.UsesPipeWire) AddPipeWireOptions(O, secAudio, cfg, hooks);

		// Audio
		if (OperatingSystem.IsWindows())
			O.Add(CLuaConfigOption.Choice_(SYS, secAudio,L("SETTINGS_SYSTEM_AUDIOPLAYBACK"), L("SETTINGS_SYSTEM_AUDIOPLAYBACK_DESC"),
				new[] { "Bass", "ASIO", "WASAPI Exclusive", "WASAPI Shared" }, cfg.nSoundDeviceType,
				idx => { if (cfg.nSoundDeviceType == idx) return; cfg.nSoundDeviceType = idx; hooks.Refresh(); }));
		// only the selected output's own settings are listed, and choosing another output lists its settings
		var output = SoundOutputOf(cfg.nSoundDeviceType);
		if (output == ESoundDeviceType.Bass)
			O.Add(CLuaConfigOption.Int_(SYS, secAudio,L("SETTINGS_SYSTEM_BASSBUFFER"), L("SETTINGS_SYSTEM_BASSBUFFER_DESC"),
				cfg.nBassBufferSizeMs, 0, 500, 1, v => cfg.nBassBufferSizeMs = v));
		if (output is ESoundDeviceType.ExclusiveWASAPI or ESoundDeviceType.SharedWASAPI)
			O.Add(CLuaConfigOption.Int_(SYS, secAudio,L("SETTINGS_SYSTEM_WASAPIBUFFER"), L("SETTINGS_SYSTEM_WASAPIBUFFER_DESC"),
				cfg.nWASAPIBufferSizeMs, 0, 500, 1, v => cfg.nWASAPIBufferSizeMs = v));
		if (output == ESoundDeviceType.ASIO) {
			var asio = CEnumerateAllAsioDevices.GetAllASIODevices();
			if (asio != null && asio.Length > 0)
				O.Add(CLuaConfigOption.Choice_(SYS, secAudio,L("SETTINGS_SYSTEM_ASIOPLAYBACK"), L("SETTINGS_SYSTEM_ASIOPLAYBACK_DESC"),
					asio, Math.Clamp(cfg.nASIODevice, 0, asio.Length - 1), idx => { cfg.nASIODevice = idx; hooks.Refresh(); }));
			AddAsioOptions(O, SYS, secAudio, cfg);
		}
		O.Add(CLuaConfigOption.Toggle_(SYS, secAudio,L("SETTINGS_SYSTEM_OSTIMER"), L("SETTINGS_SYSTEM_OSTIMER_DESC"),
			cfg.bUseOSTimer, v => cfg.bUseOSTimer = v));
		O.Add(CLuaConfigOption.Toggle_(SYS, secAudio,L("SETTINGS_SYSTEM_TIMESTRETCH"), L("SETTINGS_SYSTEM_TIMESTRETCH_DESC"),
			cfg.bTimeStretch, v => { cfg.bTimeStretch = v; SoundManager.bIsTimeStretch = v; }));
		O.Add(CLuaConfigOption.Toggle_(SYS, secAudio,L("SETTINGS_SYSTEM_SONGPLAYBACK"), L("SETTINGS_SYSTEM_SONGPLAYBACK_DESC"),
			cfg.bBGMPlayVoiceSound, v => cfg.bBGMPlayVoiceSound = v));
		if (!(OperatingSystem.IsIOS() || OperatingSystem.IsAndroid()))   // played without a mixer there
			O.Add(CLuaConfigOption.Toggle_(SYS, secAudio, L("SETTINGS_SYSTEM_OUTPUTLIMITER"), L("SETTINGS_SYSTEM_OUTPUTLIMITER_DESC"),
				cfg.OutputLimiter, v => MasterOutputLimiter.Enabled = cfg.OutputLimiter = v));

		// Volume
		O.Add(CLuaConfigOption.Int_(SYS, secVolume,L("SETTINGS_SYSTEM_MASTERVOL"), L("SETTINGS_SYSTEM_MASTERVOL_DESC"),
			cfg.MasterLevel, CSound.MinimumGroupLevel, CSound.MaximumGroupLevel, 1, v => cfg.MasterLevel = v));
		O.Add(CLuaConfigOption.Int_(SYS, secVolume,L("SETTINGS_SYSTEM_SEVOL"), L("SETTINGS_SYSTEM_SEVOL_DESC"),
			cfg.SoundEffectLevel, CSound.MinimumGroupLevel, CSound.MaximumGroupLevel, 1, v => cfg.SoundEffectLevel = v));
		O.Add(CLuaConfigOption.Int_(SYS, secVolume,L("SETTINGS_SYSTEM_VOICEVOL"), L("SETTINGS_SYSTEM_VOICEVOL_DESC"),
			cfg.VoiceLevel, CSound.MinimumGroupLevel, CSound.MaximumGroupLevel, 1, v => cfg.VoiceLevel = v));
		O.Add(CLuaConfigOption.Int_(SYS, secVolume,L("SETTINGS_SYSTEM_SONGPREVIEWVOL"), L("SETTINGS_SYSTEM_SONGPREVIEWVOL_DESC"),
			cfg.SongPreviewLevel, CSound.MinimumGroupLevel, CSound.MaximumGroupLevel, 1, v => cfg.SongPreviewLevel = v));
		O.Add(CLuaConfigOption.Int_(SYS, secVolume,L("SETTINGS_SYSTEM_SONGVOL"), L("SETTINGS_SYSTEM_SONGVOL_DESC"),
			cfg.SongPlaybackLevel, CSound.MinimumGroupLevel, CSound.MaximumGroupLevel, 1, v => cfg.SongPlaybackLevel = v));
		O.Add(CLuaConfigOption.Int_(SYS, secVolume,L("SETTINGS_SYSTEM_VOLINCREMENT"), L("SETTINGS_SYSTEM_VOLINCREMENT_DESC"),
			cfg.KeyboardSoundLevelIncrement, 1, 20, 1, v => cfg.KeyboardSoundLevelIncrement = v));


		// Characters & HUD
		O.Add(CLuaConfigOption.Toggle_(SYS, secChars,L("SETTINGS_SYSTEM_DISPLAYCHARA"), L("SETTINGS_SYSTEM_DISPLAYCHARA_DESC"), cfg.ShowChara, v => cfg.ShowChara = v));
		O.Add(CLuaConfigOption.Toggle_(SYS, secChars,L("SETTINGS_SYSTEM_DISPLAYDANCER"), L("SETTINGS_SYSTEM_DISPLAYDANCER_DESC"), cfg.ShowDancer, v => cfg.ShowDancer = v));
		O.Add(CLuaConfigOption.Toggle_(SYS, secChars,L("SETTINGS_SYSTEM_DISPLAYMOB"), L("SETTINGS_SYSTEM_DISPLAYMOB_DESC"), cfg.ShowMob, v => cfg.ShowMob = v));
		O.Add(CLuaConfigOption.Toggle_(SYS, secChars,L("SETTINGS_SYSTEM_DISPLAYRUNNER"), L("SETTINGS_SYSTEM_DISPLAYRUNNER_DESC"), cfg.ShowRunner, v => cfg.ShowRunner = v));
		O.Add(CLuaConfigOption.Toggle_(SYS, secChars,L("SETTINGS_SYSTEM_DISPLAYFOOTER"), L("SETTINGS_SYSTEM_DISPLAYFOOTER_DESC"), cfg.ShowFooter, v => cfg.ShowFooter = v));
		O.Add(CLuaConfigOption.Toggle_(SYS, secChars,L("SETTINGS_SYSTEM_DISPLAYPUCHI"), L("SETTINGS_SYSTEM_DISPLAYPUCHI_DESC"), cfg.ShowPuchiChara, v => cfg.ShowPuchiChara = v));

		// Integrations & Advanced
		O.Add(CLuaConfigOption.Toggle_(SYS, secIntegr,L("SETTINGS_SYSTEM_DISCORDRPC"), L("SETTINGS_SYSTEM_DISCORDRPC_DESC"), cfg.SendDiscordPlayingInformation, v => cfg.SendDiscordPlayingInformation = v));
		O.Add(CLuaConfigOption.Toggle_(SYS, secIntegr,L("SETTINGS_SYSTEM_LUANETWORKING"), L("SETTINGS_SYSTEM_LUANETWORKING_DESC"), cfg.bAllowLuaNetworkingConnections, v => cfg.bAllowLuaNetworkingConnections = v));
		O.Add(CLuaConfigOption.Toggle_(SYS, secIntegr,L("SETTINGS_SYSTEM_GAMEEVENTBROADCASTING"), L("SETTINGS_SYSTEM_GAMEEVENTBROADCASTING_DESC"), cfg.bEnableGameEventBroadcasting, v => { cfg.bEnableGameEventBroadcasting = v; RefreshBroadcasting(); }));
		O.Add(CLuaConfigOption.IntInput_(SYS, secIntegr, L("SETTINGS_SYSTEM_BROADCASTINGPORT"), L("SETTINGS_SYSTEM_BROADCASTINGPORT_DESC"), cfg.nGameEventBroadcastingPort, 0, 65535, v => { cfg.nGameEventBroadcastingPort = v; RefreshBroadcasting(); }));
		O.Add(CLuaConfigOption.Toggle_(SYS, secIntegr,L("SETTINGS_SYSTEM_AUTOSCREENSHOT"), L("SETTINGS_SYSTEM_AUTOSCREENSHOT_DESC"), cfg.bIsAutoResultCapture, v => cfg.bIsAutoResultCapture = v));
		O.Add(CLuaConfigOption.Toggle_(SYS, secIntegr,L("SETTINGS_SYSTEM_DEBUGMODE"), L("SETTINGS_SYSTEM_DEBUGMODE_DESC"), cfg.bDisplayDebugInfo, v => cfg.bDisplayDebugInfo = v));
		// iOS only: on-screen FPS/mem/stage debug overlay.
		if (OperatingSystem.IsIOS() || OperatingSystem.IsAndroid())
			O.Add(CLuaConfigOption.Toggle_(SYS, secIntegr,L("SETTINGS_SYSTEM_DEBUGHUD", "Debug HUD"), L("SETTINGS_SYSTEM_DEBUGHUD_DESC", "Show an on-screen FPS / memory / stage overlay. Off by default."),
				cfg.bShowDebugHud, v => cfg.bShowDebugHud = v));
		O.Add(CLuaConfigOption.Toggle_(SYS, secIntegr,L("SETTINGS_SYSTEM_LOG"), L("SETTINGS_SYSTEM_LOG_DESC"), cfg.bOutputLogs, v => cfg.bOutputLogs = v));

		// Input
		O.Add(CLuaConfigOption.KeyConfig_(SYS, secInput,L("SETTINGS_KEYASSIGN_SYSTEM"), L("SETTINGS_KEYASSIGN_SYSTEM_DESC"), "System", "system"));

		// ── GAME ────────────────────────────────────────────────────────────────────
		const string GAME = "Game";
		// Gameplay
		O.Add(CLuaConfigOption.Int_(GAME, secGameplay,L("SETTINGS_SYSTEM_PLAYERCOUNT"), L("SETTINGS_SYSTEM_PLAYERCOUNT_DESC"),
			cfg.nPlayerCount, 1, 5, 1, v => cfg.nPlayerCount = v));
		O.Add(CLuaConfigOption.Choice_(GAME, secGameplay,L("SETTINGS_GAME_DEFAULTDIFF"), L("SETTINGS_GAME_DEFAULTDIFF_DESC"),
			new[] { L("DIFF_EASY"), L("DIFF_NORMAL"), L("DIFF_HARD"), L("DIFF_EX"), L("DIFF_EXTRA"), L("DIFF_EXEXTRA") }, cfg.nDefaultCourse, idx => cfg.nDefaultCourse = idx));
		O.Add(CLuaConfigOption.Choice_(GAME, secGameplay,L("SETTINGS_GAME_SCOREMODE"), L("SETTINGS_GAME_SCOREMODE_DESC"),
			new[] { "TYPE-A", "TYPE-B", "TYPE-C" }, cfg.nScoreMode, idx => cfg.nScoreMode = idx));
		O.Add(CLuaConfigOption.Toggle_(GAME, secGameplay,L("SETTINGS_GAME_SHINUCHI"), L("SETTINGS_GAME_SHINUCHI_DESC"), cfg.ShinuchiMode, v => cfg.ShinuchiMode = v));
		O.Add(CLuaConfigOption.Toggle_(GAME, secGameplay,L("SETTINGS_GAME_NORMALGAUGE"), L("SETTINGS_GAME_NORMALGAUGE_DESC"), cfg.bForceNormalGauge, v => cfg.bForceNormalGauge = v));
		O.Add(CLuaConfigOption.Toggle_(GAME, secGameplay,L("SETTINGS_GAME_BIGNOTEJUDGE"), L("SETTINGS_GAME_BIGNOTEJUDGE_DESC"), cfg.bJudgeBigNotes, v => cfg.bJudgeBigNotes = v));
		O.Add(CLuaConfigOption.Toggle_(GAME, secGameplay,L("SETTINGS_GAME_NOTELOCK"), L("SETTINGS_GAME_NOTELOCK_DESC"), cfg.bTight, v => cfg.bTight = v));

		// Display & Feedback
		O.Add(CLuaConfigOption.Int_(GAME, secFeedback,L("SETTINGS_GAME_COMBODISPLAY"), L("SETTINGS_GAME_COMBODISPLAY_DESC"), cfg.nMinDisplayedCombo, 1, 99999, 1, v => cfg.nMinDisplayedCombo = v));
		O.Add(CLuaConfigOption.Toggle_(GAME, secFeedback,L("SETTINGS_GAME_SCOREDISPLAY"), L("SETTINGS_GAME_SCOREDISPLAY_DESC"), cfg.bJudgeCountDisplay, v => cfg.bJudgeCountDisplay = v));
		O.Add(CLuaConfigOption.Toggle_(GAME, secFeedback,L("SETTINGS_GAME_BRANCHGUIDE"), L("SETTINGS_GAME_BRANCHGUIDE_DESC"), cfg.bBranchGuide, v => cfg.bBranchGuide = v));
		O.Add(CLuaConfigOption.Choice_(GAME, secFeedback,L("SETTINGS_GAME_BRANCHANIME"), L("SETTINGS_GAME_BRANCHANIME_DESC"),
			new[] { "TYPE-A", "TYPE-B" }, cfg.nBranchAnime, idx => cfg.nBranchAnime = idx));

		// Timing & Input
		O.Add(CLuaConfigOption.Int_(GAME, secTiming,L("SETTINGS_GAME_GLOBALOFFSET"), L("SETTINGS_GAME_GLOBALOFFSET_DESC"), cfg.nGlobalOffsetMs, -9999, 9999, 1, v => cfg.nGlobalOffsetMs = v));
		O.Add(CLuaConfigOption.Action_(GAME, secTiming,L("SETTINGS_GAME_CALIBRATION"), L("SETTINGS_GAME_CALIBRATION_DESC"), hooks.Calibration, hooks.Refresh));
		O.Add(CLuaConfigOption.Int_(GAME, secTiming,L("SETTINGS_GAME_CONTROLLERDEADZONE"), L("SETTINGS_GAME_CONTROLLERDEADZONE_DESC"), cfg.nControllerDeadzone, 10, 90, 1,
			v => { cfg.nControllerDeadzone = v; OpenTaiko.InputManager.Deadzone = v / 100.0f; }));

		// Auto & AI
		O.Add(CLuaConfigOption.Int_(GAME, secAutoAi,L("SETTINGS_GAME_AUTOROLL"), L("SETTINGS_GAME_AUTOROLL_DESC"), cfg.nRollsPerSec, -1, 1000, 1, v => cfg.nRollsPerSec = v));
		O.Add(CLuaConfigOption.Int_(GAME, secAutoAi, L("SETTINGS_GAME_AUTOBALLOON"), L("SETTINGS_GAME_AUTOBALLOON_DESC"), cfg.nBalloonHitsPerSec, -1, 1000, 1, v => cfg.nBalloonHitsPerSec = v));
		O.Add(CLuaConfigOption.Int_(GAME, secAutoAi,L("SETTINGS_GAME_AILEVEL"), L("SETTINGS_GAME_AILEVEL_DESC"), cfg.nDefaultAILevel, 1, 10, 1,
			v => { cfg.nDefaultAILevel = v; for (int i = 0; i < 2; i++) OpenTaiko.NamePlate.tNamePlateRefreshTitles(i); }));
		O.Add(CLuaConfigOption.Toggle_(GAME, secAutoAi, L("SETTINGS_GAME_AUTOCANSKIPHIT"), L("SETTINGS_GAME_AUTOCANSKIPHIT_DESC"), cfg.bTaikoAutoCanSkipHit, v => cfg.bTaikoAutoCanSkipHit = v));

		// Unlockables
		O.Add(CLuaConfigOption.Toggle_(GAME, secUnlock,L("SETTINGS_GAME_IGNORESONGUNLOCKABLES"), L("SETTINGS_GAME_IGNORESONGUNLOCKABLES_DESC"), cfg.bIgnoreSongUnlockables, v => cfg.bIgnoreSongUnlockables = v));

		// Training
		O.Add(CLuaConfigOption.Int_(GAME, secTraining,L("SETTINGS_TRAINING_SKIPCOUNT"), L("SETTINGS_TRAINING_SKIPCOUNT_DESC"), cfg.TokkunSkipMeasures, 1, 99, 1, v => cfg.TokkunSkipMeasures = v));
		O.Add(CLuaConfigOption.Int_(GAME, secTraining,L("SETTINGS_TRAINING_JUMPINTERVAL"), L("SETTINGS_TRAINING_JUMPINTERVAL_DESC"), cfg.TokkunMashInterval, 1, 9999, 1, v => cfg.TokkunMashInterval = v));

		// Input
		O.Add(CLuaConfigOption.KeyConfig_(GAME, secInput,L("SETTINGS_KEYASSIGN_GAME"), L("SETTINGS_KEYASSIGN_GAME_DESC"), "Taiko", "drums"));
		O.Add(CLuaConfigOption.KeyConfig_(GAME, secInput,L("SETTINGS_KEYASSIGN_TRAINING"), L("SETTINGS_KEYASSIGN_TRAINING_DESC"), "Taiko", "training"));

		// ── THEME (dynamic, per-skin) ────────────────────────────────────────────────
		BuildThemeOptions(O);

		return m;
	}

	private static void BuildSkinChooser(List<CLuaConfigOption> O, CConfigIni cfg) {
		// the System skins are already checked; a box.def skin too old for this version is left out
		var folders = (OpenTaiko.Skin.strSystemSkinSubfolders ?? [])
			.Concat((OpenTaiko.Skin.strBoxDefSkinSubfolders ?? []).Where(OpenTaiko.Skin.bIsValid))
			.ToArray();
		Array.Sort(folders);
		_skinSubFolders = folders;
		string[] names = CSkin.GetSkinName(folders);
		// Per-skin preview thumbnail (parallel to names/folders, so it lines up with the chooser index). Folders are
		// absolute and already end with a directory separator. We do NOT File.Exists-check here: the Lua preview pane
		// gates drawing on the texture's width, so a skin missing this file simply shows no thumbnail.
		var thumbs = new string[folders.Length];
		for (int i = 0; i < folders.Length; i++)
			thumbs[i] = folders[i] + "Graphics" + Path.DirectorySeparatorChar + "1_Title" + Path.DirectorySeparatorChar + "Background.png";
		int cur = Array.BinarySearch(folders, OpenTaiko.Skin.GetCurrentSkinSubfolderFullName(true));
		if (cur < 0) cur = 0;
		O.Add(CLuaConfigOption.Choice_("System", L("SETTINGS_SECTION_APPEARANCE", "Appearance"), L("SETTINGS_SYSTEM_SKIN"), L("SETTINGS_SYSTEM_SKIN_DESC"),
			names, cur, idx => {
				idx = Math.Clamp(idx, 0, _skinSubFolders.Length - 1);
				cfg.strSystemSkinSubfolderFullName = _skinSubFolders[idx];
				OpenTaiko.Skin.SetCurrentSkinSubfolderFullName(cfg.strSystemSkinSubfolderFullName, true);
			}, thumbs));
	}

	private static void BuildThemeOptions(List<CLuaConfigOption> O) {
		var db = OpenTaiko.Databases?.DBThemeSettings;
		if (db == null) return;
		string secThemeSettings = L("SETTINGS_SECTION_THEME", "Theme Settings");
		long repSaveId = OpenTaiko.SaveFileInstances[0]?.data?.SaveId ?? 0L;

		void Persist(CThemeSettingDef def, string valueStr) {
			if (def.IsSaveScoped) {
				foreach (var sf in OpenTaiko.SaveFileInstances)
					if (sf?.data != null) db.SetSettingForSave(def.Id, sf.data.SaveId, valueStr);
			} else db.SetSetting(def.Id, valueStr);
		}

		// the notes and judges packs come first, each choice listed when the skin has two packs of its kind or more
		string secPacks = L("SETTINGS_SECTION_NOTESSKINS", "Notes Skins");
		foreach (var (kind, key, fallback) in new[] {
			(CNotesSkins.EKind.Taiko, "SETTINGS_NOTESSKIN_TAIKO", "Notes (Taiko)"),
			(CNotesSkins.EKind.Bongo, "SETTINGS_NOTESSKIN_BONGO", "Notes (Bongo)"),
			(CNotesSkins.EKind.Judges, "SETTINGS_JUDGESSKIN", "Judges"),
		}) {
			var packs = CNotesSkins.Packs(kind);
			if (packs.Count < 2) continue;
			O.Add(CLuaConfigOption.Choice_("Theme", secPacks, L(key, fallback), L(key + "_DESC", ""),
				packs.Select(p => p.Name).ToArray(), CNotesSkins.SelectedIndex(kind),
				idx => {
					CNotesSkins.Select(kind, idx);
					OpenTaiko.Tx.LoadNotesSkinTextures();
				},
				packs.Select(p => CNotesSkins.PreviewPath(kind, p)).ToArray()));
		}

		// the page lists each section's settings together, sections in the order they first appear
		var sections = new List<string>();
		var bySection = new Dictionary<string, List<CThemeSettingDef>>();
		foreach (var def in db.Definitions) {
			if (def.Hidden) continue;   // read and written by the skin itself
			string sec = db.SectionLabel(def);
			if (string.IsNullOrWhiteSpace(sec)) sec = secThemeSettings;
			if (!bySection.TryGetValue(sec, out var list)) { list = new List<CThemeSettingDef>(); bySection[sec] = list; sections.Add(sec); }
			list.Add(def);
		}

		var keyRows = new List<(CThemeSettingDef def, CLuaConfigOption opt)>();
		foreach (var section in sections)
		foreach (var def in bySection[section]) {
			string secThemeSettings_ = section;
			string label = def.Label.GetString(def.Id);
			string desc = def.Description.GetString("");
			string stored = def.IsSaveScoped ? db.GetSettingForSave(def.Id, repSaveId) : db.GetSetting(def.Id);
			switch (def.Type.ToLowerInvariant()) {
				case "key": {
						// one keyboard key per setting; binding a key already held by another key setting frees it there
						var opt = CLuaConfigOption.Key_("Theme", secThemeSettings_, label, desc, stored, v => {
							Persist(def, v);
							if (v == "") return;
							foreach (var (odef, oopt) in keyRows)
								if (odef != def && string.Equals(oopt.KeyName, v, StringComparison.OrdinalIgnoreCase)) {
									oopt.ClearKeySilently(); Persist(odef, "");
								}
						});
						keyRows.Add((def, opt));
						O.Add(opt);
						break;
					}
				case "bool":
					O.Add(CLuaConfigOption.Toggle_("Theme", secThemeSettings_, label, desc,
						stored == "1" || string.Equals(stored, "true", StringComparison.OrdinalIgnoreCase),
						v => Persist(def, v ? "1" : "0")));
					break;
				case "int":
					O.Add(CLuaConfigOption.Int_("Theme", secThemeSettings_, label, desc,
						int.TryParse(stored, out int iv) ? iv : def.DefaultInt, (int)def.Min, (int)def.Max, Math.Max(1, def.Step),
						v => Persist(def, v.ToString())));
					break;
				case "double": {
						int scale = 100;
						double dv = double.TryParse(stored, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : def.DefaultDouble;
						O.Add(CLuaConfigOption.Int_("Theme", secThemeSettings_, label, desc,
							(int)Math.Round(dv * scale), (int)Math.Round(def.Min * scale), (int)Math.Round(def.Max * scale), 1,
							v => Persist(def, (v / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)),
							o => (o.Value / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
						break;
					}
				case "enum":
					if (def.Options != null && def.Options.Length > 0)
						O.Add(CLuaConfigOption.Choice_("Theme", secThemeSettings_, label, desc, def.Options,
							Math.Max(0, Array.IndexOf(def.Options, stored)), idx => Persist(def, def.Options[idx])));
					break;
				// "string" theme settings omitted from the inline UI for now (rare; need a text editor).
			}
		}
	}

	// ── helpers mirrored from CActConfigList ──
	private static string[] AvailableGraphicsDevices() {
		if (OperatingSystem.IsIOS()) return new[] { "Metal (iOS)" };
		if (OperatingSystem.IsAndroid()) return new[] { "OpenGL ES (Android)" };
		if (OperatingSystem.IsWindows()) return new[] { "OpenGL", "DirectX11", "Vulkan" };
		if (OperatingSystem.IsMacOS()) return new[] { "OpenGL", "Metal" };
		if (OperatingSystem.IsLinux()) return new[] { "OpenGL", "Vulkan" };
		return new[] { "OpenGL", "DirectX11", "Vulkan", "Metal" };
	}
	private static string GraphicsName(int i) => OperatingSystem.IsIOS() ? "Metal (iOS)" : OperatingSystem.IsAndroid() ? "OpenGL ES (Android)" : (i switch { 0 => "OpenGL", 1 => "DirectX11", 2 => "Vulkan", 3 => "Metal", _ => "OpenGL" });
	private static int GraphicsInt(string s) => s switch { "OpenGL" => 0, "DirectX11" => 1, "Vulkan" => 2, "Metal" => 3, "Metal (iOS)" => 3, _ => 0 };

	// ASIO's sample rate and buffer, listed as PipeWire's are. While the game plays through the chosen driver, the lists
	// hold what it reports it takes; otherwise the common values and "Driver" for its own.
	private static void AddAsioOptions(List<CLuaConfigOption> options, string category, string section, CConfigIni cfg) {
		AsioDriverCaps? caps = AsioDriverCaps.OfOpenDevice(cfg.nASIODevice);
		string driver = L("SETTINGS_SYSTEM_ASIODRIVERSETTING");   // only when the driver is not open: its values are not known

		int rate = AsioShownRate(caps, cfg.nASIOSampleRate);
		int[] rates = AsioRates(caps, cfg.nASIOSampleRate);
		options.Add(CLuaConfigOption.Choice_(category, section, L("SETTINGS_SYSTEM_ASIORATE"), L("SETTINGS_SYSTEM_ASIORATE_DESC"),
			rates.Select(r => r == 0 ? driver : $"{r} Hz").ToArray(), Array.IndexOf(rates, rate), idx => {
				int frames = AsioShownFrames(caps, cfg.nASIOBufferFrames);
				if (cfg.nASIOBufferFrames > 0 && rate > 0 && rates[idx] > 0)   // keep about the same length in ms
					cfg.nASIOBufferFrames = AsioBuffers(caps, rates[idx], 0).Where(f => f > 0)
						.MinBy(f => Math.Abs((double)f / rates[idx] - (double)frames / rate));
				cfg.nASIOSampleRate = rates[idx];
				OpenTaiko.stageConfig.tApplySoundNow();   // the title, the driver's buffers and the ms shown follow
			}));

		int framesShown = AsioShownFrames(caps, cfg.nASIOBufferFrames);
		int[] buffers = AsioBuffers(caps, rate, cfg.nASIOBufferFrames);
		System.Diagnostics.Trace.TraceInformation(caps == null ? $"ASIO settings: the driver is not open; buffers {string.Join(", ", buffers)}"
			: $"ASIO settings: the driver reports {caps.MinFrames} to {caps.MaxFrames} frames, preferred {caps.PreferredFrames}, at {caps.CurrentRate} Hz; buffers {string.Join(", ", buffers)}");
		options.Add(CLuaConfigOption.Choice_(category, section, L("SETTINGS_SYSTEM_ASIOBUFFER"), L("SETTINGS_SYSTEM_ASIOBUFFER_DESC"),
			buffers.Select(f => f == 0 ? driver : AsioBufferLabel(f, rate)).ToArray(),
			Array.IndexOf(buffers, framesShown), idx => { cfg.nASIOBufferFrames = buffers[idx]; OpenTaiko.stageConfig.tApplySoundNow(); }));
	}

	/// <summary>The rate the setting shows: Config.ini's, else the one the open driver runs at (0: not known).</summary>
	internal static int AsioShownRate(AsioDriverCaps? caps, int current) => current > 0 ? current : caps?.CurrentRate ?? 0;

	/// <summary>The buffer the setting shows: Config.ini's, else the open driver's own (0: not known).</summary>
	internal static int AsioShownFrames(AsioDriverCaps? caps, int current) => current > 0 ? current : caps?.PreferredFrames ?? 0;

	/// <summary>The sample rates to offer: those the open driver takes, or the common ones and 0 (the driver's, not
	/// known yet) when it is not open; and what Config.ini has.</summary>
	internal static int[] AsioRates(AsioDriverCaps? caps, int current) {
		var rates = (caps == null ? AsioDriverCaps.CommonRates : caps.Rates.Append(caps.CurrentRate))
			.Append(current).Where(rate => rate > 0).Distinct().Order();
		return (caps == null ? rates.Prepend(0) : rates).ToArray();
	}

	/// <summary>The buffers to offer, in frames, as PipeWire's: seven powers of two from about 0.5 ms (32 to 2048 at
	/// 48 kHz). A driver that reports a range it keeps to gets those within it and its own smallest, preferred and
	/// largest; one whose preferred size lies outside its own range (the SMSL PO100 Pro lists "8 to 8, preferred 64"
	/// and takes 32 to 2048) gets them all and its preferred size; 0 (the driver's own) leads when it is not open.
	/// What Config.ini has stays listed. A size the driver turns down falls back to its own when the output opens.</summary>
	internal static int[] AsioBuffers(AsioDriverCaps? caps, int rate, int current) {
		int smallest = 32;
		while (smallest * 2000L < (rate > 0 ? rate : 48000)) smallest *= 2;
		var sizes = Enumerable.Range(0, 7).Select(i => smallest << i);
		bool believable = caps != null && caps.MinFrames > 0 && caps.MinFrames <= caps.PreferredFrames && caps.PreferredFrames <= caps.MaxFrames;
		if (believable)
			sizes = sizes.Where(size => size >= caps!.MinFrames && size <= caps.MaxFrames && (caps.Granularity <= 0 || (size - caps.MinFrames) % caps.Granularity == 0))
				.Concat(new[] { caps!.MinFrames, caps.PreferredFrames, caps.MaxFrames });
		else if (caps != null)
			sizes = sizes.Append(caps.PreferredFrames);
		var list = sizes.Append(current).Where(size => size > 0).Distinct().Order();
		return (caps == null ? list.Prepend(0) : list).ToArray();
	}

	internal static string AsioBufferLabel(int frames, int rate)
		=> rate > 0 ? FormattableString.Invariant($"{frames * 1000.0 / rate:0.0#} ms ({frames})") : $"{frames}";

	/// <summary>The sound output that Config.ini's SoundDeviceType opens: on Windows the setting's choice, elsewhere
	/// always BASS.</summary>
	internal static ESoundDeviceType SoundOutputOf(int soundDeviceType) {
		if (!OperatingSystem.IsWindows()) return ESoundDeviceType.Bass;
		return soundDeviceType switch {
			0 => ESoundDeviceType.Bass, 1 => ESoundDeviceType.ASIO,
			2 => ESoundDeviceType.ExclusiveWASAPI, 3 => ESoundDeviceType.SharedWASAPI, _ => ESoundDeviceType.Unknown,
		};
	}

	private static void RefreshBroadcasting() {
		var cfg = OpenTaiko.ConfigIni;
		OpenTaiko.HttpEventReporter?.StopListening();
		OpenTaiko.HttpEventReporter = new HttpEventReporter("localhost", cfg.nGameEventBroadcastingPort);
		if (cfg.bEnableGameEventBroadcasting) OpenTaiko.HttpEventReporter.StartListening();
	}
}
