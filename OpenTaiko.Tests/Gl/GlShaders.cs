using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using OpenTaiko;

namespace OpenTaikoTests.Gl {
	// every program the 3D engine can ask for
	internal static class GlShaders {
		private const string Head = "#version 300 es\n";
		private static string Src(string name, params string[] defines) {
			string s = ShaderSources.Full(name), d = string.Concat(defines.Where(x => x != "").Select(x => $"#define {x}\n"));
			return s.StartsWith("#version") ? s.Insert(s.IndexOf('\n') + 1, d) : Head + d + s;
		}

		private static readonly string[][] World = {
			new[] { "" }, new[] { "SHADOWS" }, new[] { "EXT" }, new[] { "SHADOWS", "EXT" }, new[] { "EXT", "ROOM" }, new[] { "EXT", "ROOM", "SHADOWS" },
			new[] { "SHADOWS", "CASCADES" }, new[] { "LAMP_SHADOWS" }, new[] { "SHADOWS", "CASCADES", "LAMP_SHADOWS", "SHADOW_CONTACT" }, new[] { "SHADOWS", "CASCADES", "LAMP_SHADOWS", "SHADOW_CONTACT", "EXT" }, new[] { "LAMP_SHADOWS", "EXT", "ROOM" },
			new[] { "EXT", "ROOM", "ROOM_SOLIDS" }, new[] { "EXT", "ROOM", "ROOM_SOLIDS", "SHADOWS" },
		};

		// a snippet in every slot
		private static MaterialCode Code => new Material().Apply("Set", new Dictionary<string, object?> {
			["params"] = new Dictionary<string, object?> { ["uK"] = 1.0, ["uTeam"] = new object?[] { 1.0, 0.5, 0.0 }, ["uSway"] = new object?[] { 0.1, 2.0 } },
			["textures"] = new Dictionary<string, object?> { ["uMask"] = 1.0 },
			["code"] = new Dictionary<string, object?> {
				["globals"] = "float wave(float x){ return sin(x * uSway.y) * uSway.x; }", ["position"] = "v.world.y += wave(v.world.x + uTime) * length(v.world - uCam);\nv.shade *= uK;",
				["surface"] = "s.color = mix(s.color, toLinear(uTeam), texture(uMask, s.uv).r);", ["light"] = "return standardLight(s, L, color * shadow) + s.color * color * uK;", ["output"] = "color.rgb += uTeam * wave(vWorld.x);",
			},
		}).Snippets!;

