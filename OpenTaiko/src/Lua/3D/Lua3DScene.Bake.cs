using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using NLua;

namespace OpenTaiko {
	/// <summary>Light being computed for a file. Call Step every frame until it returns true.</summary>
	public sealed class BakeJob : IDisposable {
		private const int LARGE = 8 << 20;   // bytes of a file that get a warning
		private Lua3DScene? _scene;
		private IBakeWork? _work;
		private BakeKey[] _inputs = Array.Empty<BakeKey>();
		private double _progress;
		private string? _error;
		private bool _done;

		internal BakeJob(Lua3DScene scene, BakeSettings set, Func<Lua3DScene, BakeSettings, IBakeWork> start) {
			_scene = scene;
			try {
				_inputs = BakeHash.Inputs(scene, set);
				_work = start(scene, set);
			} catch (Exception e) { Fail(e); }
		}
		private void Fail(Exception e) {
			_error = e.Message;
			Trace.TraceError($"Bake: {e.Message}");
			End();
		}
		private void End() {
			var work = _work; _work = null;
			try { work?.Dispose(); } catch (Exception e) { Trace.TraceWarning($"Bake: {e.Message}"); }
		}

		/// <summary>Works for about ms milliseconds. True: finished, or ended by an error that Status names.</summary>
		public bool Step(double ms) {
			if (_done || _work == null) return true;
			try {
				if (!_work.Step(double.IsFinite(ms) ? Math.Clamp(ms, 0, 1000) : 0)) return false;
				_work.Result.Inputs = _inputs;
				_done = true;
			} catch (Exception e) { Fail(e); }
			return true;
		}
		/// <summary>0 to 1, never falls.</summary>
		public double Progress() {
			if (_done) return 1;
			if (_work?.Progress is { } now && now > _progress) _progress = Math.Min(now, 1);
			return _progress;
		}
		/// <summary>"charts", "tracing", "finishing", "done", else the error.</summary>
		public string Status() => _error ?? (_done ? "done" : _work?.Stage ?? "disposed");

