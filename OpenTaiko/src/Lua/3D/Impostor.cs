using System;
using System.Collections.Generic;

namespace OpenTaiko {
	/// <summary>Pictures of a mesh or model from many sides, shown on one quad. Of CreateImpostor.</summary>
	public sealed class Impostor : IDisposable {
		private Lua3DScene? _scene;
		internal readonly SceneObject Stand = new();   // what the pictures show
		internal readonly SceneMesh Card;              // the quad
		internal readonly int Texture, Views, Size;
		internal readonly bool Half;
		internal int Rev;                              // of the pictures asked for
		internal float X, Y, Z, Radius;                // ball around it
		internal Vector4View Shape => new(Views, Half ? 1 : 0, Size / Views);
		internal readonly record struct Vector4View(float Views, float Half, float Pixels);

		/// <summary>Material of the quad.</summary>
		public Material material { get; }
		/// <summary>Views per side of the atlas.</summary>
		public int views => Views;
		/// <summary>Side of the atlas in pixels.</summary>
		public int size => Size;
		/// <summary>The pictures are there.</summary>
		public bool ready => _scene?.CardReady(this) == true;

		internal Impostor(Lua3DScene scene, int texture, int views, int size, bool half, Material look) {
			_scene = scene; Texture = texture; Views = views; Size = size; Half = half; material = look;
			Card = SceneMesh.Quad(scene, this, texture);
		}
		internal void CheckOwner(Lua3DScene scene) {
			if (_scene == null) throw new ArgumentException("the impostor is disposed");
			if (_scene != scene) throw new ArgumentException("the impostor belongs to another scene");
		}

		/// <summary>Draws the pictures again, after a change of the mesh or its material.</summary>
		public void Redraw() { if (_scene != null) { Measure(); Rev++; } }
		/// <summary>Frees the pictures and takes the quad out of the objects and scatters that show it.</summary>
		public void Dispose() {
			if (_scene is not { } scene) return;
			scene.DropImpostor(this);
			_scene = null;
		}

		// the ball around the vertices. False: nothing to show yet
		internal bool Measure() {
			var o = Stand;
			if (o.Mesh is not { } g || o.N == 0 || !o.HasBounds) return false;
			GpuRasterizer.XfPt(o.Transform, o.CenX, o.CenY, o.CenZ, out double cx, out double cy, out double cz);
			var bytes = g.Bytes(); var grid = g.Grid;
			double most = 0, sign = o.MeshMirror ? -1 : 1;
			if (bytes.Length >= g.Vertices * VertexPack.Bytes) for (int v = 0; v < g.Vertices; v++) {
				var p = VertexPack.ReadPosition(bytes.AsSpan(v * VertexPack.PosBytes), grid);
				GpuRasterizer.XfPt(o.Transform, p.X * sign, p.Y * sign, p.Z * sign, out double x, out double y, out double z);
				most = Math.Max(most, (x - cx) * (x - cx) + (y - cy) * (y - cy) + (z - cz) * (z - cz));
			} else most = Math.Pow(o.Radius * (o.Transform == null ? 1 : SceneObject.MaxStretch(o.Transform)), 2);
			if (!(most > 0)) return false;
			double push = o.LookReach * (o.Transform == null ? 1 : SceneObject.MaxStretch(o.Transform));   // displacement
			(X, Y, Z, Radius) = ((float)cx, (float)cy, (float)cz, (float)((Math.Sqrt(most) + push) * 1.02));
			Card.Around(X, Y, Z, Radius);
			return true;
		}

		// ── places on the atlas, as octa.glsl ──
		/// <summary>Way from the ball to the eye of a view, g from 0 to 1.</summary>
		internal static (double X, double Y, double Z) Way(double gx, double gy, bool half) {
			gx = gx * 2 - 1; gy = gy * 2 - 1;
			double x, y, z;
			if (half) { x = (gx - gy) / 2; z = (gx + gy) / 2; y = 1 - Math.Abs(x) - Math.Abs(z); }
			else {
				(x, z) = (gx, gy); y = 1 - Math.Abs(x) - Math.Abs(z);
				if (y < 0) (x, z) = ((1 - Math.Abs(z)) * (x >= 0 ? 1 : -1), (1 - Math.Abs(x)) * (z >= 0 ? 1 : -1));
			}
			double l = Math.Sqrt(x * x + y * y + z * z);
			return (x / l, y / l, z / l);
		}
		internal static (double X, double Y) Grid(double x, double y, double z, bool half) {
			if (half) y = Math.Max(y, 0.001);
			double l = Math.Abs(x) + Math.Abs(y) + Math.Abs(z);
			x /= l; y /= l; z /= l;
			if (half) return ((x + z) / 2 + 0.5, (z - x) / 2 + 0.5);
			if (y < 0) (x, z) = ((1 - Math.Abs(z)) * (x >= 0 ? 1 : -1), (1 - Math.Abs(x)) * (z >= 0 ? 1 : -1));
			return (x / 2 + 0.5, z / 2 + 0.5);
		}
	}

	public partial class Lua3DScene {
		internal const int CardTextureFirst = 3 << 28;   // texture ids of impostors, between targets and material files
		internal readonly List<Impostor> _impostors = new();
		private int _cardIds;

