-- runs through the real script host, behaviour.txt holds the expected lines
local out = {}
local function text(v)
	local t = math.type(v)
	if t == "integer" then return "i" .. v end
	if t == "float" then return string.format("f%.9g", v) end
	if type(v) == "string" then return string.format("%q", v) end
	if type(v) == "userdata" or type(v) == "table" or type(v) == "function" then return type(v) end
	return tostring(v)
end
local function say(name, ...)
	local n, parts = select("#", ...), {}
	for i = 1, n do parts[i] = text((select(i, ...))) end
	out[#out + 1] = name .. " = " .. table.concat(parts, ", ")
end
-- the values, or the kind of error. some wrong arguments end the whole call, past pcall:
-- the test then runs the script again without that line
local past, mark = {}, nil
local function try(name, f)
	if past[name] then say(name .. " ERROR past pcall") return end
	mark(name)
	local r = table.pack(pcall(f))
	if r[1] then say(name, table.unpack(r, 2, r.n)) else say(name .. " ERROR", type(r[2])) end
end

local function all(probe, dir)
	-- numbers
	for _, v in ipairs({ 2.6, -2.6, 2.5, 7, 1e12, 0.1 }) do
		try("int " .. v, function() return probe:Int(v) end)
		try("long " .. v, function() return probe:Long(v) end)
		try("float " .. v, function() return probe:Float(v) end)
		try("double " .. v, function() return probe:Double(v) end)
		try("byte " .. v, function() return probe:Byte(v) end)
	end
	try("int nil", function() return probe:Int(nil) end)
	try("int text", function() return probe:Int("12") end)
	try("int word", function() return probe:Int("abc") end)
	try("double text", function() return probe:Double("1.5") end)
	try("double nil", function() return probe:Double(nil) end)
	try("bool", function() return probe:Bool(true), probe:Bool(false) end)
	try("bool nil", function() return probe:Bool(nil) end)
	try("bool number", function() return probe:Bool(1) end)
	try("text", function() return probe:Text("ドン") end)
	try("text nil", function() return probe:Text(nil) end)
	try("text number", function() return probe:Text(5) end)
	try("text bool", function() return probe:Text(true) end)
	try("huge", function() return probe:Double(math.huge), probe:Double(-math.huge) end)
	try("nan", function() local n = probe:Double(0 / 0) return n ~= n end)
	-- argument counts
	try("too few", function() return probe:Two(1) end)
	try("too many", function() return probe:Two(1, 2, 3) end)
	try("default used", function() return probe:Default(1) end)
	try("default given", function() return probe:Default(1, 5) end)
	try("default nil", function() return probe:Default(1, nil) end)
	try("params none", function() return probe:Many("a") end)
	try("params three", function() return probe:Many("a", 1, "b", true) end)
	-- overloads
	try("over none", function() return probe:Over() end)
	try("over number", function() return probe:Over(3) end)
	try("over text", function() return probe:Over("x") end)
	try("over table", function() return probe:Over({ 1, 2 }) end)
	try("over two", function() return probe:Over("x", 2) end)
	try("over again", function() return probe:Over(3), probe:Over("x"), probe:Over(4) end)
	-- several values
	try("tuple", function() return probe:Tuple() end)
	try("out", function() return probe:Outs(3) end)
	try("void", function() return probe:Nothing() end)
	try("null", function() return probe:Null() end)
	-- lists, fields, properties
	local a = probe:Array()
	try("array", function() return a.Length, a[0], a[2] end)
	try("array end", function() return a[3] end)
	try("array #", function() return #a end)
	local l = probe:List()
	try("list", function() return l.Count, l[0], l[1] end)
	try("list end", function() return l[2] end)
	local d = probe:Dict()
	try("dict", function() return d.one, d["two"], d.Count end)
	try("dict missing", function() return d.three end)
	try("dict ints", function() return probe:Rows()[1] end)
	try("field", function() probe.Field = 4.7 return probe.Field end)
	try("property", function() probe.Prop = "p" return probe.Prop end)
	try("read only", function() probe.Fixed = 3 end)
	try("missing", function() return probe.NoSuch end)
	try("missing call", function() return probe:NoSuch() end)
	try("missing write", function() probe.NoSuch = 1 end)
	try("enum", function() return probe.Kind end)
	try("same object", function() return probe:Me() == probe, probe:Me() == probe:Me() end)
	try("hidden", function() return probe.GetType end)
	-- errors
	try("throws", function() return probe:Throw() end)
	try("lua error", function() error("mine") end)
	try("lua error table", function() error({}) end)
	-- tables and functions given to C#
	try("table", function() return probe:Table({ 5, 6, x = 7 }) end)
	try("function", function() return probe:Call(function(x) return x * 2 end, 4) end)
	try("function text", function() return probe:Call(function() return "a", "b" end, 4) end)

	-- what this script has
	local names = {}
	for k, v in pairs(_G) do names[#names + 1] = k .. ":" .. type(v) end
	table.sort(names)
	for _, n in ipairs(names) do out[#out + 1] = "global " .. n end
	for _, lib in ipairs({ "os", "package", "string", "table", "math", "coroutine", "utf8" }) do
		local list = {}
		for k in pairs(_G[lib]) do list[#list + 1] = tostring(k) end
		table.sort(list)
		out[#out + 1] = "library " .. lib .. " " .. table.concat(list, " ")
	end

	-- canvas, no upload
	local c = CANVAS:CreateCanvas(16, 8)
	try("canvas", function() return c.Width, c.Height, c.Loaded end)
	try("canvas fill", function() return c:FillRect(1, 1, 4.9, 2, 255, 128, 0, 255) end)
	try("canvas options", function() return c:FillRoundRect(0, 0, 8, 8, 2, 1, 2, 3, 255, { softness = 1 }) end)
	try("canvas ellipse", function() return c:FillEllipse(0, 0, 8, 8, 1, 2, 3, 255, nil) end)
	try("canvas polygon", function() return c:FillPolygon({ 0, 0, 8, 0, 8, 8 }, 1, 2, 3, 255) end)
	try("canvas polygon options", function() return c:FillPolygon({ 0, 0, 8, 0, 8, 8 }, 1, 2, 3, 255, {}) end)
	try("canvas polygon bad", function() return c:FillPolygon({ "a", 0, 8 }, 1, 2, 3, 255) end)
	try("canvas few", function() return c:FillRect(1, 1) end)
	try("canvas text", function() return c:FillRect("a", 1, 1, 1, 1, 1, 1, 1) end)

	-- input without devices
	try("surface", function() return INPUT:GetSurfaceWidth(), INPUT:GetSurfaceHeight() end)
	try("mouse", function() return INPUT:GetMouseX(), INPUT:GetMouseY() end)
	try("mouse xy", function() return INPUT:GetMouseXY() end)
	try("mouse delta", function() return INPUT:GetMouseDelta() end)
	try("scroll", function() return INPUT:GetScrollDelta() end)
	try("mouse button", function() return INPUT:MousePressed("Left"), INPUT:MousePressing("Left"), INPUT:MouseReleased("Left") end)
	try("mouse no button", function() return INPUT:MousePressed("Nope") end)
	try("key", function() return INPUT:KeyboardPressed("Space"), INPUT:KeyboardPressing("Space") end)
	try("no key", function() return INPUT:KeyboardPressed("Nope") end)
	try("pad", function() return INPUT:Pressed("Decide"), INPUT:Pressing("Decide"), INPUT:Released("Decide") end)
	try("no pad", function() return INPUT:Pressed("Nope") end)
	try("bindings", function() return INPUT:GetBindingCount("Decide") end)
	try("events", function() return INPUT:GetEvents().Length end)

	-- math
	local v2, v3 = VECTOR2:CreateVector2(3, 4), VECTOR3:CreateVector3(1, 2, 3)
	try("vector2", function() return v2:Length(), v2:Add(VECTOR2:One()).X, v2:Unpack() end)
	try("vector2 rotate", function() return v2:Rotate(1):Unpack() end)
	try("vector3", function() return v3:Dot(v3), v3:Cross(VECTOR3:One()):Unpack() end)
	try("vector3 text", function() return (tostring(v3):match("^[^:]+")) end)
	try("vector4", function() return VECTOR4:CreateVector4(1, 2, 3, 4):Normalized():Unpack() end)
	try("vector n", function() local v = VECTOR:CreateVector(3) v:Set(2, 5) return v:Size(), v:Get(2), v:Get(9) end)
	try("matrix2", function() return MATRIX2:Create(1, 2, 3, 4):Determinant(), MATRIX2:Rotation(1):Get(1, 2) end)
	try("matrix3", function() return MATRIX3:YawPitchRoll(1, 2, 3):Get(2, 3), MATRIX3:Identity():Determinant() end)
	try("matrix4", function() return MATRIX4:Translation(1, 2, 3):Get(1, 4), MATRIX4:Translation(1, 2, 3):Get(4, 1) end)
	try("matrix n", function() local m = MATRIX:Identity(3) m:Set(1, 2, 7) return m:Transpose():Get(2, 1), m.Rows end)
	try("quaternion", function() return QUATERNION:FromAxisAngle(0, 1, 0, 1):Slerp(QUATERNION:Identity(), 0.25):Unpack() end)
	try("quaternion turn", function() return QUATERNION:FromAxisAngle(0, 1, 0, 1):RotateVec(1, 0, 0) end)
	try("size", function() local s = SIZE:CreateSize(3.9, 4) return s.Width, s.Height end)
	try("color", function() local k = COLOR:CreateColorFromARGB(1, 2, 3, 4) return k.R, k.G, k.B, k.A end)
	try("color hex", function() local k = COLOR:CreateColorFromHex("ff102030") return k.R, k.G, k.B, k.A end)
	try("color default", function() return COLOR:CreateColorFromRGBA(1, 2, 3).A end)
	try("color big", function() return COLOR:CreateColorFromRGBA(300, 2, 3).R end)

	-- colliders, paths, physics
	local ball, box = COLLIDERS:Sphere(0, 0, 0, 1), COLLIDERS:Box(1.5, 0, 0, 1, 1, 1)
	try("collide", function() return ball:CollideWith(box), box:CollideWith(COLLIDERS:Sphere(9, 0, 0, 1)) end)
	try("collide other", function() return ball:CollideWith({}) end)
	try("collider ray", function() return ball:Raycast(-5, 0, 0, 1, 0, 0, 10), ball:Raycast(-5, 3, 0, 1, 0, 0, 10) end)
	try("collider tag", function() local t = { a = 1 } ball:SetTag(t) return ball:GetTag() == t, ball:GetTag().a end)
	try("capsule", function() return COLLIDERS:CapsuleY(0, 0, 0, 1, 0.5):BoundRadius(), COLLIDERS:CapsuleY(0, 0, 0, 1, 0.5):CollideWith(ball) end)
	local g = PATHFIND:NewGraph()
	for i = 0, 3 do g:AddNode(i, 0, 0) end
	try("path", function()
		g:Link(1, 2, 1, 0.5, 0, 0) g:Link(2, 3, 1, 1.5, 0, 0) g:Link(3, 4, 1, 2.5, 0, 0)
		local p = g:FindPath(1, 4, 3, 0, 0)
		return p:Count(), p:X(1), p:X(p:Count())
	end)
	try("path none", function() g:AddNode(9, 9, 9) return g:FindPath(1, 5, 9, 9, 9), g:NearestNode(8, 8, 8), g:NodeCount() end)
	local w = PHYSICS:NewWorld()
	w:SetGravity(0, -10, 0)
	w:BeginStatic()
	w:AddQuad(-20, 0, -20, -20, 0, 20, 20, 0, 20, 20, 0, -20)
	w:EndStatic()
	local b, r = w:NewCharacter(0.5), w:NewRigid(0.5, 2)
	b:SetGravityEnabled(true) b:SetPos(0, 3, 0) b:SetVelocity(1, 0, 0)
	r:SetPos(2, 4, 0)
	for _ = 1, 90 do w:Step(1 / 60) end
	try("physics", function() return b:GetPos() end)
	try("physics rigid", function() return r:GetPos() end)
	try("physics speed", function() return b:GetVelocity() end)
	try("physics ray", function() return w:Raycast(0, 5, 0, 0, -1, 0, 20) end)
	try("physics ground", function() return w:GroundYAt(0, 5, 0, 20), b:IsOnFloor(), w:StaticTriCount() end)

	-- counter
	local counter = COUNTER:CreateCounter(0, 10, 0.5, function() end)
	try("counter", function() return counter.Value, counter:GetLoop() end)
	try("counter listen", function() counter:Listen(function() end) counter:SetLoop(true) return counter:GetLoop(), counter:GetBounce() end)

	-- files and data
	try("storage", function() return STORAGE:WriteText("a.txt", "one"), STORAGE:ReadText("a.txt"), STORAGE:FileExists("a.txt") end)
	try("storage none", function() return STORAGE:ReadText("none.txt"), STORAGE:FileExists("none.txt"), STORAGE:DirectoryExists(".") end)
	try("storage outside", function() return STORAGE:WriteText("../out_of_module.txt", "x") end)
	try("storage files", function() local f = STORAGE:GetFiles(".", "txt") return f.Length end)
	STORAGE:WriteText("t.json", '{"a":1,"b":[1,2.5,"x",null,true],"c":{"d":"e"}}')
	try("json", function() local j = JSONLOADER:JsonParseFile("t.json") return j.a, j.b.Count, j.b[1], j.c.d, JSONLOADER:JsonCount(j) end)
	try("json any", function() local j = JSONLOADER:JsonParseStringAny("[1,2,3]") return j.Count, j[0], JSONLOADER:JsonGet(j, 1), JSONLOADER:JsonGet(j, 9) end)
	try("json bad", function() return JSONLOADER:JsonParseString("{") end)
	try("json node", function() local n = JSONLOADER:LoadJson("t.json") return JSONLOADER:ExtractNumber(n["a"]), JSONLOADER:ExtractText(n["c"]["d"]) end)
	STORAGE:WriteText("t.ini", "[x]\na=1\nb=2.5\nc=1,2,3\nd=true\n")
	try("ini", function() local i = INILOADER:LoadIni("t.ini") return i:GetInt("a", 9), i:GetDouble("b", 9), i:GetIntArray("c").Length, i:GetString("no", "none"), i:GetBool("d", false) end)
	try("database", function() local db = DATABASE:OpenLocalDatabase("store") db:Write("k", "v") return db:Read("k"), db:Read("none") end)
	try("sql", function()
		local db = SQL:OpenSQLDatabase("t.db3")
		db:Query("CREATE TABLE t (n INTEGER, s TEXT); INSERT INTO t VALUES (3, 'x'), (4, NULL);")
		local rows = db:Query("SELECT n, s FROM t ORDER BY n;")
		return rows.Count, rows[1].n, rows[1].s, rows[2].s
	end)
	try("shared", function() SHARED:SetSharedString("behaviour", "s") return SHARED:GetSharedString("behaviour"), SHARED:GetSharedString("none") end)
	try("language", function() return LANG:GetLanguageIds().Length > 0, type(LANG:GetLanguageId()) end)
	try("camera", function() GLOBALCAMERA:SetOffset(3, 4) GLOBALCAMERA:SetZoom(2, 2) local x, y = GLOBALCAMERA:GetOffsetX(), GLOBALCAMERA:GetZoomY() GLOBALCAMERA:Reset() return x, y, GLOBALCAMERA:GetOffsetX() end)
	try("info", function() return info.dir == dir, type(info.gameVersion), type(fps.ms) end)
	try("net", function() return NET.Connected, NET.IsHost end)
	try("save", function() return type(GetSaveFile) end)
	try("save outside", function() return GetSaveFile(99) end)
	try("songs", function() return IsSongsEnumerating(), IsSongsEnumDone() end)

	-- options of the 3d engine, no context
	try("model missing", function() return MODEL:Load("none.gltf") end)
	try("model options", function() return MODEL:Load("none.gltf", { textureScale = 1 }) end)
	try("model bad option", function() return MODEL:Load("none.gltf", { nope = 1 }) end)
	try("scene quality", function() return type(SCENE3D:GetQuality()) end)
	try("heights missing", function() return HEIGHTMAP:Load("none.r16", 4, 4):W() end)
	try("gradient", function() return GRADIENT:Create({ { 0, 0, 0, 0 }, { 1, 255, 255, 255 } }) ~= nil end)

	-- modules
	STORAGE:WriteText("part.lua", "return { n = 5 }")
	try("require", function() return require("part").n, require("part") == require("part") end)
	try("require none", function() return require("no_such_part") end)
	try("load", function() return load("return 1 + 1")() end)
end

function run(probe, dir, skip)
	for name in skip:gmatch("[^|]+") do past[name] = true end
	mark = function(name) probe.Prop = name end
	out = {}
	local ok, err = pcall(all, probe, dir)
	if not ok then out[#out + 1] = "STOPPED " .. tostring(err) end
	return table.concat(out, "\n")
end
