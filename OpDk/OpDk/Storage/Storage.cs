namespace OpDk;

/// <summary>Files in the folder of a script.</summary>
public class Storage {
	private string DirPath;
	// false in read-only modules: the writes then log an error and write nothing
	protected readonly bool _writable;

	public Storage(string dirPath, bool writable = true) {
		DirPath = dirPath;
		_writable = writable;
	}

	protected static void BlockWrite(string member)
		=> EngineHost.Current.Error($"[ROActivity] '{member}' is a write operation and is not allowed in a read-only module.");

	public virtual string[] GetFiles(string dir, string ext) {
		string fullPath = Path.Combine(DirPath, dir);
		string[] files = Directory.GetFiles(fullPath, ext);
		string[] realFileNames = new string[files.Length];

		for (int i = 0; i < files.Length; i++) {
			realFileNames[i] = files[i].Remove(0, fullPath.Length - dir.Length);
		}

		return realFileNames;
	}

	public virtual bool FileExists(string path) {
		string fullPath = Path.Combine(DirPath, path);
		return File.Exists(fullPath);
	}

	public virtual bool DirectoryExists(string path) {
		string fullPath = Path.Combine(DirPath, path);
		return Directory.Exists(fullPath);
	}

	/// <summary>Write text to a file under the stage directory (creating subdirectories as needed). Rejects
	/// absolute paths and ".." traversal so a stage can only write inside its own folder. Returns true on success.</summary>
	public virtual bool WriteText(string name, string contents) {
		if (!_writable) { BlockWrite("STORAGE.WriteText"); return false; }
		if (string.IsNullOrEmpty(name) || Path.IsPathRooted(name)) return false;
		string fullPath = Path.GetFullPath(Path.Combine(DirPath, name));
		string root = Path.GetFullPath(DirPath);
		if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return false;
		try {
			string? dir = Path.GetDirectoryName(fullPath);
			if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
			File.WriteAllText(fullPath, contents);
			return true;
		} catch { return false; }
	}

	/// <summary>Read a file's raw text (under the stage dir, or an absolute path), or null if missing.</summary>
	public virtual string? ReadText(string name) {
		try {
			string full = Path.IsPathRooted(name) ? name : Path.Combine(DirPath, name);
			return File.Exists(full) ? File.ReadAllText(full) : null;
		} catch { return null; }
	}

	/// <summary>Absolute path of a file under the stage directory (for display), or null.</summary>
	public virtual string? GetFullPath(string name) {
		if (string.IsNullOrEmpty(name) || Path.IsPathRooted(name)) return null;
		return Path.GetFullPath(Path.Combine(DirPath, name));
	}

	/// <summary>Open the OS file browser with this file selected (so a player can grab/share it — e.g. a room
	/// code .txt). Falls back to opening the containing folder. Windows/macOS/Linux. Returns true on success.</summary>
	public bool RevealInExplorer(string name) {
		try {
			string? full = GetFullPath(name);
			if (full == null) return false;
			string? dir = Path.GetDirectoryName(full);
			if (File.Exists(full) && OperatingSystem.IsWindows())
				System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = "explorer.exe", Arguments = "/select,\"" + full + "\"", UseShellExecute = true });
			else if (File.Exists(full) && OperatingSystem.IsMacOS())
				System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = "open", Arguments = "-R \"" + full + "\"", UseShellExecute = false });
			else
				System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = dir, UseShellExecute = true });   // just open the folder
			return true;
		} catch { return false; }
	}
}
