using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using FDK;

namespace OpenTaiko {
	// distance functions of the stage in the kernel
	internal sealed partial class GpuRaytracer {
		private const string ShapeMark = "// own shapes\n";
		private static readonly Dictionary<int, string> s_shapeErrors = new();   // by number, "" = compiles
		private string _shapes = "";
		private readonly List<SdfShape> _ownShapes = new();

		/// <summary>A kernel with the shapes' text at its mark.</summary>
		internal static string WithShapes(string kernel, string shapes) => shapes == "" ? kernel : kernel.Replace(ShapeMark, shapes);

		// the shapes the scene shows, without the ones that do not compile. True: the text changed
		private bool ReadShapes(Lua3DScene s) {
			_ownShapes.Clear();
			foreach (var p in s._primitives) if (p.Shape is { } own && !_ownShapes.Contains(own)) _ownShapes.Add(own);
			string text = "";
			if (_ownShapes.Count > 0) {
				var good = new SortedDictionary<int, SdfShape>();
				foreach (var own in _ownShapes) {
					if (!s_shapeErrors.TryGetValue(own.Id, out string? error)) s_shapeErrors[own.Id] = error = Try(own);
					if (error == "") good[own.Id] = own; else Refuse(own, error);
				}
				text = SdfShape.Glsl(good.Values);
			}
			if (text == _shapes) return false;
			_shapes = text;
			return true;
		}
		private static void Refuse(SdfShape shape, string error) {
			if (shape.Failed != "") return;
			shape.Failed = error;
			Trace.TraceError("path tracer: a shape of CreateShape is left out.\n" + error);
		}
		private string Try(SdfShape shape) {
			try {
				Gl.DeleteProgram(ShaderHelper.CreateComputeProgramFromSource(TestProgram(shape)));
				return "";
			} catch (Exception e) { return e.Message is { Length: > 0 } m ? m : "error"; }
		}
		internal static string TestProgram(SdfShape shape) =>
			"#version 310 es\nprecision highp float;\nprecision highp int;\nlayout(local_size_x=1) in;\nlayout(r32f, binding=0) writeonly uniform highp image2D uOut;\n"
			+ SdfShape.Glsl(new[] { shape })
			+ $"void main(){{ imageStore(uOut, ivec2(0), vec4(ownSDF({ScenePrimitive.OwnShape + shape.Id}, vec3(gl_GlobalInvocationID), vec3(1.0)))); }}\n";

		// fine alone, not beside the kernel: its names clash. True: try again without them
		private bool DropShapes(Exception e) {
			if (_ownShapes.All(o => o.Failed != "")) return false;
			foreach (var own in _ownShapes) if (own.Failed == "") { s_shapeErrors[own.Id] = e.Message; Refuse(own, e.Message); }
			_shapes = SdfShape.Glsl(Array.Empty<SdfShape>()); _ready = 0;
			return true;
		}
	}
}
