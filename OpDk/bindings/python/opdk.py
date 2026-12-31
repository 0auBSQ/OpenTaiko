"""OpDk for Python. Made from the sources of the library: changes here are lost.

    import opdk
    game = opdk.create(id="hello", width=640, height=360)
    while opdk.begin_frame(game):
        opdk.draw_circle(game, 320, 180, 40, 0x66CCFFFF)
        opdk.end_frame(game)

The library is looked for beside this file, then in the folder of the variable OPDK_FOLDER.
Colours are 0xRRGGBBAA. Options are dicts. Errors are raised as opdk.Error.
"""
import ctypes, json, os, sys
from ctypes import POINTER, byref, c_char_p, c_double, c_float, c_int32, c_int64, c_uint8, c_uint32, c_uint64, c_void_p


class Error(Exception):
    pass


def _load():
    name = "opdk.dll" if os.name == "nt" else "libopdk.dylib" if sys.platform == "darwin" else "libopdk.so"
    for folder in (os.path.dirname(os.path.abspath(__file__)), os.environ.get("OPDK_FOLDER", "")):
        path = os.path.join(folder, name)
        if folder and os.path.exists(path):
            return ctypes.CDLL(os.path.abspath(path))
    raise Error(name + " not found: put it beside opdk.py or name its folder in OPDK_FOLDER")


_lib = _load()


def _take(name, *types):
    function = getattr(_lib, name)
    function.argtypes = types
    function.restype = c_int32


def _text(value):
    return None if value is None else str(value).encode("utf-8")


def _json(value):
    return None if value is None else json.dumps(value).encode("utf-8")


def _read(call):
    size = 512
    while True:
        buffer = ctypes.create_string_buffer(size)
        need = _ok(call(buffer, size))
        if need < size:
            return buffer.raw[:need].decode("utf-8")
        size = need + 1


_take("opdk_last_error", c_char_p, c_int32)
_lib.opdk_version.restype = c_char_p


def _ok(result):
    if result < 0:
        need = _lib.opdk_last_error(None, 0)
        buffer = ctypes.create_string_buffer(need + 1)
        _lib.opdk_last_error(buffer, need + 1)
        raise Error(buffer.value.decode("utf-8", "replace"))
    return result


def version():
    return _lib.opdk_version().decode("utf-8")


class Info(ctypes.Structure):
    _fields_ = [(n, c_uint32 if n == "struct_size" else c_int32) for n in (
        "struct_size", "width", "height", "window_width", "window_height", "window_kind", "graphics", "hidden",
        "no_vsync", "frame_limit", "no_sound", "no_network")] + [(n, c_char_p) for n in (
        "id", "title", "asset_folder", "user_folder", "native_folder")] + [("frame_step", c_double)]


class Sprite(ctypes.Structure):
    """opdk.Sprite(picture=p, x=10, y=20, angle=45, tint=0xFFFFFFFF, ...)"""
    _fields_ = [("struct_size", c_uint32), ("tint", c_uint32), ("picture", c_uint64)] + [(n, c_float) for n in (
        "x", "y", "scale_x", "scale_y", "angle", "origin_x", "origin_y", "part_x", "part_y", "part_width",
        "part_height")] + [("blend", c_int32), ("flip", c_int32)]

    def __init__(self, picture=0, x=0, y=0, **more):
        values = dict(scale_x=1, scale_y=1, tint=0xFFFFFFFF)
        values.update(more)
        super().__init__(struct_size=ctypes.sizeof(Sprite), picture=picture, x=x, y=y, **values)


def _info(values):
    return Info(struct_size=ctypes.sizeof(Info), **{k: _text(v) if isinstance(v, str) else v for k, v in values.items()})


_take("opdk_create", POINTER(Info), POINTER(c_uint64))
_take("opdk_create_offscreen", POINTER(Info), POINTER(c_uint64))
_take("opdk_create_on", POINTER(Info), c_void_p, c_void_p, c_int32, c_int32, c_int32, POINTER(c_uint64))
_take("opdk_destroy", c_uint64)
_take("opdk_begin_frame", c_uint64, POINTER(c_double))
_take("opdk_captured", c_uint64, POINTER(c_int32), POINTER(c_int32), c_char_p, c_int32)
_take("opdk_draw", c_uint64, POINTER(Sprite), c_int32)
_take("opdk_scene_set_matrices", c_uint64, POINTER(c_int32), POINTER(c_float), c_int32)
_take("opdk_body_positions", POINTER(c_uint64), POINTER(c_double), c_int32)
_take("opdk_free", c_uint64)
_take("opdk_exists", c_uint64)
_take("opdk_next_event", c_uint64, POINTER(c_int32))
_take("opdk_next_log", c_char_p, c_int32)
_take("opdk_picture_create", c_uint64, c_int32, c_int32, c_char_p, POINTER(c_uint64))
_take("opdk_file_read", c_uint64, c_char_p, c_char_p, c_int32)


def create(**info):
    """Opens the window. Values: id, width, height, title, asset_folder, user_folder, graphics ..., see Info."""
    engine = c_uint64()
    _ok(_lib.opdk_create(byref(_info(info)), byref(engine)))
    return engine.value


def create_offscreen(**info):
    """No window: pictures come from captured()."""
    engine = c_uint64()
    _ok(_lib.opdk_create_offscreen(byref(_info(info)), byref(engine)))
    return engine.value


def create_on(window, display, width, height, wayland=False, **info):
    """Draws into a window of the program, for example of a GUI library."""
    engine = c_uint64()
    _ok(_lib.opdk_create_on(byref(_info(info)), window, display, width, height, int(wayland), byref(engine)))
    return engine.value


def destroy(engine):
    _ok(_lib.opdk_destroy(engine))


delta = 0.0


def begin_frame(engine):
    """Starts a frame; False when the game wants to end. opdk.delta: seconds of game time since the last one."""
    global delta
    dt = c_double()
    go = _ok(_lib.opdk_begin_frame(engine, byref(dt)))
    delta = dt.value
    return go == 1


def captured(engine):
    """(width, height, RGBA bytes) of the frame after capture(), None when there is none yet."""
    w, h = c_int32(), c_int32()
    size = _ok(_lib.opdk_captured(engine, byref(w), byref(h), None, 0))
    if size == 0:
        return None
    buffer = ctypes.create_string_buffer(size)
    _ok(_lib.opdk_captured(engine, byref(w), byref(h), buffer, size))
    return w.value, h.value, buffer.raw


def draw(engine, sprites):
    """Draws a list of Sprite, the first one lowest."""
    _ok(_lib.opdk_draw(engine, (Sprite * len(sprites))(*sprites), len(sprites)))


def scene_set_matrices(scene, ids, matrices):
    """Places many objects at once: 16 numbers each, one after another."""
    if len(matrices) != 16 * len(ids):
        raise Error("16 numbers are needed for every object")
    _ok(_lib.opdk_scene_set_matrices(scene, (c_int32 * len(ids))(*ids), (c_float * len(matrices))(*matrices), len(ids)))


def body_positions(bodies):
    """x, y, z of all bodies, one after another."""
    places = (c_double * (3 * len(bodies)))()
    _ok(_lib.opdk_body_positions((c_uint64 * len(bodies))(*bodies), places, len(bodies)))
    return list(places)


def free(thing):
    _ok(_lib.opdk_free(thing))


def exists(thing):
    return _ok(_lib.opdk_exists(thing)) == 1


def next_event(engine):
    """(kind, text) or None. Kinds: 1 window active, 2 not active, 3 a file was dropped, 4 the window should close."""
    kind = c_int32()
    return (kind.value, event_text(engine)) if _ok(_lib.opdk_next_event(engine, byref(kind))) else None


def animator_next_event(animator):
    """The next event of the clips as {"name", "clip", "layer"}, or None."""
    event = _read(lambda *to: _lib.opdk_animator_next_event(animator, *to))
    return json.loads(event) if event else None


def rooms_next_event(rooms):
    """The next event of a room as (kind, player, channel, data), or None. Kinds: connected, joined, left, message, hostrole, roomclosed, error."""
    peer = c_int32()
    if _ok(_lib.opdk_rooms_next_event(rooms, byref(peer))) == 0:
        return None
    return rooms_event_kind(rooms), peer.value, rooms_event_channel(rooms), rooms_event_data(rooms)


def next_log():
    """The oldest line of the log, "" when there is none."""
    return _read(_lib.opdk_next_log)


def picture_create(engine, width, height, rgba=None):
    """A picture made of RGBA bytes from the top left."""
    if rgba is not None and len(rgba) != width * height * 4:
        raise Error("4 bytes are needed for every pixel")
    picture = c_uint64()
    _ok(_lib.opdk_picture_create(engine, width, height, None if rgba is None else bytes(rgba), byref(picture)))
    return picture.value


def file_read(engine, file):
    """Bytes of a file of the asset folder."""
    size = _ok(_lib.opdk_file_read(engine, _text(file), None, 0))
    buffer = ctypes.create_string_buffer(max(size, 1))
    _ok(_lib.opdk_file_read(engine, _text(file), buffer, size))
    return buffer.raw[:size]


_take('opdk_action', c_uint64, c_char_p)
def action(engine, action):
    """The bits of an action, as for keys."""
    return _ok(_lib.opdk_action(engine, _text(action)))

_take('opdk_animator_add_event', c_uint64, c_char_p, c_double, c_char_p)
def animator_add_event(animator, clip, time, name):
    """Name a time of a clip. False when the model has no such clip."""
    return _ok(_lib.opdk_animator_add_event(animator, _json(clip), time, _text(name))) != 0

_take('opdk_animator_attach', c_uint64, c_uint64, c_int32, c_char_p)
def animator_attach(animator, scene, obj_id, joint=None):
    _ok(_lib.opdk_animator_attach(animator, scene, obj_id, _json(joint)))

_take('opdk_animator_attach_offset', c_uint64, c_uint64, c_int32, c_char_p, c_char_p)
def animator_attach_offset(animator, scene, obj_id, joint=None, offset=None):
    """Place an object at a joint with every Pose into this scene. offset: 16 numbers row by row, in the joint's space. The object keeps its size, times the scale of the model."""
    _ok(_lib.opdk_animator_attach_offset(animator, scene, obj_id, _json(joint), _json(offset)))

_take('opdk_animator_clip', c_uint64, c_char_p, c_int32)
def animator_clip(animator):
    return _read(lambda *to: _lib.opdk_animator_clip(animator, *to))

_take('opdk_animator_clip_layer', c_uint64, c_int32, c_char_p, c_int32)
def animator_clip_layer(animator, layer):
    """Name of the newest clip of a layer, "" when nothing plays."""
    return _read(lambda *to: _lib.opdk_animator_clip_layer(animator, layer, *to))

_take('opdk_animator_detach', c_uint64, c_uint64, c_int32)
def animator_detach(animator, scene, obj_id):
    _ok(_lib.opdk_animator_detach(animator, scene, obj_id))

_take('opdk_animator_done', c_uint64)
def animator_done(animator):
    return _ok(_lib.opdk_animator_done(animator)) != 0

_take('opdk_animator_done_layer', c_uint64, c_int32)
def animator_done_layer(animator, layer):
    """Whether nothing plays on a layer, or its clip without loop reached the end."""
    return _ok(_lib.opdk_animator_done_layer(animator, layer)) != 0

_take('opdk_animator_joint_matrix', c_uint64, c_char_p, POINTER(c_double))
def animator_joint_matrix(animator, joint=None):
    """Matrix of a joint (name or number) in model space, 16 numbers row by row as for ObjSetTransform16."""
    o0 = (c_double * 16)()
    _ok(_lib.opdk_animator_joint_matrix(animator, _json(joint), o0))
    return tuple(o0)

_take('opdk_animator_next_event', c_uint64, c_char_p, c_int32)

_take('opdk_animator_play', c_uint64, c_char_p)
def animator_play(animator, clip=None):
    return _ok(_lib.opdk_animator_play(animator, _json(clip))) != 0

_take('opdk_animator_play_options', c_uint64, c_char_p, c_char_p)
def animator_play_options(animator, clip=None, options=None):
    """options: fade (seconds), speed, weight, loop, layer, time, restart, additive, from (time an additive clip starts from). False when the model has no such clip. The clip that plays already goes on, with the new options."""
    return _ok(_lib.opdk_animator_play_options(animator, _json(clip), _json(options))) != 0

_take('opdk_animator_pose', c_uint64, c_uint64, c_int32, c_double, c_double, c_double, c_double, c_double)
def animator_pose(animator, scene, obj_id, x, y, z, yaw_deg, scale):
    """Put the pose into an object and place it, as MODEL's Pose does."""
    _ok(_lib.opdk_animator_pose(animator, scene, obj_id, x, y, z, yaw_deg, scale))

_take('opdk_animator_root_motion', c_uint64, POINTER(c_double))
def animator_root_motion(animator):
    o0 = (c_double * 4)()
    _ok(_lib.opdk_animator_root_motion(animator, o0))
    return tuple(o0)

_take('opdk_animator_root_motion_yaw_deg_scale', c_uint64, c_double, c_double, POINTER(c_double))
def animator_root_motion_yaw_deg_scale(animator, yaw_deg, scale):
    """The way of the root joint since the last call, for a model placed with this yaw (degrees) and scale; dyaw in degrees."""
    o0 = (c_double * 4)()
    _ok(_lib.opdk_animator_root_motion_yaw_deg_scale(animator, yaw_deg, scale, o0))
    return tuple(o0)

_take('opdk_animator_set_joint_matrix', c_uint64, c_char_p, c_char_p)
def animator_set_joint_matrix(animator, joint=None, m=None):
    """Give a joint a matrix in model space until the next Update; the joints below follow. none: as the clips have it."""
    _ok(_lib.opdk_animator_set_joint_matrix(animator, _json(joint), _json(m)))

_take('opdk_animator_set_joint_matrix_17', c_uint64, c_char_p, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double)
def animator_set_joint_matrix_17(animator, joint, m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15):
    _ok(_lib.opdk_animator_set_joint_matrix_17(animator, _json(joint), m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15))

_take('opdk_animator_set_layer', c_uint64, c_int32, c_char_p)
def animator_set_layer(animator, layer, options=None):
    """options: weight, additive, mask and without: lists of joints, each with all below it."""
    _ok(_lib.opdk_animator_set_layer(animator, layer, _json(options)))

_take('opdk_animator_set_morph', c_uint64, c_char_p, c_char_p)
def animator_set_morph(animator, morph=None, weight=None):
    """Weight of a morph target (name, or number from 0), over what the clips say; none: the clips again."""
    return _ok(_lib.opdk_animator_set_morph(animator, _json(morph), _json(weight))) != 0

_take('opdk_animator_set_root_motion', c_uint64, c_char_p)
def animator_set_root_motion(animator, joint=None):
    _ok(_lib.opdk_animator_set_root_motion(animator, _json(joint)))

_take('opdk_animator_set_root_motion_options', c_uint64, c_char_p, c_char_p)
def animator_set_root_motion_options(animator, joint=None, options=None):
    """Keep this joint in place and give its way to RootMotion; none: off. options: turn (true), y (false)."""
    _ok(_lib.opdk_animator_set_root_motion_options(animator, _json(joint), _json(options)))

_take('opdk_animator_set_speed', c_uint64, c_double)
def animator_set_speed(animator, speed):
    """Speed of all layers, on top of the speed of each clip."""
    _ok(_lib.opdk_animator_set_speed(animator, speed))

_take('opdk_animator_set_time', c_uint64, c_double)
def animator_set_time(animator, time):
    _ok(_lib.opdk_animator_set_time(animator, time))

_take('opdk_animator_set_time_layer', c_uint64, c_int32, c_double)
def animator_set_time_layer(animator, layer, time):
    """Move the newest clip of a layer to a time, without events and root motion."""
    _ok(_lib.opdk_animator_set_time_layer(animator, layer, time))

_take('opdk_animator_set_weight', c_uint64, c_int32, c_double)
def animator_set_weight(animator, layer, weight):
    _ok(_lib.opdk_animator_set_weight(animator, layer, weight))

_take('opdk_animator_set_weight_fade', c_uint64, c_int32, c_double, c_double)
def animator_set_weight_fade(animator, layer, weight, fade):
    """Weight of a layer, 0 to 1, reached after fade seconds."""
    _ok(_lib.opdk_animator_set_weight_fade(animator, layer, weight, fade))

_take('opdk_animator_stop', c_uint64)
def animator_stop(animator):
    _ok(_lib.opdk_animator_stop(animator))

_take('opdk_animator_stop_layer', c_uint64, c_int32)
def animator_stop_layer(animator, layer):
    _ok(_lib.opdk_animator_stop_layer(animator, layer))

_take('opdk_animator_stop_layer_fade', c_uint64, c_int32, c_double)
def animator_stop_layer_fade(animator, layer, fade):
    """Fade a layer out; layer 1 goes to the pose at rest."""
    _ok(_lib.opdk_animator_stop_layer_fade(animator, layer, fade))

_take('opdk_animator_time', c_uint64, POINTER(c_double))
def animator_time(animator):
    o0 = c_double()
    _ok(_lib.opdk_animator_time(animator, byref(o0)))
    return o0.value

_take('opdk_animator_time_layer', c_uint64, c_int32, POINTER(c_double))
def animator_time_layer(animator, layer):
    o0 = c_double()
    _ok(_lib.opdk_animator_time_layer(animator, layer, byref(o0)))
    return o0.value

_take('opdk_animator_update', c_uint64, c_double)
def animator_update(animator, dt):
    """Move everything on by dt seconds. Matrices of SetJointMatrix are gone after it."""
    _ok(_lib.opdk_animator_update(animator, dt))

_take('opdk_any_pressed', c_uint64, c_char_p, c_int32)
def any_pressed(engine):
    """The binding of what was pressed this frame, for a screen where the player picks keys. "" for nothing."""
    return _read(lambda *to: _lib.opdk_any_pressed(engine, *to))

_take('opdk_ask_before_closing', c_uint64, c_int32)
def ask_before_closing(engine, on):
    """1: closing the window only sends event 4."""
    _ok(_lib.opdk_ask_before_closing(engine, on))

_take('opdk_axis', c_uint64, c_char_p, POINTER(c_float))
def axis(engine, action):
    """The value of an action from -1 to 1."""
    o0 = c_float()
    _ok(_lib.opdk_axis(engine, _text(action), byref(o0)))
    return o0.value

_take('opdk_bake_check', c_uint64, c_char_p, c_int32)
def bake_check(bake):
    """What changed in the scene since the bake: "" or names out of settings, objects, materials, textures, lights, engine. Reads geometry and picture files, for editors."""
    return _read(lambda *to: _lib.opdk_bake_check(bake, *to))

_take('opdk_bake_check_options', c_uint64, c_char_p, c_char_p, c_int32)
def bake_check_options(bake, options=None):
    """The same, also compared with the options for the next Bake."""
    return _read(lambda *to: _lib.opdk_bake_check_options(bake, _json(options), *to))

_take('opdk_bake_job_progress', c_uint64, POINTER(c_double))
def bake_job_progress(bake_job):
    """0 to 1, never falls."""
    o0 = c_double()
    _ok(_lib.opdk_bake_job_progress(bake_job, byref(o0)))
    return o0.value

_take('opdk_bake_job_save', c_uint64, c_char_p)
def bake_job_save(bake_job, path):
    """Writes the light into a file of the stage folder. False with a log line when that fails."""
    return _ok(_lib.opdk_bake_job_save(bake_job, _text(path))) != 0

_take('opdk_bake_job_status', c_uint64, c_char_p, c_int32)
def bake_job_status(bake_job):
    """"charts", "tracing", "finishing", "done", else the error."""
    return _read(lambda *to: _lib.opdk_bake_job_status(bake_job, *to))

_take('opdk_bake_job_step', c_uint64, c_double)
def bake_job_step(bake_job, ms):
    """Works for about ms milliseconds. True: finished, or ended by an error that Status names."""
    return _ok(_lib.opdk_bake_job_step(bake_job, ms)) != 0

_take('opdk_bake_state', c_uint64, c_char_p, c_int32)
def bake_state(bake):
    """"loading", "ready" or "failed"."""
    return _read(lambda *to: _lib.opdk_bake_state(bake, *to))

_take('opdk_bind', c_uint64, c_char_p, c_char_p)
def bind(engine, action, bindings):
    """Gives an action its bindings, with spaces between them: "key:Space pad:A", "-key:Left key:Right pad:LeftX"."""
    _ok(_lib.opdk_bind(engine, _text(action), _text(bindings)))

_take('opdk_binding_name', c_char_p, c_char_p, c_int32)
def binding_name(binding):
    """A binding as the player reads it: "Enter" for "key:Return"."""
    return _read(lambda *to: _lib.opdk_binding_name(_text(binding), *to))

_take('opdk_bindings', c_uint64, c_char_p, c_char_p, c_int32)
def bindings(engine, action):
    return _read(lambda *to: _lib.opdk_bindings(engine, _text(action), *to))

_take('opdk_body_add_velocity', c_uint64, c_double, c_double, c_double)
def body_add_velocity(body, x, y, z):
    _ok(_lib.opdk_body_add_velocity(body, x, y, z))

_take('opdk_body_get_enabled', c_uint64)
def body_get_enabled(body):
    return _ok(_lib.opdk_body_get_enabled(body)) != 0

_take('opdk_body_get_floor_nx', c_uint64, POINTER(c_double))
def body_get_floor_nx(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_floor_nx(body, byref(o0)))
    return o0.value

_take('opdk_body_get_floor_ny', c_uint64, POINTER(c_double))
def body_get_floor_ny(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_floor_ny(body, byref(o0)))
    return o0.value

_take('opdk_body_get_floor_nz', c_uint64, POINTER(c_double))
def body_get_floor_nz(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_floor_nz(body, byref(o0)))
    return o0.value

_take('opdk_body_get_floor_threshold_ny', c_uint64, POINTER(c_double))
def body_get_floor_threshold_ny(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_floor_threshold_ny(body, byref(o0)))
    return o0.value

_take('opdk_body_get_fwd_x', c_uint64, POINTER(c_double))
def body_get_fwd_x(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_fwd_x(body, byref(o0)))
    return o0.value

_take('opdk_body_get_fwd_z', c_uint64, POINTER(c_double))
def body_get_fwd_z(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_fwd_z(body, byref(o0)))
    return o0.value

_take('opdk_body_get_half_len', c_uint64, POINTER(c_double))
def body_get_half_len(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_half_len(body, byref(o0)))
    return o0.value

_take('opdk_body_get_hx', c_uint64, POINTER(c_double))
def body_get_hx(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_hx(body, byref(o0)))
    return o0.value

_take('opdk_body_get_hy', c_uint64, POINTER(c_double))
def body_get_hy(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_hy(body, byref(o0)))
    return o0.value

_take('opdk_body_get_hz', c_uint64, POINTER(c_double))
def body_get_hz(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_hz(body, byref(o0)))
    return o0.value

_take('opdk_body_get_imp_x', c_uint64, POINTER(c_double))
def body_get_imp_x(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_imp_x(body, byref(o0)))
    return o0.value

_take('opdk_body_get_imp_z', c_uint64, POINTER(c_double))
def body_get_imp_z(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_imp_z(body, byref(o0)))
    return o0.value

_take('opdk_body_get_impulse_x', c_uint64, POINTER(c_double))
def body_get_impulse_x(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_impulse_x(body, byref(o0)))
    return o0.value

_take('opdk_body_get_impulse_z', c_uint64, POINTER(c_double))
def body_get_impulse_z(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_impulse_z(body, byref(o0)))
    return o0.value

_take('opdk_body_get_layer', c_uint64, POINTER(c_int32))
def body_get_layer(body):
    o0 = c_int32()
    _ok(_lib.opdk_body_get_layer(body, byref(o0)))
    return o0.value

_take('opdk_body_get_mask', c_uint64, POINTER(c_int32))
def body_get_mask(body):
    o0 = c_int32()
    _ok(_lib.opdk_body_get_mask(body, byref(o0)))
    return o0.value

_take('opdk_body_get_mass', c_uint64, POINTER(c_double))
def body_get_mass(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_mass(body, byref(o0)))
    return o0.value

_take('opdk_body_get_on_floor', c_uint64)
def body_get_on_floor(body):
    return _ok(_lib.opdk_body_get_on_floor(body)) != 0

_take('opdk_body_get_pos', c_uint64, POINTER(c_double), POINTER(c_double), POINTER(c_double))
def body_get_pos(body):
    o0 = c_double()
    o1 = c_double()
    o2 = c_double()
    _ok(_lib.opdk_body_get_pos(body, byref(o0), byref(o1), byref(o2)))
    return o0.value, o1.value, o2.value

_take('opdk_body_get_radius', c_uint64, POINTER(c_double))
def body_get_radius(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_radius(body, byref(o0)))
    return o0.value

_take('opdk_body_get_smooth_contacts', c_uint64)
def body_get_smooth_contacts(body):
    return _ok(_lib.opdk_body_get_smooth_contacts(body)) != 0

_take('opdk_body_get_snap', c_uint64)
def body_get_snap(body):
    return _ok(_lib.opdk_body_get_snap(body)) != 0

_take('opdk_body_get_use_gravity', c_uint64)
def body_get_use_gravity(body):
    return _ok(_lib.opdk_body_get_use_gravity(body)) != 0

_take('opdk_body_get_velocity', c_uint64, POINTER(c_double), POINTER(c_double), POINTER(c_double))
def body_get_velocity(body):
    o0 = c_double()
    o1 = c_double()
    o2 = c_double()
    _ok(_lib.opdk_body_get_velocity(body, byref(o0), byref(o1), byref(o2)))
    return o0.value, o1.value, o2.value

_take('opdk_body_get_vx', c_uint64, POINTER(c_double))
def body_get_vx(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_vx(body, byref(o0)))
    return o0.value

_take('opdk_body_get_vy', c_uint64, POINTER(c_double))
def body_get_vy(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_vy(body, byref(o0)))
    return o0.value

_take('opdk_body_get_vz', c_uint64, POINTER(c_double))
def body_get_vz(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_vz(body, byref(o0)))
    return o0.value

_take('opdk_body_get_wall_hit', c_uint64)
def body_get_wall_hit(body):
    return _ok(_lib.opdk_body_get_wall_hit(body)) != 0

_take('opdk_body_get_wall_nx', c_uint64, POINTER(c_double))
def body_get_wall_nx(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_wall_nx(body, byref(o0)))
    return o0.value

_take('opdk_body_get_wall_nz', c_uint64, POINTER(c_double))
def body_get_wall_nz(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_wall_nz(body, byref(o0)))
    return o0.value

_take('opdk_body_get_x', c_uint64, POINTER(c_double))
def body_get_x(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_x(body, byref(o0)))
    return o0.value

_take('opdk_body_get_y', c_uint64, POINTER(c_double))
def body_get_y(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_y(body, byref(o0)))
    return o0.value

_take('opdk_body_get_z', c_uint64, POINTER(c_double))
def body_get_z(body):
    o0 = c_double()
    _ok(_lib.opdk_body_get_z(body, byref(o0)))
    return o0.value

_take('opdk_body_hit_wall', c_uint64)
def body_hit_wall(body):
    return _ok(_lib.opdk_body_hit_wall(body)) != 0

_take('opdk_body_is_on_floor', c_uint64)
def body_is_on_floor(body):
    return _ok(_lib.opdk_body_is_on_floor(body)) != 0

_take('opdk_body_set_box', c_uint64, c_double, c_double, c_double)
def body_set_box(body, hx, hy, hz):
    _ok(_lib.opdk_body_set_box(body, hx, hy, hz))

_take('opdk_body_set_capsule', c_uint64, c_double)
def body_set_capsule(body, half_len):
    _ok(_lib.opdk_body_set_capsule(body, half_len))

_take('opdk_body_set_collision_layer', c_uint64, c_int32)
def body_set_collision_layer(body, l):
    _ok(_lib.opdk_body_set_collision_layer(body, l))

_take('opdk_body_set_collision_mask', c_uint64, c_int32)
def body_set_collision_mask(body, m):
    _ok(_lib.opdk_body_set_collision_mask(body, m))

_take('opdk_body_set_enabled', c_uint64, c_int32)
def body_set_enabled(body, e):
    _ok(_lib.opdk_body_set_enabled(body, e))

_take('opdk_body_set_floor_nx', c_uint64, c_double)
def body_set_floor_nx(body, value):
    _ok(_lib.opdk_body_set_floor_nx(body, value))

_take('opdk_body_set_floor_ny', c_uint64, c_double)
def body_set_floor_ny(body, value):
    _ok(_lib.opdk_body_set_floor_ny(body, value))

_take('opdk_body_set_floor_nz', c_uint64, c_double)
def body_set_floor_nz(body, value):
    _ok(_lib.opdk_body_set_floor_nz(body, value))

_take('opdk_body_set_floor_threshold_ny', c_uint64, c_double)
def body_set_floor_threshold_ny(body, value):
    _ok(_lib.opdk_body_set_floor_threshold_ny(body, value))

_take('opdk_body_set_forward', c_uint64, c_double, c_double)
def body_set_forward(body, fx, fz):
    _ok(_lib.opdk_body_set_forward(body, fx, fz))

_take('opdk_body_set_fwd_x', c_uint64, c_double)
def body_set_fwd_x(body, value):
    _ok(_lib.opdk_body_set_fwd_x(body, value))

_take('opdk_body_set_fwd_z', c_uint64, c_double)
def body_set_fwd_z(body, value):
    _ok(_lib.opdk_body_set_fwd_z(body, value))

_take('opdk_body_set_gravity_enabled', c_uint64, c_int32)
def body_set_gravity_enabled(body, g):
    _ok(_lib.opdk_body_set_gravity_enabled(body, g))

_take('opdk_body_set_half_len', c_uint64, c_double)
def body_set_half_len(body, value):
    _ok(_lib.opdk_body_set_half_len(body, value))

_take('opdk_body_set_hx', c_uint64, c_double)
def body_set_hx(body, value):
    _ok(_lib.opdk_body_set_hx(body, value))

_take('opdk_body_set_hy', c_uint64, c_double)
def body_set_hy(body, value):
    _ok(_lib.opdk_body_set_hy(body, value))

_take('opdk_body_set_hz', c_uint64, c_double)
def body_set_hz(body, value):
    _ok(_lib.opdk_body_set_hz(body, value))

_take('opdk_body_set_imp_x', c_uint64, c_double)
def body_set_imp_x(body, value):
    _ok(_lib.opdk_body_set_imp_x(body, value))

_take('opdk_body_set_imp_z', c_uint64, c_double)
def body_set_imp_z(body, value):
    _ok(_lib.opdk_body_set_imp_z(body, value))

_take('opdk_body_set_layer', c_uint64, c_int32)
def body_set_layer(body, value):
    _ok(_lib.opdk_body_set_layer(body, value))

_take('opdk_body_set_mask', c_uint64, c_int32)
def body_set_mask(body, value):
    _ok(_lib.opdk_body_set_mask(body, value))

_take('opdk_body_set_mass', c_uint64, c_double)
def body_set_mass(body, value):
    _ok(_lib.opdk_body_set_mass(body, value))

_take('opdk_body_set_on_floor', c_uint64, c_int32)
def body_set_on_floor(body, value):
    _ok(_lib.opdk_body_set_on_floor(body, value))

_take('opdk_body_set_pos', c_uint64, c_double, c_double, c_double)
def body_set_pos(body, x, y, z):
    _ok(_lib.opdk_body_set_pos(body, x, y, z))

_take('opdk_body_set_radius', c_uint64, c_double)
def body_set_radius(body, r):
    _ok(_lib.opdk_body_set_radius(body, r))

_take('opdk_body_set_smooth_contacts', c_uint64, c_int32)
def body_set_smooth_contacts(body, on):
    _ok(_lib.opdk_body_set_smooth_contacts(body, on))

_take('opdk_body_set_snap', c_uint64, c_int32)
def body_set_snap(body, s):
    _ok(_lib.opdk_body_set_snap(body, s))

_take('opdk_body_set_use_gravity', c_uint64, c_int32)
def body_set_use_gravity(body, value):
    _ok(_lib.opdk_body_set_use_gravity(body, value))

_take('opdk_body_set_velocity', c_uint64, c_double, c_double, c_double)
def body_set_velocity(body, x, y, z):
    _ok(_lib.opdk_body_set_velocity(body, x, y, z))

_take('opdk_body_set_vx', c_uint64, c_double)
def body_set_vx(body, value):
    _ok(_lib.opdk_body_set_vx(body, value))

_take('opdk_body_set_vy', c_uint64, c_double)
def body_set_vy(body, value):
    _ok(_lib.opdk_body_set_vy(body, value))

_take('opdk_body_set_vz', c_uint64, c_double)
def body_set_vz(body, value):
    _ok(_lib.opdk_body_set_vz(body, value))

_take('opdk_body_set_wall_hit', c_uint64, c_int32)
def body_set_wall_hit(body, value):
    _ok(_lib.opdk_body_set_wall_hit(body, value))

_take('opdk_body_set_wall_nx', c_uint64, c_double)
def body_set_wall_nx(body, value):
    _ok(_lib.opdk_body_set_wall_nx(body, value))

_take('opdk_body_set_wall_nz', c_uint64, c_double)
def body_set_wall_nz(body, value):
    _ok(_lib.opdk_body_set_wall_nz(body, value))

_take('opdk_body_set_x', c_uint64, c_double)
def body_set_x(body, value):
    _ok(_lib.opdk_body_set_x(body, value))

_take('opdk_body_set_y', c_uint64, c_double)
def body_set_y(body, value):
    _ok(_lib.opdk_body_set_y(body, value))

_take('opdk_body_set_z', c_uint64, c_double)
def body_set_z(body, value):
    _ok(_lib.opdk_body_set_z(body, value))

_take('opdk_body_speed', c_uint64, POINTER(c_double))
def body_speed(body):
    o0 = c_double()
    _ok(_lib.opdk_body_speed(body, byref(o0)))
    return o0.value

_take('opdk_box_apply_to', c_uint64, c_uint64)
def box_apply_to(box, b):
    _ok(_lib.opdk_box_apply_to(box, b))

_take('opdk_box_collider_get_hx', c_uint64, POINTER(c_double))
def box_collider_get_hx(box_collider):
    o0 = c_double()
    _ok(_lib.opdk_box_collider_get_hx(box_collider, byref(o0)))
    return o0.value

_take('opdk_box_collider_get_hy', c_uint64, POINTER(c_double))
def box_collider_get_hy(box_collider):
    o0 = c_double()
    _ok(_lib.opdk_box_collider_get_hy(box_collider, byref(o0)))
    return o0.value

_take('opdk_box_collider_get_hz', c_uint64, POINTER(c_double))
def box_collider_get_hz(box_collider):
    o0 = c_double()
    _ok(_lib.opdk_box_collider_get_hz(box_collider, byref(o0)))
    return o0.value

_take('opdk_box_collider_set_half_extents', c_uint64, c_double, c_double, c_double)
def box_collider_set_half_extents(box_collider, hx, hy, hz):
    _ok(_lib.opdk_box_collider_set_half_extents(box_collider, hx, hy, hz))

_take('opdk_box_collider_set_hx', c_uint64, c_double)
def box_collider_set_hx(box_collider, value):
    _ok(_lib.opdk_box_collider_set_hx(box_collider, value))

_take('opdk_box_collider_set_hy', c_uint64, c_double)
def box_collider_set_hy(box_collider, value):
    _ok(_lib.opdk_box_collider_set_hy(box_collider, value))

_take('opdk_box_collider_set_hz', c_uint64, c_double)
def box_collider_set_hz(box_collider, value):
    _ok(_lib.opdk_box_collider_set_hz(box_collider, value))

_take('opdk_box_corner', c_uint64, c_double, c_double, c_double, c_int32, c_int32, c_int32, POINTER(c_double), POINTER(c_double), POINTER(c_double))
def box_corner(box, cx, cy, cz, sx, sy, sz):
    o0 = c_double()
    o1 = c_double()
    o2 = c_double()
    _ok(_lib.opdk_box_corner(box, cx, cy, cz, sx, sy, sz, byref(o0), byref(o1), byref(o2)))
    return o0.value, o1.value, o2.value

_take('opdk_box_get_fwd_x', c_uint64, POINTER(c_double))
def box_get_fwd_x(box):
    o0 = c_double()
    _ok(_lib.opdk_box_get_fwd_x(box, byref(o0)))
    return o0.value

