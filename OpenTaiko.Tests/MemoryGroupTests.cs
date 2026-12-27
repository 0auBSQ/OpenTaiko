using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// groups of the memory reports
	public class MemoryGroupTests {
		[Fact]
		public void GroupsNameTheirKeys() {
			using var scene = new Lua3DScene();
			scene.SetResidencyOptions(true, false, false, false, false);
			string[] Keys() => scene.GetMemoryReport().Split(' ').Select(p => p.Split('=')[0]).ToArray();
			var before = Keys();
			scene.SetMemoryGroup("stage", @"Stages\garden");
			scene.SetMemoryGroup("town", "/town/");
			Assert.Equal(new[] { "stageSoundsN", "stageQueuedBytes", "stagePinnedBytes", "stageFdkBytes", "townSoundsN", "townQueuedBytes", "townPinnedBytes", "townFdkBytes" }, Keys().Except(before));
			Assert.Equal(Keys().Length, Keys().Distinct().Count());
			Assert.Contains("stage fdk bytes, owner", scene.GetResidencyReport(3));
			scene.TravelAllocationsReport(true);
			Assert.Contains(" stageDecodeBytes=0 townDecodeBytes=0 blockReadBytes=", scene.TravelAllocationsReport(false));
			scene.SetMemoryGroup("stage", null);
			scene.SetMemoryGroup("town", "");
			Assert.Equal(before, Keys());
		}

		[Fact]
		public void PathsMatchWithEitherSlash() {
			Assert.True(Lua3DScene.InGroup(@"C:\Game\Stages\Garden\a.ogg", "stages/garden"));
			Assert.False(Lua3DScene.InGroup("C:/Game/Stages/Gardens2/a.ogg", "/garden/"));
			Assert.False(Lua3DScene.InGroup(null, "a"));
			var a = new TravelAllocations(new[] { ("town", "/town/") });
			a.Decoded(@"C:\art\town\house.glb", 5); a.Decoded("C:/art/field.glb", 7);
			Assert.Equal(("townDecodeBytes=5 ", 12L), (a.DecodedText(), a.Materials));
		}

		[Theory, InlineData(""), InlineData("a b"), InlineData("a_b"), InlineData("sound"), InlineData(null)]
		public void WrongNamesAreErrors(string? name) {
			using var scene = new Lua3DScene();
			Assert.Throws<ArgumentException>(() => scene.SetMemoryGroup(name!, "x"));
		}

		[Fact]
		public void NoStageNamesInTheEngine() {
			using var pe = new PEReader(System.IO.File.OpenRead(typeof(Lua3DScene).Assembly.Location));
			var reader = pe.GetMetadataReader();
			var texts = new List<string>();
			for (var h = reader.GetNextHandle(MetadataTokens.UserStringHandle(0)); !h.IsNil; h = reader.GetNextHandle(h)) texts.Add(reader.GetUserString(h));
			Assert.True(texts.Count > 1000);
			foreach (string name in new[] { "iso_demo2", "village" }) Assert.DoesNotContain(texts, t => t.Contains(name, StringComparison.OrdinalIgnoreCase));
		}
	}
}