		/// <summary>Writes the light into a file of the stage folder. False with a log line when that fails.</summary>
		public bool Save(string path) {
			if (_scene == null) return false;
			string file = _scene.BakePath("Save", path);
			if (CLuaScript.BlockedInReadOnly("job:Save")) return false;
			if (!_done || _work == null) { Trace.TraceWarning($"Save {path}: the bake is not finished ({Status()})"); return false; }
			try { BakeFile.Write(file, _work.Result); }
			catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException) {
				Trace.TraceError($"Save {path}: {e.Message}");
				return false;
			}
			long size = new FileInfo(file).Length;
			string line = string.Create(CultureInfo.InvariantCulture, $"Save: {file}, {size / 1048576.0:F2} MB");
			if (size > LARGE) Trace.TraceWarning(line + ", large for a file of a stage"); else Trace.TraceInformation(line);
			return true;
		}
		public void Dispose() {
			End();
			_scene?.Forget(this);
			_scene = null; _done = false;
		}
	}

	/// <summary>A bake file in a scene.</summary>
	public sealed class SceneBake : IDisposable {
		private Lua3DScene? _scene;
		internal readonly LoadedBake Loaded;
		internal SceneBake(Lua3DScene scene, LoadedBake loaded) { _scene = scene; Loaded = loaded; }
		internal bool In(Lua3DScene scene) => _scene == scene;

		/// <summary>"loading", "ready" or "failed".</summary>
		public string State() => _scene == null || Loaded.Stage == BakeStage.Failed ? "failed" : _scene.BakeReady(Loaded) ? "ready" : "loading";

		/// <summary>What changed in the scene since the bake: "" or names out of settings, objects, materials, textures,
		/// lights, engine. Reads geometry and picture files, for editors.</summary>
		public string Check() => _scene == null ? "" : BakeHash.Changed(Loaded.Data.Inputs, BakeHash.Inputs(_scene, Loaded.Data.Settings), false);
		/// <summary>The same, also compared with the options for the next Bake.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public string Check(object? options) => options == null ? Check() : _scene == null ? ""
			: BakeHash.Changed(Loaded.Data.Inputs, BakeHash.Inputs(_scene, _scene.ReadBakeOptions("Check", options)));

		/// <summary>Back to live light.</summary>
		public void Dispose() { _scene?.DropBake(this); _scene = null; }
	}

	// light computed ahead: jobs and files
	public partial class Lua3DScene {
		private readonly List<BakeJob> _bakeJobs = new();
		private readonly List<SceneBake> _sceneBakes = new();   // same order as _bakes
		private static readonly SemaphoreSlim s_bakeReads = new(2);
		internal Func<Lua3DScene, BakeSettings, IBakeWork>? _bakeWork;   // tests

		/// <summary>Starts to compute light for the objects of the scene as they are now. An unknown key, id or value is an error.</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public BakeJob? Bake(object? options) {
			if (_disposedValue) return null;
			var job = new BakeJob(this, ReadBakeOptions("Bake", options), _bakeWork ?? RtBaker.Start);
			_bakeJobs.Add(job);
			return job;
		}
		internal void Forget(BakeJob job) => _bakeJobs.Remove(job);

		/// <summary>Shows the light of a file for the objects it finds. nil with a log line when the file cannot be used.
		/// The same file again: objects made since are looked for.</summary>
		public SceneBake? LoadBake(string path) {
			string file = BakePath("LoadBake", path);
			if (_disposedValue) return null;
			string error = "not found";
			var data = File.Exists(file) ? BakeFile.ReadHead(file, out error) : null;
			if (data == null) { Trace.TraceWarning($"LoadBake {path}: {error}"); return null; }
			if (!_useLights) Trace.TraceWarning($"LoadBake {path}: SetLighting is off, baked light needs it");

			var rows = BakeHash.Match(_objects, data.Objects);
			var shapes = rows.Keys.ToDictionary(id => id, id => _objects[id].ShapeVersion);
			if (rows.Values.Distinct().Count() is var found && found < data.Objects.Count) Trace.TraceInformation($"{path}: {found} of {data.Objects.Count} objects found");
			var old = _sceneBakes.Find(b => string.Equals(b.Loaded.File, file, StageFiles.Compare));
			if (old != null && old.Loaded.Stage != BakeStage.Failed && BakeFile.SumOf(old.Loaded.Data) == BakeFile.SumOf(data)) {
				old.Loaded.Rows = rows; old.Loaded.Shapes = shapes;
				if (old.Loaded.Stage == BakeStage.Ready) ShowBake(old.Loaded);
				return old;
			}
			old?.Dispose();

			var bake = new LoadedBake { File = file, Data = data, Rows = rows, Shapes = shapes };
			var handle = new SceneBake(this, bake);
			bake.Reread = () => { if (bake.Stage != BakeStage.Reading) ReadBakePixels(bake); };
			_bakes.Add(bake); _sceneBakes.Add(handle);
			ReadBakePixels(bake);
			return handle;
		}
		// two files at a time
		private static void ReadBakePixels(LoadedBake bake) {
			bake.Stage = BakeStage.Reading;
			Task.Run(async () => {
				await s_bakeReads.WaitAsync().ConfigureAwait(false);
				try {
					string error = "";
					bool read = bake.Reread != null && BakeFile.ReadPixels(bake.File, bake.Data, out error);   // null: disposed
					if (!read && bake.Reread != null) Trace.TraceError($"LoadBake {bake.File}: {error}");
					bake.Stage = read ? BakeStage.Read : BakeStage.Failed;
				} catch (Exception e) {
					Trace.TraceError($"LoadBake {bake.File}: {e.Message}");
					bake.Stage = BakeStage.Failed;
				} finally { s_bakeReads.Release(); }
			});
		}
		// other renderers draw no bake, there is nothing to wait for
		internal bool BakeReady(LoadedBake bake) => bake.Stage == BakeStage.Ready || bake.Stage == BakeStage.Read && _renderer != _gpuRasterizer;

		internal void DropBake(SceneBake bake) {
			if (!_sceneBakes.Remove(bake)) return;
			_bakes.Remove(bake.Loaded);
			bake.Loaded.Reread = null;
			HideBake(bake.Loaded);
			_gpuRasterizer?.DropBake(bake.Loaded);
		}
		// before the renderers go
		private void DropBakes() {
			foreach (var job in _bakeJobs.ToArray()) job.Dispose();
			if (_sceneBakes.Count == 0) return;
			var gone = _sceneBakes.ToArray();
			_bakes.Clear();   // none is shown in place of another
			foreach (var bake in gone) bake.Dispose();
		}

		/// <summary>Full path of a bake in the stage folder.</summary>
		internal string BakePath(string call, string? path) {
			string name = path ?? "";
			if (Path.GetExtension(name) == "" && name.Length > 0 && name[^1] is not ('/' or '\\')) name += ".bake";
			string file;
			try { file = StageFiles.Full(_dir, name); } catch (ArgumentException) { throw new ArgumentException($"{call}: \"{path}\" is not a file of the stage folder"); }
			if (!file.EndsWith(".bake", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException($"{call}: \"{path}\" must end in .bake or have no extension");
			return file;
		}

		// ── options ──
		private static readonly string[] BakeKeys = { "kind", "objects", "probes", "texelsPerUnit", "maxSize", "samples", "bounces", "room", "glow" }, BoxKeys = { "min", "max", "spacing" };
		private const int MAX_PROBES = 1 << 18;   // of one box

		// tables as lists of any length or names and values
		private static object? Tree(string call, object? value, int depth = 0) {
			if (value is not LuaTable t) return value;
			if (depth > 3) throw new ArgumentException($"{call}: the table is nested too deep");
			var named = new Dictionary<string, object?>(); var list = new SortedDictionary<long, object?>();
			foreach (KeyValuePair<object, object> row in t) {
				object? v = Tree(call, row.Value, depth + 1);
				(row.Value as LuaTable)?.Dispose();
				if (row.Key is long i) list[i] = v; else named[Convert.ToString(row.Key, CultureInfo.InvariantCulture) ?? ""] = v;
			}
			if (list.Count == 0) return named.Count == 0 ? Array.Empty<object?>() : named;
			if (named.Count > 0) throw new ArgumentException($"{call}: a list has the name '{named.Keys.First()}'");
			if (list.Keys.First() != 1 || list.Keys.Last() != list.Count) throw new ArgumentException($"{call}: a list has a gap");
			return list.Values.ToArray();
		}

		/// <summary>Throws for a key, id or value it does not know.</summary>
		internal BakeSettings ReadBakeOptions(string call, object? options) {
			ArgumentException Wrong(string key, string want) => new($"{call}: '{key}' must be {want}");
			Dictionary<string, object?> Named(object? value, string? key, string[] known) {
				var d = value switch {
					null when key == null => new(), object?[] { Length: 0 } => new(), Dictionary<string, object?> given => given,
					_ => throw (key == null ? new ArgumentException($"{call}: a table of options expected, got {Material.What(value)}") : Wrong(key, "a table with min and max")),
				};
				foreach (string name in d.Keys) if (Array.IndexOf(known, name) < 0) throw new ArgumentException($"{call}: unknown key '{(key == null ? name : key + "." + name)}'" + MaterialKeys.Hint(name, known));
				return d;
			}
			double Plain(string key, object? value, string want) {
				double v = value switch { double d => d, long l => l, int i => i, float f => f, _ => throw Wrong(key, want) };
				return float.IsFinite((float)v) ? v : throw Wrong(key, want);
			}
			var all = Named(Tree(call, options), null, BakeKeys);
			double Number(string key, double other, double min, double max, bool whole = false) {
				if (!all.TryGetValue(key, out var value) || value == null) return other;
				string want = string.Create(CultureInfo.InvariantCulture, $"a {(whole ? "whole " : "")}number from {min} to {max}");
				double v = Plain(key, value, want);
				return v >= min && v <= max && (!whole || v == Math.Floor(v)) ? v : throw Wrong(key, want);
			}
			double[] Many(string key, object? value, int n) => value is object?[] list && list.Length == n
				? Array.ConvertAll(list, v => Plain(key, v, $"{n} numbers")) : throw Wrong(key, $"{n} numbers");

			var set = new BakeSettings {
				TexelsPerUnit = Number("texelsPerUnit", 16, 1, 64), Glow = Number("glow", 1, 0, 100), MaxSize = (int)Number("maxSize", 1024, 256, 2048, true),
				Samples = (int)BitOperations.RoundUpToPowerOf2((uint)Number("samples", 512, 16, 4096, true)), Bounces = (int)Number("bounces", 3, 0, 7, true),
			};
			if (all.GetValueOrDefault("probes") is { } probes) {
				if (probes is not object?[] boxes) throw Wrong("probes", "a list of boxes");
				set.Boxes = new ProbeAsk[boxes.Length];
				for (int i = 0; i < boxes.Length; i++) {
					string at = $"probes[{i + 1}]";
					var box = Named(boxes[i], at, BoxKeys);
					double[] min = Many(at + ".min", box.GetValueOrDefault("min"), 3), max = Many(at + ".max", box.GetValueOrDefault("max"), 3);
					double spacing = box.GetValueOrDefault("spacing") is { } s ? Plain(at + ".spacing", s, "a number above 0") : 1, count = 1;
					if (!(spacing > 0)) throw Wrong(at + ".spacing", "a number above 0");
					for (int k = 0; k < 3; k++) {
						if (!(max[k] > min[k])) throw Wrong(at + ".max", "above min");
						count *= Math.Max(Math.Round((max[k] - min[k]) / spacing) + 1, 2);
					}
					if (count > MAX_PROBES) throw new ArgumentException($"{call}: '{at}' has {count.ToString("F0", CultureInfo.InvariantCulture)} probes, at most {MAX_PROBES}");
					set.Boxes[i] = new(Point(min), Point(max), spacing);
				}
			}
			static Vector3 Point(double[] v) => new((float)v[0], (float)v[1], (float)v[2]);
			set.Probes = set.Boxes.Length > 0;
			if (all.GetValueOrDefault("kind") is { } kind) {
				var kinds = kind as object?[] ?? new[] { kind };
				if (kinds.Length == 0 || kinds.Any(k => k is not ("lightmap" or "probes"))) throw Wrong("kind", "'lightmap', 'probes' or a list of them");
				(set.Lightmap, set.Probes) = (kinds.Contains("lightmap"), kinds.Contains("probes"));
				if (set.Probes && set.Boxes.Length == 0) throw new ArgumentException($"{call}: kind 'probes' needs 'probes', a list of boxes");
			}
			if (all.GetValueOrDefault("objects") is { } objects) {
				if (objects is not object?[] list) throw Wrong("objects", "a list of object ids");
				if (list.Length == 0 && set.Lightmap) throw new ArgumentException($"{call}: 'objects' is empty");
				set.Objects = list.Select((v, i) => {
					double id = Plain($"objects[{i + 1}]", v, "an object id");
					return id == Math.Floor(id) && Math.Abs(id) <= int.MaxValue && _objects.ContainsKey((int)id) ? (int)id
						: throw new ArgumentException($"{call}: 'objects[{i + 1}]': no object {id.ToString(CultureInfo.InvariantCulture)}");
				}).Distinct().ToArray();
			}
			if (all.GetValueOrDefault("room") is { } room) {
				set.Room = Many("room", room, 6);
				for (int k = 0; k < 3; k++) if (!(set.Room[k + 3] > set.Room[k])) throw Wrong("room", "6 numbers, the lower corner first");
			}
			return set;
		}
	}
}