_take('opdk_box_get_fwd_z', c_uint64, POINTER(c_double))
def box_get_fwd_z(box):
    o0 = c_double()
    _ok(_lib.opdk_box_get_fwd_z(box, byref(o0)))
    return o0.value

_take('opdk_box_get_hx', c_uint64, POINTER(c_double))
def box_get_hx(box):
    o0 = c_double()
    _ok(_lib.opdk_box_get_hx(box, byref(o0)))
    return o0.value

_take('opdk_box_get_hy', c_uint64, POINTER(c_double))
def box_get_hy(box):
    o0 = c_double()
    _ok(_lib.opdk_box_get_hy(box, byref(o0)))
    return o0.value

_take('opdk_box_get_hz', c_uint64, POINTER(c_double))
def box_get_hz(box):
    o0 = c_double()
    _ok(_lib.opdk_box_get_hz(box, byref(o0)))
    return o0.value

_take('opdk_box_set_forward', c_uint64, c_double, c_double)
def box_set_forward(box, fx, fz):
    _ok(_lib.opdk_box_set_forward(box, fx, fz))

_take('opdk_box_set_fwd_x', c_uint64, c_double)
def box_set_fwd_x(box, value):
    _ok(_lib.opdk_box_set_fwd_x(box, value))

_take('opdk_box_set_fwd_z', c_uint64, c_double)
def box_set_fwd_z(box, value):
    _ok(_lib.opdk_box_set_fwd_z(box, value))

_take('opdk_box_set_hx', c_uint64, c_double)
def box_set_hx(box, value):
    _ok(_lib.opdk_box_set_hx(box, value))

_take('opdk_box_set_hy', c_uint64, c_double)
def box_set_hy(box, value):
    _ok(_lib.opdk_box_set_hy(box, value))

_take('opdk_box_set_hz', c_uint64, c_double)
def box_set_hz(box, value):
    _ok(_lib.opdk_box_set_hz(box, value))

_take('opdk_button_get_picture', c_uint64, POINTER(c_uint64))
def button_get_picture(button):
    """Left of the text, or in the middle without one."""
    o0 = c_uint64()
    _ok(_lib.opdk_button_get_picture(button, byref(o0)))
    return o0.value

_take('opdk_button_set_picture', c_uint64, c_uint64)
def button_set_picture(button, value):
    """Left of the text, or in the middle without one."""
    _ok(_lib.opdk_button_set_picture(button, value))

_take('opdk_canvas_blit_packed', c_uint64, c_char_p, c_int32)
def canvas_blit_packed(canvas, data, count):
    """Fast full-surface blit from a Lua array of packed 0xRRGGBB integers (1-indexed, length = count, row-major; pixels are made fully opaque), then uploads in one call."""
    _ok(_lib.opdk_canvas_blit_packed(canvas, _json(data), count))

_take('opdk_canvas_clear', c_uint64, c_int32, c_int32, c_int32, c_int32)
def canvas_clear(canvas, r, g, b, a):
    """Fill the whole canvas with a colour (r,g,b,a 0-255)."""
    _ok(_lib.opdk_canvas_clear(canvas, r, g, b, a))

_take('opdk_canvas_clear_transparent', c_uint64)
def canvas_clear_transparent(canvas):
    """Reset the whole canvas to transparent."""
    _ok(_lib.opdk_canvas_clear_transparent(canvas))

_take('opdk_canvas_copy_from', c_uint64, c_uint64)
def canvas_copy_from(canvas, other):
    """Copy another same-size canvas's pixels into this one (marks the whole canvas dirty; the caller uploads). Used for undo: a "base" layer of baked-in edits."""
    _ok(_lib.opdk_canvas_copy_from(canvas, other))

_take('opdk_canvas_extend_edges', c_uint64)
def canvas_extend_edges(canvas):
    """Give every fully transparent pixel next to a visible one the colour of its visible neighbours (it stays transparent). A canvas drawn scaled or between pixels then blends its edges into the right colour instead of a dark fringe."""
    _ok(_lib.opdk_canvas_extend_edges(canvas))

_take('opdk_canvas_fill_capsule', c_uint64, c_double, c_double, c_double, c_double, c_double, c_int32, c_int32, c_int32, c_int32)
def canvas_fill_capsule(canvas, x0, y0, x1, y1, radius, r, g, b, a):
    """Fill a capsule (a line from (x0, y0) to (x1, y1) with round ends, `radius` thick on each side) with a smooth edge, blended into the canvas."""
    _ok(_lib.opdk_canvas_fill_capsule(canvas, x0, y0, x1, y1, radius, r, g, b, a))

_take('opdk_canvas_fill_capsule_options', c_uint64, c_double, c_double, c_double, c_double, c_double, c_int32, c_int32, c_int32, c_int32, c_char_p)
def canvas_fill_capsule_options(canvas, x0, y0, x1, y1, radius, r, g, b, a, options=None):
    _ok(_lib.opdk_canvas_fill_capsule_options(canvas, x0, y0, x1, y1, radius, r, g, b, a, _json(options)))

_take('opdk_canvas_fill_circle', c_uint64, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32)
def canvas_fill_circle(canvas, cx, cy, radius, r, g, b, a):
    """Fill a filled disc (radius in pixels). r,g,b,a are 0-255."""
    _ok(_lib.opdk_canvas_fill_circle(canvas, cx, cy, radius, r, g, b, a))

_take('opdk_canvas_fill_ellipse', c_uint64, c_double, c_double, c_double, c_double, c_int32, c_int32, c_int32, c_int32)
def canvas_fill_ellipse(canvas, x, y, w, h, r, g, b, a):
    """Fill the ellipse inside the box (x, y, w, h) with a smooth edge, blended into the canvas."""
    _ok(_lib.opdk_canvas_fill_ellipse(canvas, x, y, w, h, r, g, b, a))

_take('opdk_canvas_fill_ellipse_options', c_uint64, c_double, c_double, c_double, c_double, c_int32, c_int32, c_int32, c_int32, c_char_p)
def canvas_fill_ellipse_options(canvas, x, y, w, h, r, g, b, a, options=None):
    _ok(_lib.opdk_canvas_fill_ellipse_options(canvas, x, y, w, h, r, g, b, a, _json(options)))

_take('opdk_canvas_fill_polygon', c_uint64, c_char_p, c_int32, c_int32, c_int32, c_int32)
def canvas_fill_polygon(canvas, points, r, g, b, a):
    """Fill a polygon (a flat list {x1, y1, x2, y2, ...}, even-odd rule) with smooth edges, blended into the canvas. Takes the same options as the other shapes except soft."""
    _ok(_lib.opdk_canvas_fill_polygon(canvas, _json(points), r, g, b, a))

_take('opdk_canvas_fill_polygon_options', c_uint64, c_char_p, c_int32, c_int32, c_int32, c_int32, c_char_p)
def canvas_fill_polygon_options(canvas, points, r, g, b, a, options=None):
    _ok(_lib.opdk_canvas_fill_polygon_options(canvas, _json(points), r, g, b, a, _json(options)))

_take('opdk_canvas_fill_rect', c_uint64, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32)
def canvas_fill_rect(canvas, x, y, w, h, r, g, b, a):
    """Fill an axis-aligned rectangle (clipped to the canvas). r,g,b,a are 0-255."""
    _ok(_lib.opdk_canvas_fill_rect(canvas, x, y, w, h, r, g, b, a))

_take('opdk_canvas_fill_round_rect', c_uint64, c_double, c_double, c_double, c_double, c_double, c_int32, c_int32, c_int32, c_int32)
def canvas_fill_round_rect(canvas, x, y, w, h, radius, r, g, b, a):
    """Fill a rounded rectangle with a smooth edge, blended into the canvas (see the options above). The options can also give radii = {topLeft, topRight, bottomRight, bottomLeft} in place of one radius."""
    _ok(_lib.opdk_canvas_fill_round_rect(canvas, x, y, w, h, radius, r, g, b, a))

_take('opdk_canvas_fill_round_rect_options', c_uint64, c_double, c_double, c_double, c_double, c_double, c_int32, c_int32, c_int32, c_int32, c_char_p)
def canvas_fill_round_rect_options(canvas, x, y, w, h, radius, r, g, b, a, options=None):
    _ok(_lib.opdk_canvas_fill_round_rect_options(canvas, x, y, w, h, radius, r, g, b, a, _json(options)))

_take('opdk_canvas_fill_triangle', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_int32, c_int32, c_int32, c_int32)
def canvas_fill_triangle(canvas, x1, y1, x2, y2, x3, y3, r, g, b, a):
    """Fill a triangle with smooth edges, blended into the canvas."""
    _ok(_lib.opdk_canvas_fill_triangle(canvas, x1, y1, x2, y2, x3, y3, r, g, b, a))

_take('opdk_canvas_fill_triangle_options', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_int32, c_int32, c_int32, c_int32, c_char_p)
def canvas_fill_triangle_options(canvas, x1, y1, x2, y2, x3, y3, r, g, b, a, options=None):
    _ok(_lib.opdk_canvas_fill_triangle_options(canvas, x1, y1, x2, y2, x3, y3, r, g, b, a, _json(options)))

_take('opdk_canvas_get_height', c_uint64, POINTER(c_int32))
def canvas_get_height(canvas):
    o0 = c_int32()
    _ok(_lib.opdk_canvas_get_height(canvas, byref(o0)))
    return o0.value

_take('opdk_canvas_get_width', c_uint64, POINTER(c_int32))
def canvas_get_width(canvas):
    o0 = c_int32()
    _ok(_lib.opdk_canvas_get_width(canvas, byref(o0)))
    return o0.value

_take('opdk_canvas_paste_texture', c_uint64, c_uint64, c_int32, c_int32)
def canvas_paste_texture(canvas, tex, x, y):
    """Paste a Texture onto the canvas with its top-left at (x, y), alpha-blended over the existing pixels. Pixels falling outside the canvas are ignored. Reads the texture back from the GPU (one-off cost), so avoid per-frame use."""
    _ok(_lib.opdk_canvas_paste_texture(canvas, tex, x, y))

_take('opdk_canvas_paste_texture_transformed', c_uint64, c_uint64, c_int32, c_int32, c_float, c_float, c_char_p)
def canvas_paste_texture_transformed(canvas, tex, x, y, scale, rotation_deg, anchor):
    """Paste a Texture onto the canvas scaled by scale and rotated by rotationDeg (clockwise)."""
    _ok(_lib.opdk_canvas_paste_texture_transformed(canvas, tex, x, y, scale, rotation_deg, _text(anchor)))

_take('opdk_canvas_set_pixel', c_uint64, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32)
def canvas_set_pixel(canvas, x, y, r, g, b, a):
    """Set one pixel. r,g,b,a are 0-255. Out-of-range coords are ignored."""
    _ok(_lib.opdk_canvas_set_pixel(canvas, x, y, r, g, b, a))

_take('opdk_canvas_stroke_line', c_uint64, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32)
def canvas_stroke_line(canvas, x0, y0, x1, y1, radius, r, g, b, a):
    """Stamp a thick line (a brush stroke) as overlapping discs of the given radius, entirely in C#. One Lua call paints a whole stroke instead of hundreds."""
    _ok(_lib.opdk_canvas_stroke_line(canvas, x0, y0, x1, y1, radius, r, g, b, a))

_take('opdk_canvas_upload', c_uint64)
def canvas_upload(canvas):
    """Push pending pixel edits to the GPU (only the changed region). No-op if clean."""
    _ok(_lib.opdk_canvas_upload(canvas))

_take('opdk_canvas_upload_options', c_uint64, c_char_p)
def canvas_upload_options(canvas, options=None):
    """Upload with options (all optional): extendEdges = true runs ExtendEdges first; release = true then lets go of the CPU copy of the pixels, for a canvas that is drawn but no longer edited (halves its memory)."""
    _ok(_lib.opdk_canvas_upload_options(canvas, _json(options)))

_take('opdk_caps_get_backend', c_uint64, c_char_p, c_int32)
def caps_get_backend(caps):
    return _read(lambda *to: _lib.opdk_caps_get_backend(caps, *to))

_take('opdk_caps_get_compute', c_uint64)
def caps_get_compute(caps):
    return _ok(_lib.opdk_caps_get_compute(caps)) != 0

_take('opdk_caps_get_gpu', c_uint64, c_char_p, c_int32)
def caps_get_gpu(caps):
    return _read(lambda *to: _lib.opdk_caps_get_gpu(caps, *to))

_take('opdk_caps_get_gpu_timer', c_uint64)
def caps_get_gpu_timer(caps):
    return _ok(_lib.opdk_caps_get_gpu_timer(caps)) != 0

_take('opdk_caps_get_hdr', c_uint64)
def caps_get_hdr(caps):
    return _ok(_lib.opdk_caps_get_hdr(caps)) != 0

_take('opdk_caps_get_level', c_uint64, POINTER(c_int32))
def caps_get_level(caps):
    o0 = c_int32()
    _ok(_lib.opdk_caps_get_level(caps, byref(o0)))
    return o0.value

_take('opdk_caps_get_max_texture', c_uint64, POINTER(c_int32))
def caps_get_max_texture(caps):
    o0 = c_int32()
    _ok(_lib.opdk_caps_get_max_texture(caps, byref(o0)))
    return o0.value

_take('opdk_caps_get_ray_effects', c_uint64)
def caps_get_ray_effects(caps):
    return _ok(_lib.opdk_caps_get_ray_effects(caps)) != 0

_take('opdk_caps_get_texture_units', c_uint64, POINTER(c_int32))
def caps_get_texture_units(caps):
    o0 = c_int32()
    _ok(_lib.opdk_caps_get_texture_units(caps, byref(o0)))
    return o0.value

_take('opdk_capsule_collider_get_hsx', c_uint64, POINTER(c_double))
def capsule_collider_get_hsx(capsule_collider):
    o0 = c_double()
    _ok(_lib.opdk_capsule_collider_get_hsx(capsule_collider, byref(o0)))
    return o0.value

_take('opdk_capsule_collider_get_hsy', c_uint64, POINTER(c_double))
def capsule_collider_get_hsy(capsule_collider):
    o0 = c_double()
    _ok(_lib.opdk_capsule_collider_get_hsy(capsule_collider, byref(o0)))
    return o0.value

_take('opdk_capsule_collider_get_hsz', c_uint64, POINTER(c_double))
def capsule_collider_get_hsz(capsule_collider):
    o0 = c_double()
    _ok(_lib.opdk_capsule_collider_get_hsz(capsule_collider, byref(o0)))
    return o0.value

_take('opdk_capsule_collider_get_r', c_uint64, POINTER(c_double))
def capsule_collider_get_r(capsule_collider):
    o0 = c_double()
    _ok(_lib.opdk_capsule_collider_get_r(capsule_collider, byref(o0)))
    return o0.value

_take('opdk_capsule_collider_set_hsx', c_uint64, c_double)
def capsule_collider_set_hsx(capsule_collider, value):
    _ok(_lib.opdk_capsule_collider_set_hsx(capsule_collider, value))

_take('opdk_capsule_collider_set_hsy', c_uint64, c_double)
def capsule_collider_set_hsy(capsule_collider, value):
    _ok(_lib.opdk_capsule_collider_set_hsy(capsule_collider, value))

_take('opdk_capsule_collider_set_hsz', c_uint64, c_double)
def capsule_collider_set_hsz(capsule_collider, value):
    _ok(_lib.opdk_capsule_collider_set_hsz(capsule_collider, value))

_take('opdk_capsule_collider_set_r', c_uint64, c_double)
def capsule_collider_set_r(capsule_collider, value):
    _ok(_lib.opdk_capsule_collider_set_r(capsule_collider, value))

_take('opdk_capture', c_uint64)
def capture(engine):
    """Keeps the picture of the next frame for opdk_captured. Call it before opdk_begin_frame."""
    _ok(_lib.opdk_capture(engine))

_take('opdk_capture_png', c_uint64, c_char_p)
def capture_png(engine, path):
    """Writes the next frame as a new PNG file."""
    _ok(_lib.opdk_capture_png(engine, _text(path)))

_take('opdk_choice_add', c_uint64, c_char_p)
def choice_add(choice, option):
    _ok(_lib.opdk_choice_add(choice, _text(option)))

_take('opdk_choice_clear', c_uint64)
def choice_clear(choice):
    _ok(_lib.opdk_choice_clear(choice))

_take('opdk_choice_get_chosen', c_uint64, c_char_p, c_int32)
def choice_get_chosen(choice):
    """The chosen text."""
    return _read(lambda *to: _lib.opdk_choice_get_chosen(choice, *to))

_take('opdk_choice_get_count', c_uint64, POINTER(c_int32))
def choice_get_count(choice):
    o0 = c_int32()
    _ok(_lib.opdk_choice_get_count(choice, byref(o0)))
    return o0.value

_take('opdk_choice_get_index', c_uint64, POINTER(c_int32))
def choice_get_index(choice):
    """Number of the chosen text, from 0. -1 while there is none."""
    o0 = c_int32()
    _ok(_lib.opdk_choice_get_index(choice, byref(o0)))
    return o0.value

_take('opdk_choice_set_index', c_uint64, c_int32)
def choice_set_index(choice, value):
    """Number of the chosen text, from 0. -1 while there is none."""
    _ok(_lib.opdk_choice_set_index(choice, value))

_take('opdk_clear_clip', c_uint64)
def clear_clip(engine):
    _ok(_lib.opdk_clear_clip(engine))

_take('opdk_clear_view', c_uint64)
def clear_view(engine):
    _ok(_lib.opdk_clear_view(engine))

_take('opdk_clip', c_uint64, c_float, c_float, c_float, c_float)
def clip(engine, x, y, width, height):
    """Cuts off everything outside of this rectangle until opdk_clear_clip."""
    _ok(_lib.opdk_clip(engine, x, y, width, height))

_take('opdk_clipboard', c_uint64, c_char_p, c_int32)
def clipboard(engine):
    """Text of the clipboard."""
    return _read(lambda *to: _lib.opdk_clipboard(engine, *to))

_take('opdk_collider_bound_radius', c_uint64, POINTER(c_double))
def collider_bound_radius(collider):
    o0 = c_double()
    _ok(_lib.opdk_collider_bound_radius(collider, byref(o0)))
    return o0.value

_take('opdk_collider_collide_with', c_uint64, c_char_p)
def collider_collide_with(collider, other=None):
    return _ok(_lib.opdk_collider_collide_with(collider, _json(other))) != 0

_take('opdk_collider_get_cx', c_uint64, POINTER(c_double))
def collider_get_cx(collider):
    o0 = c_double()
    _ok(_lib.opdk_collider_get_cx(collider, byref(o0)))
    return o0.value

_take('opdk_collider_get_cy', c_uint64, POINTER(c_double))
def collider_get_cy(collider):
    o0 = c_double()
    _ok(_lib.opdk_collider_get_cy(collider, byref(o0)))
    return o0.value

_take('opdk_collider_get_cz', c_uint64, POINTER(c_double))
def collider_get_cz(collider):
    o0 = c_double()
    _ok(_lib.opdk_collider_get_cz(collider, byref(o0)))
    return o0.value

_take('opdk_collider_hits_ray', c_uint64, c_uint64)
def collider_hits_ray(collider, r):
    return _ok(_lib.opdk_collider_hits_ray(collider, r)) != 0

_take('opdk_collider_raycast', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_double, POINTER(c_double))
def collider_raycast(collider, ox, oy, oz, dx, dy, dz, max_dist):
    o0 = c_double()
    _ok(_lib.opdk_collider_raycast(collider, ox, oy, oz, dx, dy, dz, max_dist, byref(o0)))
    return o0.value

_take('opdk_collider_raycast_unit', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_double, POINTER(c_double))
def collider_raycast_unit(collider, ox, oy, oz, dx, dy, dz, max_dist):
    o0 = c_double()
    _ok(_lib.opdk_collider_raycast_unit(collider, ox, oy, oz, dx, dy, dz, max_dist, byref(o0)))
    return o0.value

_take('opdk_collider_set_center', c_uint64, c_double, c_double, c_double)
def collider_set_center(collider, x, y, z):
    _ok(_lib.opdk_collider_set_center(collider, x, y, z))

_take('opdk_collider_set_cx', c_uint64, c_double)
def collider_set_cx(collider, value):
    _ok(_lib.opdk_collider_set_cx(collider, value))

_take('opdk_collider_set_cy', c_uint64, c_double)
def collider_set_cy(collider, value):
    _ok(_lib.opdk_collider_set_cy(collider, value))

_take('opdk_collider_set_cz', c_uint64, c_double)
def collider_set_cz(collider, value):
    _ok(_lib.opdk_collider_set_cz(collider, value))

_take('opdk_collider_set_tag', c_uint64, c_char_p)
def collider_set_tag(collider, tag=None):
    _ok(_lib.opdk_collider_set_tag(collider, _json(tag)))

_take('opdk_colliders_box', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, POINTER(c_uint64))
def colliders_box(engine, cx, cy, cz, hx, hy, hz):
    o0 = c_uint64()
    _ok(_lib.opdk_colliders_box(engine, cx, cy, cz, hx, hy, hz, byref(o0)))
    return o0.value

_take('opdk_colliders_capsule', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_double, POINTER(c_uint64))
def colliders_capsule(engine, cx, cy, cz, hsx, hsy, hsz, r):
    o0 = c_uint64()
    _ok(_lib.opdk_colliders_capsule(engine, cx, cy, cz, hsx, hsy, hsz, r, byref(o0)))
    return o0.value

_take('opdk_colliders_capsule_y', c_uint64, c_double, c_double, c_double, c_double, c_double, POINTER(c_uint64))
def colliders_capsule_y(engine, cx, cy, cz, half_height, r):
    o0 = c_uint64()
    _ok(_lib.opdk_colliders_capsule_y(engine, cx, cy, cz, half_height, r, byref(o0)))
    return o0.value

_take('opdk_colliders_ray', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_double, POINTER(c_uint64))
def colliders_ray(engine, ox, oy, oz, dx, dy, dz, len_):
    o0 = c_uint64()
    _ok(_lib.opdk_colliders_ray(engine, ox, oy, oz, dx, dy, dz, len_, byref(o0)))
    return o0.value

_take('opdk_colliders_sphere', c_uint64, c_double, c_double, c_double, c_double, POINTER(c_uint64))
def colliders_sphere(engine, cx, cy, cz, r):
    o0 = c_uint64()
    _ok(_lib.opdk_colliders_sphere(engine, cx, cy, cz, r, byref(o0)))
    return o0.value

_take('opdk_colour_from_hsv', c_float, c_float, c_float, c_float, POINTER(c_uint32))
def colour_from_hsv(h, s, v, cover=1):
    """A colour from hue, saturation, value and cover, each 0 to 1."""
    o0 = c_uint32()
    _ok(_lib.opdk_colour_from_hsv(h, s, v, cover, byref(o0)))
    return o0.value

_take('opdk_colour_lighten', c_uint32, c_float, POINTER(c_uint32))
def colour_lighten(a, amount):
    """Lighter for an amount above 0, up to white at 1. Darker below 0, down to black at -1."""
    o0 = c_uint32()
    _ok(_lib.opdk_colour_lighten(a, amount, byref(o0)))
    return o0.value

_take('opdk_colour_mix', c_uint32, c_uint32, c_float, POINTER(c_uint32))
def colour_mix(a, b, t):
    """The colour between two others: t 0 the first, 1 the second."""
    o0 = c_uint32()
    _ok(_lib.opdk_colour_mix(a, b, t, byref(o0)))
    return o0.value

_take('opdk_colour_saturate', c_uint32, c_float, POINTER(c_uint32))
def colour_saturate(a, factor):
    """Stronger for a factor above 1, 0 is grey."""
    o0 = c_uint32()
    _ok(_lib.opdk_colour_saturate(a, factor, byref(o0)))
    return o0.value

_take('opdk_colour_to_hsv', c_uint32, POINTER(c_float))
def colour_to_hsv(a):
    """Hue, saturation and value of a colour."""
    o0 = (c_float * 3)()
    _ok(_lib.opdk_colour_to_hsv(a, o0))
    return tuple(o0)

_take('opdk_decal_set', c_uint64, c_char_p)
def decal_set(decal, values=None):
    """Several values, all or none."""
    _ok(_lib.opdk_decal_set(decal, _json(values)))

_take('opdk_decal_set_key_value', c_uint64, c_char_p, c_char_p)
def decal_set_key_value(decal, key, value=None):
    """One value. none: back to the default."""
    _ok(_lib.opdk_decal_set_key_value(decal, _text(key), _json(value)))

_take('opdk_draw_circle', c_uint64, c_float, c_float, c_float, c_uint32)
def draw_circle(engine, x, y, radius, colour):
    _ok(_lib.opdk_draw_circle(engine, x, y, radius, colour))

_take('opdk_draw_frame', c_uint64, c_float, c_float, c_float, c_float, c_float, c_uint32)
def draw_frame(engine, x, y, width, height, thickness, colour):
    _ok(_lib.opdk_draw_frame(engine, x, y, width, height, thickness, colour))

_take('opdk_draw_line', c_uint64, c_float, c_float, c_float, c_float, c_float, c_uint32)
def draw_line(engine, x0, y0, x1, y1, thickness, colour):
    _ok(_lib.opdk_draw_line(engine, x0, y0, x1, y1, thickness, colour))

_take('opdk_draw_picture', c_uint64, c_uint64, c_float, c_float)
def draw_picture(engine, picture, x, y):
    """One picture as it is."""
    _ok(_lib.opdk_draw_picture(engine, picture, x, y))

_take('opdk_draw_polygon', c_uint64, POINTER(c_float), c_int32, c_uint32)
def draw_polygon(engine, points, colour):
    """A filled shape without dents: x and y of every point."""
    _ok(_lib.opdk_draw_polygon(engine, (c_float * len(points))(*points), len(points), colour))

_take('opdk_draw_rectangle', c_uint64, c_float, c_float, c_float, c_float, c_uint32)
def draw_rectangle(engine, x, y, width, height, colour):
    _ok(_lib.opdk_draw_rectangle(engine, x, y, width, height, colour))

_take('opdk_draw_ring', c_uint64, c_float, c_float, c_float, c_float, c_uint32)
def draw_ring(engine, x, y, radius, thickness, colour):
    _ok(_lib.opdk_draw_ring(engine, x, y, radius, thickness, colour))

_take('opdk_draw_rounded', c_uint64, c_float, c_float, c_float, c_float, c_float, c_uint32, c_uint32, c_float)
def draw_rounded(engine, x, y, width, height, radius, top, bottom, soft=1):
    """A rectangle with round corners. soft: width of its smooth border, 1 for a clean edge, more for a shadow."""
    _ok(_lib.opdk_draw_rounded(engine, x, y, width, height, radius, top, bottom, soft))

_take('opdk_draw_scene', c_uint64, c_uint64, c_float, c_float)
def draw_scene(engine, scene, x, y):
    """The picture of a 3D scene after opdk_scene_render."""
    _ok(_lib.opdk_draw_scene(engine, scene, x, y))

_take('opdk_draw_text', c_uint64, c_uint64, c_char_p, c_float, c_float, c_uint32, c_uint32, c_char_p, c_float, c_float, c_float)
def draw_text(engine, font, text, x, y, colour, outline, anchor, scale, max_width, angle):
    """Text with an outline (0 in its last two digits: none). anchor: topleft, top, topright, left, center, right, bottomleft, bottom, bottomright. max_width 0: as wide as it is."""
    _ok(_lib.opdk_draw_text(engine, font, _text(text), x, y, colour, outline, _text(anchor), scale, max_width, angle))

_take('opdk_duck', c_uint64, c_char_p, c_double, c_double)
def duck(engine, group, level, seconds=0.35):
    """Moves a volume group to a part of its volume, such as "music" to 0.3 while a message speaks, and with 1 back again."""
    _ok(_lib.opdk_duck(engine, _text(group), level, seconds))

_take('opdk_ease', c_char_p, c_double, POINTER(c_double))
def ease(curve, t):
    """A curve from 0 to 1 at t: "in_quad", "out_back", "inout_sine", "smooth", "linear" ... Shapes: sine, quad, cubic, quart, quint, expo, circ, elastic, back, bounce."""
    o0 = c_double()
    _ok(_lib.opdk_ease(_text(curve), t, byref(o0)))
    return o0.value

_take('opdk_element_focus', c_uint64)
def element_focus(element):
    """Sends the keys to this element. In a window only while it is open."""
    _ok(_lib.opdk_element_focus(element))

_take('opdk_element_get_active', c_uint64)
def element_get_active(element):
    """It and all panels around it are enabled."""
    return _ok(_lib.opdk_element_get_active(element)) != 0

_take('opdk_element_get_changed', c_uint64)
def element_get_changed(element):
    """true in the frame in which the player changed its value."""
    return _ok(_lib.opdk_element_get_changed(element)) != 0

_take('opdk_element_get_clicked', c_uint64)
def element_get_clicked(element):
    """true in the frame in which it was chosen by mouse, key or gamepad."""
    return _ok(_lib.opdk_element_get_clicked(element)) != 0

_take('opdk_element_get_enabled', c_uint64)
def element_get_enabled(element):
    """false: shown weaker and can't be used."""
    return _ok(_lib.opdk_element_get_enabled(element)) != 0

_take('opdk_element_get_focused', c_uint64)
def element_get_focused(element):
    """The keys go to this element."""
    return _ok(_lib.opdk_element_get_focused(element)) != 0

_take('opdk_element_get_glow', c_uint64, POINTER(c_float))
def element_get_glow(element):
    """0 to 1: how far it is lit up by mouse or keys."""
    o0 = c_float()
    _ok(_lib.opdk_element_get_glow(element, byref(o0)))
    return o0.value

_take('opdk_element_get_height', c_uint64, POINTER(c_float))
def element_get_height(element):
    """0: the height of a row."""
    o0 = c_float()
    _ok(_lib.opdk_element_get_height(element, byref(o0)))
    return o0.value

_take('opdk_element_get_hovered', c_uint64)
def element_get_hovered(element):
    """The mouse is on it."""
    return _ok(_lib.opdk_element_get_hovered(element)) != 0

_take('opdk_element_get_kind', c_uint64, c_char_p, c_int32)
def element_get_kind(element):
    """label, button, toggle ...: the name its style values have."""
    return _read(lambda *to: _lib.opdk_element_get_kind(element, *to))

_take('opdk_element_get_name', c_uint64, c_char_p, c_int32)
def element_get_name(element):
    """For the game, not shown."""
    return _read(lambda *to: _lib.opdk_element_get_name(element, *to))

_take('opdk_element_get_text', c_uint64, c_char_p, c_int32)
def element_get_text(element):
    return _read(lambda *to: _lib.opdk_element_get_text(element, *to))

_take('opdk_element_get_visible', c_uint64)
def element_get_visible(element):
    return _ok(_lib.opdk_element_get_visible(element)) != 0

_take('opdk_element_get_width', c_uint64, POINTER(c_float))
def element_get_width(element):
    """0: as wide as its content, or as its panel in a column."""
    o0 = c_float()
    _ok(_lib.opdk_element_get_width(element, byref(o0)))
    return o0.value

_take('opdk_element_get_x', c_uint64, POINTER(c_float))
def element_get_x(element):
    o0 = c_float()
    _ok(_lib.opdk_element_get_x(element, byref(o0)))
    return o0.value

_take('opdk_element_get_y', c_uint64, POINTER(c_float))
def element_get_y(element):
    o0 = c_float()
    _ok(_lib.opdk_element_get_y(element, byref(o0)))
    return o0.value

_take('opdk_element_remove', c_uint64)
def element_remove(element):
    """Takes it out of its panel for good."""
    _ok(_lib.opdk_element_remove(element))

_take('opdk_element_set_enabled', c_uint64, c_int32)
def element_set_enabled(element, value):
    """false: shown weaker and can't be used."""
    _ok(_lib.opdk_element_set_enabled(element, value))

_take('opdk_element_set_height', c_uint64, c_float)
def element_set_height(element, value):
    """0: the height of a row."""
    _ok(_lib.opdk_element_set_height(element, value))

_take('opdk_element_set_name', c_uint64, c_char_p)
def element_set_name(element, value):
    """For the game, not shown."""
    _ok(_lib.opdk_element_set_name(element, _text(value)))

_take('opdk_element_set_style', c_uint64, c_char_p, c_char_p)
def element_set_style(element, name, value):
    """A style value of this element alone, such as "fill", "#AA3344"."""
    _ok(_lib.opdk_element_set_style(element, _text(name), _text(value)))

_take('opdk_element_set_text', c_uint64, c_char_p)
def element_set_text(element, value):
    _ok(_lib.opdk_element_set_text(element, _text(value)))

_take('opdk_element_set_visible', c_uint64, c_int32)
def element_set_visible(element, value):
    _ok(_lib.opdk_element_set_visible(element, value))

_take('opdk_element_set_width', c_uint64, c_float)
def element_set_width(element, value):
    """0: as wide as its content, or as its panel in a column."""
    _ok(_lib.opdk_element_set_width(element, value))

_take('opdk_element_set_x', c_uint64, c_float)
def element_set_x(element, value):
    _ok(_lib.opdk_element_set_x(element, value))

_take('opdk_element_set_y', c_uint64, c_float)
def element_set_y(element, value):
    _ok(_lib.opdk_element_set_y(element, value))

_take('opdk_element_size', c_uint64, c_char_p, POINTER(c_float))
def element_size(element, name):
    """A number of its style."""
    o0 = c_float()
    _ok(_lib.opdk_element_size(element, _text(name), byref(o0)))
    return o0.value

_take('opdk_element_word', c_uint64, c_char_p, c_char_p, c_int32)
def element_word(element, name):
    """A text of its style."""
    return _read(lambda *to: _lib.opdk_element_word(element, _text(name), *to))

_take('opdk_emitter_clear', c_uint64)
def emitter_clear(emitter):
    """Removes the live particles."""
    _ok(_lib.opdk_emitter_clear(emitter))

_take('opdk_emitter_emit', c_uint64, c_int32)
def emitter_emit(emitter, count):
    """Particles at once, times the share."""
    _ok(_lib.opdk_emitter_emit(emitter, count))

_take('opdk_emitter_get_count', c_uint64, POINTER(c_int32))
def emitter_get_count(emitter):
    """Live particles."""
    o0 = c_int32()
    _ok(_lib.opdk_emitter_get_count(emitter, byref(o0)))
    return o0.value

_take('opdk_emitter_get_running', c_uint64)
def emitter_get_running(emitter):
    """Whether more particles will come."""
    return _ok(_lib.opdk_emitter_get_running(emitter)) != 0

_take('opdk_emitter_move_to', c_uint64, c_double, c_double, c_double)
def emitter_move_to(emitter, x, y, z):
    """The place, without a table."""
    _ok(_lib.opdk_emitter_move_to(emitter, x, y, z))

_take('opdk_emitter_set', c_uint64, c_char_p)
def emitter_set(emitter, values=None):
    """Several values, all or none."""
    _ok(_lib.opdk_emitter_set(emitter, _json(values)))

_take('opdk_emitter_set_key_value', c_uint64, c_char_p, c_char_p)
def emitter_set_key_value(emitter, key, value=None):
    """One value. none: back to the default."""
    _ok(_lib.opdk_emitter_set_key_value(emitter, _text(key), _json(value)))

_take('opdk_emitter_start', c_uint64)
def emitter_start(emitter):
    """From the beginning: clock, bursts, prewarm. Live particles stay."""
    _ok(_lib.opdk_emitter_start(emitter))

_take('opdk_emitter_stop', c_uint64)
def emitter_stop(emitter):
    """No new particles. The live ones go on."""
    _ok(_lib.opdk_emitter_stop(emitter))

_take('opdk_emitter_update', c_uint64, c_double)
def emitter_update(emitter, dt):
    """Moves on by dt seconds, at most one."""
    _ok(_lib.opdk_emitter_update(emitter, dt))

_take('opdk_end_frame', c_uint64)
def end_frame(engine):
    """Shows what was drawn since opdk_begin_frame."""
    _ok(_lib.opdk_end_frame(engine))

_take('opdk_event_text', c_uint64, c_char_p, c_int32)
def event_text(engine):
    return _read(lambda *to: _lib.opdk_event_text(engine, *to))

_take('opdk_feed_key', c_uint64, c_char_p, c_int32)
def feed_key(engine, name, down):
    """Input of a program with its own window, or none: key, mouse, button, wheel and text."""
    _ok(_lib.opdk_feed_key(engine, _text(name), down))

