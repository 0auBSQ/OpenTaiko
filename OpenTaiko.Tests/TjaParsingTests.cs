using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using FDK.ExtensionMethods;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// ── data-driven TJA chart-parser tests ────────────────────────────────────────────────────────────
	// Each case in TjaCases/ is a .json expectation file pointing at a .tja chart (default: the same
	// basename). The runner parses the chart through the real t入力 path and checks only the keys the
	// case declares. Add a new case = drop in a tja + json pair, no code change.
	//
	// JSON schema (everything optional):
	//   { "tja": "file.tja", "difficulty": 0-4 (default 3 = Oni), "loadChart": true,
	//     "expect": { "title", "bpm",
	//                 "dons", "kas", "bigDons", "bigKas", "rolls", "bigRolls", "balloons", "rollEnds",
	//                 "gogoStarts", "gogoEnds",
	//                 "monotonicTimes": true, "noteGapsMs": [..], "gapToleranceMs": 10 } }
	//
	// CTja is coupled to OpenTaiko statics, so the fixture bootstraps a default config via reflection
	// (the property's setter is private) and a dummy current stage (CTja.Activate dereferences it).
	public class TjaFixture {
		public TjaFixture() {
			var prop = typeof(OpenTaiko.OpenTaiko).GetProperty("ConfigIni",
				BindingFlags.Public | BindingFlags.Static);
			if (prop.GetValue(null) == null)
				prop.SetValue(null, new CConfigIni());
			// any stage whose id != SongLoading keeps Activate() off the Skin-dependent path
			if (OpenTaiko.OpenTaiko.rCurrentStage == null)
				OpenTaiko.OpenTaiko.rCurrentStage = new CStage();
		}

		internal static CTja ParseTjaFile(string path, Difficulty difficulty = Difficulty.Oni, int playerCount = 1, int playerSide = 0, bool loadChart = true) {
			OpenTaiko.OpenTaiko.ConfigIni.nPlayerCount = playerCount;
			var tja = new CTja();
			tja.Activate();   // allocates listChip & friends (CActivity lifecycle)
			tja.tInput(path, difficulty, playerSide, loadChart, 0);
			return tja;
		}

		internal static CTja ParseTjaText(string tmpDirPrefix, string filename, string content, Difficulty difficulty = Difficulty.Oni, int playerCount = 1, int playerSide = 0, bool loadChart = true) {
			using TempDir dir = new(tmpDirPrefix);
			string p = Path.Combine(dir, filename);
			File.WriteAllText(p, content);
			return ParseTjaFile(p, difficulty, playerCount, playerSide, loadChart);
		}
	}

	[Collection("tja")]
	public class TjaParsingTests : IClassFixture<TjaFixture> {
		public TjaParsingTests(TjaFixture _) { }

		private static string CasesDir => Path.Combine(AppContext.BaseDirectory, "TjaCases");

		// chip channels (see NotesManager.cs)
		private static readonly Dictionary<string, int> CountKeys = new() {
			["dons"] = 0x11, ["kas"] = 0x12, ["bigDons"] = 0x13, ["bigKas"] = 0x14,
			["rolls"] = 0x15, ["bigRolls"] = 0x16, ["balloons"] = 0x17, ["rollEnds"] = 0x18,
			["gogoStarts"] = 0x9E, ["gogoEnds"] = 0x9F,
		};

		public static IEnumerable<object[]> Cases()
			=> Directory.GetFiles(CasesDir, "*.json")
				.OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
				.Select(p => new object[] { Path.GetFileNameWithoutExtension(p) });

		private static readonly JsonSerializerOptions deserializeDoubleOption = new() {
			NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
		};

		[Theory]
		[MemberData(nameof(Cases))]
		public void Case(string name) {
			using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(CasesDir, name + ".json")));
			var root = doc.RootElement;
			string? tjaName = root.TryGetProperty("tja", out var t) ? t.GetString() : name + ".tja";
			bool loadChart = !root.TryGetProperty("loadChart", out var lc) || lc.GetBoolean();
			if (root.TryGetProperty("cases", out var cases)) { // grouped case for testing multiple difficulties or player-sides
				foreach (var (expect, i) in cases.EnumerateArray().Select((v, i) => (v, i)))
					SimpleCase($"{name}#{i + 1}", tjaName, loadChart, expect);
			} else {
				SimpleCase(name, tjaName, loadChart, root);
			}
		}

		private static void SimpleCase(string name, string? tjaName, bool loadChart, JsonElement root) {
			Difficulty difficulty = root.TryGetProperty("difficulty", out var d) ? (Difficulty)d.GetInt32() : Difficulty.Oni;
			int playerCount = root.TryGetProperty("playerCount", out var pc) ? pc.GetInt32() : 1;
			int playerSide = root.TryGetProperty("playerSide", out var ps) ? ps.GetInt32() : 0;

			var tja = Parse((tjaName == null) ? null : Path.Combine(CasesDir, tjaName), difficulty, playerCount, playerSide, loadChart);
			Assert.NotNull(tja.listChip);   // the parse must at least have survived

			// every loaded chart: listChip in CChip order (the hit search binary-searches it)
			if (loadChart) {
				var l = tja.listChip;
				for (int k = 1; k < l.Count; k++)
					Assert.True(l[k - 1].CompareTo(l[k]) <= 0,
						$"{name}: chip {k} (ch{l[k].nChannelNo:X2} at {l[k].dbSoundTimems}ms) sorts before chip {k - 1} (ch{l[k - 1].nChannelNo:X2} at {l[k - 1].dbSoundTimems}ms)");
			}

			if (!root.TryGetProperty("expect", out var exp)) return;

			if (exp.TryGetProperty("title", out var v))
				Assert.Equal(v.GetString(), tja.TITLE.GetString(""));
			if (exp.TryGetProperty("bpm", out v))
				Assert.Equal(v.Deserialize<double>(deserializeDoubleOption), tja.BPM, 3);

			foreach (var (key, channel) in CountKeys) {
				if (!exp.TryGetProperty(key, out v)) continue;
				int actual = tja.listChip.Count(c => c.nChannelNo == channel);
				Assert.True(v.GetInt32() == actual, $"{name}: {key} expected {v.GetInt32()}, got {actual}");
			}

			if (exp.TryGetProperty("monotonicTimes", out v) && v.GetBoolean()) {
				var times = NoteTimes(tja);
				Assert.True(times.Count > 0, $"{name}: no playable notes to check monotonicity on");
				Assert.Equal(times.OrderBy(x => x).ToList(), times);
			}

			if (exp.TryGetProperty("noteGapsMs", out v)) {
				uint tol = (uint)Math.Max(0, exp.TryGetProperty("gapToleranceMs", out var tv) ? tv.GetInt32() : 10);
				var times = NoteTimes(tja);
				var gaps = times.Zip(times.Skip(1), (a, b) => b.SaturatingSubBy(a)).ToList();
				var want = v.EnumerateArray().Select(x => x.GetInt64()).ToList();
				Assert.True(want.Count == gaps.Count,
					$"{name}: expected {want.Count} note gaps, got {gaps.Count} [{string.Join(", ", gaps)}]");
				for (int i = 0; i < want.Count; i++)
					Assert.True(want[i].AbsDiffTo(gaps[i]) <= tol,
						$"{name}: gap {i} expected {want[i]}±{tol}ms, got {gaps[i]}ms");
			}

			if (exp.TryGetProperty($"popCounts", out v)) {
				var popcounts = GenericBalloonPopCount(tja);
				var want = v.EnumerateArray().Select(x => x.GetInt32()).ToList();
				Assert.True(want.Count == popcounts.Count,
					$"{name}: expected {want.Count} pop counts, got {popcounts.Count} [{string.Join(", ", popcounts)}]");
				for (int i = 0; i < want.Count; ++i)
					Assert.True(want[i] == popcounts[i],
						$"{name}: popcount {i} expected {want[i]} hits, got {popcounts[i]} hits");
			}
		}

		/// <summary>Parse in a temp copy: t入力 writes a uniqueID.json next to the chart.</summary>
		private static CTja Parse(string? tjaPath, Difficulty difficulty, int playerCount, int playerSide, bool loadChart) {
			using TempDir dir = new("ot_tja_");
			string p = dir; // unloadable as file
			if (!string.IsNullOrEmpty(tjaPath)) {
				p = Path.Combine(dir, Path.GetFileName(tjaPath));
				File.Copy(tjaPath, p);
			}
			return TjaFixture.ParseTjaFile(p, difficulty, playerCount, playerSide, loadChart);
		}

		// listChip order (the engine's play order) — monotonicity is checked against it, not re-sorted
		private static List<long> NoteTimes(CTja tja)
			=> tja.listChip.Where(c => NotesManager.IsHittableNote(c))
				.Select(c => c.nSoundTimems).ToList();

		// listNoteChip[] order (the definition order), includes branches in their definition order as in TJA
		// (or listChip[] sorted by CChip.idxDefine in case listNoteChip[] has different order in the future)
		private static List<int> GenericBalloonPopCount(CTja tja)
			=> tja.listNoteChip
				.Where(c => NotesManager.IsGenericBalloon(c))
				.Select(c => c.nBalloon)
				.ToList();
	}

	[CollectionDefinition("tja", DisableParallelization = true)]
	public class TjaCollection { }
}