		/// <summary>Pictures of a mesh or model from many sides, for the last level of ObjSetLods and CreateScatter.
		/// options: views (4 to 16 per side), size (of the atlas in pixels), half (only from above), material (of a mesh).</summary>
		// object: NLua also passes a number as a LuaTable, reading that one crashes
		public Impostor CreateImpostor(object? source, object? options = null) {
			const string call = "CreateImpostor";
			int views = 8, size = Lua3DSceneFunc.Quality() switch { "low" => 512, "ultra" => 2048, _ => 1024 };
			bool half = true;
			Material? look = null;
			if (source is not (SceneMesh or IModel)) throw new ArgumentException($"{call}: a mesh or a model expected, got {Material.What(source)}");
			try {
				if (options != null) foreach (var (key, v) in Material.Values(call, options)) switch (key) {
					case "views": views = (int)Math.Clamp(Material.Numbers(key, v, 1, 1, "a number")[0], 4, 16); break;
					case "size": size = (int)Math.Clamp(Material.Numbers(key, v, 1, 1, "a number")[0], 128, 4096); break;
					case "half": half = v as bool? ?? throw new MaterialError(key, $"'half' needs true or false, got {Material.What(v)}"); break;
					case "material":
						look = v as Material ?? throw new MaterialError(key, $"'material' needs a material, got {Material.What(v)}");
						look.CheckOwner(this, call);
						break;
					default: throw new MaterialError(key, $"unknown key '{key}'" + MaterialKeys.Hint(key, new[] { "views", "size", "half", "material" }));
				}
				size = size / views * views;
				var stand = new SceneObject();
				Dress(stand, source, look);
				Material? from = stand.Look ?? (stand.FileLooks == null ? null : Array.Find(stand.FileLooks, m => m != null));
				int id = CardTextureFirst + _cardIds++;
				if (!_disposedValue) SetTexPixels(id, new[] { -1, -1 }, 2, 1);   // stands for the pictures, with holes
				var m = NewLook();
				string model = from?.Get("model") as string ?? "standard";
				if (model is not ("unlit" or "foliage")) model = "standard";
				m.Apply(call, new Dictionary<string, object?> { ["model"] = model, ["colorMap"] = (double)id, ["alphaMode"] = "cut", ["alphaCutoff"] = 0.4, ["roughness"] = from?.Get("roughness") ?? 1.0, ["specular"] = from?.Get("specular") ?? 1.0 }, true);
				var card = new Impostor(this, id, views, size, half, Keep(m));
				var to = card.Stand;
				to.SetMesh(stand.Mesh, stand.MeshTex, stand.MeshParts, stand.MeshMirror, stand.MeshShade);
				to.Transform = stand.Transform; to.Look = stand.Look; to.FileLooks = stand.FileLooks; to.StyleAnchor = stand.StyleAnchor;
				card.Measure();
				if (!_disposedValue) _impostors.Add(card);
				return card;
			} catch (MaterialError e) { throw new ArgumentException($"{call}: {e.Message}"); }
		}
		internal bool CardReady(Impostor card) => _gpuRasterizer?.CardReady(card) == true;
		internal void DropImpostor(Impostor card) {
			_impostors.Remove(card);
			if (_disposedValue) return;
			card.Card.Dispose();
			_gpuRasterizer?.DropCard(card.Texture);
			card.material.Dispose();
			UnregisterTexture(card.Texture);
		}

		// ── what a stand shows ──
		private Material? _plainLook;
		private Material PlainLook() {
			if (_plainLook == null || !_looks.Contains(_plainLook)) {
				var m = NewLook();
				m.Apply("CreateScatter", new Dictionary<string, object?> { ["name"] = "plain" }, true);
				_plainLook = Keep(m);
			}
			return _plainLook;
		}
		// the geometry and materials of a mesh or model. look: over its own
		internal void Dress(SceneObject to, object item, Material? look) {
			if (item is SceneMesh mesh) {
				mesh.CheckOwner(this);
				if (mesh.Textures[0] == WHITE_TEX) NeedWhite();
				to.SetMesh(mesh.Geometry, mesh.Textures);
				to.Look = look ?? PlainLook();
				return;
			}
			var model = (IModel)item;
			int id = NewObject();
			try {
				model.Register(this);
				model.Pose(this, id, -1, 0, 0, 0, 0, 0, 1);
				if (!_objects.TryGetValue(id, out var o) || o.Mesh == null) { if (_disposedValue) return; throw new ArgumentException("the model is empty or too large"); }
				to.SetMesh(o.Mesh, o.MeshTex, o.MeshParts, o.MeshMirror, o.MeshShade);
				to.Transform = (double[]?)o.Transform?.Clone();
				if (o.Mesh.Skin != null) to.StyleAnchor = 0;   // posed by the CPU
				to.Look = look;
				if (look != null) return;
				if (o.FileLooks == null) to.Look = PlainLook();
				else to.FileLooks = Array.ConvertAll(o.FileLooks, m => m ?? PlainLook());
			} finally { DeleteObject(id); }
		}
	}
}