_take('opdk_feed_mouse', c_uint64, c_float, c_float)
def feed_mouse(engine, x, y):
    _ok(_lib.opdk_feed_mouse(engine, x, y))

_take('opdk_feed_mouse_button', c_uint64, c_char_p, c_int32)
def feed_mouse_button(engine, name, down):
    _ok(_lib.opdk_feed_mouse_button(engine, _text(name), down))

_take('opdk_feed_text', c_uint64, c_char_p)
def feed_text(engine, text):
    _ok(_lib.opdk_feed_text(engine, _text(text)))

_take('opdk_feed_wheel', c_uint64, c_float, c_float)
def feed_wheel(engine, x, y):
    _ok(_lib.opdk_feed_wheel(engine, x, y))

_take('opdk_file_exists', c_uint64, c_char_p)
def file_exists(engine, file):
    return _ok(_lib.opdk_file_exists(engine, _text(file))) != 0

_take('opdk_fog_move_to', c_uint64, c_double, c_double, c_double)
def fog_move_to(fog, x, y, z):
    """The centre."""
    _ok(_lib.opdk_fog_move_to(fog, x, y, z))

_take('opdk_fog_set', c_uint64, c_char_p)
def fog_set(fog, values=None):
    """Several values, all or none."""
    _ok(_lib.opdk_fog_set(fog, _json(values)))

_take('opdk_fog_set_key_value', c_uint64, c_char_p, c_char_p)
def fog_set_key_value(fog, key, value=None):
    """One value. none: back to the default."""
    _ok(_lib.opdk_fog_set_key_value(fog, _text(key), _json(value)))

_take('opdk_font_create', c_uint64, c_int32, c_char_p, POINTER(c_uint64))
def font_create(engine, size, styles):
    """The built-in font in a size. styles: "", "bold", "italic" or both with a space."""
    o0 = c_uint64()
    _ok(_lib.opdk_font_create(engine, size, _text(styles), byref(o0)))
    return o0.value

_take('opdk_font_load', c_uint64, c_char_p, c_int32, c_char_p, POINTER(c_uint64))
def font_load(engine, file, size, styles):
    """A font file of the asset folder in a size, or the built-in font for "". styles as for opdk_font_create."""
    o0 = c_uint64()
    _ok(_lib.opdk_font_load(engine, _text(file), size, _text(styles), byref(o0)))
    return o0.value

_take('opdk_font_measure', c_uint64, c_char_p, POINTER(c_double), POINTER(c_double))
def font_measure(font, text):
    """Width of a text and height of one line at scale 1."""
    o0 = c_double()
    o1 = c_double()
    _ok(_lib.opdk_font_measure(font, _text(text), byref(o0), byref(o1)))
    return o0.value, o1.value

_take('opdk_frames_per_second', c_uint64)
def frames_per_second(engine):
    """Frames of the last second."""
    return _ok(_lib.opdk_frames_per_second(engine))

_take('opdk_graph_add_edge', c_uint64, c_int32, c_int32, c_double, c_double, c_double, c_double)
def graph_add_edge(graph, a, b, w, px, py, pz):
    _ok(_lib.opdk_graph_add_edge(graph, a, b, w, px, py, pz))

_take('opdk_graph_add_node', c_uint64, c_double, c_double, c_double, POINTER(c_int32))
def graph_add_node(graph, x, y, z):
    o0 = c_int32()
    _ok(_lib.opdk_graph_add_node(graph, x, y, z, byref(o0)))
    return o0.value

_take('opdk_graph_clear', c_uint64)
def graph_clear(graph):
    _ok(_lib.opdk_graph_clear(graph))

_take('opdk_graph_find_path', c_uint64, c_int32, c_int32, c_double, c_double, c_double, POINTER(c_uint64))
def graph_find_path(graph, start, goal, goal_x, goal_y, goal_z):
    o0 = c_uint64()
    _ok(_lib.opdk_graph_find_path(graph, start, goal, goal_x, goal_y, goal_z, byref(o0)))
    return o0.value

_take('opdk_graph_link', c_uint64, c_int32, c_int32, c_double, c_double, c_double, c_double)
def graph_link(graph, a, b, w, px, py, pz):
    _ok(_lib.opdk_graph_link(graph, a, b, w, px, py, pz))

_take('opdk_graph_nearest_node', c_uint64, c_double, c_double, c_double, POINTER(c_int32))
def graph_nearest_node(graph, x, y, z):
    o0 = c_int32()
    _ok(_lib.opdk_graph_nearest_node(graph, x, y, z, byref(o0)))
    return o0.value

_take('opdk_graph_node_count', c_uint64, POINTER(c_int32))
def graph_node_count(graph):
    o0 = c_int32()
    _ok(_lib.opdk_graph_node_count(graph, byref(o0)))
    return o0.value

_take('opdk_graphics', c_uint64, POINTER(c_uint64))
def graphics(engine):
    """What the graphics card and driver can do."""
    o0 = c_uint64()
    _ok(_lib.opdk_graphics(engine, byref(o0)))
    return o0.value

_take('opdk_has_video', c_uint64)
def has_video(engine):
    """1 when this library can play videos."""
    return _ok(_lib.opdk_has_video(engine)) != 0

_take('opdk_heightfield_at', c_uint64, c_int32, c_int32, POINTER(c_double))
def heightfield_at(heightfield, ix, iz):
    o0 = c_double()
    _ok(_lib.opdk_heightfield_at(heightfield, ix, iz, byref(o0)))
    return o0.value

_take('opdk_heightfield_h', c_uint64, POINTER(c_int32))
def heightfield_h(heightfield):
    o0 = c_int32()
    _ok(_lib.opdk_heightfield_h(heightfield, byref(o0)))
    return o0.value

_take('opdk_heightfield_release', c_uint64)
def heightfield_release(heightfield):
    """Deterministically drop the sample buffer (map unload) — a 401² field is ~320 KB of ushorts that would otherwise wait on two GC generations across the NLua boundary. At/Sample return 0 afterwards."""
    _ok(_lib.opdk_heightfield_release(heightfield))

_take('opdk_heightfield_sample', c_uint64, c_double, c_double, POINTER(c_double))
def heightfield_sample(heightfield, fx, fz):
    o0 = c_double()
    _ok(_lib.opdk_heightfield_sample(heightfield, fx, fz, byref(o0)))
    return o0.value

_take('opdk_heightfield_w', c_uint64, POINTER(c_int32))
def heightfield_w(heightfield):
    o0 = c_int32()
    _ok(_lib.opdk_heightfield_w(heightfield, byref(o0)))
    return o0.value

_take('opdk_heightmaps_build_terrain', c_uint64, c_uint64, c_int32, c_uint64, c_uint64, c_uint64, c_int32, c_int32, c_double, c_double, c_double, c_int32, c_int32, c_int32, c_int32, c_double, c_double, POINTER(c_int32))
def heightmaps_build_terrain(engine, scene, floor_obj, phys, hf, splat, w, h, min_y, max_y, cell_size, tex1, tex2, tex3, tex4, grass_density, grass_clump):
    """Bulk terrain emission — the WHOLE heightfield mesh + physics + grass in ONE call."""
    o0 = c_int32()
    _ok(_lib.opdk_heightmaps_build_terrain(engine, scene, floor_obj, phys, hf, splat, w, h, min_y, max_y, cell_size, tex1, tex2, tex3, tex4, grass_density, grass_clump, byref(o0)))
    return o0.value

_take('opdk_heightmaps_load', c_uint64, c_char_p, c_int32, c_int32, POINTER(c_uint64))
def heightmaps_load(engine, rel_path, w, h):
    """Load a raw little-endian uint16 row-major heightfield (w×h samples). Returns an empty (flat zero) field on any error so a broken map renders flat instead of crashing the stage."""
    o0 = c_uint64()
    _ok(_lib.opdk_heightmaps_load(engine, _text(rel_path), w, h, byref(o0)))
    return o0.value

_take('opdk_heightmaps_load_splat', c_uint64, c_char_p, POINTER(c_uint64))
def heightmaps_load_splat(engine, rel_path):
    """Load a splat image (RGBA PNG) as per-texel DOMINANT layer indices: R→1, G→2, B→3, A→4 (terrain.lua's layer order). Returns a flat all-layer-1 map on any error."""
    o0 = c_uint64()
    _ok(_lib.opdk_heightmaps_load_splat(engine, _text(rel_path), byref(o0)))
    return o0.value

_take('opdk_image_get_picture', c_uint64, POINTER(c_uint64))
def image_get_picture(image):
    o0 = c_uint64()
    _ok(_lib.opdk_image_get_picture(image, byref(o0)))
    return o0.value

_take('opdk_image_set_picture', c_uint64, c_uint64)
def image_set_picture(image, value):
    _ok(_lib.opdk_image_set_picture(image, value))

_take('opdk_impostor_get_material', c_uint64, POINTER(c_uint64))
def impostor_get_material(impostor):
    """Material of the quad."""
    o0 = c_uint64()
    _ok(_lib.opdk_impostor_get_material(impostor, byref(o0)))
    return o0.value

_take('opdk_impostor_get_ready', c_uint64)
def impostor_get_ready(impostor):
    """The pictures are there."""
    return _ok(_lib.opdk_impostor_get_ready(impostor)) != 0

_take('opdk_impostor_get_size', c_uint64, POINTER(c_int32))
def impostor_get_size(impostor):
    """Side of the atlas in pixels."""
    o0 = c_int32()
    _ok(_lib.opdk_impostor_get_size(impostor, byref(o0)))
    return o0.value

_take('opdk_impostor_get_views', c_uint64, POINTER(c_int32))
def impostor_get_views(impostor):
    """Views per side of the atlas."""
    o0 = c_int32()
    _ok(_lib.opdk_impostor_get_views(impostor, byref(o0)))
    return o0.value

_take('opdk_impostor_redraw', c_uint64)
def impostor_redraw(impostor):
    """Draws the pictures again, after a change of the mesh or its material."""
    _ok(_lib.opdk_impostor_redraw(impostor))

_take('opdk_key', c_uint64, c_char_p)
def key(engine, name):
    """Bits of a key or button: 1 it is down, 2 it went down this frame, 4 it was let go this frame."""
    return _ok(_lib.opdk_key(engine, _text(name)))

_take('opdk_label_get_side', c_uint64, c_char_p, c_int32)
def label_get_side(label):
    """left, center or right."""
    return _read(lambda *to: _lib.opdk_label_get_side(label, *to))

_take('opdk_label_set_side', c_uint64, c_char_p)
def label_set_side(label, value):
    """left, center or right."""
    _ok(_lib.opdk_label_set_side(label, _text(value)))

_take('opdk_language', c_uint64, c_char_p, c_int32)
def language(engine):
    """The language in use, "en" for example."""
    return _read(lambda *to: _lib.opdk_language(engine, *to))

_take('opdk_language_file', c_uint64, c_char_p, c_char_p, c_int32)
def language_file(engine, file):
    """The variant of a file for the language in use, "title_fr.png" for "title.png", or the name itself."""
    return _read(lambda *to: _lib.opdk_language_file(engine, _text(file), *to))

_take('opdk_languages', c_uint64, c_char_p, c_int32)
def languages(engine):
    """Every language with texts, with spaces between them."""
    return _read(lambda *to: _lib.opdk_languages(engine, *to))

_take('opdk_light_set', c_uint64, c_char_p)
def light_set(light, values=None):
    """Several values, all or none."""
    _ok(_lib.opdk_light_set(light, _json(values)))

_take('opdk_light_set_key_value', c_uint64, c_char_p, c_char_p)
def light_set_key_value(light, key, value=None):
    """One value. none: back to the default."""
    _ok(_lib.opdk_light_set_key_value(light, _text(key), _json(value)))

_take('opdk_list_add', c_uint64, c_char_p)
def list_add(list, row):
    _ok(_lib.opdk_list_add(list, _text(row)))

_take('opdk_list_clear', c_uint64)
def list_clear(list):
    _ok(_lib.opdk_list_clear(list))

_take('opdk_list_get_count', c_uint64, POINTER(c_int32))
def list_get_count(list):
    o0 = c_int32()
    _ok(_lib.opdk_list_get_count(list, byref(o0)))
    return o0.value

_take('opdk_list_get_index', c_uint64, POINTER(c_int32))
def list_get_index(list):
    """Number of the marked row from 0, -1 for none."""
    o0 = c_int32()
    _ok(_lib.opdk_list_get_index(list, byref(o0)))
    return o0.value

_take('opdk_list_remove_row', c_uint64, c_int32)
def list_remove_row(list, index):
    _ok(_lib.opdk_list_remove_row(list, index))

_take('opdk_list_row', c_uint64, c_int32, c_char_p, c_int32)
def list_row(list, index):
    return _read(lambda *to: _lib.opdk_list_row(list, index, *to))

_take('opdk_list_set_index', c_uint64, c_int32)
def list_set_index(list, value):
    """Number of the marked row from 0, -1 for none."""
    _ok(_lib.opdk_list_set_index(list, value))

_take('opdk_list_set_row', c_uint64, c_int32, c_char_p)
def list_set_row(list, index, text):
    _ok(_lib.opdk_list_set_row(list, index, _text(text)))

_take('opdk_lock_mouse', c_uint64, c_int32)
def lock_mouse(engine, on):
    """1 hides the mouse and keeps it in the window."""
    _ok(_lib.opdk_lock_mouse(engine, on))

_take('opdk_material_get', c_uint64, c_char_p, c_char_p, c_int32)
def material_get(material, key):
    """The value now. A colour gives three numbers, a map its texture id, none = none."""
    return json.loads(_read(lambda *to: _lib.opdk_material_get(material, _text(key), *to)))

_take('opdk_material_set', c_uint64, c_char_p)
def material_set(material, values=None):
    """Several values, all or none."""
    _ok(_lib.opdk_material_set(material, _json(values)))

_take('opdk_material_set_code', c_uint64, c_char_p, c_char_p)
def material_set_code(material, slot, glsl):
    """GLSL for "position", "surface", "light", "output" or "globals". "" removes it."""
    _ok(_lib.opdk_material_set_code(material, _text(slot), _text(glsl)))

_take('opdk_material_set_key_value', c_uint64, c_char_p, c_char_p)
def material_set_key_value(material, key, value=None):
    """One value, live. none: back to the default. Also a name of params or textures."""
    _ok(_lib.opdk_material_set_key_value(material, _text(key), _json(value)))

_take('opdk_menu', c_uint64, c_char_p)
def menu(engine, way):
    """1 when a key for menus was pressed, or is held long enough to count again: left, right, up, down, accept, cancel, next, previous. opdk_bind gives them other keys as ui_left and so on."""
    return _ok(_lib.opdk_menu(engine, _text(way))) != 0

_take('opdk_mesh_build_collider', c_uint64, c_uint64, c_double, c_double, c_double, c_double, c_double)
def mesh_build_collider(mesh, mc, x, y, z, yaw_deg, scale):
    """Add the triangles, placed as a model, to a collider."""
    _ok(_lib.opdk_mesh_build_collider(mesh, mc, x, y, z, yaw_deg, scale))

_take('opdk_mesh_collider_add_quad', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double)
def mesh_collider_add_quad(mesh_collider, ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz):
    _ok(_lib.opdk_mesh_collider_add_quad(mesh_collider, ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz))

_take('opdk_mesh_collider_add_to_world', c_uint64, c_uint64)
def mesh_collider_add_to_world(mesh_collider, w):
    _ok(_lib.opdk_mesh_collider_add_to_world(mesh_collider, w))

_take('opdk_mesh_collider_add_tri', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double)
def mesh_collider_add_tri(mesh_collider, ax, ay, az, bx, by, bz, cx, cy, cz):
    _ok(_lib.opdk_mesh_collider_add_tri(mesh_collider, ax, ay, az, bx, by, bz, cx, cy, cz))

_take('opdk_mesh_collider_clear', c_uint64)
def mesh_collider_clear(mesh_collider):
    _ok(_lib.opdk_mesh_collider_clear(mesh_collider))

_take('opdk_mesh_collider_tri_count', c_uint64, POINTER(c_int32))
def mesh_collider_tri_count(mesh_collider):
    o0 = c_int32()
    _ok(_lib.opdk_mesh_collider_tri_count(mesh_collider, byref(o0)))
    return o0.value

_take('opdk_mesh_get_bounds', c_uint64, POINTER(c_double))
def mesh_get_bounds(mesh):
    """minX, minY, minZ, maxX, maxY, maxZ; zeros before the mesh is complete."""
    o0 = (c_double * 6)()
    _ok(_lib.opdk_mesh_get_bounds(mesh, o0))
    return tuple(o0)

_take('opdk_mesh_get_count', c_uint64, POINTER(c_int32))
def mesh_get_count(mesh):
    o0 = c_int32()
    _ok(_lib.opdk_mesh_get_count(mesh, byref(o0)))
    return o0.value

_take('opdk_mesh_get_triangles', c_uint64, POINTER(c_int32))
def mesh_get_triangles(mesh):
    o0 = c_int32()
    _ok(_lib.opdk_mesh_get_triangles(mesh, byref(o0)))
    return o0.value

_take('opdk_mesh_set_indices', c_uint64, c_char_p, c_int32)
def mesh_set_indices(mesh, bytes_):
    """Little-endian 32-bit indices, three per triangle, counted from 0."""
    _ok(_lib.opdk_mesh_set_indices(mesh, bytes(bytes_), len(bytes_)))

_take('opdk_mesh_set_vertices', c_uint64, c_char_p, c_int32)
def mesh_set_vertices(mesh, bytes_):
    """Little-endian vertices for the whole mesh."""
    _ok(_lib.opdk_mesh_set_vertices(mesh, bytes(bytes_), len(bytes_)))

_take('opdk_mesh_set_vertices_from', c_uint64, c_char_p, c_int32, c_double)
def mesh_set_vertices_from(mesh, bytes_, from_):
    """Little-endian vertices from vertex from on, counted from 0."""
    _ok(_lib.opdk_mesh_set_vertices_from(mesh, bytes(bytes_), len(bytes_), from_))

_take('opdk_model_anim_count', c_uint64, POINTER(c_int32))
def model_anim_count(model):
    """Number of animations (0 for a static model)."""
    o0 = c_int32()
    _ok(_lib.opdk_model_anim_count(model, byref(o0)))
    return o0.value

_take('opdk_model_anim_name', c_uint64, c_int32, c_char_p, c_int32)
def model_anim_name(model, i):
    """Name of animation i (empty if none)."""
    return _read(lambda *to: _lib.opdk_model_anim_name(model, i, *to))

_take('opdk_model_build_collider', c_uint64, c_uint64, c_double, c_double, c_double, c_double, c_double)
def model_build_collider(model, mc, x, y, z, yaw_deg, scale):
    """Bake the bind-pose triangles, placed at the given world transform, into a MeshCollider (feed it to PhysicsWorld:AddMesh between BeginStatic/EndStatic)."""
    _ok(_lib.opdk_model_build_collider(model, mc, x, y, z, yaw_deg, scale))

_take('opdk_model_clear_part_objects', c_uint64)
def model_clear_part_objects(model):
    """Drop ALL part→object routing."""
    _ok(_lib.opdk_model_clear_part_objects(model))

_take('opdk_model_duration', c_uint64, c_int32, POINTER(c_double))
def model_duration(model, i):
    """Duration in seconds of animation i (0 if none)."""
    o0 = c_double()
    _ok(_lib.opdk_model_duration(model, i, byref(o0)))
    return o0.value

_take('opdk_model_get_bounds', c_uint64, POINTER(c_double))
def model_get_bounds(model):
    """Model-space bind-pose AABB (for auto box colliders / placement bounds)."""
    o0 = (c_double * 6)()
    _ok(_lib.opdk_model_get_bounds(model, o0))
    return tuple(o0)

_take('opdk_model_get_smooth_shading', c_uint64)
def model_get_smooth_shading(model):
    """Whether smooth shading is on (see System)."""
    return _ok(_lib.opdk_model_get_smooth_shading(model)) != 0

_take('opdk_model_joint_count', c_uint64, POINTER(c_int32))
def model_joint_count(model):
    """Number of skin joints (0 without a skin)."""
    o0 = c_int32()
    _ok(_lib.opdk_model_joint_count(model, byref(o0)))
    return o0.value

_take('opdk_model_joint_matrix', c_uint64, c_int32, c_double, c_int32, POINTER(c_double))
def model_joint_matrix(model, anim, time, j):
    """Matrix of joint j in model space at a clip and time (-1: at rest), 16 numbers row by row as for ObjSetTransform16."""
    o0 = (c_double * 16)()
    _ok(_lib.opdk_model_joint_matrix(model, anim, time, j, o0))
    return tuple(o0)

_take('opdk_model_joint_name', c_uint64, c_int32, c_char_p, c_int32)
def model_joint_name(model, j):
    """The glTF node name of joint j (0-based), or ""."""
    return _read(lambda *to: _lib.opdk_model_joint_name(model, j, *to))

_take('opdk_model_joint_parent', c_uint64, c_int32, POINTER(c_int32))
def model_joint_parent(model, j):
    """The joint that is joint j's nearest joint ancestor, or -1."""
    o0 = c_int32()
    _ok(_lib.opdk_model_joint_parent(model, j, byref(o0)))
    return o0.value

_take('opdk_model_joint_position', c_uint64, c_int32, c_double, c_int32, POINTER(c_double))
def model_joint_position(model, anim, time, j):
    """Where joint j is in model space (scale 1) at animation anim and time (-1: the bind pose)."""
    o0 = (c_double * 3)()
    _ok(_lib.opdk_model_joint_position(model, anim, time, j, o0))
    return tuple(o0)

_take('opdk_model_light_get_b', c_uint64, POINTER(c_double))
def model_light_get_b(model_light):
    o0 = c_double()
    _ok(_lib.opdk_model_light_get_b(model_light, byref(o0)))
    return o0.value

_take('opdk_model_light_get_dx', c_uint64, POINTER(c_double))
def model_light_get_dx(model_light):
    o0 = c_double()
    _ok(_lib.opdk_model_light_get_dx(model_light, byref(o0)))
    return o0.value

_take('opdk_model_light_get_dy', c_uint64, POINTER(c_double))
def model_light_get_dy(model_light):
    o0 = c_double()
    _ok(_lib.opdk_model_light_get_dy(model_light, byref(o0)))
    return o0.value

_take('opdk_model_light_get_dz', c_uint64, POINTER(c_double))
def model_light_get_dz(model_light):
    o0 = c_double()
    _ok(_lib.opdk_model_light_get_dz(model_light, byref(o0)))
    return o0.value

_take('opdk_model_light_get_g', c_uint64, POINTER(c_double))
def model_light_get_g(model_light):
    o0 = c_double()
    _ok(_lib.opdk_model_light_get_g(model_light, byref(o0)))
    return o0.value

_take('opdk_model_light_get_inner', c_uint64, POINTER(c_double))
def model_light_get_inner(model_light):
    o0 = c_double()
    _ok(_lib.opdk_model_light_get_inner(model_light, byref(o0)))
    return o0.value

_take('opdk_model_light_get_intensity', c_uint64, POINTER(c_double))
def model_light_get_intensity(model_light):
    o0 = c_double()
    _ok(_lib.opdk_model_light_get_intensity(model_light, byref(o0)))
    return o0.value

_take('opdk_model_light_get_name', c_uint64, c_char_p, c_int32)
def model_light_get_name(model_light):
    return _read(lambda *to: _lib.opdk_model_light_get_name(model_light, *to))

_take('opdk_model_light_get_node', c_uint64, POINTER(c_int32))
def model_light_get_node(model_light):
    o0 = c_int32()
    _ok(_lib.opdk_model_light_get_node(model_light, byref(o0)))
    return o0.value

_take('opdk_model_light_get_outer', c_uint64, POINTER(c_double))
def model_light_get_outer(model_light):
    o0 = c_double()
    _ok(_lib.opdk_model_light_get_outer(model_light, byref(o0)))
    return o0.value

_take('opdk_model_light_get_r', c_uint64, POINTER(c_double))
def model_light_get_r(model_light):
    o0 = c_double()
    _ok(_lib.opdk_model_light_get_r(model_light, byref(o0)))
    return o0.value

_take('opdk_model_light_get_range', c_uint64, POINTER(c_double))
def model_light_get_range(model_light):
    o0 = c_double()
    _ok(_lib.opdk_model_light_get_range(model_light, byref(o0)))
    return o0.value

_take('opdk_model_light_get_type', c_uint64, c_char_p, c_int32)
def model_light_get_type(model_light):
    return _read(lambda *to: _lib.opdk_model_light_get_type(model_light, *to))

_take('opdk_model_light_get_x', c_uint64, POINTER(c_double))
def model_light_get_x(model_light):
    o0 = c_double()
    _ok(_lib.opdk_model_light_get_x(model_light, byref(o0)))
    return o0.value

_take('opdk_model_light_get_y', c_uint64, POINTER(c_double))
def model_light_get_y(model_light):
    o0 = c_double()
    _ok(_lib.opdk_model_light_get_y(model_light, byref(o0)))
    return o0.value

_take('opdk_model_light_get_z', c_uint64, POINTER(c_double))
def model_light_get_z(model_light):
    o0 = c_double()
    _ok(_lib.opdk_model_light_get_z(model_light, byref(o0)))
    return o0.value

_take('opdk_model_load', c_uint64, c_char_p, c_char_p, POINTER(c_uint64))
def model_load(engine, file, options=None):
    """Loads a model of the asset folder (glTF, GLB or OBJ). options_json may be NULL."""
    o0 = c_uint64()
    _ok(_lib.opdk_model_load(engine, _text(file), _json(options), byref(o0)))
    return o0.value

_take('opdk_model_material_count', c_uint64, POINTER(c_int32))
def model_material_count(model):
    o0 = c_int32()
    _ok(_lib.opdk_model_material_count(model, byref(o0)))
    return o0.value

_take('opdk_model_material_emissive', c_uint64, c_int32, POINTER(c_double))
def model_material_emissive(model, mat):
    """glTF emissiveFactor of a material (0,0,0 when none) — lets stages auto-mark glowing parts."""
    o0 = (c_double * 3)()
    _ok(_lib.opdk_model_material_emissive(model, mat, o0))
    return tuple(o0)

_take('opdk_model_material_get_a', c_uint64, POINTER(c_double))
def model_material_get_a(model_material):
    o0 = c_double()
    _ok(_lib.opdk_model_material_get_a(model_material, byref(o0)))
    return o0.value

_take('opdk_model_material_get_alpha', c_uint64, c_char_p, c_int32)
def model_material_get_alpha(model_material):
    return _read(lambda *to: _lib.opdk_model_material_get_alpha(model_material, *to))

_take('opdk_model_material_get_b', c_uint64, POINTER(c_double))
def model_material_get_b(model_material):
    o0 = c_double()
    _ok(_lib.opdk_model_material_get_b(model_material, byref(o0)))
    return o0.value

_take('opdk_model_material_get_base_map', c_uint64)
def model_material_get_base_map(model_material):
    return _ok(_lib.opdk_model_material_get_base_map(model_material)) != 0

_take('opdk_model_material_get_cutoff', c_uint64, POINTER(c_double))
def model_material_get_cutoff(model_material):
    o0 = c_double()
    _ok(_lib.opdk_model_material_get_cutoff(model_material, byref(o0)))
    return o0.value

_take('opdk_model_material_get_double_sided', c_uint64)
def model_material_get_double_sided(model_material):
    return _ok(_lib.opdk_model_material_get_double_sided(model_material)) != 0

_take('opdk_model_material_get_emissive_b', c_uint64, POINTER(c_double))
def model_material_get_emissive_b(model_material):
    o0 = c_double()
    _ok(_lib.opdk_model_material_get_emissive_b(model_material, byref(o0)))
    return o0.value

_take('opdk_model_material_get_emissive_g', c_uint64, POINTER(c_double))
def model_material_get_emissive_g(model_material):
    o0 = c_double()
    _ok(_lib.opdk_model_material_get_emissive_g(model_material, byref(o0)))
    return o0.value

_take('opdk_model_material_get_emissive_map', c_uint64)
def model_material_get_emissive_map(model_material):
    return _ok(_lib.opdk_model_material_get_emissive_map(model_material)) != 0

_take('opdk_model_material_get_emissive_r', c_uint64, POINTER(c_double))
def model_material_get_emissive_r(model_material):
    o0 = c_double()
    _ok(_lib.opdk_model_material_get_emissive_r(model_material, byref(o0)))
    return o0.value

_take('opdk_model_material_get_emissive_strength', c_uint64, POINTER(c_double))
def model_material_get_emissive_strength(model_material):
    o0 = c_double()
    _ok(_lib.opdk_model_material_get_emissive_strength(model_material, byref(o0)))
    return o0.value

_take('opdk_model_material_get_g', c_uint64, POINTER(c_double))
def model_material_get_g(model_material):
    o0 = c_double()
    _ok(_lib.opdk_model_material_get_g(model_material, byref(o0)))
    return o0.value

_take('opdk_model_material_get_metal', c_uint64, POINTER(c_double))
def model_material_get_metal(model_material):
    o0 = c_double()
    _ok(_lib.opdk_model_material_get_metal(model_material, byref(o0)))
    return o0.value

_take('opdk_model_material_get_name', c_uint64, c_char_p, c_int32)
def model_material_get_name(model_material):
    return _read(lambda *to: _lib.opdk_model_material_get_name(model_material, *to))

_take('opdk_model_material_get_normal_map', c_uint64)
def model_material_get_normal_map(model_material):
    return _ok(_lib.opdk_model_material_get_normal_map(model_material)) != 0

_take('opdk_model_material_get_occlusion_map', c_uint64)
def model_material_get_occlusion_map(model_material):
    return _ok(_lib.opdk_model_material_get_occlusion_map(model_material)) != 0

_take('opdk_model_material_get_orm_map', c_uint64)
def model_material_get_orm_map(model_material):
    return _ok(_lib.opdk_model_material_get_orm_map(model_material)) != 0

_take('opdk_model_material_get_r', c_uint64, POINTER(c_double))
def model_material_get_r(model_material):
    o0 = c_double()
    _ok(_lib.opdk_model_material_get_r(model_material, byref(o0)))
    return o0.value

_take('opdk_model_material_get_rough', c_uint64, POINTER(c_double))
def model_material_get_rough(model_material):
    o0 = c_double()
    _ok(_lib.opdk_model_material_get_rough(model_material, byref(o0)))
    return o0.value

_take('opdk_model_material_get_unlit', c_uint64)
def model_material_get_unlit(model_material):
    return _ok(_lib.opdk_model_material_get_unlit(model_material)) != 0

_take('opdk_model_material_info', c_uint64, c_int32, POINTER(c_uint64))
def model_material_info(model, mat):
    """A material as the file has it, null when out of range."""
    o0 = c_uint64()
    _ok(_lib.opdk_model_material_info(model, mat, byref(o0)))
    return o0.value

_take('opdk_model_material_name', c_uint64, c_int32, c_char_p, c_int32)
def model_material_name(model, mat):
    return _read(lambda *to: _lib.opdk_model_material_name(model, mat, *to))

_take('opdk_model_morph_count', c_uint64, POINTER(c_int32))
def model_morph_count(model):
    """Number of morph targets with different names."""
    o0 = c_int32()
    _ok(_lib.opdk_model_morph_count(model, byref(o0)))
    return o0.value

_take('opdk_model_morph_name', c_uint64, c_int32, c_char_p, c_int32)
def model_morph_name(model, i):
    """Name of a morph target, "morph" and its number when the file has none."""
    return _read(lambda *to: _lib.opdk_model_morph_name(model, i, *to))

_take('opdk_model_part_count', c_uint64, POINTER(c_int32))
def model_part_count(model):
    o0 = c_int32()
    _ok(_lib.opdk_model_part_count(model, byref(o0)))
    return o0.value

_take('opdk_model_part_material', c_uint64, c_int32, POINTER(c_int32))
def model_part_material(model, part):
    o0 = c_int32()
    _ok(_lib.opdk_model_part_material(model, part, byref(o0)))
    return o0.value

_take('opdk_model_pose', c_uint64, c_uint64, c_int32, c_int32, c_double, c_double, c_double, c_double, c_double, c_double)
def model_pose(model, scene, obj_id, anim, time, x, y, z, yaw_deg, scale):
    """Pose the model at animation anim/time (static models ignore these): its triangles go into scene object objId in model space, rebuilt only when the pose changed since that object's last Pose, and the object's transform places them (translation, Y-rotation in degrees, uniform scale)."""
    _ok(_lib.opdk_model_pose(model, scene, obj_id, anim, time, x, y, z, yaw_deg, scale))

_take('opdk_model_pose_joints', c_uint64, c_uint64, c_int32, c_int32, c_double, c_char_p, c_double, c_double, c_double, c_double, c_double)
def model_pose_joints(model, scene, obj_id, anim, time, pts, x, y, z, yaw_deg, scale):
    """Pose the model from where its joints are (ragdolls): pts holds 3 numbers per joint (x, y, z in model space, joint order, 1-based), and the pose at anim/time is the rest it bends from."""
    _ok(_lib.opdk_model_pose_joints(model, scene, obj_id, anim, time, _json(pts), x, y, z, yaw_deg, scale))

_take('opdk_model_register', c_uint64, c_uint64)
def model_register(model, scene):
    """Register the model's materials/textures into a scene (call once per scene)."""
    _ok(_lib.opdk_model_register(model, scene))

_take('opdk_model_set_part_object', c_uint64, c_int32, c_int32)
def model_set_part_object(model, part, obj_id):
    """Route a part's triangles into their own scene object on Pose (so the stage can set transparency/emissive/mirror flags on just that part). objId -1 clears the routing."""
    _ok(_lib.opdk_model_set_part_object(model, part, obj_id))

_take('opdk_model_set_shade_yaw_step', c_uint64, c_double)
def model_set_shade_yaw_step(model, deg):
    """Shade the posed triangles as if the model were turned by its yaw rounded to deg degrees; the placement keeps the exact yaw."""
    _ok(_lib.opdk_model_set_shade_yaw_step(model, deg))

_take('opdk_model_set_smooth_shading', c_uint64, c_int32)
def model_set_smooth_shading(model, on):
    """Shade this model smoothly from its glTF vertex normals (NORMAL) instead of one flat shade per triangle; primitives without normals stay flat."""
    _ok(_lib.opdk_model_set_smooth_shading(model, on))

_take('opdk_model_unregister', c_uint64, c_uint64)
def model_unregister(model, scene):
    """Free this model's scene textures; delete its objects first. Register restores them."""
    _ok(_lib.opdk_model_unregister(model, scene))

_take('opdk_model_warnings', c_uint64, c_char_p, c_int32)
def model_warnings(model):
    """What the file holds and the loader drops, one kind per line; "" when nothing."""
    return _read(lambda *to: _lib.opdk_model_warnings(model, *to))

_take('opdk_models_create_animator', c_uint64, c_uint64, POINTER(c_uint64))
def models_create_animator(engine, model):
    """Plays the clips of a glTF model for one character; none for another kind of model, LastError says why."""
    o0 = c_uint64()
    _ok(_lib.opdk_models_create_animator(engine, model, byref(o0)))
    return o0.value

_take('opdk_models_evict', c_uint64, c_char_p)
def models_evict(engine, rel_path):
    """Drop a glTF file from the cache; delete its objects and Unregister first."""
    _ok(_lib.opdk_models_evict(engine, _text(rel_path)))

_take('opdk_models_evict_options', c_uint64, c_char_p, c_char_p)
def models_evict_options(engine, rel_path, options=None):
    """Drop only what was loaded with these options."""
    _ok(_lib.opdk_models_evict_options(engine, _text(rel_path), _json(options)))

_take('opdk_models_is_ready', c_uint64, c_char_p)
def models_is_ready(engine, rel_path):
    return _ok(_lib.opdk_models_is_ready(engine, _text(rel_path))) != 0

_take('opdk_models_is_ready_options', c_uint64, c_char_p, c_char_p)
def models_is_ready_options(engine, rel_path, options=None):
    return _ok(_lib.opdk_models_is_ready_options(engine, _text(rel_path), _json(options))) != 0

_take('opdk_models_last_error', c_uint64, c_char_p, c_int32)
def models_last_error(engine):
    """Why the last Load gave none, "" when it gave a model."""
    return _read(lambda *to: _lib.opdk_models_last_error(engine, *to))

