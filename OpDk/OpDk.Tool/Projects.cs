using System.Diagnostics;
using System.Reflection;
using System.Text.RegularExpressions;

namespace OpDk.Tool;

// opdk new
internal static class Projects {
	internal static string Version => typeof(Engine).Assembly.GetName().Version!.ToString(3);
	/// <summary>Folder of the OpDk sources, null when the tool came without them.</summary>
	internal static string? Sources {
		get {
			string? path = typeof(Projects).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "Sources")?.Value;
			return path != null && Directory.Exists(Path.Combine(path, "OpDk.Tool")) ? Path.GetFullPath(path) : null;
		}
	}

	internal static int New(Words words) {
		if (words.Plain.Count != 1) throw new ArgumentException("opdk new <folder> [--lua | --cs]");
		string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(words.Plain[0])), name = Path.GetFileName(folder);
		string id = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');
		if (id == "") throw new ArgumentException("The name of the folder needs letters or digits");
		if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any()) throw new IOException($"{folder} is not empty");
		bool cs = words.Has("--cs");
		if (cs && Sources == null) throw new IOException("A C# game needs the OpDk sources on this PC, and this opdk came without them");
		string from = Path.Combine(AppContext.BaseDirectory, "templates", cs ? "csharp" : "lua");
		foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) {
			string to = Path.Combine(folder, Path.GetRelativePath(from, file).Replace("GAME", id).Replace(".template", ""));
			Directory.CreateDirectory(Path.GetDirectoryName(to)!);
			File.WriteAllText(to, File.ReadAllText(file).Replace("$ID$", id).Replace("$NAME$", name.Replace("\\", "").Replace("\"", ""))
				.Replace("$VERSION$", Version).Replace("$OPDK$", (Sources ?? "").Replace('\\', '/')));
		}
		Console.WriteLine($"Made {folder}\nStart it with: opdk run {words.Plain[0]}");
		return 0;
	}

	internal static int Run(ProcessStartInfo info) {
		using var process = Process.Start(info) ?? throw new IOException($"{info.FileName} did not start");
		process.WaitForExit();
		return process.ExitCode;
	}
}
