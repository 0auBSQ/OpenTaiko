
namespace OpenTaiko {
	public class LuaStorageFunc : Storage {
		public LuaStorageFunc(string dirPath, bool writable = true) : base(dirPath, writable) { }

		// ── online lobby codes: written to the shared <exe>/Global/Lobbycodes/ folder (NOT a stage dir) ────────
		private static string LobbyCodesDir() => Path.Combine(OpenTaiko.strEXEFolder, "Global", "Lobbycodes");
		/// <summary>Write a lobby code to <exe>/Global/Lobbycodes/&lt;name&gt;. Access is limited to that subfolder
		/// (rooted paths / ".." rejected). Returns true on success.</summary>
		public bool WriteLobbyCode(string name, string contents) {
			if (!_writable) { BlockWrite("STORAGE.WriteLobbyCode"); return false; }
			if (string.IsNullOrEmpty(name) || Path.IsPathRooted(name) || name.Contains("..")) return false;
			try {
				string dir = LobbyCodesDir();
				Directory.CreateDirectory(dir);
				File.WriteAllText(Path.Combine(dir, name), contents);
				return true;
			} catch { return false; }
		}
		/// <summary>Open the OS file browser at <exe>/Global/Lobbycodes/.</summary>
		public bool RevealLobbyCodes() {
			try {
				string dir = LobbyCodesDir(); Directory.CreateDirectory(dir);
				if (OperatingSystem.IsWindows())
					System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = "explorer.exe", Arguments = "\"" + dir + "\"", UseShellExecute = true });
				else
					System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = dir, UseShellExecute = true });
				return true;
			} catch { return false; }
		}
	}
}
