using System.Diagnostics;
using FDK;

namespace OpenTaiko;

internal class CStageConfig : CStage {
	// Properties

	public CActCalibrationMode actCalibrationMode;


	// Constructor

	public CStageConfig() {
		base.eStageID = CStage.EStage.Config;
		base.ePhaseID = CStage.EPhase.Common_NORMAL;
		base.ChildActivities.Add(this.actFIFO = new CActFIFOWhite());
		// The config UI is the Lua config_ui ROActivity (see Draw). The old C# config screen
		// (CActConfigList / CActConfigKeyAssign / CActDFPFont) has been removed entirely.
		base.ChildActivities.Add(this.actCalibrationMode = new CActCalibrationMode());
		base.IsDeActivated = true;
	}


	// CStage 実装

	public override void Activate() {
		Trace.TraceInformation("コンフィグステージを活性化します。");
		Trace.Indent();
		// a failed save on the last exit can leave the stage activated, so the first-draw reset may not run
		_leaving = false;
		base.ePhaseID = CStage.EPhase.Common_NORMAL;
		try {
			OpenTaiko.Skin.bgmConfigScreen.tPlay();
			CapturePipeWireSettingsSnapshot();

			// Audio settings can be applied in place; skin and render changes remain deferred to exit.
			_skinOrg = OpenTaiko.Skin.GetCurrentSkinSubfolderFullName(true);
			_renderOrg = OpenTaiko.ConfigIni.fRenderScale;
			CaptureAudioSettingsSnapshot();

			RebuildModel();
			UI?.Activate(_model!);   // hand the schema to the Lua config_ui ROActivity (it draws its own calm gradient bg)
		} finally {
			Trace.TraceInformation("コンフィグステージの活性化を完了しました。");
			Trace.Unindent();
		}
		base.Activate();        // 2011.3.14 yyagi: On活性化()をtryの中から外に移動
	}

	private static LuaROActivityWrapper? UI => LuaROActivityWrapper.GetROActivity("config_ui");
	private CLuaConfigModel? _model;
	private CConfigOptionBuilder.Hooks? _hooks;
	private string _skinOrg = null!;
	private float _renderOrg;
	private int _soundTypeOrg, _bassBufOrg, _wasapiBufOrg, _asioOrg;
	private bool _osTimerOrg;

	private void RebuildModel() {
		if (_hooks == null) {
			_hooks = new CConfigOptionBuilder.Hooks {
				// any other settings or texts changed → rebuild model + push reload to Lua
				Refresh = () => { _model = CConfigOptionBuilder.Build(_hooks!); UI?.Call("reload", _model); },
				Calibration = (onDone) => actCalibrationMode.Start(onDone),
				ReloadSongs = () => tReloadSongs(false),
				HardReloadSongs = () => tReloadSongs(true),
				ImportScore = () => { try { new System.Threading.Thread(CScoreIni_Importer.ImportScoreInisToSavesDb3).Start(); } catch (Exception e) { Trace.TraceError(e.ToString()); } },
				ApplyAudioSettings = QueueAudioSettingsApply,
			};
		}
		_model = CConfigOptionBuilder.Build(_hooks);
	}

	private void CaptureAudioSettingsSnapshot() {
		var cfg = OpenTaiko.ConfigIni;
		_soundTypeOrg = cfg.nSoundDeviceType;
		_bassBufOrg = cfg.nBassBufferSizeMs;
		_wasapiBufOrg = cfg.nWASAPIBufferSizeMs;
		_asioOrg = cfg.nASIODevice;
		_osTimerOrg = cfg.bUseOSTimer;
	}

	private void tReloadSongs(bool hard) {
		if (OpenTaiko.EnumSongs.IsEnumerating) {
			OpenTaiko.EnumSongs.Abort();
			OpenTaiko.actEnumSongs!.DeActivate();
		}
		OpenTaiko.EnumSongs.StartEnumFromDisk(hard);
		OpenTaiko.EnumSongs.ChangeEnumeratePriority(System.Threading.ThreadPriority.Normal);
		OpenTaiko.actEnumSongs!.bCommandSongDataGet = true;
		OpenTaiko.actEnumSongs.Activate();
	}

	private bool tSoundDeviceChanged() {
		var cfg = OpenTaiko.ConfigIni;
		if (OperatingSystem.IsWindows())
			return _soundTypeOrg != cfg.nSoundDeviceType || _bassBufOrg != cfg.nBassBufferSizeMs ||
				_wasapiBufOrg != cfg.nWASAPIBufferSizeMs || _asioOrg != cfg.nASIODevice || _osTimerOrg != cfg.bUseOSTimer;
		return _bassBufOrg != cfg.nBassBufferSizeMs || _osTimerOrg != cfg.bUseOSTimer ||
						(OperatingSystem.IsLinux() && (_pipeWireOrg != cfg.bUsePipeWire || _pipeWireForceRateOrg != cfg.bPipeWireForceGraphRate || _pipeWireRateOrg != cfg.nPipeWireSampleRate || _pipeWireFramesOrg != cfg.nPipeWireQuantum || _pipeWireTargetOrg != cfg.sPipeWireTarget));
	}

