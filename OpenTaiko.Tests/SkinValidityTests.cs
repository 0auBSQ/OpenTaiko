using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// a skin folder counts as a skin only with its _boot and _title stages and a SkinConfig.ini version of at least
	// CSkin.MinimumSkinVersion
	[Collection("lua modules")]   // sequential: ReloadSkinPaths changes the selected skin, a static
	public class SkinValidityTests : IDisposable {
		private readonly string dir = Path.Combine(Path.GetTempPath(), "skin_valid_" + Guid.NewGuid().ToString("N"));

		public SkinValidityTests() => Directory.CreateDirectory(dir);

		public void Dispose() {
			try { Directory.Delete(dir, true); } catch (IOException) { }
		}

		private void Add(string relative) {
			string path = Path.Combine(dir, relative);
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			File.WriteAllText(path, "");
		}

		[Fact]
		public void NeedsTheBootAndTitleStages() {
			var skin = (CSkin)RuntimeHelpers.GetUninitializedObject(typeof(CSkin));
			Add(Path.Combine("Graphics", "1_Title", "Background.png"));
			Assert.False(skin.bIsValid(dir));

			Add(Path.Combine("Modules", "Stages", "_boot", "Script.lua"));
			Assert.False(skin.bIsValid(dir));

			Add(Path.Combine("Modules", "Stages", "_title", "Script.lua"));
			Assert.False(skin.bIsValid(dir));

			File.WriteAllText(Path.Combine(dir, "SkinConfig.ini"), "Name=Old\nVersion=0.6.0.24\n");
			Assert.False(skin.bIsValid(dir));

			File.WriteAllText(Path.Combine(dir, "SkinConfig.ini"), "Name=New\nVersion=0.7.0.0\n");
			Assert.True(skin.bIsValid(dir));

			File.Delete(Path.Combine(dir, "Graphics", "1_Title", "Background.png")); // optional
			Assert.True(skin.bIsValid(dir));
		}

		private string AddSkin(string name, string? config, bool stages = true) {
			string skinDir = Path.Combine(dir, name) + Path.DirectorySeparatorChar;
			Directory.CreateDirectory(skinDir);
			if (config != null) File.WriteAllText(skinDir + "SkinConfig.ini", config);
			if (stages) {
				Add(Path.Combine(name, "Modules", "Stages", "_boot", "Script.lua"));
				Add(Path.Combine(name, "Modules", "Stages", "_title", "Script.lua"));
			}
			return skinDir;
		}

		// the warning lines of one ReloadSkinPaths with `selected` as the skin of Config.ini, and the skin used after it
		private (string[] Warnings, string Used) Reload(string selected) {
			var skin = (CSkin)RuntimeHelpers.GetUninitializedObject(typeof(CSkin));
			skin.strSystemSkinRoot = dir + Path.DirectorySeparatorChar;
			string before = skin.GetCurrentSkinSubfolderFullName(true);
			using var output = new StringWriter();
			using var listener = new TextWriterTraceListener(output);
			Trace.Listeners.Add(listener);
			try {
				skin.SetCurrentSkinSubfolderFullName(selected, true);
				skin.ReloadSkinPaths();
				listener.Flush();
				// only this test's skins: other tests may trace at the same time
				return (output.ToString().Split('\n').Where(l => l.Contains("made for an older OpenTaiko")).ToArray(),
					skin.GetCurrentSkinSubfolderFullName(true));
			} finally {
				Trace.Listeners.Remove(listener);
				skin.SetCurrentSkinSubfolderFullName(before, true);
			}
		}

		[Fact]
		public void TheSelectedOldSkinIsReportedOnce() {
			string old = AddSkin("OldSkin", "Version=0.6.0.24\n");
			string current = AddSkin("NewSkin", "Version=0.7.0.0\n");

			var first = Reload(old);
			Assert.Equal(current, first.Used);
			string warning = Assert.Single(first.Warnings);
			Assert.Contains("'OldSkin'", warning);
			Assert.Contains("0.6.0.24", warning);
			Assert.Contains("'NewSkin' is used instead", warning);

			// the skin used instead is the selected one from then on: the old folder is still there, but no card comes back
			Assert.Empty(Reload(first.Used).Warnings);
		}

		[Theory]
		[InlineData(null)]                  // a backup, a half-copied skin, any other folder
		[InlineData("Name=No version\n")]
		[InlineData("Version=unknown\n")]
		[InlineData("Version=0.7.0.0\n")]   // new enough: refused for its missing stages, not its version
		public void AReplacedSkinWithoutAnOldVersionIsNotReported(string? config) {
			string selected = AddSkin("Selected", config, stages: false);
			string current = AddSkin("NewSkin", "Version=0.7.0.0\n");
			var result = Reload(selected);
			Assert.Equal(current, result.Used);
			Assert.Empty(result.Warnings);
		}

		[Fact]
		public void NoSelectedSkinIsNotReported() {
			AddSkin("OldSkin", "Version=0.6.0.24\n");
			AddSkin("NewSkin", "Version=0.7.0.0\n");
			Assert.Empty(Reload("").Warnings);
		}
	}
}
