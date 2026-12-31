using System.Diagnostics;

namespace OpDk.Tool;

// opdk run, and the start of a packed game
internal static class Runner {
	internal static int Start(Words words) {
		var project = GameProject.Read(words.Folder);
		if (project.IsLua) return Run(project.Folder, words, !words.Has("--hidden"));
		// a C# game: dotnet starts it again when a file changes
		bool watch = !words.Has("--hidden");
		var info = new ProcessStartInfo("dotnet") { WorkingDirectory = project.Folder };
		foreach (string word in watch ? new[] { "watch", "--project", project.Start, "run", "--" } : ["run", "--project", project.Start, "--"]) info.ArgumentList.Add(word);
		foreach (string name in new[] { "--hidden", "--frames", "--shot", "--graphics" })
			if (words.Has(name)) {
				info.ArgumentList.Add(name);
				if (words[name] is { Length: > 0 } value) info.ArgumentList.Add(name == "--shot" ? Path.GetFullPath(value) : value);
			}
		return Projects.Run(info);
	}

	/// <summary>Runs a Lua game until it ends. 1 after an error in a hidden run.</summary>
	internal static int Run(string folder, Words words, bool reload) {
		var project = GameProject.Read(folder);
		int frames = words["--frames"] is { } n ? int.TryParse(n, out int count) && count > 0 ? count : throw new ArgumentException("--frames needs a number") : words["--shot"] != null ? 60 : 0;
		string? shot = words["--shot"] is { } path ? Path.GetFullPath(path) : null;
		if (shot != null && File.Exists(shot)) throw new IOException($"{shot} exists already");
		bool hidden = words.Has("--hidden");
		var info = new GameInfo(project.Id, project.Width, project.Height) {
			Title = project.Name, Version = project.Version, Icon = project.Icon == "" ? "" : project.PathOf(project.Icon),
			AssetFolder = project.Folder, NativeFolder = AppContext.BaseDirectory,
			// a test starts without the player's files
			UserFolder = hidden ? Path.Combine(Path.GetTempPath(), "opdk", $"{project.Id}-{Environment.ProcessId}") : "",
			Hidden = hidden, FrameStep = hidden && frames > 0 ? 1.0 / 60 : 0, VSync = project.VSync, FrameLimit = project.FrameLimit, Window = hidden ? WindowKind.Window : project.Window,
			Graphics = words["--graphics"] is { } kind ? Enum.TryParse<GraphicsKind>(kind, true, out var k) ? k : throw new ArgumentException($"--graphics can be {string.Join(", ", Enum.GetNames<GraphicsKind>())}") : project.Graphics,
			Sound = project.Needs("sound") ? Bass() : null, Network = project.Uses("net"),
		};
		if (project.Servers != null && project.Uses("net")) UseServers(project);
		using var game = new LuaGame(project) { ReloadOnSave = reload, AddOns = (script, files) => AddOns(project, script, files) };
		try {
			return Engine.Run(info, new Watched(game.First(), frames, shot, hidden)) ? 0 : 1;
		} finally {
			if (project.Uses("data")) CloseData();
			if (hidden) Clean(info.UserFolder);
		}
	}

	private static void Clean(string folder) {
		try {
			if (Directory.Exists(folder)) Directory.Delete(folder, true);
		} catch (Exception x) when (x is IOException or UnauthorizedAccessException) {
			Trace.TraceWarning($"{folder} stays: {x.Message}");
		}
	}

	private static void AddOns(GameProject project, CLuaScript script, string files) {
		script["UI"] = new UI.Uis(Engine.Current!, script.Owned<UI.Ui>());
		if (project.Uses("net")) script["NET"] = NewRooms();
		if (project.Uses("video")) AddVideo(script);
		if (project.Uses("aviutl2")) AddAviUtl2(script);
		if (project.Uses("data")) AddData(script, files);
	}
	// own methods: a part that was left out of a packed game is not looked for
	private static void UseServers(GameProject project) => MeetingServers.Use([.. project.Servers!]);
	private static Func<GameInfo, ISoundPart?> Bass() => BassSound.Start;
	private static void CloseData() => Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
	private static object NewRooms() => new Rooms();
	private static void AddVideo(CLuaScript script) => script["VIDEO"] = new Videos(script.Owned<Video>(), script.strDir);
	private static void AddAviUtl2(CLuaScript script) => script["AVIUTL2"] = new AviUtl2Projects(script.Owned<AviUtl2Project>(), script.strDir);
	private static void AddData(CLuaScript script, string files) {
		Directory.CreateDirectory(files);
		script["DATABASE"] = script.IsWritable ? new DataStores(files) : new ReadOnlyDataStores(files);
		script["SQL"] = new SqlDatabases(files, script.IsWritable);
	}

	// starts the game and counts the frames of a test
	private sealed class Watched(Scene game, int frames, string? shot, bool hidden) : Scene {
		public override bool RunsBelow => true;
		public override void Load() {
			var engine = Engine;
			if (frames > 0 || hidden) engine.FrameEnded += () => {
				if (hidden && engine.Failure != null) { engine.Quit(); return; }
				if (frames == 0) return;
				if (engine.Frame == frames - 1 && shot != null) engine.Capture(shot);
				if (engine.Frame >= frames) engine.Quit();
			};
			if (frames == 1 && shot != null) engine.Capture(shot);
			Scenes.Go(game);
		}
	}
}
