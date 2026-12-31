// made from the public members of the engine, changes here are lost
#nullable enable
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using OpDk.UI;

namespace OpDk.Native;

public enum PictureId : ulong { None }
public enum CanvasId : ulong { None }
public enum SoundId : ulong { None }
public enum SceneId : ulong { None }
public enum CapsId : ulong { None }
public enum MeshId : ulong { None }
public enum ShapeId : ulong { None }
public enum TargetId : ulong { None }
public enum ModelId : ulong { None }
public enum AnimatorId : ulong { None }
public enum ModelMaterialId : ulong { None }
public enum ModelLightId : ulong { None }
public enum MaterialId : ulong { None }
public enum LightId : ulong { None }
public enum DecalId : ulong { None }
public enum EmitterId : ulong { None }
public enum ImpostorId : ulong { None }
public enum FogId : ulong { None }
public enum ScatterId : ulong { None }
public enum BakeJobId : ulong { None }
public enum BakeId : ulong { None }
public enum WorldId : ulong { None }
public enum BodyId : ulong { None }
public enum BoxId : ulong { None }
public enum MeshColliderId : ulong { None }
public enum VehicleId : ulong { None }
public enum WheelId : ulong { None }
public enum ColliderId : ulong { None }
public enum SphereColliderId : ulong { None }
public enum BoxColliderId : ulong { None }
public enum CapsuleColliderId : ulong { None }
public enum RayId : ulong { None }
public enum GraphId : ulong { None }
public enum PathId : ulong { None }
public enum HeightfieldId : ulong { None }
public enum SplatmapId : ulong { None }
public enum UiId : ulong { None }
public enum ElementId : ulong { None }
public enum PanelId : ulong { None }
public enum LabelId : ulong { None }
public enum ButtonId : ulong { None }
public enum ToggleId : ulong { None }
public enum SliderId : ulong { None }
public enum ChoiceId : ulong { None }
public enum TextboxId : ulong { None }
public enum ListId : ulong { None }
public enum ImageId : ulong { None }
public enum ProgressId : ulong { None }
public enum RoomsId : ulong { None }

