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

--CDEF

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
local parents = {} --PARENTS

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

