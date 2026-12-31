using OpDk;
using OpDk.Tool;

// a packed game
string packed = Path.Combine(AppContext.BaseDirectory, "game");
bool isGame = File.Exists(Path.Combine(packed, GameProject.FileName));
try {
	if (isGame) return Runner.Run(packed, new Words(args), false);
	return args.FirstOrDefault() switch {
		"new" => Projects.New(new Words(args[1..])),
		"run" => Runner.Start(new Words(args[1..])),
		"pack" => Packer.Pack(new Words(args[1..])),
		_ => Help(args is [] or ["help"] or ["--help"]),
	};
} catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException) {
	Console.Error.WriteLine(e.Message);
	return 1;
}

static int Help(bool asked) {
	Console.WriteLine("""
		opdk new <folder> [--lua | --cs]   a small game that already runs
		opdk run [folder]                  starts it, and again when a file changes
		    --hidden  --frames <n>  --graphics <kind>
		    --shot <picture.png>           of the last frame, 60 without --frames
		opdk pack [folder] [win-x64 | linux-x64] [--out <folder>]
		                                   a folder that runs on a PC without OpDk
		""");
	return asked ? 0 : 1;
}

// words after a command: --name, --name value, or plain
internal sealed class Words {
	private static readonly string[] WithValue = ["--frames", "--shot", "--graphics", "--out"];
	private readonly Dictionary<string, string> _named = new();
	public List<string> Plain { get; } = new();
	public Words(string[] words) {
		for (int i = 0; i < words.Length; i++) {
			if (!words[i].StartsWith("--")) Plain.Add(words[i]);
			else if (!WithValue.Contains(words[i])) _named[words[i]] = "";
			else _named[words[i]] = ++i < words.Length ? words[i] : throw new ArgumentException($"{words[i - 1]} needs a value");
		}
	}
	public bool Has(string name) => _named.ContainsKey(name);
	public string? this[string name] => _named.GetValueOrDefault(name);
	public string Folder => Plain.Count > 0 ? Plain[0] : ".";
}
