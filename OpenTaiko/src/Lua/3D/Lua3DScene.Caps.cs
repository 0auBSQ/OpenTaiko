using System;
using System.Text.RegularExpressions;
using FDK;

namespace OpenTaiko {
	// graphics capabilities and 3D quality for Lua
	public sealed class SceneCaps {
		public readonly int level;          // 31 = ES 3.1 or newer, 30, 20
		public readonly string backend;     // "gl", "d3d11", "vulkan", "metal", "gles" or ""
		public readonly string gpu;         // name given by the driver
		public readonly bool compute;
		public readonly bool hdr;           // half float render targets
		public readonly bool gpuTimer;
		public readonly int textureUnits;   // per shader
		public readonly int maxTexture;     // pixels per side
		public readonly bool rayEffects;

		internal SceneCaps() {
			level = GraphicsInfo.AtLeast(3, 1) ? 31 : GraphicsInfo.AtLeast(3, 0) ? 30 : 20;
			backend = GraphicsInfo.Backend;
			gpu = GraphicsInfo.Renderer;
			compute = GraphicsInfo.Compute;
			hdr = GraphicsInfo.HalfFloatTargets;
			rayEffects = compute && hdr;
			gpuTimer = GraphicsInfo.TimerQuery;
			textureUnits = GraphicsInfo.TextureUnits;
			maxTexture = GraphicsInfo.MaxTextureSize;
		}
	}

	public partial class Lua3DSceneFunc {
		/// <summary>What the graphics card and driver can do.</summary>
		public SceneCaps GetCaps() => new();

		/// <summary>The player's 3D quality: "low", "medium", "high" or "ultra". Auto is already resolved.</summary>
		public string GetQuality() => Quality();
		internal static string Quality() => (OpenTaiko.ConfigIni?.nQuality3D ?? 0) switch {
			1 => "low", 2 => "medium", 3 => "high", 4 => "ultra",
			_ => AutoQuality(GraphicsInfo.Compute, OperatingSystem.IsAndroid() || OperatingSystem.IsIOS(), GraphicsInfo.Renderer)
		};

		private static readonly Regex Software = new("llvmpipe|softpipe|SwiftShader|Basic Render", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		// Intel Arc: only desktop and laptop cards have a letter and three digits
		private static readonly Regex Dedicated = new(@"NVIDIA|GeForce|Quadro|Radeon\S*( \(TM\))? (RX(?! Vega (3|6|8|10|11)\b)|Pro)\b|FirePro|Arc\S* (Pro )?[AB]\d", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

		// low: phone, software or no compute. high: dedicated card. medium: integrated or unknown
		internal static string AutoQuality(bool compute, bool phone, string gpu) =>
			!compute || phone || Software.IsMatch(gpu) ? "low" : Dedicated.IsMatch(gpu) ? "high" : "medium";
	}
}
