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

