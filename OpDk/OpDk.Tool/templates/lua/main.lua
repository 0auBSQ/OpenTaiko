-- $NAME$
local floor, size = 600, 48
local x, y, speed = 640, floor, 0
local font

function onStart()
	font = TEXT:CreateGlyphCached(28)
end

-- 60 times per second
function fixedUpdate(dt)
	x = math.max(size / 2, math.min(GAME.Width - size / 2, x + INPUT:GetAxis("move") * 500 * dt))
	speed = speed + 2600 * dt
	y = math.min(floor, y + speed * dt)
	if y == floor then speed = 0 end
end

-- every frame
function update()
	if INPUT:Pressed("jump") and y == floor then speed = -1000 end
	if INPUT:Pressed("quit") then GAME:Quit() end
end

function draw()
	DRAW:Rect(0, floor, GAME.Width, GAME.Height - floor, 60, 90, 70)
	DRAW:Rect(x - size / 2, y - size, size, size, 255, 190, 80)
	font:Draw("Arrow keys move, space jumps", 40, 40)
end