		// materials: each bit at least once
		private static readonly string[] Materials = {
			"", "BLEND ONESIDE", "LIT", "LIT SHADOWS", "LIT SHADOWS GRID ENV FOG_SKY", "LIT SPEC SHADOWS", "LIT SPEC ENV ENV8 NORMALMAP ORMMAP FRAME", "LIT SPEC FOLIAGE CUTOUT", "LIT SPEC SKIN DITHER VCOLOR",
			"LIT LMAP", "LIT SPEC SHADOWS GRID LMAP NORMALMAP FRAME UV2", "LIT SPEC LMAP ENV LAYERS DETAIL HEIGHT COAT SHEEN ANISO FILM FRAME UVX UV2 TANGENTS", "LIT PROBES", "LIT SPEC SHADOWS PROBES ENV ENV8 COAT SHEEN",
			"LIT SPEC ENV ENVBOX", "LIT SPEC SHADOWS LMAP ENV ENVBOX", "LIT SPEC PROBES ENV ENVBOX SKIN",
			"LIT LMAP INSTANCED", "LIT SPEC SHADOWS LMAP ENV NORMALMAP CUTOUT TANGENTS FRAME UV2 INSTANCED FADE", "LIT PROBES INSTANCED", "LIT SPEC LMAP CLUSTERS AREA LAMP_SHADOWS", "LIT SPEC SHADOWS PROBES ENV ENVBOX COAT INSTANCED FADE",
			"LIT SPEC SHADOWS ENV GRID NORMALMAP ORMMAP EMISMAP CUTOUT UVX UV2 VCOLOR TANGENTS LAYERS DETAIL HEIGHT COAT SHEEN ANISO FILM FRAME FOG_LIN FOG_SKY SLOT_OUTPUT",
			"LIT CLUSTERS", "LIT CLUSTERS AREA", "LIT SPEC CLUSTERS AREA COOKIES", "LIT SPEC CLUSTERS DECALS FOLIAGE AREA", "LIT SPEC CLUSTERS AREA SKIN", "LIT SPEC CLUSTERS AREA COOKIES SLOT_LIGHT",
			"LIT SPEC SHADOWS ENV CLUSTERS AREA COOKIES DECALS NORMALMAP ORMMAP EMISMAP LAYERS COAT SHEEN ANISO FILM FRAME FOG_LIN",
			"SKINNED", "LIT SPEC SHADOWS TANGENTS NORMALMAP FRAME SKINNED", "LIT SPEC TONE=0", "LIT SPEC TONE=1", "LIT SPEC TONE=2", "LIT SPEC TONE=3", "LIT SPEC SHADOWS PROP_PEERS=24",
			"INSTANCED", "LIT SPEC SHADOWS INSTANCED", "LIT SPEC SHADOWS ENV GRID NORMALMAP CUTOUT TANGENTS FRAME INSTANCED FADE",
			"LIT SHADOWS CASCADES", "LIT CLUSTERS LAMP_SHADOWS", "LIT SPEC SHADOWS CASCADES CLUSTERS AREA LAMP_SHADOWS SHADOW_CONTACT ENV",
			"LIT THICK", "LIT SPEC FOLIAGE THICK SHADOWS LAYERS", "LIT SPEC SKIN THICK CLUSTERS AREA LAMP_SHADOWS", "LIT SPEC THICK LAYERS SHADOWS CASCADES CLUSTERS AREA LAMP_SHADOWS SHADOW_CONTACT",
			"LIT LAYERS FRAME BENT", "LIT SPEC LAYERS FRAME BENT NORMALMAP TANGENTS ENV PROBES", "LAYERS MASKS", "LAYERS DISPLACE", "LAYERS DISPLACE UVX UV2 SKINNED", "LIT SPEC LAYERS FRAME DISPLACE INSTANCED FADE",
			"LIT SPEC SHADOWS ENV GRID NORMALMAP UVX UV2 TANGENTS LAYERS FRAME CLUSTERS AREA LAMP_SHADOWS THICK BENT DISPLACE MASKS",
			"LIT SPEC SHADOWS AIR_FOG FOG_LIN FOG_SKY", "LIT AIR_FOG", "BLEND AIR_FOG AIR_VOLUME", "LIT SPEC SHADOWS BLEND AIR_FOG AIR_VOLUME FOG_LIN SLOT_OUTPUT", "LIT SPEC BLEND TRANSMIT SCENE_COPY AIR_FOG AIR_VOLUME FOG_LIN", "LIT SCREEN_AO", "LIT SPEC SHADOWS ENV GRID SCREEN_AO",
			"LIT SPEC BLEND TRANSMIT", "LIT SPEC BLEND TRANSMIT SCENE_COPY", "LIT BLEND SCENE_COPY SLOT_SCENE", "LIT BLEND SLOT_SCENE", "BLEND SCENE_COPY SLOT_SCENE SLOT_OUTPUT", "LIT SPEC FLOW LAYERS NORMALMAP EMISMAP FRAME",
			"LIT SPEC SHADOWS ENV CLUSTERS AREA COOKIES BLEND TRANSMIT SCENE_COPY FLOW LAYERS NORMALMAP COAT SHEEN FRAME AIR_FOG FOG_LIN FOG_SKY",
			"GROUND", "LIT SPEC GROUND FOG_LIN", "LIT SPEC SHADOWS CASCADES CLUSTERS AREA COOKIES DECALS LAMP_SHADOWS SHADOW_CONTACT ENV SCREEN_AO COAT SHEEN UVX AIR_FOG GROUND",
			"INSTANCED SCATTER", "LIT SPEC FOLIAGE CUTOUT SHADOWS VCOLOR INSTANCED SCATTER FADE", "LIT SPEC SHADOWS CASCADES ENV CUTOUT IMPOSTOR INSTANCED FADE", "LIT FOLIAGE SHADOWS CUTOUT IMPOSTOR INSTANCED SCATTER", "LIT SPEC FOLIAGE SHADOWS CUTOUT IMPOSTOR INSTANCED SCATTER FADE",
			"LIT SPEC SCREEN_AO SHINE", "LIT SPEC SHADOWS ENV GRID SCREEN_AO SHINE", "LIT SPEC ENV COAT SCREEN_AO SHINE FRAME", "LIT SCREEN_AO SHINE",
		};

