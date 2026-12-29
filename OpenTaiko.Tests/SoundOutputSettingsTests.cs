using System;
using System.IO;
using FDK;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	public class SoundOutputSettingsTests {
		// the settings list only the chosen output's own options, so each choice has to name the output it opens
		[Fact]
		public void EachChoiceNamesTheOutputItOpens() {
			if (OperatingSystem.IsWindows()) {
				Assert.Equal(ESoundDeviceType.Bass, CConfigOptionBuilder.SoundOutputOf(0));
				Assert.Equal(ESoundDeviceType.ASIO, CConfigOptionBuilder.SoundOutputOf(1));
				Assert.Equal(ESoundDeviceType.ExclusiveWASAPI, CConfigOptionBuilder.SoundOutputOf(2));
				Assert.Equal(ESoundDeviceType.SharedWASAPI, CConfigOptionBuilder.SoundOutputOf(3));
				Assert.Equal(ESoundDeviceType.Unknown, CConfigOptionBuilder.SoundOutputOf(7));
			} else {
				// there is no choice there: BASS plays, and its buffer stays in the list
				for (int type = 0; type < 4; type++)
					Assert.Equal(ESoundDeviceType.Bass, CConfigOptionBuilder.SoundOutputOf(type));
			}
		}

		[Fact]
		public void AsioRates_AreWhatTheDriverTakes_LikePipeWiresList() {
			// the driver is not open: the common rates, and 0 for its own rate, which is not known yet
			Assert.Equal(new[] { 0, 44100, 48000, 88200, 96000, 176400, 192000, 352800, 384000 }, CConfigOptionBuilder.AsioRates(null, 0));
			var caps = new AsioDriverCaps(new[] { 44100, 48000, 96000 }, 48000, 32, 2048, 256, -1);
			Assert.Equal(new[] { 44100, 48000, 96000 }, CConfigOptionBuilder.AsioRates(caps, 0));
			// a rate Config.ini has stays listed, so the setting still shows it
			Assert.Equal(new[] { 44100, 48000, 96000, 192000 }, CConfigOptionBuilder.AsioRates(caps, 192000));
			// Config.ini's 0 shows the rate the driver runs at
			Assert.Equal(48000, CConfigOptionBuilder.AsioShownRate(caps, 0));
			Assert.Equal(96000, CConfigOptionBuilder.AsioShownRate(caps, 96000));
			Assert.Equal(0, CConfigOptionBuilder.AsioShownRate(null, 0));
		}

		[Fact]
		public void AsioBuffers_AreListedAsPipeWiresAre_WithinWhatTheDriverKeepsTo() {
			// the driver is not open: PipeWire's list, and 0 for the driver's own
			Assert.Equal(new[] { 0, 32, 64, 128, 256, 512, 1024, 2048 }, CConfigOptionBuilder.AsioBuffers(null, 48000, 0));
			Assert.Equal(new[] { 0, 64, 128, 256, 512, 1024, 2048, 4096 }, CConfigOptionBuilder.AsioBuffers(null, 96000, 0));
			// a range the driver keeps to narrows the list
			var powers = new AsioDriverCaps(new[] { 48000 }, 48000, 32, 1024, 256, -1);
			Assert.Equal(new[] { 32, 64, 128, 256, 512, 1024 }, CConfigOptionBuilder.AsioBuffers(powers, 48000, 0));
			Assert.Equal(256, CConfigOptionBuilder.AsioShownFrames(powers, 0));   // Config.ini's 0 shows the driver's own
			// a step of 48 from 48: only the sizes it reaches, plus the driver's own
			var steps = new AsioDriverCaps(new[] { 48000 }, 48000, 48, 960, 480, 48);
			Assert.Equal(new[] { 48, 480, 960 }, CConfigOptionBuilder.AsioBuffers(steps, 48000, 0));
			Assert.Equal(new[] { 48, 100, 480, 960 }, CConfigOptionBuilder.AsioBuffers(steps, 48000, 100));   // Config.ini's stays listed
			// a driver with one size (its control panel sets it) offers only that one
			var fixedSize = new AsioDriverCaps(new[] { 48000 }, 48000, 8, 8, 8, 0);
			Assert.Equal(new[] { 8 }, CConfigOptionBuilder.AsioBuffers(fixedSize, 48000, 0));
			// SMSL PO100 Pro (XMOS): lists "8 to 8, preferred 32" but takes 32 to 2048, so its range is not believed
			var contradicting = new AsioDriverCaps(new[] { 44100, 48000, 96000 }, 48000, 8, 8, 32, -1);
			Assert.Equal(new[] { 32, 64, 128, 256, 512, 1024, 2048 }, CConfigOptionBuilder.AsioBuffers(contradicting, 48000, 0));
			Assert.Equal(32, CConfigOptionBuilder.AsioShownFrames(contradicting, 0));
		}

		// the window title names the output, then what it knows of rate, buffer and delay, the same on every system
		[Fact]
		public void SoundTitle_ShowsRateFramesAndDelay_LeavingOutWhatIsNotKnown() {
			Assert.Equal("ASIO 48 kHz, 32 frames, 3.5 ms", SoundManager.FormatSoundTitle("ASIO", 48000, 32, 3.5));
			Assert.Equal("PipeWire 44.1 kHz, 256 frames, 5.8 ms", SoundManager.FormatSoundTitle("PipeWire", 44100, 256, 5.805));
			Assert.Equal("Exclusive WASAPI 48 kHz, 10 ms", SoundManager.FormatSoundTitle("Exclusive WASAPI", 48000, 0, 10));
			Assert.Equal("Bass 31 ms", SoundManager.FormatSoundTitle("Bass", 0, 0, 31));
		}

		[Fact]
		public void AsioBufferLabel_ShowsMsAndFrames_LikePipeWire() {
			Assert.Equal("0.67 ms (32)", CConfigOptionBuilder.AsioBufferLabel(32, 48000));
			Assert.Equal("5.33 ms (256)", CConfigOptionBuilder.AsioBufferLabel(256, 48000));
			Assert.Equal("256", CConfigOptionBuilder.AsioBufferLabel(256, 0));   // the driver's rate is not known
		}
	}

	// writes and reads temporary Config.ini files, which runs alone: it held up timing tests when it ran beside them
	[Collection("tja")]
	public class AsioConfigIniTests {
		public AsioConfigIniTests() {
			System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);   // Config.ini is Shift_JIS, as the game registers at start
		}

		private static string TempPath() =>
			Path.Combine(Path.GetTempPath(), "ot_cfg_" + Guid.NewGuid().ToString("N") + ".ini");

		[Fact]
		public void AsioRateAndBuffer_StartAtTheDriversOwn_AndAreSavedAndReadBack() {
			var fresh = new CConfigIni();
			Assert.Equal(0, fresh.nASIOSampleRate);
			Assert.Equal(0, fresh.nASIOBufferFrames);
			string path = TempPath();
			try {
				new CConfigIni { nASIOSampleRate = 48000, nASIOBufferFrames = 32 }.tExport(path);
				var encoding = System.Text.Encoding.GetEncoding(OpenTaiko.OpenTaiko.sEncType);
				string text = File.ReadAllText(path, encoding);
				Assert.Contains("ASIOSampleRate=48000", text);
				Assert.Contains("ASIOBufferFrames=32", text);

				var loaded = new CConfigIni();
				loaded.LoadFromFile(path);
				Assert.Equal(48000, loaded.nASIOSampleRate);
				Assert.Equal(32, loaded.nASIOBufferFrames);
			} finally { File.Delete(path); }
		}
	}
}
