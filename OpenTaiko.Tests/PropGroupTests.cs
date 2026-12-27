using System;
using System.Collections.Generic;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	public class PropGroupTests {
		private static SceneObject Prop(object model) => new SceneObject {
			Kind = 2, N = 13, Transform = new double[16],
			Pose = new PoseStamp { Anim = -1, Model = model, Version = 8 }, GeomVersion = 8
		};

		[Fact]
		public void BoundedGroupsVisitEachVisibleObjectOnce() {
			var models = new[] { new GltfModel(), new GltfModel() };
			var input = new List<SceneObject>();
			var groups = new GpuRasterizer.PropGroups();
			for (int i = 0; i < 107; i++) input.Add(Prop(models[i % 2]));
			groups.Gather(input);
			var seen = new HashSet<int>();
			int batches = 0;
			for (int i = 0; i < input.Count; i++) {
				if (groups.Links[i].joined) continue;
				batches++;
				int count = 0;
				for (int j = i; j >= 0; j = groups.Links[j].next) {
					Assert.True(seen.Add(j));
					Assert.Same(input[i].Pose!.Model, input[j].Pose!.Model);
					Assert.True(++count <= GpuRasterizer.PropGroups.Peers + 1);
				}
			}
			Assert.Equal(6, batches);
			Assert.Equal(input.Count, seen.Count);
			input.RemoveRange(1, input.Count - 1);
			groups.Gather(input);
			Assert.Equal((-1, false), groups.Links[0]);
		}

		[Fact]
		public void MovedPropsAndGrowingBoundsRefreshBothPasses() {
			using var scene = new Lua3DScene();
			int id = scene.NewObject();
			var o = scene._objects[id] = Prop(new object());
			o.HasBounds = true;
			o.MinX = -3; o.MaxX = 7; o.MinY = -2; o.MaxY = 1; o.MinZ = 2; o.MaxZ = 8;
			o.SetSphere();
			void Check(bool cached) {
				Assert.True(o.WorldSphere(out double u, out double v, out double w, out double a));
				Assert.True(GpuRasterizer.CullBounds(scene, o, out double x, out double y, out double z, out double b, out var box));
				Assert.Equal((u, v, w, a), (x, y, z, b));
				Assert.Equal(cached, box != null);
				if (box != null) Assert.Equal(GpuRasterizer.Extents(o), box.Half);
			}
			scene.PlaceModel(id, 1, 2, 3, 25, 2);
			Check(false);
			scene.SetPropBounds(true);
			for (int i = 0; i < 120; i++) {
				scene.PlaceModel(id, i, -i, i * 0.5, i * 3, 1 + i / 120.0);
				Check(true);
				Check(true);
				scene.ObjSetTransform16(id, 2, -3, 0, 5, -4, i, 0, 6, 0, 0, 1, 7, 0, 0, 0, 1);
				Check(true);
				o.MaxX += 0.01;
				o.SetSphere();
				Check(true);
			}
			o.Pose!.Anim = 0;
			Check(false);
			o.Pose.Anim = -1;
			o.SwayAmp = 1;
			Check(false);
			o.SwayAmp = 0;
			scene.ObjClearTransform(id);
			Check(false);
			scene.PlaceModel(id, 13, 7, 2, 12, 1);
			Check(true);
			scene.ObjSetBounds(id, -1, -1, -1, 1, 1, 1);
			Check(false);
		}

		[Fact]
		public void RoutePoseAndMaterialChangesRemainSeparate() {
			var model = new GltfModel();
			var groups = new GpuRasterizer.PropGroups();
			var pair = new List<SceneObject> { Prop(model), Prop(model) };
			pair[1].Transform![3] = 35;
			groups.Gather(pair);
			Assert.Equal((1, false), groups.Links[0]);
			Assert.True(groups.Links[1].joined);
			pair[1].Pose!.Yaw = 17;   // any turn
			groups.Gather(pair);
			Assert.Equal((1, false), groups.Links[0]);
			foreach (var mutate in new Action<SceneObject>[] {
				o => o.Pose!.Model = new GltfModel(), o => o.Pose!.Anim = 0,
				o => o.Pose!.Route = new[] { 1 },
				o => o.Pose!.Smooth = true, o => o.Pose!.Mirror = true,
				o => o.GeomVersion++, o => o.N++, o => o.VnOn = true, o => o.HasNormal = true,
				o => o.Pass = 1, o => o.AfterOpaque = true, o => o.Overlay = true, o => o.PostMask = 254,
				o => o.ScreenTex = true, o => o.FlatR = .5, o => o.A = 254, o => o.EmG = .2,
				o => o.UvWarp = .1, o => o.Tag = 2, o => o.TintB = .75, o => o.DepthBias = 1
			}) {
				pair[1] = Prop(model);
				mutate(pair[1]);
				groups.Gather(pair);
				Assert.Equal((-1, false), groups.Links[0]);
				Assert.Equal((-1, false), groups.Links[1]);
			}
		}
	}
}