_take('opdk_models_memory_report', c_uint64, c_char_p, c_int32)
def models_memory_report(engine):
    """Process memory as "key=megabytes" pairs, without a scene."""
    return _read(lambda *to: _lib.opdk_models_memory_report(engine, *to))

_take('opdk_models_plan_model_images', c_uint64, c_char_p, c_int32, c_double, c_double, c_double, c_uint64, c_double, c_double)
def models_plan_model_images(engine, placements, height, distance, shortest, fov, terrain, cell, range):
    """plan shared atlas sizes before streaming static scenery, with maximum scale per model file."""
    _ok(_lib.opdk_models_plan_model_images(engine, _json(placements), height, distance, shortest, fov, terrain, cell, range))

_take('opdk_models_preload', c_uint64, c_char_p)
def models_preload(engine, rel_path):
    """Worker-thread read ahead of Load; false for non-glTF files."""
    return _ok(_lib.opdk_models_preload(engine, _text(rel_path))) != 0

_take('opdk_models_preload_options', c_uint64, c_char_p, c_char_p)
def models_preload_options(engine, rel_path, options=None):
    """Preload with the options of the later Load."""
    return _ok(_lib.opdk_models_preload_options(engine, _text(rel_path), _json(options))) != 0

_take('opdk_models_purge_cache', c_uint64)
def models_purge_cache(engine):
    """Drop the process-wide model file caches (GLB and OBJ; stage exit). Worlds that keep running must reload their models afterwards — OWM3d calls this from World:dispose() only."""
    _ok(_lib.opdk_models_purge_cache(engine))

_take('opdk_models_set_compressed_images', c_uint64, c_uint64, c_int32)
def models_set_compressed_images(engine, scene, enabled):
    """opt in to verified compressed mip chains from the stage texture cache."""
    _ok(_lib.opdk_models_set_compressed_images(engine, scene, enabled))

_take('opdk_models_set_painted_images', c_uint64, c_int32)
def models_set_painted_images(engine, enabled):
    """prefer adjacent .paint.png base colours."""
    _ok(_lib.opdk_models_set_painted_images(engine, enabled))

_take('opdk_mouse', c_uint64, POINTER(c_double), POINTER(c_double))
def mouse(engine):
    """The mouse in the size of the game. Returns 1 while it is inside the picture."""
    o0 = c_double()
    o1 = c_double()
    return (o0.value, o1.value) if _ok(_lib.opdk_mouse(engine, byref(o0), byref(o1))) else None

_take('opdk_mouse_button', c_uint64, c_char_p)
def mouse_button(engine, name):
    """The same bits for a mouse button."""
    return _ok(_lib.opdk_mouse_button(engine, _text(name)))

_take('opdk_mouse_moved', c_uint64, POINTER(c_double), POINTER(c_double), POINTER(c_double))
def mouse_moved(engine):
    """Movement of the mouse in pixels and of its wheel since the last call."""
    o0 = c_double()
    o1 = c_double()
    o2 = c_double()
    _ok(_lib.opdk_mouse_moved(engine, byref(o0), byref(o1), byref(o2)))
    return o0.value, o1.value, o2.value

_take('opdk_pad_axis', c_uint64, c_int32, c_char_p, POINTER(c_float))
def pad_axis(engine, pad, axis):
    """LeftX, LeftY, RightX, RightY from -1 to 1, LeftTrigger, RightTrigger from 0 to 1."""
    o0 = c_float()
    _ok(_lib.opdk_pad_axis(engine, pad, _text(axis), byref(o0)))
    return o0.value

_take('opdk_pad_count', c_uint64)
def pad_count(engine):
    return _ok(_lib.opdk_pad_count(engine))

_take('opdk_panel_add_button', c_uint64, c_char_p, c_float, c_float, c_float, c_float, POINTER(c_uint64))
def panel_add_button(panel, text, x=0, y=0, width=0, height=0):
    o0 = c_uint64()
    _ok(_lib.opdk_panel_add_button(panel, _text(text), x, y, width, height, byref(o0)))
    return o0.value

_take('opdk_panel_add_choice', c_uint64, c_char_p, c_float, c_float, c_float, c_float, POINTER(c_uint64))
def panel_add_choice(panel, text, x=0, y=0, width=0, height=0):
    o0 = c_uint64()
    _ok(_lib.opdk_panel_add_choice(panel, _text(text), x, y, width, height, byref(o0)))
    return o0.value

_take('opdk_panel_add_image', c_uint64, c_uint64, c_float, c_float, c_float, c_float, POINTER(c_uint64))
def panel_add_image(panel, picture, x=0, y=0, width=0, height=0):
    o0 = c_uint64()
    _ok(_lib.opdk_panel_add_image(panel, picture, x, y, width, height, byref(o0)))
    return o0.value

_take('opdk_panel_add_label', c_uint64, c_char_p, c_float, c_float, c_float, c_float, POINTER(c_uint64))
def panel_add_label(panel, text, x=0, y=0, width=0, height=0):
    o0 = c_uint64()
    _ok(_lib.opdk_panel_add_label(panel, _text(text), x, y, width, height, byref(o0)))
    return o0.value

_take('opdk_panel_add_list', c_uint64, c_float, c_float, c_float, c_float, POINTER(c_uint64))
def panel_add_list(panel, x=0, y=0, width=0, height=0):
    o0 = c_uint64()
    _ok(_lib.opdk_panel_add_list(panel, x, y, width, height, byref(o0)))
    return o0.value

_take('opdk_panel_add_panel', c_uint64, c_char_p, c_float, c_float, c_float, c_float, POINTER(c_uint64))
def panel_add_panel(panel, direction="column", x=0, y=0, width=0, height=0):
    o0 = c_uint64()
    _ok(_lib.opdk_panel_add_panel(panel, _text(direction), x, y, width, height, byref(o0)))
    return o0.value

_take('opdk_panel_add_progress', c_uint64, c_char_p, c_float, c_float, c_float, c_float, POINTER(c_uint64))
def panel_add_progress(panel, text="", x=0, y=0, width=0, height=0):
    o0 = c_uint64()
    _ok(_lib.opdk_panel_add_progress(panel, _text(text), x, y, width, height, byref(o0)))
    return o0.value

_take('opdk_panel_add_slider', c_uint64, c_char_p, c_double, c_double, c_double, c_double, c_float, c_float, c_float, c_float, POINTER(c_uint64))
def panel_add_slider(panel, text, minimum, maximum, value, step=0, x=0, y=0, width=0, height=0):
    o0 = c_uint64()
    _ok(_lib.opdk_panel_add_slider(panel, _text(text), minimum, maximum, value, step, x, y, width, height, byref(o0)))
    return o0.value

_take('opdk_panel_add_text_box', c_uint64, c_char_p, c_float, c_float, c_float, c_float, POINTER(c_uint64))
def panel_add_text_box(panel, text="", x=0, y=0, width=0, height=0):
    o0 = c_uint64()
    _ok(_lib.opdk_panel_add_text_box(panel, _text(text), x, y, width, height, byref(o0)))
    return o0.value

_take('opdk_panel_add_toggle', c_uint64, c_char_p, c_int32, c_float, c_float, c_float, c_float, POINTER(c_uint64))
def panel_add_toggle(panel, text, on=0, x=0, y=0, width=0, height=0):
    o0 = c_uint64()
    _ok(_lib.opdk_panel_add_toggle(panel, _text(text), on, x, y, width, height, byref(o0)))
    return o0.value

_take('opdk_panel_clear', c_uint64)
def panel_clear(panel):
    _ok(_lib.opdk_panel_clear(panel))

_take('opdk_panel_close', c_uint64)
def panel_close(panel):
    _ok(_lib.opdk_panel_close(panel))

_take('opdk_panel_get_cancel_closes', c_uint64)
def panel_get_cancel_closes(panel):
    """The cancel key closes it, when it was opened with Open."""
    return _ok(_lib.opdk_panel_get_cancel_closes(panel)) != 0

_take('opdk_panel_get_count', c_uint64, POINTER(c_int32))
def panel_get_count(panel):
    o0 = c_int32()
    _ok(_lib.opdk_panel_get_count(panel, byref(o0)))
    return o0.value

_take('opdk_panel_get_direction', c_uint64, c_char_p, c_int32)
def panel_get_direction(panel):
    """"free": every element says its place. "column", "row": one after the other."""
    return _read(lambda *to: _lib.opdk_panel_get_direction(panel, *to))

_take('opdk_panel_get_framed', c_uint64)
def panel_get_framed(panel):
    """false: no face and no border around the elements."""
    return _ok(_lib.opdk_panel_get_framed(panel)) != 0

_take('opdk_panel_get_is_open', c_uint64)
def panel_get_is_open(panel):
    return _ok(_lib.opdk_panel_get_is_open(panel)) != 0

_take('opdk_panel_item', c_uint64, c_int32, POINTER(c_uint64))
def panel_item(panel, index):
    o0 = c_uint64()
    _ok(_lib.opdk_panel_item(panel, index, byref(o0)))
    return o0.value

_take('opdk_panel_open', c_uint64)
def panel_open(panel):
    """Shows it on top. Everything below waits until it is closed."""
    _ok(_lib.opdk_panel_open(panel))

_take('opdk_panel_set_cancel_closes', c_uint64, c_int32)
def panel_set_cancel_closes(panel, value):
    """The cancel key closes it, when it was opened with Open."""
    _ok(_lib.opdk_panel_set_cancel_closes(panel, value))

_take('opdk_panel_set_direction', c_uint64, c_char_p)
def panel_set_direction(panel, value):
    """"free": every element says its place. "column", "row": one after the other."""
    _ok(_lib.opdk_panel_set_direction(panel, _text(value)))

_take('opdk_panel_set_framed', c_uint64, c_int32)
def panel_set_framed(panel, value):
    """false: no face and no border around the elements."""
    _ok(_lib.opdk_panel_set_framed(panel, value))

_take('opdk_path_count', c_uint64, POINTER(c_int32))
def path_count(path):
    o0 = c_int32()
    _ok(_lib.opdk_path_count(path, byref(o0)))
    return o0.value

_take('opdk_path_x', c_uint64, c_int32, POINTER(c_double))
def path_x(path, i):
    o0 = c_double()
    _ok(_lib.opdk_path_x(path, i, byref(o0)))
    return o0.value

_take('opdk_path_y', c_uint64, c_int32, POINTER(c_double))
def path_y(path, i):
    o0 = c_double()
    _ok(_lib.opdk_path_y(path, i, byref(o0)))
    return o0.value

_take('opdk_path_z', c_uint64, c_int32, POINTER(c_double))
def path_z(path, i):
    o0 = c_double()
    _ok(_lib.opdk_path_z(path, i, byref(o0)))
    return o0.value

_take('opdk_pathfinding_new_graph', c_uint64, POINTER(c_uint64))
def pathfinding_new_graph(engine):
    o0 = c_uint64()
    _ok(_lib.opdk_pathfinding_new_graph(engine, byref(o0)))
    return o0.value

_take('opdk_physics_new_world', c_uint64, POINTER(c_uint64))
def physics_new_world(engine):
    o0 = c_uint64()
    _ok(_lib.opdk_physics_new_world(engine, byref(o0)))
    return o0.value

_take('opdk_picture_clear_gradient_map', c_uint64)
def picture_clear_gradient_map(picture):
    """Removes the per-instance gradient map."""
    _ok(_lib.opdk_picture_clear_gradient_map(picture))

_take('opdk_picture_draw', c_uint64, c_double, c_double)
def picture_draw(picture, x, y):
    _ok(_lib.opdk_picture_draw(picture, x, y))

_take('opdk_picture_draw_at_anchor', c_uint64, c_double, c_double, c_char_p)
def picture_draw_at_anchor(picture, x, y, anchor):
    _ok(_lib.opdk_picture_draw_at_anchor(picture, x, y, _text(anchor)))

_take('opdk_picture_draw_crop_at_center', c_uint64, c_double, c_double, c_int32, c_int32, c_int32, c_int32, c_float, c_float, c_float, c_float)
def picture_draw_crop_at_center(picture, x, y, sx, sy, w, h, kx, ky, angle, opacity):
    """Draw a rotated source rectangle at its centre and reset opacity, rotation and scale."""
    _ok(_lib.opdk_picture_draw_crop_at_center(picture, x, y, sx, sy, w, h, kx, ky, angle, opacity))

_take('opdk_picture_draw_piece', c_uint64, c_double, c_double, c_double, c_double, c_int32, c_float, c_float, c_float, c_float, c_float)
def picture_draw_piece(picture, x, y, w, h, centre, angle, opacity, r, g, b):
    """Draw a tinted image at the top left in pixels or around its centre at a relative scale."""
    _ok(_lib.opdk_picture_draw_piece(picture, x, y, w, h, centre, angle, opacity, r, g, b))

_take('opdk_picture_draw_rect', c_uint64, c_double, c_double, c_int32, c_int32, c_int32, c_int32)
def picture_draw_rect(picture, x, y, rect_x, rect_y, rect_width, rect_height):
    _ok(_lib.opdk_picture_draw_rect(picture, x, y, rect_x, rect_y, rect_width, rect_height))

_take('opdk_picture_draw_rect_at_anchor', c_uint64, c_double, c_double, c_int32, c_int32, c_int32, c_int32, c_char_p)
def picture_draw_rect_at_anchor(picture, x, y, rect_x, rect_y, rect_width, rect_height, anchor):
    _ok(_lib.opdk_picture_draw_rect_at_anchor(picture, x, y, rect_x, rect_y, rect_width, rect_height, _text(anchor)))

_take('opdk_picture_get_blend_mode', c_uint64, c_char_p, c_int32)
def picture_get_blend_mode(picture):
    return _read(lambda *to: _lib.opdk_picture_get_blend_mode(picture, *to))

_take('opdk_picture_get_color', c_uint64, POINTER(c_float))
def picture_get_color(picture):
    o0 = (c_float * 3)()
    _ok(_lib.opdk_picture_get_color(picture, o0))
    return tuple(o0)

_take('opdk_picture_get_height', c_uint64, POINTER(c_int32))
def picture_get_height(picture):
    o0 = c_int32()
    _ok(_lib.opdk_picture_get_height(picture, byref(o0)))
    return o0.value

_take('opdk_picture_get_loaded', c_uint64)
def picture_get_loaded(picture):
    return _ok(_lib.opdk_picture_get_loaded(picture)) != 0

_take('opdk_picture_get_opacity', c_uint64, POINTER(c_float))
def picture_get_opacity(picture):
    o0 = c_float()
    _ok(_lib.opdk_picture_get_opacity(picture, byref(o0)))
    return o0.value

_take('opdk_picture_get_pointer', c_uint64, POINTER(c_uint32))
def picture_get_pointer(picture):
    o0 = c_uint32()
    _ok(_lib.opdk_picture_get_pointer(picture, byref(o0)))
    return o0.value

_take('opdk_picture_get_ready', c_uint64)
def picture_get_ready(picture):
    return _ok(_lib.opdk_picture_get_ready(picture)) != 0

_take('opdk_picture_get_rotation', c_uint64, POINTER(c_float))
def picture_get_rotation(picture):
    o0 = c_float()
    _ok(_lib.opdk_picture_get_rotation(picture, byref(o0)))
    return o0.value

_take('opdk_picture_get_width', c_uint64, POINTER(c_int32))
def picture_get_width(picture):
    o0 = c_int32()
    _ok(_lib.opdk_picture_get_width(picture, byref(o0)))
    return o0.value

_take('opdk_picture_get_wrap_mode', c_uint64, c_char_p, c_int32)
def picture_get_wrap_mode(picture):
    return _read(lambda *to: _lib.opdk_picture_get_wrap_mode(picture, *to))

_take('opdk_picture_load', c_uint64, c_char_p, POINTER(c_uint64))
def picture_load(engine, file):
    """Loads a picture of the asset folder. Its size is known at once, its pixels may come a few frames later."""
    o0 = c_uint64()
    _ok(_lib.opdk_picture_load(engine, _text(file), byref(o0)))
    return o0.value

_take('opdk_picture_set_blend_mode', c_uint64, c_char_p)
def picture_set_blend_mode(picture, mode):
    _ok(_lib.opdk_picture_set_blend_mode(picture, _text(mode)))

_take('opdk_picture_set_color', c_uint64, c_float, c_float, c_float)
def picture_set_color(picture, red, green, blue):
    _ok(_lib.opdk_picture_set_color(picture, red, green, blue))

_take('opdk_picture_set_opacity', c_uint64, c_float)
def picture_set_opacity(picture, opacity):
    _ok(_lib.opdk_picture_set_opacity(picture, opacity))

_take('opdk_picture_set_rotation', c_uint64, c_float)
def picture_set_rotation(picture, angle):
    _ok(_lib.opdk_picture_set_rotation(picture, angle))

_take('opdk_picture_set_scale', c_uint64, c_float, c_float)
def picture_set_scale(picture, scale_x, scale_y):
    _ok(_lib.opdk_picture_set_scale(picture, scale_x, scale_y))

_take('opdk_picture_set_use_noise_effect', c_uint64, c_int32)
def picture_set_use_noise_effect(picture, use_noise_effect):
    _ok(_lib.opdk_picture_set_use_noise_effect(picture, use_noise_effect))

_take('opdk_picture_set_wrap_mode', c_uint64, c_char_p)
def picture_set_wrap_mode(picture, mode):
    _ok(_lib.opdk_picture_set_wrap_mode(picture, _text(mode)))

_take('opdk_picture_update', c_uint64, c_char_p, c_int32)
def picture_update(picture, rgba):
    """New RGBA bytes for a picture of opdk_picture_create, all of them."""
    _ok(_lib.opdk_picture_update(picture, bytes(rgba), len(rgba)))

_take('opdk_progress_get_value', c_uint64, POINTER(c_double))
def progress_get_value(progress):
    """0 to 1."""
    o0 = c_double()
    _ok(_lib.opdk_progress_get_value(progress, byref(o0)))
    return o0.value

_take('opdk_progress_set_value', c_uint64, c_double)
def progress_set_value(progress, value):
    """0 to 1."""
    _ok(_lib.opdk_progress_set_value(progress, value))

_take('opdk_quality', c_uint64, c_char_p, c_int32)
def quality(engine):
    """The 3D quality in use, "low" to "ultra"."""
    return _read(lambda *to: _lib.opdk_quality(engine, *to))

_take('opdk_quit', c_uint64)
def quit(engine):
    """The next opdk_begin_frame returns 0."""
    _ok(_lib.opdk_quit(engine))

_take('opdk_ray_get_dx', c_uint64, POINTER(c_double))
def ray_get_dx(ray):
    o0 = c_double()
    _ok(_lib.opdk_ray_get_dx(ray, byref(o0)))
    return o0.value

_take('opdk_ray_get_dy', c_uint64, POINTER(c_double))
def ray_get_dy(ray):
    o0 = c_double()
    _ok(_lib.opdk_ray_get_dy(ray, byref(o0)))
    return o0.value

_take('opdk_ray_get_dz', c_uint64, POINTER(c_double))
def ray_get_dz(ray):
    o0 = c_double()
    _ok(_lib.opdk_ray_get_dz(ray, byref(o0)))
    return o0.value

_take('opdk_ray_get_len', c_uint64, POINTER(c_double))
def ray_get_len(ray):
    o0 = c_double()
    _ok(_lib.opdk_ray_get_len(ray, byref(o0)))
    return o0.value

_take('opdk_ray_get_ox', c_uint64, POINTER(c_double))
def ray_get_ox(ray):
    o0 = c_double()
    _ok(_lib.opdk_ray_get_ox(ray, byref(o0)))
    return o0.value

_take('opdk_ray_get_oy', c_uint64, POINTER(c_double))
def ray_get_oy(ray):
    o0 = c_double()
    _ok(_lib.opdk_ray_get_oy(ray, byref(o0)))
    return o0.value

_take('opdk_ray_get_oz', c_uint64, POINTER(c_double))
def ray_get_oz(ray):
    o0 = c_double()
    _ok(_lib.opdk_ray_get_oz(ray, byref(o0)))
    return o0.value

_take('opdk_ray_set', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_double)
def ray_set(ray, ox, oy, oz, dx, dy, dz, len_):
    _ok(_lib.opdk_ray_set(ray, ox, oy, oz, dx, dy, dz, len_))

_take('opdk_ray_set_dx', c_uint64, c_double)
def ray_set_dx(ray, value):
    _ok(_lib.opdk_ray_set_dx(ray, value))

_take('opdk_ray_set_dy', c_uint64, c_double)
def ray_set_dy(ray, value):
    _ok(_lib.opdk_ray_set_dy(ray, value))

_take('opdk_ray_set_dz', c_uint64, c_double)
def ray_set_dz(ray, value):
    _ok(_lib.opdk_ray_set_dz(ray, value))

_take('opdk_ray_set_len', c_uint64, c_double)
def ray_set_len(ray, value):
    _ok(_lib.opdk_ray_set_len(ray, value))

_take('opdk_ray_set_ox', c_uint64, c_double)
def ray_set_ox(ray, value):
    _ok(_lib.opdk_ray_set_ox(ray, value))

_take('opdk_ray_set_oy', c_uint64, c_double)
def ray_set_oy(ray, value):
    _ok(_lib.opdk_ray_set_oy(ray, value))

_take('opdk_ray_set_oz', c_uint64, c_double)
def ray_set_oz(ray, value):
    _ok(_lib.opdk_ray_set_oz(ray, value))

_take('opdk_resize', c_uint64, c_int32, c_int32)
def resize(engine, width, height):
    """New size of the window given to opdk_create_on or opdk_create_with."""
    _ok(_lib.opdk_resize(engine, width, height))

_take('opdk_rooms_broadcast', c_uint64, c_char_p, c_char_p)
def rooms_broadcast(rooms, channel, data):
    _ok(_lib.opdk_rooms_broadcast(rooms, _text(channel), _text(data)))

_take('opdk_rooms_connected', c_uint64)
def rooms_connected(rooms):
    return _ok(_lib.opdk_rooms_connected(rooms)) != 0

_take('opdk_rooms_create_room', c_uint64, c_char_p, c_char_p, c_int32, c_char_p, c_int32)
def rooms_create_room(rooms, stage_id, payload, max_players=8):
    """Opens a room and gives the code with which other players join it. stage_id names the game or its mode, payload is for the game. max_players: how many can join."""
    return _read(lambda *to: _lib.opdk_rooms_create_room(rooms, _text(stage_id), _text(payload), max_players, *to))

_take('opdk_rooms_event_channel', c_uint64, c_char_p, c_int32)
def rooms_event_channel(rooms):
    return _read(lambda *to: _lib.opdk_rooms_event_channel(rooms, *to))

_take('opdk_rooms_event_data', c_uint64, c_char_p, c_int32)
def rooms_event_data(rooms):
    """What was sent, or the text of an error."""
    return _read(lambda *to: _lib.opdk_rooms_event_data(rooms, *to))

_take('opdk_rooms_event_kind', c_uint64, c_char_p, c_int32)
def rooms_event_kind(rooms):
    """Kind of the last event: connected, joined, left, message, hostrole, roomclosed or error."""
    return _read(lambda *to: _lib.opdk_rooms_event_kind(rooms, *to))

_take('opdk_rooms_get_port_override', c_uint64, POINTER(c_int32))
def rooms_get_port_override(rooms):
    """Test/advanced hook: when > 0, this room uses this port instead of the default."""
    o0 = c_int32()
    _ok(_lib.opdk_rooms_get_port_override(rooms, byref(o0)))
    return o0.value

_take('opdk_rooms_has_host_role', c_uint64)
def rooms_has_host_role(rooms):
    return _ok(_lib.opdk_rooms_has_host_role(rooms)) != 0

_take('opdk_rooms_host_role_id', c_uint64, POINTER(c_int32))
def rooms_host_role_id(rooms):
    o0 = c_int32()
    _ok(_lib.opdk_rooms_host_role_id(rooms, byref(o0)))
    return o0.value

_take('opdk_rooms_is_host', c_uint64)
def rooms_is_host(rooms):
    return _ok(_lib.opdk_rooms_is_host(rooms)) != 0

_take('opdk_rooms_join_room', c_uint64, c_char_p)
def rooms_join_room(rooms, room_code):
    """Join a room from its code (async - success/failure arrives as a "connected"/"error" event)."""
    return _ok(_lib.opdk_rooms_join_room(rooms, _text(room_code))) != 0

_take('opdk_rooms_leave', c_uint64)
def rooms_leave(rooms):
    """Disconnect. A leaving SERVER hands the room to a successor when other players remain (socket migration); the room only closes for everyone when no successor exists."""
    _ok(_lib.opdk_rooms_leave(rooms))

_take('opdk_rooms_next_event', c_uint64, POINTER(c_int32))

_take('opdk_rooms_open', c_uint64, POINTER(c_uint64))
def rooms_open(engine):
    """Rooms where players of the game meet over the internet or a local network. Leave the room before the end."""
    o0 = c_uint64()
    _ok(_lib.opdk_rooms_open(engine, byref(o0)))
    return o0.value

_take('opdk_rooms_peek_stage_id', c_uint64, c_char_p, c_char_p, c_int32)
def rooms_peek_stage_id(rooms, room_code):
    """Decode a room code's stage id WITHOUT connecting (so the join UI can route to the right stage), or null if the code is invalid."""
    return _read(lambda *to: _lib.opdk_rooms_peek_stage_id(rooms, _text(room_code), *to))

_take('opdk_rooms_peer_count', c_uint64, POINTER(c_int32))
def rooms_peer_count(rooms):
    o0 = c_int32()
    _ok(_lib.opdk_rooms_peer_count(rooms, byref(o0)))
    return o0.value

_take('opdk_rooms_peers_json', c_uint64, c_char_p, c_int32)
def rooms_peers_json(rooms):
    return _read(lambda *to: _lib.opdk_rooms_peers_json(rooms, *to))

_take('opdk_rooms_rotate_host', c_uint64)
def rooms_rotate_host(rooms):
    """(Server only) hand the host role to the next player in join order - call after each play."""
    _ok(_lib.opdk_rooms_rotate_host(rooms))

_take('opdk_rooms_self_id', c_uint64, POINTER(c_int32))
def rooms_self_id(rooms):
    o0 = c_int32()
    _ok(_lib.opdk_rooms_self_id(rooms, byref(o0)))
    return o0.value

_take('opdk_rooms_send_to', c_uint64, c_int32, c_char_p, c_char_p)
def rooms_send_to(rooms, peer_id, channel, data):
    _ok(_lib.opdk_rooms_send_to(rooms, peer_id, _text(channel), _text(data)))

_take('opdk_rooms_set_host_role', c_uint64, c_int32)
def rooms_set_host_role(rooms, peer_id):
    """(Server only) set the host role to a specific peer and announce it."""
    _ok(_lib.opdk_rooms_set_host_role(rooms, peer_id))

_take('opdk_rooms_set_local_player', c_uint64, c_char_p)
def rooms_set_local_player(rooms, info_json):
    _ok(_lib.opdk_rooms_set_local_player(rooms, _text(info_json)))

_take('opdk_rooms_set_port_override', c_uint64, c_int32)
def rooms_set_port_override(rooms, value):
    """Test/advanced hook: when > 0, this room uses this port instead of the default."""
    _ok(_lib.opdk_rooms_set_port_override(rooms, value))

_take('opdk_rooms_use_servers', c_char_p)
def rooms_use_servers(servers):
    """Own servers where players find each other, "address:port" with spaces between them, the same for all players. "" for none, before opdk_rooms_create_room."""
    _ok(_lib.opdk_rooms_use_servers(_text(servers)))

_take('opdk_save_delete', c_uint64, c_char_p)
def save_delete(engine, slot):
    _ok(_lib.opdk_save_delete(engine, _text(slot)))

_take('opdk_save_exists', c_uint64, c_char_p)
def save_exists(engine, slot):
    return _ok(_lib.opdk_save_exists(engine, _text(slot))) != 0

_take('opdk_save_read', c_uint64, c_char_p, c_char_p, c_int32)
def save_read(engine, slot):
    """The text of a saved game. Look with opdk_save_exists first: a missing one is an error."""
    return _read(lambda *to: _lib.opdk_save_read(engine, _text(slot), *to))

_take('opdk_save_write', c_uint64, c_char_p, c_char_p)
def save_write(engine, slot, text):
    """Writes a saved game; the one before stays as a spare."""
    _ok(_lib.opdk_save_write(engine, _text(slot), _text(text)))

_take('opdk_scatter_bend', c_uint64, c_char_p)
def scatter_bend(scatter, points=None):
    """Places that push the plants aside: up to 16 of {x, y, z, radius}. none: none."""
    _ok(_lib.opdk_scatter_bend(scatter, _json(points)))

_take('opdk_scatter_get_count', c_uint64, POINTER(c_int32))
def scatter_get_count(scatter):
    """Number of plants."""
    o0 = c_int32()
    _ok(_lib.opdk_scatter_get_count(scatter, byref(o0)))
    return o0.value

_take('opdk_scatter_set', c_uint64, c_char_p)
def scatter_set(scatter, values=None):
    """Several values, all or none."""
    _ok(_lib.opdk_scatter_set(scatter, _json(values)))

_take('opdk_scatter_set_key_value', c_uint64, c_char_p, c_char_p)
def scatter_set_key_value(scatter, key, value=None):
    """One value. none: back to the default."""
    _ok(_lib.opdk_scatter_set_key_value(scatter, _text(key), _json(value)))

_take('opdk_scatter_set_points', c_uint64, c_char_p, c_int32)
def scatter_set_points(scatter, bytes_):
    """Plants from bytes: five little-endian floats each, x, y, z, turn in degrees, size."""
    _ok(_lib.opdk_scatter_set_points(scatter, bytes(bytes_), len(bytes_)))

_take('opdk_scene_add_box', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_int32, POINTER(c_int32))
def scene_add_box(scene, minx, miny, minz, maxx, maxy, maxz, mat):
    """Axis-aligned box from (minx,miny,minz) to (maxx,maxy,maxz)."""
    o0 = c_int32()
    _ok(_lib.opdk_scene_add_box(scene, minx, miny, minz, maxx, maxy, maxz, mat, byref(o0)))
    return o0.value

_take('opdk_scene_add_box_material', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_uint64, POINTER(c_int32))
def scene_add_box_material(scene, minx, miny, minz, maxx, maxy, maxz, mat):
    o0 = c_int32()
    _ok(_lib.opdk_scene_add_box_material(scene, minx, miny, minz, maxx, maxy, maxz, mat, byref(o0)))
    return o0.value

_take('opdk_scene_add_light', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_double)
def scene_add_light(scene, x, y, z, r, g, b, intensity):
    """Add a point light at (x,y,z), colour (r,g,b) linear 0-1 × intensity. The raytracer uses inverse-square falloff; the rasterizer (if lit) too. With linear light both use lightFall."""
    _ok(_lib.opdk_scene_add_light(scene, x, y, z, r, g, b, intensity))

_take('opdk_scene_add_light_ranged', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double)
def scene_add_light_ranged(scene, x, y, z, r, g, b, intensity, range):
    """Like Double,System but with a finite falloff radius (light reaches zero at range) — used by the rasterizer's forward lighting (e.g. voxel torches). The raytracer uses inverse-square, and ends it at the range with the "ranges" setting."""
    _ok(_lib.opdk_scene_add_light_ranged(scene, x, y, z, r, g, b, intensity, range))

_take('opdk_scene_add_plane', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_int32, POINTER(c_int32))
def scene_add_plane(scene, px, py, pz, nx, ny, nz, mat):
    """Infinite plane through (px,py,pz) with normal (nx,ny,nz) (auto-normalised)."""
    o0 = c_int32()
    _ok(_lib.opdk_scene_add_plane(scene, px, py, pz, nx, ny, nz, mat, byref(o0)))
    return o0.value

_take('opdk_scene_add_plane_material', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_uint64, POINTER(c_int32))
def scene_add_plane_material(scene, px, py, pz, nx, ny, nz, mat):
    o0 = c_int32()
    _ok(_lib.opdk_scene_add_plane_material(scene, px, py, pz, nx, ny, nz, mat, byref(o0)))
    return o0.value

_take('opdk_scene_add_sdf', c_uint64, c_char_p, c_double, c_double, c_double, c_double, c_double, c_double, c_int32, POINTER(c_int32))
def scene_add_sdf(scene, preset, cx, cy, cz, sx, sy, sz, mat):
    """Ray-marched SDF preset: "sphere" | "roundbox" | "torus" | "capsule" | "gyroid" | "octahedron" | "gem"/"diamond" (round brilliant cut, axis +z) at (cx,cy,cz) with per-axis scale (sx,sy,sz)."""
    o0 = c_int32()
    _ok(_lib.opdk_scene_add_sdf(scene, _text(preset), cx, cy, cz, sx, sy, sz, mat, byref(o0)))
    return o0.value

_take('opdk_scene_add_sdf_material', c_uint64, c_char_p, c_double, c_double, c_double, c_double, c_double, c_double, c_uint64, POINTER(c_int32))
def scene_add_sdf_material(scene, preset, cx, cy, cz, sx, sy, sz, mat):
    o0 = c_int32()
    _ok(_lib.opdk_scene_add_sdf_material(scene, _text(preset), cx, cy, cz, sx, sy, sz, mat, byref(o0)))
    return o0.value

_take('opdk_scene_add_sdf_shape', c_uint64, c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_int32, POINTER(c_int32))
def scene_add_sdf_shape(scene, shape, cx, cy, cz, sx, sy, sz, mat):
    """The shape at (cx, cy, cz) in a box of half sizes (sx, sy, sz); the surface ends at that box."""
    o0 = c_int32()
    _ok(_lib.opdk_scene_add_sdf_shape(scene, shape, cx, cy, cz, sx, sy, sz, mat, byref(o0)))
    return o0.value

_take('opdk_scene_add_sdf_shape_material', c_uint64, c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_uint64, POINTER(c_int32))
def scene_add_sdf_shape_material(scene, shape, cx, cy, cz, sx, sy, sz, mat):
    o0 = c_int32()
    _ok(_lib.opdk_scene_add_sdf_shape_material(scene, shape, cx, cy, cz, sx, sy, sz, mat, byref(o0)))
    return o0.value

_take('opdk_scene_add_sphere', c_uint64, c_double, c_double, c_double, c_double, c_int32, POINTER(c_int32))
def scene_add_sphere(scene, cx, cy, cz, r, mat):
    """Sphere centred (cx,cy,cz) radius r with material mat (r is kept above 0: a negative radius would turn the normals inward)."""
    o0 = c_int32()
    _ok(_lib.opdk_scene_add_sphere(scene, cx, cy, cz, r, mat, byref(o0)))
    return o0.value

_take('opdk_scene_add_sphere_material', c_uint64, c_double, c_double, c_double, c_double, c_uint64, POINTER(c_int32))
def scene_add_sphere_material(scene, cx, cy, cz, r, mat):
    o0 = c_int32()
    _ok(_lib.opdk_scene_add_sphere_material(scene, cx, cy, cz, r, mat, byref(o0)))
    return o0.value

_take('opdk_scene_add_torus', c_uint64, c_double, c_double, c_double, c_double, c_double, c_int32, c_int32, POINTER(c_int32))
def scene_add_torus(scene, cx, cy, cz, big_r, r, axis, mat):
    """Torus at (cx,cy,cz): major radius R, minor radius r, axis 0=X,1=Y,2=Z."""
    o0 = c_int32()
    _ok(_lib.opdk_scene_add_torus(scene, cx, cy, cz, big_r, r, axis, mat, byref(o0)))
    return o0.value

_take('opdk_scene_add_torus_material', c_uint64, c_double, c_double, c_double, c_double, c_double, c_int32, c_uint64, POINTER(c_int32))
def scene_add_torus_material(scene, cx, cy, cz, big_r, r, axis, mat):
    o0 = c_int32()
    _ok(_lib.opdk_scene_add_torus_material(scene, cx, cy, cz, big_r, r, axis, mat, byref(o0)))
    return o0.value

_take('opdk_scene_apply_outline', c_uint64, c_int32, c_int32, c_int32, c_int32)
def scene_apply_outline(scene, r, g, b, thickness):
    """Silhouette OUTLINE post-pass on the CPU canvas: inks every transparent pixel within thickness px of the rendered shape, with a ~1px ANTI-ALIASED falloff at the rim."""
    _ok(_lib.opdk_scene_apply_outline(scene, r, g, b, thickness))