		// every program, then the colour states
		public static IEnumerable<(string Name, string Vertex, string Fragment)> Raster() => Plain().Concat(Colored());

		// programs that draw the 3D picture
		private static bool Draws(string name) => name.Split(' ')[0] is "world" or "terrain" or "grass" or "particle" or "emitter" or "airsky" or "volume" or "sky" && !name.EndsWith("depth");
		private static IEnumerable<(string Name, string Vertex, string Fragment)> Colored() {
			string Source(string fragment, int color, bool linear, bool stage = false) {
				string s = ShaderSources.ColorOut(fragment, color, linear, stage);
				return stage ? s : ShaderSources.Expand(s);
			}
			foreach (var (name, vs, fs) in Plain().Where(p => Draws(p.Name) && !p.Name.Contains("PROP_PEERS"))) {
				bool sky = name == "sky";
				yield return (name + " +color", vs, Source(fs, 1, false, sky));
				if (!sky && !name.StartsWith("particle")) yield return (name + " +linear", name.StartsWith("grass tile") || name.StartsWith("emitter") ? ShaderSources.LinearVertex(vs) : vs, Source(fs, 3, true));
			}
			for (int tone = 0; tone <= 4; tone++) foreach (bool linear in new[] { false, true }) {
				string fs = Source(ShaderSources.Get("grass.frag"), 1 | (tone + 1) << 2, linear);
				yield return ($"grass tone {tone} {(linear ? "linear" : "")}", Src("grass.vert"), fs.Replace("// tone user", "vec3 toneCurve(vec3 c){ return c * 0.5; }"));
			}
			foreach (int color in new[] { -2, 2, 1 << 2, 2 << 2, 3 << 2, 2 | 4 << 2 }) yield return ($"rt_present {color}", Src("rt_present.vert"), GpuRaytracer.PresentSource(color));
			yield return ("light", Src("sky.vert"), Head + "precision highp float;\n" + ShaderSources.Expand("//#light\n") + "out vec4 frag; void main(){ frag = vec4(lightFall(gl_FragCoord.x, 4.)); }");
		}

