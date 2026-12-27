using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using OpenTaiko;

namespace OpenTaikoTests {
	// bakes made in the test
	internal static class HandBake {
		// objects with the whole page each. direction null: one layer
		internal static LoadedBake Page(Lua3DScene s, Vector3 light, int[] ids, Vector3? direction = null, BakeFormat format = BakeFormat.Rgb9E5)
			=> Page(s, (x, _) => light, ids, direction, format);
		internal static LoadedBake Page(Lua3DScene s, Func<int, int, Vector3> light, int[] ids, Vector3? direction = null, BakeFormat format = BakeFormat.Rgb9E5, int size = 8) {
			var bake = new LoadedBake { File = "hand.bake", Stage = BakeStage.Read };
			foreach (int id in ids) {
				var o = s._objects[id];
				var one = new BakedObject { Id = id, Place = new(1, 0, 0) };
				one.Tag.Triangles = o.Kind == 2 ? o.N : o.N * 2;
				for (int i = 0; i < 12; i++) one.Tag.Place[i] = (float)(o.Transform?[i] ?? (i % 5 == 0 ? 1 : 0));
				if (!o.UsesMesh) one.Uv2 = Enumerable.Range(0, o.N).SelectMany(_ => o.Kind == 2 ? new ushort[] { 0, 0, 0, 65535, 65535, 65535 } : new ushort[] { 0, 0, 0, 65535, 65535, 65535, 65535, 0 }).ToArray();
				bake.Rows[id] = bake.Data.Objects.Count;
				bake.Data.Objects.Add(one);
			}
			var texels = new List<byte>();
			void Put(Vector3 c) {
				if (format == BakeFormat.Rgb9E5) texels.AddRange(BitConverter.GetBytes(Shared(c)));
				else foreach (float v in new[] { c.X, c.Y, c.Z, 1 }) texels.AddRange(BitConverter.GetBytes((Half)v));
			}
			for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) Put(light(x, y));
			if (direction is { } d) for (int i = 0; i < size * size; i++) Put(d * .5f + new Vector3(.5f));
			bake.Data.Images.Add(new() { Format = format, W = size, H = size, Layers = direction == null ? 1 : 2, Bytes = texels.ToArray() });
			return bake;
		}
		// the same light in every direction at every probe
		internal static ProbeBox Box(Vector3 min, Vector3 step, int nx, int ny, int nz, Func<int, Vector3> light) {
			var box = new ProbeBox { Min = min, Step = step, Nx = nx, Ny = ny, Nz = nz, Sh = new Half[nx * ny * nz * 12], Valid = Enumerable.Repeat((byte)1, nx * ny * nz).ToArray() };
			for (int i = 0; i < box.Valid.Length; i++) for (int c = 0; c < 3; c++) box.Sh[i * 12 + c * 4 + 3] = (Half)light(i)[c];
			return box;
		}
		internal static LoadedBake Probes(params ProbeBox[] boxes) {
			var bake = new LoadedBake { File = "hand.bake", Stage = BakeStage.Read };
			bake.Data.Probes.AddRange(boxes);
			return bake;
		}
		/// <summary>Shown at once, without a renderer.</summary>
		internal static LoadedBake Show(this Lua3DScene s, LoadedBake bake) {
			if (!s._bakes.Contains(bake)) s._bakes.Add(bake);
			bake.Stage = BakeStage.Ready;
			s.ShowBake(bake);
			return bake;
		}
		internal static void End(this Lua3DScene s, LoadedBake bake) { s._bakes.Remove(bake); s.HideBake(bake); }

		// three numbers of 9 bits with one exponent
		internal static uint Shared(Vector3 c) {
			float most = Math.Max(c.X, Math.Max(c.Y, c.Z));
			if (most <= 0) return 0;
			int e = Math.Clamp((int)Math.Floor(Math.Log2(most)) + 16, 0, 31);
			double unit = Math.Pow(2, e - 24);
			if (Math.Round(most / unit) > 511) unit = Math.Pow(2, ++e - 24);
			uint N(float v) => (uint)Math.Clamp(Math.Round(v / unit), 0, 511);
			return N(c.X) | N(c.Y) << 9 | N(c.Z) << 18 | (uint)e << 27;
		}
	}
}
