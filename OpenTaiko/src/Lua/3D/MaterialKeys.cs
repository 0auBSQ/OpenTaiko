using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenTaiko {
	// one bit per feature of the material shader
	[Flags]
	internal enum MatBits : ulong {
		None = 0,
		Lit = 1, Spec = 2, NormalMap = 4, OrmMap = 8, EmisMap = 16, Cutout = 32, Blend = 64, OneSide = 128, Uvx = 256, Tangents = 512, Uv2 = 1024, VColor = 2048,
		Layers = 4096, Detail = 8192, Height = 1 << 14, Coat = 1 << 15, Sheen = 1 << 16, Aniso = 1 << 17, Film = 1 << 18, Foliage = 1 << 19, Skin = 1 << 20, Frame = 1 << 21,
		// state of the scene or batch
		Shadows = 1 << 22, Env = 1 << 23, FogSky = 1 << 24, Grid = 1 << 25, FogLin = 1 << 26, Peers = 1 << 27,
		Tone = 7u << 28,   // curve + 1, 0 = none
		Dither = 1u << 31,
		Lmap = 1ul << 32, Clusters = 1ul << 33, Cascades = 1ul << 34, LampShadows = 1ul << 35, ScreenAo = 1ul << 36, Skinned = 1ul << 37, Instanced = 1ul << 38, Morphed = 1ul << 39,
		Area = 1ul << 40, Cookies = 1ul << 41, Decals = 1ul << 42, SceneCopy = 1ul << 43, Prepass = 1ul << 44, Motion = 1ul << 45, Fade = 1ul << 46, AirFog = 1ul << 47,
		Probes = 1ul << 48, EnvBox = 1ul << 49, SoftShadows = 1ul << 50,
		Transmit = 1ul << 51, Flow = 1ul << 52, Thick = 1ul << 53, Bent = 1ul << 54, Displace = 1ul << 55, Masks = 1ul << 56,
		Ground = 1ul << 57, Scatter = 1ul << 58, Impostor = 1ul << 59, Shine = 1ul << 60, AirVolume = 1ul << 61
	}

	/// <summary>One shader program. Code: 0 none, else the id of snippets and parameter names.</summary>
	internal readonly record struct MatKey(ulong Bits, int Code) {
		internal bool Has(MatBits bits) => ((MatBits)Bits & bits) == bits;

		/// <summary>#define lines for behind #version. env8: panoramas in display values. output: the output snippet is set.</summary>
		internal string Defines(int peers = 0, bool env8 = false, bool output = false) {
			var s = new StringBuilder();
			foreach (var (bit, name) in MaterialKeys.Names) if (Has(bit)) s.Append("#define ").Append(name).Append('\n');
			if (env8 && Has(MatBits.Env)) s.Append("#define ENV8\n");
			if (output) s.Append("#define SLOT_OUTPUT\n");
			ulong tone = (Bits & (ulong)MatBits.Tone) >> 28;
			if (tone > 0) s.Append("#define TONE ").Append(tone - 1).Append('\n');
			if (Has(MatBits.Peers) && peers > 0) s.Append("#define PROP_PEERS ").Append(peers).Append('\n');
			return s.ToString();
		}

		/// <summary>Bit names for log lines.</summary>
		public override string ToString() {
			var bits = (MatBits)Bits & ~MatBits.Tone;
			return (bits == 0 ? "plain" : bits.ToString().Replace(",", "")) + (Code != 0 ? " code " + Code : "");
		}
	}

	/// <summary>A texture and its place in the uv. Rot in degrees.</summary>
	internal record struct MapUse(int Tex, int Uv = 0, float Su = 1, float Sv = 1, float Ou = 0, float Ov = 0, float Rot = 0) {
		internal static readonly MapUse None = new(-1);
		internal readonly bool Moves => Su != 1 || Sv != 1 || Ou != 0 || Ov != 0 || Rot != 0;
	}

	/// <summary>A value for the snippets. Offset: byte in the User block.</summary>
	internal struct MatParam {
		internal float[] Value;
		internal int Offset;
	}

	/// <summary>What a texture id stands for right now.</summary>
	internal enum TexKind { Missing, Unknown, Color, Data }

	/// <summary>A wrong value. Key: the key it belongs to, a dot in front of a sub key.</summary>
	internal sealed class MaterialError(string key, string text) : Exception(text) {
		internal readonly string Key = key;
	}

	// keys, ranges, bits and units of materials
	internal static class MaterialKeys {
		internal enum Kind { Number, Flag, Color, Pair, Word, Map, Name, Params, Textures, Code, Features }

		/// <summary>Default null = none. Slot: number of a map. Bits: what the key can ask for.</summary>
		internal sealed record Key(string Name, Kind Kind, double[]? Default = null, double Min = double.NegativeInfinity, double Max = double.PositiveInfinity,
			string[]? Words = null, int Slot = -1, MatBits Bits = 0, bool Traced = false);

		internal const double LARGEST = 10000;
		private static readonly double[] s_zero = { 0 }, s_one = { 1 }, s_black = { 0, 0, 0 }, s_white = { 1, 1, 1 };
		private static Key Number(string name, double value, double min, double max, MatBits bits = 0, bool traced = false) => new(name, Kind.Number, new[] { value }, min, max, Bits: bits, Traced: traced);
		private static Key Number(string name, double value) => new(name, Kind.Number, new[] { value });
		private static Key Color(string name, double[]? value, double max = LARGEST, MatBits bits = 0, bool traced = false) => new(name, Kind.Color, value, 0, max, Bits: bits, Traced: traced);
		private static Key Flag(string name, bool value, bool traced = false) => new(name, Kind.Flag, value ? s_one : s_zero, Traced: traced);
		private static Key Word(string name, bool traced, params string[] words) => new(name, Kind.Word, s_zero, Words: words, Traced: traced);
		private static Key Map(string name, int slot, MatBits bits, bool traced = false) => new(name, Kind.Map, Slot: slot, Bits: bits, Traced: traced);

		// layers of the array and lobes
		private const MatBits L = MatBits.Layers, S = MatBits.Spec, F = MatBits.Frame;

		internal static readonly Key[] All = {
			Word("model", true, "standard", "unlit", "cloth", "foliage", "skin"),
			Color("color", s_white, traced: true), Number("opacity", 1, 0, 1, traced: true), Map("colorMap", 0, 0, true),
			Word("alphaMode", true, "auto", "opaque", "cut", "blend", "dither"), Number("alphaCutoff", 0.5, 0, 1, traced: true), Flag("doubleSided", true),
			Map("normalMap", 1, MatBits.NormalMap | F, true), Number("normalScale", 1, -4, 4, traced: true), Flag("normalGreenDown", false, true),
			Map("ormMap", 2, MatBits.OrmMap, true), Number("roughness", 1, 0, 1, traced: true), Number("metalness", 0, 0, 1, S, true), Number("occlusionStrength", 1, 0, 1),
			Color("emissive", s_black, traced: true), Number("emissiveStrength", 1, 0, LARGEST, traced: true), Map("emissiveMap", 3, MatBits.EmisMap, true),
			Word("vertexColor", false, "false", "color", "occlusion", "data"),
			Map("detailMap", 4, MatBits.Detail | L), Map("detailNormalMap", 5, MatBits.Detail | L | F), Number("detailScale", 4), Number("detailStrength", 1),
			Map("heightMap", 6, MatBits.Height | L | F), Number("heightScale", 0.03, 0, 0.2),
			Number("specular", 1, 0, 1, S, true), Color("specularColor", s_white, traced: true), Map("specularMap", 7, L), Number("ior", 1.5, 1, 3, traced: true),
			Number("clearcoat", 0, 0, 1, MatBits.Coat | S, true), Number("clearcoatRoughness", 0, 0, 1, traced: true), Map("clearcoatMap", 8, L), Map("clearcoatNormalMap", 9, L | F),
			Color("sheenColor", s_black, 1, MatBits.Sheen | S), Number("sheenRoughness", 0.5, 0, 1), Map("sheenMap", 10, L),
			Number("anisotropy", 0, 0, 1, MatBits.Aniso | S | F), Number("anisotropyRotation", 0), Map("anisotropyMap", 11, L),
			Number("iridescence", 0, 0, 1, MatBits.Film | S), new("iridescenceThickness", Kind.Pair, new double[] { 100, 400 }, 0, LARGEST), Number("iridescenceIor", 1.3, 1, 3), Map("iridescenceMap", 12, L),
			Number("transmission", 0, 0, 1, MatBits.Transmit, true),
			Number("thickness", 0, 0, LARGEST, MatBits.Thick), Map("thicknessMap", 15, L), Map("bentNormalMap", 16, MatBits.Bent | L | F), Map("maskMap", 17, MatBits.Masks | L),
			Map("displacementMap", 18, MatBits.Displace | L), Number("displacementScale", 0.1),
			Map("transmissionMap", 19, L), Color("attenuationColor", s_white, 1), Number("attenuationDistance", 0, 0, LARGEST),
			Map("flowMap", 20, MatBits.Flow | L), Number("flowSpeed", 0.1, -LARGEST, LARGEST),
			Color("rayColor", null, traced: true), Color("rayEmissive", null, traced: true), Word("rayPattern", true, "none", "wood", "perlin", "waves"),
			new("params", Kind.Params), new("textures", Kind.Textures), new("code", Kind.Code), new("use", Kind.Features), new("warm", Kind.Features), new("name", Kind.Name),
		};
		private static readonly Dictionary<string, int> s_index = All.Select((k, i) => (k.Name, i)).ToDictionary(k => k.Name, k => k.i);
		internal static int Index(string name) => s_index.TryGetValue(name, out int i) ? i : -1;

		internal static readonly string[] Slots = { "position", "surface", "light", "output", "globals" };
		internal const int MAPS = 21, FREE_MAP = 13, MAX_PARAMS = 16, MAX_TEXTURES = 2;

		/// <summary>Maps in the layer array, in the order of their layers.</summary>
		internal static readonly int[] LayerMaps = { 4, 5, 6, 7, 8, 9, 10, 11, 12, 15, 16, 17, 18, 19, 20 };
		internal static bool IsLayer(int slot) => Array.IndexOf(LayerMaps, slot) >= 0;

		/// <summary>Maps read as numbers. Layers with colours are decoded in the shader.</summary>
		internal static bool NeedsData(int slot) => slot is 1 or 2 or 5 or 6 or 8 or 9 or 11 or 12 or >= 15 and <= 20;

		// ── defines and units ──
		internal static readonly (MatBits Bit, string Name)[] Names = {
			(MatBits.Lit, "LIT"), (MatBits.Spec, "SPEC"), (MatBits.NormalMap, "NORMALMAP"), (MatBits.OrmMap, "ORMMAP"), (MatBits.EmisMap, "EMISMAP"),
			(MatBits.Cutout, "CUTOUT"), (MatBits.Blend, "BLEND"), (MatBits.Dither, "DITHER"), (MatBits.OneSide, "ONESIDE"), (MatBits.Uvx, "UVX"),
			(MatBits.Tangents, "TANGENTS"), (MatBits.Uv2, "UV2"), (MatBits.VColor, "VCOLOR"), (MatBits.Layers, "LAYERS"), (MatBits.Detail, "DETAIL"),
			(MatBits.Height, "HEIGHT"), (MatBits.Coat, "COAT"), (MatBits.Sheen, "SHEEN"), (MatBits.Aniso, "ANISO"), (MatBits.Film, "FILM"),
			(MatBits.Foliage, "FOLIAGE"), (MatBits.Skin, "SKIN"), (MatBits.Frame, "FRAME"), (MatBits.Shadows, "SHADOWS"), (MatBits.Env, "ENV"),
			(MatBits.FogSky, "FOG_SKY"), (MatBits.Grid, "GRID"), (MatBits.FogLin, "FOG_LIN"),
			(MatBits.Thick, "THICK"), (MatBits.Bent, "BENT"), (MatBits.Displace, "DISPLACE"), (MatBits.Masks, "MASKS"),
			(MatBits.Lmap, "LMAP"), (MatBits.Clusters, "CLUSTERS"), (MatBits.Cascades, "CASCADES"), (MatBits.LampShadows, "LAMP_SHADOWS"), (MatBits.ScreenAo, "SCREEN_AO"),
			(MatBits.Skinned, "SKINNED"), (MatBits.Instanced, "INSTANCED"), (MatBits.Morphed, "MORPHED"), (MatBits.Scatter, "SCATTER"), (MatBits.Impostor, "IMPOSTOR"), (MatBits.Area, "AREA"), (MatBits.Cookies, "COOKIES"),
			(MatBits.Decals, "DECALS"), (MatBits.SceneCopy, "SCENE_COPY"), (MatBits.Prepass, "PREPASS"), (MatBits.Motion, "MOTION"), (MatBits.Fade, "FADE"), (MatBits.AirFog, "AIR_FOG"),
			(MatBits.Probes, "PROBES"), (MatBits.EnvBox, "ENVBOX"), (MatBits.SoftShadows, "SHADOW_CONTACT"),
			(MatBits.Transmit, "TRANSMIT"), (MatBits.Flow, "FLOW"), (MatBits.Ground, "GROUND"), (MatBits.Shine, "SHINE"), (MatBits.AirVolume, "AIR_VOLUME"),
		};

		internal const int UNITS = 16;
		internal static readonly (MatBits Bits, int Unit, string Name)[] Units = {
			(0, 0, "uTex"), (MatBits.NormalMap, 1, "uNormTex"), (MatBits.Impostor, 1, "uCardTex"), (MatBits.OrmMap, 2, "uOrmTex"), (MatBits.EmisMap, 3, "uEmisTex"), (MatBits.Layers, 4, "uLayers"),
			(MatBits.Env, 7, "uEnv"), (MatBits.Spec, 9, "uLut"), (MatBits.Shadows, 10, "uShadowCmp"), (MatBits.Grid, 12, "uLightGrid"), (MatBits.ScreenAo, 11, "uScreen"),
			(MatBits.Clusters, 5, "uBlockData"), (MatBits.Lmap, 6, "uLightmap"), (MatBits.Cookies, 12, "uCookies"), (MatBits.Decals, 13, "uDecals"),
			(MatBits.Cascades, 10, "uCascadeCmp"), (MatBits.LampShadows, 8, "uLampCmp"), (MatBits.Cascades | MatBits.SoftShadows, 14, "uCascadeRaw"), (MatBits.LampShadows | MatBits.SoftShadows, 15, "uLampRaw"),
			(MatBits.SceneCopy, 11, "uSceneDepth"), (MatBits.SceneCopy, 13, "uSceneColor"),
			(MatBits.Ground, 4, "uGrColor"), (MatBits.Ground, 1, "uGrNormal"), (MatBits.Ground, 2, "uGrOrm"), (MatBits.Ground, 3, "uGrWeights"),
			(MatBits.AirVolume, 14, "uAirGrid"),
		};
		/// <summary>Unit of the stage's texture 0 or 1.</summary>
		internal static int UserUnit(int index) => 15 - index;

		/// <summary>Samplers of a program with their units.</summary>
		internal static List<(int Unit, string Name)> UnitsOf(MatKey key, IReadOnlyList<string>? textures = null) {
			var list = Units.Where(u => key.Has(u.Bits) && !(u.Bits == MatBits.Shadows && key.Has(MatBits.Cascades))).Select(u => (u.Unit, u.Name)).ToList();
			for (int i = 0; i < (textures?.Count ?? 0); i++) list.Add((UserUnit(i), textures![i]));
			return list;
		}
		/// <summary>Null while they fit.</summary>
		internal static string? UnitError(string material, IReadOnlyCollection<(int Unit, string Name)> units, int have = UNITS) => units.Count <= have ? null :
			$"material {material}: {units.Count} texture units needed, {have} available: {string.Join(", ", units.Select(u => u.Name))}. Remove a map";

		// ── programs ──
		/// <summary>Bits that stay on once used: a value that pulses never switches programs.</summary>
		internal const MatBits Kept = MatBits.Spec | MatBits.NormalMap | MatBits.OrmMap | MatBits.EmisMap | MatBits.Uvx | MatBits.Uv2 | MatBits.Layers | MatBits.Detail
			| MatBits.Thick | MatBits.Bent | MatBits.Displace | MatBits.Masks | MatBits.Transmit | MatBits.Flow
			| MatBits.Height | MatBits.Coat | MatBits.Sheen | MatBits.Aniso | MatBits.Film | MatBits.Frame;
		// without effect while their numbers are 0 and their maps neutral
		private const MatBits NEUTRAL = Kept & ~MatBits.Uv2;
		private const MatBits LIGHT = MatBits.Spec | MatBits.Coat | MatBits.Sheen | MatBits.Aniso | MatBits.Film | MatBits.Foliage | MatBits.Skin
			| MatBits.Thick | MatBits.Bent
			| MatBits.Shadows | MatBits.Env | MatBits.Grid | MatBits.Cascades | MatBits.LampShadows | MatBits.ScreenAo
			| MatBits.Clusters | MatBits.Area | MatBits.Cookies | MatBits.Decals | MatBits.Lmap | MatBits.Probes | MatBits.EnvBox | MatBits.Transmit | MatBits.Shine;

		// a terrain has its own maps and vertices
		private const MatBits NO_GROUND = MatBits.NormalMap | MatBits.OrmMap | MatBits.EmisMap | MatBits.Cutout | MatBits.Blend | MatBits.Dither | MatBits.Tangents | MatBits.Uv2 | MatBits.VColor
			| MatBits.Layers | MatBits.Detail | MatBits.Height | MatBits.Aniso | MatBits.Frame | MatBits.Peers | MatBits.Lmap | MatBits.Skinned | MatBits.Instanced | MatBits.Morphed | MatBits.Fade | MatBits.Probes
			| MatBits.Thick | MatBits.Bent | MatBits.Displace | MatBits.Masks | MatBits.Transmit | MatBits.Flow;
		internal static MatBits OnGround(MatBits bits) => bits & ~NO_GROUND | MatBits.Ground;

		/// <summary>Drops what an unlit program or a missing partner cannot use.</summary>
		internal static MatBits Clean(MatBits bits) {
			if ((bits & MatBits.Lit) == 0) bits &= ~LIGHT;
			if ((bits & MatBits.Frame) == 0) bits &= ~MatBits.Tangents;
			if ((bits & MatBits.Shadows) == 0) bits &= ~MatBits.Cascades;
			if ((bits & (MatBits.Cascades | MatBits.LampShadows)) == 0) bits &= ~MatBits.SoftShadows;
			if ((bits & MatBits.Blend) == 0) bits &= ~(MatBits.SceneCopy | MatBits.Transmit);
			if ((bits & MatBits.Transmit) != 0) bits &= ~MatBits.Thick;   // the way through the glass
			if ((bits & MatBits.SceneCopy) != 0) bits &= ~(MatBits.ScreenAo | MatBits.Shine | MatBits.Decals);   // the same units
			return bits;
		}

		/// <summary>The ready program with the fewest extra bits that can stand in for one without code.</summary>
		internal static MatKey? Cover(MatKey want, IEnumerable<MatKey> ready) {
			MatKey? best = null; int least = int.MaxValue;
			if (want.Code != 0) return null;
			foreach (var k in ready) {
				if (k.Code != 0 || (k.Bits & want.Bits) != want.Bits) continue;
				ulong extra = k.Bits & ~want.Bits;
				if ((extra & ~(ulong)NEUTRAL) != 0) continue;
				int n = System.Numerics.BitOperations.PopCount(extra);
				if (n < least) { best = k; least = n; }
			}
			return best;
		}

		private static readonly Dictionary<string, int> s_codes = new();
		/// <summary>The same text gives the same number, "" gives 0.</summary>
		internal static int CodeId(string text) {
			if (text == "") return 0;
			lock (s_codes) {
				if (!s_codes.TryGetValue(text, out int id)) s_codes[text] = id = s_codes.Count + 1;
				return id;
			}
		}

		// ── names of the engine ──
		// blocks View and Lights, uniforms per draw
		private const string OWN = "uCam uTime uR uSx uU uSy uF uA uClip uFogCol uB uFogP uFogSky uRes uW uSunDir uShadowOn uSunCol uShadowTexel uAmb uNumLights "
			+ "uShadowF uLightVP uEnvP uLightGridXf uLightN uLightPos uLightCol uModel uNormalMat uPeerModel uPeerNormal uUnpack uUvUnpack uUv2Unpack uShadeL "
			+ "uObjTint uObjGlow uObjFlat uDisp uUVAnim uVColor uOut uHdrMax uExposure uSpriteWind uWasView uWasModel uWasWind";
		private static readonly Lazy<HashSet<string>> s_taken = new(() => {
			var names = new HashSet<string>(OWN.Split(' '));
			foreach (var u in Units) names.Add(u.Name);
			foreach (string file in typeof(ShaderSources).Assembly.GetManifestResourceNames()) {
				if (!file.StartsWith(ShaderSources.Prefix, StringComparison.Ordinal)) continue;
				string name = file[ShaderSources.Prefix.Length..];
				if (!name.EndsWith(".glsl", StringComparison.Ordinal) && !name.StartsWith("material.", StringComparison.Ordinal) && !name.StartsWith("depth_mat.", StringComparison.Ordinal)) continue;
				foreach (Match m in Regex.Matches(ShaderSources.Get(name), @"\bu[A-Z][A-Za-z0-9]*\b")) names.Add(m.Value);
			}
			return names;
		});
		internal static void CheckName(string key, string name) {
			string what = key == "params" ? "parameter" : "texture";
			if (!Regex.IsMatch(name, @"\Au[A-Z][A-Za-z0-9]*\z")) throw new MaterialError($"{key}.{name}", $"{what} '{name}' needs a name like uSpeed");
			if (s_taken.Value.Contains(name)) throw new MaterialError($"{key}.{name}", $"{what} '{name}' is a name of the engine");
		}

		// ── texts ──
		internal static string Text(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);

		/// <summary>" Did you mean 'x'?" for a name at most two letters away, else "".</summary>
		internal static string Hint(string name, IEnumerable<string> known) {
			string best = ""; int least = 3;
			foreach (string k in known) {
				int d = Distance(name.ToLowerInvariant(), k.ToLowerInvariant());
				if (d < least && d < k.Length) { least = d; best = k; }
			}
			return best == "" ? "" : $". Did you mean '{best}'?";
		}
		private static int Distance(string a, string b) {
			if (Math.Abs(a.Length - b.Length) > 2) return 3;
			var row = Enumerable.Range(0, b.Length + 1).ToArray();
			for (int i = 1; i <= a.Length; i++) {
				int corner = row[0]; row[0] = i;
				for (int j = 1; j <= b.Length; j++) {
					int above = row[j];
					row[j] = Math.Min(Math.Min(row[j], row[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1));
					corner = above;
				}
			}
			return row[b.Length];
		}

		/// <summary>The first error of a compile log in a snippet, else the first one. Source strings 1 to 5 are the slots, later ones files.</summary>
		internal static string CompileError(string material, string log) {
			log = Regex.Replace(log, @"\A\w+ failed to compile:", "");
			Match? first = null;
			foreach (Match m in Regex.Matches(log, @"(?m)^\s*(?:ERROR:\s*)?(\d+):(\d+)(?:\(\d+\))?\s*:\s*(?:error:\s*)?(.+?)\s*$")) {
				first ??= m;
				if (int.TryParse(m.Groups[1].Value, out int n) && MaterialCode.SourceName(n) is { } place) return $"material {material}, {place}, line {m.Groups[2].Value}: {m.Groups[3].Value}";
			}
			return first == null ? $"material {material}: {log.Trim().Split('\n')[0].Trim()}" : $"material {material}: shader line {first.Groups[2].Value}: {first.Groups[3].Value}";
		}

		/// <summary>Display value to light, exact curve, also above 1.</summary>
		internal static double Linear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
	}
}
