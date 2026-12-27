using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests {
	// the .bake format
	public sealed class BakeFileTests : IDisposable {
		private readonly string _dir = Directory.CreateTempSubdirectory("bake-file-").FullName;
		private string Name => Path.Combine(_dir, "room.bake");
		public void Dispose() => Directory.Delete(_dir, true);

		private static BakeData Sample(BakeFormat format, int layers = 2) {
			var random = new Random(7);
			byte[] Bytes(int n) { var b = new byte[n]; random.NextBytes(b); return b; }
			Vector3 V() => new(random.NextSingle() * 9 - 4, random.NextSingle(), -random.NextSingle());
			var d = new BakeData { Baker = 3, SunBaked = true };
			d.Settings = new() { Probes = true, TexelsPerUnit = 12.5, Glow = 2.5, MaxSize = 512, Samples = 64, Bounces = 2, Room = [0, 0, 0, 8, 3, 6], Boxes = [new(V(), V(), .75)] };
			d.Inputs = [new("objects", Bytes(16)), new("lights", Bytes(16))];
			for (int i = 0; i < 3; i++) {
				var o = new BakedObject { Place = new(.25f, .5f, i), Uv2 = i == 1 ? null : Enumerable.Range(0, 8).Select(_ => (ushort)random.Next(65536)).ToArray() };
				(o.Tag.Triangles, o.Tag.Min, o.Tag.Max, o.Tag.AreaNormal, o.Tag.Order) = (i + 1, V(), V(), V(), V());
				for (int k = 0; k < 12; k++) o.Tag.Place[k] = random.NextSingle();
				d.Objects.Add(o);
			}
			d.Lamps.Add(V()); d.Lamps.Add(V()); if (layers == 2) d.Shaded.Add(V());
			d.Probes.Add(new() { Min = V(), Step = V(), Nx = 2, Ny = 3, Nz = 2, Sh = Enumerable.Range(0, 144).Select(_ => (Half)random.NextSingle()).ToArray(), Valid = Bytes(12) });
			d.Images.Add(new() { Format = format, W = 12, H = 8, Layers = layers, Bytes = Bytes(12 * 8 * layers * (format == BakeFormat.Rgb9E5 ? 4 : 8)) });
			return d;
		}
		private BakeData? Read(out string error) {
			var d = BakeFile.ReadHead(Name, out error);
			return d != null && BakeFile.ReadPixels(Name, d, out error) ? d : null;
		}

		[Theory, InlineData(1, 1), InlineData(1, 2), InlineData(2, 1), InlineData(2, 2)]
		public void EveryNumberComesBack(int format, int layers) {
			var d = Sample((BakeFormat)format, layers);
			BakeFile.Write(Name, d);
			var r = Read(out string error);
			Assert.True(r != null, error);
			Assert.Equal((d.Baker, d.SunBaked), (r!.Baker, r.SunBaked));
			var (a, b) = (d.Settings, r.Settings);
			Assert.Equal((a.Lightmap, a.Probes, a.TexelsPerUnit, a.Glow, a.MaxSize, a.Samples, a.Bounces), (b.Lightmap, b.Probes, b.TexelsPerUnit, b.Glow, b.MaxSize, b.Samples, b.Bounces));
			Assert.Equal(a.Room, b.Room); Assert.Equal(a.Boxes, b.Boxes);
			Assert.Equal(d.Inputs.Select(k => k.Group), r.Inputs.Select(k => k.Group));
			for (int i = 0; i < d.Inputs.Length; i++) Assert.Equal(d.Inputs[i].Sum, r.Inputs[i].Sum);
			Assert.Equal(d.Objects.Count, r.Objects.Count);
			foreach (var (x, y) in d.Objects.Zip(r.Objects)) {
				Assert.Equal((x.Place, x.Tag.Triangles, x.Tag.Min, x.Tag.Max, x.Tag.AreaNormal, x.Tag.Order), (y.Place, y.Tag.Triangles, y.Tag.Min, y.Tag.Max, y.Tag.AreaNormal, y.Tag.Order));
				Assert.Equal(x.Tag.Place, y.Tag.Place); Assert.Equal(x.Uv2, y.Uv2);
			}
			Assert.Equal(d.Lamps, r.Lamps); Assert.Equal(d.Shaded, r.Shaded);
			var (p, q) = (d.Probes[0], r.Probes.Single());
			Assert.Equal((p.Min, p.Step, p.Nx, p.Ny, p.Nz), (q.Min, q.Step, q.Nx, q.Ny, q.Nz)); Assert.Equal(p.Sh, q.Sh); Assert.Equal(p.Valid, q.Valid);
			var (m, n) = (d.Images[0], r.Images.Single());
			Assert.Equal((m.Name, m.Format, m.W, m.H, m.Layers), (n.Name, n.Format, n.W, n.H, n.Layers)); Assert.Equal(m.Bytes, n.Bytes);
			// nothing about the time or the place it was made
			var once = File.ReadAllBytes(Name);
			BakeFile.Write(Name, d);
			Assert.Equal(once, File.ReadAllBytes(Name));
			Assert.False(File.Exists(Name + ".tmp"));
		}

		[Fact]
		public void DamagedFilesGiveAReason() {
			BakeFile.Write(Name, Sample(BakeFormat.Rgb9E5));
			var good = File.ReadAllBytes(Name);
			Assert.NotNull(Read(out _));
			void Broken(byte[] bytes, string what) {
				File.WriteAllBytes(Name, bytes);
				Assert.True(Read(out string error) == null, what);
				Assert.NotEqual("", error);
			}
			// all of the head, around the start of each part, some between
			var at = Enumerable.Range(0, 18).ToHashSet(); int end = 16 + BitConverter.ToInt32(good, 8);
			for (int p = 16; p < end; p += 8 + BitConverter.ToInt32(good, p + 4)) at.UnionWith([p - 1, p, p + 1, p + 4, p + 8, p + 9]);
			at.UnionWith([end - 1, end, end + 1, good.Length - 1]);
			for (int i = 100; i < good.Length; i += 61) at.Add(i);
			foreach (int i in at.Where(i => i < good.Length)) {
				Broken(good[..i], $"cut at {i}");
				var b = (byte[])good.Clone(); b[i] ^= 0x41;
				Broken(b, $"byte {i}");
			}
			File.WriteAllBytes(Name, good);
			Assert.NotNull(Read(out _));
			File.Delete(Name);
			Assert.Null(Read(out string gone));
			Assert.NotEqual("", gone);
		}

		// a head of any parts with the right checksum
		private void Parts(int version, params (string Name, byte[] Bytes)[] parts) {
			var all = parts.SelectMany(p => Encoding.ASCII.GetBytes(p.Name).Concat(BitConverter.GetBytes(p.Bytes.Length)).Concat(p.Bytes)).ToArray();
			File.WriteAllBytes(Name, Encoding.ASCII.GetBytes("OTBAKE").Concat(BitConverter.GetBytes((ushort)version)).Concat(BitConverter.GetBytes(all.Length)).Concat(BitConverter.GetBytes(BakeFile.Crc(all))).Concat(all).ToArray());
		}
		private static byte[] Raw(params object[] v) => v.SelectMany(x => x switch {
			byte b => new[] { b }, int i => BitConverter.GetBytes(i), double d => BitConverter.GetBytes(d), float f => BitConverter.GetBytes(f), string s => new[] { (byte)s.Length }.Concat(Encoding.ASCII.GetBytes(s)).ToArray(), _ => (byte[])x,
		}).ToArray();
		private static readonly byte[] Settings = Raw((byte)1, 1, 16.0, 1.0, 1024, 512, 3, 0), None = Raw(0);

		[Fact]
		public void UnknownPartsAreSkippedNewerFormatsRefused() {
			Parts(1, ("SETT", Settings), ("GLOW", new byte[37]), ("OBJS", None), ("IMGS", None));
			Assert.True(Read(out string error) != null, error);
			Parts(2, ("SETT", Settings), ("OBJS", None), ("IMGS", None));
			Assert.Null(Read(out error));
			Assert.Contains("format 2", error);
			Parts(1, ("SETT", Settings), ("IMGS", None));
			Assert.Null(Read(out error));
			Assert.Contains("OBJS", error);
		}

		[Fact]
		public void HugeNumbersTakeNoMemory() {
			void Refused(string part, byte[] bytes) {
				var parts = new[] { ("SETT", Settings), ("OBJS", None), ("IMGS", None) }.Where(p => p.Item1 != part).Append((part, bytes)).ToArray();
				Parts(1, parts);
				long before = GC.GetAllocatedBytesForCurrentThread();
				Assert.Null(Read(out string error));
				Assert.NotEqual("", error);
				Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1 << 20);
			}
			Refused("IMGS", Raw(1, "light", (byte)1, 2049, 8, 1, 0, 0));
			Refused("IMGS", Raw(1, "light", (byte)1, 8, -8, 1, 0, 0));
			Refused("IMGS", Raw(1, "light", (byte)1, 2048, 2048, 3, 0, 0));
			Refused("IMGS", Raw(1, "light", (byte)9, 8, 8, 1, 0, 0));
			Refused("IMGS", Raw(1, "light", (byte)1, 8, 8, 1, int.MaxValue, 0));
			Refused("IMGS", Raw(3, "a", (byte)2, 2048, 2048, 2, 0, 0, 0, 0, "b", (byte)2, 2048, 2048, 2, 0, 0, 0, 0, "c", (byte)2, 2048, 2048, 2, 0, 0, 0, 0));   // each fits, all do not
			Refused("IMGS", Raw(int.MaxValue));
			Refused("OBJS", Raw(int.MaxValue)); Refused("OBJS", Raw(-1));
			Refused("OBJS", Raw(1).Concat(new byte[112]).Concat(Raw(int.MaxValue)).ToArray());
			Refused("LAMP", Raw(1 << 28)); Refused("LAMP", Raw(1, float.NaN, 0f, 0f));
			foreach (var (x, y, z) in new[] { (0, 1, 1), (1 << 20, 1 << 20, 1 << 20), (65536, 65536, 1), (int.MaxValue, 1, 1), (-1, -1, 1) }) Refused("PROB", Raw(1, 0f, 0f, 0f, 1f, 1f, 1f, x, y, z));
		}

		[Fact]
		public void FailedWriteLeavesTheOldFile() {
			var d = Sample(BakeFormat.Rgb9E5);
			BakeFile.Write(Name, d);
			var old = File.ReadAllBytes(Name);
			d.Images[0].Bytes = null;
			Assert.ThrowsAny<Exception>(() => BakeFile.Write(Name, d));
			Assert.Equal(old, File.ReadAllBytes(Name));
			Directory.CreateDirectory(Name + ".tmp");   // the first file cannot be made
			Assert.ThrowsAny<Exception>(() => BakeFile.Write(Name, Sample(BakeFormat.Rgba16F)));
			Assert.Equal(old, File.ReadAllBytes(Name));
			Directory.Delete(Name + ".tmp");
		}

		[Fact]
		public void PixelsOfAnotherFileAreRefused() {
			BakeFile.Write(Name, Sample(BakeFormat.Rgb9E5));
			var head = BakeFile.ReadHead(Name, out _)!;
			var other = Sample(BakeFormat.Rgb9E5); other.Images[0].Bytes![5] ^= 1;
			BakeFile.Write(Name, other);
			Assert.False(BakeFile.ReadPixels(Name, head, out string error));
			Assert.Contains("changed", error);
			Assert.Null(head.Images[0].Bytes);
			Assert.NotEqual(BakeFile.SumOf(head), BakeFile.SumOf(BakeFile.ReadHead(Name, out _)!));
		}
	}
}
