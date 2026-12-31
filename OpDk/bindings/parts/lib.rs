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
