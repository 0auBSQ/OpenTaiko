using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using NLua;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// light numbers of the World library and their C# copy
	public class WorldLightTests {
		// scene that writes down its calls
		private const string StandIn = """
			log = {}
			local function text(v)
				if type(v) == "number" then return string.format("%.6f", v) end
				return type(v) == "table" and (v.opaque and "opaque" or "table") or tostring(v)
			end
			local values = { NewObject = 7, WorldToScreen = 0, GetShaderError = "", SkyShaderActive = false }
			-- missing: calls this engine does not have
			function newScene(missing)
				local gone = {}
				for _, n in ipairs(missing or {}) do gone[n] = true end
				return setmetatable({}, { __index = function(_, name)
					if gone[name] then return nil end
					return function(_, ...)
						local a = {}
						for i = 1, select("#", ...) do a[i] = text((select(i, ...))) end
						log[#log + 1] = name .. " " .. table.concat(a, " ")
						return values[name]
					end
				end })
			end
			function take(...)
				local out = {}
				for _, l in ipairs(log) do for i = 1, select("#", ...) do
					if l:sub(1, #select(i, ...) + 1) == select(i, ...) .. " " then out[#out + 1] = l end
				end end
				log = {}
				return table.concat(out, "\n")
			end
			SCENE3D = { CreateScene = function() return newScene(missing) end }
			PHYSICS = setmetatable({}, { __index = function() return function() return newScene() end end })
			""";

		private static Lua Open(string code = "") {
			string global = Environment.GetEnvironmentVariable("OPENTAIKO_GLOBAL") ?? Path.Combine(AppContext.BaseDirectory, "Global");
			string lib = Path.Combine(global, "Modules", "Lib").Replace('\\', '/');
			Assert.True(File.Exists(lib + "/World/OWM3d/light.lua"), "no World library in " + lib);
			var lua = new Lua();
			lua["libPath"] = lib + "/?.lua";
			lua.DoString("package.path = libPath\n" + StandIn);
			lua.DoString(code);
			return lua;
		}
		private static double[] Numbers(Lua lua, string code) => lua.DoString(code).Select(Convert.ToDouble).ToArray();

		[Fact]
		public void BothCopiesOfTheFormulaAgree() {
			using var lua = Open("Light = require('World.OWM3d.light')");
			var sun = (LuaFunction)lua["Light.sun"];
			var point = (LuaFunction)lua["Light.point"];
			var random = new Random(5);
			using var scene = new Lua3DScene();
			double worst = 0;
			void Same(float a, object b) => worst = Math.Max(worst, Math.Abs(a - Convert.ToDouble(b)));
			for (int n = 0; n < 200; n++) {
				double R(double max) => random.NextDouble() * max;
				double ar = R(.6), ag = R(.6), ab = R(.03), sr = R(1.2), sg = R(1.2), sb = R(1.2), r = R(1), g = R(1), b = R(1), k = R(2);
				scene.SetAmbient(ar, ag, ab);
				scene.SetSun(0, 1, 0, sr, sg, sb);
				scene.ClearLights();
				scene.AddLightRanged(0, 0, 0, r, g, b, k, 5);
				scene.AddLight(0, 0, 0, b, r, g, k);
				var lamps = new Vector3[2];
				var light = scene.LinearLights(lamps, scene._lights);
				var s = sun.Call(ar, ag, ab, sr, sg, sb);
				var p = point.Call(r, g, b, k, ar, ag, ab);
				var q = point.Call(b, r, g, k, ar, ag, ab);
				for (int c = 0; c < 3; c++) {
					Same(light.Ambient[c], s[c]);
					Same(light.Sun[c], s[c + 3]);
					Same(lamps[0][c], p[c]);
					Same(lamps[1][c], q[c]);
				}
			}
			Assert.InRange(worst, 0, 1e-5);
		}

		[Fact]
		public void ConvertedNumbersOfThePlan() {
			Assert.Equal(.119, LightConvert.ToLinear(.38), 3);
			Assert.Equal(1.228, LightConvert.Sun(.38, .85), 3);
			Assert.Equal(1.80, LightConvert.Lamp(.38, .95), 2);
			// facing the sun at 0.75 looks as before
			double lit = LightConvert.ToLinear(.38) + .75 * LightConvert.Sun(.38, .85);
			Assert.Equal(.38 + .75 * .85, LightConvert.ToDisplay(lit), 9);
			foreach (double x in new[] { -.5, 0, .002, .04, .2, 1, 2.5 }) {
				Assert.Equal(x, LightConvert.ToDisplay(LightConvert.ToLinear(x)), 6);
				Assert.Equal(x, LightConvert.DisplayLamp(.3, LightConvert.Lamp(.3, x)), 6);
			}
		}

		[Fact]
		public void GlowAndOverlays() {
			using var lua = Open("Light = require('World.OWM3d.light')");
			var g = Numbers(lua, "return Light.glow(.9, .72, .36, true)");
			Assert.Equal(new[] { 2.219, 1.570, .593 }, g.Select(x => Math.Round(x, 3)));
			Assert.Equal(1.346, Numbers(lua, "return Light.glow(.45, 0, 0, false)")[0], 3);
			Assert.Equal(new double[] { 213, 206, 27, 188, 90 }, Numbers(lua, "return Light.alpha(150, 0), Light.alpha(150, 0, .3), Light.alpha(42, 1), Light.alpha(185, .45, .5), Light.alpha(90, .5, .49)"));
		}

		private const string Room = """
			World = require("World.OWM3d.core")
			function room()
				log = {}
				local w = World.new{ lit = true }
				w.hour = 12
				w.daynight:setLights{ { x = 1, y = 2, z = 3, r = 1, g = .5, b = .25, intensity = .8, range = 6 } }
				return w
			end
			""";

		[Fact]
		public void SwitchOffSendsDisplayNumbers() {
			using var lua = Open(Room);
			string r = (string)lua.DoString("""
				local w = room()
				assert(w:glow(3, 2, 1, true) == 3)
				w.lightTune = { point = 5, day = { amb = 5, sun = 5 } }
				assert(w:setLinearLight(false))
				w:update(.1)
				return take("SetLinearLight", "SetAmbient", "SetSun", "AddLightRanged")
				""")[0];
			var lines = r.Split('\n');
			Assert.Equal(5, lines.Length);
			Assert.Equal("SetAmbient 0.400000 0.400000 0.460000", lines[0]);
			Assert.EndsWith(" 0.850000 0.820000 0.720000", lines[1]);
			Assert.StartsWith("SetAmbient 0.384", lines[3]);
			Assert.Equal("AddLightRanged 1.000000 2.000000 3.000000 1.000000 0.500000 0.250000 0.800000 6.000000", lines[4]);
		}

		[Fact]
		public void SwitchNeedsTheEngineCall() {
			using var lua = Open("missing = { 'SetLinearLight', 'SetToneMap', 'CreateTarget' }\n" + Room);
			Assert.Equal("", lua.DoString("""
				local w = room()
				assert(w:setLinearLight(true) == false)
				assert(w:glow(3, 2, 1, true) == 3)
				assert(require("World.OWM3d.bloom").new(w.scene) == nil)
				return take("SetLinearLight")
				""")[0]);
		}

		[Fact]
		public void SwitchOnSendsLinearNumbers() {
			using var lua = Open(Room);
			// off and on beside each other
			lua.DoString("""
				Light = require("World.OWM3d.light")
				function last(name) local l = take(name); local t = {} for x in l:match("[^\n]*$"):gmatch("%-?%d+%.%d+") do t[#t + 1] = tonumber(x) end return t end
				function near(a, b) assert(math.abs(a - b) < 2e-5, a .. " is not " .. b) end
				local function frame(on, name) local w = room(); w:setLinearLight(on); w:update(.1); return last(name) end
				local a, s, p = frame(false, "SetAmbient"), frame(false, "SetSun"), frame(false, "AddLightRanged")
				local la, ls, lp = frame(true, "SetAmbient"), frame(true, "SetSun"), frame(true, "AddLightRanged")
				local want = { Light.sun(a[1], a[2], a[3], s[4], s[5], s[6]) }
				local lamp = { Light.point(p[4], p[5], p[6], p[7], a[1], a[2], a[3]) }
				for i = 1, 3 do
					near(la[i], want[i]); near(ls[i], s[i]); near(ls[i + 3], want[i + 3])
					near(lp[i], p[i]); near(lp[i + 3], lamp[i])
				end
				near(lp[7], 1); near(lp[8], 6)
				""");
			// before the first update: the light of World.new, and back
			lua.DoString("""
				local w = room()
				take()
				assert(w:setLinearLight(true)); assert(w:setLinearLight(true))
				local all = table.concat(log, "\n")
				assert(select(2, all:gsub("SetLinearLight", "")) == 1)
				local t = last("SetAmbient"); near(t[1], Light.dec(.40)); near(t[3], Light.dec(.46))
				w:setLinearLight(false)
				t = last("SetAmbient"); near(t[1], .40)
				""");
			// factors: night only from the night entry, point on the intensity
			lua.DoString("""
				local function amb(tune) local w = room(); w.hour = 0; w.lightTune = tune; w:setLinearLight(true); w:update(.1); local t = last("SetAmbient"); w.daynight._lightsDirty = true; w:update(.1); return t[1], last("AddLightRanged")[7] end
				local a, p = amb(nil); near(p, 1)
				local b, q = amb{ night = { amb = 2 }, day = { amb = 9 }, point = .9 }
				near(b, 2 * a); near(q, .9)
				""");
		}

		[Fact]
		public void LampsFollowTheAmbient() {
			using var lua = Open(Room);
			lua.DoString("""
				local function sends(on, reach)
					local w = room()
					w:setLinearLight(on)
					w.daynight.lightReach = reach
					w:update(.1); log = {}
					local n = {}
					for _, h in ipairs{ 12, 12.01, 14.5, 17.8, 18.2 } do
						w.hour = h; w:update(.1)
						n[#n + 1] = select(2, take("ClearLights"):gsub("ClearLights", ""))
					end
					return table.concat(n, " ")
				end
				-- lamps switch at nightF .35, near 18.15
				for _, reach in ipairs{ false, 20 } do
					assert(sends(false, reach) == "0 0 0 0 1", sends(false, reach))
					assert(sends(true, reach) == "0 0 0 1 1", sends(true, reach))
				end
				""");
		}

		[Fact]
		public void LampsFollowTheirFactor() {
			using var lua = Open(Room);
			lua.DoString("""
				for _, reach in ipairs{ false, 20 } do
					local w = room()
					w:setLinearLight(true)
					w.daynight.lightReach = reach
					w:update(.1); log = {}
					w.lightTune = { point = .5 }
					w:update(.1)
					assert(take("AddLightRanged"):find(" 0.500000 6.000000", 1, true))
					w:update(.1)
					assert(take("AddLightRanged") == "")
				end
				""");
		}

		[Fact]
		public void LightWorksWithoutDaynight() {
			using var lua = Open(Room);
			lua.DoString("""
				local w = room()
				w.daynight = nil
				w:setLight(20, -40)
				assert(take("SetSun"):find(" 0.850000 0.820000 0.720000", 1, true))
				assert(w:setLinearLight(true))
				assert(take("SetSun"):find(" 1.2", 1, true))
				""");
		}

		[Fact]
		public void SkyAsksForAnOpaqueFrameWhenItCan() {
			using var lua = Open("Sky = require('World.OWM3d.sky')");
			Assert.EndsWith(" opaque", (string)lua.DoString("Sky.install(newScene()) return take('SetSkyShader')")[0]);
			Assert.False(((string)lua.DoString("Sky.install(newScene{ 'SetToneMap' }) return take('SetSkyShader')")[0]).EndsWith(" opaque"));
		}
	}
}