public static unsafe partial class Exports {
	/// <summary>Name a time of a clip. False when the model has no such clip.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_add_event", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_add_event(AnimatorId animator, byte* clip_json, double time, byte* name) { try { return Get<ModelAnimator>((ulong)animator).AddEvent(Json(clip_json), time, Text(name)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_attach", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_attach(AnimatorId animator, SceneId scene, int objId, byte* joint_json) { try { Get<ModelAnimator>((ulong)animator).Attach(Get<Scene3D>((ulong)scene), objId, Json(joint_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Place an object at a joint with every Pose into this scene. offset: 16 numbers row by row, in the joint&apos;s space. The object keeps its size, times the scale of the model.</summary>
	[VariantOf("opdk_animator_attach")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_attach_offset", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_attach_offset(AnimatorId animator, SceneId scene, int objId, byte* joint_json, byte* offset_json) { try { Get<ModelAnimator>((ulong)animator).Attach(Get<Scene3D>((ulong)scene), objId, Json(joint_json), Json(offset_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_clip", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_clip(AnimatorId animator, byte* buffer, int size) { try { return Copy(Get<ModelAnimator>((ulong)animator).Clip(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Name of the newest clip of a layer, &quot;&quot; when nothing plays.</summary>
	[VariantOf("opdk_animator_clip")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_clip_layer", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_clip_layer(AnimatorId animator, int layer, byte* buffer, int size) { try { return Copy(Get<ModelAnimator>((ulong)animator).Clip(layer), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_detach", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_detach(AnimatorId animator, SceneId scene, int objId) { try { Get<ModelAnimator>((ulong)animator).Detach(Get<Scene3D>((ulong)scene), objId); return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_done", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_done(AnimatorId animator) { try { return Get<ModelAnimator>((ulong)animator).Done() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Whether nothing plays on a layer, or its clip without loop reached the end.</summary>
	[YesNo]
	[VariantOf("opdk_animator_done")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_done_layer", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_done_layer(AnimatorId animator, int layer) { try { return Get<ModelAnimator>((ulong)animator).Done(layer) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Matrix of a joint (name or number) in model space, 16 numbers row by row as for ObjSetTransform16.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_joint_matrix", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_joint_matrix(AnimatorId animator, byte* joint_json, [Out] double* values16) { try { var result_ = Get<ModelAnimator>((ulong)animator).JointMatrix(Json(joint_json)); Need(values16); values16[0] = result_.Item1; values16[1] = result_.Item2; values16[2] = result_.Item3; values16[3] = result_.Item4; values16[4] = result_.Item5; values16[5] = result_.Item6; values16[6] = result_.Item7; values16[7] = result_.Item8; values16[8] = result_.Item9; values16[9] = result_.Item10; values16[10] = result_.Item11; values16[11] = result_.Item12; values16[12] = result_.Item13; values16[13] = result_.Item14; values16[14] = result_.Item15; values16[15] = result_.Item16; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_play", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_play(AnimatorId animator, byte* clip_json) { try { return Get<ModelAnimator>((ulong)animator).Play(Json(clip_json)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>options: fade (seconds), speed, weight, loop, layer, time, restart, additive, from (time an additive clip starts from). False when the model has no such clip. The clip that plays already goes on, with the new options.</summary>
	[YesNo]
	[VariantOf("opdk_animator_play")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_play_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_play_options(AnimatorId animator, byte* clip_json, byte* options_json) { try { return Get<ModelAnimator>((ulong)animator).Play(Json(clip_json), Json(options_json)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Put the pose into an object and place it, as MODEL&apos;s Pose does.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_pose", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_pose(AnimatorId animator, SceneId scene, int objId, double x, double y, double z, double yawDeg, double scale) { try { Get<ModelAnimator>((ulong)animator).Pose(Get<Scene3D>((ulong)scene), objId, x, y, z, yawDeg, scale); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_root_motion", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_root_motion(AnimatorId animator, [Out] double* values4) { try { var result_ = Get<ModelAnimator>((ulong)animator).RootMotion(); Need(values4); values4[0] = result_.Item1; values4[1] = result_.Item2; values4[2] = result_.Item3; values4[3] = result_.Item4; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The way of the root joint since the last call, for a model placed with this yaw (degrees) and scale; dyaw in degrees.</summary>
	[VariantOf("opdk_animator_root_motion")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_root_motion_yaw_deg_scale", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_root_motion_yaw_deg_scale(AnimatorId animator, double yawDeg, double scale, [Out] double* values4) { try { var result_ = Get<ModelAnimator>((ulong)animator).RootMotion(yawDeg, scale); Need(values4); values4[0] = result_.Item1; values4[1] = result_.Item2; values4[2] = result_.Item3; values4[3] = result_.Item4; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Give a joint a matrix in model space until the next Update; the joints below follow. none: as the clips have it.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_set_joint_matrix", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_set_joint_matrix(AnimatorId animator, byte* joint_json, byte* m_json) { try { Get<ModelAnimator>((ulong)animator).SetJointMatrix(Json(joint_json), Json(m_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_animator_set_joint_matrix")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_set_joint_matrix_17", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_set_joint_matrix_17(AnimatorId animator, byte* joint_json, double m0, double m1, double m2, double m3, double m4, double m5, double m6, double m7, double m8, double m9, double m10, double m11, double m12, double m13, double m14, double m15) { try { Get<ModelAnimator>((ulong)animator).SetJointMatrix(Json(joint_json), m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>options: weight, additive, mask and without: lists of joints, each with all below it.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_set_layer", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_set_layer(AnimatorId animator, int layer, byte* options_json) { try { Get<ModelAnimator>((ulong)animator).SetLayer(layer, Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Weight of a morph target (name, or number from 0), over what the clips say; none: the clips again.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_set_morph", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_set_morph(AnimatorId animator, byte* morph_json, byte* weight_json) { try { return Get<ModelAnimator>((ulong)animator).SetMorph(Json(morph_json), Json(weight_json)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_set_root_motion", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_set_root_motion(AnimatorId animator, byte* joint_json) { try { Get<ModelAnimator>((ulong)animator).SetRootMotion(Json(joint_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Keep this joint in place and give its way to RootMotion; none: off. options: turn (true), y (false).</summary>
	[VariantOf("opdk_animator_set_root_motion")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_set_root_motion_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_set_root_motion_options(AnimatorId animator, byte* joint_json, byte* options_json) { try { Get<ModelAnimator>((ulong)animator).SetRootMotion(Json(joint_json), Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Speed of all layers, on top of the speed of each clip.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_set_speed", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_set_speed(AnimatorId animator, double speed) { try { Get<ModelAnimator>((ulong)animator).SetSpeed(speed); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_set_time", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_set_time(AnimatorId animator, double time) { try { Get<ModelAnimator>((ulong)animator).SetTime(time); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Move the newest clip of a layer to a time, without events and root motion.</summary>
	[VariantOf("opdk_animator_set_time")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_set_time_layer", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_set_time_layer(AnimatorId animator, int layer, double time) { try { Get<ModelAnimator>((ulong)animator).SetTime(layer, time); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_set_weight", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_set_weight(AnimatorId animator, int layer, double weight) { try { Get<ModelAnimator>((ulong)animator).SetWeight(layer, weight); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Weight of a layer, 0 to 1, reached after fade seconds.</summary>
	[VariantOf("opdk_animator_set_weight")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_set_weight_fade", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_set_weight_fade(AnimatorId animator, int layer, double weight, double fade) { try { Get<ModelAnimator>((ulong)animator).SetWeight(layer, weight, fade); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_stop", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_stop(AnimatorId animator) { try { Get<ModelAnimator>((ulong)animator).Stop(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_animator_stop")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_stop_layer", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_stop_layer(AnimatorId animator, int layer) { try { Get<ModelAnimator>((ulong)animator).Stop(layer); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Fade a layer out; layer 1 goes to the pose at rest.</summary>
	[VariantOf("opdk_animator_stop")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_stop_layer_fade", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_stop_layer_fade(AnimatorId animator, int layer, double fade) { try { Get<ModelAnimator>((ulong)animator).Stop(layer, fade); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_time", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_time(AnimatorId animator, [Out] double* value) { try { *Need(value) = Get<ModelAnimator>((ulong)animator).Time(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_animator_time")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_time_layer", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_time_layer(AnimatorId animator, int layer, [Out] double* value) { try { *Need(value) = Get<ModelAnimator>((ulong)animator).Time(layer); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Move everything on by dt seconds. Matrices of SetJointMatrix are gone after it.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_animator_update", CallConvs = [typeof(CallConvCdecl)])]
	public static int animator_update(AnimatorId animator, double dt) { try { Get<ModelAnimator>((ulong)animator).Update(dt); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>What changed in the scene since the bake: &quot;&quot; or names out of settings, objects, materials, textures, lights, engine. Reads geometry and picture files, for editors.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_bake_check", CallConvs = [typeof(CallConvCdecl)])]
	public static int bake_check(BakeId bake, byte* buffer, int size) { try { return Copy(Get<SceneBake>((ulong)bake).Check(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The same, also compared with the options for the next Bake.</summary>
	[VariantOf("opdk_bake_check")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_bake_check_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int bake_check_options(BakeId bake, byte* options_json, byte* buffer, int size) { try { return Copy(Get<SceneBake>((ulong)bake).Check(Json(options_json)), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>0 to 1, never falls.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_bake_job_progress", CallConvs = [typeof(CallConvCdecl)])]
	public static int bake_job_progress(BakeJobId bake_job, [Out] double* value) { try { *Need(value) = Get<BakeJob>((ulong)bake_job).Progress(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Writes the light into a file of the stage folder. False with a log line when that fails.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_bake_job_save", CallConvs = [typeof(CallConvCdecl)])]
	public static int bake_job_save(BakeJobId bake_job, byte* path) { try { return Get<BakeJob>((ulong)bake_job).Save(Text(path)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>&quot;charts&quot;, &quot;tracing&quot;, &quot;finishing&quot;, &quot;done&quot;, else the error.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_bake_job_status", CallConvs = [typeof(CallConvCdecl)])]
	public static int bake_job_status(BakeJobId bake_job, byte* buffer, int size) { try { return Copy(Get<BakeJob>((ulong)bake_job).Status(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Works for about ms milliseconds. True: finished, or ended by an error that Status names.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_bake_job_step", CallConvs = [typeof(CallConvCdecl)])]
	public static int bake_job_step(BakeJobId bake_job, double ms) { try { return Get<BakeJob>((ulong)bake_job).Step(ms) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>&quot;loading&quot;, &quot;ready&quot; or &quot;failed&quot;.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_bake_state", CallConvs = [typeof(CallConvCdecl)])]
	public static int bake_state(BakeId bake, byte* buffer, int size) { try { return Copy(Get<SceneBake>((ulong)bake).State(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_add_velocity", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_add_velocity(BodyId body, double x, double y, double z) { try { Get<PhysicsBody>((ulong)body).AddVelocity(x, y, z); return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_enabled", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_enabled(BodyId body) { try { return Get<PhysicsBody>((ulong)body).Enabled ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_floor_nx", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_floor_nx(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).FloorNx; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_floor_ny", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_floor_ny(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).FloorNy; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_floor_nz", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_floor_nz(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).FloorNz; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_floor_threshold_ny", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_floor_threshold_ny(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).FloorThresholdNy; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_fwd_x", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_fwd_x(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).FwdX; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_fwd_z", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_fwd_z(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).FwdZ; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_half_len", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_half_len(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).HalfLen; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_hx", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_hx(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).Hx; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_hy", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_hy(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).Hy; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_hz", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_hz(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).Hz; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_imp_x", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_imp_x(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).ImpX; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_imp_z", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_imp_z(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).ImpZ; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_impulse_x", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_impulse_x(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).GetImpulseX(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_impulse_z", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_impulse_z(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).GetImpulseZ(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_layer", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_layer(BodyId body, [Out] int* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).Layer; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_mask", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_mask(BodyId body, [Out] int* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).Mask; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_mass", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_mass(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).Mass; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_on_floor", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_on_floor(BodyId body) { try { return Get<PhysicsBody>((ulong)body).OnFloor ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_pos", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_pos(BodyId body, [Out] double* x, [Out] double* y, [Out] double* z) { try { Get<PhysicsBody>((ulong)body).GetPos(out *Need(x), out *Need(y), out *Need(z)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_radius", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_radius(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).Radius; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_smooth_contacts", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_smooth_contacts(BodyId body) { try { return Get<PhysicsBody>((ulong)body).SmoothContacts ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_snap", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_snap(BodyId body) { try { return Get<PhysicsBody>((ulong)body).Snap ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_use_gravity", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_use_gravity(BodyId body) { try { return Get<PhysicsBody>((ulong)body).UseGravity ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_velocity", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_velocity(BodyId body, [Out] double* x, [Out] double* y, [Out] double* z) { try { Get<PhysicsBody>((ulong)body).GetVelocity(out *Need(x), out *Need(y), out *Need(z)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_vx", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_vx(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).GetVx(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_vy", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_vy(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).GetVy(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_vz", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_vz(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).GetVz(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_wall_hit", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_wall_hit(BodyId body) { try { return Get<PhysicsBody>((ulong)body).WallHit ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_wall_nx", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_wall_nx(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).GetWallNx(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_wall_nz", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_wall_nz(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).GetWallNz(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_x", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_x(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).GetX(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_y", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_y(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).GetY(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_get_z", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_get_z(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).GetZ(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_hit_wall", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_hit_wall(BodyId body) { try { return Get<PhysicsBody>((ulong)body).HitWall() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_is_on_floor", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_is_on_floor(BodyId body) { try { return Get<PhysicsBody>((ulong)body).IsOnFloor() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_box", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_box(BodyId body, double hx, double hy, double hz) { try { Get<PhysicsBody>((ulong)body).SetBox(hx, hy, hz); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_capsule", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_capsule(BodyId body, double halfLen) { try { Get<PhysicsBody>((ulong)body).SetCapsule(halfLen); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_collision_layer", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_collision_layer(BodyId body, int l) { try { Get<PhysicsBody>((ulong)body).SetCollisionLayer(l); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_collision_mask", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_collision_mask(BodyId body, int m) { try { Get<PhysicsBody>((ulong)body).SetCollisionMask(m); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_enabled", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_enabled(BodyId body, int @e) { try { Get<PhysicsBody>((ulong)body).SetEnabled(@e != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_floor_nx", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_floor_nx(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).FloorNx = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_floor_ny", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_floor_ny(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).FloorNy = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_floor_nz", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_floor_nz(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).FloorNz = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_floor_threshold_ny", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_floor_threshold_ny(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).FloorThresholdNy = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_forward", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_forward(BodyId body, double fx, double fz) { try { Get<PhysicsBody>((ulong)body).SetForward(fx, fz); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_fwd_x", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_fwd_x(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).FwdX = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_fwd_z", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_fwd_z(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).FwdZ = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_gravity_enabled", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_gravity_enabled(BodyId body, int g) { try { Get<PhysicsBody>((ulong)body).SetGravityEnabled(g != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_half_len", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_half_len(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).HalfLen = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_hx", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_hx(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).Hx = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_hy", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_hy(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).Hy = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_hz", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_hz(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).Hz = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_imp_x", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_imp_x(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).ImpX = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_imp_z", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_imp_z(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).ImpZ = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_layer", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_layer(BodyId body, int value) { try { Get<PhysicsBody>((ulong)body).Layer = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_mask", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_mask(BodyId body, int value) { try { Get<PhysicsBody>((ulong)body).Mask = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_mass", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_mass(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).Mass = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_on_floor", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_on_floor(BodyId body, int value) { try { Get<PhysicsBody>((ulong)body).OnFloor = value != 0; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_pos", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_pos(BodyId body, double x, double y, double z) { try { Get<PhysicsBody>((ulong)body).SetPos(x, y, z); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_radius", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_radius(BodyId body, double r) { try { Get<PhysicsBody>((ulong)body).SetRadius(r); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_smooth_contacts", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_smooth_contacts(BodyId body, int on) { try { Get<PhysicsBody>((ulong)body).SetSmoothContacts(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_snap", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_snap(BodyId body, int s) { try { Get<PhysicsBody>((ulong)body).SetSnap(s != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_use_gravity", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_use_gravity(BodyId body, int value) { try { Get<PhysicsBody>((ulong)body).UseGravity = value != 0; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_velocity", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_velocity(BodyId body, double x, double y, double z) { try { Get<PhysicsBody>((ulong)body).SetVelocity(x, y, z); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_vx", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_vx(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).Vx = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_vy", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_vy(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).Vy = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_vz", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_vz(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).Vz = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_wall_hit", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_wall_hit(BodyId body, int value) { try { Get<PhysicsBody>((ulong)body).WallHit = value != 0; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_wall_nx", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_wall_nx(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).WallNx = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_wall_nz", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_wall_nz(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).WallNz = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_x", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_x(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).X = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_y", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_y(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).Y = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_set_z", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_set_z(BodyId body, double value) { try { Get<PhysicsBody>((ulong)body).Z = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_body_speed", CallConvs = [typeof(CallConvCdecl)])]
	public static int body_speed(BodyId body, [Out] double* value) { try { *Need(value) = Get<PhysicsBody>((ulong)body).Speed(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_apply_to", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_apply_to(BoxId box, BodyId b) { try { Get<BoxCollider>((ulong)box).ApplyTo(Get<PhysicsBody>((ulong)b)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_collider_get_hx", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_collider_get_hx(BoxColliderId box_collider, [Out] double* value) { try { *Need(value) = Get<AABBCollider>((ulong)box_collider).Hx; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_collider_get_hy", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_collider_get_hy(BoxColliderId box_collider, [Out] double* value) { try { *Need(value) = Get<AABBCollider>((ulong)box_collider).Hy; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_collider_get_hz", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_collider_get_hz(BoxColliderId box_collider, [Out] double* value) { try { *Need(value) = Get<AABBCollider>((ulong)box_collider).Hz; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_collider_set_half_extents", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_collider_set_half_extents(BoxColliderId box_collider, double hx, double hy, double hz) { try { Get<AABBCollider>((ulong)box_collider).SetHalfExtents(hx, hy, hz); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_collider_set_hx", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_collider_set_hx(BoxColliderId box_collider, double value) { try { Get<AABBCollider>((ulong)box_collider).Hx = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_collider_set_hy", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_collider_set_hy(BoxColliderId box_collider, double value) { try { Get<AABBCollider>((ulong)box_collider).Hy = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_collider_set_hz", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_collider_set_hz(BoxColliderId box_collider, double value) { try { Get<AABBCollider>((ulong)box_collider).Hz = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_corner", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_corner(BoxId box, double cx, double cy, double cz, int sx, int sy, int sz, [Out] double* x, [Out] double* y, [Out] double* z) { try { Get<BoxCollider>((ulong)box).Corner(cx, cy, cz, sx, sy, sz, out *Need(x), out *Need(y), out *Need(z)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_get_fwd_x", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_get_fwd_x(BoxId box, [Out] double* value) { try { *Need(value) = Get<BoxCollider>((ulong)box).FwdX; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_get_fwd_z", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_get_fwd_z(BoxId box, [Out] double* value) { try { *Need(value) = Get<BoxCollider>((ulong)box).FwdZ; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_get_hx", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_get_hx(BoxId box, [Out] double* value) { try { *Need(value) = Get<BoxCollider>((ulong)box).Hx; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_get_hy", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_get_hy(BoxId box, [Out] double* value) { try { *Need(value) = Get<BoxCollider>((ulong)box).Hy; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_get_hz", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_get_hz(BoxId box, [Out] double* value) { try { *Need(value) = Get<BoxCollider>((ulong)box).Hz; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_set_forward", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_set_forward(BoxId box, double fx, double fz) { try { Get<BoxCollider>((ulong)box).SetForward(fx, fz); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_set_fwd_x", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_set_fwd_x(BoxId box, double value) { try { Get<BoxCollider>((ulong)box).FwdX = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_set_fwd_z", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_set_fwd_z(BoxId box, double value) { try { Get<BoxCollider>((ulong)box).FwdZ = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_set_hx", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_set_hx(BoxId box, double value) { try { Get<BoxCollider>((ulong)box).Hx = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_set_hy", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_set_hy(BoxId box, double value) { try { Get<BoxCollider>((ulong)box).Hy = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_box_set_hz", CallConvs = [typeof(CallConvCdecl)])]
	public static int box_set_hz(BoxId box, double value) { try { Get<BoxCollider>((ulong)box).Hz = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Left of the text, or in the middle without one.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_button_get_picture", CallConvs = [typeof(CallConvCdecl)])]
	public static int button_get_picture(ButtonId button, [Out] PictureId* made) { try { *Need(made) = (PictureId)Add(Get<Button>((ulong)button).Picture, (ulong)button); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Left of the text, or in the middle without one.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_button_set_picture", CallConvs = [typeof(CallConvCdecl)])]
	public static int button_set_picture(ButtonId button, PictureId value) { try { Get<Button>((ulong)button).Picture = GetOrNull<Texture>((ulong)value)!; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Fast full-surface blit from a Lua array of packed 0xRRGGBB integers (1-indexed, length = count, row-major; pixels are made fully opaque), then uploads in one call.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_blit_packed", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_blit_packed(CanvasId canvas, byte* data_json, int count) { try { Get<Canvas>((ulong)canvas).BlitPacked(Json(data_json), count); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Fill the whole canvas with a colour (r,g,b,a 0-255).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_clear", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_clear(CanvasId canvas, int r, int g, int b, int a) { try { Get<Canvas>((ulong)canvas).Clear(r, g, b, a); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Reset the whole canvas to transparent.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_clear_transparent", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_clear_transparent(CanvasId canvas) { try { Get<Canvas>((ulong)canvas).ClearTransparent(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Copy another same-size canvas&apos;s pixels into this one (marks the whole canvas dirty; the caller uploads). Used for undo: a &quot;base&quot; layer of baked-in edits.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_copy_from", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_copy_from(CanvasId canvas, CanvasId other) { try { Get<Canvas>((ulong)canvas).CopyFrom(Get<Canvas>((ulong)other)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Give every fully transparent pixel next to a visible one the colour of its visible neighbours (it stays transparent). A canvas drawn scaled or between pixels then blends its edges into the right colour instead of a dark fringe.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_extend_edges", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_extend_edges(CanvasId canvas) { try { Get<Canvas>((ulong)canvas).ExtendEdges(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Fill a capsule (a line from (x0, y0) to (x1, y1) with round ends, `radius` thick on each side) with a smooth edge, blended into the canvas.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_fill_capsule", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_fill_capsule(CanvasId canvas, double x0, double y0, double x1, double y1, double radius, int r, int g, int b, int a) { try { Get<Canvas>((ulong)canvas).FillCapsule(x0, y0, x1, y1, radius, r, g, b, a); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_canvas_fill_capsule")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_fill_capsule_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_fill_capsule_options(CanvasId canvas, double x0, double y0, double x1, double y1, double radius, int r, int g, int b, int a, byte* options_json) { try { Get<Canvas>((ulong)canvas).FillCapsule(x0, y0, x1, y1, radius, r, g, b, a, Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Fill a filled disc (radius in pixels). r,g,b,a are 0-255.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_fill_circle", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_fill_circle(CanvasId canvas, int cx, int cy, int radius, int r, int g, int b, int a) { try { Get<Canvas>((ulong)canvas).FillCircle(cx, cy, radius, r, g, b, a); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Fill the ellipse inside the box (x, y, w, h) with a smooth edge, blended into the canvas.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_fill_ellipse", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_fill_ellipse(CanvasId canvas, double x, double y, double w, double h, int r, int g, int b, int a) { try { Get<Canvas>((ulong)canvas).FillEllipse(x, y, w, h, r, g, b, a); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_canvas_fill_ellipse")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_fill_ellipse_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_fill_ellipse_options(CanvasId canvas, double x, double y, double w, double h, int r, int g, int b, int a, byte* options_json) { try { Get<Canvas>((ulong)canvas).FillEllipse(x, y, w, h, r, g, b, a, Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Fill a polygon (a flat list {x1, y1, x2, y2, ...}, even-odd rule) with smooth edges, blended into the canvas. Takes the same options as the other shapes except soft.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_fill_polygon", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_fill_polygon(CanvasId canvas, byte* points_json, int r, int g, int b, int a) { try { Get<Canvas>((ulong)canvas).FillPolygon(Json(points_json), r, g, b, a); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_canvas_fill_polygon")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_fill_polygon_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_fill_polygon_options(CanvasId canvas, byte* points_json, int r, int g, int b, int a, byte* options_json) { try { Get<Canvas>((ulong)canvas).FillPolygon(Json(points_json), r, g, b, a, Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Fill an axis-aligned rectangle (clipped to the canvas). r,g,b,a are 0-255.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_fill_rect", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_fill_rect(CanvasId canvas, int x, int y, int w, int h, int r, int g, int b, int a) { try { Get<Canvas>((ulong)canvas).FillRect(x, y, w, h, r, g, b, a); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Fill a rounded rectangle with a smooth edge, blended into the canvas (see the options above). The options can also give radii = {topLeft, topRight, bottomRight, bottomLeft} in place of one radius.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_fill_round_rect", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_fill_round_rect(CanvasId canvas, double x, double y, double w, double h, double radius, int r, int g, int b, int a) { try { Get<Canvas>((ulong)canvas).FillRoundRect(x, y, w, h, radius, r, g, b, a); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_canvas_fill_round_rect")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_fill_round_rect_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_fill_round_rect_options(CanvasId canvas, double x, double y, double w, double h, double radius, int r, int g, int b, int a, byte* options_json) { try { Get<Canvas>((ulong)canvas).FillRoundRect(x, y, w, h, radius, r, g, b, a, Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Fill a triangle with smooth edges, blended into the canvas.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_fill_triangle", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_fill_triangle(CanvasId canvas, double x1, double y1, double x2, double y2, double x3, double y3, int r, int g, int b, int a) { try { Get<Canvas>((ulong)canvas).FillTriangle(x1, y1, x2, y2, x3, y3, r, g, b, a); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_canvas_fill_triangle")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_fill_triangle_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_fill_triangle_options(CanvasId canvas, double x1, double y1, double x2, double y2, double x3, double y3, int r, int g, int b, int a, byte* options_json) { try { Get<Canvas>((ulong)canvas).FillTriangle(x1, y1, x2, y2, x3, y3, r, g, b, a, Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_get_height", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_get_height(CanvasId canvas, [Out] int* value) { try { *Need(value) = Get<Canvas>((ulong)canvas).Height; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_get_width", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_get_width(CanvasId canvas, [Out] int* value) { try { *Need(value) = Get<Canvas>((ulong)canvas).Width; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Paste a Texture onto the canvas with its top-left at (x, y), alpha-blended over the existing pixels. Pixels falling outside the canvas are ignored. Reads the texture back from the GPU (one-off cost), so avoid per-frame use.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_paste_texture", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_paste_texture(CanvasId canvas, PictureId tex, int x, int y) { try { Get<Canvas>((ulong)canvas).PasteTexture(Get<Texture>((ulong)tex), x, y); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Paste a Texture onto the canvas scaled by scale and rotated by rotationDeg (clockwise).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_paste_texture_transformed", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_paste_texture_transformed(CanvasId canvas, PictureId tex, int x, int y, float scale, float rotationDeg, byte* anchor) { try { Get<Canvas>((ulong)canvas).PasteTextureTransformed(Get<Texture>((ulong)tex), x, y, scale, rotationDeg, Text(anchor)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Set one pixel. r,g,b,a are 0-255. Out-of-range coords are ignored.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_set_pixel", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_set_pixel(CanvasId canvas, int x, int y, int r, int g, int b, int a) { try { Get<Canvas>((ulong)canvas).SetPixel(x, y, r, g, b, a); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Stamp a thick line (a brush stroke) as overlapping discs of the given radius, entirely in C#. One Lua call paints a whole stroke instead of hundreds.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_stroke_line", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_stroke_line(CanvasId canvas, int x0, int y0, int x1, int y1, int radius, int r, int g, int b, int a) { try { Get<Canvas>((ulong)canvas).StrokeLine(x0, y0, x1, y1, radius, r, g, b, a); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Push pending pixel edits to the GPU (only the changed region). No-op if clean.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_upload", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_upload(CanvasId canvas) { try { Get<Canvas>((ulong)canvas).Upload(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Upload with options (all optional): extendEdges = true runs ExtendEdges first; release = true then lets go of the CPU copy of the pixels, for a canvas that is drawn but no longer edited (halves its memory).</summary>
	[VariantOf("opdk_canvas_upload")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_canvas_upload_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int canvas_upload_options(CanvasId canvas, byte* options_json) { try { Get<Canvas>((ulong)canvas).Upload(Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_caps_get_backend", CallConvs = [typeof(CallConvCdecl)])]
	public static int caps_get_backend(CapsId caps, byte* buffer, int size) { try { return Copy(Get<SceneCaps>((ulong)caps).backend, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_caps_get_compute", CallConvs = [typeof(CallConvCdecl)])]
	public static int caps_get_compute(CapsId caps) { try { return Get<SceneCaps>((ulong)caps).compute ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_caps_get_gpu", CallConvs = [typeof(CallConvCdecl)])]
	public static int caps_get_gpu(CapsId caps, byte* buffer, int size) { try { return Copy(Get<SceneCaps>((ulong)caps).gpu, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_caps_get_gpu_timer", CallConvs = [typeof(CallConvCdecl)])]
	public static int caps_get_gpu_timer(CapsId caps) { try { return Get<SceneCaps>((ulong)caps).gpuTimer ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_caps_get_hdr", CallConvs = [typeof(CallConvCdecl)])]
	public static int caps_get_hdr(CapsId caps) { try { return Get<SceneCaps>((ulong)caps).hdr ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_caps_get_level", CallConvs = [typeof(CallConvCdecl)])]
	public static int caps_get_level(CapsId caps, [Out] int* value) { try { *Need(value) = Get<SceneCaps>((ulong)caps).level; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_caps_get_max_texture", CallConvs = [typeof(CallConvCdecl)])]
	public static int caps_get_max_texture(CapsId caps, [Out] int* value) { try { *Need(value) = Get<SceneCaps>((ulong)caps).maxTexture; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_caps_get_ray_effects", CallConvs = [typeof(CallConvCdecl)])]
	public static int caps_get_ray_effects(CapsId caps) { try { return Get<SceneCaps>((ulong)caps).rayEffects ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_caps_get_texture_units", CallConvs = [typeof(CallConvCdecl)])]
	public static int caps_get_texture_units(CapsId caps, [Out] int* value) { try { *Need(value) = Get<SceneCaps>((ulong)caps).textureUnits; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_capsule_collider_get_hsx", CallConvs = [typeof(CallConvCdecl)])]
	public static int capsule_collider_get_hsx(CapsuleColliderId capsule_collider, [Out] double* value) { try { *Need(value) = Get<CapsuleCollider>((ulong)capsule_collider).Hsx; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_capsule_collider_get_hsy", CallConvs = [typeof(CallConvCdecl)])]
	public static int capsule_collider_get_hsy(CapsuleColliderId capsule_collider, [Out] double* value) { try { *Need(value) = Get<CapsuleCollider>((ulong)capsule_collider).Hsy; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_capsule_collider_get_hsz", CallConvs = [typeof(CallConvCdecl)])]
	public static int capsule_collider_get_hsz(CapsuleColliderId capsule_collider, [Out] double* value) { try { *Need(value) = Get<CapsuleCollider>((ulong)capsule_collider).Hsz; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_capsule_collider_get_r", CallConvs = [typeof(CallConvCdecl)])]
	public static int capsule_collider_get_r(CapsuleColliderId capsule_collider, [Out] double* value) { try { *Need(value) = Get<CapsuleCollider>((ulong)capsule_collider).R; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_capsule_collider_set_hsx", CallConvs = [typeof(CallConvCdecl)])]
	public static int capsule_collider_set_hsx(CapsuleColliderId capsule_collider, double value) { try { Get<CapsuleCollider>((ulong)capsule_collider).Hsx = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_capsule_collider_set_hsy", CallConvs = [typeof(CallConvCdecl)])]
	public static int capsule_collider_set_hsy(CapsuleColliderId capsule_collider, double value) { try { Get<CapsuleCollider>((ulong)capsule_collider).Hsy = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_capsule_collider_set_hsz", CallConvs = [typeof(CallConvCdecl)])]
	public static int capsule_collider_set_hsz(CapsuleColliderId capsule_collider, double value) { try { Get<CapsuleCollider>((ulong)capsule_collider).Hsz = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_capsule_collider_set_r", CallConvs = [typeof(CallConvCdecl)])]
	public static int capsule_collider_set_r(CapsuleColliderId capsule_collider, double value) { try { Get<CapsuleCollider>((ulong)capsule_collider).R = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_choice_add", CallConvs = [typeof(CallConvCdecl)])]
	public static int choice_add(ChoiceId choice, byte* option) { try { Get<Choice>((ulong)choice).Add(Text(option)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_choice_clear", CallConvs = [typeof(CallConvCdecl)])]
	public static int choice_clear(ChoiceId choice) { try { Get<Choice>((ulong)choice).Clear(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The chosen text.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_choice_get_chosen", CallConvs = [typeof(CallConvCdecl)])]
	public static int choice_get_chosen(ChoiceId choice, byte* buffer, int size) { try { return Copy(Get<Choice>((ulong)choice).Chosen, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_choice_get_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int choice_get_count(ChoiceId choice, [Out] int* value) { try { *Need(value) = Get<Choice>((ulong)choice).Count; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Number of the chosen text, from 0. -1 while there is none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_choice_get_index", CallConvs = [typeof(CallConvCdecl)])]
	public static int choice_get_index(ChoiceId choice, [Out] int* value) { try { *Need(value) = Get<Choice>((ulong)choice).Index; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Number of the chosen text, from 0. -1 while there is none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_choice_set_index", CallConvs = [typeof(CallConvCdecl)])]
	public static int choice_set_index(ChoiceId choice, int value) { try { Get<Choice>((ulong)choice).Index = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_collider_bound_radius", CallConvs = [typeof(CallConvCdecl)])]
	public static int collider_bound_radius(ColliderId collider, [Out] double* value) { try { *Need(value) = Get<Collider>((ulong)collider).BoundRadius(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_collider_collide_with", CallConvs = [typeof(CallConvCdecl)])]
	public static int collider_collide_with(ColliderId collider, byte* other_json) { try { return Get<Collider>((ulong)collider).CollideWith(Json(other_json)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_collider_get_cx", CallConvs = [typeof(CallConvCdecl)])]
	public static int collider_get_cx(ColliderId collider, [Out] double* value) { try { *Need(value) = Get<Collider>((ulong)collider).Cx; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_collider_get_cy", CallConvs = [typeof(CallConvCdecl)])]
	public static int collider_get_cy(ColliderId collider, [Out] double* value) { try { *Need(value) = Get<Collider>((ulong)collider).Cy; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_collider_get_cz", CallConvs = [typeof(CallConvCdecl)])]
	public static int collider_get_cz(ColliderId collider, [Out] double* value) { try { *Need(value) = Get<Collider>((ulong)collider).Cz; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_collider_hits_ray", CallConvs = [typeof(CallConvCdecl)])]
	public static int collider_hits_ray(ColliderId collider, RayId r) { try { return Get<Collider>((ulong)collider).HitsRay(Get<Ray>((ulong)r)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_collider_raycast", CallConvs = [typeof(CallConvCdecl)])]
	public static int collider_raycast(ColliderId collider, double ox, double oy, double oz, double dx, double dy, double dz, double maxDist, [Out] double* value) { try { *Need(value) = Get<Collider>((ulong)collider).Raycast(ox, oy, oz, dx, dy, dz, maxDist); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_collider_raycast_unit", CallConvs = [typeof(CallConvCdecl)])]
	public static int collider_raycast_unit(ColliderId collider, double ox, double oy, double oz, double dx, double dy, double dz, double maxDist, [Out] double* value) { try { *Need(value) = Get<Collider>((ulong)collider).RaycastUnit(ox, oy, oz, dx, dy, dz, maxDist); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_collider_set_center", CallConvs = [typeof(CallConvCdecl)])]
	public static int collider_set_center(ColliderId collider, double x, double y, double z) { try { Get<Collider>((ulong)collider).SetCenter(x, y, z); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_collider_set_cx", CallConvs = [typeof(CallConvCdecl)])]
	public static int collider_set_cx(ColliderId collider, double value) { try { Get<Collider>((ulong)collider).Cx = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_collider_set_cy", CallConvs = [typeof(CallConvCdecl)])]
	public static int collider_set_cy(ColliderId collider, double value) { try { Get<Collider>((ulong)collider).Cy = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_collider_set_cz", CallConvs = [typeof(CallConvCdecl)])]
	public static int collider_set_cz(ColliderId collider, double value) { try { Get<Collider>((ulong)collider).Cz = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_collider_set_tag", CallConvs = [typeof(CallConvCdecl)])]
	public static int collider_set_tag(ColliderId collider, byte* tag_json) { try { Get<Collider>((ulong)collider).SetTag(Json(tag_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_colliders_box", CallConvs = [typeof(CallConvCdecl)])]
	public static int colliders_box(EngineId engine, double cx, double cy, double cz, double hx, double hy, double hz, [Out] BoxColliderId* made) { try { *Need(made) = (BoxColliderId)Add(Of<Colliders>((ulong)engine).Box(cx, cy, cz, hx, hy, hz)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_colliders_capsule", CallConvs = [typeof(CallConvCdecl)])]
	public static int colliders_capsule(EngineId engine, double cx, double cy, double cz, double hsx, double hsy, double hsz, double r, [Out] CapsuleColliderId* made) { try { *Need(made) = (CapsuleColliderId)Add(Of<Colliders>((ulong)engine).Capsule(cx, cy, cz, hsx, hsy, hsz, r)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_colliders_capsule_y", CallConvs = [typeof(CallConvCdecl)])]
	public static int colliders_capsule_y(EngineId engine, double cx, double cy, double cz, double halfHeight, double r, [Out] CapsuleColliderId* made) { try { *Need(made) = (CapsuleColliderId)Add(Of<Colliders>((ulong)engine).CapsuleY(cx, cy, cz, halfHeight, r)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_colliders_ray", CallConvs = [typeof(CallConvCdecl)])]
	public static int colliders_ray(EngineId engine, double ox, double oy, double oz, double dx, double dy, double dz, double len, [Out] RayId* made) { try { *Need(made) = (RayId)Add(Of<Colliders>((ulong)engine).Ray(ox, oy, oz, dx, dy, dz, len)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_colliders_sphere", CallConvs = [typeof(CallConvCdecl)])]
	public static int colliders_sphere(EngineId engine, double cx, double cy, double cz, double r, [Out] SphereColliderId* made) { try { *Need(made) = (SphereColliderId)Add(Of<Colliders>((ulong)engine).Sphere(cx, cy, cz, r)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Several values, all or none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_decal_set", CallConvs = [typeof(CallConvCdecl)])]
	public static int decal_set(DecalId decal, byte* values_json) { try { Get<Decal>((ulong)decal).Set(Json(values_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>One value. none: back to the default.</summary>
	[VariantOf("opdk_decal_set")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_decal_set_key_value", CallConvs = [typeof(CallConvCdecl)])]
	public static int decal_set_key_value(DecalId decal, byte* key, byte* value_json) { try { Get<Decal>((ulong)decal).Set(Text(key), Json(value_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Sends the keys to this element. In a window only while it is open.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_focus", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_focus(ElementId element) { try { Get<Element>((ulong)element).Focus(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>It and all panels around it are enabled.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_get_active", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_get_active(ElementId element) { try { return Get<Element>((ulong)element).Active ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>true in the frame in which the player changed its value.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_get_changed", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_get_changed(ElementId element) { try { return Get<Element>((ulong)element).Changed ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>true in the frame in which it was chosen by mouse, key or gamepad.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_get_clicked", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_get_clicked(ElementId element) { try { return Get<Element>((ulong)element).Clicked ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>false: shown weaker and can&apos;t be used.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_get_enabled", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_get_enabled(ElementId element) { try { return Get<Element>((ulong)element).Enabled ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The keys go to this element.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_get_focused", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_get_focused(ElementId element) { try { return Get<Element>((ulong)element).Focused ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>0 to 1: how far it is lit up by mouse or keys.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_get_glow", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_get_glow(ElementId element, [Out] float* value) { try { *Need(value) = Get<Element>((ulong)element).Glow; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>0: the height of a row.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_get_height", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_get_height(ElementId element, [Out] float* value) { try { *Need(value) = Get<Element>((ulong)element).Height; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The mouse is on it.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_get_hovered", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_get_hovered(ElementId element) { try { return Get<Element>((ulong)element).Hovered ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>label, button, toggle ...: the name its style values have.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_get_kind", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_get_kind(ElementId element, byte* buffer, int size) { try { return Copy(Get<Element>((ulong)element).Kind, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>For the game, not shown.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_get_name", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_get_name(ElementId element, byte* buffer, int size) { try { return Copy(Get<Element>((ulong)element).Name, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_get_text", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_get_text(ElementId element, byte* buffer, int size) { try { return Copy(Get<Element>((ulong)element).Text, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_get_visible", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_get_visible(ElementId element) { try { return Get<Element>((ulong)element).Visible ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>0: as wide as its content, or as its panel in a column.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_get_width", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_get_width(ElementId element, [Out] float* value) { try { *Need(value) = Get<Element>((ulong)element).Width; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_get_x", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_get_x(ElementId element, [Out] float* value) { try { *Need(value) = Get<Element>((ulong)element).X; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_get_y", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_get_y(ElementId element, [Out] float* value) { try { *Need(value) = Get<Element>((ulong)element).Y; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Takes it out of its panel for good.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_remove", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_remove(ElementId element) { try { Get<Element>((ulong)element).Remove(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>false: shown weaker and can&apos;t be used.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_set_enabled", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_set_enabled(ElementId element, int value) { try { Get<Element>((ulong)element).Enabled = value != 0; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>0: the height of a row.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_set_height", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_set_height(ElementId element, float value) { try { Get<Element>((ulong)element).Height = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>For the game, not shown.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_set_name", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_set_name(ElementId element, byte* value) { try { Get<Element>((ulong)element).Name = Text(value); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>A style value of this element alone, such as &quot;fill&quot;, &quot;#AA3344&quot;.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_set_style", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_set_style(ElementId element, byte* name, byte* value) { try { Get<Element>((ulong)element).SetStyle(Text(name), Text(value)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_set_text", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_set_text(ElementId element, byte* value) { try { Get<Element>((ulong)element).Text = Text(value); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_set_visible", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_set_visible(ElementId element, int value) { try { Get<Element>((ulong)element).Visible = value != 0; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>0: as wide as its content, or as its panel in a column.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_set_width", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_set_width(ElementId element, float value) { try { Get<Element>((ulong)element).Width = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_set_x", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_set_x(ElementId element, float value) { try { Get<Element>((ulong)element).X = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_set_y", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_set_y(ElementId element, float value) { try { Get<Element>((ulong)element).Y = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>A number of its style.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_size", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_size(ElementId element, byte* name, [Out] float* value) { try { *Need(value) = Get<Element>((ulong)element).Size(Text(name)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>A text of its style.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_element_word", CallConvs = [typeof(CallConvCdecl)])]
	public static int element_word(ElementId element, byte* name, byte* buffer, int size) { try { return Copy(Get<Element>((ulong)element).Word(Text(name)), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Removes the live particles.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_emitter_clear", CallConvs = [typeof(CallConvCdecl)])]
	public static int emitter_clear(EmitterId emitter) { try { Get<Emitter>((ulong)emitter).Clear(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Particles at once, times the share.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_emitter_emit", CallConvs = [typeof(CallConvCdecl)])]
	public static int emitter_emit(EmitterId emitter, int count) { try { Get<Emitter>((ulong)emitter).Emit(count); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Live particles.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_emitter_get_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int emitter_get_count(EmitterId emitter, [Out] int* value) { try { *Need(value) = Get<Emitter>((ulong)emitter).Count; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Whether more particles will come.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_emitter_get_running", CallConvs = [typeof(CallConvCdecl)])]
	public static int emitter_get_running(EmitterId emitter) { try { return Get<Emitter>((ulong)emitter).Running ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The place, without a table.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_emitter_move_to", CallConvs = [typeof(CallConvCdecl)])]
	public static int emitter_move_to(EmitterId emitter, double x, double y, double z) { try { Get<Emitter>((ulong)emitter).MoveTo(x, y, z); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Several values, all or none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_emitter_set", CallConvs = [typeof(CallConvCdecl)])]
	public static int emitter_set(EmitterId emitter, byte* values_json) { try { Get<Emitter>((ulong)emitter).Set(Json(values_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>One value. none: back to the default.</summary>
	[VariantOf("opdk_emitter_set")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_emitter_set_key_value", CallConvs = [typeof(CallConvCdecl)])]
	public static int emitter_set_key_value(EmitterId emitter, byte* key, byte* value_json) { try { Get<Emitter>((ulong)emitter).Set(Text(key), Json(value_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>From the beginning: clock, bursts, prewarm. Live particles stay.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_emitter_start", CallConvs = [typeof(CallConvCdecl)])]
	public static int emitter_start(EmitterId emitter) { try { Get<Emitter>((ulong)emitter).Start(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>No new particles. The live ones go on.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_emitter_stop", CallConvs = [typeof(CallConvCdecl)])]
	public static int emitter_stop(EmitterId emitter) { try { Get<Emitter>((ulong)emitter).Stop(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Moves on by dt seconds, at most one.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_emitter_update", CallConvs = [typeof(CallConvCdecl)])]
	public static int emitter_update(EmitterId emitter, double dt) { try { Get<Emitter>((ulong)emitter).Update(dt); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The centre.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_fog_move_to", CallConvs = [typeof(CallConvCdecl)])]
	public static int fog_move_to(FogId fog, double x, double y, double z) { try { Get<FogVolume>((ulong)fog).MoveTo(x, y, z); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Several values, all or none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_fog_set", CallConvs = [typeof(CallConvCdecl)])]
	public static int fog_set(FogId fog, byte* values_json) { try { Get<FogVolume>((ulong)fog).Set(Json(values_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>One value. none: back to the default.</summary>
	[VariantOf("opdk_fog_set")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_fog_set_key_value", CallConvs = [typeof(CallConvCdecl)])]
	public static int fog_set_key_value(FogId fog, byte* key, byte* value_json) { try { Get<FogVolume>((ulong)fog).Set(Text(key), Json(value_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_graph_add_edge", CallConvs = [typeof(CallConvCdecl)])]
	public static int graph_add_edge(GraphId graph, int a, int b, double w, double px, double py, double pz) { try { Get<NavGraph>((ulong)graph).AddEdge(a, b, w, px, py, pz); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_graph_add_node", CallConvs = [typeof(CallConvCdecl)])]
	public static int graph_add_node(GraphId graph, double x, double y, double z, [Out] int* value) { try { *Need(value) = Get<NavGraph>((ulong)graph).AddNode(x, y, z); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_graph_clear", CallConvs = [typeof(CallConvCdecl)])]
	public static int graph_clear(GraphId graph) { try { Get<NavGraph>((ulong)graph).Clear(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_graph_find_path", CallConvs = [typeof(CallConvCdecl)])]
	public static int graph_find_path(GraphId graph, int start, int goal, double goalX, double goalY, double goalZ, [Out] PathId* made) { try { *Need(made) = (PathId)Add(Get<NavGraph>((ulong)graph).FindPath(start, goal, goalX, goalY, goalZ), (ulong)graph); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_graph_link", CallConvs = [typeof(CallConvCdecl)])]
	public static int graph_link(GraphId graph, int a, int b, double w, double px, double py, double pz) { try { Get<NavGraph>((ulong)graph).Link(a, b, w, px, py, pz); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_graph_nearest_node", CallConvs = [typeof(CallConvCdecl)])]
	public static int graph_nearest_node(GraphId graph, double x, double y, double z, [Out] int* value) { try { *Need(value) = Get<NavGraph>((ulong)graph).NearestNode(x, y, z); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_graph_node_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int graph_node_count(GraphId graph, [Out] int* value) { try { *Need(value) = Get<NavGraph>((ulong)graph).NodeCount(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_heightfield_at", CallConvs = [typeof(CallConvCdecl)])]
	public static int heightfield_at(HeightfieldId heightfield, int ix, int iz, [Out] double* value) { try { *Need(value) = Get<Heightfield>((ulong)heightfield).At(ix, iz); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_heightfield_h", CallConvs = [typeof(CallConvCdecl)])]
	public static int heightfield_h(HeightfieldId heightfield, [Out] int* value) { try { *Need(value) = Get<Heightfield>((ulong)heightfield).H(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Deterministically drop the sample buffer (map unload) — a 401² field is ~320 KB of ushorts that would otherwise wait on two GC generations across the NLua boundary. At/Sample return 0 afterwards.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_heightfield_release", CallConvs = [typeof(CallConvCdecl)])]
	public static int heightfield_release(HeightfieldId heightfield) { try { Get<Heightfield>((ulong)heightfield).Release(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_heightfield_sample", CallConvs = [typeof(CallConvCdecl)])]
	public static int heightfield_sample(HeightfieldId heightfield, double fx, double fz, [Out] double* value) { try { *Need(value) = Get<Heightfield>((ulong)heightfield).Sample(fx, fz); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_heightfield_w", CallConvs = [typeof(CallConvCdecl)])]
	public static int heightfield_w(HeightfieldId heightfield, [Out] int* value) { try { *Need(value) = Get<Heightfield>((ulong)heightfield).W(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Bulk terrain emission — the WHOLE heightfield mesh + physics + grass in ONE call.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_heightmaps_build_terrain", CallConvs = [typeof(CallConvCdecl)])]
	public static int heightmaps_build_terrain(EngineId engine, SceneId scene, int floorObj, WorldId phys, HeightfieldId hf, SplatmapId splat, int w, int h, double minY, double maxY, double cellSize, int tex1, int tex2, int tex3, int tex4, double grassDensity, double grassClump, [Out] int* value) { try { *Need(value) = Of<Heightmaps>((ulong)engine).BuildTerrain(Get<Scene3D>((ulong)scene), floorObj, Get<PhysicsWorld>((ulong)phys), Get<Heightfield>((ulong)hf), Get<Splatmap>((ulong)splat), w, h, minY, maxY, cellSize, tex1, tex2, tex3, tex4, grassDensity, grassClump); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Load a raw little-endian uint16 row-major heightfield (w×h samples). Returns an empty (flat zero) field on any error so a broken map renders flat instead of crashing the stage.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_heightmaps_load", CallConvs = [typeof(CallConvCdecl)])]
	public static int heightmaps_load(EngineId engine, byte* relPath, int w, int h, [Out] HeightfieldId* made) { try { *Need(made) = (HeightfieldId)Add(Of<Heightmaps>((ulong)engine).Load(Text(relPath), w, h)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Load a splat image (RGBA PNG) as per-texel DOMINANT layer indices: R→1, G→2, B→3, A→4 (terrain.lua&apos;s layer order). Returns a flat all-layer-1 map on any error.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_heightmaps_load_splat", CallConvs = [typeof(CallConvCdecl)])]
	public static int heightmaps_load_splat(EngineId engine, byte* relPath, [Out] SplatmapId* made) { try { *Need(made) = (SplatmapId)Add(Of<Heightmaps>((ulong)engine).LoadSplat(Text(relPath))); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_image_get_picture", CallConvs = [typeof(CallConvCdecl)])]
	public static int image_get_picture(ImageId image, [Out] PictureId* made) { try { *Need(made) = (PictureId)Add(Get<Image>((ulong)image).Picture, (ulong)image); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_image_set_picture", CallConvs = [typeof(CallConvCdecl)])]
	public static int image_set_picture(ImageId image, PictureId value) { try { Get<Image>((ulong)image).Picture = GetOrNull<Texture>((ulong)value)!; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Material of the quad.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_impostor_get_material", CallConvs = [typeof(CallConvCdecl)])]
	public static int impostor_get_material(ImpostorId impostor, [Out] MaterialId* made) { try { *Need(made) = (MaterialId)Add(Get<Impostor>((ulong)impostor).material, (ulong)impostor); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The pictures are there.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_impostor_get_ready", CallConvs = [typeof(CallConvCdecl)])]
	public static int impostor_get_ready(ImpostorId impostor) { try { return Get<Impostor>((ulong)impostor).ready ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Side of the atlas in pixels.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_impostor_get_size", CallConvs = [typeof(CallConvCdecl)])]
	public static int impostor_get_size(ImpostorId impostor, [Out] int* value) { try { *Need(value) = Get<Impostor>((ulong)impostor).size; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Views per side of the atlas.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_impostor_get_views", CallConvs = [typeof(CallConvCdecl)])]
	public static int impostor_get_views(ImpostorId impostor, [Out] int* value) { try { *Need(value) = Get<Impostor>((ulong)impostor).views; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Draws the pictures again, after a change of the mesh or its material.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_impostor_redraw", CallConvs = [typeof(CallConvCdecl)])]
	public static int impostor_redraw(ImpostorId impostor) { try { Get<Impostor>((ulong)impostor).Redraw(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>left, center or right.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_label_get_side", CallConvs = [typeof(CallConvCdecl)])]
	public static int label_get_side(LabelId label, byte* buffer, int size) { try { return Copy(Get<Label>((ulong)label).Side, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>left, center or right.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_label_set_side", CallConvs = [typeof(CallConvCdecl)])]
	public static int label_set_side(LabelId label, byte* value) { try { Get<Label>((ulong)label).Side = Text(value); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Several values, all or none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_light_set", CallConvs = [typeof(CallConvCdecl)])]
	public static int light_set(LightId light, byte* values_json) { try { Get<Light>((ulong)light).Set(Json(values_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>One value. none: back to the default.</summary>
	[VariantOf("opdk_light_set")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_light_set_key_value", CallConvs = [typeof(CallConvCdecl)])]
	public static int light_set_key_value(LightId light, byte* key, byte* value_json) { try { Get<Light>((ulong)light).Set(Text(key), Json(value_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_list_add", CallConvs = [typeof(CallConvCdecl)])]
	public static int list_add(ListId list, byte* row) { try { Get<ListBox>((ulong)list).Add(Text(row)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_list_clear", CallConvs = [typeof(CallConvCdecl)])]
	public static int list_clear(ListId list) { try { Get<ListBox>((ulong)list).Clear(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_list_get_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int list_get_count(ListId list, [Out] int* value) { try { *Need(value) = Get<ListBox>((ulong)list).Count; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Number of the marked row from 0, -1 for none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_list_get_index", CallConvs = [typeof(CallConvCdecl)])]
	public static int list_get_index(ListId list, [Out] int* value) { try { *Need(value) = Get<ListBox>((ulong)list).Index; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_list_remove_row", CallConvs = [typeof(CallConvCdecl)])]
	public static int list_remove_row(ListId list, int index) { try { Get<ListBox>((ulong)list).RemoveRow(index); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_list_row", CallConvs = [typeof(CallConvCdecl)])]
	public static int list_row(ListId list, int index, byte* buffer, int size) { try { return Copy(Get<ListBox>((ulong)list).Row(index), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Number of the marked row from 0, -1 for none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_list_set_index", CallConvs = [typeof(CallConvCdecl)])]
	public static int list_set_index(ListId list, int value) { try { Get<ListBox>((ulong)list).Index = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_list_set_row", CallConvs = [typeof(CallConvCdecl)])]
	public static int list_set_row(ListId list, int index, byte* text) { try { Get<ListBox>((ulong)list).SetRow(index, Text(text)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The value now. A colour gives three numbers, a map its texture id, none = none.</summary>
	[JsonText]
	[UnmanagedCallersOnly(EntryPoint = "opdk_material_get", CallConvs = [typeof(CallConvCdecl)])]
	public static int material_get(MaterialId material, byte* key, byte* buffer, int size) { try { return Copy(ToJson(Get<Material>((ulong)material).Get(Text(key))), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Several values, all or none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_material_set", CallConvs = [typeof(CallConvCdecl)])]
	public static int material_set(MaterialId material, byte* values_json) { try { Get<Material>((ulong)material).Set(Json(values_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>GLSL for &quot;position&quot;, &quot;surface&quot;, &quot;light&quot;, &quot;output&quot; or &quot;globals&quot;. &quot;&quot; removes it.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_material_set_code", CallConvs = [typeof(CallConvCdecl)])]
	public static int material_set_code(MaterialId material, byte* slot, byte* glsl) { try { Get<Material>((ulong)material).SetCode(Text(slot), TextOrNull(glsl)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>One value, live. none: back to the default. Also a name of params or textures.</summary>
	[VariantOf("opdk_material_set")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_material_set_key_value", CallConvs = [typeof(CallConvCdecl)])]
	public static int material_set_key_value(MaterialId material, byte* key, byte* value_json) { try { Get<Material>((ulong)material).Set(Text(key), Json(value_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Add the triangles, placed as a model, to a collider.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_mesh_build_collider", CallConvs = [typeof(CallConvCdecl)])]
	public static int mesh_build_collider(MeshId mesh, MeshColliderId mc, double x, double y, double z, double yawDeg, double scale) { try { Get<SceneMesh>((ulong)mesh).BuildCollider(Get<MeshCollider>((ulong)mc), x, y, z, yawDeg, scale); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_mesh_collider_add_quad", CallConvs = [typeof(CallConvCdecl)])]
	public static int mesh_collider_add_quad(MeshColliderId mesh_collider, double ax, double ay, double az, double bx, double by, double bz, double cx, double cy, double cz, double dx, double dy, double dz) { try { Get<MeshCollider>((ulong)mesh_collider).AddQuad(ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_mesh_collider_add_to_world", CallConvs = [typeof(CallConvCdecl)])]
	public static int mesh_collider_add_to_world(MeshColliderId mesh_collider, WorldId w) { try { Get<MeshCollider>((ulong)mesh_collider).AddToWorld(Get<PhysicsWorld>((ulong)w)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_mesh_collider_add_tri", CallConvs = [typeof(CallConvCdecl)])]
	public static int mesh_collider_add_tri(MeshColliderId mesh_collider, double ax, double ay, double az, double bx, double by, double bz, double cx, double cy, double cz) { try { Get<MeshCollider>((ulong)mesh_collider).AddTri(ax, ay, az, bx, by, bz, cx, cy, cz); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_mesh_collider_clear", CallConvs = [typeof(CallConvCdecl)])]
	public static int mesh_collider_clear(MeshColliderId mesh_collider) { try { Get<MeshCollider>((ulong)mesh_collider).Clear(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_mesh_collider_tri_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int mesh_collider_tri_count(MeshColliderId mesh_collider, [Out] int* value) { try { *Need(value) = Get<MeshCollider>((ulong)mesh_collider).TriCount(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>minX, minY, minZ, maxX, maxY, maxZ; zeros before the mesh is complete.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_mesh_get_bounds", CallConvs = [typeof(CallConvCdecl)])]
	public static int mesh_get_bounds(MeshId mesh, [Out] double* values6) { try { var result_ = Get<SceneMesh>((ulong)mesh).GetBounds(); Need(values6); values6[0] = result_.Item1; values6[1] = result_.Item2; values6[2] = result_.Item3; values6[3] = result_.Item4; values6[4] = result_.Item5; values6[5] = result_.Item6; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_mesh_get_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int mesh_get_count(MeshId mesh, [Out] int* value) { try { *Need(value) = Get<SceneMesh>((ulong)mesh).count; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_mesh_get_triangles", CallConvs = [typeof(CallConvCdecl)])]
	public static int mesh_get_triangles(MeshId mesh, [Out] int* value) { try { *Need(value) = Get<SceneMesh>((ulong)mesh).triangles; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Little-endian 32-bit indices, three per triangle, counted from 0.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_mesh_set_indices", CallConvs = [typeof(CallConvCdecl)])]
	public static int mesh_set_indices(MeshId mesh, byte* bytes, int bytes_size) { try { Get<SceneMesh>((ulong)mesh).SetIndices(Bytes(bytes, bytes_size)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Little-endian vertices for the whole mesh.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_mesh_set_vertices", CallConvs = [typeof(CallConvCdecl)])]
	public static int mesh_set_vertices(MeshId mesh, byte* bytes, int bytes_size) { try { Get<SceneMesh>((ulong)mesh).SetVertices(Bytes(bytes, bytes_size)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Little-endian vertices from vertex from on, counted from 0.</summary>
	[VariantOf("opdk_mesh_set_vertices")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_mesh_set_vertices_from", CallConvs = [typeof(CallConvCdecl)])]
	public static int mesh_set_vertices_from(MeshId mesh, byte* bytes, int bytes_size, double from) { try { Get<SceneMesh>((ulong)mesh).SetVertices(Bytes(bytes, bytes_size), from); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Number of animations (0 for a static model).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_anim_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_anim_count(ModelId model, [Out] int* value) { try { *Need(value) = Get<IModel>((ulong)model).AnimCount(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Name of animation i (empty if none).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_anim_name", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_anim_name(ModelId model, int i, byte* buffer, int size) { try { return Copy(Get<IModel>((ulong)model).AnimName(i), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Bake the bind-pose triangles, placed at the given world transform, into a MeshCollider (feed it to PhysicsWorld:AddMesh between BeginStatic/EndStatic).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_build_collider", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_build_collider(ModelId model, MeshColliderId mc, double x, double y, double z, double yawDeg, double scale) { try { Get<GltfModel>((ulong)model).BuildCollider(Get<MeshCollider>((ulong)mc), x, y, z, yawDeg, scale); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Drop ALL part→object routing.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_clear_part_objects", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_clear_part_objects(ModelId model) { try { Get<GltfModel>((ulong)model).ClearPartObjects(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Duration in seconds of animation i (0 if none).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_duration", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_duration(ModelId model, int i, [Out] double* value) { try { *Need(value) = Get<IModel>((ulong)model).Duration(i); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Model-space bind-pose AABB (for auto box colliders / placement bounds).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_get_bounds", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_get_bounds(ModelId model, [Out] double* values6) { try { var result_ = Get<GltfModel>((ulong)model).GetBounds(); Need(values6); values6[0] = result_.Item1; values6[1] = result_.Item2; values6[2] = result_.Item3; values6[3] = result_.Item4; values6[4] = result_.Item5; values6[5] = result_.Item6; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Whether smooth shading is on (see System).</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_get_smooth_shading", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_get_smooth_shading(ModelId model) { try { return Get<GltfModel>((ulong)model).GetSmoothShading() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Number of skin joints (0 without a skin).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_joint_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_joint_count(ModelId model, [Out] int* value) { try { *Need(value) = Get<GltfModel>((ulong)model).JointCount(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Matrix of joint j in model space at a clip and time (-1: at rest), 16 numbers row by row as for ObjSetTransform16.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_joint_matrix", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_joint_matrix(ModelId model, int anim, double time, int j, [Out] double* values16) { try { var result_ = Get<GltfModel>((ulong)model).JointMatrix(anim, time, j); Need(values16); values16[0] = result_.Item1; values16[1] = result_.Item2; values16[2] = result_.Item3; values16[3] = result_.Item4; values16[4] = result_.Item5; values16[5] = result_.Item6; values16[6] = result_.Item7; values16[7] = result_.Item8; values16[8] = result_.Item9; values16[9] = result_.Item10; values16[10] = result_.Item11; values16[11] = result_.Item12; values16[12] = result_.Item13; values16[13] = result_.Item14; values16[14] = result_.Item15; values16[15] = result_.Item16; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The glTF node name of joint j (0-based), or &quot;&quot;.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_joint_name", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_joint_name(ModelId model, int j, byte* buffer, int size) { try { return Copy(Get<GltfModel>((ulong)model).JointName(j), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The joint that is joint j&apos;s nearest joint ancestor, or -1.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_joint_parent", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_joint_parent(ModelId model, int j, [Out] int* value) { try { *Need(value) = Get<GltfModel>((ulong)model).JointParent(j); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Where joint j is in model space (scale 1) at animation anim and time (-1: the bind pose).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_joint_position", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_joint_position(ModelId model, int anim, double time, int j, [Out] double* values3) { try { var result_ = Get<GltfModel>((ulong)model).JointPosition(anim, time, j); Need(values3); values3[0] = result_.Item1; values3[1] = result_.Item2; values3[2] = result_.Item3; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_b", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_b(ModelLightId model_light, [Out] double* value) { try { *Need(value) = Get<ModelLight>((ulong)model_light).b; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_dx", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_dx(ModelLightId model_light, [Out] double* value) { try { *Need(value) = Get<ModelLight>((ulong)model_light).dx; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_dy", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_dy(ModelLightId model_light, [Out] double* value) { try { *Need(value) = Get<ModelLight>((ulong)model_light).dy; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_dz", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_dz(ModelLightId model_light, [Out] double* value) { try { *Need(value) = Get<ModelLight>((ulong)model_light).dz; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_g", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_g(ModelLightId model_light, [Out] double* value) { try { *Need(value) = Get<ModelLight>((ulong)model_light).g; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_inner", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_inner(ModelLightId model_light, [Out] double* value) { try { *Need(value) = Get<ModelLight>((ulong)model_light).inner; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_intensity", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_intensity(ModelLightId model_light, [Out] double* value) { try { *Need(value) = Get<ModelLight>((ulong)model_light).intensity; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_name", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_name(ModelLightId model_light, byte* buffer, int size) { try { return Copy(Get<ModelLight>((ulong)model_light).name, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_node", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_node(ModelLightId model_light, [Out] int* value) { try { *Need(value) = Get<ModelLight>((ulong)model_light).node; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_outer", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_outer(ModelLightId model_light, [Out] double* value) { try { *Need(value) = Get<ModelLight>((ulong)model_light).outer; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_r", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_r(ModelLightId model_light, [Out] double* value) { try { *Need(value) = Get<ModelLight>((ulong)model_light).r; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_range", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_range(ModelLightId model_light, [Out] double* value) { try { *Need(value) = Get<ModelLight>((ulong)model_light).range; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_type", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_type(ModelLightId model_light, byte* buffer, int size) { try { return Copy(Get<ModelLight>((ulong)model_light).type, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_x", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_x(ModelLightId model_light, [Out] double* value) { try { *Need(value) = Get<ModelLight>((ulong)model_light).x; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_y", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_y(ModelLightId model_light, [Out] double* value) { try { *Need(value) = Get<ModelLight>((ulong)model_light).y; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_light_get_z", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_light_get_z(ModelLightId model_light, [Out] double* value) { try { *Need(value) = Get<ModelLight>((ulong)model_light).z; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_count(ModelId model, [Out] int* value) { try { *Need(value) = Get<GltfModel>((ulong)model).MaterialCount(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>glTF emissiveFactor of a material (0,0,0 when none) — lets stages auto-mark glowing parts.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_emissive", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_emissive(ModelId model, int mat, [Out] double* values3) { try { var result_ = Get<GltfModel>((ulong)model).MaterialEmissive(mat); Need(values3); values3[0] = result_.Item1; values3[1] = result_.Item2; values3[2] = result_.Item3; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_a", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_a(ModelMaterialId model_material, [Out] double* value) { try { *Need(value) = Get<ModelMaterial>((ulong)model_material).a; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_alpha", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_alpha(ModelMaterialId model_material, byte* buffer, int size) { try { return Copy(Get<ModelMaterial>((ulong)model_material).alpha, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_b", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_b(ModelMaterialId model_material, [Out] double* value) { try { *Need(value) = Get<ModelMaterial>((ulong)model_material).b; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_base_map", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_base_map(ModelMaterialId model_material) { try { return Get<ModelMaterial>((ulong)model_material).baseMap ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_cutoff", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_cutoff(ModelMaterialId model_material, [Out] double* value) { try { *Need(value) = Get<ModelMaterial>((ulong)model_material).cutoff; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_double_sided", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_double_sided(ModelMaterialId model_material) { try { return Get<ModelMaterial>((ulong)model_material).doubleSided ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_emissive_b", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_emissive_b(ModelMaterialId model_material, [Out] double* value) { try { *Need(value) = Get<ModelMaterial>((ulong)model_material).emissiveB; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_emissive_g", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_emissive_g(ModelMaterialId model_material, [Out] double* value) { try { *Need(value) = Get<ModelMaterial>((ulong)model_material).emissiveG; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_emissive_map", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_emissive_map(ModelMaterialId model_material) { try { return Get<ModelMaterial>((ulong)model_material).emissiveMap ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_emissive_r", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_emissive_r(ModelMaterialId model_material, [Out] double* value) { try { *Need(value) = Get<ModelMaterial>((ulong)model_material).emissiveR; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_emissive_strength", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_emissive_strength(ModelMaterialId model_material, [Out] double* value) { try { *Need(value) = Get<ModelMaterial>((ulong)model_material).emissiveStrength; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_g", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_g(ModelMaterialId model_material, [Out] double* value) { try { *Need(value) = Get<ModelMaterial>((ulong)model_material).g; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_metal", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_metal(ModelMaterialId model_material, [Out] double* value) { try { *Need(value) = Get<ModelMaterial>((ulong)model_material).metal; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_name", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_name(ModelMaterialId model_material, byte* buffer, int size) { try { return Copy(Get<ModelMaterial>((ulong)model_material).name, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_normal_map", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_normal_map(ModelMaterialId model_material) { try { return Get<ModelMaterial>((ulong)model_material).normalMap ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_occlusion_map", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_occlusion_map(ModelMaterialId model_material) { try { return Get<ModelMaterial>((ulong)model_material).occlusionMap ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_orm_map", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_orm_map(ModelMaterialId model_material) { try { return Get<ModelMaterial>((ulong)model_material).ormMap ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_r", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_r(ModelMaterialId model_material, [Out] double* value) { try { *Need(value) = Get<ModelMaterial>((ulong)model_material).r; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_rough", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_rough(ModelMaterialId model_material, [Out] double* value) { try { *Need(value) = Get<ModelMaterial>((ulong)model_material).rough; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_get_unlit", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_get_unlit(ModelMaterialId model_material) { try { return Get<ModelMaterial>((ulong)model_material).unlit ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>A material as the file has it, null when out of range.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_info", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_info(ModelId model, int mat, [Out] ModelMaterialId* made) { try { *Need(made) = (ModelMaterialId)Add(Get<GltfModel>((ulong)model).MaterialInfo(mat), (ulong)model); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_material_name", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_material_name(ModelId model, int mat, byte* buffer, int size) { try { return Copy(Get<GltfModel>((ulong)model).MaterialName(mat), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Number of morph targets with different names.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_morph_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_morph_count(ModelId model, [Out] int* value) { try { *Need(value) = Get<GltfModel>((ulong)model).MorphCount(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Name of a morph target, &quot;morph&quot; and its number when the file has none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_morph_name", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_morph_name(ModelId model, int i, byte* buffer, int size) { try { return Copy(Get<GltfModel>((ulong)model).MorphName(i), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_part_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_part_count(ModelId model, [Out] int* value) { try { *Need(value) = Get<GltfModel>((ulong)model).PartCount(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_part_material", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_part_material(ModelId model, int part, [Out] int* value) { try { *Need(value) = Get<GltfModel>((ulong)model).PartMaterial(part); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Pose the model at animation anim/time (static models ignore these): its triangles go into scene object objId in model space, rebuilt only when the pose changed since that object&apos;s last Pose, and the object&apos;s transform places them (translation, Y-rotation in degrees, uniform scale).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_pose", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_pose(ModelId model, SceneId scene, int objId, int anim, double time, double x, double y, double z, double yawDeg, double scale) { try { Get<IModel>((ulong)model).Pose(Get<Scene3D>((ulong)scene), objId, anim, time, x, y, z, yawDeg, scale); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Pose the model from where its joints are (ragdolls): pts holds 3 numbers per joint (x, y, z in model space, joint order, 1-based), and the pose at anim/time is the rest it bends from.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_pose_joints", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_pose_joints(ModelId model, SceneId scene, int objId, int anim, double time, byte* pts_json, double x, double y, double z, double yawDeg, double scale) { try { Get<GltfModel>((ulong)model).PoseJoints(Get<Scene3D>((ulong)scene), objId, anim, time, Json(pts_json), x, y, z, yawDeg, scale); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Register the model&apos;s materials/textures into a scene (call once per scene).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_register", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_register(ModelId model, SceneId scene) { try { Get<IModel>((ulong)model).Register(Get<Scene3D>((ulong)scene)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Route a part&apos;s triangles into their own scene object on Pose (so the stage can set transparency/emissive/mirror flags on just that part). objId -1 clears the routing.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_set_part_object", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_set_part_object(ModelId model, int part, int objId) { try { Get<GltfModel>((ulong)model).SetPartObject(part, objId); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Shade the posed triangles as if the model were turned by its yaw rounded to deg degrees; the placement keeps the exact yaw.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_set_shade_yaw_step", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_set_shade_yaw_step(ModelId model, double deg) { try { Get<GltfModel>((ulong)model).SetShadeYawStep(deg); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Shade this model smoothly from its glTF vertex normals (NORMAL) instead of one flat shade per triangle; primitives without normals stay flat.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_set_smooth_shading", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_set_smooth_shading(ModelId model, int on) { try { Get<GltfModel>((ulong)model).SetSmoothShading(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Free this model&apos;s scene textures; delete its objects first. Register restores them.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_unregister", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_unregister(ModelId model, SceneId scene) { try { Get<GltfModel>((ulong)model).Unregister(Get<Scene3D>((ulong)scene)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>What the file holds and the loader drops, one kind per line; &quot;&quot; when nothing.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_model_warnings", CallConvs = [typeof(CallConvCdecl)])]
	public static int model_warnings(ModelId model, byte* buffer, int size) { try { return Copy(Get<IModel>((ulong)model).Warnings(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Plays the clips of a glTF model for one character; none for another kind of model, LastError says why.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_models_create_animator", CallConvs = [typeof(CallConvCdecl)])]
	public static int models_create_animator(EngineId engine, ModelId model, [Out] AnimatorId* made) { try { *Need(made) = (AnimatorId)Add(Of<Models>((ulong)engine).CreateAnimator(GetOrNull<IModel>((ulong)model))); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Drop a glTF file from the cache; delete its objects and Unregister first.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_models_evict", CallConvs = [typeof(CallConvCdecl)])]
	public static int models_evict(EngineId engine, byte* relPath) { try { Of<Models>((ulong)engine).Evict(Text(relPath)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Drop only what was loaded with these options.</summary>
	[VariantOf("opdk_models_evict")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_models_evict_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int models_evict_options(EngineId engine, byte* relPath, byte* options_json) { try { Of<Models>((ulong)engine).Evict(Text(relPath), Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_models_is_ready", CallConvs = [typeof(CallConvCdecl)])]
	public static int models_is_ready(EngineId engine, byte* relPath) { try { return Of<Models>((ulong)engine).IsReady(Text(relPath)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[VariantOf("opdk_models_is_ready")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_models_is_ready_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int models_is_ready_options(EngineId engine, byte* relPath, byte* options_json) { try { return Of<Models>((ulong)engine).IsReady(Text(relPath), Json(options_json)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Why the last Load gave none, &quot;&quot; when it gave a model.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_models_last_error", CallConvs = [typeof(CallConvCdecl)])]
	public static int models_last_error(EngineId engine, byte* buffer, int size) { try { return Copy(Of<Models>((ulong)engine).LastError(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Process memory as &quot;key=megabytes&quot; pairs, without a scene.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_models_memory_report", CallConvs = [typeof(CallConvCdecl)])]
	public static int models_memory_report(EngineId engine, byte* buffer, int size) { try { return Copy(Of<Models>((ulong)engine).MemoryReport(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>plan shared atlas sizes before streaming static scenery, with maximum scale per model file.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_models_plan_model_images", CallConvs = [typeof(CallConvCdecl)])]
	public static int models_plan_model_images(EngineId engine, byte* placements_json, int height, double distance, double shortest, double fov, HeightfieldId terrain, double cell, double range) { try { Of<Models>((ulong)engine).PlanModelImages(Json(placements_json), height, distance, shortest, fov, GetOrNull<Heightfield>((ulong)terrain), cell, range); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Worker-thread read ahead of Load; false for non-glTF files.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_models_preload", CallConvs = [typeof(CallConvCdecl)])]
	public static int models_preload(EngineId engine, byte* relPath) { try { return Of<Models>((ulong)engine).Preload(Text(relPath)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Preload with the options of the later Load.</summary>
	[YesNo]
	[VariantOf("opdk_models_preload")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_models_preload_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int models_preload_options(EngineId engine, byte* relPath, byte* options_json) { try { return Of<Models>((ulong)engine).Preload(Text(relPath), Json(options_json)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Drop the process-wide model file caches (GLB and OBJ; stage exit). Worlds that keep running must reload their models afterwards — OWM3d calls this from World:dispose() only.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_models_purge_cache", CallConvs = [typeof(CallConvCdecl)])]
	public static int models_purge_cache(EngineId engine) { try { Of<Models>((ulong)engine).PurgeCache(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>opt in to verified compressed mip chains from the stage texture cache.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_models_set_compressed_images", CallConvs = [typeof(CallConvCdecl)])]
	public static int models_set_compressed_images(EngineId engine, SceneId scene, int enabled) { try { Of<Models>((ulong)engine).SetCompressedImages(Get<Scene3D>((ulong)scene), enabled != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>prefer adjacent .paint.png base colours.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_models_set_painted_images", CallConvs = [typeof(CallConvCdecl)])]
	public static int models_set_painted_images(EngineId engine, int enabled) { try { Of<Models>((ulong)engine).SetPaintedImages(enabled != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_add_button", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_add_button(PanelId panel, byte* text, [Usual(0)] float x, [Usual(0)] float y, [Usual(0)] float width, [Usual(0)] float height, [Out] ButtonId* made) { try { *Need(made) = (ButtonId)Add(Get<Panel>((ulong)panel).AddButton(Text(text), x, y, width, height), (ulong)panel); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_add_choice", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_add_choice(PanelId panel, byte* text, [Usual(0)] float x, [Usual(0)] float y, [Usual(0)] float width, [Usual(0)] float height, [Out] ChoiceId* made) { try { *Need(made) = (ChoiceId)Add(Get<Panel>((ulong)panel).AddChoice(Text(text), x, y, width, height), (ulong)panel); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_add_image", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_add_image(PanelId panel, PictureId picture, [Usual(0)] float x, [Usual(0)] float y, [Usual(0)] float width, [Usual(0)] float height, [Out] ImageId* made) { try { *Need(made) = (ImageId)Add(Get<Panel>((ulong)panel).AddImage(GetOrNull<Texture>((ulong)picture), x, y, width, height), (ulong)panel); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_add_label", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_add_label(PanelId panel, byte* text, [Usual(0)] float x, [Usual(0)] float y, [Usual(0)] float width, [Usual(0)] float height, [Out] LabelId* made) { try { *Need(made) = (LabelId)Add(Get<Panel>((ulong)panel).AddLabel(Text(text), x, y, width, height), (ulong)panel); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_add_list", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_add_list(PanelId panel, [Usual(0)] float x, [Usual(0)] float y, [Usual(0)] float width, [Usual(0)] float height, [Out] ListId* made) { try { *Need(made) = (ListId)Add(Get<Panel>((ulong)panel).AddList(x, y, width, height), (ulong)panel); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_add_panel", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_add_panel(PanelId panel, [Usual("column")] byte* direction, [Usual(0)] float x, [Usual(0)] float y, [Usual(0)] float width, [Usual(0)] float height, [Out] PanelId* made) { try { *Need(made) = (PanelId)Add(Get<Panel>((ulong)panel).AddPanel(Text(direction), x, y, width, height), (ulong)panel); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_add_progress", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_add_progress(PanelId panel, [Usual("")] byte* text, [Usual(0)] float x, [Usual(0)] float y, [Usual(0)] float width, [Usual(0)] float height, [Out] ProgressId* made) { try { *Need(made) = (ProgressId)Add(Get<Panel>((ulong)panel).AddProgress(Text(text), x, y, width, height), (ulong)panel); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_add_slider", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_add_slider(PanelId panel, byte* text, double minimum, double maximum, double value, [Usual(0)] double step, [Usual(0)] float x, [Usual(0)] float y, [Usual(0)] float width, [Usual(0)] float height, [Out] SliderId* made) { try { *Need(made) = (SliderId)Add(Get<Panel>((ulong)panel).AddSlider(Text(text), minimum, maximum, value, step, x, y, width, height), (ulong)panel); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_add_text_box", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_add_text_box(PanelId panel, [Usual("")] byte* text, [Usual(0)] float x, [Usual(0)] float y, [Usual(0)] float width, [Usual(0)] float height, [Out] TextboxId* made) { try { *Need(made) = (TextboxId)Add(Get<Panel>((ulong)panel).AddTextBox(Text(text), x, y, width, height), (ulong)panel); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_add_toggle", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_add_toggle(PanelId panel, byte* text, [Usual(0)] int on, [Usual(0)] float x, [Usual(0)] float y, [Usual(0)] float width, [Usual(0)] float height, [Out] ToggleId* made) { try { *Need(made) = (ToggleId)Add(Get<Panel>((ulong)panel).AddToggle(Text(text), on != 0, x, y, width, height), (ulong)panel); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_clear", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_clear(PanelId panel) { try { Get<Panel>((ulong)panel).Clear(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_close", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_close(PanelId panel) { try { Get<Panel>((ulong)panel).Close(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The cancel key closes it, when it was opened with Open.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_get_cancel_closes", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_get_cancel_closes(PanelId panel) { try { return Get<Panel>((ulong)panel).CancelCloses ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_get_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_get_count(PanelId panel, [Out] int* value) { try { *Need(value) = Get<Panel>((ulong)panel).Count; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>&quot;free&quot;: every element says its place. &quot;column&quot;, &quot;row&quot;: one after the other.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_get_direction", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_get_direction(PanelId panel, byte* buffer, int size) { try { return Copy(Get<Panel>((ulong)panel).Direction, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>false: no face and no border around the elements.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_get_framed", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_get_framed(PanelId panel) { try { return Get<Panel>((ulong)panel).Framed ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_get_is_open", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_get_is_open(PanelId panel) { try { return Get<Panel>((ulong)panel).IsOpen ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_item", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_item(PanelId panel, int index, [Out] ElementId* made) { try { *Need(made) = (ElementId)Add(Get<Panel>((ulong)panel).Item(index), (ulong)panel); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Shows it on top. Everything below waits until it is closed.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_open", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_open(PanelId panel) { try { Get<Panel>((ulong)panel).Open(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The cancel key closes it, when it was opened with Open.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_set_cancel_closes", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_set_cancel_closes(PanelId panel, int value) { try { Get<Panel>((ulong)panel).CancelCloses = value != 0; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>&quot;free&quot;: every element says its place. &quot;column&quot;, &quot;row&quot;: one after the other.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_set_direction", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_set_direction(PanelId panel, byte* value) { try { Get<Panel>((ulong)panel).Direction = Text(value); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>false: no face and no border around the elements.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_panel_set_framed", CallConvs = [typeof(CallConvCdecl)])]
	public static int panel_set_framed(PanelId panel, int value) { try { Get<Panel>((ulong)panel).Framed = value != 0; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_path_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int path_count(PathId path, [Out] int* value) { try { *Need(value) = Get<NavPath>((ulong)path).Count(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_path_x", CallConvs = [typeof(CallConvCdecl)])]
	public static int path_x(PathId path, int i, [Out] double* value) { try { *Need(value) = Get<NavPath>((ulong)path).X(i); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_path_y", CallConvs = [typeof(CallConvCdecl)])]
	public static int path_y(PathId path, int i, [Out] double* value) { try { *Need(value) = Get<NavPath>((ulong)path).Y(i); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_path_z", CallConvs = [typeof(CallConvCdecl)])]
	public static int path_z(PathId path, int i, [Out] double* value) { try { *Need(value) = Get<NavPath>((ulong)path).Z(i); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_pathfinding_new_graph", CallConvs = [typeof(CallConvCdecl)])]
	public static int pathfinding_new_graph(EngineId engine, [Out] GraphId* made) { try { *Need(made) = (GraphId)Add(Of<PathFinding>((ulong)engine).NewGraph()); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_physics_new_world", CallConvs = [typeof(CallConvCdecl)])]
	public static int physics_new_world(EngineId engine, [Out] WorldId* made) { try { *Need(made) = (WorldId)Add(Of<Physics>((ulong)engine).NewWorld()); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Removes the per-instance gradient map.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_clear_gradient_map", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_clear_gradient_map(PictureId picture) { try { Get<Texture>((ulong)picture).ClearGradientMap(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_draw", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_draw(PictureId picture, double x, double y) { try { Get<Texture>((ulong)picture).Draw(x, y); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_draw_at_anchor", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_draw_at_anchor(PictureId picture, double x, double y, byte* anchor) { try { Get<Texture>((ulong)picture).DrawAtAnchor(x, y, Text(anchor)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Draw a rotated source rectangle at its centre and reset opacity, rotation and scale.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_draw_crop_at_center", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_draw_crop_at_center(PictureId picture, double x, double y, int sx, int sy, int w, int h, float kx, float ky, float angle, float opacity) { try { Get<Texture>((ulong)picture).DrawCropAtCenter(x, y, sx, sy, w, h, kx, ky, angle, opacity); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Draw a tinted image at the top left in pixels or around its centre at a relative scale.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_draw_piece", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_draw_piece(PictureId picture, double x, double y, double w, double h, int centre, float angle, float opacity, float r, float g, float b) { try { Get<Texture>((ulong)picture).DrawPiece(x, y, w, h, centre != 0, angle, opacity, r, g, b); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_draw_rect", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_draw_rect(PictureId picture, double x, double y, int rect_x, int rect_y, int rect_width, int rect_height) { try { Get<Texture>((ulong)picture).DrawRect(x, y, rect_x, rect_y, rect_width, rect_height); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_draw_rect_at_anchor", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_draw_rect_at_anchor(PictureId picture, double x, double y, int rect_x, int rect_y, int rect_width, int rect_height, byte* anchor) { try { Get<Texture>((ulong)picture).DrawRectAtAnchor(x, y, rect_x, rect_y, rect_width, rect_height, Text(anchor)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_get_blend_mode", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_get_blend_mode(PictureId picture, byte* buffer, int size) { try { return Copy(Get<Texture>((ulong)picture).GetBlendMode(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_get_color", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_get_color(PictureId picture, [Out] float* values3) { try { var result_ = Get<Texture>((ulong)picture).GetColor(); Need(values3); values3[0] = result_.Item1; values3[1] = result_.Item2; values3[2] = result_.Item3; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_get_height", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_get_height(PictureId picture, [Out] int* value) { try { *Need(value) = Get<Texture>((ulong)picture).Height; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_get_loaded", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_get_loaded(PictureId picture) { try { return Get<Texture>((ulong)picture).Loaded ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_get_opacity", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_get_opacity(PictureId picture, [Out] float* value) { try { *Need(value) = Get<Texture>((ulong)picture).GetOpacity(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_get_pointer", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_get_pointer(PictureId picture, [Out] uint* value) { try { *Need(value) = Get<Texture>((ulong)picture).Pointer; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_get_ready", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_get_ready(PictureId picture) { try { return Get<Texture>((ulong)picture).Ready ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_get_rotation", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_get_rotation(PictureId picture, [Out] float* value) { try { *Need(value) = Get<Texture>((ulong)picture).GetRotation(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_get_width", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_get_width(PictureId picture, [Out] int* value) { try { *Need(value) = Get<Texture>((ulong)picture).Width; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_get_wrap_mode", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_get_wrap_mode(PictureId picture, byte* buffer, int size) { try { return Copy(Get<Texture>((ulong)picture).GetWrapMode(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_set_blend_mode", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_set_blend_mode(PictureId picture, byte* mode) { try { Get<Texture>((ulong)picture).SetBlendMode(Text(mode)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_set_color", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_set_color(PictureId picture, float red, float green, float blue) { try { Get<Texture>((ulong)picture).SetColor(red, green, blue); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_set_opacity", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_set_opacity(PictureId picture, float opacity) { try { Get<Texture>((ulong)picture).SetOpacity(opacity); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_set_rotation", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_set_rotation(PictureId picture, float angle) { try { Get<Texture>((ulong)picture).SetRotation(angle); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_set_scale", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_set_scale(PictureId picture, float scale_x, float scale_y) { try { Get<Texture>((ulong)picture).SetScale(scale_x, scale_y); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_set_use_noise_effect", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_set_use_noise_effect(PictureId picture, int useNoiseEffect) { try { Get<Texture>((ulong)picture).SetUseNoiseEffect(useNoiseEffect != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_picture_set_wrap_mode", CallConvs = [typeof(CallConvCdecl)])]
	public static int picture_set_wrap_mode(PictureId picture, byte* mode) { try { Get<Texture>((ulong)picture).SetWrapMode(Text(mode)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>0 to 1.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_progress_get_value", CallConvs = [typeof(CallConvCdecl)])]
	public static int progress_get_value(ProgressId progress, [Out] double* value) { try { *Need(value) = Get<Progress>((ulong)progress).Value; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>0 to 1.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_progress_set_value", CallConvs = [typeof(CallConvCdecl)])]
	public static int progress_set_value(ProgressId progress, double value) { try { Get<Progress>((ulong)progress).Value = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ray_get_dx", CallConvs = [typeof(CallConvCdecl)])]
	public static int ray_get_dx(RayId ray, [Out] double* value) { try { *Need(value) = Get<Ray>((ulong)ray).Dx; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ray_get_dy", CallConvs = [typeof(CallConvCdecl)])]
	public static int ray_get_dy(RayId ray, [Out] double* value) { try { *Need(value) = Get<Ray>((ulong)ray).Dy; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ray_get_dz", CallConvs = [typeof(CallConvCdecl)])]
	public static int ray_get_dz(RayId ray, [Out] double* value) { try { *Need(value) = Get<Ray>((ulong)ray).Dz; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ray_get_len", CallConvs = [typeof(CallConvCdecl)])]
	public static int ray_get_len(RayId ray, [Out] double* value) { try { *Need(value) = Get<Ray>((ulong)ray).Len; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ray_get_ox", CallConvs = [typeof(CallConvCdecl)])]
	public static int ray_get_ox(RayId ray, [Out] double* value) { try { *Need(value) = Get<Ray>((ulong)ray).Ox; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ray_get_oy", CallConvs = [typeof(CallConvCdecl)])]
	public static int ray_get_oy(RayId ray, [Out] double* value) { try { *Need(value) = Get<Ray>((ulong)ray).Oy; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ray_get_oz", CallConvs = [typeof(CallConvCdecl)])]
	public static int ray_get_oz(RayId ray, [Out] double* value) { try { *Need(value) = Get<Ray>((ulong)ray).Oz; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ray_set", CallConvs = [typeof(CallConvCdecl)])]
	public static int ray_set(RayId ray, double ox, double oy, double oz, double dx, double dy, double dz, double len) { try { Get<Ray>((ulong)ray).Set(ox, oy, oz, dx, dy, dz, len); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ray_set_dx", CallConvs = [typeof(CallConvCdecl)])]
	public static int ray_set_dx(RayId ray, double value) { try { Get<Ray>((ulong)ray).Dx = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ray_set_dy", CallConvs = [typeof(CallConvCdecl)])]
	public static int ray_set_dy(RayId ray, double value) { try { Get<Ray>((ulong)ray).Dy = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ray_set_dz", CallConvs = [typeof(CallConvCdecl)])]
	public static int ray_set_dz(RayId ray, double value) { try { Get<Ray>((ulong)ray).Dz = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ray_set_len", CallConvs = [typeof(CallConvCdecl)])]
	public static int ray_set_len(RayId ray, double value) { try { Get<Ray>((ulong)ray).Len = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ray_set_ox", CallConvs = [typeof(CallConvCdecl)])]
	public static int ray_set_ox(RayId ray, double value) { try { Get<Ray>((ulong)ray).Ox = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ray_set_oy", CallConvs = [typeof(CallConvCdecl)])]
	public static int ray_set_oy(RayId ray, double value) { try { Get<Ray>((ulong)ray).Oy = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ray_set_oz", CallConvs = [typeof(CallConvCdecl)])]
	public static int ray_set_oz(RayId ray, double value) { try { Get<Ray>((ulong)ray).Oz = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_broadcast", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_broadcast(RoomsId rooms, byte* channel, byte* data) { try { Get<Rooms>((ulong)rooms).Broadcast(Text(channel), Text(data)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_connected", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_connected(RoomsId rooms) { try { return Get<Rooms>((ulong)rooms).Connected() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Test/advanced hook: when &gt; 0, this room uses this port instead of the default.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_get_port_override", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_get_port_override(RoomsId rooms, [Out] int* value) { try { *Need(value) = Get<Rooms>((ulong)rooms).PortOverride; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_has_host_role", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_has_host_role(RoomsId rooms) { try { return Get<Rooms>((ulong)rooms).HasHostRole() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_host_role_id", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_host_role_id(RoomsId rooms, [Out] int* value) { try { *Need(value) = Get<Rooms>((ulong)rooms).HostRoleId(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_is_host", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_is_host(RoomsId rooms) { try { return Get<Rooms>((ulong)rooms).IsHost() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Join a room from its code (async - success/failure arrives as a &quot;connected&quot;/&quot;error&quot; event).</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_join_room", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_join_room(RoomsId rooms, byte* roomCode) { try { return Get<Rooms>((ulong)rooms).JoinRoom(Text(roomCode)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Disconnect. A leaving SERVER hands the room to a successor when other players remain (socket migration); the room only closes for everyone when no successor exists.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_leave", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_leave(RoomsId rooms) { try { Get<Rooms>((ulong)rooms).Leave(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Decode a room code&apos;s stage id WITHOUT connecting (so the join UI can route to the right stage), or null if the code is invalid.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_peek_stage_id", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_peek_stage_id(RoomsId rooms, byte* roomCode, byte* buffer, int size) { try { return Copy(Get<Rooms>((ulong)rooms).PeekStageId(Text(roomCode)), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_peer_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_peer_count(RoomsId rooms, [Out] int* value) { try { *Need(value) = Get<Rooms>((ulong)rooms).PeerCount(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_peers_json", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_peers_json(RoomsId rooms, byte* buffer, int size) { try { return Copy(Get<Rooms>((ulong)rooms).PeersJson(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>(Server only) hand the host role to the next player in join order - call after each play.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_rotate_host", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_rotate_host(RoomsId rooms) { try { Get<Rooms>((ulong)rooms).RotateHost(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_self_id", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_self_id(RoomsId rooms, [Out] int* value) { try { *Need(value) = Get<Rooms>((ulong)rooms).SelfId(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_send_to", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_send_to(RoomsId rooms, int peerId, byte* channel, byte* data) { try { Get<Rooms>((ulong)rooms).SendTo(peerId, Text(channel), Text(data)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>(Server only) set the host role to a specific peer and announce it.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_set_host_role", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_set_host_role(RoomsId rooms, int peerId) { try { Get<Rooms>((ulong)rooms).SetHostRole(peerId); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_set_local_player", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_set_local_player(RoomsId rooms, byte* infoJson) { try { Get<Rooms>((ulong)rooms).SetLocalPlayer(Text(infoJson)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Test/advanced hook: when &gt; 0, this room uses this port instead of the default.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_rooms_set_port_override", CallConvs = [typeof(CallConvCdecl)])]
	public static int rooms_set_port_override(RoomsId rooms, int value) { try { Get<Rooms>((ulong)rooms).PortOverride = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Places that push the plants aside: up to 16 of {x, y, z, radius}. none: none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scatter_bend", CallConvs = [typeof(CallConvCdecl)])]
	public static int scatter_bend(ScatterId scatter, byte* points_json) { try { Get<Scatter>((ulong)scatter).Bend(Json(points_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Number of plants.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scatter_get_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int scatter_get_count(ScatterId scatter, [Out] int* value) { try { *Need(value) = Get<Scatter>((ulong)scatter).count; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Several values, all or none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scatter_set", CallConvs = [typeof(CallConvCdecl)])]
	public static int scatter_set(ScatterId scatter, byte* values_json) { try { Get<Scatter>((ulong)scatter).Set(Json(values_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>One value. none: back to the default.</summary>
	[VariantOf("opdk_scatter_set")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scatter_set_key_value", CallConvs = [typeof(CallConvCdecl)])]
	public static int scatter_set_key_value(ScatterId scatter, byte* key, byte* value_json) { try { Get<Scatter>((ulong)scatter).Set(Text(key), Json(value_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Plants from bytes: five little-endian floats each, x, y, z, turn in degrees, size.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scatter_set_points", CallConvs = [typeof(CallConvCdecl)])]
	public static int scatter_set_points(ScatterId scatter, byte* bytes, int bytes_size) { try { Get<Scatter>((ulong)scatter).SetPoints(Bytes(bytes, bytes_size)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Axis-aligned box from (minx,miny,minz) to (maxx,maxy,maxz).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_add_box", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_add_box(SceneId scene, double minx, double miny, double minz, double maxx, double maxy, double maxz, int mat, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).AddBox(minx, miny, minz, maxx, maxy, maxz, mat); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_scene_add_box")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_add_box_material", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_add_box_material(SceneId scene, double minx, double miny, double minz, double maxx, double maxy, double maxz, MaterialId mat, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).AddBox(minx, miny, minz, maxx, maxy, maxz, GetOrNull<Material>((ulong)mat)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Add a point light at (x,y,z), colour (r,g,b) linear 0-1 × intensity. The raytracer uses inverse-square falloff; the rasterizer (if lit) too. With linear light both use lightFall.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_add_light", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_add_light(SceneId scene, double x, double y, double z, double r, double g, double b, double intensity) { try { Get<Scene3D>((ulong)scene).AddLight(x, y, z, r, g, b, intensity); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Like Double,System but with a finite falloff radius (light reaches zero at range) — used by the rasterizer&apos;s forward lighting (e.g. voxel torches). The raytracer uses inverse-square, and ends it at the range with the &quot;ranges&quot; setting.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_add_light_ranged", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_add_light_ranged(SceneId scene, double x, double y, double z, double r, double g, double b, double intensity, double range) { try { Get<Scene3D>((ulong)scene).AddLightRanged(x, y, z, r, g, b, intensity, range); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Infinite plane through (px,py,pz) with normal (nx,ny,nz) (auto-normalised).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_add_plane", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_add_plane(SceneId scene, double px, double py, double pz, double nx, double ny, double nz, int mat, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).AddPlane(px, py, pz, nx, ny, nz, mat); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_scene_add_plane")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_add_plane_material", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_add_plane_material(SceneId scene, double px, double py, double pz, double nx, double ny, double nz, MaterialId mat, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).AddPlane(px, py, pz, nx, ny, nz, GetOrNull<Material>((ulong)mat)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Ray-marched SDF preset: &quot;sphere&quot; | &quot;roundbox&quot; | &quot;torus&quot; | &quot;capsule&quot; | &quot;gyroid&quot; | &quot;octahedron&quot; | &quot;gem&quot;/&quot;diamond&quot; (round brilliant cut, axis +z) at (cx,cy,cz) with per-axis scale (sx,sy,sz).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_add_sdf", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_add_sdf(SceneId scene, byte* preset, double cx, double cy, double cz, double sx, double sy, double sz, int mat, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).AddSDF(Text(preset), cx, cy, cz, sx, sy, sz, mat); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_scene_add_sdf")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_add_sdf_material", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_add_sdf_material(SceneId scene, byte* preset, double cx, double cy, double cz, double sx, double sy, double sz, MaterialId mat, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).AddSDF(Text(preset), cx, cy, cz, sx, sy, sz, GetOrNull<Material>((ulong)mat)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The shape at (cx, cy, cz) in a box of half sizes (sx, sy, sz); the surface ends at that box.</summary>
	[VariantOf("opdk_scene_add_sdf")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_add_sdf_shape", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_add_sdf_shape(SceneId scene, ShapeId shape, double cx, double cy, double cz, double sx, double sy, double sz, int mat, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).AddSDF(Get<SdfShape>((ulong)shape), cx, cy, cz, sx, sy, sz, mat); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_scene_add_sdf")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_add_sdf_shape_material", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_add_sdf_shape_material(SceneId scene, ShapeId shape, double cx, double cy, double cz, double sx, double sy, double sz, MaterialId mat, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).AddSDF(Get<SdfShape>((ulong)shape), cx, cy, cz, sx, sy, sz, GetOrNull<Material>((ulong)mat)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Sphere centred (cx,cy,cz) radius r with material mat (r is kept above 0: a negative radius would turn the normals inward).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_add_sphere", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_add_sphere(SceneId scene, double cx, double cy, double cz, double r, int mat, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).AddSphere(cx, cy, cz, r, mat); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_scene_add_sphere")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_add_sphere_material", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_add_sphere_material(SceneId scene, double cx, double cy, double cz, double r, MaterialId mat, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).AddSphere(cx, cy, cz, r, GetOrNull<Material>((ulong)mat)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Torus at (cx,cy,cz): major radius R, minor radius r, axis 0=X,1=Y,2=Z.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_add_torus", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_add_torus(SceneId scene, double cx, double cy, double cz, double R, double r, int axis, int mat, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).AddTorus(cx, cy, cz, R, r, axis, mat); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_scene_add_torus")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_add_torus_material", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_add_torus_material(SceneId scene, double cx, double cy, double cz, double R, double r, int axis, MaterialId mat, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).AddTorus(cx, cy, cz, R, r, axis, GetOrNull<Material>((ulong)mat)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Silhouette OUTLINE post-pass on the CPU canvas: inks every transparent pixel within thickness px of the rendered shape, with a ~1px ANTI-ALIASED falloff at the rim.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_apply_outline", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_apply_outline(SceneId scene, int r, int g, int b, int thickness) { try { Get<Scene3D>((ulong)scene).ApplyOutline(r, g, b, thickness); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Starts to compute light for the objects of the scene as they are now. An unknown key, id or value is an error.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_bake", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_bake(SceneId scene, byte* options_json, [Out] BakeJobId* made) { try { *Need(made) = (BakeJobId)Add(Get<Scene3D>((ulong)scene).Bake(Json(options_json)), (ulong)scene); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>start a new reload interval before placing or building under cover.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_begin_image_cover", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_begin_image_cover(SceneId scene) { try { Get<Scene3D>((ulong)scene).BeginImageCover(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The next frame starts afresh: nothing is kept from the frames before. For a teleport or a new view.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_camera_cut", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_camera_cut(SceneId scene) { try { Get<Scene3D>((ulong)scene).CameraCut(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_clear", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_clear(SceneId scene, int r, int g, int b, int a) { try { Get<Scene3D>((ulong)scene).Clear(r, g, b, a); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_clear_depth", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_clear_depth(SceneId scene) { try { Get<Scene3D>((ulong)scene).ClearDepth(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_clear_lights", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_clear_lights(SceneId scene) { try { Get<Scene3D>((ulong)scene).ClearLights(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Remove every object and particle system (e.g.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_clear_objects", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_clear_objects(SceneId scene) { try { Get<Scene3D>((ulong)scene).ClearObjects(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_clear_primitives", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_clear_primitives(SceneId scene) { try { Get<Scene3D>((ulong)scene).ClearPrimitives(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Reset the whole raytracer model (materials, lights, primitives) for a scene swap.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_clear_raytrace_model", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_clear_raytrace_model(SceneId scene) { try { Get<Scene3D>((ulong)scene).ClearRaytraceModel(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Drop every REBUILDABLE render cache: the CPU reflection canvases/depths/pixel buffers and (on the GPU renderer) the per-object VBO cache, merged static buffers and reflection FBO targets.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_clear_render_caches", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_clear_render_caches(SceneId scene) { try { Get<Scene3D>((ulong)scene).ClearRenderCaches(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Clear to transparent, same as Clear(0, 0, 0, 0).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_clear_transparent", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_clear_transparent(SceneId scene) { try { Get<Scene3D>((ulong)scene).ClearTransparent(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_collect_in_background", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_collect_in_background(SceneId scene) { try { Get<Scene3D>((ulong)scene).CollectInBackground(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>A picture laid over surfaces with a material. Later ones lie on top.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_create_decal", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_create_decal(SceneId scene, byte* values_json, [Out] DecalId* made) { try { *Need(made) = (DecalId)Add(Get<Scene3D>((ulong)scene).CreateDecal(Json(values_json)), (ulong)scene); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Particles described by data. Update it, or all with UpdateEmitters.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_create_emitter", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_create_emitter(SceneId scene, byte* values_json, [Out] EmitterId* made) { try { *Need(made) = (EmitterId)Add(Get<Scene3D>((ulong)scene).CreateEmitter(Json(values_json)), (ulong)scene); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>A box or ball of fog. It shows while SetVolumetricFog is on.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_create_fog_volume", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_create_fog_volume(SceneId scene, byte* values_json, [Out] FogId* made) { try { *Need(made) = (FogId)Add(Get<Scene3D>((ulong)scene).CreateFogVolume(Json(values_json)), (ulong)scene); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Pictures of a mesh or model from many sides, for the last level of ObjSetLods and CreateScatter. options: views (4 to 16 per side), size (of the atlas in pixels), half (only from above), material (of a mesh).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_create_impostor", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_create_impostor(SceneId scene, byte* source_json, [Usual(null)] byte* options_json, [Out] ImpostorId* made) { try { *Need(made) = (ImpostorId)Add(Get<Scene3D>((ulong)scene).CreateImpostor(Json(source_json), Json(options_json)), (ulong)scene); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>A lamp that can be moved and changed. Its numbers are linear light in every scene.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_create_light", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_create_light(SceneId scene, byte* values_json, [Out] LightId* made) { try { *Need(made) = (LightId)Add(Get<Scene3D>((ulong)scene).CreateLight(Json(values_json)), (ulong)scene); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>A material from a table of values. An unknown key or a wrong value is an error.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_create_material", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_create_material(SceneId scene, byte* values_json, [Out] MaterialId* made) { try { *Need(made) = (MaterialId)Add(Get<Scene3D>((ulong)scene).CreateMaterial(Json(values_json)), (ulong)scene); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>An empty mesh. options: attributes (names in byte order), count (vertices), texture (id), bounds {minX, minY, minZ, maxX, maxY, maxZ}.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_create_mesh", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_create_mesh(SceneId scene, byte* options_json, [Out] MeshId* made) { try { *Need(made) = (MeshId)Add(Get<Scene3D>((ulong)scene).CreateMesh(Json(options_json)), (ulong)scene); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Many plants of one kind: on a list of points, or spread over an area by a seed.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_create_scatter", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_create_scatter(SceneId scene, byte* values_json, [Out] ScatterId* made) { try { *Need(made) = (ScatterId)Add(Get<Scene3D>((ulong)scene).CreateScatter(Json(values_json)), (ulong)scene); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>A shape for AddSDF.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_create_shape", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_create_shape(SceneId scene, byte* options_json, [Out] ShapeId* made) { try { *Need(made) = (ShapeId)Add(Get<Scene3D>((ulong)scene).CreateShape(Json(options_json)), (ulong)scene); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>A picture that passes write to. options: format, scale (of the 3D view) or width and height, history, filter. A name used before is replaced.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_create_target", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_create_target(SceneId scene, byte* name, [Usual(null)] byte* options_json, [Out] TargetId* made) { try { *Need(made) = (TargetId)Add(Get<Scene3D>((ulong)scene).CreateTarget(Text(name), Json(options_json)), (ulong)scene); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>An object with a height map and up to 8 layers. The values are a table, an unknown key is an error.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_create_terrain", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_create_terrain(SceneId scene, byte* values_json, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).CreateTerrain(Json(values_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Remove an object and its geometry.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_delete_object", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_delete_object(SceneId scene, int id) { try { Get<Scene3D>((ulong)scene).DeleteObject(id); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_draw", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_draw(SceneId scene, int x, int y) { try { Get<Scene3D>((ulong)scene).Draw(x, y); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_draw_at_anchor", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_draw_at_anchor(SceneId scene, int x, int y, byte* anchor) { try { Get<Scene3D>((ulong)scene).DrawAtAnchor(x, y, Text(anchor)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>2D line in the colour buffer (screen pixels), drawn on top (no depth).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_draw_line", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_draw_line(SceneId scene, int x0, int y0, int x1, int y1, int r, int g, int b) { try { Get<Scene3D>((ulong)scene).DrawLine(x0, y0, x1, y1, r, g, b); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Blit the rendered scene scaled/tinted/faded at an anchor — used by 3D CHARACTERS, whose draw contract (scale/opacity/colour) comes from the 2D chara pipeline.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_draw_scaled", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_draw_scaled(SceneId scene, int x, int y, double scaleX, double scaleY, double opacity, double r, double g, double b, byte* anchor) { try { Get<Scene3D>((ulong)scene).DrawScaled(x, y, scaleX, scaleY, opacity, r, g, b, Text(anchor)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Bypass or resume a post pass without losing inputs.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_enable_post_pass", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_enable_post_pass(SceneId scene, byte* name, int on) { try { Get<Scene3D>((ulong)scene).EnablePostPass(Text(name), on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_fill_rect", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_fill_rect(SceneId scene, int x, int y, int w, int h, int r, int g, int b, int a) { try { Get<Scene3D>((ulong)scene).FillRect(x, y, w, h, r, g, b, a); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_camera_forward", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_camera_forward(SceneId scene, [Out] double* values3) { try { var result_ = Get<Scene3D>((ulong)scene).GetCameraForward(); Need(values3); values3[0] = result_.Item1; values3[1] = result_.Item2; values3[2] = result_.Item3; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_camera_fov", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_camera_fov(SceneId scene, [Out] double* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).GetCameraFov(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_camera_near", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_camera_near(SceneId scene, [Out] double* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).GetCameraNear(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_camera_pitch", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_camera_pitch(SceneId scene, [Out] double* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).GetCameraPitch(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_camera_position", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_camera_position(SceneId scene, [Out] double* values3) { try { var result_ = Get<Scene3D>((ulong)scene).GetCameraPosition(); Need(values3); values3[0] = result_.Item1; values3[1] = result_.Item2; values3[2] = result_.Item3; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_camera_right", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_camera_right(SceneId scene, [Out] double* values3) { try { var result_ = Get<Scene3D>((ulong)scene).GetCameraRight(); Need(values3); values3[0] = result_.Item1; values3[1] = result_.Item2; values3[2] = result_.Item3; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_camera_up", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_camera_up(SceneId scene, [Out] double* values3) { try { var result_ = Get<Scene3D>((ulong)scene).GetCameraUp(); Need(values3); values3[0] = result_.Item1; values3[1] = result_.Item2; values3[2] = result_.Item3; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_camera_yaw", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_camera_yaw(SceneId scene, [Out] double* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).GetCameraYaw(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>What the GPU rasterizer&apos;s last frame drew: opaque objects drawn one by one, transparent objects, merged static buckets, particles, and the objects and vertices re-uploaded because their geometry changed (posed models, rebuilt surfaces).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_frame_stats", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_frame_stats(SceneId scene, [Out] int* values6) { try { var result_ = Get<Scene3D>((ulong)scene).GetFrameStats(); Need(values6); values6[0] = result_.Item1; values6[1] = result_.Item2; values6[2] = result_.Item3; values6[3] = result_.Item4; values6[4] = result_.Item5; values6[5] = result_.Item6; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The last measured frame in milliseconds: prepare, shadow, world, sprites, sky, transparent, post, reflections, total as key=value pairs. &quot;&quot; while there is no result.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_gpu_timings", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_gpu_timings(SceneId scene, byte* buffer, int size) { try { return Copy(Get<Scene3D>((ulong)scene).GetGpuTimings(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_height", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_height(SceneId scene, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).Height; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_is_disposed", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_is_disposed(SceneId scene) { try { return Get<Scene3D>((ulong)scene).IsDisposed ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>&quot;key=value&quot; pairs, megabytes unless the key ends in N. Takes milliseconds: not every frame.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_memory_report", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_memory_report(SceneId scene, byte* buffer, int size) { try { return Copy(Get<Scene3D>((ulong)scene).GetMemoryReport(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Memory readout for debug overlays / leak tests: (texture count, texture bytes, sprite count, object count, grass blades, live particles).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_memory_stats", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_memory_stats(SceneId scene, [Out] int* value1, [Out] long* value2, [Out] int* value3, [Out] int* value4, [Out] int* value5, [Out] int* value6) { try { var result_ = Get<Scene3D>((ulong)scene).GetMemoryStats(); *Need(value1) = result_.Item1; *Need(value2) = result_.Item2; *Need(value3) = result_.Item3; *Need(value4) = result_.Item4; *Need(value5) = result_.Item5; *Need(value6) = result_.Item6; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>&quot;raster&quot; (GPU, the default), &quot;raster_cpu&quot; (CPU fallback) or &quot;raytrace&quot;. After a renderer failure this names the renderer that took over.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_mode", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_mode(SceneId scene, byte* buffer, int size) { try { return Copy(Get<Scene3D>((ulong)scene).GetMode(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>CPU bytes of the object&apos;s primitives and normals, or of the mesh it shows; 0 = unknown id.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_object_bytes", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_object_bytes(SceneId scene, int objId, [Out] double* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).GetObjectBytes(objId); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_pointer", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_pointer(SceneId scene, [Out] uint* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).Pointer; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Clock, then prepare, shadow, world, post, total of the last profiled Render (ms).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_profile", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_profile(SceneId scene, [Out] double* values6) { try { var result_ = Get<Scene3D>((ulong)scene).GetProfile(); Need(values6); values6[0] = result_.Item1; values6[1] = result_.Item2; values6[2] = result_.Item3; values6[3] = result_.Item4; values6[4] = result_.Item5; values6[5] = result_.Item6; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Rays of a recent frame by type, its GPU ms and the ms per million rays, as space separated key=value pairs. &quot;&quot; without the GPU path tracer or before the first result. The first call starts the counting.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_raytrace_counters", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_raytrace_counters(SceneId scene, byte* buffer, int size) { try { return Copy(Get<Scene3D>((ulong)scene).GetRaytraceCounters(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Backend readout for raytrace mode: e.g. &quot;GPU compute: 0.8 ms/spp → 11 spp/fr&quot;, or &quot;CPU fallback: …&quot; if the compute shader couldn&apos;t build or a tracer failed while rendering, or &quot;CPU path tracer&quot; when forced.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_raytracer_status", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_raytracer_status(SceneId scene, byte* buffer, int size) { try { return Copy(Get<Scene3D>((ulong)scene).GetRaytracerStatus(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Whether view renders go through the GPU off-screen pass now: SetReflectionGpu is on and the active renderer has that pass. False again after a failed GPU pass, which turns SetReflectionGpu off.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_reflection_gpu", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_reflection_gpu(SceneId scene) { try { return Get<Scene3D>((ulong)scene).GetReflectionGpu() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_render_counters", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_render_counters(SceneId scene, byte* buffer, int size) { try { return Copy(Get<Scene3D>((ulong)scene).GetRenderCounters(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The scale String,System last set (1 by default).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_render_scale", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_render_scale(SceneId scene, [Out] double* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).GetRenderScale(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The 3D view&apos;s pixel size now: width, height.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_render_size", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_render_size(SceneId scene, [Out] int* values2) { try { var result_ = Get<Scene3D>((ulong)scene).GetRenderSize(); Need(values2); values2[0] = result_.Item1; values2[1] = result_.Item2; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Renderer-side cache counts (&quot;glTex=N glSprite=N rtt=N vbo=N merge=N&quot;), or &quot;cpu&quot;. After a renderer failure it adds &quot; fallback=&quot; and the reason, and &quot; failing&quot; while the active renderer&apos;s frames fail.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_renderer_stats", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_renderer_stats(SceneId scene, byte* buffer, int size) { try { return Copy(Get<Scene3D>((ulong)scene).GetRendererStats(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>largest live allocations by owner, in bytes, during an opted-in capture.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_residency_report", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_residency_report(SceneId scene, int top, byte* buffer, int size) { try { return Copy(Get<Scene3D>((ulong)scene).GetResidencyReport(top), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Accumulated samples-per-pixel of the path tracer since its last reset (0 in raster mode or right after a camera/scene change). Useful for a convergence readout.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_sample_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_sample_count(SceneId scene, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).GetSampleCount(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Last sky/post shader compile error from the GPU renderer (&quot;&quot; when clean).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_shader_error", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_shader_error(SceneId scene, byte* buffer, int size) { try { return Copy(Get<Scene3D>((ulong)scene).GetShaderError(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Largest textures and sprites, one per line: kind, id, WxH, MB in memory, MB on the card, file or model and material.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_texture_report", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_texture_report(SceneId scene, int top, byte* buffer, int size) { try { return Copy(Get<Scene3D>((ulong)scene).GetTextureReport(top), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_get_width", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_get_width(SceneId scene, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).Width; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Plant one blade: foot at (x,y,z), world height h, sway phase (radians), shade 0..1.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_grass_add", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_grass_add(SceneId scene, double x, double y, double z, double h, double phase, double shade) { try { Get<Scene3D>((ulong)scene).GrassAdd(x, y, z, h, phase, shade); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Remove every grass blade (map unload). Trims the list&apos;s capacity too — a big terrain&apos;s million-blade buffer (~30 MB) must not ride along into the next map.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_grass_clear", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_grass_clear(SceneId scene) { try { Get<Scene3D>((ulong)scene).GrassClear(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Blade count (for HUD/debug).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_grass_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_grass_count(SceneId scene, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).GrassCount(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Blades taller than this fade/shrink between the two camera distances (world units).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_grass_fade", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_grass_fade(SceneId scene, double start, double end) { try { Get<Scene3D>((ulong)scene).GrassFade(start, end); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Remove the blades whose FOOT lies inside the XZ rectangle (water pools, roads, building pads). In-place filter; one call per exclusion zone at build time.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_grass_remove_rect", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_grass_remove_rect(SceneId scene, double x0, double z0, double x1, double z1) { try { Get<Scene3D>((ulong)scene).GrassRemoveRect(x0, z0, x1, z1); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The sprite (RegisterSprite/SetSpriteRGBA id) used as the blade texture (cutout).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_grass_sprite", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_grass_sprite(SceneId scene, int spriteId) { try { Get<Scene3D>((ulong)scene).GrassSprite(spriteId); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Atlas cell card size, world units.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_grass_tile_cell", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_grass_tile_cell(SceneId scene, int index, double width, double height) { try { Get<Scene3D>((ulong)scene).GrassTileCell(index, width, height); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_grass_tile_enable", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_grass_tile_enable(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).GrassTileEnable(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_grass_tile_focus", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_grass_tile_focus(SceneId scene, double x, double z) { try { Get<Scene3D>((ulong)scene).GrassTileFocus(x, z); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Grass tile ground: heightfield plus BuildTerrain&apos;s min/max y and cell size; none drops it.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_grass_tile_heights", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_grass_tile_heights(SceneId scene, HeightfieldId hf, double minY, double maxY, double cellSize) { try { Get<Scene3D>((ulong)scene).GrassTileHeights(Get<Heightfield>((ulong)hf), minY, maxY, cellSize); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Grass tile textures; negative id = none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_grass_tile_maps", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_grass_tile_maps(SceneId scene, int splatSprite, double splatW, double splatH, int groundTex, double uvScale, int tintTex, int maskTex, double mapSize, int atlasSprite) { try { Get<Scene3D>((ulong)scene).GrassTileMaps(splatSprite, splatW, splatH, groundTex, uvScale, tintTex, maskTex, mapSize, atlasSprite); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Grass mask as a sprite, alpha kept (green share); -1 = the GrassTileMaps texture mask.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_grass_tile_mask_sprite", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_grass_tile_mask_sprite(SceneId scene, int spriteId) { try { Get<Scene3D>((ulong)scene).GrassTileMaskSprite(spriteId); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>A hidden owner object hides the tile; 0 = none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_grass_tile_owner", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_grass_tile_owner(SceneId scene, int objId) { try { Get<Scene3D>((ulong)scene).GrassTileOwner(objId); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Grass tile setting; sizes in world units, shares 0..1.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_grass_tile_param", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_grass_tile_param(SceneId scene, byte* name, double x, double y, double z, double w) { try { Get<Scene3D>((ulong)scene).GrassTileParam(Text(name), x, y, z, w); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Cards in the buffer, cards drawn last frame.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_grass_tile_stats", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_grass_tile_stats(SceneId scene, [Out] int* values2) { try { var result_ = Get<Scene3D>((ulong)scene).GrassTileStats(); Need(values2); values2[0] = result_.Item1; values2[1] = result_.Item2; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Shows the light of a file for the objects it finds. none with a log line when the file cannot be used. The same file again: objects made since are looked for.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_load_bake", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_load_bake(SceneId scene, byte* path, [Out] BakeId* made) { try { *Need(made) = (BakeId)Add(Get<Scene3D>((ulong)scene).LoadBake(Text(path)), (ulong)scene); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>A material from a JSON file of the stage. none with a log line when the file is missing.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_load_material", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_load_material(SceneId scene, byte* path, [Out] MaterialId* made) { try { *Need(made) = (MaterialId)Add(Get<Scene3D>((ulong)scene).LoadMaterial(Text(path)), (ulong)scene); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Text of a file of the stage folder, for SetCode and the shader calls. none with a log line when it is missing.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_load_shader_file", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_load_shader_file(SceneId scene, byte* path, byte* buffer, int size) { try { return Copy(Get<Scene3D>((ulong)scene).LoadShaderFile(Text(path)), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Read a picture, .hdr or KTX2 file of the stage into texture id. False with a log line when it cannot be read; the id then keeps what it had.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_load_texture", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_load_texture(SceneId scene, int id, byte* path) { try { return Get<Scene3D>((ulong)scene).LoadTexture(id, Text(path)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Options: kind (&quot;color&quot; or &quot;data&quot;), wrap (&quot;repeat&quot;, &quot;clamp&quot;, &quot;mirror&quot; or {u, v}), filter (names of SetTextureFilter, default &quot;mipmap&quot;), maxSize (16 to 4096). An unknown option is an error.</summary>
	[YesNo]
	[VariantOf("opdk_scene_load_texture")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_load_texture_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_load_texture_options(SceneId scene, int id, byte* path, byte* options_json) { try { return Get<Scene3D>((ulong)scene).LoadTexture(id, Text(path), Json(options_json)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Generate a six-armed ice-crystal/snowflake sprite (white-blue) for snow/frost.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_make_crystal", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_make_crystal(SceneId scene, int spriteId, int res) { try { Get<Scene3D>((ulong)scene).MakeCrystal(spriteId, res); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Generate a soft round particle: white, opaque at the centre fading to 0 at the edge. edge shapes the falloff (1≈linear, 2-3 = soft glow). res ~32-64 is plenty.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_make_soft_circle", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_make_soft_circle(SceneId scene, int spriteId, int res, double edge) { try { Get<Scene3D>((ulong)scene).MakeSoftCircle(spriteId, res, edge); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Albedo / base colour (linear 0-1). For metal this tints the reflection.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_mat_set_albedo", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_mat_set_albedo(SceneId scene, int id, double r, double g, double b) { try { Get<Scene3D>((ulong)scene).MatSetAlbedo(id, r, g, b); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Emission colour (linear 0-1) × strength. Lights the scene via GI.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_mat_set_emission", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_mat_set_emission(SceneId scene, int id, double r, double g, double b, double strength) { try { Get<Scene3D>((ulong)scene).MatSetEmission(id, r, g, b, strength); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Glass index of refraction, 1 to 3 (e.g. 1.5 for crown glass, 1.33 water, 2.4 diamond).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_mat_set_ior", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_mat_set_ior(SceneId scene, int id, double ior) { try { Get<Scene3D>((ulong)scene).MatSetIOR(id, ior); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Procedural normal-map preset: &quot;none&quot; | &quot;wood&quot; | &quot;perlin&quot; | &quot;waves&quot;.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_mat_set_normal_map", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_mat_set_normal_map(SceneId scene, int id, byte* preset) { try { Get<Scene3D>((ulong)scene).MatSetNormalMap(id, Text(preset)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Tangent-space normal-map texture (a RegisterTexture id, RGB = encoded normal). Applies to textured geometry (triangles/quads with UVs); overrides the procedural preset. Pass -1 to clear.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_mat_set_normal_map_texture", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_mat_set_normal_map_texture(SceneId scene, int id, int texId) { try { Get<Scene3D>((ulong)scene).MatSetNormalMapTexture(id, texId); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>0 = sharp mirror / clear glass, 1 = fully rough.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_mat_set_roughness", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_mat_set_roughness(SceneId scene, int id, double rough) { try { Get<Scene3D>((ulong)scene).MatSetRoughness(id, rough); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Optional albedo texture (a RegisterTexture id), sampled by uv. -1 = none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_mat_set_texture", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_mat_set_texture(SceneId scene, int id, int texId) { try { Get<Scene3D>((ulong)scene).MatSetTexture(id, texId); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>&quot;diffuse&quot; | &quot;metal&quot; | &quot;glass&quot; | &quot;emissive&quot;.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_mat_set_type", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_mat_set_type(SceneId scene, int id, byte* type) { try { Get<Scene3D>((ulong)scene).MatSetType(id, Text(type)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>bracket scenery work during an allocation interval, negative to begin.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_measure_residency", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_measure_residency(SceneId scene, int adds) { try { Get<Scene3D>((ulong)scene).MeasureResidency(adds); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Move a post pass to a one-based list position, preserving its phase.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_move_post_pass", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_move_post_pass(SceneId scene, byte* name, int position) { try { Get<Scene3D>((ulong)scene).MovePostPass(Text(name), position); return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_needs_texture_reload", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_needs_texture_reload(SceneId scene) { try { return Get<Scene3D>((ulong)scene).NeedsTextureReload() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Create a material (default: diffuse mid-grey); returns its id.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_new_material", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_new_material(SceneId scene, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).NewMaterial(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Create an empty object; returns its id (0 after Dispose). Visible by default, opaque pass.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_new_object", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_new_object(SceneId scene, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).NewObject(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Create a particle system and return its handle (-1 after Dispose).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_new_particle_system", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_new_particle_system(SceneId scene, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).NewParticleSystem(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_add_quad_flat", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_add_quad_flat(SceneId scene, int id, double x0, double y0, double z0, double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3) { try { Get<Scene3D>((ulong)scene).ObjAddQuadFlat(id, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_add_quad_tex", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_add_quad_tex(SceneId scene, int id, double x0, double y0, double z0, double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3, int texId, double uMax, double vMax, double shade) { try { Get<Scene3D>((ulong)scene).ObjAddQuadTex(id, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3, texId, uMax, vMax, shade); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Add a billboarded 2D sprite (2D-in-3D) to an object: an alpha-textured quad of world size w×h standing with its foot at (cx,cy,cz), drawn from the sprite registered as spriteId (RGBA — e.g.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_add_sprite", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_add_sprite(SceneId scene, int id, double cx, double cy, double cz, double w, double h, int spriteId, int billboard, int cutout) { try { Get<Scene3D>((ulong)scene).ObjAddSprite(id, cx, cy, cz, w, h, spriteId, billboard, cutout); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Add a sprite drawn on an EXPLICIT world quad given by its four corners (winding 0→1→2→3, UVs (0,1)(1,1)(1,0)(0,0)).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_add_sprite_quad", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_add_sprite_quad(SceneId scene, int id, double x0, double y0, double z0, double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3, int spriteId, int cutout) { try { Get<Scene3D>((ulong)scene).ObjAddSpriteQuad(id, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3, spriteId, cutout); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_add_tri_tex", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_add_tri_tex(SceneId scene, int id, double x0, double y0, double z0, double u0, double v0, double x1, double y1, double z1, double u1, double v1, double x2, double y2, double z2, double u2, double v2, int texId, double shade) { try { Get<Scene3D>((ulong)scene).ObjAddTriTex(id, x0, y0, z0, u0, v0, x1, y1, z1, u1, v1, x2, y2, z2, u2, v2, texId, shade); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Clear an object&apos;s primitives so it can be refilled (kind resets; automatic bounds restart).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_begin", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_begin(SceneId scene, int id) { try { Get<Scene3D>((ulong)scene).ObjBegin(id); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_clear_transform", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_clear_transform(SceneId scene, int id) { try { Get<Scene3D>((ulong)scene).ObjClearTransform(id); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Defer an opaque object until after the opaque post chain.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_after_opaque", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_after_opaque(SceneId scene, int id, int enabled) { try { Get<Scene3D>((ulong)scene).ObjSetAfterOpaque(id, enabled != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Draws the object&apos;s sprites after the post passes: unlit, still depth-tested.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_after_post", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_after_post(SceneId scene, int id, int on) { try { Get<Scene3D>((ulong)scene).ObjSetAfterPost(id, on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Axis-aligned bounds in the object&apos;s own space (its Transform moves them), used for behind-camera culling, the render distance and depth sorting.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_bounds", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_bounds(SceneId scene, int id, double minX, double minY, double minZ, double maxX, double maxY, double maxZ) { try { Get<Scene3D>((ulong)scene).ObjSetBounds(id, minX, minY, minZ, maxX, maxY, maxZ); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Whether this object casts into the sun shadow map (default true): its billboard sprites, and its quads and triangles when it is lit and opaque.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_cast_shadow", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_cast_shadow(SceneId scene, int id, int on) { try { Get<Scene3D>((ulong)scene).ObjSetCastShadow(id, on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Flat albedo OVERRIDE: replace the object&apos;s material/texture colour with (r,g,b) before lighting (it still shades). Pass r&lt;0 to clear. Used to recolour a single routed GLB part (e.g. blue cab → red).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_color", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_color(SceneId scene, int id, double r, double g, double b) { try { Get<Scene3D>((ulong)scene).ObjSetColor(id, r, g, b); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Per-object GPU depth bias (polygon offset).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_depth_bias", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_depth_bias(SceneId scene, int id, double bias) { try { Get<Scene3D>((ulong)scene).ObjSetDepthBias(id, bias); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Emissive add for an object&apos;s surfaces: col += base * (r,g,b).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_emissive", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_emissive(SceneId scene, int id, double r, double g, double b) { try { Get<Scene3D>((ulong)scene).ObjSetEmissive(id, r, g, b); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Per-pixel Schlick fresnel reflectivity for a screen-tex mirror surface (water): grazing views mirror fully, top-down shows the water colour. f0 ≈ 0.04 for water. Negative disables (legacy per-vertex shade reflectivity).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_fresnel", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_fresnel(SceneId scene, int id, double f0) { try { Get<Scene3D>((ulong)scene).ObjSetFresnel(id, f0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The layers an object is in, one bit each. 1 at first.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_layers", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_layers(SceneId scene, int id, double mask) { try { Get<Scene3D>((ulong)scene).ObjSetLayers(id, mask); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Exempt an object from forward lighting (renders at its baked shade only) — e.g. the voxel torch posts, which are the light sources themselves.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_lit", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_lit(SceneId scene, int id, int lit) { try { Get<Scene3D>((ulong)scene).ObjSetLit(id, lit != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Meshes of an object by its size in the picture: mesh, size, mesh, size and so on, the finest first.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_lods", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_lods(SceneId scene, int id, byte* lods_json) { try { Get<Scene3D>((ulong)scene).ObjSetLods(id, Json(lods_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Give an object a material: a number or what CreateMaterial returned. -1 or none: none, or what its model file has.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_material", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_material(SceneId scene, int id, int matId) { try { Get<Scene3D>((ulong)scene).ObjSetMaterial(id, matId); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_scene_obj_set_material")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_material_material", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_material_material(SceneId scene, int id, MaterialId material) { try { Get<Scene3D>((ulong)scene).ObjSetMaterial(id, GetOrNull<Material>((ulong)material)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[VariantOf("opdk_scene_obj_set_material")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_material_material_part", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_material_material_part(SceneId scene, int id, MaterialId material, int part) { try { Get<Scene3D>((ulong)scene).ObjSetMaterial(id, GetOrNull<Material>((ulong)material), part); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The same for one part of a mesh, counted from 0.</summary>
	[VariantOf("opdk_scene_obj_set_material")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_material_part", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_material_part(SceneId scene, int id, int matId, int part) { try { Get<Scene3D>((ulong)scene).ObjSetMaterial(id, matId, part); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Show a mesh in an object, in place of its primitives. none empties the object.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_mesh", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_mesh(SceneId scene, int id, MeshId mesh) { try { Get<Scene3D>((ulong)scene).ObjSetMesh(id, GetOrNull<SceneMesh>((ulong)mesh)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Mark this object as a planar group facing (nx,ny,nz); it&apos;s skipped when the camera is on its back side (axis-aligned back-face culling). Pass 0,0,0 to disable.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_normal", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_normal(SceneId scene, int id, double nx, double ny, double nz) { try { Get<Scene3D>((ulong)scene).ObjSetNormal(id, nx, ny, nz); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Mark an object as an overlay: drawn last, over a freshly-cleared depth buffer, so it always renders on top of the world (first-person weapon viewmodels).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_overlay", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_overlay(SceneId scene, int id, int on) { try { Get<Scene3D>((ulong)scene).ObjSetOverlay(id, on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>One value of the material&apos;s params for this object alone: 1 to 4 numbers, or a table of them. None: back to the material&apos;s.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_param", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_param(SceneId scene, int id, byte* name, [Usual(null)] byte* x_json, [Usual(null)] byte* y_json, [Usual(null)] byte* z_json, [Usual(null)] byte* w_json) { try { Get<Scene3D>((ulong)scene).ObjSetParam(id, Text(name), Json(x_json), Json(y_json), Json(z_json), Json(w_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Place an object relative to another one: its transform counts in the space of parent, and it hides with it. none, 0 or -1: no parent, the object stays where it is.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_parent", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_parent(SceneId scene, int id, [Usual(null)] byte* parent_json) { try { Get<Scene3D>((ulong)scene).ObjSetParent(id, Json(parent_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>pass 0 = opaque (drawn front→back), 1 = transparent (back→front). r,g,b,a is the colour used by flat-quad objects.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_pass", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_pass(SceneId scene, int id, int pass, double r, double g, double b, int a) { try { Get<Scene3D>((ulong)scene).ObjSetPass(id, pass, r, g, b, a); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Override opaque alpha until the opaque passes consume it, 255 to reset.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_post_mask", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_post_mask(SceneId scene, int id, int value) { try { Get<Scene3D>((ulong)scene).ObjSetPostMask(id, value); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Sample this object&apos;s texture by screen pixel instead of UV.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_screen_tex", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_screen_tex(SceneId scene, int id, int on) { try { Get<Scene3D>((ulong)scene).ObjSetScreenTex(id, on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Animated distortion of a screen-tex (mirror) surface&apos;s sampling — water reflection ripple. amp = max offset in RTT pixels (0 = off), freq = world-space wave frequency, speed = animation rate (uses SetTime&apos;s clock).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_screen_tex_ripple", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_screen_tex_ripple(SceneId scene, int id, double amp, double freq, double speed) { try { Get<Scene3D>((ulong)scene).ObjSetScreenTexRipple(id, amp, freq, speed); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Scene light share on the object&apos;s sprites, 0..1; 0 (default) = own colours.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_sprite_light", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_sprite_light(SceneId scene, int id, double amount) { try { Get<Scene3D>((ulong)scene).ObjSetSpriteLight(id, amount); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_sprite_sway", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_sprite_sway(SceneId scene, int id, double amp, double speed) { try { Get<Scene3D>((ulong)scene).ObjSetSpriteSway(id, amp, speed); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Set the object tag and optional local bounds origin as a fraction of height.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_style_tag", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_style_tag(SceneId scene, int id, int tag, [Usual(-1)] double anchor) { try { Get<Scene3D>((ulong)scene).ObjSetStyleTag(id, tag, anchor); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Attach a CUSTOM fragment shader to a screen-tex surface.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_surface_shader", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_surface_shader(SceneId scene, int id, byte* fragSrc) { try { Get<Scene3D>((ulong)scene).ObjSetSurfaceShader(id, Text(fragSrc)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>With options: space = &quot;display&quot; (default) or &quot;linear&quot;, what the shader gives.</summary>
	[VariantOf("opdk_scene_obj_set_surface_shader")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_surface_shader_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_surface_shader_options(SceneId scene, int id, byte* fragSrc, byte* options_json) { try { Get<Scene3D>((ulong)scene).ObjSetSurfaceShader(id, Text(fragSrc), Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>uTex2 of a custom surface shader; negative = none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_surface_texture2", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_surface_texture2(SceneId scene, int id, int texId) { try { Get<Scene3D>((ulong)scene).ObjSetSurfaceTexture2(id, texId); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Terrain program maps for a splat object; negative id = none, both = plain splat shading. Normal RGB = n * 0.5 + 0.5 (y up), tint 128 = unchanged; uv = world xz / mapSize.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_terrain_maps", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_terrain_maps(SceneId scene, int id, int normalTex, int tintTex, double mapSize) { try { Get<Scene3D>((ulong)scene).ObjSetTerrainMaps(id, normalTex, tintTex, mapSize); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>TERRAIN SPLAT shading for an object (the terrain floor): the GPU blends four layer textures per PIXEL by the weight sprite (an ARGB image, R/G/B/A = layer 1..4 — see Splatmap.RegisterSprite), so painted paths/beaches feather smoothly instead of cutting at quad edges.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_terrain_splat", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_terrain_splat(SceneId scene, int id, int splatSpriteId, int tex1, int tex2, int tex3, int tex4, double worldW, double worldH, double uvScale) { try { Get<Scene3D>((ulong)scene).ObjSetTerrainSplat(id, splatSpriteId, tex1, tex2, tex3, tex4, worldW, worldH, uvScale); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Per-channel colour multiply for an object&apos;s textured surfaces (1,1,1 = none). Cheap way to flash/tint a model (e.g. a hurt enemy red).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_tint", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_tint(SceneId scene, int id, double r, double g, double b) { try { Get<Scene3D>((ulong)scene).ObjSetTint(id, r, g, b); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Optional model matrix (Lua table of 16 numbers, row-major). none/empty = identity.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_transform", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_transform(SceneId scene, int id, byte* m_json) { try { Get<Scene3D>((ulong)scene).ObjSetTransform(id, Json(m_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Fast per-frame transform setter: 16 row-major doubles, no Lua-table marshaling and no per-call allocation (reuses the object&apos;s matrix array). Use this on the hot path instead of Int32,System, which boxes a Table and allocates every call.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_transform16", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_transform16(SceneId scene, int id, double m0, double m1, double m2, double m3, double m4, double m5, double m6, double m7, double m8, double m9, double m10, double m11, double m12, double m13, double m14, double m15) { try { Get<Scene3D>((ulong)scene).ObjSetTransform16(id, m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Scroll an object&apos;s texture: uv moves by (du, dv) per second of the shader clock (SetTime), on the textured quads and triangles of both rasterizers. 0, 0 = still (default; non-zero keeps the object out of the static merge).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_uv_scroll", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_uv_scroll(SceneId scene, int id, double du, double dv) { try { Get<Scene3D>((ulong)scene).ObjSetUVScroll(id, du, dv); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Wobble an object&apos;s texture (liquids): uv shifts by up to amp along two crossed world-space waves of frequency freq, animated by the shader clock. Per pixel on the GPU, per vertex on the CPU. 0 amplitude = off (default).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_uv_warp", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_uv_warp(SceneId scene, int id, double amp, double freq) { try { Get<Scene3D>((ulong)scene).ObjSetUVWarp(id, amp, freq); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_visible", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_visible(SceneId scene, int id, int v) { try { Get<Scene3D>((ulong)scene).ObjSetVisible(id, v != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Depth tint for a screen-tex water surface: the per-vertex shade slot (0..1) lerps the under-mirror colour from the object&apos;s base colour (shallow) to this deep colour.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_water_colors", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_water_colors(SceneId scene, int id, double dr, double dg, double db) { try { Get<Scene3D>((ulong)scene).ObjSetWaterColors(id, dr, dg, db); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>X-RAY silhouette for a sprite object: where its billboards are OCCLUDED by world geometry they re-draw as a faint ghost (depth-greater pass at this alpha, 0..1; 0 = off).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_set_xray", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_set_xray(SceneId scene, int id, double alpha) { try { Get<Scene3D>((ulong)scene).ObjSetXray(id, alpha); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Append a flat triangle mesh on a slope. c and s are scaled yaw cosine and sine.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_obj_stamp_triangles", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_obj_stamp_triangles(SceneId scene, int id, int source, double x, double y, double z, double c, double s, double height, double dx, double dz, double shade) { try { Get<Scene3D>((ulong)scene).ObjStampTriangles(id, source, x, y, z, c, s, height, dx, dz, shade); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>compact pending uploads and release duplicate preload references under the loading cover.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_pack_cold_images", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_pack_cold_images(SceneId scene) { try { Get<Scene3D>((ulong)scene).PackColdImages(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>capture only, sample private bytes around one 64 MiB upload and deletion on the render thread.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_probe_texture_memory", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_probe_texture_memory(SceneId scene, byte* buffer, int size) { try { return Copy(Get<Scene3D>((ulong)scene).ProbeTextureMemory(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Project a world point to screen pixels using the scene camera: returns (sx, sy, inFront). inFront is false when the point is behind the near plane.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_project", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_project(SceneId scene, double wx, double wy, double wz, [Out] double* value1, [Out] double* value2, [Out] [YesNo] int* value3) { try { var result_ = Get<Scene3D>((ulong)scene).Project(wx, wy, wz); *Need(value1) = result_.Item1; *Need(value2) = result_.Item2; *Need(value3) = result_.Item3 ? 1 : 0; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Emit count particles from (x,y,z) in random directions (biased toward dir if its length &gt; 0) at up to speed, with colour jitter and per-particle life variation. A one-call helper for impacts / puffs / muzzle flashes.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_ps_burst", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_ps_burst(SceneId scene, int id, double x, double y, double z, int count, double dirX, double dirY, double dirZ, double spread, double speed, double r, double g, double b, double colorJitter, double a0, double size0, double size1, double life, double lifeVar, double gravity, double drag, int additive) { try { Get<Scene3D>((ulong)scene).PsBurst(id, x, y, z, count, dirX, dirY, dirZ, spread, speed, r, g, b, colorJitter, a0, size0, size1, life, lifeVar, gravity, drag, additive); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Remove all live particles from a system.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_ps_clear", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_ps_clear(SceneId scene, int id) { try { Get<Scene3D>((ulong)scene).PsClear(id); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Live particle count (e.g. to know when an effect has finished).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_ps_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_ps_count(SceneId scene, int id, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).PsCount(id); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Emit one particle. Colour r,g,b are 0-255; a0 is start opacity 0-1; size0→size1 is the billboard size (world units) over its life; additive!=0 glows (else alpha-blends).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_ps_emit", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_ps_emit(SceneId scene, int id, double x, double y, double z, double vx, double vy, double vz, double r, double g, double b, double a0, double size0, double size1, double life, double gravity, double drag, int additive) { try { Get<Scene3D>((ulong)scene).PsEmit(id, x, y, z, vx, vy, vz, r, g, b, a0, size0, size1, life, gravity, drag, additive); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Max live particles a system will hold (default 4000). Raise it for heavy showcases; extra emits beyond the cap are dropped.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_ps_set_cap", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_ps_set_cap(SceneId scene, int id, int cap) { try { Get<Scene3D>((ulong)scene).PsSetCap(id, cap); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Multiply the light of a system&apos;s particles, 0 to 1000 (default 1). Only in scenes with a tone curve, exposure or linear light.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_ps_set_gain", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_ps_set_gain(SceneId scene, int id, double k) { try { Get<Scene3D>((ulong)scene).PsSetGain(id, k); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Size/fade CURVES for particles emitted next. sizeCurve: 0 linear, 1 ease-out, 2 pop (grow then shrink). fadeCurve: 0 linear, 1 smooth in/out, 2 flash (bright pop, long tail). The flat linear defaults match the old behaviour.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_ps_set_next_curves", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_ps_set_next_curves(SceneId scene, int id, int sizeCurve, int fadeCurve) { try { Get<Scene3D>((ulong)scene).PsSetNextCurves(id, sizeCurve, fadeCurve); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Billboard SPIN for particles emitted next: start angle (deg; &lt; 0 = random per particle) + spin rate (deg/s; bursts randomize magnitude ±50% and sign per particle). Tumbling leaves / sakura petals / debris. 0,0 = off (default).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_ps_set_next_rotation", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_ps_set_next_rotation(SceneId scene, int id, double rotDeg, double rotVelDegPerSec) { try { Get<Scene3D>((ulong)scene).PsSetNextRotation(id, rotDeg, rotVelDegPerSec); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Stamp this sprite onto particles emitted next into the system (-1 = flat square).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_ps_set_sprite", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_ps_set_sprite(SceneId scene, int id, int spriteId) { try { Get<Scene3D>((ulong)scene).PsSetSprite(id, spriteId); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Advance a system&apos;s simulation by dt seconds (gravity, drag, motion, ageing).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_ps_update", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_ps_update(SceneId scene, int id, double dt) { try { Get<Scene3D>((ulong)scene).PsUpdate(id, dt); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Frees all model textures; only with no model objects left. Register restores them.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_purge_model_textures", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_purge_model_textures(SceneId scene) { try { Get<Scene3D>((ulong)scene).PurgeModelTextures(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Make the environment&apos;s picture again, a part each frame.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_refresh_environment", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_refresh_environment(SceneId scene) { try { Get<Scene3D>((ulong)scene).RefreshEnvironment(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Capture a Texture&apos;s pixels as a particle sprite, so any drawn/loaded image can be used as a particle (main-thread; one-off at load).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_register_sprite_from_texture", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_register_sprite_from_texture(SceneId scene, int spriteId, PictureId tex) { try { Get<Scene3D>((ulong)scene).RegisterSpriteFromTexture(spriteId, Get<Texture>((ulong)tex)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_register_texture", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_register_texture(SceneId scene, int id, byte* pixels_json, int w, int h) { try { Get<Scene3D>((ulong)scene).RegisterTexture(id, Json(pixels_json), w, h); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Register a texture for the rasterizer from an existing Texture by reading its pixels back from the GPU (alpha is dropped — the rasterizer treats textures as opaque). One-off cost; call at load time, not per frame.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_register_texture_from_image", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_register_texture_from_image(SceneId scene, int id, PictureId tex) { try { Get<Scene3D>((ulong)scene).RegisterTextureFromImage(id, Get<Texture>((ulong)tex)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Register texture id as a recolour of the registered texture srcId: every texel takes the colour (r, g, b 0..255) scaled by how bright it is against the source&apos;s average, so the grain stays and the average becomes the colour.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_register_texture_tinted", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_register_texture_tinted(SceneId scene, int id, int srcId, int r, int g, int b) { try { Get<Scene3D>((ulong)scene).RegisterTextureTinted(id, srcId, r, g, b); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Reads the file of a material and its pictures again. False when the file is missing.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_reload_material", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_reload_material(SceneId scene, MaterialId material) { try { return Get<Scene3D>((ulong)scene).ReloadMaterial(Get<Material>((ulong)material)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Delete a pass and its inputs.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_remove_post_pass", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_remove_post_pass(SceneId scene, byte* name) { try { Get<Scene3D>((ulong)scene).RemovePostPass(Text(name)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Clear depth (raster) / reset accumulation (raytrace) as needed, then render every visible object with the active renderer. Does not touch the colour buffer&apos;s background (draw your sky/clear first) and does not Upload (call Upload after).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_render", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_render(SceneId scene) { try { Get<Scene3D>((ulong)scene).Render(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_render_view", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_render_view(SceneId scene, int texId, double cx, double cy, double cz, double yawDeg, double pitchDeg, double fovDeg, int clr, int clg, int clb, int flipX) { try { Get<Scene3D>((ulong)scene).RenderView(texId, cx, cy, cz, yawDeg, pitchDeg, fovDeg, clr, clg, clb, flipX); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Render the scene from any camera into texture texId (reduced res per SetReflectionScale), for portals, mirrors and monitors.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_render_view_ex", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_render_view_ex(SceneId scene, int texId, double ex, double ey, double ez, double fx, double fy, double fz, double ux, double uy, double uz, double fovDeg, int mirrored, double cpx, double cpy, double cpz, double cnx, double cny, double cnz, double sx0, double sy0, double sx1, double sy1, int clr, int clg, int clb) { try { Get<Scene3D>((ulong)scene).RenderViewEx(texId, ex, ey, ez, fx, fy, fz, ux, uy, uz, fovDeg, mirrored, cpx, cpy, cpz, cnx, cny, cnz, sx0, sy0, sx1, sy1, clr, clg, clb); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Render the scene&apos;s TRUE planar reflection about the plane through (px,py,pz) with normal (nx,ny,nz) into texture texId (reduced res per SetReflectionScale).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_render_view_reflect", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_render_view_reflect(SceneId scene, int texId, double px, double py, double pz, double nx, double ny, double nz, int clr, int clg, int clb) { try { Get<Scene3D>((ulong)scene).RenderViewReflect(texId, px, py, pz, nx, ny, nz, clr, clg, clb); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Global ambient light (linear, added to every lit face so nothing is pure black).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_ambient", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_ambient(SceneId scene, double r, double g, double b) { try { Get<Scene3D>((ulong)scene).SetAmbient(r, g, b); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Less ambient light in corners, for materials: radius (world units), strength, quality, plain = also for lit objects without a material. none or false: off.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_ambient_occlusion", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_ambient_occlusion(SceneId scene, byte* options_json) { try { Get<Scene3D>((ulong)scene).SetAmbientOcclusion(Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Edge smoothing: false or &quot;none&quot;, true or &quot;fxaa&quot;, &quot;msaa2&quot;, &quot;msaa4&quot;, &quot;taa&quot;. sharpness 0 to 1, for &quot;taa&quot;. Returns the mode in use.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_antialias", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_antialias(SceneId scene, byte* mode_json, [Usual(0.3)] double sharpness, byte* buffer, int size) { try { return Copy(Get<Scene3D>((ulong)scene).SetAntialias(Json(mode_json), sharpness), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>No effect: models are always packed.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_bind_props", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_bind_props(SceneId scene, int enabled) { try { Get<Scene3D>((ulong)scene).SetBindProps(enabled != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Clear to black and suspend the GPU sky until restored or replaced. Off by default.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_black_sky", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_black_sky(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetBlackSky(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Look direction in degrees. Yaw turns about +Y; +pitch looks up (clamped ±89.9). Rebuilds the right/up/forward basis used by the rasterizer and Project.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_camera_angles", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_camera_angles(SceneId scene, double yawDeg, double pitchDeg) { try { Get<Scene3D>((ulong)scene).SetCameraAngles(yawDeg, pitchDeg); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Far plane in world units, up to 100000. 0 = automatic.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_camera_far", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_camera_far(SceneId scene, double distance) { try { Get<Scene3D>((ulong)scene).SetCameraFar(distance); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Vertical field of view in degrees; updates the projection scale.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_camera_fov", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_camera_fov(SceneId scene, double fovDeg) { try { Get<Scene3D>((ulong)scene).SetCameraFov(fovDeg); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The layers the camera and the views show. All at first.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_camera_layers", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_camera_layers(SceneId scene, double mask) { try { Get<Scene3D>((ulong)scene).SetCameraLayers(mask); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Near clip plane (camera-space z, at least 0.01: a nearer plane leaves the 24-bit depth buffer almost no precision a few units away).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_camera_near", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_camera_near(SceneId scene, double near) { try { Get<Scene3D>((ulong)scene).SetCameraNear(near); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Orthographic view, height in world units from the bottom to the top of the picture. 0 = perspective.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_camera_ortho", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_camera_ortho(SceneId scene, double height) { try { Get<Scene3D>((ulong)scene).SetCameraOrtho(height); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Eye position in world space.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_camera_position", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_camera_position(SceneId scene, double x, double y, double z) { try { Get<Scene3D>((ulong)scene).SetCameraPosition(x, y, z); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Tilt the camera about its view axis, in degrees, clockwise when positive. SetCameraAngles keeps it.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_camera_roll", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_camera_roll(SceneId scene, double deg) { try { Get<Scene3D>((ulong)scene).SetCameraRoll(deg); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_color", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_color(SceneId scene, float r, float g, float b) { try { Get<Scene3D>((ulong)scene).SetColor(r, g, b); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Colour grade folded into the diorama post pass: exposure multiply + per-channel tint (day/night mood — dusk oranges, night blues). 1,1,1,1 = neutral. Needs SetDiorama on.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_color_grade", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_color_grade(SceneId scene, double exposure, double r, double g, double b) { try { Get<Scene3D>((ulong)scene).SetColorGrade(exposure, r, g, b); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Short sun shadows where things touch: length and thickness (world units), strength, quality, plain as in SetAmbientOcclusion. none or false: off.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_contact_shadows", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_contact_shadows(SceneId scene, byte* options_json) { try { Get<Scene3D>((ulong)scene).SetContactShadows(Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>diorama &apos;diorama&apos; post grade (GPU rasterizer): a cheap screen-space tilt-shift (sharp middle band, blur to the top/bottom) + saturation/contrast/vignette + bloom.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_diorama", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_diorama(SceneId scene, int on, double tilt, double sat, double vig, [Usual(0)] double bloom) { try { Get<Scene3D>((ulong)scene).SetDiorama(on != 0, tilt, sat, vig, bloom); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Deprecated no-op (the old distance blur). Kept so older scripts don&apos;t break — use SetDiorama.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_distance_blur", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_distance_blur(SceneId scene, int on, double near, double far) { try { Get<Scene3D>((ulong)scene).SetDistanceBlur(on != 0, near, far); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Specialize dry terrain without clip planes.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_dry_terrain", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_dry_terrain(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetDryTerrain(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Light materials from a picture of the surroundings, none = off.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_environment", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_environment(SceneId scene, byte* options_json) { try { Get<Scene3D>((ulong)scene).SetEnvironment(Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>A number: multiply the light before the tone curve, 0 to 1000, 1 = off. A table: follow the brightness of the picture; it changes the settings it names: auto, min, max, key, speed, bias.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_exposure", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_exposure(SceneId scene, byte* value_json) { try { Get<Scene3D>((ulong)scene).SetExposure(Json(value_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Distance fog: pixels fade to (r,g,b) (0-255) between camera depths start and end. on=false disables.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_fog", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_fog(SceneId scene, int on, double r, double g, double b, double start, double end) { try { Get<Scene3D>((ulong)scene).SetFog(on != 0, r, g, b, start, end); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Fog colour by view direction, slot 0..5; slot 0 w above 0 = on.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_fog_sky", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_fog_sky(SceneId scene, int slot, double x, double y, double z, double w) { try { Get<Scene3D>((ulong)scene).SetFogSky(slot, x, y, z, w); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>drop CPU pixels two frames after GPU upload at or above minPixels (0 disables). reload on renderer switch.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_gpu_only_pixels", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_gpu_only_pixels(SceneId scene, int minPixels) { try { Get<Scene3D>((ulong)scene).SetGpuOnlyPixels(minPixels); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Measure the GPU time of each render pass, read some frames later without waiting. Off by default; needs a driver with timer queries.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_gpu_timers", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_gpu_timers(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetGpuTimers(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Reject empty and offscreen grass cards before shading. Off by default.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_grass_bounds", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_grass_bounds(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetGrassBounds(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Skip empty first-layer grass cells using the bound terrain splat. Pass none to disable.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_grass_cells", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_grass_cells(SceneId scene, SplatmapId layers) { try { Get<Scene3D>((ulong)scene).SetGrassCells(GetOrNull<Splatmap>((ulong)layers)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Share ambient and rim lighting across each rooted grass card.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_grass_light", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_grass_light(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetGrassLight(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Trim transparent margins on rooted grass. Enable before uploading the atlas.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_grass_trim", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_grass_trim(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetGrassTrim(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Set the cast-shadow light for ground-flat sprites (billboard mode 3): the horizontal direction the silhouette stretches in (dx,dz) and a length scale (≈ 1/tan(sun elevation)).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_ground_sprite_light", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_ground_sprite_light(SceneId scene, double dx, double dz, double lenScale) { try { Get<Scene3D>((ulong)scene).SetGroundSpriteLight(dx, dz, lenScale); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>scale receiver offsets by texel size and blend grass with terrain, both off by default.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_ground_style", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_ground_style(SceneId scene, int groundShadows, int blendGrass) { try { Get<Scene3D>((ulong)scene).SetGroundStyle(groundShadows != 0, blendGrass != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Fog that thins with height, on top of SetFog. Keys not named keep their value; none or false: off.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_height_fog", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_height_fog(SceneId scene, byte* values_json) { try { Get<Scene3D>((ulong)scene).SetHeightFog(Json(values_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>opt in to worker reloads, one outdoor retry per cover and sprite preloading.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_image_streaming", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_image_streaming(SceneId scene, int stream, int retry, int warm) { try { Get<Scene3D>((ulong)scene).SetImageStreaming(stream != 0, retry != 0, warm != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>No effect: models are always packed.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_indexed_props", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_indexed_props(SceneId scene, int enabled) { try { Get<Scene3D>((ulong)scene).SetIndexedProps(enabled != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Batch matching opaque bind poses in the extended world pass. Opt in before the first render.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_instance_props", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_instance_props(SceneId scene, int enabled) { try { Get<Scene3D>((ulong)scene).SetInstanceProps(enabled != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Limits of the lamp shadows: tiles (0 = none, a spot takes one, a point lamp six), size of the atlas, perFrame, softness, lightSize, contact. none: by the 3D quality.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_lamp_shadows", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_lamp_shadows(SceneId scene, byte* value_json) { try { Get<Scene3D>((ulong)scene).SetLampShadows(Json(value_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>update one light by zero-based insertion index since the last clear.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_light_color", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_light_color(SceneId scene, int index, double r, double g, double b, double intensity) { try { Get<Scene3D>((ulong)scene).SetLightColor(index, r, g, b, intensity); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Per-cell ranged point lights for terrain, EXT world program and grass tile. Off by default. Exact up to 8 lights per 8-unit cell.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_light_grid", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_light_grid(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetLightGrid(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Enable/disable the rasterizer&apos;s forward lighting (off by default; the raytracer has its own lighting). When on, faces are lit by the ambient + sun + point lights.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_lighting", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_lighting(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetLighting(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Light in linear light instead of display values. Light and glow numbers then count as linear. Off by default.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_linear_light", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_linear_light(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetLinearLight(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Fit and reuse the grid for bounded light sets. Off by default.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_local_light_cells", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_local_light_cells(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetLocalLightCells(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Count files whose path contains pathPart under their own keys in the memory reports. none removes the group.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_memory_group", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_memory_group(SceneId scene, byte* name, byte* pathPart) { try { Get<Scene3D>((ulong)scene).SetMemoryGroup(Text(name), TextOrNull(pathPart)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>opt in to file pixel release, fitted model arrays, upload trimming and map cache cleanup.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_memory_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_memory_options(SceneId scene, int pixels, int models, int uploads, int maps) { try { Get<Scene3D>((ulong)scene).SetMemoryOptions(pixels != 0, models != 0, uploads != 0, maps != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Join consecutive see-through quads with matching render state. On by default, same picture.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_merge_quads", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_merge_quads(SceneId scene, int enabled) { try { Get<Scene3D>((ulong)scene).SetMergeQuads(enabled != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Choose the renderer: &quot;raster&quot; (default) or &quot;raytrace&quot;/&quot;rt&quot; (path tracer). Switching drops any cached/accumulated state.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_mode", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_mode(SceneId scene, byte* mode) { try { Get<Scene3D>((ulong)scene).SetMode(Text(mode)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Blur along the motion of camera and objects: amount = share of the way in 1/60 s, length = longest blur as a share of the picture&apos;s height, quality. none or false: off.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_motion_blur", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_motion_blur(SceneId scene, byte* options_json) { try { Get<Scene3D>((ulong)scene).SetMotionBlur(Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_opacity", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_opacity(SceneId scene, float o) { try { Get<Scene3D>((ulong)scene).SetOpacity(o); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>park reloadable outdoor images while their layers are hidden, restoring under cover.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_outdoor_images", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_outdoor_images(SceneId scene, int visible) { try { Get<Scene3D>((ulong)scene).SetOutdoorImages(visible != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Toon OUTLINE for the rendered scene: silhouette ink of the given colour and pixel thickness with an anti-aliased rim. GPU scenes run it as a post shader; CPU scenes fall back to ApplyOutline after the raster. 0 thickness = off.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_outline", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_outline(SceneId scene, int r, int g, int b, double thicknessPx) { try { Get<Scene3D>((ulong)scene).SetOutline(r, g, b, thicknessPx); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Bind a registered texture to one post sampler, negative to detach.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_pass_texture", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_pass_texture(SceneId scene, byte* pass, byte* name, int texture) { try { Get<Scene3D>((ulong)scene).SetPassTexture(Text(pass), Text(name), texture); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Set a named float or vector on one post pass.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_pass_uniform", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_pass_uniform(SceneId scene, byte* pass, byte* name, double x, [Usual(double.NaN)] double y, [Usual(double.NaN)] double z, [Usual(double.NaN)] double w) { try { Get<Scene3D>((ulong)scene).SetPassUniform(Text(pass), Text(name), x, y, z, w); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The same from a table: source, phase, blend, scale, output (a target), inputs {sampler = target}, space (&quot;display&quot; or &quot;linear&quot;), uniforms {name = number or table}.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_post_pass", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_post_pass(SceneId scene, byte* name, byte* options_json) { try { Get<Scene3D>((ulong)scene).SetPostPass(Text(name), Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Add or replace a named full-screen shader at the opaque or final scene boundary.</summary>
	[VariantOf("opdk_scene_set_post_pass")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_post_pass_5", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_post_pass_5(SceneId scene, byte* name, byte* source, [Usual(1)] double scale, [Usual("replace")] byte* blend, [Usual("final")] byte* phase) { try { Get<Scene3D>((ulong)scene).SetPostPass(Text(name), Text(source), scale, Text(blend), Text(phase)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Attach a CUSTOM full-screen post-process fragment shader (GPU rasterizer).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_post_shader", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_post_shader(SceneId scene, byte* fragSrc) { try { Get<Scene3D>((ulong)scene).SetPostShader(Text(fragSrc)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Set uUser[slot] (slot 0..3) for the custom post shader.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_post_uniform", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_post_uniform(SceneId scene, int slot, double x, double y, double z, double w) { try { Get<Scene3D>((ulong)scene).SetPostUniform(slot, x, y, z, w); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Debug GPU timing: glFinish after each Render pass, durations for GetProfile. Off by default.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_profile", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_profile(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetProfile(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>true (default): SetProfile waits for the GPU per pass; false: CPU submit time only.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_profile_sync", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_profile_sync(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetProfileSync(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Reuse static model bounds for view and shadow culling. On by default, same picture.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_prop_bounds", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_prop_bounds(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetPropBounds(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Rays for one part of the light: &quot;occlusion&quot;, &quot;shadow&quot;, &quot;lampShadow&quot;, &quot;reflection&quot; or &quot;bounce&quot;. Options: quality, budgetMs and those of the effect. none or false: off. Without compute shaders nothing changes.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_ray_effect", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_ray_effect(SceneId scene, byte* effect, [Usual(null)] byte* options_json) { try { Get<Scene3D>((ulong)scene).SetRayEffect(Text(effect), Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>One path tracer setting.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_raytrace_setting", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_raytrace_setting(SceneId scene, byte* name, byte* value_json) { try { Get<Scene3D>((ulong)scene).SetRaytraceSetting(Text(name), Json(value_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Route Int32,System re-renders through the GPU off-screen pass instead of the CPU rasterizer (much faster; each texId gets its own FBO). Off by default — existing stages keep the proven CPU path; the OWM3d water opts in.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_reflection_gpu", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_reflection_gpu(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetReflectionGpu(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Resolution of reflection/portal re-renders relative to the main view: 0=full, 1=half (default, ¼ the work), 2=quarter (1/16). Higher = faster, blockier reflections.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_reflection_scale", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_reflection_scale(SceneId scene, int shift) { try { Get<Scene3D>((ulong)scene).SetReflectionScale(shift); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Bound a GPU mirror to a normalized top-left rectangle. Full screen disables it.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_reflection_window", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_reflection_window(SceneId scene, double left, double top, double right, double bottom) { try { Get<Scene3D>((ulong)scene).SetReflectionWindow(left, top, right, bottom); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Cull objects whose bounds lie entirely beyond this distance from the camera (0 = unlimited). Lowers the drawn geometry for big worlds.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_render_distance", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_render_distance(SceneId scene, double d) { try { Get<Scene3D>((ulong)scene).SetRenderDistance(d); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Render the 3D view at scale (0.25 to 1) of its usual pixel size (the size the scene was made with, times the game&apos;s render scale) and present it at the same logical size, upscaled: fewer pixels to fill on a weak GPU.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_render_scale", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_render_scale(SceneId scene, double scale, [Usual(null)] byte* filter, [Usual(2)] double sharpness) { try { Get<Scene3D>((ulong)scene).SetRenderScale(scale, TextOrNull(filter), sharpness); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>opt in per scene to capture, pose sharing, geometry release, texture sizing and aggressive compaction.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_residency_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_residency_options(SceneId scene, int details, int share, int release, int fit, int compact) { try { Get<Scene3D>((ulong)scene).SetResidencyOptions(details != 0, share != 0, release != 0, fit != 0, compact != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Specialize dry untagged geometry. Tagged objects use the full program. Off by default.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_room_shader", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_room_shader(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetRoomShader(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Use early depth testing for fully opaque room passes. Off by default.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_room_solids", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_room_solids(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetRoomSolids(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_scale", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_scale(SceneId scene, float sx, float sy) { try { Get<Scene3D>((ulong)scene).SetScale(sx, sy); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Materials reflect what is in the picture, elsewhere the probes and the environment stay: length and thickness (world units), roughness from which on nothing is reflected, strength, quality. Auto is off below &quot;high&quot;. none or false: off.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_screen_reflections", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_screen_reflections(SceneId scene, byte* options_json) { try { Get<Scene3D>((ulong)scene).SetScreenReflections(Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Half-extent (world units) of the sun shadow map&apos;s box around the focus. Smaller = sharper shadows over a tighter area (e.g. small iso maps want ~18); default 60.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_shadow_area", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_shadow_area(SceneId scene, double half) { try { Get<Scene3D>((ulong)scene).SetShadowArea(half); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Sun shadows of the GPU rasterizer in 1 to 4 maps, near ones sharper.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_shadow_cascades", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_shadow_cascades(SceneId scene, byte* value_json) { try { Get<Scene3D>((ulong)scene).SetShadowCascades(Json(value_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>soft: radius in shadow texels (0 = four-tap); fade: fading share of the half extent (0 = hard). Either above 0 uses the EXT world program.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_shadow_filter", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_shadow_filter(SceneId scene, double soft, double fade) { try { Get<Scene3D>((ulong)scene).SetShadowFilter(soft, fade); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Centre the sun shadow map on this world point (normally the player) each frame, so the limited-coverage depth map always covers the action.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_shadow_focus", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_shadow_focus(SceneId scene, double x, double y, double z) { try { Get<Scene3D>((ulong)scene).SetShadowFocus(x, y, z); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Enable sun shadow MAPPING on the GPU rasterizer: a depth pass from the sun (terrain + objects + the sun-facing character silhouettes) sampled in a SEPARATE lit-shader VARIANT.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_shadows", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_shadows(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetShadows(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Sky/ambient gradient (linear 0-1 rgb) from horizon-up t** to horizon-down b**, scaled by strength. Lights the path tracer when rays escape; set strength 0 for a black studio.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_sky", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_sky(SceneId scene, double tr, double tg, double tb, double br, double bg, double bb, double strength) { try { Get<Scene3D>((ulong)scene).SetSky(tr, tg, tb, br, bg, bb, strength); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Horizon and zenith colours, 0..1, for surface shaders (uSkyHor, uSkyZen).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_sky_colors", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_sky_colors(SceneId scene, double hr, double hg, double hb, double zr, double zg, double zb) { try { Get<Scene3D>((ulong)scene).SetSkyColors(hr, hg, hb, zr, zg, zb); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Attach a full-screen SKY fragment shader, drawn into the canvas before the 3D pass (same source rules as System: full GLSL ES 3.00 source, or a main() body that uses the prelude&apos;s uRes/uTime/uUser[8] — no uTex; the sky has no input image).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_sky_shader", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_sky_shader(SceneId scene, byte* fragSrc) { try { Get<Scene3D>((ulong)scene).SetSkyShader(Text(fragSrc)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>With options: space = &quot;display&quot; (default) or &quot;linear&quot;, what the shader gives; opaque = true when it always writes alpha 1.</summary>
	[VariantOf("opdk_scene_set_sky_shader")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_sky_shader_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_sky_shader_options(SceneId scene, byte* fragSrc, byte* options_json) { try { Get<Scene3D>((ulong)scene).SetSkyShader(Text(fragSrc), Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Set uUser[slot] (slot 0..7) for the sky shader.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_sky_uniform", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_sky_uniform(SceneId scene, int slot, double x, double y, double z, double w) { try { Get<Scene3D>((ulong)scene).SetSkyUniform(slot, x, y, z, w); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Sprite filter: &quot;nearest&quot; (default), &quot;linear&quot;, &quot;mipmap&quot; (keeps cut-out cover), &quot;aniso&quot;.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_sprite_filter", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_sprite_filter(SceneId scene, int id, byte* mode) { try { Get<Scene3D>((ulong)scene).SetSpriteFilter(id, Text(mode)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Sprites nearer than dist dissolve; 0 (default) = off. Above 0 uses the EXT world program.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_sprite_near_fade", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_sprite_near_fade(SceneId scene, double dist) { try { Get<Scene3D>((ulong)scene).SetSpriteNearFade(dist); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>bind a foliage normal texture to a sprite, negative or unset disables it.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_sprite_normal_map", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_sprite_normal_map(SceneId scene, int id, int normalId) { try { Get<Scene3D>((ulong)scene).SetSpriteNormalMap(id, normalId); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Register a particle sprite from a Lua array of ARGB ints (1-based, length w*h).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_sprite_rgba", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_sprite_rgba(SceneId scene, int spriteId, byte* px_json, int w, int h) { try { Get<Scene3D>((ulong)scene).SetSpriteRGBA(spriteId, Json(px_json), w, h); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Replace a lighting function body or the globals for one shader target, empty to reset. shadow false: a Bend hook leaves the shadows where they are.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_style_hook", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_style_hook(SceneId scene, byte* target, byte* hook, byte* body, [Usual(1)] int shadow) { try { Get<Scene3D>((ulong)scene).SetStyleHook(Text(target), Text(hook), Text(body), shadow != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Bind a registered texture to a lighting sampler, negative to detach.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_style_texture", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_style_texture(SceneId scene, byte* name, int texture) { try { Get<Scene3D>((ulong)scene).SetStyleTexture(Text(name), texture); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Set a named float or vector shared by the scene&apos;s lighting hooks.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_style_uniform", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_style_uniform(SceneId scene, byte* name, double x, [Usual(double.NaN)] double y, [Usual(double.NaN)] double z, [Usual(double.NaN)] double w) { try { Get<Scene3D>((ulong)scene).SetStyleUniform(Text(name), x, y, z, w); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Directional &quot;sun&quot;: (dx,dy,dz) is the direction TO the sun (auto-normalised), colour (r,g,b) × brightness. Cheap — one dot product per face, gated by each face&apos;s sky exposure. Animate it for a day/night cycle. Set colour to 0 to disable.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_sun", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_sun(SceneId scene, double dx, double dy, double dz, double r, double g, double b) { try { Get<Scene3D>((ulong)scene).SetSun(dx, dy, dz, r, g, b); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>What bakes hold of the sun: &quot;mixed&quot; (bounced light, default), &quot;baked&quot; (all of it) or &quot;live&quot; (nothing). degrees: its size, softness of baked shadows.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_sun_mode", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_sun_mode(SceneId scene, byte* mode, [Usual(1)] double degrees) { try { Get<Scene3D>((ulong)scene).SetSunMode(Text(mode), degrees); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Check world-space quad groups before submitting two-texture surfaces. On by default, same picture.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_surface_bounds", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_surface_bounds(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetSurfaceBounds(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Set uUser[slot] (slot 0..3) shared by every custom surface shader.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_surface_uniform", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_surface_uniform(SceneId scene, int slot, double x, double y, double z, double w) { try { Get<Scene3D>((ulong)scene).SetSurfaceUniform(slot, x, y, z, w); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Changes the given values of a terrain, the others stay.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_terrain", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_terrain(SceneId scene, int id, byte* values_json) { try { Get<Scene3D>((ulong)scene).SetTerrain(id, Json(values_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>upload four corners and one normal per terrain cell. off by default.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_terrain_cells", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_terrain_cells(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetTerrainCells(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Terrain program setting, shared by all terrain objects; shares 0..1.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_terrain_param", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_terrain_param(SceneId scene, byte* name, double x, double y, double z, double w) { try { Get<Scene3D>((ulong)scene).SetTerrainParam(Text(name), x, y, z, w); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Small opaque textures of one size and filter share an array, for fewer draw calls with merged objects and copies. Off by default.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_texture_arrays", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_texture_arrays(SceneId scene, int on) { try { Get<Scene3D>((ulong)scene).SetTextureArrays(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Use compressed copies of picture files from this folder, relative to the stage. none turns it off.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_texture_cache", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_texture_cache(SceneId scene, byte* folder) { try { Get<Scene3D>((ulong)scene).SetTextureCache(TextOrNull(folder)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>GPU filter: &quot;nearest&quot; (default), &quot;linear&quot;, &quot;mipmap&quot; (after registering), &quot;aniso&quot; (8x), &quot;anisoN&quot;. Photo textures (wood/plaster/brick) want mipmap; pixel-art stays nearest.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_texture_filter", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_texture_filter(SceneId scene, int id, byte* mode) { try { Get<Scene3D>((ulong)scene).SetTextureFilter(id, Text(mode)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Limit for the textures of this scene on the card: megabytes (32 to 16384), &quot;auto&quot; by the 3D quality level, none for none.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_texture_memory", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_texture_memory(SceneId scene, byte* mb_json) { try { Get<Scene3D>((ulong)scene).SetTextureMemory(Json(mb_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Give texture id a normal map: normalId is another registered texture holding a tangent-space normal map in the DirectX convention (green points down the image, like the texture rows).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_texture_normal_map", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_texture_normal_map(SceneId scene, int id, int normalId) { try { Get<Scene3D>((ulong)scene).SetTextureNormalMap(id, normalId); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Number of CPU threads the rasterizer uses (screen split into this many horizontal row bands), at most the processor count. 1 = single-threaded.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_threads", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_threads(SceneId scene, int n) { try { Get<Scene3D>((ulong)scene).SetThreads(n); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Shader clock in seconds — drives the screen-tex ripple and the custom post pass (uTime). Feed your stage clock once per frame.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_time", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_time(SceneId scene, double t) { try { Get<Scene3D>((ulong)scene).SetTime(t); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Set the tone curve and keep the other settings: &quot;none&quot; (default), &quot;neutral&quot;, &quot;aces&quot;, &quot;agx&quot; or &quot;custom&quot;.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_tone_map", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_tone_map(SceneId scene, byte* curve) { try { Get<Scene3D>((ulong)scene).SetToneMap(TextOrNull(curve)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Change the settings the table names: curve, source, bloom, bloomAmount, table, tableSize, tableAmount, hdr, alpha.</summary>
	[VariantOf("opdk_scene_set_tone_map")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_tone_map_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_tone_map_options(SceneId scene, byte* options_json) { try { Get<Scene3D>((ulong)scene).SetToneMap(Json(options_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Set uToneUser[slot] (0..3) of a custom curve.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_tone_uniform", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_tone_uniform(SceneId scene, int slot, double x, double y, double z, double w) { try { Get<Scene3D>((ulong)scene).SetToneUniform(slot, x, y, z, w); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Transforms of many objects: 12 floats each, little-endian, the first three rows of the matrix. ids: list of objects, or the first of objects made one after another.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_transforms", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_transforms(SceneId scene, byte* ids_json, byte* bytes, int bytes_size) { try { Get<Scene3D>((ulong)scene).SetTransforms(Json(ids_json), Bytes(bytes, bytes_size)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>opt in to reusable worker buffers and view-limited sprite warming.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_travel_streaming", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_travel_streaming(SceneId scene, int reuse, int localSprites) { try { Get<Scene3D>((ulong)scene).SetTravelStreaming(reuse != 0, localSprites != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>opt in to view-based uploads, rgba8 reuse and a shared packed image limit in mib (zero disables).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_upload_options", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_upload_options(SceneId scene, int defer, int reuse, int packedMiB) { try { Get<Scene3D>((ulong)scene).SetUploadOptions(defer != 0, reuse != 0, packedMiB); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>opt in to trimming existing packed images and packing only reloadable sources.</summary>
	[VariantOf("opdk_scene_set_upload_options")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_upload_options_bound_packed_images", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_upload_options_bound_packed_images(SceneId scene, int defer, int reuse, int packedMiB, int boundPackedImages) { try { Get<Scene3D>((ulong)scene).SetUploadOptions(defer != 0, reuse != 0, packedMiB, boundPackedImages != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>opt into shared xz gusts (sprite lag in seconds), held flutter, and four-card clusters.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_vegetation_style", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_vegetation_style(SceneId scene, int gusts, int heldFlutter, [Usual(0.8)] double windX, [Usual(0.6)] double windZ, [Usual(0)] int clusters) { try { Get<Scene3D>((ulong)scene).SetVegetationStyle(gusts != 0, heldFlutter != 0, windX, windZ, clusters != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Fog lit by the sun and the lamps, in place of SetHeightFog. Keys not named keep their value; none or false: off.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_volumetric_fog", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_volumetric_fog(SceneId scene, byte* values_json) { try { Get<Scene3D>((ulong)scene).SetVolumetricFog(Json(values_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Global surface wetness 0..1 (rain look): darkens lit diffuse and adds a sun specular sheen. 0 = dry (default, costs nothing).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_wetness", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_wetness(SceneId scene, double w) { try { Get<Scene3D>((ulong)scene).SetWetness(w); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Split the world pass into microsecond counters during profiling. Off by default.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_world_timings", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_world_timings(SceneId scene, int enabled) { try { Get<Scene3D>((ulong)scene).SetWorldTimings(enabled != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Test silhouettes before grass cards write depth.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_set_xray_before_grass", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_set_xray_before_grass(SceneId scene, int enabled) { try { Get<Scene3D>((ulong)scene).SetXrayBeforeGrass(enabled != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Copy this scene&apos;s CURRENT CPU-rendered colour buffer into an independent, standalone texture registered in the global shared-texture store under key, so another stage can draw it later (e.g.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_share_canvas_as", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_share_canvas_as(SceneId scene, byte* key) { try { Get<Scene3D>((ulong)scene).ShareCanvasAs(Text(key)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>True when the GPU renderer will draw the attached sky shader this frame — the stage can skip its 2D gradient fill then.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_sky_shader_active", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_sky_shader_active(SceneId scene) { try { return Get<Scene3D>((ulong)scene).SkyShaderActive() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Resume outdoor layers under a loading cover, streaming visible files before TravelImagesReady.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_stream_outdoor_images", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_stream_outdoor_images(SceneId scene) { try { Get<Scene3D>((ulong)scene).StreamOutdoorImages(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Height of a terrain at a place of the world, none beside it.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_terrain_height", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_terrain_height(SceneId scene, int id, double x, double z, [Out] double* value) { try { Need(value); if (Get<Scene3D>((ulong)scene).TerrainHeight(id, x, z) is not { } result_) return 0; *value = result_; return 1; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>pending image work at a covered transition.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_travel_images_ready", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_travel_images_ready(SceneId scene) { try { return Get<Scene3D>((ulong)scene).TravelImagesReady() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Shrinks emptied arrays, then collects above minSlackMb of slack. MB freed; call under a cover.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_trim_memory", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_trim_memory(SceneId scene, double minSlackMb, [Out] double* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).TrimMemory(minSlackMb); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Compacting TrimMemory, no threshold: seconds on a paged-out heap, map unload only. MB freed.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_trim_memory_compacting", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_trim_memory_compacting(SceneId scene, [Out] double* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).TrimMemoryCompacting(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Forget a registered particle/billboard sprite (CPU pixels + GPU upload).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_unregister_sprite", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_unregister_sprite(SceneId scene, int id) { try { Get<Scene3D>((ulong)scene).UnregisterSprite(id); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Forget a registered texture: frees the CPU pixel copy, its filter and normal map, the GPU upload and any reflection RTT target bound to this id. Sampling it afterwards draws nothing until it is re-registered.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_unregister_texture", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_unregister_texture(SceneId scene, int id) { try { Get<Scene3D>((ulong)scene).UnregisterTexture(id); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Moves every emitter on by dt seconds.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_update_emitters", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_update_emitters(SceneId scene, double dt) { try { Get<Scene3D>((ulong)scene).UpdateEmitters(dt); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_upload", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_upload(SceneId scene) { try { Get<Scene3D>((ulong)scene).Upload(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Start building the scene&apos;s shaders; returns the number still pending. Call until 0.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_warm", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_warm(SceneId scene, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).Warm(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Load a list ahead: {model = path, options = {}}, {texture = id}, {mesh = mesh}, {object = id} or {bake = bake} each. Returns the number of open items. Call WarmProgress every frame until it returns 1.</summary>
	[VariantOf("opdk_scene_warm")]
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_warm_items", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_warm_items(SceneId scene, byte* items_json, [Out] int* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).Warm(Json(items_json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Done share of the last Warm, 0..1. Also moves the work on: call every frame.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_warm_progress", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_warm_progress(SceneId scene, [Out] double* value) { try { *Need(value) = Get<Scene3D>((ulong)scene).WarmProgress(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Compile the requested room and surface programs during a loading cover.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_warm_room_programs", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_warm_room_programs(SceneId scene, int world, byte* window, byte* shaft, byte* marker) { try { Get<Scene3D>((ulong)scene).WarmRoomPrograms(world != 0, Text(window), Text(shaft), Text(marker)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>prepare filtered sprite levels under cover before packing cold pixels.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_warm_scene_sprites", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_warm_scene_sprites(SceneId scene) { try { Get<Scene3D>((ulong)scene).WarmSceneSprites(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Compile a surface shader during loading before its first visible draw.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_warm_surface", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_warm_surface(SceneId scene, int id) { try { Get<Scene3D>((ulong)scene).WarmSurface(id); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Project a world point to scene-buffer pixel coords. Returns (x, y, depth); depth is camera-space z — &lt;= 0 means behind the camera / off-screen (ignore x,y then). Lets Lua place 2D overlays (HP bars, markers, a sun sprite) over the 3D view.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_scene_world_to_screen", CallConvs = [typeof(CallConvCdecl)])]
	public static int scene_world_to_screen(SceneId scene, double wx, double wy, double wz, [Out] double* values3) { try { var result_ = Get<Scene3D>((ulong)scene).WorldToScreen(wx, wy, wz); Need(values3); values3[0] = result_.Item1; values3[1] = result_.Item2; values3[2] = result_.Item3; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_shape_get_disposed", CallConvs = [typeof(CallConvCdecl)])]
	public static int shape_get_disposed(ShapeId shape) { try { return Get<SdfShape>((ulong)shape).Disposed ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>What the shader compiler said, &quot;&quot; = nothing yet or no error.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_shape_get_error", CallConvs = [typeof(CallConvCdecl)])]
	public static int shape_get_error(ShapeId shape, byte* buffer, int size) { try { return Copy(Get<SdfShape>((ulong)shape).GetError(), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_slider_get_maximum", CallConvs = [typeof(CallConvCdecl)])]
	public static int slider_get_maximum(SliderId slider, [Out] double* value) { try { *Need(value) = Get<Slider>((ulong)slider).Maximum; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_slider_get_minimum", CallConvs = [typeof(CallConvCdecl)])]
	public static int slider_get_minimum(SliderId slider, [Out] double* value) { try { *Need(value) = Get<Slider>((ulong)slider).Minimum; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>0: any value; the keys then move a twentieth of the way.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_slider_get_step", CallConvs = [typeof(CallConvCdecl)])]
	public static int slider_get_step(SliderId slider, [Out] double* value) { try { *Need(value) = Get<Slider>((ulong)slider).Step; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Written behind the number, such as &quot; %&quot;.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_slider_get_unit", CallConvs = [typeof(CallConvCdecl)])]
	public static int slider_get_unit(SliderId slider, byte* buffer, int size) { try { return Copy(Get<Slider>((ulong)slider).Unit, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_slider_get_value", CallConvs = [typeof(CallConvCdecl)])]
	public static int slider_get_value(SliderId slider, [Out] double* value) { try { *Need(value) = Get<Slider>((ulong)slider).Value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_slider_set_maximum", CallConvs = [typeof(CallConvCdecl)])]
	public static int slider_set_maximum(SliderId slider, double value) { try { Get<Slider>((ulong)slider).Maximum = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_slider_set_minimum", CallConvs = [typeof(CallConvCdecl)])]
	public static int slider_set_minimum(SliderId slider, double value) { try { Get<Slider>((ulong)slider).Minimum = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>0: any value; the keys then move a twentieth of the way.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_slider_set_step", CallConvs = [typeof(CallConvCdecl)])]
	public static int slider_set_step(SliderId slider, double value) { try { Get<Slider>((ulong)slider).Step = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Written behind the number, such as &quot; %&quot;.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_slider_set_unit", CallConvs = [typeof(CallConvCdecl)])]
	public static int slider_set_unit(SliderId slider, byte* value) { try { Get<Slider>((ulong)slider).Unit = Text(value); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_slider_set_value", CallConvs = [typeof(CallConvCdecl)])]
	public static int slider_set_value(SliderId slider, double value) { try { Get<Slider>((ulong)slider).Value = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_get_duration_ms", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_get_duration_ms(SoundId sound, [Out] double* value) { try { *Need(value) = Get<Sound>((ulong)sound).GetDurationMs(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_get_is_playing", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_get_is_playing(SoundId sound) { try { return Get<Sound>((ulong)sound).IsPlaying ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_get_loaded", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_get_loaded(SoundId sound) { try { return Get<Sound>((ulong)sound).Loaded ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_get_loop", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_get_loop(SoundId sound) { try { return Get<Sound>((ulong)sound).GetLoop() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_get_pan", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_get_pan(SoundId sound, [Out] float* value) { try { *Need(value) = Get<Sound>((ulong)sound).GetPan(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_get_path", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_get_path(SoundId sound, byte* buffer, int size) { try { return Copy(Get<Sound>((ulong)sound).Path, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_get_speed", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_get_speed(SoundId sound, [Out] double* value) { try { *Need(value) = Get<Sound>((ulong)sound).GetSpeed(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Returns the current playback position in milliseconds.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_get_timestamp_ms", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_get_timestamp_ms(SoundId sound, [Out] double* value) { try { *Need(value) = Get<Sound>((ulong)sound).GetTimestampMs(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_get_volume_percent", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_get_volume_percent(SoundId sound, [Out] double* value) { try { *Need(value) = Get<Sound>((ulong)sound).GetVolumePercent(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_is_finished", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_is_finished(SoundId sound) { try { return Get<Sound>((ulong)sound).IsFinished() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_pause", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_pause(SoundId sound) { try { Get<Sound>((ulong)sound).Pause(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_play", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_play(SoundId sound) { try { Get<Sound>((ulong)sound).Play(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_reset", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_reset(SoundId sound) { try { Get<Sound>((ulong)sound).Reset(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_resume", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_resume(SoundId sound) { try { Get<Sound>((ulong)sound).Resume(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_set_loop", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_set_loop(SoundId sound, int loop) { try { Get<Sound>((ulong)sound).SetLoop(loop != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_set_pan", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_set_pan(SoundId sound, float panning) { try { Get<Sound>((ulong)sound).SetPan(panning); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Sets the playback speed multiplier (1.0 = normal).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_set_speed", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_set_speed(SoundId sound, double speed) { try { Get<Sound>((ulong)sound).SetSpeed(speed); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_set_timestamp", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_set_timestamp(SoundId sound, double ms) { try { Get<Sound>((ulong)sound).SetTimestamp(ms); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_set_timestamp_ms", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_set_timestamp_ms(SoundId sound, double ms) { try { Get<Sound>((ulong)sound).SetTimestampMs(ms); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_set_volume", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_set_volume(SoundId sound, double vol) { try { Get<Sound>((ulong)sound).SetVolume(vol); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_set_volume_percent", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_set_volume_percent(SoundId sound, double vol) { try { Get<Sound>((ulong)sound).SetVolumePercent(vol); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_start", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_start(SoundId sound) { try { Get<Sound>((ulong)sound).Start(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sound_stop", CallConvs = [typeof(CallConvCdecl)])]
	public static int sound_stop(SoundId sound) { try { Get<Sound>((ulong)sound).Stop(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sphere_collider_get_r", CallConvs = [typeof(CallConvCdecl)])]
	public static int sphere_collider_get_r(SphereColliderId sphere_collider, [Out] double* value) { try { *Need(value) = Get<SphereCollider>((ulong)sphere_collider).R; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sphere_collider_set_r", CallConvs = [typeof(CallConvCdecl)])]
	public static int sphere_collider_set_r(SphereColliderId sphere_collider, double value) { try { Get<SphereCollider>((ulong)sphere_collider).R = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_sphere_collider_set_radius", CallConvs = [typeof(CallConvCdecl)])]
	public static int sphere_collider_set_radius(SphereColliderId sphere_collider, double r) { try { Get<SphereCollider>((ulong)sphere_collider).SetRadius(r); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_splatmap_at", CallConvs = [typeof(CallConvCdecl)])]
	public static int splatmap_at(SplatmapId splatmap, int ix, int iz, [Out] int* value) { try { *Need(value) = Get<Splatmap>((ulong)splatmap).At(ix, iz); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_splatmap_h", CallConvs = [typeof(CallConvCdecl)])]
	public static int splatmap_h(SplatmapId splatmap, [Out] int* value) { try { *Need(value) = Get<Splatmap>((ulong)splatmap).H(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Register the weights as an ARGB SPRITE (linear-filtered) so the GPU terrain shader can blend layers per pixel. R,G,B,A = layer 1..4 weight bytes.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_splatmap_register_sprite", CallConvs = [typeof(CallConvCdecl)])]
	public static int splatmap_register_sprite(SplatmapId splatmap, SceneId scene, int spriteId) { try { Get<Splatmap>((ulong)splatmap).RegisterSprite(Get<Scene3D>((ulong)scene), spriteId); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Deterministically drop the buffers (map unload). At returns 1 afterwards.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_splatmap_release", CallConvs = [typeof(CallConvCdecl)])]
	public static int splatmap_release(SplatmapId splatmap) { try { Get<Splatmap>((ulong)splatmap).Release(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_splatmap_w", CallConvs = [typeof(CallConvCdecl)])]
	public static int splatmap_w(SplatmapId splatmap, [Out] int* value) { try { *Need(value) = Get<Splatmap>((ulong)splatmap).W(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Bilinear layer weight (0..1, normalized against the texel&apos;s channel sum) at fractional texel coords. layer 1..4.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_splatmap_weight", CallConvs = [typeof(CallConvCdecl)])]
	public static int splatmap_weight(SplatmapId splatmap, int layer, double fx, double fz, [Out] double* value) { try { *Need(value) = Get<Splatmap>((ulong)splatmap).Weight(layer, fx, fz); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_target_get_name", CallConvs = [typeof(CallConvCdecl)])]
	public static int target_get_name(TargetId target, byte* buffer, int size) { try { return Copy(Get<SceneTarget>((ulong)target).name, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Texture id for objects, surface shaders and SetPassTexture.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_target_get_texture", CallConvs = [typeof(CallConvCdecl)])]
	public static int target_get_texture(TargetId target, [Out] int* value) { try { *Need(value) = Get<SceneTarget>((ulong)target).texture; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Shown while it is empty.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_textbox_get_hint", CallConvs = [typeof(CallConvCdecl)])]
	public static int textbox_get_hint(TextboxId textbox, byte* buffer, int size) { try { return Copy(Get<TextBox>((ulong)textbox).Hint, buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Most letters.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_textbox_get_max_length", CallConvs = [typeof(CallConvCdecl)])]
	public static int textbox_get_max_length(TextboxId textbox, [Out] int* value) { try { *Need(value) = Get<TextBox>((ulong)textbox).MaxLength; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Shows dots.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_textbox_get_secret", CallConvs = [typeof(CallConvCdecl)])]
	public static int textbox_get_secret(TextboxId textbox) { try { return Get<TextBox>((ulong)textbox).Secret ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The keyboard writes into it.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_textbox_get_writing", CallConvs = [typeof(CallConvCdecl)])]
	public static int textbox_get_writing(TextboxId textbox) { try { return Get<TextBox>((ulong)textbox).Writing ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Shown while it is empty.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_textbox_set_hint", CallConvs = [typeof(CallConvCdecl)])]
	public static int textbox_set_hint(TextboxId textbox, byte* value) { try { Get<TextBox>((ulong)textbox).Hint = Text(value); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Most letters.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_textbox_set_max_length", CallConvs = [typeof(CallConvCdecl)])]
	public static int textbox_set_max_length(TextboxId textbox, int value) { try { Get<TextBox>((ulong)textbox).MaxLength = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Shows dots.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_textbox_set_secret", CallConvs = [typeof(CallConvCdecl)])]
	public static int textbox_set_secret(TextboxId textbox, int value) { try { Get<TextBox>((ulong)textbox).Secret = value != 0; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_toggle_get_on", CallConvs = [typeof(CallConvCdecl)])]
	public static int toggle_get_on(ToggleId toggle) { try { return Get<Toggle>((ulong)toggle).On ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_toggle_set_on", CallConvs = [typeof(CallConvCdecl)])]
	public static int toggle_set_on(ToggleId toggle, int value) { try { Get<Toggle>((ulong)toggle).On = value != 0; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ui_draw", CallConvs = [typeof(CallConvCdecl)])]
	public static int ui_draw(UiId ui) { try { Get<Ui>((ulong)ui).Draw(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>A window is open, or the mouse is on a panel with a face or on an element to use: a click is not meant for the game.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_ui_get_busy", CallConvs = [typeof(CallConvCdecl)])]
	public static int ui_get_busy(UiId ui) { try { return Get<Ui>((ulong)ui).Busy ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>true in the frame in which the cancel key was pressed and closed nothing.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_ui_get_cancelled", CallConvs = [typeof(CallConvCdecl)])]
	public static int ui_get_cancelled(UiId ui) { try { return Get<Ui>((ulong)ui).Cancelled ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>false: the UI is only shown.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_ui_get_enabled", CallConvs = [typeof(CallConvCdecl)])]
	public static int ui_get_enabled(UiId ui) { try { return Get<Ui>((ulong)ui).Enabled ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The element the keys go to.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_ui_get_focused", CallConvs = [typeof(CallConvCdecl)])]
	public static int ui_get_focused(UiId ui, [Out] ElementId* made) { try { *Need(made) = (ElementId)Add(Get<Ui>((ulong)ui).Focused, (ulong)ui); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The whole screen, without a face. Elements are made in it or in panels inside.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_ui_get_root", CallConvs = [typeof(CallConvCdecl)])]
	public static int ui_get_root(UiId ui, [Out] PanelId* made) { try { *Need(made) = (PanelId)Add(Get<Ui>((ulong)ui).Root, (ulong)ui); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_ui_get_style", CallConvs = [typeof(CallConvCdecl)])]
	public static int ui_get_style(UiId ui, byte* name, byte* buffer, int size) { try { return Copy(Get<Ui>((ulong)ui).GetStyle(Text(name)), buffer, size); } catch (Exception error_) { return Fail(error_); } }
	/// <summary>The player writes a text: the keys of the game should wait.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_ui_get_writing", CallConvs = [typeof(CallConvCdecl)])]
	public static int ui_get_writing(UiId ui) { try { return Get<Ui>((ulong)ui).Writing ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Style values as JSON, see Style.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_ui_load_style", CallConvs = [typeof(CallConvCdecl)])]
	public static int ui_load_style(UiId ui, byte* json) { try { Get<Ui>((ulong)ui).LoadStyle(Text(json)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>false: the UI is only shown.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_ui_set_enabled", CallConvs = [typeof(CallConvCdecl)])]
	public static int ui_set_enabled(UiId ui, int value) { try { Get<Ui>((ulong)ui).Enabled = value != 0; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>&quot;accent&quot;, &quot;#FF8800&quot; for all elements, &quot;button.radius&quot;, &quot;30&quot; for buttons.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_ui_set_style", CallConvs = [typeof(CallConvCdecl)])]
	public static int ui_set_style(UiId ui, byte* name, byte* value) { try { Get<Ui>((ulong)ui).SetStyle(Text(name), Text(value)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Input and movement. Clicked and Changed of the elements are those of this frame.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_ui_update", CallConvs = [typeof(CallConvCdecl)])]
	public static int ui_update(UiId ui) { try { Get<Ui>((ulong)ui).Update(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>A panel in the middle of the screen, shown with its Open. Height 0: as high as its content.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_ui_window", CallConvs = [typeof(CallConvCdecl)])]
	public static int ui_window(UiId ui, byte* title, float width, [Usual(0)] float height, [Out] PanelId* made) { try { *Need(made) = (PanelId)Add(Get<Ui>((ulong)ui).Window(Text(title), width, height), (ulong)ui); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_add_velocity", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_add_velocity(VehicleId vehicle, double x, double y, double z) { try { Get<VehicleBody>((ulong)vehicle).AddVelocity(x, y, z); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_add_wheel", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_add_wheel(VehicleId vehicle, double lx, double lz, double radius, double rest, int steered, int powered, [Out] WheelId* made) { try { *Need(made) = (WheelId)Add(Get<VehicleBody>((ulong)vehicle).AddWheel(lx, lz, radius, rest, steered != 0, powered != 0), (ulong)vehicle); return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_all_grounded", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_all_grounded(VehicleId vehicle) { try { return Get<VehicleBody>((ulong)vehicle).AllGrounded ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_body", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_body(VehicleId vehicle, [Out] BodyId* made) { try { *Need(made) = (BodyId)Add(Get<VehicleBody>((ulong)vehicle).Body, (ulong)vehicle); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_impulse_x", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_impulse_x(VehicleId vehicle, [Out] double* value) { try { *Need(value) = Get<VehicleBody>((ulong)vehicle).GetImpulseX(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_impulse_z", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_impulse_z(VehicleId vehicle, [Out] double* value) { try { *Need(value) = Get<VehicleBody>((ulong)vehicle).GetImpulseZ(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_max_tilt", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_max_tilt(VehicleId vehicle, [Out] double* value) { try { *Need(value) = Get<VehicleBody>((ulong)vehicle).MaxTilt; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_pitch", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_pitch(VehicleId vehicle, [Out] double* value) { try { *Need(value) = Get<VehicleBody>((ulong)vehicle).GetPitch(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_roll", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_roll(VehicleId vehicle, [Out] double* value) { try { *Need(value) = Get<VehicleBody>((ulong)vehicle).GetRoll(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_tilt_ease", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_tilt_ease(VehicleId vehicle, [Out] double* value) { try { *Need(value) = Get<VehicleBody>((ulong)vehicle).TiltEase; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_vx", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_vx(VehicleId vehicle, [Out] double* value) { try { *Need(value) = Get<VehicleBody>((ulong)vehicle).GetVx(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_vy", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_vy(VehicleId vehicle, [Out] double* value) { try { *Need(value) = Get<VehicleBody>((ulong)vehicle).GetVy(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_vz", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_vz(VehicleId vehicle, [Out] double* value) { try { *Need(value) = Get<VehicleBody>((ulong)vehicle).GetVz(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_wheel", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_wheel(VehicleId vehicle, int i, [Out] WheelId* made) { try { *Need(made) = (WheelId)Add(Get<VehicleBody>((ulong)vehicle).GetWheel(i), (ulong)vehicle); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_x", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_x(VehicleId vehicle, [Out] double* value) { try { *Need(value) = Get<VehicleBody>((ulong)vehicle).GetX(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_y", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_y(VehicleId vehicle, [Out] double* value) { try { *Need(value) = Get<VehicleBody>((ulong)vehicle).GetY(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_yaw", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_yaw(VehicleId vehicle, [Out] double* value) { try { *Need(value) = Get<VehicleBody>((ulong)vehicle).Yaw; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_get_z", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_get_z(VehicleId vehicle, [Out] double* value) { try { *Need(value) = Get<VehicleBody>((ulong)vehicle).GetZ(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_hit_wall", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_hit_wall(VehicleId vehicle) { try { return Get<VehicleBody>((ulong)vehicle).HitWall() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_is_on_floor", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_is_on_floor(VehicleId vehicle) { try { return Get<VehicleBody>((ulong)vehicle).IsOnFloor() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_set_all_grounded", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_set_all_grounded(VehicleId vehicle, int value) { try { Get<VehicleBody>((ulong)vehicle).AllGrounded = value != 0; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_set_body", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_set_body(VehicleId vehicle, BodyId value) { try { Get<VehicleBody>((ulong)vehicle).Body = GetOrNull<PhysicsBody>((ulong)value)!; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_set_capsule", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_set_capsule(VehicleId vehicle, double halfLen) { try { Get<VehicleBody>((ulong)vehicle).SetCapsule(halfLen); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_set_enabled", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_set_enabled(VehicleId vehicle, int @e) { try { Get<VehicleBody>((ulong)vehicle).SetEnabled(@e != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_set_forward", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_set_forward(VehicleId vehicle, double fx, double fz) { try { Get<VehicleBody>((ulong)vehicle).SetForward(fx, fz); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_set_gravity_enabled", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_set_gravity_enabled(VehicleId vehicle, int g) { try { Get<VehicleBody>((ulong)vehicle).SetGravityEnabled(g != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_set_max_tilt", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_set_max_tilt(VehicleId vehicle, double value) { try { Get<VehicleBody>((ulong)vehicle).MaxTilt = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_set_pitch", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_set_pitch(VehicleId vehicle, double value) { try { Get<VehicleBody>((ulong)vehicle).Pitch = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_set_pos", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_set_pos(VehicleId vehicle, double x, double y, double z) { try { Get<VehicleBody>((ulong)vehicle).SetPos(x, y, z); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_set_radius", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_set_radius(VehicleId vehicle, double r) { try { Get<VehicleBody>((ulong)vehicle).SetRadius(r); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_set_roll", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_set_roll(VehicleId vehicle, double value) { try { Get<VehicleBody>((ulong)vehicle).Roll = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_set_tilt_ease", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_set_tilt_ease(VehicleId vehicle, double value) { try { Get<VehicleBody>((ulong)vehicle).TiltEase = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_set_velocity", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_set_velocity(VehicleId vehicle, double x, double y, double z) { try { Get<VehicleBody>((ulong)vehicle).SetVelocity(x, y, z); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_set_yaw", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_set_yaw(VehicleId vehicle, double y) { try { Get<VehicleBody>((ulong)vehicle).SetYaw(y); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_update_wheels", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_update_wheels(VehicleId vehicle, double dt, double speed) { try { Get<VehicleBody>((ulong)vehicle).UpdateWheels(dt, speed); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_vehicle_wheel_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int vehicle_wheel_count(VehicleId vehicle, [Out] int* value) { try { *Need(value) = Get<VehicleBody>((ulong)vehicle).WheelCount(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_get_compression", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_get_compression(WheelId wheel, [Out] double* value) { try { *Need(value) = Get<WheelCollider>((ulong)wheel).GetCompression(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_get_contact_y", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_get_contact_y(WheelId wheel, [Out] double* value) { try { *Need(value) = Get<WheelCollider>((ulong)wheel).ContactY; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_get_grounded", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_get_grounded(WheelId wheel) { try { return Get<WheelCollider>((ulong)wheel).Grounded ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_get_lx", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_get_lx(WheelId wheel, [Out] double* value) { try { *Need(value) = Get<WheelCollider>((ulong)wheel).Lx; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_get_lz", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_get_lz(WheelId wheel, [Out] double* value) { try { *Need(value) = Get<WheelCollider>((ulong)wheel).Lz; return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_get_powered", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_get_powered(WheelId wheel) { try { return Get<WheelCollider>((ulong)wheel).Powered ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_get_radius", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_get_radius(WheelId wheel, [Out] double* value) { try { *Need(value) = Get<WheelCollider>((ulong)wheel).Radius; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_get_rest", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_get_rest(WheelId wheel, [Out] double* value) { try { *Need(value) = Get<WheelCollider>((ulong)wheel).Rest; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_get_spin", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_get_spin(WheelId wheel, [Out] double* value) { try { *Need(value) = Get<WheelCollider>((ulong)wheel).GetSpin(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_get_steered", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_get_steered(WheelId wheel) { try { return Get<WheelCollider>((ulong)wheel).Steered ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_is_grounded", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_is_grounded(WheelId wheel) { try { return Get<WheelCollider>((ulong)wheel).IsGrounded() ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_set_compression", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_set_compression(WheelId wheel, double value) { try { Get<WheelCollider>((ulong)wheel).Compression = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_set_contact_y", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_set_contact_y(WheelId wheel, double value) { try { Get<WheelCollider>((ulong)wheel).ContactY = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_set_grounded", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_set_grounded(WheelId wheel, int value) { try { Get<WheelCollider>((ulong)wheel).Grounded = value != 0; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_set_lx", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_set_lx(WheelId wheel, double value) { try { Get<WheelCollider>((ulong)wheel).Lx = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_set_lz", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_set_lz(WheelId wheel, double value) { try { Get<WheelCollider>((ulong)wheel).Lz = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_set_powered", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_set_powered(WheelId wheel, int value) { try { Get<WheelCollider>((ulong)wheel).Powered = value != 0; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_set_radius", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_set_radius(WheelId wheel, double value) { try { Get<WheelCollider>((ulong)wheel).Radius = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_set_rest", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_set_rest(WheelId wheel, double value) { try { Get<WheelCollider>((ulong)wheel).Rest = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_set_spin", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_set_spin(WheelId wheel, double value) { try { Get<WheelCollider>((ulong)wheel).Spin = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_wheel_set_steered", CallConvs = [typeof(CallConvCdecl)])]
	public static int wheel_set_steered(WheelId wheel, int value) { try { Get<WheelCollider>((ulong)wheel).Steered = value != 0; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_add_mesh", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_add_mesh(WorldId world, MeshColliderId mc) { try { Get<PhysicsWorld>((ulong)world).AddMesh(Get<MeshCollider>((ulong)mc)); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_add_quad", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_add_quad(WorldId world, double ax, double ay, double az, double bx, double by, double bz, double cx, double cy, double cz, double dx, double dy, double dz) { try { Get<PhysicsWorld>((ulong)world).AddQuad(ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_add_tri", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_add_tri(WorldId world, double ax, double ay, double az, double bx, double by, double bz, double cx, double cy, double cz) { try { Get<PhysicsWorld>((ulong)world).AddTri(ax, ay, az, bx, by, bz, cx, cy, cz); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_begin_group", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_begin_group(WorldId world, int id) { try { Get<PhysicsWorld>((ulong)world).BeginGroup(id); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_begin_static", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_begin_static(WorldId world) { try { Get<PhysicsWorld>((ulong)world).BeginStatic(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Release the static soup NOW (map unload): clears tris + grid AND trims their backing storage, so a 300k-tri terrain&apos;s ~30 MB doesn&apos;t ride along into the next map (BeginStatic&apos;s Clear keeps the capacity).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_clear_static", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_clear_static(WorldId world) { try { Get<PhysicsWorld>((ulong)world).ClearStatic(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_end_static", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_end_static(WorldId world) { try { Get<PhysicsWorld>((ulong)world).EndStatic(); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>fit the static triangle buffer after a map build, under cover.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_fit_static_triangles", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_fit_static_triangles(WorldId world) { try { Get<PhysicsWorld>((ulong)world).FitStaticTriangles(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_get_floor_max_y", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_get_floor_max_y(WorldId world, [Out] double* value) { try { *Need(value) = Get<PhysicsWorld>((ulong)world).FloorMaxY; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_get_gx", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_get_gx(WorldId world, [Out] double* value) { try { *Need(value) = Get<PhysicsWorld>((ulong)world).Gx; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_get_gy", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_get_gy(WorldId world, [Out] double* value) { try { *Need(value) = Get<PhysicsWorld>((ulong)world).Gy; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_get_gz", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_get_gz(WorldId world, [Out] double* value) { try { *Need(value) = Get<PhysicsWorld>((ulong)world).Gz; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_get_level_gap", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_get_level_gap(WorldId world, [Out] double* value) { try { *Need(value) = Get<PhysicsWorld>((ulong)world).LevelGap; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_get_max_impulse_dv", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_get_max_impulse_dv(WorldId world, [Out] double* value) { try { *Need(value) = Get<PhysicsWorld>((ulong)world).MaxImpulseDV; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_get_restitution", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_get_restitution(WorldId world, [Out] double* value) { try { *Need(value) = Get<PhysicsWorld>((ulong)world).Restitution; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_get_slide_iters", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_get_slide_iters(WorldId world, [Out] int* value) { try { *Need(value) = Get<PhysicsWorld>((ulong)world).SlideIters; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_ground_y_at", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_ground_y_at(WorldId world, double x, double startY, double z, double reach, [Out] double* value) { try { *Need(value) = Get<PhysicsWorld>((ulong)world).GroundYAt(x, startY, z, reach); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_new_box", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_new_box(WorldId world, double hx, double hy, double hz, double mass, [Out] BodyId* made) { try { *Need(made) = (BodyId)Add(Get<PhysicsWorld>((ulong)world).NewBox(hx, hy, hz, mass), (ulong)world); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_new_character", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_new_character(WorldId world, double radius, [Out] BodyId* made) { try { *Need(made) = (BodyId)Add(Get<PhysicsWorld>((ulong)world).NewCharacter(radius), (ulong)world); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_new_mesh_collider", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_new_mesh_collider(WorldId world, [Out] MeshColliderId* made) { try { *Need(made) = (MeshColliderId)Add(Get<PhysicsWorld>((ulong)world).NewMeshCollider(), (ulong)world); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_new_rigid", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_new_rigid(WorldId world, double radius, double mass, [Out] BodyId* made) { try { *Need(made) = (BodyId)Add(Get<PhysicsWorld>((ulong)world).NewRigid(radius, mass), (ulong)world); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_new_vehicle", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_new_vehicle(WorldId world, double radius, double mass, [Out] VehicleId* made) { try { *Need(made) = (VehicleId)Add(Get<PhysicsWorld>((ulong)world).NewVehicle(radius, mass), (ulong)world); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>pack a leading regular height grid after static indexing, preserving existing triangle ids.</summary>
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_pack_terrain", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_pack_terrain(WorldId world, int columns, int rows, double spacing) { try { return Get<PhysicsWorld>((ulong)world).PackTerrain(columns, rows, spacing) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[YesNo]
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_raycast", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_raycast(WorldId world, double ox, double oy, double oz, double dx, double dy, double dz, double maxDist, [Out] double* hitDist, [Out] double* hnx, [Out] double* hny, [Out] double* hnz) { try { return Get<PhysicsWorld>((ulong)world).Raycast(ox, oy, oz, dx, dy, dz, maxDist, out *Need(hitDist), out *Need(hnx), out *Need(hny), out *Need(hnz)) ? 1 : 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_remove_body", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_remove_body(WorldId world, BodyId b) { try { Get<PhysicsWorld>((ulong)world).RemoveBody(Get<PhysicsBody>((ulong)b)); return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>cache nearby static faces for smooth characters and vertical rays, off by default.</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_set_contact_tiles", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_set_contact_tiles(WorldId world, int on) { try { Get<PhysicsWorld>((ulong)world).SetContactTiles(on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_set_floor_max_angle_y", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_set_floor_max_angle_y(WorldId world, double y) { try { Get<PhysicsWorld>((ulong)world).SetFloorMaxAngleY(y); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_set_floor_max_y", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_set_floor_max_y(WorldId world, double value) { try { Get<PhysicsWorld>((ulong)world).FloorMaxY = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_set_gravity", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_set_gravity(WorldId world, double x, double y, double z) { try { Get<PhysicsWorld>((ulong)world).SetGravity(x, y, z); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_set_group_enabled", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_set_group_enabled(WorldId world, int id, int on) { try { Get<PhysicsWorld>((ulong)world).SetGroupEnabled(id, on != 0); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_set_gx", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_set_gx(WorldId world, double value) { try { Get<PhysicsWorld>((ulong)world).Gx = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_set_gy", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_set_gy(WorldId world, double value) { try { Get<PhysicsWorld>((ulong)world).Gy = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_set_gz", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_set_gz(WorldId world, double value) { try { Get<PhysicsWorld>((ulong)world).Gz = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_set_level_gap", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_set_level_gap(WorldId world, double value) { try { Get<PhysicsWorld>((ulong)world).LevelGap = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_set_max_impulse_dv", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_set_max_impulse_dv(WorldId world, double value) { try { Get<PhysicsWorld>((ulong)world).MaxImpulseDV = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_set_restitution", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_set_restitution(WorldId world, double value) { try { Get<PhysicsWorld>((ulong)world).Restitution = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_set_slide_iters", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_set_slide_iters(WorldId world, int value) { try { Get<PhysicsWorld>((ulong)world).SlideIters = value; return 0; } catch (Exception error_) { return Fail(error_); } }
	/// <summary>Backing-array capacity of the tri soup — lets the leak test assert ClearStatic&apos;s TrimExcess deterministically (process-wide GC.GetTotalMemory is flaky under parallel tests).</summary>
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_static_tri_capacity", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_static_tri_capacity(WorldId world, [Out] int* value) { try { *Need(value) = Get<PhysicsWorld>((ulong)world).StaticTriCapacity(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_static_tri_count", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_static_tri_count(WorldId world, [Out] int* value) { try { *Need(value) = Get<PhysicsWorld>((ulong)world).StaticTriCount(); return 0; } catch (Exception error_) { return Fail(error_); } }
	[UnmanagedCallersOnly(EntryPoint = "opdk_world_step", CallConvs = [typeof(CallConvCdecl)])]
	public static int world_step(WorldId world, double dt) { try { Get<PhysicsWorld>((ulong)world).Step(dt); return 0; } catch (Exception error_) { return Fail(error_); } }
}
