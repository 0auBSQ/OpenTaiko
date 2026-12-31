using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace OpDk.Tool;

// opdk pack
internal static class Packer {
	private static readonly string[] Systems = ["win-x64", "linux-x64"];
	// files of the add-ons, by the start of their name
	private static readonly Dictionary<string, string[]> Files = new() {
		["sound"] = ["OpDk.Bass", "bass", "libbass", "ManagedBass"],
		["video"] = ["OpDk.Video", "FFmpeg"],
		["data"] = ["OpDk.Data", "LightningDB", "lmdb", "liblmdb", "SQLitePCLRaw", "e_sqlite3", "libe_sqlite3", "Microsoft.Data.Sqlite"],
		["net"] = ["OpDk.Net"],
		["aviutl2"] = ["OpDk.AviUtl2"],
	};
	private static readonly Dictionary<string, string[]> Texts = new() {
		["sound"] = ["bass.txt", "bass_fx.txt", "managedbass.txt", "libopus.txt", "libogg-libvorbis.txt"], ["video"] = ["ffmpeg.txt", "ffmpeg-autogen.txt"], ["data"] = ["lmdb.txt", "sqlite.txt"],
	};

	internal static int Pack(Words words) {
		string system = words.Plain.FirstOrDefault(Systems.Contains) ?? RuntimeInformation.RuntimeIdentifier.Split('-')[0] switch { "win" => "win-x64", "linux" => "linux-x64", _ => throw new ArgumentException($"Name a system: {string.Join(" or ", Systems)}") };
		var project = GameProject.Read(words.Plain.FirstOrDefault(w => !Systems.Contains(w)) ?? ".");
		string into = Path.TrimEndingDirectorySeparator(Path.GetFullPath(words["--out"] ?? Path.Combine(project.Folder, "pack", $"{project.Id}-{system}")));
		if (Directory.Exists(into) && Directory.EnumerateFileSystemEntries(into).Any()) throw new IOException($"{into} is not empty");
		string end = system.StartsWith("win") ? ".exe" : "";

		if (project.IsLua) {
			CopyPlayer(Player(system), into, project);
			CopyGame(project, Path.Combine(into, "game"), into);
			string program = Path.Combine(into, project.Id + end);
			File.Move(Path.Combine(into, "opdk-tool" + end), program);
			if (end != "") HideConsole(program);
		} else {
			Publish(project.PathOf(project.Start), system, into);
			if (Directory.Exists(Path.Combine(project.Folder, "assets"))) CopyAll(Path.Combine(project.Folder, "assets"), Path.Combine(into, "assets"), _ => true);
		}
		WriteLicences(project, into);
		long size = Directory.GetFiles(into, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
		Console.WriteLine($"Packed {into}, {size / 1048576.0:0} MB");
		if (project.Needs("sound")) Console.WriteLine("The sound part, BASS, is free for games that earn no money. A game that does needs a licence from un4seen.com.");
		return 0;
	}

	// a folder with this program and the .NET runtime
	private static string Player(string system) {
		string given = Path.Combine(AppContext.BaseDirectory, "players", system);
		if (Directory.Exists(given)) return given;
		// this program is one itself
		bool own = system.StartsWith("win") == OperatingSystem.IsWindows() && File.Exists(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "coreclr.dll" : "libcoreclr.so"));
		if (own) return AppContext.BaseDirectory;
		if (Projects.Sources is not { } sources) throw new IOException($"This opdk has no player for {system}");
		string made = Path.Combine(sources, "OpDk.Tool", "bin", "players", system);
		Publish(Path.Combine(sources, "OpDk.Tool", "OpDk.Tool.csproj"), system, made);
		return made;
	}

	private static void Publish(string project, string system, string into) {
		var info = new ProcessStartInfo("dotnet");
		foreach (string word in new[] { "publish", project, "-c", "Release", "-r", system, "--self-contained", "true", "-o", into, "-v", "q", "--nologo", "-p:DebugType=none" }) info.ArgumentList.Add(word);
		if (Projects.Run(info) != 0) throw new IOException("dotnet publish failed");
	}

	private static void CopyPlayer(string from, string into, GameProject project) {
		string[] unused = Files.Where(p => !project.Needs(p.Key)).SelectMany(p => p.Value).ToArray();
		CopyAll(from, into, file => {
			string first = file.Split('/')[0];
			if (first is "templates" or "players" or "licenses" or "game" || first.EndsWith(".pdb") || first is "opdk" or "opdk.exe" or "createdump" or "createdump.exe" || first.StartsWith("mscordaccore") || first.StartsWith("mscordbi")) return false;
			return !unused.Any(u => first.StartsWith(u, StringComparison.OrdinalIgnoreCase));
		});
	}

	// files of the game without those of its author's tools
	private static void CopyGame(GameProject project, string into, string output) => CopyAll(project.Folder, into, file => {
		if (Path.GetFullPath(Path.Combine(project.Folder, file)).StartsWith(output + Path.DirectorySeparatorChar)) return false;
		string[] parts = file.Split('/');
		return !parts.Any(p => p.StartsWith('.')) && parts[0] != "pack" && !file.EndsWith(".bak");
	});

	private static void CopyAll(string from, string into, Func<string, bool> take) {
		foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) {
			string name = Path.GetRelativePath(from, file).Replace('\\', '/');
			if (!take(name)) continue;
			string to = Path.Combine(into, name);
			Directory.CreateDirectory(Path.GetDirectoryName(to)!);
			File.Copy(file, to, true);   // dotnet publish may have copied it
		}
	}

	// the texts of the parts in use, then those of the game
	private static void WriteLicences(GameProject project, string into) {
		string folder = Path.Combine(AppContext.BaseDirectory, "licenses");
		var others = Texts.Where(t => !project.Needs(t.Key)).SelectMany(t => t.Value).ToHashSet();
		if (!project.IsLua) others.UnionWith(["lua.txt", "nlua.txt", "keralua.txt"]);
		var all = new StringBuilder();
		void Add(string file) => all.Append($"==== {Path.GetFileNameWithoutExtension(file)}\n\n{File.ReadAllText(file).Trim()}\n\n\n");
		foreach (string file in Directory.GetFiles(folder, "*.txt").Order(StringComparer.Ordinal))
			if (!others.Contains(Path.GetFileName(file))) Add(file);
		string own = Path.Combine(project.Folder, "licenses");
		if (Directory.Exists(own)) foreach (string file in Directory.GetFiles(own, "*.txt").Order(StringComparer.Ordinal)) Add(file);
		File.WriteAllText(Path.Combine(into, "licenses.txt"), all.ToString().ReplaceLineEndings());
	}

	// Windows opens no console for a program of the kind 2
	private static void HideConsole(string program) {
		using var file = new FileStream(program, FileMode.Open, FileAccess.ReadWrite);
		using var read = new BinaryReader(file);
		file.Position = 0x3C;
		int at = read.ReadInt32();
		file.Position = at;
		if (read.ReadUInt32() != 0x4550) throw new InvalidDataException($"{program} is no Windows program");
		file.Position = at + 0x5C;
		file.Write([2, 0]);
	}
}