		private static IEnumerable<(string Name, string Vertex, string Fragment)> Plain() {
			string trivial = Head + "precision highp float; out vec4 frag; void main(){ frag = vec4(1.); }";
			foreach (string peers in new[] { "", "PROP_PEERS 24" }) foreach (var d in World)
				yield return ($"world {peers} {string.Join(' ', d)}", Src("world.vert", peers), Src("world.frag", d));
			foreach (var d in World.Take(4)) yield return ($"world skinned {string.Join(' ', d)}", Src("world.vert", "SKINNED"), Src("world.frag", d));
			foreach (string fs in new[] { "depth.frag", "depth_sprite.frag" }) yield return ($"skinned {fs} depth", Src("depth_skin.vert"), Src(fs));
			yield return ("world tangents", Src("world.vert", "TANGENTS"), Src("world.frag"));
			foreach (string fade in new[] { "", "FADE" }) foreach (var d in World.Where(d => !d.Contains("ROOM")))
				yield return ($"world INSTANCED {fade} {string.Join(' ', d)}", Src("world.vert", "INSTANCED", fade), Src("world.frag", d.Concat(new[] { "INSTANCED", fade }).ToArray()));
			foreach (string set in new[] { "TEX_ARRAY", "TEX_ARRAY EXT", "TEX_ARRAY SHADOWS", "TEX_ARRAY SHADOWS EXT", "TEX_ARRAY INSTANCED", "TEX_ARRAY INSTANCED FADE SHADOWS EXT" }) {
				var d = set.Split(' ');
				yield return ("world " + set, Src("world.vert", d.Where(x => x is not ("EXT" or "SHADOWS")).ToArray()), Src("world.frag", d));
			}
			foreach (string fade in new[] { "", "FADE" }) yield return ($"world INSTANCED COPY_LIGHT {fade}", Src("world.vert", "INSTANCED", "COPY_LIGHT", fade), Src("world.frag", "INSTANCED", "COPY_LIGHT", "EXT", "SHADOWS", fade));
			foreach (string vs in new[] { "world.vert", "terrain_cells.vert" }) foreach (string shadow in new[] { "", "SHADOWS" }) foreach (string dry in new[] { "", "DRY_TERRAIN" })
				yield return ($"terrain {vs} {shadow} {dry}", Src(vs), Src("terrain.frag", shadow, dry));
			foreach (string set in new[] { "CASCADES", "CASCADES LAMP_SHADOWS SHADOW_CONTACT" }) {
				var d = ("SHADOWS " + set).Split(' ');
				yield return ("terrain " + set, Src("world.vert"), Src("terrain.frag", d));
				yield return ("grass tile " + set, Src("grasstile.vert", d), Src("grasstile.frag", d));
			}
			foreach (string shadow in new[] { "", "SHADOWS" }) {
				yield return ($"world screen {shadow}", Src("world.vert"), Src("world.frag", shadow, "SCREEN_AO"));
				yield return ($"terrain screen {shadow}", Src("world.vert"), Src("terrain.frag", shadow, "SCREEN_AO"));
				yield return ($"world shine {shadow}", Src("world.vert"), Src("world.frag", shadow, "SCREEN_AO", "SHINE"));
				yield return ($"terrain shine {shadow}", Src("world.vert"), Src("terrain.frag", shadow, "SCREEN_AO", "SHINE"));
			}
			yield return ("prepass", Src("world.vert"), Src("prepass.frag"));
			yield return ("prepass MOTION", GpuRasterizer.WithMotion(Src("world.vert", "MOTION"), "// style globals"), Src("prepass.frag", "MOTION"));
			yield return ("prepass cells", Src("terrain_cells.vert"), Src("prepass_cells.frag"));
			yield return ("prepass cells MOTION", GpuRasterizer.WithMotion(Src("terrain_cells.vert", "MOTION"), "void main(){"), Src("prepass_cells.frag", "MOTION"));
			foreach (string set in new[] { "PREPASS", "PREPASS GROUND", "PREPASS NORMALMAP ORMMAP CUTOUT FRAME DITHER VCOLOR", "PREPASS NORMALMAP ORMMAP CUTOUT UVX UV2 VCOLOR TANGENTS LAYERS DETAIL HEIGHT FRAME", "PREPASS NORMALMAP CUTOUT LAYERS FLOW FRAME", "PREPASS LAYERS MASKS DISPLACE", "PREPASS LAYERS DISPLACE SKINNED",
				"PREPASS CUTOUT VCOLOR INSTANCED SCATTER FADE", "PREPASS CUTOUT IMPOSTOR INSTANCED SCATTER FADE", "PREPASS CUTOUT IMPOSTOR INSTANCED FADE", "PREPASS SHINE", "PREPASS FOLIAGE CUTOUT VCOLOR", "PREPASS FOLIAGE NORMALMAP CUTOUT TANGENTS FRAME", "PREPASS SHINE COAT NORMALMAP ORMMAP FRAME" }) {
				var d = set.Split(' ');
				yield return ("material " + set, Src("material.vert", d), Src("material.frag", d));
				d = d.Append("MOTION").ToArray();
				yield return ("material MOTION " + set, GpuRasterizer.WithMotion(Src("material.vert", d), "// motion\n"), Src("material.frag", d));
			}
			foreach (string pass in new[] { "motion_sky", "gtao", "gtao_blur", "gtao_up", "taa", "taa_out", "move", "upscale_join", "blur_tile", "blur_move", "shine_keep", "shine_trace", "shine_blur", "shine_up", "ray_guide", "ray_up" }) yield return (pass, Src("fullscreen.vert"), Src(pass + ".frag"));
			yield return ("terrain cell depth", Src("terrain_cells.vert", "CELL_DEPTH"), Src("depth.frag"));
			foreach (string fs in new[] { "depth.frag", "depth_sprite.frag" }) yield return ($"bent {fs} depth", Src("world.vert", "DEPTH_PASS"), Src(fs));
			foreach (string shadow in new[] { "", "SHADOWS" }) foreach (string root in new[] { "", "ROOT_LIGHT" })
				yield return ($"grass tile {shadow} {root}", Src("grasstile.vert", shadow, root), Src("grasstile.frag", shadow, root));
			foreach (string pair in new[] { "grass", "depth", "depth_sprite", "particle", "overlay2d", "rt_present" }) yield return (pair, Src(pair + ".vert"), Src(pair + ".frag"));
			foreach (string post in new[] { "post.frag", "outline.frag", "diorama.frag" }) yield return (post, Src("fullscreen.vert"), Src(post));
			foreach (var d in World) yield return ($"world {string.Join(' ', d)} AIR_FOG", Src("world.vert"), Src("world.frag", d.Append("AIR_FOG").ToArray()));
			foreach (string shadow in new[] { "", "SHADOWS" }) yield return ($"terrain {shadow} AIR_FOG", Src("world.vert"), Src("terrain.frag", shadow, "AIR_FOG"));
			foreach (string root in new[] { "", "ROOT_LIGHT" }) yield return ($"grass tile {root} AIR_FOG", Src("grasstile.vert", root), Src("grasstile.frag", root, "AIR_FOG"));
			foreach (string pair in new[] { "grass", "particle" }) yield return ($"{pair} AIR_FOG", Src(pair + ".vert", "AIR_FOG"), Src(pair + ".frag", "AIR_FOG"));
			foreach (string trail in new[] { "", "TRAIL" }) foreach (string air in new[] { "", "AIR_FOG" }) yield return ($"emitter {trail} {air}", Src("emitter.vert", trail), Src("emitter.frag", air));
			yield return ("airsky", Src("sky.vert"), Src("airsky.frag"));
			foreach (var d in World.Where((_, i) => i is 0 or 5 or 9)) yield return ($"world {string.Join(' ', d)} AIR_VOLUME", Src("world.vert"), Src("world.frag", d.Append("AIR_FOG").Append("AIR_VOLUME").ToArray()));
			yield return ("particle AIR_VOLUME", Src("particle.vert", "AIR_FOG"), Src("particle.frag", "AIR_FOG", "AIR_VOLUME"));
			foreach (string trail in new[] { "", "TRAIL" }) yield return ($"emitter {trail} AIR_VOLUME", Src("emitter.vert", trail), Src("emitter.frag", "AIR_FOG", "AIR_VOLUME"));
			yield return ("volume", Src("fullscreen.vert"), Src("volume.frag", "AIR_FOG", "AIR_VOLUME"));
			yield return ("sky", Src("sky.vert"), trivial);
			foreach (string pass in new[] { "convert", "meter", "adapt" }) yield return (pass, Src("fullscreen.vert"), Src(pass + ".frag"));
			yield return ("upscale", Src("fullscreen.vert"), Src("upscale.frag"));
			for (int f = 0; f < 40; f++)
				yield return ($"resolve {f}", Src("fullscreen.vert"), GpuRasterizer.ResolveSource(f >> 3, (f & 1) != 0, (f & 2) != 0, (f & 4) != 0, GpuRasterizer.ToneText("vec3 toneCurve(vec3 c){ return c * uToneUser[0].x + uTime; }")));
			foreach (string set in Materials) { var d = set.Split(' ').Select(x => x.Replace('=', ' ')).ToArray(); yield return ("material " + set, Src("material.vert", d), Src("material.frag", d)); }
			foreach (string set in new[] { "SLOT_OUTPUT", "LIT SPEC SHADOWS GRID ENV SLOT_OUTPUT" }) {
				var d = set.Split(' ');
				yield return ("material code " + set, Code.Insert(Src("material.vert", d), false), Code.Insert(Src("material.frag", d), true));
			}
			yield return ("depth_ground", Src("depth_ground.vert"), Src("depth.frag"));
			yield return ("depth_mat", Src("depth_mat.vert"), Src("depth_mat.frag"));
			yield return ("depth INSTANCED", Src("depth.vert", "INSTANCED"), Src("depth.frag"));
			yield return ("depth_mat INSTANCED", Src("depth_mat.vert", "INSTANCED"), Src("depth_mat.frag"));
			foreach (string set in new[] { "DISPLACE", "DISPLACE SKINNED", "DISPLACE INSTANCED" }) yield return ("depth_mat " + set, Src("depth_mat.vert", set.Split(' ')), Src("depth_mat.frag"));
			yield return ("depth_mat DISPLACE SLOT_POSITION", Code.Insert(Src("depth_mat.vert", "DISPLACE", "SLOT_POSITION"), false), Src("depth_mat.frag"));
			foreach (bool card in new[] { false, true }) { var (vs, fs) = GpuRasterizer.PlantDepthSource(card); yield return ("depth_mat SCATTER " + (card ? "IMPOSTOR" : ""), vs, fs); }
			foreach (string set in new[] { "LIT", "LIT NORMALMAP ORMMAP CUTOUT VCOLOR FRAME" }) { var d = set.Split(' '); yield return ("capture " + set, Src("material.vert", d), GpuRasterizer.CaptureSource(Src("material.frag", d))); }
			yield return ("depth_mat SKINNED", Src("depth_mat.vert", "SKINNED"), Src("depth_mat.frag"));
			yield return ("depth_mat SLOT_POSITION", Code.Insert(Src("depth_mat.vert", "SLOT_POSITION"), false), Src("depth_mat.frag"));
			foreach (string fold in new[] { "", "ENV8" }) foreach (string env in new[] { "env_pano", "env_filter" }) yield return ($"{env} {fold}", Src("fullscreen.vert"), Src(env + ".frag", fold));
			yield return ("env_filter DECODE", Src("fullscreen.vert"), Src("env_filter.frag", "DECODE"));
		}