	// the skin, render scale or sound device changed: leaving reloads them (in DeActivate)
	private bool tHeavyApplyPending()
		=> OpenTaiko.Skin.GetCurrentSkinSubfolderFullName(true) != _skinOrg
		   || OpenTaiko.ConfigIni.fRenderScale != _renderOrg || tSoundDeviceChanged();

	private void tApplySoundDeviceIfChanged() {
		if (!tSoundDeviceChanged()) return;
		var cfg = OpenTaiko.ConfigIni;
		if (OperatingSystem.IsWindows()) {
			ESoundDeviceType t = cfg.nSoundDeviceType switch {
				0 => ESoundDeviceType.Bass, 1 => ESoundDeviceType.ASIO,
				2 => ESoundDeviceType.ExclusiveWASAPI, 3 => ESoundDeviceType.SharedWASAPI, _ => ESoundDeviceType.Unknown,
			};
			OpenTaiko.SoundManager.tInitialize(t, cfg.nBassBufferSizeMs, cfg.nWASAPIBufferSizeMs, 0, cfg.nASIODevice, cfg.bUseOSTimer);
			OpenTaiko.app.ShowWindowTitle();
			OpenTaiko.Skin.ReloadSystemSounds();
			OpenTaiko.Skin.PreloadSystemSounds();
		} else {
			var device = OperatingSystem.IsLinux() && cfg.bUsePipeWire ? ESoundDeviceType.PipeWire : ESoundDeviceType.Bass;
			OpenTaiko.SoundManager.tInitialize(device, cfg.nBassBufferSizeMs, 0, 0, 0, cfg.bUseOSTimer, cfg.nPipeWireSampleRate, cfg.nPipeWireQuantum, PipeWireCapabilities.ResolvePlaybackTarget(cfg.sPipeWireTarget), cfg.bPipeWireForceGraphRate);
			OpenTaiko.app.ShowWindowTitle();
			CapturePipeWireSettingsSnapshot();
		}
	}
	public override void DeActivate() {
		Trace.TraceInformation("コンフィグステージを非活性化します。");
		Trace.Indent();
		_audioApplyPending = false;
		try {
			OpenTaiko.Skin.bgmConfigScreen.tStop();

			UI?.Deactivate();

			OpenTaiko.ConfigIni.tExport(OpenTaiko.strEXEFolder + "Config.ini");    // save on exit

			// deferred heavy apply (the live writes already landed in ConfigIni; here we reload what's expensive)
			if (OpenTaiko.Skin.GetCurrentSkinSubfolderFullName(true) != _skinOrg
				|| OpenTaiko.ConfigIni.fRenderScale != _renderOrg) {
				OpenTaiko.app.EnterRefreshSkinStage(isSavedBeforeUpdate: true);   // resolution change reloads the skin too
			}
			tApplySoundDeviceIfChanged();
			FDK.SoundManager.bIsTimeStretch = OpenTaiko.ConfigIni.bTimeStretch;

			for (int i = 0; i < OpenTaiko.MAX_PLAYERS; i++) {
				OpenTaiko.Databases.DBNameplateUnlockables.tResolveNameplate(OpenTaiko.SaveFileInstances[i].data);
				OpenTaiko.NamePlate.tNamePlateRefreshTitles(i);
			}

			base.DeActivate();
		} catch (UnauthorizedAccessException e) {
			Trace.TraceError(e.ToString());
			Trace.TraceError("Check that the file is not read-only and can be written without administrator rights.");
			Trace.TraceError("An exception occurred; continuing. (7a61f01b-1703-4aad-8d7d-08bd88ae8760)");
		} catch (Exception e) {
			Trace.TraceError(e.ToString());
			Trace.TraceError("An exception occurred; continuing. (83f0d93c-bb04-4a19-a596-bc32de39f496)");
		} finally {
			Trace.TraceInformation("コンフィグステージの非活性化を完了しました。");
			Trace.Unindent();
		}
	}

