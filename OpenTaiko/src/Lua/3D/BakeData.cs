using System; using System.Collections.Generic; using System.Numerics;
namespace OpenTaiko {
	internal enum LightMode : byte { Baked, Mixed, Live }      // 0 = default of a lamp
	internal enum BakeFormat : byte { Rgb9E5 = 1, Rgba16F = 2 }
	internal sealed class BakeImage { internal string Name = "light"; internal BakeFormat Format = BakeFormat.Rgb9E5; internal int W, H, Layers; internal byte[]? Bytes; }
	// uv * Scale + offset = place on the page
	internal readonly record struct BakePlace(float Scale, float OffsetU, float OffsetV);
	// world shape of an object, compared with a tolerance. 100 bytes in the file
	internal sealed class BakeTag { internal int Triangles; internal Vector3 Min, Max, AreaNormal, Order; internal readonly float[] Place = new float[12]; }
	internal sealed class BakedObject { internal BakeTag Tag = new(); internal BakePlace Place; internal ushort[]? Uv2; internal int Id; }   // Id: only in a running job
	internal sealed class ProbeBox { internal Vector3 Min, Step; internal int Nx, Ny, Nz; internal Half[] Sh = []; internal byte[] Valid = []; }
	internal readonly record struct ProbeAsk(Vector3 Min, Vector3 Max, double Spacing);
	internal readonly record struct BakeKey(string Group, byte[] Sum);
	internal sealed class BakeSettings {
		internal bool Lightmap = true, Probes; internal int[]? Objects; internal ProbeAsk[] Boxes = [];
		internal double TexelsPerUnit = 16, Glow = 1; internal int MaxSize = 1024, Samples = 512, Bounces = 3; internal double[]? Room;
	}
	internal sealed class BakeData {
		internal BakeSettings Settings = new(); internal int Baker; internal bool SunBaked;
		internal BakeKey[] Inputs = []; internal readonly List<BakedObject> Objects = new(); internal readonly List<Vector3> Lamps = new();
		internal readonly List<Vector3> Shaded = new();   // up to 3 mixed lamps, the last layer of the page holds what they reach
		internal readonly List<ProbeBox> Probes = new(); internal readonly List<BakeImage> Images = new();
	}
	internal interface IBakeWork : IDisposable { bool Step(double ms); double Progress { get; } string Stage { get; } BakeData Result { get; } }
	// a file in a scene. Reading -> Read -> Sending -> Ready, or Failed
	internal enum BakeStage { Reading, Read, Sending, Ready, Failed }
	internal sealed class LoadedBake {
		internal string File = ""; internal BakeData Data = new(); internal volatile BakeStage Stage;
		internal Dictionary<int, int> Rows = new();      // object id -> index in Data.Objects
		internal Dictionary<int, int> Shapes = new();    // object id -> ShapeVersion when it was matched
		internal BakeShare? Share;                       // equal second uvs of its objects, one array each
		internal Action? Reread;                         // sets Reading, reads the pixels on a worker, then Read or Failed
	}
	internal sealed class BakedSpot { internal LoadedBake Bake = null!; internal BakePlace Place; internal ushort[]? Uv2; internal double[]? Transform; internal int GeomVersion; internal bool On; }
	public partial class Lua3DScene {
		internal readonly List<LoadedBake> _bakes = new();
		internal LoadedBake? _bakeShown;
		internal LightMode _sunMode = LightMode.Mixed; internal double _sunSize = 1;
		internal int _bakeRevision;                      // places or the shown bake changed
	}
}
