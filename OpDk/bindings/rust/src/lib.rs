//! OpDk for Rust. Made from the sources of the library: changes here are lost.
//!
//! ```no_run
//! let game = opdk::Engine::open(&opdk::Info { id: "hello", width: 640, height: 360, ..Default::default() })?;
//! while game.begin_frame()?.is_some() {
//!     game.draw_circle(320.0, 180.0, 40.0, 0x66CCFFFF)?;
//!     game.end_frame()?;
//! }
//! # Ok::<(), opdk::Error>(())
//! ```
//! Objects such as pictures and scenes are plain numbers inside. They end with [`free`], or all together when the
//! engine is dropped; using one after that is an error, never a crash. Arguments ending in `_json` are options as
//! JSON, `""` for none. Colours are `0xRRGGBBAA`.
#![allow(clippy::too_many_arguments)]

use std::ffi::{c_char, c_void, CStr, CString};
use std::marker::PhantomData;

/// Text of what went wrong.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Error(pub String);
impl std::fmt::Display for Error {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.write_str(&self.0)
    }
}
impl std::error::Error for Error {}
pub type Result<T> = std::result::Result<T, Error>;

fn check(result: i32) -> Result<i32> {
    if result >= 0 {
        return Ok(result);
    }
    unsafe {
        let need = opdk_last_error(std::ptr::null_mut(), 0).max(0) as usize;
        let mut buffer = vec![0u8; need + 1];
        opdk_last_error(buffer.as_mut_ptr() as *mut c_char, buffer.len() as i32);
        buffer.truncate(need);
        Err(Error(String::from_utf8_lossy(&buffer).into_owned()))
    }
}
fn c_text(s: &str) -> Result<CString> {
    CString::new(s).map_err(|_| Error("a text may not hold a zero".into()))
}
fn read(call: impl Fn(*mut c_char, i32) -> i32) -> Result<String> {
    let mut size = 512;
    loop {
        let mut buffer = vec![0u8; size];
        let need = check(call(buffer.as_mut_ptr() as *mut c_char, size as i32))? as usize;
        if need < size {
            buffer.truncate(need);
            return Ok(String::from_utf8_lossy(&buffer).into_owned());
        }
        size = need + 1;
    }
}

macro_rules! handles { ($($name:ident),*) => { $(
    #[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default)]
    #[repr(transparent)]
    pub struct $name(u64);
    impl $name {
        /// Stands for "none" where a call allows it.
        pub const NONE: $name = $name(0);
        /// The number, for `{"opdk": number}` in options.
        pub fn id(self) -> u64 { self.0 }
    }
    impl Handle for $name { fn number(self) -> u64 { self.0 } }
)* } }

/// Everything [`free`] can free.
pub trait Handle {
    fn number(self) -> u64;
}
/// Frees one object; its number is invalid afterwards.
pub fn free(thing: impl Handle) -> Result<()> {
    check(unsafe { opdk_free(thing.number()) }).map(|_| ())
}
pub fn exists(thing: impl Handle) -> bool {
    unsafe { opdk_exists(thing.number()) == 1 }
}
pub fn version() -> &'static str {
    unsafe { CStr::from_ptr(opdk_version()) }.to_str().unwrap_or("")
}
/// The oldest line of the log as "level: text", `None` when there is none.
pub fn next_log() -> Option<String> {
    read(|b, n| unsafe { opdk_next_log(b, n) }).ok().filter(|s| !s.is_empty())
}

/// What the engine needs to know at the start; 0 and "" stand for the usual values.
#[derive(Debug, Clone, Copy, Default)]
pub struct Info<'a> {
    /// Short name without spaces, needed.
    pub id: &'a str,
    pub title: &'a str,
    /// Size the game draws in.
    pub width: i32,
    pub height: i32,
    pub window_width: i32,
    pub window_height: i32,
    /// 0 window, 1 fullscreen, 2 borderless.
    pub window_kind: i32,
    /// 0 the usual one, 1 OpenGL, 2 OpenGL ES, 3 Direct3D 11, 4 Vulkan, 5 Metal.
    pub graphics: i32,
    /// No window on the screen and nothing heard.
    pub hidden: bool,
    pub no_vsync: bool,
    pub frame_limit: i32,
    pub no_sound: bool,
    pub no_network: bool,
    pub asset_folder: &'a str,
    pub user_folder: &'a str,
    pub native_folder: &'a str,
    /// Seconds of every frame whatever the clock says, for tests and recordings.
    pub frame_step: f64,
}

#[repr(C)]
struct RawInfo {
    struct_size: u32,
    width: i32,
    height: i32,
    window_width: i32,
    window_height: i32,
    window_kind: i32,
    graphics: i32,
    hidden: i32,
    no_vsync: i32,
    frame_limit: i32,
    no_sound: i32,
    no_network: i32,
    id: *const c_char,
    title: *const c_char,
    asset_folder: *const c_char,
    user_folder: *const c_char,
    native_folder: *const c_char,
    frame_step: f64,
}

/// A picture on the screen: `Sprite { x: 10.0, ..Sprite::of(picture) }`.
#[repr(C)]
#[derive(Debug, Clone, Copy)]
pub struct Sprite {
    struct_size: u32,
    pub tint: u32,
    pub picture: Picture,
    pub x: f32,
    pub y: f32,
    pub scale_x: f32,
    pub scale_y: f32,
    /// In degrees, counterclockwise.
    pub angle: f32,
    /// Point of the picture that lies on x, y: 0, 0 top left, 0.5, 0.5 centre.
    pub origin_x: f32,
    pub origin_y: f32,
    /// Part of the picture in its pixels, all of it when 0.
    pub part_x: f32,
    pub part_y: f32,
    pub part_width: f32,
    pub part_height: f32,
    /// 0 normal, 1 add, 2 screen, 3 multiply, 4 subtract.
    pub blend: i32,
    /// 1 left and right swapped, 2 top and bottom, 3 both.
    pub flip: i32,
}
impl Sprite {
    pub fn of(picture: Picture) -> Sprite {
        Sprite {
            struct_size: std::mem::size_of::<Sprite>() as u32, tint: 0xFFFFFFFF, picture, x: 0.0, y: 0.0, scale_x: 1.0, scale_y: 1.0,
            angle: 0.0, origin_x: 0.0, origin_y: 0.0, part_x: 0.0, part_y: 0.0, part_width: 0.0, part_height: 0.0, blend: 0, flip: 0,
        }
    }
}

#[link(name = "opdk", kind = "dylib")]
extern "C" {
    fn opdk_version() -> *const c_char;
    fn opdk_last_error(buffer: *mut c_char, size: i32) -> i32;
    fn opdk_next_log(buffer: *mut c_char, size: i32) -> i32;
    fn opdk_free(thing: u64) -> i32;
    fn opdk_exists(thing: u64) -> i32;
    fn opdk_create(info: *const RawInfo, engine: *mut u64) -> i32;
    fn opdk_create_offscreen(info: *const RawInfo, engine: *mut u64) -> i32;
    fn opdk_create_on(info: *const RawInfo, window: *mut c_void, display: *mut c_void, width: i32, height: i32, wayland: i32, engine: *mut u64) -> i32;
    fn opdk_destroy(engine: u64) -> i32;
    fn opdk_begin_frame(engine: u64, dt: *mut f64) -> i32;
    fn opdk_captured(engine: u64, width: *mut i32, height: *mut i32, rgba: *mut u8, size: i32) -> i32;
    fn opdk_draw(engine: u64, sprites: *const Sprite, count: i32) -> i32;
    fn opdk_scene_set_matrices(scene: u64, ids: *const i32, m16: *const f32, count: i32) -> i32;
    fn opdk_body_positions(bodies: *const u64, xyz: *mut f64, count: i32) -> i32;
    fn opdk_next_event(engine: u64, kind: *mut i32) -> i32;
    fn opdk_picture_create(engine: u64, width: i32, height: i32, rgba: *const u8, picture: *mut u64) -> i32;
    fn opdk_file_read(engine: u64, file: *const c_char, buffer: *mut u8, size: i32) -> i32;
}

/// What happened to the window.
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum Event {
    Active,
    Inactive,
    Dropped(String),
    /// Only after `ask_before_closing(1)`.
    CloseRequested,
}

/// The running game, one per program at a time. Stays on the thread that opened it and ends when dropped.
#[derive(Debug)]
pub struct Engine {
    engine: u64,
    _thread: PhantomData<*const ()>,
}
impl Drop for Engine {
    fn drop(&mut self) {
        unsafe { opdk_destroy(self.engine) };
    }
}
impl Engine {
    fn id(&self) -> u64 {
        self.engine
    }
    fn start(info: &Info, open: impl FnOnce(*const RawInfo, *mut u64) -> i32) -> Result<Engine> {
        let texts = [info.id, info.title, info.asset_folder, info.user_folder, info.native_folder];
        let texts = texts.iter().map(|s| c_text(s)).collect::<Result<Vec<_>>>()?;
        let at = |i: usize| if texts[i].as_bytes().is_empty() { std::ptr::null() } else { texts[i].as_ptr() };
        let raw = RawInfo {
            struct_size: std::mem::size_of::<RawInfo>() as u32, width: info.width, height: info.height,
            window_width: info.window_width, window_height: info.window_height, window_kind: info.window_kind, graphics: info.graphics,
            hidden: info.hidden as i32, no_vsync: info.no_vsync as i32, frame_limit: info.frame_limit,
            no_sound: info.no_sound as i32, no_network: info.no_network as i32,
            id: at(0), title: at(1), asset_folder: at(2), user_folder: at(3), native_folder: at(4), frame_step: info.frame_step,
        };
        let mut engine = 0;
        check(open(&raw, &mut engine))?;
        Ok(Engine { engine, _thread: PhantomData })
    }
    /// Opens the window.
    pub fn open(info: &Info) -> Result<Engine> {
        Engine::start(info, |i, e| unsafe { opdk_create(i, e) })
    }
    /// No window: pictures come from [`Engine::captured`].
    pub fn offscreen(info: &Info) -> Result<Engine> {
        Engine::start(info, |i, e| unsafe { opdk_create_offscreen(i, e) })
    }
    /// Draws into a window of the program: HWND and HDC, X11 window and null, or wl_surface and wl_display.
    ///
    /// # Safety
    /// The window has to live as long as the engine.
    pub unsafe fn on_window(info: &Info, window: *mut c_void, display: *mut c_void, width: i32, height: i32, wayland: bool) -> Result<Engine> {
        Engine::start(info, |i, e| unsafe { opdk_create_on(i, window, display, width, height, wayland as i32, e) })
    }
    /// Starts a frame: the seconds of game time since the last one, or `None` when the game wants to end.
    pub fn begin_frame(&self) -> Result<Option<f64>> {
        let mut dt = 0.0;
        Ok((check(unsafe { opdk_begin_frame(self.engine, &mut dt) })? == 1).then_some(dt))
    }
    /// Draws pictures, the first one lowest.
    pub fn draw(&self, sprites: &[Sprite]) -> Result<()> {
        check(unsafe { opdk_draw(self.engine, sprites.as_ptr(), sprites.len() as i32) }).map(|_| ())
    }
    /// Width, height and RGBA bytes of the frame after [`Engine::capture`], `None` when there is none yet.
    pub fn captured(&self) -> Result<Option<(i32, i32, Vec<u8>)>> {
        let (mut w, mut h) = (0, 0);
        let size = check(unsafe { opdk_captured(self.engine, &mut w, &mut h, std::ptr::null_mut(), 0) })?;
        if size == 0 {
            return Ok(None);
        }
        let mut rgba = vec![0u8; size as usize];
        check(unsafe { opdk_captured(self.engine, &mut w, &mut h, rgba.as_mut_ptr(), size) })?;
        Ok(Some((w, h, rgba)))
    }
    pub fn next_event(&self) -> Result<Option<Event>> {
        let mut kind = 0;
        if check(unsafe { opdk_next_event(self.engine, &mut kind) })? == 0 {
            return Ok(None);
        }
        Ok(Some(match kind {
            1 => Event::Active,
            2 => Event::Inactive,
            3 => Event::Dropped(self.event_text()?),
            _ => Event::CloseRequested,
        }))
    }
    /// A picture made of RGBA bytes from the top left.
    pub fn picture_create(&self, width: i32, height: i32, rgba: &[u8]) -> Result<Canvas> {
        if width < 1 || height < 1 || rgba.len() != width as usize * height as usize * 4 {
            return Err(Error("4 bytes are needed for every pixel".into()));
        }
        let mut picture = 0;
        check(unsafe { opdk_picture_create(self.engine, width, height, rgba.as_ptr(), &mut picture) })?;
        Ok(Canvas(picture))
    }
    /// Bytes of a file of the asset folder.
    pub fn file_read(&self, file: &str) -> Result<Vec<u8>> {
        let file = c_text(file)?;
        let size = check(unsafe { opdk_file_read(self.engine, file.as_ptr(), std::ptr::null_mut(), 0) })?;
        let mut bytes = vec![0u8; size as usize];
        check(unsafe { opdk_file_read(self.engine, file.as_ptr(), bytes.as_mut_ptr(), size) })?;
        Ok(bytes)
    }
}
impl Scene {
    /// Places many objects at once: 16 numbers each, row by row.
    pub fn set_matrices(&self, ids: &[i32], matrices: &[[f32; 16]]) -> Result<()> {
        if ids.len() != matrices.len() {
            return Err(Error("one matrix is needed for every object".into()));
        }
        check(unsafe { opdk_scene_set_matrices(self.0, ids.as_ptr(), matrices.as_ptr() as *const f32, ids.len() as i32) }).map(|_| ())
    }
}
impl Body {
    /// Places of many bodies at once.
    pub fn positions(bodies: &[Body]) -> Result<Vec<[f64; 3]>> {
        let mut places = vec![[0.0; 3]; bodies.len()];
        check(unsafe { opdk_body_positions(bodies.as_ptr() as *const u64, places.as_mut_ptr() as *mut f64, bodies.len() as i32) })?;
        Ok(places)
    }
}

handles!(Animator, Bake, BakeJob, Body, BoxCollider, Box, Button, Canvas, Caps, CapsuleCollider, Choice, Collider, Decal, Element, Emitter, Fog, Font, Graph, Heightfield, Image, Impostor, Label, Light, List, Material, MeshCollider, Mesh, Model, ModelLight, ModelMaterial, Panel, Path, Picture, Progress, Ray, Rooms, Scatter, Scene, Shape, Slider, Sound, SphereCollider, Splatmap, Target, Textbox, Toggle, Ui, Vehicle, Video, Wheel, World);

impl From<Canvas> for Picture {
    fn from(x: Canvas) -> Self {
        Picture(x.0)
    }
}
impl From<SphereCollider> for Collider {
    fn from(x: SphereCollider) -> Self {
        Collider(x.0)
    }
}
impl From<BoxCollider> for Collider {
    fn from(x: BoxCollider) -> Self {
        Collider(x.0)
    }
}
impl From<CapsuleCollider> for Collider {
    fn from(x: CapsuleCollider) -> Self {
        Collider(x.0)
    }
}
impl From<Panel> for Element {
    fn from(x: Panel) -> Self {
        Element(x.0)
    }
}
impl From<Label> for Element {
    fn from(x: Label) -> Self {
        Element(x.0)
    }
}
impl From<Button> for Element {
    fn from(x: Button) -> Self {
        Element(x.0)
    }
}
impl From<Toggle> for Element {
    fn from(x: Toggle) -> Self {
        Element(x.0)
    }
}
impl From<Slider> for Element {
    fn from(x: Slider) -> Self {
        Element(x.0)
    }
}
impl From<Choice> for Element {
    fn from(x: Choice) -> Self {
        Element(x.0)
    }
}
impl From<Textbox> for Element {
    fn from(x: Textbox) -> Self {
        Element(x.0)
    }
}
impl From<List> for Element {
    fn from(x: List) -> Self {
        Element(x.0)
    }
}
impl From<Image> for Element {
    fn from(x: Image) -> Self {
        Element(x.0)
    }
}
impl From<Progress> for Element {
    fn from(x: Progress) -> Self {
        Element(x.0)
    }
}

extern "C" {
    fn opdk_action(a0: u64, a1: *const c_char) -> i32;
    fn opdk_animator_add_event(a0: u64, a1: *const c_char, a2: f64, a3: *const c_char) -> i32;
    fn opdk_animator_attach(a0: u64, a1: u64, a2: i32, a3: *const c_char) -> i32;
    fn opdk_animator_attach_offset(a0: u64, a1: u64, a2: i32, a3: *const c_char, a4: *const c_char) -> i32;
    fn opdk_animator_clip(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_animator_clip_layer(a0: u64, a1: i32, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_animator_detach(a0: u64, a1: u64, a2: i32) -> i32;
    fn opdk_animator_done(a0: u64) -> i32;
    fn opdk_animator_done_layer(a0: u64, a1: i32) -> i32;
    fn opdk_animator_joint_matrix(a0: u64, a1: *const c_char, a2: *mut f64) -> i32;
    fn opdk_animator_next_event(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_animator_play(a0: u64, a1: *const c_char) -> i32;
    fn opdk_animator_play_options(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_animator_pose(a0: u64, a1: u64, a2: i32, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64) -> i32;
    fn opdk_animator_root_motion(a0: u64, a1: *mut f64) -> i32;
    fn opdk_animator_root_motion_yaw_deg_scale(a0: u64, a1: f64, a2: f64, a3: *mut f64) -> i32;
    fn opdk_animator_set_joint_matrix(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_animator_set_joint_matrix_17(a0: u64, a1: *const c_char, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64, a9: f64, a10: f64, a11: f64, a12: f64, a13: f64, a14: f64, a15: f64, a16: f64, a17: f64) -> i32;
    fn opdk_animator_set_layer(a0: u64, a1: i32, a2: *const c_char) -> i32;
    fn opdk_animator_set_morph(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_animator_set_root_motion(a0: u64, a1: *const c_char) -> i32;
    fn opdk_animator_set_root_motion_options(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_animator_set_speed(a0: u64, a1: f64) -> i32;
    fn opdk_animator_set_time(a0: u64, a1: f64) -> i32;
    fn opdk_animator_set_time_layer(a0: u64, a1: i32, a2: f64) -> i32;
    fn opdk_animator_set_weight(a0: u64, a1: i32, a2: f64) -> i32;
    fn opdk_animator_set_weight_fade(a0: u64, a1: i32, a2: f64, a3: f64) -> i32;
    fn opdk_animator_stop(a0: u64) -> i32;
    fn opdk_animator_stop_layer(a0: u64, a1: i32) -> i32;
    fn opdk_animator_stop_layer_fade(a0: u64, a1: i32, a2: f64) -> i32;
    fn opdk_animator_time(a0: u64, a1: *mut f64) -> i32;
    fn opdk_animator_time_layer(a0: u64, a1: i32, a2: *mut f64) -> i32;
    fn opdk_animator_update(a0: u64, a1: f64) -> i32;
    fn opdk_any_pressed(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_ask_before_closing(a0: u64, a1: i32) -> i32;
    fn opdk_axis(a0: u64, a1: *const c_char, a2: *mut f32) -> i32;
    fn opdk_bake_check(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_bake_check_options(a0: u64, a1: *const c_char, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_bake_job_progress(a0: u64, a1: *mut f64) -> i32;
    fn opdk_bake_job_save(a0: u64, a1: *const c_char) -> i32;
    fn opdk_bake_job_status(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_bake_job_step(a0: u64, a1: f64) -> i32;
    fn opdk_bake_state(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_bind(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_binding_name(a0: *const c_char, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_bindings(a0: u64, a1: *const c_char, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_body_add_velocity(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_body_get_enabled(a0: u64) -> i32;
    fn opdk_body_get_floor_nx(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_floor_ny(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_floor_nz(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_floor_threshold_ny(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_fwd_x(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_fwd_z(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_half_len(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_hx(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_hy(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_hz(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_imp_x(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_imp_z(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_impulse_x(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_impulse_z(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_layer(a0: u64, a1: *mut i32) -> i32;
    fn opdk_body_get_mask(a0: u64, a1: *mut i32) -> i32;
    fn opdk_body_get_mass(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_on_floor(a0: u64) -> i32;
    fn opdk_body_get_pos(a0: u64, a1: *mut f64, a2: *mut f64, a3: *mut f64) -> i32;
    fn opdk_body_get_radius(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_smooth_contacts(a0: u64) -> i32;
    fn opdk_body_get_snap(a0: u64) -> i32;
    fn opdk_body_get_use_gravity(a0: u64) -> i32;
    fn opdk_body_get_velocity(a0: u64, a1: *mut f64, a2: *mut f64, a3: *mut f64) -> i32;
    fn opdk_body_get_vx(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_vy(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_vz(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_wall_hit(a0: u64) -> i32;
    fn opdk_body_get_wall_nx(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_wall_nz(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_x(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_y(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_get_z(a0: u64, a1: *mut f64) -> i32;
    fn opdk_body_hit_wall(a0: u64) -> i32;
    fn opdk_body_is_on_floor(a0: u64) -> i32;
    fn opdk_body_set_box(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_body_set_capsule(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_collision_layer(a0: u64, a1: i32) -> i32;
    fn opdk_body_set_collision_mask(a0: u64, a1: i32) -> i32;
    fn opdk_body_set_enabled(a0: u64, a1: i32) -> i32;
    fn opdk_body_set_floor_nx(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_floor_ny(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_floor_nz(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_floor_threshold_ny(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_forward(a0: u64, a1: f64, a2: f64) -> i32;
    fn opdk_body_set_fwd_x(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_fwd_z(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_gravity_enabled(a0: u64, a1: i32) -> i32;
    fn opdk_body_set_half_len(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_hx(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_hy(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_hz(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_imp_x(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_imp_z(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_layer(a0: u64, a1: i32) -> i32;
    fn opdk_body_set_mask(a0: u64, a1: i32) -> i32;
    fn opdk_body_set_mass(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_on_floor(a0: u64, a1: i32) -> i32;
    fn opdk_body_set_pos(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_body_set_radius(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_smooth_contacts(a0: u64, a1: i32) -> i32;
    fn opdk_body_set_snap(a0: u64, a1: i32) -> i32;
    fn opdk_body_set_use_gravity(a0: u64, a1: i32) -> i32;
    fn opdk_body_set_velocity(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_body_set_vx(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_vy(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_vz(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_wall_hit(a0: u64, a1: i32) -> i32;
    fn opdk_body_set_wall_nx(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_wall_nz(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_x(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_y(a0: u64, a1: f64) -> i32;
    fn opdk_body_set_z(a0: u64, a1: f64) -> i32;
    fn opdk_body_speed(a0: u64, a1: *mut f64) -> i32;
    fn opdk_box_apply_to(a0: u64, a1: u64) -> i32;
    fn opdk_box_collider_get_hx(a0: u64, a1: *mut f64) -> i32;
    fn opdk_box_collider_get_hy(a0: u64, a1: *mut f64) -> i32;
    fn opdk_box_collider_get_hz(a0: u64, a1: *mut f64) -> i32;
    fn opdk_box_collider_set_half_extents(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_box_collider_set_hx(a0: u64, a1: f64) -> i32;
    fn opdk_box_collider_set_hy(a0: u64, a1: f64) -> i32;
    fn opdk_box_collider_set_hz(a0: u64, a1: f64) -> i32;
    fn opdk_box_corner(a0: u64, a1: f64, a2: f64, a3: f64, a4: i32, a5: i32, a6: i32, a7: *mut f64, a8: *mut f64, a9: *mut f64) -> i32;
    fn opdk_box_get_fwd_x(a0: u64, a1: *mut f64) -> i32;
    fn opdk_box_get_fwd_z(a0: u64, a1: *mut f64) -> i32;
    fn opdk_box_get_hx(a0: u64, a1: *mut f64) -> i32;
    fn opdk_box_get_hy(a0: u64, a1: *mut f64) -> i32;
    fn opdk_box_get_hz(a0: u64, a1: *mut f64) -> i32;
    fn opdk_box_set_forward(a0: u64, a1: f64, a2: f64) -> i32;
    fn opdk_box_set_fwd_x(a0: u64, a1: f64) -> i32;
    fn opdk_box_set_fwd_z(a0: u64, a1: f64) -> i32;
    fn opdk_box_set_hx(a0: u64, a1: f64) -> i32;
    fn opdk_box_set_hy(a0: u64, a1: f64) -> i32;
    fn opdk_box_set_hz(a0: u64, a1: f64) -> i32;
    fn opdk_button_get_picture(a0: u64, a1: *mut u64) -> i32;
    fn opdk_button_set_picture(a0: u64, a1: u64) -> i32;
    fn opdk_canvas_blit_packed(a0: u64, a1: *const c_char, a2: i32) -> i32;
    fn opdk_canvas_clear(a0: u64, a1: i32, a2: i32, a3: i32, a4: i32) -> i32;
    fn opdk_canvas_clear_transparent(a0: u64) -> i32;
    fn opdk_canvas_copy_from(a0: u64, a1: u64) -> i32;
    fn opdk_canvas_extend_edges(a0: u64) -> i32;
    fn opdk_canvas_fill_capsule(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: i32, a7: i32, a8: i32, a9: i32) -> i32;
    fn opdk_canvas_fill_capsule_options(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: i32, a7: i32, a8: i32, a9: i32, a10: *const c_char) -> i32;
    fn opdk_canvas_fill_circle(a0: u64, a1: i32, a2: i32, a3: i32, a4: i32, a5: i32, a6: i32, a7: i32) -> i32;
    fn opdk_canvas_fill_ellipse(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: i32, a6: i32, a7: i32, a8: i32) -> i32;
    fn opdk_canvas_fill_ellipse_options(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: i32, a6: i32, a7: i32, a8: i32, a9: *const c_char) -> i32;
    fn opdk_canvas_fill_polygon(a0: u64, a1: *const c_char, a2: i32, a3: i32, a4: i32, a5: i32) -> i32;
    fn opdk_canvas_fill_polygon_options(a0: u64, a1: *const c_char, a2: i32, a3: i32, a4: i32, a5: i32, a6: *const c_char) -> i32;
    fn opdk_canvas_fill_rect(a0: u64, a1: i32, a2: i32, a3: i32, a4: i32, a5: i32, a6: i32, a7: i32, a8: i32) -> i32;
    fn opdk_canvas_fill_round_rect(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: i32, a7: i32, a8: i32, a9: i32) -> i32;
    fn opdk_canvas_fill_round_rect_options(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: i32, a7: i32, a8: i32, a9: i32, a10: *const c_char) -> i32;
    fn opdk_canvas_fill_triangle(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: i32, a8: i32, a9: i32, a10: i32) -> i32;
    fn opdk_canvas_fill_triangle_options(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: i32, a8: i32, a9: i32, a10: i32, a11: *const c_char) -> i32;
    fn opdk_canvas_get_height(a0: u64, a1: *mut i32) -> i32;
    fn opdk_canvas_get_width(a0: u64, a1: *mut i32) -> i32;
    fn opdk_canvas_paste_texture(a0: u64, a1: u64, a2: i32, a3: i32) -> i32;
    fn opdk_canvas_paste_texture_transformed(a0: u64, a1: u64, a2: i32, a3: i32, a4: f32, a5: f32, a6: *const c_char) -> i32;
    fn opdk_canvas_set_pixel(a0: u64, a1: i32, a2: i32, a3: i32, a4: i32, a5: i32, a6: i32) -> i32;
    fn opdk_canvas_stroke_line(a0: u64, a1: i32, a2: i32, a3: i32, a4: i32, a5: i32, a6: i32, a7: i32, a8: i32, a9: i32) -> i32;
    fn opdk_canvas_upload(a0: u64) -> i32;
    fn opdk_canvas_upload_options(a0: u64, a1: *const c_char) -> i32;
    fn opdk_caps_get_backend(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_caps_get_compute(a0: u64) -> i32;
    fn opdk_caps_get_gpu(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_caps_get_gpu_timer(a0: u64) -> i32;
    fn opdk_caps_get_hdr(a0: u64) -> i32;
    fn opdk_caps_get_level(a0: u64, a1: *mut i32) -> i32;
    fn opdk_caps_get_max_texture(a0: u64, a1: *mut i32) -> i32;
    fn opdk_caps_get_ray_effects(a0: u64) -> i32;
    fn opdk_caps_get_texture_units(a0: u64, a1: *mut i32) -> i32;
    fn opdk_capsule_collider_get_hsx(a0: u64, a1: *mut f64) -> i32;
    fn opdk_capsule_collider_get_hsy(a0: u64, a1: *mut f64) -> i32;
    fn opdk_capsule_collider_get_hsz(a0: u64, a1: *mut f64) -> i32;
    fn opdk_capsule_collider_get_r(a0: u64, a1: *mut f64) -> i32;
    fn opdk_capsule_collider_set_hsx(a0: u64, a1: f64) -> i32;
    fn opdk_capsule_collider_set_hsy(a0: u64, a1: f64) -> i32;
    fn opdk_capsule_collider_set_hsz(a0: u64, a1: f64) -> i32;
    fn opdk_capsule_collider_set_r(a0: u64, a1: f64) -> i32;
    fn opdk_capture(a0: u64) -> i32;
    fn opdk_capture_png(a0: u64, a1: *const c_char) -> i32;
    fn opdk_choice_add(a0: u64, a1: *const c_char) -> i32;
    fn opdk_choice_clear(a0: u64) -> i32;
    fn opdk_choice_get_chosen(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_choice_get_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_choice_get_index(a0: u64, a1: *mut i32) -> i32;
    fn opdk_choice_set_index(a0: u64, a1: i32) -> i32;
    fn opdk_clear_clip(a0: u64) -> i32;
    fn opdk_clear_view(a0: u64) -> i32;
    fn opdk_clip(a0: u64, a1: f32, a2: f32, a3: f32, a4: f32) -> i32;
    fn opdk_clipboard(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_collider_bound_radius(a0: u64, a1: *mut f64) -> i32;
    fn opdk_collider_collide_with(a0: u64, a1: *const c_char) -> i32;
    fn opdk_collider_get_cx(a0: u64, a1: *mut f64) -> i32;
    fn opdk_collider_get_cy(a0: u64, a1: *mut f64) -> i32;
    fn opdk_collider_get_cz(a0: u64, a1: *mut f64) -> i32;
    fn opdk_collider_hits_ray(a0: u64, a1: u64) -> i32;
    fn opdk_collider_raycast(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: *mut f64) -> i32;
    fn opdk_collider_raycast_unit(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: *mut f64) -> i32;
    fn opdk_collider_set_center(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_collider_set_cx(a0: u64, a1: f64) -> i32;
    fn opdk_collider_set_cy(a0: u64, a1: f64) -> i32;
    fn opdk_collider_set_cz(a0: u64, a1: f64) -> i32;
    fn opdk_collider_set_tag(a0: u64, a1: *const c_char) -> i32;
    fn opdk_colliders_box(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: *mut u64) -> i32;
    fn opdk_colliders_capsule(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: *mut u64) -> i32;
    fn opdk_colliders_capsule_y(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: *mut u64) -> i32;
    fn opdk_colliders_ray(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: *mut u64) -> i32;
    fn opdk_colliders_sphere(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: *mut u64) -> i32;
    fn opdk_colour_from_hsv(a0: f32, a1: f32, a2: f32, a3: f32, a4: *mut u32) -> i32;
    fn opdk_colour_lighten(a0: u32, a1: f32, a2: *mut u32) -> i32;
    fn opdk_colour_mix(a0: u32, a1: u32, a2: f32, a3: *mut u32) -> i32;
    fn opdk_colour_saturate(a0: u32, a1: f32, a2: *mut u32) -> i32;
    fn opdk_colour_to_hsv(a0: u32, a1: *mut f32) -> i32;
    fn opdk_decal_set(a0: u64, a1: *const c_char) -> i32;
    fn opdk_decal_set_key_value(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_draw_circle(a0: u64, a1: f32, a2: f32, a3: f32, a4: u32) -> i32;
    fn opdk_draw_frame(a0: u64, a1: f32, a2: f32, a3: f32, a4: f32, a5: f32, a6: u32) -> i32;
    fn opdk_draw_line(a0: u64, a1: f32, a2: f32, a3: f32, a4: f32, a5: f32, a6: u32) -> i32;
    fn opdk_draw_picture(a0: u64, a1: u64, a2: f32, a3: f32) -> i32;
    fn opdk_draw_polygon(a0: u64, a1: *const f32, n1: i32, a2: u32) -> i32;
    fn opdk_draw_rectangle(a0: u64, a1: f32, a2: f32, a3: f32, a4: f32, a5: u32) -> i32;
    fn opdk_draw_ring(a0: u64, a1: f32, a2: f32, a3: f32, a4: f32, a5: u32) -> i32;
    fn opdk_draw_rounded(a0: u64, a1: f32, a2: f32, a3: f32, a4: f32, a5: f32, a6: u32, a7: u32, a8: f32) -> i32;
    fn opdk_draw_scene(a0: u64, a1: u64, a2: f32, a3: f32) -> i32;
    fn opdk_draw_text(a0: u64, a1: u64, a2: *const c_char, a3: f32, a4: f32, a5: u32, a6: u32, a7: *const c_char, a8: f32, a9: f32, a10: f32) -> i32;
    fn opdk_duck(a0: u64, a1: *const c_char, a2: f64, a3: f64) -> i32;
    fn opdk_ease(a0: *const c_char, a1: f64, a2: *mut f64) -> i32;
    fn opdk_element_focus(a0: u64) -> i32;
    fn opdk_element_get_active(a0: u64) -> i32;
    fn opdk_element_get_changed(a0: u64) -> i32;
    fn opdk_element_get_clicked(a0: u64) -> i32;
    fn opdk_element_get_enabled(a0: u64) -> i32;
    fn opdk_element_get_focused(a0: u64) -> i32;
    fn opdk_element_get_glow(a0: u64, a1: *mut f32) -> i32;
    fn opdk_element_get_height(a0: u64, a1: *mut f32) -> i32;
    fn opdk_element_get_hovered(a0: u64) -> i32;
    fn opdk_element_get_kind(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_element_get_name(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_element_get_text(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_element_get_visible(a0: u64) -> i32;
    fn opdk_element_get_width(a0: u64, a1: *mut f32) -> i32;
    fn opdk_element_get_x(a0: u64, a1: *mut f32) -> i32;
    fn opdk_element_get_y(a0: u64, a1: *mut f32) -> i32;
    fn opdk_element_remove(a0: u64) -> i32;
    fn opdk_element_set_enabled(a0: u64, a1: i32) -> i32;
    fn opdk_element_set_height(a0: u64, a1: f32) -> i32;
    fn opdk_element_set_name(a0: u64, a1: *const c_char) -> i32;
    fn opdk_element_set_style(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_element_set_text(a0: u64, a1: *const c_char) -> i32;
    fn opdk_element_set_visible(a0: u64, a1: i32) -> i32;
    fn opdk_element_set_width(a0: u64, a1: f32) -> i32;
    fn opdk_element_set_x(a0: u64, a1: f32) -> i32;
    fn opdk_element_set_y(a0: u64, a1: f32) -> i32;
    fn opdk_element_size(a0: u64, a1: *const c_char, a2: *mut f32) -> i32;
    fn opdk_element_word(a0: u64, a1: *const c_char, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_emitter_clear(a0: u64) -> i32;
    fn opdk_emitter_emit(a0: u64, a1: i32) -> i32;
    fn opdk_emitter_get_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_emitter_get_running(a0: u64) -> i32;
    fn opdk_emitter_move_to(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_emitter_set(a0: u64, a1: *const c_char) -> i32;
    fn opdk_emitter_set_key_value(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_emitter_start(a0: u64) -> i32;
    fn opdk_emitter_stop(a0: u64) -> i32;
    fn opdk_emitter_update(a0: u64, a1: f64) -> i32;
    fn opdk_end_frame(a0: u64) -> i32;
    fn opdk_event_text(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_feed_key(a0: u64, a1: *const c_char, a2: i32) -> i32;
    fn opdk_feed_mouse(a0: u64, a1: f32, a2: f32) -> i32;
    fn opdk_feed_mouse_button(a0: u64, a1: *const c_char, a2: i32) -> i32;
    fn opdk_feed_text(a0: u64, a1: *const c_char) -> i32;
    fn opdk_feed_wheel(a0: u64, a1: f32, a2: f32) -> i32;
    fn opdk_file_exists(a0: u64, a1: *const c_char) -> i32;
    fn opdk_fog_move_to(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_fog_set(a0: u64, a1: *const c_char) -> i32;
    fn opdk_fog_set_key_value(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_font_create(a0: u64, a1: i32, a2: *const c_char, a3: *mut u64) -> i32;
    fn opdk_font_load(a0: u64, a1: *const c_char, a2: i32, a3: *const c_char, a4: *mut u64) -> i32;
    fn opdk_font_measure(a0: u64, a1: *const c_char, a2: *mut f64, a3: *mut f64) -> i32;
    fn opdk_frames_per_second(a0: u64) -> i32;
    fn opdk_graph_add_edge(a0: u64, a1: i32, a2: i32, a3: f64, a4: f64, a5: f64, a6: f64) -> i32;
    fn opdk_graph_add_node(a0: u64, a1: f64, a2: f64, a3: f64, a4: *mut i32) -> i32;
    fn opdk_graph_clear(a0: u64) -> i32;
    fn opdk_graph_find_path(a0: u64, a1: i32, a2: i32, a3: f64, a4: f64, a5: f64, a6: *mut u64) -> i32;
    fn opdk_graph_link(a0: u64, a1: i32, a2: i32, a3: f64, a4: f64, a5: f64, a6: f64) -> i32;
    fn opdk_graph_nearest_node(a0: u64, a1: f64, a2: f64, a3: f64, a4: *mut i32) -> i32;
    fn opdk_graph_node_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_graphics(a0: u64, a1: *mut u64) -> i32;
    fn opdk_has_video(a0: u64) -> i32;
    fn opdk_heightfield_at(a0: u64, a1: i32, a2: i32, a3: *mut f64) -> i32;
    fn opdk_heightfield_h(a0: u64, a1: *mut i32) -> i32;
    fn opdk_heightfield_release(a0: u64) -> i32;
    fn opdk_heightfield_sample(a0: u64, a1: f64, a2: f64, a3: *mut f64) -> i32;
    fn opdk_heightfield_w(a0: u64, a1: *mut i32) -> i32;
    fn opdk_heightmaps_build_terrain(a0: u64, a1: u64, a2: i32, a3: u64, a4: u64, a5: u64, a6: i32, a7: i32, a8: f64, a9: f64, a10: f64, a11: i32, a12: i32, a13: i32, a14: i32, a15: f64, a16: f64, a17: *mut i32) -> i32;
    fn opdk_heightmaps_load(a0: u64, a1: *const c_char, a2: i32, a3: i32, a4: *mut u64) -> i32;
    fn opdk_heightmaps_load_splat(a0: u64, a1: *const c_char, a2: *mut u64) -> i32;
    fn opdk_image_get_picture(a0: u64, a1: *mut u64) -> i32;
    fn opdk_image_set_picture(a0: u64, a1: u64) -> i32;
    fn opdk_impostor_get_material(a0: u64, a1: *mut u64) -> i32;
    fn opdk_impostor_get_ready(a0: u64) -> i32;
    fn opdk_impostor_get_size(a0: u64, a1: *mut i32) -> i32;
    fn opdk_impostor_get_views(a0: u64, a1: *mut i32) -> i32;
    fn opdk_impostor_redraw(a0: u64) -> i32;
    fn opdk_key(a0: u64, a1: *const c_char) -> i32;
    fn opdk_label_get_side(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_label_set_side(a0: u64, a1: *const c_char) -> i32;
    fn opdk_language(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_language_file(a0: u64, a1: *const c_char, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_languages(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_light_set(a0: u64, a1: *const c_char) -> i32;
    fn opdk_light_set_key_value(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_list_add(a0: u64, a1: *const c_char) -> i32;
    fn opdk_list_clear(a0: u64) -> i32;
    fn opdk_list_get_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_list_get_index(a0: u64, a1: *mut i32) -> i32;
    fn opdk_list_remove_row(a0: u64, a1: i32) -> i32;
    fn opdk_list_row(a0: u64, a1: i32, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_list_set_index(a0: u64, a1: i32) -> i32;
    fn opdk_list_set_row(a0: u64, a1: i32, a2: *const c_char) -> i32;
    fn opdk_lock_mouse(a0: u64, a1: i32) -> i32;
    fn opdk_material_get(a0: u64, a1: *const c_char, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_material_set(a0: u64, a1: *const c_char) -> i32;
    fn opdk_material_set_code(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_material_set_key_value(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_menu(a0: u64, a1: *const c_char) -> i32;
    fn opdk_mesh_build_collider(a0: u64, a1: u64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64) -> i32;
    fn opdk_mesh_collider_add_quad(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64, a9: f64, a10: f64, a11: f64, a12: f64) -> i32;
    fn opdk_mesh_collider_add_to_world(a0: u64, a1: u64) -> i32;
    fn opdk_mesh_collider_add_tri(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64, a9: f64) -> i32;
    fn opdk_mesh_collider_clear(a0: u64) -> i32;
    fn opdk_mesh_collider_tri_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_mesh_get_bounds(a0: u64, a1: *mut f64) -> i32;
    fn opdk_mesh_get_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_mesh_get_triangles(a0: u64, a1: *mut i32) -> i32;
    fn opdk_mesh_set_indices(a0: u64, a1: *const u8, n1: i32) -> i32;
    fn opdk_mesh_set_vertices(a0: u64, a1: *const u8, n1: i32) -> i32;
    fn opdk_mesh_set_vertices_from(a0: u64, a1: *const u8, n1: i32, a2: f64) -> i32;
    fn opdk_model_anim_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_model_anim_name(a0: u64, a1: i32, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_model_build_collider(a0: u64, a1: u64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64) -> i32;
    fn opdk_model_clear_part_objects(a0: u64) -> i32;
    fn opdk_model_duration(a0: u64, a1: i32, a2: *mut f64) -> i32;
    fn opdk_model_get_bounds(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_get_smooth_shading(a0: u64) -> i32;
    fn opdk_model_joint_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_model_joint_matrix(a0: u64, a1: i32, a2: f64, a3: i32, a4: *mut f64) -> i32;
    fn opdk_model_joint_name(a0: u64, a1: i32, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_model_joint_parent(a0: u64, a1: i32, a2: *mut i32) -> i32;
    fn opdk_model_joint_position(a0: u64, a1: i32, a2: f64, a3: i32, a4: *mut f64) -> i32;
    fn opdk_model_light_get_b(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_light_get_dx(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_light_get_dy(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_light_get_dz(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_light_get_g(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_light_get_inner(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_light_get_intensity(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_light_get_name(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_model_light_get_node(a0: u64, a1: *mut i32) -> i32;
    fn opdk_model_light_get_outer(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_light_get_r(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_light_get_range(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_light_get_type(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_model_light_get_x(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_light_get_y(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_light_get_z(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_load(a0: u64, a1: *const c_char, a2: *const c_char, a3: *mut u64) -> i32;
    fn opdk_model_material_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_model_material_emissive(a0: u64, a1: i32, a2: *mut f64) -> i32;
    fn opdk_model_material_get_a(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_material_get_alpha(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_model_material_get_b(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_material_get_base_map(a0: u64) -> i32;
    fn opdk_model_material_get_cutoff(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_material_get_double_sided(a0: u64) -> i32;
    fn opdk_model_material_get_emissive_b(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_material_get_emissive_g(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_material_get_emissive_map(a0: u64) -> i32;
    fn opdk_model_material_get_emissive_r(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_material_get_emissive_strength(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_material_get_g(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_material_get_metal(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_material_get_name(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_model_material_get_normal_map(a0: u64) -> i32;
    fn opdk_model_material_get_occlusion_map(a0: u64) -> i32;
    fn opdk_model_material_get_orm_map(a0: u64) -> i32;
    fn opdk_model_material_get_r(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_material_get_rough(a0: u64, a1: *mut f64) -> i32;
    fn opdk_model_material_get_unlit(a0: u64) -> i32;
    fn opdk_model_material_info(a0: u64, a1: i32, a2: *mut u64) -> i32;
    fn opdk_model_material_name(a0: u64, a1: i32, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_model_morph_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_model_morph_name(a0: u64, a1: i32, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_model_part_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_model_part_material(a0: u64, a1: i32, a2: *mut i32) -> i32;
    fn opdk_model_pose(a0: u64, a1: u64, a2: i32, a3: i32, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64, a9: f64) -> i32;
    fn opdk_model_pose_joints(a0: u64, a1: u64, a2: i32, a3: i32, a4: f64, a5: *const c_char, a6: f64, a7: f64, a8: f64, a9: f64, a10: f64) -> i32;
    fn opdk_model_register(a0: u64, a1: u64) -> i32;
    fn opdk_model_set_part_object(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_model_set_shade_yaw_step(a0: u64, a1: f64) -> i32;
    fn opdk_model_set_smooth_shading(a0: u64, a1: i32) -> i32;
    fn opdk_model_unregister(a0: u64, a1: u64) -> i32;
    fn opdk_model_warnings(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_models_create_animator(a0: u64, a1: u64, a2: *mut u64) -> i32;
    fn opdk_models_evict(a0: u64, a1: *const c_char) -> i32;
    fn opdk_models_evict_options(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_models_is_ready(a0: u64, a1: *const c_char) -> i32;
    fn opdk_models_is_ready_options(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_models_last_error(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_models_memory_report(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_models_plan_model_images(a0: u64, a1: *const c_char, a2: i32, a3: f64, a4: f64, a5: f64, a6: u64, a7: f64, a8: f64) -> i32;
    fn opdk_models_preload(a0: u64, a1: *const c_char) -> i32;
    fn opdk_models_preload_options(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_models_purge_cache(a0: u64) -> i32;
    fn opdk_models_set_compressed_images(a0: u64, a1: u64, a2: i32) -> i32;
    fn opdk_models_set_painted_images(a0: u64, a1: i32) -> i32;
    fn opdk_mouse(a0: u64, a1: *mut f64, a2: *mut f64) -> i32;
    fn opdk_mouse_button(a0: u64, a1: *const c_char) -> i32;
    fn opdk_mouse_moved(a0: u64, a1: *mut f64, a2: *mut f64, a3: *mut f64) -> i32;
    fn opdk_pad_axis(a0: u64, a1: i32, a2: *const c_char, a3: *mut f32) -> i32;
    fn opdk_pad_count(a0: u64) -> i32;
    fn opdk_panel_add_button(a0: u64, a1: *const c_char, a2: f32, a3: f32, a4: f32, a5: f32, a6: *mut u64) -> i32;
    fn opdk_panel_add_choice(a0: u64, a1: *const c_char, a2: f32, a3: f32, a4: f32, a5: f32, a6: *mut u64) -> i32;
    fn opdk_panel_add_image(a0: u64, a1: u64, a2: f32, a3: f32, a4: f32, a5: f32, a6: *mut u64) -> i32;
    fn opdk_panel_add_label(a0: u64, a1: *const c_char, a2: f32, a3: f32, a4: f32, a5: f32, a6: *mut u64) -> i32;
    fn opdk_panel_add_list(a0: u64, a1: f32, a2: f32, a3: f32, a4: f32, a5: *mut u64) -> i32;
    fn opdk_panel_add_panel(a0: u64, a1: *const c_char, a2: f32, a3: f32, a4: f32, a5: f32, a6: *mut u64) -> i32;
    fn opdk_panel_add_progress(a0: u64, a1: *const c_char, a2: f32, a3: f32, a4: f32, a5: f32, a6: *mut u64) -> i32;
    fn opdk_panel_add_slider(a0: u64, a1: *const c_char, a2: f64, a3: f64, a4: f64, a5: f64, a6: f32, a7: f32, a8: f32, a9: f32, a10: *mut u64) -> i32;
    fn opdk_panel_add_text_box(a0: u64, a1: *const c_char, a2: f32, a3: f32, a4: f32, a5: f32, a6: *mut u64) -> i32;
    fn opdk_panel_add_toggle(a0: u64, a1: *const c_char, a2: i32, a3: f32, a4: f32, a5: f32, a6: f32, a7: *mut u64) -> i32;
    fn opdk_panel_clear(a0: u64) -> i32;
    fn opdk_panel_close(a0: u64) -> i32;
    fn opdk_panel_get_cancel_closes(a0: u64) -> i32;
    fn opdk_panel_get_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_panel_get_direction(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_panel_get_framed(a0: u64) -> i32;
    fn opdk_panel_get_is_open(a0: u64) -> i32;
    fn opdk_panel_item(a0: u64, a1: i32, a2: *mut u64) -> i32;
    fn opdk_panel_open(a0: u64) -> i32;
    fn opdk_panel_set_cancel_closes(a0: u64, a1: i32) -> i32;
    fn opdk_panel_set_direction(a0: u64, a1: *const c_char) -> i32;
    fn opdk_panel_set_framed(a0: u64, a1: i32) -> i32;
    fn opdk_path_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_path_x(a0: u64, a1: i32, a2: *mut f64) -> i32;
    fn opdk_path_y(a0: u64, a1: i32, a2: *mut f64) -> i32;
    fn opdk_path_z(a0: u64, a1: i32, a2: *mut f64) -> i32;
    fn opdk_pathfinding_new_graph(a0: u64, a1: *mut u64) -> i32;
    fn opdk_physics_new_world(a0: u64, a1: *mut u64) -> i32;
    fn opdk_picture_clear_gradient_map(a0: u64) -> i32;
    fn opdk_picture_draw(a0: u64, a1: f64, a2: f64) -> i32;
    fn opdk_picture_draw_at_anchor(a0: u64, a1: f64, a2: f64, a3: *const c_char) -> i32;
    fn opdk_picture_draw_crop_at_center(a0: u64, a1: f64, a2: f64, a3: i32, a4: i32, a5: i32, a6: i32, a7: f32, a8: f32, a9: f32, a10: f32) -> i32;
    fn opdk_picture_draw_piece(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: i32, a6: f32, a7: f32, a8: f32, a9: f32, a10: f32) -> i32;
    fn opdk_picture_draw_rect(a0: u64, a1: f64, a2: f64, a3: i32, a4: i32, a5: i32, a6: i32) -> i32;
    fn opdk_picture_draw_rect_at_anchor(a0: u64, a1: f64, a2: f64, a3: i32, a4: i32, a5: i32, a6: i32, a7: *const c_char) -> i32;
    fn opdk_picture_get_blend_mode(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_picture_get_color(a0: u64, a1: *mut f32) -> i32;
    fn opdk_picture_get_height(a0: u64, a1: *mut i32) -> i32;
    fn opdk_picture_get_loaded(a0: u64) -> i32;
    fn opdk_picture_get_opacity(a0: u64, a1: *mut f32) -> i32;
    fn opdk_picture_get_pointer(a0: u64, a1: *mut u32) -> i32;
    fn opdk_picture_get_ready(a0: u64) -> i32;
    fn opdk_picture_get_rotation(a0: u64, a1: *mut f32) -> i32;
    fn opdk_picture_get_width(a0: u64, a1: *mut i32) -> i32;
    fn opdk_picture_get_wrap_mode(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_picture_load(a0: u64, a1: *const c_char, a2: *mut u64) -> i32;
    fn opdk_picture_set_blend_mode(a0: u64, a1: *const c_char) -> i32;
    fn opdk_picture_set_color(a0: u64, a1: f32, a2: f32, a3: f32) -> i32;
    fn opdk_picture_set_opacity(a0: u64, a1: f32) -> i32;
    fn opdk_picture_set_rotation(a0: u64, a1: f32) -> i32;
    fn opdk_picture_set_scale(a0: u64, a1: f32, a2: f32) -> i32;
    fn opdk_picture_set_use_noise_effect(a0: u64, a1: i32) -> i32;
    fn opdk_picture_set_wrap_mode(a0: u64, a1: *const c_char) -> i32;
    fn opdk_picture_update(a0: u64, a1: *const u8, n1: i32) -> i32;
    fn opdk_progress_get_value(a0: u64, a1: *mut f64) -> i32;
    fn opdk_progress_set_value(a0: u64, a1: f64) -> i32;
    fn opdk_quality(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_quit(a0: u64) -> i32;
    fn opdk_ray_get_dx(a0: u64, a1: *mut f64) -> i32;
    fn opdk_ray_get_dy(a0: u64, a1: *mut f64) -> i32;
    fn opdk_ray_get_dz(a0: u64, a1: *mut f64) -> i32;
    fn opdk_ray_get_len(a0: u64, a1: *mut f64) -> i32;
    fn opdk_ray_get_ox(a0: u64, a1: *mut f64) -> i32;
    fn opdk_ray_get_oy(a0: u64, a1: *mut f64) -> i32;
    fn opdk_ray_get_oz(a0: u64, a1: *mut f64) -> i32;
    fn opdk_ray_set(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64) -> i32;
    fn opdk_ray_set_dx(a0: u64, a1: f64) -> i32;
    fn opdk_ray_set_dy(a0: u64, a1: f64) -> i32;
    fn opdk_ray_set_dz(a0: u64, a1: f64) -> i32;
    fn opdk_ray_set_len(a0: u64, a1: f64) -> i32;
    fn opdk_ray_set_ox(a0: u64, a1: f64) -> i32;
    fn opdk_ray_set_oy(a0: u64, a1: f64) -> i32;
    fn opdk_ray_set_oz(a0: u64, a1: f64) -> i32;
    fn opdk_resize(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_rooms_broadcast(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_rooms_connected(a0: u64) -> i32;
    fn opdk_rooms_create_room(a0: u64, a1: *const c_char, a2: *const c_char, a3: i32, a4: *mut c_char, n4: i32) -> i32;
    fn opdk_rooms_event_channel(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_rooms_event_data(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_rooms_event_kind(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_rooms_get_port_override(a0: u64, a1: *mut i32) -> i32;
    fn opdk_rooms_has_host_role(a0: u64) -> i32;
    fn opdk_rooms_host_role_id(a0: u64, a1: *mut i32) -> i32;
    fn opdk_rooms_is_host(a0: u64) -> i32;
    fn opdk_rooms_join_room(a0: u64, a1: *const c_char) -> i32;
    fn opdk_rooms_leave(a0: u64) -> i32;
    fn opdk_rooms_next_event(a0: u64, a1: *mut i32) -> i32;
    fn opdk_rooms_open(a0: u64, a1: *mut u64) -> i32;
    fn opdk_rooms_peek_stage_id(a0: u64, a1: *const c_char, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_rooms_peer_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_rooms_peers_json(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_rooms_rotate_host(a0: u64) -> i32;
    fn opdk_rooms_self_id(a0: u64, a1: *mut i32) -> i32;
    fn opdk_rooms_send_to(a0: u64, a1: i32, a2: *const c_char, a3: *const c_char) -> i32;
    fn opdk_rooms_set_host_role(a0: u64, a1: i32) -> i32;
    fn opdk_rooms_set_local_player(a0: u64, a1: *const c_char) -> i32;
    fn opdk_rooms_set_port_override(a0: u64, a1: i32) -> i32;
    fn opdk_rooms_use_servers(a0: *const c_char) -> i32;
    fn opdk_save_delete(a0: u64, a1: *const c_char) -> i32;
    fn opdk_save_exists(a0: u64, a1: *const c_char) -> i32;
    fn opdk_save_read(a0: u64, a1: *const c_char, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_save_write(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_scatter_bend(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scatter_get_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_scatter_set(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scatter_set_key_value(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_scatter_set_points(a0: u64, a1: *const u8, n1: i32) -> i32;
    fn opdk_scene_add_box(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: i32, a8: *mut i32) -> i32;
    fn opdk_scene_add_box_material(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: u64, a8: *mut i32) -> i32;
    fn opdk_scene_add_light(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64) -> i32;
    fn opdk_scene_add_light_ranged(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64) -> i32;
    fn opdk_scene_add_plane(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: i32, a8: *mut i32) -> i32;
    fn opdk_scene_add_plane_material(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: u64, a8: *mut i32) -> i32;
    fn opdk_scene_add_sdf(a0: u64, a1: *const c_char, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: i32, a9: *mut i32) -> i32;
    fn opdk_scene_add_sdf_material(a0: u64, a1: *const c_char, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: u64, a9: *mut i32) -> i32;
    fn opdk_scene_add_sdf_shape(a0: u64, a1: u64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: i32, a9: *mut i32) -> i32;
    fn opdk_scene_add_sdf_shape_material(a0: u64, a1: u64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: u64, a9: *mut i32) -> i32;
    fn opdk_scene_add_sphere(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: i32, a6: *mut i32) -> i32;
    fn opdk_scene_add_sphere_material(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: u64, a6: *mut i32) -> i32;
    fn opdk_scene_add_torus(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: i32, a7: i32, a8: *mut i32) -> i32;
    fn opdk_scene_add_torus_material(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: i32, a7: u64, a8: *mut i32) -> i32;
    fn opdk_scene_apply_outline(a0: u64, a1: i32, a2: i32, a3: i32, a4: i32) -> i32;
    fn opdk_scene_bake(a0: u64, a1: *const c_char, a2: *mut u64) -> i32;
    fn opdk_scene_begin_image_cover(a0: u64) -> i32;
    fn opdk_scene_camera_cut(a0: u64) -> i32;
    fn opdk_scene_clear(a0: u64, a1: i32, a2: i32, a3: i32, a4: i32) -> i32;
    fn opdk_scene_clear_depth(a0: u64) -> i32;
    fn opdk_scene_clear_lights(a0: u64) -> i32;
    fn opdk_scene_clear_objects(a0: u64) -> i32;
    fn opdk_scene_clear_primitives(a0: u64) -> i32;
    fn opdk_scene_clear_raytrace_model(a0: u64) -> i32;
    fn opdk_scene_clear_render_caches(a0: u64) -> i32;
    fn opdk_scene_clear_transparent(a0: u64) -> i32;
    fn opdk_scene_collect_in_background(a0: u64) -> i32;
    fn opdk_scene_create(a0: u64, a1: i32, a2: i32, a3: *mut u64) -> i32;
    fn opdk_scene_create_decal(a0: u64, a1: *const c_char, a2: *mut u64) -> i32;
    fn opdk_scene_create_emitter(a0: u64, a1: *const c_char, a2: *mut u64) -> i32;
    fn opdk_scene_create_fog_volume(a0: u64, a1: *const c_char, a2: *mut u64) -> i32;
    fn opdk_scene_create_impostor(a0: u64, a1: *const c_char, a2: *const c_char, a3: *mut u64) -> i32;
    fn opdk_scene_create_light(a0: u64, a1: *const c_char, a2: *mut u64) -> i32;
    fn opdk_scene_create_material(a0: u64, a1: *const c_char, a2: *mut u64) -> i32;
    fn opdk_scene_create_mesh(a0: u64, a1: *const c_char, a2: *mut u64) -> i32;
    fn opdk_scene_create_scatter(a0: u64, a1: *const c_char, a2: *mut u64) -> i32;
    fn opdk_scene_create_shape(a0: u64, a1: *const c_char, a2: *mut u64) -> i32;
    fn opdk_scene_create_target(a0: u64, a1: *const c_char, a2: *const c_char, a3: *mut u64) -> i32;
    fn opdk_scene_create_terrain(a0: u64, a1: *const c_char, a2: *mut i32) -> i32;
    fn opdk_scene_delete_object(a0: u64, a1: i32) -> i32;
    fn opdk_scene_draw(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_draw_at_anchor(a0: u64, a1: i32, a2: i32, a3: *const c_char) -> i32;
    fn opdk_scene_draw_line(a0: u64, a1: i32, a2: i32, a3: i32, a4: i32, a5: i32, a6: i32, a7: i32) -> i32;
    fn opdk_scene_draw_scaled(a0: u64, a1: i32, a2: i32, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64, a9: *const c_char) -> i32;
    fn opdk_scene_enable_post_pass(a0: u64, a1: *const c_char, a2: i32) -> i32;
    fn opdk_scene_fill_rect(a0: u64, a1: i32, a2: i32, a3: i32, a4: i32, a5: i32, a6: i32, a7: i32, a8: i32) -> i32;
    fn opdk_scene_get_camera_forward(a0: u64, a1: *mut f64) -> i32;
    fn opdk_scene_get_camera_fov(a0: u64, a1: *mut f64) -> i32;
    fn opdk_scene_get_camera_near(a0: u64, a1: *mut f64) -> i32;
    fn opdk_scene_get_camera_pitch(a0: u64, a1: *mut f64) -> i32;
    fn opdk_scene_get_camera_position(a0: u64, a1: *mut f64) -> i32;
    fn opdk_scene_get_camera_right(a0: u64, a1: *mut f64) -> i32;
    fn opdk_scene_get_camera_up(a0: u64, a1: *mut f64) -> i32;
    fn opdk_scene_get_camera_yaw(a0: u64, a1: *mut f64) -> i32;
    fn opdk_scene_get_frame_stats(a0: u64, a1: *mut i32) -> i32;
    fn opdk_scene_get_gpu_timings(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_scene_get_height(a0: u64, a1: *mut i32) -> i32;
    fn opdk_scene_get_is_disposed(a0: u64) -> i32;
    fn opdk_scene_get_memory_report(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_scene_get_memory_stats(a0: u64, a1: *mut i32, a2: *mut i64, a3: *mut i32, a4: *mut i32, a5: *mut i32, a6: *mut i32) -> i32;
    fn opdk_scene_get_mode(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_scene_get_object_bytes(a0: u64, a1: i32, a2: *mut f64) -> i32;
    fn opdk_scene_get_pointer(a0: u64, a1: *mut u32) -> i32;
    fn opdk_scene_get_profile(a0: u64, a1: *mut f64) -> i32;
    fn opdk_scene_get_raytrace_counters(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_scene_get_raytracer_status(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_scene_get_reflection_gpu(a0: u64) -> i32;
    fn opdk_scene_get_render_counters(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_scene_get_render_scale(a0: u64, a1: *mut f64) -> i32;
    fn opdk_scene_get_render_size(a0: u64, a1: *mut i32) -> i32;
    fn opdk_scene_get_renderer_stats(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_scene_get_residency_report(a0: u64, a1: i32, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_scene_get_sample_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_scene_get_shader_error(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_scene_get_texture_report(a0: u64, a1: i32, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_scene_get_width(a0: u64, a1: *mut i32) -> i32;
    fn opdk_scene_grass_add(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64) -> i32;
    fn opdk_scene_grass_clear(a0: u64) -> i32;
    fn opdk_scene_grass_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_scene_grass_fade(a0: u64, a1: f64, a2: f64) -> i32;
    fn opdk_scene_grass_remove_rect(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64) -> i32;
    fn opdk_scene_grass_sprite(a0: u64, a1: i32) -> i32;
    fn opdk_scene_grass_tile_cell(a0: u64, a1: i32, a2: f64, a3: f64) -> i32;
    fn opdk_scene_grass_tile_enable(a0: u64, a1: i32) -> i32;
    fn opdk_scene_grass_tile_focus(a0: u64, a1: f64, a2: f64) -> i32;
    fn opdk_scene_grass_tile_heights(a0: u64, a1: u64, a2: f64, a3: f64, a4: f64) -> i32;
    fn opdk_scene_grass_tile_maps(a0: u64, a1: i32, a2: f64, a3: f64, a4: i32, a5: f64, a6: i32, a7: i32, a8: f64, a9: i32) -> i32;
    fn opdk_scene_grass_tile_mask_sprite(a0: u64, a1: i32) -> i32;
    fn opdk_scene_grass_tile_owner(a0: u64, a1: i32) -> i32;
    fn opdk_scene_grass_tile_param(a0: u64, a1: *const c_char, a2: f64, a3: f64, a4: f64, a5: f64) -> i32;
    fn opdk_scene_grass_tile_stats(a0: u64, a1: *mut i32) -> i32;
    fn opdk_scene_load_bake(a0: u64, a1: *const c_char, a2: *mut u64) -> i32;
    fn opdk_scene_load_material(a0: u64, a1: *const c_char, a2: *mut u64) -> i32;
    fn opdk_scene_load_shader_file(a0: u64, a1: *const c_char, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_scene_load_sprite(a0: u64, a1: i32, a2: *const c_char, a3: i32) -> i32;
    fn opdk_scene_load_texture(a0: u64, a1: i32, a2: *const c_char) -> i32;
    fn opdk_scene_load_texture_options(a0: u64, a1: i32, a2: *const c_char, a3: *const c_char) -> i32;
    fn opdk_scene_make_crystal(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_make_soft_circle(a0: u64, a1: i32, a2: i32, a3: f64) -> i32;
    fn opdk_scene_mat_set_albedo(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64) -> i32;
    fn opdk_scene_mat_set_emission(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64) -> i32;
    fn opdk_scene_mat_set_ior(a0: u64, a1: i32, a2: f64) -> i32;
    fn opdk_scene_mat_set_normal_map(a0: u64, a1: i32, a2: *const c_char) -> i32;
    fn opdk_scene_mat_set_normal_map_texture(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_mat_set_roughness(a0: u64, a1: i32, a2: f64) -> i32;
    fn opdk_scene_mat_set_texture(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_mat_set_type(a0: u64, a1: i32, a2: *const c_char) -> i32;
    fn opdk_scene_measure_residency(a0: u64, a1: i32) -> i32;
    fn opdk_scene_move_post_pass(a0: u64, a1: *const c_char, a2: i32) -> i32;
    fn opdk_scene_needs_texture_reload(a0: u64) -> i32;
    fn opdk_scene_new_material(a0: u64, a1: *mut i32) -> i32;
    fn opdk_scene_new_object(a0: u64, a1: *mut i32) -> i32;
    fn opdk_scene_new_particle_system(a0: u64, a1: *mut i32) -> i32;
    fn opdk_scene_obj_add_quad_flat(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64, a9: f64, a10: f64, a11: f64, a12: f64, a13: f64) -> i32;
    fn opdk_scene_obj_add_quad_tex(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64, a9: f64, a10: f64, a11: f64, a12: f64, a13: f64, a14: i32, a15: f64, a16: f64, a17: f64) -> i32;
    fn opdk_scene_obj_add_sprite(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: i32, a8: i32, a9: i32) -> i32;
    fn opdk_scene_obj_add_sprite_quad(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64, a9: f64, a10: f64, a11: f64, a12: f64, a13: f64, a14: i32, a15: i32) -> i32;
    fn opdk_scene_obj_add_tri_tex(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64, a9: f64, a10: f64, a11: f64, a12: f64, a13: f64, a14: f64, a15: f64, a16: f64, a17: i32, a18: f64) -> i32;
    fn opdk_scene_obj_begin(a0: u64, a1: i32) -> i32;
    fn opdk_scene_obj_clear_transform(a0: u64, a1: i32) -> i32;
    fn opdk_scene_obj_set_after_opaque(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_obj_set_after_post(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_obj_set_bounds(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64) -> i32;
    fn opdk_scene_obj_set_cast_shadow(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_obj_set_color(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64) -> i32;
    fn opdk_scene_obj_set_depth_bias(a0: u64, a1: i32, a2: f64) -> i32;
    fn opdk_scene_obj_set_emissive(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64) -> i32;
    fn opdk_scene_obj_set_fresnel(a0: u64, a1: i32, a2: f64) -> i32;
    fn opdk_scene_obj_set_layers(a0: u64, a1: i32, a2: f64) -> i32;
    fn opdk_scene_obj_set_lit(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_obj_set_lods(a0: u64, a1: i32, a2: *const c_char) -> i32;
    fn opdk_scene_obj_set_material(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_obj_set_material_material(a0: u64, a1: i32, a2: u64) -> i32;
    fn opdk_scene_obj_set_material_material_part(a0: u64, a1: i32, a2: u64, a3: i32) -> i32;
    fn opdk_scene_obj_set_material_part(a0: u64, a1: i32, a2: i32, a3: i32) -> i32;
    fn opdk_scene_obj_set_mesh(a0: u64, a1: i32, a2: u64) -> i32;
    fn opdk_scene_obj_set_normal(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64) -> i32;
    fn opdk_scene_obj_set_overlay(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_obj_set_param(a0: u64, a1: i32, a2: *const c_char, a3: *const c_char, a4: *const c_char, a5: *const c_char, a6: *const c_char) -> i32;
    fn opdk_scene_obj_set_parent(a0: u64, a1: i32, a2: *const c_char) -> i32;
    fn opdk_scene_obj_set_pass(a0: u64, a1: i32, a2: i32, a3: f64, a4: f64, a5: f64, a6: i32) -> i32;
    fn opdk_scene_obj_set_post_mask(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_obj_set_screen_tex(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_obj_set_screen_tex_ripple(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64) -> i32;
    fn opdk_scene_obj_set_sprite_light(a0: u64, a1: i32, a2: f64) -> i32;
    fn opdk_scene_obj_set_sprite_sway(a0: u64, a1: i32, a2: f64, a3: f64) -> i32;
    fn opdk_scene_obj_set_style_tag(a0: u64, a1: i32, a2: i32, a3: f64) -> i32;
    fn opdk_scene_obj_set_surface_shader(a0: u64, a1: i32, a2: *const c_char) -> i32;
    fn opdk_scene_obj_set_surface_shader_options(a0: u64, a1: i32, a2: *const c_char, a3: *const c_char) -> i32;
    fn opdk_scene_obj_set_surface_texture2(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_obj_set_terrain_maps(a0: u64, a1: i32, a2: i32, a3: i32, a4: f64) -> i32;
    fn opdk_scene_obj_set_terrain_splat(a0: u64, a1: i32, a2: i32, a3: i32, a4: i32, a5: i32, a6: i32, a7: f64, a8: f64, a9: f64) -> i32;
    fn opdk_scene_obj_set_tint(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64) -> i32;
    fn opdk_scene_obj_set_transform(a0: u64, a1: i32, a2: *const c_char) -> i32;
    fn opdk_scene_obj_set_transform16(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64, a9: f64, a10: f64, a11: f64, a12: f64, a13: f64, a14: f64, a15: f64, a16: f64, a17: f64) -> i32;
    fn opdk_scene_obj_set_uv_scroll(a0: u64, a1: i32, a2: f64, a3: f64) -> i32;
    fn opdk_scene_obj_set_uv_warp(a0: u64, a1: i32, a2: f64, a3: f64) -> i32;
    fn opdk_scene_obj_set_visible(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_obj_set_water_colors(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64) -> i32;
    fn opdk_scene_obj_set_xray(a0: u64, a1: i32, a2: f64) -> i32;
    fn opdk_scene_obj_stamp_triangles(a0: u64, a1: i32, a2: i32, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64, a9: f64, a10: f64, a11: f64) -> i32;
    fn opdk_scene_pack_cold_images(a0: u64) -> i32;
    fn opdk_scene_probe_texture_memory(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_scene_project(a0: u64, a1: f64, a2: f64, a3: f64, a4: *mut f64, a5: *mut f64, a6: *mut i32) -> i32;
    fn opdk_scene_ps_burst(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: i32, a6: f64, a7: f64, a8: f64, a9: f64, a10: f64, a11: f64, a12: f64, a13: f64, a14: f64, a15: f64, a16: f64, a17: f64, a18: f64, a19: f64, a20: f64, a21: f64, a22: i32) -> i32;
    fn opdk_scene_ps_clear(a0: u64, a1: i32) -> i32;
    fn opdk_scene_ps_count(a0: u64, a1: i32, a2: *mut i32) -> i32;
    fn opdk_scene_ps_emit(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64, a9: f64, a10: f64, a11: f64, a12: f64, a13: f64, a14: f64, a15: f64, a16: f64, a17: i32) -> i32;
    fn opdk_scene_ps_set_cap(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_ps_set_gain(a0: u64, a1: i32, a2: f64) -> i32;
    fn opdk_scene_ps_set_next_curves(a0: u64, a1: i32, a2: i32, a3: i32) -> i32;
    fn opdk_scene_ps_set_next_rotation(a0: u64, a1: i32, a2: f64, a3: f64) -> i32;
    fn opdk_scene_ps_set_sprite(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_ps_update(a0: u64, a1: i32, a2: f64) -> i32;
    fn opdk_scene_purge_model_textures(a0: u64) -> i32;
    fn opdk_scene_refresh_environment(a0: u64) -> i32;
    fn opdk_scene_register_sprite_from_texture(a0: u64, a1: i32, a2: u64) -> i32;
    fn opdk_scene_register_texture(a0: u64, a1: i32, a2: *const c_char, a3: i32, a4: i32) -> i32;
    fn opdk_scene_register_texture_from_image(a0: u64, a1: i32, a2: u64) -> i32;
    fn opdk_scene_register_texture_tinted(a0: u64, a1: i32, a2: i32, a3: i32, a4: i32, a5: i32) -> i32;
    fn opdk_scene_reload_material(a0: u64, a1: u64) -> i32;
    fn opdk_scene_remove_post_pass(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_render(a0: u64) -> i32;
    fn opdk_scene_render_view(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: i32, a9: i32, a10: i32, a11: i32) -> i32;
    fn opdk_scene_render_view_ex(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64, a9: f64, a10: f64, a11: f64, a12: i32, a13: f64, a14: f64, a15: f64, a16: f64, a17: f64, a18: f64, a19: f64, a20: f64, a21: f64, a22: f64, a23: i32, a24: i32, a25: i32) -> i32;
    fn opdk_scene_render_view_reflect(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: i32, a9: i32, a10: i32) -> i32;
    fn opdk_scene_set_ambient(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_scene_set_ambient_occlusion(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_antialias(a0: u64, a1: *const c_char, a2: f64, a3: *mut c_char, n3: i32) -> i32;
    fn opdk_scene_set_bind_props(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_black_sky(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_camera_angles(a0: u64, a1: f64, a2: f64) -> i32;
    fn opdk_scene_set_camera_far(a0: u64, a1: f64) -> i32;
    fn opdk_scene_set_camera_fov(a0: u64, a1: f64) -> i32;
    fn opdk_scene_set_camera_layers(a0: u64, a1: f64) -> i32;
    fn opdk_scene_set_camera_near(a0: u64, a1: f64) -> i32;
    fn opdk_scene_set_camera_ortho(a0: u64, a1: f64) -> i32;
    fn opdk_scene_set_camera_position(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_scene_set_camera_roll(a0: u64, a1: f64) -> i32;
    fn opdk_scene_set_color(a0: u64, a1: f32, a2: f32, a3: f32) -> i32;
    fn opdk_scene_set_color_grade(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64) -> i32;
    fn opdk_scene_set_contact_shadows(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_diorama(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64) -> i32;
    fn opdk_scene_set_distance_blur(a0: u64, a1: i32, a2: f64, a3: f64) -> i32;
    fn opdk_scene_set_dry_terrain(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_environment(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_exposure(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_fog(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64) -> i32;
    fn opdk_scene_set_fog_sky(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64) -> i32;
    fn opdk_scene_set_gpu_only_pixels(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_gpu_timers(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_grass_bounds(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_grass_cells(a0: u64, a1: u64) -> i32;
    fn opdk_scene_set_grass_light(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_grass_trim(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_ground_sprite_light(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_scene_set_ground_style(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_set_height_fog(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_image_streaming(a0: u64, a1: i32, a2: i32, a3: i32) -> i32;
    fn opdk_scene_set_indexed_props(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_instance_props(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_lamp_shadows(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_light_color(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64) -> i32;
    fn opdk_scene_set_light_grid(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_lighting(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_linear_light(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_local_light_cells(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_memory_group(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_scene_set_memory_options(a0: u64, a1: i32, a2: i32, a3: i32, a4: i32) -> i32;
    fn opdk_scene_set_merge_quads(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_mode(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_motion_blur(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_opacity(a0: u64, a1: f32) -> i32;
    fn opdk_scene_set_outdoor_images(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_outline(a0: u64, a1: i32, a2: i32, a3: i32, a4: f64) -> i32;
    fn opdk_scene_set_pass_texture(a0: u64, a1: *const c_char, a2: *const c_char, a3: i32) -> i32;
    fn opdk_scene_set_pass_uniform(a0: u64, a1: *const c_char, a2: *const c_char, a3: f64, a4: f64, a5: f64, a6: f64) -> i32;
    fn opdk_scene_set_post_pass(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_scene_set_post_pass_5(a0: u64, a1: *const c_char, a2: *const c_char, a3: f64, a4: *const c_char, a5: *const c_char) -> i32;
    fn opdk_scene_set_post_shader(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_post_uniform(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64) -> i32;
    fn opdk_scene_set_profile(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_profile_sync(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_prop_bounds(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_ray_effect(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_scene_set_raytrace_setting(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_scene_set_reflection_gpu(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_reflection_scale(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_reflection_window(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64) -> i32;
    fn opdk_scene_set_render_distance(a0: u64, a1: f64) -> i32;
    fn opdk_scene_set_render_scale(a0: u64, a1: f64, a2: *const c_char, a3: f64) -> i32;
    fn opdk_scene_set_residency_options(a0: u64, a1: i32, a2: i32, a3: i32, a4: i32, a5: i32) -> i32;
    fn opdk_scene_set_room_shader(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_room_solids(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_scale(a0: u64, a1: f32, a2: f32) -> i32;
    fn opdk_scene_set_screen_reflections(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_shadow_area(a0: u64, a1: f64) -> i32;
    fn opdk_scene_set_shadow_cascades(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_shadow_filter(a0: u64, a1: f64, a2: f64) -> i32;
    fn opdk_scene_set_shadow_focus(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_scene_set_shadows(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_sky(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64) -> i32;
    fn opdk_scene_set_sky_colors(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64) -> i32;
    fn opdk_scene_set_sky_shader(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_sky_shader_options(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_scene_set_sky_uniform(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64) -> i32;
    fn opdk_scene_set_sprite_filter(a0: u64, a1: i32, a2: *const c_char) -> i32;
    fn opdk_scene_set_sprite_near_fade(a0: u64, a1: f64) -> i32;
    fn opdk_scene_set_sprite_normal_map(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_set_sprite_rgba(a0: u64, a1: i32, a2: *const c_char, a3: i32, a4: i32) -> i32;
    fn opdk_scene_set_style_hook(a0: u64, a1: *const c_char, a2: *const c_char, a3: *const c_char, a4: i32) -> i32;
    fn opdk_scene_set_style_texture(a0: u64, a1: *const c_char, a2: i32) -> i32;
    fn opdk_scene_set_style_uniform(a0: u64, a1: *const c_char, a2: f64, a3: f64, a4: f64, a5: f64) -> i32;
    fn opdk_scene_set_sun(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64) -> i32;
    fn opdk_scene_set_sun_mode(a0: u64, a1: *const c_char, a2: f64) -> i32;
    fn opdk_scene_set_surface_bounds(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_surface_uniform(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64) -> i32;
    fn opdk_scene_set_terrain(a0: u64, a1: i32, a2: *const c_char) -> i32;
    fn opdk_scene_set_terrain_cells(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_terrain_param(a0: u64, a1: *const c_char, a2: f64, a3: f64, a4: f64, a5: f64) -> i32;
    fn opdk_scene_set_texture_arrays(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_texture_cache(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_texture_filter(a0: u64, a1: i32, a2: *const c_char) -> i32;
    fn opdk_scene_set_texture_memory(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_texture_normal_map(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_set_threads(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_time(a0: u64, a1: f64) -> i32;
    fn opdk_scene_set_tone_map(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_tone_map_options(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_tone_uniform(a0: u64, a1: i32, a2: f64, a3: f64, a4: f64, a5: f64) -> i32;
    fn opdk_scene_set_transforms(a0: u64, a1: *const c_char, a2: *const u8, n2: i32) -> i32;
    fn opdk_scene_set_travel_streaming(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_scene_set_upload_options(a0: u64, a1: i32, a2: i32, a3: i32) -> i32;
    fn opdk_scene_set_upload_options_bound_packed_images(a0: u64, a1: i32, a2: i32, a3: i32, a4: i32) -> i32;
    fn opdk_scene_set_vegetation_style(a0: u64, a1: i32, a2: i32, a3: f64, a4: f64, a5: i32) -> i32;
    fn opdk_scene_set_volumetric_fog(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_set_wetness(a0: u64, a1: f64) -> i32;
    fn opdk_scene_set_world_timings(a0: u64, a1: i32) -> i32;
    fn opdk_scene_set_xray_before_grass(a0: u64, a1: i32) -> i32;
    fn opdk_scene_share_canvas_as(a0: u64, a1: *const c_char) -> i32;
    fn opdk_scene_sky_shader_active(a0: u64) -> i32;
    fn opdk_scene_stream_outdoor_images(a0: u64) -> i32;
    fn opdk_scene_terrain_height(a0: u64, a1: i32, a2: f64, a3: f64, a4: *mut f64) -> i32;
    fn opdk_scene_travel_images_ready(a0: u64) -> i32;
    fn opdk_scene_trim_memory(a0: u64, a1: f64, a2: *mut f64) -> i32;
    fn opdk_scene_trim_memory_compacting(a0: u64, a1: *mut f64) -> i32;
    fn opdk_scene_unregister_sprite(a0: u64, a1: i32) -> i32;
    fn opdk_scene_unregister_texture(a0: u64, a1: i32) -> i32;
    fn opdk_scene_update_emitters(a0: u64, a1: f64) -> i32;
    fn opdk_scene_upload(a0: u64) -> i32;
    fn opdk_scene_warm(a0: u64, a1: *mut i32) -> i32;
    fn opdk_scene_warm_items(a0: u64, a1: *const c_char, a2: *mut i32) -> i32;
    fn opdk_scene_warm_progress(a0: u64, a1: *mut f64) -> i32;
    fn opdk_scene_warm_room_programs(a0: u64, a1: i32, a2: *const c_char, a3: *const c_char, a4: *const c_char) -> i32;
    fn opdk_scene_warm_scene_sprites(a0: u64) -> i32;
    fn opdk_scene_warm_surface(a0: u64, a1: i32) -> i32;
    fn opdk_scene_world_to_screen(a0: u64, a1: f64, a2: f64, a3: f64, a4: *mut f64) -> i32;
    fn opdk_set_background(a0: u64, a1: u32) -> i32;
    fn opdk_set_clipboard(a0: u64, a1: *const c_char) -> i32;
    fn opdk_set_frame_limit(a0: u64, a1: i32) -> i32;
    fn opdk_set_language(a0: u64, a1: *const c_char) -> i32;
    fn opdk_set_quality(a0: u64, a1: *const c_char) -> i32;
    fn opdk_set_setting_number(a0: u64, a1: *const c_char, a2: f64) -> i32;
    fn opdk_set_setting_text(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_set_speed(a0: u64, a1: f32) -> i32;
    fn opdk_set_title(a0: u64, a1: *const c_char) -> i32;
    fn opdk_set_volume(a0: u64, a1: *const c_char, a2: f64) -> i32;
    fn opdk_set_vsync(a0: u64, a1: i32) -> i32;
    fn opdk_set_window(a0: u64, a1: i32) -> i32;
    fn opdk_setting_number(a0: u64, a1: *const c_char, a2: f64, a3: *mut f64) -> i32;
    fn opdk_setting_text(a0: u64, a1: *const c_char, a2: *const c_char, a3: *mut c_char, n3: i32) -> i32;
    fn opdk_settings_save(a0: u64) -> i32;
    fn opdk_shape_get_disposed(a0: u64) -> i32;
    fn opdk_shape_get_error(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_slider_get_maximum(a0: u64, a1: *mut f64) -> i32;
    fn opdk_slider_get_minimum(a0: u64, a1: *mut f64) -> i32;
    fn opdk_slider_get_step(a0: u64, a1: *mut f64) -> i32;
    fn opdk_slider_get_unit(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_slider_get_value(a0: u64, a1: *mut f64) -> i32;
    fn opdk_slider_set_maximum(a0: u64, a1: f64) -> i32;
    fn opdk_slider_set_minimum(a0: u64, a1: f64) -> i32;
    fn opdk_slider_set_step(a0: u64, a1: f64) -> i32;
    fn opdk_slider_set_unit(a0: u64, a1: *const c_char) -> i32;
    fn opdk_slider_set_value(a0: u64, a1: f64) -> i32;
    fn opdk_sound_get_duration_ms(a0: u64, a1: *mut f64) -> i32;
    fn opdk_sound_get_is_playing(a0: u64) -> i32;
    fn opdk_sound_get_loaded(a0: u64) -> i32;
    fn opdk_sound_get_loop(a0: u64) -> i32;
    fn opdk_sound_get_pan(a0: u64, a1: *mut f32) -> i32;
    fn opdk_sound_get_path(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_sound_get_speed(a0: u64, a1: *mut f64) -> i32;
    fn opdk_sound_get_timestamp_ms(a0: u64, a1: *mut f64) -> i32;
    fn opdk_sound_get_volume_percent(a0: u64, a1: *mut f64) -> i32;
    fn opdk_sound_is_finished(a0: u64) -> i32;
    fn opdk_sound_load(a0: u64, a1: *const c_char, a2: *const c_char, a3: *mut u64) -> i32;
    fn opdk_sound_pause(a0: u64) -> i32;
    fn opdk_sound_play(a0: u64) -> i32;
    fn opdk_sound_reset(a0: u64) -> i32;
    fn opdk_sound_resume(a0: u64) -> i32;
    fn opdk_sound_set_loop(a0: u64, a1: i32) -> i32;
    fn opdk_sound_set_pan(a0: u64, a1: f32) -> i32;
    fn opdk_sound_set_speed(a0: u64, a1: f64) -> i32;
    fn opdk_sound_set_timestamp(a0: u64, a1: f64) -> i32;
    fn opdk_sound_set_timestamp_ms(a0: u64, a1: f64) -> i32;
    fn opdk_sound_set_volume(a0: u64, a1: f64) -> i32;
    fn opdk_sound_set_volume_percent(a0: u64, a1: f64) -> i32;
    fn opdk_sound_start(a0: u64) -> i32;
    fn opdk_sound_stop(a0: u64) -> i32;
    fn opdk_sphere_collider_get_r(a0: u64, a1: *mut f64) -> i32;
    fn opdk_sphere_collider_set_r(a0: u64, a1: f64) -> i32;
    fn opdk_sphere_collider_set_radius(a0: u64, a1: f64) -> i32;
    fn opdk_splatmap_at(a0: u64, a1: i32, a2: i32, a3: *mut i32) -> i32;
    fn opdk_splatmap_h(a0: u64, a1: *mut i32) -> i32;
    fn opdk_splatmap_register_sprite(a0: u64, a1: u64, a2: i32) -> i32;
    fn opdk_splatmap_release(a0: u64) -> i32;
    fn opdk_splatmap_w(a0: u64, a1: *mut i32) -> i32;
    fn opdk_splatmap_weight(a0: u64, a1: i32, a2: f64, a3: f64, a4: *mut f64) -> i32;
    fn opdk_target_get_name(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_target_get_texture(a0: u64, a1: *mut i32) -> i32;
    fn opdk_text(a0: u64, a1: *const c_char, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_text_count(a0: u64, a1: *const c_char) -> i32;
    fn opdk_text_exists(a0: u64, a1: *const c_char) -> i32;
    fn opdk_textbox_get_hint(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_textbox_get_max_length(a0: u64, a1: *mut i32) -> i32;
    fn opdk_textbox_get_secret(a0: u64) -> i32;
    fn opdk_textbox_get_writing(a0: u64) -> i32;
    fn opdk_textbox_set_hint(a0: u64, a1: *const c_char) -> i32;
    fn opdk_textbox_set_max_length(a0: u64, a1: i32) -> i32;
    fn opdk_textbox_set_secret(a0: u64, a1: i32) -> i32;
    fn opdk_time(a0: u64, a1: *mut f64) -> i32;
    fn opdk_toggle_get_on(a0: u64) -> i32;
    fn opdk_toggle_set_on(a0: u64, a1: i32) -> i32;
    fn opdk_typed(a0: u64, a1: *mut c_char, n1: i32) -> i32;
    fn opdk_ui_create(a0: u64, a1: *mut u64) -> i32;
    fn opdk_ui_draw(a0: u64) -> i32;
    fn opdk_ui_get_busy(a0: u64) -> i32;
    fn opdk_ui_get_cancelled(a0: u64) -> i32;
    fn opdk_ui_get_enabled(a0: u64) -> i32;
    fn opdk_ui_get_focused(a0: u64, a1: *mut u64) -> i32;
    fn opdk_ui_get_root(a0: u64, a1: *mut u64) -> i32;
    fn opdk_ui_get_style(a0: u64, a1: *const c_char, a2: *mut c_char, n2: i32) -> i32;
    fn opdk_ui_get_writing(a0: u64) -> i32;
    fn opdk_ui_load_style(a0: u64, a1: *const c_char) -> i32;
    fn opdk_ui_set_enabled(a0: u64, a1: i32) -> i32;
    fn opdk_ui_set_style(a0: u64, a1: *const c_char, a2: *const c_char) -> i32;
    fn opdk_ui_update(a0: u64) -> i32;
    fn opdk_ui_window(a0: u64, a1: *const c_char, a2: f32, a3: f32, a4: *mut u64) -> i32;
    fn opdk_vehicle_add_velocity(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_vehicle_add_wheel(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: i32, a6: i32, a7: *mut u64) -> i32;
    fn opdk_vehicle_get_all_grounded(a0: u64) -> i32;
    fn opdk_vehicle_get_body(a0: u64, a1: *mut u64) -> i32;
    fn opdk_vehicle_get_impulse_x(a0: u64, a1: *mut f64) -> i32;
    fn opdk_vehicle_get_impulse_z(a0: u64, a1: *mut f64) -> i32;
    fn opdk_vehicle_get_max_tilt(a0: u64, a1: *mut f64) -> i32;
    fn opdk_vehicle_get_pitch(a0: u64, a1: *mut f64) -> i32;
    fn opdk_vehicle_get_roll(a0: u64, a1: *mut f64) -> i32;
    fn opdk_vehicle_get_tilt_ease(a0: u64, a1: *mut f64) -> i32;
    fn opdk_vehicle_get_vx(a0: u64, a1: *mut f64) -> i32;
    fn opdk_vehicle_get_vy(a0: u64, a1: *mut f64) -> i32;
    fn opdk_vehicle_get_vz(a0: u64, a1: *mut f64) -> i32;
    fn opdk_vehicle_get_wheel(a0: u64, a1: i32, a2: *mut u64) -> i32;
    fn opdk_vehicle_get_x(a0: u64, a1: *mut f64) -> i32;
    fn opdk_vehicle_get_y(a0: u64, a1: *mut f64) -> i32;
    fn opdk_vehicle_get_yaw(a0: u64, a1: *mut f64) -> i32;
    fn opdk_vehicle_get_z(a0: u64, a1: *mut f64) -> i32;
    fn opdk_vehicle_hit_wall(a0: u64) -> i32;
    fn opdk_vehicle_is_on_floor(a0: u64) -> i32;
    fn opdk_vehicle_set_all_grounded(a0: u64, a1: i32) -> i32;
    fn opdk_vehicle_set_body(a0: u64, a1: u64) -> i32;
    fn opdk_vehicle_set_capsule(a0: u64, a1: f64) -> i32;
    fn opdk_vehicle_set_enabled(a0: u64, a1: i32) -> i32;
    fn opdk_vehicle_set_forward(a0: u64, a1: f64, a2: f64) -> i32;
    fn opdk_vehicle_set_gravity_enabled(a0: u64, a1: i32) -> i32;
    fn opdk_vehicle_set_max_tilt(a0: u64, a1: f64) -> i32;
    fn opdk_vehicle_set_pitch(a0: u64, a1: f64) -> i32;
    fn opdk_vehicle_set_pos(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_vehicle_set_radius(a0: u64, a1: f64) -> i32;
    fn opdk_vehicle_set_roll(a0: u64, a1: f64) -> i32;
    fn opdk_vehicle_set_tilt_ease(a0: u64, a1: f64) -> i32;
    fn opdk_vehicle_set_velocity(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_vehicle_set_yaw(a0: u64, a1: f64) -> i32;
    fn opdk_vehicle_update_wheels(a0: u64, a1: f64, a2: f64) -> i32;
    fn opdk_vehicle_wheel_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_video_ended(a0: u64) -> i32;
    fn opdk_video_open(a0: u64, a1: *const c_char, a2: i32, a3: *mut u64) -> i32;
    fn opdk_video_pause(a0: u64) -> i32;
    fn opdk_video_picture(a0: u64, a1: *mut u64) -> i32;
    fn opdk_video_play(a0: u64) -> i32;
    fn opdk_video_set(a0: u64, a1: f64, a2: f64) -> i32;
    fn opdk_video_set_time(a0: u64, a1: f64) -> i32;
    fn opdk_video_time(a0: u64, a1: *mut f64, a2: *mut f64) -> i32;
    fn opdk_view(a0: u64, a1: f32, a2: f32, a3: f32, a4: f32) -> i32;
    fn opdk_wheel_get_compression(a0: u64, a1: *mut f64) -> i32;
    fn opdk_wheel_get_contact_y(a0: u64, a1: *mut f64) -> i32;
    fn opdk_wheel_get_grounded(a0: u64) -> i32;
    fn opdk_wheel_get_lx(a0: u64, a1: *mut f64) -> i32;
    fn opdk_wheel_get_lz(a0: u64, a1: *mut f64) -> i32;
    fn opdk_wheel_get_powered(a0: u64) -> i32;
    fn opdk_wheel_get_radius(a0: u64, a1: *mut f64) -> i32;
    fn opdk_wheel_get_rest(a0: u64, a1: *mut f64) -> i32;
    fn opdk_wheel_get_spin(a0: u64, a1: *mut f64) -> i32;
    fn opdk_wheel_get_steered(a0: u64) -> i32;
    fn opdk_wheel_is_grounded(a0: u64) -> i32;
    fn opdk_wheel_set_compression(a0: u64, a1: f64) -> i32;
    fn opdk_wheel_set_contact_y(a0: u64, a1: f64) -> i32;
    fn opdk_wheel_set_grounded(a0: u64, a1: i32) -> i32;
    fn opdk_wheel_set_lx(a0: u64, a1: f64) -> i32;
    fn opdk_wheel_set_lz(a0: u64, a1: f64) -> i32;
    fn opdk_wheel_set_powered(a0: u64, a1: i32) -> i32;
    fn opdk_wheel_set_radius(a0: u64, a1: f64) -> i32;
    fn opdk_wheel_set_rest(a0: u64, a1: f64) -> i32;
    fn opdk_wheel_set_spin(a0: u64, a1: f64) -> i32;
    fn opdk_wheel_set_steered(a0: u64, a1: i32) -> i32;
    fn opdk_world_add_mesh(a0: u64, a1: u64) -> i32;
    fn opdk_world_add_quad(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64, a9: f64, a10: f64, a11: f64, a12: f64) -> i32;
    fn opdk_world_add_tri(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: f64, a9: f64) -> i32;
    fn opdk_world_begin_group(a0: u64, a1: i32) -> i32;
    fn opdk_world_begin_static(a0: u64) -> i32;
    fn opdk_world_clear_static(a0: u64) -> i32;
    fn opdk_world_end_static(a0: u64) -> i32;
    fn opdk_world_fit_static_triangles(a0: u64) -> i32;
    fn opdk_world_get_floor_max_y(a0: u64, a1: *mut f64) -> i32;
    fn opdk_world_get_gx(a0: u64, a1: *mut f64) -> i32;
    fn opdk_world_get_gy(a0: u64, a1: *mut f64) -> i32;
    fn opdk_world_get_gz(a0: u64, a1: *mut f64) -> i32;
    fn opdk_world_get_level_gap(a0: u64, a1: *mut f64) -> i32;
    fn opdk_world_get_max_impulse_dv(a0: u64, a1: *mut f64) -> i32;
    fn opdk_world_get_restitution(a0: u64, a1: *mut f64) -> i32;
    fn opdk_world_get_slide_iters(a0: u64, a1: *mut i32) -> i32;
    fn opdk_world_ground_y_at(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: *mut f64) -> i32;
    fn opdk_world_new_box(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: *mut u64) -> i32;
    fn opdk_world_new_character(a0: u64, a1: f64, a2: *mut u64) -> i32;
    fn opdk_world_new_mesh_collider(a0: u64, a1: *mut u64) -> i32;
    fn opdk_world_new_rigid(a0: u64, a1: f64, a2: f64, a3: *mut u64) -> i32;
    fn opdk_world_new_vehicle(a0: u64, a1: f64, a2: f64, a3: *mut u64) -> i32;
    fn opdk_world_pack_terrain(a0: u64, a1: i32, a2: i32, a3: f64) -> i32;
    fn opdk_world_raycast(a0: u64, a1: f64, a2: f64, a3: f64, a4: f64, a5: f64, a6: f64, a7: f64, a8: *mut f64, a9: *mut f64, a10: *mut f64, a11: *mut f64) -> i32;
    fn opdk_world_remove_body(a0: u64, a1: u64) -> i32;
    fn opdk_world_set_contact_tiles(a0: u64, a1: i32) -> i32;
    fn opdk_world_set_floor_max_angle_y(a0: u64, a1: f64) -> i32;
    fn opdk_world_set_floor_max_y(a0: u64, a1: f64) -> i32;
    fn opdk_world_set_gravity(a0: u64, a1: f64, a2: f64, a3: f64) -> i32;
    fn opdk_world_set_group_enabled(a0: u64, a1: i32, a2: i32) -> i32;
    fn opdk_world_set_gx(a0: u64, a1: f64) -> i32;
    fn opdk_world_set_gy(a0: u64, a1: f64) -> i32;
    fn opdk_world_set_gz(a0: u64, a1: f64) -> i32;
    fn opdk_world_set_level_gap(a0: u64, a1: f64) -> i32;
    fn opdk_world_set_max_impulse_dv(a0: u64, a1: f64) -> i32;
    fn opdk_world_set_restitution(a0: u64, a1: f64) -> i32;
    fn opdk_world_set_slide_iters(a0: u64, a1: i32) -> i32;
    fn opdk_world_static_tri_capacity(a0: u64, a1: *mut i32) -> i32;
    fn opdk_world_static_tri_count(a0: u64, a1: *mut i32) -> i32;
    fn opdk_world_step(a0: u64, a1: f64) -> i32;
}

impl Animator {
    /// Name a time of a clip. False when the model has no such clip.
    pub fn add_event(&self, clip_json: &str, time: f64, name: &str) -> Result<bool> {
        let t1 = c_text(clip_json)?;
        let t3 = c_text(name)?;
        Ok(check(unsafe { opdk_animator_add_event(self.id(), t1.as_ptr(), time, t3.as_ptr()) })? != 0)
    }
    pub fn attach(&self, scene: Scene, obj_id: i32, joint_json: &str) -> Result<()> {
        let t3 = c_text(joint_json)?;
        check(unsafe { opdk_animator_attach(self.id(), scene.id(), obj_id, t3.as_ptr()) })?;
        Ok(())
    }
    /// Place an object at a joint with every Pose into this scene. offset: 16 numbers row by row, in the joint's space. The object keeps its size, times the scale of the model.
    pub fn attach_offset(&self, scene: Scene, obj_id: i32, joint_json: &str, offset_json: &str) -> Result<()> {
        let t3 = c_text(joint_json)?;
        let t4 = c_text(offset_json)?;
        check(unsafe { opdk_animator_attach_offset(self.id(), scene.id(), obj_id, t3.as_ptr(), t4.as_ptr()) })?;
        Ok(())
    }
    pub fn clip(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_animator_clip(self.id(), b, n) })
    }
    /// Name of the newest clip of a layer, "" when nothing plays.
    pub fn clip_layer(&self, layer: i32) -> Result<String> {
        read(|b, n| unsafe { opdk_animator_clip_layer(self.id(), layer, b, n) })
    }
    pub fn detach(&self, scene: Scene, obj_id: i32) -> Result<()> {
        check(unsafe { opdk_animator_detach(self.id(), scene.id(), obj_id) })?;
        Ok(())
    }
    pub fn done(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_animator_done(self.id()) })? != 0)
    }
    /// Whether nothing plays on a layer, or its clip without loop reached the end.
    pub fn done_layer(&self, layer: i32) -> Result<bool> {
        Ok(check(unsafe { opdk_animator_done_layer(self.id(), layer) })? != 0)
    }
    /// Matrix of a joint (name or number) in model space, 16 numbers row by row as for ObjSetTransform16.
    pub fn joint_matrix(&self, joint_json: &str) -> Result<[f64; 16]> {
        let t1 = c_text(joint_json)?;
        let mut o2 = [0 as f64; 16];
        check(unsafe { opdk_animator_joint_matrix(self.id(), t1.as_ptr(), o2.as_mut_ptr()) })?;
        Ok(o2)
    }
    /// The next event of the clips as { "name", "clip", "layer" }, taken out when it fits into the buffer. 0 when there is none.
    pub fn next_event(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_animator_next_event(self.id(), b, n) })
    }
    pub fn play(&self, clip_json: &str) -> Result<bool> {
        let t1 = c_text(clip_json)?;
        Ok(check(unsafe { opdk_animator_play(self.id(), t1.as_ptr()) })? != 0)
    }
    /// options: fade (seconds), speed, weight, loop, layer, time, restart, additive, from (time an additive clip starts from). False when the model has no such clip. The clip that plays already goes on, with the new options.
    pub fn play_options(&self, clip_json: &str, options_json: &str) -> Result<bool> {
        let t1 = c_text(clip_json)?;
        let t2 = c_text(options_json)?;
        Ok(check(unsafe { opdk_animator_play_options(self.id(), t1.as_ptr(), t2.as_ptr()) })? != 0)
    }
    /// Put the pose into an object and place it, as MODEL's Pose does.
    pub fn pose(&self, scene: Scene, obj_id: i32, x: f64, y: f64, z: f64, yaw_deg: f64, scale: f64) -> Result<()> {
        check(unsafe { opdk_animator_pose(self.id(), scene.id(), obj_id, x, y, z, yaw_deg, scale) })?;
        Ok(())
    }
    pub fn root_motion(&self) -> Result<[f64; 4]> {
        let mut o1 = [0 as f64; 4];
        check(unsafe { opdk_animator_root_motion(self.id(), o1.as_mut_ptr()) })?;
        Ok(o1)
    }
    /// The way of the root joint since the last call, for a model placed with this yaw (degrees) and scale; dyaw in degrees.
    pub fn root_motion_yaw_deg_scale(&self, yaw_deg: f64, scale: f64) -> Result<[f64; 4]> {
        let mut o3 = [0 as f64; 4];
        check(unsafe { opdk_animator_root_motion_yaw_deg_scale(self.id(), yaw_deg, scale, o3.as_mut_ptr()) })?;
        Ok(o3)
    }
    /// Give a joint a matrix in model space until the next Update; the joints below follow. none: as the clips have it.
    pub fn set_joint_matrix(&self, joint_json: &str, m_json: &str) -> Result<()> {
        let t1 = c_text(joint_json)?;
        let t2 = c_text(m_json)?;
        check(unsafe { opdk_animator_set_joint_matrix(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    pub fn set_joint_matrix_17(&self, joint_json: &str, m0: f64, m1: f64, m2: f64, m3: f64, m4: f64, m5: f64, m6: f64, m7: f64, m8: f64, m9: f64, m10: f64, m11: f64, m12: f64, m13: f64, m14: f64, m15: f64) -> Result<()> {
        let t1 = c_text(joint_json)?;
        check(unsafe { opdk_animator_set_joint_matrix_17(self.id(), t1.as_ptr(), m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15) })?;
        Ok(())
    }
    /// options: weight, additive, mask and without: lists of joints, each with all below it.
    pub fn set_layer(&self, layer: i32, options_json: &str) -> Result<()> {
        let t2 = c_text(options_json)?;
        check(unsafe { opdk_animator_set_layer(self.id(), layer, t2.as_ptr()) })?;
        Ok(())
    }
    /// Weight of a morph target (name, or number from 0), over what the clips say; none: the clips again.
    pub fn set_morph(&self, morph_json: &str, weight_json: &str) -> Result<bool> {
        let t1 = c_text(morph_json)?;
        let t2 = c_text(weight_json)?;
        Ok(check(unsafe { opdk_animator_set_morph(self.id(), t1.as_ptr(), t2.as_ptr()) })? != 0)
    }
    pub fn set_root_motion(&self, joint_json: &str) -> Result<()> {
        let t1 = c_text(joint_json)?;
        check(unsafe { opdk_animator_set_root_motion(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Keep this joint in place and give its way to RootMotion; none: off. options: turn (true), y (false).
    pub fn set_root_motion_options(&self, joint_json: &str, options_json: &str) -> Result<()> {
        let t1 = c_text(joint_json)?;
        let t2 = c_text(options_json)?;
        check(unsafe { opdk_animator_set_root_motion_options(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    /// Speed of all layers, on top of the speed of each clip.
    pub fn set_speed(&self, speed: f64) -> Result<()> {
        check(unsafe { opdk_animator_set_speed(self.id(), speed) })?;
        Ok(())
    }
    pub fn set_time(&self, time: f64) -> Result<()> {
        check(unsafe { opdk_animator_set_time(self.id(), time) })?;
        Ok(())
    }
    /// Move the newest clip of a layer to a time, without events and root motion.
    pub fn set_time_layer(&self, layer: i32, time: f64) -> Result<()> {
        check(unsafe { opdk_animator_set_time_layer(self.id(), layer, time) })?;
        Ok(())
    }
    pub fn set_weight(&self, layer: i32, weight: f64) -> Result<()> {
        check(unsafe { opdk_animator_set_weight(self.id(), layer, weight) })?;
        Ok(())
    }
    /// Weight of a layer, 0 to 1, reached after fade seconds.
    pub fn set_weight_fade(&self, layer: i32, weight: f64, fade: f64) -> Result<()> {
        check(unsafe { opdk_animator_set_weight_fade(self.id(), layer, weight, fade) })?;
        Ok(())
    }
    pub fn stop(&self) -> Result<()> {
        check(unsafe { opdk_animator_stop(self.id()) })?;
        Ok(())
    }
    pub fn stop_layer(&self, layer: i32) -> Result<()> {
        check(unsafe { opdk_animator_stop_layer(self.id(), layer) })?;
        Ok(())
    }
    /// Fade a layer out; layer 1 goes to the pose at rest.
    pub fn stop_layer_fade(&self, layer: i32, fade: f64) -> Result<()> {
        check(unsafe { opdk_animator_stop_layer_fade(self.id(), layer, fade) })?;
        Ok(())
    }
    pub fn time(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_animator_time(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn time_layer(&self, layer: i32) -> Result<f64> {
        let mut o2 = 0 as f64;
        check(unsafe { opdk_animator_time_layer(self.id(), layer, &mut o2) })?;
        Ok(o2)
    }
    /// Move everything on by dt seconds. Matrices of SetJointMatrix are gone after it.
    pub fn update(&self, dt: f64) -> Result<()> {
        check(unsafe { opdk_animator_update(self.id(), dt) })?;
        Ok(())
    }
}

impl Bake {
    /// What changed in the scene since the bake: "" or names out of settings, objects, materials, textures, lights, engine. Reads geometry and picture files, for editors.
    pub fn check(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_bake_check(self.id(), b, n) })
    }
    /// The same, also compared with the options for the next Bake.
    pub fn check_options(&self, options_json: &str) -> Result<String> {
        let t1 = c_text(options_json)?;
        read(|b, n| unsafe { opdk_bake_check_options(self.id(), t1.as_ptr(), b, n) })
    }
    /// "loading", "ready" or "failed".
    pub fn state(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_bake_state(self.id(), b, n) })
    }
}

impl BakeJob {
    /// 0 to 1, never falls.
    pub fn progress(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_bake_job_progress(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Writes the light into a file of the stage folder. False with a log line when that fails.
    pub fn save(&self, path: &str) -> Result<bool> {
        let t1 = c_text(path)?;
        Ok(check(unsafe { opdk_bake_job_save(self.id(), t1.as_ptr()) })? != 0)
    }
    /// "charts", "tracing", "finishing", "done", else the error.
    pub fn status(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_bake_job_status(self.id(), b, n) })
    }
    /// Works for about ms milliseconds. True: finished, or ended by an error that Status names.
    pub fn step(&self, ms: f64) -> Result<bool> {
        Ok(check(unsafe { opdk_bake_job_step(self.id(), ms) })? != 0)
    }
}

impl Body {
    pub fn add_velocity(&self, x: f64, y: f64, z: f64) -> Result<()> {
        check(unsafe { opdk_body_add_velocity(self.id(), x, y, z) })?;
        Ok(())
    }
    pub fn get_enabled(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_body_get_enabled(self.id()) })? != 0)
    }
    pub fn get_floor_nx(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_floor_nx(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_floor_ny(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_floor_ny(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_floor_nz(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_floor_nz(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_floor_threshold_ny(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_floor_threshold_ny(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_fwd_x(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_fwd_x(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_fwd_z(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_fwd_z(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_half_len(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_half_len(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_hx(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_hx(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_hy(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_hy(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_hz(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_hz(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_imp_x(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_imp_x(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_imp_z(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_imp_z(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_impulse_x(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_impulse_x(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_impulse_z(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_impulse_z(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_layer(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_body_get_layer(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_mask(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_body_get_mask(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_mass(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_mass(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_on_floor(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_body_get_on_floor(self.id()) })? != 0)
    }
    pub fn get_pos(&self) -> Result<(f64, f64, f64)> {
        let mut o1 = 0 as f64;
        let mut o2 = 0 as f64;
        let mut o3 = 0 as f64;
        check(unsafe { opdk_body_get_pos(self.id(), &mut o1, &mut o2, &mut o3) })?;
        Ok((o1, o2, o3))
    }
    pub fn get_radius(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_radius(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_smooth_contacts(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_body_get_smooth_contacts(self.id()) })? != 0)
    }
    pub fn get_snap(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_body_get_snap(self.id()) })? != 0)
    }
    pub fn get_use_gravity(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_body_get_use_gravity(self.id()) })? != 0)
    }
    pub fn get_velocity(&self) -> Result<(f64, f64, f64)> {
        let mut o1 = 0 as f64;
        let mut o2 = 0 as f64;
        let mut o3 = 0 as f64;
        check(unsafe { opdk_body_get_velocity(self.id(), &mut o1, &mut o2, &mut o3) })?;
        Ok((o1, o2, o3))
    }
    pub fn get_vx(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_vx(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_vy(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_vy(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_vz(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_vz(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_wall_hit(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_body_get_wall_hit(self.id()) })? != 0)
    }
    pub fn get_wall_nx(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_wall_nx(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_wall_nz(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_wall_nz(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_x(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_x(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_y(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_y(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_z(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_get_z(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn hit_wall(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_body_hit_wall(self.id()) })? != 0)
    }
    pub fn is_on_floor(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_body_is_on_floor(self.id()) })? != 0)
    }
    pub fn set_box(&self, hx: f64, hy: f64, hz: f64) -> Result<()> {
        check(unsafe { opdk_body_set_box(self.id(), hx, hy, hz) })?;
        Ok(())
    }
    pub fn set_capsule(&self, half_len: f64) -> Result<()> {
        check(unsafe { opdk_body_set_capsule(self.id(), half_len) })?;
        Ok(())
    }
    pub fn set_collision_layer(&self, l: i32) -> Result<()> {
        check(unsafe { opdk_body_set_collision_layer(self.id(), l) })?;
        Ok(())
    }
    pub fn set_collision_mask(&self, m: i32) -> Result<()> {
        check(unsafe { opdk_body_set_collision_mask(self.id(), m) })?;
        Ok(())
    }
    pub fn set_enabled(&self, e: i32) -> Result<()> {
        check(unsafe { opdk_body_set_enabled(self.id(), e) })?;
        Ok(())
    }
    pub fn set_floor_nx(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_floor_nx(self.id(), value) })?;
        Ok(())
    }
    pub fn set_floor_ny(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_floor_ny(self.id(), value) })?;
        Ok(())
    }
    pub fn set_floor_nz(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_floor_nz(self.id(), value) })?;
        Ok(())
    }
    pub fn set_floor_threshold_ny(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_floor_threshold_ny(self.id(), value) })?;
        Ok(())
    }
    pub fn set_forward(&self, fx: f64, fz: f64) -> Result<()> {
        check(unsafe { opdk_body_set_forward(self.id(), fx, fz) })?;
        Ok(())
    }
    pub fn set_fwd_x(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_fwd_x(self.id(), value) })?;
        Ok(())
    }
    pub fn set_fwd_z(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_fwd_z(self.id(), value) })?;
        Ok(())
    }
    pub fn set_gravity_enabled(&self, g: i32) -> Result<()> {
        check(unsafe { opdk_body_set_gravity_enabled(self.id(), g) })?;
        Ok(())
    }
    pub fn set_half_len(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_half_len(self.id(), value) })?;
        Ok(())
    }
    pub fn set_hx(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_hx(self.id(), value) })?;
        Ok(())
    }
    pub fn set_hy(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_hy(self.id(), value) })?;
        Ok(())
    }
    pub fn set_hz(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_hz(self.id(), value) })?;
        Ok(())
    }
    pub fn set_imp_x(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_imp_x(self.id(), value) })?;
        Ok(())
    }
    pub fn set_imp_z(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_imp_z(self.id(), value) })?;
        Ok(())
    }
    pub fn set_layer(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_body_set_layer(self.id(), value) })?;
        Ok(())
    }
    pub fn set_mask(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_body_set_mask(self.id(), value) })?;
        Ok(())
    }
    pub fn set_mass(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_mass(self.id(), value) })?;
        Ok(())
    }
    pub fn set_on_floor(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_body_set_on_floor(self.id(), value) })?;
        Ok(())
    }
    pub fn set_pos(&self, x: f64, y: f64, z: f64) -> Result<()> {
        check(unsafe { opdk_body_set_pos(self.id(), x, y, z) })?;
        Ok(())
    }
    pub fn set_radius(&self, r: f64) -> Result<()> {
        check(unsafe { opdk_body_set_radius(self.id(), r) })?;
        Ok(())
    }
    pub fn set_smooth_contacts(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_body_set_smooth_contacts(self.id(), on) })?;
        Ok(())
    }
    pub fn set_snap(&self, s: i32) -> Result<()> {
        check(unsafe { opdk_body_set_snap(self.id(), s) })?;
        Ok(())
    }
    pub fn set_use_gravity(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_body_set_use_gravity(self.id(), value) })?;
        Ok(())
    }
    pub fn set_velocity(&self, x: f64, y: f64, z: f64) -> Result<()> {
        check(unsafe { opdk_body_set_velocity(self.id(), x, y, z) })?;
        Ok(())
    }
    pub fn set_vx(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_vx(self.id(), value) })?;
        Ok(())
    }
    pub fn set_vy(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_vy(self.id(), value) })?;
        Ok(())
    }
    pub fn set_vz(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_vz(self.id(), value) })?;
        Ok(())
    }
    pub fn set_wall_hit(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_body_set_wall_hit(self.id(), value) })?;
        Ok(())
    }
    pub fn set_wall_nx(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_wall_nx(self.id(), value) })?;
        Ok(())
    }
    pub fn set_wall_nz(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_wall_nz(self.id(), value) })?;
        Ok(())
    }
    pub fn set_x(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_x(self.id(), value) })?;
        Ok(())
    }
    pub fn set_y(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_y(self.id(), value) })?;
        Ok(())
    }
    pub fn set_z(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_body_set_z(self.id(), value) })?;
        Ok(())
    }
    pub fn speed(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_body_speed(self.id(), &mut o1) })?;
        Ok(o1)
    }
}

impl BoxCollider {
    pub fn get_hx(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_box_collider_get_hx(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_hy(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_box_collider_get_hy(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_hz(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_box_collider_get_hz(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn set_half_extents(&self, hx: f64, hy: f64, hz: f64) -> Result<()> {
        check(unsafe { opdk_box_collider_set_half_extents(self.id(), hx, hy, hz) })?;
        Ok(())
    }
    pub fn set_hx(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_box_collider_set_hx(self.id(), value) })?;
        Ok(())
    }
    pub fn set_hy(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_box_collider_set_hy(self.id(), value) })?;
        Ok(())
    }
    pub fn set_hz(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_box_collider_set_hz(self.id(), value) })?;
        Ok(())
    }
}

impl Box {
    pub fn apply_to(&self, b: Body) -> Result<()> {
        check(unsafe { opdk_box_apply_to(self.id(), b.id()) })?;
        Ok(())
    }
    pub fn corner(&self, cx: f64, cy: f64, cz: f64, sx: i32, sy: i32, sz: i32) -> Result<(f64, f64, f64)> {
        let mut o7 = 0 as f64;
        let mut o8 = 0 as f64;
        let mut o9 = 0 as f64;
        check(unsafe { opdk_box_corner(self.id(), cx, cy, cz, sx, sy, sz, &mut o7, &mut o8, &mut o9) })?;
        Ok((o7, o8, o9))
    }
    pub fn get_fwd_x(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_box_get_fwd_x(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_fwd_z(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_box_get_fwd_z(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_hx(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_box_get_hx(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_hy(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_box_get_hy(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_hz(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_box_get_hz(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn set_forward(&self, fx: f64, fz: f64) -> Result<()> {
        check(unsafe { opdk_box_set_forward(self.id(), fx, fz) })?;
        Ok(())
    }
    pub fn set_fwd_x(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_box_set_fwd_x(self.id(), value) })?;
        Ok(())
    }
    pub fn set_fwd_z(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_box_set_fwd_z(self.id(), value) })?;
        Ok(())
    }
    pub fn set_hx(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_box_set_hx(self.id(), value) })?;
        Ok(())
    }
    pub fn set_hy(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_box_set_hy(self.id(), value) })?;
        Ok(())
    }
    pub fn set_hz(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_box_set_hz(self.id(), value) })?;
        Ok(())
    }
}

impl Button {
    /// Left of the text, or in the middle without one.
    pub fn get_picture(&self) -> Result<Picture> {
        let mut o1 = 0u64;
        check(unsafe { opdk_button_get_picture(self.id(), &mut o1) })?;
        Ok(Picture(o1))
    }
    /// Left of the text, or in the middle without one.
    pub fn set_picture(&self, value: Picture) -> Result<()> {
        check(unsafe { opdk_button_set_picture(self.id(), value.id()) })?;
        Ok(())
    }
}

impl Canvas {
    /// Fast full-surface blit from a Lua array of packed 0xRRGGBB integers (1-indexed, length = count, row-major; pixels are made fully opaque), then uploads in one call.
    pub fn blit_packed(&self, data_json: &str, count: i32) -> Result<()> {
        let t1 = c_text(data_json)?;
        check(unsafe { opdk_canvas_blit_packed(self.id(), t1.as_ptr(), count) })?;
        Ok(())
    }
    /// Fill the whole canvas with a colour (r,g,b,a 0-255).
    pub fn clear(&self, r: i32, g: i32, b: i32, a: i32) -> Result<()> {
        check(unsafe { opdk_canvas_clear(self.id(), r, g, b, a) })?;
        Ok(())
    }
    /// Reset the whole canvas to transparent.
    pub fn clear_transparent(&self) -> Result<()> {
        check(unsafe { opdk_canvas_clear_transparent(self.id()) })?;
        Ok(())
    }
    /// Copy another same-size canvas's pixels into this one (marks the whole canvas dirty; the caller uploads). Used for undo: a "base" layer of baked-in edits.
    pub fn copy_from(&self, other: Canvas) -> Result<()> {
        check(unsafe { opdk_canvas_copy_from(self.id(), other.id()) })?;
        Ok(())
    }
    /// Give every fully transparent pixel next to a visible one the colour of its visible neighbours (it stays transparent). A canvas drawn scaled or between pixels then blends its edges into the right colour instead of a dark fringe.
    pub fn extend_edges(&self) -> Result<()> {
        check(unsafe { opdk_canvas_extend_edges(self.id()) })?;
        Ok(())
    }
    /// Fill a capsule (a line from (x0, y0) to (x1, y1) with round ends, `radius` thick on each side) with a smooth edge, blended into the canvas.
    pub fn fill_capsule(&self, x0: f64, y0: f64, x1: f64, y1: f64, radius: f64, r: i32, g: i32, b: i32, a: i32) -> Result<()> {
        check(unsafe { opdk_canvas_fill_capsule(self.id(), x0, y0, x1, y1, radius, r, g, b, a) })?;
        Ok(())
    }
    pub fn fill_capsule_options(&self, x0: f64, y0: f64, x1: f64, y1: f64, radius: f64, r: i32, g: i32, b: i32, a: i32, options_json: &str) -> Result<()> {
        let t10 = c_text(options_json)?;
        check(unsafe { opdk_canvas_fill_capsule_options(self.id(), x0, y0, x1, y1, radius, r, g, b, a, t10.as_ptr()) })?;
        Ok(())
    }
    /// Fill a filled disc (radius in pixels). r,g,b,a are 0-255.
    pub fn fill_circle(&self, cx: i32, cy: i32, radius: i32, r: i32, g: i32, b: i32, a: i32) -> Result<()> {
        check(unsafe { opdk_canvas_fill_circle(self.id(), cx, cy, radius, r, g, b, a) })?;
        Ok(())
    }
    /// Fill the ellipse inside the box (x, y, w, h) with a smooth edge, blended into the canvas.
    pub fn fill_ellipse(&self, x: f64, y: f64, w: f64, h: f64, r: i32, g: i32, b: i32, a: i32) -> Result<()> {
        check(unsafe { opdk_canvas_fill_ellipse(self.id(), x, y, w, h, r, g, b, a) })?;
        Ok(())
    }
    pub fn fill_ellipse_options(&self, x: f64, y: f64, w: f64, h: f64, r: i32, g: i32, b: i32, a: i32, options_json: &str) -> Result<()> {
        let t9 = c_text(options_json)?;
        check(unsafe { opdk_canvas_fill_ellipse_options(self.id(), x, y, w, h, r, g, b, a, t9.as_ptr()) })?;
        Ok(())
    }
    /// Fill a polygon (a flat list {x1, y1, x2, y2, ...}, even-odd rule) with smooth edges, blended into the canvas. Takes the same options as the other shapes except soft.
    pub fn fill_polygon(&self, points_json: &str, r: i32, g: i32, b: i32, a: i32) -> Result<()> {
        let t1 = c_text(points_json)?;
        check(unsafe { opdk_canvas_fill_polygon(self.id(), t1.as_ptr(), r, g, b, a) })?;
        Ok(())
    }
    pub fn fill_polygon_options(&self, points_json: &str, r: i32, g: i32, b: i32, a: i32, options_json: &str) -> Result<()> {
        let t1 = c_text(points_json)?;
        let t6 = c_text(options_json)?;
        check(unsafe { opdk_canvas_fill_polygon_options(self.id(), t1.as_ptr(), r, g, b, a, t6.as_ptr()) })?;
        Ok(())
    }
    /// Fill an axis-aligned rectangle (clipped to the canvas). r,g,b,a are 0-255.
    pub fn fill_rect(&self, x: i32, y: i32, w: i32, h: i32, r: i32, g: i32, b: i32, a: i32) -> Result<()> {
        check(unsafe { opdk_canvas_fill_rect(self.id(), x, y, w, h, r, g, b, a) })?;
        Ok(())
    }
    /// Fill a rounded rectangle with a smooth edge, blended into the canvas (see the options above). The options can also give radii = {topLeft, topRight, bottomRight, bottomLeft} in place of one radius.
    pub fn fill_round_rect(&self, x: f64, y: f64, w: f64, h: f64, radius: f64, r: i32, g: i32, b: i32, a: i32) -> Result<()> {
        check(unsafe { opdk_canvas_fill_round_rect(self.id(), x, y, w, h, radius, r, g, b, a) })?;
        Ok(())
    }
    pub fn fill_round_rect_options(&self, x: f64, y: f64, w: f64, h: f64, radius: f64, r: i32, g: i32, b: i32, a: i32, options_json: &str) -> Result<()> {
        let t10 = c_text(options_json)?;
        check(unsafe { opdk_canvas_fill_round_rect_options(self.id(), x, y, w, h, radius, r, g, b, a, t10.as_ptr()) })?;
        Ok(())
    }
    /// Fill a triangle with smooth edges, blended into the canvas.
    pub fn fill_triangle(&self, x1: f64, y1: f64, x2: f64, y2: f64, x3: f64, y3: f64, r: i32, g: i32, b: i32, a: i32) -> Result<()> {
        check(unsafe { opdk_canvas_fill_triangle(self.id(), x1, y1, x2, y2, x3, y3, r, g, b, a) })?;
        Ok(())
    }
    pub fn fill_triangle_options(&self, x1: f64, y1: f64, x2: f64, y2: f64, x3: f64, y3: f64, r: i32, g: i32, b: i32, a: i32, options_json: &str) -> Result<()> {
        let t11 = c_text(options_json)?;
        check(unsafe { opdk_canvas_fill_triangle_options(self.id(), x1, y1, x2, y2, x3, y3, r, g, b, a, t11.as_ptr()) })?;
        Ok(())
    }
    pub fn get_height(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_canvas_get_height(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_width(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_canvas_get_width(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Paste a Texture onto the canvas with its top-left at (x, y), alpha-blended over the existing pixels. Pixels falling outside the canvas are ignored. Reads the texture back from the GPU (one-off cost), so avoid per-frame use.
    pub fn paste_texture(&self, tex: Picture, x: i32, y: i32) -> Result<()> {
        check(unsafe { opdk_canvas_paste_texture(self.id(), tex.id(), x, y) })?;
        Ok(())
    }
    /// Paste a Texture onto the canvas scaled by scale and rotated by rotationDeg (clockwise).
    pub fn paste_texture_transformed(&self, tex: Picture, x: i32, y: i32, scale: f32, rotation_deg: f32, anchor: &str) -> Result<()> {
        let t6 = c_text(anchor)?;
        check(unsafe { opdk_canvas_paste_texture_transformed(self.id(), tex.id(), x, y, scale, rotation_deg, t6.as_ptr()) })?;
        Ok(())
    }
    /// Set one pixel. r,g,b,a are 0-255. Out-of-range coords are ignored.
    pub fn set_pixel(&self, x: i32, y: i32, r: i32, g: i32, b: i32, a: i32) -> Result<()> {
        check(unsafe { opdk_canvas_set_pixel(self.id(), x, y, r, g, b, a) })?;
        Ok(())
    }
    /// Stamp a thick line (a brush stroke) as overlapping discs of the given radius, entirely in C#. One Lua call paints a whole stroke instead of hundreds.
    pub fn stroke_line(&self, x0: i32, y0: i32, x1: i32, y1: i32, radius: i32, r: i32, g: i32, b: i32, a: i32) -> Result<()> {
        check(unsafe { opdk_canvas_stroke_line(self.id(), x0, y0, x1, y1, radius, r, g, b, a) })?;
        Ok(())
    }
    /// Push pending pixel edits to the GPU (only the changed region). No-op if clean.
    pub fn upload(&self) -> Result<()> {
        check(unsafe { opdk_canvas_upload(self.id()) })?;
        Ok(())
    }
    /// Upload with options (all optional): extendEdges = true runs ExtendEdges first; release = true then lets go of the CPU copy of the pixels, for a canvas that is drawn but no longer edited (halves its memory).
    pub fn upload_options(&self, options_json: &str) -> Result<()> {
        let t1 = c_text(options_json)?;
        check(unsafe { opdk_canvas_upload_options(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
}

impl Caps {
    pub fn get_backend(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_caps_get_backend(self.id(), b, n) })
    }
    pub fn get_compute(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_caps_get_compute(self.id()) })? != 0)
    }
    pub fn get_gpu(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_caps_get_gpu(self.id(), b, n) })
    }
    pub fn get_gpu_timer(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_caps_get_gpu_timer(self.id()) })? != 0)
    }
    pub fn get_hdr(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_caps_get_hdr(self.id()) })? != 0)
    }
    pub fn get_level(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_caps_get_level(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_max_texture(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_caps_get_max_texture(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_ray_effects(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_caps_get_ray_effects(self.id()) })? != 0)
    }
    pub fn get_texture_units(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_caps_get_texture_units(self.id(), &mut o1) })?;
        Ok(o1)
    }
}

impl CapsuleCollider {
    pub fn get_hsx(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_capsule_collider_get_hsx(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_hsy(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_capsule_collider_get_hsy(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_hsz(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_capsule_collider_get_hsz(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_r(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_capsule_collider_get_r(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn set_hsx(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_capsule_collider_set_hsx(self.id(), value) })?;
        Ok(())
    }
    pub fn set_hsy(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_capsule_collider_set_hsy(self.id(), value) })?;
        Ok(())
    }
    pub fn set_hsz(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_capsule_collider_set_hsz(self.id(), value) })?;
        Ok(())
    }
    pub fn set_r(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_capsule_collider_set_r(self.id(), value) })?;
        Ok(())
    }
}

impl Choice {
    pub fn add(&self, option: &str) -> Result<()> {
        let t1 = c_text(option)?;
        check(unsafe { opdk_choice_add(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    pub fn clear(&self) -> Result<()> {
        check(unsafe { opdk_choice_clear(self.id()) })?;
        Ok(())
    }
    /// The chosen text.
    pub fn get_chosen(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_choice_get_chosen(self.id(), b, n) })
    }
    pub fn get_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_choice_get_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Number of the chosen text, from 0. -1 while there is none.
    pub fn get_index(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_choice_get_index(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Number of the chosen text, from 0. -1 while there is none.
    pub fn set_index(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_choice_set_index(self.id(), value) })?;
        Ok(())
    }
}

impl Collider {
    pub fn bound_radius(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_collider_bound_radius(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn collide_with(&self, other_json: &str) -> Result<bool> {
        let t1 = c_text(other_json)?;
        Ok(check(unsafe { opdk_collider_collide_with(self.id(), t1.as_ptr()) })? != 0)
    }
    pub fn get_cx(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_collider_get_cx(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_cy(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_collider_get_cy(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_cz(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_collider_get_cz(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn hits_ray(&self, r: Ray) -> Result<bool> {
        Ok(check(unsafe { opdk_collider_hits_ray(self.id(), r.id()) })? != 0)
    }
    pub fn raycast(&self, ox: f64, oy: f64, oz: f64, dx: f64, dy: f64, dz: f64, max_dist: f64) -> Result<f64> {
        let mut o8 = 0 as f64;
        check(unsafe { opdk_collider_raycast(self.id(), ox, oy, oz, dx, dy, dz, max_dist, &mut o8) })?;
        Ok(o8)
    }
    pub fn raycast_unit(&self, ox: f64, oy: f64, oz: f64, dx: f64, dy: f64, dz: f64, max_dist: f64) -> Result<f64> {
        let mut o8 = 0 as f64;
        check(unsafe { opdk_collider_raycast_unit(self.id(), ox, oy, oz, dx, dy, dz, max_dist, &mut o8) })?;
        Ok(o8)
    }
    pub fn set_center(&self, x: f64, y: f64, z: f64) -> Result<()> {
        check(unsafe { opdk_collider_set_center(self.id(), x, y, z) })?;
        Ok(())
    }
    pub fn set_cx(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_collider_set_cx(self.id(), value) })?;
        Ok(())
    }
    pub fn set_cy(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_collider_set_cy(self.id(), value) })?;
        Ok(())
    }
    pub fn set_cz(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_collider_set_cz(self.id(), value) })?;
        Ok(())
    }
    pub fn set_tag(&self, tag_json: &str) -> Result<()> {
        let t1 = c_text(tag_json)?;
        check(unsafe { opdk_collider_set_tag(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
}

impl Decal {
    /// Several values, all or none.
    pub fn set(&self, values_json: &str) -> Result<()> {
        let t1 = c_text(values_json)?;
        check(unsafe { opdk_decal_set(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// One value. none: back to the default.
    pub fn set_key_value(&self, key: &str, value_json: &str) -> Result<()> {
        let t1 = c_text(key)?;
        let t2 = c_text(value_json)?;
        check(unsafe { opdk_decal_set_key_value(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
}

impl Element {
    /// Sends the keys to this element. In a window only while it is open.
    pub fn focus(&self) -> Result<()> {
        check(unsafe { opdk_element_focus(self.id()) })?;
        Ok(())
    }
    /// It and all panels around it are enabled.
    pub fn get_active(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_element_get_active(self.id()) })? != 0)
    }
    /// true in the frame in which the player changed its value.
    pub fn get_changed(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_element_get_changed(self.id()) })? != 0)
    }
    /// true in the frame in which it was chosen by mouse, key or gamepad.
    pub fn get_clicked(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_element_get_clicked(self.id()) })? != 0)
    }
    /// false: shown weaker and can't be used.
    pub fn get_enabled(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_element_get_enabled(self.id()) })? != 0)
    }
    /// The keys go to this element.
    pub fn get_focused(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_element_get_focused(self.id()) })? != 0)
    }
    /// 0 to 1: how far it is lit up by mouse or keys.
    pub fn get_glow(&self) -> Result<f32> {
        let mut o1 = 0 as f32;
        check(unsafe { opdk_element_get_glow(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// 0: the height of a row.
    pub fn get_height(&self) -> Result<f32> {
        let mut o1 = 0 as f32;
        check(unsafe { opdk_element_get_height(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// The mouse is on it.
    pub fn get_hovered(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_element_get_hovered(self.id()) })? != 0)
    }
    /// label, button, toggle ...: the name its style values have.
    pub fn get_kind(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_element_get_kind(self.id(), b, n) })
    }
    /// For the game, not shown.
    pub fn get_name(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_element_get_name(self.id(), b, n) })
    }
    pub fn get_text(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_element_get_text(self.id(), b, n) })
    }
    pub fn get_visible(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_element_get_visible(self.id()) })? != 0)
    }
    /// 0: as wide as its content, or as its panel in a column.
    pub fn get_width(&self) -> Result<f32> {
        let mut o1 = 0 as f32;
        check(unsafe { opdk_element_get_width(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_x(&self) -> Result<f32> {
        let mut o1 = 0 as f32;
        check(unsafe { opdk_element_get_x(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_y(&self) -> Result<f32> {
        let mut o1 = 0 as f32;
        check(unsafe { opdk_element_get_y(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Takes it out of its panel for good.
    pub fn remove(&self) -> Result<()> {
        check(unsafe { opdk_element_remove(self.id()) })?;
        Ok(())
    }
    /// false: shown weaker and can't be used.
    pub fn set_enabled(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_element_set_enabled(self.id(), value) })?;
        Ok(())
    }
    /// 0: the height of a row.
    pub fn set_height(&self, value: f32) -> Result<()> {
        check(unsafe { opdk_element_set_height(self.id(), value) })?;
        Ok(())
    }
    /// For the game, not shown.
    pub fn set_name(&self, value: &str) -> Result<()> {
        let t1 = c_text(value)?;
        check(unsafe { opdk_element_set_name(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// A style value of this element alone, such as "fill", "#AA3344".
    pub fn set_style(&self, name: &str, value: &str) -> Result<()> {
        let t1 = c_text(name)?;
        let t2 = c_text(value)?;
        check(unsafe { opdk_element_set_style(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    pub fn set_text(&self, value: &str) -> Result<()> {
        let t1 = c_text(value)?;
        check(unsafe { opdk_element_set_text(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    pub fn set_visible(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_element_set_visible(self.id(), value) })?;
        Ok(())
    }
    /// 0: as wide as its content, or as its panel in a column.
    pub fn set_width(&self, value: f32) -> Result<()> {
        check(unsafe { opdk_element_set_width(self.id(), value) })?;
        Ok(())
    }
    pub fn set_x(&self, value: f32) -> Result<()> {
        check(unsafe { opdk_element_set_x(self.id(), value) })?;
        Ok(())
    }
    pub fn set_y(&self, value: f32) -> Result<()> {
        check(unsafe { opdk_element_set_y(self.id(), value) })?;
        Ok(())
    }
    /// A number of its style.
    pub fn size(&self, name: &str) -> Result<f32> {
        let t1 = c_text(name)?;
        let mut o2 = 0 as f32;
        check(unsafe { opdk_element_size(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(o2)
    }
    /// A text of its style.
    pub fn word(&self, name: &str) -> Result<String> {
        let t1 = c_text(name)?;
        read(|b, n| unsafe { opdk_element_word(self.id(), t1.as_ptr(), b, n) })
    }
}

impl Emitter {
    /// Removes the live particles.
    pub fn clear(&self) -> Result<()> {
        check(unsafe { opdk_emitter_clear(self.id()) })?;
        Ok(())
    }
    /// Particles at once, times the share.
    pub fn emit(&self, count: i32) -> Result<()> {
        check(unsafe { opdk_emitter_emit(self.id(), count) })?;
        Ok(())
    }
    /// Live particles.
    pub fn get_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_emitter_get_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Whether more particles will come.
    pub fn get_running(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_emitter_get_running(self.id()) })? != 0)
    }
    /// The place, without a table.
    pub fn move_to(&self, x: f64, y: f64, z: f64) -> Result<()> {
        check(unsafe { opdk_emitter_move_to(self.id(), x, y, z) })?;
        Ok(())
    }
    /// Several values, all or none.
    pub fn set(&self, values_json: &str) -> Result<()> {
        let t1 = c_text(values_json)?;
        check(unsafe { opdk_emitter_set(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// One value. none: back to the default.
    pub fn set_key_value(&self, key: &str, value_json: &str) -> Result<()> {
        let t1 = c_text(key)?;
        let t2 = c_text(value_json)?;
        check(unsafe { opdk_emitter_set_key_value(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    /// From the beginning: clock, bursts, prewarm. Live particles stay.
    pub fn start(&self) -> Result<()> {
        check(unsafe { opdk_emitter_start(self.id()) })?;
        Ok(())
    }
    /// No new particles. The live ones go on.
    pub fn stop(&self) -> Result<()> {
        check(unsafe { opdk_emitter_stop(self.id()) })?;
        Ok(())
    }
    /// Moves on by dt seconds, at most one.
    pub fn update(&self, dt: f64) -> Result<()> {
        check(unsafe { opdk_emitter_update(self.id(), dt) })?;
        Ok(())
    }
}

impl Engine {
    /// The bits of an action, as for keys.
    pub fn action(&self, action: &str) -> Result<i32> {
        let t1 = c_text(action)?;
        check(unsafe { opdk_action(self.id(), t1.as_ptr()) })
    }
    /// The binding of what was pressed this frame, for a screen where the player picks keys. "" for nothing.
    pub fn any_pressed(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_any_pressed(self.id(), b, n) })
    }
    /// 1: closing the window only sends event 4.
    pub fn ask_before_closing(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_ask_before_closing(self.id(), on) })?;
        Ok(())
    }
    /// The value of an action from -1 to 1.
    pub fn axis(&self, action: &str) -> Result<f32> {
        let t1 = c_text(action)?;
        let mut o2 = 0 as f32;
        check(unsafe { opdk_axis(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(o2)
    }
    /// Gives an action its bindings, with spaces between them: "key:Space pad:A", "-key:Left key:Right pad:LeftX".
    pub fn bind(&self, action: &str, bindings: &str) -> Result<()> {
        let t1 = c_text(action)?;
        let t2 = c_text(bindings)?;
        check(unsafe { opdk_bind(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    pub fn bindings(&self, action: &str) -> Result<String> {
        let t1 = c_text(action)?;
        read(|b, n| unsafe { opdk_bindings(self.id(), t1.as_ptr(), b, n) })
    }
    /// Keeps the picture of the next frame for opdk_captured. Call it before opdk_begin_frame.
    pub fn capture(&self) -> Result<()> {
        check(unsafe { opdk_capture(self.id()) })?;
        Ok(())
    }
    /// Writes the next frame as a new PNG file.
    pub fn capture_png(&self, path: &str) -> Result<()> {
        let t1 = c_text(path)?;
        check(unsafe { opdk_capture_png(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    pub fn clear_clip(&self) -> Result<()> {
        check(unsafe { opdk_clear_clip(self.id()) })?;
        Ok(())
    }
    pub fn clear_view(&self) -> Result<()> {
        check(unsafe { opdk_clear_view(self.id()) })?;
        Ok(())
    }
    /// Cuts off everything outside of this rectangle until opdk_clear_clip.
    pub fn clip(&self, x: f32, y: f32, width: f32, height: f32) -> Result<()> {
        check(unsafe { opdk_clip(self.id(), x, y, width, height) })?;
        Ok(())
    }
    /// Text of the clipboard.
    pub fn clipboard(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_clipboard(self.id(), b, n) })
    }
    pub fn colliders_box(&self, cx: f64, cy: f64, cz: f64, hx: f64, hy: f64, hz: f64) -> Result<BoxCollider> {
        let mut o7 = 0u64;
        check(unsafe { opdk_colliders_box(self.id(), cx, cy, cz, hx, hy, hz, &mut o7) })?;
        Ok(BoxCollider(o7))
    }
    pub fn colliders_capsule(&self, cx: f64, cy: f64, cz: f64, hsx: f64, hsy: f64, hsz: f64, r: f64) -> Result<CapsuleCollider> {
        let mut o8 = 0u64;
        check(unsafe { opdk_colliders_capsule(self.id(), cx, cy, cz, hsx, hsy, hsz, r, &mut o8) })?;
        Ok(CapsuleCollider(o8))
    }
    pub fn colliders_capsule_y(&self, cx: f64, cy: f64, cz: f64, half_height: f64, r: f64) -> Result<CapsuleCollider> {
        let mut o6 = 0u64;
        check(unsafe { opdk_colliders_capsule_y(self.id(), cx, cy, cz, half_height, r, &mut o6) })?;
        Ok(CapsuleCollider(o6))
    }
    pub fn colliders_ray(&self, ox: f64, oy: f64, oz: f64, dx: f64, dy: f64, dz: f64, len: f64) -> Result<Ray> {
        let mut o8 = 0u64;
        check(unsafe { opdk_colliders_ray(self.id(), ox, oy, oz, dx, dy, dz, len, &mut o8) })?;
        Ok(Ray(o8))
    }
    pub fn colliders_sphere(&self, cx: f64, cy: f64, cz: f64, r: f64) -> Result<SphereCollider> {
        let mut o5 = 0u64;
        check(unsafe { opdk_colliders_sphere(self.id(), cx, cy, cz, r, &mut o5) })?;
        Ok(SphereCollider(o5))
    }
    pub fn draw_circle(&self, x: f32, y: f32, radius: f32, colour: u32) -> Result<()> {
        check(unsafe { opdk_draw_circle(self.id(), x, y, radius, colour) })?;
        Ok(())
    }
    pub fn draw_frame(&self, x: f32, y: f32, width: f32, height: f32, thickness: f32, colour: u32) -> Result<()> {
        check(unsafe { opdk_draw_frame(self.id(), x, y, width, height, thickness, colour) })?;
        Ok(())
    }
    pub fn draw_line(&self, x0: f32, y0: f32, x1: f32, y1: f32, thickness: f32, colour: u32) -> Result<()> {
        check(unsafe { opdk_draw_line(self.id(), x0, y0, x1, y1, thickness, colour) })?;
        Ok(())
    }
    /// One picture as it is.
    pub fn draw_picture(&self, picture: Picture, x: f32, y: f32) -> Result<()> {
        check(unsafe { opdk_draw_picture(self.id(), picture.id(), x, y) })?;
        Ok(())
    }
    /// A filled shape without dents: x and y of every point.
    pub fn draw_polygon(&self, points: &[f32], colour: u32) -> Result<()> {
        check(unsafe { opdk_draw_polygon(self.id(), points.as_ptr(), points.len() as i32, colour) })?;
        Ok(())
    }
    pub fn draw_rectangle(&self, x: f32, y: f32, width: f32, height: f32, colour: u32) -> Result<()> {
        check(unsafe { opdk_draw_rectangle(self.id(), x, y, width, height, colour) })?;
        Ok(())
    }
    pub fn draw_ring(&self, x: f32, y: f32, radius: f32, thickness: f32, colour: u32) -> Result<()> {
        check(unsafe { opdk_draw_ring(self.id(), x, y, radius, thickness, colour) })?;
        Ok(())
    }
    /// A rectangle with round corners. soft: width of its smooth border, 1 for a clean edge, more for a shadow.
    pub fn draw_rounded(&self, x: f32, y: f32, width: f32, height: f32, radius: f32, top: u32, bottom: u32, soft: f32) -> Result<()> {
        check(unsafe { opdk_draw_rounded(self.id(), x, y, width, height, radius, top, bottom, soft) })?;
        Ok(())
    }
    /// The picture of a 3D scene after opdk_scene_render.
    pub fn draw_scene(&self, scene: Scene, x: f32, y: f32) -> Result<()> {
        check(unsafe { opdk_draw_scene(self.id(), scene.id(), x, y) })?;
        Ok(())
    }
    /// Text with an outline (0 in its last two digits: none). anchor: topleft, top, topright, left, center, right, bottomleft, bottom, bottomright. max_width 0: as wide as it is.
    pub fn draw_text(&self, font: Font, text: &str, x: f32, y: f32, colour: u32, outline: u32, anchor: &str, scale: f32, max_width: f32, angle: f32) -> Result<()> {
        let t2 = c_text(text)?;
        let t7 = c_text(anchor)?;
        check(unsafe { opdk_draw_text(self.id(), font.id(), t2.as_ptr(), x, y, colour, outline, t7.as_ptr(), scale, max_width, angle) })?;
        Ok(())
    }
    /// Moves a volume group to a part of its volume, such as "music" to 0.3 while a message speaks, and with 1 back again.
    pub fn duck(&self, group: &str, level: f64, seconds: f64) -> Result<()> {
        let t1 = c_text(group)?;
        check(unsafe { opdk_duck(self.id(), t1.as_ptr(), level, seconds) })?;
        Ok(())
    }
    /// Shows what was drawn since opdk_begin_frame.
    pub fn end_frame(&self) -> Result<()> {
        check(unsafe { opdk_end_frame(self.id()) })?;
        Ok(())
    }
    pub fn event_text(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_event_text(self.id(), b, n) })
    }
    /// Input of a program with its own window, or none: key, mouse, button, wheel and text.
    pub fn feed_key(&self, name: &str, down: i32) -> Result<()> {
        let t1 = c_text(name)?;
        check(unsafe { opdk_feed_key(self.id(), t1.as_ptr(), down) })?;
        Ok(())
    }
    pub fn feed_mouse(&self, x: f32, y: f32) -> Result<()> {
        check(unsafe { opdk_feed_mouse(self.id(), x, y) })?;
        Ok(())
    }
    pub fn feed_mouse_button(&self, name: &str, down: i32) -> Result<()> {
        let t1 = c_text(name)?;
        check(unsafe { opdk_feed_mouse_button(self.id(), t1.as_ptr(), down) })?;
        Ok(())
    }
    pub fn feed_text(&self, text: &str) -> Result<()> {
        let t1 = c_text(text)?;
        check(unsafe { opdk_feed_text(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    pub fn feed_wheel(&self, x: f32, y: f32) -> Result<()> {
        check(unsafe { opdk_feed_wheel(self.id(), x, y) })?;
        Ok(())
    }
    pub fn file_exists(&self, file: &str) -> Result<bool> {
        let t1 = c_text(file)?;
        Ok(check(unsafe { opdk_file_exists(self.id(), t1.as_ptr()) })? != 0)
    }
    /// The built-in font in a size. styles: "", "bold", "italic" or both with a space.
    pub fn font_create(&self, size: i32, styles: &str) -> Result<Font> {
        let t2 = c_text(styles)?;
        let mut o3 = 0u64;
        check(unsafe { opdk_font_create(self.id(), size, t2.as_ptr(), &mut o3) })?;
        Ok(Font(o3))
    }
    /// A font file of the asset folder in a size, or the built-in font for "". styles as for opdk_font_create.
    pub fn font_load(&self, file: &str, size: i32, styles: &str) -> Result<Font> {
        let t1 = c_text(file)?;
        let t3 = c_text(styles)?;
        let mut o4 = 0u64;
        check(unsafe { opdk_font_load(self.id(), t1.as_ptr(), size, t3.as_ptr(), &mut o4) })?;
        Ok(Font(o4))
    }
    /// Frames of the last second.
    pub fn frames_per_second(&self) -> Result<i32> {
        check(unsafe { opdk_frames_per_second(self.id()) })
    }
    /// What the graphics card and driver can do.
    pub fn graphics(&self) -> Result<Caps> {
        let mut o1 = 0u64;
        check(unsafe { opdk_graphics(self.id(), &mut o1) })?;
        Ok(Caps(o1))
    }
    /// 1 when this library can play videos.
    pub fn has_video(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_has_video(self.id()) })? != 0)
    }
    /// Bulk terrain emission — the WHOLE heightfield mesh + physics + grass in ONE call.
    pub fn heightmaps_build_terrain(&self, scene: Scene, floor_obj: i32, phys: World, hf: Heightfield, splat: Splatmap, w: i32, h: i32, min_y: f64, max_y: f64, cell_size: f64, tex1: i32, tex2: i32, tex3: i32, tex4: i32, grass_density: f64, grass_clump: f64) -> Result<i32> {
        let mut o17 = 0 as i32;
        check(unsafe { opdk_heightmaps_build_terrain(self.id(), scene.id(), floor_obj, phys.id(), hf.id(), splat.id(), w, h, min_y, max_y, cell_size, tex1, tex2, tex3, tex4, grass_density, grass_clump, &mut o17) })?;
        Ok(o17)
    }
    /// Load a raw little-endian uint16 row-major heightfield (w×h samples). Returns an empty (flat zero) field on any error so a broken map renders flat instead of crashing the stage.
    pub fn heightmaps_load(&self, rel_path: &str, w: i32, h: i32) -> Result<Heightfield> {
        let t1 = c_text(rel_path)?;
        let mut o4 = 0u64;
        check(unsafe { opdk_heightmaps_load(self.id(), t1.as_ptr(), w, h, &mut o4) })?;
        Ok(Heightfield(o4))
    }
    /// Load a splat image (RGBA PNG) as per-texel DOMINANT layer indices: R→1, G→2, B→3, A→4 (terrain.lua's layer order). Returns a flat all-layer-1 map on any error.
    pub fn heightmaps_load_splat(&self, rel_path: &str) -> Result<Splatmap> {
        let t1 = c_text(rel_path)?;
        let mut o2 = 0u64;
        check(unsafe { opdk_heightmaps_load_splat(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(Splatmap(o2))
    }
    /// Bits of a key or button: 1 it is down, 2 it went down this frame, 4 it was let go this frame.
    pub fn key(&self, name: &str) -> Result<i32> {
        let t1 = c_text(name)?;
        check(unsafe { opdk_key(self.id(), t1.as_ptr()) })
    }
    /// The language in use, "en" for example.
    pub fn language(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_language(self.id(), b, n) })
    }
    /// The variant of a file for the language in use, "title_fr.png" for "title.png", or the name itself.
    pub fn language_file(&self, file: &str) -> Result<String> {
        let t1 = c_text(file)?;
        read(|b, n| unsafe { opdk_language_file(self.id(), t1.as_ptr(), b, n) })
    }
    /// Every language with texts, with spaces between them.
    pub fn languages(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_languages(self.id(), b, n) })
    }
    /// 1 hides the mouse and keeps it in the window.
    pub fn lock_mouse(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_lock_mouse(self.id(), on) })?;
        Ok(())
    }
    /// 1 when a key for menus was pressed, or is held long enough to count again: left, right, up, down, accept, cancel, next, previous. opdk_bind gives them other keys as ui_left and so on.
    pub fn menu(&self, way: &str) -> Result<bool> {
        let t1 = c_text(way)?;
        Ok(check(unsafe { opdk_menu(self.id(), t1.as_ptr()) })? != 0)
    }
    /// Loads a model of the asset folder (glTF, GLB or OBJ). options_json may be NULL.
    pub fn model_load(&self, file: &str, options_json: &str) -> Result<Model> {
        let t1 = c_text(file)?;
        let t2 = c_text(options_json)?;
        let mut o3 = 0u64;
        check(unsafe { opdk_model_load(self.id(), t1.as_ptr(), t2.as_ptr(), &mut o3) })?;
        Ok(Model(o3))
    }
    /// Plays the clips of a glTF model for one character; none for another kind of model, LastError says why.
    pub fn models_create_animator(&self, model: Model) -> Result<Animator> {
        let mut o2 = 0u64;
        check(unsafe { opdk_models_create_animator(self.id(), model.id(), &mut o2) })?;
        Ok(Animator(o2))
    }
    /// Drop a glTF file from the cache; delete its objects and Unregister first.
    pub fn models_evict(&self, rel_path: &str) -> Result<()> {
        let t1 = c_text(rel_path)?;
        check(unsafe { opdk_models_evict(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Drop only what was loaded with these options.
    pub fn models_evict_options(&self, rel_path: &str, options_json: &str) -> Result<()> {
        let t1 = c_text(rel_path)?;
        let t2 = c_text(options_json)?;
        check(unsafe { opdk_models_evict_options(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    pub fn models_is_ready(&self, rel_path: &str) -> Result<bool> {
        let t1 = c_text(rel_path)?;
        Ok(check(unsafe { opdk_models_is_ready(self.id(), t1.as_ptr()) })? != 0)
    }
    pub fn models_is_ready_options(&self, rel_path: &str, options_json: &str) -> Result<bool> {
        let t1 = c_text(rel_path)?;
        let t2 = c_text(options_json)?;
        Ok(check(unsafe { opdk_models_is_ready_options(self.id(), t1.as_ptr(), t2.as_ptr()) })? != 0)
    }
    /// Why the last Load gave none, "" when it gave a model.
    pub fn models_last_error(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_models_last_error(self.id(), b, n) })
    }
    /// Process memory as "key=megabytes" pairs, without a scene.
    pub fn models_memory_report(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_models_memory_report(self.id(), b, n) })
    }
    /// plan shared atlas sizes before streaming static scenery, with maximum scale per model file.
    pub fn models_plan_model_images(&self, placements_json: &str, height: i32, distance: f64, shortest: f64, fov: f64, terrain: Heightfield, cell: f64, range: f64) -> Result<()> {
        let t1 = c_text(placements_json)?;
        check(unsafe { opdk_models_plan_model_images(self.id(), t1.as_ptr(), height, distance, shortest, fov, terrain.id(), cell, range) })?;
        Ok(())
    }
    /// Worker-thread read ahead of Load; false for non-glTF files.
    pub fn models_preload(&self, rel_path: &str) -> Result<bool> {
        let t1 = c_text(rel_path)?;
        Ok(check(unsafe { opdk_models_preload(self.id(), t1.as_ptr()) })? != 0)
    }
    /// Preload with the options of the later Load.
    pub fn models_preload_options(&self, rel_path: &str, options_json: &str) -> Result<bool> {
        let t1 = c_text(rel_path)?;
        let t2 = c_text(options_json)?;
        Ok(check(unsafe { opdk_models_preload_options(self.id(), t1.as_ptr(), t2.as_ptr()) })? != 0)
    }
    /// Drop the process-wide model file caches (GLB and OBJ; stage exit). Worlds that keep running must reload their models afterwards — OWM3d calls this from World:dispose() only.
    pub fn models_purge_cache(&self) -> Result<()> {
        check(unsafe { opdk_models_purge_cache(self.id()) })?;
        Ok(())
    }
    /// opt in to verified compressed mip chains from the stage texture cache.
    pub fn models_set_compressed_images(&self, scene: Scene, enabled: i32) -> Result<()> {
        check(unsafe { opdk_models_set_compressed_images(self.id(), scene.id(), enabled) })?;
        Ok(())
    }
    /// prefer adjacent .paint.png base colours.
    pub fn models_set_painted_images(&self, enabled: i32) -> Result<()> {
        check(unsafe { opdk_models_set_painted_images(self.id(), enabled) })?;
        Ok(())
    }
    /// The mouse in the size of the game. Returns 1 while it is inside the picture.
    pub fn mouse(&self) -> Result<Option<(f64, f64)>> {
        let mut o1 = 0 as f64;
        let mut o2 = 0 as f64;
        Ok(if check(unsafe { opdk_mouse(self.id(), &mut o1, &mut o2) })? != 0 { Some((o1, o2)) } else { None })
    }
    /// The same bits for a mouse button.
    pub fn mouse_button(&self, name: &str) -> Result<i32> {
        let t1 = c_text(name)?;
        check(unsafe { opdk_mouse_button(self.id(), t1.as_ptr()) })
    }
    /// Movement of the mouse in pixels and of its wheel since the last call.
    pub fn mouse_moved(&self) -> Result<(f64, f64, f64)> {
        let mut o1 = 0 as f64;
        let mut o2 = 0 as f64;
        let mut o3 = 0 as f64;
        check(unsafe { opdk_mouse_moved(self.id(), &mut o1, &mut o2, &mut o3) })?;
        Ok((o1, o2, o3))
    }
    /// LeftX, LeftY, RightX, RightY from -1 to 1, LeftTrigger, RightTrigger from 0 to 1.
    pub fn pad_axis(&self, pad: i32, axis: &str) -> Result<f32> {
        let t2 = c_text(axis)?;
        let mut o3 = 0 as f32;
        check(unsafe { opdk_pad_axis(self.id(), pad, t2.as_ptr(), &mut o3) })?;
        Ok(o3)
    }
    pub fn pad_count(&self) -> Result<i32> {
        check(unsafe { opdk_pad_count(self.id()) })
    }
    pub fn pathfinding_new_graph(&self) -> Result<Graph> {
        let mut o1 = 0u64;
        check(unsafe { opdk_pathfinding_new_graph(self.id(), &mut o1) })?;
        Ok(Graph(o1))
    }
    pub fn physics_new_world(&self) -> Result<World> {
        let mut o1 = 0u64;
        check(unsafe { opdk_physics_new_world(self.id(), &mut o1) })?;
        Ok(World(o1))
    }
    /// Loads a picture of the asset folder. Its size is known at once, its pixels may come a few frames later.
    pub fn picture_load(&self, file: &str) -> Result<Picture> {
        let t1 = c_text(file)?;
        let mut o2 = 0u64;
        check(unsafe { opdk_picture_load(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(Picture(o2))
    }
    /// The 3D quality in use, "low" to "ultra".
    pub fn quality(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_quality(self.id(), b, n) })
    }
    /// The next opdk_begin_frame returns 0.
    pub fn quit(&self) -> Result<()> {
        check(unsafe { opdk_quit(self.id()) })?;
        Ok(())
    }
    /// New size of the window given to opdk_create_on or opdk_create_with.
    pub fn resize(&self, width: i32, height: i32) -> Result<()> {
        check(unsafe { opdk_resize(self.id(), width, height) })?;
        Ok(())
    }
    /// Rooms where players of the game meet over the internet or a local network. Leave the room before the end.
    pub fn rooms_open(&self) -> Result<Rooms> {
        let mut o1 = 0u64;
        check(unsafe { opdk_rooms_open(self.id(), &mut o1) })?;
        Ok(Rooms(o1))
    }
    pub fn save_delete(&self, slot: &str) -> Result<()> {
        let t1 = c_text(slot)?;
        check(unsafe { opdk_save_delete(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    pub fn save_exists(&self, slot: &str) -> Result<bool> {
        let t1 = c_text(slot)?;
        Ok(check(unsafe { opdk_save_exists(self.id(), t1.as_ptr()) })? != 0)
    }
    /// The text of a saved game. Look with opdk_save_exists first: a missing one is an error.
    pub fn save_read(&self, slot: &str) -> Result<String> {
        let t1 = c_text(slot)?;
        read(|b, n| unsafe { opdk_save_read(self.id(), t1.as_ptr(), b, n) })
    }
    /// Writes a saved game; the one before stays as a spare.
    pub fn save_write(&self, slot: &str, text: &str) -> Result<()> {
        let t1 = c_text(slot)?;
        let t2 = c_text(text)?;
        check(unsafe { opdk_save_write(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    /// A 3D scene with a picture of this size.
    pub fn scene_create(&self, width: i32, height: i32) -> Result<Scene> {
        let mut o3 = 0u64;
        check(unsafe { opdk_scene_create(self.id(), width, height, &mut o3) })?;
        Ok(Scene(o3))
    }
    /// Colour of the empty screen, 0xRRGGBBAA.
    pub fn set_background(&self, colour: u32) -> Result<()> {
        check(unsafe { opdk_set_background(self.id(), colour) })?;
        Ok(())
    }
    pub fn set_clipboard(&self, text: &str) -> Result<()> {
        let t1 = c_text(text)?;
        check(unsafe { opdk_set_clipboard(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Most frames per second without vsync, 0: no limit.
    pub fn set_frame_limit(&self, limit: i32) -> Result<()> {
        check(unsafe { opdk_set_frame_limit(self.id(), limit) })?;
        Ok(())
    }
    /// Changes the language and keeps it in the settings. 0 when there is no such language or it is in use already.
    pub fn set_language(&self, id: &str) -> Result<bool> {
        let t1 = c_text(id)?;
        Ok(check(unsafe { opdk_set_language(self.id(), t1.as_ptr()) })? != 0)
    }
    /// 3D quality: "auto" (by the graphics card), "low", "medium", "high" or "ultra". Scenes made before keep some parts of the old one.
    pub fn set_quality(&self, quality: &str) -> Result<()> {
        let t1 = c_text(quality)?;
        check(unsafe { opdk_set_quality(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Settings are written at the end of the program or by opdk_settings_save.
    pub fn set_setting_number(&self, key: &str, value: f64) -> Result<()> {
        let t1 = c_text(key)?;
        check(unsafe { opdk_set_setting_number(self.id(), t1.as_ptr(), value) })?;
        Ok(())
    }
    pub fn set_setting_text(&self, key: &str, value: &str) -> Result<()> {
        let t1 = c_text(key)?;
        let t2 = c_text(value)?;
        check(unsafe { opdk_set_setting_text(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    /// Game time runs at this speed: 1 normal, 0 stopped.
    pub fn set_speed(&self, speed: f32) -> Result<()> {
        check(unsafe { opdk_set_speed(self.id(), speed) })?;
        Ok(())
    }
    pub fn set_title(&self, title: &str) -> Result<()> {
        let t1 = c_text(title)?;
        check(unsafe { opdk_set_title(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Volume of a group from 0 to 1; "master" for all.
    pub fn set_volume(&self, group: &str, volume: f64) -> Result<()> {
        let t1 = c_text(group)?;
        check(unsafe { opdk_set_volume(self.id(), t1.as_ptr(), volume) })?;
        Ok(())
    }
    pub fn set_vsync(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_set_vsync(self.id(), on) })?;
        Ok(())
    }
    /// 0 window, 1 fullscreen, 2 borderless.
    pub fn set_window(&self, kind: i32) -> Result<()> {
        check(unsafe { opdk_set_window(self.id(), kind) })?;
        Ok(())
    }
    /// A number of the settings, or the given one.
    pub fn setting_number(&self, key: &str, otherwise: f64) -> Result<f64> {
        let t1 = c_text(key)?;
        let mut o3 = 0 as f64;
        check(unsafe { opdk_setting_number(self.id(), t1.as_ptr(), otherwise, &mut o3) })?;
        Ok(o3)
    }
    pub fn setting_text(&self, key: &str, otherwise: &str) -> Result<String> {
        let t1 = c_text(key)?;
        let t2 = c_text(otherwise)?;
        read(|b, n| unsafe { opdk_setting_text(self.id(), t1.as_ptr(), t2.as_ptr(), b, n) })
    }
    pub fn settings_save(&self) -> Result<()> {
        check(unsafe { opdk_settings_save(self.id()) })?;
        Ok(())
    }
    /// Loads a sound of the asset folder into a volume group such as "sound" or "music".
    pub fn sound_load(&self, file: &str, group: &str) -> Result<Sound> {
        let t1 = c_text(file)?;
        let t2 = c_text(group)?;
        let mut o3 = 0u64;
        check(unsafe { opdk_sound_load(self.id(), t1.as_ptr(), t2.as_ptr(), &mut o3) })?;
        Ok(Sound(o3))
    }
    /// The text of a key in the language in use, in English, or the key itself. A text inside another one: "menu.start". The first of a list: "tips.1".
    pub fn text(&self, key: &str) -> Result<String> {
        let t1 = c_text(key)?;
        read(|b, n| unsafe { opdk_text(self.id(), t1.as_ptr(), b, n) })
    }
    /// How many texts a list has.
    pub fn text_count(&self, key: &str) -> Result<i32> {
        let t1 = c_text(key)?;
        check(unsafe { opdk_text_count(self.id(), t1.as_ptr()) })
    }
    /// 1 when a language in use, or English, has this key.
    pub fn text_exists(&self, key: &str) -> Result<bool> {
        let t1 = c_text(key)?;
        Ok(check(unsafe { opdk_text_exists(self.id(), t1.as_ptr()) })? != 0)
    }
    /// Game time since the start in seconds.
    pub fn time(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_time(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Text typed since the last frame.
    pub fn typed(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_typed(self.id(), b, n) })
    }
    /// Buttons, sliders, lists and so on. Call opdk_ui_update and opdk_ui_draw once per frame.
    pub fn ui_create(&self) -> Result<Ui> {
        let mut o1 = 0u64;
        check(unsafe { opdk_ui_create(self.id(), &mut o1) })?;
        Ok(Ui(o1))
    }
    /// A video of the asset folder. sound: 1 plays its own sound too. It opens in the background, opdk_video_play starts it. When it can't be played, the other functions give the error.
    pub fn video_open(&self, file: &str, sound: i32) -> Result<Video> {
        let t1 = c_text(file)?;
        let mut o3 = 0u64;
        check(unsafe { opdk_video_open(self.id(), t1.as_ptr(), sound, &mut o3) })?;
        Ok(Video(o3))
    }
    /// What is drawn next is seen by a camera with x, y in the middle of the screen, until opdk_clear_view.
    pub fn view(&self, x: f32, y: f32, zoom: f32, angle: f32) -> Result<()> {
        check(unsafe { opdk_view(self.id(), x, y, zoom, angle) })?;
        Ok(())
    }
}

impl Fog {
    /// The centre.
    pub fn move_to(&self, x: f64, y: f64, z: f64) -> Result<()> {
        check(unsafe { opdk_fog_move_to(self.id(), x, y, z) })?;
        Ok(())
    }
    /// Several values, all or none.
    pub fn set(&self, values_json: &str) -> Result<()> {
        let t1 = c_text(values_json)?;
        check(unsafe { opdk_fog_set(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// One value. none: back to the default.
    pub fn set_key_value(&self, key: &str, value_json: &str) -> Result<()> {
        let t1 = c_text(key)?;
        let t2 = c_text(value_json)?;
        check(unsafe { opdk_fog_set_key_value(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
}

impl Font {
    /// Width of a text and height of one line at scale 1.
    pub fn measure(&self, text: &str) -> Result<(f64, f64)> {
        let t1 = c_text(text)?;
        let mut o2 = 0 as f64;
        let mut o3 = 0 as f64;
        check(unsafe { opdk_font_measure(self.id(), t1.as_ptr(), &mut o2, &mut o3) })?;
        Ok((o2, o3))
    }
}

impl Graph {
    pub fn add_edge(&self, a: i32, b: i32, w: f64, px: f64, py: f64, pz: f64) -> Result<()> {
        check(unsafe { opdk_graph_add_edge(self.id(), a, b, w, px, py, pz) })?;
        Ok(())
    }
    pub fn add_node(&self, x: f64, y: f64, z: f64) -> Result<i32> {
        let mut o4 = 0 as i32;
        check(unsafe { opdk_graph_add_node(self.id(), x, y, z, &mut o4) })?;
        Ok(o4)
    }
    pub fn clear(&self) -> Result<()> {
        check(unsafe { opdk_graph_clear(self.id()) })?;
        Ok(())
    }
    pub fn find_path(&self, start: i32, goal: i32, goal_x: f64, goal_y: f64, goal_z: f64) -> Result<Path> {
        let mut o6 = 0u64;
        check(unsafe { opdk_graph_find_path(self.id(), start, goal, goal_x, goal_y, goal_z, &mut o6) })?;
        Ok(Path(o6))
    }
    pub fn link(&self, a: i32, b: i32, w: f64, px: f64, py: f64, pz: f64) -> Result<()> {
        check(unsafe { opdk_graph_link(self.id(), a, b, w, px, py, pz) })?;
        Ok(())
    }
    pub fn nearest_node(&self, x: f64, y: f64, z: f64) -> Result<i32> {
        let mut o4 = 0 as i32;
        check(unsafe { opdk_graph_nearest_node(self.id(), x, y, z, &mut o4) })?;
        Ok(o4)
    }
    pub fn node_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_graph_node_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
}

impl Heightfield {
    pub fn at(&self, ix: i32, iz: i32) -> Result<f64> {
        let mut o3 = 0 as f64;
        check(unsafe { opdk_heightfield_at(self.id(), ix, iz, &mut o3) })?;
        Ok(o3)
    }
    pub fn h(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_heightfield_h(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Deterministically drop the sample buffer (map unload) — a 401² field is ~320 KB of ushorts that would otherwise wait on two GC generations across the NLua boundary. At/Sample return 0 afterwards.
    pub fn release(&self) -> Result<()> {
        check(unsafe { opdk_heightfield_release(self.id()) })?;
        Ok(())
    }
    pub fn sample(&self, fx: f64, fz: f64) -> Result<f64> {
        let mut o3 = 0 as f64;
        check(unsafe { opdk_heightfield_sample(self.id(), fx, fz, &mut o3) })?;
        Ok(o3)
    }
    pub fn w(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_heightfield_w(self.id(), &mut o1) })?;
        Ok(o1)
    }
}

impl Image {
    pub fn get_picture(&self) -> Result<Picture> {
        let mut o1 = 0u64;
        check(unsafe { opdk_image_get_picture(self.id(), &mut o1) })?;
        Ok(Picture(o1))
    }
    pub fn set_picture(&self, value: Picture) -> Result<()> {
        check(unsafe { opdk_image_set_picture(self.id(), value.id()) })?;
        Ok(())
    }
}

impl Impostor {
    /// Material of the quad.
    pub fn get_material(&self) -> Result<Material> {
        let mut o1 = 0u64;
        check(unsafe { opdk_impostor_get_material(self.id(), &mut o1) })?;
        Ok(Material(o1))
    }
    /// The pictures are there.
    pub fn get_ready(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_impostor_get_ready(self.id()) })? != 0)
    }
    /// Side of the atlas in pixels.
    pub fn get_size(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_impostor_get_size(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Views per side of the atlas.
    pub fn get_views(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_impostor_get_views(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Draws the pictures again, after a change of the mesh or its material.
    pub fn redraw(&self) -> Result<()> {
        check(unsafe { opdk_impostor_redraw(self.id()) })?;
        Ok(())
    }
}

impl Label {
    /// left, center or right.
    pub fn get_side(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_label_get_side(self.id(), b, n) })
    }
    /// left, center or right.
    pub fn set_side(&self, value: &str) -> Result<()> {
        let t1 = c_text(value)?;
        check(unsafe { opdk_label_set_side(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
}

impl Light {
    /// Several values, all or none.
    pub fn set(&self, values_json: &str) -> Result<()> {
        let t1 = c_text(values_json)?;
        check(unsafe { opdk_light_set(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// One value. none: back to the default.
    pub fn set_key_value(&self, key: &str, value_json: &str) -> Result<()> {
        let t1 = c_text(key)?;
        let t2 = c_text(value_json)?;
        check(unsafe { opdk_light_set_key_value(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
}

impl List {
    pub fn add(&self, row: &str) -> Result<()> {
        let t1 = c_text(row)?;
        check(unsafe { opdk_list_add(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    pub fn clear(&self) -> Result<()> {
        check(unsafe { opdk_list_clear(self.id()) })?;
        Ok(())
    }
    pub fn get_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_list_get_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Number of the marked row from 0, -1 for none.
    pub fn get_index(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_list_get_index(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn remove_row(&self, index: i32) -> Result<()> {
        check(unsafe { opdk_list_remove_row(self.id(), index) })?;
        Ok(())
    }
    pub fn row(&self, index: i32) -> Result<String> {
        read(|b, n| unsafe { opdk_list_row(self.id(), index, b, n) })
    }
    /// Number of the marked row from 0, -1 for none.
    pub fn set_index(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_list_set_index(self.id(), value) })?;
        Ok(())
    }
    pub fn set_row(&self, index: i32, text: &str) -> Result<()> {
        let t2 = c_text(text)?;
        check(unsafe { opdk_list_set_row(self.id(), index, t2.as_ptr()) })?;
        Ok(())
    }
}

impl Material {
    /// The value now. A colour gives three numbers, a map its texture id, none = none.
    pub fn get(&self, key: &str) -> Result<String> {
        let t1 = c_text(key)?;
        read(|b, n| unsafe { opdk_material_get(self.id(), t1.as_ptr(), b, n) })
    }
    /// Several values, all or none.
    pub fn set(&self, values_json: &str) -> Result<()> {
        let t1 = c_text(values_json)?;
        check(unsafe { opdk_material_set(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// GLSL for "position", "surface", "light", "output" or "globals". "" removes it.
    pub fn set_code(&self, slot: &str, glsl: &str) -> Result<()> {
        let t1 = c_text(slot)?;
        let t2 = c_text(glsl)?;
        check(unsafe { opdk_material_set_code(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    /// One value, live. none: back to the default. Also a name of params or textures.
    pub fn set_key_value(&self, key: &str, value_json: &str) -> Result<()> {
        let t1 = c_text(key)?;
        let t2 = c_text(value_json)?;
        check(unsafe { opdk_material_set_key_value(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
}

impl MeshCollider {
    pub fn add_quad(&self, ax: f64, ay: f64, az: f64, bx: f64, by: f64, bz: f64, cx: f64, cy: f64, cz: f64, dx: f64, dy: f64, dz: f64) -> Result<()> {
        check(unsafe { opdk_mesh_collider_add_quad(self.id(), ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz) })?;
        Ok(())
    }
    pub fn add_to_world(&self, w: World) -> Result<()> {
        check(unsafe { opdk_mesh_collider_add_to_world(self.id(), w.id()) })?;
        Ok(())
    }
    pub fn add_tri(&self, ax: f64, ay: f64, az: f64, bx: f64, by: f64, bz: f64, cx: f64, cy: f64, cz: f64) -> Result<()> {
        check(unsafe { opdk_mesh_collider_add_tri(self.id(), ax, ay, az, bx, by, bz, cx, cy, cz) })?;
        Ok(())
    }
    pub fn clear(&self) -> Result<()> {
        check(unsafe { opdk_mesh_collider_clear(self.id()) })?;
        Ok(())
    }
    pub fn tri_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_mesh_collider_tri_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
}

impl Mesh {
    /// Add the triangles, placed as a model, to a collider.
    pub fn build_collider(&self, mc: MeshCollider, x: f64, y: f64, z: f64, yaw_deg: f64, scale: f64) -> Result<()> {
        check(unsafe { opdk_mesh_build_collider(self.id(), mc.id(), x, y, z, yaw_deg, scale) })?;
        Ok(())
    }
    /// minX, minY, minZ, maxX, maxY, maxZ; zeros before the mesh is complete.
    pub fn get_bounds(&self) -> Result<[f64; 6]> {
        let mut o1 = [0 as f64; 6];
        check(unsafe { opdk_mesh_get_bounds(self.id(), o1.as_mut_ptr()) })?;
        Ok(o1)
    }
    pub fn get_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_mesh_get_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_triangles(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_mesh_get_triangles(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Little-endian 32-bit indices, three per triangle, counted from 0.
    pub fn set_indices(&self, bytes: &[u8]) -> Result<()> {
        check(unsafe { opdk_mesh_set_indices(self.id(), bytes.as_ptr(), bytes.len() as i32) })?;
        Ok(())
    }
    /// Little-endian vertices for the whole mesh.
    pub fn set_vertices(&self, bytes: &[u8]) -> Result<()> {
        check(unsafe { opdk_mesh_set_vertices(self.id(), bytes.as_ptr(), bytes.len() as i32) })?;
        Ok(())
    }
    /// Little-endian vertices from vertex from on, counted from 0.
    pub fn set_vertices_from(&self, bytes: &[u8], from: f64) -> Result<()> {
        check(unsafe { opdk_mesh_set_vertices_from(self.id(), bytes.as_ptr(), bytes.len() as i32, from) })?;
        Ok(())
    }
}

impl Model {
    /// Number of animations (0 for a static model).
    pub fn anim_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_model_anim_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Name of animation i (empty if none).
    pub fn anim_name(&self, i: i32) -> Result<String> {
        read(|b, n| unsafe { opdk_model_anim_name(self.id(), i, b, n) })
    }
    /// Bake the bind-pose triangles, placed at the given world transform, into a MeshCollider (feed it to PhysicsWorld:AddMesh between BeginStatic/EndStatic).
    pub fn build_collider(&self, mc: MeshCollider, x: f64, y: f64, z: f64, yaw_deg: f64, scale: f64) -> Result<()> {
        check(unsafe { opdk_model_build_collider(self.id(), mc.id(), x, y, z, yaw_deg, scale) })?;
        Ok(())
    }
    /// Drop ALL part→object routing.
    pub fn clear_part_objects(&self) -> Result<()> {
        check(unsafe { opdk_model_clear_part_objects(self.id()) })?;
        Ok(())
    }
    /// Duration in seconds of animation i (0 if none).
    pub fn duration(&self, i: i32) -> Result<f64> {
        let mut o2 = 0 as f64;
        check(unsafe { opdk_model_duration(self.id(), i, &mut o2) })?;
        Ok(o2)
    }
    /// Model-space bind-pose AABB (for auto box colliders / placement bounds).
    pub fn get_bounds(&self) -> Result<[f64; 6]> {
        let mut o1 = [0 as f64; 6];
        check(unsafe { opdk_model_get_bounds(self.id(), o1.as_mut_ptr()) })?;
        Ok(o1)
    }
    /// Whether smooth shading is on (see System).
    pub fn get_smooth_shading(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_model_get_smooth_shading(self.id()) })? != 0)
    }
    /// Number of skin joints (0 without a skin).
    pub fn joint_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_model_joint_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Matrix of joint j in model space at a clip and time (-1: at rest), 16 numbers row by row as for ObjSetTransform16.
    pub fn joint_matrix(&self, anim: i32, time: f64, j: i32) -> Result<[f64; 16]> {
        let mut o4 = [0 as f64; 16];
        check(unsafe { opdk_model_joint_matrix(self.id(), anim, time, j, o4.as_mut_ptr()) })?;
        Ok(o4)
    }
    /// The glTF node name of joint j (0-based), or "".
    pub fn joint_name(&self, j: i32) -> Result<String> {
        read(|b, n| unsafe { opdk_model_joint_name(self.id(), j, b, n) })
    }
    /// The joint that is joint j's nearest joint ancestor, or -1.
    pub fn joint_parent(&self, j: i32) -> Result<i32> {
        let mut o2 = 0 as i32;
        check(unsafe { opdk_model_joint_parent(self.id(), j, &mut o2) })?;
        Ok(o2)
    }
    /// Where joint j is in model space (scale 1) at animation anim and time (-1: the bind pose).
    pub fn joint_position(&self, anim: i32, time: f64, j: i32) -> Result<[f64; 3]> {
        let mut o4 = [0 as f64; 3];
        check(unsafe { opdk_model_joint_position(self.id(), anim, time, j, o4.as_mut_ptr()) })?;
        Ok(o4)
    }
    pub fn material_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_model_material_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// glTF emissiveFactor of a material (0,0,0 when none) — lets stages auto-mark glowing parts.
    pub fn material_emissive(&self, mat: i32) -> Result<[f64; 3]> {
        let mut o2 = [0 as f64; 3];
        check(unsafe { opdk_model_material_emissive(self.id(), mat, o2.as_mut_ptr()) })?;
        Ok(o2)
    }
    /// A material as the file has it, null when out of range.
    pub fn material_info(&self, mat: i32) -> Result<ModelMaterial> {
        let mut o2 = 0u64;
        check(unsafe { opdk_model_material_info(self.id(), mat, &mut o2) })?;
        Ok(ModelMaterial(o2))
    }
    pub fn material_name(&self, mat: i32) -> Result<String> {
        read(|b, n| unsafe { opdk_model_material_name(self.id(), mat, b, n) })
    }
    /// Number of morph targets with different names.
    pub fn morph_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_model_morph_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Name of a morph target, "morph" and its number when the file has none.
    pub fn morph_name(&self, i: i32) -> Result<String> {
        read(|b, n| unsafe { opdk_model_morph_name(self.id(), i, b, n) })
    }
    pub fn part_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_model_part_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn part_material(&self, part: i32) -> Result<i32> {
        let mut o2 = 0 as i32;
        check(unsafe { opdk_model_part_material(self.id(), part, &mut o2) })?;
        Ok(o2)
    }
    /// Pose the model at animation anim/time (static models ignore these): its triangles go into scene object objId in model space, rebuilt only when the pose changed since that object's last Pose, and the object's transform places them (translation, Y-rotation in degrees, uniform scale).
    pub fn pose(&self, scene: Scene, obj_id: i32, anim: i32, time: f64, x: f64, y: f64, z: f64, yaw_deg: f64, scale: f64) -> Result<()> {
        check(unsafe { opdk_model_pose(self.id(), scene.id(), obj_id, anim, time, x, y, z, yaw_deg, scale) })?;
        Ok(())
    }
    /// Pose the model from where its joints are (ragdolls): pts holds 3 numbers per joint (x, y, z in model space, joint order, 1-based), and the pose at anim/time is the rest it bends from.
    pub fn pose_joints(&self, scene: Scene, obj_id: i32, anim: i32, time: f64, pts_json: &str, x: f64, y: f64, z: f64, yaw_deg: f64, scale: f64) -> Result<()> {
        let t5 = c_text(pts_json)?;
        check(unsafe { opdk_model_pose_joints(self.id(), scene.id(), obj_id, anim, time, t5.as_ptr(), x, y, z, yaw_deg, scale) })?;
        Ok(())
    }
    /// Register the model's materials/textures into a scene (call once per scene).
    pub fn register(&self, scene: Scene) -> Result<()> {
        check(unsafe { opdk_model_register(self.id(), scene.id()) })?;
        Ok(())
    }
    /// Route a part's triangles into their own scene object on Pose (so the stage can set transparency/emissive/mirror flags on just that part). objId -1 clears the routing.
    pub fn set_part_object(&self, part: i32, obj_id: i32) -> Result<()> {
        check(unsafe { opdk_model_set_part_object(self.id(), part, obj_id) })?;
        Ok(())
    }
    /// Shade the posed triangles as if the model were turned by its yaw rounded to deg degrees; the placement keeps the exact yaw.
    pub fn set_shade_yaw_step(&self, deg: f64) -> Result<()> {
        check(unsafe { opdk_model_set_shade_yaw_step(self.id(), deg) })?;
        Ok(())
    }
    /// Shade this model smoothly from its glTF vertex normals (NORMAL) instead of one flat shade per triangle; primitives without normals stay flat.
    pub fn set_smooth_shading(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_model_set_smooth_shading(self.id(), on) })?;
        Ok(())
    }
    /// Free this model's scene textures; delete its objects first. Register restores them.
    pub fn unregister(&self, scene: Scene) -> Result<()> {
        check(unsafe { opdk_model_unregister(self.id(), scene.id()) })?;
        Ok(())
    }
    /// What the file holds and the loader drops, one kind per line; "" when nothing.
    pub fn warnings(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_model_warnings(self.id(), b, n) })
    }
}

impl ModelLight {
    pub fn get_b(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_light_get_b(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_dx(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_light_get_dx(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_dy(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_light_get_dy(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_dz(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_light_get_dz(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_g(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_light_get_g(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_inner(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_light_get_inner(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_intensity(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_light_get_intensity(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_name(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_model_light_get_name(self.id(), b, n) })
    }
    pub fn get_node(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_model_light_get_node(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_outer(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_light_get_outer(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_r(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_light_get_r(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_range(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_light_get_range(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_type(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_model_light_get_type(self.id(), b, n) })
    }
    pub fn get_x(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_light_get_x(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_y(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_light_get_y(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_z(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_light_get_z(self.id(), &mut o1) })?;
        Ok(o1)
    }
}

impl ModelMaterial {
    pub fn get_a(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_material_get_a(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_alpha(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_model_material_get_alpha(self.id(), b, n) })
    }
    pub fn get_b(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_material_get_b(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_base_map(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_model_material_get_base_map(self.id()) })? != 0)
    }
    pub fn get_cutoff(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_material_get_cutoff(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_double_sided(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_model_material_get_double_sided(self.id()) })? != 0)
    }
    pub fn get_emissive_b(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_material_get_emissive_b(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_emissive_g(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_material_get_emissive_g(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_emissive_map(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_model_material_get_emissive_map(self.id()) })? != 0)
    }
    pub fn get_emissive_r(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_material_get_emissive_r(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_emissive_strength(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_material_get_emissive_strength(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_g(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_material_get_g(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_metal(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_material_get_metal(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_name(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_model_material_get_name(self.id(), b, n) })
    }
    pub fn get_normal_map(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_model_material_get_normal_map(self.id()) })? != 0)
    }
    pub fn get_occlusion_map(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_model_material_get_occlusion_map(self.id()) })? != 0)
    }
    pub fn get_orm_map(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_model_material_get_orm_map(self.id()) })? != 0)
    }
    pub fn get_r(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_material_get_r(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_rough(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_model_material_get_rough(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_unlit(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_model_material_get_unlit(self.id()) })? != 0)
    }
}

impl Panel {
    pub fn add_button(&self, text: &str, x: f32, y: f32, width: f32, height: f32) -> Result<Button> {
        let t1 = c_text(text)?;
        let mut o6 = 0u64;
        check(unsafe { opdk_panel_add_button(self.id(), t1.as_ptr(), x, y, width, height, &mut o6) })?;
        Ok(Button(o6))
    }
    pub fn add_choice(&self, text: &str, x: f32, y: f32, width: f32, height: f32) -> Result<Choice> {
        let t1 = c_text(text)?;
        let mut o6 = 0u64;
        check(unsafe { opdk_panel_add_choice(self.id(), t1.as_ptr(), x, y, width, height, &mut o6) })?;
        Ok(Choice(o6))
    }
    pub fn add_image(&self, picture: Picture, x: f32, y: f32, width: f32, height: f32) -> Result<Image> {
        let mut o6 = 0u64;
        check(unsafe { opdk_panel_add_image(self.id(), picture.id(), x, y, width, height, &mut o6) })?;
        Ok(Image(o6))
    }
    pub fn add_label(&self, text: &str, x: f32, y: f32, width: f32, height: f32) -> Result<Label> {
        let t1 = c_text(text)?;
        let mut o6 = 0u64;
        check(unsafe { opdk_panel_add_label(self.id(), t1.as_ptr(), x, y, width, height, &mut o6) })?;
        Ok(Label(o6))
    }
    pub fn add_list(&self, x: f32, y: f32, width: f32, height: f32) -> Result<List> {
        let mut o5 = 0u64;
        check(unsafe { opdk_panel_add_list(self.id(), x, y, width, height, &mut o5) })?;
        Ok(List(o5))
    }
    pub fn add_panel(&self, direction: &str, x: f32, y: f32, width: f32, height: f32) -> Result<Panel> {
        let t1 = c_text(direction)?;
        let mut o6 = 0u64;
        check(unsafe { opdk_panel_add_panel(self.id(), t1.as_ptr(), x, y, width, height, &mut o6) })?;
        Ok(Panel(o6))
    }
    pub fn add_progress(&self, text: &str, x: f32, y: f32, width: f32, height: f32) -> Result<Progress> {
        let t1 = c_text(text)?;
        let mut o6 = 0u64;
        check(unsafe { opdk_panel_add_progress(self.id(), t1.as_ptr(), x, y, width, height, &mut o6) })?;
        Ok(Progress(o6))
    }
    pub fn add_slider(&self, text: &str, minimum: f64, maximum: f64, value: f64, step: f64, x: f32, y: f32, width: f32, height: f32) -> Result<Slider> {
        let t1 = c_text(text)?;
        let mut o10 = 0u64;
        check(unsafe { opdk_panel_add_slider(self.id(), t1.as_ptr(), minimum, maximum, value, step, x, y, width, height, &mut o10) })?;
        Ok(Slider(o10))
    }
    pub fn add_text_box(&self, text: &str, x: f32, y: f32, width: f32, height: f32) -> Result<Textbox> {
        let t1 = c_text(text)?;
        let mut o6 = 0u64;
        check(unsafe { opdk_panel_add_text_box(self.id(), t1.as_ptr(), x, y, width, height, &mut o6) })?;
        Ok(Textbox(o6))
    }
    pub fn add_toggle(&self, text: &str, on: i32, x: f32, y: f32, width: f32, height: f32) -> Result<Toggle> {
        let t1 = c_text(text)?;
        let mut o7 = 0u64;
        check(unsafe { opdk_panel_add_toggle(self.id(), t1.as_ptr(), on, x, y, width, height, &mut o7) })?;
        Ok(Toggle(o7))
    }
    pub fn clear(&self) -> Result<()> {
        check(unsafe { opdk_panel_clear(self.id()) })?;
        Ok(())
    }
    pub fn close(&self) -> Result<()> {
        check(unsafe { opdk_panel_close(self.id()) })?;
        Ok(())
    }
    /// The cancel key closes it, when it was opened with Open.
    pub fn get_cancel_closes(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_panel_get_cancel_closes(self.id()) })? != 0)
    }
    pub fn get_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_panel_get_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// "free": every element says its place. "column", "row": one after the other.
    pub fn get_direction(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_panel_get_direction(self.id(), b, n) })
    }
    /// false: no face and no border around the elements.
    pub fn get_framed(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_panel_get_framed(self.id()) })? != 0)
    }
    pub fn get_is_open(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_panel_get_is_open(self.id()) })? != 0)
    }
    pub fn item(&self, index: i32) -> Result<Element> {
        let mut o2 = 0u64;
        check(unsafe { opdk_panel_item(self.id(), index, &mut o2) })?;
        Ok(Element(o2))
    }
    /// Shows it on top. Everything below waits until it is closed.
    pub fn open(&self) -> Result<()> {
        check(unsafe { opdk_panel_open(self.id()) })?;
        Ok(())
    }
    /// The cancel key closes it, when it was opened with Open.
    pub fn set_cancel_closes(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_panel_set_cancel_closes(self.id(), value) })?;
        Ok(())
    }
    /// "free": every element says its place. "column", "row": one after the other.
    pub fn set_direction(&self, value: &str) -> Result<()> {
        let t1 = c_text(value)?;
        check(unsafe { opdk_panel_set_direction(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// false: no face and no border around the elements.
    pub fn set_framed(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_panel_set_framed(self.id(), value) })?;
        Ok(())
    }
}

impl Path {
    pub fn count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_path_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn x(&self, i: i32) -> Result<f64> {
        let mut o2 = 0 as f64;
        check(unsafe { opdk_path_x(self.id(), i, &mut o2) })?;
        Ok(o2)
    }
    pub fn y(&self, i: i32) -> Result<f64> {
        let mut o2 = 0 as f64;
        check(unsafe { opdk_path_y(self.id(), i, &mut o2) })?;
        Ok(o2)
    }
    pub fn z(&self, i: i32) -> Result<f64> {
        let mut o2 = 0 as f64;
        check(unsafe { opdk_path_z(self.id(), i, &mut o2) })?;
        Ok(o2)
    }
}

impl Picture {
    /// Removes the per-instance gradient map.
    pub fn clear_gradient_map(&self) -> Result<()> {
        check(unsafe { opdk_picture_clear_gradient_map(self.id()) })?;
        Ok(())
    }
    pub fn draw(&self, x: f64, y: f64) -> Result<()> {
        check(unsafe { opdk_picture_draw(self.id(), x, y) })?;
        Ok(())
    }
    pub fn draw_at_anchor(&self, x: f64, y: f64, anchor: &str) -> Result<()> {
        let t3 = c_text(anchor)?;
        check(unsafe { opdk_picture_draw_at_anchor(self.id(), x, y, t3.as_ptr()) })?;
        Ok(())
    }
    /// Draw a rotated source rectangle at its centre and reset opacity, rotation and scale.
    pub fn draw_crop_at_center(&self, x: f64, y: f64, sx: i32, sy: i32, w: i32, h: i32, kx: f32, ky: f32, angle: f32, opacity: f32) -> Result<()> {
        check(unsafe { opdk_picture_draw_crop_at_center(self.id(), x, y, sx, sy, w, h, kx, ky, angle, opacity) })?;
        Ok(())
    }
    /// Draw a tinted image at the top left in pixels or around its centre at a relative scale.
    pub fn draw_piece(&self, x: f64, y: f64, w: f64, h: f64, centre: i32, angle: f32, opacity: f32, r: f32, g: f32, b: f32) -> Result<()> {
        check(unsafe { opdk_picture_draw_piece(self.id(), x, y, w, h, centre, angle, opacity, r, g, b) })?;
        Ok(())
    }
    pub fn draw_rect(&self, x: f64, y: f64, rect_x: i32, rect_y: i32, rect_width: i32, rect_height: i32) -> Result<()> {
        check(unsafe { opdk_picture_draw_rect(self.id(), x, y, rect_x, rect_y, rect_width, rect_height) })?;
        Ok(())
    }
    pub fn draw_rect_at_anchor(&self, x: f64, y: f64, rect_x: i32, rect_y: i32, rect_width: i32, rect_height: i32, anchor: &str) -> Result<()> {
        let t7 = c_text(anchor)?;
        check(unsafe { opdk_picture_draw_rect_at_anchor(self.id(), x, y, rect_x, rect_y, rect_width, rect_height, t7.as_ptr()) })?;
        Ok(())
    }
    pub fn get_blend_mode(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_picture_get_blend_mode(self.id(), b, n) })
    }
    pub fn get_color(&self) -> Result<[f32; 3]> {
        let mut o1 = [0 as f32; 3];
        check(unsafe { opdk_picture_get_color(self.id(), o1.as_mut_ptr()) })?;
        Ok(o1)
    }
    pub fn get_height(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_picture_get_height(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_loaded(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_picture_get_loaded(self.id()) })? != 0)
    }
    pub fn get_opacity(&self) -> Result<f32> {
        let mut o1 = 0 as f32;
        check(unsafe { opdk_picture_get_opacity(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_pointer(&self) -> Result<u32> {
        let mut o1 = 0 as u32;
        check(unsafe { opdk_picture_get_pointer(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_ready(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_picture_get_ready(self.id()) })? != 0)
    }
    pub fn get_rotation(&self) -> Result<f32> {
        let mut o1 = 0 as f32;
        check(unsafe { opdk_picture_get_rotation(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_width(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_picture_get_width(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_wrap_mode(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_picture_get_wrap_mode(self.id(), b, n) })
    }
    pub fn set_blend_mode(&self, mode: &str) -> Result<()> {
        let t1 = c_text(mode)?;
        check(unsafe { opdk_picture_set_blend_mode(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    pub fn set_color(&self, red: f32, green: f32, blue: f32) -> Result<()> {
        check(unsafe { opdk_picture_set_color(self.id(), red, green, blue) })?;
        Ok(())
    }
    pub fn set_opacity(&self, opacity: f32) -> Result<()> {
        check(unsafe { opdk_picture_set_opacity(self.id(), opacity) })?;
        Ok(())
    }
    pub fn set_rotation(&self, angle: f32) -> Result<()> {
        check(unsafe { opdk_picture_set_rotation(self.id(), angle) })?;
        Ok(())
    }
    pub fn set_scale(&self, scale_x: f32, scale_y: f32) -> Result<()> {
        check(unsafe { opdk_picture_set_scale(self.id(), scale_x, scale_y) })?;
        Ok(())
    }
    pub fn set_use_noise_effect(&self, use_noise_effect: i32) -> Result<()> {
        check(unsafe { opdk_picture_set_use_noise_effect(self.id(), use_noise_effect) })?;
        Ok(())
    }
    pub fn set_wrap_mode(&self, mode: &str) -> Result<()> {
        let t1 = c_text(mode)?;
        check(unsafe { opdk_picture_set_wrap_mode(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// New RGBA bytes for a picture of opdk_picture_create, all of them.
    pub fn update(&self, rgba: &[u8]) -> Result<()> {
        check(unsafe { opdk_picture_update(self.id(), rgba.as_ptr(), rgba.len() as i32) })?;
        Ok(())
    }
}

impl Progress {
    /// 0 to 1.
    pub fn get_value(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_progress_get_value(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// 0 to 1.
    pub fn set_value(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_progress_set_value(self.id(), value) })?;
        Ok(())
    }
}

impl Ray {
    pub fn get_dx(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_ray_get_dx(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_dy(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_ray_get_dy(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_dz(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_ray_get_dz(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_len(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_ray_get_len(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_ox(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_ray_get_ox(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_oy(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_ray_get_oy(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_oz(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_ray_get_oz(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn set(&self, ox: f64, oy: f64, oz: f64, dx: f64, dy: f64, dz: f64, len: f64) -> Result<()> {
        check(unsafe { opdk_ray_set(self.id(), ox, oy, oz, dx, dy, dz, len) })?;
        Ok(())
    }
    pub fn set_dx(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_ray_set_dx(self.id(), value) })?;
        Ok(())
    }
    pub fn set_dy(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_ray_set_dy(self.id(), value) })?;
        Ok(())
    }
    pub fn set_dz(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_ray_set_dz(self.id(), value) })?;
        Ok(())
    }
    pub fn set_len(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_ray_set_len(self.id(), value) })?;
        Ok(())
    }
    pub fn set_ox(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_ray_set_ox(self.id(), value) })?;
        Ok(())
    }
    pub fn set_oy(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_ray_set_oy(self.id(), value) })?;
        Ok(())
    }
    pub fn set_oz(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_ray_set_oz(self.id(), value) })?;
        Ok(())
    }
}

impl Rooms {
    pub fn broadcast(&self, channel: &str, data: &str) -> Result<()> {
        let t1 = c_text(channel)?;
        let t2 = c_text(data)?;
        check(unsafe { opdk_rooms_broadcast(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    pub fn connected(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_rooms_connected(self.id()) })? != 0)
    }
    /// Opens a room and gives the code with which other players join it. stage_id names the game or its mode, payload is for the game. max_players: how many can join.
    pub fn create_room(&self, stage_id: &str, payload: &str, max_players: i32) -> Result<String> {
        let t1 = c_text(stage_id)?;
        let t2 = c_text(payload)?;
        read(|b, n| unsafe { opdk_rooms_create_room(self.id(), t1.as_ptr(), t2.as_ptr(), max_players, b, n) })
    }
    pub fn event_channel(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_rooms_event_channel(self.id(), b, n) })
    }
    /// What was sent, or the text of an error.
    pub fn event_data(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_rooms_event_data(self.id(), b, n) })
    }
    /// Kind of the last event: connected, joined, left, message, hostrole, roomclosed or error.
    pub fn event_kind(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_rooms_event_kind(self.id(), b, n) })
    }
    /// Test/advanced hook: when > 0, this room uses this port instead of the default.
    pub fn get_port_override(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_rooms_get_port_override(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn has_host_role(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_rooms_has_host_role(self.id()) })? != 0)
    }
    pub fn host_role_id(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_rooms_host_role_id(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn is_host(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_rooms_is_host(self.id()) })? != 0)
    }
    /// Join a room from its code (async - success/failure arrives as a "connected"/"error" event).
    pub fn join_room(&self, room_code: &str) -> Result<bool> {
        let t1 = c_text(room_code)?;
        Ok(check(unsafe { opdk_rooms_join_room(self.id(), t1.as_ptr()) })? != 0)
    }
    /// Disconnect. A leaving SERVER hands the room to a successor when other players remain (socket migration); the room only closes for everyone when no successor exists.
    pub fn leave(&self) -> Result<()> {
        check(unsafe { opdk_rooms_leave(self.id()) })?;
        Ok(())
    }
    /// 1 with the next event, 0 when there is none. peer: the player it is about. Its kind, channel and text: opdk_rooms_event_kind and so on.
    pub fn next_event(&self) -> Result<Option<i32>> {
        let mut o1 = 0 as i32;
        Ok(if check(unsafe { opdk_rooms_next_event(self.id(), &mut o1) })? != 0 { Some(o1) } else { None })
    }
    /// Decode a room code's stage id WITHOUT connecting (so the join UI can route to the right stage), or null if the code is invalid.
    pub fn peek_stage_id(&self, room_code: &str) -> Result<String> {
        let t1 = c_text(room_code)?;
        read(|b, n| unsafe { opdk_rooms_peek_stage_id(self.id(), t1.as_ptr(), b, n) })
    }
    pub fn peer_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_rooms_peer_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn peers_json(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_rooms_peers_json(self.id(), b, n) })
    }
    /// (Server only) hand the host role to the next player in join order - call after each play.
    pub fn rotate_host(&self) -> Result<()> {
        check(unsafe { opdk_rooms_rotate_host(self.id()) })?;
        Ok(())
    }
    pub fn self_id(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_rooms_self_id(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn send_to(&self, peer_id: i32, channel: &str, data: &str) -> Result<()> {
        let t2 = c_text(channel)?;
        let t3 = c_text(data)?;
        check(unsafe { opdk_rooms_send_to(self.id(), peer_id, t2.as_ptr(), t3.as_ptr()) })?;
        Ok(())
    }
    /// (Server only) set the host role to a specific peer and announce it.
    pub fn set_host_role(&self, peer_id: i32) -> Result<()> {
        check(unsafe { opdk_rooms_set_host_role(self.id(), peer_id) })?;
        Ok(())
    }
    pub fn set_local_player(&self, info_json: &str) -> Result<()> {
        let t1 = c_text(info_json)?;
        check(unsafe { opdk_rooms_set_local_player(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Test/advanced hook: when > 0, this room uses this port instead of the default.
    pub fn set_port_override(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_rooms_set_port_override(self.id(), value) })?;
        Ok(())
    }
}

impl Scatter {
    /// Places that push the plants aside: up to 16 of {x, y, z, radius}. none: none.
    pub fn bend(&self, points_json: &str) -> Result<()> {
        let t1 = c_text(points_json)?;
        check(unsafe { opdk_scatter_bend(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Number of plants.
    pub fn get_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_scatter_get_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Several values, all or none.
    pub fn set(&self, values_json: &str) -> Result<()> {
        let t1 = c_text(values_json)?;
        check(unsafe { opdk_scatter_set(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// One value. none: back to the default.
    pub fn set_key_value(&self, key: &str, value_json: &str) -> Result<()> {
        let t1 = c_text(key)?;
        let t2 = c_text(value_json)?;
        check(unsafe { opdk_scatter_set_key_value(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    /// Plants from bytes: five little-endian floats each, x, y, z, turn in degrees, size.
    pub fn set_points(&self, bytes: &[u8]) -> Result<()> {
        check(unsafe { opdk_scatter_set_points(self.id(), bytes.as_ptr(), bytes.len() as i32) })?;
        Ok(())
    }
}

impl Scene {
    /// Axis-aligned box from (minx,miny,minz) to (maxx,maxy,maxz).
    pub fn add_box(&self, minx: f64, miny: f64, minz: f64, maxx: f64, maxy: f64, maxz: f64, mat: i32) -> Result<i32> {
        let mut o8 = 0 as i32;
        check(unsafe { opdk_scene_add_box(self.id(), minx, miny, minz, maxx, maxy, maxz, mat, &mut o8) })?;
        Ok(o8)
    }
    pub fn add_box_material(&self, minx: f64, miny: f64, minz: f64, maxx: f64, maxy: f64, maxz: f64, mat: Material) -> Result<i32> {
        let mut o8 = 0 as i32;
        check(unsafe { opdk_scene_add_box_material(self.id(), minx, miny, minz, maxx, maxy, maxz, mat.id(), &mut o8) })?;
        Ok(o8)
    }
    /// Add a point light at (x,y,z), colour (r,g,b) linear 0-1 × intensity. The raytracer uses inverse-square falloff; the rasterizer (if lit) too. With linear light both use lightFall.
    pub fn add_light(&self, x: f64, y: f64, z: f64, r: f64, g: f64, b: f64, intensity: f64) -> Result<()> {
        check(unsafe { opdk_scene_add_light(self.id(), x, y, z, r, g, b, intensity) })?;
        Ok(())
    }
    /// Like Double,System but with a finite falloff radius (light reaches zero at range) — used by the rasterizer's forward lighting (e.g. voxel torches). The raytracer uses inverse-square, and ends it at the range with the "ranges" setting.
    pub fn add_light_ranged(&self, x: f64, y: f64, z: f64, r: f64, g: f64, b: f64, intensity: f64, range: f64) -> Result<()> {
        check(unsafe { opdk_scene_add_light_ranged(self.id(), x, y, z, r, g, b, intensity, range) })?;
        Ok(())
    }
    /// Infinite plane through (px,py,pz) with normal (nx,ny,nz) (auto-normalised).
    pub fn add_plane(&self, px: f64, py: f64, pz: f64, nx: f64, ny: f64, nz: f64, mat: i32) -> Result<i32> {
        let mut o8 = 0 as i32;
        check(unsafe { opdk_scene_add_plane(self.id(), px, py, pz, nx, ny, nz, mat, &mut o8) })?;
        Ok(o8)
    }
    pub fn add_plane_material(&self, px: f64, py: f64, pz: f64, nx: f64, ny: f64, nz: f64, mat: Material) -> Result<i32> {
        let mut o8 = 0 as i32;
        check(unsafe { opdk_scene_add_plane_material(self.id(), px, py, pz, nx, ny, nz, mat.id(), &mut o8) })?;
        Ok(o8)
    }
    /// Ray-marched SDF preset: "sphere" | "roundbox" | "torus" | "capsule" | "gyroid" | "octahedron" | "gem"/"diamond" (round brilliant cut, axis +z) at (cx,cy,cz) with per-axis scale (sx,sy,sz).
    pub fn add_sdf(&self, preset: &str, cx: f64, cy: f64, cz: f64, sx: f64, sy: f64, sz: f64, mat: i32) -> Result<i32> {
        let t1 = c_text(preset)?;
        let mut o9 = 0 as i32;
        check(unsafe { opdk_scene_add_sdf(self.id(), t1.as_ptr(), cx, cy, cz, sx, sy, sz, mat, &mut o9) })?;
        Ok(o9)
    }
    pub fn add_sdf_material(&self, preset: &str, cx: f64, cy: f64, cz: f64, sx: f64, sy: f64, sz: f64, mat: Material) -> Result<i32> {
        let t1 = c_text(preset)?;
        let mut o9 = 0 as i32;
        check(unsafe { opdk_scene_add_sdf_material(self.id(), t1.as_ptr(), cx, cy, cz, sx, sy, sz, mat.id(), &mut o9) })?;
        Ok(o9)
    }
    /// The shape at (cx, cy, cz) in a box of half sizes (sx, sy, sz); the surface ends at that box.
    pub fn add_sdf_shape(&self, shape: Shape, cx: f64, cy: f64, cz: f64, sx: f64, sy: f64, sz: f64, mat: i32) -> Result<i32> {
        let mut o9 = 0 as i32;
        check(unsafe { opdk_scene_add_sdf_shape(self.id(), shape.id(), cx, cy, cz, sx, sy, sz, mat, &mut o9) })?;
        Ok(o9)
    }
    pub fn add_sdf_shape_material(&self, shape: Shape, cx: f64, cy: f64, cz: f64, sx: f64, sy: f64, sz: f64, mat: Material) -> Result<i32> {
        let mut o9 = 0 as i32;
        check(unsafe { opdk_scene_add_sdf_shape_material(self.id(), shape.id(), cx, cy, cz, sx, sy, sz, mat.id(), &mut o9) })?;
        Ok(o9)
    }
    /// Sphere centred (cx,cy,cz) radius r with material mat (r is kept above 0: a negative radius would turn the normals inward).
    pub fn add_sphere(&self, cx: f64, cy: f64, cz: f64, r: f64, mat: i32) -> Result<i32> {
        let mut o6 = 0 as i32;
        check(unsafe { opdk_scene_add_sphere(self.id(), cx, cy, cz, r, mat, &mut o6) })?;
        Ok(o6)
    }
    pub fn add_sphere_material(&self, cx: f64, cy: f64, cz: f64, r: f64, mat: Material) -> Result<i32> {
        let mut o6 = 0 as i32;
        check(unsafe { opdk_scene_add_sphere_material(self.id(), cx, cy, cz, r, mat.id(), &mut o6) })?;
        Ok(o6)
    }
    /// Torus at (cx,cy,cz): major radius R, minor radius r, axis 0=X,1=Y,2=Z.
    pub fn add_torus(&self, cx: f64, cy: f64, cz: f64, big_r: f64, r: f64, axis: i32, mat: i32) -> Result<i32> {
        let mut o8 = 0 as i32;
        check(unsafe { opdk_scene_add_torus(self.id(), cx, cy, cz, big_r, r, axis, mat, &mut o8) })?;
        Ok(o8)
    }
    pub fn add_torus_material(&self, cx: f64, cy: f64, cz: f64, big_r: f64, r: f64, axis: i32, mat: Material) -> Result<i32> {
        let mut o8 = 0 as i32;
        check(unsafe { opdk_scene_add_torus_material(self.id(), cx, cy, cz, big_r, r, axis, mat.id(), &mut o8) })?;
        Ok(o8)
    }
    /// Silhouette OUTLINE post-pass on the CPU canvas: inks every transparent pixel within thickness px of the rendered shape, with a ~1px ANTI-ALIASED falloff at the rim.
    pub fn apply_outline(&self, r: i32, g: i32, b: i32, thickness: i32) -> Result<()> {
        check(unsafe { opdk_scene_apply_outline(self.id(), r, g, b, thickness) })?;
        Ok(())
    }
    /// Starts to compute light for the objects of the scene as they are now. An unknown key, id or value is an error.
    pub fn bake(&self, options_json: &str) -> Result<BakeJob> {
        let t1 = c_text(options_json)?;
        let mut o2 = 0u64;
        check(unsafe { opdk_scene_bake(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(BakeJob(o2))
    }
    /// start a new reload interval before placing or building under cover.
    pub fn begin_image_cover(&self) -> Result<()> {
        check(unsafe { opdk_scene_begin_image_cover(self.id()) })?;
        Ok(())
    }
    /// The next frame starts afresh: nothing is kept from the frames before. For a teleport or a new view.
    pub fn camera_cut(&self) -> Result<()> {
        check(unsafe { opdk_scene_camera_cut(self.id()) })?;
        Ok(())
    }
    pub fn clear(&self, r: i32, g: i32, b: i32, a: i32) -> Result<()> {
        check(unsafe { opdk_scene_clear(self.id(), r, g, b, a) })?;
        Ok(())
    }
    pub fn clear_depth(&self) -> Result<()> {
        check(unsafe { opdk_scene_clear_depth(self.id()) })?;
        Ok(())
    }
    pub fn clear_lights(&self) -> Result<()> {
        check(unsafe { opdk_scene_clear_lights(self.id()) })?;
        Ok(())
    }
    /// Remove every object and particle system (e.g.
    pub fn clear_objects(&self) -> Result<()> {
        check(unsafe { opdk_scene_clear_objects(self.id()) })?;
        Ok(())
    }
    pub fn clear_primitives(&self) -> Result<()> {
        check(unsafe { opdk_scene_clear_primitives(self.id()) })?;
        Ok(())
    }
    /// Reset the whole raytracer model (materials, lights, primitives) for a scene swap.
    pub fn clear_raytrace_model(&self) -> Result<()> {
        check(unsafe { opdk_scene_clear_raytrace_model(self.id()) })?;
        Ok(())
    }
    /// Drop every REBUILDABLE render cache: the CPU reflection canvases/depths/pixel buffers and (on the GPU renderer) the per-object VBO cache, merged static buffers and reflection FBO targets.
    pub fn clear_render_caches(&self) -> Result<()> {
        check(unsafe { opdk_scene_clear_render_caches(self.id()) })?;
        Ok(())
    }
    /// Clear to transparent, same as Clear(0, 0, 0, 0).
    pub fn clear_transparent(&self) -> Result<()> {
        check(unsafe { opdk_scene_clear_transparent(self.id()) })?;
        Ok(())
    }
    pub fn collect_in_background(&self) -> Result<()> {
        check(unsafe { opdk_scene_collect_in_background(self.id()) })?;
        Ok(())
    }
    /// A picture laid over surfaces with a material. Later ones lie on top.
    pub fn create_decal(&self, values_json: &str) -> Result<Decal> {
        let t1 = c_text(values_json)?;
        let mut o2 = 0u64;
        check(unsafe { opdk_scene_create_decal(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(Decal(o2))
    }
    /// Particles described by data. Update it, or all with UpdateEmitters.
    pub fn create_emitter(&self, values_json: &str) -> Result<Emitter> {
        let t1 = c_text(values_json)?;
        let mut o2 = 0u64;
        check(unsafe { opdk_scene_create_emitter(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(Emitter(o2))
    }
    /// A box or ball of fog. It shows while SetVolumetricFog is on.
    pub fn create_fog_volume(&self, values_json: &str) -> Result<Fog> {
        let t1 = c_text(values_json)?;
        let mut o2 = 0u64;
        check(unsafe { opdk_scene_create_fog_volume(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(Fog(o2))
    }
    /// Pictures of a mesh or model from many sides, for the last level of ObjSetLods and CreateScatter. options: views (4 to 16 per side), size (of the atlas in pixels), half (only from above), material (of a mesh).
    pub fn create_impostor(&self, source_json: &str, options_json: &str) -> Result<Impostor> {
        let t1 = c_text(source_json)?;
        let t2 = c_text(options_json)?;
        let mut o3 = 0u64;
        check(unsafe { opdk_scene_create_impostor(self.id(), t1.as_ptr(), t2.as_ptr(), &mut o3) })?;
        Ok(Impostor(o3))
    }
    /// A lamp that can be moved and changed. Its numbers are linear light in every scene.
    pub fn create_light(&self, values_json: &str) -> Result<Light> {
        let t1 = c_text(values_json)?;
        let mut o2 = 0u64;
        check(unsafe { opdk_scene_create_light(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(Light(o2))
    }
    /// A material from a table of values. An unknown key or a wrong value is an error.
    pub fn create_material(&self, values_json: &str) -> Result<Material> {
        let t1 = c_text(values_json)?;
        let mut o2 = 0u64;
        check(unsafe { opdk_scene_create_material(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(Material(o2))
    }
    /// An empty mesh. options: attributes (names in byte order), count (vertices), texture (id), bounds {minX, minY, minZ, maxX, maxY, maxZ}.
    pub fn create_mesh(&self, options_json: &str) -> Result<Mesh> {
        let t1 = c_text(options_json)?;
        let mut o2 = 0u64;
        check(unsafe { opdk_scene_create_mesh(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(Mesh(o2))
    }
    /// Many plants of one kind: on a list of points, or spread over an area by a seed.
    pub fn create_scatter(&self, values_json: &str) -> Result<Scatter> {
        let t1 = c_text(values_json)?;
        let mut o2 = 0u64;
        check(unsafe { opdk_scene_create_scatter(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(Scatter(o2))
    }
    /// A shape for AddSDF.
    pub fn create_shape(&self, options_json: &str) -> Result<Shape> {
        let t1 = c_text(options_json)?;
        let mut o2 = 0u64;
        check(unsafe { opdk_scene_create_shape(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(Shape(o2))
    }
    /// A picture that passes write to. options: format, scale (of the 3D view) or width and height, history, filter. A name used before is replaced.
    pub fn create_target(&self, name: &str, options_json: &str) -> Result<Target> {
        let t1 = c_text(name)?;
        let t2 = c_text(options_json)?;
        let mut o3 = 0u64;
        check(unsafe { opdk_scene_create_target(self.id(), t1.as_ptr(), t2.as_ptr(), &mut o3) })?;
        Ok(Target(o3))
    }
    /// An object with a height map and up to 8 layers. The values are a table, an unknown key is an error.
    pub fn create_terrain(&self, values_json: &str) -> Result<i32> {
        let t1 = c_text(values_json)?;
        let mut o2 = 0 as i32;
        check(unsafe { opdk_scene_create_terrain(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(o2)
    }
    /// Remove an object and its geometry.
    pub fn delete_object(&self, id: i32) -> Result<()> {
        check(unsafe { opdk_scene_delete_object(self.id(), id) })?;
        Ok(())
    }
    pub fn draw(&self, x: i32, y: i32) -> Result<()> {
        check(unsafe { opdk_scene_draw(self.id(), x, y) })?;
        Ok(())
    }
    pub fn draw_at_anchor(&self, x: i32, y: i32, anchor: &str) -> Result<()> {
        let t3 = c_text(anchor)?;
        check(unsafe { opdk_scene_draw_at_anchor(self.id(), x, y, t3.as_ptr()) })?;
        Ok(())
    }
    /// 2D line in the colour buffer (screen pixels), drawn on top (no depth).
    pub fn draw_line(&self, x0: i32, y0: i32, x1: i32, y1: i32, r: i32, g: i32, b: i32) -> Result<()> {
        check(unsafe { opdk_scene_draw_line(self.id(), x0, y0, x1, y1, r, g, b) })?;
        Ok(())
    }
    /// Blit the rendered scene scaled/tinted/faded at an anchor — used by 3D CHARACTERS, whose draw contract (scale/opacity/colour) comes from the 2D chara pipeline.
    pub fn draw_scaled(&self, x: i32, y: i32, scale_x: f64, scale_y: f64, opacity: f64, r: f64, g: f64, b: f64, anchor: &str) -> Result<()> {
        let t9 = c_text(anchor)?;
        check(unsafe { opdk_scene_draw_scaled(self.id(), x, y, scale_x, scale_y, opacity, r, g, b, t9.as_ptr()) })?;
        Ok(())
    }
    /// Bypass or resume a post pass without losing inputs.
    pub fn enable_post_pass(&self, name: &str, on: i32) -> Result<()> {
        let t1 = c_text(name)?;
        check(unsafe { opdk_scene_enable_post_pass(self.id(), t1.as_ptr(), on) })?;
        Ok(())
    }
    pub fn fill_rect(&self, x: i32, y: i32, w: i32, h: i32, r: i32, g: i32, b: i32, a: i32) -> Result<()> {
        check(unsafe { opdk_scene_fill_rect(self.id(), x, y, w, h, r, g, b, a) })?;
        Ok(())
    }
    pub fn get_camera_forward(&self) -> Result<[f64; 3]> {
        let mut o1 = [0 as f64; 3];
        check(unsafe { opdk_scene_get_camera_forward(self.id(), o1.as_mut_ptr()) })?;
        Ok(o1)
    }
    pub fn get_camera_fov(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_scene_get_camera_fov(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_camera_near(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_scene_get_camera_near(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_camera_pitch(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_scene_get_camera_pitch(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_camera_position(&self) -> Result<[f64; 3]> {
        let mut o1 = [0 as f64; 3];
        check(unsafe { opdk_scene_get_camera_position(self.id(), o1.as_mut_ptr()) })?;
        Ok(o1)
    }
    pub fn get_camera_right(&self) -> Result<[f64; 3]> {
        let mut o1 = [0 as f64; 3];
        check(unsafe { opdk_scene_get_camera_right(self.id(), o1.as_mut_ptr()) })?;
        Ok(o1)
    }
    pub fn get_camera_up(&self) -> Result<[f64; 3]> {
        let mut o1 = [0 as f64; 3];
        check(unsafe { opdk_scene_get_camera_up(self.id(), o1.as_mut_ptr()) })?;
        Ok(o1)
    }
    pub fn get_camera_yaw(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_scene_get_camera_yaw(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// What the GPU rasterizer's last frame drew: opaque objects drawn one by one, transparent objects, merged static buckets, particles, and the objects and vertices re-uploaded because their geometry changed (posed models, rebuilt surfaces).
    pub fn get_frame_stats(&self) -> Result<[i32; 6]> {
        let mut o1 = [0 as i32; 6];
        check(unsafe { opdk_scene_get_frame_stats(self.id(), o1.as_mut_ptr()) })?;
        Ok(o1)
    }
    /// The last measured frame in milliseconds: prepare, shadow, world, sprites, sky, transparent, post, reflections, total as key=value pairs. "" while there is no result.
    pub fn get_gpu_timings(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_scene_get_gpu_timings(self.id(), b, n) })
    }
    pub fn get_height(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_scene_get_height(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_is_disposed(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_scene_get_is_disposed(self.id()) })? != 0)
    }
    /// "key=value" pairs, megabytes unless the key ends in N. Takes milliseconds: not every frame.
    pub fn get_memory_report(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_scene_get_memory_report(self.id(), b, n) })
    }
    /// Memory readout for debug overlays / leak tests: (texture count, texture bytes, sprite count, object count, grass blades, live particles).
    pub fn get_memory_stats(&self) -> Result<(i32, i64, i32, i32, i32, i32)> {
        let mut o1 = 0 as i32;
        let mut o2 = 0 as i64;
        let mut o3 = 0 as i32;
        let mut o4 = 0 as i32;
        let mut o5 = 0 as i32;
        let mut o6 = 0 as i32;
        check(unsafe { opdk_scene_get_memory_stats(self.id(), &mut o1, &mut o2, &mut o3, &mut o4, &mut o5, &mut o6) })?;
        Ok((o1, o2, o3, o4, o5, o6))
    }
    /// "raster" (GPU, the default), "raster_cpu" (CPU fallback) or "raytrace". After a renderer failure this names the renderer that took over.
    pub fn get_mode(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_scene_get_mode(self.id(), b, n) })
    }
    /// CPU bytes of the object's primitives and normals, or of the mesh it shows; 0 = unknown id.
    pub fn get_object_bytes(&self, obj_id: i32) -> Result<f64> {
        let mut o2 = 0 as f64;
        check(unsafe { opdk_scene_get_object_bytes(self.id(), obj_id, &mut o2) })?;
        Ok(o2)
    }
    pub fn get_pointer(&self) -> Result<u32> {
        let mut o1 = 0 as u32;
        check(unsafe { opdk_scene_get_pointer(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Clock, then prepare, shadow, world, post, total of the last profiled Render (ms).
    pub fn get_profile(&self) -> Result<[f64; 6]> {
        let mut o1 = [0 as f64; 6];
        check(unsafe { opdk_scene_get_profile(self.id(), o1.as_mut_ptr()) })?;
        Ok(o1)
    }
    /// Rays of a recent frame by type, its GPU ms and the ms per million rays, as space separated key=value pairs. "" without the GPU path tracer or before the first result. The first call starts the counting.
    pub fn get_raytrace_counters(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_scene_get_raytrace_counters(self.id(), b, n) })
    }
    /// Backend readout for raytrace mode: e.g. "GPU compute: 0.8 ms/spp → 11 spp/fr", or "CPU fallback: …" if the compute shader couldn't build or a tracer failed while rendering, or "CPU path tracer" when forced.
    pub fn get_raytracer_status(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_scene_get_raytracer_status(self.id(), b, n) })
    }
    /// Whether view renders go through the GPU off-screen pass now: SetReflectionGpu is on and the active renderer has that pass. False again after a failed GPU pass, which turns SetReflectionGpu off.
    pub fn get_reflection_gpu(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_scene_get_reflection_gpu(self.id()) })? != 0)
    }
    pub fn get_render_counters(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_scene_get_render_counters(self.id(), b, n) })
    }
    /// The scale String,System last set (1 by default).
    pub fn get_render_scale(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_scene_get_render_scale(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// The 3D view's pixel size now: width, height.
    pub fn get_render_size(&self) -> Result<[i32; 2]> {
        let mut o1 = [0 as i32; 2];
        check(unsafe { opdk_scene_get_render_size(self.id(), o1.as_mut_ptr()) })?;
        Ok(o1)
    }
    /// Renderer-side cache counts ("glTex=N glSprite=N rtt=N vbo=N merge=N"), or "cpu". After a renderer failure it adds " fallback=" and the reason, and " failing" while the active renderer's frames fail.
    pub fn get_renderer_stats(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_scene_get_renderer_stats(self.id(), b, n) })
    }
    /// largest live allocations by owner, in bytes, during an opted-in capture.
    pub fn get_residency_report(&self, top: i32) -> Result<String> {
        read(|b, n| unsafe { opdk_scene_get_residency_report(self.id(), top, b, n) })
    }
    /// Accumulated samples-per-pixel of the path tracer since its last reset (0 in raster mode or right after a camera/scene change). Useful for a convergence readout.
    pub fn get_sample_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_scene_get_sample_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Last sky/post shader compile error from the GPU renderer ("" when clean).
    pub fn get_shader_error(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_scene_get_shader_error(self.id(), b, n) })
    }
    /// Largest textures and sprites, one per line: kind, id, WxH, MB in memory, MB on the card, file or model and material.
    pub fn get_texture_report(&self, top: i32) -> Result<String> {
        read(|b, n| unsafe { opdk_scene_get_texture_report(self.id(), top, b, n) })
    }
    pub fn get_width(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_scene_get_width(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Plant one blade: foot at (x,y,z), world height h, sway phase (radians), shade 0..1.
    pub fn grass_add(&self, x: f64, y: f64, z: f64, h: f64, phase: f64, shade: f64) -> Result<()> {
        check(unsafe { opdk_scene_grass_add(self.id(), x, y, z, h, phase, shade) })?;
        Ok(())
    }
    /// Remove every grass blade (map unload). Trims the list's capacity too — a big terrain's million-blade buffer (~30 MB) must not ride along into the next map.
    pub fn grass_clear(&self) -> Result<()> {
        check(unsafe { opdk_scene_grass_clear(self.id()) })?;
        Ok(())
    }
    /// Blade count (for HUD/debug).
    pub fn grass_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_scene_grass_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Blades taller than this fade/shrink between the two camera distances (world units).
    pub fn grass_fade(&self, start: f64, end: f64) -> Result<()> {
        check(unsafe { opdk_scene_grass_fade(self.id(), start, end) })?;
        Ok(())
    }
    /// Remove the blades whose FOOT lies inside the XZ rectangle (water pools, roads, building pads). In-place filter; one call per exclusion zone at build time.
    pub fn grass_remove_rect(&self, x0: f64, z0: f64, x1: f64, z1: f64) -> Result<()> {
        check(unsafe { opdk_scene_grass_remove_rect(self.id(), x0, z0, x1, z1) })?;
        Ok(())
    }
    /// The sprite (RegisterSprite/SetSpriteRGBA id) used as the blade texture (cutout).
    pub fn grass_sprite(&self, sprite_id: i32) -> Result<()> {
        check(unsafe { opdk_scene_grass_sprite(self.id(), sprite_id) })?;
        Ok(())
    }
    /// Atlas cell card size, world units.
    pub fn grass_tile_cell(&self, index: i32, width: f64, height: f64) -> Result<()> {
        check(unsafe { opdk_scene_grass_tile_cell(self.id(), index, width, height) })?;
        Ok(())
    }
    pub fn grass_tile_enable(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_grass_tile_enable(self.id(), on) })?;
        Ok(())
    }
    pub fn grass_tile_focus(&self, x: f64, z: f64) -> Result<()> {
        check(unsafe { opdk_scene_grass_tile_focus(self.id(), x, z) })?;
        Ok(())
    }
    /// Grass tile ground: heightfield plus BuildTerrain's min/max y and cell size; none drops it.
    pub fn grass_tile_heights(&self, hf: Heightfield, min_y: f64, max_y: f64, cell_size: f64) -> Result<()> {
        check(unsafe { opdk_scene_grass_tile_heights(self.id(), hf.id(), min_y, max_y, cell_size) })?;
        Ok(())
    }
    /// Grass tile textures; negative id = none.
    pub fn grass_tile_maps(&self, splat_sprite: i32, splat_w: f64, splat_h: f64, ground_tex: i32, uv_scale: f64, tint_tex: i32, mask_tex: i32, map_size: f64, atlas_sprite: i32) -> Result<()> {
        check(unsafe { opdk_scene_grass_tile_maps(self.id(), splat_sprite, splat_w, splat_h, ground_tex, uv_scale, tint_tex, mask_tex, map_size, atlas_sprite) })?;
        Ok(())
    }
    /// Grass mask as a sprite, alpha kept (green share); -1 = the GrassTileMaps texture mask.
    pub fn grass_tile_mask_sprite(&self, sprite_id: i32) -> Result<()> {
        check(unsafe { opdk_scene_grass_tile_mask_sprite(self.id(), sprite_id) })?;
        Ok(())
    }
    /// A hidden owner object hides the tile; 0 = none.
    pub fn grass_tile_owner(&self, obj_id: i32) -> Result<()> {
        check(unsafe { opdk_scene_grass_tile_owner(self.id(), obj_id) })?;
        Ok(())
    }
    /// Grass tile setting; sizes in world units, shares 0..1.
    pub fn grass_tile_param(&self, name: &str, x: f64, y: f64, z: f64, w: f64) -> Result<()> {
        let t1 = c_text(name)?;
        check(unsafe { opdk_scene_grass_tile_param(self.id(), t1.as_ptr(), x, y, z, w) })?;
        Ok(())
    }
    /// Cards in the buffer, cards drawn last frame.
    pub fn grass_tile_stats(&self) -> Result<[i32; 2]> {
        let mut o1 = [0 as i32; 2];
        check(unsafe { opdk_scene_grass_tile_stats(self.id(), o1.as_mut_ptr()) })?;
        Ok(o1)
    }
    /// Shows the light of a file for the objects it finds. none with a log line when the file cannot be used. The same file again: objects made since are looked for.
    pub fn load_bake(&self, path: &str) -> Result<Bake> {
        let t1 = c_text(path)?;
        let mut o2 = 0u64;
        check(unsafe { opdk_scene_load_bake(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(Bake(o2))
    }
    /// A material from a JSON file of the stage. none with a log line when the file is missing.
    pub fn load_material(&self, path: &str) -> Result<Material> {
        let t1 = c_text(path)?;
        let mut o2 = 0u64;
        check(unsafe { opdk_scene_load_material(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(Material(o2))
    }
    /// Text of a file of the stage folder, for SetCode and the shader calls. none with a log line when it is missing.
    pub fn load_shader_file(&self, path: &str) -> Result<String> {
        let t1 = c_text(path)?;
        read(|b, n| unsafe { opdk_scene_load_shader_file(self.id(), t1.as_ptr(), b, n) })
    }
    /// Loads a picture of the asset folder as sprite id of the scene, for particles and ObjAddSprite. max_size: longest side in pixels, 0 for its own.
    pub fn load_sprite(&self, id: i32, file: &str, max_size: i32) -> Result<()> {
        let t2 = c_text(file)?;
        check(unsafe { opdk_scene_load_sprite(self.id(), id, t2.as_ptr(), max_size) })?;
        Ok(())
    }
    /// Read a picture, .hdr or KTX2 file of the stage into texture id. False with a log line when it cannot be read; the id then keeps what it had.
    pub fn load_texture(&self, id: i32, path: &str) -> Result<bool> {
        let t2 = c_text(path)?;
        Ok(check(unsafe { opdk_scene_load_texture(self.id(), id, t2.as_ptr()) })? != 0)
    }
    /// Options: kind ("color" or "data"), wrap ("repeat", "clamp", "mirror" or {u, v}), filter (names of SetTextureFilter, default "mipmap"), maxSize (16 to 4096). An unknown option is an error.
    pub fn load_texture_options(&self, id: i32, path: &str, options_json: &str) -> Result<bool> {
        let t2 = c_text(path)?;
        let t3 = c_text(options_json)?;
        Ok(check(unsafe { opdk_scene_load_texture_options(self.id(), id, t2.as_ptr(), t3.as_ptr()) })? != 0)
    }
    /// Generate a six-armed ice-crystal/snowflake sprite (white-blue) for snow/frost.
    pub fn make_crystal(&self, sprite_id: i32, res: i32) -> Result<()> {
        check(unsafe { opdk_scene_make_crystal(self.id(), sprite_id, res) })?;
        Ok(())
    }
    /// Generate a soft round particle: white, opaque at the centre fading to 0 at the edge. edge shapes the falloff (1≈linear, 2-3 = soft glow). res ~32-64 is plenty.
    pub fn make_soft_circle(&self, sprite_id: i32, res: i32, edge: f64) -> Result<()> {
        check(unsafe { opdk_scene_make_soft_circle(self.id(), sprite_id, res, edge) })?;
        Ok(())
    }
    /// Albedo / base colour (linear 0-1). For metal this tints the reflection.
    pub fn mat_set_albedo(&self, id: i32, r: f64, g: f64, b: f64) -> Result<()> {
        check(unsafe { opdk_scene_mat_set_albedo(self.id(), id, r, g, b) })?;
        Ok(())
    }
    /// Emission colour (linear 0-1) × strength. Lights the scene via GI.
    pub fn mat_set_emission(&self, id: i32, r: f64, g: f64, b: f64, strength: f64) -> Result<()> {
        check(unsafe { opdk_scene_mat_set_emission(self.id(), id, r, g, b, strength) })?;
        Ok(())
    }
    /// Glass index of refraction, 1 to 3 (e.g. 1.5 for crown glass, 1.33 water, 2.4 diamond).
    pub fn mat_set_ior(&self, id: i32, ior: f64) -> Result<()> {
        check(unsafe { opdk_scene_mat_set_ior(self.id(), id, ior) })?;
        Ok(())
    }
    /// Procedural normal-map preset: "none" | "wood" | "perlin" | "waves".
    pub fn mat_set_normal_map(&self, id: i32, preset: &str) -> Result<()> {
        let t2 = c_text(preset)?;
        check(unsafe { opdk_scene_mat_set_normal_map(self.id(), id, t2.as_ptr()) })?;
        Ok(())
    }
    /// Tangent-space normal-map texture (a RegisterTexture id, RGB = encoded normal). Applies to textured geometry (triangles/quads with UVs); overrides the procedural preset. Pass -1 to clear.
    pub fn mat_set_normal_map_texture(&self, id: i32, tex_id: i32) -> Result<()> {
        check(unsafe { opdk_scene_mat_set_normal_map_texture(self.id(), id, tex_id) })?;
        Ok(())
    }
    /// 0 = sharp mirror / clear glass, 1 = fully rough.
    pub fn mat_set_roughness(&self, id: i32, rough: f64) -> Result<()> {
        check(unsafe { opdk_scene_mat_set_roughness(self.id(), id, rough) })?;
        Ok(())
    }
    /// Optional albedo texture (a RegisterTexture id), sampled by uv. -1 = none.
    pub fn mat_set_texture(&self, id: i32, tex_id: i32) -> Result<()> {
        check(unsafe { opdk_scene_mat_set_texture(self.id(), id, tex_id) })?;
        Ok(())
    }
    /// "diffuse" | "metal" | "glass" | "emissive".
    pub fn mat_set_type(&self, id: i32, r#type: &str) -> Result<()> {
        let t2 = c_text(r#type)?;
        check(unsafe { opdk_scene_mat_set_type(self.id(), id, t2.as_ptr()) })?;
        Ok(())
    }
    /// bracket scenery work during an allocation interval, negative to begin.
    pub fn measure_residency(&self, adds: i32) -> Result<()> {
        check(unsafe { opdk_scene_measure_residency(self.id(), adds) })?;
        Ok(())
    }
    /// Move a post pass to a one-based list position, preserving its phase.
    pub fn move_post_pass(&self, name: &str, position: i32) -> Result<()> {
        let t1 = c_text(name)?;
        check(unsafe { opdk_scene_move_post_pass(self.id(), t1.as_ptr(), position) })?;
        Ok(())
    }
    pub fn needs_texture_reload(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_scene_needs_texture_reload(self.id()) })? != 0)
    }
    /// Create a material (default: diffuse mid-grey); returns its id.
    pub fn new_material(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_scene_new_material(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Create an empty object; returns its id (0 after Dispose). Visible by default, opaque pass.
    pub fn new_object(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_scene_new_object(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Create a particle system and return its handle (-1 after Dispose).
    pub fn new_particle_system(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_scene_new_particle_system(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn obj_add_quad_flat(&self, id: i32, x0: f64, y0: f64, z0: f64, x1: f64, y1: f64, z1: f64, x2: f64, y2: f64, z2: f64, x3: f64, y3: f64, z3: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_add_quad_flat(self.id(), id, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3) })?;
        Ok(())
    }
    pub fn obj_add_quad_tex(&self, id: i32, x0: f64, y0: f64, z0: f64, x1: f64, y1: f64, z1: f64, x2: f64, y2: f64, z2: f64, x3: f64, y3: f64, z3: f64, tex_id: i32, u_max: f64, v_max: f64, shade: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_add_quad_tex(self.id(), id, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3, tex_id, u_max, v_max, shade) })?;
        Ok(())
    }
    /// Add a billboarded 2D sprite (2D-in-3D) to an object: an alpha-textured quad of world size w×h standing with its foot at (cx,cy,cz), drawn from the sprite registered as spriteId (RGBA — e.g.
    pub fn obj_add_sprite(&self, id: i32, cx: f64, cy: f64, cz: f64, w: f64, h: f64, sprite_id: i32, billboard: i32, cutout: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_add_sprite(self.id(), id, cx, cy, cz, w, h, sprite_id, billboard, cutout) })?;
        Ok(())
    }
    /// Add a sprite drawn on an EXPLICIT world quad given by its four corners (winding 0→1→2→3, UVs (0,1)(1,1)(1,0)(0,0)).
    pub fn obj_add_sprite_quad(&self, id: i32, x0: f64, y0: f64, z0: f64, x1: f64, y1: f64, z1: f64, x2: f64, y2: f64, z2: f64, x3: f64, y3: f64, z3: f64, sprite_id: i32, cutout: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_add_sprite_quad(self.id(), id, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3, sprite_id, cutout) })?;
        Ok(())
    }
    pub fn obj_add_tri_tex(&self, id: i32, x0: f64, y0: f64, z0: f64, u0: f64, v0: f64, x1: f64, y1: f64, z1: f64, u1: f64, v1: f64, x2: f64, y2: f64, z2: f64, u2: f64, v2: f64, tex_id: i32, shade: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_add_tri_tex(self.id(), id, x0, y0, z0, u0, v0, x1, y1, z1, u1, v1, x2, y2, z2, u2, v2, tex_id, shade) })?;
        Ok(())
    }
    /// Clear an object's primitives so it can be refilled (kind resets; automatic bounds restart).
    pub fn obj_begin(&self, id: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_begin(self.id(), id) })?;
        Ok(())
    }
    pub fn obj_clear_transform(&self, id: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_clear_transform(self.id(), id) })?;
        Ok(())
    }
    /// Defer an opaque object until after the opaque post chain.
    pub fn obj_set_after_opaque(&self, id: i32, enabled: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_after_opaque(self.id(), id, enabled) })?;
        Ok(())
    }
    /// Draws the object's sprites after the post passes: unlit, still depth-tested.
    pub fn obj_set_after_post(&self, id: i32, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_after_post(self.id(), id, on) })?;
        Ok(())
    }
    /// Axis-aligned bounds in the object's own space (its Transform moves them), used for behind-camera culling, the render distance and depth sorting.
    pub fn obj_set_bounds(&self, id: i32, min_x: f64, min_y: f64, min_z: f64, max_x: f64, max_y: f64, max_z: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_bounds(self.id(), id, min_x, min_y, min_z, max_x, max_y, max_z) })?;
        Ok(())
    }
    /// Whether this object casts into the sun shadow map (default true): its billboard sprites, and its quads and triangles when it is lit and opaque.
    pub fn obj_set_cast_shadow(&self, id: i32, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_cast_shadow(self.id(), id, on) })?;
        Ok(())
    }
    /// Flat albedo OVERRIDE: replace the object's material/texture colour with (r,g,b) before lighting (it still shades). Pass r\<0 to clear. Used to recolour a single routed GLB part (e.g. blue cab → red).
    pub fn obj_set_color(&self, id: i32, r: f64, g: f64, b: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_color(self.id(), id, r, g, b) })?;
        Ok(())
    }
    /// Per-object GPU depth bias (polygon offset).
    pub fn obj_set_depth_bias(&self, id: i32, bias: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_depth_bias(self.id(), id, bias) })?;
        Ok(())
    }
    /// Emissive add for an object's surfaces: col += base * (r,g,b).
    pub fn obj_set_emissive(&self, id: i32, r: f64, g: f64, b: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_emissive(self.id(), id, r, g, b) })?;
        Ok(())
    }
    /// Per-pixel Schlick fresnel reflectivity for a screen-tex mirror surface (water): grazing views mirror fully, top-down shows the water colour. f0 ≈ 0.04 for water. Negative disables (legacy per-vertex shade reflectivity).
    pub fn obj_set_fresnel(&self, id: i32, f0: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_fresnel(self.id(), id, f0) })?;
        Ok(())
    }
    /// The layers an object is in, one bit each. 1 at first.
    pub fn obj_set_layers(&self, id: i32, mask: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_layers(self.id(), id, mask) })?;
        Ok(())
    }
    /// Exempt an object from forward lighting (renders at its baked shade only) — e.g. the voxel torch posts, which are the light sources themselves.
    pub fn obj_set_lit(&self, id: i32, lit: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_lit(self.id(), id, lit) })?;
        Ok(())
    }
    /// Meshes of an object by its size in the picture: mesh, size, mesh, size and so on, the finest first.
    pub fn obj_set_lods(&self, id: i32, lods_json: &str) -> Result<()> {
        let t2 = c_text(lods_json)?;
        check(unsafe { opdk_scene_obj_set_lods(self.id(), id, t2.as_ptr()) })?;
        Ok(())
    }
    /// Give an object a material: a number or what CreateMaterial returned. -1 or none: none, or what its model file has.
    pub fn obj_set_material(&self, id: i32, mat_id: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_material(self.id(), id, mat_id) })?;
        Ok(())
    }
    pub fn obj_set_material_material(&self, id: i32, material: Material) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_material_material(self.id(), id, material.id()) })?;
        Ok(())
    }
    pub fn obj_set_material_material_part(&self, id: i32, material: Material, part: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_material_material_part(self.id(), id, material.id(), part) })?;
        Ok(())
    }
    /// The same for one part of a mesh, counted from 0.
    pub fn obj_set_material_part(&self, id: i32, mat_id: i32, part: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_material_part(self.id(), id, mat_id, part) })?;
        Ok(())
    }
    /// Show a mesh in an object, in place of its primitives. none empties the object.
    pub fn obj_set_mesh(&self, id: i32, mesh: Mesh) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_mesh(self.id(), id, mesh.id()) })?;
        Ok(())
    }
    /// Mark this object as a planar group facing (nx,ny,nz); it's skipped when the camera is on its back side (axis-aligned back-face culling). Pass 0,0,0 to disable.
    pub fn obj_set_normal(&self, id: i32, nx: f64, ny: f64, nz: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_normal(self.id(), id, nx, ny, nz) })?;
        Ok(())
    }
    /// Mark an object as an overlay: drawn last, over a freshly-cleared depth buffer, so it always renders on top of the world (first-person weapon viewmodels).
    pub fn obj_set_overlay(&self, id: i32, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_overlay(self.id(), id, on) })?;
        Ok(())
    }
    /// One value of the material's params for this object alone: 1 to 4 numbers, or a table of them. None: back to the material's.
    pub fn obj_set_param(&self, id: i32, name: &str, x_json: &str, y_json: &str, z_json: &str, w_json: &str) -> Result<()> {
        let t2 = c_text(name)?;
        let t3 = c_text(x_json)?;
        let t4 = c_text(y_json)?;
        let t5 = c_text(z_json)?;
        let t6 = c_text(w_json)?;
        check(unsafe { opdk_scene_obj_set_param(self.id(), id, t2.as_ptr(), t3.as_ptr(), t4.as_ptr(), t5.as_ptr(), t6.as_ptr()) })?;
        Ok(())
    }
    /// Place an object relative to another one: its transform counts in the space of parent, and it hides with it. none, 0 or -1: no parent, the object stays where it is.
    pub fn obj_set_parent(&self, id: i32, parent_json: &str) -> Result<()> {
        let t2 = c_text(parent_json)?;
        check(unsafe { opdk_scene_obj_set_parent(self.id(), id, t2.as_ptr()) })?;
        Ok(())
    }
    /// pass 0 = opaque (drawn front→back), 1 = transparent (back→front). r,g,b,a is the colour used by flat-quad objects.
    pub fn obj_set_pass(&self, id: i32, pass: i32, r: f64, g: f64, b: f64, a: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_pass(self.id(), id, pass, r, g, b, a) })?;
        Ok(())
    }
    /// Override opaque alpha until the opaque passes consume it, 255 to reset.
    pub fn obj_set_post_mask(&self, id: i32, value: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_post_mask(self.id(), id, value) })?;
        Ok(())
    }
    /// Sample this object's texture by screen pixel instead of UV.
    pub fn obj_set_screen_tex(&self, id: i32, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_screen_tex(self.id(), id, on) })?;
        Ok(())
    }
    /// Animated distortion of a screen-tex (mirror) surface's sampling — water reflection ripple. amp = max offset in RTT pixels (0 = off), freq = world-space wave frequency, speed = animation rate (uses SetTime's clock).
    pub fn obj_set_screen_tex_ripple(&self, id: i32, amp: f64, freq: f64, speed: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_screen_tex_ripple(self.id(), id, amp, freq, speed) })?;
        Ok(())
    }
    /// Scene light share on the object's sprites, 0..1; 0 (default) = own colours.
    pub fn obj_set_sprite_light(&self, id: i32, amount: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_sprite_light(self.id(), id, amount) })?;
        Ok(())
    }
    pub fn obj_set_sprite_sway(&self, id: i32, amp: f64, speed: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_sprite_sway(self.id(), id, amp, speed) })?;
        Ok(())
    }
    /// Set the object tag and optional local bounds origin as a fraction of height.
    pub fn obj_set_style_tag(&self, id: i32, tag: i32, anchor: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_style_tag(self.id(), id, tag, anchor) })?;
        Ok(())
    }
    /// Attach a CUSTOM fragment shader to a screen-tex surface.
    pub fn obj_set_surface_shader(&self, id: i32, frag_src: &str) -> Result<()> {
        let t2 = c_text(frag_src)?;
        check(unsafe { opdk_scene_obj_set_surface_shader(self.id(), id, t2.as_ptr()) })?;
        Ok(())
    }
    /// With options: space = "display" (default) or "linear", what the shader gives.
    pub fn obj_set_surface_shader_options(&self, id: i32, frag_src: &str, options_json: &str) -> Result<()> {
        let t2 = c_text(frag_src)?;
        let t3 = c_text(options_json)?;
        check(unsafe { opdk_scene_obj_set_surface_shader_options(self.id(), id, t2.as_ptr(), t3.as_ptr()) })?;
        Ok(())
    }
    /// uTex2 of a custom surface shader; negative = none.
    pub fn obj_set_surface_texture2(&self, id: i32, tex_id: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_surface_texture2(self.id(), id, tex_id) })?;
        Ok(())
    }
    /// Terrain program maps for a splat object; negative id = none, both = plain splat shading. Normal RGB = n * 0.5 + 0.5 (y up), tint 128 = unchanged; uv = world xz / mapSize.
    pub fn obj_set_terrain_maps(&self, id: i32, normal_tex: i32, tint_tex: i32, map_size: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_terrain_maps(self.id(), id, normal_tex, tint_tex, map_size) })?;
        Ok(())
    }
    /// TERRAIN SPLAT shading for an object (the terrain floor): the GPU blends four layer textures per PIXEL by the weight sprite (an ARGB image, R/G/B/A = layer 1..4 — see Splatmap.RegisterSprite), so painted paths/beaches feather smoothly instead of cutting at quad edges.
    pub fn obj_set_terrain_splat(&self, id: i32, splat_sprite_id: i32, tex1: i32, tex2: i32, tex3: i32, tex4: i32, world_w: f64, world_h: f64, uv_scale: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_terrain_splat(self.id(), id, splat_sprite_id, tex1, tex2, tex3, tex4, world_w, world_h, uv_scale) })?;
        Ok(())
    }
    /// Per-channel colour multiply for an object's textured surfaces (1,1,1 = none). Cheap way to flash/tint a model (e.g. a hurt enemy red).
    pub fn obj_set_tint(&self, id: i32, r: f64, g: f64, b: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_tint(self.id(), id, r, g, b) })?;
        Ok(())
    }
    /// Optional model matrix (Lua table of 16 numbers, row-major). none/empty = identity.
    pub fn obj_set_transform(&self, id: i32, m_json: &str) -> Result<()> {
        let t2 = c_text(m_json)?;
        check(unsafe { opdk_scene_obj_set_transform(self.id(), id, t2.as_ptr()) })?;
        Ok(())
    }
    /// Fast per-frame transform setter: 16 row-major doubles, no Lua-table marshaling and no per-call allocation (reuses the object's matrix array). Use this on the hot path instead of Int32,System, which boxes a Table and allocates every call.
    pub fn obj_set_transform16(&self, id: i32, m0: f64, m1: f64, m2: f64, m3: f64, m4: f64, m5: f64, m6: f64, m7: f64, m8: f64, m9: f64, m10: f64, m11: f64, m12: f64, m13: f64, m14: f64, m15: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_transform16(self.id(), id, m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15) })?;
        Ok(())
    }
    /// Scroll an object's texture: uv moves by (du, dv) per second of the shader clock (SetTime), on the textured quads and triangles of both rasterizers. 0, 0 = still (default; non-zero keeps the object out of the static merge).
    pub fn obj_set_uv_scroll(&self, id: i32, du: f64, dv: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_uv_scroll(self.id(), id, du, dv) })?;
        Ok(())
    }
    /// Wobble an object's texture (liquids): uv shifts by up to amp along two crossed world-space waves of frequency freq, animated by the shader clock. Per pixel on the GPU, per vertex on the CPU. 0 amplitude = off (default).
    pub fn obj_set_uv_warp(&self, id: i32, amp: f64, freq: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_uv_warp(self.id(), id, amp, freq) })?;
        Ok(())
    }
    pub fn obj_set_visible(&self, id: i32, v: i32) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_visible(self.id(), id, v) })?;
        Ok(())
    }
    /// Depth tint for a screen-tex water surface: the per-vertex shade slot (0..1) lerps the under-mirror colour from the object's base colour (shallow) to this deep colour.
    pub fn obj_set_water_colors(&self, id: i32, dr: f64, dg: f64, db: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_water_colors(self.id(), id, dr, dg, db) })?;
        Ok(())
    }
    /// X-RAY silhouette for a sprite object: where its billboards are OCCLUDED by world geometry they re-draw as a faint ghost (depth-greater pass at this alpha, 0..1; 0 = off).
    pub fn obj_set_xray(&self, id: i32, alpha: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_set_xray(self.id(), id, alpha) })?;
        Ok(())
    }
    /// Append a flat triangle mesh on a slope. c and s are scaled yaw cosine and sine.
    pub fn obj_stamp_triangles(&self, id: i32, source: i32, x: f64, y: f64, z: f64, c: f64, s: f64, height: f64, dx: f64, dz: f64, shade: f64) -> Result<()> {
        check(unsafe { opdk_scene_obj_stamp_triangles(self.id(), id, source, x, y, z, c, s, height, dx, dz, shade) })?;
        Ok(())
    }
    /// compact pending uploads and release duplicate preload references under the loading cover.
    pub fn pack_cold_images(&self) -> Result<()> {
        check(unsafe { opdk_scene_pack_cold_images(self.id()) })?;
        Ok(())
    }
    /// capture only, sample private bytes around one 64 MiB upload and deletion on the render thread.
    pub fn probe_texture_memory(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_scene_probe_texture_memory(self.id(), b, n) })
    }
    /// Project a world point to screen pixels using the scene camera: returns (sx, sy, inFront). inFront is false when the point is behind the near plane.
    pub fn project(&self, wx: f64, wy: f64, wz: f64) -> Result<(f64, f64, bool)> {
        let mut o4 = 0 as f64;
        let mut o5 = 0 as f64;
        let mut o6 = 0 as i32;
        check(unsafe { opdk_scene_project(self.id(), wx, wy, wz, &mut o4, &mut o5, &mut o6) })?;
        Ok((o4, o5, o6 != 0))
    }
    /// Emit count particles from (x,y,z) in random directions (biased toward dir if its length > 0) at up to speed, with colour jitter and per-particle life variation. A one-call helper for impacts / puffs / muzzle flashes.
    pub fn ps_burst(&self, id: i32, x: f64, y: f64, z: f64, count: i32, dir_x: f64, dir_y: f64, dir_z: f64, spread: f64, speed: f64, r: f64, g: f64, b: f64, color_jitter: f64, a0: f64, size0: f64, size1: f64, life: f64, life_var: f64, gravity: f64, drag: f64, additive: i32) -> Result<()> {
        check(unsafe { opdk_scene_ps_burst(self.id(), id, x, y, z, count, dir_x, dir_y, dir_z, spread, speed, r, g, b, color_jitter, a0, size0, size1, life, life_var, gravity, drag, additive) })?;
        Ok(())
    }
    /// Remove all live particles from a system.
    pub fn ps_clear(&self, id: i32) -> Result<()> {
        check(unsafe { opdk_scene_ps_clear(self.id(), id) })?;
        Ok(())
    }
    /// Live particle count (e.g. to know when an effect has finished).
    pub fn ps_count(&self, id: i32) -> Result<i32> {
        let mut o2 = 0 as i32;
        check(unsafe { opdk_scene_ps_count(self.id(), id, &mut o2) })?;
        Ok(o2)
    }
    /// Emit one particle. Colour r,g,b are 0-255; a0 is start opacity 0-1; size0→size1 is the billboard size (world units) over its life; additive!=0 glows (else alpha-blends).
    pub fn ps_emit(&self, id: i32, x: f64, y: f64, z: f64, vx: f64, vy: f64, vz: f64, r: f64, g: f64, b: f64, a0: f64, size0: f64, size1: f64, life: f64, gravity: f64, drag: f64, additive: i32) -> Result<()> {
        check(unsafe { opdk_scene_ps_emit(self.id(), id, x, y, z, vx, vy, vz, r, g, b, a0, size0, size1, life, gravity, drag, additive) })?;
        Ok(())
    }
    /// Max live particles a system will hold (default 4000). Raise it for heavy showcases; extra emits beyond the cap are dropped.
    pub fn ps_set_cap(&self, id: i32, cap: i32) -> Result<()> {
        check(unsafe { opdk_scene_ps_set_cap(self.id(), id, cap) })?;
        Ok(())
    }
    /// Multiply the light of a system's particles, 0 to 1000 (default 1). Only in scenes with a tone curve, exposure or linear light.
    pub fn ps_set_gain(&self, id: i32, k: f64) -> Result<()> {
        check(unsafe { opdk_scene_ps_set_gain(self.id(), id, k) })?;
        Ok(())
    }
    /// Size/fade CURVES for particles emitted next. sizeCurve: 0 linear, 1 ease-out, 2 pop (grow then shrink). fadeCurve: 0 linear, 1 smooth in/out, 2 flash (bright pop, long tail). The flat linear defaults match the old behaviour.
    pub fn ps_set_next_curves(&self, id: i32, size_curve: i32, fade_curve: i32) -> Result<()> {
        check(unsafe { opdk_scene_ps_set_next_curves(self.id(), id, size_curve, fade_curve) })?;
        Ok(())
    }
    /// Billboard SPIN for particles emitted next: start angle (deg; \< 0 = random per particle) + spin rate (deg/s; bursts randomize magnitude ±50% and sign per particle). Tumbling leaves / sakura petals / debris. 0,0 = off (default).
    pub fn ps_set_next_rotation(&self, id: i32, rot_deg: f64, rot_vel_deg_per_sec: f64) -> Result<()> {
        check(unsafe { opdk_scene_ps_set_next_rotation(self.id(), id, rot_deg, rot_vel_deg_per_sec) })?;
        Ok(())
    }
    /// Stamp this sprite onto particles emitted next into the system (-1 = flat square).
    pub fn ps_set_sprite(&self, id: i32, sprite_id: i32) -> Result<()> {
        check(unsafe { opdk_scene_ps_set_sprite(self.id(), id, sprite_id) })?;
        Ok(())
    }
    /// Advance a system's simulation by dt seconds (gravity, drag, motion, ageing).
    pub fn ps_update(&self, id: i32, dt: f64) -> Result<()> {
        check(unsafe { opdk_scene_ps_update(self.id(), id, dt) })?;
        Ok(())
    }
    /// Frees all model textures; only with no model objects left. Register restores them.
    pub fn purge_model_textures(&self) -> Result<()> {
        check(unsafe { opdk_scene_purge_model_textures(self.id()) })?;
        Ok(())
    }
    /// Make the environment's picture again, a part each frame.
    pub fn refresh_environment(&self) -> Result<()> {
        check(unsafe { opdk_scene_refresh_environment(self.id()) })?;
        Ok(())
    }
    /// Capture a Texture's pixels as a particle sprite, so any drawn/loaded image can be used as a particle (main-thread; one-off at load).
    pub fn register_sprite_from_texture(&self, sprite_id: i32, tex: Picture) -> Result<()> {
        check(unsafe { opdk_scene_register_sprite_from_texture(self.id(), sprite_id, tex.id()) })?;
        Ok(())
    }
    pub fn register_texture(&self, id: i32, pixels_json: &str, w: i32, h: i32) -> Result<()> {
        let t2 = c_text(pixels_json)?;
        check(unsafe { opdk_scene_register_texture(self.id(), id, t2.as_ptr(), w, h) })?;
        Ok(())
    }
    /// Register a texture for the rasterizer from an existing Texture by reading its pixels back from the GPU (alpha is dropped — the rasterizer treats textures as opaque). One-off cost; call at load time, not per frame.
    pub fn register_texture_from_image(&self, id: i32, tex: Picture) -> Result<()> {
        check(unsafe { opdk_scene_register_texture_from_image(self.id(), id, tex.id()) })?;
        Ok(())
    }
    /// Register texture id as a recolour of the registered texture srcId: every texel takes the colour (r, g, b 0..255) scaled by how bright it is against the source's average, so the grain stays and the average becomes the colour.
    pub fn register_texture_tinted(&self, id: i32, src_id: i32, r: i32, g: i32, b: i32) -> Result<()> {
        check(unsafe { opdk_scene_register_texture_tinted(self.id(), id, src_id, r, g, b) })?;
        Ok(())
    }
    /// Reads the file of a material and its pictures again. False when the file is missing.
    pub fn reload_material(&self, material: Material) -> Result<bool> {
        Ok(check(unsafe { opdk_scene_reload_material(self.id(), material.id()) })? != 0)
    }
    /// Delete a pass and its inputs.
    pub fn remove_post_pass(&self, name: &str) -> Result<()> {
        let t1 = c_text(name)?;
        check(unsafe { opdk_scene_remove_post_pass(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Clear depth (raster) / reset accumulation (raytrace) as needed, then render every visible object with the active renderer. Does not touch the colour buffer's background (draw your sky/clear first) and does not Upload (call Upload after).
    pub fn render(&self) -> Result<()> {
        check(unsafe { opdk_scene_render(self.id()) })?;
        Ok(())
    }
    pub fn render_view(&self, tex_id: i32, cx: f64, cy: f64, cz: f64, yaw_deg: f64, pitch_deg: f64, fov_deg: f64, clr: i32, clg: i32, clb: i32, flip_x: i32) -> Result<()> {
        check(unsafe { opdk_scene_render_view(self.id(), tex_id, cx, cy, cz, yaw_deg, pitch_deg, fov_deg, clr, clg, clb, flip_x) })?;
        Ok(())
    }
    /// Render the scene from any camera into texture texId (reduced res per SetReflectionScale), for portals, mirrors and monitors.
    pub fn render_view_ex(&self, tex_id: i32, ex: f64, ey: f64, ez: f64, fx: f64, fy: f64, fz: f64, ux: f64, uy: f64, uz: f64, fov_deg: f64, mirrored: i32, cpx: f64, cpy: f64, cpz: f64, cnx: f64, cny: f64, cnz: f64, sx0: f64, sy0: f64, sx1: f64, sy1: f64, clr: i32, clg: i32, clb: i32) -> Result<()> {
        check(unsafe { opdk_scene_render_view_ex(self.id(), tex_id, ex, ey, ez, fx, fy, fz, ux, uy, uz, fov_deg, mirrored, cpx, cpy, cpz, cnx, cny, cnz, sx0, sy0, sx1, sy1, clr, clg, clb) })?;
        Ok(())
    }
    /// Render the scene's TRUE planar reflection about the plane through (px,py,pz) with normal (nx,ny,nz) into texture texId (reduced res per SetReflectionScale).
    pub fn render_view_reflect(&self, tex_id: i32, px: f64, py: f64, pz: f64, nx: f64, ny: f64, nz: f64, clr: i32, clg: i32, clb: i32) -> Result<()> {
        check(unsafe { opdk_scene_render_view_reflect(self.id(), tex_id, px, py, pz, nx, ny, nz, clr, clg, clb) })?;
        Ok(())
    }
    /// Global ambient light (linear, added to every lit face so nothing is pure black).
    pub fn set_ambient(&self, r: f64, g: f64, b: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_ambient(self.id(), r, g, b) })?;
        Ok(())
    }
    /// Less ambient light in corners, for materials: radius (world units), strength, quality, plain = also for lit objects without a material. none or false: off.
    pub fn set_ambient_occlusion(&self, options_json: &str) -> Result<()> {
        let t1 = c_text(options_json)?;
        check(unsafe { opdk_scene_set_ambient_occlusion(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Edge smoothing: false or "none", true or "fxaa", "msaa2", "msaa4", "taa". sharpness 0 to 1, for "taa". Returns the mode in use.
    pub fn set_antialias(&self, mode_json: &str, sharpness: f64) -> Result<String> {
        let t1 = c_text(mode_json)?;
        read(|b, n| unsafe { opdk_scene_set_antialias(self.id(), t1.as_ptr(), sharpness, b, n) })
    }
    /// No effect: models are always packed.
    pub fn set_bind_props(&self, enabled: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_bind_props(self.id(), enabled) })?;
        Ok(())
    }
    /// Clear to black and suspend the GPU sky until restored or replaced. Off by default.
    pub fn set_black_sky(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_black_sky(self.id(), on) })?;
        Ok(())
    }
    /// Look direction in degrees. Yaw turns about +Y; +pitch looks up (clamped ±89.9). Rebuilds the right/up/forward basis used by the rasterizer and Project.
    pub fn set_camera_angles(&self, yaw_deg: f64, pitch_deg: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_camera_angles(self.id(), yaw_deg, pitch_deg) })?;
        Ok(())
    }
    /// Far plane in world units, up to 100000. 0 = automatic.
    pub fn set_camera_far(&self, distance: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_camera_far(self.id(), distance) })?;
        Ok(())
    }
    /// Vertical field of view in degrees; updates the projection scale.
    pub fn set_camera_fov(&self, fov_deg: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_camera_fov(self.id(), fov_deg) })?;
        Ok(())
    }
    /// The layers the camera and the views show. All at first.
    pub fn set_camera_layers(&self, mask: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_camera_layers(self.id(), mask) })?;
        Ok(())
    }
    /// Near clip plane (camera-space z, at least 0.01: a nearer plane leaves the 24-bit depth buffer almost no precision a few units away).
    pub fn set_camera_near(&self, near_z: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_camera_near(self.id(), near_z) })?;
        Ok(())
    }
    /// Orthographic view, height in world units from the bottom to the top of the picture. 0 = perspective.
    pub fn set_camera_ortho(&self, height: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_camera_ortho(self.id(), height) })?;
        Ok(())
    }
    /// Eye position in world space.
    pub fn set_camera_position(&self, x: f64, y: f64, z: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_camera_position(self.id(), x, y, z) })?;
        Ok(())
    }
    /// Tilt the camera about its view axis, in degrees, clockwise when positive. SetCameraAngles keeps it.
    pub fn set_camera_roll(&self, deg: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_camera_roll(self.id(), deg) })?;
        Ok(())
    }
    pub fn set_color(&self, r: f32, g: f32, b: f32) -> Result<()> {
        check(unsafe { opdk_scene_set_color(self.id(), r, g, b) })?;
        Ok(())
    }
    /// Colour grade folded into the diorama post pass: exposure multiply + per-channel tint (day/night mood — dusk oranges, night blues). 1,1,1,1 = neutral. Needs SetDiorama on.
    pub fn set_color_grade(&self, exposure: f64, r: f64, g: f64, b: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_color_grade(self.id(), exposure, r, g, b) })?;
        Ok(())
    }
    /// Short sun shadows where things touch: length and thickness (world units), strength, quality, plain as in SetAmbientOcclusion. none or false: off.
    pub fn set_contact_shadows(&self, options_json: &str) -> Result<()> {
        let t1 = c_text(options_json)?;
        check(unsafe { opdk_scene_set_contact_shadows(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// diorama 'diorama' post grade (GPU rasterizer): a cheap screen-space tilt-shift (sharp middle band, blur to the top/bottom) + saturation/contrast/vignette + bloom.
    pub fn set_diorama(&self, on: i32, tilt: f64, sat: f64, vig: f64, bloom: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_diorama(self.id(), on, tilt, sat, vig, bloom) })?;
        Ok(())
    }
    /// Deprecated no-op (the old distance blur). Kept so older scripts don't break — use SetDiorama.
    pub fn set_distance_blur(&self, on: i32, near_z: f64, far_z: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_distance_blur(self.id(), on, near_z, far_z) })?;
        Ok(())
    }
    /// Specialize dry terrain without clip planes.
    pub fn set_dry_terrain(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_dry_terrain(self.id(), on) })?;
        Ok(())
    }
    /// Light materials from a picture of the surroundings, none = off.
    pub fn set_environment(&self, options_json: &str) -> Result<()> {
        let t1 = c_text(options_json)?;
        check(unsafe { opdk_scene_set_environment(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// A number: multiply the light before the tone curve, 0 to 1000, 1 = off. A table: follow the brightness of the picture; it changes the settings it names: auto, min, max, key, speed, bias.
    pub fn set_exposure(&self, value_json: &str) -> Result<()> {
        let t1 = c_text(value_json)?;
        check(unsafe { opdk_scene_set_exposure(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Distance fog: pixels fade to (r,g,b) (0-255) between camera depths start and end. on=false disables.
    pub fn set_fog(&self, on: i32, r: f64, g: f64, b: f64, start: f64, end: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_fog(self.id(), on, r, g, b, start, end) })?;
        Ok(())
    }
    /// Fog colour by view direction, slot 0..5; slot 0 w above 0 = on.
    pub fn set_fog_sky(&self, slot: i32, x: f64, y: f64, z: f64, w: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_fog_sky(self.id(), slot, x, y, z, w) })?;
        Ok(())
    }
    /// drop CPU pixels two frames after GPU upload at or above minPixels (0 disables). reload on renderer switch.
    pub fn set_gpu_only_pixels(&self, min_pixels: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_gpu_only_pixels(self.id(), min_pixels) })?;
        Ok(())
    }
    /// Measure the GPU time of each render pass, read some frames later without waiting. Off by default; needs a driver with timer queries.
    pub fn set_gpu_timers(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_gpu_timers(self.id(), on) })?;
        Ok(())
    }
    /// Reject empty and offscreen grass cards before shading. Off by default.
    pub fn set_grass_bounds(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_grass_bounds(self.id(), on) })?;
        Ok(())
    }
    /// Skip empty first-layer grass cells using the bound terrain splat. Pass none to disable.
    pub fn set_grass_cells(&self, layers: Splatmap) -> Result<()> {
        check(unsafe { opdk_scene_set_grass_cells(self.id(), layers.id()) })?;
        Ok(())
    }
    /// Share ambient and rim lighting across each rooted grass card.
    pub fn set_grass_light(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_grass_light(self.id(), on) })?;
        Ok(())
    }
    /// Trim transparent margins on rooted grass. Enable before uploading the atlas.
    pub fn set_grass_trim(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_grass_trim(self.id(), on) })?;
        Ok(())
    }
    /// Set the cast-shadow light for ground-flat sprites (billboard mode 3): the horizontal direction the silhouette stretches in (dx,dz) and a length scale (≈ 1/tan(sun elevation)).
    pub fn set_ground_sprite_light(&self, dx: f64, dz: f64, len_scale: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_ground_sprite_light(self.id(), dx, dz, len_scale) })?;
        Ok(())
    }
    /// scale receiver offsets by texel size and blend grass with terrain, both off by default.
    pub fn set_ground_style(&self, ground_shadows: i32, blend_grass: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_ground_style(self.id(), ground_shadows, blend_grass) })?;
        Ok(())
    }
    /// Fog that thins with height, on top of SetFog. Keys not named keep their value; none or false: off.
    pub fn set_height_fog(&self, values_json: &str) -> Result<()> {
        let t1 = c_text(values_json)?;
        check(unsafe { opdk_scene_set_height_fog(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// opt in to worker reloads, one outdoor retry per cover and sprite preloading.
    pub fn set_image_streaming(&self, stream: i32, retry: i32, warm: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_image_streaming(self.id(), stream, retry, warm) })?;
        Ok(())
    }
    /// No effect: models are always packed.
    pub fn set_indexed_props(&self, enabled: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_indexed_props(self.id(), enabled) })?;
        Ok(())
    }
    /// Batch matching opaque bind poses in the extended world pass. Opt in before the first render.
    pub fn set_instance_props(&self, enabled: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_instance_props(self.id(), enabled) })?;
        Ok(())
    }
    /// Limits of the lamp shadows: tiles (0 = none, a spot takes one, a point lamp six), size of the atlas, perFrame, softness, lightSize, contact. none: by the 3D quality.
    pub fn set_lamp_shadows(&self, value_json: &str) -> Result<()> {
        let t1 = c_text(value_json)?;
        check(unsafe { opdk_scene_set_lamp_shadows(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// update one light by zero-based insertion index since the last clear.
    pub fn set_light_color(&self, index: i32, r: f64, g: f64, b: f64, intensity: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_light_color(self.id(), index, r, g, b, intensity) })?;
        Ok(())
    }
    /// Per-cell ranged point lights for terrain, EXT world program and grass tile. Off by default. Exact up to 8 lights per 8-unit cell.
    pub fn set_light_grid(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_light_grid(self.id(), on) })?;
        Ok(())
    }
    /// Enable/disable the rasterizer's forward lighting (off by default; the raytracer has its own lighting). When on, faces are lit by the ambient + sun + point lights.
    pub fn set_lighting(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_lighting(self.id(), on) })?;
        Ok(())
    }
    /// Light in linear light instead of display values. Light and glow numbers then count as linear. Off by default.
    pub fn set_linear_light(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_linear_light(self.id(), on) })?;
        Ok(())
    }
    /// Fit and reuse the grid for bounded light sets. Off by default.
    pub fn set_local_light_cells(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_local_light_cells(self.id(), on) })?;
        Ok(())
    }
    /// Count files whose path contains pathPart under their own keys in the memory reports. none removes the group.
    pub fn set_memory_group(&self, name: &str, path_part: &str) -> Result<()> {
        let t1 = c_text(name)?;
        let t2 = c_text(path_part)?;
        check(unsafe { opdk_scene_set_memory_group(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    /// opt in to file pixel release, fitted model arrays, upload trimming and map cache cleanup.
    pub fn set_memory_options(&self, pixels: i32, models: i32, uploads: i32, maps: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_memory_options(self.id(), pixels, models, uploads, maps) })?;
        Ok(())
    }
    /// Join consecutive see-through quads with matching render state. On by default, same picture.
    pub fn set_merge_quads(&self, enabled: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_merge_quads(self.id(), enabled) })?;
        Ok(())
    }
    /// Choose the renderer: "raster" (default) or "raytrace"/"rt" (path tracer). Switching drops any cached/accumulated state.
    pub fn set_mode(&self, mode: &str) -> Result<()> {
        let t1 = c_text(mode)?;
        check(unsafe { opdk_scene_set_mode(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Blur along the motion of camera and objects: amount = share of the way in 1/60 s, length = longest blur as a share of the picture's height, quality. none or false: off.
    pub fn set_motion_blur(&self, options_json: &str) -> Result<()> {
        let t1 = c_text(options_json)?;
        check(unsafe { opdk_scene_set_motion_blur(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    pub fn set_opacity(&self, o: f32) -> Result<()> {
        check(unsafe { opdk_scene_set_opacity(self.id(), o) })?;
        Ok(())
    }
    /// park reloadable outdoor images while their layers are hidden, restoring under cover.
    pub fn set_outdoor_images(&self, visible: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_outdoor_images(self.id(), visible) })?;
        Ok(())
    }
    /// Toon OUTLINE for the rendered scene: silhouette ink of the given colour and pixel thickness with an anti-aliased rim. GPU scenes run it as a post shader; CPU scenes fall back to ApplyOutline after the raster. 0 thickness = off.
    pub fn set_outline(&self, r: i32, g: i32, b: i32, thickness_px: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_outline(self.id(), r, g, b, thickness_px) })?;
        Ok(())
    }
    /// Bind a registered texture to one post sampler, negative to detach.
    pub fn set_pass_texture(&self, pass: &str, name: &str, texture: i32) -> Result<()> {
        let t1 = c_text(pass)?;
        let t2 = c_text(name)?;
        check(unsafe { opdk_scene_set_pass_texture(self.id(), t1.as_ptr(), t2.as_ptr(), texture) })?;
        Ok(())
    }
    /// Set a named float or vector on one post pass.
    pub fn set_pass_uniform(&self, pass: &str, name: &str, x: f64, y: f64, z: f64, w: f64) -> Result<()> {
        let t1 = c_text(pass)?;
        let t2 = c_text(name)?;
        check(unsafe { opdk_scene_set_pass_uniform(self.id(), t1.as_ptr(), t2.as_ptr(), x, y, z, w) })?;
        Ok(())
    }
    /// The same from a table: source, phase, blend, scale, output (a target), inputs {sampler = target}, space ("display" or "linear"), uniforms {name = number or table}.
    pub fn set_post_pass(&self, name: &str, options_json: &str) -> Result<()> {
        let t1 = c_text(name)?;
        let t2 = c_text(options_json)?;
        check(unsafe { opdk_scene_set_post_pass(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    /// Add or replace a named full-screen shader at the opaque or final scene boundary.
    pub fn set_post_pass_5(&self, name: &str, source: &str, scale: f64, blend: &str, phase: &str) -> Result<()> {
        let t1 = c_text(name)?;
        let t2 = c_text(source)?;
        let t4 = c_text(blend)?;
        let t5 = c_text(phase)?;
        check(unsafe { opdk_scene_set_post_pass_5(self.id(), t1.as_ptr(), t2.as_ptr(), scale, t4.as_ptr(), t5.as_ptr()) })?;
        Ok(())
    }
    /// Attach a CUSTOM full-screen post-process fragment shader (GPU rasterizer).
    pub fn set_post_shader(&self, frag_src: &str) -> Result<()> {
        let t1 = c_text(frag_src)?;
        check(unsafe { opdk_scene_set_post_shader(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Set uUser\[slot\] (slot 0..3) for the custom post shader.
    pub fn set_post_uniform(&self, slot: i32, x: f64, y: f64, z: f64, w: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_post_uniform(self.id(), slot, x, y, z, w) })?;
        Ok(())
    }
    /// Debug GPU timing: glFinish after each Render pass, durations for GetProfile. Off by default.
    pub fn set_profile(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_profile(self.id(), on) })?;
        Ok(())
    }
    /// true (default): SetProfile waits for the GPU per pass; false: CPU submit time only.
    pub fn set_profile_sync(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_profile_sync(self.id(), on) })?;
        Ok(())
    }
    /// Reuse static model bounds for view and shadow culling. On by default, same picture.
    pub fn set_prop_bounds(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_prop_bounds(self.id(), on) })?;
        Ok(())
    }
    /// Rays for one part of the light: "occlusion", "shadow", "lampShadow", "reflection" or "bounce". Options: quality, budgetMs and those of the effect. none or false: off. Without compute shaders nothing changes.
    pub fn set_ray_effect(&self, effect: &str, options_json: &str) -> Result<()> {
        let t1 = c_text(effect)?;
        let t2 = c_text(options_json)?;
        check(unsafe { opdk_scene_set_ray_effect(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    /// One path tracer setting.
    pub fn set_raytrace_setting(&self, name: &str, value_json: &str) -> Result<()> {
        let t1 = c_text(name)?;
        let t2 = c_text(value_json)?;
        check(unsafe { opdk_scene_set_raytrace_setting(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    /// Route Int32,System re-renders through the GPU off-screen pass instead of the CPU rasterizer (much faster; each texId gets its own FBO). Off by default — existing stages keep the proven CPU path; the OWM3d water opts in.
    pub fn set_reflection_gpu(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_reflection_gpu(self.id(), on) })?;
        Ok(())
    }
    /// Resolution of reflection/portal re-renders relative to the main view: 0=full, 1=half (default, ¼ the work), 2=quarter (1/16). Higher = faster, blockier reflections.
    pub fn set_reflection_scale(&self, shift: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_reflection_scale(self.id(), shift) })?;
        Ok(())
    }
    /// Bound a GPU mirror to a normalized top-left rectangle. Full screen disables it.
    pub fn set_reflection_window(&self, left: f64, top: f64, right: f64, bottom: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_reflection_window(self.id(), left, top, right, bottom) })?;
        Ok(())
    }
    /// Cull objects whose bounds lie entirely beyond this distance from the camera (0 = unlimited). Lowers the drawn geometry for big worlds.
    pub fn set_render_distance(&self, d: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_render_distance(self.id(), d) })?;
        Ok(())
    }
    /// Render the 3D view at scale (0.25 to 1) of its usual pixel size (the size the scene was made with, times the game's render scale) and present it at the same logical size, upscaled: fewer pixels to fill on a weak GPU.
    pub fn set_render_scale(&self, scale: f64, filter: &str, sharpness: f64) -> Result<()> {
        let t2 = c_text(filter)?;
        check(unsafe { opdk_scene_set_render_scale(self.id(), scale, t2.as_ptr(), sharpness) })?;
        Ok(())
    }
    /// opt in per scene to capture, pose sharing, geometry release, texture sizing and aggressive compaction.
    pub fn set_residency_options(&self, details: i32, share: i32, release: i32, fit: i32, compact: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_residency_options(self.id(), details, share, release, fit, compact) })?;
        Ok(())
    }
    /// Specialize dry untagged geometry. Tagged objects use the full program. Off by default.
    pub fn set_room_shader(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_room_shader(self.id(), on) })?;
        Ok(())
    }
    /// Use early depth testing for fully opaque room passes. Off by default.
    pub fn set_room_solids(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_room_solids(self.id(), on) })?;
        Ok(())
    }
    pub fn set_scale(&self, sx: f32, sy: f32) -> Result<()> {
        check(unsafe { opdk_scene_set_scale(self.id(), sx, sy) })?;
        Ok(())
    }
    /// Materials reflect what is in the picture, elsewhere the probes and the environment stay: length and thickness (world units), roughness from which on nothing is reflected, strength, quality. Auto is off below "high". none or false: off.
    pub fn set_screen_reflections(&self, options_json: &str) -> Result<()> {
        let t1 = c_text(options_json)?;
        check(unsafe { opdk_scene_set_screen_reflections(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Half-extent (world units) of the sun shadow map's box around the focus. Smaller = sharper shadows over a tighter area (e.g. small iso maps want ~18); default 60.
    pub fn set_shadow_area(&self, half: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_shadow_area(self.id(), half) })?;
        Ok(())
    }
    /// Sun shadows of the GPU rasterizer in 1 to 4 maps, near ones sharper.
    pub fn set_shadow_cascades(&self, value_json: &str) -> Result<()> {
        let t1 = c_text(value_json)?;
        check(unsafe { opdk_scene_set_shadow_cascades(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// soft: radius in shadow texels (0 = four-tap); fade: fading share of the half extent (0 = hard). Either above 0 uses the EXT world program.
    pub fn set_shadow_filter(&self, soft: f64, fade: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_shadow_filter(self.id(), soft, fade) })?;
        Ok(())
    }
    /// Centre the sun shadow map on this world point (normally the player) each frame, so the limited-coverage depth map always covers the action.
    pub fn set_shadow_focus(&self, x: f64, y: f64, z: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_shadow_focus(self.id(), x, y, z) })?;
        Ok(())
    }
    /// Enable sun shadow MAPPING on the GPU rasterizer: a depth pass from the sun (terrain + objects + the sun-facing character silhouettes) sampled in a SEPARATE lit-shader VARIANT.
    pub fn set_shadows(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_shadows(self.id(), on) })?;
        Ok(())
    }
    /// Sky/ambient gradient (linear 0-1 rgb) from horizon-up t** to horizon-down b**, scaled by strength. Lights the path tracer when rays escape; set strength 0 for a black studio.
    pub fn set_sky(&self, tr: f64, tg: f64, tb: f64, br: f64, bg: f64, bb: f64, strength: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_sky(self.id(), tr, tg, tb, br, bg, bb, strength) })?;
        Ok(())
    }
    /// Horizon and zenith colours, 0..1, for surface shaders (uSkyHor, uSkyZen).
    pub fn set_sky_colors(&self, hr: f64, hg: f64, hb: f64, zr: f64, zg: f64, zb: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_sky_colors(self.id(), hr, hg, hb, zr, zg, zb) })?;
        Ok(())
    }
    /// Attach a full-screen SKY fragment shader, drawn into the canvas before the 3D pass (same source rules as System: full GLSL ES 3.00 source, or a main() body that uses the prelude's uRes/uTime/uUser\[8\] — no uTex; the sky has no input image).
    pub fn set_sky_shader(&self, frag_src: &str) -> Result<()> {
        let t1 = c_text(frag_src)?;
        check(unsafe { opdk_scene_set_sky_shader(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// With options: space = "display" (default) or "linear", what the shader gives; opaque = true when it always writes alpha 1.
    pub fn set_sky_shader_options(&self, frag_src: &str, options_json: &str) -> Result<()> {
        let t1 = c_text(frag_src)?;
        let t2 = c_text(options_json)?;
        check(unsafe { opdk_scene_set_sky_shader_options(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    /// Set uUser\[slot\] (slot 0..7) for the sky shader.
    pub fn set_sky_uniform(&self, slot: i32, x: f64, y: f64, z: f64, w: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_sky_uniform(self.id(), slot, x, y, z, w) })?;
        Ok(())
    }
    /// Sprite filter: "nearest" (default), "linear", "mipmap" (keeps cut-out cover), "aniso".
    pub fn set_sprite_filter(&self, id: i32, mode: &str) -> Result<()> {
        let t2 = c_text(mode)?;
        check(unsafe { opdk_scene_set_sprite_filter(self.id(), id, t2.as_ptr()) })?;
        Ok(())
    }
    /// Sprites nearer than dist dissolve; 0 (default) = off. Above 0 uses the EXT world program.
    pub fn set_sprite_near_fade(&self, dist: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_sprite_near_fade(self.id(), dist) })?;
        Ok(())
    }
    /// bind a foliage normal texture to a sprite, negative or unset disables it.
    pub fn set_sprite_normal_map(&self, id: i32, normal_id: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_sprite_normal_map(self.id(), id, normal_id) })?;
        Ok(())
    }
    /// Register a particle sprite from a Lua array of ARGB ints (1-based, length w*h).
    pub fn set_sprite_rgba(&self, sprite_id: i32, px_json: &str, w: i32, h: i32) -> Result<()> {
        let t2 = c_text(px_json)?;
        check(unsafe { opdk_scene_set_sprite_rgba(self.id(), sprite_id, t2.as_ptr(), w, h) })?;
        Ok(())
    }
    /// Replace a lighting function body or the globals for one shader target, empty to reset. shadow false: a Bend hook leaves the shadows where they are.
    pub fn set_style_hook(&self, target: &str, hook: &str, body: &str, shadow: i32) -> Result<()> {
        let t1 = c_text(target)?;
        let t2 = c_text(hook)?;
        let t3 = c_text(body)?;
        check(unsafe { opdk_scene_set_style_hook(self.id(), t1.as_ptr(), t2.as_ptr(), t3.as_ptr(), shadow) })?;
        Ok(())
    }
    /// Bind a registered texture to a lighting sampler, negative to detach.
    pub fn set_style_texture(&self, name: &str, texture: i32) -> Result<()> {
        let t1 = c_text(name)?;
        check(unsafe { opdk_scene_set_style_texture(self.id(), t1.as_ptr(), texture) })?;
        Ok(())
    }
    /// Set a named float or vector shared by the scene's lighting hooks.
    pub fn set_style_uniform(&self, name: &str, x: f64, y: f64, z: f64, w: f64) -> Result<()> {
        let t1 = c_text(name)?;
        check(unsafe { opdk_scene_set_style_uniform(self.id(), t1.as_ptr(), x, y, z, w) })?;
        Ok(())
    }
    /// Directional "sun": (dx,dy,dz) is the direction TO the sun (auto-normalised), colour (r,g,b) × brightness. Cheap — one dot product per face, gated by each face's sky exposure. Animate it for a day/night cycle. Set colour to 0 to disable.
    pub fn set_sun(&self, dx: f64, dy: f64, dz: f64, r: f64, g: f64, b: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_sun(self.id(), dx, dy, dz, r, g, b) })?;
        Ok(())
    }
    /// What bakes hold of the sun: "mixed" (bounced light, default), "baked" (all of it) or "live" (nothing). degrees: its size, softness of baked shadows.
    pub fn set_sun_mode(&self, mode: &str, degrees: f64) -> Result<()> {
        let t1 = c_text(mode)?;
        check(unsafe { opdk_scene_set_sun_mode(self.id(), t1.as_ptr(), degrees) })?;
        Ok(())
    }
    /// Check world-space quad groups before submitting two-texture surfaces. On by default, same picture.
    pub fn set_surface_bounds(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_surface_bounds(self.id(), on) })?;
        Ok(())
    }
    /// Set uUser\[slot\] (slot 0..3) shared by every custom surface shader.
    pub fn set_surface_uniform(&self, slot: i32, x: f64, y: f64, z: f64, w: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_surface_uniform(self.id(), slot, x, y, z, w) })?;
        Ok(())
    }
    /// Changes the given values of a terrain, the others stay.
    pub fn set_terrain(&self, id: i32, values_json: &str) -> Result<()> {
        let t2 = c_text(values_json)?;
        check(unsafe { opdk_scene_set_terrain(self.id(), id, t2.as_ptr()) })?;
        Ok(())
    }
    /// upload four corners and one normal per terrain cell. off by default.
    pub fn set_terrain_cells(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_terrain_cells(self.id(), on) })?;
        Ok(())
    }
    /// Terrain program setting, shared by all terrain objects; shares 0..1.
    pub fn set_terrain_param(&self, name: &str, x: f64, y: f64, z: f64, w: f64) -> Result<()> {
        let t1 = c_text(name)?;
        check(unsafe { opdk_scene_set_terrain_param(self.id(), t1.as_ptr(), x, y, z, w) })?;
        Ok(())
    }
    /// Small opaque textures of one size and filter share an array, for fewer draw calls with merged objects and copies. Off by default.
    pub fn set_texture_arrays(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_texture_arrays(self.id(), on) })?;
        Ok(())
    }
    /// Use compressed copies of picture files from this folder, relative to the stage. none turns it off.
    pub fn set_texture_cache(&self, folder: &str) -> Result<()> {
        let t1 = c_text(folder)?;
        check(unsafe { opdk_scene_set_texture_cache(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// GPU filter: "nearest" (default), "linear", "mipmap" (after registering), "aniso" (8x), "anisoN". Photo textures (wood/plaster/brick) want mipmap; pixel-art stays nearest.
    pub fn set_texture_filter(&self, id: i32, mode: &str) -> Result<()> {
        let t2 = c_text(mode)?;
        check(unsafe { opdk_scene_set_texture_filter(self.id(), id, t2.as_ptr()) })?;
        Ok(())
    }
    /// Limit for the textures of this scene on the card: megabytes (32 to 16384), "auto" by the 3D quality level, none for none.
    pub fn set_texture_memory(&self, mb_json: &str) -> Result<()> {
        let t1 = c_text(mb_json)?;
        check(unsafe { opdk_scene_set_texture_memory(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Give texture id a normal map: normalId is another registered texture holding a tangent-space normal map in the DirectX convention (green points down the image, like the texture rows).
    pub fn set_texture_normal_map(&self, id: i32, normal_id: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_texture_normal_map(self.id(), id, normal_id) })?;
        Ok(())
    }
    /// Number of CPU threads the rasterizer uses (screen split into this many horizontal row bands), at most the processor count. 1 = single-threaded.
    pub fn set_threads(&self, n: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_threads(self.id(), n) })?;
        Ok(())
    }
    /// Shader clock in seconds — drives the screen-tex ripple and the custom post pass (uTime). Feed your stage clock once per frame.
    pub fn set_time(&self, t: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_time(self.id(), t) })?;
        Ok(())
    }
    /// Set the tone curve and keep the other settings: "none" (default), "neutral", "aces", "agx" or "custom".
    pub fn set_tone_map(&self, curve: &str) -> Result<()> {
        let t1 = c_text(curve)?;
        check(unsafe { opdk_scene_set_tone_map(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Change the settings the table names: curve, source, bloom, bloomAmount, table, tableSize, tableAmount, hdr, alpha.
    pub fn set_tone_map_options(&self, options_json: &str) -> Result<()> {
        let t1 = c_text(options_json)?;
        check(unsafe { opdk_scene_set_tone_map_options(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Set uToneUser\[slot\] (0..3) of a custom curve.
    pub fn set_tone_uniform(&self, slot: i32, x: f64, y: f64, z: f64, w: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_tone_uniform(self.id(), slot, x, y, z, w) })?;
        Ok(())
    }
    /// Transforms of many objects: 12 floats each, little-endian, the first three rows of the matrix. ids: list of objects, or the first of objects made one after another.
    pub fn set_transforms(&self, ids_json: &str, bytes: &[u8]) -> Result<()> {
        let t1 = c_text(ids_json)?;
        check(unsafe { opdk_scene_set_transforms(self.id(), t1.as_ptr(), bytes.as_ptr(), bytes.len() as i32) })?;
        Ok(())
    }
    /// opt in to reusable worker buffers and view-limited sprite warming.
    pub fn set_travel_streaming(&self, reuse: i32, local_sprites: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_travel_streaming(self.id(), reuse, local_sprites) })?;
        Ok(())
    }
    /// opt in to view-based uploads, rgba8 reuse and a shared packed image limit in mib (zero disables).
    pub fn set_upload_options(&self, defer: i32, reuse: i32, packed_mi_b: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_upload_options(self.id(), defer, reuse, packed_mi_b) })?;
        Ok(())
    }
    /// opt in to trimming existing packed images and packing only reloadable sources.
    pub fn set_upload_options_bound_packed_images(&self, defer: i32, reuse: i32, packed_mi_b: i32, bound_packed_images: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_upload_options_bound_packed_images(self.id(), defer, reuse, packed_mi_b, bound_packed_images) })?;
        Ok(())
    }
    /// opt into shared xz gusts (sprite lag in seconds), held flutter, and four-card clusters.
    pub fn set_vegetation_style(&self, gusts: i32, held_flutter: i32, wind_x: f64, wind_z: f64, clusters: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_vegetation_style(self.id(), gusts, held_flutter, wind_x, wind_z, clusters) })?;
        Ok(())
    }
    /// Fog lit by the sun and the lamps, in place of SetHeightFog. Keys not named keep their value; none or false: off.
    pub fn set_volumetric_fog(&self, values_json: &str) -> Result<()> {
        let t1 = c_text(values_json)?;
        check(unsafe { opdk_scene_set_volumetric_fog(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Global surface wetness 0..1 (rain look): darkens lit diffuse and adds a sun specular sheen. 0 = dry (default, costs nothing).
    pub fn set_wetness(&self, w: f64) -> Result<()> {
        check(unsafe { opdk_scene_set_wetness(self.id(), w) })?;
        Ok(())
    }
    /// Split the world pass into microsecond counters during profiling. Off by default.
    pub fn set_world_timings(&self, enabled: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_world_timings(self.id(), enabled) })?;
        Ok(())
    }
    /// Test silhouettes before grass cards write depth.
    pub fn set_xray_before_grass(&self, enabled: i32) -> Result<()> {
        check(unsafe { opdk_scene_set_xray_before_grass(self.id(), enabled) })?;
        Ok(())
    }
    /// Copy this scene's CURRENT CPU-rendered colour buffer into an independent, standalone texture registered in the global shared-texture store under key, so another stage can draw it later (e.g.
    pub fn share_canvas_as(&self, key: &str) -> Result<()> {
        let t1 = c_text(key)?;
        check(unsafe { opdk_scene_share_canvas_as(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// True when the GPU renderer will draw the attached sky shader this frame — the stage can skip its 2D gradient fill then.
    pub fn sky_shader_active(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_scene_sky_shader_active(self.id()) })? != 0)
    }
    /// Resume outdoor layers under a loading cover, streaming visible files before TravelImagesReady.
    pub fn stream_outdoor_images(&self) -> Result<()> {
        check(unsafe { opdk_scene_stream_outdoor_images(self.id()) })?;
        Ok(())
    }
    /// Height of a terrain at a place of the world, none beside it.
    pub fn terrain_height(&self, id: i32, x: f64, z: f64) -> Result<Option<f64>> {
        let mut o4 = 0 as f64;
        Ok(if check(unsafe { opdk_scene_terrain_height(self.id(), id, x, z, &mut o4) })? != 0 { Some(o4) } else { None })
    }
    /// pending image work at a covered transition.
    pub fn travel_images_ready(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_scene_travel_images_ready(self.id()) })? != 0)
    }
    /// Shrinks emptied arrays, then collects above minSlackMb of slack. MB freed; call under a cover.
    pub fn trim_memory(&self, min_slack_mb: f64) -> Result<f64> {
        let mut o2 = 0 as f64;
        check(unsafe { opdk_scene_trim_memory(self.id(), min_slack_mb, &mut o2) })?;
        Ok(o2)
    }
    /// Compacting TrimMemory, no threshold: seconds on a paged-out heap, map unload only. MB freed.
    pub fn trim_memory_compacting(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_scene_trim_memory_compacting(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Forget a registered particle/billboard sprite (CPU pixels + GPU upload).
    pub fn unregister_sprite(&self, id: i32) -> Result<()> {
        check(unsafe { opdk_scene_unregister_sprite(self.id(), id) })?;
        Ok(())
    }
    /// Forget a registered texture: frees the CPU pixel copy, its filter and normal map, the GPU upload and any reflection RTT target bound to this id. Sampling it afterwards draws nothing until it is re-registered.
    pub fn unregister_texture(&self, id: i32) -> Result<()> {
        check(unsafe { opdk_scene_unregister_texture(self.id(), id) })?;
        Ok(())
    }
    /// Moves every emitter on by dt seconds.
    pub fn update_emitters(&self, dt: f64) -> Result<()> {
        check(unsafe { opdk_scene_update_emitters(self.id(), dt) })?;
        Ok(())
    }
    pub fn upload(&self) -> Result<()> {
        check(unsafe { opdk_scene_upload(self.id()) })?;
        Ok(())
    }
    /// Start building the scene's shaders; returns the number still pending. Call until 0.
    pub fn warm(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_scene_warm(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Load a list ahead: {model = path, options = {}}, {texture = id}, {mesh = mesh}, {object = id} or {bake = bake} each. Returns the number of open items. Call WarmProgress every frame until it returns 1.
    pub fn warm_items(&self, items_json: &str) -> Result<i32> {
        let t1 = c_text(items_json)?;
        let mut o2 = 0 as i32;
        check(unsafe { opdk_scene_warm_items(self.id(), t1.as_ptr(), &mut o2) })?;
        Ok(o2)
    }
    /// Done share of the last Warm, 0..1. Also moves the work on: call every frame.
    pub fn warm_progress(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_scene_warm_progress(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Compile the requested room and surface programs during a loading cover.
    pub fn warm_room_programs(&self, world: i32, window: &str, shaft: &str, marker: &str) -> Result<()> {
        let t2 = c_text(window)?;
        let t3 = c_text(shaft)?;
        let t4 = c_text(marker)?;
        check(unsafe { opdk_scene_warm_room_programs(self.id(), world, t2.as_ptr(), t3.as_ptr(), t4.as_ptr()) })?;
        Ok(())
    }
    /// prepare filtered sprite levels under cover before packing cold pixels.
    pub fn warm_scene_sprites(&self) -> Result<()> {
        check(unsafe { opdk_scene_warm_scene_sprites(self.id()) })?;
        Ok(())
    }
    /// Compile a surface shader during loading before its first visible draw.
    pub fn warm_surface(&self, id: i32) -> Result<()> {
        check(unsafe { opdk_scene_warm_surface(self.id(), id) })?;
        Ok(())
    }
    /// Project a world point to scene-buffer pixel coords. Returns (x, y, depth); depth is camera-space z — \<= 0 means behind the camera / off-screen (ignore x,y then). Lets Lua place 2D overlays (HP bars, markers, a sun sprite) over the 3D view.
    pub fn world_to_screen(&self, wx: f64, wy: f64, wz: f64) -> Result<[f64; 3]> {
        let mut o4 = [0 as f64; 3];
        check(unsafe { opdk_scene_world_to_screen(self.id(), wx, wy, wz, o4.as_mut_ptr()) })?;
        Ok(o4)
    }
}

impl Shape {
    pub fn get_disposed(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_shape_get_disposed(self.id()) })? != 0)
    }
    /// What the shader compiler said, "" = nothing yet or no error.
    pub fn get_error(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_shape_get_error(self.id(), b, n) })
    }
}

impl Slider {
    pub fn get_maximum(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_slider_get_maximum(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_minimum(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_slider_get_minimum(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// 0: any value; the keys then move a twentieth of the way.
    pub fn get_step(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_slider_get_step(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Written behind the number, such as " %".
    pub fn get_unit(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_slider_get_unit(self.id(), b, n) })
    }
    pub fn get_value(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_slider_get_value(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn set_maximum(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_slider_set_maximum(self.id(), value) })?;
        Ok(())
    }
    pub fn set_minimum(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_slider_set_minimum(self.id(), value) })?;
        Ok(())
    }
    /// 0: any value; the keys then move a twentieth of the way.
    pub fn set_step(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_slider_set_step(self.id(), value) })?;
        Ok(())
    }
    /// Written behind the number, such as " %".
    pub fn set_unit(&self, value: &str) -> Result<()> {
        let t1 = c_text(value)?;
        check(unsafe { opdk_slider_set_unit(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    pub fn set_value(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_slider_set_value(self.id(), value) })?;
        Ok(())
    }
}

impl Sound {
    pub fn get_duration_ms(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_sound_get_duration_ms(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_is_playing(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_sound_get_is_playing(self.id()) })? != 0)
    }
    pub fn get_loaded(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_sound_get_loaded(self.id()) })? != 0)
    }
    pub fn get_loop(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_sound_get_loop(self.id()) })? != 0)
    }
    pub fn get_pan(&self) -> Result<f32> {
        let mut o1 = 0 as f32;
        check(unsafe { opdk_sound_get_pan(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_path(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_sound_get_path(self.id(), b, n) })
    }
    pub fn get_speed(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_sound_get_speed(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Returns the current playback position in milliseconds.
    pub fn get_timestamp_ms(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_sound_get_timestamp_ms(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_volume_percent(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_sound_get_volume_percent(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn is_finished(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_sound_is_finished(self.id()) })? != 0)
    }
    pub fn pause(&self) -> Result<()> {
        check(unsafe { opdk_sound_pause(self.id()) })?;
        Ok(())
    }
    pub fn play(&self) -> Result<()> {
        check(unsafe { opdk_sound_play(self.id()) })?;
        Ok(())
    }
    pub fn reset(&self) -> Result<()> {
        check(unsafe { opdk_sound_reset(self.id()) })?;
        Ok(())
    }
    pub fn resume(&self) -> Result<()> {
        check(unsafe { opdk_sound_resume(self.id()) })?;
        Ok(())
    }
    pub fn set_loop(&self, r#loop: i32) -> Result<()> {
        check(unsafe { opdk_sound_set_loop(self.id(), r#loop) })?;
        Ok(())
    }
    pub fn set_pan(&self, panning: f32) -> Result<()> {
        check(unsafe { opdk_sound_set_pan(self.id(), panning) })?;
        Ok(())
    }
    /// Sets the playback speed multiplier (1.0 = normal).
    pub fn set_speed(&self, speed: f64) -> Result<()> {
        check(unsafe { opdk_sound_set_speed(self.id(), speed) })?;
        Ok(())
    }
    pub fn set_timestamp(&self, ms: f64) -> Result<()> {
        check(unsafe { opdk_sound_set_timestamp(self.id(), ms) })?;
        Ok(())
    }
    pub fn set_timestamp_ms(&self, ms: f64) -> Result<()> {
        check(unsafe { opdk_sound_set_timestamp_ms(self.id(), ms) })?;
        Ok(())
    }
    pub fn set_volume(&self, vol: f64) -> Result<()> {
        check(unsafe { opdk_sound_set_volume(self.id(), vol) })?;
        Ok(())
    }
    pub fn set_volume_percent(&self, vol: f64) -> Result<()> {
        check(unsafe { opdk_sound_set_volume_percent(self.id(), vol) })?;
        Ok(())
    }
    pub fn start(&self) -> Result<()> {
        check(unsafe { opdk_sound_start(self.id()) })?;
        Ok(())
    }
    pub fn stop(&self) -> Result<()> {
        check(unsafe { opdk_sound_stop(self.id()) })?;
        Ok(())
    }
}

impl SphereCollider {
    pub fn get_r(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_sphere_collider_get_r(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn set_r(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_sphere_collider_set_r(self.id(), value) })?;
        Ok(())
    }
    pub fn set_radius(&self, r: f64) -> Result<()> {
        check(unsafe { opdk_sphere_collider_set_radius(self.id(), r) })?;
        Ok(())
    }
}

impl Splatmap {
    pub fn at(&self, ix: i32, iz: i32) -> Result<i32> {
        let mut o3 = 0 as i32;
        check(unsafe { opdk_splatmap_at(self.id(), ix, iz, &mut o3) })?;
        Ok(o3)
    }
    pub fn h(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_splatmap_h(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Register the weights as an ARGB SPRITE (linear-filtered) so the GPU terrain shader can blend layers per pixel. R,G,B,A = layer 1..4 weight bytes.
    pub fn register_sprite(&self, scene: Scene, sprite_id: i32) -> Result<()> {
        check(unsafe { opdk_splatmap_register_sprite(self.id(), scene.id(), sprite_id) })?;
        Ok(())
    }
    /// Deterministically drop the buffers (map unload). At returns 1 afterwards.
    pub fn release(&self) -> Result<()> {
        check(unsafe { opdk_splatmap_release(self.id()) })?;
        Ok(())
    }
    pub fn w(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_splatmap_w(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Bilinear layer weight (0..1, normalized against the texel's channel sum) at fractional texel coords. layer 1..4.
    pub fn weight(&self, layer: i32, fx: f64, fz: f64) -> Result<f64> {
        let mut o4 = 0 as f64;
        check(unsafe { opdk_splatmap_weight(self.id(), layer, fx, fz, &mut o4) })?;
        Ok(o4)
    }
}

impl Target {
    pub fn get_name(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_target_get_name(self.id(), b, n) })
    }
    /// Texture id for objects, surface shaders and SetPassTexture.
    pub fn get_texture(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_target_get_texture(self.id(), &mut o1) })?;
        Ok(o1)
    }
}

impl Textbox {
    /// Shown while it is empty.
    pub fn get_hint(&self) -> Result<String> {
        read(|b, n| unsafe { opdk_textbox_get_hint(self.id(), b, n) })
    }
    /// Most letters.
    pub fn get_max_length(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_textbox_get_max_length(self.id(), &mut o1) })?;
        Ok(o1)
    }
    /// Shows dots.
    pub fn get_secret(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_textbox_get_secret(self.id()) })? != 0)
    }
    /// The keyboard writes into it.
    pub fn get_writing(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_textbox_get_writing(self.id()) })? != 0)
    }
    /// Shown while it is empty.
    pub fn set_hint(&self, value: &str) -> Result<()> {
        let t1 = c_text(value)?;
        check(unsafe { opdk_textbox_set_hint(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// Most letters.
    pub fn set_max_length(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_textbox_set_max_length(self.id(), value) })?;
        Ok(())
    }
    /// Shows dots.
    pub fn set_secret(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_textbox_set_secret(self.id(), value) })?;
        Ok(())
    }
}

impl Toggle {
    pub fn get_on(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_toggle_get_on(self.id()) })? != 0)
    }
    pub fn set_on(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_toggle_set_on(self.id(), value) })?;
        Ok(())
    }
}

impl Ui {
    pub fn draw(&self) -> Result<()> {
        check(unsafe { opdk_ui_draw(self.id()) })?;
        Ok(())
    }
    /// A window is open, or the mouse is on a panel with a face or on an element to use: a click is not meant for the game.
    pub fn get_busy(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_ui_get_busy(self.id()) })? != 0)
    }
    /// true in the frame in which the cancel key was pressed and closed nothing.
    pub fn get_cancelled(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_ui_get_cancelled(self.id()) })? != 0)
    }
    /// false: the UI is only shown.
    pub fn get_enabled(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_ui_get_enabled(self.id()) })? != 0)
    }
    /// The element the keys go to.
    pub fn get_focused(&self) -> Result<Element> {
        let mut o1 = 0u64;
        check(unsafe { opdk_ui_get_focused(self.id(), &mut o1) })?;
        Ok(Element(o1))
    }
    /// The whole screen, without a face. Elements are made in it or in panels inside.
    pub fn get_root(&self) -> Result<Panel> {
        let mut o1 = 0u64;
        check(unsafe { opdk_ui_get_root(self.id(), &mut o1) })?;
        Ok(Panel(o1))
    }
    pub fn get_style(&self, name: &str) -> Result<String> {
        let t1 = c_text(name)?;
        read(|b, n| unsafe { opdk_ui_get_style(self.id(), t1.as_ptr(), b, n) })
    }
    /// The player writes a text: the keys of the game should wait.
    pub fn get_writing(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_ui_get_writing(self.id()) })? != 0)
    }
    /// Style values as JSON, see Style.
    pub fn load_style(&self, json: &str) -> Result<()> {
        let t1 = c_text(json)?;
        check(unsafe { opdk_ui_load_style(self.id(), t1.as_ptr()) })?;
        Ok(())
    }
    /// false: the UI is only shown.
    pub fn set_enabled(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_ui_set_enabled(self.id(), value) })?;
        Ok(())
    }
    /// "accent", "#FF8800" for all elements, "button.radius", "30" for buttons.
    pub fn set_style(&self, name: &str, value: &str) -> Result<()> {
        let t1 = c_text(name)?;
        let t2 = c_text(value)?;
        check(unsafe { opdk_ui_set_style(self.id(), t1.as_ptr(), t2.as_ptr()) })?;
        Ok(())
    }
    /// Input and movement. Clicked and Changed of the elements are those of this frame.
    pub fn update(&self) -> Result<()> {
        check(unsafe { opdk_ui_update(self.id()) })?;
        Ok(())
    }
    /// A panel in the middle of the screen, shown with its Open. Height 0: as high as its content.
    pub fn window(&self, title: &str, width: f32, height: f32) -> Result<Panel> {
        let t1 = c_text(title)?;
        let mut o4 = 0u64;
        check(unsafe { opdk_ui_window(self.id(), t1.as_ptr(), width, height, &mut o4) })?;
        Ok(Panel(o4))
    }
}

impl Vehicle {
    pub fn add_velocity(&self, x: f64, y: f64, z: f64) -> Result<()> {
        check(unsafe { opdk_vehicle_add_velocity(self.id(), x, y, z) })?;
        Ok(())
    }
    pub fn add_wheel(&self, lx: f64, lz: f64, radius: f64, rest: f64, steered: i32, powered: i32) -> Result<Wheel> {
        let mut o7 = 0u64;
        check(unsafe { opdk_vehicle_add_wheel(self.id(), lx, lz, radius, rest, steered, powered, &mut o7) })?;
        Ok(Wheel(o7))
    }
    pub fn get_all_grounded(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_vehicle_get_all_grounded(self.id()) })? != 0)
    }
    pub fn get_body(&self) -> Result<Body> {
        let mut o1 = 0u64;
        check(unsafe { opdk_vehicle_get_body(self.id(), &mut o1) })?;
        Ok(Body(o1))
    }
    pub fn get_impulse_x(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_vehicle_get_impulse_x(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_impulse_z(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_vehicle_get_impulse_z(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_max_tilt(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_vehicle_get_max_tilt(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_pitch(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_vehicle_get_pitch(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_roll(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_vehicle_get_roll(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_tilt_ease(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_vehicle_get_tilt_ease(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_vx(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_vehicle_get_vx(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_vy(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_vehicle_get_vy(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_vz(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_vehicle_get_vz(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_wheel(&self, i: i32) -> Result<Wheel> {
        let mut o2 = 0u64;
        check(unsafe { opdk_vehicle_get_wheel(self.id(), i, &mut o2) })?;
        Ok(Wheel(o2))
    }
    pub fn get_x(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_vehicle_get_x(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_y(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_vehicle_get_y(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_yaw(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_vehicle_get_yaw(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_z(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_vehicle_get_z(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn hit_wall(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_vehicle_hit_wall(self.id()) })? != 0)
    }
    pub fn is_on_floor(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_vehicle_is_on_floor(self.id()) })? != 0)
    }
    pub fn set_all_grounded(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_vehicle_set_all_grounded(self.id(), value) })?;
        Ok(())
    }
    pub fn set_body(&self, value: Body) -> Result<()> {
        check(unsafe { opdk_vehicle_set_body(self.id(), value.id()) })?;
        Ok(())
    }
    pub fn set_capsule(&self, half_len: f64) -> Result<()> {
        check(unsafe { opdk_vehicle_set_capsule(self.id(), half_len) })?;
        Ok(())
    }
    pub fn set_enabled(&self, e: i32) -> Result<()> {
        check(unsafe { opdk_vehicle_set_enabled(self.id(), e) })?;
        Ok(())
    }
    pub fn set_forward(&self, fx: f64, fz: f64) -> Result<()> {
        check(unsafe { opdk_vehicle_set_forward(self.id(), fx, fz) })?;
        Ok(())
    }
    pub fn set_gravity_enabled(&self, g: i32) -> Result<()> {
        check(unsafe { opdk_vehicle_set_gravity_enabled(self.id(), g) })?;
        Ok(())
    }
    pub fn set_max_tilt(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_vehicle_set_max_tilt(self.id(), value) })?;
        Ok(())
    }
    pub fn set_pitch(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_vehicle_set_pitch(self.id(), value) })?;
        Ok(())
    }
    pub fn set_pos(&self, x: f64, y: f64, z: f64) -> Result<()> {
        check(unsafe { opdk_vehicle_set_pos(self.id(), x, y, z) })?;
        Ok(())
    }
    pub fn set_radius(&self, r: f64) -> Result<()> {
        check(unsafe { opdk_vehicle_set_radius(self.id(), r) })?;
        Ok(())
    }
    pub fn set_roll(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_vehicle_set_roll(self.id(), value) })?;
        Ok(())
    }
    pub fn set_tilt_ease(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_vehicle_set_tilt_ease(self.id(), value) })?;
        Ok(())
    }
    pub fn set_velocity(&self, x: f64, y: f64, z: f64) -> Result<()> {
        check(unsafe { opdk_vehicle_set_velocity(self.id(), x, y, z) })?;
        Ok(())
    }
    pub fn set_yaw(&self, y: f64) -> Result<()> {
        check(unsafe { opdk_vehicle_set_yaw(self.id(), y) })?;
        Ok(())
    }
    pub fn update_wheels(&self, dt: f64, speed: f64) -> Result<()> {
        check(unsafe { opdk_vehicle_update_wheels(self.id(), dt, speed) })?;
        Ok(())
    }
    pub fn wheel_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_vehicle_wheel_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
}

impl Video {
    /// 1 when all of it was shown.
    pub fn ended(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_video_ended(self.id()) })? != 0)
    }
    pub fn pause(&self) -> Result<()> {
        check(unsafe { opdk_video_pause(self.id()) })?;
        Ok(())
    }
    /// The picture of this moment, for opdk_draw_picture. Call it once per frame; 0 until the video is ready.
    pub fn picture(&self) -> Result<Picture> {
        let mut o1 = 0u64;
        check(unsafe { opdk_video_picture(self.id(), &mut o1) })?;
        Ok(Picture(o1))
    }
    /// Starts a video, goes on after opdk_video_pause, or starts again after its end.
    pub fn play(&self) -> Result<()> {
        check(unsafe { opdk_video_play(self.id()) })?;
        Ok(())
    }
    /// speed: 1 normal. volume: 0 to 1, for its own sound.
    pub fn set(&self, speed: f64, volume: f64) -> Result<()> {
        check(unsafe { opdk_video_set(self.id(), speed, volume) })?;
        Ok(())
    }
    pub fn set_time(&self, seconds: f64) -> Result<()> {
        check(unsafe { opdk_video_set_time(self.id(), seconds) })?;
        Ok(())
    }
    /// Where it is and how long it is, in seconds.
    pub fn time(&self) -> Result<(f64, f64)> {
        let mut o1 = 0 as f64;
        let mut o2 = 0 as f64;
        check(unsafe { opdk_video_time(self.id(), &mut o1, &mut o2) })?;
        Ok((o1, o2))
    }
}

impl Wheel {
    pub fn get_compression(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_wheel_get_compression(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_contact_y(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_wheel_get_contact_y(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_grounded(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_wheel_get_grounded(self.id()) })? != 0)
    }
    pub fn get_lx(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_wheel_get_lx(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_lz(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_wheel_get_lz(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_powered(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_wheel_get_powered(self.id()) })? != 0)
    }
    pub fn get_radius(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_wheel_get_radius(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_rest(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_wheel_get_rest(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_spin(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_wheel_get_spin(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_steered(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_wheel_get_steered(self.id()) })? != 0)
    }
    pub fn is_grounded(&self) -> Result<bool> {
        Ok(check(unsafe { opdk_wheel_is_grounded(self.id()) })? != 0)
    }
    pub fn set_compression(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_wheel_set_compression(self.id(), value) })?;
        Ok(())
    }
    pub fn set_contact_y(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_wheel_set_contact_y(self.id(), value) })?;
        Ok(())
    }
    pub fn set_grounded(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_wheel_set_grounded(self.id(), value) })?;
        Ok(())
    }
    pub fn set_lx(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_wheel_set_lx(self.id(), value) })?;
        Ok(())
    }
    pub fn set_lz(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_wheel_set_lz(self.id(), value) })?;
        Ok(())
    }
    pub fn set_powered(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_wheel_set_powered(self.id(), value) })?;
        Ok(())
    }
    pub fn set_radius(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_wheel_set_radius(self.id(), value) })?;
        Ok(())
    }
    pub fn set_rest(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_wheel_set_rest(self.id(), value) })?;
        Ok(())
    }
    pub fn set_spin(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_wheel_set_spin(self.id(), value) })?;
        Ok(())
    }
    pub fn set_steered(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_wheel_set_steered(self.id(), value) })?;
        Ok(())
    }
}

impl World {
    pub fn add_mesh(&self, mc: MeshCollider) -> Result<()> {
        check(unsafe { opdk_world_add_mesh(self.id(), mc.id()) })?;
        Ok(())
    }
    pub fn add_quad(&self, ax: f64, ay: f64, az: f64, bx: f64, by: f64, bz: f64, cx: f64, cy: f64, cz: f64, dx: f64, dy: f64, dz: f64) -> Result<()> {
        check(unsafe { opdk_world_add_quad(self.id(), ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz) })?;
        Ok(())
    }
    pub fn add_tri(&self, ax: f64, ay: f64, az: f64, bx: f64, by: f64, bz: f64, cx: f64, cy: f64, cz: f64) -> Result<()> {
        check(unsafe { opdk_world_add_tri(self.id(), ax, ay, az, bx, by, bz, cx, cy, cz) })?;
        Ok(())
    }
    pub fn begin_group(&self, id: i32) -> Result<()> {
        check(unsafe { opdk_world_begin_group(self.id(), id) })?;
        Ok(())
    }
    pub fn begin_static(&self) -> Result<()> {
        check(unsafe { opdk_world_begin_static(self.id()) })?;
        Ok(())
    }
    /// Release the static soup NOW (map unload): clears tris + grid AND trims their backing storage, so a 300k-tri terrain's ~30 MB doesn't ride along into the next map (BeginStatic's Clear keeps the capacity).
    pub fn clear_static(&self) -> Result<()> {
        check(unsafe { opdk_world_clear_static(self.id()) })?;
        Ok(())
    }
    pub fn end_static(&self) -> Result<()> {
        check(unsafe { opdk_world_end_static(self.id()) })?;
        Ok(())
    }
    /// fit the static triangle buffer after a map build, under cover.
    pub fn fit_static_triangles(&self) -> Result<()> {
        check(unsafe { opdk_world_fit_static_triangles(self.id()) })?;
        Ok(())
    }
    pub fn get_floor_max_y(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_world_get_floor_max_y(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_gx(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_world_get_gx(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_gy(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_world_get_gy(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_gz(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_world_get_gz(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_level_gap(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_world_get_level_gap(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_max_impulse_dv(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_world_get_max_impulse_dv(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_restitution(&self) -> Result<f64> {
        let mut o1 = 0 as f64;
        check(unsafe { opdk_world_get_restitution(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn get_slide_iters(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_world_get_slide_iters(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn ground_y_at(&self, x: f64, start_y: f64, z: f64, reach: f64) -> Result<f64> {
        let mut o5 = 0 as f64;
        check(unsafe { opdk_world_ground_y_at(self.id(), x, start_y, z, reach, &mut o5) })?;
        Ok(o5)
    }
    pub fn new_box(&self, hx: f64, hy: f64, hz: f64, mass: f64) -> Result<Body> {
        let mut o5 = 0u64;
        check(unsafe { opdk_world_new_box(self.id(), hx, hy, hz, mass, &mut o5) })?;
        Ok(Body(o5))
    }
    pub fn new_character(&self, radius: f64) -> Result<Body> {
        let mut o2 = 0u64;
        check(unsafe { opdk_world_new_character(self.id(), radius, &mut o2) })?;
        Ok(Body(o2))
    }
    pub fn new_mesh_collider(&self) -> Result<MeshCollider> {
        let mut o1 = 0u64;
        check(unsafe { opdk_world_new_mesh_collider(self.id(), &mut o1) })?;
        Ok(MeshCollider(o1))
    }
    pub fn new_rigid(&self, radius: f64, mass: f64) -> Result<Body> {
        let mut o3 = 0u64;
        check(unsafe { opdk_world_new_rigid(self.id(), radius, mass, &mut o3) })?;
        Ok(Body(o3))
    }
    pub fn new_vehicle(&self, radius: f64, mass: f64) -> Result<Vehicle> {
        let mut o3 = 0u64;
        check(unsafe { opdk_world_new_vehicle(self.id(), radius, mass, &mut o3) })?;
        Ok(Vehicle(o3))
    }
    /// pack a leading regular height grid after static indexing, preserving existing triangle ids.
    pub fn pack_terrain(&self, columns: i32, rows: i32, spacing: f64) -> Result<bool> {
        Ok(check(unsafe { opdk_world_pack_terrain(self.id(), columns, rows, spacing) })? != 0)
    }
    pub fn raycast(&self, ox: f64, oy: f64, oz: f64, dx: f64, dy: f64, dz: f64, max_dist: f64) -> Result<Option<(f64, f64, f64, f64)>> {
        let mut o8 = 0 as f64;
        let mut o9 = 0 as f64;
        let mut o10 = 0 as f64;
        let mut o11 = 0 as f64;
        Ok(if check(unsafe { opdk_world_raycast(self.id(), ox, oy, oz, dx, dy, dz, max_dist, &mut o8, &mut o9, &mut o10, &mut o11) })? != 0 { Some((o8, o9, o10, o11)) } else { None })
    }
    pub fn remove_body(&self, b: Body) -> Result<()> {
        check(unsafe { opdk_world_remove_body(self.id(), b.id()) })?;
        Ok(())
    }
    /// cache nearby static faces for smooth characters and vertical rays, off by default.
    pub fn set_contact_tiles(&self, on: i32) -> Result<()> {
        check(unsafe { opdk_world_set_contact_tiles(self.id(), on) })?;
        Ok(())
    }
    pub fn set_floor_max_angle_y(&self, y: f64) -> Result<()> {
        check(unsafe { opdk_world_set_floor_max_angle_y(self.id(), y) })?;
        Ok(())
    }
    pub fn set_floor_max_y(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_world_set_floor_max_y(self.id(), value) })?;
        Ok(())
    }
    pub fn set_gravity(&self, x: f64, y: f64, z: f64) -> Result<()> {
        check(unsafe { opdk_world_set_gravity(self.id(), x, y, z) })?;
        Ok(())
    }
    pub fn set_group_enabled(&self, id: i32, on: i32) -> Result<()> {
        check(unsafe { opdk_world_set_group_enabled(self.id(), id, on) })?;
        Ok(())
    }
    pub fn set_gx(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_world_set_gx(self.id(), value) })?;
        Ok(())
    }
    pub fn set_gy(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_world_set_gy(self.id(), value) })?;
        Ok(())
    }
    pub fn set_gz(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_world_set_gz(self.id(), value) })?;
        Ok(())
    }
    pub fn set_level_gap(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_world_set_level_gap(self.id(), value) })?;
        Ok(())
    }
    pub fn set_max_impulse_dv(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_world_set_max_impulse_dv(self.id(), value) })?;
        Ok(())
    }
    pub fn set_restitution(&self, value: f64) -> Result<()> {
        check(unsafe { opdk_world_set_restitution(self.id(), value) })?;
        Ok(())
    }
    pub fn set_slide_iters(&self, value: i32) -> Result<()> {
        check(unsafe { opdk_world_set_slide_iters(self.id(), value) })?;
        Ok(())
    }
    /// Backing-array capacity of the tri soup — lets the leak test assert ClearStatic's TrimExcess deterministically (process-wide GC.GetTotalMemory is flaky under parallel tests).
    pub fn static_tri_capacity(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_world_static_tri_capacity(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn static_tri_count(&self) -> Result<i32> {
        let mut o1 = 0 as i32;
        check(unsafe { opdk_world_static_tri_count(self.id(), &mut o1) })?;
        Ok(o1)
    }
    pub fn step(&self, dt: f64) -> Result<()> {
        check(unsafe { opdk_world_step(self.id(), dt) })?;
        Ok(())
    }
}

/// A binding as the player reads it: "Enter" for "key:Return".
pub fn binding_name(binding: &str) -> Result<String> {
    let t0 = c_text(binding)?;
    read(|b, n| unsafe { opdk_binding_name(t0.as_ptr(), b, n) })
}

/// A colour from hue, saturation, value and cover, each 0 to 1.
pub fn colour_from_hsv(h: f32, s: f32, v: f32, cover: f32) -> Result<u32> {
    let mut o4 = 0 as u32;
    check(unsafe { opdk_colour_from_hsv(h, s, v, cover, &mut o4) })?;
    Ok(o4)
}

/// Lighter for an amount above 0, up to white at 1. Darker below 0, down to black at -1.
pub fn colour_lighten(a: u32, amount: f32) -> Result<u32> {
    let mut o2 = 0 as u32;
    check(unsafe { opdk_colour_lighten(a, amount, &mut o2) })?;
    Ok(o2)
}

/// The colour between two others: t 0 the first, 1 the second.
pub fn colour_mix(a: u32, b: u32, t: f32) -> Result<u32> {
    let mut o3 = 0 as u32;
    check(unsafe { opdk_colour_mix(a, b, t, &mut o3) })?;
    Ok(o3)
}

/// Stronger for a factor above 1, 0 is grey.
pub fn colour_saturate(a: u32, factor: f32) -> Result<u32> {
    let mut o2 = 0 as u32;
    check(unsafe { opdk_colour_saturate(a, factor, &mut o2) })?;
    Ok(o2)
}

/// Hue, saturation and value of a colour.
pub fn colour_to_hsv(a: u32) -> Result<[f32; 3]> {
    let mut o1 = [0 as f32; 3];
    check(unsafe { opdk_colour_to_hsv(a, o1.as_mut_ptr()) })?;
    Ok(o1)
}

/// A curve from 0 to 1 at t: "in_quad", "out_back", "inout_sine", "smooth", "linear" ... Shapes: sine, quad, cubic, quart, quint, expo, circ, elastic, back, bounce.
pub fn ease(curve: &str, t: f64) -> Result<f64> {
    let t0 = c_text(curve)?;
    let mut o2 = 0 as f64;
    check(unsafe { opdk_ease(t0.as_ptr(), t, &mut o2) })?;
    Ok(o2)
}

/// Own servers where players find each other, "address:port" with spaces between them, the same for all players. "" for none, before opdk_rooms_create_room.
pub fn rooms_use_servers(servers: &str) -> Result<()> {
    let t0 = c_text(servers)?;
    check(unsafe { opdk_rooms_use_servers(t0.as_ptr()) })?;
    Ok(())
}
