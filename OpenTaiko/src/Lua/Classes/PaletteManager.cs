using Newtonsoft.Json.Linq;

namespace OpenTaiko;

/// <summary>
/// The active palette of each player slot; the gradients come from <see cref="GradientCache"/>.
/// </summary>
public static class PaletteManager {
	private static readonly PaletteGradientEntry?[] _slots = new PaletteGradientEntry?[5];

	public static void   SetSlot(int slot, PaletteGradientEntry? entry) { if (slot is >= 0 and < 5) _slots[slot] = entry; }
	public static PaletteGradientEntry? GetSlot(int slot)               => slot is >= 0 and < 5 ? _slots[slot] : null;

	/// <summary>
	/// Returns the palette for the given player spot (0-based), resolving virtual slot mounts.
	/// Returns null when the spot is occupied by an AI or virtual slot (which has no save-backed palette).
	/// </summary>
	public static PaletteGradientEntry? GetEffectivePalette(int playerSpot) {
		if (playerSpot is < 0 or >= 5) return null;
		string? mount = CVirtualSlotManager.GetMount(playerSpot);
		if (mount == null) return _slots[playerSpot];
		// Redirected to another save slot ("1P"–"5P")
		if (mount.Length == 2 && mount[1] == 'P' && char.IsDigit(mount[0])) {
			int n = mount[0] - '0';
			if (n >= 1 && n <= 5) return _slots[n - 1];
		}
		// AI or V1-V5: no palette
		return null;
	}

	/// <summary>
	/// Reads the saved palette index from the player's save file, parses the character's
	/// Palettes.json, and sets the palette slot. Call this before constructing
	/// <see cref="TextureLoader.PlayerCharacters"/>[player] so the constructor picks it up.
	/// </summary>
	public static void RestoreFromSave(int player) {
		if (player is < 0 or >= 5) return;
		SetSlot(player, null);   // plain unless the saved palette has colours
		var sf = OpenTaiko.SaveFileInstances?[player];
		if (sf == null) return;

		var chars = OpenTaiko.Tx?.Characters;
		if (chars == null || chars.Length == 0) return;
		int charaIdx = Math.Clamp(sf.data.Character, 0, chars.Length - 1);
		var chara = chars[charaIdx];
		if (chara == null || string.IsNullOrEmpty(chara.dirName)) return;

		// an unset counter reads 0: the first palette, which is drawn plain only when it has no stops
		long savedIdx = (long)sf.tGetGlobalCounter(".character_palette_" + chara.dirName);
		if (savedIdx < 0) return;

		string palettesPath = Path.Combine(chara._path, "Palettes.json");
		if (!File.Exists(palettesPath)) return;

		try {
			if (JToken.Parse(File.ReadAllText(palettesPath)) is not JArray arr) return;
			if (savedIdx >= arr.Count) return;

			var entryToken = arr[(int)savedIdx];
			float blend    = entryToken["blend"]?.ToObject<float>() ?? 0f;
			if (entryToken["stops"] is not JArray stopsArr || stopsArr.Count < 2) return;

			var list = new List<(float Pos, float R, float G, float B, float A)>();
			foreach (JToken s in stopsArr) {
				if (s is not JArray sa || sa.Count < 4) continue;
				list.Add((
					sa[0].ToObject<float>(),
					sa[1].ToObject<float>() / 255f,
					sa[2].ToObject<float>() / 255f,
					sa[3].ToObject<float>() / 255f,
					sa.Count >= 5 ? sa[4].ToObject<float>() / 255f : 1f));
			}
			if (list.Count < 2) return;

			var entry = GradientCache.GetOrCreate(GradientCache.BuildCacheKey(list, blend), list, blend);
			if (entry != null) SetSlot(player, entry);
		} catch { }
	}
}
