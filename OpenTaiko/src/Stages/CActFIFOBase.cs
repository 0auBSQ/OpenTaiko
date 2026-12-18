using FDK;

namespace OpenTaiko;

internal abstract class CActFIFOBase : CActivity {
	// メソッド

	public abstract void tFadeOutStart(int? start = null, int? end = null, int? interval = null);
	protected void StartFadeOutCounter(int start, int end, int interval) {
		this.mode = EFIFOMode.FadeOut;
		this.counter = new CCounter(MenuTransitions.FadeStart(start, end, this.SkipFade), end, interval, OpenTaiko.Timer);
	}

	public abstract void tFadeInStart(int? start = null, int? end = null, int? interval = null);
	protected void StartFadeInCounter(int start, int end, int interval) {
		this.mode = EFIFOMode.FadeIn;
		this.counter = new CCounter(MenuTransitions.FadeStart(start, end, this.SkipFade), end, interval, OpenTaiko.Timer);
	}

	/// <summary>Whether Screen Transitions "None" cuts this fade short. Off for a fade whose counter times something
	/// else than the fade itself.</summary>
	protected virtual bool FollowsTransitionsSetting => true;
	private bool SkipFade => this.FollowsTransitionsSetting
		&& MenuTransitions.SkipsFades(OpenTaiko.Databases?.DBThemeSettings?.GetSetting(MenuTransitions.SettingId));

	public virtual void tFadeInComplete() => EndFadeCounter();
	protected void EndFadeCounter() {
		this.counter.CurrentValue = (int)this.counter.EndValue;
	}


	// CActivity 実装

	public override int Draw() {
		if (base.IsDeActivated || (this.counter == null)) {
			return 0;
		}
		this.counter.Tick();

		var subRes = this.DrawSub();
		if (subRes != 0) {
			this.tFadeInComplete();
			return subRes;
		}

		if (this.counter.CurrentValue != this.counter.EndValue) {
			return 0;
		}
		return 1;
	}

	public abstract int DrawSub();

	// その他

	#region [ private ]
	//-----------------
	protected CCounter counter = null!;
	protected EFIFOMode mode;
	//-----------------
	#endregion
}
