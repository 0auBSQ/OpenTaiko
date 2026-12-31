using System.Reflection;

namespace OpDkTests;

// which part may use which
public class LayerTests {
	private static string[] Uses(string assembly) => Assembly.Load(assembly).GetReferencedAssemblies().Select(a => a.Name).ToArray();

	[Theory]
	[InlineData("OpDk", new string[0])]
	[InlineData("OpDk.Bass", new[] { "OpDk" })]
	[InlineData("OpDk.Video", new[] { "OpDk" })]
	[InlineData("OpDk.Data", new[] { "OpDk" })]
	[InlineData("OpDk.Net", new[] { "OpDk" })]
	[InlineData("OpDk.UI", new[] { "OpDk" })]
	public void PartsKnowTheEngineOnly(string part, string[] allowed) {
		string[] uses = Uses(part);
		Assert.Equal(allowed, uses.Where(n => n.StartsWith("OpDk")));
		Assert.DoesNotContain(uses, n => n.StartsWith("OpenTaiko") || n is "NLua" or "KeraLua");
	}

	[Fact]
	public void TheEngineKnowsNoAddOnLibrary() {
		foreach (string name in new[] { "ManagedBass", "FFmpeg.AutoGen", "NLua", "KeraLua", "LightningDB", "Microsoft.Data.Sqlite", "MQTTnet" })
			Assert.DoesNotContain(Uses("OpDk"), n => n.StartsWith(name));
	}

	[Fact]
	public void LuaKnowsNoGame() => Assert.DoesNotContain(Uses("OpDk.Lua"), n => n.StartsWith("OpenTaiko"));

	[Fact]
	public void ResourcesAreInside() {
		string[] names = Assembly.Load("OpDk").GetManifestResourceNames();
		Assert.Contains("OpDk.mplus-1p-medium.ttf", names);
		Assert.True(names.Count(n => n.StartsWith("OpDk.Shaders.")) > 20);
	}
}