_take('opdk_scene_bake', c_uint64, c_char_p, POINTER(c_uint64))
def scene_bake(scene, options=None):
    """Starts to compute light for the objects of the scene as they are now. An unknown key, id or value is an error."""
    o0 = c_uint64()
    _ok(_lib.opdk_scene_bake(scene, _json(options), byref(o0)))
    return o0.value

_take('opdk_scene_begin_image_cover', c_uint64)
def scene_begin_image_cover(scene):
    """start a new reload interval before placing or building under cover."""
    _ok(_lib.opdk_scene_begin_image_cover(scene))

_take('opdk_scene_camera_cut', c_uint64)
def scene_camera_cut(scene):
    """The next frame starts afresh: nothing is kept from the frames before. For a teleport or a new view."""
    _ok(_lib.opdk_scene_camera_cut(scene))

_take('opdk_scene_clear', c_uint64, c_int32, c_int32, c_int32, c_int32)
def scene_clear(scene, r, g, b, a):
    _ok(_lib.opdk_scene_clear(scene, r, g, b, a))

_take('opdk_scene_clear_depth', c_uint64)
def scene_clear_depth(scene):
    _ok(_lib.opdk_scene_clear_depth(scene))

_take('opdk_scene_clear_lights', c_uint64)
def scene_clear_lights(scene):
    _ok(_lib.opdk_scene_clear_lights(scene))

_take('opdk_scene_clear_objects', c_uint64)
def scene_clear_objects(scene):
    """Remove every object and particle system (e.g."""
    _ok(_lib.opdk_scene_clear_objects(scene))

_take('opdk_scene_clear_primitives', c_uint64)
def scene_clear_primitives(scene):
    _ok(_lib.opdk_scene_clear_primitives(scene))

_take('opdk_scene_clear_raytrace_model', c_uint64)
def scene_clear_raytrace_model(scene):
    """Reset the whole raytracer model (materials, lights, primitives) for a scene swap."""
    _ok(_lib.opdk_scene_clear_raytrace_model(scene))

_take('opdk_scene_clear_render_caches', c_uint64)
def scene_clear_render_caches(scene):
    """Drop every REBUILDABLE render cache: the CPU reflection canvases/depths/pixel buffers and (on the GPU renderer) the per-object VBO cache, merged static buffers and reflection FBO targets."""
    _ok(_lib.opdk_scene_clear_render_caches(scene))

_take('opdk_scene_clear_transparent', c_uint64)
def scene_clear_transparent(scene):
    """Clear to transparent, same as Clear(0, 0, 0, 0)."""
    _ok(_lib.opdk_scene_clear_transparent(scene))

_take('opdk_scene_collect_in_background', c_uint64)
def scene_collect_in_background(scene):
    _ok(_lib.opdk_scene_collect_in_background(scene))

_take('opdk_scene_create', c_uint64, c_int32, c_int32, POINTER(c_uint64))
def scene_create(engine, width, height):
    """A 3D scene with a picture of this size."""
    o0 = c_uint64()
    _ok(_lib.opdk_scene_create(engine, width, height, byref(o0)))
    return o0.value

_take('opdk_scene_create_decal', c_uint64, c_char_p, POINTER(c_uint64))
def scene_create_decal(scene, values=None):
    """A picture laid over surfaces with a material. Later ones lie on top."""
    o0 = c_uint64()
    _ok(_lib.opdk_scene_create_decal(scene, _json(values), byref(o0)))
    return o0.value

_take('opdk_scene_create_emitter', c_uint64, c_char_p, POINTER(c_uint64))
def scene_create_emitter(scene, values=None):
    """Particles described by data. Update it, or all with UpdateEmitters."""
    o0 = c_uint64()
    _ok(_lib.opdk_scene_create_emitter(scene, _json(values), byref(o0)))
    return o0.value

_take('opdk_scene_create_fog_volume', c_uint64, c_char_p, POINTER(c_uint64))
def scene_create_fog_volume(scene, values=None):
    """A box or ball of fog. It shows while SetVolumetricFog is on."""
    o0 = c_uint64()
    _ok(_lib.opdk_scene_create_fog_volume(scene, _json(values), byref(o0)))
    return o0.value

_take('opdk_scene_create_impostor', c_uint64, c_char_p, c_char_p, POINTER(c_uint64))
def scene_create_impostor(scene, source=None, options=None):
    """Pictures of a mesh or model from many sides, for the last level of ObjSetLods and CreateScatter. options: views (4 to 16 per side), size (of the atlas in pixels), half (only from above), material (of a mesh)."""
    o0 = c_uint64()
    _ok(_lib.opdk_scene_create_impostor(scene, _json(source), _json(options), byref(o0)))
    return o0.value

_take('opdk_scene_create_light', c_uint64, c_char_p, POINTER(c_uint64))
def scene_create_light(scene, values=None):
    """A lamp that can be moved and changed. Its numbers are linear light in every scene."""
    o0 = c_uint64()
    _ok(_lib.opdk_scene_create_light(scene, _json(values), byref(o0)))
    return o0.value

_take('opdk_scene_create_material', c_uint64, c_char_p, POINTER(c_uint64))
def scene_create_material(scene, values=None):
    """A material from a table of values. An unknown key or a wrong value is an error."""
    o0 = c_uint64()
    _ok(_lib.opdk_scene_create_material(scene, _json(values), byref(o0)))
    return o0.value

_take('opdk_scene_create_mesh', c_uint64, c_char_p, POINTER(c_uint64))
def scene_create_mesh(scene, options=None):
    """An empty mesh. options: attributes (names in byte order), count (vertices), texture (id), bounds {minX, minY, minZ, maxX, maxY, maxZ}."""
    o0 = c_uint64()
    _ok(_lib.opdk_scene_create_mesh(scene, _json(options), byref(o0)))
    return o0.value

_take('opdk_scene_create_scatter', c_uint64, c_char_p, POINTER(c_uint64))
def scene_create_scatter(scene, values=None):
    """Many plants of one kind: on a list of points, or spread over an area by a seed."""
    o0 = c_uint64()
    _ok(_lib.opdk_scene_create_scatter(scene, _json(values), byref(o0)))
    return o0.value

_take('opdk_scene_create_shape', c_uint64, c_char_p, POINTER(c_uint64))
def scene_create_shape(scene, options=None):
    """A shape for AddSDF."""
    o0 = c_uint64()
    _ok(_lib.opdk_scene_create_shape(scene, _json(options), byref(o0)))
    return o0.value

_take('opdk_scene_create_target', c_uint64, c_char_p, c_char_p, POINTER(c_uint64))
def scene_create_target(scene, name, options=None):
    """A picture that passes write to. options: format, scale (of the 3D view) or width and height, history, filter. A name used before is replaced."""
    o0 = c_uint64()
    _ok(_lib.opdk_scene_create_target(scene, _text(name), _json(options), byref(o0)))
    return o0.value

_take('opdk_scene_create_terrain', c_uint64, c_char_p, POINTER(c_int32))
def scene_create_terrain(scene, values=None):
    """An object with a height map and up to 8 layers. The values are a table, an unknown key is an error."""
    o0 = c_int32()
    _ok(_lib.opdk_scene_create_terrain(scene, _json(values), byref(o0)))
    return o0.value

_take('opdk_scene_delete_object', c_uint64, c_int32)
def scene_delete_object(scene, id_):
    """Remove an object and its geometry."""
    _ok(_lib.opdk_scene_delete_object(scene, id_))

_take('opdk_scene_draw', c_uint64, c_int32, c_int32)
def scene_draw(scene, x, y):
    _ok(_lib.opdk_scene_draw(scene, x, y))

_take('opdk_scene_draw_at_anchor', c_uint64, c_int32, c_int32, c_char_p)
def scene_draw_at_anchor(scene, x, y, anchor):
    _ok(_lib.opdk_scene_draw_at_anchor(scene, x, y, _text(anchor)))

_take('opdk_scene_draw_line', c_uint64, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32)
def scene_draw_line(scene, x0, y0, x1, y1, r, g, b):
    """2D line in the colour buffer (screen pixels), drawn on top (no depth)."""
    _ok(_lib.opdk_scene_draw_line(scene, x0, y0, x1, y1, r, g, b))

_take('opdk_scene_draw_scaled', c_uint64, c_int32, c_int32, c_double, c_double, c_double, c_double, c_double, c_double, c_char_p)
def scene_draw_scaled(scene, x, y, scale_x, scale_y, opacity, r, g, b, anchor):
    """Blit the rendered scene scaled/tinted/faded at an anchor — used by 3D CHARACTERS, whose draw contract (scale/opacity/colour) comes from the 2D chara pipeline."""
    _ok(_lib.opdk_scene_draw_scaled(scene, x, y, scale_x, scale_y, opacity, r, g, b, _text(anchor)))

_take('opdk_scene_enable_post_pass', c_uint64, c_char_p, c_int32)
def scene_enable_post_pass(scene, name, on):
    """Bypass or resume a post pass without losing inputs."""
    _ok(_lib.opdk_scene_enable_post_pass(scene, _text(name), on))

_take('opdk_scene_fill_rect', c_uint64, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32)
def scene_fill_rect(scene, x, y, w, h, r, g, b, a):
    _ok(_lib.opdk_scene_fill_rect(scene, x, y, w, h, r, g, b, a))

_take('opdk_scene_get_camera_forward', c_uint64, POINTER(c_double))
def scene_get_camera_forward(scene):
    o0 = (c_double * 3)()
    _ok(_lib.opdk_scene_get_camera_forward(scene, o0))
    return tuple(o0)

_take('opdk_scene_get_camera_fov', c_uint64, POINTER(c_double))
def scene_get_camera_fov(scene):
    o0 = c_double()
    _ok(_lib.opdk_scene_get_camera_fov(scene, byref(o0)))
    return o0.value

_take('opdk_scene_get_camera_near', c_uint64, POINTER(c_double))
def scene_get_camera_near(scene):
    o0 = c_double()
    _ok(_lib.opdk_scene_get_camera_near(scene, byref(o0)))
    return o0.value

_take('opdk_scene_get_camera_pitch', c_uint64, POINTER(c_double))
def scene_get_camera_pitch(scene):
    o0 = c_double()
    _ok(_lib.opdk_scene_get_camera_pitch(scene, byref(o0)))
    return o0.value

_take('opdk_scene_get_camera_position', c_uint64, POINTER(c_double))
def scene_get_camera_position(scene):
    o0 = (c_double * 3)()
    _ok(_lib.opdk_scene_get_camera_position(scene, o0))
    return tuple(o0)

_take('opdk_scene_get_camera_right', c_uint64, POINTER(c_double))
def scene_get_camera_right(scene):
    o0 = (c_double * 3)()
    _ok(_lib.opdk_scene_get_camera_right(scene, o0))
    return tuple(o0)

_take('opdk_scene_get_camera_up', c_uint64, POINTER(c_double))
def scene_get_camera_up(scene):
    o0 = (c_double * 3)()
    _ok(_lib.opdk_scene_get_camera_up(scene, o0))
    return tuple(o0)

_take('opdk_scene_get_camera_yaw', c_uint64, POINTER(c_double))
def scene_get_camera_yaw(scene):
    o0 = c_double()
    _ok(_lib.opdk_scene_get_camera_yaw(scene, byref(o0)))
    return o0.value

_take('opdk_scene_get_frame_stats', c_uint64, POINTER(c_int32))
def scene_get_frame_stats(scene):
    """What the GPU rasterizer's last frame drew: opaque objects drawn one by one, transparent objects, merged static buckets, particles, and the objects and vertices re-uploaded because their geometry changed (posed models, rebuilt surfaces)."""
    o0 = (c_int32 * 6)()
    _ok(_lib.opdk_scene_get_frame_stats(scene, o0))
    return tuple(o0)

_take('opdk_scene_get_gpu_timings', c_uint64, c_char_p, c_int32)
def scene_get_gpu_timings(scene):
    """The last measured frame in milliseconds: prepare, shadow, world, sprites, sky, transparent, post, reflections, total as key=value pairs. "" while there is no result."""
    return _read(lambda *to: _lib.opdk_scene_get_gpu_timings(scene, *to))

_take('opdk_scene_get_height', c_uint64, POINTER(c_int32))
def scene_get_height(scene):
    o0 = c_int32()
    _ok(_lib.opdk_scene_get_height(scene, byref(o0)))
    return o0.value

_take('opdk_scene_get_is_disposed', c_uint64)
def scene_get_is_disposed(scene):
    return _ok(_lib.opdk_scene_get_is_disposed(scene)) != 0

_take('opdk_scene_get_memory_report', c_uint64, c_char_p, c_int32)
def scene_get_memory_report(scene):
    """"key=value" pairs, megabytes unless the key ends in N. Takes milliseconds: not every frame."""
    return _read(lambda *to: _lib.opdk_scene_get_memory_report(scene, *to))

_take('opdk_scene_get_memory_stats', c_uint64, POINTER(c_int32), POINTER(c_int64), POINTER(c_int32), POINTER(c_int32), POINTER(c_int32), POINTER(c_int32))
def scene_get_memory_stats(scene):
    """Memory readout for debug overlays / leak tests: (texture count, texture bytes, sprite count, object count, grass blades, live particles)."""
    o0 = c_int32()
    o1 = c_int64()
    o2 = c_int32()
    o3 = c_int32()
    o4 = c_int32()
    o5 = c_int32()
    _ok(_lib.opdk_scene_get_memory_stats(scene, byref(o0), byref(o1), byref(o2), byref(o3), byref(o4), byref(o5)))
    return o0.value, o1.value, o2.value, o3.value, o4.value, o5.value

_take('opdk_scene_get_mode', c_uint64, c_char_p, c_int32)
def scene_get_mode(scene):
    """"raster" (GPU, the default), "raster_cpu" (CPU fallback) or "raytrace". After a renderer failure this names the renderer that took over."""
    return _read(lambda *to: _lib.opdk_scene_get_mode(scene, *to))

_take('opdk_scene_get_object_bytes', c_uint64, c_int32, POINTER(c_double))
def scene_get_object_bytes(scene, obj_id):
    """CPU bytes of the object's primitives and normals, or of the mesh it shows; 0 = unknown id."""
    o0 = c_double()
    _ok(_lib.opdk_scene_get_object_bytes(scene, obj_id, byref(o0)))
    return o0.value

_take('opdk_scene_get_pointer', c_uint64, POINTER(c_uint32))
def scene_get_pointer(scene):
    o0 = c_uint32()
    _ok(_lib.opdk_scene_get_pointer(scene, byref(o0)))
    return o0.value

_take('opdk_scene_get_profile', c_uint64, POINTER(c_double))
def scene_get_profile(scene):
    """Clock, then prepare, shadow, world, post, total of the last profiled Render (ms)."""
    o0 = (c_double * 6)()
    _ok(_lib.opdk_scene_get_profile(scene, o0))
    return tuple(o0)

_take('opdk_scene_get_raytrace_counters', c_uint64, c_char_p, c_int32)
def scene_get_raytrace_counters(scene):
    """Rays of a recent frame by type, its GPU ms and the ms per million rays, as space separated key=value pairs. "" without the GPU path tracer or before the first result. The first call starts the counting."""
    return _read(lambda *to: _lib.opdk_scene_get_raytrace_counters(scene, *to))

_take('opdk_scene_get_raytracer_status', c_uint64, c_char_p, c_int32)
def scene_get_raytracer_status(scene):
    """Backend readout for raytrace mode: e.g. "GPU compute: 0.8 ms/spp → 11 spp/fr", or "CPU fallback: …" if the compute shader couldn't build or a tracer failed while rendering, or "CPU path tracer" when forced."""
    return _read(lambda *to: _lib.opdk_scene_get_raytracer_status(scene, *to))

_take('opdk_scene_get_reflection_gpu', c_uint64)
def scene_get_reflection_gpu(scene):
    """Whether view renders go through the GPU off-screen pass now: SetReflectionGpu is on and the active renderer has that pass. False again after a failed GPU pass, which turns SetReflectionGpu off."""
    return _ok(_lib.opdk_scene_get_reflection_gpu(scene)) != 0

_take('opdk_scene_get_render_counters', c_uint64, c_char_p, c_int32)
def scene_get_render_counters(scene):
    return _read(lambda *to: _lib.opdk_scene_get_render_counters(scene, *to))

_take('opdk_scene_get_render_scale', c_uint64, POINTER(c_double))
def scene_get_render_scale(scene):
    """The scale String,System last set (1 by default)."""
    o0 = c_double()
    _ok(_lib.opdk_scene_get_render_scale(scene, byref(o0)))
    return o0.value

_take('opdk_scene_get_render_size', c_uint64, POINTER(c_int32))
def scene_get_render_size(scene):
    """The 3D view's pixel size now: width, height."""
    o0 = (c_int32 * 2)()
    _ok(_lib.opdk_scene_get_render_size(scene, o0))
    return tuple(o0)

_take('opdk_scene_get_renderer_stats', c_uint64, c_char_p, c_int32)
def scene_get_renderer_stats(scene):
    """Renderer-side cache counts ("glTex=N glSprite=N rtt=N vbo=N merge=N"), or "cpu". After a renderer failure it adds " fallback=" and the reason, and " failing" while the active renderer's frames fail."""
    return _read(lambda *to: _lib.opdk_scene_get_renderer_stats(scene, *to))

_take('opdk_scene_get_residency_report', c_uint64, c_int32, c_char_p, c_int32)
def scene_get_residency_report(scene, top):
    """largest live allocations by owner, in bytes, during an opted-in capture."""
    return _read(lambda *to: _lib.opdk_scene_get_residency_report(scene, top, *to))

_take('opdk_scene_get_sample_count', c_uint64, POINTER(c_int32))
def scene_get_sample_count(scene):
    """Accumulated samples-per-pixel of the path tracer since its last reset (0 in raster mode or right after a camera/scene change). Useful for a convergence readout."""
    o0 = c_int32()
    _ok(_lib.opdk_scene_get_sample_count(scene, byref(o0)))
    return o0.value

_take('opdk_scene_get_shader_error', c_uint64, c_char_p, c_int32)
def scene_get_shader_error(scene):
    """Last sky/post shader compile error from the GPU renderer ("" when clean)."""
    return _read(lambda *to: _lib.opdk_scene_get_shader_error(scene, *to))

_take('opdk_scene_get_texture_report', c_uint64, c_int32, c_char_p, c_int32)
def scene_get_texture_report(scene, top):
    """Largest textures and sprites, one per line: kind, id, WxH, MB in memory, MB on the card, file or model and material."""
    return _read(lambda *to: _lib.opdk_scene_get_texture_report(scene, top, *to))

_take('opdk_scene_get_width', c_uint64, POINTER(c_int32))
def scene_get_width(scene):
    o0 = c_int32()
    _ok(_lib.opdk_scene_get_width(scene, byref(o0)))
    return o0.value

_take('opdk_scene_grass_add', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double)
def scene_grass_add(scene, x, y, z, h, phase, shade):
    """Plant one blade: foot at (x,y,z), world height h, sway phase (radians), shade 0..1."""
    _ok(_lib.opdk_scene_grass_add(scene, x, y, z, h, phase, shade))

_take('opdk_scene_grass_clear', c_uint64)
def scene_grass_clear(scene):
    """Remove every grass blade (map unload). Trims the list's capacity too — a big terrain's million-blade buffer (~30 MB) must not ride along into the next map."""
    _ok(_lib.opdk_scene_grass_clear(scene))

_take('opdk_scene_grass_count', c_uint64, POINTER(c_int32))
def scene_grass_count(scene):
    """Blade count (for HUD/debug)."""
    o0 = c_int32()
    _ok(_lib.opdk_scene_grass_count(scene, byref(o0)))
    return o0.value

_take('opdk_scene_grass_fade', c_uint64, c_double, c_double)
def scene_grass_fade(scene, start, end):
    """Blades taller than this fade/shrink between the two camera distances (world units)."""
    _ok(_lib.opdk_scene_grass_fade(scene, start, end))

_take('opdk_scene_grass_remove_rect', c_uint64, c_double, c_double, c_double, c_double)
def scene_grass_remove_rect(scene, x0, z0, x1, z1):
    """Remove the blades whose FOOT lies inside the XZ rectangle (water pools, roads, building pads). In-place filter; one call per exclusion zone at build time."""
    _ok(_lib.opdk_scene_grass_remove_rect(scene, x0, z0, x1, z1))

_take('opdk_scene_grass_sprite', c_uint64, c_int32)
def scene_grass_sprite(scene, sprite_id):
    """The sprite (RegisterSprite/SetSpriteRGBA id) used as the blade texture (cutout)."""
    _ok(_lib.opdk_scene_grass_sprite(scene, sprite_id))

_take('opdk_scene_grass_tile_cell', c_uint64, c_int32, c_double, c_double)
def scene_grass_tile_cell(scene, index, width, height):
    """Atlas cell card size, world units."""
    _ok(_lib.opdk_scene_grass_tile_cell(scene, index, width, height))

_take('opdk_scene_grass_tile_enable', c_uint64, c_int32)
def scene_grass_tile_enable(scene, on):
    _ok(_lib.opdk_scene_grass_tile_enable(scene, on))

_take('opdk_scene_grass_tile_focus', c_uint64, c_double, c_double)
def scene_grass_tile_focus(scene, x, z):
    _ok(_lib.opdk_scene_grass_tile_focus(scene, x, z))

_take('opdk_scene_grass_tile_heights', c_uint64, c_uint64, c_double, c_double, c_double)
def scene_grass_tile_heights(scene, hf, min_y, max_y, cell_size):
    """Grass tile ground: heightfield plus BuildTerrain's min/max y and cell size; none drops it."""
    _ok(_lib.opdk_scene_grass_tile_heights(scene, hf, min_y, max_y, cell_size))

_take('opdk_scene_grass_tile_maps', c_uint64, c_int32, c_double, c_double, c_int32, c_double, c_int32, c_int32, c_double, c_int32)
def scene_grass_tile_maps(scene, splat_sprite, splat_w, splat_h, ground_tex, uv_scale, tint_tex, mask_tex, map_size, atlas_sprite):
    """Grass tile textures; negative id = none."""
    _ok(_lib.opdk_scene_grass_tile_maps(scene, splat_sprite, splat_w, splat_h, ground_tex, uv_scale, tint_tex, mask_tex, map_size, atlas_sprite))

_take('opdk_scene_grass_tile_mask_sprite', c_uint64, c_int32)
def scene_grass_tile_mask_sprite(scene, sprite_id):
    """Grass mask as a sprite, alpha kept (green share); -1 = the GrassTileMaps texture mask."""
    _ok(_lib.opdk_scene_grass_tile_mask_sprite(scene, sprite_id))

_take('opdk_scene_grass_tile_owner', c_uint64, c_int32)
def scene_grass_tile_owner(scene, obj_id):
    """A hidden owner object hides the tile; 0 = none."""
    _ok(_lib.opdk_scene_grass_tile_owner(scene, obj_id))

_take('opdk_scene_grass_tile_param', c_uint64, c_char_p, c_double, c_double, c_double, c_double)
def scene_grass_tile_param(scene, name, x, y, z, w):
    """Grass tile setting; sizes in world units, shares 0..1."""
    _ok(_lib.opdk_scene_grass_tile_param(scene, _text(name), x, y, z, w))

_take('opdk_scene_grass_tile_stats', c_uint64, POINTER(c_int32))
def scene_grass_tile_stats(scene):
    """Cards in the buffer, cards drawn last frame."""
    o0 = (c_int32 * 2)()
    _ok(_lib.opdk_scene_grass_tile_stats(scene, o0))
    return tuple(o0)

_take('opdk_scene_load_bake', c_uint64, c_char_p, POINTER(c_uint64))
def scene_load_bake(scene, path):
    """Shows the light of a file for the objects it finds. none with a log line when the file cannot be used. The same file again: objects made since are looked for."""
    o0 = c_uint64()
    _ok(_lib.opdk_scene_load_bake(scene, _text(path), byref(o0)))
    return o0.value

_take('opdk_scene_load_material', c_uint64, c_char_p, POINTER(c_uint64))
def scene_load_material(scene, path):
    """A material from a JSON file of the stage. none with a log line when the file is missing."""
    o0 = c_uint64()
    _ok(_lib.opdk_scene_load_material(scene, _text(path), byref(o0)))
    return o0.value

_take('opdk_scene_load_shader_file', c_uint64, c_char_p, c_char_p, c_int32)
def scene_load_shader_file(scene, path):
    """Text of a file of the stage folder, for SetCode and the shader calls. none with a log line when it is missing."""
    return _read(lambda *to: _lib.opdk_scene_load_shader_file(scene, _text(path), *to))

_take('opdk_scene_load_sprite', c_uint64, c_int32, c_char_p, c_int32)
def scene_load_sprite(scene, id_, file, max_size):
    """Loads a picture of the asset folder as sprite id of the scene, for particles and ObjAddSprite. max_size: longest side in pixels, 0 for its own."""
    _ok(_lib.opdk_scene_load_sprite(scene, id_, _text(file), max_size))

_take('opdk_scene_load_texture', c_uint64, c_int32, c_char_p)
def scene_load_texture(scene, id_, path):
    """Read a picture, .hdr or KTX2 file of the stage into texture id. False with a log line when it cannot be read; the id then keeps what it had."""
    return _ok(_lib.opdk_scene_load_texture(scene, id_, _text(path))) != 0

_take('opdk_scene_load_texture_options', c_uint64, c_int32, c_char_p, c_char_p)
def scene_load_texture_options(scene, id_, path, options=None):
    """Options: kind ("color" or "data"), wrap ("repeat", "clamp", "mirror" or {u, v}), filter (names of SetTextureFilter, default "mipmap"), maxSize (16 to 4096). An unknown option is an error."""
    return _ok(_lib.opdk_scene_load_texture_options(scene, id_, _text(path), _json(options))) != 0

_take('opdk_scene_make_crystal', c_uint64, c_int32, c_int32)
def scene_make_crystal(scene, sprite_id, res):
    """Generate a six-armed ice-crystal/snowflake sprite (white-blue) for snow/frost."""
    _ok(_lib.opdk_scene_make_crystal(scene, sprite_id, res))

_take('opdk_scene_make_soft_circle', c_uint64, c_int32, c_int32, c_double)
def scene_make_soft_circle(scene, sprite_id, res, edge):
    """Generate a soft round particle: white, opaque at the centre fading to 0 at the edge. edge shapes the falloff (1≈linear, 2-3 = soft glow). res ~32-64 is plenty."""
    _ok(_lib.opdk_scene_make_soft_circle(scene, sprite_id, res, edge))

_take('opdk_scene_mat_set_albedo', c_uint64, c_int32, c_double, c_double, c_double)
def scene_mat_set_albedo(scene, id_, r, g, b):
    """Albedo / base colour (linear 0-1). For metal this tints the reflection."""
    _ok(_lib.opdk_scene_mat_set_albedo(scene, id_, r, g, b))

_take('opdk_scene_mat_set_emission', c_uint64, c_int32, c_double, c_double, c_double, c_double)
def scene_mat_set_emission(scene, id_, r, g, b, strength):
    """Emission colour (linear 0-1) × strength. Lights the scene via GI."""
    _ok(_lib.opdk_scene_mat_set_emission(scene, id_, r, g, b, strength))

_take('opdk_scene_mat_set_ior', c_uint64, c_int32, c_double)
def scene_mat_set_ior(scene, id_, ior):
    """Glass index of refraction, 1 to 3 (e.g. 1.5 for crown glass, 1.33 water, 2.4 diamond)."""
    _ok(_lib.opdk_scene_mat_set_ior(scene, id_, ior))

_take('opdk_scene_mat_set_normal_map', c_uint64, c_int32, c_char_p)
def scene_mat_set_normal_map(scene, id_, preset):
    """Procedural normal-map preset: "none" | "wood" | "perlin" | "waves"."""
    _ok(_lib.opdk_scene_mat_set_normal_map(scene, id_, _text(preset)))

_take('opdk_scene_mat_set_normal_map_texture', c_uint64, c_int32, c_int32)
def scene_mat_set_normal_map_texture(scene, id_, tex_id):
    """Tangent-space normal-map texture (a RegisterTexture id, RGB = encoded normal). Applies to textured geometry (triangles/quads with UVs); overrides the procedural preset. Pass -1 to clear."""
    _ok(_lib.opdk_scene_mat_set_normal_map_texture(scene, id_, tex_id))

_take('opdk_scene_mat_set_roughness', c_uint64, c_int32, c_double)
def scene_mat_set_roughness(scene, id_, rough):
    """0 = sharp mirror / clear glass, 1 = fully rough."""
    _ok(_lib.opdk_scene_mat_set_roughness(scene, id_, rough))

_take('opdk_scene_mat_set_texture', c_uint64, c_int32, c_int32)
def scene_mat_set_texture(scene, id_, tex_id):
    """Optional albedo texture (a RegisterTexture id), sampled by uv. -1 = none."""
    _ok(_lib.opdk_scene_mat_set_texture(scene, id_, tex_id))

_take('opdk_scene_mat_set_type', c_uint64, c_int32, c_char_p)
def scene_mat_set_type(scene, id_, type):
    """"diffuse" | "metal" | "glass" | "emissive"."""
    _ok(_lib.opdk_scene_mat_set_type(scene, id_, _text(type)))

_take('opdk_scene_measure_residency', c_uint64, c_int32)
def scene_measure_residency(scene, adds):
    """bracket scenery work during an allocation interval, negative to begin."""
    _ok(_lib.opdk_scene_measure_residency(scene, adds))

_take('opdk_scene_move_post_pass', c_uint64, c_char_p, c_int32)
def scene_move_post_pass(scene, name, position):
    """Move a post pass to a one-based list position, preserving its phase."""
    _ok(_lib.opdk_scene_move_post_pass(scene, _text(name), position))

_take('opdk_scene_needs_texture_reload', c_uint64)
def scene_needs_texture_reload(scene):
    return _ok(_lib.opdk_scene_needs_texture_reload(scene)) != 0

_take('opdk_scene_new_material', c_uint64, POINTER(c_int32))
def scene_new_material(scene):
    """Create a material (default: diffuse mid-grey); returns its id."""
    o0 = c_int32()
    _ok(_lib.opdk_scene_new_material(scene, byref(o0)))
    return o0.value

_take('opdk_scene_new_object', c_uint64, POINTER(c_int32))
def scene_new_object(scene):
    """Create an empty object; returns its id (0 after Dispose). Visible by default, opaque pass."""
    o0 = c_int32()
    _ok(_lib.opdk_scene_new_object(scene, byref(o0)))
    return o0.value

_take('opdk_scene_new_particle_system', c_uint64, POINTER(c_int32))
def scene_new_particle_system(scene):
    """Create a particle system and return its handle (-1 after Dispose)."""
    o0 = c_int32()
    _ok(_lib.opdk_scene_new_particle_system(scene, byref(o0)))
    return o0.value

_take('opdk_scene_obj_add_quad_flat', c_uint64, c_int32, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double)
def scene_obj_add_quad_flat(scene, id_, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3):
    _ok(_lib.opdk_scene_obj_add_quad_flat(scene, id_, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3))

_take('opdk_scene_obj_add_quad_tex', c_uint64, c_int32, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_int32, c_double, c_double, c_double)
def scene_obj_add_quad_tex(scene, id_, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3, tex_id, u_max, v_max, shade):
    _ok(_lib.opdk_scene_obj_add_quad_tex(scene, id_, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3, tex_id, u_max, v_max, shade))

_take('opdk_scene_obj_add_sprite', c_uint64, c_int32, c_double, c_double, c_double, c_double, c_double, c_int32, c_int32, c_int32)
def scene_obj_add_sprite(scene, id_, cx, cy, cz, w, h, sprite_id, billboard, cutout):
    """Add a billboarded 2D sprite (2D-in-3D) to an object: an alpha-textured quad of world size w×h standing with its foot at (cx,cy,cz), drawn from the sprite registered as spriteId (RGBA — e.g."""
    _ok(_lib.opdk_scene_obj_add_sprite(scene, id_, cx, cy, cz, w, h, sprite_id, billboard, cutout))

_take('opdk_scene_obj_add_sprite_quad', c_uint64, c_int32, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_int32, c_int32)
def scene_obj_add_sprite_quad(scene, id_, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3, sprite_id, cutout):
    """Add a sprite drawn on an EXPLICIT world quad given by its four corners (winding 0→1→2→3, UVs (0,1)(1,1)(1,0)(0,0))."""
    _ok(_lib.opdk_scene_obj_add_sprite_quad(scene, id_, x0, y0, z0, x1, y1, z1, x2, y2, z2, x3, y3, z3, sprite_id, cutout))

_take('opdk_scene_obj_add_tri_tex', c_uint64, c_int32, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_int32, c_double)
def scene_obj_add_tri_tex(scene, id_, x0, y0, z0, u0, v0, x1, y1, z1, u1, v1, x2, y2, z2, u2, v2, tex_id, shade):
    _ok(_lib.opdk_scene_obj_add_tri_tex(scene, id_, x0, y0, z0, u0, v0, x1, y1, z1, u1, v1, x2, y2, z2, u2, v2, tex_id, shade))

_take('opdk_scene_obj_begin', c_uint64, c_int32)
def scene_obj_begin(scene, id_):
    """Clear an object's primitives so it can be refilled (kind resets; automatic bounds restart)."""
    _ok(_lib.opdk_scene_obj_begin(scene, id_))

_take('opdk_scene_obj_clear_transform', c_uint64, c_int32)
def scene_obj_clear_transform(scene, id_):
    _ok(_lib.opdk_scene_obj_clear_transform(scene, id_))

_take('opdk_scene_obj_set_after_opaque', c_uint64, c_int32, c_int32)
def scene_obj_set_after_opaque(scene, id_, enabled):
    """Defer an opaque object until after the opaque post chain."""
    _ok(_lib.opdk_scene_obj_set_after_opaque(scene, id_, enabled))

_take('opdk_scene_obj_set_after_post', c_uint64, c_int32, c_int32)
def scene_obj_set_after_post(scene, id_, on):
    """Draws the object's sprites after the post passes: unlit, still depth-tested."""
    _ok(_lib.opdk_scene_obj_set_after_post(scene, id_, on))

_take('opdk_scene_obj_set_bounds', c_uint64, c_int32, c_double, c_double, c_double, c_double, c_double, c_double)
def scene_obj_set_bounds(scene, id_, min_x, min_y, min_z, max_x, max_y, max_z):
    """Axis-aligned bounds in the object's own space (its Transform moves them), used for behind-camera culling, the render distance and depth sorting."""
    _ok(_lib.opdk_scene_obj_set_bounds(scene, id_, min_x, min_y, min_z, max_x, max_y, max_z))

_take('opdk_scene_obj_set_cast_shadow', c_uint64, c_int32, c_int32)
def scene_obj_set_cast_shadow(scene, id_, on):
    """Whether this object casts into the sun shadow map (default true): its billboard sprites, and its quads and triangles when it is lit and opaque."""
    _ok(_lib.opdk_scene_obj_set_cast_shadow(scene, id_, on))

_take('opdk_scene_obj_set_color', c_uint64, c_int32, c_double, c_double, c_double)
def scene_obj_set_color(scene, id_, r, g, b):
    """Flat albedo OVERRIDE: replace the object's material/texture colour with (r,g,b) before lighting (it still shades). Pass r<0 to clear. Used to recolour a single routed GLB part (e.g. blue cab → red)."""
    _ok(_lib.opdk_scene_obj_set_color(scene, id_, r, g, b))

_take('opdk_scene_obj_set_depth_bias', c_uint64, c_int32, c_double)
def scene_obj_set_depth_bias(scene, id_, bias):
    """Per-object GPU depth bias (polygon offset)."""
    _ok(_lib.opdk_scene_obj_set_depth_bias(scene, id_, bias))

_take('opdk_scene_obj_set_emissive', c_uint64, c_int32, c_double, c_double, c_double)
def scene_obj_set_emissive(scene, id_, r, g, b):
    """Emissive add for an object's surfaces: col += base * (r,g,b)."""
    _ok(_lib.opdk_scene_obj_set_emissive(scene, id_, r, g, b))

_take('opdk_scene_obj_set_fresnel', c_uint64, c_int32, c_double)
def scene_obj_set_fresnel(scene, id_, f0):
    """Per-pixel Schlick fresnel reflectivity for a screen-tex mirror surface (water): grazing views mirror fully, top-down shows the water colour. f0 ≈ 0.04 for water. Negative disables (legacy per-vertex shade reflectivity)."""
    _ok(_lib.opdk_scene_obj_set_fresnel(scene, id_, f0))

