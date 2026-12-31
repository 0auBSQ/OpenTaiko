using System.Diagnostics;
using Silk.NET.Core.Contexts;
using Silk.NET.OpenGLES;

namespace OpDk;

/// <summary>What the current GL context can do. Read once when the context is made.</summary>
public static class GraphicsInfo {
	public static int Major { get; private set; }
	public static int Minor { get; private set; }
	public static string Version { get; private set; } = "";
	public static string Vendor { get; private set; } = "";
	public static string Renderer { get; private set; } = "";

	/// <summary>"d3d11", "gl", "gles", "vulkan" or "metal"; "" when unknown.</summary>
	public static string Backend { get; private set; } = "";

	/// <summary>ES 3.1 compute shaders.</summary>
	public static bool Compute { get; private set; }

	public static int TextureUnits { get; private set; }
	public static int MaxTextureSize { get; private set; }
	public static int MaxSamples { get; private set; }

	/// <summary>Half float colour targets.</summary>
	public static bool HalfFloatTargets { get; private set; }
	/// <summary>R11F_G11F_B10F colour targets.</summary>
	public static bool PackedFloatTargets { get; private set; }
	public static bool TimerQuery { get; private set; }
	public static bool ParallelCompile { get; private set; }
	public static bool ProgramBinary { get; private set; }
	public static float MaxAnisotropy { get; private set; } = 1;

	private static readonly HashSet<string> _extensions = new();

	public static bool Has(string extension) => _extensions.Contains(extension);
	public static bool AtLeast(int major, int minor) => Major > major || (Major == major && Minor >= minor);

	internal static void Detect(GL gl, IGLContext context) {
		_extensions.Clear();
		Major = Minor = TextureUnits = MaxTextureSize = MaxSamples = 0;
		Compute = HalfFloatTargets = PackedFloatTargets = TimerQuery = ParallelCompile = ProgramBinary = false;
		MaxAnisotropy = 1;
		try {
			Version = gl.GetStringS(StringName.Version) ?? "";
			Vendor = gl.GetStringS(StringName.Vendor) ?? "";
			Renderer = gl.GetStringS(StringName.Renderer) ?? "";
			Backend = BackendOf(Renderer);
			(Major, Minor) = ParseVersion(Version);
			// ANGLE may give a newer context than asked for
			if (context is AngleContext asked && AtLeast(asked.ContextMajor, asked.ContextMinor)) (Major, Minor) = (asked.ContextMajor, asked.ContextMinor);
			foreach (string name in (gl.GetStringS(StringName.Extensions) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)) _extensions.Add(name);

			TextureUnits = gl.GetInteger(GLEnum.MaxTextureImageUnits);
			MaxTextureSize = gl.GetInteger(GLEnum.MaxTextureSize);
			if (Has("GL_EXT_texture_filter_anisotropic")) MaxAnisotropy = gl.GetFloat((GLEnum)0x84FF);
			ParallelCompile = Has("GL_KHR_parallel_shader_compile");
			if (AtLeast(3, 0)) {
				MaxSamples = gl.GetInteger(GLEnum.MaxSamples);
				PackedFloatTargets = AtLeast(3, 2) || Has("GL_EXT_color_buffer_float");
				HalfFloatTargets = PackedFloatTargets || Has("GL_EXT_color_buffer_half_float");
				TimerQuery = Has("GL_EXT_disjoint_timer_query");
				ProgramBinary = gl.GetInteger(GLEnum.NumProgramBinaryFormats) > 0;
			}
			Compute = AtLeast(3, 1) && context.TryGetProcAddress("glDispatchCompute", out _);
			while (gl.GetError() != GLEnum.NoError) { }
		} catch (Exception e) {
			Trace.TraceWarning("Graphics detection stopped: " + e.Message);
		}
		Trace.TraceInformation($"Graphics: ES {Major}.{Minor}, backend '{Backend}', compute {Compute}, half float targets {HalfFloatTargets}, timer {TimerQuery}, parallel compile {ParallelCompile}, program binary {ProgramBinary}, {TextureUnits} texture units");
	}

	/// <summary>Major and minor of a GL_VERSION string.</summary>
	internal static (int, int) ParseVersion(string version) {
		const string prefix = "OpenGL ES ";
		int at = version.IndexOf(prefix, StringComparison.Ordinal);
		if (at < 0) return (0, 0);
		string[] parts = version[(at + prefix.Length)..].Split(' ', 2)[0].Split('.');
		return parts.Length >= 2 && int.TryParse(parts[0], out int major) && int.TryParse(parts[1], out int minor) ? (major, minor) : (0, 0);
	}

	internal static string BackendOf(string renderer) {
		if (renderer.Contains("Direct3D11") || renderer.Contains("D3D11")) return "d3d11";
		if (renderer.Contains("Vulkan")) return "vulkan";
		if (renderer.Contains("Metal")) return "metal";
		if (renderer.Contains("OpenGL ES")) return "gles";
		return renderer.Contains("OpenGL") ? "gl" : "";
	}
}
