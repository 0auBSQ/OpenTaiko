using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
		public Action HardReloadSongs = () => { };
		public Action ImportScore = () => { };
	}

	// the sorted skin subfolder list parallel to the skin chooser's choices (so index → folder)
	private static string[] _skinSubFolders = Array.Empty<string>();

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

		// Audio
		if (OperatingSystem.IsWindows())
			O.Add(CLuaConfigOption.Choice_(SYS, secAudio,L("SETTINGS_SYSTEM_AUDIOPLAYBACK"), L("SETTINGS_SYSTEM_AUDIOPLAYBACK_DESC"),
				new[] { "Bass", "ASIO", "WASAPI Exclusive", "WASAPI Shared" }, cfg.nSoundDeviceType, idx => cfg.nSoundDeviceType = idx));
		if (OperatingSystem.IsLinux()) {
			O.Add(CLuaConfigOption.Choice_(SYS, secAudio, L("SETTINGS_SYSTEM_LINUX_AUDIO", "Audio device type"), L("SETTINGS_SYSTEM_LINUX_AUDIO_DESC", "Select the Linux audio backend."),
				new[] { "BASS", "PipeWire", "ALSA" }, cfg.bUseAlsa ? 2 : cfg.bUsePipeWire ? 1 : 0,
				index => { cfg.bUsePipeWire = index == 1; cfg.bUseAlsa = index == 2; hooks.Refresh(); }));
			if (cfg.bUseAlsa) {
				var alsa = AlsaCapabilities.Query(cfg.sAlsaDevice, cfg.nAlsaSampleRate);
				var devices = alsa.Devices;
				int current = Array.FindIndex(devices, device => device.Name == cfg.sAlsaDevice);
				var labels = devices.Select(device => device.Label).ToArray();
				if (current < 0) { labels = labels.Concat(new[] { "Selected output unavailable: " + cfg.sAlsaDevice }).ToArray(); current = labels.Length - 1; }
				else if (!alsa.Available) labels[current] += " (unavailable or busy)";
				O.Add(CLuaConfigOption.Choice_(SYS, secAudio, L("SETTINGS_SYSTEM_ALSA_OUTPUT", "ALSA output"),
					L("SETTINGS_SYSTEM_ALSA_OUTPUT_DESC", "ALSA plugins may resample; direct hardware may block other apps."),
					labels, current, index => { if (index >= 0 && index < devices.Length) { cfg.sAlsaDevice = devices[index].Name; hooks.Refresh(); } }));
				var rates = AlsaCapabilities.MakeChoices(alsa.Rates, cfg.nAlsaSampleRate, "Hz", "Current rate unavailable");
				O.Add(CLuaConfigOption.Choice_(SYS, secAudio, L("SETTINGS_SYSTEM_ALSA_RATE", "ALSA stream rate"),
					L("SETTINGS_SYSTEM_ALSA_RATE_DESC", "Supported stereo S16 stream rates; ALSA plugins may resample."),
					rates.Labels, rates.Current, index => { if (index >= rates.Offset && index - rates.Offset < alsa.Rates.Length) { cfg.nAlsaSampleRate = alsa.Rates[index - rates.Offset]; hooks.Refresh(); } }));
				var frames = AlsaCapabilities.MakeChoices(alsa.Frames, cfg.nAlsaBufferFrames, "frames", "Current buffer unavailable");
				O.Add(CLuaConfigOption.Choice_(SYS, secAudio, L("SETTINGS_SYSTEM_ALSA_BUFFER", "ALSA buffer (frames)"),
					L("SETTINGS_SYSTEM_ALSA_BUFFER_DESC", "Buffer sizes supported at the selected stream rate."),
					frames.Labels, frames.Current, index => { if (index >= frames.Offset && index - frames.Offset < alsa.Frames.Length) { cfg.nAlsaBufferFrames = alsa.Frames[index - frames.Offset]; hooks.Refresh(); } }));
			}
			if (cfg.bUsePipeWire) {
			O.Add(CLuaConfigOption.Toggle_(SYS, secAudio, L("SETTINGS_SYSTEM_PIPEWIRE_FORCE_RATE", "Force shared PipeWire graph rate"),
				L("SETTINGS_SYSTEM_PIPEWIRE_FORCE_RATE_DESC", "Forces the graph to the selected stream rate while OpenTaiko is active; may interrupt or resample other audio."),
				cfg.bPipeWireForceGraphRate, value => cfg.bPipeWireForceGraphRate = value));
			var capabilities = PipeWireCapabilities.Query(cfg.sPipeWireTarget);
			if (capabilities.Sinks.Length > 0) {
				var sinks = capabilities.Sinks;
				int current = Array.FindIndex(sinks, sink => sink.Name == cfg.sPipeWireTarget) + 1;
				bool unavailable = !string.IsNullOrEmpty(cfg.sPipeWireTarget) && current == 0;
				var labels = new[] { "System default" }.Concat(sinks.Select(sink => sink.Description)).ToArray();
				if (unavailable) { labels = labels.Concat(new[] { "Selected output unavailable" }).ToArray(); current = labels.Length - 1; }
				O.Add(CLuaConfigOption.Choice_(SYS, secAudio, L("SETTINGS_SYSTEM_PIPEWIREDEVICE", "PipeWire output device"),
					L("SETTINGS_SYSTEM_PIPEWIREDEVICE_DESC", "Output for OpenTaiko; the system default is unchanged."),
					labels, current, index => { if (index <= sinks.Length) { cfg.sPipeWireTarget = index == 0 ? "" : sinks[index - 1].Name; hooks.Refresh(); } }));
			}
			if (capabilities.Rates.Length > 0) {
				var rates = capabilities.Rates;
				int current = Array.IndexOf(rates, cfg.nPipeWireSampleRate);
				var labels = rates.Select(rate => $"{rate} Hz").ToArray();
				if (current < 0) labels = new[] { "Current rate unavailable" }.Concat(labels).ToArray();
				int offset = current < 0 ? 1 : 0;
				O.Add(CLuaConfigOption.Choice_(SYS, secAudio, L("SETTINGS_SYSTEM_PIPEWIRERATE", "PipeWire stream rate"),
					L("SETTINGS_SYSTEM_PIPEWIRERATE_DESC", "Rates advertised by the active USB audio device; PipeWire may resample to its graph rate."),
							labels, current < 0 ? 0 : current, index => {
								if (index < offset) return;
								int newRate = rates[index - offset];
								int[] newFrames = capabilities.StreamFrames(newRate);
								if (newFrames.Length > 0) {
									long requestedFrames = ((long)cfg.nPipeWireQuantum * newRate + cfg.nPipeWireSampleRate / 2) / Math.Max(1, cfg.nPipeWireSampleRate);
									int closestFrames = newFrames[0];
									long closestDistance = Math.Abs(closestFrames - requestedFrames);
									foreach (int frameCount in newFrames) {
										long distance = Math.Abs(frameCount - requestedFrames);
										if (distance < closestDistance) { closestFrames = frameCount; closestDistance = distance; }
									}
									cfg.nPipeWireQuantum = closestFrames;
								}
								cfg.nPipeWireSampleRate = newRate;
								hooks.Refresh();
							}));
			}
			var quantums = capabilities.StreamFrames(cfg.nPipeWireSampleRate);
			if (quantums.Length > 0) {
				int current = Array.IndexOf(quantums, cfg.nPipeWireQuantum);
				var labels = quantums.Select(quantum => $"{quantum} frames").ToArray();
				if (current < 0) labels = new[] { "Current request unavailable" }.Concat(labels).ToArray();
				int offset = current < 0 ? 1 : 0;
				O.Add(CLuaConfigOption.Choice_(SYS, secAudio, L("SETTINGS_SYSTEM_PIPEWIREQUANTUM", "PipeWire latency request (stream frames)"),
					L("SETTINGS_SYSTEM_PIPEWIREQUANTUM_DESC", "Requested stream frames, mapped to current graph limits; not the hardware buffer."),
					labels, current < 0 ? 0 : current, index => { if (index >= offset) cfg.nPipeWireQuantum = quantums[index - offset]; }));
			}
			}
		}
		O.Add(CLuaConfigOption.Int_(SYS, secAudio,L("SETTINGS_SYSTEM_BASSBUFFER"), L("SETTINGS_SYSTEM_BASSBUFFER_DESC"),
			cfg.nBassBufferSizeMs, 0, 99999, 1, v => cfg.nBassBufferSizeMs = v));
		if (OperatingSystem.IsWindows()) {
			O.Add(CLuaConfigOption.Int_(SYS, secAudio,L("SETTINGS_SYSTEM_WASAPIBUFFER"), L("SETTINGS_SYSTEM_WASAPIBUFFER_DESC"),
				cfg.nWASAPIBufferSizeMs, 0, 99999, 1, v => cfg.nWASAPIBufferSizeMs = v));
			var asio = CEnumerateAllAsioDevices.GetAllASIODevices();
			if (asio != null && asio.Length > 0)
				O.Add(CLuaConfigOption.Choice_(SYS, secAudio,L("SETTINGS_SYSTEM_ASIOPLAYBACK"), L("SETTINGS_SYSTEM_ASIOPLAYBACK_DESC"),
					asio, Math.Clamp(cfg.nASIODevice, 0, asio.Length - 1), idx => cfg.nASIODevice = idx));
		}
		O.Add(CLuaConfigOption.Toggle_(SYS, secAudio,L("SETTINGS_SYSTEM_OSTIMER"), L("SETTINGS_SYSTEM_OSTIMER_DESC"),
			cfg.bUseOSTimer, v => cfg.bUseOSTimer = v));
		O.Add(CLuaConfigOption.Toggle_(SYS, secAudio,L("SETTINGS_SYSTEM_TIMESTRETCH"), L("SETTINGS_SYSTEM_TIMESTRETCH_DESC"),
			cfg.bTimeStretch, v => { cfg.bTimeStretch = v; SoundManager.bIsTimeStretch = v; }));
		O.Add(CLuaConfigOption.Toggle_(SYS, secAudio,L("SETTINGS_SYSTEM_SONGPLAYBACK"), L("SETTINGS_SYSTEM_SONGPLAYBACK_DESC"),
			cfg.bBGMPlayVoiceSound, v => cfg.bBGMPlayVoiceSound = v));
		O.Add(CLuaConfigOption.Toggle_(SYS, secAudio,L("SETTINGS_SYSTEM_USESONGVOL"), L("SETTINGS_SYSTEM_USESONGVOL_DESC"),
			cfg.ApplySongVol, v => cfg.ApplySongVol = v));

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

	private static void RefreshBroadcasting() {
		var cfg = OpenTaiko.ConfigIni;
		OpenTaiko.HttpEventReporter?.StopListening();
		OpenTaiko.HttpEventReporter = new HttpEventReporter("localhost", cfg.nGameEventBroadcastingPort);
		if (cfg.bEnableGameEventBroadcasting) OpenTaiko.HttpEventReporter.StartListening();
	}
}
