namespace OpDk {
	public class LuaGlobalStores {
		public Dictionary<string, LuaSharedResource<Texture>> SharedTextures = new();
		public Dictionary<string, LuaSharedResource<Sound>> SharedSounds = new();
		public Dictionary<string, string> SharedStrings = new();
		public Dictionary<string, Scene3D> SharedScenes = new();

		public LuaGlobalStores() {

		}
	}
}
