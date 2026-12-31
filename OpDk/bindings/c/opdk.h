/* OpDk for C and C++. Made from the sources of the library: changes here are lost.

   Functions return 0 or more when all went well and a negative number for an error, see opdk_last_error.
   Texts are UTF-8. A function that gives a text returns its length without the closing 0; with a buffer too
   small, or NULL, the text is empty. Arguments ending in _json are options: "{\"quality\": 2}", or NULL.
   Colours are 0xRRGGBBAA. Objects are numbers, 0 is none; opdk_free frees one, opdk_destroy frees all.
   All calls come from the thread that made the engine. */
#ifndef OPDK_H
#define OPDK_H
#include <stdint.h>

#if defined(_WIN32)
#define OPDK_API __declspec(dllimport)
#define OPDK_CALL __cdecl
#else
#define OPDK_API
#define OPDK_CALL
#endif
#ifdef __cplusplus
extern "C" {
#endif

typedef uint64_t opdk_animator;
typedef uint64_t opdk_bake;
typedef uint64_t opdk_bake_job;
typedef uint64_t opdk_body;
typedef uint64_t opdk_box_collider;
typedef uint64_t opdk_box;
typedef uint64_t opdk_button;
typedef uint64_t opdk_canvas;
typedef uint64_t opdk_caps;
typedef uint64_t opdk_capsule_collider;
typedef uint64_t opdk_choice;
typedef uint64_t opdk_collider;
typedef uint64_t opdk_decal;
typedef uint64_t opdk_element;
typedef uint64_t opdk_emitter;
typedef uint64_t opdk_engine;
typedef uint64_t opdk_fog;
typedef uint64_t opdk_font;
typedef uint64_t opdk_graph;
typedef uint64_t opdk_heightfield;
typedef uint64_t opdk_image;
typedef uint64_t opdk_impostor;
typedef uint64_t opdk_label;
typedef uint64_t opdk_light;
typedef uint64_t opdk_list;
typedef uint64_t opdk_material;
typedef uint64_t opdk_mesh_collider;
typedef uint64_t opdk_mesh;
typedef uint64_t opdk_model;
typedef uint64_t opdk_model_light;
typedef uint64_t opdk_model_material;
typedef uint64_t opdk_panel;
typedef uint64_t opdk_path;
typedef uint64_t opdk_picture;
typedef uint64_t opdk_progress;
typedef uint64_t opdk_ray;
typedef uint64_t opdk_rooms;
typedef uint64_t opdk_scatter;
typedef uint64_t opdk_scene;
typedef uint64_t opdk_shape;
typedef uint64_t opdk_slider;
typedef uint64_t opdk_sound;
typedef uint64_t opdk_sphere_collider;
typedef uint64_t opdk_splatmap;
typedef uint64_t opdk_target;
typedef uint64_t opdk_textbox;
typedef uint64_t opdk_toggle;
typedef uint64_t opdk_ui;
typedef uint64_t opdk_vehicle;
typedef uint64_t opdk_video;
typedef uint64_t opdk_wheel;
typedef uint64_t opdk_world;

/* What the engine needs to know at the start. Set struct_size, leave the rest 0 for the usual values. */
typedef struct {
	uint32_t struct_size;
	/* Size the game draws in. */
	int32_t width;
	/* Size the game draws in. */
	int32_t height;
	/* Size of the window, 0 for the game's own. */
	int32_t window_width;
	/* Size of the window, 0 for the game's own. */
	int32_t window_height;
	/* 0 window, 1 fullscreen, 2 borderless. */
	int32_t window_kind;
	/* 0 the usual one, 1 OpenGL, 2 OpenGL ES, 3 Direct3D 11, 4 Vulkan, 5 Metal. */
	int32_t graphics;
	/* 1: no window on the screen and nothing heard. */
	int32_t hidden;
	int32_t no_vsync;
	int32_t frame_limit;
	int32_t no_sound;
	int32_t no_network;
	/* Short name without spaces, needed. */
	const char* id;
	const char* title;
	/* Folder of the game's files; "assets" beside the program without it. */
	const char* asset_folder;
	/* Folder for settings and saves; the system's own place without it. */
	const char* user_folder;
	/* Folder of the other native files; the one of this library without it. */
	const char* native_folder;
	/* Seconds of every frame whatever the clock says, for tests and recordings. */
	double frame_step;
} opdk_info;

/* A picture on the screen. Set struct_size, scale_x, scale_y and tint. */
typedef struct {
	uint32_t struct_size;
	/* 0xRRGGBBAA */
	uint32_t tint;
	opdk_picture picture;
	float x;
	float y;
	float scale_x;
	float scale_y;
	/* In degrees, counterclockwise. */
	float angle;
	/* Point of the picture that lies on x, y: 0, 0 top left, 0.5, 0.5 centre. */
	float origin_x;
	/* Point of the picture that lies on x, y: 0, 0 top left, 0.5, 0.5 centre. */
	float origin_y;
	/* Part of the picture in its pixels, all of it when 0. */
	float part_x;
	/* Part of the picture in its pixels, all of it when 0. */
	float part_y;
	/* Part of the picture in its pixels, all of it when 0. */
	float part_width;
	/* Part of the picture in its pixels, all of it when 0. */
	float part_height;
	/* 0 normal, 1 add, 2 screen, 3 multiply, 4 subtract. */
	int32_t blend;
	/* 1 left and right swapped, 2 top and bottom, 3 both. */
	int32_t flip;
} opdk_sprite;

/* The bits of an action, as for keys. */
OPDK_API int32_t OPDK_CALL opdk_action(opdk_engine engine, const char* action);
/* Name a time of a clip. False when the model has no such clip. */
OPDK_API int32_t OPDK_CALL opdk_animator_add_event(opdk_animator animator, const char* clip_json, double time, const char* name);
OPDK_API int32_t OPDK_CALL opdk_animator_attach(opdk_animator animator, opdk_scene scene, int32_t obj_id, const char* joint_json);
/* Place an object at a joint with every Pose into this scene. offset: 16 numbers row by row, in the joint's space. The object keeps its size, times the scale of the model. */
OPDK_API int32_t OPDK_CALL opdk_animator_attach_offset(opdk_animator animator, opdk_scene scene, int32_t obj_id, const char* joint_json, const char* offset_json);
OPDK_API int32_t OPDK_CALL opdk_animator_clip(opdk_animator animator, char* buffer, int32_t size);
/* Name of the newest clip of a layer, "" when nothing plays. */
OPDK_API int32_t OPDK_CALL opdk_animator_clip_layer(opdk_animator animator, int32_t layer, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_animator_detach(opdk_animator animator, opdk_scene scene, int32_t obj_id);
OPDK_API int32_t OPDK_CALL opdk_animator_done(opdk_animator animator);
/* Whether nothing plays on a layer, or its clip without loop reached the end. */
OPDK_API int32_t OPDK_CALL opdk_animator_done_layer(opdk_animator animator, int32_t layer);
/* Matrix of a joint (name or number) in model space, 16 numbers row by row as for ObjSetTransform16. */
OPDK_API int32_t OPDK_CALL opdk_animator_joint_matrix(opdk_animator animator, const char* joint_json, double values[16]);
/* The next event of the clips as { "name", "clip", "layer" }, taken out when it fits into the buffer. 0 when there is none. */
OPDK_API int32_t OPDK_CALL opdk_animator_next_event(opdk_animator animator, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_animator_play(opdk_animator animator, const char* clip_json);
/* options: fade (seconds), speed, weight, loop, layer, time, restart, additive, from (time an additive clip starts from). False when the model has no such clip. The clip that plays already goes on, with the new options. */
OPDK_API int32_t OPDK_CALL opdk_animator_play_options(opdk_animator animator, const char* clip_json, const char* options_json);
/* Put the pose into an object and place it, as MODEL's Pose does. */
OPDK_API int32_t OPDK_CALL opdk_animator_pose(opdk_animator animator, opdk_scene scene, int32_t obj_id, double x, double y, double z, double yaw_deg, double scale);
OPDK_API int32_t OPDK_CALL opdk_animator_root_motion(opdk_animator animator, double values[4]);
/* The way of the root joint since the last call, for a model placed with this yaw (degrees) and scale; dyaw in degrees. */
OPDK_API int32_t OPDK_CALL opdk_animator_root_motion_yaw_deg_scale(opdk_animator animator, double yaw_deg, double scale, double values[4]);
/* Give a joint a matrix in model space until the next Update; the joints below follow. none: as the clips have it. */
OPDK_API int32_t OPDK_CALL opdk_animator_set_joint_matrix(opdk_animator animator, const char* joint_json, const char* m_json);
OPDK_API int32_t OPDK_CALL opdk_animator_set_joint_matrix_17(opdk_animator animator, const char* joint_json, double m0, double m1, double m2, double m3, double m4, double m5, double m6, double m7, double m8, double m9, double m10, double m11, double m12, double m13, double m14, double m15);
/* options: weight, additive, mask and without: lists of joints, each with all below it. */
OPDK_API int32_t OPDK_CALL opdk_animator_set_layer(opdk_animator animator, int32_t layer, const char* options_json);
/* Weight of a morph target (name, or number from 0), over what the clips say; none: the clips again. */
OPDK_API int32_t OPDK_CALL opdk_animator_set_morph(opdk_animator animator, const char* morph_json, const char* weight_json);
OPDK_API int32_t OPDK_CALL opdk_animator_set_root_motion(opdk_animator animator, const char* joint_json);
/* Keep this joint in place and give its way to RootMotion; none: off. options: turn (true), y (false). */
OPDK_API int32_t OPDK_CALL opdk_animator_set_root_motion_options(opdk_animator animator, const char* joint_json, const char* options_json);
/* Speed of all layers, on top of the speed of each clip. */
OPDK_API int32_t OPDK_CALL opdk_animator_set_speed(opdk_animator animator, double speed);
OPDK_API int32_t OPDK_CALL opdk_animator_set_time(opdk_animator animator, double time);
/* Move the newest clip of a layer to a time, without events and root motion. */
OPDK_API int32_t OPDK_CALL opdk_animator_set_time_layer(opdk_animator animator, int32_t layer, double time);
OPDK_API int32_t OPDK_CALL opdk_animator_set_weight(opdk_animator animator, int32_t layer, double weight);
/* Weight of a layer, 0 to 1, reached after fade seconds. */
OPDK_API int32_t OPDK_CALL opdk_animator_set_weight_fade(opdk_animator animator, int32_t layer, double weight, double fade);
OPDK_API int32_t OPDK_CALL opdk_animator_stop(opdk_animator animator);
OPDK_API int32_t OPDK_CALL opdk_animator_stop_layer(opdk_animator animator, int32_t layer);
/* Fade a layer out; layer 1 goes to the pose at rest. */
OPDK_API int32_t OPDK_CALL opdk_animator_stop_layer_fade(opdk_animator animator, int32_t layer, double fade);
OPDK_API int32_t OPDK_CALL opdk_animator_time(opdk_animator animator, double* value);
OPDK_API int32_t OPDK_CALL opdk_animator_time_layer(opdk_animator animator, int32_t layer, double* value);
/* Move everything on by dt seconds. Matrices of SetJointMatrix are gone after it. */
OPDK_API int32_t OPDK_CALL opdk_animator_update(opdk_animator animator, double dt);
/* The binding of what was pressed this frame, for a screen where the player picks keys. "" for nothing. */
OPDK_API int32_t OPDK_CALL opdk_any_pressed(opdk_engine engine, char* buffer, int32_t size);
/* 1: closing the window only sends event 4. */
OPDK_API int32_t OPDK_CALL opdk_ask_before_closing(opdk_engine engine, int32_t on);
/* The value of an action from -1 to 1. */
OPDK_API int32_t OPDK_CALL opdk_axis(opdk_engine engine, const char* action, float* value);
/* What changed in the scene since the bake: "" or names out of settings, objects, materials, textures, lights, engine. Reads geometry and picture files, for editors. */
OPDK_API int32_t OPDK_CALL opdk_bake_check(opdk_bake bake, char* buffer, int32_t size);
/* The same, also compared with the options for the next Bake. */
OPDK_API int32_t OPDK_CALL opdk_bake_check_options(opdk_bake bake, const char* options_json, char* buffer, int32_t size);
/* 0 to 1, never falls. */
OPDK_API int32_t OPDK_CALL opdk_bake_job_progress(opdk_bake_job bake_job, double* value);
/* Writes the light into a file of the stage folder. False with a log line when that fails. */
OPDK_API int32_t OPDK_CALL opdk_bake_job_save(opdk_bake_job bake_job, const char* path);
/* "charts", "tracing", "finishing", "done", else the error. */
OPDK_API int32_t OPDK_CALL opdk_bake_job_status(opdk_bake_job bake_job, char* buffer, int32_t size);
/* Works for about ms milliseconds. True: finished, or ended by an error that Status names. */
OPDK_API int32_t OPDK_CALL opdk_bake_job_step(opdk_bake_job bake_job, double ms);
/* "loading", "ready" or "failed". */
OPDK_API int32_t OPDK_CALL opdk_bake_state(opdk_bake bake, char* buffer, int32_t size);
/* Starts a frame: 1 go on, 0 the game wants to end. dt: seconds of game time since the last one, may be NULL. */
OPDK_API int32_t OPDK_CALL opdk_begin_frame(opdk_engine engine, double* dt);
/* Gives an action its bindings, with spaces between them: "key:Space pad:A", "-key:Left key:Right pad:LeftX". */
OPDK_API int32_t OPDK_CALL opdk_bind(opdk_engine engine, const char* action, const char* bindings);
/* A binding as the player reads it: "Enter" for "key:Return". */
OPDK_API int32_t OPDK_CALL opdk_binding_name(const char* binding, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_bindings(opdk_engine engine, const char* action, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_body_add_velocity(opdk_body body, double x, double y, double z);
OPDK_API int32_t OPDK_CALL opdk_body_get_enabled(opdk_body body);
OPDK_API int32_t OPDK_CALL opdk_body_get_floor_nx(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_floor_ny(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_floor_nz(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_floor_threshold_ny(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_fwd_x(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_fwd_z(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_half_len(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_hx(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_hy(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_hz(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_imp_x(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_imp_z(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_impulse_x(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_impulse_z(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_layer(opdk_body body, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_mask(opdk_body body, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_mass(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_on_floor(opdk_body body);
OPDK_API int32_t OPDK_CALL opdk_body_get_pos(opdk_body body, double* x, double* y, double* z);
OPDK_API int32_t OPDK_CALL opdk_body_get_radius(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_smooth_contacts(opdk_body body);
OPDK_API int32_t OPDK_CALL opdk_body_get_snap(opdk_body body);
OPDK_API int32_t OPDK_CALL opdk_body_get_use_gravity(opdk_body body);
OPDK_API int32_t OPDK_CALL opdk_body_get_velocity(opdk_body body, double* x, double* y, double* z);
OPDK_API int32_t OPDK_CALL opdk_body_get_vx(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_vy(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_vz(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_wall_hit(opdk_body body);
OPDK_API int32_t OPDK_CALL opdk_body_get_wall_nx(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_wall_nz(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_x(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_y(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_get_z(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_body_hit_wall(opdk_body body);
OPDK_API int32_t OPDK_CALL opdk_body_is_on_floor(opdk_body body);
/* Places of many bodies at once: x, y, z each. */
OPDK_API int32_t OPDK_CALL opdk_body_positions(const opdk_body* bodies, double* xyz, int32_t count);
OPDK_API int32_t OPDK_CALL opdk_body_set_box(opdk_body body, double hx, double hy, double hz);
OPDK_API int32_t OPDK_CALL opdk_body_set_capsule(opdk_body body, double half_len);
OPDK_API int32_t OPDK_CALL opdk_body_set_collision_layer(opdk_body body, int32_t l);
OPDK_API int32_t OPDK_CALL opdk_body_set_collision_mask(opdk_body body, int32_t m);
OPDK_API int32_t OPDK_CALL opdk_body_set_enabled(opdk_body body, int32_t e);
OPDK_API int32_t OPDK_CALL opdk_body_set_floor_nx(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_floor_ny(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_floor_nz(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_floor_threshold_ny(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_forward(opdk_body body, double fx, double fz);
OPDK_API int32_t OPDK_CALL opdk_body_set_fwd_x(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_fwd_z(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_gravity_enabled(opdk_body body, int32_t g);
OPDK_API int32_t OPDK_CALL opdk_body_set_half_len(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_hx(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_hy(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_hz(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_imp_x(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_imp_z(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_layer(opdk_body body, int32_t value);
OPDK_API int32_t OPDK_CALL opdk_body_set_mask(opdk_body body, int32_t value);
OPDK_API int32_t OPDK_CALL opdk_body_set_mass(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_on_floor(opdk_body body, int32_t value);
OPDK_API int32_t OPDK_CALL opdk_body_set_pos(opdk_body body, double x, double y, double z);
OPDK_API int32_t OPDK_CALL opdk_body_set_radius(opdk_body body, double r);
OPDK_API int32_t OPDK_CALL opdk_body_set_smooth_contacts(opdk_body body, int32_t on);
OPDK_API int32_t OPDK_CALL opdk_body_set_snap(opdk_body body, int32_t s);
OPDK_API int32_t OPDK_CALL opdk_body_set_use_gravity(opdk_body body, int32_t value);
OPDK_API int32_t OPDK_CALL opdk_body_set_velocity(opdk_body body, double x, double y, double z);
OPDK_API int32_t OPDK_CALL opdk_body_set_vx(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_vy(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_vz(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_wall_hit(opdk_body body, int32_t value);
OPDK_API int32_t OPDK_CALL opdk_body_set_wall_nx(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_wall_nz(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_x(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_y(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_set_z(opdk_body body, double value);
OPDK_API int32_t OPDK_CALL opdk_body_speed(opdk_body body, double* value);
OPDK_API int32_t OPDK_CALL opdk_box_apply_to(opdk_box box, opdk_body b);
OPDK_API int32_t OPDK_CALL opdk_box_collider_get_hx(opdk_box_collider box_collider, double* value);
OPDK_API int32_t OPDK_CALL opdk_box_collider_get_hy(opdk_box_collider box_collider, double* value);
OPDK_API int32_t OPDK_CALL opdk_box_collider_get_hz(opdk_box_collider box_collider, double* value);
OPDK_API int32_t OPDK_CALL opdk_box_collider_set_half_extents(opdk_box_collider box_collider, double hx, double hy, double hz);
OPDK_API int32_t OPDK_CALL opdk_box_collider_set_hx(opdk_box_collider box_collider, double value);
OPDK_API int32_t OPDK_CALL opdk_box_collider_set_hy(opdk_box_collider box_collider, double value);
OPDK_API int32_t OPDK_CALL opdk_box_collider_set_hz(opdk_box_collider box_collider, double value);
OPDK_API int32_t OPDK_CALL opdk_box_corner(opdk_box box, double cx, double cy, double cz, int32_t sx, int32_t sy, int32_t sz, double* x, double* y, double* z);
OPDK_API int32_t OPDK_CALL opdk_box_get_fwd_x(opdk_box box, double* value);
OPDK_API int32_t OPDK_CALL opdk_box_get_fwd_z(opdk_box box, double* value);
OPDK_API int32_t OPDK_CALL opdk_box_get_hx(opdk_box box, double* value);
OPDK_API int32_t OPDK_CALL opdk_box_get_hy(opdk_box box, double* value);
OPDK_API int32_t OPDK_CALL opdk_box_get_hz(opdk_box box, double* value);
OPDK_API int32_t OPDK_CALL opdk_box_set_forward(opdk_box box, double fx, double fz);
OPDK_API int32_t OPDK_CALL opdk_box_set_fwd_x(opdk_box box, double value);
OPDK_API int32_t OPDK_CALL opdk_box_set_fwd_z(opdk_box box, double value);
OPDK_API int32_t OPDK_CALL opdk_box_set_hx(opdk_box box, double value);
OPDK_API int32_t OPDK_CALL opdk_box_set_hy(opdk_box box, double value);
OPDK_API int32_t OPDK_CALL opdk_box_set_hz(opdk_box box, double value);
/* Left of the text, or in the middle without one. */
OPDK_API int32_t OPDK_CALL opdk_button_get_picture(opdk_button button, opdk_picture* made);
/* Left of the text, or in the middle without one. */
OPDK_API int32_t OPDK_CALL opdk_button_set_picture(opdk_button button, opdk_picture value);
/* Fast full-surface blit from a Lua array of packed 0xRRGGBB integers (1-indexed, length = count, row-major; pixels are made fully opaque), then uploads in one call. */
OPDK_API int32_t OPDK_CALL opdk_canvas_blit_packed(opdk_canvas canvas, const char* data_json, int32_t count);
/* Fill the whole canvas with a colour (r,g,b,a 0-255). */
OPDK_API int32_t OPDK_CALL opdk_canvas_clear(opdk_canvas canvas, int32_t r, int32_t g, int32_t b, int32_t a);
/* Reset the whole canvas to transparent. */
OPDK_API int32_t OPDK_CALL opdk_canvas_clear_transparent(opdk_canvas canvas);
/* Copy another same-size canvas's pixels into this one (marks the whole canvas dirty; the caller uploads). Used for undo: a "base" layer of baked-in edits. */
OPDK_API int32_t OPDK_CALL opdk_canvas_copy_from(opdk_canvas canvas, opdk_canvas other);
/* Give every fully transparent pixel next to a visible one the colour of its visible neighbours (it stays transparent). A canvas drawn scaled or between pixels then blends its edges into the right colour instead of a dark fringe. */
OPDK_API int32_t OPDK_CALL opdk_canvas_extend_edges(opdk_canvas canvas);
/* Fill a capsule (a line from (x0, y0) to (x1, y1) with round ends, `radius` thick on each side) with a smooth edge, blended into the canvas. */
OPDK_API int32_t OPDK_CALL opdk_canvas_fill_capsule(opdk_canvas canvas, double x0, double y0, double x1, double y1, double radius, int32_t r, int32_t g, int32_t b, int32_t a);
OPDK_API int32_t OPDK_CALL opdk_canvas_fill_capsule_options(opdk_canvas canvas, double x0, double y0, double x1, double y1, double radius, int32_t r, int32_t g, int32_t b, int32_t a, const char* options_json);
/* Fill a filled disc (radius in pixels). r,g,b,a are 0-255. */
OPDK_API int32_t OPDK_CALL opdk_canvas_fill_circle(opdk_canvas canvas, int32_t cx, int32_t cy, int32_t radius, int32_t r, int32_t g, int32_t b, int32_t a);
/* Fill the ellipse inside the box (x, y, w, h) with a smooth edge, blended into the canvas. */
OPDK_API int32_t OPDK_CALL opdk_canvas_fill_ellipse(opdk_canvas canvas, double x, double y, double w, double h, int32_t r, int32_t g, int32_t b, int32_t a);
OPDK_API int32_t OPDK_CALL opdk_canvas_fill_ellipse_options(opdk_canvas canvas, double x, double y, double w, double h, int32_t r, int32_t g, int32_t b, int32_t a, const char* options_json);
/* Fill a polygon (a flat list {x1, y1, x2, y2, ...}, even-odd rule) with smooth edges, blended into the canvas. Takes the same options as the other shapes except soft. */
OPDK_API int32_t OPDK_CALL opdk_canvas_fill_polygon(opdk_canvas canvas, const char* points_json, int32_t r, int32_t g, int32_t b, int32_t a);
OPDK_API int32_t OPDK_CALL opdk_canvas_fill_polygon_options(opdk_canvas canvas, const char* points_json, int32_t r, int32_t g, int32_t b, int32_t a, const char* options_json);
/* Fill an axis-aligned rectangle (clipped to the canvas). r,g,b,a are 0-255. */
OPDK_API int32_t OPDK_CALL opdk_canvas_fill_rect(opdk_canvas canvas, int32_t x, int32_t y, int32_t w, int32_t h, int32_t r, int32_t g, int32_t b, int32_t a);
/* Fill a rounded rectangle with a smooth edge, blended into the canvas (see the options above). The options can also give radii = {topLeft, topRight, bottomRight, bottomLeft} in place of one radius. */
OPDK_API int32_t OPDK_CALL opdk_canvas_fill_round_rect(opdk_canvas canvas, double x, double y, double w, double h, double radius, int32_t r, int32_t g, int32_t b, int32_t a);
OPDK_API int32_t OPDK_CALL opdk_canvas_fill_round_rect_options(opdk_canvas canvas, double x, double y, double w, double h, double radius, int32_t r, int32_t g, int32_t b, int32_t a, const char* options_json);
/* Fill a triangle with smooth edges, blended into the canvas. */
OPDK_API int32_t OPDK_CALL opdk_canvas_fill_triangle(opdk_canvas canvas, double x1, double y1, double x2, double y2, double x3, double y3, int32_t r, int32_t g, int32_t b, int32_t a);
OPDK_API int32_t OPDK_CALL opdk_canvas_fill_triangle_options(opdk_canvas canvas, double x1, double y1, double x2, double y2, double x3, double y3, int32_t r, int32_t g, int32_t b, int32_t a, const char* options_json);
OPDK_API int32_t OPDK_CALL opdk_canvas_get_height(opdk_canvas canvas, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_canvas_get_width(opdk_canvas canvas, int32_t* value);
/* Paste a Texture onto the canvas with its top-left at (x, y), alpha-blended over the existing pixels. Pixels falling outside the canvas are ignored. Reads the texture back from the GPU (one-off cost), so avoid per-frame use. */
OPDK_API int32_t OPDK_CALL opdk_canvas_paste_texture(opdk_canvas canvas, opdk_picture tex, int32_t x, int32_t y);
/* Paste a Texture onto the canvas scaled by scale and rotated by rotationDeg (clockwise). */
OPDK_API int32_t OPDK_CALL opdk_canvas_paste_texture_transformed(opdk_canvas canvas, opdk_picture tex, int32_t x, int32_t y, float scale, float rotation_deg, const char* anchor);
/* Set one pixel. r,g,b,a are 0-255. Out-of-range coords are ignored. */
OPDK_API int32_t OPDK_CALL opdk_canvas_set_pixel(opdk_canvas canvas, int32_t x, int32_t y, int32_t r, int32_t g, int32_t b, int32_t a);
/* Stamp a thick line (a brush stroke) as overlapping discs of the given radius, entirely in C#. One Lua call paints a whole stroke instead of hundreds. */
OPDK_API int32_t OPDK_CALL opdk_canvas_stroke_line(opdk_canvas canvas, int32_t x0, int32_t y0, int32_t x1, int32_t y1, int32_t radius, int32_t r, int32_t g, int32_t b, int32_t a);
/* Push pending pixel edits to the GPU (only the changed region). No-op if clean. */
OPDK_API int32_t OPDK_CALL opdk_canvas_upload(opdk_canvas canvas);
/* Upload with options (all optional): extendEdges = true runs ExtendEdges first; release = true then lets go of the CPU copy of the pixels, for a canvas that is drawn but no longer edited (halves its memory). */
OPDK_API int32_t OPDK_CALL opdk_canvas_upload_options(opdk_canvas canvas, const char* options_json);
OPDK_API int32_t OPDK_CALL opdk_caps_get_backend(opdk_caps caps, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_caps_get_compute(opdk_caps caps);
OPDK_API int32_t OPDK_CALL opdk_caps_get_gpu(opdk_caps caps, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_caps_get_gpu_timer(opdk_caps caps);
OPDK_API int32_t OPDK_CALL opdk_caps_get_hdr(opdk_caps caps);
OPDK_API int32_t OPDK_CALL opdk_caps_get_level(opdk_caps caps, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_caps_get_max_texture(opdk_caps caps, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_caps_get_ray_effects(opdk_caps caps);
OPDK_API int32_t OPDK_CALL opdk_caps_get_texture_units(opdk_caps caps, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_capsule_collider_get_hsx(opdk_capsule_collider capsule_collider, double* value);
OPDK_API int32_t OPDK_CALL opdk_capsule_collider_get_hsy(opdk_capsule_collider capsule_collider, double* value);
OPDK_API int32_t OPDK_CALL opdk_capsule_collider_get_hsz(opdk_capsule_collider capsule_collider, double* value);
OPDK_API int32_t OPDK_CALL opdk_capsule_collider_get_r(opdk_capsule_collider capsule_collider, double* value);
OPDK_API int32_t OPDK_CALL opdk_capsule_collider_set_hsx(opdk_capsule_collider capsule_collider, double value);
OPDK_API int32_t OPDK_CALL opdk_capsule_collider_set_hsy(opdk_capsule_collider capsule_collider, double value);
OPDK_API int32_t OPDK_CALL opdk_capsule_collider_set_hsz(opdk_capsule_collider capsule_collider, double value);
OPDK_API int32_t OPDK_CALL opdk_capsule_collider_set_r(opdk_capsule_collider capsule_collider, double value);
/* Keeps the picture of the next frame for opdk_captured. Call it before opdk_begin_frame. */
OPDK_API int32_t OPDK_CALL opdk_capture(opdk_engine engine);
/* Writes the next frame as a new PNG file. */
OPDK_API int32_t OPDK_CALL opdk_capture_png(opdk_engine engine, const char* path);
/* The kept picture as RGBA bytes from the top left. Returns their number, 0 when there is none yet. */
OPDK_API int32_t OPDK_CALL opdk_captured(opdk_engine engine, int32_t* width, int32_t* height, uint8_t* rgba, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_choice_add(opdk_choice choice, const char* option);
OPDK_API int32_t OPDK_CALL opdk_choice_clear(opdk_choice choice);
/* The chosen text. */
OPDK_API int32_t OPDK_CALL opdk_choice_get_chosen(opdk_choice choice, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_choice_get_count(opdk_choice choice, int32_t* value);
/* Number of the chosen text, from 0. -1 while there is none. */
OPDK_API int32_t OPDK_CALL opdk_choice_get_index(opdk_choice choice, int32_t* value);
/* Number of the chosen text, from 0. -1 while there is none. */
OPDK_API int32_t OPDK_CALL opdk_choice_set_index(opdk_choice choice, int32_t value);
OPDK_API int32_t OPDK_CALL opdk_clear_clip(opdk_engine engine);
OPDK_API int32_t OPDK_CALL opdk_clear_view(opdk_engine engine);
/* Cuts off everything outside of this rectangle until opdk_clear_clip. */
OPDK_API int32_t OPDK_CALL opdk_clip(opdk_engine engine, float x, float y, float width, float height);
/* Text of the clipboard. */
OPDK_API int32_t OPDK_CALL opdk_clipboard(opdk_engine engine, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_collider_bound_radius(opdk_collider collider, double* value);
OPDK_API int32_t OPDK_CALL opdk_collider_collide_with(opdk_collider collider, const char* other_json);
OPDK_API int32_t OPDK_CALL opdk_collider_get_cx(opdk_collider collider, double* value);
OPDK_API int32_t OPDK_CALL opdk_collider_get_cy(opdk_collider collider, double* value);
OPDK_API int32_t OPDK_CALL opdk_collider_get_cz(opdk_collider collider, double* value);
OPDK_API int32_t OPDK_CALL opdk_collider_hits_ray(opdk_collider collider, opdk_ray r);
OPDK_API int32_t OPDK_CALL opdk_collider_raycast(opdk_collider collider, double ox, double oy, double oz, double dx, double dy, double dz, double max_dist, double* value);
OPDK_API int32_t OPDK_CALL opdk_collider_raycast_unit(opdk_collider collider, double ox, double oy, double oz, double dx, double dy, double dz, double max_dist, double* value);
OPDK_API int32_t OPDK_CALL opdk_collider_set_center(opdk_collider collider, double x, double y, double z);
OPDK_API int32_t OPDK_CALL opdk_collider_set_cx(opdk_collider collider, double value);
OPDK_API int32_t OPDK_CALL opdk_collider_set_cy(opdk_collider collider, double value);
OPDK_API int32_t OPDK_CALL opdk_collider_set_cz(opdk_collider collider, double value);
OPDK_API int32_t OPDK_CALL opdk_collider_set_tag(opdk_collider collider, const char* tag_json);
OPDK_API int32_t OPDK_CALL opdk_colliders_box(opdk_engine engine, double cx, double cy, double cz, double hx, double hy, double hz, opdk_box_collider* made);
OPDK_API int32_t OPDK_CALL opdk_colliders_capsule(opdk_engine engine, double cx, double cy, double cz, double hsx, double hsy, double hsz, double r, opdk_capsule_collider* made);
OPDK_API int32_t OPDK_CALL opdk_colliders_capsule_y(opdk_engine engine, double cx, double cy, double cz, double half_height, double r, opdk_capsule_collider* made);
OPDK_API int32_t OPDK_CALL opdk_colliders_ray(opdk_engine engine, double ox, double oy, double oz, double dx, double dy, double dz, double len, opdk_ray* made);
OPDK_API int32_t OPDK_CALL opdk_colliders_sphere(opdk_engine engine, double cx, double cy, double cz, double r, opdk_sphere_collider* made);
/* A colour from hue, saturation, value and cover, each 0 to 1. */
OPDK_API int32_t OPDK_CALL opdk_colour_from_hsv(float h, float s, float v, float cover, uint32_t* colour);
/* Lighter for an amount above 0, up to white at 1. Darker below 0, down to black at -1. */
OPDK_API int32_t OPDK_CALL opdk_colour_lighten(uint32_t a, float amount, uint32_t* colour);
/* The colour between two others: t 0 the first, 1 the second. */
OPDK_API int32_t OPDK_CALL opdk_colour_mix(uint32_t a, uint32_t b, float t, uint32_t* colour);
/* Stronger for a factor above 1, 0 is grey. */
OPDK_API int32_t OPDK_CALL opdk_colour_saturate(uint32_t a, float factor, uint32_t* colour);
/* Hue, saturation and value of a colour. */
OPDK_API int32_t OPDK_CALL opdk_colour_to_hsv(uint32_t a, float values[3]);
/* Opens the window. One engine per program at a time; all calls come from the thread that opened it. */
OPDK_API int32_t OPDK_CALL opdk_create(const opdk_info* info, opdk_engine* engine);
/* No window: pictures come from opdk_captured. */
OPDK_API int32_t OPDK_CALL opdk_create_offscreen(const opdk_info* info, opdk_engine* engine);
/* Draws into a window of the program. window: HWND, X11 window or wl_surface; display: HDC, wl_display or NULL for X11. */
OPDK_API int32_t OPDK_CALL opdk_create_on(const opdk_info* info, void* window, void* display, int32_t width, int32_t height, int32_t wayland, opdk_engine* engine);
/* Draws with an OpenGL ES 3 context of the program into one of its framebuffers. get_address finds a GL function by name, make_current makes the context current; both get user. */
OPDK_API int32_t OPDK_CALL opdk_create_with(const opdk_info* info, void* (*get_address)(void* user, const char* name), void (*make_current)(void* user), void* user, int32_t width, int32_t height, uint32_t framebuffer, opdk_engine* engine);
/* Several values, all or none. */
OPDK_API int32_t OPDK_CALL opdk_decal_set(opdk_decal decal, const char* values_json);
/* One value. none: back to the default. */
OPDK_API int32_t OPDK_CALL opdk_decal_set_key_value(opdk_decal decal, const char* key, const char* value_json);
/* Ends the engine and frees everything made with it. */
OPDK_API int32_t OPDK_CALL opdk_destroy(opdk_engine engine);
/* Draws pictures, the first one lowest. */
OPDK_API int32_t OPDK_CALL opdk_draw(opdk_engine engine, const opdk_sprite* sprites, int32_t count);
OPDK_API int32_t OPDK_CALL opdk_draw_circle(opdk_engine engine, float x, float y, float radius, uint32_t colour);
OPDK_API int32_t OPDK_CALL opdk_draw_frame(opdk_engine engine, float x, float y, float width, float height, float thickness, uint32_t colour);
OPDK_API int32_t OPDK_CALL opdk_draw_line(opdk_engine engine, float x0, float y0, float x1, float y1, float thickness, uint32_t colour);
/* One picture as it is. */
OPDK_API int32_t OPDK_CALL opdk_draw_picture(opdk_engine engine, opdk_picture picture, float x, float y);
/* A filled shape without dents: x and y of every point. */
OPDK_API int32_t OPDK_CALL opdk_draw_polygon(opdk_engine engine, const float* points, int32_t points_count, uint32_t colour);
OPDK_API int32_t OPDK_CALL opdk_draw_rectangle(opdk_engine engine, float x, float y, float width, float height, uint32_t colour);
OPDK_API int32_t OPDK_CALL opdk_draw_ring(opdk_engine engine, float x, float y, float radius, float thickness, uint32_t colour);
/* A rectangle with round corners. soft: width of its smooth border, 1 for a clean edge, more for a shadow. */
OPDK_API int32_t OPDK_CALL opdk_draw_rounded(opdk_engine engine, float x, float y, float width, float height, float radius, uint32_t top, uint32_t bottom, float soft);
/* The picture of a 3D scene after opdk_scene_render. */
OPDK_API int32_t OPDK_CALL opdk_draw_scene(opdk_engine engine, opdk_scene scene, float x, float y);
/* Text with an outline (0 in its last two digits: none). anchor: topleft, top, topright, left, center, right, bottomleft, bottom, bottomright. max_width 0: as wide as it is. */
OPDK_API int32_t OPDK_CALL opdk_draw_text(opdk_engine engine, opdk_font font, const char* text, float x, float y, uint32_t colour, uint32_t outline, const char* anchor, float scale, float max_width, float angle);
/* Moves a volume group to a part of its volume, such as "music" to 0.3 while a message speaks, and with 1 back again. */
OPDK_API int32_t OPDK_CALL opdk_duck(opdk_engine engine, const char* group, double level, double seconds);
/* A curve from 0 to 1 at t: "in_quad", "out_back", "inout_sine", "smooth", "linear" ... Shapes: sine, quad, cubic, quart, quint, expo, circ, elastic, back, bounce. */
OPDK_API int32_t OPDK_CALL opdk_ease(const char* curve, double t, double* value);
/* Sends the keys to this element. In a window only while it is open. */
OPDK_API int32_t OPDK_CALL opdk_element_focus(opdk_element element);
/* It and all panels around it are enabled. */
OPDK_API int32_t OPDK_CALL opdk_element_get_active(opdk_element element);
/* true in the frame in which the player changed its value. */
OPDK_API int32_t OPDK_CALL opdk_element_get_changed(opdk_element element);
/* true in the frame in which it was chosen by mouse, key or gamepad. */
OPDK_API int32_t OPDK_CALL opdk_element_get_clicked(opdk_element element);
/* false: shown weaker and can't be used. */
OPDK_API int32_t OPDK_CALL opdk_element_get_enabled(opdk_element element);
/* The keys go to this element. */
OPDK_API int32_t OPDK_CALL opdk_element_get_focused(opdk_element element);
/* 0 to 1: how far it is lit up by mouse or keys. */
OPDK_API int32_t OPDK_CALL opdk_element_get_glow(opdk_element element, float* value);
/* 0: the height of a row. */
OPDK_API int32_t OPDK_CALL opdk_element_get_height(opdk_element element, float* value);
/* The mouse is on it. */
OPDK_API int32_t OPDK_CALL opdk_element_get_hovered(opdk_element element);
/* label, button, toggle ...: the name its style values have. */
OPDK_API int32_t OPDK_CALL opdk_element_get_kind(opdk_element element, char* buffer, int32_t size);
/* For the game, not shown. */
OPDK_API int32_t OPDK_CALL opdk_element_get_name(opdk_element element, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_element_get_text(opdk_element element, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_element_get_visible(opdk_element element);
/* 0: as wide as its content, or as its panel in a column. */
OPDK_API int32_t OPDK_CALL opdk_element_get_width(opdk_element element, float* value);
OPDK_API int32_t OPDK_CALL opdk_element_get_x(opdk_element element, float* value);
OPDK_API int32_t OPDK_CALL opdk_element_get_y(opdk_element element, float* value);
/* Takes it out of its panel for good. */
OPDK_API int32_t OPDK_CALL opdk_element_remove(opdk_element element);
/* false: shown weaker and can't be used. */
OPDK_API int32_t OPDK_CALL opdk_element_set_enabled(opdk_element element, int32_t value);
/* 0: the height of a row. */
OPDK_API int32_t OPDK_CALL opdk_element_set_height(opdk_element element, float value);
/* For the game, not shown. */
OPDK_API int32_t OPDK_CALL opdk_element_set_name(opdk_element element, const char* value);
/* A style value of this element alone, such as "fill", "#AA3344". */
OPDK_API int32_t OPDK_CALL opdk_element_set_style(opdk_element element, const char* name, const char* value);
OPDK_API int32_t OPDK_CALL opdk_element_set_text(opdk_element element, const char* value);
OPDK_API int32_t OPDK_CALL opdk_element_set_visible(opdk_element element, int32_t value);
/* 0: as wide as its content, or as its panel in a column. */
OPDK_API int32_t OPDK_CALL opdk_element_set_width(opdk_element element, float value);
OPDK_API int32_t OPDK_CALL opdk_element_set_x(opdk_element element, float value);
OPDK_API int32_t OPDK_CALL opdk_element_set_y(opdk_element element, float value);
/* A number of its style. */
OPDK_API int32_t OPDK_CALL opdk_element_size(opdk_element element, const char* name, float* value);
/* A text of its style. */
OPDK_API int32_t OPDK_CALL opdk_element_word(opdk_element element, const char* name, char* buffer, int32_t size);
/* Removes the live particles. */
OPDK_API int32_t OPDK_CALL opdk_emitter_clear(opdk_emitter emitter);
/* Particles at once, times the share. */
OPDK_API int32_t OPDK_CALL opdk_emitter_emit(opdk_emitter emitter, int32_t count);
/* Live particles. */
OPDK_API int32_t OPDK_CALL opdk_emitter_get_count(opdk_emitter emitter, int32_t* value);
/* Whether more particles will come. */
OPDK_API int32_t OPDK_CALL opdk_emitter_get_running(opdk_emitter emitter);
/* The place, without a table. */
OPDK_API int32_t OPDK_CALL opdk_emitter_move_to(opdk_emitter emitter, double x, double y, double z);
/* Several values, all or none. */
OPDK_API int32_t OPDK_CALL opdk_emitter_set(opdk_emitter emitter, const char* values_json);
/* One value. none: back to the default. */
OPDK_API int32_t OPDK_CALL opdk_emitter_set_key_value(opdk_emitter emitter, const char* key, const char* value_json);
/* From the beginning: clock, bursts, prewarm. Live particles stay. */
OPDK_API int32_t OPDK_CALL opdk_emitter_start(opdk_emitter emitter);
/* No new particles. The live ones go on. */
OPDK_API int32_t OPDK_CALL opdk_emitter_stop(opdk_emitter emitter);
/* Moves on by dt seconds, at most one. */
OPDK_API int32_t OPDK_CALL opdk_emitter_update(opdk_emitter emitter, double dt);
/* Shows what was drawn since opdk_begin_frame. */
OPDK_API int32_t OPDK_CALL opdk_end_frame(opdk_engine engine);
OPDK_API int32_t OPDK_CALL opdk_event_text(opdk_engine engine, char* buffer, int32_t size);
/* 1 while the number belongs to an object. */
OPDK_API int32_t OPDK_CALL opdk_exists(uint64_t thing);
/* Input of a program with its own window, or none: key, mouse, button, wheel and text. */
OPDK_API int32_t OPDK_CALL opdk_feed_key(opdk_engine engine, const char* name, int32_t down);
OPDK_API int32_t OPDK_CALL opdk_feed_mouse(opdk_engine engine, float x, float y);
OPDK_API int32_t OPDK_CALL opdk_feed_mouse_button(opdk_engine engine, const char* name, int32_t down);
OPDK_API int32_t OPDK_CALL opdk_feed_text(opdk_engine engine, const char* text);
OPDK_API int32_t OPDK_CALL opdk_feed_wheel(opdk_engine engine, float x, float y);
OPDK_API int32_t OPDK_CALL opdk_file_exists(opdk_engine engine, const char* file);
/* Bytes of a file of the asset folder; returns how many there are. */
OPDK_API int32_t OPDK_CALL opdk_file_read(opdk_engine engine, const char* file, char* buffer, int32_t size);
/* The centre. */
OPDK_API int32_t OPDK_CALL opdk_fog_move_to(opdk_fog fog, double x, double y, double z);
/* Several values, all or none. */
OPDK_API int32_t OPDK_CALL opdk_fog_set(opdk_fog fog, const char* values_json);
/* One value. none: back to the default. */
OPDK_API int32_t OPDK_CALL opdk_fog_set_key_value(opdk_fog fog, const char* key, const char* value_json);
/* The built-in font in a size. styles: "", "bold", "italic" or both with a space. */
OPDK_API int32_t OPDK_CALL opdk_font_create(opdk_engine engine, int32_t size, const char* styles, opdk_font* font);
/* A font file of the asset folder in a size, or the built-in font for "". styles as for opdk_font_create. */
OPDK_API int32_t OPDK_CALL opdk_font_load(opdk_engine engine, const char* file, int32_t size, const char* styles, opdk_font* font);
/* Width of a text and height of one line at scale 1. */
OPDK_API int32_t OPDK_CALL opdk_font_measure(opdk_font font, const char* text, double* width, double* line);
/* Frames of the last second. */
OPDK_API int32_t OPDK_CALL opdk_frames_per_second(opdk_engine engine);
/* Frees an object: a picture, a sound, a scene and so on. A model that was loaded several times needs as many calls. Its number is invalid afterwards, and so are those of the parts it made, like the meshes of a scene. */
OPDK_API int32_t OPDK_CALL opdk_free(uint64_t thing);
OPDK_API int32_t OPDK_CALL opdk_graph_add_edge(opdk_graph graph, int32_t a, int32_t b, double w, double px, double py, double pz);
OPDK_API int32_t OPDK_CALL opdk_graph_add_node(opdk_graph graph, double x, double y, double z, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_graph_clear(opdk_graph graph);
OPDK_API int32_t OPDK_CALL opdk_graph_find_path(opdk_graph graph, int32_t start, int32_t goal, double goal_x, double goal_y, double goal_z, opdk_path* made);
OPDK_API int32_t OPDK_CALL opdk_graph_link(opdk_graph graph, int32_t a, int32_t b, double w, double px, double py, double pz);
OPDK_API int32_t OPDK_CALL opdk_graph_nearest_node(opdk_graph graph, double x, double y, double z, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_graph_node_count(opdk_graph graph, int32_t* value);
/* What the graphics card and driver can do. */
OPDK_API int32_t OPDK_CALL opdk_graphics(opdk_engine engine, opdk_caps* made);
/* 1 when this library can play videos. */
OPDK_API int32_t OPDK_CALL opdk_has_video(opdk_engine engine);
OPDK_API int32_t OPDK_CALL opdk_heightfield_at(opdk_heightfield heightfield, int32_t ix, int32_t iz, double* value);
OPDK_API int32_t OPDK_CALL opdk_heightfield_h(opdk_heightfield heightfield, int32_t* value);
/* Deterministically drop the sample buffer (map unload) ? a 401? field is ~320 KB of ushorts that would otherwise wait on two GC generations across the NLua boundary. At/Sample return 0 afterwards. */
OPDK_API int32_t OPDK_CALL opdk_heightfield_release(opdk_heightfield heightfield);
OPDK_API int32_t OPDK_CALL opdk_heightfield_sample(opdk_heightfield heightfield, double fx, double fz, double* value);
OPDK_API int32_t OPDK_CALL opdk_heightfield_w(opdk_heightfield heightfield, int32_t* value);
/* Bulk terrain emission ? the WHOLE heightfield mesh + physics + grass in ONE call. */
OPDK_API int32_t OPDK_CALL opdk_heightmaps_build_terrain(opdk_engine engine, opdk_scene scene, int32_t floor_obj, opdk_world phys, opdk_heightfield hf, opdk_splatmap splat, int32_t w, int32_t h, double min_y, double max_y, double cell_size, int32_t tex1, int32_t tex2, int32_t tex3, int32_t tex4, double grass_density, double grass_clump, int32_t* value);
/* Load a raw little-endian uint16 row-major heightfield (wxh samples). Returns an empty (flat zero) field on any error so a broken map renders flat instead of crashing the stage. */
OPDK_API int32_t OPDK_CALL opdk_heightmaps_load(opdk_engine engine, const char* rel_path, int32_t w, int32_t h, opdk_heightfield* made);
/* Load a splat image (RGBA PNG) as per-texel DOMINANT layer indices: R->1, G->2, B->3, A->4 (terrain.lua's layer order). Returns a flat all-layer-1 map on any error. */
OPDK_API int32_t OPDK_CALL opdk_heightmaps_load_splat(opdk_engine engine, const char* rel_path, opdk_splatmap* made);
OPDK_API int32_t OPDK_CALL opdk_image_get_picture(opdk_image image, opdk_picture* made);
OPDK_API int32_t OPDK_CALL opdk_image_set_picture(opdk_image image, opdk_picture value);
/* Material of the quad. */
OPDK_API int32_t OPDK_CALL opdk_impostor_get_material(opdk_impostor impostor, opdk_material* made);
/* The pictures are there. */
OPDK_API int32_t OPDK_CALL opdk_impostor_get_ready(opdk_impostor impostor);
/* Side of the atlas in pixels. */
OPDK_API int32_t OPDK_CALL opdk_impostor_get_size(opdk_impostor impostor, int32_t* value);
/* Views per side of the atlas. */
OPDK_API int32_t OPDK_CALL opdk_impostor_get_views(opdk_impostor impostor, int32_t* value);
/* Draws the pictures again, after a change of the mesh or its material. */
OPDK_API int32_t OPDK_CALL opdk_impostor_redraw(opdk_impostor impostor);
/* Bits of a key or button: 1 it is down, 2 it went down this frame, 4 it was let go this frame. */
OPDK_API int32_t OPDK_CALL opdk_key(opdk_engine engine, const char* name);
/* left, center or right. */
OPDK_API int32_t OPDK_CALL opdk_label_get_side(opdk_label label, char* buffer, int32_t size);
/* left, center or right. */
OPDK_API int32_t OPDK_CALL opdk_label_set_side(opdk_label label, const char* value);
/* The language in use, "en" for example. */
OPDK_API int32_t OPDK_CALL opdk_language(opdk_engine engine, char* buffer, int32_t size);
/* The variant of a file for the language in use, "title_fr.png" for "title.png", or the name itself. */
OPDK_API int32_t OPDK_CALL opdk_language_file(opdk_engine engine, const char* file, char* buffer, int32_t size);
/* Every language with texts, with spaces between them. */
OPDK_API int32_t OPDK_CALL opdk_languages(opdk_engine engine, char* buffer, int32_t size);
/* Text of the last error on this thread. */
OPDK_API int32_t OPDK_CALL opdk_last_error(char* buffer, int32_t size);
/* Several values, all or none. */
OPDK_API int32_t OPDK_CALL opdk_light_set(opdk_light light, const char* values_json);
/* One value. none: back to the default. */
OPDK_API int32_t OPDK_CALL opdk_light_set_key_value(opdk_light light, const char* key, const char* value_json);
OPDK_API int32_t OPDK_CALL opdk_list_add(opdk_list list, const char* row);
OPDK_API int32_t OPDK_CALL opdk_list_clear(opdk_list list);
OPDK_API int32_t OPDK_CALL opdk_list_get_count(opdk_list list, int32_t* value);
/* Number of the marked row from 0, -1 for none. */
OPDK_API int32_t OPDK_CALL opdk_list_get_index(opdk_list list, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_list_remove_row(opdk_list list, int32_t index);
OPDK_API int32_t OPDK_CALL opdk_list_row(opdk_list list, int32_t index, char* buffer, int32_t size);
/* Number of the marked row from 0, -1 for none. */
OPDK_API int32_t OPDK_CALL opdk_list_set_index(opdk_list list, int32_t value);
OPDK_API int32_t OPDK_CALL opdk_list_set_row(opdk_list list, int32_t index, const char* text);
/* 1 hides the mouse and keeps it in the window. */
OPDK_API int32_t OPDK_CALL opdk_lock_mouse(opdk_engine engine, int32_t on);
/* The value now. A colour gives three numbers, a map its texture id, none = none. */
OPDK_API int32_t OPDK_CALL opdk_material_get(opdk_material material, const char* key, char* buffer, int32_t size);
/* Several values, all or none. */
OPDK_API int32_t OPDK_CALL opdk_material_set(opdk_material material, const char* values_json);
/* GLSL for "position", "surface", "light", "output" or "globals". "" removes it. */
OPDK_API int32_t OPDK_CALL opdk_material_set_code(opdk_material material, const char* slot, const char* glsl);
/* One value, live. none: back to the default. Also a name of params or textures. */
OPDK_API int32_t OPDK_CALL opdk_material_set_key_value(opdk_material material, const char* key, const char* value_json);
/* 1 when a key for menus was pressed, or is held long enough to count again: left, right, up, down, accept, cancel, next, previous. opdk_bind gives them other keys as ui_left and so on. */
OPDK_API int32_t OPDK_CALL opdk_menu(opdk_engine engine, const char* way);
/* Add the triangles, placed as a model, to a collider. */
OPDK_API int32_t OPDK_CALL opdk_mesh_build_collider(opdk_mesh mesh, opdk_mesh_collider mc, double x, double y, double z, double yaw_deg, double scale);
OPDK_API int32_t OPDK_CALL opdk_mesh_collider_add_quad(opdk_mesh_collider mesh_collider, double ax, double ay, double az, double bx, double by, double bz, double cx, double cy, double cz, double dx, double dy, double dz);
OPDK_API int32_t OPDK_CALL opdk_mesh_collider_add_to_world(opdk_mesh_collider mesh_collider, opdk_world w);
OPDK_API int32_t OPDK_CALL opdk_mesh_collider_add_tri(opdk_mesh_collider mesh_collider, double ax, double ay, double az, double bx, double by, double bz, double cx, double cy, double cz);
OPDK_API int32_t OPDK_CALL opdk_mesh_collider_clear(opdk_mesh_collider mesh_collider);
OPDK_API int32_t OPDK_CALL opdk_mesh_collider_tri_count(opdk_mesh_collider mesh_collider, int32_t* value);
/* minX, minY, minZ, maxX, maxY, maxZ; zeros before the mesh is complete. */
OPDK_API int32_t OPDK_CALL opdk_mesh_get_bounds(opdk_mesh mesh, double values[6]);
OPDK_API int32_t OPDK_CALL opdk_mesh_get_count(opdk_mesh mesh, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_mesh_get_triangles(opdk_mesh mesh, int32_t* value);
/* Little-endian 32-bit indices, three per triangle, counted from 0. */
OPDK_API int32_t OPDK_CALL opdk_mesh_set_indices(opdk_mesh mesh, const uint8_t* bytes, int32_t bytes_size);
/* Little-endian vertices for the whole mesh. */
OPDK_API int32_t OPDK_CALL opdk_mesh_set_vertices(opdk_mesh mesh, const uint8_t* bytes, int32_t bytes_size);
/* Little-endian vertices from vertex from on, counted from 0. */
OPDK_API int32_t OPDK_CALL opdk_mesh_set_vertices_from(opdk_mesh mesh, const uint8_t* bytes, int32_t bytes_size, double from);
/* Number of animations (0 for a static model). */
OPDK_API int32_t OPDK_CALL opdk_model_anim_count(opdk_model model, int32_t* value);
/* Name of animation i (empty if none). */
OPDK_API int32_t OPDK_CALL opdk_model_anim_name(opdk_model model, int32_t i, char* buffer, int32_t size);
/* Bake the bind-pose triangles, placed at the given world transform, into a MeshCollider (feed it to PhysicsWorld:AddMesh between BeginStatic/EndStatic). */
OPDK_API int32_t OPDK_CALL opdk_model_build_collider(opdk_model model, opdk_mesh_collider mc, double x, double y, double z, double yaw_deg, double scale);
/* Drop ALL part->object routing. */
OPDK_API int32_t OPDK_CALL opdk_model_clear_part_objects(opdk_model model);
/* Duration in seconds of animation i (0 if none). */
OPDK_API int32_t OPDK_CALL opdk_model_duration(opdk_model model, int32_t i, double* value);
/* Model-space bind-pose AABB (for auto box colliders / placement bounds). */
OPDK_API int32_t OPDK_CALL opdk_model_get_bounds(opdk_model model, double values[6]);
/* Whether smooth shading is on (see System). */
OPDK_API int32_t OPDK_CALL opdk_model_get_smooth_shading(opdk_model model);
/* Number of skin joints (0 without a skin). */
OPDK_API int32_t OPDK_CALL opdk_model_joint_count(opdk_model model, int32_t* value);
/* Matrix of joint j in model space at a clip and time (-1: at rest), 16 numbers row by row as for ObjSetTransform16. */
OPDK_API int32_t OPDK_CALL opdk_model_joint_matrix(opdk_model model, int32_t anim, double time, int32_t j, double values[16]);
/* The glTF node name of joint j (0-based), or "". */
OPDK_API int32_t OPDK_CALL opdk_model_joint_name(opdk_model model, int32_t j, char* buffer, int32_t size);
/* The joint that is joint j's nearest joint ancestor, or -1. */
OPDK_API int32_t OPDK_CALL opdk_model_joint_parent(opdk_model model, int32_t j, int32_t* value);
/* Where joint j is in model space (scale 1) at animation anim and time (-1: the bind pose). */
OPDK_API int32_t OPDK_CALL opdk_model_joint_position(opdk_model model, int32_t anim, double time, int32_t j, double values[3]);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_b(opdk_model_light model_light, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_dx(opdk_model_light model_light, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_dy(opdk_model_light model_light, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_dz(opdk_model_light model_light, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_g(opdk_model_light model_light, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_inner(opdk_model_light model_light, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_intensity(opdk_model_light model_light, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_name(opdk_model_light model_light, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_node(opdk_model_light model_light, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_outer(opdk_model_light model_light, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_r(opdk_model_light model_light, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_range(opdk_model_light model_light, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_type(opdk_model_light model_light, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_x(opdk_model_light model_light, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_y(opdk_model_light model_light, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_light_get_z(opdk_model_light model_light, double* value);
/* Loads a model of the asset folder (glTF, GLB or OBJ). options_json may be NULL. */
OPDK_API int32_t OPDK_CALL opdk_model_load(opdk_engine engine, const char* file, const char* options_json, opdk_model* model);
OPDK_API int32_t OPDK_CALL opdk_model_material_count(opdk_model model, int32_t* value);
/* glTF emissiveFactor of a material (0,0,0 when none) ? lets stages auto-mark glowing parts. */
OPDK_API int32_t OPDK_CALL opdk_model_material_emissive(opdk_model model, int32_t mat, double values[3]);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_a(opdk_model_material model_material, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_alpha(opdk_model_material model_material, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_b(opdk_model_material model_material, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_base_map(opdk_model_material model_material);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_cutoff(opdk_model_material model_material, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_double_sided(opdk_model_material model_material);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_emissive_b(opdk_model_material model_material, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_emissive_g(opdk_model_material model_material, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_emissive_map(opdk_model_material model_material);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_emissive_r(opdk_model_material model_material, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_emissive_strength(opdk_model_material model_material, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_g(opdk_model_material model_material, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_metal(opdk_model_material model_material, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_name(opdk_model_material model_material, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_normal_map(opdk_model_material model_material);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_occlusion_map(opdk_model_material model_material);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_orm_map(opdk_model_material model_material);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_r(opdk_model_material model_material, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_rough(opdk_model_material model_material, double* value);
OPDK_API int32_t OPDK_CALL opdk_model_material_get_unlit(opdk_model_material model_material);
/* A material as the file has it, null when out of range. */
OPDK_API int32_t OPDK_CALL opdk_model_material_info(opdk_model model, int32_t mat, opdk_model_material* made);
OPDK_API int32_t OPDK_CALL opdk_model_material_name(opdk_model model, int32_t mat, char* buffer, int32_t size);
/* Number of morph targets with different names. */
OPDK_API int32_t OPDK_CALL opdk_model_morph_count(opdk_model model, int32_t* value);
/* Name of a morph target, "morph" and its number when the file has none. */
OPDK_API int32_t OPDK_CALL opdk_model_morph_name(opdk_model model, int32_t i, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_model_part_count(opdk_model model, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_model_part_material(opdk_model model, int32_t part, int32_t* value);
/* Pose the model at animation anim/time (static models ignore these): its triangles go into scene object objId in model space, rebuilt only when the pose changed since that object's last Pose, and the object's transform places them (translation, Y-rotation in degrees, uniform scale). */
OPDK_API int32_t OPDK_CALL opdk_model_pose(opdk_model model, opdk_scene scene, int32_t obj_id, int32_t anim, double time, double x, double y, double z, double yaw_deg, double scale);
/* Pose the model from where its joints are (ragdolls): pts holds 3 numbers per joint (x, y, z in model space, joint order, 1-based), and the pose at anim/time is the rest it bends from. */
OPDK_API int32_t OPDK_CALL opdk_model_pose_joints(opdk_model model, opdk_scene scene, int32_t obj_id, int32_t anim, double time, const char* pts_json, double x, double y, double z, double yaw_deg, double scale);
/* Register the model's materials/textures into a scene (call once per scene). */
OPDK_API int32_t OPDK_CALL opdk_model_register(opdk_model model, opdk_scene scene);
/* Route a part's triangles into their own scene object on Pose (so the stage can set transparency/emissive/mirror flags on just that part). objId -1 clears the routing. */
OPDK_API int32_t OPDK_CALL opdk_model_set_part_object(opdk_model model, int32_t part, int32_t obj_id);
/* Shade the posed triangles as if the model were turned by its yaw rounded to deg degrees; the placement keeps the exact yaw. */
OPDK_API int32_t OPDK_CALL opdk_model_set_shade_yaw_step(opdk_model model, double deg);
/* Shade this model smoothly from its glTF vertex normals (NORMAL) instead of one flat shade per triangle; primitives without normals stay flat. */
OPDK_API int32_t OPDK_CALL opdk_model_set_smooth_shading(opdk_model model, int32_t on);
/* Free this model's scene textures; delete its objects first. Register restores them. */
OPDK_API int32_t OPDK_CALL opdk_model_unregister(opdk_model model, opdk_scene scene);
/* What the file holds and the loader drops, one kind per line; "" when nothing. */
OPDK_API int32_t OPDK_CALL opdk_model_warnings(opdk_model model, char* buffer, int32_t size);
/* Plays the clips of a glTF model for one character; none for another kind of model, LastError says why. */
OPDK_API int32_t OPDK_CALL opdk_models_create_animator(opdk_engine engine, opdk_model model, opdk_animator* made);
/* Drop a glTF file from the cache; delete its objects and Unregister first. */
OPDK_API int32_t OPDK_CALL opdk_models_evict(opdk_engine engine, const char* rel_path);
/* Drop only what was loaded with these options. */
OPDK_API int32_t OPDK_CALL opdk_models_evict_options(opdk_engine engine, const char* rel_path, const char* options_json);
OPDK_API int32_t OPDK_CALL opdk_models_is_ready(opdk_engine engine, const char* rel_path);
OPDK_API int32_t OPDK_CALL opdk_models_is_ready_options(opdk_engine engine, const char* rel_path, const char* options_json);
/* Why the last Load gave none, "" when it gave a model. */
OPDK_API int32_t OPDK_CALL opdk_models_last_error(opdk_engine engine, char* buffer, int32_t size);
/* Process memory as "key=megabytes" pairs, without a scene. */
OPDK_API int32_t OPDK_CALL opdk_models_memory_report(opdk_engine engine, char* buffer, int32_t size);
/* plan shared atlas sizes before streaming static scenery, with maximum scale per model file. */
OPDK_API int32_t OPDK_CALL opdk_models_plan_model_images(opdk_engine engine, const char* placements_json, int32_t height, double distance, double shortest, double fov, opdk_heightfield terrain, double cell, double range);
/* Worker-thread read ahead of Load; false for non-glTF files. */
OPDK_API int32_t OPDK_CALL opdk_models_preload(opdk_engine engine, const char* rel_path);
/* Preload with the options of the later Load. */
OPDK_API int32_t OPDK_CALL opdk_models_preload_options(opdk_engine engine, const char* rel_path, const char* options_json);
/* Drop the process-wide model file caches (GLB and OBJ; stage exit). Worlds that keep running must reload their models afterwards ? OWM3d calls this from World:dispose() only. */
OPDK_API int32_t OPDK_CALL opdk_models_purge_cache(opdk_engine engine);
/* opt in to verified compressed mip chains from the stage texture cache. */
OPDK_API int32_t OPDK_CALL opdk_models_set_compressed_images(opdk_engine engine, opdk_scene scene, int32_t enabled);
/* prefer adjacent .paint.png base colours. */
OPDK_API int32_t OPDK_CALL opdk_models_set_painted_images(opdk_engine engine, int32_t enabled);
/* The mouse in the size of the game. Returns 1 while it is inside the picture. */
OPDK_API int32_t OPDK_CALL opdk_mouse(opdk_engine engine, double* x, double* y);
/* The same bits for a mouse button. */
OPDK_API int32_t OPDK_CALL opdk_mouse_button(opdk_engine engine, const char* name);
/* Movement of the mouse in pixels and of its wheel since the last call. */
OPDK_API int32_t OPDK_CALL opdk_mouse_moved(opdk_engine engine, double* x, double* y, double* wheel);
/* 1 with the next event, 0 when there is none. Kinds: 1 window active, 2 not active, 3 a file was dropped (opdk_event_text has its path), 4 the window should close. */
OPDK_API int32_t OPDK_CALL opdk_next_event(opdk_engine engine, int32_t* kind);
/* The oldest line of the log as "level: text", taken out when it fits into the buffer. 0 when there is none. */
OPDK_API int32_t OPDK_CALL opdk_next_log(char* buffer, int32_t size);
/* LeftX, LeftY, RightX, RightY from -1 to 1, LeftTrigger, RightTrigger from 0 to 1. */
OPDK_API int32_t OPDK_CALL opdk_pad_axis(opdk_engine engine, int32_t pad, const char* axis, float* value);
OPDK_API int32_t OPDK_CALL opdk_pad_count(opdk_engine engine);
OPDK_API int32_t OPDK_CALL opdk_panel_add_button(opdk_panel panel, const char* text, float x, float y, float width, float height, opdk_button* made);
OPDK_API int32_t OPDK_CALL opdk_panel_add_choice(opdk_panel panel, const char* text, float x, float y, float width, float height, opdk_choice* made);
OPDK_API int32_t OPDK_CALL opdk_panel_add_image(opdk_panel panel, opdk_picture picture, float x, float y, float width, float height, opdk_image* made);
OPDK_API int32_t OPDK_CALL opdk_panel_add_label(opdk_panel panel, const char* text, float x, float y, float width, float height, opdk_label* made);
OPDK_API int32_t OPDK_CALL opdk_panel_add_list(opdk_panel panel, float x, float y, float width, float height, opdk_list* made);
OPDK_API int32_t OPDK_CALL opdk_panel_add_panel(opdk_panel panel, const char* direction, float x, float y, float width, float height, opdk_panel* made);
OPDK_API int32_t OPDK_CALL opdk_panel_add_progress(opdk_panel panel, const char* text, float x, float y, float width, float height, opdk_progress* made);
OPDK_API int32_t OPDK_CALL opdk_panel_add_slider(opdk_panel panel, const char* text, double minimum, double maximum, double value, double step, float x, float y, float width, float height, opdk_slider* made);
OPDK_API int32_t OPDK_CALL opdk_panel_add_text_box(opdk_panel panel, const char* text, float x, float y, float width, float height, opdk_textbox* made);
OPDK_API int32_t OPDK_CALL opdk_panel_add_toggle(opdk_panel panel, const char* text, int32_t on, float x, float y, float width, float height, opdk_toggle* made);
OPDK_API int32_t OPDK_CALL opdk_panel_clear(opdk_panel panel);
OPDK_API int32_t OPDK_CALL opdk_panel_close(opdk_panel panel);
/* The cancel key closes it, when it was opened with Open. */
OPDK_API int32_t OPDK_CALL opdk_panel_get_cancel_closes(opdk_panel panel);
OPDK_API int32_t OPDK_CALL opdk_panel_get_count(opdk_panel panel, int32_t* value);
/* "free": every element says its place. "column", "row": one after the other. */
OPDK_API int32_t OPDK_CALL opdk_panel_get_direction(opdk_panel panel, char* buffer, int32_t size);
/* false: no face and no border around the elements. */
OPDK_API int32_t OPDK_CALL opdk_panel_get_framed(opdk_panel panel);
OPDK_API int32_t OPDK_CALL opdk_panel_get_is_open(opdk_panel panel);
OPDK_API int32_t OPDK_CALL opdk_panel_item(opdk_panel panel, int32_t index, opdk_element* made);
/* Shows it on top. Everything below waits until it is closed. */
OPDK_API int32_t OPDK_CALL opdk_panel_open(opdk_panel panel);
/* The cancel key closes it, when it was opened with Open. */
OPDK_API int32_t OPDK_CALL opdk_panel_set_cancel_closes(opdk_panel panel, int32_t value);
/* "free": every element says its place. "column", "row": one after the other. */
OPDK_API int32_t OPDK_CALL opdk_panel_set_direction(opdk_panel panel, const char* value);
/* false: no face and no border around the elements. */
OPDK_API int32_t OPDK_CALL opdk_panel_set_framed(opdk_panel panel, int32_t value);
OPDK_API int32_t OPDK_CALL opdk_path_count(opdk_path path, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_path_x(opdk_path path, int32_t i, double* value);
OPDK_API int32_t OPDK_CALL opdk_path_y(opdk_path path, int32_t i, double* value);
OPDK_API int32_t OPDK_CALL opdk_path_z(opdk_path path, int32_t i, double* value);
OPDK_API int32_t OPDK_CALL opdk_pathfinding_new_graph(opdk_engine engine, opdk_graph* made);
OPDK_API int32_t OPDK_CALL opdk_physics_new_world(opdk_engine engine, opdk_world* made);
/* Removes the per-instance gradient map. */
OPDK_API int32_t OPDK_CALL opdk_picture_clear_gradient_map(opdk_picture picture);
/* A picture made of RGBA bytes from the top left. */
OPDK_API int32_t OPDK_CALL opdk_picture_create(opdk_engine engine, int32_t width, int32_t height, const uint8_t* rgba, opdk_canvas* picture);
OPDK_API int32_t OPDK_CALL opdk_picture_draw(opdk_picture picture, double x, double y);
OPDK_API int32_t OPDK_CALL opdk_picture_draw_at_anchor(opdk_picture picture, double x, double y, const char* anchor);
/* Draw a rotated source rectangle at its centre and reset opacity, rotation and scale. */
OPDK_API int32_t OPDK_CALL opdk_picture_draw_crop_at_center(opdk_picture picture, double x, double y, int32_t sx, int32_t sy, int32_t w, int32_t h, float kx, float ky, float angle, float opacity);
/* Draw a tinted image at the top left in pixels or around its centre at a relative scale. */
OPDK_API int32_t OPDK_CALL opdk_picture_draw_piece(opdk_picture picture, double x, double y, double w, double h, int32_t centre, float angle, float opacity, float r, float g, float b);
OPDK_API int32_t OPDK_CALL opdk_picture_draw_rect(opdk_picture picture, double x, double y, int32_t rect_x, int32_t rect_y, int32_t rect_width, int32_t rect_height);
OPDK_API int32_t OPDK_CALL opdk_picture_draw_rect_at_anchor(opdk_picture picture, double x, double y, int32_t rect_x, int32_t rect_y, int32_t rect_width, int32_t rect_height, const char* anchor);
OPDK_API int32_t OPDK_CALL opdk_picture_get_blend_mode(opdk_picture picture, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_picture_get_color(opdk_picture picture, float values[3]);
OPDK_API int32_t OPDK_CALL opdk_picture_get_height(opdk_picture picture, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_picture_get_loaded(opdk_picture picture);
OPDK_API int32_t OPDK_CALL opdk_picture_get_opacity(opdk_picture picture, float* value);
OPDK_API int32_t OPDK_CALL opdk_picture_get_pointer(opdk_picture picture, uint32_t* value);
OPDK_API int32_t OPDK_CALL opdk_picture_get_ready(opdk_picture picture);
OPDK_API int32_t OPDK_CALL opdk_picture_get_rotation(opdk_picture picture, float* value);
OPDK_API int32_t OPDK_CALL opdk_picture_get_width(opdk_picture picture, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_picture_get_wrap_mode(opdk_picture picture, char* buffer, int32_t size);
/* Loads a picture of the asset folder. Its size is known at once, its pixels may come a few frames later. */
OPDK_API int32_t OPDK_CALL opdk_picture_load(opdk_engine engine, const char* file, opdk_picture* picture);
OPDK_API int32_t OPDK_CALL opdk_picture_set_blend_mode(opdk_picture picture, const char* mode);
OPDK_API int32_t OPDK_CALL opdk_picture_set_color(opdk_picture picture, float red, float green, float blue);
OPDK_API int32_t OPDK_CALL opdk_picture_set_opacity(opdk_picture picture, float opacity);
OPDK_API int32_t OPDK_CALL opdk_picture_set_rotation(opdk_picture picture, float angle);
OPDK_API int32_t OPDK_CALL opdk_picture_set_scale(opdk_picture picture, float scale_x, float scale_y);
OPDK_API int32_t OPDK_CALL opdk_picture_set_use_noise_effect(opdk_picture picture, int32_t use_noise_effect);
OPDK_API int32_t OPDK_CALL opdk_picture_set_wrap_mode(opdk_picture picture, const char* mode);
/* New RGBA bytes for a picture of opdk_picture_create, all of them. */
OPDK_API int32_t OPDK_CALL opdk_picture_update(opdk_picture picture, const uint8_t* rgba, int32_t rgba_size);
/* 0 to 1. */
OPDK_API int32_t OPDK_CALL opdk_progress_get_value(opdk_progress progress, double* value);
/* 0 to 1. */
OPDK_API int32_t OPDK_CALL opdk_progress_set_value(opdk_progress progress, double value);
/* The 3D quality in use, "low" to "ultra". */
OPDK_API int32_t OPDK_CALL opdk_quality(opdk_engine engine, char* buffer, int32_t size);
/* The next opdk_begin_frame returns 0. */
OPDK_API int32_t OPDK_CALL opdk_quit(opdk_engine engine);
OPDK_API int32_t OPDK_CALL opdk_ray_get_dx(opdk_ray ray, double* value);
OPDK_API int32_t OPDK_CALL opdk_ray_get_dy(opdk_ray ray, double* value);
OPDK_API int32_t OPDK_CALL opdk_ray_get_dz(opdk_ray ray, double* value);
OPDK_API int32_t OPDK_CALL opdk_ray_get_len(opdk_ray ray, double* value);
OPDK_API int32_t OPDK_CALL opdk_ray_get_ox(opdk_ray ray, double* value);
OPDK_API int32_t OPDK_CALL opdk_ray_get_oy(opdk_ray ray, double* value);
OPDK_API int32_t OPDK_CALL opdk_ray_get_oz(opdk_ray ray, double* value);
OPDK_API int32_t OPDK_CALL opdk_ray_set(opdk_ray ray, double ox, double oy, double oz, double dx, double dy, double dz, double len);
OPDK_API int32_t OPDK_CALL opdk_ray_set_dx(opdk_ray ray, double value);
OPDK_API int32_t OPDK_CALL opdk_ray_set_dy(opdk_ray ray, double value);
OPDK_API int32_t OPDK_CALL opdk_ray_set_dz(opdk_ray ray, double value);
OPDK_API int32_t OPDK_CALL opdk_ray_set_len(opdk_ray ray, double value);
OPDK_API int32_t OPDK_CALL opdk_ray_set_ox(opdk_ray ray, double value);
OPDK_API int32_t OPDK_CALL opdk_ray_set_oy(opdk_ray ray, double value);
OPDK_API int32_t OPDK_CALL opdk_ray_set_oz(opdk_ray ray, double value);
/* New size of the window given to opdk_create_on or opdk_create_with. */
OPDK_API int32_t OPDK_CALL opdk_resize(opdk_engine engine, int32_t width, int32_t height);
OPDK_API int32_t OPDK_CALL opdk_rooms_broadcast(opdk_rooms rooms, const char* channel, const char* data);
OPDK_API int32_t OPDK_CALL opdk_rooms_connected(opdk_rooms rooms);
/* Opens a room and gives the code with which other players join it. stage_id names the game or its mode, payload is for the game. max_players: how many can join. */
OPDK_API int32_t OPDK_CALL opdk_rooms_create_room(opdk_rooms rooms, const char* stage_id, const char* payload, int32_t max_players, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_rooms_event_channel(opdk_rooms rooms, char* buffer, int32_t size);
/* What was sent, or the text of an error. */
OPDK_API int32_t OPDK_CALL opdk_rooms_event_data(opdk_rooms rooms, char* buffer, int32_t size);
/* Kind of the last event: connected, joined, left, message, hostrole, roomclosed or error. */
OPDK_API int32_t OPDK_CALL opdk_rooms_event_kind(opdk_rooms rooms, char* buffer, int32_t size);
/* Test/advanced hook: when > 0, this room uses this port instead of the default. */
OPDK_API int32_t OPDK_CALL opdk_rooms_get_port_override(opdk_rooms rooms, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_rooms_has_host_role(opdk_rooms rooms);
OPDK_API int32_t OPDK_CALL opdk_rooms_host_role_id(opdk_rooms rooms, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_rooms_is_host(opdk_rooms rooms);
/* Join a room from its code (async - success/failure arrives as a "connected"/"error" event). */
OPDK_API int32_t OPDK_CALL opdk_rooms_join_room(opdk_rooms rooms, const char* room_code);
/* Disconnect. A leaving SERVER hands the room to a successor when other players remain (socket migration); the room only closes for everyone when no successor exists. */
OPDK_API int32_t OPDK_CALL opdk_rooms_leave(opdk_rooms rooms);
/* 1 with the next event, 0 when there is none. peer: the player it is about. Its kind, channel and text: opdk_rooms_event_kind and so on. */
OPDK_API int32_t OPDK_CALL opdk_rooms_next_event(opdk_rooms rooms, int32_t* peer);
/* Rooms where players of the game meet over the internet or a local network. Leave the room before the end. */
OPDK_API int32_t OPDK_CALL opdk_rooms_open(opdk_engine engine, opdk_rooms* rooms);
/* Decode a room code's stage id WITHOUT connecting (so the join UI can route to the right stage), or null if the code is invalid. */
OPDK_API int32_t OPDK_CALL opdk_rooms_peek_stage_id(opdk_rooms rooms, const char* room_code, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_rooms_peer_count(opdk_rooms rooms, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_rooms_peers_json(opdk_rooms rooms, char* buffer, int32_t size);
/* (Server only) hand the host role to the next player in join order - call after each play. */
OPDK_API int32_t OPDK_CALL opdk_rooms_rotate_host(opdk_rooms rooms);
OPDK_API int32_t OPDK_CALL opdk_rooms_self_id(opdk_rooms rooms, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_rooms_send_to(opdk_rooms rooms, int32_t peer_id, const char* channel, const char* data);
/* (Server only) set the host role to a specific peer and announce it. */
OPDK_API int32_t OPDK_CALL opdk_rooms_set_host_role(opdk_rooms rooms, int32_t peer_id);
OPDK_API int32_t OPDK_CALL opdk_rooms_set_local_player(opdk_rooms rooms, const char* info_json);
/* Test/advanced hook: when > 0, this room uses this port instead of the default. */
OPDK_API int32_t OPDK_CALL opdk_rooms_set_port_override(opdk_rooms rooms, int32_t value);
/* Own servers where players find each other, "address:port" with spaces between them, the same for all players. "" for none, before opdk_rooms_create_room. */
OPDK_API int32_t OPDK_CALL opdk_rooms_use_servers(const char* servers);
OPDK_API int32_t OPDK_CALL opdk_save_delete(opdk_engine engine, const char* slot);
OPDK_API int32_t OPDK_CALL opdk_save_exists(opdk_engine engine, const char* slot);
/* The text of a saved game. Look with opdk_save_exists first: a missing one is an error. */
OPDK_API int32_t OPDK_CALL opdk_save_read(opdk_engine engine, const char* slot, char* buffer, int32_t size);
/* Writes a saved game; the one before stays as a spare. */
OPDK_API int32_t OPDK_CALL opdk_save_write(opdk_engine engine, const char* slot, const char* text);
/* Places that push the plants aside: up to 16 of {x, y, z, radius}. none: none. */
OPDK_API int32_t OPDK_CALL opdk_scatter_bend(opdk_scatter scatter, const char* points_json);
/* Number of plants. */
OPDK_API int32_t OPDK_CALL opdk_scatter_get_count(opdk_scatter scatter, int32_t* value);
/* Several values, all or none. */
OPDK_API int32_t OPDK_CALL opdk_scatter_set(opdk_scatter scatter, const char* values_json);
/* One value. none: back to the default. */
OPDK_API int32_t OPDK_CALL opdk_scatter_set_key_value(opdk_scatter scatter, const char* key, const char* value_json);
/* Plants from bytes: five little-endian floats each, x, y, z, turn in degrees, size. */
OPDK_API int32_t OPDK_CALL opdk_scatter_set_points(opdk_scatter scatter, const uint8_t* bytes, int32_t bytes_size);
/* Axis-aligned box from (minx,miny,minz) to (maxx,maxy,maxz). */
OPDK_API int32_t OPDK_CALL opdk_scene_add_box(opdk_scene scene, double minx, double miny, double minz, double maxx, double maxy, double maxz, int32_t mat, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_scene_add_box_material(opdk_scene scene, double minx, double miny, double minz, double maxx, double maxy, double maxz, opdk_material mat, int32_t* value);
/* Add a point light at (x,y,z), colour (r,g,b) linear 0-1 x intensity. The raytracer uses inverse-square falloff; the rasterizer (if lit) too. With linear light both use lightFall. */
OPDK_API int32_t OPDK_CALL opdk_scene_add_light(opdk_scene scene, double x, double y, double z, double r, double g, double b, double intensity);
/* Like Double,System but with a finite falloff radius (light reaches zero at range) ? used by the rasterizer's forward lighting (e.g. voxel torches). The raytracer uses inverse-square, and ends it at the range with the "ranges" setting. */
OPDK_API int32_t OPDK_CALL opdk_scene_add_light_ranged(opdk_scene scene, double x, double y, double z, double r, double g, double b, double intensity, double range);
/* Infinite plane through (px,py,pz) with normal (nx,ny,nz) (auto-normalised). */
OPDK_API int32_t OPDK_CALL opdk_scene_add_plane(opdk_scene scene, double px, double py, double pz, double nx, double ny, double nz, int32_t mat, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_scene_add_plane_material(opdk_scene scene, double px, double py, double pz, double nx, double ny, double nz, opdk_material mat, int32_t* value);
/* Ray-marched SDF preset: "sphere" | "roundbox" | "torus" | "capsule" | "gyroid" | "octahedron" | "gem"/"diamond" (round brilliant cut, axis +z) at (cx,cy,cz) with per-axis scale (sx,sy,sz). */
OPDK_API int32_t OPDK_CALL opdk_scene_add_sdf(opdk_scene scene, const char* preset, double cx, double cy, double cz, double sx, double sy, double sz, int32_t mat, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_scene_add_sdf_material(opdk_scene scene, const char* preset, double cx, double cy, double cz, double sx, double sy, double sz, opdk_material mat, int32_t* value);
/* The shape at (cx, cy, cz) in a box of half sizes (sx, sy, sz); the surface ends at that box. */
OPDK_API int32_t OPDK_CALL opdk_scene_add_sdf_shape(opdk_scene scene, opdk_shape shape, double cx, double cy, double cz, double sx, double sy, double sz, int32_t mat, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_scene_add_sdf_shape_material(opdk_scene scene, opdk_shape shape, double cx, double cy, double cz, double sx, double sy, double sz, opdk_material mat, int32_t* value);
/* Sphere centred (cx,cy,cz) radius r with material mat (r is kept above 0: a negative radius would turn the normals inward). */
OPDK_API int32_t OPDK_CALL opdk_scene_add_sphere(opdk_scene scene, double cx, double cy, double cz, double r, int32_t mat, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_scene_add_sphere_material(opdk_scene scene, double cx, double cy, double cz, double r, opdk_material mat, int32_t* value);
/* Torus at (cx,cy,cz): major radius R, minor radius r, axis 0=X,1=Y,2=Z. */
OPDK_API int32_t OPDK_CALL opdk_scene_add_torus(opdk_scene scene, double cx, double cy, double cz, double big_r, double r, int32_t axis, int32_t mat, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_scene_add_torus_material(opdk_scene scene, double cx, double cy, double cz, double big_r, double r, int32_t axis, opdk_material mat, int32_t* value);
/* Silhouette OUTLINE post-pass on the CPU canvas: inks every transparent pixel within thickness px of the rendered shape, with a ~1px ANTI-ALIASED falloff at the rim. */
OPDK_API int32_t OPDK_CALL opdk_scene_apply_outline(opdk_scene scene, int32_t r, int32_t g, int32_t b, int32_t thickness);
/* Starts to compute light for the objects of the scene as they are now. An unknown key, id or value is an error. */
OPDK_API int32_t OPDK_CALL opdk_scene_bake(opdk_scene scene, const char* options_json, opdk_bake_job* made);
/* start a new reload interval before placing or building under cover. */
OPDK_API int32_t OPDK_CALL opdk_scene_begin_image_cover(opdk_scene scene);
/* The next frame starts afresh: nothing is kept from the frames before. For a teleport or a new view. */
OPDK_API int32_t OPDK_CALL opdk_scene_camera_cut(opdk_scene scene);
OPDK_API int32_t OPDK_CALL opdk_scene_clear(opdk_scene scene, int32_t r, int32_t g, int32_t b, int32_t a);
OPDK_API int32_t OPDK_CALL opdk_scene_clear_depth(opdk_scene scene);
OPDK_API int32_t OPDK_CALL opdk_scene_clear_lights(opdk_scene scene);
/* Remove every object and particle system (e.g. */
OPDK_API int32_t OPDK_CALL opdk_scene_clear_objects(opdk_scene scene);
OPDK_API int32_t OPDK_CALL opdk_scene_clear_primitives(opdk_scene scene);
/* Reset the whole raytracer model (materials, lights, primitives) for a scene swap. */
OPDK_API int32_t OPDK_CALL opdk_scene_clear_raytrace_model(opdk_scene scene);
/* Drop every REBUILDABLE render cache: the CPU reflection canvases/depths/pixel buffers and (on the GPU renderer) the per-object VBO cache, merged static buffers and reflection FBO targets. */
OPDK_API int32_t OPDK_CALL opdk_scene_clear_render_caches(opdk_scene scene);
/* Clear to transparent, same as Clear(0, 0, 0, 0). */
OPDK_API int32_t OPDK_CALL opdk_scene_clear_transparent(opdk_scene scene);
OPDK_API int32_t OPDK_CALL opdk_scene_collect_in_background(opdk_scene scene);
/* A 3D scene with a picture of this size. */
OPDK_API int32_t OPDK_CALL opdk_scene_create(opdk_engine engine, int32_t width, int32_t height, opdk_scene* scene);
/* A picture laid over surfaces with a material. Later ones lie on top. */
OPDK_API int32_t OPDK_CALL opdk_scene_create_decal(opdk_scene scene, const char* values_json, opdk_decal* made);
/* Particles described by data. Update it, or all with UpdateEmitters. */
OPDK_API int32_t OPDK_CALL opdk_scene_create_emitter(opdk_scene scene, const char* values_json, opdk_emitter* made);
/* A box or ball of fog. It shows while SetVolumetricFog is on. */
OPDK_API int32_t OPDK_CALL opdk_scene_create_fog_volume(opdk_scene scene, const char* values_json, opdk_fog* made);
/* Pictures of a mesh or model from many sides, for the last level of ObjSetLods and CreateScatter. options: views (4 to 16 per side), size (of the atlas in pixels), half (only from above), material (of a mesh). */
OPDK_API int32_t OPDK_CALL opdk_scene_create_impostor(opdk_scene scene, const char* source_json, const char* options_json, opdk_impostor* made);
/* A lamp that can be moved and changed. Its numbers are linear light in every scene. */
OPDK_API int32_t OPDK_CALL opdk_scene_create_light(opdk_scene scene, const char* values_json, opdk_light* made);
/* A material from a table of values. An unknown key or a wrong value is an error. */
OPDK_API int32_t OPDK_CALL opdk_scene_create_material(opdk_scene scene, const char* values_json, opdk_material* made);
/* An empty mesh. options: attributes (names in byte order), count (vertices), texture (id), bounds {minX, minY, minZ, maxX, maxY, maxZ}. */
OPDK_API int32_t OPDK_CALL opdk_scene_create_mesh(opdk_scene scene, const char* options_json, opdk_mesh* made);
/* Many plants of one kind: on a list of points, or spread over an area by a seed. */
OPDK_API int32_t OPDK_CALL opdk_scene_create_scatter(opdk_scene scene, const char* values_json, opdk_scatter* made);
/* A shape for AddSDF. */
OPDK_API int32_t OPDK_CALL opdk_scene_create_shape(opdk_scene scene, const char* options_json, opdk_shape* made);
/* A picture that passes write to. options: format, scale (of the 3D view) or width and height, history, filter. A name used before is replaced. */
OPDK_API int32_t OPDK_CALL opdk_scene_create_target(opdk_scene scene, const char* name, const char* options_json, opdk_target* made);
/* An object with a height map and up to 8 layers. The values are a table, an unknown key is an error. */
OPDK_API int32_t OPDK_CALL opdk_scene_create_terrain(opdk_scene scene, const char* values_json, int32_t* value);
/* Remove an object and its geometry. */
OPDK_API int32_t OPDK_CALL opdk_scene_delete_object(opdk_scene scene, int32_t id);
OPDK_API int32_t OPDK_CALL opdk_scene_draw(opdk_scene scene, int32_t x, int32_t y);
OPDK_API int32_t OPDK_CALL opdk_scene_draw_at_anchor(opdk_scene scene, int32_t x, int32_t y, const char* anchor);
/* 2D line in the colour buffer (screen pixels), drawn on top (no depth). */
OPDK_API int32_t OPDK_CALL opdk_scene_draw_line(opdk_scene scene, int32_t x0, int32_t y0, int32_t x1, int32_t y1, int32_t r, int32_t g, int32_t b);
/* Blit the rendered scene scaled/tinted/faded at an anchor ? used by 3D CHARACTERS, whose draw contract (scale/opacity/colour) comes from the 2D chara pipeline. */
OPDK_API int32_t OPDK_CALL opdk_scene_draw_scaled(opdk_scene scene, int32_t x, int32_t y, double scale_x, double scale_y, double opacity, double r, double g, double b, const char* anchor);
/* Bypass or resume a post pass without losing inputs. */
OPDK_API int32_t OPDK_CALL opdk_scene_enable_post_pass(opdk_scene scene, const char* name, int32_t on);
OPDK_API int32_t OPDK_CALL opdk_scene_fill_rect(opdk_scene scene, int32_t x, int32_t y, int32_t w, int32_t h, int32_t r, int32_t g, int32_t b, int32_t a);
OPDK_API int32_t OPDK_CALL opdk_scene_get_camera_forward(opdk_scene scene, double values[3]);
OPDK_API int32_t OPDK_CALL opdk_scene_get_camera_fov(opdk_scene scene, double* value);
OPDK_API int32_t OPDK_CALL opdk_scene_get_camera_near(opdk_scene scene, double* value);
OPDK_API int32_t OPDK_CALL opdk_scene_get_camera_pitch(opdk_scene scene, double* value);
OPDK_API int32_t OPDK_CALL opdk_scene_get_camera_position(opdk_scene scene, double values[3]);
OPDK_API int32_t OPDK_CALL opdk_scene_get_camera_right(opdk_scene scene, double values[3]);
OPDK_API int32_t OPDK_CALL opdk_scene_get_camera_up(opdk_scene scene, double values[3]);
OPDK_API int32_t OPDK_CALL opdk_scene_get_camera_yaw(opdk_scene scene, double* value);
/* What the GPU rasterizer's last frame drew: opaque objects drawn one by one, transparent objects, merged static buckets, particles, and the objects and vertices re-uploaded because their geometry changed (posed models, rebuilt surfaces). */
OPDK_API int32_t OPDK_CALL opdk_scene_get_frame_stats(opdk_scene scene, int32_t values[6]);
/* The last measured frame in milliseconds: prepare, shadow, world, sprites, sky, transparent, post, reflections, total as key=value pairs. "" while there is no result. */
OPDK_API int32_t OPDK_CALL opdk_scene_get_gpu_timings(opdk_scene scene, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_scene_get_height(opdk_scene scene, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_scene_get_is_disposed(opdk_scene scene);
/* "key=value" pairs, megabytes unless the key ends in N. Takes milliseconds: not every frame. */
OPDK_API int32_t OPDK_CALL opdk_scene_get_memory_report(opdk_scene scene, char* buffer, int32_t size);
/* Memory readout for debug overlays / leak tests: (texture count, texture bytes, sprite count, object count, grass blades, live particles). */
OPDK_API int32_t OPDK_CALL opdk_scene_get_memory_stats(opdk_scene scene, int32_t* value1, int64_t* value2, int32_t* value3, int32_t* value4, int32_t* value5, int32_t* value6);
/* "raster" (GPU, the default), "raster_cpu" (CPU fallback) or "raytrace". After a renderer failure this names the renderer that took over. */
OPDK_API int32_t OPDK_CALL opdk_scene_get_mode(opdk_scene scene, char* buffer, int32_t size);
/* CPU bytes of the object's primitives and normals, or of the mesh it shows; 0 = unknown id. */
OPDK_API int32_t OPDK_CALL opdk_scene_get_object_bytes(opdk_scene scene, int32_t obj_id, double* value);
OPDK_API int32_t OPDK_CALL opdk_scene_get_pointer(opdk_scene scene, uint32_t* value);
/* Clock, then prepare, shadow, world, post, total of the last profiled Render (ms). */
OPDK_API int32_t OPDK_CALL opdk_scene_get_profile(opdk_scene scene, double values[6]);
/* Rays of a recent frame by type, its GPU ms and the ms per million rays, as space separated key=value pairs. "" without the GPU path tracer or before the first result. The first call starts the counting. */
OPDK_API int32_t OPDK_CALL opdk_scene_get_raytrace_counters(opdk_scene scene, char* buffer, int32_t size);
/* Backend readout for raytrace mode: e.g. "GPU compute: 0.8 ms/spp -> 11 spp/fr", or "CPU fallback: ..." if the compute shader couldn't build or a tracer failed while rendering, or "CPU path tracer" when forced. */
OPDK_API int32_t OPDK_CALL opdk_scene_get_raytracer_status(opdk_scene scene, char* buffer, int32_t size);
/* Whether view renders go through the GPU off-screen pass now: SetReflectionGpu is on and the active renderer has that pass. False again after a failed GPU pass, which turns SetReflectionGpu off. */
OPDK_API int32_t OPDK_CALL opdk_scene_get_reflection_gpu(opdk_scene scene);
OPDK_API int32_t OPDK_CALL opdk_scene_get_render_counters(opdk_scene scene, char* buffer, int32_t size);
/* The scale String,System last set (1 by default). */
OPDK_API int32_t OPDK_CALL opdk_scene_get_render_scale(opdk_scene scene, double* value);
/* The 3D view's pixel size now: width, height. */
OPDK_API int32_t OPDK_CALL opdk_scene_get_render_size(opdk_scene scene, int32_t values[2]);
/* Renderer-side cache counts ("glTex=N glSprite=N rtt=N vbo=N merge=N"), or "cpu". After a renderer failure it adds " fallback=" and the reason, and " failing" while the active renderer's frames fail. */
OPDK_API int32_t OPDK_CALL opdk_scene_get_renderer_stats(opdk_scene scene, char* buffer, int32_t size);
/* largest live allocations by owner, in bytes, during an opted-in capture. */
OPDK_API int32_t OPDK_CALL opdk_scene_get_residency_report(opdk_scene scene, int32_t top, char* buffer, int32_t size);
/* Accumulated samples-per-pixel of the path tracer since its last reset (0 in raster mode or right after a camera/scene change). Useful for a convergence readout. */
OPDK_API int32_t OPDK_CALL opdk_scene_get_sample_count(opdk_scene scene, int32_t* value);
/* Last sky/post shader compile error from the GPU renderer ("" when clean). */
OPDK_API int32_t OPDK_CALL opdk_scene_get_shader_error(opdk_scene scene, char* buffer, int32_t size);
/* Largest textures and sprites, one per line: kind, id, WxH, MB in memory, MB on the card, file or model and material. */
OPDK_API int32_t OPDK_CALL opdk_scene_get_texture_report(opdk_scene scene, int32_t top, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_scene_get_width(opdk_scene scene, int32_t* value);
/* Plant one blade: foot at (x,y,z), world height h, sway phase (radians), shade 0..1. */
OPDK_API int32_t OPDK_CALL opdk_scene_grass_add(opdk_scene scene, double x, double y, double z, double h, double phase, double shade);
/* Remove every grass blade (map unload). Trims the list's capacity too ? a big terrain's million-blade buffer (~30 MB) must not ride along into the next map. */
OPDK_API int32_t OPDK_CALL opdk_scene_grass_clear(opdk_scene scene);
/* Blade count (for HUD/debug). */
OPDK_API int32_t OPDK_CALL opdk_scene_grass_count(opdk_scene scene, int32_t* value);
/* Blades taller than this fade/shrink between the two camera distances (world units). */
OPDK_API int32_t OPDK_CALL opdk_scene_grass_fade(opdk_scene scene, double start, double end);
/* Remove the blades whose FOOT lies inside the XZ rectangle (water pools, roads, building pads). In-place filter; one call per exclusion zone at build time. */
OPDK_API int32_t OPDK_CALL opdk_scene_grass_remove_rect(opdk_scene scene, double x0, double z0, double x1, double z1);
/* The sprite (RegisterSprite/SetSpriteRGBA id) used as the blade texture (cutout). */
OPDK_API int32_t OPDK_CALL opdk_scene_grass_sprite(opdk_scene scene, int32_t sprite_id);
/* Atlas cell card size, world units. */
OPDK_API int32_t OPDK_CALL opdk_scene_grass_tile_cell(opdk_scene scene, int32_t index, double width, double height);
OPDK_API int32_t OPDK_CALL opdk_scene_grass_tile_enable(opdk_scene scene, int32_t on);
OPDK_API int32_t OPDK_CALL opdk_scene_grass_tile_focus(opdk_scene scene, double x, double z);
/* Grass tile ground: heightfield plus BuildTerrain's min/max y and cell size; none drops it. */
OPDK_API int32_t OPDK_CALL opdk_scene_grass_tile_heights(opdk_scene scene, opdk_heightfield hf, double min_y, double max_y, double cell_size);
/* Grass tile textures; negative id = none. */
OPDK_API int32_t OPDK_CALL opdk_scene_grass_tile_maps(opdk_scene scene, int32_t splat_sprite, double splat_w, double splat_h, int32_t ground_tex, double uv_scale, int32_t tint_tex, int32_t mask_tex, double map_size, int32_t atlas_sprite);
/* Grass mask as a sprite, alpha kept (green share); -1 = the GrassTileMaps texture mask. */
OPDK_API int32_t OPDK_CALL opdk_scene_grass_tile_mask_sprite(opdk_scene scene, int32_t sprite_id);
/* A hidden owner object hides the tile; 0 = none. */
OPDK_API int32_t OPDK_CALL opdk_scene_grass_tile_owner(opdk_scene scene, int32_t obj_id);
/* Grass tile setting; sizes in world units, shares 0..1. */
OPDK_API int32_t OPDK_CALL opdk_scene_grass_tile_param(opdk_scene scene, const char* name, double x, double y, double z, double w);
/* Cards in the buffer, cards drawn last frame. */
OPDK_API int32_t OPDK_CALL opdk_scene_grass_tile_stats(opdk_scene scene, int32_t values[2]);
/* Shows the light of a file for the objects it finds. none with a log line when the file cannot be used. The same file again: objects made since are looked for. */
OPDK_API int32_t OPDK_CALL opdk_scene_load_bake(opdk_scene scene, const char* path, opdk_bake* made);
/* A material from a JSON file of the stage. none with a log line when the file is missing. */
OPDK_API int32_t OPDK_CALL opdk_scene_load_material(opdk_scene scene, const char* path, opdk_material* made);
/* Text of a file of the stage folder, for SetCode and the shader calls. none with a log line when it is missing. */
OPDK_API int32_t OPDK_CALL opdk_scene_load_shader_file(opdk_scene scene, const char* path, char* buffer, int32_t size);
/* Loads a picture of the asset folder as sprite id of the scene, for particles and ObjAddSprite. max_size: longest side in pixels, 0 for its own. */
OPDK_API int32_t OPDK_CALL opdk_scene_load_sprite(opdk_scene scene, int32_t id, const char* file, int32_t max_size);
/* Read a picture, .hdr or KTX2 file of the stage into texture id. False with a log line when it cannot be read; the id then keeps what it had. */
OPDK_API int32_t OPDK_CALL opdk_scene_load_texture(opdk_scene scene, int32_t id, const char* path);
/* Options: kind ("color" or "data"), wrap ("repeat", "clamp", "mirror" or {u, v}), filter (names of SetTextureFilter, default "mipmap"), maxSize (16 to 4096). An unknown option is an error. */
OPDK_API int32_t OPDK_CALL opdk_scene_load_texture_options(opdk_scene scene, int32_t id, const char* path, const char* options_json);
/* Generate a six-armed ice-crystal/snowflake sprite (white-blue) for snow/frost. */
OPDK_API int32_t OPDK_CALL opdk_scene_make_crystal(opdk_scene scene, int32_t sprite_id, int32_t res);
/* Generate a soft round particle: white, opaque at the centre fading to 0 at the edge. edge shapes the falloff (1about linear, 2-3 = soft glow). res ~32-64 is plenty. */
OPDK_API int32_t OPDK_CALL opdk_scene_make_soft_circle(opdk_scene scene, int32_t sprite_id, int32_t res, double edge);
/* Albedo / base colour (linear 0-1). For metal this tints the reflection. */
OPDK_API int32_t OPDK_CALL opdk_scene_mat_set_albedo(opdk_scene scene, int32_t id, double r, double g, double b);
/* Emission colour (linear 0-1) x strength. Lights the scene via GI. */
OPDK_API int32_t OPDK_CALL opdk_scene_mat_set_emission(opdk_scene scene, int32_t id, double r, double g, double b, double strength);
/* Glass index of refraction, 1 to 3 (e.g. 1.5 for crown glass, 1.33 water, 2.4 diamond). */
OPDK_API int32_t OPDK_CALL opdk_scene_mat_set_ior(opdk_scene scene, int32_t id, double ior);
/* Procedural normal-map preset: "none" | "wood" | "perlin" | "waves". */
OPDK_API int32_t OPDK_CALL opdk_scene_mat_set_normal_map(opdk_scene scene, int32_t id, const char* preset);
/* Tangent-space normal-map texture (a RegisterTexture id, RGB = encoded normal). Applies to textured geometry (triangles/quads with UVs); overrides the procedural preset. Pass -1 to clear. */
OPDK_API int32_t OPDK_CALL opdk_scene_mat_set_normal_map_texture(opdk_scene scene, int32_t id, int32_t tex_id);
/* 0 = sharp mirror / clear glass, 1 = fully rough. */
OPDK_API int32_t OPDK_CALL opdk_scene_mat_set_roughness(opdk_scene scene, int32_t id, double rough);
/* Optional albedo texture (a RegisterTexture id), sampled by uv. -1 = none. */
OPDK_API int32_t OPDK_CALL opdk_scene_mat_set_texture(opdk_scene scene, int32_t id, int32_t tex_id);
/* "diffuse" | "metal" | "glass" | "emissive". */
OPDK_API int32_t OPDK_CALL opdk_scene_mat_set_type(opdk_scene scene, int32_t id, const char* type);
/* bracket scenery work during an allocation interval, negative to begin. */
OPDK_API int32_t OPDK_CALL opdk_scene_measure_residency(opdk_scene scene, int32_t adds);
/* Move a post pass to a one-based list position, preserving its phase. */
OPDK_API int32_t OPDK_CALL opdk_scene_move_post_pass(opdk_scene scene, const char* name, int32_t position);
OPDK_API int32_t OPDK_CALL opdk_scene_needs_texture_reload(opdk_scene scene);
/* Create a material (default: diffuse mid-grey); returns its id. */
OPDK_API int32_t OPDK_CALL opdk_scene_new_material(opdk_scene scene, int32_t* value);
/* Create an empty object; returns its id (0 after Dispose). Visible by default, opaque pass. */
OPDK_API int32_t OPDK_CALL opdk_scene_new_object(opdk_scene scene, int32_t* value);
/* Create a particle system and return its handle (-1 after Dispose). */
OPDK_API int32_t OPDK_CALL opdk_scene_new_particle_system(opdk_scene scene, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_scene_obj_add_quad_flat(opdk_scene scene, int32_t id, double x0, double y0, double z0, double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3);
OPDK_API int32_t OPDK_CALL opdk_scene_obj_add_quad_tex(opdk_scene scene, int32_t id, double x0, double y0, double z0, double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3, int32_t tex_id, double u_max, double v_max, double shade);
/* Add a billboarded 2D sprite (2D-in-3D) to an object: an alpha-textured quad of world size wxh standing with its foot at (cx,cy,cz), drawn from the sprite registered as spriteId (RGBA ? e.g. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_add_sprite(opdk_scene scene, int32_t id, double cx, double cy, double cz, double w, double h, int32_t sprite_id, int32_t billboard, int32_t cutout);
/* Add a sprite drawn on an EXPLICIT world quad given by its four corners (winding 0->1->2->3, UVs (0,1)(1,1)(1,0)(0,0)). */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_add_sprite_quad(opdk_scene scene, int32_t id, double x0, double y0, double z0, double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3, int32_t sprite_id, int32_t cutout);
OPDK_API int32_t OPDK_CALL opdk_scene_obj_add_tri_tex(opdk_scene scene, int32_t id, double x0, double y0, double z0, double u0, double v0, double x1, double y1, double z1, double u1, double v1, double x2, double y2, double z2, double u2, double v2, int32_t tex_id, double shade);
/* Clear an object's primitives so it can be refilled (kind resets; automatic bounds restart). */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_begin(opdk_scene scene, int32_t id);
OPDK_API int32_t OPDK_CALL opdk_scene_obj_clear_transform(opdk_scene scene, int32_t id);
/* Defer an opaque object until after the opaque post chain. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_after_opaque(opdk_scene scene, int32_t id, int32_t enabled);
/* Draws the object's sprites after the post passes: unlit, still depth-tested. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_after_post(opdk_scene scene, int32_t id, int32_t on);
/* Axis-aligned bounds in the object's own space (its Transform moves them), used for behind-camera culling, the render distance and depth sorting. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_bounds(opdk_scene scene, int32_t id, double min_x, double min_y, double min_z, double max_x, double max_y, double max_z);
/* Whether this object casts into the sun shadow map (default true): its billboard sprites, and its quads and triangles when it is lit and opaque. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_cast_shadow(opdk_scene scene, int32_t id, int32_t on);
/* Flat albedo OVERRIDE: replace the object's material/texture colour with (r,g,b) before lighting (it still shades). Pass r<0 to clear. Used to recolour a single routed GLB part (e.g. blue cab -> red). */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_color(opdk_scene scene, int32_t id, double r, double g, double b);
/* Per-object GPU depth bias (polygon offset). */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_depth_bias(opdk_scene scene, int32_t id, double bias);
/* Emissive add for an object's surfaces: col += base * (r,g,b). */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_emissive(opdk_scene scene, int32_t id, double r, double g, double b);
/* Per-pixel Schlick fresnel reflectivity for a screen-tex mirror surface (water): grazing views mirror fully, top-down shows the water colour. f0 about  0.04 for water. Negative disables (legacy per-vertex shade reflectivity). */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_fresnel(opdk_scene scene, int32_t id, double f0);
/* The layers an object is in, one bit each. 1 at first. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_layers(opdk_scene scene, int32_t id, double mask);
/* Exempt an object from forward lighting (renders at its baked shade only) ? e.g. the voxel torch posts, which are the light sources themselves. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_lit(opdk_scene scene, int32_t id, int32_t lit);
/* Meshes of an object by its size in the picture: mesh, size, mesh, size and so on, the finest first. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_lods(opdk_scene scene, int32_t id, const char* lods_json);
/* Give an object a material: a number or what CreateMaterial returned. -1 or none: none, or what its model file has. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_material(opdk_scene scene, int32_t id, int32_t mat_id);
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_material_material(opdk_scene scene, int32_t id, opdk_material material);
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_material_material_part(opdk_scene scene, int32_t id, opdk_material material, int32_t part);
/* The same for one part of a mesh, counted from 0. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_material_part(opdk_scene scene, int32_t id, int32_t mat_id, int32_t part);
/* Show a mesh in an object, in place of its primitives. none empties the object. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_mesh(opdk_scene scene, int32_t id, opdk_mesh mesh);
/* Mark this object as a planar group facing (nx,ny,nz); it's skipped when the camera is on its back side (axis-aligned back-face culling). Pass 0,0,0 to disable. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_normal(opdk_scene scene, int32_t id, double nx, double ny, double nz);
/* Mark an object as an overlay: drawn last, over a freshly-cleared depth buffer, so it always renders on top of the world (first-person weapon viewmodels). */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_overlay(opdk_scene scene, int32_t id, int32_t on);
/* One value of the material's params for this object alone: 1 to 4 numbers, or a table of them. None: back to the material's. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_param(opdk_scene scene, int32_t id, const char* name, const char* x_json, const char* y_json, const char* z_json, const char* w_json);
/* Place an object relative to another one: its transform counts in the space of parent, and it hides with it. none, 0 or -1: no parent, the object stays where it is. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_parent(opdk_scene scene, int32_t id, const char* parent_json);
/* pass 0 = opaque (drawn front->back), 1 = transparent (back->front). r,g,b,a is the colour used by flat-quad objects. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_pass(opdk_scene scene, int32_t id, int32_t pass, double r, double g, double b, int32_t a);
/* Override opaque alpha until the opaque passes consume it, 255 to reset. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_post_mask(opdk_scene scene, int32_t id, int32_t value);
/* Sample this object's texture by screen pixel instead of UV. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_screen_tex(opdk_scene scene, int32_t id, int32_t on);
/* Animated distortion of a screen-tex (mirror) surface's sampling ? water reflection ripple. amp = max offset in RTT pixels (0 = off), freq = world-space wave frequency, speed = animation rate (uses SetTime's clock). */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_screen_tex_ripple(opdk_scene scene, int32_t id, double amp, double freq, double speed);
/* Scene light share on the object's sprites, 0..1; 0 (default) = own colours. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_sprite_light(opdk_scene scene, int32_t id, double amount);
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_sprite_sway(opdk_scene scene, int32_t id, double amp, double speed);
/* Set the object tag and optional local bounds origin as a fraction of height. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_style_tag(opdk_scene scene, int32_t id, int32_t tag, double anchor);
/* Attach a CUSTOM fragment shader to a screen-tex surface. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_surface_shader(opdk_scene scene, int32_t id, const char* frag_src);
/* With options: space = "display" (default) or "linear", what the shader gives. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_surface_shader_options(opdk_scene scene, int32_t id, const char* frag_src, const char* options_json);
/* uTex2 of a custom surface shader; negative = none. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_surface_texture2(opdk_scene scene, int32_t id, int32_t tex_id);
/* Terrain program maps for a splat object; negative id = none, both = plain splat shading. Normal RGB = n * 0.5 + 0.5 (y up), tint 128 = unchanged; uv = world xz / mapSize. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_terrain_maps(opdk_scene scene, int32_t id, int32_t normal_tex, int32_t tint_tex, double map_size);
/* TERRAIN SPLAT shading for an object (the terrain floor): the GPU blends four layer textures per PIXEL by the weight sprite (an ARGB image, R/G/B/A = layer 1..4 ? see Splatmap.RegisterSprite), so painted paths/beaches feather smoothly instead of cutting at quad edges. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_terrain_splat(opdk_scene scene, int32_t id, int32_t splat_sprite_id, int32_t tex1, int32_t tex2, int32_t tex3, int32_t tex4, double world_w, double world_h, double uv_scale);
/* Per-channel colour multiply for an object's textured surfaces (1,1,1 = none). Cheap way to flash/tint a model (e.g. a hurt enemy red). */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_tint(opdk_scene scene, int32_t id, double r, double g, double b);
/* Optional model matrix (Lua table of 16 numbers, row-major). none/empty = identity. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_transform(opdk_scene scene, int32_t id, const char* m_json);
/* Fast per-frame transform setter: 16 row-major doubles, no Lua-table marshaling and no per-call allocation (reuses the object's matrix array). Use this on the hot path instead of Int32,System, which boxes a Table and allocates every call. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_transform16(opdk_scene scene, int32_t id, double m0, double m1, double m2, double m3, double m4, double m5, double m6, double m7, double m8, double m9, double m10, double m11, double m12, double m13, double m14, double m15);
/* Scroll an object's texture: uv moves by (du, dv) per second of the shader clock (SetTime), on the textured quads and triangles of both rasterizers. 0, 0 = still (default; non-zero keeps the object out of the static merge). */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_uv_scroll(opdk_scene scene, int32_t id, double du, double dv);
/* Wobble an object's texture (liquids): uv shifts by up to amp along two crossed world-space waves of frequency freq, animated by the shader clock. Per pixel on the GPU, per vertex on the CPU. 0 amplitude = off (default). */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_uv_warp(opdk_scene scene, int32_t id, double amp, double freq);
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_visible(opdk_scene scene, int32_t id, int32_t v);
/* Depth tint for a screen-tex water surface: the per-vertex shade slot (0..1) lerps the under-mirror colour from the object's base colour (shallow) to this deep colour. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_water_colors(opdk_scene scene, int32_t id, double dr, double dg, double db);
/* X-RAY silhouette for a sprite object: where its billboards are OCCLUDED by world geometry they re-draw as a faint ghost (depth-greater pass at this alpha, 0..1; 0 = off). */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_set_xray(opdk_scene scene, int32_t id, double alpha);
/* Append a flat triangle mesh on a slope. c and s are scaled yaw cosine and sine. */
OPDK_API int32_t OPDK_CALL opdk_scene_obj_stamp_triangles(opdk_scene scene, int32_t id, int32_t source, double x, double y, double z, double c, double s, double height, double dx, double dz, double shade);
/* compact pending uploads and release duplicate preload references under the loading cover. */
OPDK_API int32_t OPDK_CALL opdk_scene_pack_cold_images(opdk_scene scene);
/* capture only, sample private bytes around one 64 MiB upload and deletion on the render thread. */
OPDK_API int32_t OPDK_CALL opdk_scene_probe_texture_memory(opdk_scene scene, char* buffer, int32_t size);
/* Project a world point to screen pixels using the scene camera: returns (sx, sy, inFront). inFront is false when the point is behind the near plane. */
OPDK_API int32_t OPDK_CALL opdk_scene_project(opdk_scene scene, double wx, double wy, double wz, double* value1, double* value2, int32_t* value3);
/* Emit count particles from (x,y,z) in random directions (biased toward dir if its length > 0) at up to speed, with colour jitter and per-particle life variation. A one-call helper for impacts / puffs / muzzle flashes. */
OPDK_API int32_t OPDK_CALL opdk_scene_ps_burst(opdk_scene scene, int32_t id, double x, double y, double z, int32_t count, double dir_x, double dir_y, double dir_z, double spread, double speed, double r, double g, double b, double color_jitter, double a0, double size0, double size1, double life, double life_var, double gravity, double drag, int32_t additive);
/* Remove all live particles from a system. */
OPDK_API int32_t OPDK_CALL opdk_scene_ps_clear(opdk_scene scene, int32_t id);
/* Live particle count (e.g. to know when an effect has finished). */
OPDK_API int32_t OPDK_CALL opdk_scene_ps_count(opdk_scene scene, int32_t id, int32_t* value);
/* Emit one particle. Colour r,g,b are 0-255; a0 is start opacity 0-1; size0->size1 is the billboard size (world units) over its life; additive!=0 glows (else alpha-blends). */
OPDK_API int32_t OPDK_CALL opdk_scene_ps_emit(opdk_scene scene, int32_t id, double x, double y, double z, double vx, double vy, double vz, double r, double g, double b, double a0, double size0, double size1, double life, double gravity, double drag, int32_t additive);
/* Max live particles a system will hold (default 4000). Raise it for heavy showcases; extra emits beyond the cap are dropped. */
OPDK_API int32_t OPDK_CALL opdk_scene_ps_set_cap(opdk_scene scene, int32_t id, int32_t cap);
/* Multiply the light of a system's particles, 0 to 1000 (default 1). Only in scenes with a tone curve, exposure or linear light. */
OPDK_API int32_t OPDK_CALL opdk_scene_ps_set_gain(opdk_scene scene, int32_t id, double k);
/* Size/fade CURVES for particles emitted next. sizeCurve: 0 linear, 1 ease-out, 2 pop (grow then shrink). fadeCurve: 0 linear, 1 smooth in/out, 2 flash (bright pop, long tail). The flat linear defaults match the old behaviour. */
OPDK_API int32_t OPDK_CALL opdk_scene_ps_set_next_curves(opdk_scene scene, int32_t id, int32_t size_curve, int32_t fade_curve);
/* Billboard SPIN for particles emitted next: start angle (deg; < 0 = random per particle) + spin rate (deg/s; bursts randomize magnitude ?50% and sign per particle). Tumbling leaves / sakura petals / debris. 0,0 = off (default). */
OPDK_API int32_t OPDK_CALL opdk_scene_ps_set_next_rotation(opdk_scene scene, int32_t id, double rot_deg, double rot_vel_deg_per_sec);
/* Stamp this sprite onto particles emitted next into the system (-1 = flat square). */
OPDK_API int32_t OPDK_CALL opdk_scene_ps_set_sprite(opdk_scene scene, int32_t id, int32_t sprite_id);
/* Advance a system's simulation by dt seconds (gravity, drag, motion, ageing). */
OPDK_API int32_t OPDK_CALL opdk_scene_ps_update(opdk_scene scene, int32_t id, double dt);
/* Frees all model textures; only with no model objects left. Register restores them. */
OPDK_API int32_t OPDK_CALL opdk_scene_purge_model_textures(opdk_scene scene);
/* Make the environment's picture again, a part each frame. */
OPDK_API int32_t OPDK_CALL opdk_scene_refresh_environment(opdk_scene scene);
/* Capture a Texture's pixels as a particle sprite, so any drawn/loaded image can be used as a particle (main-thread; one-off at load). */
OPDK_API int32_t OPDK_CALL opdk_scene_register_sprite_from_texture(opdk_scene scene, int32_t sprite_id, opdk_picture tex);
OPDK_API int32_t OPDK_CALL opdk_scene_register_texture(opdk_scene scene, int32_t id, const char* pixels_json, int32_t w, int32_t h);
/* Register a texture for the rasterizer from an existing Texture by reading its pixels back from the GPU (alpha is dropped ? the rasterizer treats textures as opaque). One-off cost; call at load time, not per frame. */
OPDK_API int32_t OPDK_CALL opdk_scene_register_texture_from_image(opdk_scene scene, int32_t id, opdk_picture tex);
/* Register texture id as a recolour of the registered texture srcId: every texel takes the colour (r, g, b 0..255) scaled by how bright it is against the source's average, so the grain stays and the average becomes the colour. */
OPDK_API int32_t OPDK_CALL opdk_scene_register_texture_tinted(opdk_scene scene, int32_t id, int32_t src_id, int32_t r, int32_t g, int32_t b);
/* Reads the file of a material and its pictures again. False when the file is missing. */
OPDK_API int32_t OPDK_CALL opdk_scene_reload_material(opdk_scene scene, opdk_material material);
/* Delete a pass and its inputs. */
OPDK_API int32_t OPDK_CALL opdk_scene_remove_post_pass(opdk_scene scene, const char* name);
/* Clear depth (raster) / reset accumulation (raytrace) as needed, then render every visible object with the active renderer. Does not touch the colour buffer's background (draw your sky/clear first) and does not Upload (call Upload after). */
OPDK_API int32_t OPDK_CALL opdk_scene_render(opdk_scene scene);
OPDK_API int32_t OPDK_CALL opdk_scene_render_view(opdk_scene scene, int32_t tex_id, double cx, double cy, double cz, double yaw_deg, double pitch_deg, double fov_deg, int32_t clr, int32_t clg, int32_t clb, int32_t flip_x);
/* Render the scene from any camera into texture texId (reduced res per SetReflectionScale), for portals, mirrors and monitors. */
OPDK_API int32_t OPDK_CALL opdk_scene_render_view_ex(opdk_scene scene, int32_t tex_id, double ex, double ey, double ez, double fx, double fy, double fz, double ux, double uy, double uz, double fov_deg, int32_t mirrored, double cpx, double cpy, double cpz, double cnx, double cny, double cnz, double sx0, double sy0, double sx1, double sy1, int32_t clr, int32_t clg, int32_t clb);
/* Render the scene's TRUE planar reflection about the plane through (px,py,pz) with normal (nx,ny,nz) into texture texId (reduced res per SetReflectionScale). */
OPDK_API int32_t OPDK_CALL opdk_scene_render_view_reflect(opdk_scene scene, int32_t tex_id, double px, double py, double pz, double nx, double ny, double nz, int32_t clr, int32_t clg, int32_t clb);
/* Global ambient light (linear, added to every lit face so nothing is pure black). */
OPDK_API int32_t OPDK_CALL opdk_scene_set_ambient(opdk_scene scene, double r, double g, double b);
/* Less ambient light in corners, for materials: radius (world units), strength, quality, plain = also for lit objects without a material. none or false: off. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_ambient_occlusion(opdk_scene scene, const char* options_json);
/* Edge smoothing: false or "none", true or "fxaa", "msaa2", "msaa4", "taa". sharpness 0 to 1, for "taa". Returns the mode in use. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_antialias(opdk_scene scene, const char* mode_json, double sharpness, char* buffer, int32_t size);
/* No effect: models are always packed. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_bind_props(opdk_scene scene, int32_t enabled);
/* Clear to black and suspend the GPU sky until restored or replaced. Off by default. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_black_sky(opdk_scene scene, int32_t on);
/* Look direction in degrees. Yaw turns about +Y; +pitch looks up (clamped ?89.9). Rebuilds the right/up/forward basis used by the rasterizer and Project. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_camera_angles(opdk_scene scene, double yaw_deg, double pitch_deg);
/* Far plane in world units, up to 100000. 0 = automatic. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_camera_far(opdk_scene scene, double distance);
/* Vertical field of view in degrees; updates the projection scale. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_camera_fov(opdk_scene scene, double fov_deg);
/* The layers the camera and the views show. All at first. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_camera_layers(opdk_scene scene, double mask);
/* Near clip plane (camera-space z, at least 0.01: a nearer plane leaves the 24-bit depth buffer almost no precision a few units away). */
OPDK_API int32_t OPDK_CALL opdk_scene_set_camera_near(opdk_scene scene, double near_z);
/* Orthographic view, height in world units from the bottom to the top of the picture. 0 = perspective. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_camera_ortho(opdk_scene scene, double height);
/* Eye position in world space. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_camera_position(opdk_scene scene, double x, double y, double z);
/* Tilt the camera about its view axis, in degrees, clockwise when positive. SetCameraAngles keeps it. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_camera_roll(opdk_scene scene, double deg);
OPDK_API int32_t OPDK_CALL opdk_scene_set_color(opdk_scene scene, float r, float g, float b);
/* Colour grade folded into the diorama post pass: exposure multiply + per-channel tint (day/night mood ? dusk oranges, night blues). 1,1,1,1 = neutral. Needs SetDiorama on. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_color_grade(opdk_scene scene, double exposure, double r, double g, double b);
/* Short sun shadows where things touch: length and thickness (world units), strength, quality, plain as in SetAmbientOcclusion. none or false: off. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_contact_shadows(opdk_scene scene, const char* options_json);
/* diorama 'diorama' post grade (GPU rasterizer): a cheap screen-space tilt-shift (sharp middle band, blur to the top/bottom) + saturation/contrast/vignette + bloom. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_diorama(opdk_scene scene, int32_t on, double tilt, double sat, double vig, double bloom);
/* Deprecated no-op (the old distance blur). Kept so older scripts don't break ? use SetDiorama. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_distance_blur(opdk_scene scene, int32_t on, double near_z, double far_z);
/* Specialize dry terrain without clip planes. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_dry_terrain(opdk_scene scene, int32_t on);
/* Light materials from a picture of the surroundings, none = off. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_environment(opdk_scene scene, const char* options_json);
/* A number: multiply the light before the tone curve, 0 to 1000, 1 = off. A table: follow the brightness of the picture; it changes the settings it names: auto, min, max, key, speed, bias. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_exposure(opdk_scene scene, const char* value_json);
/* Distance fog: pixels fade to (r,g,b) (0-255) between camera depths start and end. on=false disables. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_fog(opdk_scene scene, int32_t on, double r, double g, double b, double start, double end);
/* Fog colour by view direction, slot 0..5; slot 0 w above 0 = on. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_fog_sky(opdk_scene scene, int32_t slot, double x, double y, double z, double w);
/* drop CPU pixels two frames after GPU upload at or above minPixels (0 disables). reload on renderer switch. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_gpu_only_pixels(opdk_scene scene, int32_t min_pixels);
/* Measure the GPU time of each render pass, read some frames later without waiting. Off by default; needs a driver with timer queries. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_gpu_timers(opdk_scene scene, int32_t on);
/* Reject empty and offscreen grass cards before shading. Off by default. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_grass_bounds(opdk_scene scene, int32_t on);
/* Skip empty first-layer grass cells using the bound terrain splat. Pass none to disable. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_grass_cells(opdk_scene scene, opdk_splatmap layers);
/* Share ambient and rim lighting across each rooted grass card. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_grass_light(opdk_scene scene, int32_t on);
/* Trim transparent margins on rooted grass. Enable before uploading the atlas. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_grass_trim(opdk_scene scene, int32_t on);
/* Set the cast-shadow light for ground-flat sprites (billboard mode 3): the horizontal direction the silhouette stretches in (dx,dz) and a length scale (about  1/tan(sun elevation)). */
OPDK_API int32_t OPDK_CALL opdk_scene_set_ground_sprite_light(opdk_scene scene, double dx, double dz, double len_scale);
/* scale receiver offsets by texel size and blend grass with terrain, both off by default. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_ground_style(opdk_scene scene, int32_t ground_shadows, int32_t blend_grass);
/* Fog that thins with height, on top of SetFog. Keys not named keep their value; none or false: off. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_height_fog(opdk_scene scene, const char* values_json);
/* opt in to worker reloads, one outdoor retry per cover and sprite preloading. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_image_streaming(opdk_scene scene, int32_t stream, int32_t retry, int32_t warm);
/* No effect: models are always packed. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_indexed_props(opdk_scene scene, int32_t enabled);
/* Batch matching opaque bind poses in the extended world pass. Opt in before the first render. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_instance_props(opdk_scene scene, int32_t enabled);
/* Limits of the lamp shadows: tiles (0 = none, a spot takes one, a point lamp six), size of the atlas, perFrame, softness, lightSize, contact. none: by the 3D quality. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_lamp_shadows(opdk_scene scene, const char* value_json);
/* update one light by zero-based insertion index since the last clear. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_light_color(opdk_scene scene, int32_t index, double r, double g, double b, double intensity);
/* Per-cell ranged point lights for terrain, EXT world program and grass tile. Off by default. Exact up to 8 lights per 8-unit cell. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_light_grid(opdk_scene scene, int32_t on);
/* Enable/disable the rasterizer's forward lighting (off by default; the raytracer has its own lighting). When on, faces are lit by the ambient + sun + point lights. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_lighting(opdk_scene scene, int32_t on);
/* Light in linear light instead of display values. Light and glow numbers then count as linear. Off by default. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_linear_light(opdk_scene scene, int32_t on);
/* Fit and reuse the grid for bounded light sets. Off by default. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_local_light_cells(opdk_scene scene, int32_t on);
/* Places many objects at once: 16 numbers each, row by row, the way of the object in its last column. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_matrices(opdk_scene scene, const int32_t* ids, const float* m16, int32_t count);
/* Count files whose path contains pathPart under their own keys in the memory reports. none removes the group. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_memory_group(opdk_scene scene, const char* name, const char* path_part);
/* opt in to file pixel release, fitted model arrays, upload trimming and map cache cleanup. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_memory_options(opdk_scene scene, int32_t pixels, int32_t models, int32_t uploads, int32_t maps);
/* Join consecutive see-through quads with matching render state. On by default, same picture. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_merge_quads(opdk_scene scene, int32_t enabled);
/* Choose the renderer: "raster" (default) or "raytrace"/"rt" (path tracer). Switching drops any cached/accumulated state. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_mode(opdk_scene scene, const char* mode);
/* Blur along the motion of camera and objects: amount = share of the way in 1/60 s, length = longest blur as a share of the picture's height, quality. none or false: off. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_motion_blur(opdk_scene scene, const char* options_json);
OPDK_API int32_t OPDK_CALL opdk_scene_set_opacity(opdk_scene scene, float o);
/* park reloadable outdoor images while their layers are hidden, restoring under cover. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_outdoor_images(opdk_scene scene, int32_t visible);
/* Toon OUTLINE for the rendered scene: silhouette ink of the given colour and pixel thickness with an anti-aliased rim. GPU scenes run it as a post shader; CPU scenes fall back to ApplyOutline after the raster. 0 thickness = off. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_outline(opdk_scene scene, int32_t r, int32_t g, int32_t b, double thickness_px);
/* Bind a registered texture to one post sampler, negative to detach. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_pass_texture(opdk_scene scene, const char* pass, const char* name, int32_t texture);
/* Set a named float or vector on one post pass. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_pass_uniform(opdk_scene scene, const char* pass, const char* name, double x, double y, double z, double w);
/* The same from a table: source, phase, blend, scale, output (a target), inputs {sampler = target}, space ("display" or "linear"), uniforms {name = number or table}. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_post_pass(opdk_scene scene, const char* name, const char* options_json);
/* Add or replace a named full-screen shader at the opaque or final scene boundary. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_post_pass_5(opdk_scene scene, const char* name, const char* source, double scale, const char* blend, const char* phase);
/* Attach a CUSTOM full-screen post-process fragment shader (GPU rasterizer). */
OPDK_API int32_t OPDK_CALL opdk_scene_set_post_shader(opdk_scene scene, const char* frag_src);
/* Set uUser[slot] (slot 0..3) for the custom post shader. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_post_uniform(opdk_scene scene, int32_t slot, double x, double y, double z, double w);
/* Debug GPU timing: glFinish after each Render pass, durations for GetProfile. Off by default. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_profile(opdk_scene scene, int32_t on);
/* true (default): SetProfile waits for the GPU per pass; false: CPU submit time only. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_profile_sync(opdk_scene scene, int32_t on);
/* Reuse static model bounds for view and shadow culling. On by default, same picture. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_prop_bounds(opdk_scene scene, int32_t on);
/* Rays for one part of the light: "occlusion", "shadow", "lampShadow", "reflection" or "bounce". Options: quality, budgetMs and those of the effect. none or false: off. Without compute shaders nothing changes. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_ray_effect(opdk_scene scene, const char* effect, const char* options_json);
/* One path tracer setting. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_raytrace_setting(opdk_scene scene, const char* name, const char* value_json);
/* Route Int32,System re-renders through the GPU off-screen pass instead of the CPU rasterizer (much faster; each texId gets its own FBO). Off by default ? existing stages keep the proven CPU path; the OWM3d water opts in. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_reflection_gpu(opdk_scene scene, int32_t on);
/* Resolution of reflection/portal re-renders relative to the main view: 0=full, 1=half (default, ? the work), 2=quarter (1/16). Higher = faster, blockier reflections. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_reflection_scale(opdk_scene scene, int32_t shift);
/* Bound a GPU mirror to a normalized top-left rectangle. Full screen disables it. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_reflection_window(opdk_scene scene, double left, double top, double right, double bottom);
/* Cull objects whose bounds lie entirely beyond this distance from the camera (0 = unlimited). Lowers the drawn geometry for big worlds. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_render_distance(opdk_scene scene, double d);
/* Render the 3D view at scale (0.25 to 1) of its usual pixel size (the size the scene was made with, times the game's render scale) and present it at the same logical size, upscaled: fewer pixels to fill on a weak GPU. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_render_scale(opdk_scene scene, double scale, const char* filter, double sharpness);
/* opt in per scene to capture, pose sharing, geometry release, texture sizing and aggressive compaction. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_residency_options(opdk_scene scene, int32_t details, int32_t share, int32_t release, int32_t fit, int32_t compact);
/* Specialize dry untagged geometry. Tagged objects use the full program. Off by default. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_room_shader(opdk_scene scene, int32_t on);
/* Use early depth testing for fully opaque room passes. Off by default. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_room_solids(opdk_scene scene, int32_t on);
OPDK_API int32_t OPDK_CALL opdk_scene_set_scale(opdk_scene scene, float sx, float sy);
/* Materials reflect what is in the picture, elsewhere the probes and the environment stay: length and thickness (world units), roughness from which on nothing is reflected, strength, quality. Auto is off below "high". none or false: off. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_screen_reflections(opdk_scene scene, const char* options_json);
/* Half-extent (world units) of the sun shadow map's box around the focus. Smaller = sharper shadows over a tighter area (e.g. small iso maps want ~18); default 60. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_shadow_area(opdk_scene scene, double half);
/* Sun shadows of the GPU rasterizer in 1 to 4 maps, near ones sharper. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_shadow_cascades(opdk_scene scene, const char* value_json);
/* soft: radius in shadow texels (0 = four-tap); fade: fading share of the half extent (0 = hard). Either above 0 uses the EXT world program. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_shadow_filter(opdk_scene scene, double soft, double fade);
/* Centre the sun shadow map on this world point (normally the player) each frame, so the limited-coverage depth map always covers the action. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_shadow_focus(opdk_scene scene, double x, double y, double z);
/* Enable sun shadow MAPPING on the GPU rasterizer: a depth pass from the sun (terrain + objects + the sun-facing character silhouettes) sampled in a SEPARATE lit-shader VARIANT. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_shadows(opdk_scene scene, int32_t on);
/* Sky/ambient gradient (linear 0-1 rgb) from horizon-up t** to horizon-down b**, scaled by strength. Lights the path tracer when rays escape; set strength 0 for a black studio. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_sky(opdk_scene scene, double tr, double tg, double tb, double br, double bg, double bb, double strength);
/* Horizon and zenith colours, 0..1, for surface shaders (uSkyHor, uSkyZen). */
OPDK_API int32_t OPDK_CALL opdk_scene_set_sky_colors(opdk_scene scene, double hr, double hg, double hb, double zr, double zg, double zb);
/* Attach a full-screen SKY fragment shader, drawn into the canvas before the 3D pass (same source rules as System: full GLSL ES 3.00 source, or a main() body that uses the prelude's uRes/uTime/uUser[8] ? no uTex; the sky has no input image). */
OPDK_API int32_t OPDK_CALL opdk_scene_set_sky_shader(opdk_scene scene, const char* frag_src);
/* With options: space = "display" (default) or "linear", what the shader gives; opaque = true when it always writes alpha 1. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_sky_shader_options(opdk_scene scene, const char* frag_src, const char* options_json);
/* Set uUser[slot] (slot 0..7) for the sky shader. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_sky_uniform(opdk_scene scene, int32_t slot, double x, double y, double z, double w);
/* Sprite filter: "nearest" (default), "linear", "mipmap" (keeps cut-out cover), "aniso". */
OPDK_API int32_t OPDK_CALL opdk_scene_set_sprite_filter(opdk_scene scene, int32_t id, const char* mode);
/* Sprites nearer than dist dissolve; 0 (default) = off. Above 0 uses the EXT world program. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_sprite_near_fade(opdk_scene scene, double dist);
/* bind a foliage normal texture to a sprite, negative or unset disables it. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_sprite_normal_map(opdk_scene scene, int32_t id, int32_t normal_id);
/* Register a particle sprite from a Lua array of ARGB ints (1-based, length w*h). */
OPDK_API int32_t OPDK_CALL opdk_scene_set_sprite_rgba(opdk_scene scene, int32_t sprite_id, const char* px_json, int32_t w, int32_t h);
/* Replace a lighting function body or the globals for one shader target, empty to reset. shadow false: a Bend hook leaves the shadows where they are. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_style_hook(opdk_scene scene, const char* target, const char* hook, const char* body, int32_t shadow);
/* Bind a registered texture to a lighting sampler, negative to detach. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_style_texture(opdk_scene scene, const char* name, int32_t texture);
/* Set a named float or vector shared by the scene's lighting hooks. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_style_uniform(opdk_scene scene, const char* name, double x, double y, double z, double w);
/* Directional "sun": (dx,dy,dz) is the direction TO the sun (auto-normalised), colour (r,g,b) x brightness. Cheap ? one dot product per face, gated by each face's sky exposure. Animate it for a day/night cycle. Set colour to 0 to disable. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_sun(opdk_scene scene, double dx, double dy, double dz, double r, double g, double b);
/* What bakes hold of the sun: "mixed" (bounced light, default), "baked" (all of it) or "live" (nothing). degrees: its size, softness of baked shadows. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_sun_mode(opdk_scene scene, const char* mode, double degrees);
/* Check world-space quad groups before submitting two-texture surfaces. On by default, same picture. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_surface_bounds(opdk_scene scene, int32_t on);
/* Set uUser[slot] (slot 0..3) shared by every custom surface shader. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_surface_uniform(opdk_scene scene, int32_t slot, double x, double y, double z, double w);
/* Changes the given values of a terrain, the others stay. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_terrain(opdk_scene scene, int32_t id, const char* values_json);
/* upload four corners and one normal per terrain cell. off by default. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_terrain_cells(opdk_scene scene, int32_t on);
/* Terrain program setting, shared by all terrain objects; shares 0..1. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_terrain_param(opdk_scene scene, const char* name, double x, double y, double z, double w);
/* Small opaque textures of one size and filter share an array, for fewer draw calls with merged objects and copies. Off by default. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_texture_arrays(opdk_scene scene, int32_t on);
/* Use compressed copies of picture files from this folder, relative to the stage. none turns it off. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_texture_cache(opdk_scene scene, const char* folder);
/* GPU filter: "nearest" (default), "linear", "mipmap" (after registering), "aniso" (8x), "anisoN". Photo textures (wood/plaster/brick) want mipmap; pixel-art stays nearest. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_texture_filter(opdk_scene scene, int32_t id, const char* mode);
/* Limit for the textures of this scene on the card: megabytes (32 to 16384), "auto" by the 3D quality level, none for none. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_texture_memory(opdk_scene scene, const char* mb_json);
/* Give texture id a normal map: normalId is another registered texture holding a tangent-space normal map in the DirectX convention (green points down the image, like the texture rows). */
OPDK_API int32_t OPDK_CALL opdk_scene_set_texture_normal_map(opdk_scene scene, int32_t id, int32_t normal_id);
/* Number of CPU threads the rasterizer uses (screen split into this many horizontal row bands), at most the processor count. 1 = single-threaded. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_threads(opdk_scene scene, int32_t n);
/* Shader clock in seconds ? drives the screen-tex ripple and the custom post pass (uTime). Feed your stage clock once per frame. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_time(opdk_scene scene, double t);
/* Set the tone curve and keep the other settings: "none" (default), "neutral", "aces", "agx" or "custom". */
OPDK_API int32_t OPDK_CALL opdk_scene_set_tone_map(opdk_scene scene, const char* curve);
/* Change the settings the table names: curve, source, bloom, bloomAmount, table, tableSize, tableAmount, hdr, alpha. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_tone_map_options(opdk_scene scene, const char* options_json);
/* Set uToneUser[slot] (0..3) of a custom curve. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_tone_uniform(opdk_scene scene, int32_t slot, double x, double y, double z, double w);
/* Transforms of many objects: 12 floats each, little-endian, the first three rows of the matrix. ids: list of objects, or the first of objects made one after another. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_transforms(opdk_scene scene, const char* ids_json, const uint8_t* bytes, int32_t bytes_size);
/* opt in to reusable worker buffers and view-limited sprite warming. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_travel_streaming(opdk_scene scene, int32_t reuse, int32_t local_sprites);
/* opt in to view-based uploads, rgba8 reuse and a shared packed image limit in mib (zero disables). */
OPDK_API int32_t OPDK_CALL opdk_scene_set_upload_options(opdk_scene scene, int32_t defer, int32_t reuse, int32_t packed_mi_b);
/* opt in to trimming existing packed images and packing only reloadable sources. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_upload_options_bound_packed_images(opdk_scene scene, int32_t defer, int32_t reuse, int32_t packed_mi_b, int32_t bound_packed_images);
/* opt into shared xz gusts (sprite lag in seconds), held flutter, and four-card clusters. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_vegetation_style(opdk_scene scene, int32_t gusts, int32_t held_flutter, double wind_x, double wind_z, int32_t clusters);
/* Fog lit by the sun and the lamps, in place of SetHeightFog. Keys not named keep their value; none or false: off. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_volumetric_fog(opdk_scene scene, const char* values_json);
/* Global surface wetness 0..1 (rain look): darkens lit diffuse and adds a sun specular sheen. 0 = dry (default, costs nothing). */
OPDK_API int32_t OPDK_CALL opdk_scene_set_wetness(opdk_scene scene, double w);
/* Split the world pass into microsecond counters during profiling. Off by default. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_world_timings(opdk_scene scene, int32_t enabled);
/* Test silhouettes before grass cards write depth. */
OPDK_API int32_t OPDK_CALL opdk_scene_set_xray_before_grass(opdk_scene scene, int32_t enabled);
/* Copy this scene's CURRENT CPU-rendered colour buffer into an independent, standalone texture registered in the global shared-texture store under key, so another stage can draw it later (e.g. */
OPDK_API int32_t OPDK_CALL opdk_scene_share_canvas_as(opdk_scene scene, const char* key);
/* True when the GPU renderer will draw the attached sky shader this frame ? the stage can skip its 2D gradient fill then. */
OPDK_API int32_t OPDK_CALL opdk_scene_sky_shader_active(opdk_scene scene);
/* Resume outdoor layers under a loading cover, streaming visible files before TravelImagesReady. */
OPDK_API int32_t OPDK_CALL opdk_scene_stream_outdoor_images(opdk_scene scene);
/* Height of a terrain at a place of the world, none beside it. */
OPDK_API int32_t OPDK_CALL opdk_scene_terrain_height(opdk_scene scene, int32_t id, double x, double z, double* value);
/* pending image work at a covered transition. */
OPDK_API int32_t OPDK_CALL opdk_scene_travel_images_ready(opdk_scene scene);
/* Shrinks emptied arrays, then collects above minSlackMb of slack. MB freed; call under a cover. */
OPDK_API int32_t OPDK_CALL opdk_scene_trim_memory(opdk_scene scene, double min_slack_mb, double* value);
/* Compacting TrimMemory, no threshold: seconds on a paged-out heap, map unload only. MB freed. */
OPDK_API int32_t OPDK_CALL opdk_scene_trim_memory_compacting(opdk_scene scene, double* value);
/* Forget a registered particle/billboard sprite (CPU pixels + GPU upload). */
OPDK_API int32_t OPDK_CALL opdk_scene_unregister_sprite(opdk_scene scene, int32_t id);
/* Forget a registered texture: frees the CPU pixel copy, its filter and normal map, the GPU upload and any reflection RTT target bound to this id. Sampling it afterwards draws nothing until it is re-registered. */
OPDK_API int32_t OPDK_CALL opdk_scene_unregister_texture(opdk_scene scene, int32_t id);
/* Moves every emitter on by dt seconds. */
OPDK_API int32_t OPDK_CALL opdk_scene_update_emitters(opdk_scene scene, double dt);
OPDK_API int32_t OPDK_CALL opdk_scene_upload(opdk_scene scene);
/* Start building the scene's shaders; returns the number still pending. Call until 0. */
OPDK_API int32_t OPDK_CALL opdk_scene_warm(opdk_scene scene, int32_t* value);
/* Load a list ahead: {model = path, options = {}}, {texture = id}, {mesh = mesh}, {object = id} or {bake = bake} each. Returns the number of open items. Call WarmProgress every frame until it returns 1. */
OPDK_API int32_t OPDK_CALL opdk_scene_warm_items(opdk_scene scene, const char* items_json, int32_t* value);
/* Done share of the last Warm, 0..1. Also moves the work on: call every frame. */
OPDK_API int32_t OPDK_CALL opdk_scene_warm_progress(opdk_scene scene, double* value);
/* Compile the requested room and surface programs during a loading cover. */
OPDK_API int32_t OPDK_CALL opdk_scene_warm_room_programs(opdk_scene scene, int32_t world, const char* window, const char* shaft, const char* marker);
/* prepare filtered sprite levels under cover before packing cold pixels. */
OPDK_API int32_t OPDK_CALL opdk_scene_warm_scene_sprites(opdk_scene scene);
/* Compile a surface shader during loading before its first visible draw. */
OPDK_API int32_t OPDK_CALL opdk_scene_warm_surface(opdk_scene scene, int32_t id);
/* Project a world point to scene-buffer pixel coords. Returns (x, y, depth); depth is camera-space z ? <= 0 means behind the camera / off-screen (ignore x,y then). Lets Lua place 2D overlays (HP bars, markers, a sun sprite) over the 3D view. */
OPDK_API int32_t OPDK_CALL opdk_scene_world_to_screen(opdk_scene scene, double wx, double wy, double wz, double values[3]);
/* Colour of the empty screen, 0xRRGGBBAA. */
OPDK_API int32_t OPDK_CALL opdk_set_background(opdk_engine engine, uint32_t colour);
OPDK_API int32_t OPDK_CALL opdk_set_clipboard(opdk_engine engine, const char* text);
/* Most frames per second without vsync, 0: no limit. */
OPDK_API int32_t OPDK_CALL opdk_set_frame_limit(opdk_engine engine, int32_t limit);
/* Changes the language and keeps it in the settings. 0 when there is no such language or it is in use already. */
OPDK_API int32_t OPDK_CALL opdk_set_language(opdk_engine engine, const char* id);
/* 3D quality: "auto" (by the graphics card), "low", "medium", "high" or "ultra". Scenes made before keep some parts of the old one. */
OPDK_API int32_t OPDK_CALL opdk_set_quality(opdk_engine engine, const char* quality);
/* Settings are written at the end of the program or by opdk_settings_save. */
OPDK_API int32_t OPDK_CALL opdk_set_setting_number(opdk_engine engine, const char* key, double value);
OPDK_API int32_t OPDK_CALL opdk_set_setting_text(opdk_engine engine, const char* key, const char* value);
/* Game time runs at this speed: 1 normal, 0 stopped. */
OPDK_API int32_t OPDK_CALL opdk_set_speed(opdk_engine engine, float speed);
OPDK_API int32_t OPDK_CALL opdk_set_title(opdk_engine engine, const char* title);
/* Volume of a group from 0 to 1; "master" for all. */
OPDK_API int32_t OPDK_CALL opdk_set_volume(opdk_engine engine, const char* group, double volume);
OPDK_API int32_t OPDK_CALL opdk_set_vsync(opdk_engine engine, int32_t on);
/* 0 window, 1 fullscreen, 2 borderless. */
OPDK_API int32_t OPDK_CALL opdk_set_window(opdk_engine engine, int32_t kind);
/* A number of the settings, or the given one. */
OPDK_API int32_t OPDK_CALL opdk_setting_number(opdk_engine engine, const char* key, double otherwise, double* value);
OPDK_API int32_t OPDK_CALL opdk_setting_text(opdk_engine engine, const char* key, const char* otherwise, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_settings_save(opdk_engine engine);
OPDK_API int32_t OPDK_CALL opdk_shape_get_disposed(opdk_shape shape);
/* What the shader compiler said, "" = nothing yet or no error. */
OPDK_API int32_t OPDK_CALL opdk_shape_get_error(opdk_shape shape, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_slider_get_maximum(opdk_slider slider, double* value);
OPDK_API int32_t OPDK_CALL opdk_slider_get_minimum(opdk_slider slider, double* value);
/* 0: any value; the keys then move a twentieth of the way. */
OPDK_API int32_t OPDK_CALL opdk_slider_get_step(opdk_slider slider, double* value);
/* Written behind the number, such as " %". */
OPDK_API int32_t OPDK_CALL opdk_slider_get_unit(opdk_slider slider, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_slider_get_value(opdk_slider slider, double* value);
OPDK_API int32_t OPDK_CALL opdk_slider_set_maximum(opdk_slider slider, double value);
OPDK_API int32_t OPDK_CALL opdk_slider_set_minimum(opdk_slider slider, double value);
/* 0: any value; the keys then move a twentieth of the way. */
OPDK_API int32_t OPDK_CALL opdk_slider_set_step(opdk_slider slider, double value);
/* Written behind the number, such as " %". */
OPDK_API int32_t OPDK_CALL opdk_slider_set_unit(opdk_slider slider, const char* value);
OPDK_API int32_t OPDK_CALL opdk_slider_set_value(opdk_slider slider, double value);
OPDK_API int32_t OPDK_CALL opdk_sound_get_duration_ms(opdk_sound sound, double* value);
OPDK_API int32_t OPDK_CALL opdk_sound_get_is_playing(opdk_sound sound);
OPDK_API int32_t OPDK_CALL opdk_sound_get_loaded(opdk_sound sound);
OPDK_API int32_t OPDK_CALL opdk_sound_get_loop(opdk_sound sound);
OPDK_API int32_t OPDK_CALL opdk_sound_get_pan(opdk_sound sound, float* value);
OPDK_API int32_t OPDK_CALL opdk_sound_get_path(opdk_sound sound, char* buffer, int32_t size);
OPDK_API int32_t OPDK_CALL opdk_sound_get_speed(opdk_sound sound, double* value);
/* Returns the current playback position in milliseconds. */
OPDK_API int32_t OPDK_CALL opdk_sound_get_timestamp_ms(opdk_sound sound, double* value);
OPDK_API int32_t OPDK_CALL opdk_sound_get_volume_percent(opdk_sound sound, double* value);
OPDK_API int32_t OPDK_CALL opdk_sound_is_finished(opdk_sound sound);
/* Loads a sound of the asset folder into a volume group such as "sound" or "music". */
OPDK_API int32_t OPDK_CALL opdk_sound_load(opdk_engine engine, const char* file, const char* group, opdk_sound* sound);
OPDK_API int32_t OPDK_CALL opdk_sound_pause(opdk_sound sound);
OPDK_API int32_t OPDK_CALL opdk_sound_play(opdk_sound sound);
OPDK_API int32_t OPDK_CALL opdk_sound_reset(opdk_sound sound);
OPDK_API int32_t OPDK_CALL opdk_sound_resume(opdk_sound sound);
OPDK_API int32_t OPDK_CALL opdk_sound_set_loop(opdk_sound sound, int32_t loop);
OPDK_API int32_t OPDK_CALL opdk_sound_set_pan(opdk_sound sound, float panning);
/* Sets the playback speed multiplier (1.0 = normal). */
OPDK_API int32_t OPDK_CALL opdk_sound_set_speed(opdk_sound sound, double speed);
OPDK_API int32_t OPDK_CALL opdk_sound_set_timestamp(opdk_sound sound, double ms);
OPDK_API int32_t OPDK_CALL opdk_sound_set_timestamp_ms(opdk_sound sound, double ms);
OPDK_API int32_t OPDK_CALL opdk_sound_set_volume(opdk_sound sound, double vol);
OPDK_API int32_t OPDK_CALL opdk_sound_set_volume_percent(opdk_sound sound, double vol);
OPDK_API int32_t OPDK_CALL opdk_sound_start(opdk_sound sound);
OPDK_API int32_t OPDK_CALL opdk_sound_stop(opdk_sound sound);
OPDK_API int32_t OPDK_CALL opdk_sphere_collider_get_r(opdk_sphere_collider sphere_collider, double* value);
OPDK_API int32_t OPDK_CALL opdk_sphere_collider_set_r(opdk_sphere_collider sphere_collider, double value);
OPDK_API int32_t OPDK_CALL opdk_sphere_collider_set_radius(opdk_sphere_collider sphere_collider, double r);
OPDK_API int32_t OPDK_CALL opdk_splatmap_at(opdk_splatmap splatmap, int32_t ix, int32_t iz, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_splatmap_h(opdk_splatmap splatmap, int32_t* value);
/* Register the weights as an ARGB SPRITE (linear-filtered) so the GPU terrain shader can blend layers per pixel. R,G,B,A = layer 1..4 weight bytes. */
OPDK_API int32_t OPDK_CALL opdk_splatmap_register_sprite(opdk_splatmap splatmap, opdk_scene scene, int32_t sprite_id);
/* Deterministically drop the buffers (map unload). At returns 1 afterwards. */
OPDK_API int32_t OPDK_CALL opdk_splatmap_release(opdk_splatmap splatmap);
OPDK_API int32_t OPDK_CALL opdk_splatmap_w(opdk_splatmap splatmap, int32_t* value);
/* Bilinear layer weight (0..1, normalized against the texel's channel sum) at fractional texel coords. layer 1..4. */
OPDK_API int32_t OPDK_CALL opdk_splatmap_weight(opdk_splatmap splatmap, int32_t layer, double fx, double fz, double* value);
OPDK_API int32_t OPDK_CALL opdk_target_get_name(opdk_target target, char* buffer, int32_t size);
/* Texture id for objects, surface shaders and SetPassTexture. */
OPDK_API int32_t OPDK_CALL opdk_target_get_texture(opdk_target target, int32_t* value);
/* The text of a key in the language in use, in English, or the key itself. A text inside another one: "menu.start". The first of a list: "tips.1". */
OPDK_API int32_t OPDK_CALL opdk_text(opdk_engine engine, const char* key, char* buffer, int32_t size);
/* How many texts a list has. */
OPDK_API int32_t OPDK_CALL opdk_text_count(opdk_engine engine, const char* key);
/* 1 when a language in use, or English, has this key. */
OPDK_API int32_t OPDK_CALL opdk_text_exists(opdk_engine engine, const char* key);
/* Shown while it is empty. */
OPDK_API int32_t OPDK_CALL opdk_textbox_get_hint(opdk_textbox textbox, char* buffer, int32_t size);
/* Most letters. */
OPDK_API int32_t OPDK_CALL opdk_textbox_get_max_length(opdk_textbox textbox, int32_t* value);
/* Shows dots. */
OPDK_API int32_t OPDK_CALL opdk_textbox_get_secret(opdk_textbox textbox);
/* The keyboard writes into it. */
OPDK_API int32_t OPDK_CALL opdk_textbox_get_writing(opdk_textbox textbox);
/* Shown while it is empty. */
OPDK_API int32_t OPDK_CALL opdk_textbox_set_hint(opdk_textbox textbox, const char* value);
/* Most letters. */
OPDK_API int32_t OPDK_CALL opdk_textbox_set_max_length(opdk_textbox textbox, int32_t value);
/* Shows dots. */
OPDK_API int32_t OPDK_CALL opdk_textbox_set_secret(opdk_textbox textbox, int32_t value);
/* Game time since the start in seconds. */
OPDK_API int32_t OPDK_CALL opdk_time(opdk_engine engine, double* seconds);
OPDK_API int32_t OPDK_CALL opdk_toggle_get_on(opdk_toggle toggle);
OPDK_API int32_t OPDK_CALL opdk_toggle_set_on(opdk_toggle toggle, int32_t value);
/* Text typed since the last frame. */
OPDK_API int32_t OPDK_CALL opdk_typed(opdk_engine engine, char* buffer, int32_t size);
/* Buttons, sliders, lists and so on. Call opdk_ui_update and opdk_ui_draw once per frame. */
OPDK_API int32_t OPDK_CALL opdk_ui_create(opdk_engine engine, opdk_ui* ui);
OPDK_API int32_t OPDK_CALL opdk_ui_draw(opdk_ui ui);
/* A window is open, or the mouse is on a panel with a face or on an element to use: a click is not meant for the game. */
OPDK_API int32_t OPDK_CALL opdk_ui_get_busy(opdk_ui ui);
/* true in the frame in which the cancel key was pressed and closed nothing. */
OPDK_API int32_t OPDK_CALL opdk_ui_get_cancelled(opdk_ui ui);
/* false: the UI is only shown. */
OPDK_API int32_t OPDK_CALL opdk_ui_get_enabled(opdk_ui ui);
/* The element the keys go to. */
OPDK_API int32_t OPDK_CALL opdk_ui_get_focused(opdk_ui ui, opdk_element* made);
/* The whole screen, without a face. Elements are made in it or in panels inside. */
OPDK_API int32_t OPDK_CALL opdk_ui_get_root(opdk_ui ui, opdk_panel* made);
OPDK_API int32_t OPDK_CALL opdk_ui_get_style(opdk_ui ui, const char* name, char* buffer, int32_t size);
/* The player writes a text: the keys of the game should wait. */
OPDK_API int32_t OPDK_CALL opdk_ui_get_writing(opdk_ui ui);
/* Style values as JSON, see Style. */
OPDK_API int32_t OPDK_CALL opdk_ui_load_style(opdk_ui ui, const char* json);
/* false: the UI is only shown. */
OPDK_API int32_t OPDK_CALL opdk_ui_set_enabled(opdk_ui ui, int32_t value);
/* "accent", "#FF8800" for all elements, "button.radius", "30" for buttons. */
OPDK_API int32_t OPDK_CALL opdk_ui_set_style(opdk_ui ui, const char* name, const char* value);
/* Input and movement. Clicked and Changed of the elements are those of this frame. */
OPDK_API int32_t OPDK_CALL opdk_ui_update(opdk_ui ui);
/* A panel in the middle of the screen, shown with its Open. Height 0: as high as its content. */
OPDK_API int32_t OPDK_CALL opdk_ui_window(opdk_ui ui, const char* title, float width, float height, opdk_panel* made);
OPDK_API int32_t OPDK_CALL opdk_vehicle_add_velocity(opdk_vehicle vehicle, double x, double y, double z);
OPDK_API int32_t OPDK_CALL opdk_vehicle_add_wheel(opdk_vehicle vehicle, double lx, double lz, double radius, double rest, int32_t steered, int32_t powered, opdk_wheel* made);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_all_grounded(opdk_vehicle vehicle);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_body(opdk_vehicle vehicle, opdk_body* made);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_impulse_x(opdk_vehicle vehicle, double* value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_impulse_z(opdk_vehicle vehicle, double* value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_max_tilt(opdk_vehicle vehicle, double* value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_pitch(opdk_vehicle vehicle, double* value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_roll(opdk_vehicle vehicle, double* value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_tilt_ease(opdk_vehicle vehicle, double* value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_vx(opdk_vehicle vehicle, double* value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_vy(opdk_vehicle vehicle, double* value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_vz(opdk_vehicle vehicle, double* value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_wheel(opdk_vehicle vehicle, int32_t i, opdk_wheel* made);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_x(opdk_vehicle vehicle, double* value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_y(opdk_vehicle vehicle, double* value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_yaw(opdk_vehicle vehicle, double* value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_get_z(opdk_vehicle vehicle, double* value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_hit_wall(opdk_vehicle vehicle);
OPDK_API int32_t OPDK_CALL opdk_vehicle_is_on_floor(opdk_vehicle vehicle);
OPDK_API int32_t OPDK_CALL opdk_vehicle_set_all_grounded(opdk_vehicle vehicle, int32_t value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_set_body(opdk_vehicle vehicle, opdk_body value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_set_capsule(opdk_vehicle vehicle, double half_len);
OPDK_API int32_t OPDK_CALL opdk_vehicle_set_enabled(opdk_vehicle vehicle, int32_t e);
OPDK_API int32_t OPDK_CALL opdk_vehicle_set_forward(opdk_vehicle vehicle, double fx, double fz);
OPDK_API int32_t OPDK_CALL opdk_vehicle_set_gravity_enabled(opdk_vehicle vehicle, int32_t g);
OPDK_API int32_t OPDK_CALL opdk_vehicle_set_max_tilt(opdk_vehicle vehicle, double value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_set_pitch(opdk_vehicle vehicle, double value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_set_pos(opdk_vehicle vehicle, double x, double y, double z);
OPDK_API int32_t OPDK_CALL opdk_vehicle_set_radius(opdk_vehicle vehicle, double r);
OPDK_API int32_t OPDK_CALL opdk_vehicle_set_roll(opdk_vehicle vehicle, double value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_set_tilt_ease(opdk_vehicle vehicle, double value);
OPDK_API int32_t OPDK_CALL opdk_vehicle_set_velocity(opdk_vehicle vehicle, double x, double y, double z);
OPDK_API int32_t OPDK_CALL opdk_vehicle_set_yaw(opdk_vehicle vehicle, double y);
OPDK_API int32_t OPDK_CALL opdk_vehicle_update_wheels(opdk_vehicle vehicle, double dt, double speed);
OPDK_API int32_t OPDK_CALL opdk_vehicle_wheel_count(opdk_vehicle vehicle, int32_t* value);
/* Version of the library; the text stays valid. */
OPDK_API const char* OPDK_CALL opdk_version(void);
/* 1 when all of it was shown. */
OPDK_API int32_t OPDK_CALL opdk_video_ended(opdk_video video);
/* A video of the asset folder. sound: 1 plays its own sound too. It opens in the background, opdk_video_play starts it. When it can't be played, the other functions give the error. */
OPDK_API int32_t OPDK_CALL opdk_video_open(opdk_engine engine, const char* file, int32_t sound, opdk_video* video);
OPDK_API int32_t OPDK_CALL opdk_video_pause(opdk_video video);
/* The picture of this moment, for opdk_draw_picture. Call it once per frame; 0 until the video is ready. */
OPDK_API int32_t OPDK_CALL opdk_video_picture(opdk_video video, opdk_picture* picture);
/* Starts a video, goes on after opdk_video_pause, or starts again after its end. */
OPDK_API int32_t OPDK_CALL opdk_video_play(opdk_video video);
/* speed: 1 normal. volume: 0 to 1, for its own sound. */
OPDK_API int32_t OPDK_CALL opdk_video_set(opdk_video video, double speed, double volume);
OPDK_API int32_t OPDK_CALL opdk_video_set_time(opdk_video video, double seconds);
/* Where it is and how long it is, in seconds. */
OPDK_API int32_t OPDK_CALL opdk_video_time(opdk_video video, double* seconds, double* length);
/* What is drawn next is seen by a camera with x, y in the middle of the screen, until opdk_clear_view. */
OPDK_API int32_t OPDK_CALL opdk_view(opdk_engine engine, float x, float y, float zoom, float angle);
OPDK_API int32_t OPDK_CALL opdk_wheel_get_compression(opdk_wheel wheel, double* value);
OPDK_API int32_t OPDK_CALL opdk_wheel_get_contact_y(opdk_wheel wheel, double* value);
OPDK_API int32_t OPDK_CALL opdk_wheel_get_grounded(opdk_wheel wheel);
OPDK_API int32_t OPDK_CALL opdk_wheel_get_lx(opdk_wheel wheel, double* value);
OPDK_API int32_t OPDK_CALL opdk_wheel_get_lz(opdk_wheel wheel, double* value);
OPDK_API int32_t OPDK_CALL opdk_wheel_get_powered(opdk_wheel wheel);
OPDK_API int32_t OPDK_CALL opdk_wheel_get_radius(opdk_wheel wheel, double* value);
OPDK_API int32_t OPDK_CALL opdk_wheel_get_rest(opdk_wheel wheel, double* value);
OPDK_API int32_t OPDK_CALL opdk_wheel_get_spin(opdk_wheel wheel, double* value);
OPDK_API int32_t OPDK_CALL opdk_wheel_get_steered(opdk_wheel wheel);
OPDK_API int32_t OPDK_CALL opdk_wheel_is_grounded(opdk_wheel wheel);
OPDK_API int32_t OPDK_CALL opdk_wheel_set_compression(opdk_wheel wheel, double value);
OPDK_API int32_t OPDK_CALL opdk_wheel_set_contact_y(opdk_wheel wheel, double value);
OPDK_API int32_t OPDK_CALL opdk_wheel_set_grounded(opdk_wheel wheel, int32_t value);
OPDK_API int32_t OPDK_CALL opdk_wheel_set_lx(opdk_wheel wheel, double value);
OPDK_API int32_t OPDK_CALL opdk_wheel_set_lz(opdk_wheel wheel, double value);
OPDK_API int32_t OPDK_CALL opdk_wheel_set_powered(opdk_wheel wheel, int32_t value);
OPDK_API int32_t OPDK_CALL opdk_wheel_set_radius(opdk_wheel wheel, double value);
OPDK_API int32_t OPDK_CALL opdk_wheel_set_rest(opdk_wheel wheel, double value);
OPDK_API int32_t OPDK_CALL opdk_wheel_set_spin(opdk_wheel wheel, double value);
OPDK_API int32_t OPDK_CALL opdk_wheel_set_steered(opdk_wheel wheel, int32_t value);
OPDK_API int32_t OPDK_CALL opdk_world_add_mesh(opdk_world world, opdk_mesh_collider mc);
OPDK_API int32_t OPDK_CALL opdk_world_add_quad(opdk_world world, double ax, double ay, double az, double bx, double by, double bz, double cx, double cy, double cz, double dx, double dy, double dz);
OPDK_API int32_t OPDK_CALL opdk_world_add_tri(opdk_world world, double ax, double ay, double az, double bx, double by, double bz, double cx, double cy, double cz);
OPDK_API int32_t OPDK_CALL opdk_world_begin_group(opdk_world world, int32_t id);
OPDK_API int32_t OPDK_CALL opdk_world_begin_static(opdk_world world);
/* Release the static soup NOW (map unload): clears tris + grid AND trims their backing storage, so a 300k-tri terrain's ~30 MB doesn't ride along into the next map (BeginStatic's Clear keeps the capacity). */
OPDK_API int32_t OPDK_CALL opdk_world_clear_static(opdk_world world);
OPDK_API int32_t OPDK_CALL opdk_world_end_static(opdk_world world);
/* fit the static triangle buffer after a map build, under cover. */
OPDK_API int32_t OPDK_CALL opdk_world_fit_static_triangles(opdk_world world);
OPDK_API int32_t OPDK_CALL opdk_world_get_floor_max_y(opdk_world world, double* value);
OPDK_API int32_t OPDK_CALL opdk_world_get_gx(opdk_world world, double* value);
OPDK_API int32_t OPDK_CALL opdk_world_get_gy(opdk_world world, double* value);
OPDK_API int32_t OPDK_CALL opdk_world_get_gz(opdk_world world, double* value);
OPDK_API int32_t OPDK_CALL opdk_world_get_level_gap(opdk_world world, double* value);
OPDK_API int32_t OPDK_CALL opdk_world_get_max_impulse_dv(opdk_world world, double* value);
OPDK_API int32_t OPDK_CALL opdk_world_get_restitution(opdk_world world, double* value);
OPDK_API int32_t OPDK_CALL opdk_world_get_slide_iters(opdk_world world, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_world_ground_y_at(opdk_world world, double x, double start_y, double z, double reach, double* value);
OPDK_API int32_t OPDK_CALL opdk_world_new_box(opdk_world world, double hx, double hy, double hz, double mass, opdk_body* made);
OPDK_API int32_t OPDK_CALL opdk_world_new_character(opdk_world world, double radius, opdk_body* made);
OPDK_API int32_t OPDK_CALL opdk_world_new_mesh_collider(opdk_world world, opdk_mesh_collider* made);
OPDK_API int32_t OPDK_CALL opdk_world_new_rigid(opdk_world world, double radius, double mass, opdk_body* made);
OPDK_API int32_t OPDK_CALL opdk_world_new_vehicle(opdk_world world, double radius, double mass, opdk_vehicle* made);
/* pack a leading regular height grid after static indexing, preserving existing triangle ids. */
OPDK_API int32_t OPDK_CALL opdk_world_pack_terrain(opdk_world world, int32_t columns, int32_t rows, double spacing);
OPDK_API int32_t OPDK_CALL opdk_world_raycast(opdk_world world, double ox, double oy, double oz, double dx, double dy, double dz, double max_dist, double* hit_dist, double* hnx, double* hny, double* hnz);
OPDK_API int32_t OPDK_CALL opdk_world_remove_body(opdk_world world, opdk_body b);
/* cache nearby static faces for smooth characters and vertical rays, off by default. */
OPDK_API int32_t OPDK_CALL opdk_world_set_contact_tiles(opdk_world world, int32_t on);
OPDK_API int32_t OPDK_CALL opdk_world_set_floor_max_angle_y(opdk_world world, double y);
OPDK_API int32_t OPDK_CALL opdk_world_set_floor_max_y(opdk_world world, double value);
OPDK_API int32_t OPDK_CALL opdk_world_set_gravity(opdk_world world, double x, double y, double z);
OPDK_API int32_t OPDK_CALL opdk_world_set_group_enabled(opdk_world world, int32_t id, int32_t on);
OPDK_API int32_t OPDK_CALL opdk_world_set_gx(opdk_world world, double value);
OPDK_API int32_t OPDK_CALL opdk_world_set_gy(opdk_world world, double value);
OPDK_API int32_t OPDK_CALL opdk_world_set_gz(opdk_world world, double value);
OPDK_API int32_t OPDK_CALL opdk_world_set_level_gap(opdk_world world, double value);
OPDK_API int32_t OPDK_CALL opdk_world_set_max_impulse_dv(opdk_world world, double value);
OPDK_API int32_t OPDK_CALL opdk_world_set_restitution(opdk_world world, double value);
OPDK_API int32_t OPDK_CALL opdk_world_set_slide_iters(opdk_world world, int32_t value);
/* Backing-array capacity of the tri soup ? lets the leak test assert ClearStatic's TrimExcess deterministically (process-wide GC.GetTotalMemory is flaky under parallel tests). */
OPDK_API int32_t OPDK_CALL opdk_world_static_tri_capacity(opdk_world world, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_world_static_tri_count(opdk_world world, int32_t* value);
OPDK_API int32_t OPDK_CALL opdk_world_step(opdk_world world, double dt);

#ifdef __cplusplus
}
#endif
#endif
