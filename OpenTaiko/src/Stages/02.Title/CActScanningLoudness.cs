using FDK;

namespace OpenTaiko;

internal class CActScanningLoudness : CActivity {
	public bool bIsActivelyScanning;

	// CActivity 実装

	public override void Activate() {
		if (this.IsActivated)
			return;
		base.Activate();

		try {
			this.ctNowScanningLoudness = new CCounter();
			this.ctNowScanningLoudness.Start(0, 200, 29, OpenTaiko.Timer);
		} finally {
		}
	}

	public override void DeActivate() {
		if (this.IsDeActivated)
			return;
		base.DeActivate();
		this.ctNowScanningLoudness = null;
	}

	public override int Draw() {
		if (this.IsDeActivated) {
			return 0;
		}
		this.ctNowScanningLoudness!.TickLoop();
		if (bIsActivelyScanning && OpenTaiko.Tx.Scanning_Loudness != null) {
			OpenTaiko.Tx.Scanning_Loudness.Opacity = (int)(176.0 + 80.0 * Math.Sin((double)(2 * Math.PI * this.ctNowScanningLoudness.CurrentValue / 100.0)));
			OpenTaiko.Tx.Scanning_Loudness.t2DDraw(18 + 89 + 18, 7); // 2018-09-03 twopointzero: display right of Enum_Song, using its width and margin
			int remaining = LoudnessMetadataScanner.Remaining;
			if (remaining > 1) OpenTaiko.actTextConsole?.Print(18 + 89 + 18 + OpenTaiko.Tx.Scanning_Loudness.szTextureSize.Width + 8, 12, CTextConsole.EFontType.White, remaining.ToString());
		}

		return 0;
	}

	private CCounter? ctNowScanningLoudness;
}
