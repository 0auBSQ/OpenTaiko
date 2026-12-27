using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// Gl/lua_calls.txt: what the released scripts call on the 3D engine. It must go on working.
	public class LuaCallListTests {
		private static readonly Dictionary<string, Type[]> Objects = new() {
			["SCENE3D"] = new[] { typeof(Lua3DSceneFunc) }, ["scene"] = new[] { typeof(Lua3DScene) },
			["MODEL"] = new[] { typeof(LuaModelFunc) }, ["model"] = new[] { typeof(GltfModel) }, ["animator"] = new[] { typeof(ModelAnimator) },
			["PHYSICS"] = new[] { typeof(LuaPhysicsFunc) }, ["world"] = new[] { typeof(PhysicsWorld) }, ["body"] = new[] { typeof(PhysicsBody) }, ["collider"] = new[] { typeof(MeshCollider) },
			["HEIGHTMAP"] = new[] { typeof(LuaHeightmapFunc) }, ["heights"] = new[] { typeof(LuaHeightfield) }, ["splat"] = new[] { typeof(LuaSplatmap) },
			["mesh"] = new[] { typeof(SceneMesh) }, ["material"] = new[] { typeof(Material) }, ["light"] = new[] { typeof(Light) }, ["decal"] = new[] { typeof(Decal) }, ["emitter"] = new[] { typeof(Emitter) }, ["scatter"] = new[] { typeof(Scatter) }, ["impostor"] = new[] { typeof(Impostor) }, ["fogVolume"] = new[] { typeof(FogVolume) }, ["target"] = new[] { typeof(SceneTarget) },
			["job"] = new[] { typeof(BakeJob) }, ["bake"] = new[] { typeof(SceneBake) },
		};

		public static IEnumerable<object[]> Calls => File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Gl", "lua_calls.txt"))
			.Select(l => l.Split('#')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(w => w.Length == 3).Select(w => (object[])w);

		private static string? Problem(Type type, string member, string counts) {
			var found = type.GetMember(member, BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
			if (found.Length == 0) return "is gone";
			var hidden = (string?)typeof(LuaSecurity).GetMethod("ComputeHiddenNames", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, new object[] { type });
			if (hidden?.Split('\n').Contains(member) == true) return "is hidden from scripts";
			if (counts == "-") return found[0] is MethodInfo ? "is a method, scripts read it as a value" : null;
			foreach (int n in counts.Split(',').Select(int.Parse)) {
				if (!found.OfType<MethodInfo>().Any(m => Takes(m, n))) return $"takes no {n} arguments: {string.Join(", ", found.Select(f => f.ToString()))}";
			}
			return null;
		}
		private static bool Takes(MethodInfo m, int count) {
			var p = m.GetParameters().Where(x => !x.IsOut).ToArray();   // out values are returned
			return count >= p.Count(x => !x.IsOptional && !x.IsDefined(typeof(ParamArrayAttribute))) && (count <= p.Length || p.Length > 0 && p[^1].IsDefined(typeof(ParamArrayAttribute)));
		}

		[Theory, MemberData(nameof(Calls))]
		public void ReleasedCallStillWorks(string on, string member, string counts) {
			foreach (var type in Objects[on]) {
				string? problem = Problem(type, member, counts);
				Assert.True(problem == null, $"{type.Name}.{member} {problem}");
			}
		}

		[Fact]
		public void TheListIsRead() {
			Assert.True(Calls.Count() > 190);
			Assert.Equal("is gone", Problem(typeof(Lua3DScene), "NoSuchCall", "0"));
			Assert.StartsWith("takes no 2 arguments", Problem(typeof(Lua3DScene), "SetTime", "2"));
			Assert.StartsWith("takes no 0 arguments", Problem(typeof(Lua3DScene), "SetTime", "0"));
		}
	}
}
