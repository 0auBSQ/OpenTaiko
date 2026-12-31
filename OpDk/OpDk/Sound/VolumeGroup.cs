namespace OpDk;

/// <summary>Sounds whose volume is changed together, by a name of the game's choice.</summary>
internal sealed class VolumeGroup {
	private static readonly Dictionary<string, VolumeGroup> _groups = new(StringComparer.OrdinalIgnoreCase);
	private readonly List<WeakReference<Sound>> _sounds = new();

	internal static VolumeGroup Of(string name) {
		if (!_groups.TryGetValue(name, out var g)) _groups[name] = g = new VolumeGroup();
		return g;
	}
	internal static void Reset() { _groups.Clear(); _master = 1; ForScripts = false; }
	/// <summary>Sounds made by scripts join the groups sound, voice and music.</summary>
	internal static bool ForScripts;

	private double _gain = 1;
	internal double Gain {
		get => _gain;
		set {
			_gain = value;
			Apply();
		}
	}
	private static double _master = 1;
	internal static double Master {
		get => _master;
		set {
			_master = value;
			foreach (var g in _groups.Values) g.Apply();
		}
	}
	private double _duck = 1;
	/// <summary>1 as loud as set, less while other sounds must be heard.</summary>
	internal double Duck { get => _duck; set { _duck = value; Apply(); } }
	internal double Total => _gain * _master * _duck;
	private void Apply() {
		_sounds.RemoveAll(s => !s.TryGetTarget(out _));
		foreach (var s in _sounds)
			if (s.TryGetTarget(out var sound)) sound.ApplyGroup();
	}
	internal void Add(Sound sound) => _sounds.Add(new(sound));
}

/// <summary>Volumes from 0 to 1 by group: "music", "sound" or any name given to Assets.Sound.</summary>
public sealed class Volume {
	private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
	internal Volume() { }

	public double Master { get => VolumeGroup.Master; set => VolumeGroup.Master = Math.Clamp(value, 0, 1); }
	public double this[string group] {
		get => VolumeGroup.Of(group).Gain;
		set {
			_names.Add(group);
			VolumeGroup.Of(group).Gain = Math.Clamp(value, 0, 1);
		}
	}

	// groups on their way to another level
	private readonly Dictionary<string, (double from, double to, double at, double seconds)> _ducks = new(StringComparer.OrdinalIgnoreCase);
	/// <summary>Moves a group to a part of its volume, such as 0.3 while a message speaks, and with 1 back again. The volume the player chose stays.</summary>
	public void Duck(string group, double level, double seconds = 0.35) {
		level = Math.Clamp(level, 0, 1);
		if (_ducks.TryGetValue(group, out var now) && now.to == level) return;
		var g = VolumeGroup.Of(group);
		_ducks[group] = (g.Duck, level, 0, seconds);
		if (seconds <= 0) g.Duck = level;
	}
	internal void EndDucks() {
		foreach (string group in _ducks.Keys) VolumeGroup.Of(group).Duck = 1;
		_ducks.Clear();
	}
	internal void Step(double dt) {
		foreach (var (group, d) in _ducks.ToArray()) {
			if (d.at >= d.seconds) continue;
			double at = Math.Min(d.seconds, d.at + dt);
			_ducks[group] = d with { at = at };
			VolumeGroup.Of(group).Duck = Ease.Between(d.from, d.to, "smooth", at / d.seconds);
		}
	}

	/// <summary>Takes the volumes kept in the settings as opdk.volume.name.</summary>
	public void ReadFrom(Settings settings, params string[] groups) {
		Master = settings.Get("opdk.volume.master", Master);
		foreach (string g in groups) this[g] = settings.Get("opdk.volume." + g, this[g]);
	}
	public void WriteTo(Settings settings) {
		settings.Set("opdk.volume.master", Master);
		foreach (string g in _names) settings.Set("opdk.volume." + g, this[g]);
	}
}