		/// <summary>The kernels of the volumetric fog.</summary>
		public static IEnumerable<(string Name, string Source)> Volume() {
			yield return ("volume", GpuRasterizer.VolumeSource(false, false)); yield return ("volume SHADE", GpuRasterizer.VolumeSource(false, true)); yield return ("volume SUM", GpuRasterizer.VolumeSource(true, false));
		}

		/// <summary>The compute kernels, from whichever source builder the tracer has.</summary>
		public static IEnumerable<(string Name, string Source)> Tracer() {
			const BindingFlags any = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
			var type = typeof(GpuRaytracer);
			var seen = new HashSet<string>();
			if (type.GetMethod("Source", any, new[] { typeof(int), typeof(int) }) is { } byJob) {
				var jobs = (int[])type.GetField("ComputeJobs", any)!.GetValue(null)!;
				// every mix of the first five parts, then the others alone and together
				var sets = new List<int>();
				for (int f = 0; f < 64; f++) sets.Add(f);
				foreach (int all in new[] { 1 | 16, 1 | 2 | 4 | 8 | 16 }) for (int bit = 64; bit <= 32768; bit *= 2) { sets.Add(all | bit); sets.Add(all | 65472 & ~bit); }
				sets.Add(65535);
				foreach (int job in jobs) foreach (int f in sets) {
					if ((f & 4) != 0 && (f & 8) == 0) continue;   // holes are in textures
					string s = (string)byJob.Invoke(null, new object[] { job, f })!;
					if (seen.Add(s)) yield return ($"job {job} features {f}", s);
				}
				yield break;
			}
			var build = type.GetMethod("BuildComputeSource", any, new[] { typeof(bool), typeof(bool), typeof(bool) })!;
			for (int f = 0; f < 8; f++) yield return ($"kernel {f}", (string)build.Invoke(null, new object[] { (f & 1) != 0, (f & 2) != 0, (f & 4) != 0 })!);
		}