	public override int Draw() {
		if (base.IsDeActivated)
			return 0;

		if (base.IsFirstDraw) {
			_leaving = false;
			if (OpenTaiko.rCurrentStage is CStageTransition) {
				base.ePhaseID = CStage.EPhase.Common_NORMAL;   // a transition is revealing the settings: no fade of its own
			} else {
				base.ePhaseID = CStage.EPhase.Common_FADEIN;
				this.actFIFO.tFadeInStart();
			}
			base.IsFirstDraw = false;
		}

		if (!actCalibrationMode.IsStarted) ApplyPendingAudioSettings();
		if (actCalibrationMode.IsStarted) {
			// the calibration tap-test owns the screen + input until it finishes
			if (OpenTaiko.Skin.bgmConfigScreen.bIsPlaying)
				OpenTaiko.Skin.bgmConfigScreen.tStop();
			actCalibrationMode.Update();
			actCalibrationMode.Draw();
		} else {
			if (!OpenTaiko.Skin.bgmConfigScreen.bIsPlaying)
				OpenTaiko.Skin.bgmConfigScreen.tPlay();

			if (base.ePhaseID == CStage.EPhase.Common_NORMAL && !_leaving) {
				if (UI == null || UI.IsCrashed) {
					// no settings screen to drive: leave instead of waiting for an exit that never comes
					if (UI == null) LogNotification.PopError("The skin has no config_ui ROActivity, so Settings cannot open.");
					this.actFIFO.tFadeOutStart();
					base.ePhaseID = CStage.EPhase.Common_FADEOUT;
				} else if (_model != null && _model.Keys.IsCapturing) {
					// C# owns input this frame: poll the device sweep for the key being bound
					var (done, needRefresh) = _model.Keys.PollCaptureFrame();
					if (needRefresh)
						_hooks!.Refresh();
				} else {
					// Lua handles nav/edit/cancel; returns "exit" at the top level, optionally with a transition name
					// (like a Lua stage's Exit). A pending skin/sound reload keeps the plain fade.
					var r = UI?.Update();
					if (r != null && r.Length > 0 && (r[0] as string) == "exit") {
						string? name = r.Length > 1 ? r[1] as string : null;
						var tr = !string.IsNullOrEmpty(name) && !tHeavyApplyPending() ? LuaTransitionWrapper.Get(name, UI?.IsGlobal ?? false) : null;
						if (tr != null) {
							CStageTransition.SetPendingScript(this, tr);
							_leaving = true;   // drawn (not updated) while the transition covers it
						} else {
							this.actFIFO.tFadeOutStart();
							base.ePhaseID = CStage.EPhase.Common_FADEOUT;
						}
					}
				}
			}
			UI?.Draw();
			if (_leaving && OpenTaiko.rCurrentStage == this) return 1;   // hand over to the transition this frame
		}

		switch (base.ePhaseID) {
			case CStage.EPhase.Common_FADEIN:
				if (this.actFIFO.Draw() != 0)
					base.ePhaseID = CStage.EPhase.Common_NORMAL;
				break;

			case CStage.EPhase.Common_FADEOUT:
				if (this.actFIFO.Draw() == 0)
					break;
				return 1;
		}
		return 0;
	}


	// その他
	private bool _pipeWireOrg;
	private bool _pipeWireForceRateOrg;
	private int _pipeWireRateOrg, _pipeWireFramesOrg;
	private string _pipeWireTargetOrg = "";
	private bool _audioApplyPending;
	private long _audioApplyDeadline;

	private void CapturePipeWireSettingsSnapshot() {
		var cfg = OpenTaiko.ConfigIni;
		_pipeWireOrg = cfg.bUsePipeWire;
		_pipeWireForceRateOrg = cfg.bPipeWireForceGraphRate;
		_pipeWireRateOrg = cfg.nPipeWireSampleRate;
		_pipeWireFramesOrg = cfg.nPipeWireQuantum;
		_pipeWireTargetOrg = cfg.sPipeWireTarget;
	}

	private void QueueAudioSettingsApply() {
		if (!OperatingSystem.IsLinux()) return;
		_audioApplyPending = true;
		_audioApplyDeadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 4;
	}

	private void ApplyPendingAudioSettings() {
		if (!_audioApplyPending || Stopwatch.GetTimestamp() < _audioApplyDeadline) return;
		_audioApplyPending = false;
		if (!tSoundDeviceChanged()) return;
		var cfg = OpenTaiko.ConfigIni;
		try {
			var device = cfg.bUsePipeWire ? ESoundDeviceType.PipeWire : ESoundDeviceType.Bass;
			string target = cfg.bUsePipeWire ? PipeWireCapabilities.ResolvePlaybackTarget(cfg.sPipeWireTarget) : "";
			lock (HitSoundOnArrival.Gate)
				OpenTaiko.SoundManager.tInitialize(device, cfg.nBassBufferSizeMs, 0, 0, 0, cfg.bUseOSTimer,
					cfg.nPipeWireSampleRate, cfg.nPipeWireQuantum, target, cfg.bPipeWireForceGraphRate);
			string expectedDevice = cfg.bUsePipeWire ? "PipeWire" : "Bass";
			if (OpenTaiko.SoundManager.GetCurrentSoundDeviceType() != expectedDevice)
				throw new InvalidOperationException($"Could not activate {expectedDevice} audio.");
			CaptureAudioSettingsSnapshot();
			CapturePipeWireSettingsSnapshot();
			OpenTaiko.app.ShowWindowTitle();
			LogNotification.PopInfo(cfg.bUsePipeWire
				? $"PipeWire applied: {cfg.nPipeWireSampleRate} Hz, {cfg.nPipeWireQuantum} frames."
				: "BASS audio settings applied.");
		} catch (Exception exception) {
			Trace.TraceError($"Failed to apply audio settings in Settings: {exception}");
			LogNotification.PopError("Could not apply audio settings: " + exception.Message);
		}
	}

	#region [ private ]
	//-----------------
	private CActFIFOWhite actFIFO;
	private bool _leaving;   // handed over to a transition: draw only, no input
	//-----------------
	#endregion
}
