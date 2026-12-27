using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace OpenTaiko {
	/// <summary>
	/// A minimal glTF/GLB importer + CPU skeletal-animation skinner for <see cref="Lua3DScene"/>.
	/// Handles triangle lists, strips and fans with positions, normals, tangents, two uv sets, a vertex colour and up to 8
	/// joints (any component type, interleaved, sparse or not), skins, a node hierarchy with TRS or
	/// matrix transforms, TRS animations (LINEAR, STEP, CUBICSPLINE), material base colours and
	/// base-colour textures. A .gltf file's buffers and images may be files next to it or data URIs.
	///
	/// Pose() samples an animation at a time, skins every vertex on the CPU (linear blend skinning),
	/// gives them to a scene object as a packed mesh and places that object with its transform. The mesh
	/// is rebuilt only when the pose changed since that object's last Pose; a move or a turn only sets the transform.
	/// </summary>
	public sealed partial class GltfModel : IModel {
		// Node/Skinned: which scene node placed this primitive (glTF node TRS applies to non-skinned
		// meshes; skinned meshes are posed purely by their joints per the glTF spec). Node -1 = raw
		// (legacy models whose meshes are not referenced by any node).
		internal sealed class Prim { public float[] Pos = null!, Uv = null!, Wt = null!; public float[]? Nrm; public int[] Jt = null!, Idx = null!; public int Mat; public int Node = -1; public bool Skinned;
			public int Skin;
			// Uv is drawn: the set and transform of the base texture are in it. Set0: the file's first set when that differs, only for a
			// part with maps. Uv2: the second set. Tan: x y z w per vertex as in glTF. Col: red in the low byte
			public float[]? Set0, Uv2, Tan; public uint[]? Col;
			public Morph[]? Morphs; public float[]? MorphWeights, Now; public string[]? MorphNames;   // weights of the file, of the pose (null: all 0)
			public Prim At(int node, int skin, float[]? weights) {
				var p = (Prim)MemberwiseClone();
				p.Node = node; p.Skinned = skin >= 0; p.Skin = Math.Max(0, skin); p.MorphWeights = weights ?? MorphWeights;
				if (!p.Skinned) { p.Wt = Array.Empty<float>(); p.Jt = Array.Empty<int>(); }
				return p;
			}
		}
		internal sealed class Morph { public float[]? Pos, Nrm, Tan; }
		// Bone: joint matrices of the pose
		private sealed class Skin { public int[] Joints = Array.Empty<int>(); public double[][] Ibm = Array.Empty<double[]>(), Bone = Array.Empty<double[]>(); }
		private sealed class Node { public double[] T = {0,0,0}; public double[] R = {0,0,0,1}; public double[] S = {1,1,1}; public int[] Children = Array.Empty<int>(); }
		// Path 0=T,1=R,2=S; Interp 0=LINEAR,1=STEP,2=CUBICSPLINE (3 values per key: in-tangent, value, out-tangent)
		internal sealed class Channel { public int Path, Stride, Interp; public double[] Times = null!; public float[] Vals = null!; }
		// ByNode[node]: the channels that animate that node, in file order (null when none)
		internal sealed class Anim { public string Name = ""; public double Dur; public Channel[][] ByNode = Array.Empty<Channel[]>(); public List<(int Node, Channel Keys)>? Morphs; }

		internal readonly List<Prim> _prims = new();
		private Skin[] _skins = Array.Empty<Skin>();
		private int[] _jointNodes = Array.Empty<int>();   // skin 0, the one the joint calls speak about
		private Node[] _nodes = Array.Empty<Node>();
		private string[] _nodeNames = Array.Empty<string>();
		private int[] _parent = Array.Empty<int>();
		private int[] _order = Array.Empty<int>();   // node indices with every parent before its children
		internal readonly List<Anim> _anims = new();
		private int[] _matRgb = Array.Empty<int>();
		private string[] _matNames = Array.Empty<string>();
		private double[][] _matEmissive = Array.Empty<double[]>();   // glTF emissiveFactor per material (rgb 0..1)
		private string _key = "";   // the model file and its options: names its block of texture ids in each scene
		private string _file = "";
		private ModelOptions _options = ModelOptions.None;
		private ImportedMaterial[] _imported = Array.Empty<ImportedMaterial>(), _drawn = Array.Empty<ImportedMaterial>();
		private readonly Dictionary<int, ImageSource> _mapImages = new();
		private ModelLight[] _lights = Array.Empty<ModelLight>();
		// optional part→scene-object routing (OWM3d per-part material flags): parts not in the map go to
		// the Pose call's default objId. A "part" is one primitive instance (see PartCount()).
		private readonly Dictionary<int, int> _partObj = new();

		// scratch (reused each Pose; Pose is called single-threaded from the stage update)
		private double[][] _local = Array.Empty<double[]>();
		private double[][] _global = Array.Empty<double[]>();
		private int[] _route = Array.Empty<int>();   // target object per part for the current Pose

		// smooth (Gouraud) shading from the file's vertex normals; off by default, so a model looks as it always did
		private bool _smooth;
		/// <summary>Shade this model smoothly from its glTF vertex normals (NORMAL) instead of one flat shade per
		/// triangle; primitives without normals stay flat. Off by default. The model is shared per file, so this
		/// applies to every object it poses from the next Pose on.</summary>
		public void SetSmoothShading(bool on) { _smooth = on; }
		/// <summary>Whether smooth shading is on (see <see cref="SetSmoothShading"/>).</summary>
		public bool GetSmoothShading() => _smooth;

		// the yaw the shade light is taken at, rounded to this many degrees (0 = the exact yaw)
		private double _shadeYawStep;
		/// <summary>Shade the posed triangles as if the model were turned by its yaw rounded to <paramref name="deg"/>
		/// degrees; the placement keeps the exact yaw. A Pose whose clip and time did not change then only places the
		/// model while it turns within one step, instead of re-skinning it every frame. 0 (the default) shades at the
		/// exact yaw. The model is shared per file, so this applies to every object it poses.</summary>
		public void SetShadeYawStep(double deg) { _shadeYawStep = deg > 0 ? deg : 0; }

		private string _warnings = "";
		/// <summary>What the file holds and the loader drops, one kind per line; "" when nothing.</summary>
		public string Warnings() => _warnings;

		public int AnimCount() => _anims.Count;
		public string AnimName(int i) => (i >= 0 && i < _anims.Count) ? _anims[i].Name : "";
		public double Duration(int i) => (i >= 0 && i < _anims.Count) ? _anims[i].Dur : 0;

		// per-material decoded base-colour TEXTURE (null = flat colour). Transparent texels are encoded
		// as NEGATIVE ints — the engine's cutout convention across both renderers.
		private ModelImagePlan? _sizes;
		private int[]? _originalBytes;
		private int[][]? _matPix; private int[]? _matTexW, _matTexH;
		// material extras "filter"; null = nearest
		private string?[]? _matFilter;
		// content-share key ("filter"/"maxSize" extras); null = the file's own texture
		private string?[]? _matShare;
		private static readonly Dictionary<string, (int[] pix, int w, int h)> s_sharedPix = new();
		private static readonly int[] s_handedOver = Array.Empty<int>();
		private string _path = "";   // re-read for handed-over pixels
		// per-image lock: one decode across Preload threads
		private static System.Collections.Concurrent.ConcurrentDictionary<string, object> s_sharedGates = new();
		private int TexId(Lua3DScene scene, int tb, int m)
			=> _matShare != null && m < _matShare.Length && _matShare[m] is string k ? scene.SharedTextureId(k) : tb + m;

		// material m is texture TexBase(scene) + m, in the scene's block for this model file
		private int TexBase(Lua3DScene scene) => scene.ModelTextureBase(_key, Math.Max(1, _matRgb.Length));

		private bool SamplesAsFiled(TexEntry e, int m) =>
			(_matFilter?[m] is not string filter || e.Filter == Lua3DScene.FilterCode(filter))
			&& (!(m < _imported.Length && _imported[m].Base is { } placed && _options.Samplers) || (e.WrapU, e.WrapV) == (WrapCode(placed.WrapS), WrapCode(placed.WrapT)));

		// register a 2×2 solid texture per material into the scene (call once per scene)
		public void Register(Lua3DScene scene) {
			if (scene.TakeWarmed(this)) return;
			int tb = TexBase(scene);
			GltfModel? restored = null;
			bool Plain(int id, int rgb) => scene.TryTex(id, out var e) && e.Pix is { Length: 4 } kept && Array.TrueForAll(kept, p => p == rgb);
			for (int m = 0; m < _matRgb.Length; m++) {
				if (_matPix != null && _matPix[m] != null) {     // real base-colour texture (VRM etc.)
					int id = TexId(scene, tb, m);
					bool sharedId = id != tb + m, gone = ReferenceEquals(_matPix[m], s_handedOver);
					bool streams = scene.StreamsModel(_matFilter?[m], _matTexW![m], _matTexH![m]);
					bool gpuOnly = streams || scene._gpuOnlyMin > 0 && (long)_matTexW![m] * _matTexH![m] >= scene._gpuOnlyMin;
					if (!gone && scene.TryTex(id, out var te) && ReferenceEquals(te.Pix, _matPix[m]) && (sharedId || SamplesAsFiled(te, m))) {   // already there
						if (gpuOnly) _matPix[m] = s_handedOver;
						continue;
					}
					if ((gone || (sharedId && gpuOnly)) && scene.HoldsTexture(id, _matTexW![m], _matTexH![m])) {
						if (scene._packedLimit > 0) scene._tex[id].Touch();
						if (gpuOnly) {
							if (scene._releasePixels && !gone && _matShare?[m] is string image)
								lock (s_sharedPix) s_sharedPix[image] = (s_handedOver, _matTexW![m], _matTexH![m]);
							_matPix[m] = s_handedOver;
						}
						continue;
					}
					bool later = gone && streams && scene._gpuOnlyMin == 0;
					if (gone && !later) {
						if (scene._decodes != null && scene._releasePixels) {
							try {
								var restoredPixels = new MaterialBatch(single: true, pool: scene._decodes, travel: scene._travel).Read(_key, m, _sizes);
								if (restoredPixels != null && restoredPixels.Length == _matTexW![m] * _matTexH![m]) _matPix[m] = restoredPixels;
							} catch (Exception e) { System.Diagnostics.Trace.TraceWarning(e.Message); }
						} else RereadPixels(scene._releasePixels, m, ref restored);
						if (ReferenceEquals(_matPix[m], s_handedOver)) continue;
					}
					if (later) scene.RegisterLater(id, _matTexW![m], _matTexH![m]);
					else scene.RegisterTexturePixels(id, _matPix[m], _matTexW![m], _matTexH![m]);
					if (!scene._tex.TryGetValue(id, out var entry)) continue;
					entry.Material = (_key, m);
					if (m < _imported.Length && _imported[m].Base is { } placed && _options.Samplers) (entry.WrapU, entry.WrapV) = (WrapCode(placed.WrapS), WrapCode(placed.WrapT));
					if (gone && gpuOnly && scene._releasePixels) entry.DecodePool = scene._decodes;
					entry.Sizes = _sizes;
					if (scene._blockFolder != null) scene.CacheBlocks(entry, _matShare?[m]?[..64]);
					entry.OriginalBytes = _originalBytes?[m] ?? 0;
					if (_matFilter?[m] is string mf) scene.SetTextureFilter(id, mf);
					if (gpuOnly) {
						if (_matShare?[m] is string sk) lock (s_sharedPix) s_sharedPix[sk] = (s_handedOver, _matTexW![m], _matTexH![m]);
						_matPix[m] = s_handedOver;
					}
					scene.StreamIn(id);
					continue;
				}
				int rgb = _matRgb[m];
				if (Plain(tb + m, rgb)) continue;
				var px = new int[4] { rgb, rgb, rgb, rgb };
				scene.RegisterTexturePixels(tb + m, px, 2, 2);
			}
			if (_matRgb.Length == 0 && !Plain(tb, 0xB0A090)) { scene.RegisterTexturePixels(tb, new int[4] { 0xB0A090, 0xB0A090, 0xB0A090, 0xB0A090 }, 2, 2); }
			List<int>? shared = null;
			if (_matShare != null)
				for (int m = 0; m < _matRgb.Length && m < _matShare.Length; m++)
					if (_matShare[m] is string k && _matPix != null && _matPix[m] != null) (shared ??= new()).Add(scene.SharedTextureId(k));
			scene.ModelRegistered(_key, shared);
			RegisterLooks(scene);
		}

		// ── pose math shared by Pose / BuildCollider / GetBounds ─────────────────────────────

		// node local→global matrices (bind pose, or sampled from animation `anim` at `time`) + joint bones
		private void ComputeGlobals(int anim, double time) {
			Anim? a = (anim >= 0 && anim < _anims.Count) ? _anims[anim] : null;
			for (int i = 0; i < _nodes.Length; i++) {
				var n = _nodes[i];
				_tT[0]=n.T[0]; _tT[1]=n.T[1]; _tT[2]=n.T[2];
				_tR[0]=n.R[0]; _tR[1]=n.R[1]; _tR[2]=n.R[2]; _tR[3]=n.R[3];
				_tS[0]=n.S[0]; _tS[1]=n.S[1]; _tS[2]=n.S[2];
				if (a != null) SampleNode(a, i, time);
				TRS(_tT, _tR, _tS, _local[i]);
			}
			foreach (int i in _order) {
				int p = _parent[i];
				if (p < 0) Array.Copy(_local[i], _global[i], 16);
				else Mul(_global[p], _local[i], _global[i]);
			}
			foreach (var sk in _skins)
				for (int j = 0; j < sk.Joints.Length; j++) Mul(_global[sk.Joints[j]], sk.Ibm[j], sk.Bone[j]);
			MorphsAt(a, time);
		}
		// joint matrices of a part, null when its node places it
		private double[][]? BoneOf(Prim pr) => pr.Skinned && pr.Skin < _skins.Length && _skins[pr.Skin].Bone is { Length: > 0 } b ? b : null;

		// transform one primitive's vertices to MODEL space into _skx/_sky/_skz:
		//  • skinned prim  → linear blend skinning (joints already produce model space)
		//  • node-placed   → the node's global TRS (static glTF meshes: chairs, buildings, …)
		//  • raw           → pass-through (legacy models whose meshes have no referencing node)
		private void TransformPrim(Prim pr) {
			int nv = pr.Pos.Length / 3; var pos = PosOf(pr);
			EnsureSkin(nv);
			var bones = BoneOf(pr);
			bool skin = bones != null;
			double[]? g = (!skin && pr.Node >= 0 && pr.Node < _global.Length) ? _global[pr.Node] : null;
			for (int v = 0; v < nv; v++) {
				double px = pos[v*3], py = pos[v*3+1], pz = pos[v*3+2];
				double ax, ay, az;
				if (skin) {
					ax = 0; ay = 0; az = 0;
					for (int k = 0; k < 4; k++) {
						double wgt = pr.Wt[v*4+k];
						if (wgt == 0) continue;
						int jb = pr.Jt[v*4+k];
						if (jb < 0 || jb >= bones!.Length) continue;
						var b = bones[jb];
						ax += wgt * (b[0]*px + b[4]*py + b[8]*pz + b[12]);
						ay += wgt * (b[1]*px + b[5]*py + b[9]*pz + b[13]);
						az += wgt * (b[2]*px + b[6]*py + b[10]*pz + b[14]);
					}
				} else if (g != null) {
					ax = g[0]*px + g[4]*py + g[8]*pz + g[12];
					ay = g[1]*px + g[5]*py + g[9]*pz + g[13];
					az = g[2]*px + g[6]*py + g[10]*pz + g[14];
				} else {
					ax = px; ay = py; az = pz;
				}
				_skx[v] = ax; _sky[v] = ay; _skz[v] = az;
			}
		}

		// ── public skinning entry: write the posed model into scene object(s) ───────────────
		// Parts routed elsewhere via SetPartObject land in their own object (per-part material flags);
		// everything else goes to `objId`. Every target object gets the same placement transform.
		public void Pose(Lua3DScene scene, int objId, int anim, double time, double x, double y, double z, double yawDeg, double scale) {
			if (anim < 0 || anim >= _anims.Count) { anim = -1; time = 0; }   // the bind pose ignores the time
			bool mirror = scale < 0;
			int[]? route = RouteTo(objId);
			double shadeYaw = _shadeYawStep > 0 ? Math.Round(yawDeg / _shadeYawStep) * _shadeYawStep : yawDeg;
			bool packed = Packs(scale);
			double baked = packed ? 0 : shadeYaw;   // the turn in the triangles
			bool current = scene.PoseIsCurrent(objId, this, anim, time, baked, mirror, route, _smooth, packed);
			if (current && route != null)
				foreach (var kv in _partObj)
					if (kv.Value != objId && !scene.PoseIsCurrent(kv.Value, this, anim, time, baked, mirror, route, _smooth, packed)) { current = false; break; }
			if (!current && packed) EmitPacked(scene, objId, route, anim, time, mirror);
			else if (!current) Emit(scene, objId, route, anim, time, shadeYaw, mirror);

			void Place(int id) {
				if (packed) scene.ShadeModel(id, shadeYaw);
				scene.PlaceModel(id, x, y, z, yawDeg, scale);
			}
			Place(objId);
			if (route != null)
				foreach (var kv in _partObj)
					if (kv.Value != objId) Place(kv.Value);
		}

		// models too large for the grid: write the posed triangles in model space (mirrored through the origin for a negative scale) into the
		// default object and every routed one, each face flat-shaded as the placed model would be in the world
		private void Emit(Lua3DScene scene, int objId, int[]? route, int anim, double time, double yawDeg, bool mirror) {
			ComputeGlobals(anim, time);

			// begin the default object + every distinct routed object exactly once
			// (an object whose parts sit where they sat when it was last written keeps its triangles: none of their nodes moved)
			GatherTargets(objId, route);
			for (int i = 0; i < _tgt.Count; i++) {
				var fp = _tgtFp[i];
				_tgtKeep[i] = _tgtHasFp[i] && scene.PoseHolds(_tgt[i], this, yawDeg, mirror, route, CollectionsMarshal.AsSpan(fp), _smooth);
				if (!_tgtKeep[i]) scene.ObjBegin(_tgt[i]);
			}
			if (scene._fitModelBuffers && anim < 0 && _tgt.Count <= 256) {
				Span<int> triangles = stackalloc int[_tgt.Count];
				triangles.Clear();
				for (int p = 0; p < _prims.Count; p++)
					triangles[TargetIndex(route == null ? objId : route[p])] += _prims[p].Idx.Length / 3;
				for (int i = 0; i < _tgt.Count; i++)
					if (!_tgtKeep[i] && scene._objects.TryGetValue(_tgt[i], out var obj) && obj.Data.Length == 0)
						ReserveTriangles(obj, triangles[i], _smooth);
			}

			ModelPlacement.Light(yawDeg, out double lx, out double ly, out double lz);
			double sg = mirror ? -1 : 1;
			int tb = TexBase(scene);
			for (int p = 0; p < _prims.Count; p++) {
				var pr = _prims[p];
				int target = route != null ? route[p] : objId;
				if (_tgtKeep[TargetIndex(target)]) continue;
				int texId = TexId(scene, tb, pr.Mat >= 0 && pr.Mat < _matRgb.Length ? pr.Mat : 0);
				TransformPrim(pr);
				WritePrim(scene, target, pr, texId, lx, ly, lz, sg);
			}

			for (int i = 0; i < _tgt.Count; i++)
				scene.StampPose(_tgt[i], this, anim, time, yawDeg, mirror, route, CollectionsMarshal.AsSpan(_tgtFp[i]), _tgtHasFp[i], _smooth);
		}

		internal string FileKey => _key;

		internal void TrimBindScratch() {
			if (_anims.Count != 0 || _jointNodes.Length != 0) return;
			foreach (var pr in _prims) {
				pr.Wt = Array.Empty<float>();
				pr.Jt = Array.Empty<int>();
			}
			_skx = _sky = _skz = _snx = _sny = _snz = Array.Empty<double>();
			_packPos = Array.Empty<float>(); _packNrm = Array.Empty<uint>(); _packTan = Array.Empty<ushort>();
		}

		private WeakReference<GltfModel>? _weak;
		internal WeakReference<GltfModel> Weak => _weak ??= new(this);

		internal Action BindReload(Lua3DScene scene, int id, SceneObject obj, PoseStamp pose) {
			string path = _file;
			var sizes = _sizes;
			var options = _options;
			return () => {
				var model = pose.Model as GltfModel ?? Load(path, sizes, options);
				model.ReloadTriangles(scene, id, obj, pose);
				pose.Model = model.Weak;
			};
		}

		// workers share pose scratch per model
		private readonly object _reloadLock = new();
		internal void ReloadTriangles(Lua3DScene source, int id, SceneObject obj, PoseStamp pose) {
			lock (_reloadLock) ReplayBind(source, id, obj, pose);
		}

		private void ReplayBind(Lua3DScene source, int id, SceneObject obj, PoseStamp pose) {
			using var scratch = new Lua3DScene();
			int dst = scratch.NewObject();
			var copy = scratch._objects[dst];
			ReserveTriangles(copy, obj.N, obj.VnOn);
			ComputeGlobals(-1, 0);
			ModelPlacement.Light(pose.Yaw, out double lx, out double ly, out double lz);
			int tb = TexBase(source);
			bool smooth = _smooth;
			try {
				_smooth = pose.Smooth;
				for (int i = 0; i < _prims.Count; i++) {
					if (pose.Route != null && pose.Route[i] != id) continue;
					var pr = _prims[i];
					int texId = TexId(source, tb, pr.Mat >= 0 && pr.Mat < _matRgb.Length ? pr.Mat : 0);
					TransformPrim(pr);
					WritePrim(scratch, dst, pr, texId, lx, ly, lz, pose.Mirror ? -1 : 1);
				}
			} finally { _smooth = smooth; }
			if (copy.N != obj.N || copy.VnOn != obj.VnOn) throw new InvalidOperationException("invalid bind pose");
			obj.Data = copy.Data;
			obj.VN = copy.VN;
			obj.ReloadGeometry = null;
		}

		internal static void ReserveTriangles(SceneObject obj, int count, bool smooth) {
			if (count <= 0 || count > 1_000_000) return;
			obj.D = new double[count * PrimLayout.TexTriStride];
			if (smooth) obj.VN = new double[count * 12];
		}

		// one primitive's triangles, placed by TransformPrim, into object `target` (sg -1 mirrors them through the origin)
		private void WritePrim(Lua3DScene scene, int target, Prim pr, int texId, double lx, double ly, double lz, double sg) {
			var idx = pr.Idx;
			if (_smooth && pr.Nrm != null) {   // smooth: a shade and a normal per corner
				TransformNormals(pr);
				for (int t = 0; t < idx.Length; t += 3) {
					int i0 = idx[t], i1 = idx[t+1], i2 = idx[t+2];
					CornerShade(i0, 0, lx, ly, lz); CornerShade(i1, 4, lx, ly, lz); CornerShade(i2, 8, lx, ly, lz);
					scene.ObjAddTriTexSmooth(target,
						sg*_skx[i0], sg*_sky[i0], sg*_skz[i0], pr.Uv[i0*2], pr.Uv[i0*2+1],
						sg*_skx[i1], sg*_sky[i1], sg*_skz[i1], pr.Uv[i1*2], pr.Uv[i1*2+1],
						sg*_skx[i2], sg*_sky[i2], sg*_skz[i2], pr.Uv[i2*2], pr.Uv[i2*2+1],
						texId, _vs, 0);
				}
				return;
			}
			for (int t = 0; t < idx.Length; t += 3) {
				int i0 = idx[t], i1 = idx[t+1], i2 = idx[t+2];
				double x0=sg*_skx[i0], y0=sg*_sky[i0], z0=sg*_skz[i0];
				double x1=sg*_skx[i1], y1=sg*_sky[i1], z1=sg*_skz[i1];
				double x2=sg*_skx[i2], y2=sg*_sky[i2], z2=sg*_skz[i2];
				double shade = ModelPlacement.Shade(x0, y0, z0, x1, y1, z1, x2, y2, z2, lx, ly, lz);
				scene.ObjAddTriTex(target,
					x0,y0,z0, pr.Uv[i0*2], pr.Uv[i0*2+1],
					x1,y1,z1, pr.Uv[i1*2], pr.Uv[i1*2+1],
					x2,y2,z2, pr.Uv[i2*2], pr.Uv[i2*2+1],
					texId, shade);
			}
		}

		// ── joints: the skin's joints as points (ragdolls) ──────────────────────────────────
		// joint j's nearest ancestor that is a joint (-1 none), its child joints, and every joint with its parent first
		private int[]? _jointParent, _jointOf; private int[][]? _jointKids; private int[]? _jointOrder;
		private double[][]? _turns;   // of each joint of skin 0, for the other skins
		private double[] _jq = Array.Empty<double>(), _jp = Array.Empty<double>(), _jrot = Array.Empty<double>();
		private readonly double[] _jm = new double[16], _jt = new double[16], _ja = new double[9];
		// add joint k's offset from joint j (rest to now, weight wt) to the fit matrix _ja (row-major: sum of now x rest)
		private void FitAdd(int j, int k, double wt) {
			double ax = _jq[k*3] - _jq[j*3], ay = _jq[k*3+1] - _jq[j*3+1], az = _jq[k*3+2] - _jq[j*3+2];
			double bx = _jp[k*3] - _jp[j*3], by = _jp[k*3+1] - _jp[j*3+1], bz = _jp[k*3+2] - _jp[j*3+2];
			_ja[0] += wt*bx*ax; _ja[1] += wt*bx*ay; _ja[2] += wt*bx*az;
			_ja[3] += wt*by*ax; _ja[4] += wt*by*ay; _ja[5] += wt*by*az;
			_ja[6] += wt*bz*ax; _ja[7] += wt*bz*ay; _ja[8] += wt*bz*az;
		}
		private readonly double[] _jn = new double[16], _jv = new double[16];
		// the turn that best takes the rest offsets onto the offsets now (the fit matrix _ja), as the unit quaternion of
		// the largest eigenvalue of Horn's 4x4 matrix (Jacobi sweeps); (w0..w3) comes in as the guess, which a small pull
		// keeps when several turns fit as well (offsets on one line)
		private void FitQuat(ref double w0, ref double w1, ref double w2, ref double w3) {
			double Sxx = _ja[0], Syx = _ja[1], Szx = _ja[2], Sxy = _ja[3], Syy = _ja[4], Szy = _ja[5], Sxz = _ja[6], Syz = _ja[7], Szz = _ja[8];
			var n = _jn; var v = _jv;
			n[0] = Sxx + Syy + Szz; n[5] = Sxx - Syy - Szz; n[10] = -Sxx + Syy - Szz; n[15] = -Sxx - Syy + Szz;
			n[1] = n[4] = Syz - Szy; n[2] = n[8] = Szx - Sxz; n[3] = n[12] = Sxy - Syx;
			n[6] = n[9] = Sxy + Syx; n[7] = n[13] = Szx + Sxz; n[11] = n[14] = Syz + Szy;
			double scale = Math.Abs(Sxx) + Math.Abs(Syy) + Math.Abs(Szz) + Math.Abs(Sxy) + Math.Abs(Syx) + Math.Abs(Sxz) + Math.Abs(Szx) + Math.Abs(Syz) + Math.Abs(Szy);
			if (scale < 1e-12) return;
			double ql = Math.Sqrt(w0*w0 + w1*w1 + w2*w2 + w3*w3);
			if (ql > 1e-9) {
				for (int i = 0; i < 4; i++) v[i] = (i == 0 ? w0 : i == 1 ? w1 : i == 2 ? w2 : w3) / ql;
				double eps = 1e-3 * scale;
				for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) n[r*4+c] += eps * v[r] * v[c];
			}
			for (int i = 0; i < 16; i++) v[i] = (i % 5 == 0) ? 1 : 0;
			for (int sweep = 0; sweep < 12; sweep++) {
				double off = 0;
				for (int p = 0; p < 3; p++) for (int q = p + 1; q < 4; q++) off += n[p*4+q] * n[p*4+q];
				if (off < 1e-24 * scale * scale) break;
				for (int p = 0; p < 3; p++)
					for (int q = p + 1; q < 4; q++) {
						double apq = n[p*4+q];
						if (Math.Abs(apq) < 1e-30) continue;
						double th = (n[q*4+q] - n[p*4+p]) / (2 * apq);
						double t = Math.Sign(th) / (Math.Abs(th) + Math.Sqrt(th * th + 1));
						if (th == 0) t = 1;
						double c = 1 / Math.Sqrt(t * t + 1), s = t * c;
						for (int k = 0; k < 4; k++) {
							double akp = n[k*4+p], akq = n[k*4+q];
							n[k*4+p] = c * akp - s * akq; n[k*4+q] = s * akp + c * akq;
						}
						for (int k = 0; k < 4; k++) {
							double apk = n[p*4+k], aqk = n[q*4+k];
							n[p*4+k] = c * apk - s * aqk; n[q*4+k] = s * apk + c * aqk;
						}
						for (int k = 0; k < 4; k++) {
							double vkp = v[k*4+p], vkq = v[k*4+q];
							v[k*4+p] = c * vkp - s * vkq; v[k*4+q] = s * vkp + c * vkq;
						}
					}
			}
			int best = 0;
			for (int i = 1; i < 4; i++) if (n[i*5] > n[best*5]) best = i;
			double e0 = v[best], e1 = v[4+best], e2 = v[8+best], e3 = v[12+best];
			if (e0*w0 + e1*w1 + e2*w2 + e3*w3 < 0) { e0 = -e0; e1 = -e1; e2 = -e2; e3 = -e3; }
			w0 = e0; w1 = e1; w2 = e2; w3 = e3;
		}

		private void EnsureJoints() {
			if (_jointParent != null) return;
			int nj = _jointNodes.Length, nn = _nodes.Length;
			var jointOf = new int[nn];
			for (int i = 0; i < nn; i++) jointOf[i] = -1;
			for (int j = 0; j < nj; j++) { int nd = _jointNodes[j]; if (nd >= 0 && nd < nn && jointOf[nd] < 0) jointOf[nd] = j; }
			var par = new int[nj];
			var kids = new List<int>[nj];
			for (int j = 0; j < nj; j++) kids[j] = new List<int>();
			for (int j = 0; j < nj; j++) {
				int nd = _jointNodes[j], p = (nd >= 0 && nd < nn) ? _parent[nd] : -1, guard = 0;
				while (p >= 0 && jointOf[p] < 0 && guard++ < nn) p = _parent[p];
				par[j] = (p >= 0 && jointOf[p] >= 0 && jointOf[p] != j) ? jointOf[p] : -1;
				if (par[j] >= 0) kids[par[j]].Add(j);
			}
			var order = new List<int>(nj);
			var placed = new bool[nj];
			foreach (int nd in _order)
				for (int j = 0; j < nj; j++) if (_jointNodes[j] == nd && !placed[j]) { placed[j] = true; order.Add(j); }
			for (int j = 0; j < nj; j++) if (!placed[j]) order.Add(j);
			_jointKids = new int[nj][];
			for (int j = 0; j < nj; j++) _jointKids[j] = kids[j].ToArray();
			_jointOrder = order.ToArray();
			_jointOf = jointOf;
			_jointParent = par;
		}

		/// <summary>Number of skin joints (0 without a skin).</summary>
		public int JointCount() => _jointNodes.Length;
		/// <summary>The glTF node name of joint <paramref name="j"/> (0-based), or "".</summary>
		public string JointName(int j) {
			if (j < 0 || j >= _jointNodes.Length) return "";
			int nd = _jointNodes[j];
			return (nd >= 0 && nd < _nodeNames.Length) ? _nodeNames[nd] : "";
		}
		/// <summary>The joint that is joint <paramref name="j"/>'s nearest joint ancestor, or -1.</summary>
		public int JointParent(int j) {
			if (j < 0 || j >= _jointNodes.Length) return -1;
			EnsureJoints();
			return _jointParent![j];
		}
		/// <summary>Where joint <paramref name="j"/> is in model space (scale 1) at animation <paramref name="anim"/> and
		/// <paramref name="time"/> (-1: the bind pose).</summary>
		public (double x, double y, double z) JointPosition(int anim, double time, int j) {
			if (j < 0 || j >= _jointNodes.Length) return (0, 0, 0);
			if (anim < 0 || anim >= _anims.Count) { anim = -1; time = 0; }
			ComputeGlobals(anim, time);
			int nd = _jointNodes[j];
			if (nd < 0 || nd >= _global.Length) return (0, 0, 0);
			var g = _global[nd];
			return (g[12], g[13], g[14]);
		}

		private static double Num(object? v, double fallback) {
			double d = v switch { double dd => dd, long l => l, int i => i, float f => f, _ => fallback };
			return double.IsFinite(d) ? d : fallback;
		}

		/// <summary>Pose the model from where its joints are (ragdolls): <paramref name="pts"/> holds 3 numbers per joint
		/// (x, y, z in model space, joint order, 1-based), and the pose at <paramref name="anim"/>/<paramref name="time"/>
		/// is the rest it bends from. Each joint moves to its point and turns so its child joints sit on their points: with
		/// one child the bone turns by the shortest arc from its parent's turn, with several the turn that fits them best,
		/// and a joint without children turns with its parent. The triangles are rebuilt every call and the object is
		/// placed as Pose places it; the next Pose rebuilds them again. Without a skin it is Pose.</summary>
		public void PoseJoints(Lua3DScene scene, int objId, int anim, double time, NLua.LuaTable pts,
			double x, double y, double z, double yawDeg, double scale) {
			int nj = _jointNodes.Length;
			if (nj == 0 || pts == null) { Pose(scene, objId, anim, time, x, y, z, yawDeg, scale); return; }
			if (anim < 0 || anim >= _anims.Count) { anim = -1; time = 0; }
			Packs(scale);   // may pose the model at rest
			ComputeGlobals(anim, time);   // the rest: joint places in _global, rest bones in _bone
			EnsureJoints();
			if (_jq.Length < nj * 3) { _jq = new double[nj * 3]; _jp = new double[nj * 3]; _jrot = new double[nj * 4]; }
			for (int j = 0; j < nj; j++) {
				int nd = _jointNodes[j];
				var g = (nd >= 0 && nd < _global.Length) ? _global[nd] : null;
				double qx = g != null ? g[12] : 0, qy = g != null ? g[13] : 0, qz = g != null ? g[14] : 0;
				_jq[j*3] = qx; _jq[j*3+1] = qy; _jq[j*3+2] = qz;
				_jp[j*3] = Num(pts[j*3+1], qx); _jp[j*3+1] = Num(pts[j*3+2], qy); _jp[j*3+2] = Num(pts[j*3+3], qz);
			}
			var kids = _jointKids!; var par = _jointParent!;
			foreach (int j in _jointOrder!) {
				int p = par[j];
				double w0 = 1, w1 = 0, w2 = 0, w3 = 0;   // the turn as a quaternion (w, x, y, z)
				if (p >= 0) { w0 = _jrot[p*4]; w1 = _jrot[p*4+1]; w2 = _jrot[p*4+2]; w3 = _jrot[p*4+3]; }
				var ks = kids[j];
				if (ks.Length >= 1) {   // the first child's shortest arc (with several children, where the fit starts)
					int k = ks[0];
					double ax = _jq[k*3] - _jq[j*3], ay = _jq[k*3+1] - _jq[j*3+1], az = _jq[k*3+2] - _jq[j*3+2];
					QRot(w0, w1, w2, w3, ref ax, ref ay, ref az);
					double bx = _jp[k*3] - _jp[j*3], by = _jp[k*3+1] - _jp[j*3+1], bz = _jp[k*3+2] - _jp[j*3+2];
					Arc(ax, ay, az, bx, by, bz, out double a0, out double a1, out double a2, out double a3);
					QMul(a0, a1, a2, a3, w0, w1, w2, w3, out w0, out w1, out w2, out w3);
				}
				if (ks.Length > 1) {
					// the best fit turn of the children's offsets, with the grandchildren's and the parent's at half weight
					// (the grandchildren settle the turn when the children sit on one line)
					Array.Clear(_ja, 0, 9);
					if (p >= 0) FitAdd(j, p, 0.5);
					foreach (int k in ks) { FitAdd(j, k, 1.0); foreach (int k2 in kids[k]) FitAdd(j, k2, 0.5); }
					FitQuat(ref w0, ref w1, ref w2, ref w3);
				}
				double ql = Math.Sqrt(w0*w0 + w1*w1 + w2*w2 + w3*w3);
				if (ql < 1e-9) { w0 = 1; w1 = w2 = w3 = 0; } else { w0 /= ql; w1 /= ql; w2 /= ql; w3 /= ql; }
				_jrot[j*4] = w0; _jrot[j*4+1] = w1; _jrot[j*4+2] = w2; _jrot[j*4+3] = w3;
			}
			// a root with one child (the placement joint under a body) turns with that child, whose fit holds the twist
			foreach (int j in _jointOrder!)
				if (par[j] < 0 && kids[j].Length == 1) {
					int k = kids[j][0];
					for (int c = 0; c < 4; c++) _jrot[j*4+c] = _jrot[k*4+c];
				}
			var bone = _skins[0].Bone;
			if (_skins.Length > 1 && _turns == null) { _turns = new double[nj][]; for (int j = 0; j < nj; j++) _turns[j] = new double[16]; }
			for (int j = 0; j < nj; j++) {
				// bone = [R | P - R Q] times the rest bone (column-major 4x4)
				QMat(_jrot[j*4], _jrot[j*4+1], _jrot[j*4+2], _jrot[j*4+3], _jm);
				double r00=_jm[0], r01=_jm[1], r02=_jm[2], r10=_jm[3], r11=_jm[4], r12=_jm[5], r20=_jm[6], r21=_jm[7], r22=_jm[8];
				double Qx = _jq[j*3], Qy = _jq[j*3+1], Qz = _jq[j*3+2];
				var m = _jt;
				m[0]=r00; m[1]=r10; m[2]=r20; m[3]=0;
				m[4]=r01; m[5]=r11; m[6]=r21; m[7]=0;
				m[8]=r02; m[9]=r12; m[10]=r22; m[11]=0;
				m[12]=_jp[j*3]   - (r00*Qx + r01*Qy + r02*Qz);
				m[13]=_jp[j*3+1] - (r10*Qx + r11*Qy + r12*Qz);
				m[14]=_jp[j*3+2] - (r20*Qx + r21*Qy + r22*Qz);
				m[15]=1;
				if (_turns != null) Array.Copy(m, _turns[j], 16);
				Mul(m, bone[j], _jm);
				Array.Copy(_jm, bone[j], 16);
			}
			// other skins: the turn of the same node, else of its nearest ancestor in skin 0
			for (int s = 1; s < _skins.Length; s++)
				for (int j = 0; j < _skins[s].Joints.Length; j++) {
					int nd = _skins[s].Joints[j], guard = 0;
					while (nd >= 0 && _jointOf![nd] < 0 && guard++ < _parent.Length) nd = _parent[nd];
					if (nd < 0 || _jointOf![nd] < 0) continue;
					Mul(_turns![_jointOf[nd]], _skins[s].Bone[j], _jm);
					Array.Copy(_jm, _skins[s].Bone[j], 16);
				}

			// write every part with these bones, into the default object and each routed one
			PlacePose(scene, objId, x, y, z, yawDeg, scale);
		}

		// quaternion helpers (w, x, y, z)
		private static void QMul(double a0, double a1, double a2, double a3, double b0, double b1, double b2, double b3,
			out double o0, out double o1, out double o2, out double o3) {
			o0 = a0*b0 - a1*b1 - a2*b2 - a3*b3;
			o1 = a0*b1 + a1*b0 + a2*b3 - a3*b2;
			o2 = a0*b2 - a1*b3 + a2*b0 + a3*b1;
			o3 = a0*b3 + a1*b2 - a2*b1 + a3*b0;
		}
		private static void QRot(double w, double x, double y, double z, ref double vx, ref double vy, ref double vz) {
			double tx = 2 * (y*vz - z*vy), ty = 2 * (z*vx - x*vz), tz = 2 * (x*vy - y*vx);
			double nx = vx + w*tx + (y*tz - z*ty), ny = vy + w*ty + (z*tx - x*tz), nz = vz + w*tz + (x*ty - y*tx);
			vx = nx; vy = ny; vz = nz;
		}
		// row-major 3x3 rotation of a unit quaternion into m[0..8]
		private static void QMat(double w, double x, double y, double z, double[] m) {
			m[0] = 1 - 2*(y*y + z*z); m[1] = 2*(x*y - w*z);     m[2] = 2*(x*z + w*y);
			m[3] = 2*(x*y + w*z);     m[4] = 1 - 2*(x*x + z*z); m[5] = 2*(y*z - w*x);
			m[6] = 2*(x*z - w*y);     m[7] = 2*(y*z + w*x);     m[8] = 1 - 2*(x*x + y*y);
		}
		// the shortest-arc turn taking direction a to direction b (identity when either is zero)
		private static void Arc(double ax, double ay, double az, double bx, double by, double bz,
			out double w, out double x, out double y, out double z) {
			double la = Math.Sqrt(ax*ax + ay*ay + az*az), lb = Math.Sqrt(bx*bx + by*by + bz*bz);
			w = 1; x = y = z = 0;
			if (la < 1e-9 || lb < 1e-9) return;
			ax /= la; ay /= la; az /= la; bx /= lb; by /= lb; bz /= lb;
			double d = ax*bx + ay*by + az*bz;
			if (d < -0.999999) {   // opposite: half a turn about any axis square to a
				double px = Math.Abs(ax) < 0.9 ? 1 : 0, py = px == 1 ? 0 : 1;
				double cx = ay*0 - az*py, cy = az*px - ax*0, cz = ax*py - ay*px;
				double cl = Math.Sqrt(cx*cx + cy*cy + cz*cz);
				w = 0; x = cx / cl; y = cy / cl; z = cz / cl; return;
			}
			w = 1 + d; x = ay*bz - az*by; y = az*bx - ax*bz; z = ax*by - ay*bx;
			double l = Math.Sqrt(w*w + x*x + y*y + z*z);
			w /= l; x /= l; y /= l; z /= l;
		}

		// vertex normals of one primitive in MODEL space into _snx/_sny/_snz, placed the way TransformPrim places its
		// positions (skin blend or the node's matrix), unit length. Mirroring keeps them as they are: the renderers
		// take the face normal of mirrored corners unchanged too.
		private double[] _snx = Array.Empty<double>(), _sny = Array.Empty<double>(), _snz = Array.Empty<double>();
		private readonly double[] _vs = new double[12];
		// from: other directions than the normals, stride numbers apart
		private void TransformNormals(Prim pr, float[]? from = null, int stride = 3) {
			int nv = pr.Pos.Length / 3;
			if (_snx.Length < nv) { _snx = new double[nv]; _sny = new double[nv]; _snz = new double[nv]; }
			var nrm = from ?? NrmOf(pr);
			var bones = BoneOf(pr);
			bool skin = bones != null;
			double[]? g = (!skin && pr.Node >= 0 && pr.Node < _global.Length) ? _global[pr.Node] : null;
			for (int v = 0; v < nv; v++) {
				double nx = nrm[v*stride], ny = nrm[v*stride+1], nz = nrm[v*stride+2], ax, ay, az;
				if (skin) {
					ax = 0; ay = 0; az = 0;
					for (int k = 0; k < 4; k++) {
						double wgt = pr.Wt[v*4+k];
						if (wgt == 0) continue;
						int jb = pr.Jt[v*4+k];
						if (jb < 0 || jb >= bones!.Length) continue;
						var b = bones[jb];
						ax += wgt * (b[0]*nx + b[4]*ny + b[8]*nz);
						ay += wgt * (b[1]*nx + b[5]*ny + b[9]*nz);
						az += wgt * (b[2]*nx + b[6]*ny + b[10]*nz);
					}
				} else if (g != null) {
					ax = g[0]*nx + g[4]*ny + g[8]*nz;
					ay = g[1]*nx + g[5]*ny + g[9]*nz;
					az = g[2]*nx + g[6]*ny + g[10]*nz;
				} else { ax = nx; ay = ny; az = nz; }
				double l = Math.Sqrt(ax*ax + ay*ay + az*az);
				if (l > 1e-9) { ax /= l; ay /= l; az /= l; } else { ax = 0; ay = 1; az = 0; }
				_snx[v] = ax; _sny[v] = ay; _snz[v] = az;
			}
		}
		// corner v's shade (as the flat shade: 0.5 + 0.5·|n·l|) and normal into _vs at o
		private void CornerShade(int v, int o, double lx, double ly, double lz) {
			double nx = _snx[v], ny = _sny[v], nz = _snz[v];
			double nd = nx * lx + ny * ly + nz * lz; if (nd < 0) nd = -nd;
			_vs[o] = 0.5 + 0.5 * nd; _vs[o + 1] = nx; _vs[o + 2] = ny; _vs[o + 3] = nz;
		}

		// the objects one Emit writes (the default one, then each routed one once), and for each the placement matrices of
		// its parts in part order (_tgtFp; none when a part is skinned, its joints place it) and whether it keeps its triangles
		private readonly List<int> _tgt = new();
		private readonly List<List<double>> _tgtFp = new();
		private readonly List<bool> _tgtHasFp = new(), _tgtKeep = new();
		private int TargetIndex(int id) {
			for (int i = 0; i < _tgt.Count; i++) if (_tgt[i] == id) return i;
			return -1;
		}
		private int AddTarget(int id) {
			int i = TargetIndex(id);
			if (i >= 0) return i;
			i = _tgt.Count; _tgt.Add(id); _tgtHasFp.Add(true); _tgtKeep.Add(false);
			if (_tgtFp.Count <= i) _tgtFp.Add(new List<double>(32));
			_tgtFp[i].Clear();
			return i;
		}
		// needs ComputeGlobals for this pose first
		private void GatherTargets(int objId, int[]? route) {
			_tgt.Clear(); _tgtHasFp.Clear(); _tgtKeep.Clear();
			AddTarget(objId);
			for (int p = 0; p < _prims.Count; p++) {
				var pr = _prims[p];
				int i = AddTarget(route != null ? route[p] : objId);
				if (BoneOf(pr) != null || pr.Now != null) _tgtHasFp[i] = false;
				else if (pr.Node >= 0 && pr.Node < _global.Length) _tgtFp[i].AddRange(_global[pr.Node]);
			}
		}

		// ── OWM3d per-part API (parts = primitive instances) ────────────────────────────────
		public int PartCount() => _prims.Count;
		public int PartMaterial(int part) => (part >= 0 && part < _prims.Count) ? _prims[part].Mat : -1;
		public string MaterialName(int mat) => (mat >= 0 && mat < _matNames.Length) ? _matNames[mat] : "";
		public int MaterialCount() => _matRgb.Length;
		/// <summary>glTF emissiveFactor of a material (0,0,0 when none) — lets stages auto-mark glowing parts.</summary>
		public (double r, double g, double b) MaterialEmissive(int mat) {
			if (mat < 0 || mat >= _matEmissive.Length || _matEmissive[mat] == null) return (0, 0, 0);
			var e = _matEmissive[mat];
			return (e[0], e[1], e[2]);
		}
		/// <summary>A material as the file has it, null when out of range.</summary>
		public ModelMaterial? MaterialInfo(int mat) => mat >= 0 && mat < _imported.Length ? new(_imported[mat]) : null;
		/// <summary>The lamps of the file. They light nothing by themselves.</summary>
		public ModelLight[] Lights() => _lights;

		/// <summary>what a part has to be drawn with, null: as a part without maps.</summary>
		internal ImportedMaterial? PartImport(int part) {
			if (part < 0 || part >= _prims.Count || _prims[part].Mat is var m && (m < 0 || m >= _drawn.Length)) return null;
			return _imported[m].Needs(_options) || _options.VertexColor != "" && _prims[part].Col != null ? _drawn[m] : null;
		}
		/// <summary>read the image of a map again; null and a reason when that fails. Any thread.</summary>
		internal ImportedImage? ReadImage(int image, int maxSize, out string error) {
			error = "no such image";
			if (!_mapImages.TryGetValue(image, out var source)) return null;
			try { return ImportedImage.Read(source.Read(), maxSize, out error); }
			catch (Exception e) when (e is IOException or UnauthorizedAccessException) { error = e.Message; return null; }
		}

		/// <summary>Route a part's triangles into their own scene object on Pose (so the stage can set
		/// transparency/emissive/mirror flags on just that part). objId -1 clears the routing.</summary>
		public void SetPartObject(int part, int objId) {
			if (part < 0 || part >= _prims.Count) return;
			if (objId < 0) _partObj.Remove(part); else _partObj[part] = objId;
		}
		/// <summary>Drop ALL part→object routing. Models are file-cached (shared instances), so a world
		/// that used SetPartObject must clear the routing on unload — a new scene numbers its objects
		/// from 1 again, and stale routing would pour parts into unrelated new objects.</summary>
		public void ClearPartObjects() => _partObj.Clear();

		private (double, double, double, double, double, double)? _bounds;   // the bind pose never changes after load

		/// <summary>Model-space bind-pose AABB (for auto box colliders / placement bounds).</summary>
		public (double minX, double minY, double minZ, double maxX, double maxY, double maxZ) GetBounds() {
			if (_bounds is { } known) return known;
			ComputeGlobals(-1, 0);
			double mnx = double.MaxValue, mny = double.MaxValue, mnz = double.MaxValue;
			double mxx = double.MinValue, mxy = double.MinValue, mxz = double.MinValue;
			foreach (var pr in _prims) {
				TransformPrim(pr);
				int nv = pr.Pos.Length / 3;
				for (int v = 0; v < nv; v++) {
					if (_skx[v] < mnx) mnx = _skx[v]; if (_skx[v] > mxx) mxx = _skx[v];
					if (_sky[v] < mny) mny = _sky[v]; if (_sky[v] > mxy) mxy = _sky[v];
					if (_skz[v] < mnz) mnz = _skz[v]; if (_skz[v] > mxz) mxz = _skz[v];
				}
			}
			_bounds = mnx > mxx ? (0.0, 0.0, 0.0, 0.0, 0.0, 0.0) : (mnx, mny, mnz, mxx, mxy, mxz);   // all zero: no geometry
			return _bounds.Value;
		}

		/// <summary>Bake the bind-pose triangles, placed at the given world transform, into a
		/// <see cref="MeshCollider"/> (feed it to PhysicsWorld:AddMesh between BeginStatic/EndStatic).</summary>
		public void BuildCollider(MeshCollider mc, double x, double y, double z, double yawDeg, double scale) {
			if (mc == null) return;
			if (scale < 0) {   // a mirrored bake flips the winding → inward normals → broken collision
				System.Diagnostics.Trace.TraceWarning("GltfModel.BuildCollider: negative scale is not supported; using its magnitude.");
				scale = -scale;
			}
			ComputeGlobals(-1, 0);
			double yr = yawDeg * Math.PI / 180.0, c = Math.Cos(yr), s = Math.Sin(yr);
			double w0 = c * scale, w2 = -s * scale, w8 = s * scale, w10 = c * scale, w5 = scale;
			foreach (var pr in _prims) {
				TransformPrim(pr);
				int nv = pr.Pos.Length / 3;
				for (int v = 0; v < nv; v++) {
					double ax = _skx[v], ay = _sky[v], az = _skz[v];
					_skx[v] = w0*ax + w8*az + x;
					_sky[v] = w5*ay + y;
					_skz[v] = w2*ax + w10*az + z;
				}
				var idx = pr.Idx;
				for (int t = 0; t < idx.Length; t += 3) {
					int i0 = idx[t], i1 = idx[t+1], i2 = idx[t+2];
					mc.AddTri(_skx[i0], _sky[i0], _skz[i0],
					          _skx[i1], _sky[i1], _skz[i1],
					          _skx[i2], _sky[i2], _skz[i2]);
				}
			}
		}

		private double[] _skx = Array.Empty<double>(), _sky = Array.Empty<double>(), _skz = Array.Empty<double>();
		private readonly double[] _tT = new double[3], _tR = new double[4], _tS = new double[3];
		private void EnsureSkin(int n) { if (_skx.Length < n) { _skx = new double[n]; _sky = new double[n]; _skz = new double[n]; } }

		private void SampleNode(Anim a, int node, double time) {
			var list = a.ByNode[node];
			if (list == null) return;
			foreach (var ch in list) {
				var tm = ch.Times; var v = ch.Vals;
				int n = tm.Length, s = ch.Stride;
				double tt = time; if (!(tt >= tm[0])) tt = tm[0]; else if (tt > tm[n-1]) tt = tm[n-1];
				int i = KeyAt(tm, tt), j = Math.Min(i + 1, n - 1);
				double span = tm[j] - tm[i];
				double f = (span > 1e-9) ? (tt - tm[i]) / span : 0;
				var dst = ch.Path == 0 ? _tT : ch.Path == 1 ? _tR : _tS;
				if (ch.Interp == 1 || j == i) {      // STEP, or the last key: that key's value as is
					int b = (ch.Interp == 2 ? 3*i + 1 : i) * s;
					for (int k = 0; k < s; k++) dst[k] = v[b+k];
					if (ch.Path == 1) NormalizeQuat(_tR);
				} else if (ch.Interp == 2) {          // CUBICSPLINE: Hermite from key i's value and out-tangent to key j's in-tangent and value
					double f2 = f*f, f3 = f2*f;
					double h00 = 2*f3 - 3*f2 + 1, h10 = (f3 - 2*f2 + f) * span, h01 = 3*f2 - 2*f3, h11 = (f3 - f2) * span;
					int vi = (3*i + 1) * s, bi = (3*i + 2) * s, aj = 3*j * s, vj = (3*j + 1) * s;
					for (int k = 0; k < s; k++) dst[k] = h00*v[vi+k] + h10*v[bi+k] + h01*v[vj+k] + h11*v[aj+k];
					if (ch.Path == 1) NormalizeQuat(_tR);
				} else if (ch.Path == 1) {            // rotation quaternion (slerp)
					Slerp(v, i*s, j*s, f, _tR);
				} else {
					for (int k = 0; k < s; k++) dst[k] = v[i*s+k] + (v[j*s+k] - v[i*s+k]) * f;
				}
			}
		}

		// index of the last key at or before t (t already clamped to the keys' range)
		private static int KeyAt(double[] tm, double t) {
			int lo = 0, hi = tm.Length - 1;
			while (lo < hi) { int mid = (lo + hi + 1) >> 1; if (tm[mid] <= t) lo = mid; else hi = mid - 1; }
			return lo;
		}

		// ── math (column-major mat4 as double[16]) ──────────────────────────────────────────
		private static void TRS(double[] t, double[] r, double[] s, double[] m) {
			double x=r[0],y=r[1],z=r[2],w=r[3];
			double xx=x*x,yy=y*y,zz=z*z,xy=x*y,xz=x*z,yz=y*z,wx=w*x,wy=w*y,wz=w*z;
			m[0]=(1-2*(yy+zz))*s[0]; m[1]=(2*(xy+wz))*s[0];   m[2]=(2*(xz-wy))*s[0];   m[3]=0;
			m[4]=(2*(xy-wz))*s[1];   m[5]=(1-2*(xx+zz))*s[1]; m[6]=(2*(yz+wx))*s[1];   m[7]=0;
			m[8]=(2*(xz+wy))*s[2];   m[9]=(2*(yz-wx))*s[2];   m[10]=(1-2*(xx+yy))*s[2]; m[11]=0;
			m[12]=t[0]; m[13]=t[1]; m[14]=t[2]; m[15]=1;
		}
		private static void Mul(double[] a, double[] b, double[] o) {
			for (int col = 0; col < 4; col++)
				for (int row = 0; row < 4; row++)
					o[col*4+row] = a[row]*b[col*4] + a[4+row]*b[col*4+1] + a[8+row]*b[col*4+2] + a[12+row]*b[col*4+3];
		}
		private static void Slerp(float[] v, int i, int j, double f, double[] o) {
			double ax=v[i],ay=v[i+1],az=v[i+2],aw=v[i+3], bx=v[j],by=v[j+1],bz=v[j+2],bw=v[j+3];
			double d=ax*bx+ay*by+az*bz+aw*bw;
			if (d<0){bx=-bx;by=-by;bz=-bz;bw=-bw;d=-d;}
			double k0,k1;
			if (d>0.9995){k0=1-f;k1=f;} else {double th=Math.Acos(d),st=Math.Sin(th);k0=Math.Sin((1-f)*th)/st;k1=Math.Sin(f*th)/st;}
			o[0]=ax*k0+bx*k1;o[1]=ay*k0+by*k1;o[2]=az*k0+bz*k1;o[3]=aw*k0+bw*k1;
			double l=Math.Sqrt(o[0]*o[0]+o[1]*o[1]+o[2]*o[2]+o[3]*o[3]); if(l>1e-9){o[0]/=l;o[1]/=l;o[2]/=l;o[3]/=l;}
		}
		private static void NormalizeQuat(double[] q) {
			double l=Math.Sqrt(q[0]*q[0]+q[1]*q[1]+q[2]*q[2]+q[3]*q[3]); if(l>1e-9){q[0]/=l;q[1]/=l;q[2]/=l;q[3]/=l;}
		}
		// column-major TRS matrix → translation, rotation quaternion (x,y,z,w) and scale; a mirroring
		// matrix (negative determinant) keeps its mirror in the X scale
		private static void Decompose(double[] m, double[] t, double[] r, double[] s) {
			t[0]=m[12]; t[1]=m[13]; t[2]=m[14];
			double sx=Math.Sqrt(m[0]*m[0]+m[1]*m[1]+m[2]*m[2]), sy=Math.Sqrt(m[4]*m[4]+m[5]*m[5]+m[6]*m[6]), sz=Math.Sqrt(m[8]*m[8]+m[9]*m[9]+m[10]*m[10]);
			double det=m[0]*(m[5]*m[10]-m[9]*m[6]) - m[4]*(m[1]*m[10]-m[9]*m[2]) + m[8]*(m[1]*m[6]-m[5]*m[2]);
			if (det<0) sx=-sx;
			s[0]=sx; s[1]=sy; s[2]=sz;
			double ix=sx!=0?1/sx:0, iy=sy!=0?1/sy:0, iz=sz!=0?1/sz:0;
			// rotation matrix entries rRC (row R, column C)
			double r00=m[0]*ix, r10=m[1]*ix, r20=m[2]*ix, r01=m[4]*iy, r11=m[5]*iy, r21=m[6]*iy, r02=m[8]*iz, r12=m[9]*iz, r22=m[10]*iz;
			double tr=r00+r11+r22, qx, qy, qz, qw;
			if (tr>0) { double k=Math.Sqrt(tr+1)*2; qw=0.25*k; qx=(r21-r12)/k; qy=(r02-r20)/k; qz=(r10-r01)/k; }
			else if (r00>r11 && r00>r22) { double k=Math.Sqrt(1+r00-r11-r22)*2; qw=(r21-r12)/k; qx=0.25*k; qy=(r01+r10)/k; qz=(r02+r20)/k; }
			else if (r11>r22) { double k=Math.Sqrt(1+r11-r00-r22)*2; qw=(r02-r20)/k; qx=(r01+r10)/k; qy=0.25*k; qz=(r12+r21)/k; }
			else { double k=Math.Sqrt(1+r22-r00-r11)*2; qw=(r10-r01)/k; qx=(r02+r20)/k; qy=(r12+r21)/k; qz=0.25*k; }
			r[0]=qx; r[1]=qy; r[2]=qz; r[3]=qw;
			NormalizeQuat(r);
		}
		// nodes ordered so every parent comes before its children (glTF allows any array order); a
		// parent cycle is cut by making one of its nodes a root
		internal static int[] NodeOrder(int[] parent) {
			int n = parent.Length;
			var order = new List<int>(n);
			var state = new byte[n];   // 0 unvisited, 1 on the current chain, 2 placed
			var chain = new Stack<int>();
			for (int i = 0; i < n; i++) {
				int c = i;
				while (c >= 0 && state[c] == 0) { state[c] = 1; chain.Push(c); c = parent[c]; }
				if (c >= 0 && state[c] == 1) parent[chain.Peek()] = -1;
				while (chain.Count > 0) { int k = chain.Pop(); state[k] = 2; order.Add(k); }
			}
			return order.ToArray();
		}

		// ── GLB parsing ──────────────────────────────────────────────────────────────────────
		// FILE CACHE: Load returns one shared instance per file for the process lifetime. Reparsing the
		// same GLB on every map/stage load was the dominant memory leak: each reload re-decoded every
		// base-colour texture into new pixel buffers that the scene registry then kept forever.
		// Sharing is safe — geometry/anims are read-only after parse, Register() registers the file's
		// textures under the scene's block of ids for that file, and Pose targets
		// caller-supplied objects. The one shared MUTABLE bit is the SetPartObject routing map, which is
		// per-file now: clear it (ClearPartObjects) when a world unloads so stale object ids never route
		// parts into a rebuilt scene. CPU pixel buffers are kept so later scenes (model-icon previews)
		// can Register too — bounded at ≤ ~1 MB × the distinct files shipped.
		private static readonly Dictionary<string, GltfModel> _fileCache = new(StringComparer.OrdinalIgnoreCase);
		public static void PurgeFileCache() {
			lock (_fileCache) {
				_fileCache.Clear();
				_loading.Clear();
				lock (s_sharedPix) {
					s_sharedPix.Clear();
					GltfWarnings.Forget();
					s_sharedGates = new();
				}
			}
		}
		/// <summary>File cache readout (bytes); shared images counted once.</summary>
		internal static (int files, long geom, long pix) CacheStats() {
			long geom = 0, pix = 0; int n = 0;
			var seen = new HashSet<int[]>(System.Collections.Generic.ReferenceEqualityComparer.Instance);
			lock (_fileCache) {
				foreach (var g in _fileCache.Values) {
					n++;
					foreach (var p in g._prims)
						geom += ((long)p.Pos.Length + p.Uv.Length + (p.Wt?.Length ?? 0) + (p.Nrm?.Length ?? 0) + (p.Jt?.Length ?? 0) + p.Idx.Length
							+ (p.Set0?.Length ?? 0) + (p.Uv2?.Length ?? 0) + (p.Tan?.Length ?? 0) + (p.Col?.Length ?? 0)
							+ (p.Morphs?.Sum(m => (long)(m.Pos?.Length ?? 0) + (m.Nrm?.Length ?? 0) + (m.Tan?.Length ?? 0)) ?? 0)) * 4;
					if (g._matPix != null) foreach (var a in g._matPix) if (a != null && seen.Add(a)) pix += (long)a.Length * 4;
					foreach (var plan in g._lookPlans) foreach (var map in plan.Maps) pix += map.Picture.Bytes;
				}
			}
			return (n, geom, pix);
		}
		private static readonly Dictionary<string, System.Threading.Tasks.Task<GltfModel?>> _loading = new(StringComparer.OrdinalIgnoreCase);
		private static string CacheKey(string path) { try { return Path.GetFullPath(path); } catch { return path; } }
		private static string EntryKey(string file, ModelImagePlan? sizes, ModelOptions? options) => (sizes?.CacheKey(file) ?? file) + options?.Suffix;
		/// <summary>the file needs something this loader does not have.</summary>
		internal sealed class NeedsException : Exception { public NeedsException(string text) : base(text) { } }
		public static GltfModel Load(string path) => Load(path, null);
		internal static GltfModel Load(string path, ModelImagePlan? sizes, ModelOptions? options = null) {
			string file = CacheKey(path);
			string key = EntryKey(file, sizes, options);
			System.Threading.Tasks.Task<GltfModel?>? pending;
			lock (_fileCache) {
				if (_fileCache.TryGetValue(key, out var hit)) return hit;
				_loading.TryGetValue(key, out pending);
			}
			if (pending != null) {
				GltfModel? got = null;
				try { got = pending.Result; } catch (Exception) { }
				if (got != null) return got;
			}
			var fresh = LoadUncached(path, file, sizes: sizes, options: options);
			lock (_fileCache) _fileCache[key] = fresh;
			return fresh;
		}
		/// <summary>Worker-thread read into the cache. True when cached, being read or started.</summary>
		public static bool Preload(string path) => Preload(path, null);
		internal static bool Preload(string path, ModelImagePlan? sizes, TravelAllocations? travel = null, ModelOptions? options = null) {
			string file = CacheKey(path);
			string key = EntryKey(file, sizes, options);
			lock (_fileCache) {
				if (_fileCache.ContainsKey(key) || _loading.ContainsKey(key)) return true;
				// a new preload may reuse the key after a purge
				var gates = s_sharedGates;
				System.Threading.Tasks.Task<GltfModel?>? request = null;
				_loading[key] = request = System.Threading.Tasks.Task.Run<GltfModel?>(() => {
					GltfModel? m = null;
					long start = travel != null ? TravelAllocations.Now : 0;
					try { m = LoadUncached(path, file, gates: gates, sizes: sizes, options: options); }
					catch (Exception e) { System.Diagnostics.Trace.TraceWarning("MODEL preload failed: " + e.Message); }
					if (travel != null) System.Threading.Interlocked.Add(ref travel.Preloads, TravelAllocations.Now - start);
					lock (_fileCache) {
						if (gates == s_sharedGates && _loading.TryGetValue(key, out var active) && active == request) {
							_loading.Remove(key);
							if (m != null) _fileCache[key] = m;
						} else if (gates == s_sharedGates && m?._matShare != null) {
							// evicted while decoding, keep images reused by other files
							lock (s_sharedPix) for (int i = 0; i < m._matShare.Length; i++) {
								if (m._matShare[i] is not string image || !s_sharedPix.TryGetValue(image, out var entry)
									|| entry.pix.Length == 0 || entry.pix != m._matPix?[i]) continue;
								bool used = false;
								foreach (var model in _fileCache.Values)
									if (model._matPix != null && Array.IndexOf(model._matPix, entry.pix) >= 0) { used = true; break; }
								if (!used) s_sharedPix.Remove(image);
							}
						}
					}
					return m;
				});
			}
			return true;
		}
		/// <summary>0 = not cached, 1 = being read, 2 = cached.</summary>
		public static int CacheState(string path) => CacheState(path, null);
		internal static int CacheState(string path, ModelImagePlan? sizes, ModelOptions? options = null) {
			string file = CacheKey(path);
			string key = EntryKey(file, sizes, options);
			lock (_fileCache) return _fileCache.ContainsKey(key) ? 2 : _loading.ContainsKey(key) ? 1 : 0;
		}
		/// <summary>Drop a file and its unused shared images from the cache; scene textures stay.</summary>
		public static void Evict(string path) => Evict(path, null);
		internal static void Evict(string path, ModelImagePlan? sizes, ModelOptions? options = null) {
			string file = CacheKey(path);
			string key = EntryKey(file, sizes, options);
			lock (_fileCache) {
				_loading.Remove(key);
				if (!_fileCache.Remove(key)) return;
				var used = new HashSet<int[]>(System.Collections.Generic.ReferenceEqualityComparer.Instance);
				foreach (var g in _fileCache.Values)
					if (g._matPix != null) foreach (var a in g._matPix) if (a != null) used.Add(a);
				lock (s_sharedPix) {
					List<string>? dead = null;
					foreach (var kv in s_sharedPix) if (!used.Contains(kv.Value.pix)) (dead ??= new()).Add(kv.Key);
					if (dead != null) foreach (var k in dead) s_sharedPix.Remove(k);
				}
			}
		}
		/// <summary>Free this model's scene textures; delete its objects first. Register restores them.</summary>
		public void Unregister(Lua3DScene scene) { scene?.ModelUnregistered(_key); }
		internal static List<(long bytes, string file)> CachedImages() {
			var rows = new List<(long bytes, string file)>();
			var seen = new HashSet<int[]>();
			lock (_fileCache) foreach (var model in _fileCache.Values) {
				long size = 0;
				if (model._matPix != null) foreach (var a in model._matPix)
					if (a != null && seen.Add(a)) size += 4L * a.Length;
				if (size > 0) rows.Add((size, model._key));
			}
			rows.Sort((a, b) => b.bytes.CompareTo(a.bytes));
			return rows;
		}

		internal static void DropRegisteredPixels(Dictionary<string, int> ids, Lua3DScene scene) {
			lock (_fileCache) lock (s_sharedPix) {
				foreach (var model in _fileCache.Values) {
					if (model._matPix == null || model._matShare == null || (model._sizes == null && !scene.HasModel(model._key))) continue;
					for (int i = 0; i < model._matPix.Length; i++) {
						if (model._matShare[i] is not string k || !ids.TryGetValue(k, out int id)
							|| model._matPix[i] is not { Length: >= 16384 } || !scene.HoldsTexture(id, model._matTexW![i], model._matTexH![i])) continue;
						model._matPix[i] = s_handedOver;
						s_sharedPix[k] = (s_handedOver, model._matTexW[i], model._matTexH[i]);
					}
				}
			}
		}

		/// <summary>The caches forget these pixels, a scene that needs them reads the file again.</summary>
		internal static void HandOver(int[] pixels) {
			if (pixels.Length == 0) return;
			lock (_fileCache) lock (s_sharedPix) {
				foreach (var model in _fileCache.Values)
					for (int i = 0; i < (model._matPix?.Length ?? 0); i++) {
						if (!ReferenceEquals(model._matPix![i], pixels)) continue;
						model._matPix[i] = s_handedOver;
						if (model._matShare?[i] is string k) s_sharedPix[k] = (s_handedOver, model._matTexW![i], model._matTexH![i]);
					}
			}
		}

		/// <summary>Scene dropped a handed-over shared image: later reads decode it again.</summary>
		internal static void ForgetShared(string key) {
			lock (s_sharedPix) if (s_sharedPix.TryGetValue(key, out var e) && ReferenceEquals(e.pix, s_handedOver)) s_sharedPix.Remove(key);
		}

		internal sealed class MaterialBatch {
			private readonly Dictionary<string, (int[] pix, int w, int h)>? _images;

			private readonly bool _single;
			private readonly DecodeBuffers? _pool;
			private readonly TravelAllocations? _travel;
			internal MaterialBatch(bool share = false, bool single = false, DecodeBuffers? pool = null, TravelAllocations? travel = null) {
				_travel = travel;
				_pool = single ? pool : null;
				_single = single;
				if (share) _images = new();
			}
			private readonly Dictionary<string, int[][]?> _pixels = new(StringComparer.OrdinalIgnoreCase);

			public int[]? Read(string key, int material, ModelImagePlan? sizes = null) {
				if (!_pixels.TryGetValue(key, out var pixels)) {
					if (_images != null && _pixels.Count >= 8) _pixels.Clear();
					_pixels[key] = null;   // remember failed reads for this pass
					long start = _travel != null ? TravelAllocations.Now : 0;
					var (file, options) = ModelOptions.Split(key);
					_pixels[key] = pixels = LoadUncached(file, file, materialsOnly: true, restored: _images, sizes: sizes, only: _single ? material : -1, pool: _pool, options: options)._matPix;
					if (_travel != null) {
						long bytes = TravelAllocations.Now - start;
						_travel.Decoded(key, bytes);
					}
				}
				return pixels != null && material < pixels.Length ? pixels[material] : null;
			}
		}

		private void RereadPixels(bool compact, int material, ref GltfModel? restored) {
			try {
				if (!compact && _matShare != null)
					for (int m = 0; m < _matShare.Length; m++)
						if (_matShare[m] is string k && _matPix != null && ReferenceEquals(_matPix[m], s_handedOver)) ForgetShared(k);
				var fresh = restored ?? LoadUncached(_path.Length > 0 ? _path : _file, _file, materialsOnly: compact, restored: compact ? new() : null, sizes: _sizes, options: _options);
				if (compact) restored = fresh;
				if (fresh._matPix == null || _matPix == null) return;
				int end = compact ? material + 1 : _matPix.Length;
				for (int m = compact ? material : 0; m < end && m < fresh._matPix.Length; m++)
					if (ReferenceEquals(_matPix[m], s_handedOver) && fresh._matPix[m] != null && !ReferenceEquals(fresh._matPix[m], s_handedOver)) {
						_matPix[m] = fresh._matPix[m]; _matTexW![m] = fresh._matTexW![m]; _matTexH![m] = fresh._matTexH![m];
					}
			} catch (Exception e) { System.Diagnostics.Trace.TraceWarning("GltfModel: could not read the textures again: " + e.Message); }
		}
		// Coordinates are used exactly as the file stores them, with no axis flip and no winding change:
		// glTF's right-handed axes land as they are in the scene's left-handed camera basis (+X right,
		// +Y up, +Z forward at yaw 0).
		private static unsafe int[] PackMaterial(SkiaSharp.SKBitmap bitmap, DecodeBuffers? pool) {
			int w = bitmap.Width, h = bitmap.Height;
			var pixels = pool?.Rent(checked(w * h)) ?? new int[checked(w * h)];
			var info = new SkiaSharp.SKImageInfo(w, h, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Unpremul);
			using var view = bitmap.PeekPixels();
			fixed (int* ptr = pixels) {
				if (!view.ReadPixels(info, (IntPtr)ptr, info.RowBytes)) throw new InvalidDataException("material pixels");
			}
			for (int i = 0; i < pixels.Length; i++)
				pixels[i] = (pixels[i] & 0xffffff) | (pixels[i] < 0 ? 0 : int.MinValue);
			return pixels;
		}

		private static (string? json, long bin, int size) MaterialHeader(string path) {
			using var input = new BinaryReader(File.OpenRead(path));
			if (input.ReadUInt32() != 0x46546C67) return default;
			var file = input.BaseStream;
			file.Position = 12;
			string? json = null;
			long bin = 0;
			int size = 0;
			while (file.Position + 8 <= file.Length) {
				int length = input.ReadInt32();
				uint type = input.ReadUInt32();
				if (length < 0 || length > file.Length - file.Position) throw new InvalidDataException("invalid chunk");
				if (type == 0x4E4F534A) json = Encoding.UTF8.GetString(input.ReadBytes(length));
				else {
					if (type == 0x004E4942 && bin == 0) (bin, size) = (file.Position, length);
					file.Position += length;
				}
			}
			return (json ?? throw new InvalidDataException("missing json"), bin, size);
		}

		private static GltfModel LoadUncached(string path, string key, bool materialsOnly = false,
			Dictionary<string, (int[] pix, int w, int h)>? restored = null,
			System.Collections.Concurrent.ConcurrentDictionary<string, object>? gates = null, ModelImagePlan? sizes = null, int only = -1, DecodeBuffers? pool = null, ModelOptions? options = null) {
			gates ??= s_sharedGates;
			options ??= ModelOptions.None;
			var (json, bin, binSize) = only >= 0 ? MaterialHeader(path) : default;
			byte[] bytes = json == null ? File.ReadAllBytes(path) : [];
			byte[]? glbBin = null; long glbAt = 0;
			if (bytes.Length >= 12 && BitConverter.ToUInt32(bytes, 0) == 0x46546C67) {   // "glTF" → GLB
				int p = 12;
				while (p + 8 <= bytes.Length) {
					uint clen = BitConverter.ToUInt32(bytes, p); uint ctype = BitConverter.ToUInt32(bytes, p + 4); p += 8;
					if (clen > (uint)(bytes.Length - p)) break;
					if (ctype == 0x4E4F534A) json = Encoding.UTF8.GetString(bytes, p, (int)clen);          // JSON
					else if (ctype == 0x004E4942 && glbBin == null) { glbAt = p; glbBin = new byte[clen]; Array.Copy(bytes, p, glbBin, 0, (int)clen); } // BIN
					p += (int)clen;
				}
				if (json == null) throw new InvalidDataException("GLB without a JSON chunk");
			} else if (json == null) {
				int bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
				json = Encoding.UTF8.GetString(bytes, bom, bytes.Length - bom);
			}
			string dir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";

			var g = new GltfModel { _key = key + options.Suffix, _file = key, _path = path, _sizes = sizes, _options = options, _smooth = options.Smooth == true };
			using var doc = JsonDocument.Parse(json);
			var root = doc.RootElement;
			var dropped = materialsOnly ? null : new GltfWarnings();
			if (!materialsOnly) {
				var missing = GltfWarnings.List(root, "extensionsRequired").Select(e => e.ToString()).Where(e => !ImportedMaterial.Supported(e)).ToArray();
				if (missing.Length > 0) throw new NeedsException($"needs {string.Join(", ", missing)}, not supported");
			}
			var accs = root.GetProperty("accessors");
			var views = root.GetProperty("bufferViews");

			// buffers: the GLB's BIN chunk (a buffer without uri), or a file next to the model / a data URI
			root.TryGetProperty("buffers", out var bufsEl);
			var bufs = new Dictionary<int, byte[]>();
			byte[] Buf(int bi) {
				if (bufs.TryGetValue(bi, out var b)) return b;
				bool listed = bufsEl.ValueKind == JsonValueKind.Array && bi >= 0 && bi < bufsEl.GetArrayLength();
				if (listed && bufsEl[bi].TryGetProperty("uri", out var uriEl)) b = ReadUri(uriEl.GetString() ?? "", dir);
				else if (bi == 0 && glbBin != null) b = glbBin;
				else throw new InvalidDataException("glTF buffer " + bi + " has no data");
				bufs[bi] = b;
				return b;
			}
			// where accessor ai's elements are: data (null = no bufferView, all zeros), first byte, byte step
			// between elements (the view's byteStride for interleaved data), count, components, component type
			(byte[]? d, int off, int stride, int count, int comps, int ct, bool norm) Acc(int ai) {
				var a = accs[ai];
				int count = a.GetProperty("count").GetInt32();
				int ct = a.GetProperty("componentType").GetInt32();
				int comps = TypeComps(a.GetProperty("type").GetString() ?? "");
				bool norm = a.TryGetProperty("normalized", out var nEl) && nEl.ValueKind == JsonValueKind.True;
				if (!a.TryGetProperty("bufferView", out var bvEl))
					return count <= 1 << 24 ? (null, 0, 0, count, comps, ct, norm) : throw new InvalidDataException("glTF accessor " + ai + " has no data for " + count + " elements");
				var view = views[bvEl.GetInt32()];
				var d = Buf(view.TryGetProperty("buffer", out var bEl) ? bEl.GetInt32() : 0);
				int off = (view.TryGetProperty("byteOffset", out var vo) ? vo.GetInt32() : 0) + (a.TryGetProperty("byteOffset", out var ao) ? ao.GetInt32() : 0);
				int elem = CompSize(ct) * comps;
				int stride = view.TryGetProperty("byteStride", out var bs) && bs.GetInt32() > 0 ? bs.GetInt32() : elem;
				if (count > 0 && off + (long)stride * (count - 1) + elem > d.Length)
					throw new InvalidDataException("glTF accessor " + ai + " reads past the end of its buffer");
				return (d, off, stride, count, comps, ct, norm);
			}
			// replaced elements of accessor ai: their numbers, then data and first byte of the values, packed
			(int[] at, byte[] d, int off) Sparse(int ai, int count, int elem) {
				if (!accs[ai].TryGetProperty("sparse", out var sparse)) return (Array.Empty<int>(), Array.Empty<byte>(), 0);
				int n = sparse.GetProperty("count").GetInt32();
				(byte[] d, int off) Data(JsonElement e, int size) {
					var view = views[e.GetProperty("bufferView").GetInt32()];
					var d = Buf(GltfWarnings.Int(view, "buffer", 0));
					int off = GltfWarnings.Int(view, "byteOffset", 0) + GltfWarnings.Int(e, "byteOffset", 0);
					if (off + (long)n * size > d.Length) throw new InvalidDataException("glTF accessor " + ai + " reads past the end of its buffer");
					return (d, off);
				}
				var indices = sparse.GetProperty("indices");
				int type = indices.GetProperty("componentType").GetInt32();
				var (list, first) = Data(indices, CompSize(type));
				var at = new int[n];
				for (int i = 0; i < n; i++) {
					double v = Comp(list, first + i * CompSize(type), type, false);
					at[i] = v < count ? (int)v : throw new InvalidDataException("glTF accessor " + ai + " replaces an element it does not have");
				}
				var (values, start) = Data(sparse.GetProperty("values"), elem);
				return (at, values, start);
			}
			// `comps` floats per element whatever the stored type; normalized integers map to 0..1 / -1..1
			float[] ReadF(int ai, int comps) {
				var (d, off, stride, count, ac, ct, norm) = Acc(ai);
				var r = new float[count * comps];
				int cs = CompSize(ct), nc = Math.Min(comps, ac);
				if (d != null)
					for (int i = 0; i < count; i++)
						for (int k = 0; k < nc; k++) r[i * comps + k] = (float)Comp(d, off + i * stride + k * cs, ct, norm);
				var (at, sd, so) = Sparse(ai, count, cs * ac);
				for (int i = 0; i < at.Length; i++)
					for (int k = 0; k < nc; k++) r[at[i] * comps + k] = (float)Comp(sd, so + (i * ac + k) * cs, ct, norm);
				return r;
			}
			int[] ReadI(int ai) {
				var (d, off, stride, count, ac, ct, _) = Acc(ai);
				var r = new int[count * ac];
				int cs = CompSize(ct);
				if (d != null)
					for (int i = 0; i < count; i++)
						for (int k = 0; k < ac; k++) r[i * ac + k] = (int)Comp(d, off + i * stride + k * cs, ct, false);
				var (at, sd, so) = Sparse(ai, count, cs * ac);
				for (int i = 0; i < at.Length; i++)
					for (int k = 0; k < ac; k++) r[at[i] * ac + k] = (int)Comp(sd, so + (i * ac + k) * cs, ct, false);
				return r;
			}
			// data a model can do without: null when it is broken
			T? Spare<T>(Func<T?> read) where T : class {
				try { return read(); }
				catch (Exception e) when (e is not OutOfMemoryException) { System.Diagnostics.Trace.TraceWarning($"MODEL {Path.GetFileName(path)}: broken data left out: {e.Message}"); return null; }
			}
			// 8 bits per channel: colours as display values, data as stored. Null when all are white
			uint[]? ReadColour(int ai) {
				int comps = TypeComps(accs[ai].GetProperty("type").GetString() ?? "");
				var f = ReadF(ai, comps);
				if (comps < 3 || Array.TrueForAll(f, c => c >= 0.999f)) return null;
				bool data = options.VertexColor is "occlusion" or "data";
				var r = new uint[f.Length / comps];
				for (int i = 0; i < r.Length; i++)
					for (int k = 0; k < 4; k++) {
						double c = k < comps ? Math.Clamp(f[i * comps + k], 0, 1) : 1;
						if (!data && k < 3) c = c <= 0.0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055;
						r[i] |= (uint)Math.Round(c * 255) << (k * 8);
					}
				return r;
			}

			// materials → packed base colour, plus the base-colour TEXTURE when present (decoded once;
			// transparent texels become negative ints = the engine's cutout convention)
			if (root.TryGetProperty("materials", out var mats)) {
				int nm = mats.GetArrayLength();
				g._matRgb = new int[nm];
				g._originalBytes = new int[nm];
				g._matNames = new string[nm];
				g._matEmissive = new double[nm][];
				g._matPix = new int[nm][]; g._matTexW = new int[nm]; g._matTexH = new int[nm];
				g._matFilter = new string?[nm]; g._matShare = new string?[nm];
				if (!materialsOnly) g._imported = new ImportedMaterial[nm];
				var textures = new GltfTextures(root);
				for (int m = 0; m < nm; m++) {
					if (only >= 0 && only != m) continue;
					g._matNames[m] = mats[m].TryGetProperty("name", out var mnEl) ? (mnEl.GetString() ?? "") : "";
					if (mats[m].TryGetProperty("emissiveFactor", out var emEl) && emEl.GetArrayLength() >= 3)
						g._matEmissive[m] = new[] { emEl[0].GetDouble(), emEl[1].GetDouble(), emEl[2].GetDouble() };
					ImportedMaterial? im = null;
					if (!materialsOnly) {
						im = g._imported[m] = ImportedMaterial.Read(textures, mats[m], out int lost);
						im.Ask(mats[m], options);
						if (lost > 0) dropped!.Unread(lost);
					}
					int rgb = 0xC0C0C0; int texIdx = -1;
					if (mats[m].TryGetProperty("pbrMetallicRoughness", out var pbr)) {
						if (pbr.TryGetProperty("baseColorFactor", out var bc)) {
							int r = (int)(bc[0].GetDouble() * 255), gg = (int)(bc[1].GetDouble() * 255), b = (int)(bc[2].GetDouble() * 255);
							rgb = (Math.Clamp(r,0,255) << 16) | (Math.Clamp(gg,0,255) << 8) | Math.Clamp(b,0,255);
						}
						if (pbr.TryGetProperty("baseColorTexture", out var bct) && bct.TryGetProperty("index", out var bti))
							texIdx = bti.GetInt32();
					}
					g._matRgb[m] = rgb;
					if (texIdx >= 0 && root.TryGetProperty("images", out var imgsEl)) {
						int imgIdx = ImportedMaterial.ImageOf(textures, texIdx);
						if (imgIdx >= 0) {
							var img = imgsEl[imgIdx];
							try {
								byte[]? imgBytes = null;
								bool embedded = img.TryGetProperty("bufferView", out var ibv);
								string? imageFile = embedded ? sizes?.EmbeddedPath(path, imgIdx) : null;
								if (embedded && imageFile == null) {
									var view = views[ibv.GetInt32()];
									int buffer = view.TryGetProperty("buffer", out var ib) ? ib.GetInt32() : 0;
									int vOff = view.TryGetProperty("byteOffset", out var vo2) ? vo2.GetInt32() : 0;
									int vLen = view.GetProperty("byteLength").GetInt32();
									if (bin > 0 && buffer == 0 && !bufsEl[0].TryGetProperty("uri", out _)) {
										if (vOff < 0 || vLen < 0 || vLen > binSize - vOff) throw new InvalidDataException("image range");
										using var file = File.OpenRead(path);
										file.Position = bin + vOff;
										imgBytes = new byte[vLen];
										file.ReadExactly(imgBytes);
									} else {
										var src = Buf(buffer);
										imgBytes = new byte[vLen];
										Array.Copy(src, vOff, imgBytes, 0, vLen);
									}
								} else if (img.TryGetProperty("uri", out var iu)) {
									string uri = iu.GetString() ?? "";
									if ((pool != null || sizes?.StreamFiles == true || sizes?.Painted == true) && !uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) {
										imageFile = Path.GetFullPath(Path.Combine(dir, Uri.UnescapeDataString(uri)));
										if (sizes != null) imageFile = sizes.ImagePath(imageFile);
									} else imgBytes = ReadUri(uri, dir);
								}
								// cap huge textures (VRoid ships 2048²); 512² is plenty at chara scale
								// extras "maxSize" (16..4096), "filter": image shared by content
								int max = options.MaxSize; bool capped = max == 512; string? shareKey = null, hash = null; bool asked = embedded && imageFile != null || !capped;
								if (options.Filter != "") { g._matFilter![m] = options.Filter == "nearest" ? null : options.Filter; asked = true; }
								else if (options.Samplers) { g._matFilter![m] = SamplerFilter(textures, texIdx); asked = true; }
								if (mats[m].TryGetProperty("extras", out var ex) && ex.ValueKind == System.Text.Json.JsonValueKind.Object) {
									if (ex.TryGetProperty("maxSize", out var ms) && ms.ValueKind == System.Text.Json.JsonValueKind.Number) {
										max = Math.Clamp(ms.GetInt32(), 16, 4096); asked = true; capped = false;
									}
									if (ex.TryGetProperty("filter", out var fe) && fe.ValueKind == System.Text.Json.JsonValueKind.String
										&& (fe.GetString() ?? "") is "linear" or "mipmap" or "aniso" or "aniso2" or "aniso4" or "aniso8" or "aniso16") {
										g._matFilter![m] = fe.GetString(); asked = true;
									} else if (fe.ValueKind == System.Text.Json.JsonValueKind.String && fe.GetString() == "nearest") g._matFilter![m] = null;
								}
								if (imageFile != null && (sizes?.Contains(key) == true || asked && !materialsOnly)) {
									using var file = File.OpenRead(imageFile);
									hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file));
								}
								if (sizes != null && (imgBytes != null || imageFile != null) && sizes.Contains(key)) {
									asked = true;
									hash ??= Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(imgBytes!));
									int cap = sizes.Size(hash, max);
									if (cap < max) {
										using Stream stream = imageFile != null ? File.OpenRead(imageFile) : new MemoryStream(imgBytes!);
										using var codec = SkiaSharp.SKCodec.Create(stream);
										if (codec != null) {
											int w = codec.Info.Width, h = codec.Info.Height;
											int side = Math.Max(w, h);
											if (side > max) { w = Math.Max(1, w * max / side); h = Math.Max(1, h * max / side); }
											g._originalBytes[m] = w * h * 4;
											max = sizes.Size(hash, max, codec.Info.Width, codec.Info.Height);
										}
									}
								}
								if (asked && (imgBytes != null || hash != null) && (!materialsOnly || restored != null))
									shareKey = (hash ?? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(imgBytes!))) + ":" + max + ":" + g._matFilter![m];
								if (shareKey != null && options.Samplers && im?.Base is { } wraps && (WrapCode(wraps.WrapS), WrapCode(wraps.WrapT)) is var (wu, wv) && wu + wv > 0) shareKey += $":{wu}{wv}";
								g._matShare![m] = shareKey;
								bool read = true;
								lock (shareKey != null && restored == null ? gates.GetOrAdd(shareKey, _ => new object()) : new object()) {
								(int[] pix, int w, int h) kept = default;
								bool have = false;
								if (shareKey != null && restored != null) have = restored.TryGetValue(shareKey, out kept);
								else if (shareKey != null) lock (s_sharedPix) have = s_sharedPix.TryGetValue(shareKey, out kept);
								if (have) { g._matPix[m] = kept.pix!; g._matTexW[m] = kept.w; g._matTexH[m] = kept.h; }
								if (have && im != null) im.Holes = dropped!.Known(shareKey!, mats[m], capped);
								using var bmp = have ? null : Decode(imageFile, imgBytes, max);
								if (bmp != null) {
									int tw = bmp.Width, th = bmp.Height;
									if (capped && Math.Max(tw, th) > 512) dropped?.Scaled(tw, th);
									SkiaSharp.SKBitmap use = bmp;
									if (tw > max || th > max) {
										int nw = Math.Max(1, tw * max / Math.Max(tw, th)), nh = Math.Max(1, th * max / Math.Max(tw, th));
										use = bmp.Resize(new SkiaSharp.SKImageInfo(nw, nh), SkiaSharp.SKFilterQuality.Medium) ?? bmp;
										tw = use.Width; th = use.Height;
									}
									int[] px2;
									if ((pool != null || sizes?.StreamFiles == true) && BitConverter.IsLittleEndian) px2 = PackMaterial(use, pool);
									else {
										px2 = new int[tw * th];
										var cols = use.Pixels;
										for (int i = 0; i < px2.Length; i++) {
											var c2 = cols[i];
											int packed = (c2.Red << 16) | (c2.Green << 8) | c2.Blue;
											px2[i] = c2.Alpha < 128 ? (packed | unchecked((int)0x80000000)) : packed;
										}
									}
									g._matPix[m] = px2; g._matTexW[m] = tw; g._matTexH[m] = th;
									if (im != null) im.Holes = dropped!.Image(mats[m], px2, bmp.AlphaType == SkiaSharp.SKAlphaType.Opaque, shareKey, bmp.Width, bmp.Height);
									if (shareKey != null && restored != null) {
										if (restored.Count >= 32) restored.Clear();
										restored[shareKey] = (px2, tw, th);
									} else if (shareKey != null) lock (s_sharedPix) {
										if (gates == s_sharedGates) s_sharedPix[shareKey] = (px2, tw, th);
									}
									if (!ReferenceEquals(use, bmp)) use.Dispose();
								} else if (!have) read = false;
								}
								if (!read) { dropped?.Unread(); if (im != null) im.Base = null; }
							} catch (Exception e) { dropped?.Unread(); if (im != null) im.Base = null; System.Diagnostics.Trace.TraceWarning("GltfModel texture decode failed: " + e.Message); }
						}
					}
				}
			}

			if (materialsOnly) return g;

			// images of the other maps: where they are, read later
			ImageSource? SourceOf(int image) {
				var img = root.GetProperty("images")[image];
				if (!img.TryGetProperty("bufferView", out var at)) {
					string uri = img.TryGetProperty("uri", out var u) ? u.GetString() ?? "" : "";
					if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return new(null, 0, 0, ReadUri(uri, dir));
					string beside = Path.GetFullPath(Path.Combine(dir, Uri.UnescapeDataString(uri)));
					return File.Exists(beside) ? new(beside, 0, -1, null) : null;
				}
				var view = views[at.GetInt32()];
				int buffer = GltfWarnings.Int(view, "buffer", 0), off = GltfWarnings.Int(view, "byteOffset", 0), length = view.GetProperty("byteLength").GetInt32();
				if (off < 0 || length < 0 || (long)off + length > Buf(buffer).Length) return null;
				string? store = GltfWarnings.List(root, "buffers") is var all && buffer < all.Length && all[buffer].TryGetProperty("uri", out var bu) ? bu.GetString() : null;
				if (store == null) return new(Path.GetFullPath(path), glbAt + off, length, null);
				return store.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? new(null, 0, 0, Buf(buffer).AsSpan(off, length).ToArray())
					: new(Path.GetFullPath(Path.Combine(dir, Uri.UnescapeDataString(store))), off, length, null);
			}
			bool There(int image) {
				if (g._mapImages.ContainsKey(image)) return true;
				if (Spare(() => SourceOf(image)) is not { } source) return false;
				g._mapImages[image] = source;
				return true;
			}
			if (options.Maps) foreach (var im in g._imported) if (!im.Unlit && im.DropMaps(There) is > 0 and int gone) dropped!.Unread(gone);
			g._drawn = Array.ConvertAll(g._imported, m => m.Drawn(options));

			// meshes → primitive TEMPLATES (per mesh); instanced per referencing node below so static
			// glTF models (chairs, buildings — geometry placed via node TRS) come out assembled.
			// Those without indices come after all others, part numbers of older files stay
			var meshTemplates = new List<List<Prim>>(); var lateTemplates = new List<List<Prim>>();
			int repeats = 0, late = 0;
			if (root.TryGetProperty("meshes", out var meshes)) {
				foreach (var mesh in meshes.EnumerateArray()) {
					var list = new List<Prim>(); var loose = new List<Prim>();
					var still = Weights(mesh);
					foreach (var prim in mesh.GetProperty("primitives").EnumerateArray()) {
						var att = prim.GetProperty("attributes");
						if (!att.TryGetProperty("POSITION", out var posA)) continue;
						int mat = prim.TryGetProperty("material", out var mi) ? mi.GetInt32() : 0, mode = GltfWarnings.Int(prim, "mode", 4);
						bool indexed = prim.TryGetProperty("indices", out var idxA);
						if (mode is >= 0 and < 4) {   // points, lines: an empty part
							if (indexed) list.Add(new Prim { Pos = Array.Empty<float>(), Uv = Array.Empty<float>(), Wt = Array.Empty<float>(), Jt = Array.Empty<int>(), Idx = Array.Empty<int>(), Mat = mat });
							continue;
						}
						var pr = new Prim { Pos = ReadF(posA.GetInt32(), 3), Mat = mat };
						int nv = pr.Pos.Length / 3;
						// one value per vertex, or none
						float[]? Attr(JsonElement from, string name, int comps) =>
							from.TryGetProperty(name, out var a) && ReadF(a.GetInt32(), comps) is var f && f.Length == nv * comps ? f : null;
						float[]? Other(JsonElement from, string name, int comps) => Spare(() => Attr(from, name, comps));
						pr.Uv = Attr(att, "TEXCOORD_0", 2)!;
						pr.Wt = Attr(att, "WEIGHTS_0", 4)!;
						if (att.TryGetProperty("JOINTS_0", out var jA) && ReadI(jA.GetInt32()) is var joints && joints.Length == nv * 4) pr.Jt = joints;
						pr.Nrm = Attr(att, "NORMAL", 3);
						pr.Uv2 = Other(att, "TEXCOORD_1", 2);
						pr.Tan = pr.Nrm != null ? Other(att, "TANGENT", 4) : null;
						if (pr.Tan != null && !Tangents.Usable(pr.Tan)) pr.Tan = null;
						if (att.TryGetProperty("COLOR_0", out var cA) && Spare(() => ReadColour(cA.GetInt32())) is { } colour && colour.Length == nv) pr.Col = colour;
						if (indexed) pr.Idx = ReadI(idxA.GetInt32());
						else { pr.Idx = new int[nv]; for (int v = 0; v < nv; v++) pr.Idx[v] = v; late++; }
						if (mode is 5 or 6) pr.Idx = Triangles(pr.Idx, mode == 6);
						if (pr.Idx.Length % 3 != 0) Array.Resize(ref pr.Idx, pr.Idx.Length / 3 * 3);
						foreach (int v in pr.Idx) if ((uint)v >= (uint)nv) throw new InvalidDataException($"glTF primitive asks for vertex {v} of {nv}");
						if (pr.Uv == null) pr.Uv = new float[nv * 2];
						if (pr.Wt != null && pr.Jt != null && Other(att, "WEIGHTS_1", 4) is { } w1 && att.TryGetProperty("JOINTS_1", out var j1A)
							&& Spare(() => ReadI(j1A.GetInt32())) is { } j1 && j1.Length == nv * 4) StrongestFour(pr, w1, j1);
						if (pr.Wt == null) { pr.Wt = new float[nv * 4]; for (int v = 0; v < nv; v++) pr.Wt[v*4] = 1; }
						if (pr.Jt == null) pr.Jt = new int[nv * 4];
						if (GltfWarnings.List(prim, "targets") is { Length: > 0 } targets) {
							pr.Morphs = Array.ConvertAll(targets, d => new Morph { Pos = Other(d, "POSITION", 3), Nrm = Other(d, "NORMAL", 3), Tan = Other(d, "TANGENT", 3) });
							pr.MorphWeights = still ?? new float[targets.Length];
							pr.MorphNames = MorphNames(mesh, targets.Length);
						}
						if (mat >= 0 && mat < g._imported.Length) repeats = Math.Max(repeats, g.FitMaps(pr, g._drawn[mat], g._imported[mat].Needs(options) || options.VertexColor != "" && pr.Col != null));
						(indexed ? list : loose).Add(pr);
					}
					meshTemplates.Add(list); lateTemplates.Add(loose);
				}
			}
			if (late > 0) System.Diagnostics.Trace.TraceInformation($"MODEL {Path.GetFileName(path)}: {late} primitives without indices are parts now, numbered after the others");

			// nodes (+ which mesh/skin each node references, for the expansion below)
			int[] nodeMesh = Array.Empty<int>();
			int[] nodeSkin = Array.Empty<int>();
			var nodeWeights = new Dictionary<int, float[]>();
			if (root.TryGetProperty("nodes", out var nodesEl)) {
				int nc = nodesEl.GetArrayLength();
				g._nodes = new Node[nc]; g._parent = new int[nc]; g._nodeNames = new string[nc];
				nodeMesh = new int[nc]; nodeSkin = new int[nc];
				for (int i = 0; i < nc; i++) {
					var nd = nodesEl[i]; var node = new Node();
					if (nd.TryGetProperty("matrix", out var mx) && mx.GetArrayLength() == 16) {
						var m = new double[16];
						for (int k = 0; k < 16; k++) m[k] = mx[k].GetDouble();
						Decompose(m, node.T, node.R, node.S);
					}
					if (nd.TryGetProperty("translation", out var tt)) node.T = new[]{ tt[0].GetDouble(), tt[1].GetDouble(), tt[2].GetDouble() };
					if (nd.TryGetProperty("rotation", out var rr)) node.R = new[]{ rr[0].GetDouble(), rr[1].GetDouble(), rr[2].GetDouble(), rr[3].GetDouble() };
					if (nd.TryGetProperty("scale", out var ss)) node.S = new[]{ ss[0].GetDouble(), ss[1].GetDouble(), ss[2].GetDouble() };
					if (nd.TryGetProperty("children", out var ch)) {
						var c = new int[ch.GetArrayLength()];
						for (int k = 0; k < c.Length; k++) c[k] = ch[k].GetInt32();
						node.Children = c;
					}
					nodeMesh[i] = nd.TryGetProperty("mesh", out var nm2) ? nm2.GetInt32() : -1;
					nodeSkin[i] = GltfWarnings.Int(nd, "skin", -1);
					if (Weights(nd) is { } own) nodeWeights[i] = own;
					g._nodeNames[i] = nd.TryGetProperty("name", out var nnEl) && nnEl.ValueKind == JsonValueKind.String ? (nnEl.GetString() ?? "") : "";
					g._nodes[i] = node; g._parent[i] = -1;
				}
				for (int i = 0; i < nc; i++) foreach (var c in g._nodes[i].Children) if (c >= 0 && c < nc) g._parent[c] = i;
				g._order = NodeOrder(g._parent);
			}

			// skins; equal ones are one
			var skinAt = new List<int>(); var skinNames = new List<string>(); var skinList = new List<Skin>();
			Skin SkinOf(JsonElement joints, int matrices) {
				var skin = new Skin { Joints = joints.EnumerateArray().Select(j => j.GetInt32()).ToArray() };
				int nj = skin.Joints.Length;
				foreach (int j in skin.Joints) if ((uint)j >= (uint)g._nodes.Length) throw new InvalidDataException($"glTF skin asks for node {j} of {g._nodes.Length}");
				var ibmF = matrices >= 0 ? ReadF(matrices, 16) : null;
				if (ibmF != null && ibmF.Length < nj * 16) throw new InvalidDataException("glTF skin with too few matrices");
				skin.Ibm = new double[nj][]; skin.Bone = new double[nj][];
				for (int j = 0; j < nj; j++) {
					skin.Bone[j] = new double[16];
					var m = skin.Ibm[j] = new double[16];
					for (int k = 0; k < 16; k++) m[k] = ibmF != null ? ibmF[j*16+k] : k % 5 == 0 ? 1 : 0;   // not given: identity
				}
				return skin;
			}
			foreach (var sk in GltfWarnings.List(root, "skins")) {
				int matrices = GltfWarnings.Int(sk, "inverseBindMatrices", -1);
				var joints = sk.GetProperty("joints");
				string name = matrices + joints.GetRawText();
				int at = skinNames.IndexOf(name);
				if (at < 0 && (skinList.Count == 0 ? SkinOf(joints, matrices) : Spare(() => SkinOf(joints, matrices))) is { } skin) {
					at = skinList.Count; skinNames.Add(name); skinList.Add(skin);
				}
				skinAt.Add(Math.Max(0, at));   // broken: the first one
			}
			g._skins = skinList.ToArray();
			if (g._skins.Length > 0) g._jointNodes = g._skins[0].Joints;

			// expand node→mesh references into primitive instances (Node carries the placement TRS;
			// skinned nodes pose via joints instead, per the glTF spec). Models whose meshes aren't
			// referenced by any node (our legacy procedural generator) keep the old all-meshes behaviour.
			bool anyNodeMesh = Array.Exists(nodeMesh, m => m >= 0 && m < meshTemplates.Count);
			foreach (var templates in new[] { meshTemplates, lateTemplates }) {
				for (int i = 0; i < nodeMesh.Length; i++) {
					if (nodeMesh[i] < 0 || nodeMesh[i] >= templates.Count) continue;
					int skin = nodeSkin[i] < 0 ? -1 : nodeSkin[i] < skinAt.Count ? skinAt[nodeSkin[i]] : 0;
					foreach (var tpl in templates[nodeMesh[i]]) g._prims.Add(tpl.At(i, skin, nodeWeights.GetValueOrDefault(i)));
				}
				if (!anyNodeMesh) foreach (var list in templates) foreach (var tpl in list) g._prims.Add(tpl.At(-1, g._skins.Length > 0 ? 0 : -1, null));
			}

			// animations: translation/rotation/scale channels, grouped per node. Morph-target "weights"
			// channels are apart, by node.
			if (root.TryGetProperty("animations", out var animsEl)) {
				int nodeCount = g._nodes.Length;
				foreach (var an in animsEl.EnumerateArray()) {
					var a = new Anim { Name = an.TryGetProperty("name", out var nm) ? nm.GetString()! : "anim" };
					var byNode = new List<Channel>[nodeCount];
					var samplers = an.GetProperty("samplers");
					foreach (var chEl in an.GetProperty("channels").EnumerateArray()) {
						var tgt = chEl.GetProperty("target");
						if (!tgt.TryGetProperty("node", out var nodeEl)) continue;
						int si = chEl.GetProperty("sampler").GetInt32();
						var samp = samplers[si];
						var inF = ReadF(samp.GetProperty("input").GetInt32(), 1);
						for (int k = 0; k < inF.Length; k++) if (inF[k] > a.Dur) a.Dur = inF[k];
						string? pathS = tgt.GetProperty("path").GetString();
						int pth = pathS == "translation" ? 0 : pathS == "rotation" ? 1 : pathS == "scale" ? 2 : -1;
						int node = nodeEl.GetInt32();
						string? interpS = samp.TryGetProperty("interpolation", out var ipEl) ? ipEl.GetString() : "LINEAR";
						int interp = interpS == "STEP" ? 1 : interpS == "CUBICSPLINE" ? 2 : 0;
						if (pathS == "weights" && inF.Length > 0) {
							var keys = Spare(() => ReadF(samp.GetProperty("output").GetInt32(), 1)) ?? Array.Empty<float>();
							int targets = keys.Length / (inF.Length * (interp == 2 ? 3 : 1));
							if (targets > 0) (a.Morphs ??= new()).Add((node, new Channel { Path = 3, Stride = targets, Interp = interp, Times = Array.ConvertAll(inF, k => (double)k), Vals = keys }));
						}
						if (pth < 0 || node < 0 || node >= nodeCount || inF.Length == 0) continue;
						int stride = pth == 1 ? 4 : 3;
						var outF = ReadF(samp.GetProperty("output").GetInt32(), stride);
						if (outF.Length < inF.Length * stride * (interp == 2 ? 3 : 1)) continue;   // fewer values than keys
						var times = new double[inF.Length];
						for (int k = 0; k < inF.Length; k++) times[k] = inF[k];
						(byNode[node] ??= new List<Channel>()).Add(new Channel { Path = pth, Stride = stride, Interp = interp, Times = times, Vals = outF });
					}
					a.ByNode = new Channel[nodeCount][];
					for (int i = 0; i < nodeCount; i++) if (byNode[i] != null) a.ByNode[i] = byNode[i].ToArray();
					g._anims.Add(a);
				}
			}

			int nn = g._nodes.Length;
			g._local = new double[nn][]; g._global = new double[nn][];
			for (int i = 0; i < nn; i++) { g._local[i] = new double[16]; g._global[i] = new double[16]; }
			g.FindLights(root);
			try {
				g._warnings = dropped!.Finish(root, options, g._prims.Exists(p => p.Col != null), g.Tiles, m => g._imported[m].Needs(options), repeats);
				GltfWarnings.Log(key, g._warnings);
			} catch (Exception e) { System.Diagnostics.Trace.TraceWarning("GltfModel check failed: " + e.Message); }
			g.PlanLooks();
			return g;
		}

		// whether a primitive with this material reads outside its texture
		private bool Tiles(int material) => _prims.Exists(p => p.Mat == material && Array.Exists(p.Uv, c => c < -0.01f || c > 1.01f));

		private void FindLights(JsonElement root) {
			if (!GltfWarnings.Has(root, "extensions", JsonValueKind.Object, out var e) || !e.TryGetProperty("KHR_lights_punctual", out var ext)) return;
			if (_nodes.Length == 0) return;
			var kinds = GltfWarnings.List(ext, "lights"); var nodes = GltfWarnings.List(root, "nodes"); var found = new List<ModelLight>();
			ComputeGlobals(-1, 0);
			for (int i = 0; i < nodes.Length; i++)
				if (GltfWarnings.Has(nodes[i], "extensions", JsonValueKind.Object, out var ne) && ne.TryGetProperty("KHR_lights_punctual", out var use)
					&& GltfWarnings.Int(use, "light", -1) is >= 0 and int k && k < kinds.Length) found.Add(new(kinds[k], i, _nodeNames[i], _global[i]));
			_lights = found.ToArray();
		}

		private static string? SamplerFilter(GltfTextures file, int texture) =>
			file.SamplerOf(texture) is { } s ? ModelOptions.FilterOf(GltfWarnings.Int(s, "magFilter", 0), GltfWarnings.Int(s, "minFilter", 0)) : "mipmap";
		private static float[]? Weights(JsonElement e) =>
			GltfWarnings.List(e, "weights") is { Length: > 0 } w && w.All(v => v.ValueKind == JsonValueKind.Number) ? Array.ConvertAll(w, v => (float)v.GetDouble()) : null;

		private static SkiaSharp.SKBitmap? Decode(string? file, byte[]? bytes, int max) {
			if (file != null && string.Equals(Path.GetExtension(file), ".ktx2", StringComparison.OrdinalIgnoreCase)) bytes = File.ReadAllBytes(file);
			else if (file != null) return SkiaSharp.SKBitmap.Decode(file);
			if (bytes == null || !Ktx2.Is(bytes)) return bytes != null ? SkiaSharp.SKBitmap.Decode(bytes) : null;
			var image = ImportedImage.Read(bytes, max, out string error);
			if (image?.Rgba == null) throw new InvalidDataException(image == null ? error : $"KTX2 {image.Blocks!.Format.Name}: no base colour texture yet");
			var bitmap = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(image.Width, image.Height, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Unpremul));
			Marshal.Copy(MemoryMarshal.Cast<uint, int>(image.Rgba).ToArray(), 0, bitmap.GetPixels(), image.Rgba.Length);
			return bitmap;
		}

		// strip or fan to a list; triangles with two equal corners go
		private static int[] Triangles(int[] idx, bool fan) {
			var list = new List<int>(Math.Max(0, idx.Length - 2) * 3);
			for (int i = 0; i + 2 < idx.Length; i++) {
				int a = fan ? idx[i + 1] : idx[i], b = fan ? idx[i + 2] : idx[i + 1 + i % 2], c = fan ? idx[0] : idx[i + 2 - i % 2];
				if (a == b || b == c || c == a) continue;
				list.Add(a); list.Add(b); list.Add(c);
			}
			return list.ToArray();
		}

		// the four largest of eight weights, scaled to sum 1
		private static void StrongestFour(Prim pr, float[] w1, int[] j1) {
			var w = new float[8]; var j = new int[8];
			for (int v = 0; v * 4 < pr.Wt.Length; v++) {
				for (int k = 0; k < 4; k++) { w[k] = pr.Wt[v*4+k]; j[k] = pr.Jt[v*4+k]; w[k+4] = w1[v*4+k]; j[k+4] = j1[v*4+k]; }
				float sum = 0;
				for (int k = 0; k < 4; k++) {
					int best = k;
					for (int i = k + 1; i < 8; i++) if (w[i] > w[best]) best = i;
					(w[k], w[best]) = (w[best], w[k]); (j[k], j[best]) = (j[best], j[k]);
					sum += w[k];
				}
				for (int k = 0; k < 4; k++) { pr.Wt[v*4+k] = sum > 0 ? w[k] / sum : w[k]; pr.Jt[v*4+k] = j[k]; }
			}
		}

		// uv of the base texture, tangents for a normal map. Returns the repeats of a uv that leaves room for a second set
		private int FitMaps(Prim pr, ImportedMaterial im, bool own) {
			float[] Set(ImportedMap map) => map.TexCoord == 1 && pr.Uv2 != null ? pr.Uv2 : pr.Set0 ?? pr.Uv;
			if (im.Base is { } b && (b.Moves || b.TexCoord == 1 && pr.Uv2 != null)) {
				var set = Set(b);
				if (own) pr.Set0 = pr.Uv;
				pr.Uv = b.Moves ? b.Apply(set) : set;
			}
			if (!own) return 0;
			if (im.Normal is { } normal && pr.Idx.Length > 0) {
				if (pr.Nrm == null) FaceNormals(pr);
				if (pr.Tan == null) MakeTangents(pr, normal.Moves ? normal.Apply(Set(normal)) : Set(normal));
			}
			if (pr.Uv2 == null || !im.Maps().Append(im.Base).Any(m => m?.TexCoord == 1)) return 0;
			float range = 0;
			for (int a = 0; a < 2 && pr.Uv.Length > 1; a++) {
				float lo = float.MaxValue, hi = float.MinValue;
				for (int i = a; i < pr.Uv.Length; i += 2) { lo = Math.Min(lo, pr.Uv[i]); hi = Math.Max(hi, pr.Uv[i]); }
				range = Math.Max(range, hi - lo);
			}
			return float.IsFinite(range) ? (int)Math.Min(1e6, Math.Ceiling(range)) : 0;
		}

		// vertex v becomes a copy of vertex from[v]
		private static void Rebuild(Prim pr, int[] from, int[] index) {
			T[] Pick<T>(T[] a, int n) {
				var r = new T[from.Length * n];
				for (int v = 0; v < from.Length; v++) Array.Copy(a, from[v] * n, r, v * n, n);
				return r;
			}
			var uv = pr.Uv;
			pr.Uv = Pick(uv, 2);
			pr.Set0 = pr.Set0 != null ? Pick(pr.Set0, 2) : null;
			pr.Uv2 = pr.Uv2 == null ? null : ReferenceEquals(pr.Uv2, uv) ? pr.Uv : Pick(pr.Uv2, 2);
			pr.Pos = Pick(pr.Pos, 3); pr.Wt = Pick(pr.Wt, 4); pr.Jt = Pick(pr.Jt, 4);
			if (pr.Nrm != null) pr.Nrm = Pick(pr.Nrm, 3);
			if (pr.Tan != null) pr.Tan = Pick(pr.Tan, 4);
			if (pr.Col != null) pr.Col = Pick(pr.Col, 1);
			if (pr.Morphs != null)
				pr.Morphs = Array.ConvertAll(pr.Morphs, m => new Morph { Pos = m.Pos != null ? Pick(m.Pos, 3) : null, Nrm = m.Nrm != null ? Pick(m.Nrm, 3) : null, Tan = m.Tan != null ? Pick(m.Tan, 3) : null });
			pr.Idx = index;
		}

		// three vertices per triangle with its normal
		private static void FaceNormals(Prim pr) {
			var index = new int[pr.Idx.Length];
			for (int i = 0; i < index.Length; i++) index[i] = i;
			Rebuild(pr, pr.Idx, index);
			var p = pr.Pos; var n = pr.Nrm = new float[p.Length];
			for (int i = 0; i + 8 < p.Length; i += 9) {
				double ax = p[i+3] - p[i], ay = p[i+4] - p[i+1], az = p[i+5] - p[i+2], bx = p[i+6] - p[i], by = p[i+7] - p[i+1], bz = p[i+8] - p[i+2];
				double x = ay*bz - az*by, y = az*bx - ax*bz, z = ax*by - ay*bx, l = Math.Sqrt(x*x + y*y + z*z);
				if (l > 1e-20) { x /= l; y /= l; z /= l; } else { x = 0; y = 1; z = 0; }
				for (int k = 0; k < 9; k += 3) { n[i+k] = (float)x; n[i+k+1] = (float)y; n[i+k+2] = (float)z; }
			}
		}

		private static void MakeTangents(Prim pr, float[] uv) {
			var unit = new float[pr.Nrm!.Length]; var packed = new uint[unit.Length / 3];
			for (int i = 0; i < unit.Length; i += 3) {
				double x = pr.Nrm[i], y = pr.Nrm[i+1], z = pr.Nrm[i+2], l = Math.Sqrt(x*x + y*y + z*z);
				if (l > 1e-9) { x /= l; y /= l; z /= l; } else { x = 0; y = 1; z = 0; }
				unit[i] = (float)x; unit[i+1] = (float)y; unit[i+2] = (float)z;
				packed[i / 3] = VertexPack.Normal(unit[i], unit[i+1], unit[i+2]);
			}
			var corners = Tangents.Make(pr.Idx, pr.Pos, unit, uv);
			var (index, remap, _) = Tangents.Split(pr.Idx, packed, corners);
			Rebuild(pr, remap, index);
			pr.Tan = new float[remap.Length * 4];
			for (int v = 0; v < remap.Length; v++) pr.Tan[v*4] = pr.Tan[v*4+3] = 1;
			for (int c = index.Length - 1; c >= 0; c--) Array.Copy(corners, c * 4, pr.Tan, index[c] * 4, 4);
		}

		private static int TypeComps(string type) => type switch {
			"VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT2" => 4, "MAT3" => 9, "MAT4" => 16, _ => 1,
		};
		private static int CompSize(int ct) => ct == 5126 || ct == 5125 ? 4 : (ct == 5122 || ct == 5123 ? 2 : 1);
		// one stored component as a number; `norm` maps an integer type onto 0..1 (unsigned) or -1..1 (signed)
		private static double Comp(byte[] d, int p, int ct, bool norm) => ct switch {
			5126 => BitConverter.ToSingle(d, p),
			5121 => norm ? d[p] / 255.0 : d[p],
			5120 => norm ? Math.Max((sbyte)d[p] / 127.0, -1.0) : (sbyte)d[p],
			5123 => norm ? BitConverter.ToUInt16(d, p) / 65535.0 : BitConverter.ToUInt16(d, p),
			5122 => norm ? Math.Max(BitConverter.ToInt16(d, p) / 32767.0, -1.0) : BitConverter.ToInt16(d, p),
			5125 => BitConverter.ToUInt32(d, p),
			_ => throw new InvalidDataException("unknown glTF componentType " + ct),
		};
		// a .gltf buffer or image uri: a base64 data URI, or a percent-encoded path relative to the model file
		private static byte[] ReadUri(string uri, string dir) {
			if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) {
				int comma = uri.IndexOf(',');
				if (comma < 0 || !uri.Substring(0, comma).EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
					throw new InvalidDataException("glTF data URI is not base64");
				return Convert.FromBase64String(uri.Substring(comma + 1));
			}
			return File.ReadAllBytes(Path.Combine(dir, Uri.UnescapeDataString(uri)));
		}
	}
}
