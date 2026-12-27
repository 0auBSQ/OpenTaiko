using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace OpenTaiko {
	// .bake files, little endian: 16 bytes, parts, packed layers
	internal static class BakeFile {
		internal const int VERSION = 1, HEAD = 16, SUM = 16;   // SUM: bytes of one group's hash
		private const int SIDE = 2048, LAYERS = 3, PROBE_BYTES = 24;
		private const long PIXELS = 64L << 20;                 // bytes of all layers of a file, unpacked
		private static ReadOnlySpan<byte> Magic => "OTBAKE"u8;

		private readonly record struct Layer(long At, int Length, uint Sum);
		private sealed class Known { internal uint Sum; internal Layer[][] Layers = []; }
		private static readonly ConditionalWeakTable<BakeData, Known> s_known = new();
		/// <summary>Checksum of the head of its file, 0 when it was not read from one. Covers the pixels too.</summary>
		internal static uint SumOf(BakeData d) => s_known.TryGetValue(d, out var k) ? k.Sum : 0;

		private static int TexelBytes(BakeFormat f) => f switch { BakeFormat.Rgb9E5 => 4, BakeFormat.Rgba16F => 8, _ => throw Bad($"unknown picture format {(int)f}") };
		private static InvalidDataException Bad(string text) => new(text);
		private static bool Expected(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException;

		// ── write ──
		/// <summary>Replaces the file when all of it is written. Throws on a disk error, the old file then stays.</summary>
		internal static void Write(string file, BakeData d) {
			var layers = new List<byte[]>();
			var parts = Parts(d, layers);
			Span<byte> head = stackalloc byte[HEAD];
			Magic.CopyTo(head);
			BinaryPrimitives.WriteUInt16LittleEndian(head[6..], VERSION);
			BinaryPrimitives.WriteInt32LittleEndian(head[8..], parts.Length);
			BinaryPrimitives.WriteUInt32LittleEndian(head[12..], Crc(parts));
			Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
			string temp = file + ".tmp";
			try {
				using (var f = new FileStream(temp, FileMode.Create, FileAccess.Write)) {
					f.Write(head); f.Write(parts);
					foreach (var layer in layers) f.Write(layer);
					f.Flush(true);
				}
				File.Move(temp, file, true);
			} catch {
				try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
				throw;
			}
		}

		private static byte[] Parts(BakeData d, List<byte[]> layers) {
			var all = new MemoryStream();
			void Part(string name, Action<BinaryWriter> fill) {
				var part = new MemoryStream();
				using var w = new BinaryWriter(part, Encoding.UTF8, true);
				fill(w); w.Flush();
				all.Write(Encoding.ASCII.GetBytes(name));
				all.Write(BitConverter.GetBytes((int)part.Length));
				part.WriteTo(all);
			}
			var s = d.Settings;
			Part("SETT", w => {
				w.Write((byte)((s.Lightmap ? 1 : 0) | (s.Probes ? 2 : 0) | (s.Room != null ? 4 : 0) | (d.SunBaked ? 8 : 0)));
				w.Write(d.Baker); w.Write(s.TexelsPerUnit); w.Write(s.Glow); w.Write(s.MaxSize); w.Write(s.Samples); w.Write(s.Bounces);
				if (s.Room != null) foreach (double v in s.Room.AsSpan(0, 6)) w.Write(v);
				w.Write(s.Boxes.Length);
				foreach (var b in s.Boxes) { Put(w, b.Min); Put(w, b.Max); w.Write(b.Spacing); }
			});
			Part("HASH", w => {
				w.Write((ushort)d.Inputs.Length);
				foreach (var (group, sum) in d.Inputs) {
					if (sum.Length != SUM) throw Bad($"hash of {group}");
					var name = Encoding.UTF8.GetBytes(group);
					w.Write((byte)name.Length); w.Write(name); w.Write(sum);
				}
			});
			Part("OBJS", w => {
				w.Write(d.Objects.Count);
				foreach (var o in d.Objects) {
					var t = o.Tag;
					w.Write(t.Triangles); Put(w, t.Min); Put(w, t.Max); Put(w, t.AreaNormal); Put(w, t.Order);
					w.Write(MemoryMarshal.AsBytes(t.Place.AsSpan()));
					w.Write(o.Place.Scale); w.Write(o.Place.OffsetU); w.Write(o.Place.OffsetV);
					w.Write(o.Uv2?.Length ?? 0);
					if (o.Uv2 != null) w.Write(MemoryMarshal.AsBytes(o.Uv2.AsSpan()));
				}
			});
			Part("LAMP", w => { w.Write(d.Lamps.Count); foreach (var p in d.Lamps) Put(w, p); });
			if (d.Shaded.Count > 0) Part("SHAD", w => { w.Write(d.Shaded.Count); foreach (var p in d.Shaded) Put(w, p); });
			Part("PROB", w => {
				w.Write(d.Probes.Count);
				foreach (var b in d.Probes) {
					int n = b.Nx * b.Ny * b.Nz;
					if (b.Sh.Length != n * 12 || b.Valid.Length != n) throw Bad("probes do not fill their box");
					Put(w, b.Min); Put(w, b.Step); w.Write(b.Nx); w.Write(b.Ny); w.Write(b.Nz);
					w.Write(MemoryMarshal.AsBytes(b.Sh.AsSpan())); w.Write(b.Valid);
				}
			});
			Part("IMGS", w => {
				w.Write(d.Images.Count);
				foreach (var i in d.Images) {
					int layer = checked(i.W * i.H * TexelBytes(i.Format));
					if (i.Bytes == null || i.Bytes.LongLength != (long)layer * i.Layers) throw Bad($"picture '{i.Name}' has no pixels");
					var name = Encoding.UTF8.GetBytes(i.Name);
					w.Write((byte)name.Length); w.Write(name);
					w.Write((byte)i.Format); w.Write(i.W); w.Write(i.H); w.Write(i.Layers);
					for (int l = 0; l < i.Layers; l++) {
						var packed = Pack(i.Bytes.AsSpan(l * layer, layer), i.W, i.H);
						w.Write(packed.Length); w.Write(Crc(packed));
						layers.Add(packed);
					}
				}
			});
			return all.ToArray();
		}
		private static void Put(BinaryWriter w, Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }

		// one plane per byte of a texel, each value minus its left neighbour
		private static byte[] Pack(ReadOnlySpan<byte> px, int w, int h) {
			int size = px.Length / (w * h), k = 0; var planes = new byte[px.Length];
			for (int b = 0; b < size; b++) for (int y = 0; y < h; y++) {
				byte left = 0;
				for (int x = 0, i = y * w * size + b; x < w; x++, i += size) { planes[k++] = (byte)(px[i] - left); left = px[i]; }
			}
			var to = new MemoryStream();
			using (var z = new ZLibStream(to, CompressionLevel.Optimal, true)) z.Write(planes);
			return to.ToArray();
		}
		private static void Unpack(byte[] packed, Span<byte> px, int w, int h) {
			var planes = new byte[px.Length];
			using (var z = new ZLibStream(new MemoryStream(packed), CompressionMode.Decompress)) {
				if (z.ReadAtLeast(planes, planes.Length, false) < planes.Length || z.ReadByte() >= 0) throw Bad("a layer has another size");
			}
			int size = px.Length / (w * h), k = 0;
			for (int b = 0; b < size; b++) for (int y = 0; y < h; y++) {
				byte left = 0;
				for (int x = 0, i = y * w * size + b; x < w; x++, i += size) px[i] = left += planes[k++];
			}
		}

		// ── read ──
		private static FileStream Open(string file) => new(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

		/// <summary>All but the pixels. null and a reason when the file cannot be used.</summary>
		internal static BakeData? ReadHead(string file, out string error) {
			try {
				using var f = Open(file);
				error = "";
				return Head(f);
			} catch (Exception e) when (Expected(e)) { error = e.Message; return null; }
		}

		/// <summary>The pixels for a head read before. Any thread.</summary>
		internal static bool ReadPixels(string file, BakeData head, out string error) {
			try {
				using var f = Open(file);
				if (!s_known.TryGetValue(head, out var known)) throw Bad("its head was not read");
				Span<byte> start = stackalloc byte[HEAD];
				if (f.ReadAtLeast(start, HEAD, false) < HEAD || BinaryPrimitives.ReadUInt32LittleEndian(start[12..]) != known.Sum) throw Bad("changed on disk");
				var read = new byte[head.Images.Count][];
				for (int n = 0; n < read.Length; n++) {
					var i = head.Images[n]; int layer = i.W * i.H * TexelBytes(i.Format);
					var px = read[n] = new byte[layer * i.Layers];
					for (int l = 0; l < i.Layers; l++) {
						var (at, length, sum) = known.Layers[n][l];
						if (at + length > f.Length) throw Bad("the file is cut off");
						var packed = new byte[length];
						f.Position = at; f.ReadExactly(packed);
						if (Crc(packed) != sum) throw Bad("damaged");
						Unpack(packed, px.AsSpan(l * layer, layer), i.W, i.H);
					}
				}
				for (int n = 0; n < read.Length; n++) head.Images[n].Bytes = read[n];
				error = "";
				return true;
			} catch (Exception e) when (Expected(e)) { error = e.Message; return false; }
		}

		private static BakeData Head(FileStream f) {
			Span<byte> start = stackalloc byte[HEAD];
			if (f.ReadAtLeast(start, HEAD, false) < HEAD || !start[..6].SequenceEqual(Magic)) throw Bad("not a bake file");
			int version = BinaryPrimitives.ReadUInt16LittleEndian(start[6..]), length = BinaryPrimitives.ReadInt32LittleEndian(start[8..]);
			if (version != VERSION) throw Bad($"format {version}, this version reads {VERSION}");
			if (length < 0 || length > f.Length - HEAD) throw Bad("the file is cut off");
			var bytes = new byte[length];
			f.ReadExactly(bytes);
			uint sum = BinaryPrimitives.ReadUInt32LittleEndian(start[12..]);
			if (Crc(bytes) != sum) throw Bad("damaged");

			var d = new BakeData(); var layers = Array.Empty<Layer[]>();
			var parts = new Reader(bytes, 0, length); var found = new HashSet<string>();
			while (parts.Left > 0) {
				string name = Encoding.ASCII.GetString(parts.Take(4)); int size = parts.Int();
				var r = new Reader(bytes, parts.At, size); parts.Take(size);
				if (!found.Add(name)) throw Bad($"part {name} is there twice");
				switch (name) {
					case "SETT": Settings(ref r, d); break;
					case "HASH":
						d.Inputs = new BakeKey[BinaryPrimitives.ReadUInt16LittleEndian(r.Take(2))];
						for (int i = 0; i < d.Inputs.Length; i++) d.Inputs[i] = new(r.Name(), r.Take(SUM).ToArray());
						break;
					case "OBJS": Objects(ref r, d); break;
					case "LAMP": for (int i = r.Count(12); i > 0; i--) d.Lamps.Add(r.Point()); break;
					case "SHAD": for (int i = r.Count(12); i > 0; i--) d.Shaded.Add(r.Point()); break;
					case "PROB": Probes(ref r, d); break;
					case "IMGS": layers = Images(ref r, d, HEAD + (long)length, f.Length); break;
				}
			}
			foreach (string name in new[] { "SETT", "OBJS", "IMGS" }) if (!found.Contains(name)) throw Bad($"part {name} is missing");
			s_known.Add(d, new() { Sum = sum, Layers = layers });
			return d;
		}

		private static void Settings(ref Reader r, BakeData d) {
			var s = d.Settings; int flags = r.Take(1)[0];
			(s.Lightmap, s.Probes, d.SunBaked) = ((flags & 1) != 0, (flags & 2) != 0, (flags & 8) != 0);
			d.Baker = r.Int(); s.TexelsPerUnit = r.Double(); s.Glow = r.Double(); s.MaxSize = r.Int(); s.Samples = r.Int(); s.Bounces = r.Int();
			if ((flags & 4) != 0) { s.Room = new double[6]; for (int i = 0; i < 6; i++) s.Room[i] = r.Double(); }
			s.Boxes = new ProbeAsk[r.Count(32)];
			for (int i = 0; i < s.Boxes.Length; i++) s.Boxes[i] = new(r.Point(), r.Point(), r.Double());
		}
		private static void Objects(ref Reader r, BakeData d) {
			for (int left = r.Count(116); left > 0; left--) {
				var o = new BakedObject();
				var t = o.Tag;
				t.Triangles = r.Int(); t.Min = r.Point(); t.Max = r.Point(); t.AreaNormal = r.Point(); t.Order = r.Point();
				for (int i = 0; i < 12; i++) t.Place[i] = r.Float();
				o.Place = new(r.Float(), r.Float(), r.Float());
				if (r.Count(2) is > 0 and var n) o.Uv2 = MemoryMarshal.Cast<byte, ushort>(r.Take(n * 2)).ToArray();
				d.Objects.Add(o);
			}
		}
		private static void Probes(ref Reader r, BakeData d) {
			for (int left = r.Count(36); left > 0; left--) {
				var b = new ProbeBox { Min = r.Point(), Step = r.Point(), Nx = r.Int(), Ny = r.Int(), Nz = r.Int() };
				if (b.Nx < 1 || b.Ny < 1 || b.Nz < 1 || b.Nx > r.Left || b.Ny > r.Left || b.Nz > r.Left) throw Bad("a probe box has a wrong size");
				long n = (long)b.Nx * b.Ny;
				if (n > r.Left || (n *= b.Nz) * (PROBE_BYTES + 1) > r.Left) throw Bad("a probe box has a wrong size");
				b.Sh = MemoryMarshal.Cast<byte, Half>(r.Take((int)n * PROBE_BYTES)).ToArray();
				b.Valid = r.Take((int)n).ToArray();
				foreach (var v in b.Sh) if (!Half.IsFinite(v)) throw Bad("a probe is not a number");
				d.Probes.Add(b);
			}
		}
		private static Layer[][] Images(ref Reader r, BakeData d, long at, long end) {
			var all = new Layer[r.Count(14)][]; long pixels = 0;
			for (int n = 0; n < all.Length; n++) {
				var i = new BakeImage { Name = r.Name(), Format = (BakeFormat)r.Take(1)[0], W = r.Int(), H = r.Int(), Layers = r.Int() };
				int texel = TexelBytes(i.Format);
				if (i.W is < 1 or > SIDE || i.H is < 1 or > SIDE || i.Layers is < 1 or > LAYERS || (pixels += (long)i.W * i.H * i.Layers * texel) > PIXELS)
					throw Bad($"a picture of {i.W}x{i.H}x{i.Layers} is too large");
				all[n] = new Layer[i.Layers];
				for (int l = 0; l < i.Layers; l++) {
					int length = r.Int(); uint sum = (uint)r.Int();
					if (length < 0 || length > end - at) throw Bad("the file is cut off");
					all[n][l] = new(at, length, sum);
					at += length;
				}
				d.Images.Add(i);
			}
			return all;
		}

		// checks each length against what is left
		private ref struct Reader {
			private readonly ReadOnlySpan<byte> _b;
			internal int At; private readonly int _end;
			internal Reader(byte[] b, int at, int length) {
				if (length < 0 || length > b.Length - at) throw Bad("a part is cut off");
				_b = b; At = at; _end = at + length;
			}
			internal readonly int Left => _end - At;
			internal ReadOnlySpan<byte> Take(int n) {
				if (n < 0 || n > Left) throw Bad("a part is cut off");
				At += n;
				return _b.Slice(At - n, n);
			}
			internal int Int() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
			internal float Float() => BinaryPrimitives.ReadSingleLittleEndian(Take(4)) is var v && float.IsFinite(v) ? v : throw Bad("a value is not a number");
			internal double Double() => BinaryPrimitives.ReadDoubleLittleEndian(Take(8)) is var v && double.IsFinite(v) ? v : throw Bad("a value is not a number");
			internal Vector3 Point() => new(Float(), Float(), Float());
			internal string Name() => Encoding.UTF8.GetString(Take(Take(1)[0]));
			// size: least bytes of one item
			internal int Count(int size) => Int() is var n && n >= 0 && (long)n * size <= Left ? n : throw Bad("a count is wrong");
		}

		private static readonly uint[] s_crc = Enumerable.Range(0, 256).Select(i => {
			uint c = (uint)i;
			for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ c >> 1 : c >> 1;
			return c;
		}).ToArray();
		internal static uint Crc(ReadOnlySpan<byte> b) {
			uint c = uint.MaxValue;
			foreach (byte v in b) c = s_crc[(c ^ v) & 255] ^ c >> 8;
			return ~c;
		}
	}
}