_take('opdk_scene_obj_set_layers', c_uint64, c_int32, c_double)
def scene_obj_set_layers(scene, id_, mask):
    """The layers an object is in, one bit each. 1 at first."""
    _ok(_lib.opdk_scene_obj_set_layers(scene, id_, mask))

_take('opdk_scene_obj_set_lit', c_uint64, c_int32, c_int32)
def scene_obj_set_lit(scene, id_, lit):
    """Exempt an object from forward lighting (renders at its baked shade only) — e.g. the voxel torch posts, which are the light sources themselves."""
    _ok(_lib.opdk_scene_obj_set_lit(scene, id_, lit))

_take('opdk_scene_obj_set_lods', c_uint64, c_int32, c_char_p)
def scene_obj_set_lods(scene, id_, lods=None):
    """Meshes of an object by its size in the picture: mesh, size, mesh, size and so on, the finest first."""
    _ok(_lib.opdk_scene_obj_set_lods(scene, id_, _json(lods)))

_take('opdk_scene_obj_set_material', c_uint64, c_int32, c_int32)
def scene_obj_set_material(scene, id_, mat_id):
    """Give an object a material: a number or what CreateMaterial returned. -1 or none: none, or what its model file has."""
    _ok(_lib.opdk_scene_obj_set_material(scene, id_, mat_id))

_take('opdk_scene_obj_set_material_material', c_uint64, c_int32, c_uint64)
def scene_obj_set_material_material(scene, id_, material):
    _ok(_lib.opdk_scene_obj_set_material_material(scene, id_, material))

_take('opdk_scene_obj_set_material_material_part', c_uint64, c_int32, c_uint64, c_int32)
def scene_obj_set_material_material_part(scene, id_, material, part):
    _ok(_lib.opdk_scene_obj_set_material_material_part(scene, id_, material, part))

_take('opdk_scene_obj_set_material_part', c_uint64, c_int32, c_int32, c_int32)
def scene_obj_set_material_part(scene, id_, mat_id, part):
    """The same for one part of a mesh, counted from 0."""
    _ok(_lib.opdk_scene_obj_set_material_part(scene, id_, mat_id, part))

_take('opdk_scene_obj_set_mesh', c_uint64, c_int32, c_uint64)
def scene_obj_set_mesh(scene, id_, mesh):
    """Show a mesh in an object, in place of its primitives. none empties the object."""
    _ok(_lib.opdk_scene_obj_set_mesh(scene, id_, mesh))

_take('opdk_scene_obj_set_normal', c_uint64, c_int32, c_double, c_double, c_double)
def scene_obj_set_normal(scene, id_, nx, ny, nz):
    """Mark this object as a planar group facing (nx,ny,nz); it's skipped when the camera is on its back side (axis-aligned back-face culling). Pass 0,0,0 to disable."""
    _ok(_lib.opdk_scene_obj_set_normal(scene, id_, nx, ny, nz))

_take('opdk_scene_obj_set_overlay', c_uint64, c_int32, c_int32)
def scene_obj_set_overlay(scene, id_, on):
    """Mark an object as an overlay: drawn last, over a freshly-cleared depth buffer, so it always renders on top of the world (first-person weapon viewmodels)."""
    _ok(_lib.opdk_scene_obj_set_overlay(scene, id_, on))

_take('opdk_scene_obj_set_param', c_uint64, c_int32, c_char_p, c_char_p, c_char_p, c_char_p, c_char_p)
def scene_obj_set_param(scene, id_, name, x=None, y=None, z=None, w=None):
    """One value of the material's params for this object alone: 1 to 4 numbers, or a table of them. None: back to the material's."""
    _ok(_lib.opdk_scene_obj_set_param(scene, id_, _text(name), _json(x), _json(y), _json(z), _json(w)))

_take('opdk_scene_obj_set_parent', c_uint64, c_int32, c_char_p)
def scene_obj_set_parent(scene, id_, parent=None):
    """Place an object relative to another one: its transform counts in the space of parent, and it hides with it. none, 0 or -1: no parent, the object stays where it is."""
    _ok(_lib.opdk_scene_obj_set_parent(scene, id_, _json(parent)))

_take('opdk_scene_obj_set_pass', c_uint64, c_int32, c_int32, c_double, c_double, c_double, c_int32)
def scene_obj_set_pass(scene, id_, pass_, r, g, b, a):
    """pass 0 = opaque (drawn front→back), 1 = transparent (back→front). r,g,b,a is the colour used by flat-quad objects."""
    _ok(_lib.opdk_scene_obj_set_pass(scene, id_, pass_, r, g, b, a))

_take('opdk_scene_obj_set_post_mask', c_uint64, c_int32, c_int32)
def scene_obj_set_post_mask(scene, id_, value):
    """Override opaque alpha until the opaque passes consume it, 255 to reset."""
    _ok(_lib.opdk_scene_obj_set_post_mask(scene, id_, value))

_take('opdk_scene_obj_set_screen_tex', c_uint64, c_int32, c_int32)
def scene_obj_set_screen_tex(scene, id_, on):
    """Sample this object's texture by screen pixel instead of UV."""
    _ok(_lib.opdk_scene_obj_set_screen_tex(scene, id_, on))

_take('opdk_scene_obj_set_screen_tex_ripple', c_uint64, c_int32, c_double, c_double, c_double)
def scene_obj_set_screen_tex_ripple(scene, id_, amp, freq, speed):
    """Animated distortion of a screen-tex (mirror) surface's sampling — water reflection ripple. amp = max offset in RTT pixels (0 = off), freq = world-space wave frequency, speed = animation rate (uses SetTime's clock)."""
    _ok(_lib.opdk_scene_obj_set_screen_tex_ripple(scene, id_, amp, freq, speed))

_take('opdk_scene_obj_set_sprite_light', c_uint64, c_int32, c_double)
def scene_obj_set_sprite_light(scene, id_, amount):
    """Scene light share on the object's sprites, 0..1; 0 (default) = own colours."""
    _ok(_lib.opdk_scene_obj_set_sprite_light(scene, id_, amount))

_take('opdk_scene_obj_set_sprite_sway', c_uint64, c_int32, c_double, c_double)
def scene_obj_set_sprite_sway(scene, id_, amp, speed):
    _ok(_lib.opdk_scene_obj_set_sprite_sway(scene, id_, amp, speed))

_take('opdk_scene_obj_set_style_tag', c_uint64, c_int32, c_int32, c_double)
def scene_obj_set_style_tag(scene, id_, tag, anchor=-1):
    """Set the object tag and optional local bounds origin as a fraction of height."""
    _ok(_lib.opdk_scene_obj_set_style_tag(scene, id_, tag, anchor))

_take('opdk_scene_obj_set_surface_shader', c_uint64, c_int32, c_char_p)
def scene_obj_set_surface_shader(scene, id_, frag_src):
    """Attach a CUSTOM fragment shader to a screen-tex surface."""
    _ok(_lib.opdk_scene_obj_set_surface_shader(scene, id_, _text(frag_src)))

_take('opdk_scene_obj_set_surface_shader_options', c_uint64, c_int32, c_char_p, c_char_p)
def scene_obj_set_surface_shader_options(scene, id_, frag_src, options=None):
    """With options: space = "display" (default) or "linear", what the shader gives."""
    _ok(_lib.opdk_scene_obj_set_surface_shader_options(scene, id_, _text(frag_src), _json(options)))

_take('opdk_scene_obj_set_surface_texture2', c_uint64, c_int32, c_int32)
def scene_obj_set_surface_texture2(scene, id_, tex_id):
    """uTex2 of a custom surface shader; negative = none."""
    _ok(_lib.opdk_scene_obj_set_surface_texture2(scene, id_, tex_id))

_take('opdk_scene_obj_set_terrain_maps', c_uint64, c_int32, c_int32, c_int32, c_double)
def scene_obj_set_terrain_maps(scene, id_, normal_tex, tint_tex, map_size):
    """Terrain program maps for a splat object; negative id = none, both = plain splat shading. Normal RGB = n * 0.5 + 0.5 (y up), tint 128 = unchanged; uv = world xz / mapSize."""
    _ok(_lib.opdk_scene_obj_set_terrain_maps(scene, id_, normal_tex, tint_tex, map_size))

_take('opdk_scene_obj_set_terrain_splat', c_uint64, c_int32, c_int32, c_int32, c_int32, c_int32, c_int32, c_double, c_double, c_double)
def scene_obj_set_terrain_splat(scene, id_, splat_sprite_id, tex1, tex2, tex3, tex4, world_w, world_h, uv_scale):
    """TERRAIN SPLAT shading for an object (the terrain floor): the GPU blends four layer textures per PIXEL by the weight sprite (an ARGB image, R/G/B/A = layer 1..4 — see Splatmap.RegisterSprite), so painted paths/beaches feather smoothly instead of cutting at quad edges."""
    _ok(_lib.opdk_scene_obj_set_terrain_splat(scene, id_, splat_sprite_id, tex1, tex2, tex3, tex4, world_w, world_h, uv_scale))

_take('opdk_scene_obj_set_tint', c_uint64, c_int32, c_double, c_double, c_double)
def scene_obj_set_tint(scene, id_, r, g, b):
    """Per-channel colour multiply for an object's textured surfaces (1,1,1 = none). Cheap way to flash/tint a model (e.g. a hurt enemy red)."""
    _ok(_lib.opdk_scene_obj_set_tint(scene, id_, r, g, b))

_take('opdk_scene_obj_set_transform', c_uint64, c_int32, c_char_p)
def scene_obj_set_transform(scene, id_, m=None):
    """Optional model matrix (Lua table of 16 numbers, row-major). none/empty = identity."""
    _ok(_lib.opdk_scene_obj_set_transform(scene, id_, _json(m)))

_take('opdk_scene_obj_set_transform16', c_uint64, c_int32, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double)
def scene_obj_set_transform16(scene, id_, m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15):
    """Fast per-frame transform setter: 16 row-major doubles, no Lua-table marshaling and no per-call allocation (reuses the object's matrix array). Use this on the hot path instead of Int32,System, which boxes a Table and allocates every call."""
    _ok(_lib.opdk_scene_obj_set_transform16(scene, id_, m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15))

_take('opdk_scene_obj_set_uv_scroll', c_uint64, c_int32, c_double, c_double)
def scene_obj_set_uv_scroll(scene, id_, du, dv):
    """Scroll an object's texture: uv moves by (du, dv) per second of the shader clock (SetTime), on the textured quads and triangles of both rasterizers. 0, 0 = still (default; non-zero keeps the object out of the static merge)."""
    _ok(_lib.opdk_scene_obj_set_uv_scroll(scene, id_, du, dv))

_take('opdk_scene_obj_set_uv_warp', c_uint64, c_int32, c_double, c_double)
def scene_obj_set_uv_warp(scene, id_, amp, freq):
    """Wobble an object's texture (liquids): uv shifts by up to amp along two crossed world-space waves of frequency freq, animated by the shader clock. Per pixel on the GPU, per vertex on the CPU. 0 amplitude = off (default)."""
    _ok(_lib.opdk_scene_obj_set_uv_warp(scene, id_, amp, freq))

_take('opdk_scene_obj_set_visible', c_uint64, c_int32, c_int32)
def scene_obj_set_visible(scene, id_, v):
    _ok(_lib.opdk_scene_obj_set_visible(scene, id_, v))

_take('opdk_scene_obj_set_water_colors', c_uint64, c_int32, c_double, c_double, c_double)
def scene_obj_set_water_colors(scene, id_, dr, dg, db):
    """Depth tint for a screen-tex water surface: the per-vertex shade slot (0..1) lerps the under-mirror colour from the object's base colour (shallow) to this deep colour."""
    _ok(_lib.opdk_scene_obj_set_water_colors(scene, id_, dr, dg, db))

_take('opdk_scene_obj_set_xray', c_uint64, c_int32, c_double)
def scene_obj_set_xray(scene, id_, alpha):
    """X-RAY silhouette for a sprite object: where its billboards are OCCLUDED by world geometry they re-draw as a faint ghost (depth-greater pass at this alpha, 0..1; 0 = off)."""
    _ok(_lib.opdk_scene_obj_set_xray(scene, id_, alpha))

_take('opdk_scene_obj_stamp_triangles', c_uint64, c_int32, c_int32, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double)
def scene_obj_stamp_triangles(scene, id_, source, x, y, z, c, s, height, dx, dz, shade):
    """Append a flat triangle mesh on a slope. c and s are scaled yaw cosine and sine."""
    _ok(_lib.opdk_scene_obj_stamp_triangles(scene, id_, source, x, y, z, c, s, height, dx, dz, shade))

_take('opdk_scene_pack_cold_images', c_uint64)
def scene_pack_cold_images(scene):
    """compact pending uploads and release duplicate preload references under the loading cover."""
    _ok(_lib.opdk_scene_pack_cold_images(scene))

_take('opdk_scene_probe_texture_memory', c_uint64, c_char_p, c_int32)
def scene_probe_texture_memory(scene):
    """capture only, sample private bytes around one 64 MiB upload and deletion on the render thread."""
    return _read(lambda *to: _lib.opdk_scene_probe_texture_memory(scene, *to))

_take('opdk_scene_project', c_uint64, c_double, c_double, c_double, POINTER(c_double), POINTER(c_double), POINTER(c_int32))
def scene_project(scene, wx, wy, wz):
    """Project a world point to screen pixels using the scene camera: returns (sx, sy, inFront). inFront is false when the point is behind the near plane."""
    o0 = c_double()
    o1 = c_double()
    o2 = c_int32()
    _ok(_lib.opdk_scene_project(scene, wx, wy, wz, byref(o0), byref(o1), byref(o2)))
    return o0.value, o1.value, o2.value != 0

_take('opdk_scene_ps_burst', c_uint64, c_int32, c_double, c_double, c_double, c_int32, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_int32)
def scene_ps_burst(scene, id_, x, y, z, count, dir_x, dir_y, dir_z, spread, speed, r, g, b, color_jitter, a0, size0, size1, life, life_var, gravity, drag, additive):
    """Emit count particles from (x,y,z) in random directions (biased toward dir if its length > 0) at up to speed, with colour jitter and per-particle life variation. A one-call helper for impacts / puffs / muzzle flashes."""
    _ok(_lib.opdk_scene_ps_burst(scene, id_, x, y, z, count, dir_x, dir_y, dir_z, spread, speed, r, g, b, color_jitter, a0, size0, size1, life, life_var, gravity, drag, additive))

_take('opdk_scene_ps_clear', c_uint64, c_int32)
def scene_ps_clear(scene, id_):
    """Remove all live particles from a system."""
    _ok(_lib.opdk_scene_ps_clear(scene, id_))

_take('opdk_scene_ps_count', c_uint64, c_int32, POINTER(c_int32))
def scene_ps_count(scene, id_):
    """Live particle count (e.g. to know when an effect has finished)."""
    o0 = c_int32()
    _ok(_lib.opdk_scene_ps_count(scene, id_, byref(o0)))
    return o0.value

_take('opdk_scene_ps_emit', c_uint64, c_int32, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_int32)
def scene_ps_emit(scene, id_, x, y, z, vx, vy, vz, r, g, b, a0, size0, size1, life, gravity, drag, additive):
    """Emit one particle. Colour r,g,b are 0-255; a0 is start opacity 0-1; size0→size1 is the billboard size (world units) over its life; additive!=0 glows (else alpha-blends)."""
    _ok(_lib.opdk_scene_ps_emit(scene, id_, x, y, z, vx, vy, vz, r, g, b, a0, size0, size1, life, gravity, drag, additive))

_take('opdk_scene_ps_set_cap', c_uint64, c_int32, c_int32)
def scene_ps_set_cap(scene, id_, cap):
    """Max live particles a system will hold (default 4000). Raise it for heavy showcases; extra emits beyond the cap are dropped."""
    _ok(_lib.opdk_scene_ps_set_cap(scene, id_, cap))

_take('opdk_scene_ps_set_gain', c_uint64, c_int32, c_double)
def scene_ps_set_gain(scene, id_, k):
    """Multiply the light of a system's particles, 0 to 1000 (default 1). Only in scenes with a tone curve, exposure or linear light."""
    _ok(_lib.opdk_scene_ps_set_gain(scene, id_, k))

_take('opdk_scene_ps_set_next_curves', c_uint64, c_int32, c_int32, c_int32)
def scene_ps_set_next_curves(scene, id_, size_curve, fade_curve):
    """Size/fade CURVES for particles emitted next. sizeCurve: 0 linear, 1 ease-out, 2 pop (grow then shrink). fadeCurve: 0 linear, 1 smooth in/out, 2 flash (bright pop, long tail). The flat linear defaults match the old behaviour."""
    _ok(_lib.opdk_scene_ps_set_next_curves(scene, id_, size_curve, fade_curve))

_take('opdk_scene_ps_set_next_rotation', c_uint64, c_int32, c_double, c_double)
def scene_ps_set_next_rotation(scene, id_, rot_deg, rot_vel_deg_per_sec):
    """Billboard SPIN for particles emitted next: start angle (deg; < 0 = random per particle) + spin rate (deg/s; bursts randomize magnitude ±50% and sign per particle). Tumbling leaves / sakura petals / debris. 0,0 = off (default)."""
    _ok(_lib.opdk_scene_ps_set_next_rotation(scene, id_, rot_deg, rot_vel_deg_per_sec))

_take('opdk_scene_ps_set_sprite', c_uint64, c_int32, c_int32)
def scene_ps_set_sprite(scene, id_, sprite_id):
    """Stamp this sprite onto particles emitted next into the system (-1 = flat square)."""
    _ok(_lib.opdk_scene_ps_set_sprite(scene, id_, sprite_id))

_take('opdk_scene_ps_update', c_uint64, c_int32, c_double)
def scene_ps_update(scene, id_, dt):
    """Advance a system's simulation by dt seconds (gravity, drag, motion, ageing)."""
    _ok(_lib.opdk_scene_ps_update(scene, id_, dt))

_take('opdk_scene_purge_model_textures', c_uint64)
def scene_purge_model_textures(scene):
    """Frees all model textures; only with no model objects left. Register restores them."""
    _ok(_lib.opdk_scene_purge_model_textures(scene))

_take('opdk_scene_refresh_environment', c_uint64)
def scene_refresh_environment(scene):
    """Make the environment's picture again, a part each frame."""
    _ok(_lib.opdk_scene_refresh_environment(scene))

_take('opdk_scene_register_sprite_from_texture', c_uint64, c_int32, c_uint64)
def scene_register_sprite_from_texture(scene, sprite_id, tex):
    """Capture a Texture's pixels as a particle sprite, so any drawn/loaded image can be used as a particle (main-thread; one-off at load)."""
    _ok(_lib.opdk_scene_register_sprite_from_texture(scene, sprite_id, tex))

_take('opdk_scene_register_texture', c_uint64, c_int32, c_char_p, c_int32, c_int32)
def scene_register_texture(scene, id_, pixels, w, h):
    _ok(_lib.opdk_scene_register_texture(scene, id_, _json(pixels), w, h))

_take('opdk_scene_register_texture_from_image', c_uint64, c_int32, c_uint64)
def scene_register_texture_from_image(scene, id_, tex):
    """Register a texture for the rasterizer from an existing Texture by reading its pixels back from the GPU (alpha is dropped — the rasterizer treats textures as opaque). One-off cost; call at load time, not per frame."""
    _ok(_lib.opdk_scene_register_texture_from_image(scene, id_, tex))

_take('opdk_scene_register_texture_tinted', c_uint64, c_int32, c_int32, c_int32, c_int32, c_int32)
def scene_register_texture_tinted(scene, id_, src_id, r, g, b):
    """Register texture id as a recolour of the registered texture srcId: every texel takes the colour (r, g, b 0..255) scaled by how bright it is against the source's average, so the grain stays and the average becomes the colour."""
    _ok(_lib.opdk_scene_register_texture_tinted(scene, id_, src_id, r, g, b))

_take('opdk_scene_reload_material', c_uint64, c_uint64)
def scene_reload_material(scene, material):
    """Reads the file of a material and its pictures again. False when the file is missing."""
    return _ok(_lib.opdk_scene_reload_material(scene, material)) != 0

_take('opdk_scene_remove_post_pass', c_uint64, c_char_p)
def scene_remove_post_pass(scene, name):
    """Delete a pass and its inputs."""
    _ok(_lib.opdk_scene_remove_post_pass(scene, _text(name)))

_take('opdk_scene_render', c_uint64)
def scene_render(scene):
    """Clear depth (raster) / reset accumulation (raytrace) as needed, then render every visible object with the active renderer. Does not touch the colour buffer's background (draw your sky/clear first) and does not Upload (call Upload after)."""
    _ok(_lib.opdk_scene_render(scene))

_take('opdk_scene_render_view', c_uint64, c_int32, c_double, c_double, c_double, c_double, c_double, c_double, c_int32, c_int32, c_int32, c_int32)
def scene_render_view(scene, tex_id, cx, cy, cz, yaw_deg, pitch_deg, fov_deg, clr, clg, clb, flip_x):
    _ok(_lib.opdk_scene_render_view(scene, tex_id, cx, cy, cz, yaw_deg, pitch_deg, fov_deg, clr, clg, clb, flip_x))

_take('opdk_scene_render_view_ex', c_uint64, c_int32, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_int32, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_int32, c_int32, c_int32)
def scene_render_view_ex(scene, tex_id, ex, ey, ez, fx, fy, fz, ux, uy, uz, fov_deg, mirrored, cpx, cpy, cpz, cnx, cny, cnz, sx0, sy0, sx1, sy1, clr, clg, clb):
    """Render the scene from any camera into texture texId (reduced res per SetReflectionScale), for portals, mirrors and monitors."""
    _ok(_lib.opdk_scene_render_view_ex(scene, tex_id, ex, ey, ez, fx, fy, fz, ux, uy, uz, fov_deg, mirrored, cpx, cpy, cpz, cnx, cny, cnz, sx0, sy0, sx1, sy1, clr, clg, clb))

_take('opdk_scene_render_view_reflect', c_uint64, c_int32, c_double, c_double, c_double, c_double, c_double, c_double, c_int32, c_int32, c_int32)
def scene_render_view_reflect(scene, tex_id, px, py, pz, nx, ny, nz, clr, clg, clb):
    """Render the scene's TRUE planar reflection about the plane through (px,py,pz) with normal (nx,ny,nz) into texture texId (reduced res per SetReflectionScale)."""
    _ok(_lib.opdk_scene_render_view_reflect(scene, tex_id, px, py, pz, nx, ny, nz, clr, clg, clb))

_take('opdk_scene_set_ambient', c_uint64, c_double, c_double, c_double)
def scene_set_ambient(scene, r, g, b):
    """Global ambient light (linear, added to every lit face so nothing is pure black)."""
    _ok(_lib.opdk_scene_set_ambient(scene, r, g, b))

_take('opdk_scene_set_ambient_occlusion', c_uint64, c_char_p)
def scene_set_ambient_occlusion(scene, options=None):
    """Less ambient light in corners, for materials: radius (world units), strength, quality, plain = also for lit objects without a material. none or false: off."""
    _ok(_lib.opdk_scene_set_ambient_occlusion(scene, _json(options)))

_take('opdk_scene_set_antialias', c_uint64, c_char_p, c_double, c_char_p, c_int32)
def scene_set_antialias(scene, mode=None, sharpness=0.3):
    """Edge smoothing: false or "none", true or "fxaa", "msaa2", "msaa4", "taa". sharpness 0 to 1, for "taa". Returns the mode in use."""
    return _read(lambda *to: _lib.opdk_scene_set_antialias(scene, _json(mode), sharpness, *to))

_take('opdk_scene_set_bind_props', c_uint64, c_int32)
def scene_set_bind_props(scene, enabled):
    """No effect: models are always packed."""
    _ok(_lib.opdk_scene_set_bind_props(scene, enabled))

_take('opdk_scene_set_black_sky', c_uint64, c_int32)
def scene_set_black_sky(scene, on):
    """Clear to black and suspend the GPU sky until restored or replaced. Off by default."""
    _ok(_lib.opdk_scene_set_black_sky(scene, on))

_take('opdk_scene_set_camera_angles', c_uint64, c_double, c_double)
def scene_set_camera_angles(scene, yaw_deg, pitch_deg):
    """Look direction in degrees. Yaw turns about +Y; +pitch looks up (clamped ±89.9). Rebuilds the right/up/forward basis used by the rasterizer and Project."""
    _ok(_lib.opdk_scene_set_camera_angles(scene, yaw_deg, pitch_deg))

_take('opdk_scene_set_camera_far', c_uint64, c_double)
def scene_set_camera_far(scene, distance):
    """Far plane in world units, up to 100000. 0 = automatic."""
    _ok(_lib.opdk_scene_set_camera_far(scene, distance))

_take('opdk_scene_set_camera_fov', c_uint64, c_double)
def scene_set_camera_fov(scene, fov_deg):
    """Vertical field of view in degrees; updates the projection scale."""
    _ok(_lib.opdk_scene_set_camera_fov(scene, fov_deg))

_take('opdk_scene_set_camera_layers', c_uint64, c_double)
def scene_set_camera_layers(scene, mask):
    """The layers the camera and the views show. All at first."""
    _ok(_lib.opdk_scene_set_camera_layers(scene, mask))

_take('opdk_scene_set_camera_near', c_uint64, c_double)
def scene_set_camera_near(scene, near_z):
    """Near clip plane (camera-space z, at least 0.01: a nearer plane leaves the 24-bit depth buffer almost no precision a few units away)."""
    _ok(_lib.opdk_scene_set_camera_near(scene, near_z))

_take('opdk_scene_set_camera_ortho', c_uint64, c_double)
def scene_set_camera_ortho(scene, height):
    """Orthographic view, height in world units from the bottom to the top of the picture. 0 = perspective."""
    _ok(_lib.opdk_scene_set_camera_ortho(scene, height))

_take('opdk_scene_set_camera_position', c_uint64, c_double, c_double, c_double)
def scene_set_camera_position(scene, x, y, z):
    """Eye position in world space."""
    _ok(_lib.opdk_scene_set_camera_position(scene, x, y, z))

_take('opdk_scene_set_camera_roll', c_uint64, c_double)
def scene_set_camera_roll(scene, deg):
    """Tilt the camera about its view axis, in degrees, clockwise when positive. SetCameraAngles keeps it."""
    _ok(_lib.opdk_scene_set_camera_roll(scene, deg))

_take('opdk_scene_set_color', c_uint64, c_float, c_float, c_float)
def scene_set_color(scene, r, g, b):
    _ok(_lib.opdk_scene_set_color(scene, r, g, b))

_take('opdk_scene_set_color_grade', c_uint64, c_double, c_double, c_double, c_double)
def scene_set_color_grade(scene, exposure, r, g, b):
    """Colour grade folded into the diorama post pass: exposure multiply + per-channel tint (day/night mood — dusk oranges, night blues). 1,1,1,1 = neutral. Needs SetDiorama on."""
    _ok(_lib.opdk_scene_set_color_grade(scene, exposure, r, g, b))

_take('opdk_scene_set_contact_shadows', c_uint64, c_char_p)
def scene_set_contact_shadows(scene, options=None):
    """Short sun shadows where things touch: length and thickness (world units), strength, quality, plain as in SetAmbientOcclusion. none or false: off."""
    _ok(_lib.opdk_scene_set_contact_shadows(scene, _json(options)))

_take('opdk_scene_set_diorama', c_uint64, c_int32, c_double, c_double, c_double, c_double)
def scene_set_diorama(scene, on, tilt, sat, vig, bloom=0):
    """diorama 'diorama' post grade (GPU rasterizer): a cheap screen-space tilt-shift (sharp middle band, blur to the top/bottom) + saturation/contrast/vignette + bloom."""
    _ok(_lib.opdk_scene_set_diorama(scene, on, tilt, sat, vig, bloom))

_take('opdk_scene_set_distance_blur', c_uint64, c_int32, c_double, c_double)
def scene_set_distance_blur(scene, on, near_z, far_z):
    """Deprecated no-op (the old distance blur). Kept so older scripts don't break — use SetDiorama."""
    _ok(_lib.opdk_scene_set_distance_blur(scene, on, near_z, far_z))

_take('opdk_scene_set_dry_terrain', c_uint64, c_int32)
def scene_set_dry_terrain(scene, on):
    """Specialize dry terrain without clip planes."""
    _ok(_lib.opdk_scene_set_dry_terrain(scene, on))

_take('opdk_scene_set_environment', c_uint64, c_char_p)
def scene_set_environment(scene, options=None):
    """Light materials from a picture of the surroundings, none = off."""
    _ok(_lib.opdk_scene_set_environment(scene, _json(options)))

_take('opdk_scene_set_exposure', c_uint64, c_char_p)
def scene_set_exposure(scene, value=None):
    """A number: multiply the light before the tone curve, 0 to 1000, 1 = off. A table: follow the brightness of the picture; it changes the settings it names: auto, min, max, key, speed, bias."""
    _ok(_lib.opdk_scene_set_exposure(scene, _json(value)))

_take('opdk_scene_set_fog', c_uint64, c_int32, c_double, c_double, c_double, c_double, c_double)
def scene_set_fog(scene, on, r, g, b, start, end):
    """Distance fog: pixels fade to (r,g,b) (0-255) between camera depths start and end. on=false disables."""
    _ok(_lib.opdk_scene_set_fog(scene, on, r, g, b, start, end))

_take('opdk_scene_set_fog_sky', c_uint64, c_int32, c_double, c_double, c_double, c_double)
def scene_set_fog_sky(scene, slot, x, y, z, w):
    """Fog colour by view direction, slot 0..5; slot 0 w above 0 = on."""
    _ok(_lib.opdk_scene_set_fog_sky(scene, slot, x, y, z, w))

_take('opdk_scene_set_gpu_only_pixels', c_uint64, c_int32)
def scene_set_gpu_only_pixels(scene, min_pixels):
    """drop CPU pixels two frames after GPU upload at or above minPixels (0 disables). reload on renderer switch."""
    _ok(_lib.opdk_scene_set_gpu_only_pixels(scene, min_pixels))

_take('opdk_scene_set_gpu_timers', c_uint64, c_int32)
def scene_set_gpu_timers(scene, on):
    """Measure the GPU time of each render pass, read some frames later without waiting. Off by default; needs a driver with timer queries."""
    _ok(_lib.opdk_scene_set_gpu_timers(scene, on))

_take('opdk_scene_set_grass_bounds', c_uint64, c_int32)
def scene_set_grass_bounds(scene, on):
    """Reject empty and offscreen grass cards before shading. Off by default."""
    _ok(_lib.opdk_scene_set_grass_bounds(scene, on))

_take('opdk_scene_set_grass_cells', c_uint64, c_uint64)
def scene_set_grass_cells(scene, layers):
    """Skip empty first-layer grass cells using the bound terrain splat. Pass none to disable."""
    _ok(_lib.opdk_scene_set_grass_cells(scene, layers))

_take('opdk_scene_set_grass_light', c_uint64, c_int32)
def scene_set_grass_light(scene, on):
    """Share ambient and rim lighting across each rooted grass card."""
    _ok(_lib.opdk_scene_set_grass_light(scene, on))

_take('opdk_scene_set_grass_trim', c_uint64, c_int32)
def scene_set_grass_trim(scene, on):
    """Trim transparent margins on rooted grass. Enable before uploading the atlas."""
    _ok(_lib.opdk_scene_set_grass_trim(scene, on))

_take('opdk_scene_set_ground_sprite_light', c_uint64, c_double, c_double, c_double)
def scene_set_ground_sprite_light(scene, dx, dz, len_scale):
    """Set the cast-shadow light for ground-flat sprites (billboard mode 3): the horizontal direction the silhouette stretches in (dx,dz) and a length scale (≈ 1/tan(sun elevation))."""
    _ok(_lib.opdk_scene_set_ground_sprite_light(scene, dx, dz, len_scale))

_take('opdk_scene_set_ground_style', c_uint64, c_int32, c_int32)
def scene_set_ground_style(scene, ground_shadows, blend_grass):
    """scale receiver offsets by texel size and blend grass with terrain, both off by default."""
    _ok(_lib.opdk_scene_set_ground_style(scene, ground_shadows, blend_grass))

_take('opdk_scene_set_height_fog', c_uint64, c_char_p)
def scene_set_height_fog(scene, values=None):
    """Fog that thins with height, on top of SetFog. Keys not named keep their value; none or false: off."""
    _ok(_lib.opdk_scene_set_height_fog(scene, _json(values)))

_take('opdk_scene_set_image_streaming', c_uint64, c_int32, c_int32, c_int32)
def scene_set_image_streaming(scene, stream, retry, warm):
    """opt in to worker reloads, one outdoor retry per cover and sprite preloading."""
    _ok(_lib.opdk_scene_set_image_streaming(scene, stream, retry, warm))

_take('opdk_scene_set_indexed_props', c_uint64, c_int32)
def scene_set_indexed_props(scene, enabled):
    """No effect: models are always packed."""
    _ok(_lib.opdk_scene_set_indexed_props(scene, enabled))

_take('opdk_scene_set_instance_props', c_uint64, c_int32)
def scene_set_instance_props(scene, enabled):
    """Batch matching opaque bind poses in the extended world pass. Opt in before the first render."""
    _ok(_lib.opdk_scene_set_instance_props(scene, enabled))

_take('opdk_scene_set_lamp_shadows', c_uint64, c_char_p)
def scene_set_lamp_shadows(scene, value=None):
    """Limits of the lamp shadows: tiles (0 = none, a spot takes one, a point lamp six), size of the atlas, perFrame, softness, lightSize, contact. none: by the 3D quality."""
    _ok(_lib.opdk_scene_set_lamp_shadows(scene, _json(value)))

_take('opdk_scene_set_light_color', c_uint64, c_int32, c_double, c_double, c_double, c_double)
def scene_set_light_color(scene, index, r, g, b, intensity):
    """update one light by zero-based insertion index since the last clear."""
    _ok(_lib.opdk_scene_set_light_color(scene, index, r, g, b, intensity))

_take('opdk_scene_set_light_grid', c_uint64, c_int32)
def scene_set_light_grid(scene, on):
    """Per-cell ranged point lights for terrain, EXT world program and grass tile. Off by default. Exact up to 8 lights per 8-unit cell."""
    _ok(_lib.opdk_scene_set_light_grid(scene, on))

_take('opdk_scene_set_lighting', c_uint64, c_int32)
def scene_set_lighting(scene, on):
    """Enable/disable the rasterizer's forward lighting (off by default; the raytracer has its own lighting). When on, faces are lit by the ambient + sun + point lights."""
    _ok(_lib.opdk_scene_set_lighting(scene, on))

_take('opdk_scene_set_linear_light', c_uint64, c_int32)
def scene_set_linear_light(scene, on):
    """Light in linear light instead of display values. Light and glow numbers then count as linear. Off by default."""
    _ok(_lib.opdk_scene_set_linear_light(scene, on))

_take('opdk_scene_set_local_light_cells', c_uint64, c_int32)
def scene_set_local_light_cells(scene, on):
    """Fit and reuse the grid for bounded light sets. Off by default."""
    _ok(_lib.opdk_scene_set_local_light_cells(scene, on))

_take('opdk_scene_set_memory_group', c_uint64, c_char_p, c_char_p)
def scene_set_memory_group(scene, name, path_part):
    """Count files whose path contains pathPart under their own keys in the memory reports. none removes the group."""
    _ok(_lib.opdk_scene_set_memory_group(scene, _text(name), _text(path_part)))

_take('opdk_scene_set_memory_options', c_uint64, c_int32, c_int32, c_int32, c_int32)
def scene_set_memory_options(scene, pixels, models, uploads, maps):
    """opt in to file pixel release, fitted model arrays, upload trimming and map cache cleanup."""
    _ok(_lib.opdk_scene_set_memory_options(scene, pixels, models, uploads, maps))

_take('opdk_scene_set_merge_quads', c_uint64, c_int32)
def scene_set_merge_quads(scene, enabled):
    """Join consecutive see-through quads with matching render state. On by default, same picture."""
    _ok(_lib.opdk_scene_set_merge_quads(scene, enabled))

_take('opdk_scene_set_mode', c_uint64, c_char_p)
def scene_set_mode(scene, mode):
    """Choose the renderer: "raster" (default) or "raytrace"/"rt" (path tracer). Switching drops any cached/accumulated state."""
    _ok(_lib.opdk_scene_set_mode(scene, _text(mode)))

