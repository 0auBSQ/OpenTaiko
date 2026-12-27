using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace OpenTaikoTests.Gl {
	// entry point of the test program, for GL work in a process of its own:
	//   checks    <backend> <out folder> [--minor 0] [--only name,name]     what GlTests reads
	internal static class GlWorker {
		private static string[] s_args = Array.Empty<string>();
		private static string Option(string name, string other) { int i = Array.IndexOf(s_args, "--" + name); return i < 0 || i + 1 >= s_args.Length ? other : s_args[i + 1]; }

		private static int Main(string[] args) {
			s_args = args;
			if (args.Length < 3 || args[0] != "checks") { Console.WriteLine("Run the tests with dotnet test. GL work: see Gl/GlWorker.cs"); return 2; }
			int result = 1;
			var thread = new Thread(() => {
				try { result = Checks(args[1], args[2]); } catch (Exception e) { Console.Error.WriteLine(e); }
			}, 32 << 20);   // ANGLE compiles large shaders on the calling thread
			thread.Start(); thread.Join();
			return result;
		}

		private static GlHost Open(string backend) {
			try { return new GlHost(backend, int.Parse(Option("minor", "1"))); }
			catch (Exception e) when (Missing(e) != null) { throw new GlSkip($"no {backend} context: {Missing(e)!.Message}"); }
		}
		private static Exception? Missing(Exception? e) {
			for (; e != null; e = e.InnerException) if (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or NotSupportedException) return e;
			return null;
		}

		private static int Checks(string backend, string folder) {
			Directory.CreateDirectory(folder);
			using var log = new StreamWriter(Path.Combine(folder, "checks.jsonl")) { AutoFlush = true };
			void Say(string state, string name, string text = "") { log.WriteLine(JsonSerializer.Serialize(new[] { state, name, text })); }
			GlHost host;
			try { host = Open(backend); }
			catch (GlSkip e) { Say("skip", "context", e.Message); return 0; }
			Trace.Listeners.Clear();
			var only = Option("only", "").Split(',', StringSplitOptions.RemoveEmptyEntries);
			void Check(string name, Action body) {
				if (only.Length > 0 && !only.Contains(name)) return;
				Say("start", name);
				var time = Stopwatch.StartNew();
				try { body(); Say("ok", name, $"{time.ElapsedMilliseconds} ms"); }
				catch (GlSkip e) { Say("skip", name, e.Message); }
				catch (Exception e) { Say("fail", name, e is Xunit.Sdk.XunitException ? e.Message : e.ToString()); while (host.Error() != "") { } }
			}
			using (host) {
				Check("detected", () => GlChecks.Detected(backend, int.Parse(Option("minor", "1"))));
				Check("pending_finishes", GlChecks.PendingFinishes);
				Check("pending_errors", GlChecks.PendingErrors);
				Check("pending_dispose", GlChecks.PendingDispose);
				Check("cache_hit_and_miss", GlChecks.CacheHitAndMiss);
				Check("cache_other_key", GlChecks.CacheOtherKey);
				Check("cache_damaged_file", GlChecks.CacheDamagedFile);
				Check("cache_folder_not_writable", GlChecks.CacheFolderNotWritable);
				Check("mesh_vertices", GlMeshChecks.Vertices);
				Check("mesh_solid", GlMeshChecks.SolidParts);
				Check("mesh_floats", GlMeshChecks.FloatsBesideMeshes);
				Check("mesh_programs", GlMeshChecks.SameProgramsForBothLayouts);
				Check("particles_alone", GlMeshChecks.ParticlesAlone);
				Check("mesh_raw", GlMeshChecks.RawNumbers);
				Check("mesh_shadows", GlMeshChecks.SameShadows);
				Check("mesh_models", GlMeshChecks.ModelsAsFloats);
				Check("skin_floats", GlMeshChecks.SkinnedAsFloats);
				Check("skin_morphs", GlMeshChecks.MorphsAsFloats);
				Check("skin_mirror", GlMeshChecks.SkinnedInAMirror);
				Check("skin_uploads", GlMeshChecks.JointsOnly);
				Check("skin_none", GlMeshChecks.NothingWithoutSkins);
				Check("skin_buffers", GlMeshChecks.SkinsAreFreed);
				Check("mesh_cull", GlMeshChecks.BackFaces);
				Check("mesh_buffers", GlMeshChecks.Buffers);
				Check("copies_picture", GlMeshChecks.CopiesSamePicture);
				Check("copies_views", GlMeshChecks.CopiesInViews);
				Check("copies_tint", GlMeshChecks.TintCostsNoDraw);
				Check("copies_few", GlMeshChecks.FewCopiesMakeNothing);
				Check("copies_alone", GlMeshChecks.LoneShapesMakeNoGroups);
				Check("copies_levels_later", GlMeshChecks.LevelsSetLater);
				Check("copies_rebuilt", GlMeshChecks.RebuiltShapesAreFreed);
				Check("copies_levels", GlMeshChecks.LevelsFade);
				Check("scatter_objects", GlMeshChecks.PlantsLikeObjects);
				Check("scatter_static", GlMeshChecks.PlantsStayOnTheCard);
				Check("scatter_wind", GlMeshChecks.PlantsMove);
				Check("scatter_shadows", GlMeshChecks.PlantsCastShadows);
				Check("impostor_views", GlMeshChecks.ImpostorLikeItsMesh);
				Check("impostor_far", GlMeshChecks.ImpostorAsLastLevel);
				Check("stream_size", GlMeshChecks.TexturesFollowTheirSize);
				Check("stream_changes", GlMeshChecks.StreamsSurviveChanges);
				Check("arrays_picture", GlMeshChecks.ArraysSamePicture);
				Check("arrays_none", GlMeshChecks.NoCallNoArray);
				Check("grid_search", GlMeshChecks.GridMissesNothing);
				Check("layers", GlMeshChecks.LayersHide);
				Check("warm_list", GlWarmChecks.List);
				Check("warm_progress", GlWarmChecks.Progress);
				Check("warm_late", GlWarmChecks.Late);
				Check("warm_model_maps", GlWarmChecks.MappedModels);
				Check("warm_picture", GlWarmChecks.Picture);
				Check("warm_arguments", GlWarmChecks.Arguments);
				Check("switch_variant", GlWarmChecks.OneVariant);
				Check("switch_pass", GlWarmChecks.SwitchedPasses);
				Check("switch_mirror", GlWarmChecks.SwitchedMirrors);
				Check("clear_objects", GlWarmChecks.ClearedObjects);
				Check("many_touching", GlWarmChecks.ManyTouching);
				Check("scene_bytes", GlWarmChecks.SceneBytes);
				Check("bake_load", GlWarmChecks.BakeLoads);
				Check("bake_warm", GlWarmChecks.BakeAhead);
				Check("bake_memory", GlWarmChecks.BakesComeAndGo);
				Check("model_lightmap", GlWarmChecks.ModelKeepsItsPicture);
				Check("particle_gain", GlWarmChecks.ParticleGain);
				Check("texture_grey", GlTextures.Grey);
				Check("texture_mips", GlTextures.Mips);
				Check("texture_alpha_wrap", GlTextures.AlphaAndWrap);
				Check("texture_hdr", GlTextures.Hdr);
				Check("texture_ktx2", GlTextures.Ktx);
				Check("texture_bc6h", GlTextures.Bc6);
				Check("texture_pool", GlTextures.Pool);
				Check("texture_copies", GlTextures.Copies);
				Check("texture_cache", GlTextures.Cache);
				Check("texture_reuse", GlTextures.Reuse);
				Check("material_beside", GlMaterialChecks.BesideOldObjects);
				Check("material_pixels", GlMaterialChecks.NoBrokenPixels);
				Check("material_none", GlMaterialChecks.NothingWithoutMaterials);
				Check("material_programs", GlMaterialChecks.EqualMaterialsShareAProgram);
				Check("material_dispose", GlMaterialChecks.DisposeFreesAll);
				Check("material_alone", GlMaterialChecks.NothingButMaterials);
				Check("material_parts", GlMaterialChecks.PartsAfterDispose);
				Check("material_solids", GlMaterialChecks.SolidPartsWithHooks);
				Check("material_released", GlMaterialChecks.MapsWithoutPixels);
				Check("material_cache", GlMaterialChecks.ProgramsFromTheCache);
				Check("material_shadows", GlMaterialChecks.ShadowsWithoutLightGrid);
				Check("material_cut_shadow", GlMaterialChecks.CutOutShadow);
				Check("material_colors", GlMaterialChecks.VertexColours);
				Check("material_mirror", GlMaterialChecks.InAMirror);
				Check("material_copies", GlMaterialChecks.CopiesLookTheSame);
				Check("material_code_errors", GlMaterialChecks.CodeErrors);
				Check("material_code_shadow", GlMaterialChecks.MovedShadow);
				Check("material_params", GlMaterialChecks.Params);
				Check("material_own_textures", GlMaterialChecks.OwnTextures);
				Check("material_code_freed", GlMaterialChecks.CodeIsFreed);
				Check("material_thickness", GlMaterialChecks.LightThrough);
				Check("material_leaf_normals", GlMaterialChecks.LeafNormals);
				Check("material_bent", GlMaterialChecks.BentNormals);
				Check("material_mask", GlMaterialChecks.MaskInCode);
				Check("material_displaced", GlMaterialChecks.Displaced);
				Check("material_file_pictures", GlMaterialChecks.FilePicturesAreFreed);
				Check("texture_filter_late", GlMaterialChecks.FilterWithoutPixels);
				Check("texture_one_colour", GlMaterialChecks.OneColourMoves);
				Check("pass_small_normals", GlMaterialChecks.NormalsOfSmallPasses);
				Check("light_handles", GlMaterialChecks.HandleLamps);
				Check("light_blocks", GlMaterialChecks.LightBlocks);
				Check("light_kinds", GlMaterialChecks.LightKinds);
				Check("light_images", GlMaterialChecks.LightImages);
				Check("light_layers", GlMaterialChecks.LightLayers);
				Check("light_decals", GlMaterialChecks.LightDecals);
				Check("light_objects", GlMaterialChecks.LightObjects);
				Check("ground_closed", GlMaterialChecks.GroundIsClosed);
				Check("ground_quads", GlMaterialChecks.GroundLikeQuads);
				Check("ground_layers", GlMaterialChecks.GroundLayers);
				Check("ground_light", GlMaterialChecks.GroundInTheLight);
				Check("ground_passes", GlMaterialChecks.GroundPasses);
				Check("ground_life", GlMaterialChecks.GroundLife);
				Check("material_opaque_layer", GlMaterialChecks.OpaqueLayerMap);
				Check("material_environment", GlMaterialChecks.InAnEnvironment);
				Check("material_env_programs", GlMaterialChecks.EnvironmentProgramsAhead);
				Check("bake_page", GlMaterialChecks.PageAsAmbient);
				Check("bake_direction", GlMaterialChecks.PageWithDirection);
				Check("bake_uv", GlMaterialChecks.PlacesOnThePage);
				Check("bake_none", GlMaterialChecks.NothingWithoutABake);
				Check("bake_modes", GlMaterialChecks.ModesOfABake);
				Check("bake_shadow", GlMaterialChecks.SunShadowOnAPage);
				Check("bake_probes", GlMaterialChecks.ProbesOnThings);
				Check("bake_copies", GlMaterialChecks.CopiesInABake);
				Check("bake_copies_ahead", GlMaterialChecks.CopiesAheadOfABake);
				Check("bake_lamp_shadow", GlMaterialChecks.ShadowOfAMixedLamp);
				Check("bake_again", GlMaterialChecks.BakeReadAgain);
				Check("env_box", GlMaterialChecks.RoomOfAnEnvironment);
				Check("model_maps", GlModelMaterialChecks.MapsAreDrawn);
				Check("model_maps_unlit", GlModelMaterialChecks.CharacterLaidOutWithMaps);
				Check("model_maps_copies", GlModelMaterialChecks.CopiesAndSinglesMatch);
				Check("shaders_raster", GlChecks.RasterShaders);
				Check("shaders_literal", GlChecks.LiteralShaders);
				Check("shaders_tracer", () => GlChecks.TracerShaders(backend));
				Check("hdr_exact", HdrChecks.ExactWithoutCurve);
				Check("hdr_curves", HdrChecks.CurveTable);
				Check("hdr_rise", HdrChecks.CurvesOnlyRise);
				Check("hdr_both_ways", HdrChecks.BothWaysLookAlike);
				Check("hdr_alpha", HdrChecks.AlphaStays);
				Check("hdr_edges", HdrChecks.EdgesOnAnEmptyCanvas);
				Check("hdr_switching", HdrChecks.Switching);
				Check("hdr_two_scenes", HdrChecks.TwoScenes);
				Check("hdr_not_asked", HdrChecks.NothingNewWhenNotAsked);
				Check("hdr_no_float", HdrChecks.WithoutFloatTargets);
				Check("hdr_mirror", HdrChecks.MirrorKeepsBrightValues);
				Check("hdr_huge", HdrChecks.HugeValues);
				Check("hdr_linear_shaders", HdrChecks.LinearShaders);
				Check("hdr_after_post", HdrChecks.AfterPostKeepsItsColour);
				Check("hdr_own_curve", HdrChecks.OwnCurve);
				Check("hdr_table", HdrChecks.ColourTable);
				Check("hdr_arguments", HdrChecks.Arguments);
				Check("hdr_canvas", HdrChecks.CanvasOpaque);
				Check("hdr_range", HdrChecks.OutputStaysInRange);
				Check("hdr_masks", HdrChecks.MasksOfHooks);
				Check("hdr_freed", HdrChecks.TargetsAreFreed);
				Check("pass_output", PassChecks.OutputLeavesTheScene);
				Check("pass_spaces", PassChecks.Spaces);
				Check("pass_history", PassChecks.History);
				Check("pass_inputs", PassChecks.Inputs);
				Check("pass_targets", PassChecks.Formats);
				Check("pass_samples", PassChecks.Samples);
				Check("pass_table", PassChecks.Table);
				Check("pass_shadow", PassChecks.Shadow);
				Check("pass_arguments", PassChecks.Arguments);
				Check("bloom_spread", PassChecks.BloomSpread);
				Check("bloom_black", PassChecks.BloomBlack);
				Check("exposure_auto", PassChecks.AutoExposure);
				Check("exposure_steps", PassChecks.AutoExposureSteps);
				Check("exposure_canvas", PassChecks.AutoExposureCanvas);
				Check("air_fog", AirChecks.FogOnEveryKind);
				Check("air_fog_linear", AirChecks.FogWithToneAndLinearLight);
				Check("air_height", AirChecks.FogThinsWithHeight);
				Check("volume_density", VolumeChecks.SameAsHeightFog);
				Check("volume_kinds", VolumeChecks.OnEveryKind);
				Check("volume_light", VolumeChecks.Light);
				Check("volume_local", VolumeChecks.Local);
				Check("volume_states", VolumeChecks.States);
				Check("volume_arguments", VolumeChecks.Arguments);
				Check("air_plain", AirChecks.NothingNewWhenNotUsed);
				Check("emitter_soft", AirChecks.EmitterEdges);
				Check("emitter_order", AirChecks.EmitterOrder);
				Check("emitter_looks", AirChecks.EmitterLooks);
				Check("air_rays", AirChecks.Shafts);
				Check("air_focus", AirChecks.Blur);
				Check("air_sky", AirChecks.SkyMatchesItsNumbers);
				Check("air_arguments", AirChecks.Arguments);
				Check("glass_scene", SeeThroughChecks.SolidScene);
				Check("glass_look", SeeThroughChecks.Look);
				Check("scene_depth", SeeThroughChecks.Depth);
				Check("scene_copy", SeeThroughChecks.Copy);
				Check("flow_map", SeeThroughChecks.Flow);
				Check("water_library", SeeThroughChecks.Water);
				Check("env_even", EnvironmentChecks.Even);
				Check("env_directions", EnvironmentChecks.Directions);
				Check("env_scene", EnvironmentChecks.SceneAround);
				Check("env_image", EnvironmentChecks.Image);
				Check("env_target", EnvironmentChecks.Target);
				Check("env_refresh", EnvironmentChecks.Refresh);
				Check("env_not_asked", EnvironmentChecks.NotAsked);
				Check("env_table", EnvironmentChecks.Table);
				Check("env_arguments", EnvironmentChecks.Arguments);
				Check("linear_ramp", HdrChecks.LinearRamp);
				Check("linear_lamps", HdrChecks.LinearLamps);
				Check("linear_fog", HdrChecks.LinearFog);
				Check("linear_hooks", HdrChecks.LinearHooks);
				Check("linear_views", HdrChecks.LinearViews);
				Check("linear_unlit", HdrChecks.LinearUnlit);
				Check("linear_switching", HdrChecks.LinearSwitching);
				Check("camera_roll", CameraChecks.Roll);
				Check("camera_ortho", CameraChecks.Ortho);
				Check("camera_far", CameraChecks.Far);
				Check("camera_plain", CameraChecks.Plain);
				Check("rt_both", RtChecks.BothAlike);
				Check("rt_ortho", RtChecks.Ortho);
				Check("rt_lamps", RtChecks.LampKinds);
				Check("rt_environment", RtChecks.SameEnvironment);
				Check("screen_asked", ScreenChecks.Asked);
				Check("screen_hooks", ScreenChecks.Hooks);
				Check("screen_normals", ScreenChecks.Normals);
				Check("screen_ids", ScreenChecks.Ids);
				Check("screen_ao", ScreenChecks.Corners);
				Check("screen_contact", ScreenChecks.Contact);
				Check("screen_motion", ScreenChecks.Moves);
				Check("screen_no_float", ScreenChecks.NoFloats);
				Check("screen_taa", ScreenChecks.Joined);
				Check("screen_together", ScreenChecks.Together);
				Check("screen_arguments", ScreenChecks.Arguments);
				Check("rays_off", RayEffectChecks.Off);
				Check("rays_occlusion", RayEffectChecks.Occlusion);
				Check("rays_shadow", RayEffectChecks.Shadows);
				Check("rays_bounce", RayEffectChecks.Bounce);
				Check("rays_late", RayEffectChecks.Late);
				Check("rays_fade", RayEffectChecks.Fades);
				Check("rays_rest", RayEffectChecks.Rests);
				Check("rays_resize", RayEffectChecks.Resized);
				Check("rays_resize_others", RayEffectChecks.ResizedOthers);
				Check("rays_shares", RayEffectChecks.Shares);
				Check("rays_sizes", RayEffectChecks.Sizes);
				Check("rays_arguments", RayEffectChecks.Arguments);
				Check("rays_kernels", RayEffectChecks.Kernels);
				Check("rt_shape", RtChecks.Shapes);
				Check("rt_pictures", RtChecks.Pictures);
				Check("rt_mesh", RtChecks.LargeMesh);
				Check("temporal_upscale", TemporalChecks.Upscaled);
				Check("temporal_upscale_parts", TemporalChecks.UpscaledParts);
				Check("temporal_upscale_no_float", TemporalChecks.UpscaledNoFloats);
				Check("screen_reflections", TemporalChecks.Reflected);
				Check("motion_blur", TemporalChecks.Blurred);
				Check("temporal_together", TemporalChecks.Together);
				Check("temporal_arguments", TemporalChecks.Arguments);
				Check("msaa_modes", CameraChecks.Modes);
				Check("msaa_edges", CameraChecks.Edges);
				Check("msaa_after_post", CameraChecks.AfterPost);
				Check("scale_sharp", CameraChecks.Sharp);
				Check("shadow_cutouts", GlShadowChecks.Cutouts);
				Check("shadow_bend", GlShadowChecks.Bend);
				Check("shadow_bend_inputs", GlShadowChecks.BendInputs);
				Check("shadow_bend_merged", GlShadowChecks.BendMerged);
				Check("shadow_bend_errors", GlShadowChecks.BendErrors);
				Check("cascades_off", GlShadowChecks.CascadesOff);
				Check("cascades_receive", GlShadowChecks.CascadesReceive);
				Check("cascades_cached", GlShadowChecks.CascadesCached);
				Check("cascades_grid", GlShadowChecks.CascadesGrid);
				Check("cascades_hooks", GlShadowChecks.CascadesHooks);
				Check("lamp_shadows", GlShadowChecks.LampShadows);
				Check("lamp_shadows_limits", GlShadowChecks.LampLimits);
				Check("lamp_shadows_scenes", GlShadowChecks.LampScenes);
				Check("shadow_units", GlMaterialChecks.ShadowUnits);
				Check("shadow_units_mirror", GlMaterialChecks.ShadowsAfterMirror);
				Check("material_warning", GlMaterialChecks.ProgramWarning);
				Check("copies_turned", GlShadowChecks.Copies);
			}
			Say("end", "");
			return 0;
		}
	}
}
