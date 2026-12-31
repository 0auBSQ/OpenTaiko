using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Silk.NET.OpenGLES;

namespace OpDk;

/// <summary>Linked programs on disk, one file each. Off until <see cref="Open"/>.</summary>
public static class ShaderCache {
	private const uint Magic = 0x3150534F;
	private const long MaxBytes = 96L << 20;
	private const int KeepDays = 60;

	private static string? _folder;

	public static bool Enabled => _folder != null;
	public static int Hits { get; private set; }
	public static int Misses { get; private set; }

	/// <summary>Use this folder from now on. Call after the graphics detection.</summary>
	public static void Open(string folder) {
		_folder = null;
		if (!GraphicsInfo.ProgramBinary) return;
		try {
			Directory.CreateDirectory(folder);
			_folder = folder;
			Task.Run(() => Trim(folder, MaxBytes, DateTime.UtcNow.AddDays(-KeepDays)));
		} catch (Exception e) {
			Trace.TraceWarning("Shader cache off: " + e.Message);
		}
	}

	public static void Close() => _folder = null;

	/// <summary>Name of a program's file: the sources, the GPU, its driver and the GL library.</summary>
	internal static string KeyOf((string Code, ShaderType Type)[] stages) {
		if (_folder == null) return "";
		var text = new StringBuilder();
		text.Append(GraphicsInfo.Vendor).Append('\n').Append(GraphicsInfo.Renderer).Append('\n').Append(GraphicsInfo.Version);
		foreach (var (code, type) in stages) text.Append('\0').Append((int)type).Append('\0').Append(code);
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
	}

	/// <summary>The stored program, or 0.</summary>
	internal static unsafe uint Load(string key) {
		if (_folder == null || key == "") return 0;
		string path = Path.Combine(_folder, key + ".bin");
		try {
			if (!File.Exists(path)) { Misses++; return 0; }
			byte[] data = File.ReadAllBytes(path);
			if (data.Length > 40 && BitConverter.ToUInt32(data, 0) == Magic && SHA256.HashData(data.AsSpan(40)).AsSpan().SequenceEqual(data.AsSpan(8, 32))) {
				var gl = Game.Gl;
				uint program = gl.CreateProgram();
				fixed (byte* p = &data[40]) gl.ProgramBinary(program, (GLEnum)BitConverter.ToUInt32(data, 4), p, (uint)(data.Length - 40));
				gl.GetProgram(program, ProgramPropertyARB.LinkStatus, out int linked);
				if (linked == (int)GLEnum.True) {
					Hits++;
					try { File.SetLastWriteTimeUtc(path, DateTime.UtcNow); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
					return program;
				}
				gl.DeleteProgram(program);
				while (gl.GetError() != GLEnum.NoError) { }   // a refused binary may leave an error
			}
			File.Delete(path);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
		Misses++;
		return 0;
	}

	internal static unsafe void Store(string key, uint program) {
		string? folder = _folder;
		if (folder == null || key == "") return;
		var gl = Game.Gl;
		gl.GetProgram(program, (ProgramPropertyARB)GLEnum.ProgramBinaryLength, out int length);
		if (length <= 0) return;
		var data = new byte[40 + length];
		uint written; GLEnum format;
		fixed (byte* p = &data[40]) gl.GetProgramBinary(program, (uint)length, &written, &format, p);
		if (gl.GetError() != GLEnum.NoError || written == 0) return;
		int size = 40 + (int)written;
		uint kind = (uint)format;
		Task.Run(() => {
			string part = Path.Combine(folder, key + "." + Environment.ProcessId + ".tmp");
			try {
				BitConverter.TryWriteBytes(data.AsSpan(0), Magic);
				BitConverter.TryWriteBytes(data.AsSpan(4), kind);
				SHA256.HashData(data.AsSpan(40, size - 40)).CopyTo(data, 8);
				using (var file = File.Create(part)) file.Write(data, 0, size);
				File.Move(part, Path.Combine(folder, key + ".bin"), true);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Delete(part); }
		});
	}

	private static void Delete(string path) {
		try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
	}

	/// <summary>Delete files last used before the given time, then the oldest ones above the size limit.</summary>
	internal static void Trim(string folder, long maxBytes, DateTime oldest) {
		try {
			long total = 0;
			foreach (var file in new DirectoryInfo(folder).GetFiles("*.bin").OrderByDescending(f => f.LastWriteTimeUtc)) {
				total += file.Length;
				if (total > maxBytes || file.LastWriteTimeUtc < oldest) Delete(file.FullName);
			}
			foreach (var file in new DirectoryInfo(folder).GetFiles("*.tmp"))
				if (file.LastWriteTimeUtc < DateTime.UtcNow.AddHours(-1)) Delete(file.FullName);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
	}
}
