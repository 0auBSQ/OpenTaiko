using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// a skin folder counts as a skin only with its title background, its _boot and _title stages and a
	// SkinConfig.ini version of at least CSkin.MinimumSkinVersion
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

			File.Delete(Path.Combine(dir, "Graphics", "1_Title", "Background.png"));
			Assert.False(skin.bIsValid(dir));
		}

		[Theory]
		[InlineData(null, "unknown")]
		[InlineData("0.6.0.24", "0.6.0.24")]
		public void IncompatibleSkinVersionReportsWarning(string? version, string expectedVersion) {
			var skin = (CSkin)RuntimeHelpers.GetUninitializedObject(typeof(CSkin));
			Add(Path.Combine("Graphics", "1_Title", "Background.png"));
			if (version != null) File.WriteAllText(Path.Combine(dir, "SkinConfig.ini"), $"Version={version}\n");
			using var output = new StringWriter();
			using var listener = new TextWriterTraceListener(output);
			Trace.Listeners.Add(listener);
			try {
				Assert.False(skin.bIsValid(dir, reportIncompatible: true));
				listener.Flush();
				Assert.Contains($"Skin '{Path.GetFileName(dir)}' is incompatible (version {expectedVersion})", output.ToString());
			} finally {
				Trace.Listeners.Remove(listener);
			}
		}

		[Fact]
		public void CompatibleOrIncompleteFoldersDoNotReportVersionWarnings() {
			var skin = (CSkin)RuntimeHelpers.GetUninitializedObject(typeof(CSkin));
			using var output = new StringWriter();
			using var listener = new TextWriterTraceListener(output);
			Trace.Listeners.Add(listener);
			try {
				Assert.False(skin.bIsValid(dir, reportIncompatible: true));
				Add(Path.Combine("Graphics", "1_Title", "Background.png"));
				Add(Path.Combine("Modules", "Stages", "_boot", "Script.lua"));
				Add(Path.Combine("Modules", "Stages", "_title", "Script.lua"));
				File.WriteAllText(Path.Combine(dir, "SkinConfig.ini"), "Version=0.7.0.0\n");
				Assert.True(skin.bIsValid(dir, reportIncompatible: true));
				listener.Flush();
				Assert.DoesNotContain($"Skin '{Path.GetFileName(dir)}' is incompatible", output.ToString());
			} finally {
				Trace.Listeners.Remove(listener);
			}
		}
	}
}
