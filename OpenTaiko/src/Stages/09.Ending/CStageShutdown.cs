using System.Diagnostics;
using FDK;

namespace OpenTaiko;

internal class CStageShutdown : CStage {
	internal static bool SkipClosingScreen(string? setting) => setting == MenuTransitions.None;

	// Constructor

	public CStageShutdown() {
		base.eStageID = CStage.EStage.End;
		base.ePhaseID = CStage.EPhase.Common_NORMAL;
		base.IsDeActivated = true;
	}


	// CStage 実装

	public override void Activate() {
		Trace.TraceInformation("終了ステージを活性化します。");
		Trace.Indent();
		try {
			var skipSetting = OpenTaiko.Databases?.DBThemeSettings?.GetSetting(MenuTransitions.SettingId);
			if (SkipClosingScreen(skipSetting)) {
				base.Activate();
				base.IsFirstDraw = false;
				return;
			}

			this.ctTimeStall = new CCounter();

			if (Screen == null) Trace.TraceWarning("No exit_screen ROActivity in this skin; the closing screen stays empty.");
			Screen?.Activate();

			base.Activate();
		} finally {
			Trace.TraceInformation("終了ステージの活性化を完了しました。");
			Trace.Unindent();
		}
	}
	public override void DeActivate() {
		Trace.TraceInformation("終了ステージを非活性化します。");
		Trace.Indent();
		try {
			Screen?.Deactivate();
			base.DeActivate();
		} finally {
			Trace.TraceInformation("終了ステージの非活性化を完了しました。");
			Trace.Unindent();
		}
	}
	public override void CreateManagedResource() {

		//            this.tx文字 = CDTXMania.tテクスチャの生成( CSkin.Path( @"Graphics\9_text.png" ) );
		//            this.tx文字2 = CDTXMania.tテクスチャの生成( CSkin.Path( @"Graphics\9_text.png" ) );
		//            this.tx文字3 = CDTXMania.tテクスチャの生成( CSkin.Path( @"Graphics\9_text.png" ) );
		//this.tx背景 = CDTXMania.tテクスチャの生成( CSkin.Path( @"Graphics\9_background.jpg" ), false );
		//            this.tx白 = CDTXMania.tテクスチャの生成( CSkin.Path( @"Graphics\Tile white 64x64.png" ), false );
		//            this.ds背景 = CDTXMania.t失敗してもスキップ可能なDirectShowを生成する( CSkin.Path( @"Graphics\9_background.mp4" ), CDTXMania.app.WindowHandle, true );
		base.CreateManagedResource();
	}
	public override void ReleaseManagedResource() {

		//CDTXMania.tテクスチャの解放( ref this.tx背景 );
		//            CDTXMania.tテクスチャの解放( ref this.tx文字 );
		//            CDTXMania.tテクスチャの解放( ref this.tx文字2 );
		//            CDTXMania.tテクスチャの解放( ref this.tx文字3 );
		//            CDTXMania.tテクスチャの解放( ref this.tx白 );
		//            CDTXMania.t安全にDisposeする( ref this.ds背景 );
		base.ReleaseManagedResource();
	}
	public override int Draw() {
		var skipSetting = OpenTaiko.Databases?.DBThemeSettings?.GetSetting(MenuTransitions.SettingId);
		if (SkipClosingScreen(skipSetting)) return 1;

		/*
        if( !TJAPlayer3.ConfigIni.bEndingAnime ) //2017.01.27 DD
        {
            return 1;
        }
		*/

		if (!base.IsDeActivated) {
			if (base.IsFirstDraw) {
				OpenTaiko.Skin.soundGameEndSound.tPlay();
				this.ctTimeStall.Start(0, OpenTaiko.Skin.Exit_Duration, 1, OpenTaiko.Timer);
				base.IsFirstDraw = false;
			}


			this.ctTimeStall.Tick();

			Screen?.Update();
			Screen?.Draw();

			//TJAPlayer3.Tx.Exit_Background?.t2D描画( 0, 0 );

			if (this.ctTimeStall.IsEnded && !OpenTaiko.Skin.soundGameEndSound.bIsPlaying) {
				return 1;
			}
		}
		return 0;
	}


	// その他

	#region [ private ]
	//-----------------
	// the picture is the skin's exit_screen ROActivity; this stage plays the closing sound and times the stay
	private static LuaROActivityWrapper? Screen => LuaROActivityWrapper.GetROActivity("exit_screen");
	private CCounter ctTimeStall = null!;
	//private CTexture tx背景;
	//      private CTexture tx文字;
	//      private CTexture tx文字2;
	//      private CTexture tx文字3;
	//      private CDirectShow ds背景;
	//      private CTexture tx白;
	//-----------------
	#endregion
}
