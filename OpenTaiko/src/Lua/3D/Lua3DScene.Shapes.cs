using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenTaiko {
	// path tracer shapes from shader code
	public partial class Lua3DScene {
		/// <summary>A shape for AddSDF. code: body of a GLSL function that gives the distance from p to the surface (p from the middle of
		/// the shape, size: half sizes of the box around it). globals: functions the code calls. step: factor for distances that are too long,
		/// above 0 to 1.</summary>
		public SdfShape CreateShape(object options) {
			string code = "", globals = ""; double step = 1;
			foreach (var (key, value) in Material.Values("CreateShape", options)) {
				string Words() => value as string ?? throw new ArgumentException($"CreateShape: '{key}' takes a string");
				switch (key) {
					case "code": code = Words(); break;
					case "globals": globals = Words(); break;
					case "step":
						step = value is IConvertible and not (string or bool) ? Convert.ToDouble(value, CultureInfo.InvariantCulture) : double.NaN;
						if (!(step > 0 && step <= 1)) throw new ArgumentException("CreateShape: step takes a number above 0, up to 1");
						break;
					default: throw new ArgumentException($"CreateShape: unknown option '{key}'");
				}
			}
			if (string.IsNullOrWhiteSpace(code)) throw new ArgumentException("CreateShape: code is missing");
			foreach (char c in code + globals) if (c > 126) throw new ArgumentException($"CreateShape: '{c}' is not allowed in shader code");
			return new SdfShape(this, code, globals, step);
		}

		/// <summary>The shape at (cx, cy, cz) in a box of half sizes (sx, sy, sz); the surface ends at that box.</summary>
		public int AddSDF(SdfShape shape, double cx, double cy, double cz, double sx, double sy, double sz, int mat) {
			if (shape == null || shape.Disposed) throw new ArgumentException("AddSDF: the shape is disposed");
			if (shape.Scene != this) throw new ArgumentException("AddSDF: this shape belongs to another scene");
			_primitives.Add(new ScenePrimitive { Kind = 4, X = cx, Y = cy, Z = cz, A = Math.Abs(sx), B = Math.Abs(sy), C = Math.Abs(sz), SdfPreset = ScenePrimitive.OwnShape + shape.Id, Shape = shape, Material = mat });
			RtEdit();
			return _primitives.Count - 1;
		}
		public int AddSDF(SdfShape shape, double cx, double cy, double cz, double sx, double sy, double sz, Material? mat) => AddSDF(shape, cx, cy, cz, sx, sy, sz, Traced(mat, "AddSDF"));

		internal void DropShape(SdfShape shape) { if (_primitives.RemoveAll(p => p.Shape == shape) > 0) RtEdit(); }
	}

	/// <summary>Made by CreateShape.</summary>
	public sealed class SdfShape : IDisposable {
		internal readonly Lua3DScene Scene;
		internal readonly string Code, Globals;
		internal readonly double Step;
		/// <summary>Same number = same code.</summary>
		internal readonly int Id;
		internal string Failed = "";
		private static readonly Dictionary<(string, string, double), int> s_ids = new();

		internal SdfShape(Lua3DScene scene, string code, string globals, double step) {
			Scene = scene; Code = code; Globals = globals; Step = step;
			lock (s_ids) if (!s_ids.TryGetValue((code, globals, step), out Id)) s_ids[(code, globals, step)] = Id = s_ids.Count;
		}
		public bool Disposed { get; private set; }
		/// <summary>Takes its places in the scene away too.</summary>
		public void Dispose() { if (Disposed) return; Disposed = true; Scene.DropShape(this); }
		/// <summary>What the shader compiler said, "" = nothing yet or no error.</summary>
		public string GetError() => Failed;

		/// <summary>The text for the tracer: every shape's function and ownSDF, which picks one by its number.</summary>
		internal static string Glsl(IEnumerable<SdfShape> shapes) {
			var text = new System.Text.StringBuilder("#define OWN_SHAPES\n"); var pick = new System.Text.StringBuilder();
			var seen = new HashSet<string>();
			foreach (var s in shapes) {
				if (s.Globals != "" && seen.Add(s.Globals)) text.Append(s.Globals).Append('\n');
				text.Append(CultureInfo.InvariantCulture, $"float ownShape{s.Id}(vec3 p, vec3 size){{\n{s.Code}\n}}\n");
				pick.Append(CultureInfo.InvariantCulture, $" if(k=={ScenePrimitive.OwnShape + s.Id}) return ownShape{s.Id}(p,size)*{s.Step:0.0#######};");
			}
			return text.Append("float ownSDF(int k, vec3 p, vec3 size){").Append(pick).Append(" return 1e9; }\n").ToString();
		}
	}
}