		/// <summary>Kernels of the ray effects.</summary>
		public static IEnumerable<(string Name, string Source)> Rays() {
			foreach (string name in new[] { "ray_join", "ray_smooth", "ray_resize", "ray_pose", "ray_refit" }) yield return (name, ShaderSources.Full(name + ".comp"));
			// holes, textures, shapes, linear light, moved maps; for hits also normals, maps, environment
			for (int job = 0; job < 5; job++) foreach (int f in new[] { 2048, 4 | 8 | 16 | 2048 | 32768 | (job is 1 or 2 ? 128 : 0) | (job > 2 ? 1024 | 4096 : 0) | (job == 4 ? 16384 : 0) })
				yield return ($"live {job} features {f}", GpuRaytracer.LiveSource(job, f));
		}

		/// <summary>Shader texts written in the C# code. A text without a main gets one.</summary>
		public static IEnumerable<string> Literals(Assembly assembly) {
			using var pe = new PEReader(System.IO.File.OpenRead(assembly.Location));
			var reader = pe.GetMetadataReader();
			for (var h = reader.GetNextHandle(MetadataTokens.UserStringHandle(0)); !h.IsNil; h = reader.GetNextHandle(h)) {
				string s = reader.GetUserString(h).Replace("\r", "");
				if (s.TrimStart().StartsWith("#version") && s.Contains('\n')) yield return Regex.IsMatch(s, @"\bvoid\s+main\b") ? s : s + "\nvoid main(){}\n";
			}
		}

		/// <summary>Names tested by #if lines of the raster shaders, and names the list above defines.</summary>
		public static (HashSet<string> Tested, HashSet<string> Defined) Switches() {
			var tested = new HashSet<string>(); var defined = new HashSet<string>();
			foreach (string file in typeof(ShaderSources).Assembly.GetManifestResourceNames().Where(n => n.StartsWith(ShaderSources.Prefix) && !n.EndsWith(".comp") && !n.Contains("ray_live") && !n.Contains("ray_probe")))
				foreach (Match m in Regex.Matches(ShaderSources.Get(file[ShaderSources.Prefix.Length..]), @"(?m)^\s*#\s*(?:if|ifdef|ifndef|elif)\b(.*)$"))
					foreach (Match n in Regex.Matches(Regex.Replace(m.Groups[1].Value, @"//.*|/\*.*?\*/", ""), @"[A-Za-z_]\w*")) if (n.Value != "defined") tested.Add(n.Value);
			foreach (var (_, vs, fs) in Raster()) foreach (Match m in Regex.Matches(vs + fs, @"(?m)^#define (?!(?:PROBE_SHARE|SKIN_BASE)\b)([A-Z]\w*)")) defined.Add(m.Groups[1].Value);
			return (tested, defined);
		}
	}
}
