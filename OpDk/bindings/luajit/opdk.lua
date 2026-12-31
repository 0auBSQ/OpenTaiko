-- OpDk for LuaJIT. Made from the sources of the library: changes here are lost.
--
--   local opdk = require("opdk")
--   local game = opdk.create{ id = "hello", width = 640, height = 360 }
--   while game:begin_frame() do
--       game:draw_circle(320, 180, 40, 0x66CCFFFF)
--       game:end_frame()
--   end
--
-- The library is looked for in the folder package.loaded["opdk.folder"], in the folder of the variable OPDK_FOLDER,
-- then where the system looks.
-- Colours are 0xRRGGBBAA. Options are tables, bytes are strings. Errors are Lua errors.
-- Functions of an object are its methods: opdk.scene_set_sun(scene, ...) is scene:set_sun(...) or scene:SetSun(...).
local ffi = require("ffi")
local M = {}
local type, tostring, tonumber, rawget, setmetatable, select = type, tostring, tonumber, rawget, setmetatable, select

ffi.cdef[[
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
typedef struct {
	uint32_t struct_size;
	int32_t width;
	int32_t height;
	int32_t window_width;
	int32_t window_height;
	int32_t window_kind;
	int32_t graphics;
	int32_t hidden;
	int32_t no_vsync;
	int32_t frame_limit;
	int32_t no_sound;
	int32_t no_network;
	const char* id;
	const char* title;
	const char* asset_folder;
	const char* user_folder;
	const char* native_folder;
	double frame_step;
} opdk_info;
typedef struct {
	uint32_t struct_size;
	uint32_t tint;
	opdk_picture picture;
	float x;
	float y;
	float scale_x;
	float scale_y;
	float angle;
	float origin_x;
	float origin_y;
	float part_x;
	float part_y;
	float part_width;
	float part_height;
	int32_t blend;
	int32_t flip;
} opdk_sprite;
int32_t opdk_action(opdk_engine, const char*);
int32_t opdk_animator_add_event(opdk_animator, const char*, double, const char*);
int32_t opdk_animator_attach(opdk_animator, opdk_scene, int32_t, const char*);
int32_t opdk_animator_attach_offset(opdk_animator, opdk_scene, int32_t, const char*, const char*);
int32_t opdk_animator_clip(opdk_animator, char*, int32_t);
int32_t opdk_animator_clip_layer(opdk_animator, int32_t, char*, int32_t);
int32_t opdk_animator_detach(opdk_animator, opdk_scene, int32_t);
int32_t opdk_animator_done(opdk_animator);
int32_t opdk_animator_done_layer(opdk_animator, int32_t);
int32_t opdk_animator_joint_matrix(opdk_animator, const char*, double values[16]);
int32_t opdk_animator_next_event(opdk_animator, char*, int32_t);
int32_t opdk_animator_play(opdk_animator, const char*);
int32_t opdk_animator_play_options(opdk_animator, const char*, const char*);
int32_t opdk_animator_pose(opdk_animator, opdk_scene, int32_t, double, double, double, double, double);
int32_t opdk_animator_root_motion(opdk_animator, double values[4]);
int32_t opdk_animator_root_motion_yaw_deg_scale(opdk_animator, double, double, double values[4]);
int32_t opdk_animator_set_joint_matrix(opdk_animator, const char*, const char*);
int32_t opdk_animator_set_joint_matrix_17(opdk_animator, const char*, double, double, double, double, double, double, double, double, double, double, double, double, double, double, double, double);
int32_t opdk_animator_set_layer(opdk_animator, int32_t, const char*);
int32_t opdk_animator_set_morph(opdk_animator, const char*, const char*);
int32_t opdk_animator_set_root_motion(opdk_animator, const char*);
int32_t opdk_animator_set_root_motion_options(opdk_animator, const char*, const char*);
int32_t opdk_animator_set_speed(opdk_animator, double);
int32_t opdk_animator_set_time(opdk_animator, double);
int32_t opdk_animator_set_time_layer(opdk_animator, int32_t, double);
int32_t opdk_animator_set_weight(opdk_animator, int32_t, double);
int32_t opdk_animator_set_weight_fade(opdk_animator, int32_t, double, double);
int32_t opdk_animator_stop(opdk_animator);
int32_t opdk_animator_stop_layer(opdk_animator, int32_t);
int32_t opdk_animator_stop_layer_fade(opdk_animator, int32_t, double);
int32_t opdk_animator_time(opdk_animator, double*);
int32_t opdk_animator_time_layer(opdk_animator, int32_t, double*);
int32_t opdk_animator_update(opdk_animator, double);
int32_t opdk_any_pressed(opdk_engine, char*, int32_t);
int32_t opdk_ask_before_closing(opdk_engine, int32_t);
int32_t opdk_axis(opdk_engine, const char*, float*);
int32_t opdk_bake_check(opdk_bake, char*, int32_t);
int32_t opdk_bake_check_options(opdk_bake, const char*, char*, int32_t);
int32_t opdk_bake_job_progress(opdk_bake_job, double*);
int32_t opdk_bake_job_save(opdk_bake_job, const char*);
int32_t opdk_bake_job_status(opdk_bake_job, char*, int32_t);
int32_t opdk_bake_job_step(opdk_bake_job, double);
int32_t opdk_bake_state(opdk_bake, char*, int32_t);
int32_t opdk_begin_frame(opdk_engine, double*);
int32_t opdk_bind(opdk_engine, const char*, const char*);
int32_t opdk_binding_name(const char*, char*, int32_t);
int32_t opdk_bindings(opdk_engine, const char*, char*, int32_t);
int32_t opdk_body_add_velocity(opdk_body, double, double, double);
int32_t opdk_body_get_enabled(opdk_body);
int32_t opdk_body_get_floor_nx(opdk_body, double*);
int32_t opdk_body_get_floor_ny(opdk_body, double*);
int32_t opdk_body_get_floor_nz(opdk_body, double*);
int32_t opdk_body_get_floor_threshold_ny(opdk_body, double*);
int32_t opdk_body_get_fwd_x(opdk_body, double*);
int32_t opdk_body_get_fwd_z(opdk_body, double*);
int32_t opdk_body_get_half_len(opdk_body, double*);
int32_t opdk_body_get_hx(opdk_body, double*);
int32_t opdk_body_get_hy(opdk_body, double*);
int32_t opdk_body_get_hz(opdk_body, double*);
int32_t opdk_body_get_imp_x(opdk_body, double*);
int32_t opdk_body_get_imp_z(opdk_body, double*);
int32_t opdk_body_get_impulse_x(opdk_body, double*);
int32_t opdk_body_get_impulse_z(opdk_body, double*);
int32_t opdk_body_get_layer(opdk_body, int32_t*);
int32_t opdk_body_get_mask(opdk_body, int32_t*);
int32_t opdk_body_get_mass(opdk_body, double*);
int32_t opdk_body_get_on_floor(opdk_body);
int32_t opdk_body_get_pos(opdk_body, double*, double*, double*);
int32_t opdk_body_get_radius(opdk_body, double*);
int32_t opdk_body_get_smooth_contacts(opdk_body);
int32_t opdk_body_get_snap(opdk_body);
int32_t opdk_body_get_use_gravity(opdk_body);
int32_t opdk_body_get_velocity(opdk_body, double*, double*, double*);
int32_t opdk_body_get_vx(opdk_body, double*);
int32_t opdk_body_get_vy(opdk_body, double*);
int32_t opdk_body_get_vz(opdk_body, double*);
int32_t opdk_body_get_wall_hit(opdk_body);
int32_t opdk_body_get_wall_nx(opdk_body, double*);
int32_t opdk_body_get_wall_nz(opdk_body, double*);
int32_t opdk_body_get_x(opdk_body, double*);
int32_t opdk_body_get_y(opdk_body, double*);
int32_t opdk_body_get_z(opdk_body, double*);
int32_t opdk_body_hit_wall(opdk_body);
int32_t opdk_body_is_on_floor(opdk_body);
int32_t opdk_body_positions(const opdk_body*, double*, int32_t);
int32_t opdk_body_set_box(opdk_body, double, double, double);
int32_t opdk_body_set_capsule(opdk_body, double);
int32_t opdk_body_set_collision_layer(opdk_body, int32_t);
int32_t opdk_body_set_collision_mask(opdk_body, int32_t);
int32_t opdk_body_set_enabled(opdk_body, int32_t);
int32_t opdk_body_set_floor_nx(opdk_body, double);
int32_t opdk_body_set_floor_ny(opdk_body, double);
int32_t opdk_body_set_floor_nz(opdk_body, double);
int32_t opdk_body_set_floor_threshold_ny(opdk_body, double);
int32_t opdk_body_set_forward(opdk_body, double, double);
int32_t opdk_body_set_fwd_x(opdk_body, double);
int32_t opdk_body_set_fwd_z(opdk_body, double);
int32_t opdk_body_set_gravity_enabled(opdk_body, int32_t);
int32_t opdk_body_set_half_len(opdk_body, double);
int32_t opdk_body_set_hx(opdk_body, double);
int32_t opdk_body_set_hy(opdk_body, double);
int32_t opdk_body_set_hz(opdk_body, double);
int32_t opdk_body_set_imp_x(opdk_body, double);
int32_t opdk_body_set_imp_z(opdk_body, double);
int32_t opdk_body_set_layer(opdk_body, int32_t);
int32_t opdk_body_set_mask(opdk_body, int32_t);
int32_t opdk_body_set_mass(opdk_body, double);
int32_t opdk_body_set_on_floor(opdk_body, int32_t);
int32_t opdk_body_set_pos(opdk_body, double, double, double);
int32_t opdk_body_set_radius(opdk_body, double);
int32_t opdk_body_set_smooth_contacts(opdk_body, int32_t);
int32_t opdk_body_set_snap(opdk_body, int32_t);
int32_t opdk_body_set_use_gravity(opdk_body, int32_t);
int32_t opdk_body_set_velocity(opdk_body, double, double, double);
int32_t opdk_body_set_vx(opdk_body, double);
int32_t opdk_body_set_vy(opdk_body, double);
int32_t opdk_body_set_vz(opdk_body, double);
int32_t opdk_body_set_wall_hit(opdk_body, int32_t);
int32_t opdk_body_set_wall_nx(opdk_body, double);
int32_t opdk_body_set_wall_nz(opdk_body, double);
int32_t opdk_body_set_x(opdk_body, double);
int32_t opdk_body_set_y(opdk_body, double);
int32_t opdk_body_set_z(opdk_body, double);
int32_t opdk_body_speed(opdk_body, double*);
int32_t opdk_box_apply_to(opdk_box, opdk_body);
int32_t opdk_box_collider_get_hx(opdk_box_collider, double*);
int32_t opdk_box_collider_get_hy(opdk_box_collider, double*);
int32_t opdk_box_collider_get_hz(opdk_box_collider, double*);
int32_t opdk_box_collider_set_half_extents(opdk_box_collider, double, double, double);
int32_t opdk_box_collider_set_hx(opdk_box_collider, double);
int32_t opdk_box_collider_set_hy(opdk_box_collider, double);
int32_t opdk_box_collider_set_hz(opdk_box_collider, double);
int32_t opdk_box_corner(opdk_box, double, double, double, int32_t, int32_t, int32_t, double*, double*, double*);
int32_t opdk_box_get_fwd_x(opdk_box, double*);
int32_t opdk_box_get_fwd_z(opdk_box, double*);
int32_t opdk_box_get_hx(opdk_box, double*);
int32_t opdk_box_get_hy(opdk_box, double*);
int32_t opdk_box_get_hz(opdk_box, double*);
int32_t opdk_box_set_forward(opdk_box, double, double);
int32_t opdk_box_set_fwd_x(opdk_box, double);
int32_t opdk_box_set_fwd_z(opdk_box, double);
int32_t opdk_box_set_hx(opdk_box, double);
int32_t opdk_box_set_hy(opdk_box, double);
int32_t opdk_box_set_hz(opdk_box, double);
int32_t opdk_button_get_picture(opdk_button, opdk_picture*);
int32_t opdk_button_set_picture(opdk_button, opdk_picture);
int32_t opdk_canvas_blit_packed(opdk_canvas, const char*, int32_t);
int32_t opdk_canvas_clear(opdk_canvas, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_canvas_clear_transparent(opdk_canvas);
int32_t opdk_canvas_copy_from(opdk_canvas, opdk_canvas);
int32_t opdk_canvas_extend_edges(opdk_canvas);
int32_t opdk_canvas_fill_capsule(opdk_canvas, double, double, double, double, double, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_canvas_fill_capsule_options(opdk_canvas, double, double, double, double, double, int32_t, int32_t, int32_t, int32_t, const char*);
int32_t opdk_canvas_fill_circle(opdk_canvas, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_canvas_fill_ellipse(opdk_canvas, double, double, double, double, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_canvas_fill_ellipse_options(opdk_canvas, double, double, double, double, int32_t, int32_t, int32_t, int32_t, const char*);
int32_t opdk_canvas_fill_polygon(opdk_canvas, const char*, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_canvas_fill_polygon_options(opdk_canvas, const char*, int32_t, int32_t, int32_t, int32_t, const char*);
int32_t opdk_canvas_fill_rect(opdk_canvas, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_canvas_fill_round_rect(opdk_canvas, double, double, double, double, double, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_canvas_fill_round_rect_options(opdk_canvas, double, double, double, double, double, int32_t, int32_t, int32_t, int32_t, const char*);
int32_t opdk_canvas_fill_triangle(opdk_canvas, double, double, double, double, double, double, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_canvas_fill_triangle_options(opdk_canvas, double, double, double, double, double, double, int32_t, int32_t, int32_t, int32_t, const char*);
int32_t opdk_canvas_get_height(opdk_canvas, int32_t*);
int32_t opdk_canvas_get_width(opdk_canvas, int32_t*);
int32_t opdk_canvas_paste_texture(opdk_canvas, opdk_picture, int32_t, int32_t);
int32_t opdk_canvas_paste_texture_transformed(opdk_canvas, opdk_picture, int32_t, int32_t, float, float, const char*);
int32_t opdk_canvas_set_pixel(opdk_canvas, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_canvas_stroke_line(opdk_canvas, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_canvas_upload(opdk_canvas);
int32_t opdk_canvas_upload_options(opdk_canvas, const char*);
int32_t opdk_caps_get_backend(opdk_caps, char*, int32_t);
int32_t opdk_caps_get_compute(opdk_caps);
int32_t opdk_caps_get_gpu(opdk_caps, char*, int32_t);
int32_t opdk_caps_get_gpu_timer(opdk_caps);
int32_t opdk_caps_get_hdr(opdk_caps);
int32_t opdk_caps_get_level(opdk_caps, int32_t*);
int32_t opdk_caps_get_max_texture(opdk_caps, int32_t*);
int32_t opdk_caps_get_ray_effects(opdk_caps);
int32_t opdk_caps_get_texture_units(opdk_caps, int32_t*);
int32_t opdk_capsule_collider_get_hsx(opdk_capsule_collider, double*);
int32_t opdk_capsule_collider_get_hsy(opdk_capsule_collider, double*);
int32_t opdk_capsule_collider_get_hsz(opdk_capsule_collider, double*);
int32_t opdk_capsule_collider_get_r(opdk_capsule_collider, double*);
int32_t opdk_capsule_collider_set_hsx(opdk_capsule_collider, double);
int32_t opdk_capsule_collider_set_hsy(opdk_capsule_collider, double);
int32_t opdk_capsule_collider_set_hsz(opdk_capsule_collider, double);
int32_t opdk_capsule_collider_set_r(opdk_capsule_collider, double);
int32_t opdk_capture(opdk_engine);
int32_t opdk_capture_png(opdk_engine, const char*);
int32_t opdk_captured(opdk_engine, int32_t*, int32_t*, uint8_t*, int32_t);
int32_t opdk_choice_add(opdk_choice, const char*);
int32_t opdk_choice_clear(opdk_choice);
int32_t opdk_choice_get_chosen(opdk_choice, char*, int32_t);
int32_t opdk_choice_get_count(opdk_choice, int32_t*);
int32_t opdk_choice_get_index(opdk_choice, int32_t*);
int32_t opdk_choice_set_index(opdk_choice, int32_t);
int32_t opdk_clear_clip(opdk_engine);
int32_t opdk_clear_view(opdk_engine);
int32_t opdk_clip(opdk_engine, float, float, float, float);
int32_t opdk_clipboard(opdk_engine, char*, int32_t);
int32_t opdk_collider_bound_radius(opdk_collider, double*);
int32_t opdk_collider_collide_with(opdk_collider, const char*);
int32_t opdk_collider_get_cx(opdk_collider, double*);
int32_t opdk_collider_get_cy(opdk_collider, double*);
int32_t opdk_collider_get_cz(opdk_collider, double*);
int32_t opdk_collider_hits_ray(opdk_collider, opdk_ray);
int32_t opdk_collider_raycast(opdk_collider, double, double, double, double, double, double, double, double*);
int32_t opdk_collider_raycast_unit(opdk_collider, double, double, double, double, double, double, double, double*);
int32_t opdk_collider_set_center(opdk_collider, double, double, double);
int32_t opdk_collider_set_cx(opdk_collider, double);
int32_t opdk_collider_set_cy(opdk_collider, double);
int32_t opdk_collider_set_cz(opdk_collider, double);
int32_t opdk_collider_set_tag(opdk_collider, const char*);
int32_t opdk_colliders_box(opdk_engine, double, double, double, double, double, double, opdk_box_collider*);
int32_t opdk_colliders_capsule(opdk_engine, double, double, double, double, double, double, double, opdk_capsule_collider*);
int32_t opdk_colliders_capsule_y(opdk_engine, double, double, double, double, double, opdk_capsule_collider*);
int32_t opdk_colliders_ray(opdk_engine, double, double, double, double, double, double, double, opdk_ray*);
int32_t opdk_colliders_sphere(opdk_engine, double, double, double, double, opdk_sphere_collider*);
int32_t opdk_colour_from_hsv(float, float, float, float, uint32_t*);
int32_t opdk_colour_lighten(uint32_t, float, uint32_t*);
int32_t opdk_colour_mix(uint32_t, uint32_t, float, uint32_t*);
int32_t opdk_colour_saturate(uint32_t, float, uint32_t*);
int32_t opdk_colour_to_hsv(uint32_t, float values[3]);
int32_t opdk_create(const opdk_info*, opdk_engine*);
int32_t opdk_create_offscreen(const opdk_info*, opdk_engine*);
int32_t opdk_create_on(const opdk_info*, void*, void*, int32_t, int32_t, int32_t, opdk_engine*);
int32_t opdk_create_with(const opdk_info*, void* (*get_address)(void*, const char* name), void (*make_current)(void* user), void*, int32_t, int32_t, uint32_t, opdk_engine*);
int32_t opdk_decal_set(opdk_decal, const char*);
int32_t opdk_decal_set_key_value(opdk_decal, const char*, const char*);
int32_t opdk_destroy(opdk_engine);
int32_t opdk_draw(opdk_engine, const opdk_sprite*, int32_t);
int32_t opdk_draw_circle(opdk_engine, float, float, float, uint32_t);
int32_t opdk_draw_frame(opdk_engine, float, float, float, float, float, uint32_t);
int32_t opdk_draw_line(opdk_engine, float, float, float, float, float, uint32_t);
int32_t opdk_draw_picture(opdk_engine, opdk_picture, float, float);
int32_t opdk_draw_polygon(opdk_engine, const float*, int32_t, uint32_t);
int32_t opdk_draw_rectangle(opdk_engine, float, float, float, float, uint32_t);
int32_t opdk_draw_ring(opdk_engine, float, float, float, float, uint32_t);
int32_t opdk_draw_rounded(opdk_engine, float, float, float, float, float, uint32_t, uint32_t, float);
int32_t opdk_draw_scene(opdk_engine, opdk_scene, float, float);
int32_t opdk_draw_text(opdk_engine, opdk_font, const char*, float, float, uint32_t, uint32_t, const char*, float, float, float);
int32_t opdk_duck(opdk_engine, const char*, double, double);
int32_t opdk_ease(const char*, double, double*);
int32_t opdk_element_focus(opdk_element);
int32_t opdk_element_get_active(opdk_element);
int32_t opdk_element_get_changed(opdk_element);
int32_t opdk_element_get_clicked(opdk_element);
int32_t opdk_element_get_enabled(opdk_element);
int32_t opdk_element_get_focused(opdk_element);
int32_t opdk_element_get_glow(opdk_element, float*);
int32_t opdk_element_get_height(opdk_element, float*);
int32_t opdk_element_get_hovered(opdk_element);
int32_t opdk_element_get_kind(opdk_element, char*, int32_t);
int32_t opdk_element_get_name(opdk_element, char*, int32_t);
int32_t opdk_element_get_text(opdk_element, char*, int32_t);
int32_t opdk_element_get_visible(opdk_element);
int32_t opdk_element_get_width(opdk_element, float*);
int32_t opdk_element_get_x(opdk_element, float*);
int32_t opdk_element_get_y(opdk_element, float*);
int32_t opdk_element_remove(opdk_element);
int32_t opdk_element_set_enabled(opdk_element, int32_t);
int32_t opdk_element_set_height(opdk_element, float);
int32_t opdk_element_set_name(opdk_element, const char*);
int32_t opdk_element_set_style(opdk_element, const char*, const char*);
int32_t opdk_element_set_text(opdk_element, const char*);
int32_t opdk_element_set_visible(opdk_element, int32_t);
int32_t opdk_element_set_width(opdk_element, float);
int32_t opdk_element_set_x(opdk_element, float);
int32_t opdk_element_set_y(opdk_element, float);
int32_t opdk_element_size(opdk_element, const char*, float*);
int32_t opdk_element_word(opdk_element, const char*, char*, int32_t);
int32_t opdk_emitter_clear(opdk_emitter);
int32_t opdk_emitter_emit(opdk_emitter, int32_t);
int32_t opdk_emitter_get_count(opdk_emitter, int32_t*);
int32_t opdk_emitter_get_running(opdk_emitter);
int32_t opdk_emitter_move_to(opdk_emitter, double, double, double);
int32_t opdk_emitter_set(opdk_emitter, const char*);
int32_t opdk_emitter_set_key_value(opdk_emitter, const char*, const char*);
int32_t opdk_emitter_start(opdk_emitter);
int32_t opdk_emitter_stop(opdk_emitter);
int32_t opdk_emitter_update(opdk_emitter, double);
int32_t opdk_end_frame(opdk_engine);
int32_t opdk_event_text(opdk_engine, char*, int32_t);
int32_t opdk_exists(uint64_t);
int32_t opdk_feed_key(opdk_engine, const char*, int32_t);
int32_t opdk_feed_mouse(opdk_engine, float, float);
int32_t opdk_feed_mouse_button(opdk_engine, const char*, int32_t);
int32_t opdk_feed_text(opdk_engine, const char*);
int32_t opdk_feed_wheel(opdk_engine, float, float);
int32_t opdk_file_exists(opdk_engine, const char*);
int32_t opdk_file_read(opdk_engine, const char*, char*, int32_t);
int32_t opdk_fog_move_to(opdk_fog, double, double, double);
int32_t opdk_fog_set(opdk_fog, const char*);
int32_t opdk_fog_set_key_value(opdk_fog, const char*, const char*);
int32_t opdk_font_create(opdk_engine, int32_t, const char*, opdk_font*);
int32_t opdk_font_load(opdk_engine, const char*, int32_t, const char*, opdk_font*);
int32_t opdk_font_measure(opdk_font, const char*, double*, double*);
int32_t opdk_frames_per_second(opdk_engine);
int32_t opdk_free(uint64_t);
int32_t opdk_graph_add_edge(opdk_graph, int32_t, int32_t, double, double, double, double);
int32_t opdk_graph_add_node(opdk_graph, double, double, double, int32_t*);
int32_t opdk_graph_clear(opdk_graph);
int32_t opdk_graph_find_path(opdk_graph, int32_t, int32_t, double, double, double, opdk_path*);
int32_t opdk_graph_link(opdk_graph, int32_t, int32_t, double, double, double, double);
int32_t opdk_graph_nearest_node(opdk_graph, double, double, double, int32_t*);
int32_t opdk_graph_node_count(opdk_graph, int32_t*);
int32_t opdk_graphics(opdk_engine, opdk_caps*);
int32_t opdk_has_video(opdk_engine);
int32_t opdk_heightfield_at(opdk_heightfield, int32_t, int32_t, double*);
int32_t opdk_heightfield_h(opdk_heightfield, int32_t*);
int32_t opdk_heightfield_release(opdk_heightfield);
int32_t opdk_heightfield_sample(opdk_heightfield, double, double, double*);
int32_t opdk_heightfield_w(opdk_heightfield, int32_t*);
int32_t opdk_heightmaps_build_terrain(opdk_engine, opdk_scene, int32_t, opdk_world, opdk_heightfield, opdk_splatmap, int32_t, int32_t, double, double, double, int32_t, int32_t, int32_t, int32_t, double, double, int32_t*);
int32_t opdk_heightmaps_load(opdk_engine, const char*, int32_t, int32_t, opdk_heightfield*);
int32_t opdk_heightmaps_load_splat(opdk_engine, const char*, opdk_splatmap*);
int32_t opdk_image_get_picture(opdk_image, opdk_picture*);
int32_t opdk_image_set_picture(opdk_image, opdk_picture);
int32_t opdk_impostor_get_material(opdk_impostor, opdk_material*);
int32_t opdk_impostor_get_ready(opdk_impostor);
int32_t opdk_impostor_get_size(opdk_impostor, int32_t*);
int32_t opdk_impostor_get_views(opdk_impostor, int32_t*);
int32_t opdk_impostor_redraw(opdk_impostor);
int32_t opdk_key(opdk_engine, const char*);
int32_t opdk_label_get_side(opdk_label, char*, int32_t);
int32_t opdk_label_set_side(opdk_label, const char*);
int32_t opdk_language(opdk_engine, char*, int32_t);
int32_t opdk_language_file(opdk_engine, const char*, char*, int32_t);
int32_t opdk_languages(opdk_engine, char*, int32_t);
int32_t opdk_last_error(char*, int32_t);
int32_t opdk_light_set(opdk_light, const char*);
int32_t opdk_light_set_key_value(opdk_light, const char*, const char*);
int32_t opdk_list_add(opdk_list, const char*);
int32_t opdk_list_clear(opdk_list);
int32_t opdk_list_get_count(opdk_list, int32_t*);
int32_t opdk_list_get_index(opdk_list, int32_t*);
int32_t opdk_list_remove_row(opdk_list, int32_t);
int32_t opdk_list_row(opdk_list, int32_t, char*, int32_t);
int32_t opdk_list_set_index(opdk_list, int32_t);
int32_t opdk_list_set_row(opdk_list, int32_t, const char*);
int32_t opdk_lock_mouse(opdk_engine, int32_t);
int32_t opdk_material_get(opdk_material, const char*, char*, int32_t);
int32_t opdk_material_set(opdk_material, const char*);
int32_t opdk_material_set_code(opdk_material, const char*, const char*);
int32_t opdk_material_set_key_value(opdk_material, const char*, const char*);
int32_t opdk_menu(opdk_engine, const char*);
int32_t opdk_mesh_build_collider(opdk_mesh, opdk_mesh_collider, double, double, double, double, double);
int32_t opdk_mesh_collider_add_quad(opdk_mesh_collider, double, double, double, double, double, double, double, double, double, double, double, double);
int32_t opdk_mesh_collider_add_to_world(opdk_mesh_collider, opdk_world);
int32_t opdk_mesh_collider_add_tri(opdk_mesh_collider, double, double, double, double, double, double, double, double, double);
int32_t opdk_mesh_collider_clear(opdk_mesh_collider);
int32_t opdk_mesh_collider_tri_count(opdk_mesh_collider, int32_t*);
int32_t opdk_mesh_get_bounds(opdk_mesh, double values[6]);
int32_t opdk_mesh_get_count(opdk_mesh, int32_t*);
int32_t opdk_mesh_get_triangles(opdk_mesh, int32_t*);
int32_t opdk_mesh_set_indices(opdk_mesh, const uint8_t*, int32_t);
int32_t opdk_mesh_set_vertices(opdk_mesh, const uint8_t*, int32_t);
int32_t opdk_mesh_set_vertices_from(opdk_mesh, const uint8_t*, int32_t, double);
int32_t opdk_model_anim_count(opdk_model, int32_t*);
int32_t opdk_model_anim_name(opdk_model, int32_t, char*, int32_t);
int32_t opdk_model_build_collider(opdk_model, opdk_mesh_collider, double, double, double, double, double);
int32_t opdk_model_clear_part_objects(opdk_model);
int32_t opdk_model_duration(opdk_model, int32_t, double*);
int32_t opdk_model_get_bounds(opdk_model, double values[6]);
int32_t opdk_model_get_smooth_shading(opdk_model);
int32_t opdk_model_joint_count(opdk_model, int32_t*);
int32_t opdk_model_joint_matrix(opdk_model, int32_t, double, int32_t, double values[16]);
int32_t opdk_model_joint_name(opdk_model, int32_t, char*, int32_t);
int32_t opdk_model_joint_parent(opdk_model, int32_t, int32_t*);
int32_t opdk_model_joint_position(opdk_model, int32_t, double, int32_t, double values[3]);
int32_t opdk_model_light_get_b(opdk_model_light, double*);
int32_t opdk_model_light_get_dx(opdk_model_light, double*);
int32_t opdk_model_light_get_dy(opdk_model_light, double*);
int32_t opdk_model_light_get_dz(opdk_model_light, double*);
int32_t opdk_model_light_get_g(opdk_model_light, double*);
int32_t opdk_model_light_get_inner(opdk_model_light, double*);
int32_t opdk_model_light_get_intensity(opdk_model_light, double*);
int32_t opdk_model_light_get_name(opdk_model_light, char*, int32_t);
int32_t opdk_model_light_get_node(opdk_model_light, int32_t*);
int32_t opdk_model_light_get_outer(opdk_model_light, double*);
int32_t opdk_model_light_get_r(opdk_model_light, double*);
int32_t opdk_model_light_get_range(opdk_model_light, double*);
int32_t opdk_model_light_get_type(opdk_model_light, char*, int32_t);
int32_t opdk_model_light_get_x(opdk_model_light, double*);
int32_t opdk_model_light_get_y(opdk_model_light, double*);
int32_t opdk_model_light_get_z(opdk_model_light, double*);
int32_t opdk_model_load(opdk_engine, const char*, const char*, opdk_model*);
int32_t opdk_model_material_count(opdk_model, int32_t*);
int32_t opdk_model_material_emissive(opdk_model, int32_t, double values[3]);
int32_t opdk_model_material_get_a(opdk_model_material, double*);
int32_t opdk_model_material_get_alpha(opdk_model_material, char*, int32_t);
int32_t opdk_model_material_get_b(opdk_model_material, double*);
int32_t opdk_model_material_get_base_map(opdk_model_material);
int32_t opdk_model_material_get_cutoff(opdk_model_material, double*);
int32_t opdk_model_material_get_double_sided(opdk_model_material);
int32_t opdk_model_material_get_emissive_b(opdk_model_material, double*);
int32_t opdk_model_material_get_emissive_g(opdk_model_material, double*);
int32_t opdk_model_material_get_emissive_map(opdk_model_material);
int32_t opdk_model_material_get_emissive_r(opdk_model_material, double*);
int32_t opdk_model_material_get_emissive_strength(opdk_model_material, double*);
int32_t opdk_model_material_get_g(opdk_model_material, double*);
int32_t opdk_model_material_get_metal(opdk_model_material, double*);
int32_t opdk_model_material_get_name(opdk_model_material, char*, int32_t);
int32_t opdk_model_material_get_normal_map(opdk_model_material);
int32_t opdk_model_material_get_occlusion_map(opdk_model_material);
int32_t opdk_model_material_get_orm_map(opdk_model_material);
int32_t opdk_model_material_get_r(opdk_model_material, double*);
int32_t opdk_model_material_get_rough(opdk_model_material, double*);
int32_t opdk_model_material_get_unlit(opdk_model_material);
int32_t opdk_model_material_info(opdk_model, int32_t, opdk_model_material*);
int32_t opdk_model_material_name(opdk_model, int32_t, char*, int32_t);
int32_t opdk_model_morph_count(opdk_model, int32_t*);
int32_t opdk_model_morph_name(opdk_model, int32_t, char*, int32_t);
int32_t opdk_model_part_count(opdk_model, int32_t*);
int32_t opdk_model_part_material(opdk_model, int32_t, int32_t*);
int32_t opdk_model_pose(opdk_model, opdk_scene, int32_t, int32_t, double, double, double, double, double, double);
int32_t opdk_model_pose_joints(opdk_model, opdk_scene, int32_t, int32_t, double, const char*, double, double, double, double, double);
int32_t opdk_model_register(opdk_model, opdk_scene);
int32_t opdk_model_set_part_object(opdk_model, int32_t, int32_t);
int32_t opdk_model_set_shade_yaw_step(opdk_model, double);
int32_t opdk_model_set_smooth_shading(opdk_model, int32_t);
int32_t opdk_model_unregister(opdk_model, opdk_scene);
int32_t opdk_model_warnings(opdk_model, char*, int32_t);
int32_t opdk_models_create_animator(opdk_engine, opdk_model, opdk_animator*);
int32_t opdk_models_evict(opdk_engine, const char*);
int32_t opdk_models_evict_options(opdk_engine, const char*, const char*);
int32_t opdk_models_is_ready(opdk_engine, const char*);
int32_t opdk_models_is_ready_options(opdk_engine, const char*, const char*);
int32_t opdk_models_last_error(opdk_engine, char*, int32_t);
int32_t opdk_models_memory_report(opdk_engine, char*, int32_t);
int32_t opdk_models_plan_model_images(opdk_engine, const char*, int32_t, double, double, double, opdk_heightfield, double, double);
int32_t opdk_models_preload(opdk_engine, const char*);
int32_t opdk_models_preload_options(opdk_engine, const char*, const char*);
int32_t opdk_models_purge_cache(opdk_engine);
int32_t opdk_models_set_compressed_images(opdk_engine, opdk_scene, int32_t);
int32_t opdk_models_set_painted_images(opdk_engine, int32_t);
int32_t opdk_mouse(opdk_engine, double*, double*);
int32_t opdk_mouse_button(opdk_engine, const char*);
int32_t opdk_mouse_moved(opdk_engine, double*, double*, double*);
int32_t opdk_next_event(opdk_engine, int32_t*);
int32_t opdk_next_log(char*, int32_t);
int32_t opdk_pad_axis(opdk_engine, int32_t, const char*, float*);
int32_t opdk_pad_count(opdk_engine);
int32_t opdk_panel_add_button(opdk_panel, const char*, float, float, float, float, opdk_button*);
int32_t opdk_panel_add_choice(opdk_panel, const char*, float, float, float, float, opdk_choice*);
int32_t opdk_panel_add_image(opdk_panel, opdk_picture, float, float, float, float, opdk_image*);
int32_t opdk_panel_add_label(opdk_panel, const char*, float, float, float, float, opdk_label*);
int32_t opdk_panel_add_list(opdk_panel, float, float, float, float, opdk_list*);
int32_t opdk_panel_add_panel(opdk_panel, const char*, float, float, float, float, opdk_panel*);
int32_t opdk_panel_add_progress(opdk_panel, const char*, float, float, float, float, opdk_progress*);
int32_t opdk_panel_add_slider(opdk_panel, const char*, double, double, double, double, float, float, float, float, opdk_slider*);
int32_t opdk_panel_add_text_box(opdk_panel, const char*, float, float, float, float, opdk_textbox*);
int32_t opdk_panel_add_toggle(opdk_panel, const char*, int32_t, float, float, float, float, opdk_toggle*);
int32_t opdk_panel_clear(opdk_panel);
int32_t opdk_panel_close(opdk_panel);
int32_t opdk_panel_get_cancel_closes(opdk_panel);
int32_t opdk_panel_get_count(opdk_panel, int32_t*);
int32_t opdk_panel_get_direction(opdk_panel, char*, int32_t);
int32_t opdk_panel_get_framed(opdk_panel);
int32_t opdk_panel_get_is_open(opdk_panel);
int32_t opdk_panel_item(opdk_panel, int32_t, opdk_element*);
int32_t opdk_panel_open(opdk_panel);
int32_t opdk_panel_set_cancel_closes(opdk_panel, int32_t);
int32_t opdk_panel_set_direction(opdk_panel, const char*);
int32_t opdk_panel_set_framed(opdk_panel, int32_t);
int32_t opdk_path_count(opdk_path, int32_t*);
int32_t opdk_path_x(opdk_path, int32_t, double*);
int32_t opdk_path_y(opdk_path, int32_t, double*);
int32_t opdk_path_z(opdk_path, int32_t, double*);
int32_t opdk_pathfinding_new_graph(opdk_engine, opdk_graph*);
int32_t opdk_physics_new_world(opdk_engine, opdk_world*);
int32_t opdk_picture_clear_gradient_map(opdk_picture);
int32_t opdk_picture_create(opdk_engine, int32_t, int32_t, const uint8_t*, opdk_canvas*);
int32_t opdk_picture_draw(opdk_picture, double, double);
int32_t opdk_picture_draw_at_anchor(opdk_picture, double, double, const char*);
int32_t opdk_picture_draw_crop_at_center(opdk_picture, double, double, int32_t, int32_t, int32_t, int32_t, float, float, float, float);
int32_t opdk_picture_draw_piece(opdk_picture, double, double, double, double, int32_t, float, float, float, float, float);
int32_t opdk_picture_draw_rect(opdk_picture, double, double, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_picture_draw_rect_at_anchor(opdk_picture, double, double, int32_t, int32_t, int32_t, int32_t, const char*);
int32_t opdk_picture_get_blend_mode(opdk_picture, char*, int32_t);
int32_t opdk_picture_get_color(opdk_picture, float values[3]);
int32_t opdk_picture_get_height(opdk_picture, int32_t*);
int32_t opdk_picture_get_loaded(opdk_picture);
int32_t opdk_picture_get_opacity(opdk_picture, float*);
int32_t opdk_picture_get_pointer(opdk_picture, uint32_t*);
int32_t opdk_picture_get_ready(opdk_picture);
int32_t opdk_picture_get_rotation(opdk_picture, float*);
int32_t opdk_picture_get_width(opdk_picture, int32_t*);
int32_t opdk_picture_get_wrap_mode(opdk_picture, char*, int32_t);
int32_t opdk_picture_load(opdk_engine, const char*, opdk_picture*);
int32_t opdk_picture_set_blend_mode(opdk_picture, const char*);
int32_t opdk_picture_set_color(opdk_picture, float, float, float);
int32_t opdk_picture_set_opacity(opdk_picture, float);
int32_t opdk_picture_set_rotation(opdk_picture, float);
int32_t opdk_picture_set_scale(opdk_picture, float, float);
int32_t opdk_picture_set_use_noise_effect(opdk_picture, int32_t);
int32_t opdk_picture_set_wrap_mode(opdk_picture, const char*);
int32_t opdk_picture_update(opdk_picture, const uint8_t*, int32_t);
int32_t opdk_progress_get_value(opdk_progress, double*);
int32_t opdk_progress_set_value(opdk_progress, double);
int32_t opdk_quality(opdk_engine, char*, int32_t);
int32_t opdk_quit(opdk_engine);
int32_t opdk_ray_get_dx(opdk_ray, double*);
int32_t opdk_ray_get_dy(opdk_ray, double*);
int32_t opdk_ray_get_dz(opdk_ray, double*);
int32_t opdk_ray_get_len(opdk_ray, double*);
int32_t opdk_ray_get_ox(opdk_ray, double*);
int32_t opdk_ray_get_oy(opdk_ray, double*);
int32_t opdk_ray_get_oz(opdk_ray, double*);
int32_t opdk_ray_set(opdk_ray, double, double, double, double, double, double, double);
int32_t opdk_ray_set_dx(opdk_ray, double);
int32_t opdk_ray_set_dy(opdk_ray, double);
int32_t opdk_ray_set_dz(opdk_ray, double);
int32_t opdk_ray_set_len(opdk_ray, double);
int32_t opdk_ray_set_ox(opdk_ray, double);
int32_t opdk_ray_set_oy(opdk_ray, double);
int32_t opdk_ray_set_oz(opdk_ray, double);
int32_t opdk_resize(opdk_engine, int32_t, int32_t);
int32_t opdk_rooms_broadcast(opdk_rooms, const char*, const char*);
int32_t opdk_rooms_connected(opdk_rooms);
int32_t opdk_rooms_create_room(opdk_rooms, const char*, const char*, int32_t, char*, int32_t);
int32_t opdk_rooms_event_channel(opdk_rooms, char*, int32_t);
int32_t opdk_rooms_event_data(opdk_rooms, char*, int32_t);
int32_t opdk_rooms_event_kind(opdk_rooms, char*, int32_t);
int32_t opdk_rooms_get_port_override(opdk_rooms, int32_t*);
int32_t opdk_rooms_has_host_role(opdk_rooms);
int32_t opdk_rooms_host_role_id(opdk_rooms, int32_t*);
int32_t opdk_rooms_is_host(opdk_rooms);
int32_t opdk_rooms_join_room(opdk_rooms, const char*);
int32_t opdk_rooms_leave(opdk_rooms);
int32_t opdk_rooms_next_event(opdk_rooms, int32_t*);
int32_t opdk_rooms_open(opdk_engine, opdk_rooms*);
int32_t opdk_rooms_peek_stage_id(opdk_rooms, const char*, char*, int32_t);
int32_t opdk_rooms_peer_count(opdk_rooms, int32_t*);
int32_t opdk_rooms_peers_json(opdk_rooms, char*, int32_t);
int32_t opdk_rooms_rotate_host(opdk_rooms);
int32_t opdk_rooms_self_id(opdk_rooms, int32_t*);
int32_t opdk_rooms_send_to(opdk_rooms, int32_t, const char*, const char*);
int32_t opdk_rooms_set_host_role(opdk_rooms, int32_t);
int32_t opdk_rooms_set_local_player(opdk_rooms, const char*);
int32_t opdk_rooms_set_port_override(opdk_rooms, int32_t);
int32_t opdk_rooms_use_servers(const char*);
int32_t opdk_save_delete(opdk_engine, const char*);
int32_t opdk_save_exists(opdk_engine, const char*);
int32_t opdk_save_read(opdk_engine, const char*, char*, int32_t);
int32_t opdk_save_write(opdk_engine, const char*, const char*);
int32_t opdk_scatter_bend(opdk_scatter, const char*);
int32_t opdk_scatter_get_count(opdk_scatter, int32_t*);
int32_t opdk_scatter_set(opdk_scatter, const char*);
int32_t opdk_scatter_set_key_value(opdk_scatter, const char*, const char*);
int32_t opdk_scatter_set_points(opdk_scatter, const uint8_t*, int32_t);
int32_t opdk_scene_add_box(opdk_scene, double, double, double, double, double, double, int32_t, int32_t*);
int32_t opdk_scene_add_box_material(opdk_scene, double, double, double, double, double, double, opdk_material, int32_t*);
int32_t opdk_scene_add_light(opdk_scene, double, double, double, double, double, double, double);
int32_t opdk_scene_add_light_ranged(opdk_scene, double, double, double, double, double, double, double, double);
int32_t opdk_scene_add_plane(opdk_scene, double, double, double, double, double, double, int32_t, int32_t*);
int32_t opdk_scene_add_plane_material(opdk_scene, double, double, double, double, double, double, opdk_material, int32_t*);
int32_t opdk_scene_add_sdf(opdk_scene, const char*, double, double, double, double, double, double, int32_t, int32_t*);
int32_t opdk_scene_add_sdf_material(opdk_scene, const char*, double, double, double, double, double, double, opdk_material, int32_t*);
int32_t opdk_scene_add_sdf_shape(opdk_scene, opdk_shape, double, double, double, double, double, double, int32_t, int32_t*);
int32_t opdk_scene_add_sdf_shape_material(opdk_scene, opdk_shape, double, double, double, double, double, double, opdk_material, int32_t*);
int32_t opdk_scene_add_sphere(opdk_scene, double, double, double, double, int32_t, int32_t*);
int32_t opdk_scene_add_sphere_material(opdk_scene, double, double, double, double, opdk_material, int32_t*);
int32_t opdk_scene_add_torus(opdk_scene, double, double, double, double, double, int32_t, int32_t, int32_t*);
int32_t opdk_scene_add_torus_material(opdk_scene, double, double, double, double, double, int32_t, opdk_material, int32_t*);
int32_t opdk_scene_apply_outline(opdk_scene, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_scene_bake(opdk_scene, const char*, opdk_bake_job*);
int32_t opdk_scene_begin_image_cover(opdk_scene);
int32_t opdk_scene_camera_cut(opdk_scene);
int32_t opdk_scene_clear(opdk_scene, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_scene_clear_depth(opdk_scene);
int32_t opdk_scene_clear_lights(opdk_scene);
int32_t opdk_scene_clear_objects(opdk_scene);
int32_t opdk_scene_clear_primitives(opdk_scene);
int32_t opdk_scene_clear_raytrace_model(opdk_scene);
int32_t opdk_scene_clear_render_caches(opdk_scene);
int32_t opdk_scene_clear_transparent(opdk_scene);
int32_t opdk_scene_collect_in_background(opdk_scene);
int32_t opdk_scene_create(opdk_engine, int32_t, int32_t, opdk_scene*);
int32_t opdk_scene_create_decal(opdk_scene, const char*, opdk_decal*);
int32_t opdk_scene_create_emitter(opdk_scene, const char*, opdk_emitter*);
int32_t opdk_scene_create_fog_volume(opdk_scene, const char*, opdk_fog*);
int32_t opdk_scene_create_impostor(opdk_scene, const char*, const char*, opdk_impostor*);
int32_t opdk_scene_create_light(opdk_scene, const char*, opdk_light*);
int32_t opdk_scene_create_material(opdk_scene, const char*, opdk_material*);
int32_t opdk_scene_create_mesh(opdk_scene, const char*, opdk_mesh*);
int32_t opdk_scene_create_scatter(opdk_scene, const char*, opdk_scatter*);
int32_t opdk_scene_create_shape(opdk_scene, const char*, opdk_shape*);
int32_t opdk_scene_create_target(opdk_scene, const char*, const char*, opdk_target*);
int32_t opdk_scene_create_terrain(opdk_scene, const char*, int32_t*);
int32_t opdk_scene_delete_object(opdk_scene, int32_t);
int32_t opdk_scene_draw(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_draw_at_anchor(opdk_scene, int32_t, int32_t, const char*);
int32_t opdk_scene_draw_line(opdk_scene, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_scene_draw_scaled(opdk_scene, int32_t, int32_t, double, double, double, double, double, double, const char*);
int32_t opdk_scene_enable_post_pass(opdk_scene, const char*, int32_t);
int32_t opdk_scene_fill_rect(opdk_scene, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_scene_get_camera_forward(opdk_scene, double values[3]);
int32_t opdk_scene_get_camera_fov(opdk_scene, double*);
int32_t opdk_scene_get_camera_near(opdk_scene, double*);
int32_t opdk_scene_get_camera_pitch(opdk_scene, double*);
int32_t opdk_scene_get_camera_position(opdk_scene, double values[3]);
int32_t opdk_scene_get_camera_right(opdk_scene, double values[3]);
int32_t opdk_scene_get_camera_up(opdk_scene, double values[3]);
int32_t opdk_scene_get_camera_yaw(opdk_scene, double*);
int32_t opdk_scene_get_frame_stats(opdk_scene, int32_t values[6]);
int32_t opdk_scene_get_gpu_timings(opdk_scene, char*, int32_t);
int32_t opdk_scene_get_height(opdk_scene, int32_t*);
int32_t opdk_scene_get_is_disposed(opdk_scene);
int32_t opdk_scene_get_memory_report(opdk_scene, char*, int32_t);
int32_t opdk_scene_get_memory_stats(opdk_scene, int32_t*, int64_t*, int32_t*, int32_t*, int32_t*, int32_t*);
int32_t opdk_scene_get_mode(opdk_scene, char*, int32_t);
int32_t opdk_scene_get_object_bytes(opdk_scene, int32_t, double*);
int32_t opdk_scene_get_pointer(opdk_scene, uint32_t*);
int32_t opdk_scene_get_profile(opdk_scene, double values[6]);
int32_t opdk_scene_get_raytrace_counters(opdk_scene, char*, int32_t);
int32_t opdk_scene_get_raytracer_status(opdk_scene, char*, int32_t);
int32_t opdk_scene_get_reflection_gpu(opdk_scene);
int32_t opdk_scene_get_render_counters(opdk_scene, char*, int32_t);
int32_t opdk_scene_get_render_scale(opdk_scene, double*);
int32_t opdk_scene_get_render_size(opdk_scene, int32_t values[2]);
int32_t opdk_scene_get_renderer_stats(opdk_scene, char*, int32_t);
int32_t opdk_scene_get_residency_report(opdk_scene, int32_t, char*, int32_t);
int32_t opdk_scene_get_sample_count(opdk_scene, int32_t*);
int32_t opdk_scene_get_shader_error(opdk_scene, char*, int32_t);
int32_t opdk_scene_get_texture_report(opdk_scene, int32_t, char*, int32_t);
int32_t opdk_scene_get_width(opdk_scene, int32_t*);
int32_t opdk_scene_grass_add(opdk_scene, double, double, double, double, double, double);
int32_t opdk_scene_grass_clear(opdk_scene);
int32_t opdk_scene_grass_count(opdk_scene, int32_t*);
int32_t opdk_scene_grass_fade(opdk_scene, double, double);
int32_t opdk_scene_grass_remove_rect(opdk_scene, double, double, double, double);
int32_t opdk_scene_grass_sprite(opdk_scene, int32_t);
int32_t opdk_scene_grass_tile_cell(opdk_scene, int32_t, double, double);
int32_t opdk_scene_grass_tile_enable(opdk_scene, int32_t);
int32_t opdk_scene_grass_tile_focus(opdk_scene, double, double);
int32_t opdk_scene_grass_tile_heights(opdk_scene, opdk_heightfield, double, double, double);
int32_t opdk_scene_grass_tile_maps(opdk_scene, int32_t, double, double, int32_t, double, int32_t, int32_t, double, int32_t);
int32_t opdk_scene_grass_tile_mask_sprite(opdk_scene, int32_t);
int32_t opdk_scene_grass_tile_owner(opdk_scene, int32_t);
int32_t opdk_scene_grass_tile_param(opdk_scene, const char*, double, double, double, double);
int32_t opdk_scene_grass_tile_stats(opdk_scene, int32_t values[2]);
int32_t opdk_scene_load_bake(opdk_scene, const char*, opdk_bake*);
int32_t opdk_scene_load_material(opdk_scene, const char*, opdk_material*);
int32_t opdk_scene_load_shader_file(opdk_scene, const char*, char*, int32_t);
int32_t opdk_scene_load_sprite(opdk_scene, int32_t, const char*, int32_t);
int32_t opdk_scene_load_texture(opdk_scene, int32_t, const char*);
int32_t opdk_scene_load_texture_options(opdk_scene, int32_t, const char*, const char*);
int32_t opdk_scene_make_crystal(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_make_soft_circle(opdk_scene, int32_t, int32_t, double);
int32_t opdk_scene_mat_set_albedo(opdk_scene, int32_t, double, double, double);
int32_t opdk_scene_mat_set_emission(opdk_scene, int32_t, double, double, double, double);
int32_t opdk_scene_mat_set_ior(opdk_scene, int32_t, double);
int32_t opdk_scene_mat_set_normal_map(opdk_scene, int32_t, const char*);
int32_t opdk_scene_mat_set_normal_map_texture(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_mat_set_roughness(opdk_scene, int32_t, double);
int32_t opdk_scene_mat_set_texture(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_mat_set_type(opdk_scene, int32_t, const char*);
int32_t opdk_scene_measure_residency(opdk_scene, int32_t);
int32_t opdk_scene_move_post_pass(opdk_scene, const char*, int32_t);
int32_t opdk_scene_needs_texture_reload(opdk_scene);
int32_t opdk_scene_new_material(opdk_scene, int32_t*);
int32_t opdk_scene_new_object(opdk_scene, int32_t*);
int32_t opdk_scene_new_particle_system(opdk_scene, int32_t*);
int32_t opdk_scene_obj_add_quad_flat(opdk_scene, int32_t, double, double, double, double, double, double, double, double, double, double, double, double);
int32_t opdk_scene_obj_add_quad_tex(opdk_scene, int32_t, double, double, double, double, double, double, double, double, double, double, double, double, int32_t, double, double, double);
int32_t opdk_scene_obj_add_sprite(opdk_scene, int32_t, double, double, double, double, double, int32_t, int32_t, int32_t);
int32_t opdk_scene_obj_add_sprite_quad(opdk_scene, int32_t, double, double, double, double, double, double, double, double, double, double, double, double, int32_t, int32_t);
int32_t opdk_scene_obj_add_tri_tex(opdk_scene, int32_t, double, double, double, double, double, double, double, double, double, double, double, double, double, double, double, int32_t, double);
int32_t opdk_scene_obj_begin(opdk_scene, int32_t);
int32_t opdk_scene_obj_clear_transform(opdk_scene, int32_t);
int32_t opdk_scene_obj_set_after_opaque(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_obj_set_after_post(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_obj_set_bounds(opdk_scene, int32_t, double, double, double, double, double, double);
int32_t opdk_scene_obj_set_cast_shadow(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_obj_set_color(opdk_scene, int32_t, double, double, double);
int32_t opdk_scene_obj_set_depth_bias(opdk_scene, int32_t, double);
int32_t opdk_scene_obj_set_emissive(opdk_scene, int32_t, double, double, double);
int32_t opdk_scene_obj_set_fresnel(opdk_scene, int32_t, double);
int32_t opdk_scene_obj_set_layers(opdk_scene, int32_t, double);
int32_t opdk_scene_obj_set_lit(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_obj_set_lods(opdk_scene, int32_t, const char*);
int32_t opdk_scene_obj_set_material(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_obj_set_material_material(opdk_scene, int32_t, opdk_material);
int32_t opdk_scene_obj_set_material_material_part(opdk_scene, int32_t, opdk_material, int32_t);
int32_t opdk_scene_obj_set_material_part(opdk_scene, int32_t, int32_t, int32_t);
int32_t opdk_scene_obj_set_mesh(opdk_scene, int32_t, opdk_mesh);
int32_t opdk_scene_obj_set_normal(opdk_scene, int32_t, double, double, double);
int32_t opdk_scene_obj_set_overlay(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_obj_set_param(opdk_scene, int32_t, const char*, const char*, const char*, const char*, const char*);
int32_t opdk_scene_obj_set_parent(opdk_scene, int32_t, const char*);
int32_t opdk_scene_obj_set_pass(opdk_scene, int32_t, int32_t, double, double, double, int32_t);
int32_t opdk_scene_obj_set_post_mask(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_obj_set_screen_tex(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_obj_set_screen_tex_ripple(opdk_scene, int32_t, double, double, double);
int32_t opdk_scene_obj_set_sprite_light(opdk_scene, int32_t, double);
int32_t opdk_scene_obj_set_sprite_sway(opdk_scene, int32_t, double, double);
int32_t opdk_scene_obj_set_style_tag(opdk_scene, int32_t, int32_t, double);
int32_t opdk_scene_obj_set_surface_shader(opdk_scene, int32_t, const char*);
int32_t opdk_scene_obj_set_surface_shader_options(opdk_scene, int32_t, const char*, const char*);
int32_t opdk_scene_obj_set_surface_texture2(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_obj_set_terrain_maps(opdk_scene, int32_t, int32_t, int32_t, double);
int32_t opdk_scene_obj_set_terrain_splat(opdk_scene, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, double, double, double);
int32_t opdk_scene_obj_set_tint(opdk_scene, int32_t, double, double, double);
int32_t opdk_scene_obj_set_transform(opdk_scene, int32_t, const char*);
int32_t opdk_scene_obj_set_transform16(opdk_scene, int32_t, double, double, double, double, double, double, double, double, double, double, double, double, double, double, double, double);
int32_t opdk_scene_obj_set_uv_scroll(opdk_scene, int32_t, double, double);
int32_t opdk_scene_obj_set_uv_warp(opdk_scene, int32_t, double, double);
int32_t opdk_scene_obj_set_visible(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_obj_set_water_colors(opdk_scene, int32_t, double, double, double);
int32_t opdk_scene_obj_set_xray(opdk_scene, int32_t, double);
int32_t opdk_scene_obj_stamp_triangles(opdk_scene, int32_t, int32_t, double, double, double, double, double, double, double, double, double);
int32_t opdk_scene_pack_cold_images(opdk_scene);
int32_t opdk_scene_probe_texture_memory(opdk_scene, char*, int32_t);
int32_t opdk_scene_project(opdk_scene, double, double, double, double*, double*, int32_t*);
int32_t opdk_scene_ps_burst(opdk_scene, int32_t, double, double, double, int32_t, double, double, double, double, double, double, double, double, double, double, double, double, double, double, double, double, int32_t);
int32_t opdk_scene_ps_clear(opdk_scene, int32_t);
int32_t opdk_scene_ps_count(opdk_scene, int32_t, int32_t*);
int32_t opdk_scene_ps_emit(opdk_scene, int32_t, double, double, double, double, double, double, double, double, double, double, double, double, double, double, double, int32_t);
int32_t opdk_scene_ps_set_cap(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_ps_set_gain(opdk_scene, int32_t, double);
int32_t opdk_scene_ps_set_next_curves(opdk_scene, int32_t, int32_t, int32_t);
int32_t opdk_scene_ps_set_next_rotation(opdk_scene, int32_t, double, double);
int32_t opdk_scene_ps_set_sprite(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_ps_update(opdk_scene, int32_t, double);
int32_t opdk_scene_purge_model_textures(opdk_scene);
int32_t opdk_scene_refresh_environment(opdk_scene);
int32_t opdk_scene_register_sprite_from_texture(opdk_scene, int32_t, opdk_picture);
int32_t opdk_scene_register_texture(opdk_scene, int32_t, const char*, int32_t, int32_t);
int32_t opdk_scene_register_texture_from_image(opdk_scene, int32_t, opdk_picture);
int32_t opdk_scene_register_texture_tinted(opdk_scene, int32_t, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_scene_reload_material(opdk_scene, opdk_material);
int32_t opdk_scene_remove_post_pass(opdk_scene, const char*);
int32_t opdk_scene_render(opdk_scene);
int32_t opdk_scene_render_view(opdk_scene, int32_t, double, double, double, double, double, double, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_scene_render_view_ex(opdk_scene, int32_t, double, double, double, double, double, double, double, double, double, double, int32_t, double, double, double, double, double, double, double, double, double, double, int32_t, int32_t, int32_t);
int32_t opdk_scene_render_view_reflect(opdk_scene, int32_t, double, double, double, double, double, double, int32_t, int32_t, int32_t);
int32_t opdk_scene_set_ambient(opdk_scene, double, double, double);
int32_t opdk_scene_set_ambient_occlusion(opdk_scene, const char*);
int32_t opdk_scene_set_antialias(opdk_scene, const char*, double, char*, int32_t);
int32_t opdk_scene_set_bind_props(opdk_scene, int32_t);
int32_t opdk_scene_set_black_sky(opdk_scene, int32_t);
int32_t opdk_scene_set_camera_angles(opdk_scene, double, double);
int32_t opdk_scene_set_camera_far(opdk_scene, double);
int32_t opdk_scene_set_camera_fov(opdk_scene, double);
int32_t opdk_scene_set_camera_layers(opdk_scene, double);
int32_t opdk_scene_set_camera_near(opdk_scene, double);
int32_t opdk_scene_set_camera_ortho(opdk_scene, double);
int32_t opdk_scene_set_camera_position(opdk_scene, double, double, double);
int32_t opdk_scene_set_camera_roll(opdk_scene, double);
int32_t opdk_scene_set_color(opdk_scene, float, float, float);
int32_t opdk_scene_set_color_grade(opdk_scene, double, double, double, double);
int32_t opdk_scene_set_contact_shadows(opdk_scene, const char*);
int32_t opdk_scene_set_diorama(opdk_scene, int32_t, double, double, double, double);
int32_t opdk_scene_set_distance_blur(opdk_scene, int32_t, double, double);
int32_t opdk_scene_set_dry_terrain(opdk_scene, int32_t);
int32_t opdk_scene_set_environment(opdk_scene, const char*);
int32_t opdk_scene_set_exposure(opdk_scene, const char*);
int32_t opdk_scene_set_fog(opdk_scene, int32_t, double, double, double, double, double);
int32_t opdk_scene_set_fog_sky(opdk_scene, int32_t, double, double, double, double);
int32_t opdk_scene_set_gpu_only_pixels(opdk_scene, int32_t);
int32_t opdk_scene_set_gpu_timers(opdk_scene, int32_t);
int32_t opdk_scene_set_grass_bounds(opdk_scene, int32_t);
int32_t opdk_scene_set_grass_cells(opdk_scene, opdk_splatmap);
int32_t opdk_scene_set_grass_light(opdk_scene, int32_t);
int32_t opdk_scene_set_grass_trim(opdk_scene, int32_t);
int32_t opdk_scene_set_ground_sprite_light(opdk_scene, double, double, double);
int32_t opdk_scene_set_ground_style(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_set_height_fog(opdk_scene, const char*);
int32_t opdk_scene_set_image_streaming(opdk_scene, int32_t, int32_t, int32_t);
int32_t opdk_scene_set_indexed_props(opdk_scene, int32_t);
int32_t opdk_scene_set_instance_props(opdk_scene, int32_t);
int32_t opdk_scene_set_lamp_shadows(opdk_scene, const char*);
int32_t opdk_scene_set_light_color(opdk_scene, int32_t, double, double, double, double);
int32_t opdk_scene_set_light_grid(opdk_scene, int32_t);
int32_t opdk_scene_set_lighting(opdk_scene, int32_t);
int32_t opdk_scene_set_linear_light(opdk_scene, int32_t);
int32_t opdk_scene_set_local_light_cells(opdk_scene, int32_t);
int32_t opdk_scene_set_matrices(opdk_scene, const int32_t*, const float*, int32_t);
int32_t opdk_scene_set_memory_group(opdk_scene, const char*, const char*);
int32_t opdk_scene_set_memory_options(opdk_scene, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_scene_set_merge_quads(opdk_scene, int32_t);
int32_t opdk_scene_set_mode(opdk_scene, const char*);
int32_t opdk_scene_set_motion_blur(opdk_scene, const char*);
int32_t opdk_scene_set_opacity(opdk_scene, float);
int32_t opdk_scene_set_outdoor_images(opdk_scene, int32_t);
int32_t opdk_scene_set_outline(opdk_scene, int32_t, int32_t, int32_t, double);
int32_t opdk_scene_set_pass_texture(opdk_scene, const char*, const char*, int32_t);
int32_t opdk_scene_set_pass_uniform(opdk_scene, const char*, const char*, double, double, double, double);
int32_t opdk_scene_set_post_pass(opdk_scene, const char*, const char*);
int32_t opdk_scene_set_post_pass_5(opdk_scene, const char*, const char*, double, const char*, const char*);
int32_t opdk_scene_set_post_shader(opdk_scene, const char*);
int32_t opdk_scene_set_post_uniform(opdk_scene, int32_t, double, double, double, double);
int32_t opdk_scene_set_profile(opdk_scene, int32_t);
int32_t opdk_scene_set_profile_sync(opdk_scene, int32_t);
int32_t opdk_scene_set_prop_bounds(opdk_scene, int32_t);
int32_t opdk_scene_set_ray_effect(opdk_scene, const char*, const char*);
int32_t opdk_scene_set_raytrace_setting(opdk_scene, const char*, const char*);
int32_t opdk_scene_set_reflection_gpu(opdk_scene, int32_t);
int32_t opdk_scene_set_reflection_scale(opdk_scene, int32_t);
int32_t opdk_scene_set_reflection_window(opdk_scene, double, double, double, double);
int32_t opdk_scene_set_render_distance(opdk_scene, double);
int32_t opdk_scene_set_render_scale(opdk_scene, double, const char*, double);
int32_t opdk_scene_set_residency_options(opdk_scene, int32_t, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_scene_set_room_shader(opdk_scene, int32_t);
int32_t opdk_scene_set_room_solids(opdk_scene, int32_t);
int32_t opdk_scene_set_scale(opdk_scene, float, float);
int32_t opdk_scene_set_screen_reflections(opdk_scene, const char*);
int32_t opdk_scene_set_shadow_area(opdk_scene, double);
int32_t opdk_scene_set_shadow_cascades(opdk_scene, const char*);
int32_t opdk_scene_set_shadow_filter(opdk_scene, double, double);
int32_t opdk_scene_set_shadow_focus(opdk_scene, double, double, double);
int32_t opdk_scene_set_shadows(opdk_scene, int32_t);
int32_t opdk_scene_set_sky(opdk_scene, double, double, double, double, double, double, double);
int32_t opdk_scene_set_sky_colors(opdk_scene, double, double, double, double, double, double);
int32_t opdk_scene_set_sky_shader(opdk_scene, const char*);
int32_t opdk_scene_set_sky_shader_options(opdk_scene, const char*, const char*);
int32_t opdk_scene_set_sky_uniform(opdk_scene, int32_t, double, double, double, double);
int32_t opdk_scene_set_sprite_filter(opdk_scene, int32_t, const char*);
int32_t opdk_scene_set_sprite_near_fade(opdk_scene, double);
int32_t opdk_scene_set_sprite_normal_map(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_set_sprite_rgba(opdk_scene, int32_t, const char*, int32_t, int32_t);
int32_t opdk_scene_set_style_hook(opdk_scene, const char*, const char*, const char*, int32_t);
int32_t opdk_scene_set_style_texture(opdk_scene, const char*, int32_t);
int32_t opdk_scene_set_style_uniform(opdk_scene, const char*, double, double, double, double);
int32_t opdk_scene_set_sun(opdk_scene, double, double, double, double, double, double);
int32_t opdk_scene_set_sun_mode(opdk_scene, const char*, double);
int32_t opdk_scene_set_surface_bounds(opdk_scene, int32_t);
int32_t opdk_scene_set_surface_uniform(opdk_scene, int32_t, double, double, double, double);
int32_t opdk_scene_set_terrain(opdk_scene, int32_t, const char*);
int32_t opdk_scene_set_terrain_cells(opdk_scene, int32_t);
int32_t opdk_scene_set_terrain_param(opdk_scene, const char*, double, double, double, double);
int32_t opdk_scene_set_texture_arrays(opdk_scene, int32_t);
int32_t opdk_scene_set_texture_cache(opdk_scene, const char*);
int32_t opdk_scene_set_texture_filter(opdk_scene, int32_t, const char*);
int32_t opdk_scene_set_texture_memory(opdk_scene, const char*);
int32_t opdk_scene_set_texture_normal_map(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_set_threads(opdk_scene, int32_t);
int32_t opdk_scene_set_time(opdk_scene, double);
int32_t opdk_scene_set_tone_map(opdk_scene, const char*);
int32_t opdk_scene_set_tone_map_options(opdk_scene, const char*);
int32_t opdk_scene_set_tone_uniform(opdk_scene, int32_t, double, double, double, double);
int32_t opdk_scene_set_transforms(opdk_scene, const char*, const uint8_t*, int32_t);
int32_t opdk_scene_set_travel_streaming(opdk_scene, int32_t, int32_t);
int32_t opdk_scene_set_upload_options(opdk_scene, int32_t, int32_t, int32_t);
int32_t opdk_scene_set_upload_options_bound_packed_images(opdk_scene, int32_t, int32_t, int32_t, int32_t);
int32_t opdk_scene_set_vegetation_style(opdk_scene, int32_t, int32_t, double, double, int32_t);
int32_t opdk_scene_set_volumetric_fog(opdk_scene, const char*);
int32_t opdk_scene_set_wetness(opdk_scene, double);
int32_t opdk_scene_set_world_timings(opdk_scene, int32_t);
int32_t opdk_scene_set_xray_before_grass(opdk_scene, int32_t);
int32_t opdk_scene_share_canvas_as(opdk_scene, const char*);
int32_t opdk_scene_sky_shader_active(opdk_scene);
int32_t opdk_scene_stream_outdoor_images(opdk_scene);
int32_t opdk_scene_terrain_height(opdk_scene, int32_t, double, double, double*);
int32_t opdk_scene_travel_images_ready(opdk_scene);
int32_t opdk_scene_trim_memory(opdk_scene, double, double*);
int32_t opdk_scene_trim_memory_compacting(opdk_scene, double*);
int32_t opdk_scene_unregister_sprite(opdk_scene, int32_t);
int32_t opdk_scene_unregister_texture(opdk_scene, int32_t);
int32_t opdk_scene_update_emitters(opdk_scene, double);
int32_t opdk_scene_upload(opdk_scene);
int32_t opdk_scene_warm(opdk_scene, int32_t*);
int32_t opdk_scene_warm_items(opdk_scene, const char*, int32_t*);
int32_t opdk_scene_warm_progress(opdk_scene, double*);
int32_t opdk_scene_warm_room_programs(opdk_scene, int32_t, const char*, const char*, const char*);
int32_t opdk_scene_warm_scene_sprites(opdk_scene);
int32_t opdk_scene_warm_surface(opdk_scene, int32_t);
int32_t opdk_scene_world_to_screen(opdk_scene, double, double, double, double values[3]);
int32_t opdk_set_background(opdk_engine, uint32_t);
int32_t opdk_set_clipboard(opdk_engine, const char*);
int32_t opdk_set_frame_limit(opdk_engine, int32_t);
int32_t opdk_set_language(opdk_engine, const char*);
int32_t opdk_set_quality(opdk_engine, const char*);
int32_t opdk_set_setting_number(opdk_engine, const char*, double);
int32_t opdk_set_setting_text(opdk_engine, const char*, const char*);
int32_t opdk_set_speed(opdk_engine, float);
int32_t opdk_set_title(opdk_engine, const char*);
int32_t opdk_set_volume(opdk_engine, const char*, double);
int32_t opdk_set_vsync(opdk_engine, int32_t);
int32_t opdk_set_window(opdk_engine, int32_t);
int32_t opdk_setting_number(opdk_engine, const char*, double, double*);
int32_t opdk_setting_text(opdk_engine, const char*, const char*, char*, int32_t);
int32_t opdk_settings_save(opdk_engine);
int32_t opdk_shape_get_disposed(opdk_shape);
int32_t opdk_shape_get_error(opdk_shape, char*, int32_t);
int32_t opdk_slider_get_maximum(opdk_slider, double*);
int32_t opdk_slider_get_minimum(opdk_slider, double*);
int32_t opdk_slider_get_step(opdk_slider, double*);
int32_t opdk_slider_get_unit(opdk_slider, char*, int32_t);
int32_t opdk_slider_get_value(opdk_slider, double*);
int32_t opdk_slider_set_maximum(opdk_slider, double);
int32_t opdk_slider_set_minimum(opdk_slider, double);
int32_t opdk_slider_set_step(opdk_slider, double);
int32_t opdk_slider_set_unit(opdk_slider, const char*);
int32_t opdk_slider_set_value(opdk_slider, double);
int32_t opdk_sound_get_duration_ms(opdk_sound, double*);
int32_t opdk_sound_get_is_playing(opdk_sound);
int32_t opdk_sound_get_loaded(opdk_sound);
int32_t opdk_sound_get_loop(opdk_sound);
int32_t opdk_sound_get_pan(opdk_sound, float*);
int32_t opdk_sound_get_path(opdk_sound, char*, int32_t);
int32_t opdk_sound_get_speed(opdk_sound, double*);
int32_t opdk_sound_get_timestamp_ms(opdk_sound, double*);
int32_t opdk_sound_get_volume_percent(opdk_sound, double*);
int32_t opdk_sound_is_finished(opdk_sound);
int32_t opdk_sound_load(opdk_engine, const char*, const char*, opdk_sound*);
int32_t opdk_sound_pause(opdk_sound);
int32_t opdk_sound_play(opdk_sound);
int32_t opdk_sound_reset(opdk_sound);
int32_t opdk_sound_resume(opdk_sound);
int32_t opdk_sound_set_loop(opdk_sound, int32_t);
int32_t opdk_sound_set_pan(opdk_sound, float);
int32_t opdk_sound_set_speed(opdk_sound, double);
int32_t opdk_sound_set_timestamp(opdk_sound, double);
int32_t opdk_sound_set_timestamp_ms(opdk_sound, double);
int32_t opdk_sound_set_volume(opdk_sound, double);
int32_t opdk_sound_set_volume_percent(opdk_sound, double);
int32_t opdk_sound_start(opdk_sound);
int32_t opdk_sound_stop(opdk_sound);
int32_t opdk_sphere_collider_get_r(opdk_sphere_collider, double*);
int32_t opdk_sphere_collider_set_r(opdk_sphere_collider, double);
int32_t opdk_sphere_collider_set_radius(opdk_sphere_collider, double);
int32_t opdk_splatmap_at(opdk_splatmap, int32_t, int32_t, int32_t*);
int32_t opdk_splatmap_h(opdk_splatmap, int32_t*);
int32_t opdk_splatmap_register_sprite(opdk_splatmap, opdk_scene, int32_t);
int32_t opdk_splatmap_release(opdk_splatmap);
int32_t opdk_splatmap_w(opdk_splatmap, int32_t*);
int32_t opdk_splatmap_weight(opdk_splatmap, int32_t, double, double, double*);
int32_t opdk_target_get_name(opdk_target, char*, int32_t);
int32_t opdk_target_get_texture(opdk_target, int32_t*);
int32_t opdk_text(opdk_engine, const char*, char*, int32_t);
int32_t opdk_text_count(opdk_engine, const char*);
int32_t opdk_text_exists(opdk_engine, const char*);
int32_t opdk_textbox_get_hint(opdk_textbox, char*, int32_t);
int32_t opdk_textbox_get_max_length(opdk_textbox, int32_t*);
int32_t opdk_textbox_get_secret(opdk_textbox);
int32_t opdk_textbox_get_writing(opdk_textbox);
int32_t opdk_textbox_set_hint(opdk_textbox, const char*);
int32_t opdk_textbox_set_max_length(opdk_textbox, int32_t);
int32_t opdk_textbox_set_secret(opdk_textbox, int32_t);
int32_t opdk_time(opdk_engine, double*);
int32_t opdk_toggle_get_on(opdk_toggle);
int32_t opdk_toggle_set_on(opdk_toggle, int32_t);
int32_t opdk_typed(opdk_engine, char*, int32_t);
int32_t opdk_ui_create(opdk_engine, opdk_ui*);
int32_t opdk_ui_draw(opdk_ui);
int32_t opdk_ui_get_busy(opdk_ui);
int32_t opdk_ui_get_cancelled(opdk_ui);
int32_t opdk_ui_get_enabled(opdk_ui);
int32_t opdk_ui_get_focused(opdk_ui, opdk_element*);
int32_t opdk_ui_get_root(opdk_ui, opdk_panel*);
int32_t opdk_ui_get_style(opdk_ui, const char*, char*, int32_t);
int32_t opdk_ui_get_writing(opdk_ui);
int32_t opdk_ui_load_style(opdk_ui, const char*);
int32_t opdk_ui_set_enabled(opdk_ui, int32_t);
int32_t opdk_ui_set_style(opdk_ui, const char*, const char*);
int32_t opdk_ui_update(opdk_ui);
int32_t opdk_ui_window(opdk_ui, const char*, float, float, opdk_panel*);
int32_t opdk_vehicle_add_velocity(opdk_vehicle, double, double, double);
int32_t opdk_vehicle_add_wheel(opdk_vehicle, double, double, double, double, int32_t, int32_t, opdk_wheel*);
int32_t opdk_vehicle_get_all_grounded(opdk_vehicle);
int32_t opdk_vehicle_get_body(opdk_vehicle, opdk_body*);
int32_t opdk_vehicle_get_impulse_x(opdk_vehicle, double*);
int32_t opdk_vehicle_get_impulse_z(opdk_vehicle, double*);
int32_t opdk_vehicle_get_max_tilt(opdk_vehicle, double*);
int32_t opdk_vehicle_get_pitch(opdk_vehicle, double*);
int32_t opdk_vehicle_get_roll(opdk_vehicle, double*);
int32_t opdk_vehicle_get_tilt_ease(opdk_vehicle, double*);
int32_t opdk_vehicle_get_vx(opdk_vehicle, double*);
int32_t opdk_vehicle_get_vy(opdk_vehicle, double*);
int32_t opdk_vehicle_get_vz(opdk_vehicle, double*);
int32_t opdk_vehicle_get_wheel(opdk_vehicle, int32_t, opdk_wheel*);
int32_t opdk_vehicle_get_x(opdk_vehicle, double*);
int32_t opdk_vehicle_get_y(opdk_vehicle, double*);
int32_t opdk_vehicle_get_yaw(opdk_vehicle, double*);
int32_t opdk_vehicle_get_z(opdk_vehicle, double*);
int32_t opdk_vehicle_hit_wall(opdk_vehicle);
int32_t opdk_vehicle_is_on_floor(opdk_vehicle);
int32_t opdk_vehicle_set_all_grounded(opdk_vehicle, int32_t);
int32_t opdk_vehicle_set_body(opdk_vehicle, opdk_body);
int32_t opdk_vehicle_set_capsule(opdk_vehicle, double);
int32_t opdk_vehicle_set_enabled(opdk_vehicle, int32_t);
int32_t opdk_vehicle_set_forward(opdk_vehicle, double, double);
int32_t opdk_vehicle_set_gravity_enabled(opdk_vehicle, int32_t);
int32_t opdk_vehicle_set_max_tilt(opdk_vehicle, double);
int32_t opdk_vehicle_set_pitch(opdk_vehicle, double);
int32_t opdk_vehicle_set_pos(opdk_vehicle, double, double, double);
int32_t opdk_vehicle_set_radius(opdk_vehicle, double);
int32_t opdk_vehicle_set_roll(opdk_vehicle, double);
int32_t opdk_vehicle_set_tilt_ease(opdk_vehicle, double);
int32_t opdk_vehicle_set_velocity(opdk_vehicle, double, double, double);
int32_t opdk_vehicle_set_yaw(opdk_vehicle, double);
int32_t opdk_vehicle_update_wheels(opdk_vehicle, double, double);
int32_t opdk_vehicle_wheel_count(opdk_vehicle, int32_t*);
const char* opdk_version(void);
int32_t opdk_video_ended(opdk_video);
int32_t opdk_video_open(opdk_engine, const char*, int32_t, opdk_video*);
int32_t opdk_video_pause(opdk_video);
int32_t opdk_video_picture(opdk_video, opdk_picture*);
int32_t opdk_video_play(opdk_video);
int32_t opdk_video_set(opdk_video, double, double);
int32_t opdk_video_set_time(opdk_video, double);
int32_t opdk_video_time(opdk_video, double*, double*);
int32_t opdk_view(opdk_engine, float, float, float, float);
int32_t opdk_wheel_get_compression(opdk_wheel, double*);
int32_t opdk_wheel_get_contact_y(opdk_wheel, double*);
int32_t opdk_wheel_get_grounded(opdk_wheel);
int32_t opdk_wheel_get_lx(opdk_wheel, double*);
int32_t opdk_wheel_get_lz(opdk_wheel, double*);
int32_t opdk_wheel_get_powered(opdk_wheel);
int32_t opdk_wheel_get_radius(opdk_wheel, double*);
int32_t opdk_wheel_get_rest(opdk_wheel, double*);
int32_t opdk_wheel_get_spin(opdk_wheel, double*);
int32_t opdk_wheel_get_steered(opdk_wheel);
int32_t opdk_wheel_is_grounded(opdk_wheel);
int32_t opdk_wheel_set_compression(opdk_wheel, double);
int32_t opdk_wheel_set_contact_y(opdk_wheel, double);
int32_t opdk_wheel_set_grounded(opdk_wheel, int32_t);
int32_t opdk_wheel_set_lx(opdk_wheel, double);
int32_t opdk_wheel_set_lz(opdk_wheel, double);
int32_t opdk_wheel_set_powered(opdk_wheel, int32_t);
int32_t opdk_wheel_set_radius(opdk_wheel, double);
int32_t opdk_wheel_set_rest(opdk_wheel, double);
int32_t opdk_wheel_set_spin(opdk_wheel, double);
int32_t opdk_wheel_set_steered(opdk_wheel, int32_t);
int32_t opdk_world_add_mesh(opdk_world, opdk_mesh_collider);
int32_t opdk_world_add_quad(opdk_world, double, double, double, double, double, double, double, double, double, double, double, double);
int32_t opdk_world_add_tri(opdk_world, double, double, double, double, double, double, double, double, double);
int32_t opdk_world_begin_group(opdk_world, int32_t);
int32_t opdk_world_begin_static(opdk_world);
int32_t opdk_world_clear_static(opdk_world);
int32_t opdk_world_end_static(opdk_world);
int32_t opdk_world_fit_static_triangles(opdk_world);
int32_t opdk_world_get_floor_max_y(opdk_world, double*);
int32_t opdk_world_get_gx(opdk_world, double*);
int32_t opdk_world_get_gy(opdk_world, double*);
int32_t opdk_world_get_gz(opdk_world, double*);
int32_t opdk_world_get_level_gap(opdk_world, double*);
int32_t opdk_world_get_max_impulse_dv(opdk_world, double*);
int32_t opdk_world_get_restitution(opdk_world, double*);
int32_t opdk_world_get_slide_iters(opdk_world, int32_t*);
int32_t opdk_world_ground_y_at(opdk_world, double, double, double, double, double*);
int32_t opdk_world_new_box(opdk_world, double, double, double, double, opdk_body*);
int32_t opdk_world_new_character(opdk_world, double, opdk_body*);
int32_t opdk_world_new_mesh_collider(opdk_world, opdk_mesh_collider*);
int32_t opdk_world_new_rigid(opdk_world, double, double, opdk_body*);
int32_t opdk_world_new_vehicle(opdk_world, double, double, opdk_vehicle*);
int32_t opdk_world_pack_terrain(opdk_world, int32_t, int32_t, double);
int32_t opdk_world_raycast(opdk_world, double, double, double, double, double, double, double, double*, double*, double*, double*);
int32_t opdk_world_remove_body(opdk_world, opdk_body);
int32_t opdk_world_set_contact_tiles(opdk_world, int32_t);
int32_t opdk_world_set_floor_max_angle_y(opdk_world, double);
int32_t opdk_world_set_floor_max_y(opdk_world, double);
int32_t opdk_world_set_gravity(opdk_world, double, double, double);
int32_t opdk_world_set_group_enabled(opdk_world, int32_t, int32_t);
int32_t opdk_world_set_gx(opdk_world, double);
int32_t opdk_world_set_gy(opdk_world, double);
int32_t opdk_world_set_gz(opdk_world, double);
int32_t opdk_world_set_level_gap(opdk_world, double);
int32_t opdk_world_set_max_impulse_dv(opdk_world, double);
int32_t opdk_world_set_restitution(opdk_world, double);
int32_t opdk_world_set_slide_iters(opdk_world, int32_t);
int32_t opdk_world_static_tri_capacity(opdk_world, int32_t*);
int32_t opdk_world_static_tri_count(opdk_world, int32_t*);
int32_t opdk_world_step(opdk_world, double);
]]

local C
do
	local name = ffi.os == "Windows" and "opdk.dll" or ffi.os == "OSX" and "libopdk.dylib" or "libopdk.so"
	local folder = package.loaded["opdk.folder"] or os.getenv("OPDK_FOLDER")
	if folder then
		if ffi.os == "Windows" then
			-- its neighbours are found too
			ffi.cdef[[
				int MultiByteToWideChar(uint32_t page, uint32_t flags, const char* from, int length, uint16_t* to, int size);
				uint32_t GetFullPathNameW(const uint16_t* path, uint32_t size, uint16_t* full, uint16_t** file);
				void* LoadLibraryExW(const uint16_t* path, void* none, uint32_t flags);
			]]
			local path, full = ffi.new("uint16_t[1024]"), ffi.new("uint16_t[1024]")
			ffi.C.MultiByteToWideChar(65001, 0, folder .. "/" .. name, -1, path, 1024)
			ffi.C.GetFullPathNameW(path, 1024, full, nil)
			if ffi.C.LoadLibraryExW(full, nil, 0x1100) == nil then error("OpDk: no " .. name .. " in " .. folder, 0) end
			C = ffi.load(name)
		else C = ffi.load(folder .. "/" .. name) end
	else
		C = ffi.load(name)
	end
end
M.C = C

local room, buffer = 4096, ffi.new("char[4096]")
local function grow(size) room = size; buffer = ffi.new("char[?]", size) end

local function ok(result)
	if result < 0 then
		local need = C.opdk_last_error(nil, 0)
		if need >= room then grow(need + 1) end
		C.opdk_last_error(buffer, room)
		error(ffi.string(buffer), 3)
	end
	return result
end

-- ---- objects: tables with their number

local kinds = {}                                          -- metatables by kind
local known = setmetatable({}, { __mode = "v" })          -- one table per object
-- where a method is looked for next
local parents = { canvas = "picture", sphere_collider = "collider", box_collider = "collider", capsule_collider = "collider", panel = "element", label = "element", button = "element", toggle = "element", slider = "element", choice = "element", textbox = "element", list = "element", image = "element", progress = "element" }

local names = {}
local function snake(s)
	local n = names[s]
	if n == nil then
		n = s:gsub("(%u+)(%u%l)", "%1_%2"):gsub("([%l%d])(%u)", "%1_%2"):lower()
		names[s] = n
	end
	return n
end

local function find(kind, key)
	if key == "Dispose" or key == "dispose" then return M.free, false end
	local name = snake(key)
	local at = kind
	while at do
		local head = at == "engine" and "" or at .. "_"
		local method = rawget(M, head .. name)
		if method then return method, false end
		local get = rawget(M, head .. "get_" .. name)
		if get then return get, true end
		at = parents[at]
	end
end

local function setter(kind, key)
	local name, at = snake(key), kind
	while at do
		local set = rawget(M, (at == "engine" and "" or at .. "_") .. "set_" .. name)
		if set then return set end
		at = parents[at]
	end
end

local function kindOf(kind)
	local meta = kinds[kind]
	if meta then return meta end
	local methods, values, setters = {}, {}, {}
	meta = {
		kind = kind,
		__index = function(self, key)
			local method = methods[key]
			if method then return method end
			local get = values[key]
			if get then return get(self) end
			if type(key) ~= "string" then return nil end
			local found, value = find(kind, key)
			if not found then return nil end
			if value then values[key] = found; return found(self) end
			methods[key] = found
			return found
		end,
		__newindex = function(self, key, x)
			-- a method of this object only
			if type(x) == "function" then rawset(self, key, x); return end
			local set = setters[key]
			if not set then
				set = type(key) == "string" and setter(kind, key)
				if not set then error(("%s has no value %s to set"):format(kind, tostring(key)), 2) end
				setters[key] = set
			end
			set(self, x)
		end,
		__tostring = function(self) return ("%s %.0f"):format(kind, self.id) end,
	}
	kinds[kind] = meta
	return meta
end

local function wrap(kind, number)
	local id = tonumber(number)
	if id == 0 then return nil end
	local have = known[id]
	if have then return have end
	have = setmetatable({ id = id }, kindOf(kind))
	known[id] = have
	return have
end
--- The object with this number.
M.wrap = wrap
--- "scene", "mesh" and so on; nil for anything else.
function M.kind(x)
	local meta = type(x) == "table" and getmetatable(x)
	return meta and meta.kind and kinds[meta.kind] == meta and meta.kind or nil
end

-- ---- arguments

local function H(x) return type(x) == "table" and x.id or x or 0 end
local function I(x) if x == true then return 1 elseif x == false then return 0 end return x end
local function S(x) if x == nil then return nil end return type(x) == "string" and x or tostring(x) end

local escapes = { ['"'] = '\\"', ["\\"] = "\\\\", ["\n"] = "\\n", ["\r"] = "\\r", ["\t"] = "\\t" }
local function quoted(s) return '"' .. s:gsub('[%c"\\]', function(c) return escapes[c] or ("\\u%04x"):format(c:byte()) end) .. '"' end
local function put(out, x)
	local t = type(x)
	if t == "number" then
		if x ~= x or x == math.huge or x == -math.huge then error("options: not a finite number", 0) end
		out[#out + 1] = x == math.floor(x) and math.abs(x) < 2 ^ 53 and ("%.0f"):format(x) or ("%.17g"):format(x)
	elseif t == "string" then out[#out + 1] = quoted(x)
	elseif t == "boolean" then out[#out + 1] = tostring(x)
	elseif t == "nil" then out[#out + 1] = "null"
	elseif t ~= "table" then error("options: a " .. t .. " cannot be given", 0)
	elseif M.kind(x) then out[#out + 1] = ('{"opdk":%.0f}'):format(x.id)
	else
		local count, last = 0, 0
		for k in pairs(x) do
			count = count + 1
			if type(k) == "number" and k > last then last = k end
		end
		if count > 0 and last == count then
			out[#out + 1] = "["
			for i = 1, last do
				if i > 1 then out[#out + 1] = "," end
				put(out, x[i])
			end
			out[#out + 1] = "]"
		else
			out[#out + 1] = "{"
			local first = true
			for k, v in pairs(x) do
				if not first then out[#out + 1] = "," end
				first = false
				out[#out + 1] = quoted(type(k) == "number" and ("%.0f"):format(k) or tostring(k))
				out[#out + 1] = ":"
				put(out, v)
			end
			out[#out + 1] = "}"
		end
	end
end
local function J(x)
	if x == nil then return nil end
	local out = {}
	put(out, x)
	return table.concat(out)
end
M.json = J

-- a list of numbers as an array and its length
local function N(type_, list)
	if type(list) == "cdata" then return list, ffi.sizeof(list) / ffi.sizeof(ffi.typeof(type_)) end
	local array = ffi.new(ffi.typeof("$[?]", ffi.typeof(type_)), #list)
	for i = 1, #list do array[i - 1] = list[i] end
	return array, #list
end
-- bytes: a string, or an array of ffi
local function B(x) return type(x) == "cdata" and ffi.cast("const uint8_t*", x) or x, type(x) == "cdata" and ffi.sizeof(x) or #x end

-- a result written as JSON: a number, a text, true, false, nothing or a list of numbers
local unescape = { n = "\n", r = "\r", t = "\t", b = "\b", f = "\f" }
local function unjson(s)
	local first = s:sub(1, 1)
	if first == '"' then return (s:sub(2, -2):gsub("\\(.)", function(c) return unescape[c] or c end)) end
	if first ~= "[" then
		if s == "true" then return true elseif s == "false" then return false end
		return tonumber(s)
	end
	local all = {}
	for n in s:gmatch("[^%[%],]+") do all[#all + 1] = tonumber(n) end
	return unpack(all)
end

-- results
local D, F, I4, U4, I8, U8, C1 = ffi.new("double[16]"), ffi.new("float[16]"), ffi.new("int32_t[16]"), ffi.new("uint32_t[16]"), ffi.new("int64_t[16]"), ffi.new("uint64_t[16]"), ffi.new("uint8_t[16]")

-- ---- which of several functions: by the number and kind of the arguments

local function fits(sign, least, count, ...)
	if count > #sign then return false end
	for i = 1, #sign do
		local want, x = sign[i], (select(i, ...))
		local t = type(x)
		if x == nil then
			if i <= least and (want == "number" or want == "text" and i > count) then return false end
		elseif want == "number" then if t ~= "number" and t ~= "boolean" then return false end
		elseif want == "text" then if t ~= "string" then return false end
		elseif want == "bytes" then if t ~= "string" and t ~= "cdata" then return false end
		elseif want == "list" then if t ~= "table" and t ~= "cdata" or M.kind(x) then return false end
		elseif want == "json" then if t == "cdata" or M.kind(x) then return false end
		elseif M.kind(x) ~= want and parents[M.kind(x)] ~= want then return false end
	end
	return true
end
local function choose(list)
	local first, most = list[1].call, #list[1].sign
	return function(self, ...)
		local count = select("#", ...)
		for i = 1, #list do
			local one = list[i]
			if fits(one.sign, one.least or #one.sign, count, ...) then return one.call(self, ...) end
		end
		for i = most + 1, count do
			if (select(i, ...)) ~= nil then error("no function of this name takes these arguments", 2) end
		end
		return first(self, ...)
	end
end

-- ---- written by hand

local function info(values)
	local all, keep = ffi.new("opdk_info"), {}
	all.struct_size = ffi.sizeof(all)
	for k, v in pairs(values) do
		if type(v) == "boolean" then v = v and 1 or 0 end
		if type(v) == "string" then keep[#keep + 1] = v end
		all[k] = v
	end
	return all, keep
end
--- Opens the window. Values: id, width, height, title, asset_folder, user_folder, graphics ..., see opdk_info in opdk.h.
function M.create(values)
	local all, keep = info(values)
	ok(C.opdk_create(all, U8))
	return wrap("engine", U8[0]), keep
end
--- No window: pictures come from captured().
function M.create_offscreen(values)
	local all, keep = info(values)
	ok(C.opdk_create_offscreen(all, U8))
	return wrap("engine", U8[0]), keep
end
function M.destroy(engine)
	ok(C.opdk_destroy(H(engine)))
	known = setmetatable({}, { __mode = "v" })
end
function M.version() return ffi.string(C.opdk_version()) end

M.delta = 0
--- Starts a frame; false when the game wants to end. opdk.delta: seconds of game time since the last one.
function M.begin_frame(engine)
	local go = ok(C.opdk_begin_frame(H(engine), D))
	M.delta = D[0]
	return go == 1
end
--- width, height, RGBA bytes of the frame after capture(); nil when there is none yet.
function M.captured(engine)
	local size = ok(C.opdk_captured(H(engine), I4, I4 + 1, nil, 0))
	if size == 0 then return nil end
	local rgba = ffi.new("uint8_t[?]", size)
	ok(C.opdk_captured(H(engine), I4, I4 + 1, rgba, size))
	return I4[0], I4[1], ffi.string(rgba, size)
end
--- An array of n sprites for draw(): sprites[0].picture = picture.id, .x, .y ...
function M.sprites(n)
	local all = ffi.new("opdk_sprite[?]", n)
	for i = 0, n - 1 do
		local s = all[i]
		s.struct_size, s.tint, s.scale_x, s.scale_y = ffi.sizeof("opdk_sprite"), 0xFFFFFFFF, 1, 1
	end
	return all
end
--- Draws the first count sprites, the first one lowest.
function M.draw(engine, sprites, count) ok(C.opdk_draw(H(engine), sprites, count or ffi.sizeof(sprites) / ffi.sizeof("opdk_sprite"))) end
--- Places many objects at once: 16 numbers each, one after another.
function M.scene_set_matrices(scene, ids, matrices)
	local list, count = N("int32_t", ids)
	local numbers, size = N("float", matrices)
	if size ~= 16 * count then error("16 numbers are needed for every object", 2) end
	ok(C.opdk_scene_set_matrices(H(scene), list, numbers, count))
end
--- x, y, z of all bodies, one after another, as an array from 0.
function M.body_positions(bodies)
	local list = ffi.new("uint64_t[?]", #bodies)
	for i = 1, #bodies do list[i - 1] = H(bodies[i]) end
	local places = ffi.new("double[?]", 3 * #bodies)
	ok(C.opdk_body_positions(list, places, #bodies))
	return places
end
function M.free(thing)
	local id = H(thing)
	ok(C.opdk_free(id))
	known[id] = nil
end
function M.exists(thing) return ok(C.opdk_exists(H(thing))) == 1 end
--- kind, text or nil. Kinds: 1 window active, 2 not active, 3 a file was dropped, 4 the window should close.
function M.next_event(engine)
	if ok(C.opdk_next_event(H(engine), I4)) == 0 then return nil end
	local kind = I4[0]
	return kind, M.event_text(engine)
end
--- The next event of a room: kind, player, channel, data, or nil. Kinds: connected, joined, left, message, hostrole, roomclosed, error.
function M.rooms_next_event(rooms)
	if ok(C.opdk_rooms_next_event(H(rooms), I4)) == 0 then return nil end
	local peer = I4[0]
	return M.rooms_event_kind(rooms), peer, M.rooms_event_channel(rooms), M.rooms_event_data(rooms)
end
--- The oldest line of the log, "" when there is none.
function M.next_log()
	local need = ok(C.opdk_next_log(buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_next_log(buffer, room)) end
	return ffi.string(buffer, need)
end
-- one text of JSON, from its first quote on: the text and where it ends
local plain = { n = "\n", r = "\r", t = "\t", b = "\b", f = "\f" }
local function text(json, from)
	local out, i = {}, from + 1
	while true do
		local stop = json:find('["\\]', i)
		out[#out + 1] = json:sub(i, stop - 1)
		if json:sub(stop, stop) == '"' then return table.concat(out), stop end
		local kind = json:sub(stop + 1, stop + 1)
		if kind == "u" then
			local code = tonumber(json:sub(stop + 2, stop + 5), 16)
			out[#out + 1] = code < 128 and string.char(code) or code < 2048 and string.char(192 + math.floor(code / 64), 128 + code % 64)
				or string.char(224 + math.floor(code / 4096), 128 + math.floor(code / 64) % 64, 128 + code % 64)
			i = stop + 6
		else
			out[#out + 1] = plain[kind] or kind
			i = stop + 2
		end
	end
end
--- The next event of the clips: name, clip, layer; nil when there is none.
function M.animator_next_event(animator)
	local need = ok(C.opdk_animator_next_event(H(animator), buffer, room))
	if need == 0 then return nil end
	if need >= room then grow(need + 1); need = ok(C.opdk_animator_next_event(H(animator), buffer, room)) end
	local json = ffi.string(buffer, need)
	local name, at = text(json, json:find('"name":"', 1, true) + 7)
	local clip, stop = text(json, json:find('"clip":"', at, true) + 7)
	return name, clip, tonumber(json:match("%d+", stop))
end
--- A picture made of RGBA bytes from the top left.
function M.picture_create(engine, width, height, rgba)
	if rgba ~= nil and #rgba ~= width * height * 4 then error("4 bytes are needed for every pixel", 2) end
	ok(C.opdk_picture_create(H(engine), width, height, rgba, U8))
	return wrap("canvas", U8[0])
end
--- Bytes of a file of the asset folder.
function M.file_read(engine, file)
	local size = ok(C.opdk_file_read(H(engine), file, nil, 0))
	local bytes = ffi.new("uint8_t[?]", math.max(size, 1))
	ok(C.opdk_file_read(H(engine), file, bytes, size))
	return ffi.string(bytes, size)
end

-- ---- made
--- The bits of an action, as for keys.
function M.action(engine, action)
	return ok(C.opdk_action(H(engine), S(action)))
end
--- Name a time of a clip. False when the model has no such clip.
function M.animator_add_event(animator, clip, time, name)
	return ok(C.opdk_animator_add_event(H(animator), J(clip), time, S(name))) ~= 0
end
function M.animator_attach(animator, scene, obj_id, joint)
	ok(C.opdk_animator_attach(H(animator), H(scene), I(obj_id), J(joint)))
end
--- Place an object at a joint with every Pose into this scene. offset: 16 numbers row by row, in the joint's space. The object keeps its size, times the scale of the model.
function M.animator_attach_offset(animator, scene, obj_id, joint, offset)
	ok(C.opdk_animator_attach_offset(H(animator), H(scene), I(obj_id), J(joint), J(offset)))
end
function M.animator_clip(animator)
	local need = ok(C.opdk_animator_clip(H(animator), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_animator_clip(H(animator), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Name of the newest clip of a layer, "" when nothing plays.
function M.animator_clip_layer(animator, layer)
	local need = ok(C.opdk_animator_clip_layer(H(animator), I(layer), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_animator_clip_layer(H(animator), I(layer), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.animator_detach(animator, scene, obj_id)
	ok(C.opdk_animator_detach(H(animator), H(scene), I(obj_id)))
end
function M.animator_done(animator)
	return ok(C.opdk_animator_done(H(animator))) ~= 0
end
--- Whether nothing plays on a layer, or its clip without loop reached the end.
function M.animator_done_layer(animator, layer)
	return ok(C.opdk_animator_done_layer(H(animator), I(layer))) ~= 0
end
--- Matrix of a joint (name or number) in model space, 16 numbers row by row as for ObjSetTransform16.
function M.animator_joint_matrix(animator, joint)
	ok(C.opdk_animator_joint_matrix(H(animator), J(joint), D))
	return D[0], D[1], D[2], D[3], D[4], D[5], D[6], D[7], D[8], D[9], D[10], D[11], D[12], D[13], D[14], D[15]
end
function M.animator_play(animator, clip)
	return ok(C.opdk_animator_play(H(animator), J(clip))) ~= 0
end
--- options: fade (seconds), speed, weight, loop, layer, time, restart, additive, from (time an additive clip starts from). False when the model has no such clip. The clip that plays already goes on, with the new options.
function M.animator_play_options(animator, clip, options)
	return ok(C.opdk_animator_play_options(H(animator), J(clip), J(options))) ~= 0
end
--- Put the pose into an object and place it, as MODEL's Pose does.
function M.animator_pose(animator, scene, obj_id, x, y, z, yaw_deg, scale)
	ok(C.opdk_animator_pose(H(animator), H(scene), I(obj_id), x, y, z, yaw_deg, scale))
end
function M.animator_root_motion(animator)
	ok(C.opdk_animator_root_motion(H(animator), D))
	return D[0], D[1], D[2], D[3]
end
--- The way of the root joint since the last call, for a model placed with this yaw (degrees) and scale; dyaw in degrees.
function M.animator_root_motion_yaw_deg_scale(animator, yaw_deg, scale)
	ok(C.opdk_animator_root_motion_yaw_deg_scale(H(animator), yaw_deg, scale, D))
	return D[0], D[1], D[2], D[3]
end
--- Give a joint a matrix in model space until the next Update; the joints below follow. none: as the clips have it.
function M.animator_set_joint_matrix(animator, joint, m)
	ok(C.opdk_animator_set_joint_matrix(H(animator), J(joint), J(m)))
end
function M.animator_set_joint_matrix_17(animator, joint, m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15)
	ok(C.opdk_animator_set_joint_matrix_17(H(animator), J(joint), m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15))
end
--- options: weight, additive, mask and without: lists of joints, each with all below it.
function M.animator_set_layer(animator, layer, options)
	ok(C.opdk_animator_set_layer(H(animator), I(layer), J(options)))
end
--- Weight of a morph target (name, or number from 0), over what the clips say; none: the clips again.
function M.animator_set_morph(animator, morph, weight)
	return ok(C.opdk_animator_set_morph(H(animator), J(morph), J(weight))) ~= 0
end
function M.animator_set_root_motion(animator, joint)
	ok(C.opdk_animator_set_root_motion(H(animator), J(joint)))
end
--- Keep this joint in place and give its way to RootMotion; none: off. options: turn (true), y (false).
function M.animator_set_root_motion_options(animator, joint, options)
	ok(C.opdk_animator_set_root_motion_options(H(animator), J(joint), J(options)))
end
--- Speed of all layers, on top of the speed of each clip.
function M.animator_set_speed(animator, speed)
	ok(C.opdk_animator_set_speed(H(animator), speed))
end
function M.animator_set_time(animator, time)
	ok(C.opdk_animator_set_time(H(animator), time))
end
--- Move the newest clip of a layer to a time, without events and root motion.
function M.animator_set_time_layer(animator, layer, time)
	ok(C.opdk_animator_set_time_layer(H(animator), I(layer), time))
end
function M.animator_set_weight(animator, layer, weight)
	ok(C.opdk_animator_set_weight(H(animator), I(layer), weight))
end
--- Weight of a layer, 0 to 1, reached after fade seconds.
function M.animator_set_weight_fade(animator, layer, weight, fade)
	ok(C.opdk_animator_set_weight_fade(H(animator), I(layer), weight, fade))
end
function M.animator_stop(animator)
	ok(C.opdk_animator_stop(H(animator)))
end
function M.animator_stop_layer(animator, layer)
	ok(C.opdk_animator_stop_layer(H(animator), I(layer)))
end
--- Fade a layer out; layer 1 goes to the pose at rest.
function M.animator_stop_layer_fade(animator, layer, fade)
	ok(C.opdk_animator_stop_layer_fade(H(animator), I(layer), fade))
end
function M.animator_time(animator)
	ok(C.opdk_animator_time(H(animator), D))
	return D[0]
end
function M.animator_time_layer(animator, layer)
	ok(C.opdk_animator_time_layer(H(animator), I(layer), D))
	return D[0]
end
--- Move everything on by dt seconds. Matrices of SetJointMatrix are gone after it.
function M.animator_update(animator, dt)
	ok(C.opdk_animator_update(H(animator), dt))
end
--- The binding of what was pressed this frame, for a screen where the player picks keys. "" for nothing.
function M.any_pressed(engine)
	local need = ok(C.opdk_any_pressed(H(engine), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_any_pressed(H(engine), buffer, room)) end
	return ffi.string(buffer, need)
end
--- 1: closing the window only sends event 4.
function M.ask_before_closing(engine, on)
	ok(C.opdk_ask_before_closing(H(engine), I(on)))
end
--- The value of an action from -1 to 1.
function M.axis(engine, action)
	ok(C.opdk_axis(H(engine), S(action), F))
	return F[0]
end
--- What changed in the scene since the bake: "" or names out of settings, objects, materials, textures, lights, engine. Reads geometry and picture files, for editors.
function M.bake_check(bake)
	local need = ok(C.opdk_bake_check(H(bake), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_bake_check(H(bake), buffer, room)) end
	return ffi.string(buffer, need)
end
--- The same, also compared with the options for the next Bake.
function M.bake_check_options(bake, options)
	local need = ok(C.opdk_bake_check_options(H(bake), J(options), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_bake_check_options(H(bake), J(options), buffer, room)) end
	return ffi.string(buffer, need)
end
--- 0 to 1, never falls.
function M.bake_job_progress(bake_job)
	ok(C.opdk_bake_job_progress(H(bake_job), D))
	return D[0]
end
--- Writes the light into a file of the stage folder. False with a log line when that fails.
function M.bake_job_save(bake_job, path)
	return ok(C.opdk_bake_job_save(H(bake_job), S(path))) ~= 0
end
--- "charts", "tracing", "finishing", "done", else the error.
function M.bake_job_status(bake_job)
	local need = ok(C.opdk_bake_job_status(H(bake_job), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_bake_job_status(H(bake_job), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Works for about ms milliseconds. True: finished, or ended by an error that Status names.
function M.bake_job_step(bake_job, ms)
	return ok(C.opdk_bake_job_step(H(bake_job), ms)) ~= 0
end
--- "loading", "ready" or "failed".
function M.bake_state(bake)
	local need = ok(C.opdk_bake_state(H(bake), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_bake_state(H(bake), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Gives an action its bindings, with spaces between them: "key:Space pad:A", "-key:Left key:Right pad:LeftX".
function M.bind(engine, action, bindings)
	ok(C.opdk_bind(H(engine), S(action), S(bindings)))
end
--- A binding as the player reads it: "Enter" for "key:Return".
function M.binding_name(binding)
	local need = ok(C.opdk_binding_name(S(binding), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_binding_name(S(binding), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.bindings(engine, action)
	local need = ok(C.opdk_bindings(H(engine), S(action), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_bindings(H(engine), S(action), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.body_add_velocity(body, x, y, z)
	ok(C.opdk_body_add_velocity(H(body), x, y, z))
end
function M.body_get_enabled(body)
	return ok(C.opdk_body_get_enabled(H(body))) ~= 0
end
function M.body_get_floor_nx(body)
	ok(C.opdk_body_get_floor_nx(H(body), D))
	return D[0]
end
function M.body_get_floor_ny(body)
	ok(C.opdk_body_get_floor_ny(H(body), D))
	return D[0]
end
function M.body_get_floor_nz(body)
	ok(C.opdk_body_get_floor_nz(H(body), D))
	return D[0]
end
function M.body_get_floor_threshold_ny(body)
	ok(C.opdk_body_get_floor_threshold_ny(H(body), D))
	return D[0]
end
function M.body_get_fwd_x(body)
	ok(C.opdk_body_get_fwd_x(H(body), D))
	return D[0]
end
function M.body_get_fwd_z(body)
	ok(C.opdk_body_get_fwd_z(H(body), D))
	return D[0]
end
function M.body_get_half_len(body)
	ok(C.opdk_body_get_half_len(H(body), D))
	return D[0]
end
function M.body_get_hx(body)
	ok(C.opdk_body_get_hx(H(body), D))
	return D[0]
end
function M.body_get_hy(body)
	ok(C.opdk_body_get_hy(H(body), D))
	return D[0]
end
function M.body_get_hz(body)
	ok(C.opdk_body_get_hz(H(body), D))
	return D[0]
end
function M.body_get_imp_x(body)
	ok(C.opdk_body_get_imp_x(H(body), D))
	return D[0]
end
function M.body_get_imp_z(body)
	ok(C.opdk_body_get_imp_z(H(body), D))
	return D[0]
end
function M.body_get_impulse_x(body)
	ok(C.opdk_body_get_impulse_x(H(body), D))
	return D[0]
end
function M.body_get_impulse_z(body)
	ok(C.opdk_body_get_impulse_z(H(body), D))
	return D[0]
end
function M.body_get_layer(body)
	ok(C.opdk_body_get_layer(H(body), I4))
	return I4[0]
end
function M.body_get_mask(body)
	ok(C.opdk_body_get_mask(H(body), I4))
	return I4[0]
end
function M.body_get_mass(body)
	ok(C.opdk_body_get_mass(H(body), D))
	return D[0]
end
function M.body_get_on_floor(body)
	return ok(C.opdk_body_get_on_floor(H(body))) ~= 0
end
function M.body_get_pos(body)
	ok(C.opdk_body_get_pos(H(body), D, D + 1, D + 2))
	return D[0], D[1], D[2]
end
function M.body_get_radius(body)
	ok(C.opdk_body_get_radius(H(body), D))
	return D[0]
end
function M.body_get_smooth_contacts(body)
	return ok(C.opdk_body_get_smooth_contacts(H(body))) ~= 0
end
function M.body_get_snap(body)
	return ok(C.opdk_body_get_snap(H(body))) ~= 0
end
function M.body_get_use_gravity(body)
	return ok(C.opdk_body_get_use_gravity(H(body))) ~= 0
end
function M.body_get_velocity(body)
	ok(C.opdk_body_get_velocity(H(body), D, D + 1, D + 2))
	return D[0], D[1], D[2]
end
function M.body_get_vx(body)
	ok(C.opdk_body_get_vx(H(body), D))
	return D[0]
end
function M.body_get_vy(body)
	ok(C.opdk_body_get_vy(H(body), D))
	return D[0]
end
function M.body_get_vz(body)
	ok(C.opdk_body_get_vz(H(body), D))
	return D[0]
end
function M.body_get_wall_hit(body)
	return ok(C.opdk_body_get_wall_hit(H(body))) ~= 0
end
function M.body_get_wall_nx(body)
	ok(C.opdk_body_get_wall_nx(H(body), D))
	return D[0]
end
function M.body_get_wall_nz(body)
	ok(C.opdk_body_get_wall_nz(H(body), D))
	return D[0]
end
function M.body_get_x(body)
	ok(C.opdk_body_get_x(H(body), D))
	return D[0]
end
function M.body_get_y(body)
	ok(C.opdk_body_get_y(H(body), D))
	return D[0]
end
function M.body_get_z(body)
	ok(C.opdk_body_get_z(H(body), D))
	return D[0]
end
function M.body_hit_wall(body)
	return ok(C.opdk_body_hit_wall(H(body))) ~= 0
end
function M.body_is_on_floor(body)
	return ok(C.opdk_body_is_on_floor(H(body))) ~= 0
end
function M.body_set_box(body, hx, hy, hz)
	ok(C.opdk_body_set_box(H(body), hx, hy, hz))
end
function M.body_set_capsule(body, half_len)
	ok(C.opdk_body_set_capsule(H(body), half_len))
end
function M.body_set_collision_layer(body, l)
	ok(C.opdk_body_set_collision_layer(H(body), I(l)))
end
function M.body_set_collision_mask(body, m)
	ok(C.opdk_body_set_collision_mask(H(body), I(m)))
end
function M.body_set_enabled(body, e)
	ok(C.opdk_body_set_enabled(H(body), I(e)))
end
function M.body_set_floor_nx(body, value)
	ok(C.opdk_body_set_floor_nx(H(body), value))
end
function M.body_set_floor_ny(body, value)
	ok(C.opdk_body_set_floor_ny(H(body), value))
end
function M.body_set_floor_nz(body, value)
	ok(C.opdk_body_set_floor_nz(H(body), value))
end
function M.body_set_floor_threshold_ny(body, value)
	ok(C.opdk_body_set_floor_threshold_ny(H(body), value))
end
function M.body_set_forward(body, fx, fz)
	ok(C.opdk_body_set_forward(H(body), fx, fz))
end
function M.body_set_fwd_x(body, value)
	ok(C.opdk_body_set_fwd_x(H(body), value))
end
function M.body_set_fwd_z(body, value)
	ok(C.opdk_body_set_fwd_z(H(body), value))
end
function M.body_set_gravity_enabled(body, g)
	ok(C.opdk_body_set_gravity_enabled(H(body), I(g)))
end
function M.body_set_half_len(body, value)
	ok(C.opdk_body_set_half_len(H(body), value))
end
function M.body_set_hx(body, value)
	ok(C.opdk_body_set_hx(H(body), value))
end
function M.body_set_hy(body, value)
	ok(C.opdk_body_set_hy(H(body), value))
end
function M.body_set_hz(body, value)
	ok(C.opdk_body_set_hz(H(body), value))
end
function M.body_set_imp_x(body, value)
	ok(C.opdk_body_set_imp_x(H(body), value))
end
function M.body_set_imp_z(body, value)
	ok(C.opdk_body_set_imp_z(H(body), value))
end
function M.body_set_layer(body, value)
	ok(C.opdk_body_set_layer(H(body), I(value)))
end
function M.body_set_mask(body, value)
	ok(C.opdk_body_set_mask(H(body), I(value)))
end
function M.body_set_mass(body, value)
	ok(C.opdk_body_set_mass(H(body), value))
end
function M.body_set_on_floor(body, value)
	ok(C.opdk_body_set_on_floor(H(body), I(value)))
end
function M.body_set_pos(body, x, y, z)
	ok(C.opdk_body_set_pos(H(body), x, y, z))
end
function M.body_set_radius(body, r)
	ok(C.opdk_body_set_radius(H(body), r))
end
function M.body_set_smooth_contacts(body, on)
	ok(C.opdk_body_set_smooth_contacts(H(body), I(on)))
end
function M.body_set_snap(body, s)
	ok(C.opdk_body_set_snap(H(body), I(s)))
end
function M.body_set_use_gravity(body, value)
	ok(C.opdk_body_set_use_gravity(H(body), I(value)))
end
function M.body_set_velocity(body, x, y, z)
	ok(C.opdk_body_set_velocity(H(body), x, y, z))
end
function M.body_set_vx(body, value)
	ok(C.opdk_body_set_vx(H(body), value))
end
function M.body_set_vy(body, value)
	ok(C.opdk_body_set_vy(H(body), value))
end
function M.body_set_vz(body, value)
	ok(C.opdk_body_set_vz(H(body), value))
end
function M.body_set_wall_hit(body, value)
	ok(C.opdk_body_set_wall_hit(H(body), I(value)))
end
function M.body_set_wall_nx(body, value)
	ok(C.opdk_body_set_wall_nx(H(body), value))
end
function M.body_set_wall_nz(body, value)
	ok(C.opdk_body_set_wall_nz(H(body), value))
end
function M.body_set_x(body, value)
	ok(C.opdk_body_set_x(H(body), value))
end
function M.body_set_y(body, value)
	ok(C.opdk_body_set_y(H(body), value))
end
function M.body_set_z(body, value)
	ok(C.opdk_body_set_z(H(body), value))
end
function M.body_speed(body)
	ok(C.opdk_body_speed(H(body), D))
	return D[0]
end
function M.box_apply_to(box, b)
	ok(C.opdk_box_apply_to(H(box), H(b)))
end
function M.box_collider_get_hx(box_collider)
	ok(C.opdk_box_collider_get_hx(H(box_collider), D))
	return D[0]
end
function M.box_collider_get_hy(box_collider)
	ok(C.opdk_box_collider_get_hy(H(box_collider), D))
	return D[0]
end
function M.box_collider_get_hz(box_collider)
	ok(C.opdk_box_collider_get_hz(H(box_collider), D))
	return D[0]
end
function M.box_collider_set_half_extents(box_collider, hx, hy, hz)
	ok(C.opdk_box_collider_set_half_extents(H(box_collider), hx, hy, hz))
end
function M.box_collider_set_hx(box_collider, value)
	ok(C.opdk_box_collider_set_hx(H(box_collider), value))
end
function M.box_collider_set_hy(box_collider, value)
	ok(C.opdk_box_collider_set_hy(H(box_collider), value))
end
function M.box_collider_set_hz(box_collider, value)
	ok(C.opdk_box_collider_set_hz(H(box_collider), value))
end
function M.box_corner(box, cx, cy, cz, sx, sy, sz)
	ok(C.opdk_box_corner(H(box), cx, cy, cz, I(sx), I(sy), I(sz), D, D + 1, D + 2))
	return D[0], D[1], D[2]
end
function M.box_get_fwd_x(box)
	ok(C.opdk_box_get_fwd_x(H(box), D))
	return D[0]
end
function M.box_get_fwd_z(box)
	ok(C.opdk_box_get_fwd_z(H(box), D))
	return D[0]
end
function M.box_get_hx(box)
	ok(C.opdk_box_get_hx(H(box), D))
	return D[0]
end
function M.box_get_hy(box)
	ok(C.opdk_box_get_hy(H(box), D))
	return D[0]
end
function M.box_get_hz(box)
	ok(C.opdk_box_get_hz(H(box), D))
	return D[0]
end
function M.box_set_forward(box, fx, fz)
	ok(C.opdk_box_set_forward(H(box), fx, fz))
end
function M.box_set_fwd_x(box, value)
	ok(C.opdk_box_set_fwd_x(H(box), value))
end
function M.box_set_fwd_z(box, value)
	ok(C.opdk_box_set_fwd_z(H(box), value))
end
function M.box_set_hx(box, value)
	ok(C.opdk_box_set_hx(H(box), value))
end
function M.box_set_hy(box, value)
	ok(C.opdk_box_set_hy(H(box), value))
end
function M.box_set_hz(box, value)
	ok(C.opdk_box_set_hz(H(box), value))
end
--- Left of the text, or in the middle without one.
function M.button_get_picture(button)
	ok(C.opdk_button_get_picture(H(button), U8))
	return wrap("picture", U8[0])
end
--- Left of the text, or in the middle without one.
function M.button_set_picture(button, value)
	ok(C.opdk_button_set_picture(H(button), H(value)))
end
--- Fast full-surface blit from a Lua array of packed 0xRRGGBB integers (1-indexed, length = count, row-major; pixels are made fully opaque), then uploads in one call.
function M.canvas_blit_packed(canvas, data, count)
	ok(C.opdk_canvas_blit_packed(H(canvas), J(data), I(count)))
end
--- Fill the whole canvas with a colour (r,g,b,a 0-255).
function M.canvas_clear(canvas, r, g, b, a)
	ok(C.opdk_canvas_clear(H(canvas), I(r), I(g), I(b), I(a)))
end
--- Reset the whole canvas to transparent.
function M.canvas_clear_transparent(canvas)
	ok(C.opdk_canvas_clear_transparent(H(canvas)))
end
--- Copy another same-size canvas's pixels into this one (marks the whole canvas dirty; the caller uploads). Used for undo: a "base" layer of baked-in edits.
function M.canvas_copy_from(canvas, other)
	ok(C.opdk_canvas_copy_from(H(canvas), H(other)))
end
--- Give every fully transparent pixel next to a visible one the colour of its visible neighbours (it stays transparent). A canvas drawn scaled or between pixels then blends its edges into the right colour instead of a dark fringe.
function M.canvas_extend_edges(canvas)
	ok(C.opdk_canvas_extend_edges(H(canvas)))
end
--- Fill a capsule (a line from (x0, y0) to (x1, y1) with round ends, `radius` thick on each side) with a smooth edge, blended into the canvas.
function M.canvas_fill_capsule(canvas, x0, y0, x1, y1, radius, r, g, b, a)
	ok(C.opdk_canvas_fill_capsule(H(canvas), x0, y0, x1, y1, radius, I(r), I(g), I(b), I(a)))
end
function M.canvas_fill_capsule_options(canvas, x0, y0, x1, y1, radius, r, g, b, a, options)
	ok(C.opdk_canvas_fill_capsule_options(H(canvas), x0, y0, x1, y1, radius, I(r), I(g), I(b), I(a), J(options)))
end
--- Fill a filled disc (radius in pixels). r,g,b,a are 0-255.
function M.canvas_fill_circle(canvas, cx, cy, radius, r, g, b, a)
	ok(C.opdk_canvas_fill_circle(H(canvas), I(cx), I(cy), I(radius), I(r), I(g), I(b), I(a)))
end
--- Fill the ellipse inside the box (x, y, w, h) with a smooth edge, blended into the canvas.
function M.canvas_fill_ellipse(canvas, x, y, w, h, r, g, b, a)
	ok(C.opdk_canvas_fill_ellipse(H(canvas), x, y, w, h, I(r), I(g), I(b), I(a)))
end
function M.canvas_fill_ellipse_options(canvas, x, y, w, h, r, g, b, a, options)
	ok(C.opdk_canvas_fill_ellipse_options(H(canvas), x, y, w, h, I(r), I(g), I(b), I(a), J(options)))
end
--- Fill a polygon (a flat list {x1, y1, x2, y2, ...}, even-odd rule) with smooth edges, blended into the canvas. Takes the same options as the other shapes except soft.
function M.canvas_fill_polygon(canvas, points, r, g, b, a)
	ok(C.opdk_canvas_fill_polygon(H(canvas), J(points), I(r), I(g), I(b), I(a)))
end
function M.canvas_fill_polygon_options(canvas, points, r, g, b, a, options)
	ok(C.opdk_canvas_fill_polygon_options(H(canvas), J(points), I(r), I(g), I(b), I(a), J(options)))
end
--- Fill an axis-aligned rectangle (clipped to the canvas). r,g,b,a are 0-255.
function M.canvas_fill_rect(canvas, x, y, w, h, r, g, b, a)
	ok(C.opdk_canvas_fill_rect(H(canvas), I(x), I(y), I(w), I(h), I(r), I(g), I(b), I(a)))
end
--- Fill a rounded rectangle with a smooth edge, blended into the canvas (see the options above). The options can also give radii = {topLeft, topRight, bottomRight, bottomLeft} in place of one radius.
function M.canvas_fill_round_rect(canvas, x, y, w, h, radius, r, g, b, a)
	ok(C.opdk_canvas_fill_round_rect(H(canvas), x, y, w, h, radius, I(r), I(g), I(b), I(a)))
end
function M.canvas_fill_round_rect_options(canvas, x, y, w, h, radius, r, g, b, a, options)
	ok(C.opdk_canvas_fill_round_rect_options(H(canvas), x, y, w, h, radius, I(r), I(g), I(b), I(a), J(options)))
end
--- Fill a triangle with smooth edges, blended into the canvas.
function M.canvas_fill_triangle(canvas, x1, y1, x2, y2, x3, y3, r, g, b, a)
	ok(C.opdk_canvas_fill_triangle(H(canvas), x1, y1, x2, y2, x3, y3, I(r), I(g), I(b), I(a)))
end
function M.canvas_fill_triangle_options(canvas, x1, y1, x2, y2, x3, y3, r, g, b, a, options)
	ok(C.opdk_canvas_fill_triangle_options(H(canvas), x1, y1, x2, y2, x3, y3, I(r), I(g), I(b), I(a), J(options)))
end
function M.canvas_get_height(canvas)
	ok(C.opdk_canvas_get_height(H(canvas), I4))
	return I4[0]
end
function M.canvas_get_width(canvas)
	ok(C.opdk_canvas_get_width(H(canvas), I4))
	return I4[0]
end
--- Paste a Texture onto the canvas with its top-left at (x, y), alpha-blended over the existing pixels. Pixels falling outside the canvas are ignored. Reads the texture back from the GPU (one-off cost), so avoid per-frame use.
function M.canvas_paste_texture(canvas, tex, x, y)
	ok(C.opdk_canvas_paste_texture(H(canvas), H(tex), I(x), I(y)))
end
--- Paste a Texture onto the canvas scaled by scale and rotated by rotationDeg (clockwise).
function M.canvas_paste_texture_transformed(canvas, tex, x, y, scale, rotation_deg, anchor)
	ok(C.opdk_canvas_paste_texture_transformed(H(canvas), H(tex), I(x), I(y), scale, rotation_deg, S(anchor)))
end
--- Set one pixel. r,g,b,a are 0-255. Out-of-range coords are ignored.
function M.canvas_set_pixel(canvas, x, y, r, g, b, a)
	ok(C.opdk_canvas_set_pixel(H(canvas), I(x), I(y), I(r), I(g), I(b), I(a)))
end
--- Stamp a thick line (a brush stroke) as overlapping discs of the given radius, entirely in C#. One Lua call paints a whole stroke instead of hundreds.
function M.canvas_stroke_line(canvas, x0, y0, x1, y1, radius, r, g, b, a)
	ok(C.opdk_canvas_stroke_line(H(canvas), I(x0), I(y0), I(x1), I(y1), I(radius), I(r), I(g), I(b), I(a)))
end
--- Push pending pixel edits to the GPU (only the changed region). No-op if clean.
function M.canvas_upload(canvas)
	ok(C.opdk_canvas_upload(H(canvas)))
end
--- Upload with options (all optional): extendEdges = true runs ExtendEdges first; release = true then lets go of the CPU copy of the pixels, for a canvas that is drawn but no longer edited (halves its memory).
function M.canvas_upload_options(canvas, options)
	ok(C.opdk_canvas_upload_options(H(canvas), J(options)))
end
function M.caps_get_backend(caps)
	local need = ok(C.opdk_caps_get_backend(H(caps), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_caps_get_backend(H(caps), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.caps_get_compute(caps)
	return ok(C.opdk_caps_get_compute(H(caps))) ~= 0
end
function M.caps_get_gpu(caps)
	local need = ok(C.opdk_caps_get_gpu(H(caps), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_caps_get_gpu(H(caps), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.caps_get_gpu_timer(caps)
	return ok(C.opdk_caps_get_gpu_timer(H(caps))) ~= 0
end
function M.caps_get_hdr(caps)
	return ok(C.opdk_caps_get_hdr(H(caps))) ~= 0
end
function M.caps_get_level(caps)
	ok(C.opdk_caps_get_level(H(caps), I4))
	return I4[0]
end
function M.caps_get_max_texture(caps)
	ok(C.opdk_caps_get_max_texture(H(caps), I4))
	return I4[0]
end
function M.caps_get_ray_effects(caps)
	return ok(C.opdk_caps_get_ray_effects(H(caps))) ~= 0
end
function M.caps_get_texture_units(caps)
	ok(C.opdk_caps_get_texture_units(H(caps), I4))
	return I4[0]
end
function M.capsule_collider_get_hsx(capsule_collider)
	ok(C.opdk_capsule_collider_get_hsx(H(capsule_collider), D))
	return D[0]
end
function M.capsule_collider_get_hsy(capsule_collider)
	ok(C.opdk_capsule_collider_get_hsy(H(capsule_collider), D))
	return D[0]
end
function M.capsule_collider_get_hsz(capsule_collider)
	ok(C.opdk_capsule_collider_get_hsz(H(capsule_collider), D))
	return D[0]
end
function M.capsule_collider_get_r(capsule_collider)
	ok(C.opdk_capsule_collider_get_r(H(capsule_collider), D))
	return D[0]
end
function M.capsule_collider_set_hsx(capsule_collider, value)
	ok(C.opdk_capsule_collider_set_hsx(H(capsule_collider), value))
end
function M.capsule_collider_set_hsy(capsule_collider, value)
	ok(C.opdk_capsule_collider_set_hsy(H(capsule_collider), value))
end
function M.capsule_collider_set_hsz(capsule_collider, value)
	ok(C.opdk_capsule_collider_set_hsz(H(capsule_collider), value))
end
function M.capsule_collider_set_r(capsule_collider, value)
	ok(C.opdk_capsule_collider_set_r(H(capsule_collider), value))
end
--- Keeps the picture of the next frame for opdk_captured. Call it before opdk_begin_frame.
function M.capture(engine)
	ok(C.opdk_capture(H(engine)))
end
--- Writes the next frame as a new PNG file.
function M.capture_png(engine, path)
	ok(C.opdk_capture_png(H(engine), S(path)))
end
function M.choice_add(choice, option)
	ok(C.opdk_choice_add(H(choice), S(option)))
end
function M.choice_clear(choice)
	ok(C.opdk_choice_clear(H(choice)))
end
--- The chosen text.
function M.choice_get_chosen(choice)
	local need = ok(C.opdk_choice_get_chosen(H(choice), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_choice_get_chosen(H(choice), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.choice_get_count(choice)
	ok(C.opdk_choice_get_count(H(choice), I4))
	return I4[0]
end
--- Number of the chosen text, from 0. -1 while there is none.
function M.choice_get_index(choice)
	ok(C.opdk_choice_get_index(H(choice), I4))
	return I4[0]
end
--- Number of the chosen text, from 0. -1 while there is none.
function M.choice_set_index(choice, value)
	ok(C.opdk_choice_set_index(H(choice), I(value)))
end
function M.clear_clip(engine)
	ok(C.opdk_clear_clip(H(engine)))
end
function M.clear_view(engine)
	ok(C.opdk_clear_view(H(engine)))
end
--- Cuts off everything outside of this rectangle until opdk_clear_clip.
function M.clip(engine, x, y, width, height)
	ok(C.opdk_clip(H(engine), x, y, width, height))
end
--- Text of the clipboard.
function M.clipboard(engine)
	local need = ok(C.opdk_clipboard(H(engine), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_clipboard(H(engine), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.collider_bound_radius(collider)
	ok(C.opdk_collider_bound_radius(H(collider), D))
	return D[0]
end
function M.collider_collide_with(collider, other)
	return ok(C.opdk_collider_collide_with(H(collider), J(other))) ~= 0
end
function M.collider_get_cx(collider)
	ok(C.opdk_collider_get_cx(H(collider), D))
	return D[0]
end
function M.collider_get_cy(collider)
	ok(C.opdk_collider_get_cy(H(collider), D))
	return D[0]
end
function M.collider_get_cz(collider)
	ok(C.opdk_collider_get_cz(H(collider), D))
	return D[0]
end
function M.collider_hits_ray(collider, r)
	return ok(C.opdk_collider_hits_ray(H(collider), H(r))) ~= 0
end
function M.collider_raycast(collider, ox, oy, oz, dx, dy, dz, max_dist)
	ok(C.opdk_collider_raycast(H(collider), ox, oy, oz, dx, dy, dz, max_dist, D))
	return D[0]
end
function M.collider_raycast_unit(collider, ox, oy, oz, dx, dy, dz, max_dist)
	ok(C.opdk_collider_raycast_unit(H(collider), ox, oy, oz, dx, dy, dz, max_dist, D))
	return D[0]
end
function M.collider_set_center(collider, x, y, z)
	ok(C.opdk_collider_set_center(H(collider), x, y, z))
end
function M.collider_set_cx(collider, value)
	ok(C.opdk_collider_set_cx(H(collider), value))
end
function M.collider_set_cy(collider, value)
	ok(C.opdk_collider_set_cy(H(collider), value))
end
function M.collider_set_cz(collider, value)
	ok(C.opdk_collider_set_cz(H(collider), value))
end
function M.collider_set_tag(collider, tag)
	ok(C.opdk_collider_set_tag(H(collider), J(tag)))
end
function M.colliders_box(engine, cx, cy, cz, hx, hy, hz)
	ok(C.opdk_colliders_box(H(engine), cx, cy, cz, hx, hy, hz, U8))
	return wrap("box_collider", U8[0])
end
function M.colliders_capsule(engine, cx, cy, cz, hsx, hsy, hsz, r)
	ok(C.opdk_colliders_capsule(H(engine), cx, cy, cz, hsx, hsy, hsz, r, U8))
	return wrap("capsule_collider", U8[0])
end
function M.colliders_capsule_y(engine, cx, cy, cz, half_height, r)
	ok(C.opdk_colliders_capsule_y(H(engine), cx, cy, cz, half_height, r, U8))
	return wrap("capsule_collider", U8[0])
end
function M.colliders_ray(engine, ox, oy, oz, dx, dy, dz, len)
	ok(C.opdk_colliders_ray(H(engine), ox, oy, oz, dx, dy, dz, len, U8))
	return wrap("ray", U8[0])
end
function M.colliders_sphere(engine, cx, cy, cz, r)
	ok(C.opdk_colliders_sphere(H(engine), cx, cy, cz, r, U8))
	return wrap("sphere_collider", U8[0])
end
--- A colour from hue, saturation, value and cover, each 0 to 1.
function M.colour_from_hsv(h, s, v, cover)
	if cover == nil then cover = 1 end
	ok(C.opdk_colour_from_hsv(h, s, v, cover, U4))
	return U4[0]
end
--- Lighter for an amount above 0, up to white at 1. Darker below 0, down to black at -1.
function M.colour_lighten(a, amount)
	ok(C.opdk_colour_lighten(a, amount, U4))
	return U4[0]
end
--- The colour between two others: t 0 the first, 1 the second.
function M.colour_mix(a, b, t)
	ok(C.opdk_colour_mix(a, b, t, U4))
	return U4[0]
end
--- Stronger for a factor above 1, 0 is grey.
function M.colour_saturate(a, factor)
	ok(C.opdk_colour_saturate(a, factor, U4))
	return U4[0]
end
--- Hue, saturation and value of a colour.
function M.colour_to_hsv(a)
	ok(C.opdk_colour_to_hsv(a, F))
	return F[0], F[1], F[2]
end
--- Several values, all or none.
function M.decal_set(decal, values)
	ok(C.opdk_decal_set(H(decal), J(values)))
end
--- One value. none: back to the default.
function M.decal_set_key_value(decal, key, value)
	ok(C.opdk_decal_set_key_value(H(decal), S(key), J(value)))
end
function M.draw_circle(engine, x, y, radius, colour)
	ok(C.opdk_draw_circle(H(engine), x, y, radius, colour))
end
function M.draw_frame(engine, x, y, width, height, thickness, colour)
	ok(C.opdk_draw_frame(H(engine), x, y, width, height, thickness, colour))
end
function M.draw_line(engine, x0, y0, x1, y1, thickness, colour)
	ok(C.opdk_draw_line(H(engine), x0, y0, x1, y1, thickness, colour))
end
--- One picture as it is.
function M.draw_picture(engine, picture, x, y)
	ok(C.opdk_draw_picture(H(engine), H(picture), x, y))
end
--- A filled shape without dents: x and y of every point.
function M.draw_polygon(engine, points, colour)
	local points, points_count = N("float", points)
	ok(C.opdk_draw_polygon(H(engine), points, points_count, colour))
end
function M.draw_rectangle(engine, x, y, width, height, colour)
	ok(C.opdk_draw_rectangle(H(engine), x, y, width, height, colour))
end
function M.draw_ring(engine, x, y, radius, thickness, colour)
	ok(C.opdk_draw_ring(H(engine), x, y, radius, thickness, colour))
end
--- A rectangle with round corners. soft: width of its smooth border, 1 for a clean edge, more for a shadow.
function M.draw_rounded(engine, x, y, width, height, radius, top, bottom, soft)
	if soft == nil then soft = 1 end
	ok(C.opdk_draw_rounded(H(engine), x, y, width, height, radius, top, bottom, soft))
end
--- The picture of a 3D scene after opdk_scene_render.
function M.draw_scene(engine, scene, x, y)
	ok(C.opdk_draw_scene(H(engine), H(scene), x, y))
end
--- Text with an outline (0 in its last two digits: none). anchor: topleft, top, topright, left, center, right, bottomleft, bottom, bottomright. max_width 0: as wide as it is.
function M.draw_text(engine, font, text, x, y, colour, outline, anchor, scale, max_width, angle)
	ok(C.opdk_draw_text(H(engine), H(font), S(text), x, y, colour, outline, S(anchor), scale, max_width, angle))
end
--- Moves a volume group to a part of its volume, such as "music" to 0.3 while a message speaks, and with 1 back again.
function M.duck(engine, group, level, seconds)
	if seconds == nil then seconds = 0.35 end
	ok(C.opdk_duck(H(engine), S(group), level, seconds))
end
--- A curve from 0 to 1 at t: "in_quad", "out_back", "inout_sine", "smooth", "linear" ... Shapes: sine, quad, cubic, quart, quint, expo, circ, elastic, back, bounce.
function M.ease(curve, t)
	ok(C.opdk_ease(S(curve), t, D))
	return D[0]
end
--- Sends the keys to this element. In a window only while it is open.
function M.element_focus(element)
	ok(C.opdk_element_focus(H(element)))
end
--- It and all panels around it are enabled.
function M.element_get_active(element)
	return ok(C.opdk_element_get_active(H(element))) ~= 0
end
--- true in the frame in which the player changed its value.
function M.element_get_changed(element)
	return ok(C.opdk_element_get_changed(H(element))) ~= 0
end
--- true in the frame in which it was chosen by mouse, key or gamepad.
function M.element_get_clicked(element)
	return ok(C.opdk_element_get_clicked(H(element))) ~= 0
end
--- false: shown weaker and can't be used.
function M.element_get_enabled(element)
	return ok(C.opdk_element_get_enabled(H(element))) ~= 0
end
--- The keys go to this element.
function M.element_get_focused(element)
	return ok(C.opdk_element_get_focused(H(element))) ~= 0
end
--- 0 to 1: how far it is lit up by mouse or keys.
function M.element_get_glow(element)
	ok(C.opdk_element_get_glow(H(element), F))
	return F[0]
end
--- 0: the height of a row.
function M.element_get_height(element)
	ok(C.opdk_element_get_height(H(element), F))
	return F[0]
end
--- The mouse is on it.
function M.element_get_hovered(element)
	return ok(C.opdk_element_get_hovered(H(element))) ~= 0
end
--- label, button, toggle ...: the name its style values have.
function M.element_get_kind(element)
	local need = ok(C.opdk_element_get_kind(H(element), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_element_get_kind(H(element), buffer, room)) end
	return ffi.string(buffer, need)
end
--- For the game, not shown.
function M.element_get_name(element)
	local need = ok(C.opdk_element_get_name(H(element), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_element_get_name(H(element), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.element_get_text(element)
	local need = ok(C.opdk_element_get_text(H(element), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_element_get_text(H(element), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.element_get_visible(element)
	return ok(C.opdk_element_get_visible(H(element))) ~= 0
end
--- 0: as wide as its content, or as its panel in a column.
function M.element_get_width(element)
	ok(C.opdk_element_get_width(H(element), F))
	return F[0]
end
function M.element_get_x(element)
	ok(C.opdk_element_get_x(H(element), F))
	return F[0]
end
function M.element_get_y(element)
	ok(C.opdk_element_get_y(H(element), F))
	return F[0]
end
--- Takes it out of its panel for good.
function M.element_remove(element)
	ok(C.opdk_element_remove(H(element)))
end
--- false: shown weaker and can't be used.
function M.element_set_enabled(element, value)
	ok(C.opdk_element_set_enabled(H(element), I(value)))
end
--- 0: the height of a row.
function M.element_set_height(element, value)
	ok(C.opdk_element_set_height(H(element), value))
end
--- For the game, not shown.
function M.element_set_name(element, value)
	ok(C.opdk_element_set_name(H(element), S(value)))
end
--- A style value of this element alone, such as "fill", "#AA3344".
function M.element_set_style(element, name, value)
	ok(C.opdk_element_set_style(H(element), S(name), S(value)))
end
function M.element_set_text(element, value)
	ok(C.opdk_element_set_text(H(element), S(value)))
end
function M.element_set_visible(element, value)
	ok(C.opdk_element_set_visible(H(element), I(value)))
end
--- 0: as wide as its content, or as its panel in a column.
function M.element_set_width(element, value)
	ok(C.opdk_element_set_width(H(element), value))
end
function M.element_set_x(element, value)
	ok(C.opdk_element_set_x(H(element), value))
end
function M.element_set_y(element, value)
	ok(C.opdk_element_set_y(H(element), value))
end
--- A number of its style.
function M.element_size(element, name)
	ok(C.opdk_element_size(H(element), S(name), F))
	return F[0]
end
--- A text of its style.
function M.element_word(element, name)
	local need = ok(C.opdk_element_word(H(element), S(name), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_element_word(H(element), S(name), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Removes the live particles.
function M.emitter_clear(emitter)
	ok(C.opdk_emitter_clear(H(emitter)))
end
--- Particles at once, times the share.
function M.emitter_emit(emitter, count)
	ok(C.opdk_emitter_emit(H(emitter), I(count)))
end
--- Live particles.
function M.emitter_get_count(emitter)
	ok(C.opdk_emitter_get_count(H(emitter), I4))
	return I4[0]
end
--- Whether more particles will come.
function M.emitter_get_running(emitter)
	return ok(C.opdk_emitter_get_running(H(emitter))) ~= 0
end
--- The place, without a table.
function M.emitter_move_to(emitter, x, y, z)
	ok(C.opdk_emitter_move_to(H(emitter), x, y, z))
end
--- Several values, all or none.
function M.emitter_set(emitter, values)
	ok(C.opdk_emitter_set(H(emitter), J(values)))
end
--- One value. none: back to the default.
function M.emitter_set_key_value(emitter, key, value)
	ok(C.opdk_emitter_set_key_value(H(emitter), S(key), J(value)))
end
--- From the beginning: clock, bursts, prewarm. Live particles stay.
function M.emitter_start(emitter)
	ok(C.opdk_emitter_start(H(emitter)))
end
--- No new particles. The live ones go on.
function M.emitter_stop(emitter)
	ok(C.opdk_emitter_stop(H(emitter)))
end
--- Moves on by dt seconds, at most one.
function M.emitter_update(emitter, dt)
	ok(C.opdk_emitter_update(H(emitter), dt))
end
--- Shows what was drawn since opdk_begin_frame.
function M.end_frame(engine)
	ok(C.opdk_end_frame(H(engine)))
end
function M.event_text(engine)
	local need = ok(C.opdk_event_text(H(engine), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_event_text(H(engine), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Input of a program with its own window, or none: key, mouse, button, wheel and text.
function M.feed_key(engine, name, down)
	ok(C.opdk_feed_key(H(engine), S(name), I(down)))
end
function M.feed_mouse(engine, x, y)
	ok(C.opdk_feed_mouse(H(engine), x, y))
end
function M.feed_mouse_button(engine, name, down)
	ok(C.opdk_feed_mouse_button(H(engine), S(name), I(down)))
end
function M.feed_text(engine, text)
	ok(C.opdk_feed_text(H(engine), S(text)))
end
function M.feed_wheel(engine, x, y)
	ok(C.opdk_feed_wheel(H(engine), x, y))
end
function M.file_exists(engine, file)
	return ok(C.opdk_file_exists(H(engine), S(file))) ~= 0
end
--- The centre.
function M.fog_move_to(fog, x, y, z)
	ok(C.opdk_fog_move_to(H(fog), x, y, z))
end
--- Several values, all or none.
function M.fog_set(fog, values)
	ok(C.opdk_fog_set(H(fog), J(values)))
end
--- One value. none: back to the default.
function M.fog_set_key_value(fog, key, value)
	ok(C.opdk_fog_set_key_value(H(fog), S(key), J(value)))
end
--- The built-in font in a size. styles: "", "bold", "italic" or both with a space.
function M.font_create(engine, size, styles)
	ok(C.opdk_font_create(H(engine), I(size), S(styles), U8))
	return wrap("font", U8[0])
end
--- A font file of the asset folder in a size, or the built-in font for "". styles as for opdk_font_create.
function M.font_load(engine, file, size, styles)
	ok(C.opdk_font_load(H(engine), S(file), I(size), S(styles), U8))
	return wrap("font", U8[0])
end
--- Width of a text and height of one line at scale 1.
function M.font_measure(font, text)
	ok(C.opdk_font_measure(H(font), S(text), D, D + 1))
	return D[0], D[1]
end
--- Frames of the last second.
function M.frames_per_second(engine)
	return ok(C.opdk_frames_per_second(H(engine)))
end
function M.graph_add_edge(graph, a, b, w, px, py, pz)
	ok(C.opdk_graph_add_edge(H(graph), I(a), I(b), w, px, py, pz))
end
function M.graph_add_node(graph, x, y, z)
	ok(C.opdk_graph_add_node(H(graph), x, y, z, I4))
	return I4[0]
end
function M.graph_clear(graph)
	ok(C.opdk_graph_clear(H(graph)))
end
function M.graph_find_path(graph, start, goal, goal_x, goal_y, goal_z)
	ok(C.opdk_graph_find_path(H(graph), I(start), I(goal), goal_x, goal_y, goal_z, U8))
	return wrap("path", U8[0])
end
function M.graph_link(graph, a, b, w, px, py, pz)
	ok(C.opdk_graph_link(H(graph), I(a), I(b), w, px, py, pz))
end
function M.graph_nearest_node(graph, x, y, z)
	ok(C.opdk_graph_nearest_node(H(graph), x, y, z, I4))
	return I4[0]
end
function M.graph_node_count(graph)
	ok(C.opdk_graph_node_count(H(graph), I4))
	return I4[0]
end
--- What the graphics card and driver can do.
function M.graphics(engine)
	ok(C.opdk_graphics(H(engine), U8))
	return wrap("caps", U8[0])
end
--- 1 when this library can play videos.
function M.has_video(engine)
	return ok(C.opdk_has_video(H(engine))) ~= 0
end
function M.heightfield_at(heightfield, ix, iz)
	ok(C.opdk_heightfield_at(H(heightfield), I(ix), I(iz), D))
	return D[0]
end
function M.heightfield_h(heightfield)
	ok(C.opdk_heightfield_h(H(heightfield), I4))
	return I4[0]
end
--- Deterministically drop the sample buffer (map unload) — a 401² field is ~320 KB of ushorts that would otherwise wait on two GC generations across the NLua boundary. At/Sample return 0 afterwards.
function M.heightfield_release(heightfield)
	ok(C.opdk_heightfield_release(H(heightfield)))
end
function M.heightfield_sample(heightfield, fx, fz)
	ok(C.opdk_heightfield_sample(H(heightfield), fx, fz, D))
	return D[0]
end
function M.heightfield_w(heightfield)
	ok(C.opdk_heightfield_w(H(heightfield), I4))
	return I4[0]
end
--- Bulk terrain emission — the WHOLE heightfield mesh + physics + grass in ONE call.
function M.heightmaps_build_terrain(engine, scene, floor_obj, phys, hf, splat, w, h, min_y, max_y, cell_size, tex1, tex2, tex3, tex4, grass_density, grass_clump)
	ok(C.opdk_heightmaps_build_terrain(H(engine), H(scene), I(floor_obj), H(phys), H(hf), H(splat), I(w), I(h), min_y, max_y, cell_size, I(tex1), I(tex2), I(tex3), I(tex4), grass_density, grass_clump, I4))
	return I4[0]
end
--- Load a raw little-endian uint16 row-major heightfield (w×h samples). Returns an empty (flat zero) field on any error so a broken map renders flat instead of crashing the stage.
function M.heightmaps_load(engine, rel_path, w, h)
	ok(C.opdk_heightmaps_load(H(engine), S(rel_path), I(w), I(h), U8))
	return wrap("heightfield", U8[0])
end
--- Load a splat image (RGBA PNG) as per-texel DOMINANT layer indices: R→1, G→2, B→3, A→4 (terrain.lua's layer order). Returns a flat all-layer-1 map on any error.
function M.heightmaps_load_splat(engine, rel_path)
	ok(C.opdk_heightmaps_load_splat(H(engine), S(rel_path), U8))
	return wrap("splatmap", U8[0])
end
function M.image_get_picture(image)
	ok(C.opdk_image_get_picture(H(image), U8))
	return wrap("picture", U8[0])
end
function M.image_set_picture(image, value)
	ok(C.opdk_image_set_picture(H(image), H(value)))
end
--- Material of the quad.
function M.impostor_get_material(impostor)
	ok(C.opdk_impostor_get_material(H(impostor), U8))
	return wrap("material", U8[0])
end
--- The pictures are there.
function M.impostor_get_ready(impostor)
	return ok(C.opdk_impostor_get_ready(H(impostor))) ~= 0
end
--- Side of the atlas in pixels.
function M.impostor_get_size(impostor)
	ok(C.opdk_impostor_get_size(H(impostor), I4))
	return I4[0]
end
--- Views per side of the atlas.
function M.impostor_get_views(impostor)
	ok(C.opdk_impostor_get_views(H(impostor), I4))
	return I4[0]
end
--- Draws the pictures again, after a change of the mesh or its material.
function M.impostor_redraw(impostor)
	ok(C.opdk_impostor_redraw(H(impostor)))
end
--- Bits of a key or button: 1 it is down, 2 it went down this frame, 4 it was let go this frame.
function M.key(engine, name)
	return ok(C.opdk_key(H(engine), S(name)))
end
--- left, center or right.
function M.label_get_side(label)
	local need = ok(C.opdk_label_get_side(H(label), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_label_get_side(H(label), buffer, room)) end
	return ffi.string(buffer, need)
end
--- left, center or right.
function M.label_set_side(label, value)
	ok(C.opdk_label_set_side(H(label), S(value)))
end
--- The language in use, "en" for example.
function M.language(engine)
	local need = ok(C.opdk_language(H(engine), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_language(H(engine), buffer, room)) end
	return ffi.string(buffer, need)
end
--- The variant of a file for the language in use, "title_fr.png" for "title.png", or the name itself.
function M.language_file(engine, file)
	local need = ok(C.opdk_language_file(H(engine), S(file), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_language_file(H(engine), S(file), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Every language with texts, with spaces between them.
function M.languages(engine)
	local need = ok(C.opdk_languages(H(engine), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_languages(H(engine), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Several values, all or none.
function M.light_set(light, values)
	ok(C.opdk_light_set(H(light), J(values)))
end
--- One value. none: back to the default.
function M.light_set_key_value(light, key, value)
	ok(C.opdk_light_set_key_value(H(light), S(key), J(value)))
end
function M.list_add(list, row)
	ok(C.opdk_list_add(H(list), S(row)))
end
function M.list_clear(list)
	ok(C.opdk_list_clear(H(list)))
end
function M.list_get_count(list)
	ok(C.opdk_list_get_count(H(list), I4))
	return I4[0]
end
--- Number of the marked row from 0, -1 for none.
function M.list_get_index(list)
	ok(C.opdk_list_get_index(H(list), I4))
	return I4[0]
end
function M.list_remove_row(list, index)
	ok(C.opdk_list_remove_row(H(list), I(index)))
end
function M.list_row(list, index)
	local need = ok(C.opdk_list_row(H(list), I(index), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_list_row(H(list), I(index), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Number of the marked row from 0, -1 for none.
function M.list_set_index(list, value)
	ok(C.opdk_list_set_index(H(list), I(value)))
end
function M.list_set_row(list, index, text)
	ok(C.opdk_list_set_row(H(list), I(index), S(text)))
end
--- 1 hides the mouse and keeps it in the window.
function M.lock_mouse(engine, on)
	ok(C.opdk_lock_mouse(H(engine), I(on)))
end
--- The value now. A colour gives three numbers, a map its texture id, none = none.
function M.material_get(material, key)
	local need = ok(C.opdk_material_get(H(material), S(key), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_material_get(H(material), S(key), buffer, room)) end
	return unjson(ffi.string(buffer, need))
end
--- Several values, all or none.
function M.material_set(material, values)
	ok(C.opdk_material_set(H(material), J(values)))
end
--- GLSL for "position", "surface", "light", "output" or "globals". "" removes it.
function M.material_set_code(material, slot, glsl)
	ok(C.opdk_material_set_code(H(material), S(slot), S(glsl)))
end
--- One value, live. none: back to the default. Also a name of params or textures.
function M.material_set_key_value(material, key, value)
	ok(C.opdk_material_set_key_value(H(material), S(key), J(value)))
end
--- 1 when a key for menus was pressed, or is held long enough to count again: left, right, up, down, accept, cancel, next, previous. opdk_bind gives them other keys as ui_left and so on.
function M.menu(engine, way)
	return ok(C.opdk_menu(H(engine), S(way))) ~= 0
end
--- Add the triangles, placed as a model, to a collider.
function M.mesh_build_collider(mesh, mc, x, y, z, yaw_deg, scale)
	ok(C.opdk_mesh_build_collider(H(mesh), H(mc), x, y, z, yaw_deg, scale))
end
function M.mesh_collider_add_quad(mesh_collider, ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz)
	ok(C.opdk_mesh_collider_add_quad(H(mesh_collider), ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz))
end
function M.mesh_collider_add_to_world(mesh_collider, w)
	ok(C.opdk_mesh_collider_add_to_world(H(mesh_collider), H(w)))
end
function M.mesh_collider_add_tri(mesh_collider, ax, ay, az, bx, by, bz, cx, cy, cz)
	ok(C.opdk_mesh_collider_add_tri(H(mesh_collider), ax, ay, az, bx, by, bz, cx, cy, cz))
end
function M.mesh_collider_clear(mesh_collider)
	ok(C.opdk_mesh_collider_clear(H(mesh_collider)))
end
function M.mesh_collider_tri_count(mesh_collider)
	ok(C.opdk_mesh_collider_tri_count(H(mesh_collider), I4))
	return I4[0]
end
--- minX, minY, minZ, maxX, maxY, maxZ; zeros before the mesh is complete.
function M.mesh_get_bounds(mesh)
	ok(C.opdk_mesh_get_bounds(H(mesh), D))
	return D[0], D[1], D[2], D[3], D[4], D[5]
end
function M.mesh_get_count(mesh)
	ok(C.opdk_mesh_get_count(H(mesh), I4))
	return I4[0]
end
function M.mesh_get_triangles(mesh)
	ok(C.opdk_mesh_get_triangles(H(mesh), I4))
	return I4[0]
end
--- Little-endian 32-bit indices, three per triangle, counted from 0.
function M.mesh_set_indices(mesh, bytes)
	local bytes, bytes_size = B(bytes)
	ok(C.opdk_mesh_set_indices(H(mesh), bytes, bytes_size))
end
--- Little-endian vertices for the whole mesh.
function M.mesh_set_vertices(mesh, bytes)
	local bytes, bytes_size = B(bytes)
	ok(C.opdk_mesh_set_vertices(H(mesh), bytes, bytes_size))
end
--- Little-endian vertices from vertex from on, counted from 0.
function M.mesh_set_vertices_from(mesh, bytes, from)
	local bytes, bytes_size = B(bytes)
	ok(C.opdk_mesh_set_vertices_from(H(mesh), bytes, bytes_size, from))
end
--- Number of animations (0 for a static model).
function M.model_anim_count(model)
	ok(C.opdk_model_anim_count(H(model), I4))
	return I4[0]
end
--- Name of animation i (empty if none).
function M.model_anim_name(model, i)
	local need = ok(C.opdk_model_anim_name(H(model), I(i), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_model_anim_name(H(model), I(i), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Bake the bind-pose triangles, placed at the given world transform, into a MeshCollider (feed it to PhysicsWorld:AddMesh between BeginStatic/EndStatic).
function M.model_build_collider(model, mc, x, y, z, yaw_deg, scale)
	ok(C.opdk_model_build_collider(H(model), H(mc), x, y, z, yaw_deg, scale))
end
--- Drop ALL part→object routing.
function M.model_clear_part_objects(model)
	ok(C.opdk_model_clear_part_objects(H(model)))
end
--- Duration in seconds of animation i (0 if none).
function M.model_duration(model, i)
	ok(C.opdk_model_duration(H(model), I(i), D))
	return D[0]
end
--- Model-space bind-pose AABB (for auto box colliders / placement bounds).
function M.model_get_bounds(model)
	ok(C.opdk_model_get_bounds(H(model), D))
	return D[0], D[1], D[2], D[3], D[4], D[5]
end
--- Whether smooth shading is on (see System).
function M.model_get_smooth_shading(model)
	return ok(C.opdk_model_get_smooth_shading(H(model))) ~= 0
end
--- Number of skin joints (0 without a skin).
function M.model_joint_count(model)
	ok(C.opdk_model_joint_count(H(model), I4))
	return I4[0]
end
--- Matrix of joint j in model space at a clip and time (-1: at rest), 16 numbers row by row as for ObjSetTransform16.
function M.model_joint_matrix(model, anim, time, j)
	ok(C.opdk_model_joint_matrix(H(model), I(anim), time, I(j), D))
	return D[0], D[1], D[2], D[3], D[4], D[5], D[6], D[7], D[8], D[9], D[10], D[11], D[12], D[13], D[14], D[15]
end
--- The glTF node name of joint j (0-based), or "".
function M.model_joint_name(model, j)
	local need = ok(C.opdk_model_joint_name(H(model), I(j), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_model_joint_name(H(model), I(j), buffer, room)) end
	return ffi.string(buffer, need)
end
--- The joint that is joint j's nearest joint ancestor, or -1.
function M.model_joint_parent(model, j)
	ok(C.opdk_model_joint_parent(H(model), I(j), I4))
	return I4[0]
end
--- Where joint j is in model space (scale 1) at animation anim and time (-1: the bind pose).
function M.model_joint_position(model, anim, time, j)
	ok(C.opdk_model_joint_position(H(model), I(anim), time, I(j), D))
	return D[0], D[1], D[2]
end
function M.model_light_get_b(model_light)
	ok(C.opdk_model_light_get_b(H(model_light), D))
	return D[0]
end
function M.model_light_get_dx(model_light)
	ok(C.opdk_model_light_get_dx(H(model_light), D))
	return D[0]
end
function M.model_light_get_dy(model_light)
	ok(C.opdk_model_light_get_dy(H(model_light), D))
	return D[0]
end
function M.model_light_get_dz(model_light)
	ok(C.opdk_model_light_get_dz(H(model_light), D))
	return D[0]
end
function M.model_light_get_g(model_light)
	ok(C.opdk_model_light_get_g(H(model_light), D))
	return D[0]
end
function M.model_light_get_inner(model_light)
	ok(C.opdk_model_light_get_inner(H(model_light), D))
	return D[0]
end
function M.model_light_get_intensity(model_light)
	ok(C.opdk_model_light_get_intensity(H(model_light), D))
	return D[0]
end
function M.model_light_get_name(model_light)
	local need = ok(C.opdk_model_light_get_name(H(model_light), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_model_light_get_name(H(model_light), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.model_light_get_node(model_light)
	ok(C.opdk_model_light_get_node(H(model_light), I4))
	return I4[0]
end
function M.model_light_get_outer(model_light)
	ok(C.opdk_model_light_get_outer(H(model_light), D))
	return D[0]
end
function M.model_light_get_r(model_light)
	ok(C.opdk_model_light_get_r(H(model_light), D))
	return D[0]
end
function M.model_light_get_range(model_light)
	ok(C.opdk_model_light_get_range(H(model_light), D))
	return D[0]
end
function M.model_light_get_type(model_light)
	local need = ok(C.opdk_model_light_get_type(H(model_light), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_model_light_get_type(H(model_light), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.model_light_get_x(model_light)
	ok(C.opdk_model_light_get_x(H(model_light), D))
	return D[0]
end
function M.model_light_get_y(model_light)
	ok(C.opdk_model_light_get_y(H(model_light), D))
	return D[0]
end
function M.model_light_get_z(model_light)
	ok(C.opdk_model_light_get_z(H(model_light), D))
	return D[0]
end
--- Loads a model of the asset folder (glTF, GLB or OBJ). options_json may be NULL.
function M.model_load(engine, file, options)
	ok(C.opdk_model_load(H(engine), S(file), J(options), U8))
	return wrap("model", U8[0])
end
function M.model_material_count(model)
	ok(C.opdk_model_material_count(H(model), I4))
	return I4[0]
end
--- glTF emissiveFactor of a material (0,0,0 when none) — lets stages auto-mark glowing parts.
function M.model_material_emissive(model, mat)
	ok(C.opdk_model_material_emissive(H(model), I(mat), D))
	return D[0], D[1], D[2]
end
function M.model_material_get_a(model_material)
	ok(C.opdk_model_material_get_a(H(model_material), D))
	return D[0]
end
function M.model_material_get_alpha(model_material)
	local need = ok(C.opdk_model_material_get_alpha(H(model_material), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_model_material_get_alpha(H(model_material), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.model_material_get_b(model_material)
	ok(C.opdk_model_material_get_b(H(model_material), D))
	return D[0]
end
function M.model_material_get_base_map(model_material)
	return ok(C.opdk_model_material_get_base_map(H(model_material))) ~= 0
end
function M.model_material_get_cutoff(model_material)
	ok(C.opdk_model_material_get_cutoff(H(model_material), D))
	return D[0]
end
function M.model_material_get_double_sided(model_material)
	return ok(C.opdk_model_material_get_double_sided(H(model_material))) ~= 0
end
function M.model_material_get_emissive_b(model_material)
	ok(C.opdk_model_material_get_emissive_b(H(model_material), D))
	return D[0]
end
function M.model_material_get_emissive_g(model_material)
	ok(C.opdk_model_material_get_emissive_g(H(model_material), D))
	return D[0]
end
function M.model_material_get_emissive_map(model_material)
	return ok(C.opdk_model_material_get_emissive_map(H(model_material))) ~= 0
end
function M.model_material_get_emissive_r(model_material)
	ok(C.opdk_model_material_get_emissive_r(H(model_material), D))
	return D[0]
end
function M.model_material_get_emissive_strength(model_material)
	ok(C.opdk_model_material_get_emissive_strength(H(model_material), D))
	return D[0]
end
function M.model_material_get_g(model_material)
	ok(C.opdk_model_material_get_g(H(model_material), D))
	return D[0]
end
function M.model_material_get_metal(model_material)
	ok(C.opdk_model_material_get_metal(H(model_material), D))
	return D[0]
end
function M.model_material_get_name(model_material)
	local need = ok(C.opdk_model_material_get_name(H(model_material), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_model_material_get_name(H(model_material), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.model_material_get_normal_map(model_material)
	return ok(C.opdk_model_material_get_normal_map(H(model_material))) ~= 0
end
function M.model_material_get_occlusion_map(model_material)
	return ok(C.opdk_model_material_get_occlusion_map(H(model_material))) ~= 0
end
function M.model_material_get_orm_map(model_material)
	return ok(C.opdk_model_material_get_orm_map(H(model_material))) ~= 0
end
function M.model_material_get_r(model_material)
	ok(C.opdk_model_material_get_r(H(model_material), D))
	return D[0]
end
function M.model_material_get_rough(model_material)
	ok(C.opdk_model_material_get_rough(H(model_material), D))
	return D[0]
end
function M.model_material_get_unlit(model_material)
	return ok(C.opdk_model_material_get_unlit(H(model_material))) ~= 0
end
--- A material as the file has it, null when out of range.
function M.model_material_info(model, mat)
	ok(C.opdk_model_material_info(H(model), I(mat), U8))
	return wrap("model_material", U8[0])
end
function M.model_material_name(model, mat)
	local need = ok(C.opdk_model_material_name(H(model), I(mat), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_model_material_name(H(model), I(mat), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Number of morph targets with different names.
function M.model_morph_count(model)
	ok(C.opdk_model_morph_count(H(model), I4))
	return I4[0]
end
--- Name of a morph target, "morph" and its number when the file has none.
function M.model_morph_name(model, i)
	local need = ok(C.opdk_model_morph_name(H(model), I(i), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_model_morph_name(H(model), I(i), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.model_part_count(model)
	ok(C.opdk_model_part_count(H(model), I4))
	return I4[0]
end
function M.model_part_material(model, part)
	ok(C.opdk_model_part_material(H(model), I(part), I4))
	return I4[0]
end
--- Pose the model at animation anim/time (static models ignore these): its triangles go into scene object objId in model space, rebuilt only when the pose changed since that object's last Pose, and the object's transform places them (translation, Y-rotation in degrees, uniform scale).
function M.model_pose(model, scene, obj_id, anim, time, x, y, z, yaw_deg, scale)
	ok(C.opdk_model_pose(H(model), H(scene), I(obj_id), I(anim), time, x, y, z, yaw_deg, scale))
end
--- Pose the model from where its joints are (ragdolls): pts holds 3 numbers per joint (x, y, z in model space, joint order, 1-based), and the pose at anim/time is the rest it bends from.
function M.model_pose_joints(model, scene, obj_id, anim, time, pts, x, y, z, yaw_deg, scale)
	ok(C.opdk_model_pose_joints(H(model), H(scene), I(obj_id), I(anim), time, J(pts), x, y, z, yaw_deg, scale))
end
--- Register the model's materials/textures into a scene (call once per scene).
function M.model_register(model, scene)
	ok(C.opdk_model_register(H(model), H(scene)))
end
--- Route a part's triangles into their own scene object on Pose (so the stage can set transparency/emissive/mirror flags on just that part). objId -1 clears the routing.
function M.model_set_part_object(model, part, obj_id)
	ok(C.opdk_model_set_part_object(H(model), I(part), I(obj_id)))
end
--- Shade the posed triangles as if the model were turned by its yaw rounded to deg degrees; the placement keeps the exact yaw.
function M.model_set_shade_yaw_step(model, deg)
	ok(C.opdk_model_set_shade_yaw_step(H(model), deg))
end
--- Shade this model smoothly from its glTF vertex normals (NORMAL) instead of one flat shade per triangle; primitives without normals stay flat.
function M.model_set_smooth_shading(model, on)
	ok(C.opdk_model_set_smooth_shading(H(model), I(on)))
end
--- Free this model's scene textures; delete its objects first. Register restores them.
function M.model_unregister(model, scene)
	ok(C.opdk_model_unregister(H(model), H(scene)))
end
--- What the file holds and the loader drops, one kind per line; "" when nothing.
function M.model_warnings(model)
	local need = ok(C.opdk_model_warnings(H(model), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_model_warnings(H(model), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Plays the clips of a glTF model for one character; none for another kind of model, LastError says why.
function M.models_create_animator(engine, model)
	ok(C.opdk_models_create_animator(H(engine), H(model), U8))
	return wrap("animator", U8[0])
end
--- Drop a glTF file from the cache; delete its objects and Unregister first.
function M.models_evict(engine, rel_path)
	ok(C.opdk_models_evict(H(engine), S(rel_path)))
end
--- Drop only what was loaded with these options.
function M.models_evict_options(engine, rel_path, options)
	ok(C.opdk_models_evict_options(H(engine), S(rel_path), J(options)))
end
function M.models_is_ready(engine, rel_path)
	return ok(C.opdk_models_is_ready(H(engine), S(rel_path))) ~= 0
end
function M.models_is_ready_options(engine, rel_path, options)
	return ok(C.opdk_models_is_ready_options(H(engine), S(rel_path), J(options))) ~= 0
end
--- Why the last Load gave none, "" when it gave a model.
function M.models_last_error(engine)
	local need = ok(C.opdk_models_last_error(H(engine), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_models_last_error(H(engine), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Process memory as "key=megabytes" pairs, without a scene.
function M.models_memory_report(engine)
	local need = ok(C.opdk_models_memory_report(H(engine), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_models_memory_report(H(engine), buffer, room)) end
	return ffi.string(buffer, need)
end
--- plan shared atlas sizes before streaming static scenery, with maximum scale per model file.
function M.models_plan_model_images(engine, placements, height, distance, shortest, fov, terrain, cell, range)
	ok(C.opdk_models_plan_model_images(H(engine), J(placements), I(height), distance, shortest, fov, H(terrain), cell, range))
end
--- Worker-thread read ahead of Load; false for non-glTF files.
function M.models_preload(engine, rel_path)
	return ok(C.opdk_models_preload(H(engine), S(rel_path))) ~= 0
end
--- Preload with the options of the later Load.
function M.models_preload_options(engine, rel_path, options)
	return ok(C.opdk_models_preload_options(H(engine), S(rel_path), J(options))) ~= 0
end
--- Drop the process-wide model file caches (GLB and OBJ; stage exit). Worlds that keep running must reload their models afterwards — OWM3d calls this from World:dispose() only.
function M.models_purge_cache(engine)
	ok(C.opdk_models_purge_cache(H(engine)))
end
--- opt in to verified compressed mip chains from the stage texture cache.
function M.models_set_compressed_images(engine, scene, enabled)
	ok(C.opdk_models_set_compressed_images(H(engine), H(scene), I(enabled)))
end
--- prefer adjacent .paint.png base colours.
function M.models_set_painted_images(engine, enabled)
	ok(C.opdk_models_set_painted_images(H(engine), I(enabled)))
end
--- The mouse in the size of the game. Returns 1 while it is inside the picture.
function M.mouse(engine)
	if ok(C.opdk_mouse(H(engine), D, D + 1)) == 0 then return nil end
	return D[0], D[1]
end
--- The same bits for a mouse button.
function M.mouse_button(engine, name)
	return ok(C.opdk_mouse_button(H(engine), S(name)))
end
--- Movement of the mouse in pixels and of its wheel since the last call.
function M.mouse_moved(engine)
	ok(C.opdk_mouse_moved(H(engine), D, D + 1, D + 2))
	return D[0], D[1], D[2]
end
--- LeftX, LeftY, RightX, RightY from -1 to 1, LeftTrigger, RightTrigger from 0 to 1.
function M.pad_axis(engine, pad, axis)
	ok(C.opdk_pad_axis(H(engine), I(pad), S(axis), F))
	return F[0]
end
function M.pad_count(engine)
	return ok(C.opdk_pad_count(H(engine)))
end
function M.panel_add_button(panel, text, x, y, width, height)
	if x == nil then x = 0 end
	if y == nil then y = 0 end
	if width == nil then width = 0 end
	if height == nil then height = 0 end
	ok(C.opdk_panel_add_button(H(panel), S(text), x, y, width, height, U8))
	return wrap("button", U8[0])
end
function M.panel_add_choice(panel, text, x, y, width, height)
	if x == nil then x = 0 end
	if y == nil then y = 0 end
	if width == nil then width = 0 end
	if height == nil then height = 0 end
	ok(C.opdk_panel_add_choice(H(panel), S(text), x, y, width, height, U8))
	return wrap("choice", U8[0])
end
function M.panel_add_image(panel, picture, x, y, width, height)
	if x == nil then x = 0 end
	if y == nil then y = 0 end
	if width == nil then width = 0 end
	if height == nil then height = 0 end
	ok(C.opdk_panel_add_image(H(panel), H(picture), x, y, width, height, U8))
	return wrap("image", U8[0])
end
function M.panel_add_label(panel, text, x, y, width, height)
	if x == nil then x = 0 end
	if y == nil then y = 0 end
	if width == nil then width = 0 end
	if height == nil then height = 0 end
	ok(C.opdk_panel_add_label(H(panel), S(text), x, y, width, height, U8))
	return wrap("label", U8[0])
end
function M.panel_add_list(panel, x, y, width, height)
	if x == nil then x = 0 end
	if y == nil then y = 0 end
	if width == nil then width = 0 end
	if height == nil then height = 0 end
	ok(C.opdk_panel_add_list(H(panel), x, y, width, height, U8))
	return wrap("list", U8[0])
end
function M.panel_add_panel(panel, direction, x, y, width, height)
	if direction == nil then direction = "column" end
	if x == nil then x = 0 end
	if y == nil then y = 0 end
	if width == nil then width = 0 end
	if height == nil then height = 0 end
	ok(C.opdk_panel_add_panel(H(panel), S(direction), x, y, width, height, U8))
	return wrap("panel", U8[0])
end
function M.panel_add_progress(panel, text, x, y, width, height)
	if text == nil then text = "" end
	if x == nil then x = 0 end
	if y == nil then y = 0 end
	if width == nil then width = 0 end
	if height == nil then height = 0 end
	ok(C.opdk_panel_add_progress(H(panel), S(text), x, y, width, height, U8))
	return wrap("progress", U8[0])
end
function M.panel_add_slider(panel, text, minimum, maximum, value, step, x, y, width, height)
	if step == nil then step = 0 end
	if x == nil then x = 0 end
	if y == nil then y = 0 end
	if width == nil then width = 0 end
	if height == nil then height = 0 end
	ok(C.opdk_panel_add_slider(H(panel), S(text), minimum, maximum, value, step, x, y, width, height, U8))
	return wrap("slider", U8[0])
end
function M.panel_add_text_box(panel, text, x, y, width, height)
	if text == nil then text = "" end
	if x == nil then x = 0 end
	if y == nil then y = 0 end
	if width == nil then width = 0 end
	if height == nil then height = 0 end
	ok(C.opdk_panel_add_text_box(H(panel), S(text), x, y, width, height, U8))
	return wrap("textbox", U8[0])
end
function M.panel_add_toggle(panel, text, on, x, y, width, height)
	if on == nil then on = 0 end
	if x == nil then x = 0 end
	if y == nil then y = 0 end
	if width == nil then width = 0 end
	if height == nil then height = 0 end
	ok(C.opdk_panel_add_toggle(H(panel), S(text), I(on), x, y, width, height, U8))
	return wrap("toggle", U8[0])
end
function M.panel_clear(panel)
	ok(C.opdk_panel_clear(H(panel)))
end
function M.panel_close(panel)
	ok(C.opdk_panel_close(H(panel)))
end
--- The cancel key closes it, when it was opened with Open.
function M.panel_get_cancel_closes(panel)
	return ok(C.opdk_panel_get_cancel_closes(H(panel))) ~= 0
end
function M.panel_get_count(panel)
	ok(C.opdk_panel_get_count(H(panel), I4))
	return I4[0]
end
--- "free": every element says its place. "column", "row": one after the other.
function M.panel_get_direction(panel)
	local need = ok(C.opdk_panel_get_direction(H(panel), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_panel_get_direction(H(panel), buffer, room)) end
	return ffi.string(buffer, need)
end
--- false: no face and no border around the elements.
function M.panel_get_framed(panel)
	return ok(C.opdk_panel_get_framed(H(panel))) ~= 0
end
function M.panel_get_is_open(panel)
	return ok(C.opdk_panel_get_is_open(H(panel))) ~= 0
end
function M.panel_item(panel, index)
	ok(C.opdk_panel_item(H(panel), I(index), U8))
	return wrap("element", U8[0])
end
--- Shows it on top. Everything below waits until it is closed.
function M.panel_open(panel)
	ok(C.opdk_panel_open(H(panel)))
end
--- The cancel key closes it, when it was opened with Open.
function M.panel_set_cancel_closes(panel, value)
	ok(C.opdk_panel_set_cancel_closes(H(panel), I(value)))
end
--- "free": every element says its place. "column", "row": one after the other.
function M.panel_set_direction(panel, value)
	ok(C.opdk_panel_set_direction(H(panel), S(value)))
end
--- false: no face and no border around the elements.
function M.panel_set_framed(panel, value)
	ok(C.opdk_panel_set_framed(H(panel), I(value)))
end
function M.path_count(path)
	ok(C.opdk_path_count(H(path), I4))
	return I4[0]
end
function M.path_x(path, i)
	ok(C.opdk_path_x(H(path), I(i), D))
	return D[0]
end
function M.path_y(path, i)
	ok(C.opdk_path_y(H(path), I(i), D))
	return D[0]
end
function M.path_z(path, i)
	ok(C.opdk_path_z(H(path), I(i), D))
	return D[0]
end
function M.pathfinding_new_graph(engine)
	ok(C.opdk_pathfinding_new_graph(H(engine), U8))
	return wrap("graph", U8[0])
end
function M.physics_new_world(engine)
	ok(C.opdk_physics_new_world(H(engine), U8))
	return wrap("world", U8[0])
end
--- Removes the per-instance gradient map.
function M.picture_clear_gradient_map(picture)
	ok(C.opdk_picture_clear_gradient_map(H(picture)))
end
function M.picture_draw(picture, x, y)
	ok(C.opdk_picture_draw(H(picture), x, y))
end
function M.picture_draw_at_anchor(picture, x, y, anchor)
	ok(C.opdk_picture_draw_at_anchor(H(picture), x, y, S(anchor)))
end
--- Draw a rotated source rectangle at its centre and reset opacity, rotation and scale.
function M.picture_draw_crop_at_center(picture, x, y, sx, sy, w, h, kx, ky, angle, opacity)
	ok(C.opdk_picture_draw_crop_at_center(H(picture), x, y, I(sx), I(sy), I(w), I(h), kx, ky, angle, opacity))
end
--- Draw a tinted image at the top left in pixels or around its centre at a relative scale.
function M.picture_draw_piece(picture, x, y, w, h, centre, angle, opacity, r, g, b)
	ok(C.opdk_picture_draw_piece(H(picture), x, y, w, h, I(centre), angle, opacity, r, g, b))
end
function M.picture_draw_rect(picture, x, y, rect_x, rect_y, rect_width, rect_height)
	ok(C.opdk_picture_draw_rect(H(picture), x, y, I(rect_x), I(rect_y), I(rect_width), I(rect_height)))
end
function M.picture_draw_rect_at_anchor(picture, x, y, rect_x, rect_y, rect_width, rect_height, anchor)
	ok(C.opdk_picture_draw_rect_at_anchor(H(picture), x, y, I(rect_x), I(rect_y), I(rect_width), I(rect_height), S(anchor)))
end
function M.picture_get_blend_mode(picture)
	local need = ok(C.opdk_picture_get_blend_mode(H(picture), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_picture_get_blend_mode(H(picture), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.picture_get_color(picture)
	ok(C.opdk_picture_get_color(H(picture), F))
	return F[0], F[1], F[2]
end
function M.picture_get_height(picture)
	ok(C.opdk_picture_get_height(H(picture), I4))
	return I4[0]
end
function M.picture_get_loaded(picture)
	return ok(C.opdk_picture_get_loaded(H(picture))) ~= 0
end
function M.picture_get_opacity(picture)
	ok(C.opdk_picture_get_opacity(H(picture), F))
	return F[0]
end
function M.picture_get_pointer(picture)
	ok(C.opdk_picture_get_pointer(H(picture), U4))
	return U4[0]
end
function M.picture_get_ready(picture)
	return ok(C.opdk_picture_get_ready(H(picture))) ~= 0
end
function M.picture_get_rotation(picture)
	ok(C.opdk_picture_get_rotation(H(picture), F))
	return F[0]
end
function M.picture_get_width(picture)
	ok(C.opdk_picture_get_width(H(picture), I4))
	return I4[0]
end
function M.picture_get_wrap_mode(picture)
	local need = ok(C.opdk_picture_get_wrap_mode(H(picture), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_picture_get_wrap_mode(H(picture), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Loads a picture of the asset folder. Its size is known at once, its pixels may come a few frames later.
function M.picture_load(engine, file)
	ok(C.opdk_picture_load(H(engine), S(file), U8))
	return wrap("picture", U8[0])
end
function M.picture_set_blend_mode(picture, mode)
	ok(C.opdk_picture_set_blend_mode(H(picture), S(mode)))
end
function M.picture_set_color(picture, red, green, blue)
	ok(C.opdk_picture_set_color(H(picture), red, green, blue))
end
function M.picture_set_opacity(picture, opacity)
	ok(C.opdk_picture_set_opacity(H(picture), opacity))
end
function M.picture_set_rotation(picture, angle)
	ok(C.opdk_picture_set_rotation(H(picture), angle))
end
function M.picture_set_scale(picture, scale_x, scale_y)
	ok(C.opdk_picture_set_scale(H(picture), scale_x, scale_y))
end
function M.picture_set_use_noise_effect(picture, use_noise_effect)
	ok(C.opdk_picture_set_use_noise_effect(H(picture), I(use_noise_effect)))
end
function M.picture_set_wrap_mode(picture, mode)
	ok(C.opdk_picture_set_wrap_mode(H(picture), S(mode)))
end
--- New RGBA bytes for a picture of opdk_picture_create, all of them.
function M.picture_update(picture, rgba)
	local rgba, rgba_size = B(rgba)
	ok(C.opdk_picture_update(H(picture), rgba, rgba_size))
end
--- 0 to 1.
function M.progress_get_value(progress)
	ok(C.opdk_progress_get_value(H(progress), D))
	return D[0]
end
--- 0 to 1.
function M.progress_set_value(progress, value)
	ok(C.opdk_progress_set_value(H(progress), value))
end
--- The 3D quality in use, "low" to "ultra".
function M.quality(engine)
	local need = ok(C.opdk_quality(H(engine), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_quality(H(engine), buffer, room)) end
	return ffi.string(buffer, need)
end
--- The next opdk_begin_frame returns 0.
function M.quit(engine)
	ok(C.opdk_quit(H(engine)))
end
function M.ray_get_dx(ray)
	ok(C.opdk_ray_get_dx(H(ray), D))
	return D[0]
end
function M.ray_get_dy(ray)
	ok(C.opdk_ray_get_dy(H(ray), D))
	return D[0]
end
function M.ray_get_dz(ray)
	ok(C.opdk_ray_get_dz(H(ray), D))
	return D[0]
end
function M.ray_get_len(ray)
	ok(C.opdk_ray_get_len(H(ray), D))
	return D[0]
end
function M.ray_get_ox(ray)
	ok(C.opdk_ray_get_ox(H(ray), D))
	return D[0]
end
function M.ray_get_oy(ray)
	ok(C.opdk_ray_get_oy(H(ray), D))
	return D[0]
end
function M.ray_get_oz(ray)
	ok(C.opdk_ray_get_oz(H(ray), D))
	return D[0]
end
function M.ray_set(ray, ox, oy, oz, dx, dy, dz, len)
	ok(C.opdk_ray_set(H(ray), ox, oy, oz, dx, dy, dz, len))
end
function M.ray_set_dx(ray, value)
	ok(C.opdk_ray_set_dx(H(ray), value))
end
function M.ray_set_dy(ray, value)
	ok(C.opdk_ray_set_dy(H(ray), value))
end
function M.ray_set_dz(ray, value)
	ok(C.opdk_ray_set_dz(H(ray), value))
end
function M.ray_set_len(ray, value)
	ok(C.opdk_ray_set_len(H(ray), value))
end
function M.ray_set_ox(ray, value)
	ok(C.opdk_ray_set_ox(H(ray), value))
end
function M.ray_set_oy(ray, value)
	ok(C.opdk_ray_set_oy(H(ray), value))
end
function M.ray_set_oz(ray, value)
	ok(C.opdk_ray_set_oz(H(ray), value))
end
--- New size of the window given to opdk_create_on or opdk_create_with.
function M.resize(engine, width, height)
	ok(C.opdk_resize(H(engine), I(width), I(height)))
end
function M.rooms_broadcast(rooms, channel, data)
	ok(C.opdk_rooms_broadcast(H(rooms), S(channel), S(data)))
end
function M.rooms_connected(rooms)
	return ok(C.opdk_rooms_connected(H(rooms))) ~= 0
end
--- Opens a room and gives the code with which other players join it. stage_id names the game or its mode, payload is for the game. max_players: how many can join.
function M.rooms_create_room(rooms, stage_id, payload, max_players)
	if max_players == nil then max_players = 8 end
	local need = ok(C.opdk_rooms_create_room(H(rooms), S(stage_id), S(payload), I(max_players), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_rooms_create_room(H(rooms), S(stage_id), S(payload), I(max_players), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.rooms_event_channel(rooms)
	local need = ok(C.opdk_rooms_event_channel(H(rooms), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_rooms_event_channel(H(rooms), buffer, room)) end
	return ffi.string(buffer, need)
end
--- What was sent, or the text of an error.
function M.rooms_event_data(rooms)
	local need = ok(C.opdk_rooms_event_data(H(rooms), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_rooms_event_data(H(rooms), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Kind of the last event: connected, joined, left, message, hostrole, roomclosed or error.
function M.rooms_event_kind(rooms)
	local need = ok(C.opdk_rooms_event_kind(H(rooms), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_rooms_event_kind(H(rooms), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Test/advanced hook: when > 0, this room uses this port instead of the default.
function M.rooms_get_port_override(rooms)
	ok(C.opdk_rooms_get_port_override(H(rooms), I4))
	return I4[0]
end
function M.rooms_has_host_role(rooms)
	return ok(C.opdk_rooms_has_host_role(H(rooms))) ~= 0
end
function M.rooms_host_role_id(rooms)
	ok(C.opdk_rooms_host_role_id(H(rooms), I4))
	return I4[0]
end
function M.rooms_is_host(rooms)
	return ok(C.opdk_rooms_is_host(H(rooms))) ~= 0
end
--- Join a room from its code (async - success/failure arrives as a "connected"/"error" event).
function M.rooms_join_room(rooms, room_code)
	return ok(C.opdk_rooms_join_room(H(rooms), S(room_code))) ~= 0
end
--- Disconnect. A leaving SERVER hands the room to a successor when other players remain (socket migration); the room only closes for everyone when no successor exists.
function M.rooms_leave(rooms)
	ok(C.opdk_rooms_leave(H(rooms)))
end
--- Rooms where players of the game meet over the internet or a local network. Leave the room before the end.
function M.rooms_open(engine)
	ok(C.opdk_rooms_open(H(engine), U8))
	return wrap("rooms", U8[0])
end
--- Decode a room code's stage id WITHOUT connecting (so the join UI can route to the right stage), or null if the code is invalid.
function M.rooms_peek_stage_id(rooms, room_code)
	local need = ok(C.opdk_rooms_peek_stage_id(H(rooms), S(room_code), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_rooms_peek_stage_id(H(rooms), S(room_code), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.rooms_peer_count(rooms)
	ok(C.opdk_rooms_peer_count(H(rooms), I4))
	return I4[0]
end
function M.rooms_peers_json(rooms)
	local need = ok(C.opdk_rooms_peers_json(H(rooms), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_rooms_peers_json(H(rooms), buffer, room)) end
	return ffi.string(buffer, need)
end
--- (Server only) hand the host role to the next player in join order - call after each play.
function M.rooms_rotate_host(rooms)
	ok(C.opdk_rooms_rotate_host(H(rooms)))
end
function M.rooms_self_id(rooms)
	ok(C.opdk_rooms_self_id(H(rooms), I4))
	return I4[0]
end
function M.rooms_send_to(rooms, peer_id, channel, data)
	ok(C.opdk_rooms_send_to(H(rooms), I(peer_id), S(channel), S(data)))
end
--- (Server only) set the host role to a specific peer and announce it.
function M.rooms_set_host_role(rooms, peer_id)
	ok(C.opdk_rooms_set_host_role(H(rooms), I(peer_id)))
end
function M.rooms_set_local_player(rooms, info_json)
	ok(C.opdk_rooms_set_local_player(H(rooms), S(info_json)))
end
--- Test/advanced hook: when > 0, this room uses this port instead of the default.
function M.rooms_set_port_override(rooms, value)
	ok(C.opdk_rooms_set_port_override(H(rooms), I(value)))
end
--- Own servers where players find each other, "address:port" with spaces between them, the same for all players. "" for none, before opdk_rooms_create_room.
function M.rooms_use_servers(servers)
	ok(C.opdk_rooms_use_servers(S(servers)))
end
function M.save_delete(engine, slot)
	ok(C.opdk_save_delete(H(engine), S(slot)))
end
function M.save_exists(engine, slot)
	return ok(C.opdk_save_exists(H(engine), S(slot))) ~= 0
end
--- The text of a saved game. Look with opdk_save_exists first: a missing one is an error.
function M.save_read(engine, slot)
	local need = ok(C.opdk_save_read(H(engine), S(slot), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_save_read(H(engine), S(slot), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Writes a saved game; the one before stays as a spare.
function M.save_write(engine, slot, text)
	ok(C.opdk_save_write(H(engine), S(slot), S(text)))
end
--- Places that push the plants aside: up to 16 of {x, y, z, radius}. none: none.
function M.scatter_bend(scatter, points)
	ok(C.opdk_scatter_bend(H(scatter), J(points)))
end
--- Number of plants.
function M.scatter_get_count(scatter)
	ok(C.opdk_scatter_get_count(H(scatter), I4))
	return I4[0]
end
--- Several values, all or none.
function M.scatter_set(scatter, values)
	ok(C.opdk_scatter_set(H(scatter), J(values)))
end
--- One value. none: back to the default.
function M.scatter_set_key_value(scatter, key, value)
	ok(C.opdk_scatter_set_key_value(H(scatter), S(key), J(value)))
end
--- Plants from bytes: five little-endian floats each, x, y, z, turn in degrees, size.
function M.scatter_set_points(scatter, bytes)
	local bytes, bytes_size = B(bytes)
	ok(C.opdk_scatter_set_points(H(scatter), bytes, bytes_size))
end
--- Axis-aligned box from (minx,miny,minz) to (maxx,maxy,maxz).
function M.scene_add_box(scene, minx, miny, minz, maxx, maxy, maxz, mat)
	ok(C.opdk_scene_add_box(H(scene), minx, miny, minz, maxx, maxy, maxz, I(mat), I4))
	return I4[0]
end
function M.scene_add_box_material(scene, minx, miny, minz, maxx, maxy, maxz, mat)
	ok(C.opdk_scene_add_box_material(H(scene), minx, miny, minz, maxx, maxy, maxz, H(mat), I4))
	return I4[0]
end
--- Add a point light at (x,y,z), colour (r,g,b) linear 0-1 × intensity. The raytracer uses inverse-square falloff; the rasterizer (if lit) too. With linear light both use lightFall.
function M.scene_add_light(scene, x, y, z, r, g, b, intensity)
	ok(C.opdk_scene_add_light(H(scene), x, y, z, r, g, b, intensity))
end
--- Like Double,System but with a finite falloff radius (light reaches zero at range) — used by the rasterizer's forward lighting (e.g. voxel torches). The raytracer uses inverse-square, and ends it at the range with the "ranges" setting.
function M.scene_add_light_ranged(scene, x, y, z, r, g, b, intensity, range)
	ok(C.opdk_scene_add_light_ranged(H(scene), x, y, z, r, g, b, intensity, range))
end
--- Infinite plane through (px,py,pz) with normal (nx,ny,nz) (auto-normalised).
function M.scene_add_plane(scene, px, py, pz, nx, ny, nz, mat)
	ok(C.opdk_scene_add_plane(H(scene), px, py, pz, nx, ny, nz, I(mat), I4))
	return I4[0]
end
function M.scene_add_plane_material(scene, px, py, pz, nx, ny, nz, mat)
	ok(C.opdk_scene_add_plane_material(H(scene), px, py, pz, nx, ny, nz, H(mat), I4))
	return I4[0]
end
--- Ray-marched SDF preset: "sphere" | "roundbox" | "torus" | "capsule" | "gyroid" | "octahedron" | "gem"/"diamond" (round brilliant cut, axis +z) at (cx,cy,cz) with per-axis scale (sx,sy,sz).
function M.scene_add_sdf(scene, preset, cx, cy, cz, sx, sy, sz, mat)
	ok(C.opdk_scene_add_sdf(H(scene), S(preset), cx, cy, cz, sx, sy, sz, I(mat), I4))
	return I4[0]
end
function M.scene_add_sdf_material(scene, preset, cx, cy, cz, sx, sy, sz, mat)
	ok(C.opdk_scene_add_sdf_material(H(scene), S(preset), cx, cy, cz, sx, sy, sz, H(mat), I4))
	return I4[0]
end
--- The shape at (cx, cy, cz) in a box of half sizes (sx, sy, sz); the surface ends at that box.
function M.scene_add_sdf_shape(scene, shape, cx, cy, cz, sx, sy, sz, mat)
	ok(C.opdk_scene_add_sdf_shape(H(scene), H(shape), cx, cy, cz, sx, sy, sz, I(mat), I4))
	return I4[0]
end
function M.scene_add_sdf_shape_material(scene, shape, cx, cy, cz, sx, sy, sz, mat)
	ok(C.opdk_scene_add_sdf_shape_material(H(scene), H(shape), cx, cy, cz, sx, sy, sz, H(mat), I4))
	return I4[0]
end
--- Sphere centred (cx,cy,cz) radius r with material mat (r is kept above 0: a negative radius would turn the normals inward).
function M.scene_add_sphere(scene, cx, cy, cz, r, mat)
	ok(C.opdk_scene_add_sphere(H(scene), cx, cy, cz, r, I(mat), I4))
	return I4[0]
end
function M.scene_add_sphere_material(scene, cx, cy, cz, r, mat)
	ok(C.opdk_scene_add_sphere_material(H(scene), cx, cy, cz, r, H(mat), I4))
	return I4[0]
end
--- Torus at (cx,cy,cz): major radius R, minor radius r, axis 0=X,1=Y,2=Z.
function M.scene_add_torus(scene, cx, cy, cz, big_r, r, axis, mat)
	ok(C.opdk_scene_add_torus(H(scene), cx, cy, cz, big_r, r, I(axis), I(mat), I4))
	return I4[0]
end
function M.scene_add_torus_material(scene, cx, cy, cz, big_r, r, axis, mat)
	ok(C.opdk_scene_add_torus_material(H(scene), cx, cy, cz, big_r, r, I(axis), H(mat), I4))
	return I4[0]
end
--- Silhouette OUTLINE post-pass on the CPU canvas: inks every transparent pixel within thickness px of the rendered shape, with a ~1px ANTI-ALIASED falloff at the rim.
function M.scene_apply_outline(scene, r, g, b, thickness)
	ok(C.opdk_scene_apply_outline(H(scene), I(r), I(g), I(b), I(thickness)))
end
--- Starts to compute light for the objects of the scene as they are now. An unknown key, id or value is an error.
function M.scene_bake(scene, options)
	ok(C.opdk_scene_bake(H(scene), J(options), U8))
	return wrap("bake_job", U8[0])
end
--- start a new reload interval before placing or building under cover.
function M.scene_begin_image_cover(scene)
	ok(C.opdk_scene_begin_image_cover(H(scene)))
end
--- The next frame starts afresh: nothing is kept from the frames before. For a teleport or a new view.
function M.scene_camera_cut(scene)
	ok(C.opdk_scene_camera_cut(H(scene)))
end
function M.scene_clear(scene, r, g, b, a)
	ok(C.opdk_scene_clear(H(scene), I(r), I(g), I(b), I(a)))
end
function M.scene_clear_depth(scene)
	ok(C.opdk_scene_clear_depth(H(scene)))
end
function M.scene_clear_lights(scene)
	ok(C.opdk_scene_clear_lights(H(scene)))
end
--- Remove every object and particle system (e.g.
function M.scene_clear_objects(scene)
	ok(C.opdk_scene_clear_objects(H(scene)))
end
function M.scene_clear_primitives(scene)
	ok(C.opdk_scene_clear_primitives(H(scene)))
end
--- Reset the whole raytracer model (materials, lights, primitives) for a scene swap.
function M.scene_clear_raytrace_model(scene)
	ok(C.opdk_scene_clear_raytrace_model(H(scene)))
end
--- Drop every REBUILDABLE render cache: the CPU reflection canvases/depths/pixel buffers and (on the GPU renderer) the per-object VBO cache, merged static buffers and reflection FBO targets.
function M.scene_clear_render_caches(scene)
	ok(C.opdk_scene_clear_render_caches(H(scene)))
end
--- Clear to transparent, same as Clear(0, 0, 0, 0).
function M.scene_clear_transparent(scene)
	ok(C.opdk_scene_clear_transparent(H(scene)))
end
function M.scene_collect_in_background(scene)
	ok(C.opdk_scene_collect_in_background(H(scene)))
end
--- A 3D scene with a picture of this size.
function M.scene_create(engine, width, height)
	ok(C.opdk_scene_create(H(engine), I(width), I(height), U8))
	return wrap("scene", U8[0])
end
--- A picture laid over surfaces with a material. Later ones lie on top.
function M.scene_create_decal(scene, values)
	ok(C.opdk_scene_create_decal(H(scene), J(values), U8))
	return wrap("decal", U8[0])
end
--- Particles described by data. Update it, or all with UpdateEmitters.
function M.scene_create_emitter(scene, values)
	ok(C.opdk_scene_create_emitter(H(scene), J(values), U8))
	return wrap("emitter", U8[0])
end
--- A box or ball of fog. It shows while SetVolumetricFog is on.
function M.scene_create_fog_volume(scene, values)
	ok(C.opdk_scene_create_fog_volume(H(scene), J(values), U8))
	return wrap("fog", U8[0])
end
--- Pictures of a mesh or model from many sides, for the last level of ObjSetLods and CreateScatter. options: views (4 to 16 per side), size (of the atlas in pixels), half (only from above), material (of a mesh).
function M.scene_create_impostor(scene, source, options)
	ok(C.opdk_scene_create_impostor(H(scene), J(source), J(options), U8))
	return wrap("impostor", U8[0])
end
--- A lamp that can be moved and changed. Its numbers are linear light in every scene.
function M.scene_create_light(scene, values)
	ok(C.opdk_scene_create_light(H(scene), J(values), U8))
	return wrap("light", U8[0])
end
--- A material from a table of values. An unknown key or a wrong value is an error.
function M.scene_create_material(scene, values)
	ok(C.opdk_scene_create_material(H(scene), J(values), U8))
	return wrap("material", U8[0])
end
--- An empty mesh. options: attributes (names in byte order), count (vertices), texture (id), bounds {minX, minY, minZ, maxX, maxY, maxZ}.
function M.scene_create_mesh(scene, options)
	ok(C.opdk_scene_create_mesh(H(scene), J(options), U8))
	return wrap("mesh", U8[0])
end
--- Many plants of one kind: on a list of points, or spread over an area by a seed.
function M.scene_create_scatter(scene, values)
	ok(C.opdk_scene_create_scatter(H(scene), J(values), U8))
	return wrap("scatter", U8[0])
end
--- A shape for AddSDF.
function M.scene_create_shape(scene, options)
	ok(C.opdk_scene_create_shape(H(scene), J(options), U8))
	return wrap("shape", U8[0])
end
--- A picture that passes write to. options: format, scale (of the 3D view) or width and height, history, filter. A name used before is replaced.
function M.scene_create_target(scene, name, options)
	ok(C.opdk_scene_create_target(H(scene), S(name), J(options), U8))
	return wrap("target", U8[0])
end
--- An object with a height map and up to 8 layers. The values are a table, an unknown key is an error.
function M.scene_create_terrain(scene, values)
	ok(C.opdk_scene_create_terrain(H(scene), J(values), I4))
	return I4[0]
end
--- Remove an object and its geometry.
function M.scene_delete_object(scene, id)
	ok(C.opdk_scene_delete_object(H(scene), I(id)))
end
function M.scene_draw(scene, x, y)
	ok(C.opdk_scene_draw(H(scene), I(x), I(y)))
end
function M.scene_draw_at_anchor(scene, x, y, anchor)
	ok(C.opdk_scene_draw_at_anchor(H(scene), I(x), I(y), S(anchor)))
end
--- 2D line in the colour buffer (screen pixels), drawn on top (no depth).
function M.scene_draw_line(scene, x0, y0, x1, y1, r, g, b)
	ok(C.opdk_scene_draw_line(H(scene), I(x0), I(y0), I(x1), I(y1), I(r), I(g), I(b)))
end
--- Blit the rendered scene scaled/tinted/faded at an anchor — used by 3D CHARACTERS, whose draw contract (scale/opacity/colour) comes from the 2D chara pipeline.
function M.scene_draw_scaled(scene, x, y, scale_x, scale_y, opacity, r, g, b, anchor)
	ok(C.opdk_scene_draw_scaled(H(scene), I(x), I(y), scale_x, scale_y, opacity, r, g, b, S(anchor)))
end
--- Bypass or resume a post pass without losing inputs.
function M.scene_enable_post_pass(scene, name, on)
	ok(C.opdk_scene_enable_post_pass(H(scene), S(name), I(on)))
end
function M.scene_fill_rect(scene, x, y, w, h, r, g, b, a)
	ok(C.opdk_scene_fill_rect(H(scene), I(x), I(y), I(w), I(h), I(r), I(g), I(b), I(a)))
end
function M.scene_get_camera_forward(scene)
	ok(C.opdk_scene_get_camera_forward(H(scene), D))
	return D[0], D[1], D[2]
end
function M.scene_get_camera_fov(scene)
	ok(C.opdk_scene_get_camera_fov(H(scene), D))
	return D[0]
end
function M.scene_get_camera_near(scene)
	ok(C.opdk_scene_get_camera_near(H(scene), D))
	return D[0]
end
function M.scene_get_camera_pitch(scene)
	ok(C.opdk_scene_get_camera_pitch(H(scene), D))
	return D[0]
end
function M.scene_get_camera_position(scene)
	ok(C.opdk_scene_get_camera_position(H(scene), D))
	return D[0], D[1], D[2]
end
function M.scene_get_camera_right(scene)
	ok(C.opdk_scene_get_camera_right(H(scene), D))
	return D[0], D[1], D[2]
end
function M.scene_get_camera_up(scene)
	ok(C.opdk_scene_get_camera_up(H(scene), D))
	return D[0], D[1], D[2]
end
function M.scene_get_camera_yaw(scene)
	ok(C.opdk_scene_get_camera_yaw(H(scene), D))
	return D[0]
end
--- What the GPU rasterizer's last frame drew: opaque objects drawn one by one, transparent objects, merged static buckets, particles, and the objects and vertices re-uploaded because their geometry changed (posed models, rebuilt surfaces).
function M.scene_get_frame_stats(scene)
	ok(C.opdk_scene_get_frame_stats(H(scene), I4))
	return I4[0], I4[1], I4[2], I4[3], I4[4], I4[5]
end
--- The last measured frame in milliseconds: prepare, shadow, world, sprites, sky, transparent, post, reflections, total as key=value pairs. "" while there is no result.
function M.scene_get_gpu_timings(scene)
	local need = ok(C.opdk_scene_get_gpu_timings(H(scene), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_scene_get_gpu_timings(H(scene), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.scene_get_height(scene)
	ok(C.opdk_scene_get_height(H(scene), I4))
	return I4[0]
end
function M.scene_get_is_disposed(scene)
	return ok(C.opdk_scene_get_is_disposed(H(scene))) ~= 0
end
--- "key=value" pairs, megabytes unless the key ends in N. Takes milliseconds: not every frame.
function M.scene_get_memory_report(scene)
	local need = ok(C.opdk_scene_get_memory_report(H(scene), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_scene_get_memory_report(H(scene), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Memory readout for debug overlays / leak tests: (texture count, texture bytes, sprite count, object count, grass blades, live particles).
function M.scene_get_memory_stats(scene)
	ok(C.opdk_scene_get_memory_stats(H(scene), I4, I8, I4 + 1, I4 + 2, I4 + 3, I4 + 4))
	return I4[0], tonumber(I8[0]), I4[1], I4[2], I4[3], I4[4]
end
--- "raster" (GPU, the default), "raster_cpu" (CPU fallback) or "raytrace". After a renderer failure this names the renderer that took over.
function M.scene_get_mode(scene)
	local need = ok(C.opdk_scene_get_mode(H(scene), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_scene_get_mode(H(scene), buffer, room)) end
	return ffi.string(buffer, need)
end
--- CPU bytes of the object's primitives and normals, or of the mesh it shows; 0 = unknown id.
function M.scene_get_object_bytes(scene, obj_id)
	ok(C.opdk_scene_get_object_bytes(H(scene), I(obj_id), D))
	return D[0]
end
function M.scene_get_pointer(scene)
	ok(C.opdk_scene_get_pointer(H(scene), U4))
	return U4[0]
end
--- Clock, then prepare, shadow, world, post, total of the last profiled Render (ms).
function M.scene_get_profile(scene)
	ok(C.opdk_scene_get_profile(H(scene), D))
	return D[0], D[1], D[2], D[3], D[4], D[5]
end
--- Rays of a recent frame by type, its GPU ms and the ms per million rays, as space separated key=value pairs. "" without the GPU path tracer or before the first result. The first call starts the counting.
function M.scene_get_raytrace_counters(scene)
	local need = ok(C.opdk_scene_get_raytrace_counters(H(scene), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_scene_get_raytrace_counters(H(scene), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Backend readout for raytrace mode: e.g. "GPU compute: 0.8 ms/spp → 11 spp/fr", or "CPU fallback: …" if the compute shader couldn't build or a tracer failed while rendering, or "CPU path tracer" when forced.
function M.scene_get_raytracer_status(scene)
	local need = ok(C.opdk_scene_get_raytracer_status(H(scene), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_scene_get_raytracer_status(H(scene), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Whether view renders go through the GPU off-screen pass now: SetReflectionGpu is on and the active renderer has that pass. False again after a failed GPU pass, which turns SetReflectionGpu off.
function M.scene_get_reflection_gpu(scene)
	return ok(C.opdk_scene_get_reflection_gpu(H(scene))) ~= 0
end
function M.scene_get_render_counters(scene)
	local need = ok(C.opdk_scene_get_render_counters(H(scene), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_scene_get_render_counters(H(scene), buffer, room)) end
	return ffi.string(buffer, need)
end
--- The scale String,System last set (1 by default).
function M.scene_get_render_scale(scene)
	ok(C.opdk_scene_get_render_scale(H(scene), D))
	return D[0]
end
--- The 3D view's pixel size now: width, height.
function M.scene_get_render_size(scene)
	ok(C.opdk_scene_get_render_size(H(scene), I4))
	return I4[0], I4[1]
end
--- Renderer-side cache counts ("glTex=N glSprite=N rtt=N vbo=N merge=N"), or "cpu". After a renderer failure it adds " fallback=" and the reason, and " failing" while the active renderer's frames fail.
function M.scene_get_renderer_stats(scene)
	local need = ok(C.opdk_scene_get_renderer_stats(H(scene), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_scene_get_renderer_stats(H(scene), buffer, room)) end
	return ffi.string(buffer, need)
end
--- largest live allocations by owner, in bytes, during an opted-in capture.
function M.scene_get_residency_report(scene, top)
	local need = ok(C.opdk_scene_get_residency_report(H(scene), I(top), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_scene_get_residency_report(H(scene), I(top), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Accumulated samples-per-pixel of the path tracer since its last reset (0 in raster mode or right after a camera/scene change). Useful for a convergence readout.
function M.scene_get_sample_count(scene)
	ok(C.opdk_scene_get_sample_count(H(scene), I4))
	return I4[0]
end
--- Last sky/post shader compile error from the GPU renderer ("" when clean).
function M.scene_get_shader_error(scene)
	local need = ok(C.opdk_scene_get_shader_error(H(scene), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_scene_get_shader_error(H(scene), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Largest textures and sprites, one per line: kind, id, WxH, MB in memory, MB on the card, file or model and material.
function M.scene_get_texture_report(scene, top)
	local need = ok(C.opdk_scene_get_texture_report(H(scene), I(top), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_scene_get_texture_report(H(scene), I(top), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.scene_get_width(scene)
	ok(C.opdk_scene_get_width(H(scene), I4))
	return I4[0]
end
--- Plant one blade: foot at (x,y,z), world height h, sway phase (radians), shade 0..1.
function M.scene_grass_add(scene, x, y, z, h, phase, shade)
	ok(C.opdk_scene_grass_add(H(scene), x, y, z, h, phase, shade))
end
--- Remove every grass blade (map unload). Trims the list's capacity too — a big terrain's million-blade buffer (~30 MB) must not ride along into the next map.
function M.scene_grass_clear(scene)
	ok(C.opdk_scene_grass_clear(H(scene)))
end
--- Blade count (for HUD/debug).
function M.scene_grass_count(scene)
	ok(C.opdk_scene_grass_count(H(scene), I4))
	return I4[0]
end
--- Blades taller than this fade/shrink between the two camera distances (world units).
function M.scene_grass_fade(scene, start, end_)
	ok(C.opdk_scene_grass_fade(H(scene), start, end_))
end
--- Remove the blades whose FOOT lies inside the XZ rectangle (water pools, roads, building pads). In-place filter; one call per exclusion zone at build time.
function M.scene_grass_remove_rect(scene, x0, z0, x1, z1)
	ok(C.opdk_scene_grass_remove_rect(H(scene), x0, z0, x1, z1))
end
--- The sprite (RegisterSprite/SetSpriteRGBA id) used as the blade texture (cutout).
function M.scene_grass_sprite(scene, sprite_id)
	ok(C.opdk_scene_grass_sprite(H(scene), I(sprite_id)))
end
--- Atlas cell card size, world units.
function M.scene_grass_tile_cell(scene, index, width, height)
	ok(C.opdk_scene_grass_tile_cell(H(scene), I(index), width, height))
end
function M.scene_grass_tile_enable(scene, on)
	ok(C.opdk_scene_grass_tile_enable(H(scene), I(on)))
end
function M.scene_grass_tile_focus(scene, x, z)
	ok(C.opdk_scene_grass_tile_focus(H(scene), x, z))
end
--- Grass tile ground: heightfield plus BuildTerrain's min/max y and cell size; none drops it.
function M.scene_grass_tile_heights(scene, hf, min_y, max_y, cell_size)
	ok(C.opdk_scene_grass_tile_heights(H(scene), H(hf), min_y, max_y, cell_size))
end
--- Grass tile textures; negative id = none.
function M.scene_grass_tile_maps(scene, splat_sprite, splat_w, splat_h, ground_tex, uv_scale, tint_tex, mask_tex, map_size, atlas_sprite)
	ok(C.opdk_scene_grass_tile_maps(H(scene), I(splat_sprite), splat_w, splat_h, I(ground_tex), uv_scale, I(tint_tex), I(mask_tex), map_size, I(atlas_sprite)))
end
--- Grass mask as a sprite, alpha kept (green share); -1 = the GrassTileMaps texture mask.
function M.scene_grass_tile_mask_sprite(scene, sprite_id)
	ok(C.opdk_scene_grass_tile_mask_sprite(H(scene), I(sprite_id)))
end
--- A hidden owner object hides the tile; 0 = none.
function M.scene_grass_tile_owner(scene, obj_id)
	ok(C.opdk_scene_grass_tile_owner(H(scene), I(obj_id)))
end
--- Grass tile setting; sizes in world units, shares 0..1.
function M.scene_grass_tile_param(scene, name, x, y, z, w)
	ok(C.opdk_scene_grass_tile_param(H(scene), S(name), x, y, z, w))
end
--- Cards in the buffer, cards drawn last frame.
function M.scene_grass_tile_stats(scene)
	ok(C.opdk_scene_grass_tile_stats(H(scene), I4))
	return I4[0], I4[1]
end
--- Shows the light of a file for the objects it finds. none with a log line when the file cannot be used. The same file again: objects made since are looked for.
function M.scene_load_bake(scene, path)
	ok(C.opdk_scene_load_bake(H(scene), S(path), U8))
	return wrap("bake", U8[0])
end
--- A material from a JSON file of the stage. none with a log line when the file is missing.
function M.scene_load_material(scene, path)
	ok(C.opdk_scene_load_material(H(scene), S(path), U8))
	return wrap("material", U8[0])
end
--- Text of a file of the stage folder, for SetCode and the shader calls. none with a log line when it is missing.
function M.scene_load_shader_file(scene, path)
	local need = ok(C.opdk_scene_load_shader_file(H(scene), S(path), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_scene_load_shader_file(H(scene), S(path), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Loads a picture of the asset folder as sprite id of the scene, for particles and ObjAddSprite. max_size: longest side in pixels, 0 for its own.
function M.scene_load_sprite(scene, id, file, max_size)
	ok(C.opdk_scene_load_sprite(H(scene), I(id), S(file), I(max_size)))
end
--- Read a picture, .hdr or KTX2 file of the stage into texture id. False with a log line when it cannot be read; the id then keeps what it had.
function M.scene_load_texture(scene, id, path)
	return ok(C.opdk_scene_load_texture(H(scene), I(id), S(path))) ~= 0
end
--- Options: kind ("color" or "data"), wrap ("repeat", "clamp", "mirror" or {u, v}), filter (names of SetTextureFilter, default "mipmap"), maxSize (16 to 4096). An unknown option is an error.
function M.scene_load_texture_options(scene, id, path, options)
	return ok(C.opdk_scene_load_texture_options(H(scene), I(id), S(path), J(options))) ~= 0
end
--- Generate a six-armed ice-crystal/snowflake sprite (white-blue) for snow/frost.
function M.scene_make_crystal(scene, sprite_id, res)
	ok(C.opdk_scene_make_crystal(H(scene), I(sprite_id), I(res)))
end
--- Generate a soft round particle: white, opaque at the centre fading to 0 at the edge. edge shapes the falloff (1≈linear, 2-3 = soft glow). res ~32-64 is plenty.
function M.scene_make_soft_circle(scene, sprite_id, res, edge)
	ok(C.opdk_scene_make_soft_circle(H(scene), I(sprite_id), I(res), edge))
end
--- Albedo / base colour (linear 0-1). For metal this tints the reflection.
function M.scene_mat_set_albedo(scene, id, r, g, b)
	ok(C.opdk_scene_mat_set_albedo(H(scene), I(id), r, g, b))
end
--- Emission colour (linear 0-1) × strength. Lights the scene via GI.
function M.scene_mat_set_emission(scene, id, r, g, b, strength)
	ok(C.opdk_scene_mat_set_emission(H(scene), I(id), r, g, b, strength))
end
--- Glass index of refraction, 1 to 3 (e.g. 1.5 for crown glass, 1.33 water, 2.4 diamond).
function M.scene_mat_set_ior(scene, id, ior)
	ok(C.opdk_scene_mat_set_ior(H(scene), I(id), ior))
end
--- Procedural normal-map preset: "none" | "wood" | "perlin" | "waves".
function M.scene_mat_set_normal_map(scene, id, preset)
	ok(C.opdk_scene_mat_set_normal_map(H(scene), I(id), S(preset)))
end
--- Tangent-space normal-map texture (a RegisterTexture id, RGB = encoded normal). Applies to textured geometry (triangles/quads with UVs); overrides the procedural preset. Pass -1 to clear.
function M.scene_mat_set_normal_map_texture(scene, id, tex_id)
	ok(C.opdk_scene_mat_set_normal_map_texture(H(scene), I(id), I(tex_id)))
end
--- 0 = sharp mirror / clear glass, 1 = fully rough.
function M.scene_mat_set_roughness(scene, id, rough)
	ok(C.opdk_scene_mat_set_roughness(H(scene), I(id), rough))
end
--- Optional albedo texture (a RegisterTexture id), sampled by uv. -1 = none.
function M.scene_mat_set_texture(scene, id, tex_id)
	ok(C.opdk_scene_mat_set_texture(H(scene), I(id), I(tex_id)))
end
--- "diffuse" | "metal" | "glass" | "emissive".
function M.scene_mat_set_type(scene, id, type_)
	ok(C.opdk_scene_mat_set_type(H(scene), I(id), S(type_)))
end
--- bracket scenery work during an allocation interval, negative to begin.
function M.scene_measure_residency(scene, adds)
	ok(C.opdk_scene_measure_residency(H(scene), I(adds)))
end
--- Move a post pass to a one-based list position, preserving its phase.
function M.scene_move_post_pass(scene, name, position)
	ok(C.opdk_scene_move_post_pass(H(scene), S(name), I(position)))
end
function M.scene_needs_texture_reload(scene)
	return ok(C.opdk_scene_needs_texture_reload(H(scene))) ~= 0
end
--- Create a material (default: diffuse mid-grey); returns its id.
function M.scene_new_material(scene)
	ok(C.opdk_scene_new_material(H(scene), I4))
	return I4[0]
end
--- Create an empty object; returns its id (0 after Dispose). Visible by default, opaque pass.
function M.scene_new_object(scene)
	ok(C.opdk_scene_new_object(H(scene), I4))
	return I4[0]
end
--- Create a particle system and return its handle (-1 after Dispose).
function M.scene_new_particle_system(scene)
	ok(C.opdk_scene_new_particle_system(H(scene), I4))
	return I4[0]
end
function M.scene_obj_add_quad_flat(scene, id, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3)
	ok(C.opdk_scene_obj_add_quad_flat(H(scene), I(id), x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3))
end
function M.scene_obj_add_quad_tex(scene, id, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3, tex_id, u_max, v_max, shade)
	ok(C.opdk_scene_obj_add_quad_tex(H(scene), I(id), x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3, I(tex_id), u_max, v_max, shade))
end
--- Add a billboarded 2D sprite (2D-in-3D) to an object: an alpha-textured quad of world size w×h standing with its foot at (cx,cy,cz), drawn from the sprite registered as spriteId (RGBA — e.g.
function M.scene_obj_add_sprite(scene, id, cx, cy, cz, w, h, sprite_id, billboard, cutout)
	ok(C.opdk_scene_obj_add_sprite(H(scene), I(id), cx, cy, cz, w, h, I(sprite_id), I(billboard), I(cutout)))
end
--- Add a sprite drawn on an EXPLICIT world quad given by its four corners (winding 0→1→2→3, UVs (0,1)(1,1)(1,0)(0,0)).
function M.scene_obj_add_sprite_quad(scene, id, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3, sprite_id, cutout)
	ok(C.opdk_scene_obj_add_sprite_quad(H(scene), I(id), x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3, I(sprite_id), I(cutout)))
end
function M.scene_obj_add_tri_tex(scene, id, x0, y0, z0, u0, v0, x1, y1, z1, u1, v1, x2, y2, z2, u2, v2, tex_id, shade)
	ok(C.opdk_scene_obj_add_tri_tex(H(scene), I(id), x0, y0, z0, u0, v0, x1, y1, z1, u1, v1, x2, y2, z2, u2, v2, I(tex_id), shade))
end
--- Clear an object's primitives so it can be refilled (kind resets; automatic bounds restart).
function M.scene_obj_begin(scene, id)
	ok(C.opdk_scene_obj_begin(H(scene), I(id)))
end
function M.scene_obj_clear_transform(scene, id)
	ok(C.opdk_scene_obj_clear_transform(H(scene), I(id)))
end
--- Defer an opaque object until after the opaque post chain.
function M.scene_obj_set_after_opaque(scene, id, enabled)
	ok(C.opdk_scene_obj_set_after_opaque(H(scene), I(id), I(enabled)))
end
--- Draws the object's sprites after the post passes: unlit, still depth-tested.
function M.scene_obj_set_after_post(scene, id, on)
	ok(C.opdk_scene_obj_set_after_post(H(scene), I(id), I(on)))
end
--- Axis-aligned bounds in the object's own space (its Transform moves them), used for behind-camera culling, the render distance and depth sorting.
function M.scene_obj_set_bounds(scene, id, min_x, min_y, min_z, max_x, max_y, max_z)
	ok(C.opdk_scene_obj_set_bounds(H(scene), I(id), min_x, min_y, min_z, max_x, max_y, max_z))
end
--- Whether this object casts into the sun shadow map (default true): its billboard sprites, and its quads and triangles when it is lit and opaque.
function M.scene_obj_set_cast_shadow(scene, id, on)
	ok(C.opdk_scene_obj_set_cast_shadow(H(scene), I(id), I(on)))
end
--- Flat albedo OVERRIDE: replace the object's material/texture colour with (r,g,b) before lighting (it still shades). Pass r<0 to clear. Used to recolour a single routed GLB part (e.g. blue cab → red).
function M.scene_obj_set_color(scene, id, r, g, b)
	ok(C.opdk_scene_obj_set_color(H(scene), I(id), r, g, b))
end
--- Per-object GPU depth bias (polygon offset).
function M.scene_obj_set_depth_bias(scene, id, bias)
	ok(C.opdk_scene_obj_set_depth_bias(H(scene), I(id), bias))
end
--- Emissive add for an object's surfaces: col += base * (r,g,b).
function M.scene_obj_set_emissive(scene, id, r, g, b)
	ok(C.opdk_scene_obj_set_emissive(H(scene), I(id), r, g, b))
end
--- Per-pixel Schlick fresnel reflectivity for a screen-tex mirror surface (water): grazing views mirror fully, top-down shows the water colour. f0 ≈ 0.04 for water. Negative disables (legacy per-vertex shade reflectivity).
function M.scene_obj_set_fresnel(scene, id, f0)
	ok(C.opdk_scene_obj_set_fresnel(H(scene), I(id), f0))
end
--- The layers an object is in, one bit each. 1 at first.
function M.scene_obj_set_layers(scene, id, mask)
	ok(C.opdk_scene_obj_set_layers(H(scene), I(id), mask))
end
--- Exempt an object from forward lighting (renders at its baked shade only) — e.g. the voxel torch posts, which are the light sources themselves.
function M.scene_obj_set_lit(scene, id, lit)
	ok(C.opdk_scene_obj_set_lit(H(scene), I(id), I(lit)))
end
--- Meshes of an object by its size in the picture: mesh, size, mesh, size and so on, the finest first.
function M.scene_obj_set_lods(scene, id, lods)
	ok(C.opdk_scene_obj_set_lods(H(scene), I(id), J(lods)))
end
--- Give an object a material: a number or what CreateMaterial returned. -1 or none: none, or what its model file has.
function M.scene_obj_set_material(scene, id, mat_id)
	ok(C.opdk_scene_obj_set_material(H(scene), I(id), I(mat_id)))
end
function M.scene_obj_set_material_material(scene, id, material)
	ok(C.opdk_scene_obj_set_material_material(H(scene), I(id), H(material)))
end
function M.scene_obj_set_material_material_part(scene, id, material, part)
	ok(C.opdk_scene_obj_set_material_material_part(H(scene), I(id), H(material), I(part)))
end
--- The same for one part of a mesh, counted from 0.
function M.scene_obj_set_material_part(scene, id, mat_id, part)
	ok(C.opdk_scene_obj_set_material_part(H(scene), I(id), I(mat_id), I(part)))
end
--- Show a mesh in an object, in place of its primitives. none empties the object.
function M.scene_obj_set_mesh(scene, id, mesh)
	ok(C.opdk_scene_obj_set_mesh(H(scene), I(id), H(mesh)))
end
--- Mark this object as a planar group facing (nx,ny,nz); it's skipped when the camera is on its back side (axis-aligned back-face culling). Pass 0,0,0 to disable.
function M.scene_obj_set_normal(scene, id, nx, ny, nz)
	ok(C.opdk_scene_obj_set_normal(H(scene), I(id), nx, ny, nz))
end
--- Mark an object as an overlay: drawn last, over a freshly-cleared depth buffer, so it always renders on top of the world (first-person weapon viewmodels).
function M.scene_obj_set_overlay(scene, id, on)
	ok(C.opdk_scene_obj_set_overlay(H(scene), I(id), I(on)))
end
--- One value of the material's params for this object alone: 1 to 4 numbers, or a table of them. None: back to the material's.
function M.scene_obj_set_param(scene, id, name, x, y, z, w)
	ok(C.opdk_scene_obj_set_param(H(scene), I(id), S(name), J(x), J(y), J(z), J(w)))
end
--- Place an object relative to another one: its transform counts in the space of parent, and it hides with it. none, 0 or -1: no parent, the object stays where it is.
function M.scene_obj_set_parent(scene, id, parent)
	ok(C.opdk_scene_obj_set_parent(H(scene), I(id), J(parent)))
end
--- pass 0 = opaque (drawn front→back), 1 = transparent (back→front). r,g,b,a is the colour used by flat-quad objects.
function M.scene_obj_set_pass(scene, id, pass, r, g, b, a)
	ok(C.opdk_scene_obj_set_pass(H(scene), I(id), I(pass), r, g, b, I(a)))
end
--- Override opaque alpha until the opaque passes consume it, 255 to reset.
function M.scene_obj_set_post_mask(scene, id, value)
	ok(C.opdk_scene_obj_set_post_mask(H(scene), I(id), I(value)))
end
--- Sample this object's texture by screen pixel instead of UV.
function M.scene_obj_set_screen_tex(scene, id, on)
	ok(C.opdk_scene_obj_set_screen_tex(H(scene), I(id), I(on)))
end
--- Animated distortion of a screen-tex (mirror) surface's sampling — water reflection ripple. amp = max offset in RTT pixels (0 = off), freq = world-space wave frequency, speed = animation rate (uses SetTime's clock).
function M.scene_obj_set_screen_tex_ripple(scene, id, amp, freq, speed)
	ok(C.opdk_scene_obj_set_screen_tex_ripple(H(scene), I(id), amp, freq, speed))
end
--- Scene light share on the object's sprites, 0..1; 0 (default) = own colours.
function M.scene_obj_set_sprite_light(scene, id, amount)
	ok(C.opdk_scene_obj_set_sprite_light(H(scene), I(id), amount))
end
function M.scene_obj_set_sprite_sway(scene, id, amp, speed)
	ok(C.opdk_scene_obj_set_sprite_sway(H(scene), I(id), amp, speed))
end
--- Set the object tag and optional local bounds origin as a fraction of height.
function M.scene_obj_set_style_tag(scene, id, tag, anchor)
	if anchor == nil then anchor = -1 end
	ok(C.opdk_scene_obj_set_style_tag(H(scene), I(id), I(tag), anchor))
end
--- Attach a CUSTOM fragment shader to a screen-tex surface.
function M.scene_obj_set_surface_shader(scene, id, frag_src)
	ok(C.opdk_scene_obj_set_surface_shader(H(scene), I(id), S(frag_src)))
end
--- With options: space = "display" (default) or "linear", what the shader gives.
function M.scene_obj_set_surface_shader_options(scene, id, frag_src, options)
	ok(C.opdk_scene_obj_set_surface_shader_options(H(scene), I(id), S(frag_src), J(options)))
end
--- uTex2 of a custom surface shader; negative = none.
function M.scene_obj_set_surface_texture2(scene, id, tex_id)
	ok(C.opdk_scene_obj_set_surface_texture2(H(scene), I(id), I(tex_id)))
end
--- Terrain program maps for a splat object; negative id = none, both = plain splat shading. Normal RGB = n * 0.5 + 0.5 (y up), tint 128 = unchanged; uv = world xz / mapSize.
function M.scene_obj_set_terrain_maps(scene, id, normal_tex, tint_tex, map_size)
	ok(C.opdk_scene_obj_set_terrain_maps(H(scene), I(id), I(normal_tex), I(tint_tex), map_size))
end
--- TERRAIN SPLAT shading for an object (the terrain floor): the GPU blends four layer textures per PIXEL by the weight sprite (an ARGB image, R/G/B/A = layer 1..4 — see Splatmap.RegisterSprite), so painted paths/beaches feather smoothly instead of cutting at quad edges.
function M.scene_obj_set_terrain_splat(scene, id, splat_sprite_id, tex1, tex2, tex3, tex4, world_w, world_h, uv_scale)
	ok(C.opdk_scene_obj_set_terrain_splat(H(scene), I(id), I(splat_sprite_id), I(tex1), I(tex2), I(tex3), I(tex4), world_w, world_h, uv_scale))
end
--- Per-channel colour multiply for an object's textured surfaces (1,1,1 = none). Cheap way to flash/tint a model (e.g. a hurt enemy red).
function M.scene_obj_set_tint(scene, id, r, g, b)
	ok(C.opdk_scene_obj_set_tint(H(scene), I(id), r, g, b))
end
--- Optional model matrix (Lua table of 16 numbers, row-major). none/empty = identity.
function M.scene_obj_set_transform(scene, id, m)
	ok(C.opdk_scene_obj_set_transform(H(scene), I(id), J(m)))
end
--- Fast per-frame transform setter: 16 row-major doubles, no Lua-table marshaling and no per-call allocation (reuses the object's matrix array). Use this on the hot path instead of Int32,System, which boxes a Table and allocates every call.
function M.scene_obj_set_transform16(scene, id, m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15)
	ok(C.opdk_scene_obj_set_transform16(H(scene), I(id), m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15))
end
--- Scroll an object's texture: uv moves by (du, dv) per second of the shader clock (SetTime), on the textured quads and triangles of both rasterizers. 0, 0 = still (default; non-zero keeps the object out of the static merge).
function M.scene_obj_set_uv_scroll(scene, id, du, dv)
	ok(C.opdk_scene_obj_set_uv_scroll(H(scene), I(id), du, dv))
end
--- Wobble an object's texture (liquids): uv shifts by up to amp along two crossed world-space waves of frequency freq, animated by the shader clock. Per pixel on the GPU, per vertex on the CPU. 0 amplitude = off (default).
function M.scene_obj_set_uv_warp(scene, id, amp, freq)
	ok(C.opdk_scene_obj_set_uv_warp(H(scene), I(id), amp, freq))
end
function M.scene_obj_set_visible(scene, id, v)
	ok(C.opdk_scene_obj_set_visible(H(scene), I(id), I(v)))
end
--- Depth tint for a screen-tex water surface: the per-vertex shade slot (0..1) lerps the under-mirror colour from the object's base colour (shallow) to this deep colour.
function M.scene_obj_set_water_colors(scene, id, dr, dg, db)
	ok(C.opdk_scene_obj_set_water_colors(H(scene), I(id), dr, dg, db))
end
--- X-RAY silhouette for a sprite object: where its billboards are OCCLUDED by world geometry they re-draw as a faint ghost (depth-greater pass at this alpha, 0..1; 0 = off).
function M.scene_obj_set_xray(scene, id, alpha)
	ok(C.opdk_scene_obj_set_xray(H(scene), I(id), alpha))
end
--- Append a flat triangle mesh on a slope. c and s are scaled yaw cosine and sine.
function M.scene_obj_stamp_triangles(scene, id, source, x, y, z, c, s, height, dx, dz, shade)
	ok(C.opdk_scene_obj_stamp_triangles(H(scene), I(id), I(source), x, y, z, c, s, height, dx, dz, shade))
end
--- compact pending uploads and release duplicate preload references under the loading cover.
function M.scene_pack_cold_images(scene)
	ok(C.opdk_scene_pack_cold_images(H(scene)))
end
--- capture only, sample private bytes around one 64 MiB upload and deletion on the render thread.
function M.scene_probe_texture_memory(scene)
	local need = ok(C.opdk_scene_probe_texture_memory(H(scene), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_scene_probe_texture_memory(H(scene), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Project a world point to screen pixels using the scene camera: returns (sx, sy, inFront). inFront is false when the point is behind the near plane.
function M.scene_project(scene, wx, wy, wz)
	ok(C.opdk_scene_project(H(scene), wx, wy, wz, D, D + 1, I4))
	return D[0], D[1], I4[0] ~= 0
end
--- Emit count particles from (x,y,z) in random directions (biased toward dir if its length > 0) at up to speed, with colour jitter and per-particle life variation. A one-call helper for impacts / puffs / muzzle flashes.
function M.scene_ps_burst(scene, id, x, y, z, count, dir_x, dir_y, dir_z, spread, speed, r, g, b, color_jitter, a0, size0, size1, life, life_var, gravity, drag, additive)
	ok(C.opdk_scene_ps_burst(H(scene), I(id), x, y, z, I(count), dir_x, dir_y, dir_z, spread, speed, r, g, b, color_jitter, a0, size0, size1, life, life_var, gravity, drag, I(additive)))
end
--- Remove all live particles from a system.
function M.scene_ps_clear(scene, id)
	ok(C.opdk_scene_ps_clear(H(scene), I(id)))
end
--- Live particle count (e.g. to know when an effect has finished).
function M.scene_ps_count(scene, id)
	ok(C.opdk_scene_ps_count(H(scene), I(id), I4))
	return I4[0]
end
--- Emit one particle. Colour r,g,b are 0-255; a0 is start opacity 0-1; size0→size1 is the billboard size (world units) over its life; additive!=0 glows (else alpha-blends).
function M.scene_ps_emit(scene, id, x, y, z, vx, vy, vz, r, g, b, a0, size0, size1, life, gravity, drag, additive)
	ok(C.opdk_scene_ps_emit(H(scene), I(id), x, y, z, vx, vy, vz, r, g, b, a0, size0, size1, life, gravity, drag, I(additive)))
end
--- Max live particles a system will hold (default 4000). Raise it for heavy showcases; extra emits beyond the cap are dropped.
function M.scene_ps_set_cap(scene, id, cap)
	ok(C.opdk_scene_ps_set_cap(H(scene), I(id), I(cap)))
end
--- Multiply the light of a system's particles, 0 to 1000 (default 1). Only in scenes with a tone curve, exposure or linear light.
function M.scene_ps_set_gain(scene, id, k)
	ok(C.opdk_scene_ps_set_gain(H(scene), I(id), k))
end
--- Size/fade CURVES for particles emitted next. sizeCurve: 0 linear, 1 ease-out, 2 pop (grow then shrink). fadeCurve: 0 linear, 1 smooth in/out, 2 flash (bright pop, long tail). The flat linear defaults match the old behaviour.
function M.scene_ps_set_next_curves(scene, id, size_curve, fade_curve)
	ok(C.opdk_scene_ps_set_next_curves(H(scene), I(id), I(size_curve), I(fade_curve)))
end
--- Billboard SPIN for particles emitted next: start angle (deg; < 0 = random per particle) + spin rate (deg/s; bursts randomize magnitude ±50% and sign per particle). Tumbling leaves / sakura petals / debris. 0,0 = off (default).
function M.scene_ps_set_next_rotation(scene, id, rot_deg, rot_vel_deg_per_sec)
	ok(C.opdk_scene_ps_set_next_rotation(H(scene), I(id), rot_deg, rot_vel_deg_per_sec))
end
--- Stamp this sprite onto particles emitted next into the system (-1 = flat square).
function M.scene_ps_set_sprite(scene, id, sprite_id)
	ok(C.opdk_scene_ps_set_sprite(H(scene), I(id), I(sprite_id)))
end
--- Advance a system's simulation by dt seconds (gravity, drag, motion, ageing).
function M.scene_ps_update(scene, id, dt)
	ok(C.opdk_scene_ps_update(H(scene), I(id), dt))
end
--- Frees all model textures; only with no model objects left. Register restores them.
function M.scene_purge_model_textures(scene)
	ok(C.opdk_scene_purge_model_textures(H(scene)))
end
--- Make the environment's picture again, a part each frame.
function M.scene_refresh_environment(scene)
	ok(C.opdk_scene_refresh_environment(H(scene)))
end
--- Capture a Texture's pixels as a particle sprite, so any drawn/loaded image can be used as a particle (main-thread; one-off at load).
function M.scene_register_sprite_from_texture(scene, sprite_id, tex)
	ok(C.opdk_scene_register_sprite_from_texture(H(scene), I(sprite_id), H(tex)))
end
function M.scene_register_texture(scene, id, pixels, w, h)
	ok(C.opdk_scene_register_texture(H(scene), I(id), J(pixels), I(w), I(h)))
end
--- Register a texture for the rasterizer from an existing Texture by reading its pixels back from the GPU (alpha is dropped — the rasterizer treats textures as opaque). One-off cost; call at load time, not per frame.
function M.scene_register_texture_from_image(scene, id, tex)
	ok(C.opdk_scene_register_texture_from_image(H(scene), I(id), H(tex)))
end
--- Register texture id as a recolour of the registered texture srcId: every texel takes the colour (r, g, b 0..255) scaled by how bright it is against the source's average, so the grain stays and the average becomes the colour.
function M.scene_register_texture_tinted(scene, id, src_id, r, g, b)
	ok(C.opdk_scene_register_texture_tinted(H(scene), I(id), I(src_id), I(r), I(g), I(b)))
end
--- Reads the file of a material and its pictures again. False when the file is missing.
function M.scene_reload_material(scene, material)
	return ok(C.opdk_scene_reload_material(H(scene), H(material))) ~= 0
end
--- Delete a pass and its inputs.
function M.scene_remove_post_pass(scene, name)
	ok(C.opdk_scene_remove_post_pass(H(scene), S(name)))
end
--- Clear depth (raster) / reset accumulation (raytrace) as needed, then render every visible object with the active renderer. Does not touch the colour buffer's background (draw your sky/clear first) and does not Upload (call Upload after).
function M.scene_render(scene)
	ok(C.opdk_scene_render(H(scene)))
end
function M.scene_render_view(scene, tex_id, cx, cy, cz, yaw_deg, pitch_deg, fov_deg, clr, clg, clb, flip_x)
	ok(C.opdk_scene_render_view(H(scene), I(tex_id), cx, cy, cz, yaw_deg, pitch_deg, fov_deg, I(clr), I(clg), I(clb), I(flip_x)))
end
--- Render the scene from any camera into texture texId (reduced res per SetReflectionScale), for portals, mirrors and monitors.
function M.scene_render_view_ex(scene, tex_id, ex, ey, ez, fx, fy, fz, ux, uy, uz, fov_deg, mirrored, cpx, cpy, cpz, cnx, cny, cnz, sx0, sy0, sx1, sy1, clr, clg, clb)
	ok(C.opdk_scene_render_view_ex(H(scene), I(tex_id), ex, ey, ez, fx, fy, fz, ux, uy, uz, fov_deg, I(mirrored), cpx, cpy, cpz, cnx, cny, cnz, sx0, sy0, sx1, sy1, I(clr), I(clg), I(clb)))
end
--- Render the scene's TRUE planar reflection about the plane through (px,py,pz) with normal (nx,ny,nz) into texture texId (reduced res per SetReflectionScale).
function M.scene_render_view_reflect(scene, tex_id, px, py, pz, nx, ny, nz, clr, clg, clb)
	ok(C.opdk_scene_render_view_reflect(H(scene), I(tex_id), px, py, pz, nx, ny, nz, I(clr), I(clg), I(clb)))
end
--- Global ambient light (linear, added to every lit face so nothing is pure black).
function M.scene_set_ambient(scene, r, g, b)
	ok(C.opdk_scene_set_ambient(H(scene), r, g, b))
end
--- Less ambient light in corners, for materials: radius (world units), strength, quality, plain = also for lit objects without a material. none or false: off.
function M.scene_set_ambient_occlusion(scene, options)
	ok(C.opdk_scene_set_ambient_occlusion(H(scene), J(options)))
end
--- Edge smoothing: false or "none", true or "fxaa", "msaa2", "msaa4", "taa". sharpness 0 to 1, for "taa". Returns the mode in use.
function M.scene_set_antialias(scene, mode, sharpness)
	if sharpness == nil then sharpness = 0.3 end
	local need = ok(C.opdk_scene_set_antialias(H(scene), J(mode), sharpness, buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_scene_set_antialias(H(scene), J(mode), sharpness, buffer, room)) end
	return ffi.string(buffer, need)
end
--- No effect: models are always packed.
function M.scene_set_bind_props(scene, enabled)
	ok(C.opdk_scene_set_bind_props(H(scene), I(enabled)))
end
--- Clear to black and suspend the GPU sky until restored or replaced. Off by default.
function M.scene_set_black_sky(scene, on)
	ok(C.opdk_scene_set_black_sky(H(scene), I(on)))
end
--- Look direction in degrees. Yaw turns about +Y; +pitch looks up (clamped ±89.9). Rebuilds the right/up/forward basis used by the rasterizer and Project.
function M.scene_set_camera_angles(scene, yaw_deg, pitch_deg)
	ok(C.opdk_scene_set_camera_angles(H(scene), yaw_deg, pitch_deg))
end
--- Far plane in world units, up to 100000. 0 = automatic.
function M.scene_set_camera_far(scene, distance)
	ok(C.opdk_scene_set_camera_far(H(scene), distance))
end
--- Vertical field of view in degrees; updates the projection scale.
function M.scene_set_camera_fov(scene, fov_deg)
	ok(C.opdk_scene_set_camera_fov(H(scene), fov_deg))
end
--- The layers the camera and the views show. All at first.
function M.scene_set_camera_layers(scene, mask)
	ok(C.opdk_scene_set_camera_layers(H(scene), mask))
end
--- Near clip plane (camera-space z, at least 0.01: a nearer plane leaves the 24-bit depth buffer almost no precision a few units away).
function M.scene_set_camera_near(scene, near_z)
	ok(C.opdk_scene_set_camera_near(H(scene), near_z))
end
--- Orthographic view, height in world units from the bottom to the top of the picture. 0 = perspective.
function M.scene_set_camera_ortho(scene, height)
	ok(C.opdk_scene_set_camera_ortho(H(scene), height))
end
--- Eye position in world space.
function M.scene_set_camera_position(scene, x, y, z)
	ok(C.opdk_scene_set_camera_position(H(scene), x, y, z))
end
--- Tilt the camera about its view axis, in degrees, clockwise when positive. SetCameraAngles keeps it.
function M.scene_set_camera_roll(scene, deg)
	ok(C.opdk_scene_set_camera_roll(H(scene), deg))
end
function M.scene_set_color(scene, r, g, b)
	ok(C.opdk_scene_set_color(H(scene), r, g, b))
end
--- Colour grade folded into the diorama post pass: exposure multiply + per-channel tint (day/night mood — dusk oranges, night blues). 1,1,1,1 = neutral. Needs SetDiorama on.
function M.scene_set_color_grade(scene, exposure, r, g, b)
	ok(C.opdk_scene_set_color_grade(H(scene), exposure, r, g, b))
end
--- Short sun shadows where things touch: length and thickness (world units), strength, quality, plain as in SetAmbientOcclusion. none or false: off.
function M.scene_set_contact_shadows(scene, options)
	ok(C.opdk_scene_set_contact_shadows(H(scene), J(options)))
end
--- diorama 'diorama' post grade (GPU rasterizer): a cheap screen-space tilt-shift (sharp middle band, blur to the top/bottom) + saturation/contrast/vignette + bloom.
function M.scene_set_diorama(scene, on, tilt, sat, vig, bloom)
	if bloom == nil then bloom = 0 end
	ok(C.opdk_scene_set_diorama(H(scene), I(on), tilt, sat, vig, bloom))
end
--- Deprecated no-op (the old distance blur). Kept so older scripts don't break — use SetDiorama.
function M.scene_set_distance_blur(scene, on, near_z, far_z)
	ok(C.opdk_scene_set_distance_blur(H(scene), I(on), near_z, far_z))
end
--- Specialize dry terrain without clip planes.
function M.scene_set_dry_terrain(scene, on)
	ok(C.opdk_scene_set_dry_terrain(H(scene), I(on)))
end
--- Light materials from a picture of the surroundings, none = off.
function M.scene_set_environment(scene, options)
	ok(C.opdk_scene_set_environment(H(scene), J(options)))
end
--- A number: multiply the light before the tone curve, 0 to 1000, 1 = off. A table: follow the brightness of the picture; it changes the settings it names: auto, min, max, key, speed, bias.
function M.scene_set_exposure(scene, value)
	ok(C.opdk_scene_set_exposure(H(scene), J(value)))
end
--- Distance fog: pixels fade to (r,g,b) (0-255) between camera depths start and end. on=false disables.
function M.scene_set_fog(scene, on, r, g, b, start, end_)
	ok(C.opdk_scene_set_fog(H(scene), I(on), r, g, b, start, end_))
end
--- Fog colour by view direction, slot 0..5; slot 0 w above 0 = on.
function M.scene_set_fog_sky(scene, slot, x, y, z, w)
	ok(C.opdk_scene_set_fog_sky(H(scene), I(slot), x, y, z, w))
end
--- drop CPU pixels two frames after GPU upload at or above minPixels (0 disables). reload on renderer switch.
function M.scene_set_gpu_only_pixels(scene, min_pixels)
	ok(C.opdk_scene_set_gpu_only_pixels(H(scene), I(min_pixels)))
end
--- Measure the GPU time of each render pass, read some frames later without waiting. Off by default; needs a driver with timer queries.
function M.scene_set_gpu_timers(scene, on)
	ok(C.opdk_scene_set_gpu_timers(H(scene), I(on)))
end
--- Reject empty and offscreen grass cards before shading. Off by default.
function M.scene_set_grass_bounds(scene, on)
	ok(C.opdk_scene_set_grass_bounds(H(scene), I(on)))
end
--- Skip empty first-layer grass cells using the bound terrain splat. Pass none to disable.
function M.scene_set_grass_cells(scene, layers)
	ok(C.opdk_scene_set_grass_cells(H(scene), H(layers)))
end
--- Share ambient and rim lighting across each rooted grass card.
function M.scene_set_grass_light(scene, on)
	ok(C.opdk_scene_set_grass_light(H(scene), I(on)))
end
--- Trim transparent margins on rooted grass. Enable before uploading the atlas.
function M.scene_set_grass_trim(scene, on)
	ok(C.opdk_scene_set_grass_trim(H(scene), I(on)))
end
--- Set the cast-shadow light for ground-flat sprites (billboard mode 3): the horizontal direction the silhouette stretches in (dx,dz) and a length scale (≈ 1/tan(sun elevation)).
function M.scene_set_ground_sprite_light(scene, dx, dz, len_scale)
	ok(C.opdk_scene_set_ground_sprite_light(H(scene), dx, dz, len_scale))
end
--- scale receiver offsets by texel size and blend grass with terrain, both off by default.
function M.scene_set_ground_style(scene, ground_shadows, blend_grass)
	ok(C.opdk_scene_set_ground_style(H(scene), I(ground_shadows), I(blend_grass)))
end
--- Fog that thins with height, on top of SetFog. Keys not named keep their value; none or false: off.
function M.scene_set_height_fog(scene, values)
	ok(C.opdk_scene_set_height_fog(H(scene), J(values)))
end
--- opt in to worker reloads, one outdoor retry per cover and sprite preloading.
function M.scene_set_image_streaming(scene, stream, retry, warm)
	ok(C.opdk_scene_set_image_streaming(H(scene), I(stream), I(retry), I(warm)))
end
--- No effect: models are always packed.
function M.scene_set_indexed_props(scene, enabled)
	ok(C.opdk_scene_set_indexed_props(H(scene), I(enabled)))
end
--- Batch matching opaque bind poses in the extended world pass. Opt in before the first render.
function M.scene_set_instance_props(scene, enabled)
	ok(C.opdk_scene_set_instance_props(H(scene), I(enabled)))
end
--- Limits of the lamp shadows: tiles (0 = none, a spot takes one, a point lamp six), size of the atlas, perFrame, softness, lightSize, contact. none: by the 3D quality.
function M.scene_set_lamp_shadows(scene, value)
	ok(C.opdk_scene_set_lamp_shadows(H(scene), J(value)))
end
--- update one light by zero-based insertion index since the last clear.
function M.scene_set_light_color(scene, index, r, g, b, intensity)
	ok(C.opdk_scene_set_light_color(H(scene), I(index), r, g, b, intensity))
end
--- Per-cell ranged point lights for terrain, EXT world program and grass tile. Off by default. Exact up to 8 lights per 8-unit cell.
function M.scene_set_light_grid(scene, on)
	ok(C.opdk_scene_set_light_grid(H(scene), I(on)))
end
--- Enable/disable the rasterizer's forward lighting (off by default; the raytracer has its own lighting). When on, faces are lit by the ambient + sun + point lights.
function M.scene_set_lighting(scene, on)
	ok(C.opdk_scene_set_lighting(H(scene), I(on)))
end
--- Light in linear light instead of display values. Light and glow numbers then count as linear. Off by default.
function M.scene_set_linear_light(scene, on)
	ok(C.opdk_scene_set_linear_light(H(scene), I(on)))
end
--- Fit and reuse the grid for bounded light sets. Off by default.
function M.scene_set_local_light_cells(scene, on)
	ok(C.opdk_scene_set_local_light_cells(H(scene), I(on)))
end
--- Count files whose path contains pathPart under their own keys in the memory reports. none removes the group.
function M.scene_set_memory_group(scene, name, path_part)
	ok(C.opdk_scene_set_memory_group(H(scene), S(name), S(path_part)))
end
--- opt in to file pixel release, fitted model arrays, upload trimming and map cache cleanup.
function M.scene_set_memory_options(scene, pixels, models, uploads, maps)
	ok(C.opdk_scene_set_memory_options(H(scene), I(pixels), I(models), I(uploads), I(maps)))
end
--- Join consecutive see-through quads with matching render state. On by default, same picture.
function M.scene_set_merge_quads(scene, enabled)
	ok(C.opdk_scene_set_merge_quads(H(scene), I(enabled)))
end
--- Choose the renderer: "raster" (default) or "raytrace"/"rt" (path tracer). Switching drops any cached/accumulated state.
function M.scene_set_mode(scene, mode)
	ok(C.opdk_scene_set_mode(H(scene), S(mode)))
end
--- Blur along the motion of camera and objects: amount = share of the way in 1/60 s, length = longest blur as a share of the picture's height, quality. none or false: off.
function M.scene_set_motion_blur(scene, options)
	ok(C.opdk_scene_set_motion_blur(H(scene), J(options)))
end
function M.scene_set_opacity(scene, o)
	ok(C.opdk_scene_set_opacity(H(scene), o))
end
--- park reloadable outdoor images while their layers are hidden, restoring under cover.
function M.scene_set_outdoor_images(scene, visible)
	ok(C.opdk_scene_set_outdoor_images(H(scene), I(visible)))
end
--- Toon OUTLINE for the rendered scene: silhouette ink of the given colour and pixel thickness with an anti-aliased rim. GPU scenes run it as a post shader; CPU scenes fall back to ApplyOutline after the raster. 0 thickness = off.
function M.scene_set_outline(scene, r, g, b, thickness_px)
	ok(C.opdk_scene_set_outline(H(scene), I(r), I(g), I(b), thickness_px))
end
--- Bind a registered texture to one post sampler, negative to detach.
function M.scene_set_pass_texture(scene, pass, name, texture)
	ok(C.opdk_scene_set_pass_texture(H(scene), S(pass), S(name), I(texture)))
end
--- Set a named float or vector on one post pass.
function M.scene_set_pass_uniform(scene, pass, name, x, y, z, w)
	if y == nil then y = 0/0 end
	if z == nil then z = 0/0 end
	if w == nil then w = 0/0 end
	ok(C.opdk_scene_set_pass_uniform(H(scene), S(pass), S(name), x, y, z, w))
end
--- The same from a table: source, phase, blend, scale, output (a target), inputs {sampler = target}, space ("display" or "linear"), uniforms {name = number or table}.
function M.scene_set_post_pass(scene, name, options)
	ok(C.opdk_scene_set_post_pass(H(scene), S(name), J(options)))
end
--- Add or replace a named full-screen shader at the opaque or final scene boundary.
function M.scene_set_post_pass_5(scene, name, source, scale, blend, phase)
	if scale == nil then scale = 1 end
	if blend == nil then blend = "replace" end
	if phase == nil then phase = "final" end
	ok(C.opdk_scene_set_post_pass_5(H(scene), S(name), S(source), scale, S(blend), S(phase)))
end
--- Attach a CUSTOM full-screen post-process fragment shader (GPU rasterizer).
function M.scene_set_post_shader(scene, frag_src)
	ok(C.opdk_scene_set_post_shader(H(scene), S(frag_src)))
end
--- Set uUser[slot] (slot 0..3) for the custom post shader.
function M.scene_set_post_uniform(scene, slot, x, y, z, w)
	ok(C.opdk_scene_set_post_uniform(H(scene), I(slot), x, y, z, w))
end
--- Debug GPU timing: glFinish after each Render pass, durations for GetProfile. Off by default.
function M.scene_set_profile(scene, on)
	ok(C.opdk_scene_set_profile(H(scene), I(on)))
end
--- true (default): SetProfile waits for the GPU per pass; false: CPU submit time only.
function M.scene_set_profile_sync(scene, on)
	ok(C.opdk_scene_set_profile_sync(H(scene), I(on)))
end
--- Reuse static model bounds for view and shadow culling. On by default, same picture.
function M.scene_set_prop_bounds(scene, on)
	ok(C.opdk_scene_set_prop_bounds(H(scene), I(on)))
end
--- Rays for one part of the light: "occlusion", "shadow", "lampShadow", "reflection" or "bounce". Options: quality, budgetMs and those of the effect. none or false: off. Without compute shaders nothing changes.
function M.scene_set_ray_effect(scene, effect, options)
	ok(C.opdk_scene_set_ray_effect(H(scene), S(effect), J(options)))
end
--- One path tracer setting.
function M.scene_set_raytrace_setting(scene, name, value)
	ok(C.opdk_scene_set_raytrace_setting(H(scene), S(name), J(value)))
end
--- Route Int32,System re-renders through the GPU off-screen pass instead of the CPU rasterizer (much faster; each texId gets its own FBO). Off by default — existing stages keep the proven CPU path; the OWM3d water opts in.
function M.scene_set_reflection_gpu(scene, on)
	ok(C.opdk_scene_set_reflection_gpu(H(scene), I(on)))
end
--- Resolution of reflection/portal re-renders relative to the main view: 0=full, 1=half (default, ¼ the work), 2=quarter (1/16). Higher = faster, blockier reflections.
function M.scene_set_reflection_scale(scene, shift)
	ok(C.opdk_scene_set_reflection_scale(H(scene), I(shift)))
end
--- Bound a GPU mirror to a normalized top-left rectangle. Full screen disables it.
function M.scene_set_reflection_window(scene, left, top, right, bottom)
	ok(C.opdk_scene_set_reflection_window(H(scene), left, top, right, bottom))
end
--- Cull objects whose bounds lie entirely beyond this distance from the camera (0 = unlimited). Lowers the drawn geometry for big worlds.
function M.scene_set_render_distance(scene, d)
	ok(C.opdk_scene_set_render_distance(H(scene), d))
end
--- Render the 3D view at scale (0.25 to 1) of its usual pixel size (the size the scene was made with, times the game's render scale) and present it at the same logical size, upscaled: fewer pixels to fill on a weak GPU.
function M.scene_set_render_scale(scene, scale, filter, sharpness)
	if sharpness == nil then sharpness = 2 end
	ok(C.opdk_scene_set_render_scale(H(scene), scale, S(filter), sharpness))
end
--- opt in per scene to capture, pose sharing, geometry release, texture sizing and aggressive compaction.
function M.scene_set_residency_options(scene, details, share, release, fit, compact)
	ok(C.opdk_scene_set_residency_options(H(scene), I(details), I(share), I(release), I(fit), I(compact)))
end
--- Specialize dry untagged geometry. Tagged objects use the full program. Off by default.
function M.scene_set_room_shader(scene, on)
	ok(C.opdk_scene_set_room_shader(H(scene), I(on)))
end
--- Use early depth testing for fully opaque room passes. Off by default.
function M.scene_set_room_solids(scene, on)
	ok(C.opdk_scene_set_room_solids(H(scene), I(on)))
end
function M.scene_set_scale(scene, sx, sy)
	ok(C.opdk_scene_set_scale(H(scene), sx, sy))
end
--- Materials reflect what is in the picture, elsewhere the probes and the environment stay: length and thickness (world units), roughness from which on nothing is reflected, strength, quality. Auto is off below "high". none or false: off.
function M.scene_set_screen_reflections(scene, options)
	ok(C.opdk_scene_set_screen_reflections(H(scene), J(options)))
end
--- Half-extent (world units) of the sun shadow map's box around the focus. Smaller = sharper shadows over a tighter area (e.g. small iso maps want ~18); default 60.
function M.scene_set_shadow_area(scene, half)
	ok(C.opdk_scene_set_shadow_area(H(scene), half))
end
--- Sun shadows of the GPU rasterizer in 1 to 4 maps, near ones sharper.
function M.scene_set_shadow_cascades(scene, value)
	ok(C.opdk_scene_set_shadow_cascades(H(scene), J(value)))
end
--- soft: radius in shadow texels (0 = four-tap); fade: fading share of the half extent (0 = hard). Either above 0 uses the EXT world program.
function M.scene_set_shadow_filter(scene, soft, fade)
	ok(C.opdk_scene_set_shadow_filter(H(scene), soft, fade))
end
--- Centre the sun shadow map on this world point (normally the player) each frame, so the limited-coverage depth map always covers the action.
function M.scene_set_shadow_focus(scene, x, y, z)
	ok(C.opdk_scene_set_shadow_focus(H(scene), x, y, z))
end
--- Enable sun shadow MAPPING on the GPU rasterizer: a depth pass from the sun (terrain + objects + the sun-facing character silhouettes) sampled in a SEPARATE lit-shader VARIANT.
function M.scene_set_shadows(scene, on)
	ok(C.opdk_scene_set_shadows(H(scene), I(on)))
end
--- Sky/ambient gradient (linear 0-1 rgb) from horizon-up t** to horizon-down b**, scaled by strength. Lights the path tracer when rays escape; set strength 0 for a black studio.
function M.scene_set_sky(scene, tr, tg, tb, br, bg, bb, strength)
	ok(C.opdk_scene_set_sky(H(scene), tr, tg, tb, br, bg, bb, strength))
end
--- Horizon and zenith colours, 0..1, for surface shaders (uSkyHor, uSkyZen).
function M.scene_set_sky_colors(scene, hr, hg, hb, zr, zg, zb)
	ok(C.opdk_scene_set_sky_colors(H(scene), hr, hg, hb, zr, zg, zb))
end
--- Attach a full-screen SKY fragment shader, drawn into the canvas before the 3D pass (same source rules as System: full GLSL ES 3.00 source, or a main() body that uses the prelude's uRes/uTime/uUser[8] — no uTex; the sky has no input image).
function M.scene_set_sky_shader(scene, frag_src)
	ok(C.opdk_scene_set_sky_shader(H(scene), S(frag_src)))
end
--- With options: space = "display" (default) or "linear", what the shader gives; opaque = true when it always writes alpha 1.
function M.scene_set_sky_shader_options(scene, frag_src, options)
	ok(C.opdk_scene_set_sky_shader_options(H(scene), S(frag_src), J(options)))
end
--- Set uUser[slot] (slot 0..7) for the sky shader.
function M.scene_set_sky_uniform(scene, slot, x, y, z, w)
	ok(C.opdk_scene_set_sky_uniform(H(scene), I(slot), x, y, z, w))
end
--- Sprite filter: "nearest" (default), "linear", "mipmap" (keeps cut-out cover), "aniso".
function M.scene_set_sprite_filter(scene, id, mode)
	ok(C.opdk_scene_set_sprite_filter(H(scene), I(id), S(mode)))
end
--- Sprites nearer than dist dissolve; 0 (default) = off. Above 0 uses the EXT world program.
function M.scene_set_sprite_near_fade(scene, dist)
	ok(C.opdk_scene_set_sprite_near_fade(H(scene), dist))
end
--- bind a foliage normal texture to a sprite, negative or unset disables it.
function M.scene_set_sprite_normal_map(scene, id, normal_id)
	ok(C.opdk_scene_set_sprite_normal_map(H(scene), I(id), I(normal_id)))
end
--- Register a particle sprite from a Lua array of ARGB ints (1-based, length w*h).
function M.scene_set_sprite_rgba(scene, sprite_id, px, w, h)
	ok(C.opdk_scene_set_sprite_rgba(H(scene), I(sprite_id), J(px), I(w), I(h)))
end
--- Replace a lighting function body or the globals for one shader target, empty to reset. shadow false: a Bend hook leaves the shadows where they are.
function M.scene_set_style_hook(scene, target, hook, body, shadow)
	if shadow == nil then shadow = 1 end
	ok(C.opdk_scene_set_style_hook(H(scene), S(target), S(hook), S(body), I(shadow)))
end
--- Bind a registered texture to a lighting sampler, negative to detach.
function M.scene_set_style_texture(scene, name, texture)
	ok(C.opdk_scene_set_style_texture(H(scene), S(name), I(texture)))
end
--- Set a named float or vector shared by the scene's lighting hooks.
function M.scene_set_style_uniform(scene, name, x, y, z, w)
	if y == nil then y = 0/0 end
	if z == nil then z = 0/0 end
	if w == nil then w = 0/0 end
	ok(C.opdk_scene_set_style_uniform(H(scene), S(name), x, y, z, w))
end
--- Directional "sun": (dx,dy,dz) is the direction TO the sun (auto-normalised), colour (r,g,b) × brightness. Cheap — one dot product per face, gated by each face's sky exposure. Animate it for a day/night cycle. Set colour to 0 to disable.
function M.scene_set_sun(scene, dx, dy, dz, r, g, b)
	ok(C.opdk_scene_set_sun(H(scene), dx, dy, dz, r, g, b))
end
--- What bakes hold of the sun: "mixed" (bounced light, default), "baked" (all of it) or "live" (nothing). degrees: its size, softness of baked shadows.
function M.scene_set_sun_mode(scene, mode, degrees)
	if degrees == nil then degrees = 1 end
	ok(C.opdk_scene_set_sun_mode(H(scene), S(mode), degrees))
end
--- Check world-space quad groups before submitting two-texture surfaces. On by default, same picture.
function M.scene_set_surface_bounds(scene, on)
	ok(C.opdk_scene_set_surface_bounds(H(scene), I(on)))
end
--- Set uUser[slot] (slot 0..3) shared by every custom surface shader.
function M.scene_set_surface_uniform(scene, slot, x, y, z, w)
	ok(C.opdk_scene_set_surface_uniform(H(scene), I(slot), x, y, z, w))
end
--- Changes the given values of a terrain, the others stay.
function M.scene_set_terrain(scene, id, values)
	ok(C.opdk_scene_set_terrain(H(scene), I(id), J(values)))
end
--- upload four corners and one normal per terrain cell. off by default.
function M.scene_set_terrain_cells(scene, on)
	ok(C.opdk_scene_set_terrain_cells(H(scene), I(on)))
end
--- Terrain program setting, shared by all terrain objects; shares 0..1.
function M.scene_set_terrain_param(scene, name, x, y, z, w)
	ok(C.opdk_scene_set_terrain_param(H(scene), S(name), x, y, z, w))
end
--- Small opaque textures of one size and filter share an array, for fewer draw calls with merged objects and copies. Off by default.
function M.scene_set_texture_arrays(scene, on)
	ok(C.opdk_scene_set_texture_arrays(H(scene), I(on)))
end
--- Use compressed copies of picture files from this folder, relative to the stage. none turns it off.
function M.scene_set_texture_cache(scene, folder)
	ok(C.opdk_scene_set_texture_cache(H(scene), S(folder)))
end
--- GPU filter: "nearest" (default), "linear", "mipmap" (after registering), "aniso" (8x), "anisoN". Photo textures (wood/plaster/brick) want mipmap; pixel-art stays nearest.
function M.scene_set_texture_filter(scene, id, mode)
	ok(C.opdk_scene_set_texture_filter(H(scene), I(id), S(mode)))
end
--- Limit for the textures of this scene on the card: megabytes (32 to 16384), "auto" by the 3D quality level, none for none.
function M.scene_set_texture_memory(scene, mb)
	ok(C.opdk_scene_set_texture_memory(H(scene), J(mb)))
end
--- Give texture id a normal map: normalId is another registered texture holding a tangent-space normal map in the DirectX convention (green points down the image, like the texture rows).
function M.scene_set_texture_normal_map(scene, id, normal_id)
	ok(C.opdk_scene_set_texture_normal_map(H(scene), I(id), I(normal_id)))
end
--- Number of CPU threads the rasterizer uses (screen split into this many horizontal row bands), at most the processor count. 1 = single-threaded.
function M.scene_set_threads(scene, n)
	ok(C.opdk_scene_set_threads(H(scene), I(n)))
end
--- Shader clock in seconds — drives the screen-tex ripple and the custom post pass (uTime). Feed your stage clock once per frame.
function M.scene_set_time(scene, t)
	ok(C.opdk_scene_set_time(H(scene), t))
end
--- Set the tone curve and keep the other settings: "none" (default), "neutral", "aces", "agx" or "custom".
function M.scene_set_tone_map(scene, curve)
	ok(C.opdk_scene_set_tone_map(H(scene), S(curve)))
end
--- Change the settings the table names: curve, source, bloom, bloomAmount, table, tableSize, tableAmount, hdr, alpha.
function M.scene_set_tone_map_options(scene, options)
	ok(C.opdk_scene_set_tone_map_options(H(scene), J(options)))
end
--- Set uToneUser[slot] (0..3) of a custom curve.
function M.scene_set_tone_uniform(scene, slot, x, y, z, w)
	ok(C.opdk_scene_set_tone_uniform(H(scene), I(slot), x, y, z, w))
end
--- Transforms of many objects: 12 floats each, little-endian, the first three rows of the matrix. ids: list of objects, or the first of objects made one after another.
function M.scene_set_transforms(scene, ids, bytes)
	local bytes, bytes_size = B(bytes)
	ok(C.opdk_scene_set_transforms(H(scene), J(ids), bytes, bytes_size))
end
--- opt in to reusable worker buffers and view-limited sprite warming.
function M.scene_set_travel_streaming(scene, reuse, local_sprites)
	ok(C.opdk_scene_set_travel_streaming(H(scene), I(reuse), I(local_sprites)))
end
--- opt in to view-based uploads, rgba8 reuse and a shared packed image limit in mib (zero disables).
function M.scene_set_upload_options(scene, defer, reuse, packed_mi_b)
	ok(C.opdk_scene_set_upload_options(H(scene), I(defer), I(reuse), I(packed_mi_b)))
end
--- opt in to trimming existing packed images and packing only reloadable sources.
function M.scene_set_upload_options_bound_packed_images(scene, defer, reuse, packed_mi_b, bound_packed_images)
	ok(C.opdk_scene_set_upload_options_bound_packed_images(H(scene), I(defer), I(reuse), I(packed_mi_b), I(bound_packed_images)))
end
--- opt into shared xz gusts (sprite lag in seconds), held flutter, and four-card clusters.
function M.scene_set_vegetation_style(scene, gusts, held_flutter, wind_x, wind_z, clusters)
	if wind_x == nil then wind_x = 0.8 end
	if wind_z == nil then wind_z = 0.6 end
	if clusters == nil then clusters = 0 end
	ok(C.opdk_scene_set_vegetation_style(H(scene), I(gusts), I(held_flutter), wind_x, wind_z, I(clusters)))
end
--- Fog lit by the sun and the lamps, in place of SetHeightFog. Keys not named keep their value; none or false: off.
function M.scene_set_volumetric_fog(scene, values)
	ok(C.opdk_scene_set_volumetric_fog(H(scene), J(values)))
end
--- Global surface wetness 0..1 (rain look): darkens lit diffuse and adds a sun specular sheen. 0 = dry (default, costs nothing).
function M.scene_set_wetness(scene, w)
	ok(C.opdk_scene_set_wetness(H(scene), w))
end
--- Split the world pass into microsecond counters during profiling. Off by default.
function M.scene_set_world_timings(scene, enabled)
	ok(C.opdk_scene_set_world_timings(H(scene), I(enabled)))
end
--- Test silhouettes before grass cards write depth.
function M.scene_set_xray_before_grass(scene, enabled)
	ok(C.opdk_scene_set_xray_before_grass(H(scene), I(enabled)))
end
--- Copy this scene's CURRENT CPU-rendered colour buffer into an independent, standalone texture registered in the global shared-texture store under key, so another stage can draw it later (e.g.
function M.scene_share_canvas_as(scene, key)
	ok(C.opdk_scene_share_canvas_as(H(scene), S(key)))
end
--- True when the GPU renderer will draw the attached sky shader this frame — the stage can skip its 2D gradient fill then.
function M.scene_sky_shader_active(scene)
	return ok(C.opdk_scene_sky_shader_active(H(scene))) ~= 0
end
--- Resume outdoor layers under a loading cover, streaming visible files before TravelImagesReady.
function M.scene_stream_outdoor_images(scene)
	ok(C.opdk_scene_stream_outdoor_images(H(scene)))
end
--- Height of a terrain at a place of the world, none beside it.
function M.scene_terrain_height(scene, id, x, z)
	if ok(C.opdk_scene_terrain_height(H(scene), I(id), x, z, D)) == 0 then return nil end
	return D[0]
end
--- pending image work at a covered transition.
function M.scene_travel_images_ready(scene)
	return ok(C.opdk_scene_travel_images_ready(H(scene))) ~= 0
end
--- Shrinks emptied arrays, then collects above minSlackMb of slack. MB freed; call under a cover.
function M.scene_trim_memory(scene, min_slack_mb)
	ok(C.opdk_scene_trim_memory(H(scene), min_slack_mb, D))
	return D[0]
end
--- Compacting TrimMemory, no threshold: seconds on a paged-out heap, map unload only. MB freed.
function M.scene_trim_memory_compacting(scene)
	ok(C.opdk_scene_trim_memory_compacting(H(scene), D))
	return D[0]
end
--- Forget a registered particle/billboard sprite (CPU pixels + GPU upload).
function M.scene_unregister_sprite(scene, id)
	ok(C.opdk_scene_unregister_sprite(H(scene), I(id)))
end
--- Forget a registered texture: frees the CPU pixel copy, its filter and normal map, the GPU upload and any reflection RTT target bound to this id. Sampling it afterwards draws nothing until it is re-registered.
function M.scene_unregister_texture(scene, id)
	ok(C.opdk_scene_unregister_texture(H(scene), I(id)))
end
--- Moves every emitter on by dt seconds.
function M.scene_update_emitters(scene, dt)
	ok(C.opdk_scene_update_emitters(H(scene), dt))
end
function M.scene_upload(scene)
	ok(C.opdk_scene_upload(H(scene)))
end
--- Start building the scene's shaders; returns the number still pending. Call until 0.
function M.scene_warm(scene)
	ok(C.opdk_scene_warm(H(scene), I4))
	return I4[0]
end
--- Load a list ahead: {model = path, options = {}}, {texture = id}, {mesh = mesh}, {object = id} or {bake = bake} each. Returns the number of open items. Call WarmProgress every frame until it returns 1.
function M.scene_warm_items(scene, items)
	ok(C.opdk_scene_warm_items(H(scene), J(items), I4))
	return I4[0]
end
--- Done share of the last Warm, 0..1. Also moves the work on: call every frame.
function M.scene_warm_progress(scene)
	ok(C.opdk_scene_warm_progress(H(scene), D))
	return D[0]
end
--- Compile the requested room and surface programs during a loading cover.
function M.scene_warm_room_programs(scene, world, window, shaft, marker)
	ok(C.opdk_scene_warm_room_programs(H(scene), I(world), S(window), S(shaft), S(marker)))
end
--- prepare filtered sprite levels under cover before packing cold pixels.
function M.scene_warm_scene_sprites(scene)
	ok(C.opdk_scene_warm_scene_sprites(H(scene)))
end
--- Compile a surface shader during loading before its first visible draw.
function M.scene_warm_surface(scene, id)
	ok(C.opdk_scene_warm_surface(H(scene), I(id)))
end
--- Project a world point to scene-buffer pixel coords. Returns (x, y, depth); depth is camera-space z — <= 0 means behind the camera / off-screen (ignore x,y then). Lets Lua place 2D overlays (HP bars, markers, a sun sprite) over the 3D view.
function M.scene_world_to_screen(scene, wx, wy, wz)
	ok(C.opdk_scene_world_to_screen(H(scene), wx, wy, wz, D))
	return D[0], D[1], D[2]
end
--- Colour of the empty screen, 0xRRGGBBAA.
function M.set_background(engine, colour)
	ok(C.opdk_set_background(H(engine), colour))
end
function M.set_clipboard(engine, text)
	ok(C.opdk_set_clipboard(H(engine), S(text)))
end
--- Most frames per second without vsync, 0: no limit.
function M.set_frame_limit(engine, limit)
	ok(C.opdk_set_frame_limit(H(engine), I(limit)))
end
--- Changes the language and keeps it in the settings. 0 when there is no such language or it is in use already.
function M.set_language(engine, id)
	return ok(C.opdk_set_language(H(engine), S(id))) ~= 0
end
--- 3D quality: "auto" (by the graphics card), "low", "medium", "high" or "ultra". Scenes made before keep some parts of the old one.
function M.set_quality(engine, quality)
	ok(C.opdk_set_quality(H(engine), S(quality)))
end
--- Settings are written at the end of the program or by opdk_settings_save.
function M.set_setting_number(engine, key, value)
	ok(C.opdk_set_setting_number(H(engine), S(key), value))
end
function M.set_setting_text(engine, key, value)
	ok(C.opdk_set_setting_text(H(engine), S(key), S(value)))
end
--- Game time runs at this speed: 1 normal, 0 stopped.
function M.set_speed(engine, speed)
	ok(C.opdk_set_speed(H(engine), speed))
end
function M.set_title(engine, title)
	ok(C.opdk_set_title(H(engine), S(title)))
end
--- Volume of a group from 0 to 1; "master" for all.
function M.set_volume(engine, group, volume)
	ok(C.opdk_set_volume(H(engine), S(group), volume))
end
function M.set_vsync(engine, on)
	ok(C.opdk_set_vsync(H(engine), I(on)))
end
--- 0 window, 1 fullscreen, 2 borderless.
function M.set_window(engine, kind)
	ok(C.opdk_set_window(H(engine), I(kind)))
end
--- A number of the settings, or the given one.
function M.setting_number(engine, key, otherwise)
	ok(C.opdk_setting_number(H(engine), S(key), otherwise, D))
	return D[0]
end
function M.setting_text(engine, key, otherwise)
	local need = ok(C.opdk_setting_text(H(engine), S(key), S(otherwise), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_setting_text(H(engine), S(key), S(otherwise), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.settings_save(engine)
	ok(C.opdk_settings_save(H(engine)))
end
function M.shape_get_disposed(shape)
	return ok(C.opdk_shape_get_disposed(H(shape))) ~= 0
end
--- What the shader compiler said, "" = nothing yet or no error.
function M.shape_get_error(shape)
	local need = ok(C.opdk_shape_get_error(H(shape), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_shape_get_error(H(shape), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.slider_get_maximum(slider)
	ok(C.opdk_slider_get_maximum(H(slider), D))
	return D[0]
end
function M.slider_get_minimum(slider)
	ok(C.opdk_slider_get_minimum(H(slider), D))
	return D[0]
end
--- 0: any value; the keys then move a twentieth of the way.
function M.slider_get_step(slider)
	ok(C.opdk_slider_get_step(H(slider), D))
	return D[0]
end
--- Written behind the number, such as " %".
function M.slider_get_unit(slider)
	local need = ok(C.opdk_slider_get_unit(H(slider), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_slider_get_unit(H(slider), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.slider_get_value(slider)
	ok(C.opdk_slider_get_value(H(slider), D))
	return D[0]
end
function M.slider_set_maximum(slider, value)
	ok(C.opdk_slider_set_maximum(H(slider), value))
end
function M.slider_set_minimum(slider, value)
	ok(C.opdk_slider_set_minimum(H(slider), value))
end
--- 0: any value; the keys then move a twentieth of the way.
function M.slider_set_step(slider, value)
	ok(C.opdk_slider_set_step(H(slider), value))
end
--- Written behind the number, such as " %".
function M.slider_set_unit(slider, value)
	ok(C.opdk_slider_set_unit(H(slider), S(value)))
end
function M.slider_set_value(slider, value)
	ok(C.opdk_slider_set_value(H(slider), value))
end
function M.sound_get_duration_ms(sound)
	ok(C.opdk_sound_get_duration_ms(H(sound), D))
	return D[0]
end
function M.sound_get_is_playing(sound)
	return ok(C.opdk_sound_get_is_playing(H(sound))) ~= 0
end
function M.sound_get_loaded(sound)
	return ok(C.opdk_sound_get_loaded(H(sound))) ~= 0
end
function M.sound_get_loop(sound)
	return ok(C.opdk_sound_get_loop(H(sound))) ~= 0
end
function M.sound_get_pan(sound)
	ok(C.opdk_sound_get_pan(H(sound), F))
	return F[0]
end
function M.sound_get_path(sound)
	local need = ok(C.opdk_sound_get_path(H(sound), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_sound_get_path(H(sound), buffer, room)) end
	return ffi.string(buffer, need)
end
function M.sound_get_speed(sound)
	ok(C.opdk_sound_get_speed(H(sound), D))
	return D[0]
end
--- Returns the current playback position in milliseconds.
function M.sound_get_timestamp_ms(sound)
	ok(C.opdk_sound_get_timestamp_ms(H(sound), D))
	return D[0]
end
function M.sound_get_volume_percent(sound)
	ok(C.opdk_sound_get_volume_percent(H(sound), D))
	return D[0]
end
function M.sound_is_finished(sound)
	return ok(C.opdk_sound_is_finished(H(sound))) ~= 0
end
--- Loads a sound of the asset folder into a volume group such as "sound" or "music".
function M.sound_load(engine, file, group)
	ok(C.opdk_sound_load(H(engine), S(file), S(group), U8))
	return wrap("sound", U8[0])
end
function M.sound_pause(sound)
	ok(C.opdk_sound_pause(H(sound)))
end
function M.sound_play(sound)
	ok(C.opdk_sound_play(H(sound)))
end
function M.sound_reset(sound)
	ok(C.opdk_sound_reset(H(sound)))
end
function M.sound_resume(sound)
	ok(C.opdk_sound_resume(H(sound)))
end
function M.sound_set_loop(sound, loop)
	ok(C.opdk_sound_set_loop(H(sound), I(loop)))
end
function M.sound_set_pan(sound, panning)
	ok(C.opdk_sound_set_pan(H(sound), panning))
end
--- Sets the playback speed multiplier (1.0 = normal).
function M.sound_set_speed(sound, speed)
	ok(C.opdk_sound_set_speed(H(sound), speed))
end
function M.sound_set_timestamp(sound, ms)
	ok(C.opdk_sound_set_timestamp(H(sound), ms))
end
function M.sound_set_timestamp_ms(sound, ms)
	ok(C.opdk_sound_set_timestamp_ms(H(sound), ms))
end
function M.sound_set_volume(sound, vol)
	ok(C.opdk_sound_set_volume(H(sound), vol))
end
function M.sound_set_volume_percent(sound, vol)
	ok(C.opdk_sound_set_volume_percent(H(sound), vol))
end
function M.sound_start(sound)
	ok(C.opdk_sound_start(H(sound)))
end
function M.sound_stop(sound)
	ok(C.opdk_sound_stop(H(sound)))
end
function M.sphere_collider_get_r(sphere_collider)
	ok(C.opdk_sphere_collider_get_r(H(sphere_collider), D))
	return D[0]
end
function M.sphere_collider_set_r(sphere_collider, value)
	ok(C.opdk_sphere_collider_set_r(H(sphere_collider), value))
end
function M.sphere_collider_set_radius(sphere_collider, r)
	ok(C.opdk_sphere_collider_set_radius(H(sphere_collider), r))
end
function M.splatmap_at(splatmap, ix, iz)
	ok(C.opdk_splatmap_at(H(splatmap), I(ix), I(iz), I4))
	return I4[0]
end
function M.splatmap_h(splatmap)
	ok(C.opdk_splatmap_h(H(splatmap), I4))
	return I4[0]
end
--- Register the weights as an ARGB SPRITE (linear-filtered) so the GPU terrain shader can blend layers per pixel. R,G,B,A = layer 1..4 weight bytes.
function M.splatmap_register_sprite(splatmap, scene, sprite_id)
	ok(C.opdk_splatmap_register_sprite(H(splatmap), H(scene), I(sprite_id)))
end
--- Deterministically drop the buffers (map unload). At returns 1 afterwards.
function M.splatmap_release(splatmap)
	ok(C.opdk_splatmap_release(H(splatmap)))
end
function M.splatmap_w(splatmap)
	ok(C.opdk_splatmap_w(H(splatmap), I4))
	return I4[0]
end
--- Bilinear layer weight (0..1, normalized against the texel's channel sum) at fractional texel coords. layer 1..4.
function M.splatmap_weight(splatmap, layer, fx, fz)
	ok(C.opdk_splatmap_weight(H(splatmap), I(layer), fx, fz, D))
	return D[0]
end
function M.target_get_name(target)
	local need = ok(C.opdk_target_get_name(H(target), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_target_get_name(H(target), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Texture id for objects, surface shaders and SetPassTexture.
function M.target_get_texture(target)
	ok(C.opdk_target_get_texture(H(target), I4))
	return I4[0]
end
--- The text of a key in the language in use, in English, or the key itself. A text inside another one: "menu.start". The first of a list: "tips.1".
function M.text(engine, key)
	local need = ok(C.opdk_text(H(engine), S(key), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_text(H(engine), S(key), buffer, room)) end
	return ffi.string(buffer, need)
end
--- How many texts a list has.
function M.text_count(engine, key)
	return ok(C.opdk_text_count(H(engine), S(key)))
end
--- 1 when a language in use, or English, has this key.
function M.text_exists(engine, key)
	return ok(C.opdk_text_exists(H(engine), S(key))) ~= 0
end
--- Shown while it is empty.
function M.textbox_get_hint(textbox)
	local need = ok(C.opdk_textbox_get_hint(H(textbox), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_textbox_get_hint(H(textbox), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Most letters.
function M.textbox_get_max_length(textbox)
	ok(C.opdk_textbox_get_max_length(H(textbox), I4))
	return I4[0]
end
--- Shows dots.
function M.textbox_get_secret(textbox)
	return ok(C.opdk_textbox_get_secret(H(textbox))) ~= 0
end
--- The keyboard writes into it.
function M.textbox_get_writing(textbox)
	return ok(C.opdk_textbox_get_writing(H(textbox))) ~= 0
end
--- Shown while it is empty.
function M.textbox_set_hint(textbox, value)
	ok(C.opdk_textbox_set_hint(H(textbox), S(value)))
end
--- Most letters.
function M.textbox_set_max_length(textbox, value)
	ok(C.opdk_textbox_set_max_length(H(textbox), I(value)))
end
--- Shows dots.
function M.textbox_set_secret(textbox, value)
	ok(C.opdk_textbox_set_secret(H(textbox), I(value)))
end
--- Game time since the start in seconds.
function M.time(engine)
	ok(C.opdk_time(H(engine), D))
	return D[0]
end
function M.toggle_get_on(toggle)
	return ok(C.opdk_toggle_get_on(H(toggle))) ~= 0
end
function M.toggle_set_on(toggle, value)
	ok(C.opdk_toggle_set_on(H(toggle), I(value)))
end
--- Text typed since the last frame.
function M.typed(engine)
	local need = ok(C.opdk_typed(H(engine), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_typed(H(engine), buffer, room)) end
	return ffi.string(buffer, need)
end
--- Buttons, sliders, lists and so on. Call opdk_ui_update and opdk_ui_draw once per frame.
function M.ui_create(engine)
	ok(C.opdk_ui_create(H(engine), U8))
	return wrap("ui", U8[0])
end
function M.ui_draw(ui)
	ok(C.opdk_ui_draw(H(ui)))
end
--- A window is open, or the mouse is on a panel with a face or on an element to use: a click is not meant for the game.
function M.ui_get_busy(ui)
	return ok(C.opdk_ui_get_busy(H(ui))) ~= 0
end
--- true in the frame in which the cancel key was pressed and closed nothing.
function M.ui_get_cancelled(ui)
	return ok(C.opdk_ui_get_cancelled(H(ui))) ~= 0
end
--- false: the UI is only shown.
function M.ui_get_enabled(ui)
	return ok(C.opdk_ui_get_enabled(H(ui))) ~= 0
end
--- The element the keys go to.
function M.ui_get_focused(ui)
	ok(C.opdk_ui_get_focused(H(ui), U8))
	return wrap("element", U8[0])
end
--- The whole screen, without a face. Elements are made in it or in panels inside.
function M.ui_get_root(ui)
	ok(C.opdk_ui_get_root(H(ui), U8))
	return wrap("panel", U8[0])
end
function M.ui_get_style(ui, name)
	local need = ok(C.opdk_ui_get_style(H(ui), S(name), buffer, room))
	if need >= room then grow(need + 1); need = ok(C.opdk_ui_get_style(H(ui), S(name), buffer, room)) end
	return ffi.string(buffer, need)
end
--- The player writes a text: the keys of the game should wait.
function M.ui_get_writing(ui)
	return ok(C.opdk_ui_get_writing(H(ui))) ~= 0
end
--- Style values as JSON, see Style.
function M.ui_load_style(ui, json)
	ok(C.opdk_ui_load_style(H(ui), S(json)))
end
--- false: the UI is only shown.
function M.ui_set_enabled(ui, value)
	ok(C.opdk_ui_set_enabled(H(ui), I(value)))
end
--- "accent", "#FF8800" for all elements, "button.radius", "30" for buttons.
function M.ui_set_style(ui, name, value)
	ok(C.opdk_ui_set_style(H(ui), S(name), S(value)))
end
--- Input and movement. Clicked and Changed of the elements are those of this frame.
function M.ui_update(ui)
	ok(C.opdk_ui_update(H(ui)))
end
--- A panel in the middle of the screen, shown with its Open. Height 0: as high as its content.
function M.ui_window(ui, title, width, height)
	if height == nil then height = 0 end
	ok(C.opdk_ui_window(H(ui), S(title), width, height, U8))
	return wrap("panel", U8[0])
end
function M.vehicle_add_velocity(vehicle, x, y, z)
	ok(C.opdk_vehicle_add_velocity(H(vehicle), x, y, z))
end
function M.vehicle_add_wheel(vehicle, lx, lz, radius, rest, steered, powered)
	ok(C.opdk_vehicle_add_wheel(H(vehicle), lx, lz, radius, rest, I(steered), I(powered), U8))
	return wrap("wheel", U8[0])
end
function M.vehicle_get_all_grounded(vehicle)
	return ok(C.opdk_vehicle_get_all_grounded(H(vehicle))) ~= 0
end
function M.vehicle_get_body(vehicle)
	ok(C.opdk_vehicle_get_body(H(vehicle), U8))
	return wrap("body", U8[0])
end
function M.vehicle_get_impulse_x(vehicle)
	ok(C.opdk_vehicle_get_impulse_x(H(vehicle), D))
	return D[0]
end
function M.vehicle_get_impulse_z(vehicle)
	ok(C.opdk_vehicle_get_impulse_z(H(vehicle), D))
	return D[0]
end
function M.vehicle_get_max_tilt(vehicle)
	ok(C.opdk_vehicle_get_max_tilt(H(vehicle), D))
	return D[0]
end
function M.vehicle_get_pitch(vehicle)
	ok(C.opdk_vehicle_get_pitch(H(vehicle), D))
	return D[0]
end
function M.vehicle_get_roll(vehicle)
	ok(C.opdk_vehicle_get_roll(H(vehicle), D))
	return D[0]
end
function M.vehicle_get_tilt_ease(vehicle)
	ok(C.opdk_vehicle_get_tilt_ease(H(vehicle), D))
	return D[0]
end
function M.vehicle_get_vx(vehicle)
	ok(C.opdk_vehicle_get_vx(H(vehicle), D))
	return D[0]
end
function M.vehicle_get_vy(vehicle)
	ok(C.opdk_vehicle_get_vy(H(vehicle), D))
	return D[0]
end
function M.vehicle_get_vz(vehicle)
	ok(C.opdk_vehicle_get_vz(H(vehicle), D))
	return D[0]
end
function M.vehicle_get_wheel(vehicle, i)
	ok(C.opdk_vehicle_get_wheel(H(vehicle), I(i), U8))
	return wrap("wheel", U8[0])
end
function M.vehicle_get_x(vehicle)
	ok(C.opdk_vehicle_get_x(H(vehicle), D))
	return D[0]
end
function M.vehicle_get_y(vehicle)
	ok(C.opdk_vehicle_get_y(H(vehicle), D))
	return D[0]
end
function M.vehicle_get_yaw(vehicle)
	ok(C.opdk_vehicle_get_yaw(H(vehicle), D))
	return D[0]
end
function M.vehicle_get_z(vehicle)
	ok(C.opdk_vehicle_get_z(H(vehicle), D))
	return D[0]
end
function M.vehicle_hit_wall(vehicle)
	return ok(C.opdk_vehicle_hit_wall(H(vehicle))) ~= 0
end
function M.vehicle_is_on_floor(vehicle)
	return ok(C.opdk_vehicle_is_on_floor(H(vehicle))) ~= 0
end
function M.vehicle_set_all_grounded(vehicle, value)
	ok(C.opdk_vehicle_set_all_grounded(H(vehicle), I(value)))
end
function M.vehicle_set_body(vehicle, value)
	ok(C.opdk_vehicle_set_body(H(vehicle), H(value)))
end
function M.vehicle_set_capsule(vehicle, half_len)
	ok(C.opdk_vehicle_set_capsule(H(vehicle), half_len))
end
function M.vehicle_set_enabled(vehicle, e)
	ok(C.opdk_vehicle_set_enabled(H(vehicle), I(e)))
end
function M.vehicle_set_forward(vehicle, fx, fz)
	ok(C.opdk_vehicle_set_forward(H(vehicle), fx, fz))
end
function M.vehicle_set_gravity_enabled(vehicle, g)
	ok(C.opdk_vehicle_set_gravity_enabled(H(vehicle), I(g)))
end
function M.vehicle_set_max_tilt(vehicle, value)
	ok(C.opdk_vehicle_set_max_tilt(H(vehicle), value))
end
function M.vehicle_set_pitch(vehicle, value)
	ok(C.opdk_vehicle_set_pitch(H(vehicle), value))
end
function M.vehicle_set_pos(vehicle, x, y, z)
	ok(C.opdk_vehicle_set_pos(H(vehicle), x, y, z))
end
function M.vehicle_set_radius(vehicle, r)
	ok(C.opdk_vehicle_set_radius(H(vehicle), r))
end
function M.vehicle_set_roll(vehicle, value)
	ok(C.opdk_vehicle_set_roll(H(vehicle), value))
end
function M.vehicle_set_tilt_ease(vehicle, value)
	ok(C.opdk_vehicle_set_tilt_ease(H(vehicle), value))
end
function M.vehicle_set_velocity(vehicle, x, y, z)
	ok(C.opdk_vehicle_set_velocity(H(vehicle), x, y, z))
end
function M.vehicle_set_yaw(vehicle, y)
	ok(C.opdk_vehicle_set_yaw(H(vehicle), y))
end
function M.vehicle_update_wheels(vehicle, dt, speed)
	ok(C.opdk_vehicle_update_wheels(H(vehicle), dt, speed))
end
function M.vehicle_wheel_count(vehicle)
	ok(C.opdk_vehicle_wheel_count(H(vehicle), I4))
	return I4[0]
end
--- 1 when all of it was shown.
function M.video_ended(video)
	return ok(C.opdk_video_ended(H(video))) ~= 0
end
--- A video of the asset folder. sound: 1 plays its own sound too. It opens in the background, opdk_video_play starts it. When it can't be played, the other functions give the error.
function M.video_open(engine, file, sound)
	ok(C.opdk_video_open(H(engine), S(file), I(sound), U8))
	return wrap("video", U8[0])
end
function M.video_pause(video)
	ok(C.opdk_video_pause(H(video)))
end
--- The picture of this moment, for opdk_draw_picture. Call it once per frame; 0 until the video is ready.
function M.video_picture(video)
	ok(C.opdk_video_picture(H(video), U8))
	return wrap("picture", U8[0])
end
--- Starts a video, goes on after opdk_video_pause, or starts again after its end.
function M.video_play(video)
	ok(C.opdk_video_play(H(video)))
end
--- speed: 1 normal. volume: 0 to 1, for its own sound.
function M.video_set(video, speed, volume)
	ok(C.opdk_video_set(H(video), speed, volume))
end
function M.video_set_time(video, seconds)
	ok(C.opdk_video_set_time(H(video), seconds))
end
--- Where it is and how long it is, in seconds.
function M.video_time(video)
	ok(C.opdk_video_time(H(video), D, D + 1))
	return D[0], D[1]
end
--- What is drawn next is seen by a camera with x, y in the middle of the screen, until opdk_clear_view.
function M.view(engine, x, y, zoom, angle)
	ok(C.opdk_view(H(engine), x, y, zoom, angle))
end
function M.wheel_get_compression(wheel)
	ok(C.opdk_wheel_get_compression(H(wheel), D))
	return D[0]
end
function M.wheel_get_contact_y(wheel)
	ok(C.opdk_wheel_get_contact_y(H(wheel), D))
	return D[0]
end
function M.wheel_get_grounded(wheel)
	return ok(C.opdk_wheel_get_grounded(H(wheel))) ~= 0
end
function M.wheel_get_lx(wheel)
	ok(C.opdk_wheel_get_lx(H(wheel), D))
	return D[0]
end
function M.wheel_get_lz(wheel)
	ok(C.opdk_wheel_get_lz(H(wheel), D))
	return D[0]
end
function M.wheel_get_powered(wheel)
	return ok(C.opdk_wheel_get_powered(H(wheel))) ~= 0
end
function M.wheel_get_radius(wheel)
	ok(C.opdk_wheel_get_radius(H(wheel), D))
	return D[0]
end
function M.wheel_get_rest(wheel)
	ok(C.opdk_wheel_get_rest(H(wheel), D))
	return D[0]
end
function M.wheel_get_spin(wheel)
	ok(C.opdk_wheel_get_spin(H(wheel), D))
	return D[0]
end
function M.wheel_get_steered(wheel)
	return ok(C.opdk_wheel_get_steered(H(wheel))) ~= 0
end
function M.wheel_is_grounded(wheel)
	return ok(C.opdk_wheel_is_grounded(H(wheel))) ~= 0
end
function M.wheel_set_compression(wheel, value)
	ok(C.opdk_wheel_set_compression(H(wheel), value))
end
function M.wheel_set_contact_y(wheel, value)
	ok(C.opdk_wheel_set_contact_y(H(wheel), value))
end
function M.wheel_set_grounded(wheel, value)
	ok(C.opdk_wheel_set_grounded(H(wheel), I(value)))
end
function M.wheel_set_lx(wheel, value)
	ok(C.opdk_wheel_set_lx(H(wheel), value))
end
function M.wheel_set_lz(wheel, value)
	ok(C.opdk_wheel_set_lz(H(wheel), value))
end
function M.wheel_set_powered(wheel, value)
	ok(C.opdk_wheel_set_powered(H(wheel), I(value)))
end
function M.wheel_set_radius(wheel, value)
	ok(C.opdk_wheel_set_radius(H(wheel), value))
end
function M.wheel_set_rest(wheel, value)
	ok(C.opdk_wheel_set_rest(H(wheel), value))
end
function M.wheel_set_spin(wheel, value)
	ok(C.opdk_wheel_set_spin(H(wheel), value))
end
function M.wheel_set_steered(wheel, value)
	ok(C.opdk_wheel_set_steered(H(wheel), I(value)))
end
function M.world_add_mesh(world, mc)
	ok(C.opdk_world_add_mesh(H(world), H(mc)))
end
function M.world_add_quad(world, ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz)
	ok(C.opdk_world_add_quad(H(world), ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz))
end
function M.world_add_tri(world, ax, ay, az, bx, by, bz, cx, cy, cz)
	ok(C.opdk_world_add_tri(H(world), ax, ay, az, bx, by, bz, cx, cy, cz))
end
function M.world_begin_group(world, id)
	ok(C.opdk_world_begin_group(H(world), I(id)))
end
function M.world_begin_static(world)
	ok(C.opdk_world_begin_static(H(world)))
end
--- Release the static soup NOW (map unload): clears tris + grid AND trims their backing storage, so a 300k-tri terrain's ~30 MB doesn't ride along into the next map (BeginStatic's Clear keeps the capacity).
function M.world_clear_static(world)
	ok(C.opdk_world_clear_static(H(world)))
end
function M.world_end_static(world)
	ok(C.opdk_world_end_static(H(world)))
end
--- fit the static triangle buffer after a map build, under cover.
function M.world_fit_static_triangles(world)
	ok(C.opdk_world_fit_static_triangles(H(world)))
end
function M.world_get_floor_max_y(world)
	ok(C.opdk_world_get_floor_max_y(H(world), D))
	return D[0]
end
function M.world_get_gx(world)
	ok(C.opdk_world_get_gx(H(world), D))
	return D[0]
end
function M.world_get_gy(world)
	ok(C.opdk_world_get_gy(H(world), D))
	return D[0]
end
function M.world_get_gz(world)
	ok(C.opdk_world_get_gz(H(world), D))
	return D[0]
end
function M.world_get_level_gap(world)
	ok(C.opdk_world_get_level_gap(H(world), D))
	return D[0]
end
function M.world_get_max_impulse_dv(world)
	ok(C.opdk_world_get_max_impulse_dv(H(world), D))
	return D[0]
end
function M.world_get_restitution(world)
	ok(C.opdk_world_get_restitution(H(world), D))
	return D[0]
end
function M.world_get_slide_iters(world)
	ok(C.opdk_world_get_slide_iters(H(world), I4))
	return I4[0]
end
function M.world_ground_y_at(world, x, start_y, z, reach)
	ok(C.opdk_world_ground_y_at(H(world), x, start_y, z, reach, D))
	return D[0]
end
function M.world_new_box(world, hx, hy, hz, mass)
	ok(C.opdk_world_new_box(H(world), hx, hy, hz, mass, U8))
	return wrap("body", U8[0])
end
function M.world_new_character(world, radius)
	ok(C.opdk_world_new_character(H(world), radius, U8))
	return wrap("body", U8[0])
end
function M.world_new_mesh_collider(world)
	ok(C.opdk_world_new_mesh_collider(H(world), U8))
	return wrap("mesh_collider", U8[0])
end
function M.world_new_rigid(world, radius, mass)
	ok(C.opdk_world_new_rigid(H(world), radius, mass, U8))
	return wrap("body", U8[0])
end
function M.world_new_vehicle(world, radius, mass)
	ok(C.opdk_world_new_vehicle(H(world), radius, mass, U8))
	return wrap("vehicle", U8[0])
end
--- pack a leading regular height grid after static indexing, preserving existing triangle ids.
function M.world_pack_terrain(world, columns, rows, spacing)
	return ok(C.opdk_world_pack_terrain(H(world), I(columns), I(rows), spacing)) ~= 0
end
function M.world_raycast(world, ox, oy, oz, dx, dy, dz, max_dist)
	if ok(C.opdk_world_raycast(H(world), ox, oy, oz, dx, dy, dz, max_dist, D, D + 1, D + 2, D + 3)) == 0 then return nil end
	return D[0], D[1], D[2], D[3]
end
function M.world_remove_body(world, b)
	ok(C.opdk_world_remove_body(H(world), H(b)))
end
--- cache nearby static faces for smooth characters and vertical rays, off by default.
function M.world_set_contact_tiles(world, on)
	ok(C.opdk_world_set_contact_tiles(H(world), I(on)))
end
function M.world_set_floor_max_angle_y(world, y)
	ok(C.opdk_world_set_floor_max_angle_y(H(world), y))
end
function M.world_set_floor_max_y(world, value)
	ok(C.opdk_world_set_floor_max_y(H(world), value))
end
function M.world_set_gravity(world, x, y, z)
	ok(C.opdk_world_set_gravity(H(world), x, y, z))
end
function M.world_set_group_enabled(world, id, on)
	ok(C.opdk_world_set_group_enabled(H(world), I(id), I(on)))
end
function M.world_set_gx(world, value)
	ok(C.opdk_world_set_gx(H(world), value))
end
function M.world_set_gy(world, value)
	ok(C.opdk_world_set_gy(H(world), value))
end
function M.world_set_gz(world, value)
	ok(C.opdk_world_set_gz(H(world), value))
end
function M.world_set_level_gap(world, value)
	ok(C.opdk_world_set_level_gap(H(world), value))
end
function M.world_set_max_impulse_dv(world, value)
	ok(C.opdk_world_set_max_impulse_dv(H(world), value))
end
function M.world_set_restitution(world, value)
	ok(C.opdk_world_set_restitution(H(world), value))
end
function M.world_set_slide_iters(world, value)
	ok(C.opdk_world_set_slide_iters(H(world), I(value)))
end
--- Backing-array capacity of the tri soup — lets the leak test assert ClearStatic's TrimExcess deterministically (process-wide GC.GetTotalMemory is flaky under parallel tests).
function M.world_static_tri_capacity(world)
	ok(C.opdk_world_static_tri_capacity(H(world), I4))
	return I4[0]
end
function M.world_static_tri_count(world)
	ok(C.opdk_world_static_tri_count(H(world), I4))
	return I4[0]
end
function M.world_step(world, dt)
	ok(C.opdk_world_step(H(world), dt))
end
M.animator_attach = choose{ { call = M.animator_attach, sign = { "scene", "number", "json" } }, { call = M.animator_attach_offset, sign = { "scene", "number", "json", "json" } } }
M.animator_clip = choose{ { call = M.animator_clip, sign = {  } }, { call = M.animator_clip_layer, sign = { "number" } } }
M.animator_done = choose{ { call = M.animator_done, sign = {  } }, { call = M.animator_done_layer, sign = { "number" } } }
M.animator_play = choose{ { call = M.animator_play, sign = { "json" } }, { call = M.animator_play_options, sign = { "json", "json" } } }
M.animator_root_motion = choose{ { call = M.animator_root_motion, sign = {  } }, { call = M.animator_root_motion_yaw_deg_scale, sign = { "number", "number" } } }
M.animator_set_joint_matrix = choose{ { call = M.animator_set_joint_matrix, sign = { "json", "json" } }, { call = M.animator_set_joint_matrix_17, sign = { "json", "number", "number", "number", "number", "number", "number", "number", "number", "number", "number", "number", "number", "number", "number", "number", "number" } } }
M.animator_set_root_motion = choose{ { call = M.animator_set_root_motion, sign = { "json" } }, { call = M.animator_set_root_motion_options, sign = { "json", "json" } } }
M.animator_set_time = choose{ { call = M.animator_set_time, sign = { "number" } }, { call = M.animator_set_time_layer, sign = { "number", "number" } } }
M.animator_set_weight = choose{ { call = M.animator_set_weight, sign = { "number", "number" } }, { call = M.animator_set_weight_fade, sign = { "number", "number", "number" } } }
M.animator_stop = choose{ { call = M.animator_stop, sign = {  } }, { call = M.animator_stop_layer, sign = { "number" } }, { call = M.animator_stop_layer_fade, sign = { "number", "number" } } }
M.animator_time = choose{ { call = M.animator_time, sign = {  } }, { call = M.animator_time_layer, sign = { "number" } } }
M.bake_check = choose{ { call = M.bake_check, sign = {  } }, { call = M.bake_check_options, sign = { "json" } } }
M.canvas_fill_capsule = choose{ { call = M.canvas_fill_capsule, sign = { "number", "number", "number", "number", "number", "number", "number", "number", "number" } }, { call = M.canvas_fill_capsule_options, sign = { "number", "number", "number", "number", "number", "number", "number", "number", "number", "json" } } }
M.canvas_fill_ellipse = choose{ { call = M.canvas_fill_ellipse, sign = { "number", "number", "number", "number", "number", "number", "number", "number" } }, { call = M.canvas_fill_ellipse_options, sign = { "number", "number", "number", "number", "number", "number", "number", "number", "json" } } }
M.canvas_fill_polygon = choose{ { call = M.canvas_fill_polygon, sign = { "json", "number", "number", "number", "number" } }, { call = M.canvas_fill_polygon_options, sign = { "json", "number", "number", "number", "number", "json" } } }
M.canvas_fill_round_rect = choose{ { call = M.canvas_fill_round_rect, sign = { "number", "number", "number", "number", "number", "number", "number", "number", "number" } }, { call = M.canvas_fill_round_rect_options, sign = { "number", "number", "number", "number", "number", "number", "number", "number", "number", "json" } } }
M.canvas_fill_triangle = choose{ { call = M.canvas_fill_triangle, sign = { "number", "number", "number", "number", "number", "number", "number", "number", "number", "number" } }, { call = M.canvas_fill_triangle_options, sign = { "number", "number", "number", "number", "number", "number", "number", "number", "number", "number", "json" } } }
M.canvas_upload = choose{ { call = M.canvas_upload, sign = {  } }, { call = M.canvas_upload_options, sign = { "json" } } }
M.decal_set = choose{ { call = M.decal_set, sign = { "json" } }, { call = M.decal_set_key_value, sign = { "text", "json" } } }
M.emitter_set = choose{ { call = M.emitter_set, sign = { "json" } }, { call = M.emitter_set_key_value, sign = { "text", "json" } } }
M.fog_set = choose{ { call = M.fog_set, sign = { "json" } }, { call = M.fog_set_key_value, sign = { "text", "json" } } }
M.light_set = choose{ { call = M.light_set, sign = { "json" } }, { call = M.light_set_key_value, sign = { "text", "json" } } }
M.material_set = choose{ { call = M.material_set, sign = { "json" } }, { call = M.material_set_key_value, sign = { "text", "json" } } }
M.mesh_set_vertices = choose{ { call = M.mesh_set_vertices, sign = { "bytes" } }, { call = M.mesh_set_vertices_from, sign = { "bytes", "number" } } }
M.models_evict = choose{ { call = M.models_evict, sign = { "text" } }, { call = M.models_evict_options, sign = { "text", "json" } } }
M.models_is_ready = choose{ { call = M.models_is_ready, sign = { "text" } }, { call = M.models_is_ready_options, sign = { "text", "json" } } }
M.models_preload = choose{ { call = M.models_preload, sign = { "text" } }, { call = M.models_preload_options, sign = { "text", "json" } } }
M.scatter_set = choose{ { call = M.scatter_set, sign = { "json" } }, { call = M.scatter_set_key_value, sign = { "text", "json" } } }
M.scene_add_box = choose{ { call = M.scene_add_box, sign = { "number", "number", "number", "number", "number", "number", "number" } }, { call = M.scene_add_box_material, sign = { "number", "number", "number", "number", "number", "number", "material" } } }
M.scene_add_plane = choose{ { call = M.scene_add_plane, sign = { "number", "number", "number", "number", "number", "number", "number" } }, { call = M.scene_add_plane_material, sign = { "number", "number", "number", "number", "number", "number", "material" } } }
M.scene_add_sdf = choose{ { call = M.scene_add_sdf, sign = { "text", "number", "number", "number", "number", "number", "number", "number" } }, { call = M.scene_add_sdf_material, sign = { "text", "number", "number", "number", "number", "number", "number", "material" } }, { call = M.scene_add_sdf_shape, sign = { "shape", "number", "number", "number", "number", "number", "number", "number" } }, { call = M.scene_add_sdf_shape_material, sign = { "shape", "number", "number", "number", "number", "number", "number", "material" } } }
M.scene_add_sphere = choose{ { call = M.scene_add_sphere, sign = { "number", "number", "number", "number", "number" } }, { call = M.scene_add_sphere_material, sign = { "number", "number", "number", "number", "material" } } }
M.scene_add_torus = choose{ { call = M.scene_add_torus, sign = { "number", "number", "number", "number", "number", "number", "number" } }, { call = M.scene_add_torus_material, sign = { "number", "number", "number", "number", "number", "number", "material" } } }
M.scene_load_texture = choose{ { call = M.scene_load_texture, sign = { "number", "text" } }, { call = M.scene_load_texture_options, sign = { "number", "text", "json" } } }
M.scene_obj_set_material = choose{ { call = M.scene_obj_set_material, sign = { "number", "number" } }, { call = M.scene_obj_set_material_material, sign = { "number", "material" } }, { call = M.scene_obj_set_material_material_part, sign = { "number", "material", "number" } }, { call = M.scene_obj_set_material_part, sign = { "number", "number", "number" } } }
M.scene_obj_set_surface_shader = choose{ { call = M.scene_obj_set_surface_shader, sign = { "number", "text" } }, { call = M.scene_obj_set_surface_shader_options, sign = { "number", "text", "json" } } }
M.scene_set_post_pass = choose{ { call = M.scene_set_post_pass, sign = { "text", "json" } }, { call = M.scene_set_post_pass_5, sign = { "text", "text", "number", "text", "text" }, least = 2 } }
M.scene_set_sky_shader = choose{ { call = M.scene_set_sky_shader, sign = { "text" } }, { call = M.scene_set_sky_shader_options, sign = { "text", "json" } } }
M.scene_set_tone_map = choose{ { call = M.scene_set_tone_map, sign = { "text" } }, { call = M.scene_set_tone_map_options, sign = { "json" } } }
M.scene_set_upload_options = choose{ { call = M.scene_set_upload_options, sign = { "number", "number", "number" } }, { call = M.scene_set_upload_options_bound_packed_images, sign = { "number", "number", "number", "number" } } }
M.scene_warm = choose{ { call = M.scene_warm, sign = {  } }, { call = M.scene_warm_items, sign = { "json" } } }

return M
