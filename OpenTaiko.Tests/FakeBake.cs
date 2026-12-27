using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using OpenTaiko;

namespace OpenTaikoTests {
	// a job without rays: one page, the same light everywhere
	internal sealed class FakeBake : IBakeWork {
		private readonly int _steps; private readonly string? _error; private int _at;
		internal bool Disposed;
		internal FakeBake(Lua3DScene s, BakeSettings set, int steps = 4, string? error = null) { _steps = steps; _error = error; Result = Of(s, set); }
		public bool Step(double ms) {
			if (_error != null && _at > 0) throw new InvalidOperationException(_error);
			return ++_at >= _steps;
		}
		public double Progress => _at == 2 ? 0.1 : _at / (double)_steps;   // one value falls
		public string Stage => "tracing";
		public BakeData Result { get; }
		public void Dispose() => Disposed = true;

		internal static ushort[] Uv2(SceneObject o) => Enumerable.Range(0, o.N).SelectMany(_ => o.Kind == 2 ? new ushort[] { 0, 0, 0, 65535, 65535, 65535 } : new ushort[] { 0, 0, 0, 65535, 65535, 65535, 65535, 0 }).ToArray();

		internal static BakeData Of(Lua3DScene s, BakeSettings? set = null, int size = 8) {
			set ??= new();
			var d = new BakeData { Settings = set, Baker = RtBaker.BAKER };
			if (set.Lightmap) {
				foreach (var (id, o) in s._objects.Where(p => p.Value.Kind is >= 0 and <= 2 && set.Objects?.Contains(p.Key) != false))
					d.Objects.Add(new() { Id = id, Tag = BakeHash.Tag(o), Place = new(1, 0, 0), Uv2 = o.UsesMesh ? null : Uv2(o) });
				// 1 in each channel, as 9 bits with an exponent of 5
				d.Images.Add(new() { W = size, H = size, Layers = 1, Bytes = Enumerable.Repeat(BitConverter.GetBytes(256u | 256u << 9 | 256u << 18 | 16u << 27), size * size).SelectMany(b => b).ToArray() });
			}
			if (set.Probes) foreach (var b in set.Boxes)
				d.Probes.Add(new() { Min = b.Min, Step = b.Max - b.Min, Nx = 2, Ny = 2, Nz = 2, Sh = Enumerable.Repeat((Half)0.5, 96).ToArray(), Valid = Enumerable.Repeat((byte)1, 8).ToArray() });
			return d;
		}
	}
}
