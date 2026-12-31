using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace OpDk {
	// second argument of MODEL:Load
	internal sealed class ModelOptions {
		internal static readonly ModelOptions None = new();
		private const string FILTERS = "nearest linear mipmap aniso aniso2 aniso4 aniso8 aniso16";
		private const string KNOWN = "alpha, colorFactor, cull, emissive, filter, lightmap, maps, maxSize, metal, samplers, smooth, vertexColor";

		internal int MaxSize { get; private set; } = 512;
		internal string Filter { get; private set; } = "";        // "": not given
		internal string VertexColor { get; private set; } = "";   // "": not followed, else color, occlusion, data
		internal bool Samplers { get; private set; }
		internal bool Cull { get; private set; }
		internal bool Alpha { get; private set; }
		internal bool Metal { get; private set; }
		internal bool Emissive { get; private set; }
		internal bool ColorFactor { get; private set; }
		internal bool Maps { get; private set; } = true;
		internal bool Lightmap { get; private set; }   // second uv of the file for bakes
		internal bool? Smooth { get; private set; }

		/// <summary>part of a cache key: "" by default, else "|" and the changed keys in order.</summary>
		internal string Suffix { get; private set; } = "";

		// suffix without "|" to options, for reading an image again by its key
		private static readonly ConcurrentDictionary<string, ModelOptions> s_known = new();
		internal static (string File, ModelOptions Options) Split(string key) {
			int at = key.LastIndexOf('|');
			return at > 0 && s_known.TryGetValue(key[(at + 1)..], out var o) ? (key[..at], o) : (key, None);
		}

		/// <summary>pixels per side a maxSize over 512 may reach.</summary>
		internal static int SizeLimit(string quality, int device) {
			int limit = quality switch { "ultra" => 4096, "high" => 2048, "medium" => 1024, _ => 512 };
			return device > 0 ? Math.Min(limit, device) : limit;
		}
		private static int SizeLimit() => SizeLimit(new Scenes3D([]).GetQuality(), GraphicsInfo.MaxTextureSize);

		/// <summary>throws for a key or value it does not know. limit: 0 = by the 3D quality.</summary>
		internal static ModelOptions Read(object? options, string call, int limit = 0) {
			var table = Table.Expect(options, call);
			if (table == null) return None;
			var o = new ModelOptions();
			var changed = new SortedDictionary<string, string>(StringComparer.Ordinal);
			foreach (KeyValuePair<object, object> row in table) {
				string key = Convert.ToString(row.Key, System.Globalization.CultureInfo.InvariantCulture) ?? "";
				Exception Wrong(string needs) => new ArgumentException($"MODEL:{call}: '{key}' needs {needs}");
				bool On() => row.Value is bool b ? b : throw Wrong("true or false");
				string text = "1";
				bool differs;
				switch (key) {
					case "maxSize":
						double size = row.Value switch { long l => l, double d => d, _ => double.NaN };
						if (!double.IsFinite(size)) throw Wrong("a number");
						int max = (int)Math.Clamp(size, 16, 4096);
						if (max > 512) max = Math.Min(max, Math.Max(512, limit > 0 ? limit : SizeLimit()));
						text = (o.MaxSize = max).ToString();
						differs = max != 512;
						break;
					case "filter":
						if (row.Value is not string name || !IsFilter(name)) throw Wrong("one of " + FILTERS.Replace(" ", ", "));
						text = o.Filter = name;
						differs = true;
						break;
					case "vertexColor":
						o.VertexColor = row.Value switch { false => "", true => "color", "color" or "occlusion" or "data" => (string)row.Value, _ => throw Wrong("true, false, \"color\", \"occlusion\" or \"data\"") };
						text = o.VertexColor;
						differs = text != "";
						break;
					case "maps": o.Maps = On(); text = "0"; differs = !o.Maps; break;
					case "smooth": o.Smooth = On(); text = o.Smooth == true ? "1" : "0"; differs = true; break;
					case "lightmap": differs = o.Lightmap = On(); break;
					case "samplers": differs = o.Samplers = On(); break;
					case "cull": differs = o.Cull = On(); break;
					case "alpha": differs = o.Alpha = On(); break;
					case "metal": differs = o.Metal = On(); break;
					case "emissive": differs = o.Emissive = On(); break;
					case "colorFactor": differs = o.ColorFactor = On(); break;
					default: throw new ArgumentException($"MODEL:{call}: unknown option '{key}' (known: {KNOWN})");
				}
				if (differs) changed[key] = text;
			}
			if (changed.Count == 0) return None;
			string suffix = string.Join(';', changed.Select(c => c.Key + "=" + c.Value));
			o.Suffix = "|" + suffix;
			return s_known.GetOrAdd(suffix, o);
		}

		internal static bool IsFilter(string? name) => FILTERS.Split(' ').Contains(name);
		/// <summary>filter of a sampler: mag, min as in the file, 0 = not given. null = nearest.</summary>
		internal static string? FilterOf(int mag, int min) => mag == 9728 ? null : min is 9728 or 9729 ? "linear" : "mipmap";
	}
}
