using System.Reflection;
using FDK;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests;

// CSkin.CSystemSound.ApplyLoudness: a song preview gets the gain the song has in gameplay, and fades on top of it
public class SongPreviewLoudnessTests {
	private static readonly SongGainController Controller = new() { ApplyLoudnessMetadata = true, TargetLoudness = new Lufs(-14) };

	private static (CSkin.CSystemSound Preview, CSound?[] Sounds) Create() {
		var preview = new CSkin.CSystemSound("song.ogg", false, false, false, ESoundGroup.SongPreview);
		var sounds = (CSound?[])typeof(CSkin.CSystemSound)
			.GetField("rSound", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(preview)!;
		for (int i = 0; i < sounds.Length; i++) sounds[i] = new CSound(ESoundGroup.SongPreview);
		return (preview, sounds);
	}

	[Theory]
	[InlineData(-9.5)]
	[InlineData(-20.0)]
	public void GainIsTheOneOfGameplay(double integrated) {
		var loudness = new LoudnessMetadata(new Lufs(integrated), new Lufs(-1));
		var song = new CSound(ESoundGroup.SongPlayback);
		Controller.Set(CSound.DefaultSongVol, loudness, song);

		var (preview, sounds) = Create();
		preview.ApplyLoudness(loudness, Controller);

		Assert.Equal(-14 - integrated, song.GetGainLufs().ToDouble(), 6);
		Assert.All(sounds, s => Assert.Equal(song.GetGainLufs(), s!.GetGainLufs()));
	}

	[Fact]
	public void FadingKeepsTheGainAndReadsBackTheVolumeSet() {
		var (preview, sounds) = Create();
		preview.ApplyLoudness(new LoudnessMetadata(new Lufs(-9.5), new Lufs(-1)), Controller);
		Assert.Equal(100, preview.VolumePercent);

		foreach (double volume in new[] { 0.0, 25.0, 100.0 }) {
			preview.SetVolume(volume);
			Assert.Equal(volume, preview.VolumePercent, 3);
			Assert.All(sounds, s => {
				Assert.Equal(-4.5, s!.GetGainLufs().ToDouble(), 6);
				Assert.Equal((float)volume, s.AutomationLevel);
			});
		}
	}

	[Fact]
	public void SongNotMeasuredYetPlaysAsBefore() {
		var (preview, sounds) = Create();
		preview.ApplyLoudness(null, Controller);
		preview.SetVolume(50);

		Assert.Equal(50, preview.VolumePercent, 3);
		Assert.All(sounds, s => {
			Assert.Equal(50, s!.GetGainPercent(), 3);
			Assert.Equal(CSound.DefaultAutomationLevel, s.AutomationLevel);
		});
	}
}