_take('opdk_scene_set_motion_blur', c_uint64, c_char_p)
def scene_set_motion_blur(scene, options=None):
    """Blur along the motion of camera and objects: amount = share of the way in 1/60 s, length = longest blur as a share of the picture's height, quality. none or false: off."""
    _ok(_lib.opdk_scene_set_motion_blur(scene, _json(options)))

_take('opdk_scene_set_opacity', c_uint64, c_float)
def scene_set_opacity(scene, o):
    _ok(_lib.opdk_scene_set_opacity(scene, o))

_take('opdk_scene_set_outdoor_images', c_uint64, c_int32)
def scene_set_outdoor_images(scene, visible):
    """park reloadable outdoor images while their layers are hidden, restoring under cover."""
    _ok(_lib.opdk_scene_set_outdoor_images(scene, visible))

_take('opdk_scene_set_outline', c_uint64, c_int32, c_int32, c_int32, c_double)
def scene_set_outline(scene, r, g, b, thickness_px):
    """Toon OUTLINE for the rendered scene: silhouette ink of the given colour and pixel thickness with an anti-aliased rim. GPU scenes run it as a post shader; CPU scenes fall back to ApplyOutline after the raster. 0 thickness = off."""
    _ok(_lib.opdk_scene_set_outline(scene, r, g, b, thickness_px))

_take('opdk_scene_set_pass_texture', c_uint64, c_char_p, c_char_p, c_int32)
def scene_set_pass_texture(scene, pass_, name, texture):
    """Bind a registered texture to one post sampler, negative to detach."""
    _ok(_lib.opdk_scene_set_pass_texture(scene, _text(pass_), _text(name), texture))

_take('opdk_scene_set_pass_uniform', c_uint64, c_char_p, c_char_p, c_double, c_double, c_double, c_double)
def scene_set_pass_uniform(scene, pass_, name, x, y=float("nan"), z=float("nan"), w=float("nan")):
    """Set a named float or vector on one post pass."""
    _ok(_lib.opdk_scene_set_pass_uniform(scene, _text(pass_), _text(name), x, y, z, w))

_take('opdk_scene_set_post_pass', c_uint64, c_char_p, c_char_p)
def scene_set_post_pass(scene, name, options=None):
    """The same from a table: source, phase, blend, scale, output (a target), inputs {sampler = target}, space ("display" or "linear"), uniforms {name = number or table}."""
    _ok(_lib.opdk_scene_set_post_pass(scene, _text(name), _json(options)))

_take('opdk_scene_set_post_pass_5', c_uint64, c_char_p, c_char_p, c_double, c_char_p, c_char_p)
def scene_set_post_pass_5(scene, name, source, scale=1, blend="replace", phase="final"):
    """Add or replace a named full-screen shader at the opaque or final scene boundary."""
    _ok(_lib.opdk_scene_set_post_pass_5(scene, _text(name), _text(source), scale, _text(blend), _text(phase)))

_take('opdk_scene_set_post_shader', c_uint64, c_char_p)
def scene_set_post_shader(scene, frag_src):
    """Attach a CUSTOM full-screen post-process fragment shader (GPU rasterizer)."""
    _ok(_lib.opdk_scene_set_post_shader(scene, _text(frag_src)))

_take('opdk_scene_set_post_uniform', c_uint64, c_int32, c_double, c_double, c_double, c_double)
def scene_set_post_uniform(scene, slot, x, y, z, w):
    """Set uUser[slot] (slot 0..3) for the custom post shader."""
    _ok(_lib.opdk_scene_set_post_uniform(scene, slot, x, y, z, w))

_take('opdk_scene_set_profile', c_uint64, c_int32)
def scene_set_profile(scene, on):
    """Debug GPU timing: glFinish after each Render pass, durations for GetProfile. Off by default."""
    _ok(_lib.opdk_scene_set_profile(scene, on))

_take('opdk_scene_set_profile_sync', c_uint64, c_int32)
def scene_set_profile_sync(scene, on):
    """true (default): SetProfile waits for the GPU per pass; false: CPU submit time only."""
    _ok(_lib.opdk_scene_set_profile_sync(scene, on))

_take('opdk_scene_set_prop_bounds', c_uint64, c_int32)
def scene_set_prop_bounds(scene, on):
    """Reuse static model bounds for view and shadow culling. On by default, same picture."""
    _ok(_lib.opdk_scene_set_prop_bounds(scene, on))

_take('opdk_scene_set_ray_effect', c_uint64, c_char_p, c_char_p)
def scene_set_ray_effect(scene, effect, options=None):
    """Rays for one part of the light: "occlusion", "shadow", "lampShadow", "reflection" or "bounce". Options: quality, budgetMs and those of the effect. none or false: off. Without compute shaders nothing changes."""
    _ok(_lib.opdk_scene_set_ray_effect(scene, _text(effect), _json(options)))

_take('opdk_scene_set_raytrace_setting', c_uint64, c_char_p, c_char_p)
def scene_set_raytrace_setting(scene, name, value=None):
    """One path tracer setting."""
    _ok(_lib.opdk_scene_set_raytrace_setting(scene, _text(name), _json(value)))

_take('opdk_scene_set_reflection_gpu', c_uint64, c_int32)
def scene_set_reflection_gpu(scene, on):
    """Route Int32,System re-renders through the GPU off-screen pass instead of the CPU rasterizer (much faster; each texId gets its own FBO). Off by default — existing stages keep the proven CPU path; the OWM3d water opts in."""
    _ok(_lib.opdk_scene_set_reflection_gpu(scene, on))

_take('opdk_scene_set_reflection_scale', c_uint64, c_int32)
def scene_set_reflection_scale(scene, shift):
    """Resolution of reflection/portal re-renders relative to the main view: 0=full, 1=half (default, ¼ the work), 2=quarter (1/16). Higher = faster, blockier reflections."""
    _ok(_lib.opdk_scene_set_reflection_scale(scene, shift))

_take('opdk_scene_set_reflection_window', c_uint64, c_double, c_double, c_double, c_double)
def scene_set_reflection_window(scene, left, top, right, bottom):
    """Bound a GPU mirror to a normalized top-left rectangle. Full screen disables it."""
    _ok(_lib.opdk_scene_set_reflection_window(scene, left, top, right, bottom))

_take('opdk_scene_set_render_distance', c_uint64, c_double)
def scene_set_render_distance(scene, d):
    """Cull objects whose bounds lie entirely beyond this distance from the camera (0 = unlimited). Lowers the drawn geometry for big worlds."""
    _ok(_lib.opdk_scene_set_render_distance(scene, d))

_take('opdk_scene_set_render_scale', c_uint64, c_double, c_char_p, c_double)
def scene_set_render_scale(scene, scale, filter=None, sharpness=2):
    """Render the 3D view at scale (0.25 to 1) of its usual pixel size (the size the scene was made with, times the game's render scale) and present it at the same logical size, upscaled: fewer pixels to fill on a weak GPU."""
    _ok(_lib.opdk_scene_set_render_scale(scene, scale, _text(filter), sharpness))

_take('opdk_scene_set_residency_options', c_uint64, c_int32, c_int32, c_int32, c_int32, c_int32)
def scene_set_residency_options(scene, details, share, release, fit, compact):
    """opt in per scene to capture, pose sharing, geometry release, texture sizing and aggressive compaction."""
    _ok(_lib.opdk_scene_set_residency_options(scene, details, share, release, fit, compact))

_take('opdk_scene_set_room_shader', c_uint64, c_int32)
def scene_set_room_shader(scene, on):
    """Specialize dry untagged geometry. Tagged objects use the full program. Off by default."""
    _ok(_lib.opdk_scene_set_room_shader(scene, on))

_take('opdk_scene_set_room_solids', c_uint64, c_int32)
def scene_set_room_solids(scene, on):
    """Use early depth testing for fully opaque room passes. Off by default."""
    _ok(_lib.opdk_scene_set_room_solids(scene, on))

_take('opdk_scene_set_scale', c_uint64, c_float, c_float)
def scene_set_scale(scene, sx, sy):
    _ok(_lib.opdk_scene_set_scale(scene, sx, sy))

_take('opdk_scene_set_screen_reflections', c_uint64, c_char_p)
def scene_set_screen_reflections(scene, options=None):
    """Materials reflect what is in the picture, elsewhere the probes and the environment stay: length and thickness (world units), roughness from which on nothing is reflected, strength, quality. Auto is off below "high". none or false: off."""
    _ok(_lib.opdk_scene_set_screen_reflections(scene, _json(options)))

_take('opdk_scene_set_shadow_area', c_uint64, c_double)
def scene_set_shadow_area(scene, half):
    """Half-extent (world units) of the sun shadow map's box around the focus. Smaller = sharper shadows over a tighter area (e.g. small iso maps want ~18); default 60."""
    _ok(_lib.opdk_scene_set_shadow_area(scene, half))

_take('opdk_scene_set_shadow_cascades', c_uint64, c_char_p)
def scene_set_shadow_cascades(scene, value=None):
    """Sun shadows of the GPU rasterizer in 1 to 4 maps, near ones sharper."""
    _ok(_lib.opdk_scene_set_shadow_cascades(scene, _json(value)))

_take('opdk_scene_set_shadow_filter', c_uint64, c_double, c_double)
def scene_set_shadow_filter(scene, soft, fade):
    """soft: radius in shadow texels (0 = four-tap); fade: fading share of the half extent (0 = hard). Either above 0 uses the EXT world program."""
    _ok(_lib.opdk_scene_set_shadow_filter(scene, soft, fade))

_take('opdk_scene_set_shadow_focus', c_uint64, c_double, c_double, c_double)
def scene_set_shadow_focus(scene, x, y, z):
    """Centre the sun shadow map on this world point (normally the player) each frame, so the limited-coverage depth map always covers the action."""
    _ok(_lib.opdk_scene_set_shadow_focus(scene, x, y, z))

_take('opdk_scene_set_shadows', c_uint64, c_int32)
def scene_set_shadows(scene, on):
    """Enable sun shadow MAPPING on the GPU rasterizer: a depth pass from the sun (terrain + objects + the sun-facing character silhouettes) sampled in a SEPARATE lit-shader VARIANT."""
    _ok(_lib.opdk_scene_set_shadows(scene, on))

_take('opdk_scene_set_sky', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_double)
def scene_set_sky(scene, tr, tg, tb, br, bg, bb, strength):
    """Sky/ambient gradient (linear 0-1 rgb) from horizon-up t** to horizon-down b**, scaled by strength. Lights the path tracer when rays escape; set strength 0 for a black studio."""
    _ok(_lib.opdk_scene_set_sky(scene, tr, tg, tb, br, bg, bb, strength))

_take('opdk_scene_set_sky_colors', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double)
def scene_set_sky_colors(scene, hr, hg, hb, zr, zg, zb):
    """Horizon and zenith colours, 0..1, for surface shaders (uSkyHor, uSkyZen)."""
    _ok(_lib.opdk_scene_set_sky_colors(scene, hr, hg, hb, zr, zg, zb))

_take('opdk_scene_set_sky_shader', c_uint64, c_char_p)
def scene_set_sky_shader(scene, frag_src):
    """Attach a full-screen SKY fragment shader, drawn into the canvas before the 3D pass (same source rules as System: full GLSL ES 3.00 source, or a main() body that uses the prelude's uRes/uTime/uUser[8] — no uTex; the sky has no input image)."""
    _ok(_lib.opdk_scene_set_sky_shader(scene, _text(frag_src)))

_take('opdk_scene_set_sky_shader_options', c_uint64, c_char_p, c_char_p)
def scene_set_sky_shader_options(scene, frag_src, options=None):
    """With options: space = "display" (default) or "linear", what the shader gives; opaque = true when it always writes alpha 1."""
    _ok(_lib.opdk_scene_set_sky_shader_options(scene, _text(frag_src), _json(options)))

_take('opdk_scene_set_sky_uniform', c_uint64, c_int32, c_double, c_double, c_double, c_double)
def scene_set_sky_uniform(scene, slot, x, y, z, w):
    """Set uUser[slot] (slot 0..7) for the sky shader."""
    _ok(_lib.opdk_scene_set_sky_uniform(scene, slot, x, y, z, w))

_take('opdk_scene_set_sprite_filter', c_uint64, c_int32, c_char_p)
def scene_set_sprite_filter(scene, id_, mode):
    """Sprite filter: "nearest" (default), "linear", "mipmap" (keeps cut-out cover), "aniso"."""
    _ok(_lib.opdk_scene_set_sprite_filter(scene, id_, _text(mode)))

_take('opdk_scene_set_sprite_near_fade', c_uint64, c_double)
def scene_set_sprite_near_fade(scene, dist):
    """Sprites nearer than dist dissolve; 0 (default) = off. Above 0 uses the EXT world program."""
    _ok(_lib.opdk_scene_set_sprite_near_fade(scene, dist))

_take('opdk_scene_set_sprite_normal_map', c_uint64, c_int32, c_int32)
def scene_set_sprite_normal_map(scene, id_, normal_id):
    """bind a foliage normal texture to a sprite, negative or unset disables it."""
    _ok(_lib.opdk_scene_set_sprite_normal_map(scene, id_, normal_id))

_take('opdk_scene_set_sprite_rgba', c_uint64, c_int32, c_char_p, c_int32, c_int32)
def scene_set_sprite_rgba(scene, sprite_id, px, w, h):
    """Register a particle sprite from a Lua array of ARGB ints (1-based, length w*h)."""
    _ok(_lib.opdk_scene_set_sprite_rgba(scene, sprite_id, _json(px), w, h))

_take('opdk_scene_set_style_hook', c_uint64, c_char_p, c_char_p, c_char_p, c_int32)
def scene_set_style_hook(scene, target, hook, body, shadow=1):
    """Replace a lighting function body or the globals for one shader target, empty to reset. shadow false: a Bend hook leaves the shadows where they are."""
    _ok(_lib.opdk_scene_set_style_hook(scene, _text(target), _text(hook), _text(body), shadow))

_take('opdk_scene_set_style_texture', c_uint64, c_char_p, c_int32)
def scene_set_style_texture(scene, name, texture):
    """Bind a registered texture to a lighting sampler, negative to detach."""
    _ok(_lib.opdk_scene_set_style_texture(scene, _text(name), texture))

_take('opdk_scene_set_style_uniform', c_uint64, c_char_p, c_double, c_double, c_double, c_double)
def scene_set_style_uniform(scene, name, x, y=float("nan"), z=float("nan"), w=float("nan")):
    """Set a named float or vector shared by the scene's lighting hooks."""
    _ok(_lib.opdk_scene_set_style_uniform(scene, _text(name), x, y, z, w))

_take('opdk_scene_set_sun', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double)
def scene_set_sun(scene, dx, dy, dz, r, g, b):
    """Directional "sun": (dx,dy,dz) is the direction TO the sun (auto-normalised), colour (r,g,b) × brightness. Cheap — one dot product per face, gated by each face's sky exposure. Animate it for a day/night cycle. Set colour to 0 to disable."""
    _ok(_lib.opdk_scene_set_sun(scene, dx, dy, dz, r, g, b))

_take('opdk_scene_set_sun_mode', c_uint64, c_char_p, c_double)
def scene_set_sun_mode(scene, mode, degrees=1):
    """What bakes hold of the sun: "mixed" (bounced light, default), "baked" (all of it) or "live" (nothing). degrees: its size, softness of baked shadows."""
    _ok(_lib.opdk_scene_set_sun_mode(scene, _text(mode), degrees))

_take('opdk_scene_set_surface_bounds', c_uint64, c_int32)
def scene_set_surface_bounds(scene, on):
    """Check world-space quad groups before submitting two-texture surfaces. On by default, same picture."""
    _ok(_lib.opdk_scene_set_surface_bounds(scene, on))

_take('opdk_scene_set_surface_uniform', c_uint64, c_int32, c_double, c_double, c_double, c_double)
def scene_set_surface_uniform(scene, slot, x, y, z, w):
    """Set uUser[slot] (slot 0..3) shared by every custom surface shader."""
    _ok(_lib.opdk_scene_set_surface_uniform(scene, slot, x, y, z, w))

_take('opdk_scene_set_terrain', c_uint64, c_int32, c_char_p)
def scene_set_terrain(scene, id_, values=None):
    """Changes the given values of a terrain, the others stay."""
    _ok(_lib.opdk_scene_set_terrain(scene, id_, _json(values)))

_take('opdk_scene_set_terrain_cells', c_uint64, c_int32)
def scene_set_terrain_cells(scene, on):
    """upload four corners and one normal per terrain cell. off by default."""
    _ok(_lib.opdk_scene_set_terrain_cells(scene, on))

_take('opdk_scene_set_terrain_param', c_uint64, c_char_p, c_double, c_double, c_double, c_double)
def scene_set_terrain_param(scene, name, x, y, z, w):
    """Terrain program setting, shared by all terrain objects; shares 0..1."""
    _ok(_lib.opdk_scene_set_terrain_param(scene, _text(name), x, y, z, w))

_take('opdk_scene_set_texture_arrays', c_uint64, c_int32)
def scene_set_texture_arrays(scene, on):
    """Small opaque textures of one size and filter share an array, for fewer draw calls with merged objects and copies. Off by default."""
    _ok(_lib.opdk_scene_set_texture_arrays(scene, on))

_take('opdk_scene_set_texture_cache', c_uint64, c_char_p)
def scene_set_texture_cache(scene, folder):
    """Use compressed copies of picture files from this folder, relative to the stage. none turns it off."""
    _ok(_lib.opdk_scene_set_texture_cache(scene, _text(folder)))

_take('opdk_scene_set_texture_filter', c_uint64, c_int32, c_char_p)
def scene_set_texture_filter(scene, id_, mode):
    """GPU filter: "nearest" (default), "linear", "mipmap" (after registering), "aniso" (8x), "anisoN". Photo textures (wood/plaster/brick) want mipmap; pixel-art stays nearest."""
    _ok(_lib.opdk_scene_set_texture_filter(scene, id_, _text(mode)))

_take('opdk_scene_set_texture_memory', c_uint64, c_char_p)
def scene_set_texture_memory(scene, mb=None):
    """Limit for the textures of this scene on the card: megabytes (32 to 16384), "auto" by the 3D quality level, none for none."""
    _ok(_lib.opdk_scene_set_texture_memory(scene, _json(mb)))

_take('opdk_scene_set_texture_normal_map', c_uint64, c_int32, c_int32)
def scene_set_texture_normal_map(scene, id_, normal_id):
    """Give texture id a normal map: normalId is another registered texture holding a tangent-space normal map in the DirectX convention (green points down the image, like the texture rows)."""
    _ok(_lib.opdk_scene_set_texture_normal_map(scene, id_, normal_id))

_take('opdk_scene_set_threads', c_uint64, c_int32)
def scene_set_threads(scene, n):
    """Number of CPU threads the rasterizer uses (screen split into this many horizontal row bands), at most the processor count. 1 = single-threaded."""
    _ok(_lib.opdk_scene_set_threads(scene, n))

_take('opdk_scene_set_time', c_uint64, c_double)
def scene_set_time(scene, t):
    """Shader clock in seconds — drives the screen-tex ripple and the custom post pass (uTime). Feed your stage clock once per frame."""
    _ok(_lib.opdk_scene_set_time(scene, t))

_take('opdk_scene_set_tone_map', c_uint64, c_char_p)
def scene_set_tone_map(scene, curve):
    """Set the tone curve and keep the other settings: "none" (default), "neutral", "aces", "agx" or "custom"."""
    _ok(_lib.opdk_scene_set_tone_map(scene, _text(curve)))

_take('opdk_scene_set_tone_map_options', c_uint64, c_char_p)
def scene_set_tone_map_options(scene, options=None):
    """Change the settings the table names: curve, source, bloom, bloomAmount, table, tableSize, tableAmount, hdr, alpha."""
    _ok(_lib.opdk_scene_set_tone_map_options(scene, _json(options)))

_take('opdk_scene_set_tone_uniform', c_uint64, c_int32, c_double, c_double, c_double, c_double)
def scene_set_tone_uniform(scene, slot, x, y, z, w):
    """Set uToneUser[slot] (0..3) of a custom curve."""
    _ok(_lib.opdk_scene_set_tone_uniform(scene, slot, x, y, z, w))

_take('opdk_scene_set_transforms', c_uint64, c_char_p, c_char_p, c_int32)
def scene_set_transforms(scene, ids, bytes_):
    """Transforms of many objects: 12 floats each, little-endian, the first three rows of the matrix. ids: list of objects, or the first of objects made one after another."""
    _ok(_lib.opdk_scene_set_transforms(scene, _json(ids), bytes(bytes_), len(bytes_)))

_take('opdk_scene_set_travel_streaming', c_uint64, c_int32, c_int32)
def scene_set_travel_streaming(scene, reuse, local_sprites):
    """opt in to reusable worker buffers and view-limited sprite warming."""
    _ok(_lib.opdk_scene_set_travel_streaming(scene, reuse, local_sprites))

_take('opdk_scene_set_upload_options', c_uint64, c_int32, c_int32, c_int32)
def scene_set_upload_options(scene, defer, reuse, packed_mi_b):
    """opt in to view-based uploads, rgba8 reuse and a shared packed image limit in mib (zero disables)."""
    _ok(_lib.opdk_scene_set_upload_options(scene, defer, reuse, packed_mi_b))

_take('opdk_scene_set_upload_options_bound_packed_images', c_uint64, c_int32, c_int32, c_int32, c_int32)
def scene_set_upload_options_bound_packed_images(scene, defer, reuse, packed_mi_b, bound_packed_images):
    """opt in to trimming existing packed images and packing only reloadable sources."""
    _ok(_lib.opdk_scene_set_upload_options_bound_packed_images(scene, defer, reuse, packed_mi_b, bound_packed_images))

_take('opdk_scene_set_vegetation_style', c_uint64, c_int32, c_int32, c_double, c_double, c_int32)
def scene_set_vegetation_style(scene, gusts, held_flutter, wind_x=0.8, wind_z=0.6, clusters=0):
    """opt into shared xz gusts (sprite lag in seconds), held flutter, and four-card clusters."""
    _ok(_lib.opdk_scene_set_vegetation_style(scene, gusts, held_flutter, wind_x, wind_z, clusters))

_take('opdk_scene_set_volumetric_fog', c_uint64, c_char_p)
def scene_set_volumetric_fog(scene, values=None):
    """Fog lit by the sun and the lamps, in place of SetHeightFog. Keys not named keep their value; none or false: off."""
    _ok(_lib.opdk_scene_set_volumetric_fog(scene, _json(values)))

_take('opdk_scene_set_wetness', c_uint64, c_double)
def scene_set_wetness(scene, w):
    """Global surface wetness 0..1 (rain look): darkens lit diffuse and adds a sun specular sheen. 0 = dry (default, costs nothing)."""
    _ok(_lib.opdk_scene_set_wetness(scene, w))

_take('opdk_scene_set_world_timings', c_uint64, c_int32)
def scene_set_world_timings(scene, enabled):
    """Split the world pass into microsecond counters during profiling. Off by default."""
    _ok(_lib.opdk_scene_set_world_timings(scene, enabled))

_take('opdk_scene_set_xray_before_grass', c_uint64, c_int32)
def scene_set_xray_before_grass(scene, enabled):
    """Test silhouettes before grass cards write depth."""
    _ok(_lib.opdk_scene_set_xray_before_grass(scene, enabled))

_take('opdk_scene_share_canvas_as', c_uint64, c_char_p)
def scene_share_canvas_as(scene, key):
    """Copy this scene's CURRENT CPU-rendered colour buffer into an independent, standalone texture registered in the global shared-texture store under key, so another stage can draw it later (e.g."""
    _ok(_lib.opdk_scene_share_canvas_as(scene, _text(key)))

_take('opdk_scene_sky_shader_active', c_uint64)
def scene_sky_shader_active(scene):
    """True when the GPU renderer will draw the attached sky shader this frame — the stage can skip its 2D gradient fill then."""
    return _ok(_lib.opdk_scene_sky_shader_active(scene)) != 0

_take('opdk_scene_stream_outdoor_images', c_uint64)
def scene_stream_outdoor_images(scene):
    """Resume outdoor layers under a loading cover, streaming visible files before TravelImagesReady."""
    _ok(_lib.opdk_scene_stream_outdoor_images(scene))

_take('opdk_scene_terrain_height', c_uint64, c_int32, c_double, c_double, POINTER(c_double))
def scene_terrain_height(scene, id_, x, z):
    """Height of a terrain at a place of the world, none beside it."""
    o0 = c_double()
    return (o0.value) if _ok(_lib.opdk_scene_terrain_height(scene, id_, x, z, byref(o0))) else None

_take('opdk_scene_travel_images_ready', c_uint64)
def scene_travel_images_ready(scene):
    """pending image work at a covered transition."""
    return _ok(_lib.opdk_scene_travel_images_ready(scene)) != 0

_take('opdk_scene_trim_memory', c_uint64, c_double, POINTER(c_double))
def scene_trim_memory(scene, min_slack_mb):
    """Shrinks emptied arrays, then collects above minSlackMb of slack. MB freed; call under a cover."""
    o0 = c_double()
    _ok(_lib.opdk_scene_trim_memory(scene, min_slack_mb, byref(o0)))
    return o0.value

_take('opdk_scene_trim_memory_compacting', c_uint64, POINTER(c_double))
def scene_trim_memory_compacting(scene):
    """Compacting TrimMemory, no threshold: seconds on a paged-out heap, map unload only. MB freed."""
    o0 = c_double()
    _ok(_lib.opdk_scene_trim_memory_compacting(scene, byref(o0)))
    return o0.value

_take('opdk_scene_unregister_sprite', c_uint64, c_int32)
def scene_unregister_sprite(scene, id_):
    """Forget a registered particle/billboard sprite (CPU pixels + GPU upload)."""
    _ok(_lib.opdk_scene_unregister_sprite(scene, id_))

_take('opdk_scene_unregister_texture', c_uint64, c_int32)
def scene_unregister_texture(scene, id_):
    """Forget a registered texture: frees the CPU pixel copy, its filter and normal map, the GPU upload and any reflection RTT target bound to this id. Sampling it afterwards draws nothing until it is re-registered."""
    _ok(_lib.opdk_scene_unregister_texture(scene, id_))

_take('opdk_scene_update_emitters', c_uint64, c_double)
def scene_update_emitters(scene, dt):
    """Moves every emitter on by dt seconds."""
    _ok(_lib.opdk_scene_update_emitters(scene, dt))

_take('opdk_scene_upload', c_uint64)
def scene_upload(scene):
    _ok(_lib.opdk_scene_upload(scene))

_take('opdk_scene_warm', c_uint64, POINTER(c_int32))
def scene_warm(scene):
    """Start building the scene's shaders; returns the number still pending. Call until 0."""
    o0 = c_int32()
    _ok(_lib.opdk_scene_warm(scene, byref(o0)))
    return o0.value

_take('opdk_scene_warm_items', c_uint64, c_char_p, POINTER(c_int32))
def scene_warm_items(scene, items=None):
    """Load a list ahead: {model = path, options = {}}, {texture = id}, {mesh = mesh}, {object = id} or {bake = bake} each. Returns the number of open items. Call WarmProgress every frame until it returns 1."""
    o0 = c_int32()
    _ok(_lib.opdk_scene_warm_items(scene, _json(items), byref(o0)))
    return o0.value

_take('opdk_scene_warm_progress', c_uint64, POINTER(c_double))
def scene_warm_progress(scene):
    """Done share of the last Warm, 0..1. Also moves the work on: call every frame."""
    o0 = c_double()
    _ok(_lib.opdk_scene_warm_progress(scene, byref(o0)))
    return o0.value

_take('opdk_scene_warm_room_programs', c_uint64, c_int32, c_char_p, c_char_p, c_char_p)
def scene_warm_room_programs(scene, world, window, shaft, marker):
    """Compile the requested room and surface programs during a loading cover."""
    _ok(_lib.opdk_scene_warm_room_programs(scene, world, _text(window), _text(shaft), _text(marker)))

_take('opdk_scene_warm_scene_sprites', c_uint64)
def scene_warm_scene_sprites(scene):
    """prepare filtered sprite levels under cover before packing cold pixels."""
    _ok(_lib.opdk_scene_warm_scene_sprites(scene))

_take('opdk_scene_warm_surface', c_uint64, c_int32)
def scene_warm_surface(scene, id_):
    """Compile a surface shader during loading before its first visible draw."""
    _ok(_lib.opdk_scene_warm_surface(scene, id_))

_take('opdk_scene_world_to_screen', c_uint64, c_double, c_double, c_double, POINTER(c_double))
def scene_world_to_screen(scene, wx, wy, wz):
    """Project a world point to scene-buffer pixel coords. Returns (x, y, depth); depth is camera-space z — <= 0 means behind the camera / off-screen (ignore x,y then). Lets Lua place 2D overlays (HP bars, markers, a sun sprite) over the 3D view."""
    o0 = (c_double * 3)()
    _ok(_lib.opdk_scene_world_to_screen(scene, wx, wy, wz, o0))
    return tuple(o0)

_take('opdk_set_background', c_uint64, c_uint32)
def set_background(engine, colour):
    """Colour of the empty screen, 0xRRGGBBAA."""
    _ok(_lib.opdk_set_background(engine, colour))

_take('opdk_set_clipboard', c_uint64, c_char_p)
def set_clipboard(engine, text):
    _ok(_lib.opdk_set_clipboard(engine, _text(text)))

_take('opdk_set_frame_limit', c_uint64, c_int32)
def set_frame_limit(engine, limit):
    """Most frames per second without vsync, 0: no limit."""
    _ok(_lib.opdk_set_frame_limit(engine, limit))

_take('opdk_set_language', c_uint64, c_char_p)
def set_language(engine, id_):
    """Changes the language and keeps it in the settings. 0 when there is no such language or it is in use already."""
    return _ok(_lib.opdk_set_language(engine, _text(id_))) != 0

_take('opdk_set_quality', c_uint64, c_char_p)
def set_quality(engine, quality):
    """3D quality: "auto" (by the graphics card), "low", "medium", "high" or "ultra". Scenes made before keep some parts of the old one."""
    _ok(_lib.opdk_set_quality(engine, _text(quality)))

_take('opdk_set_setting_number', c_uint64, c_char_p, c_double)
def set_setting_number(engine, key, value):
    """Settings are written at the end of the program or by opdk_settings_save."""
    _ok(_lib.opdk_set_setting_number(engine, _text(key), value))

_take('opdk_set_setting_text', c_uint64, c_char_p, c_char_p)
def set_setting_text(engine, key, value):
    _ok(_lib.opdk_set_setting_text(engine, _text(key), _text(value)))

_take('opdk_set_speed', c_uint64, c_float)
def set_speed(engine, speed):
    """Game time runs at this speed: 1 normal, 0 stopped."""
    _ok(_lib.opdk_set_speed(engine, speed))

_take('opdk_set_title', c_uint64, c_char_p)
def set_title(engine, title):
    _ok(_lib.opdk_set_title(engine, _text(title)))

_take('opdk_set_volume', c_uint64, c_char_p, c_double)
def set_volume(engine, group, volume):
    """Volume of a group from 0 to 1; "master" for all."""
    _ok(_lib.opdk_set_volume(engine, _text(group), volume))

_take('opdk_set_vsync', c_uint64, c_int32)
def set_vsync(engine, on):
    _ok(_lib.opdk_set_vsync(engine, on))

_take('opdk_set_window', c_uint64, c_int32)
def set_window(engine, kind):
    """0 window, 1 fullscreen, 2 borderless."""
    _ok(_lib.opdk_set_window(engine, kind))

_take('opdk_setting_number', c_uint64, c_char_p, c_double, POINTER(c_double))
def setting_number(engine, key, otherwise):
    """A number of the settings, or the given one."""
    o0 = c_double()
    _ok(_lib.opdk_setting_number(engine, _text(key), otherwise, byref(o0)))
    return o0.value

_take('opdk_setting_text', c_uint64, c_char_p, c_char_p, c_char_p, c_int32)
def setting_text(engine, key, otherwise):
    return _read(lambda *to: _lib.opdk_setting_text(engine, _text(key), _text(otherwise), *to))

_take('opdk_settings_save', c_uint64)
def settings_save(engine):
    _ok(_lib.opdk_settings_save(engine))

_take('opdk_shape_get_disposed', c_uint64)
def shape_get_disposed(shape):
    return _ok(_lib.opdk_shape_get_disposed(shape)) != 0

_take('opdk_shape_get_error', c_uint64, c_char_p, c_int32)
def shape_get_error(shape):
    """What the shader compiler said, "" = nothing yet or no error."""
    return _read(lambda *to: _lib.opdk_shape_get_error(shape, *to))

_take('opdk_slider_get_maximum', c_uint64, POINTER(c_double))
def slider_get_maximum(slider):
    o0 = c_double()
    _ok(_lib.opdk_slider_get_maximum(slider, byref(o0)))
    return o0.value

_take('opdk_slider_get_minimum', c_uint64, POINTER(c_double))
def slider_get_minimum(slider):
    o0 = c_double()
    _ok(_lib.opdk_slider_get_minimum(slider, byref(o0)))
    return o0.value

_take('opdk_slider_get_step', c_uint64, POINTER(c_double))
def slider_get_step(slider):
    """0: any value; the keys then move a twentieth of the way."""
    o0 = c_double()
    _ok(_lib.opdk_slider_get_step(slider, byref(o0)))
    return o0.value

_take('opdk_slider_get_unit', c_uint64, c_char_p, c_int32)
def slider_get_unit(slider):
    """Written behind the number, such as " %"."""
    return _read(lambda *to: _lib.opdk_slider_get_unit(slider, *to))

_take('opdk_slider_get_value', c_uint64, POINTER(c_double))
def slider_get_value(slider):
    o0 = c_double()
    _ok(_lib.opdk_slider_get_value(slider, byref(o0)))
    return o0.value

_take('opdk_slider_set_maximum', c_uint64, c_double)
def slider_set_maximum(slider, value):
    _ok(_lib.opdk_slider_set_maximum(slider, value))

_take('opdk_slider_set_minimum', c_uint64, c_double)
def slider_set_minimum(slider, value):
    _ok(_lib.opdk_slider_set_minimum(slider, value))

_take('opdk_slider_set_step', c_uint64, c_double)
def slider_set_step(slider, value):
    """0: any value; the keys then move a twentieth of the way."""
    _ok(_lib.opdk_slider_set_step(slider, value))

_take('opdk_slider_set_unit', c_uint64, c_char_p)
def slider_set_unit(slider, value):
    """Written behind the number, such as " %"."""
    _ok(_lib.opdk_slider_set_unit(slider, _text(value)))

_take('opdk_slider_set_value', c_uint64, c_double)
def slider_set_value(slider, value):
    _ok(_lib.opdk_slider_set_value(slider, value))

_take('opdk_sound_get_duration_ms', c_uint64, POINTER(c_double))
def sound_get_duration_ms(sound):
    o0 = c_double()
    _ok(_lib.opdk_sound_get_duration_ms(sound, byref(o0)))
    return o0.value

_take('opdk_sound_get_is_playing', c_uint64)
def sound_get_is_playing(sound):
    return _ok(_lib.opdk_sound_get_is_playing(sound)) != 0

_take('opdk_sound_get_loaded', c_uint64)
def sound_get_loaded(sound):
    return _ok(_lib.opdk_sound_get_loaded(sound)) != 0

_take('opdk_sound_get_loop', c_uint64)
def sound_get_loop(sound):
    return _ok(_lib.opdk_sound_get_loop(sound)) != 0

_take('opdk_sound_get_pan', c_uint64, POINTER(c_float))
def sound_get_pan(sound):
    o0 = c_float()
    _ok(_lib.opdk_sound_get_pan(sound, byref(o0)))
    return o0.value

_take('opdk_sound_get_path', c_uint64, c_char_p, c_int32)
def sound_get_path(sound):
    return _read(lambda *to: _lib.opdk_sound_get_path(sound, *to))

_take('opdk_sound_get_speed', c_uint64, POINTER(c_double))
def sound_get_speed(sound):
    o0 = c_double()
    _ok(_lib.opdk_sound_get_speed(sound, byref(o0)))
    return o0.value

