using System;
using System.IO;

namespace OpenTaiko {
	// paths a stage script gives, seen from the stage folder
	internal static class StageFiles {
		/// <summary>whether upper and lower case name the same file.</summary>
		internal static StringComparison Compare => OperatingSystem.IsLinux() || OperatingSystem.IsAndroid() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

		/// <summary>full path of a file inside the stage folder; anything outside throws.</summary>
		internal static string Full(string dir, string path) {
			string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)) + Path.DirectorySeparatorChar;
			string full = string.IsNullOrWhiteSpace(path) || path.Contains('\0') ? "" : Path.GetFullPath(Path.Combine(root, path));
			if (full.Length <= root.Length || !full.StartsWith(root, Compare))
				throw new ArgumentException($"\"{path}\" is not a file of the stage folder");
			return full;
		}

		/// <summary>text of a file inside the stage folder, null when missing.</summary>
		internal static string? Text(string dir, string path) {
			string full = Full(dir, path);
			return File.Exists(full) ? File.ReadAllText(full) : null;
		}

		/// <summary>models and textures: starts in the stage folder, may point elsewhere.</summary>
		internal static string Any(string dir, string path) => Path.IsPathRooted(path) ? path : Path.Combine(dir, path);
	}
}