_take('opdk_sound_get_timestamp_ms', c_uint64, POINTER(c_double))
def sound_get_timestamp_ms(sound):
    """Returns the current playback position in milliseconds."""
    o0 = c_double()
    _ok(_lib.opdk_sound_get_timestamp_ms(sound, byref(o0)))
    return o0.value

_take('opdk_sound_get_volume_percent', c_uint64, POINTER(c_double))
def sound_get_volume_percent(sound):
    o0 = c_double()
    _ok(_lib.opdk_sound_get_volume_percent(sound, byref(o0)))
    return o0.value

_take('opdk_sound_is_finished', c_uint64)
def sound_is_finished(sound):
    return _ok(_lib.opdk_sound_is_finished(sound)) != 0

_take('opdk_sound_load', c_uint64, c_char_p, c_char_p, POINTER(c_uint64))
def sound_load(engine, file, group):
    """Loads a sound of the asset folder into a volume group such as "sound" or "music"."""
    o0 = c_uint64()
    _ok(_lib.opdk_sound_load(engine, _text(file), _text(group), byref(o0)))
    return o0.value

_take('opdk_sound_pause', c_uint64)
def sound_pause(sound):
    _ok(_lib.opdk_sound_pause(sound))

_take('opdk_sound_play', c_uint64)
def sound_play(sound):
    _ok(_lib.opdk_sound_play(sound))

_take('opdk_sound_reset', c_uint64)
def sound_reset(sound):
    _ok(_lib.opdk_sound_reset(sound))

_take('opdk_sound_resume', c_uint64)
def sound_resume(sound):
    _ok(_lib.opdk_sound_resume(sound))

_take('opdk_sound_set_loop', c_uint64, c_int32)
def sound_set_loop(sound, loop):
    _ok(_lib.opdk_sound_set_loop(sound, loop))

_take('opdk_sound_set_pan', c_uint64, c_float)
def sound_set_pan(sound, panning):
    _ok(_lib.opdk_sound_set_pan(sound, panning))

_take('opdk_sound_set_speed', c_uint64, c_double)
def sound_set_speed(sound, speed):
    """Sets the playback speed multiplier (1.0 = normal)."""
    _ok(_lib.opdk_sound_set_speed(sound, speed))

_take('opdk_sound_set_timestamp', c_uint64, c_double)
def sound_set_timestamp(sound, ms):
    _ok(_lib.opdk_sound_set_timestamp(sound, ms))

_take('opdk_sound_set_timestamp_ms', c_uint64, c_double)
def sound_set_timestamp_ms(sound, ms):
    _ok(_lib.opdk_sound_set_timestamp_ms(sound, ms))

_take('opdk_sound_set_volume', c_uint64, c_double)
def sound_set_volume(sound, vol):
    _ok(_lib.opdk_sound_set_volume(sound, vol))

_take('opdk_sound_set_volume_percent', c_uint64, c_double)
def sound_set_volume_percent(sound, vol):
    _ok(_lib.opdk_sound_set_volume_percent(sound, vol))

_take('opdk_sound_start', c_uint64)
def sound_start(sound):
    _ok(_lib.opdk_sound_start(sound))

_take('opdk_sound_stop', c_uint64)
def sound_stop(sound):
    _ok(_lib.opdk_sound_stop(sound))

_take('opdk_sphere_collider_get_r', c_uint64, POINTER(c_double))
def sphere_collider_get_r(sphere_collider):
    o0 = c_double()
    _ok(_lib.opdk_sphere_collider_get_r(sphere_collider, byref(o0)))
    return o0.value

_take('opdk_sphere_collider_set_r', c_uint64, c_double)
def sphere_collider_set_r(sphere_collider, value):
    _ok(_lib.opdk_sphere_collider_set_r(sphere_collider, value))

_take('opdk_sphere_collider_set_radius', c_uint64, c_double)
def sphere_collider_set_radius(sphere_collider, r):
    _ok(_lib.opdk_sphere_collider_set_radius(sphere_collider, r))

_take('opdk_splatmap_at', c_uint64, c_int32, c_int32, POINTER(c_int32))
def splatmap_at(splatmap, ix, iz):
    o0 = c_int32()
    _ok(_lib.opdk_splatmap_at(splatmap, ix, iz, byref(o0)))
    return o0.value

_take('opdk_splatmap_h', c_uint64, POINTER(c_int32))
def splatmap_h(splatmap):
    o0 = c_int32()
    _ok(_lib.opdk_splatmap_h(splatmap, byref(o0)))
    return o0.value

_take('opdk_splatmap_register_sprite', c_uint64, c_uint64, c_int32)
def splatmap_register_sprite(splatmap, scene, sprite_id):
    """Register the weights as an ARGB SPRITE (linear-filtered) so the GPU terrain shader can blend layers per pixel. R,G,B,A = layer 1..4 weight bytes."""
    _ok(_lib.opdk_splatmap_register_sprite(splatmap, scene, sprite_id))

_take('opdk_splatmap_release', c_uint64)
def splatmap_release(splatmap):
    """Deterministically drop the buffers (map unload). At returns 1 afterwards."""
    _ok(_lib.opdk_splatmap_release(splatmap))

_take('opdk_splatmap_w', c_uint64, POINTER(c_int32))
def splatmap_w(splatmap):
    o0 = c_int32()
    _ok(_lib.opdk_splatmap_w(splatmap, byref(o0)))
    return o0.value

_take('opdk_splatmap_weight', c_uint64, c_int32, c_double, c_double, POINTER(c_double))
def splatmap_weight(splatmap, layer, fx, fz):
    """Bilinear layer weight (0..1, normalized against the texel's channel sum) at fractional texel coords. layer 1..4."""
    o0 = c_double()
    _ok(_lib.opdk_splatmap_weight(splatmap, layer, fx, fz, byref(o0)))
    return o0.value

_take('opdk_target_get_name', c_uint64, c_char_p, c_int32)
def target_get_name(target):
    return _read(lambda *to: _lib.opdk_target_get_name(target, *to))

_take('opdk_target_get_texture', c_uint64, POINTER(c_int32))
def target_get_texture(target):
    """Texture id for objects, surface shaders and SetPassTexture."""
    o0 = c_int32()
    _ok(_lib.opdk_target_get_texture(target, byref(o0)))
    return o0.value

_take('opdk_text', c_uint64, c_char_p, c_char_p, c_int32)
def text(engine, key):
    """The text of a key in the language in use, in English, or the key itself. A text inside another one: "menu.start". The first of a list: "tips.1"."""
    return _read(lambda *to: _lib.opdk_text(engine, _text(key), *to))

_take('opdk_text_count', c_uint64, c_char_p)
def text_count(engine, key):
    """How many texts a list has."""
    return _ok(_lib.opdk_text_count(engine, _text(key)))

_take('opdk_text_exists', c_uint64, c_char_p)
def text_exists(engine, key):
    """1 when a language in use, or English, has this key."""
    return _ok(_lib.opdk_text_exists(engine, _text(key))) != 0

_take('opdk_textbox_get_hint', c_uint64, c_char_p, c_int32)
def textbox_get_hint(textbox):
    """Shown while it is empty."""
    return _read(lambda *to: _lib.opdk_textbox_get_hint(textbox, *to))

_take('opdk_textbox_get_max_length', c_uint64, POINTER(c_int32))
def textbox_get_max_length(textbox):
    """Most letters."""
    o0 = c_int32()
    _ok(_lib.opdk_textbox_get_max_length(textbox, byref(o0)))
    return o0.value

_take('opdk_textbox_get_secret', c_uint64)
def textbox_get_secret(textbox):
    """Shows dots."""
    return _ok(_lib.opdk_textbox_get_secret(textbox)) != 0

_take('opdk_textbox_get_writing', c_uint64)
def textbox_get_writing(textbox):
    """The keyboard writes into it."""
    return _ok(_lib.opdk_textbox_get_writing(textbox)) != 0

_take('opdk_textbox_set_hint', c_uint64, c_char_p)
def textbox_set_hint(textbox, value):
    """Shown while it is empty."""
    _ok(_lib.opdk_textbox_set_hint(textbox, _text(value)))

_take('opdk_textbox_set_max_length', c_uint64, c_int32)
def textbox_set_max_length(textbox, value):
    """Most letters."""
    _ok(_lib.opdk_textbox_set_max_length(textbox, value))

_take('opdk_textbox_set_secret', c_uint64, c_int32)
def textbox_set_secret(textbox, value):
    """Shows dots."""
    _ok(_lib.opdk_textbox_set_secret(textbox, value))

_take('opdk_time', c_uint64, POINTER(c_double))
def time(engine):
    """Game time since the start in seconds."""
    o0 = c_double()
    _ok(_lib.opdk_time(engine, byref(o0)))
    return o0.value

_take('opdk_toggle_get_on', c_uint64)
def toggle_get_on(toggle):
    return _ok(_lib.opdk_toggle_get_on(toggle)) != 0

_take('opdk_toggle_set_on', c_uint64, c_int32)
def toggle_set_on(toggle, value):
    _ok(_lib.opdk_toggle_set_on(toggle, value))

_take('opdk_typed', c_uint64, c_char_p, c_int32)
def typed(engine):
    """Text typed since the last frame."""
    return _read(lambda *to: _lib.opdk_typed(engine, *to))

_take('opdk_ui_create', c_uint64, POINTER(c_uint64))
def ui_create(engine):
    """Buttons, sliders, lists and so on. Call opdk_ui_update and opdk_ui_draw once per frame."""
    o0 = c_uint64()
    _ok(_lib.opdk_ui_create(engine, byref(o0)))
    return o0.value

_take('opdk_ui_draw', c_uint64)
def ui_draw(ui):
    _ok(_lib.opdk_ui_draw(ui))

_take('opdk_ui_get_busy', c_uint64)
def ui_get_busy(ui):
    """A window is open, or the mouse is on a panel with a face or on an element to use: a click is not meant for the game."""
    return _ok(_lib.opdk_ui_get_busy(ui)) != 0

_take('opdk_ui_get_cancelled', c_uint64)
def ui_get_cancelled(ui):
    """true in the frame in which the cancel key was pressed and closed nothing."""
    return _ok(_lib.opdk_ui_get_cancelled(ui)) != 0

_take('opdk_ui_get_enabled', c_uint64)
def ui_get_enabled(ui):
    """false: the UI is only shown."""
    return _ok(_lib.opdk_ui_get_enabled(ui)) != 0

_take('opdk_ui_get_focused', c_uint64, POINTER(c_uint64))
def ui_get_focused(ui):
    """The element the keys go to."""
    o0 = c_uint64()
    _ok(_lib.opdk_ui_get_focused(ui, byref(o0)))
    return o0.value

_take('opdk_ui_get_root', c_uint64, POINTER(c_uint64))
def ui_get_root(ui):
    """The whole screen, without a face. Elements are made in it or in panels inside."""
    o0 = c_uint64()
    _ok(_lib.opdk_ui_get_root(ui, byref(o0)))
    return o0.value

_take('opdk_ui_get_style', c_uint64, c_char_p, c_char_p, c_int32)
def ui_get_style(ui, name):
    return _read(lambda *to: _lib.opdk_ui_get_style(ui, _text(name), *to))

_take('opdk_ui_get_writing', c_uint64)
def ui_get_writing(ui):
    """The player writes a text: the keys of the game should wait."""
    return _ok(_lib.opdk_ui_get_writing(ui)) != 0

_take('opdk_ui_load_style', c_uint64, c_char_p)
def ui_load_style(ui, json):
    """Style values as JSON, see Style."""
    _ok(_lib.opdk_ui_load_style(ui, _text(json)))

_take('opdk_ui_set_enabled', c_uint64, c_int32)
def ui_set_enabled(ui, value):
    """false: the UI is only shown."""
    _ok(_lib.opdk_ui_set_enabled(ui, value))

_take('opdk_ui_set_style', c_uint64, c_char_p, c_char_p)
def ui_set_style(ui, name, value):
    """"accent", "#FF8800" for all elements, "button.radius", "30" for buttons."""
    _ok(_lib.opdk_ui_set_style(ui, _text(name), _text(value)))

_take('opdk_ui_update', c_uint64)
def ui_update(ui):
    """Input and movement. Clicked and Changed of the elements are those of this frame."""
    _ok(_lib.opdk_ui_update(ui))

_take('opdk_ui_window', c_uint64, c_char_p, c_float, c_float, POINTER(c_uint64))
def ui_window(ui, title, width, height=0):
    """A panel in the middle of the screen, shown with its Open. Height 0: as high as its content."""
    o0 = c_uint64()
    _ok(_lib.opdk_ui_window(ui, _text(title), width, height, byref(o0)))
    return o0.value

_take('opdk_vehicle_add_velocity', c_uint64, c_double, c_double, c_double)
def vehicle_add_velocity(vehicle, x, y, z):
    _ok(_lib.opdk_vehicle_add_velocity(vehicle, x, y, z))

_take('opdk_vehicle_add_wheel', c_uint64, c_double, c_double, c_double, c_double, c_int32, c_int32, POINTER(c_uint64))
def vehicle_add_wheel(vehicle, lx, lz, radius, rest, steered, powered):
    o0 = c_uint64()
    _ok(_lib.opdk_vehicle_add_wheel(vehicle, lx, lz, radius, rest, steered, powered, byref(o0)))
    return o0.value

_take('opdk_vehicle_get_all_grounded', c_uint64)
def vehicle_get_all_grounded(vehicle):
    return _ok(_lib.opdk_vehicle_get_all_grounded(vehicle)) != 0

_take('opdk_vehicle_get_body', c_uint64, POINTER(c_uint64))
def vehicle_get_body(vehicle):
    o0 = c_uint64()
    _ok(_lib.opdk_vehicle_get_body(vehicle, byref(o0)))
    return o0.value

_take('opdk_vehicle_get_impulse_x', c_uint64, POINTER(c_double))
def vehicle_get_impulse_x(vehicle):
    o0 = c_double()
    _ok(_lib.opdk_vehicle_get_impulse_x(vehicle, byref(o0)))
    return o0.value

_take('opdk_vehicle_get_impulse_z', c_uint64, POINTER(c_double))
def vehicle_get_impulse_z(vehicle):
    o0 = c_double()
    _ok(_lib.opdk_vehicle_get_impulse_z(vehicle, byref(o0)))
    return o0.value

_take('opdk_vehicle_get_max_tilt', c_uint64, POINTER(c_double))
def vehicle_get_max_tilt(vehicle):
    o0 = c_double()
    _ok(_lib.opdk_vehicle_get_max_tilt(vehicle, byref(o0)))
    return o0.value

_take('opdk_vehicle_get_pitch', c_uint64, POINTER(c_double))
def vehicle_get_pitch(vehicle):
    o0 = c_double()
    _ok(_lib.opdk_vehicle_get_pitch(vehicle, byref(o0)))
    return o0.value

_take('opdk_vehicle_get_roll', c_uint64, POINTER(c_double))
def vehicle_get_roll(vehicle):
    o0 = c_double()
    _ok(_lib.opdk_vehicle_get_roll(vehicle, byref(o0)))
    return o0.value

_take('opdk_vehicle_get_tilt_ease', c_uint64, POINTER(c_double))
def vehicle_get_tilt_ease(vehicle):
    o0 = c_double()
    _ok(_lib.opdk_vehicle_get_tilt_ease(vehicle, byref(o0)))
    return o0.value

_take('opdk_vehicle_get_vx', c_uint64, POINTER(c_double))
def vehicle_get_vx(vehicle):
    o0 = c_double()
    _ok(_lib.opdk_vehicle_get_vx(vehicle, byref(o0)))
    return o0.value

_take('opdk_vehicle_get_vy', c_uint64, POINTER(c_double))
def vehicle_get_vy(vehicle):
    o0 = c_double()
    _ok(_lib.opdk_vehicle_get_vy(vehicle, byref(o0)))
    return o0.value

_take('opdk_vehicle_get_vz', c_uint64, POINTER(c_double))
def vehicle_get_vz(vehicle):
    o0 = c_double()
    _ok(_lib.opdk_vehicle_get_vz(vehicle, byref(o0)))
    return o0.value

_take('opdk_vehicle_get_wheel', c_uint64, c_int32, POINTER(c_uint64))
def vehicle_get_wheel(vehicle, i):
    o0 = c_uint64()
    _ok(_lib.opdk_vehicle_get_wheel(vehicle, i, byref(o0)))
    return o0.value

_take('opdk_vehicle_get_x', c_uint64, POINTER(c_double))
def vehicle_get_x(vehicle):
    o0 = c_double()
    _ok(_lib.opdk_vehicle_get_x(vehicle, byref(o0)))
    return o0.value

_take('opdk_vehicle_get_y', c_uint64, POINTER(c_double))
def vehicle_get_y(vehicle):
    o0 = c_double()
    _ok(_lib.opdk_vehicle_get_y(vehicle, byref(o0)))
    return o0.value

_take('opdk_vehicle_get_yaw', c_uint64, POINTER(c_double))
def vehicle_get_yaw(vehicle):
    o0 = c_double()
    _ok(_lib.opdk_vehicle_get_yaw(vehicle, byref(o0)))
    return o0.value

_take('opdk_vehicle_get_z', c_uint64, POINTER(c_double))
def vehicle_get_z(vehicle):
    o0 = c_double()
    _ok(_lib.opdk_vehicle_get_z(vehicle, byref(o0)))
    return o0.value

_take('opdk_vehicle_hit_wall', c_uint64)
def vehicle_hit_wall(vehicle):
    return _ok(_lib.opdk_vehicle_hit_wall(vehicle)) != 0

_take('opdk_vehicle_is_on_floor', c_uint64)
def vehicle_is_on_floor(vehicle):
    return _ok(_lib.opdk_vehicle_is_on_floor(vehicle)) != 0

_take('opdk_vehicle_set_all_grounded', c_uint64, c_int32)
def vehicle_set_all_grounded(vehicle, value):
    _ok(_lib.opdk_vehicle_set_all_grounded(vehicle, value))

_take('opdk_vehicle_set_body', c_uint64, c_uint64)
def vehicle_set_body(vehicle, value):
    _ok(_lib.opdk_vehicle_set_body(vehicle, value))

_take('opdk_vehicle_set_capsule', c_uint64, c_double)
def vehicle_set_capsule(vehicle, half_len):
    _ok(_lib.opdk_vehicle_set_capsule(vehicle, half_len))

_take('opdk_vehicle_set_enabled', c_uint64, c_int32)
def vehicle_set_enabled(vehicle, e):
    _ok(_lib.opdk_vehicle_set_enabled(vehicle, e))

_take('opdk_vehicle_set_forward', c_uint64, c_double, c_double)
def vehicle_set_forward(vehicle, fx, fz):
    _ok(_lib.opdk_vehicle_set_forward(vehicle, fx, fz))

_take('opdk_vehicle_set_gravity_enabled', c_uint64, c_int32)
def vehicle_set_gravity_enabled(vehicle, g):
    _ok(_lib.opdk_vehicle_set_gravity_enabled(vehicle, g))

_take('opdk_vehicle_set_max_tilt', c_uint64, c_double)
def vehicle_set_max_tilt(vehicle, value):
    _ok(_lib.opdk_vehicle_set_max_tilt(vehicle, value))

_take('opdk_vehicle_set_pitch', c_uint64, c_double)
def vehicle_set_pitch(vehicle, value):
    _ok(_lib.opdk_vehicle_set_pitch(vehicle, value))

_take('opdk_vehicle_set_pos', c_uint64, c_double, c_double, c_double)
def vehicle_set_pos(vehicle, x, y, z):
    _ok(_lib.opdk_vehicle_set_pos(vehicle, x, y, z))

_take('opdk_vehicle_set_radius', c_uint64, c_double)
def vehicle_set_radius(vehicle, r):
    _ok(_lib.opdk_vehicle_set_radius(vehicle, r))

_take('opdk_vehicle_set_roll', c_uint64, c_double)
def vehicle_set_roll(vehicle, value):
    _ok(_lib.opdk_vehicle_set_roll(vehicle, value))

_take('opdk_vehicle_set_tilt_ease', c_uint64, c_double)
def vehicle_set_tilt_ease(vehicle, value):
    _ok(_lib.opdk_vehicle_set_tilt_ease(vehicle, value))

_take('opdk_vehicle_set_velocity', c_uint64, c_double, c_double, c_double)
def vehicle_set_velocity(vehicle, x, y, z):
    _ok(_lib.opdk_vehicle_set_velocity(vehicle, x, y, z))

_take('opdk_vehicle_set_yaw', c_uint64, c_double)
def vehicle_set_yaw(vehicle, y):
    _ok(_lib.opdk_vehicle_set_yaw(vehicle, y))

_take('opdk_vehicle_update_wheels', c_uint64, c_double, c_double)
def vehicle_update_wheels(vehicle, dt, speed):
    _ok(_lib.opdk_vehicle_update_wheels(vehicle, dt, speed))

_take('opdk_vehicle_wheel_count', c_uint64, POINTER(c_int32))
def vehicle_wheel_count(vehicle):
    o0 = c_int32()
    _ok(_lib.opdk_vehicle_wheel_count(vehicle, byref(o0)))
    return o0.value

_take('opdk_video_ended', c_uint64)
def video_ended(video):
    """1 when all of it was shown."""
    return _ok(_lib.opdk_video_ended(video)) != 0

_take('opdk_video_open', c_uint64, c_char_p, c_int32, POINTER(c_uint64))
def video_open(engine, file, sound):
    """A video of the asset folder. sound: 1 plays its own sound too. It opens in the background, opdk_video_play starts it. When it can't be played, the other functions give the error."""
    o0 = c_uint64()
    _ok(_lib.opdk_video_open(engine, _text(file), sound, byref(o0)))
    return o0.value

_take('opdk_video_pause', c_uint64)
def video_pause(video):
    _ok(_lib.opdk_video_pause(video))

_take('opdk_video_picture', c_uint64, POINTER(c_uint64))
def video_picture(video):
    """The picture of this moment, for opdk_draw_picture. Call it once per frame; 0 until the video is ready."""
    o0 = c_uint64()
    _ok(_lib.opdk_video_picture(video, byref(o0)))
    return o0.value

_take('opdk_video_play', c_uint64)
def video_play(video):
    """Starts a video, goes on after opdk_video_pause, or starts again after its end."""
    _ok(_lib.opdk_video_play(video))

_take('opdk_video_set', c_uint64, c_double, c_double)
def video_set(video, speed, volume):
    """speed: 1 normal. volume: 0 to 1, for its own sound."""
    _ok(_lib.opdk_video_set(video, speed, volume))

_take('opdk_video_set_time', c_uint64, c_double)
def video_set_time(video, seconds):
    _ok(_lib.opdk_video_set_time(video, seconds))

_take('opdk_video_time', c_uint64, POINTER(c_double), POINTER(c_double))
def video_time(video):
    """Where it is and how long it is, in seconds."""
    o0 = c_double()
    o1 = c_double()
    _ok(_lib.opdk_video_time(video, byref(o0), byref(o1)))
    return o0.value, o1.value

_take('opdk_view', c_uint64, c_float, c_float, c_float, c_float)
def view(engine, x, y, zoom, angle):
    """What is drawn next is seen by a camera with x, y in the middle of the screen, until opdk_clear_view."""
    _ok(_lib.opdk_view(engine, x, y, zoom, angle))

_take('opdk_wheel_get_compression', c_uint64, POINTER(c_double))
def wheel_get_compression(wheel):
    o0 = c_double()
    _ok(_lib.opdk_wheel_get_compression(wheel, byref(o0)))
    return o0.value

_take('opdk_wheel_get_contact_y', c_uint64, POINTER(c_double))
def wheel_get_contact_y(wheel):
    o0 = c_double()
    _ok(_lib.opdk_wheel_get_contact_y(wheel, byref(o0)))
    return o0.value

_take('opdk_wheel_get_grounded', c_uint64)
def wheel_get_grounded(wheel):
    return _ok(_lib.opdk_wheel_get_grounded(wheel)) != 0

_take('opdk_wheel_get_lx', c_uint64, POINTER(c_double))
def wheel_get_lx(wheel):
    o0 = c_double()
    _ok(_lib.opdk_wheel_get_lx(wheel, byref(o0)))
    return o0.value

_take('opdk_wheel_get_lz', c_uint64, POINTER(c_double))
def wheel_get_lz(wheel):
    o0 = c_double()
    _ok(_lib.opdk_wheel_get_lz(wheel, byref(o0)))
    return o0.value

_take('opdk_wheel_get_powered', c_uint64)
def wheel_get_powered(wheel):
    return _ok(_lib.opdk_wheel_get_powered(wheel)) != 0

_take('opdk_wheel_get_radius', c_uint64, POINTER(c_double))
def wheel_get_radius(wheel):
    o0 = c_double()
    _ok(_lib.opdk_wheel_get_radius(wheel, byref(o0)))
    return o0.value

_take('opdk_wheel_get_rest', c_uint64, POINTER(c_double))
def wheel_get_rest(wheel):
    o0 = c_double()
    _ok(_lib.opdk_wheel_get_rest(wheel, byref(o0)))
    return o0.value

_take('opdk_wheel_get_spin', c_uint64, POINTER(c_double))
def wheel_get_spin(wheel):
    o0 = c_double()
    _ok(_lib.opdk_wheel_get_spin(wheel, byref(o0)))
    return o0.value

_take('opdk_wheel_get_steered', c_uint64)
def wheel_get_steered(wheel):
    return _ok(_lib.opdk_wheel_get_steered(wheel)) != 0

_take('opdk_wheel_is_grounded', c_uint64)
def wheel_is_grounded(wheel):
    return _ok(_lib.opdk_wheel_is_grounded(wheel)) != 0

_take('opdk_wheel_set_compression', c_uint64, c_double)
def wheel_set_compression(wheel, value):
    _ok(_lib.opdk_wheel_set_compression(wheel, value))

_take('opdk_wheel_set_contact_y', c_uint64, c_double)
def wheel_set_contact_y(wheel, value):
    _ok(_lib.opdk_wheel_set_contact_y(wheel, value))

_take('opdk_wheel_set_grounded', c_uint64, c_int32)
def wheel_set_grounded(wheel, value):
    _ok(_lib.opdk_wheel_set_grounded(wheel, value))

_take('opdk_wheel_set_lx', c_uint64, c_double)
def wheel_set_lx(wheel, value):
    _ok(_lib.opdk_wheel_set_lx(wheel, value))

_take('opdk_wheel_set_lz', c_uint64, c_double)
def wheel_set_lz(wheel, value):
    _ok(_lib.opdk_wheel_set_lz(wheel, value))

_take('opdk_wheel_set_powered', c_uint64, c_int32)
def wheel_set_powered(wheel, value):
    _ok(_lib.opdk_wheel_set_powered(wheel, value))

_take('opdk_wheel_set_radius', c_uint64, c_double)
def wheel_set_radius(wheel, value):
    _ok(_lib.opdk_wheel_set_radius(wheel, value))

_take('opdk_wheel_set_rest', c_uint64, c_double)
def wheel_set_rest(wheel, value):
    _ok(_lib.opdk_wheel_set_rest(wheel, value))

_take('opdk_wheel_set_spin', c_uint64, c_double)
def wheel_set_spin(wheel, value):
    _ok(_lib.opdk_wheel_set_spin(wheel, value))

_take('opdk_wheel_set_steered', c_uint64, c_int32)
def wheel_set_steered(wheel, value):
    _ok(_lib.opdk_wheel_set_steered(wheel, value))

_take('opdk_world_add_mesh', c_uint64, c_uint64)
def world_add_mesh(world, mc):
    _ok(_lib.opdk_world_add_mesh(world, mc))

_take('opdk_world_add_quad', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double)
def world_add_quad(world, ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz):
    _ok(_lib.opdk_world_add_quad(world, ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz))

_take('opdk_world_add_tri', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double, c_double)
def world_add_tri(world, ax, ay, az, bx, by, bz, cx, cy, cz):
    _ok(_lib.opdk_world_add_tri(world, ax, ay, az, bx, by, bz, cx, cy, cz))

_take('opdk_world_begin_group', c_uint64, c_int32)
def world_begin_group(world, id_):
    _ok(_lib.opdk_world_begin_group(world, id_))

_take('opdk_world_begin_static', c_uint64)
def world_begin_static(world):
    _ok(_lib.opdk_world_begin_static(world))

_take('opdk_world_clear_static', c_uint64)
def world_clear_static(world):
    """Release the static soup NOW (map unload): clears tris + grid AND trims their backing storage, so a 300k-tri terrain's ~30 MB doesn't ride along into the next map (BeginStatic's Clear keeps the capacity)."""
    _ok(_lib.opdk_world_clear_static(world))

_take('opdk_world_end_static', c_uint64)
def world_end_static(world):
    _ok(_lib.opdk_world_end_static(world))

_take('opdk_world_fit_static_triangles', c_uint64)
def world_fit_static_triangles(world):
    """fit the static triangle buffer after a map build, under cover."""
    _ok(_lib.opdk_world_fit_static_triangles(world))

_take('opdk_world_get_floor_max_y', c_uint64, POINTER(c_double))
def world_get_floor_max_y(world):
    o0 = c_double()
    _ok(_lib.opdk_world_get_floor_max_y(world, byref(o0)))
    return o0.value

_take('opdk_world_get_gx', c_uint64, POINTER(c_double))
def world_get_gx(world):
    o0 = c_double()
    _ok(_lib.opdk_world_get_gx(world, byref(o0)))
    return o0.value

_take('opdk_world_get_gy', c_uint64, POINTER(c_double))
def world_get_gy(world):
    o0 = c_double()
    _ok(_lib.opdk_world_get_gy(world, byref(o0)))
    return o0.value

_take('opdk_world_get_gz', c_uint64, POINTER(c_double))
def world_get_gz(world):
    o0 = c_double()
    _ok(_lib.opdk_world_get_gz(world, byref(o0)))
    return o0.value

_take('opdk_world_get_level_gap', c_uint64, POINTER(c_double))
def world_get_level_gap(world):
    o0 = c_double()
    _ok(_lib.opdk_world_get_level_gap(world, byref(o0)))
    return o0.value

_take('opdk_world_get_max_impulse_dv', c_uint64, POINTER(c_double))
def world_get_max_impulse_dv(world):
    o0 = c_double()
    _ok(_lib.opdk_world_get_max_impulse_dv(world, byref(o0)))
    return o0.value

_take('opdk_world_get_restitution', c_uint64, POINTER(c_double))
def world_get_restitution(world):
    o0 = c_double()
    _ok(_lib.opdk_world_get_restitution(world, byref(o0)))
    return o0.value

_take('opdk_world_get_slide_iters', c_uint64, POINTER(c_int32))
def world_get_slide_iters(world):
    o0 = c_int32()
    _ok(_lib.opdk_world_get_slide_iters(world, byref(o0)))
    return o0.value

_take('opdk_world_ground_y_at', c_uint64, c_double, c_double, c_double, c_double, POINTER(c_double))
def world_ground_y_at(world, x, start_y, z, reach):
    o0 = c_double()
    _ok(_lib.opdk_world_ground_y_at(world, x, start_y, z, reach, byref(o0)))
    return o0.value

_take('opdk_world_new_box', c_uint64, c_double, c_double, c_double, c_double, POINTER(c_uint64))
def world_new_box(world, hx, hy, hz, mass):
    o0 = c_uint64()
    _ok(_lib.opdk_world_new_box(world, hx, hy, hz, mass, byref(o0)))
    return o0.value

_take('opdk_world_new_character', c_uint64, c_double, POINTER(c_uint64))
def world_new_character(world, radius):
    o0 = c_uint64()
    _ok(_lib.opdk_world_new_character(world, radius, byref(o0)))
    return o0.value

_take('opdk_world_new_mesh_collider', c_uint64, POINTER(c_uint64))
def world_new_mesh_collider(world):
    o0 = c_uint64()
    _ok(_lib.opdk_world_new_mesh_collider(world, byref(o0)))
    return o0.value

_take('opdk_world_new_rigid', c_uint64, c_double, c_double, POINTER(c_uint64))
def world_new_rigid(world, radius, mass):
    o0 = c_uint64()
    _ok(_lib.opdk_world_new_rigid(world, radius, mass, byref(o0)))
    return o0.value

_take('opdk_world_new_vehicle', c_uint64, c_double, c_double, POINTER(c_uint64))
def world_new_vehicle(world, radius, mass):
    o0 = c_uint64()
    _ok(_lib.opdk_world_new_vehicle(world, radius, mass, byref(o0)))
    return o0.value

_take('opdk_world_pack_terrain', c_uint64, c_int32, c_int32, c_double)
def world_pack_terrain(world, columns, rows, spacing):
    """pack a leading regular height grid after static indexing, preserving existing triangle ids."""
    return _ok(_lib.opdk_world_pack_terrain(world, columns, rows, spacing)) != 0

_take('opdk_world_raycast', c_uint64, c_double, c_double, c_double, c_double, c_double, c_double, c_double, POINTER(c_double), POINTER(c_double), POINTER(c_double), POINTER(c_double))
def world_raycast(world, ox, oy, oz, dx, dy, dz, max_dist):
    o0 = c_double()
    o1 = c_double()
    o2 = c_double()
    o3 = c_double()
    return (o0.value, o1.value, o2.value, o3.value) if _ok(_lib.opdk_world_raycast(world, ox, oy, oz, dx, dy, dz, max_dist, byref(o0), byref(o1), byref(o2), byref(o3))) else None

_take('opdk_world_remove_body', c_uint64, c_uint64)
def world_remove_body(world, b):
    _ok(_lib.opdk_world_remove_body(world, b))

_take('opdk_world_set_contact_tiles', c_uint64, c_int32)
def world_set_contact_tiles(world, on):
    """cache nearby static faces for smooth characters and vertical rays, off by default."""
    _ok(_lib.opdk_world_set_contact_tiles(world, on))

_take('opdk_world_set_floor_max_angle_y', c_uint64, c_double)
def world_set_floor_max_angle_y(world, y):
    _ok(_lib.opdk_world_set_floor_max_angle_y(world, y))

_take('opdk_world_set_floor_max_y', c_uint64, c_double)
def world_set_floor_max_y(world, value):
    _ok(_lib.opdk_world_set_floor_max_y(world, value))

_take('opdk_world_set_gravity', c_uint64, c_double, c_double, c_double)
def world_set_gravity(world, x, y, z):
    _ok(_lib.opdk_world_set_gravity(world, x, y, z))

_take('opdk_world_set_group_enabled', c_uint64, c_int32, c_int32)
def world_set_group_enabled(world, id_, on):
    _ok(_lib.opdk_world_set_group_enabled(world, id_, on))

_take('opdk_world_set_gx', c_uint64, c_double)
def world_set_gx(world, value):
    _ok(_lib.opdk_world_set_gx(world, value))

_take('opdk_world_set_gy', c_uint64, c_double)
def world_set_gy(world, value):
    _ok(_lib.opdk_world_set_gy(world, value))

_take('opdk_world_set_gz', c_uint64, c_double)
def world_set_gz(world, value):
    _ok(_lib.opdk_world_set_gz(world, value))

_take('opdk_world_set_level_gap', c_uint64, c_double)
def world_set_level_gap(world, value):
    _ok(_lib.opdk_world_set_level_gap(world, value))

_take('opdk_world_set_max_impulse_dv', c_uint64, c_double)
def world_set_max_impulse_dv(world, value):
    _ok(_lib.opdk_world_set_max_impulse_dv(world, value))

_take('opdk_world_set_restitution', c_uint64, c_double)
def world_set_restitution(world, value):
    _ok(_lib.opdk_world_set_restitution(world, value))

_take('opdk_world_set_slide_iters', c_uint64, c_int32)
def world_set_slide_iters(world, value):
    _ok(_lib.opdk_world_set_slide_iters(world, value))

_take('opdk_world_static_tri_capacity', c_uint64, POINTER(c_int32))
def world_static_tri_capacity(world):
    """Backing-array capacity of the tri soup — lets the leak test assert ClearStatic's TrimExcess deterministically (process-wide GC.GetTotalMemory is flaky under parallel tests)."""
    o0 = c_int32()
    _ok(_lib.opdk_world_static_tri_capacity(world, byref(o0)))
    return o0.value

_take('opdk_world_static_tri_count', c_uint64, POINTER(c_int32))
def world_static_tri_count(world):
    o0 = c_int32()
    _ok(_lib.opdk_world_static_tri_count(world, byref(o0)))
    return o0.value

_take('opdk_world_step', c_uint64, c_double)
def world_step(world, dt):
    _ok(_lib.opdk_world_step(world, dt))
