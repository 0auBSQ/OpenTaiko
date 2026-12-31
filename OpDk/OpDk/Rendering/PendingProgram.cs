using Silk.NET.OpenGLES;

namespace OpDk;

/// <summary>A program being built. Poll <see cref="Ready"/>, then call <see cref="Finish"/>. GL thread only.</summary>
public sealed class PendingProgram : IDisposable {
	private const GLEnum CompletionStatus = (GLEnum)0x91B1;   // KHR_parallel_shader_compile

	private readonly (string Code, ShaderType Type)[] _stages;
	private readonly string _key;
	private uint[] _shaders = Array.Empty<uint>();
	private uint _program;
	private bool _loaded;   // came from the disk cache

	internal PendingProgram(params (string, ShaderType)[] stages) {
		_stages = stages;
		_key = ShaderCache.KeyOf(stages);
		_program = ShaderCache.Load(_key);
		_loaded = _program != 0;
		if (!_loaded) Start();
	}

	/// <summary>The program came from the disk cache.</summary>
	public bool FromCache => _loaded;

	private void Start() {
		var gl = Game.Gl;
		_shaders = new uint[_stages.Length];
		for (int i = 0; i < _stages.Length; i++) _shaders[i] = ShaderHelper.StartShader(_stages[i].Code, _stages[i].Type);
		_program = gl.CreateProgram();
		foreach (uint shader in _shaders) gl.AttachShader(_program, shader);
		if (ShaderCache.Enabled) gl.ProgramParameter(_program, ProgramParameterPName.BinaryRetrievableHint, 1);
		gl.LinkProgram(_program);
	}

	/// <summary>Finish will not wait. Always true without parallel compile support.</summary>
	public bool Ready {
		get {
			if (_loaded || _program == 0 || !GraphicsInfo.ParallelCompile) return true;
			Game.Gl.GetProgram(_program, CompletionStatus, out int done);
			return done != 0;
		}
	}

	/// <summary>The linked program, owned by the caller. Throws with the driver's log on an error.</summary>
	public uint Finish() {
		if (_program == 0) throw new InvalidOperationException("The program was already taken");
		var gl = Game.Gl;
		if (!_loaded) {
			gl.GetProgram(_program, ProgramPropertyARB.LinkStatus, out int linked);
			if (linked != (int)GLEnum.True) {
				string error = Error();
				Dispose();
				throw new Exception(error);
			}
			ShaderCache.Store(_key, _program);
			FreeShaders();
		}
		uint program = _program;
		_program = 0;
		return program;
	}

	private string Error() {
		for (int i = 0; i < _shaders.Length; i++) {
			Game.Gl.GetShader(_shaders[i], ShaderParameterName.CompileStatus, out int ok);
			if (ok != (int)GLEnum.True) return $"{_stages[i].Type} failed to compile:{Game.Gl.GetShaderInfoLog(_shaders[i])}";
		}
		return $"Program failed to link:{Game.Gl.GetProgramInfoLog(_program)}";
	}

	private void FreeShaders() {
		foreach (uint shader in _shaders) {
			if (_program != 0) Game.Gl.DetachShader(_program, shader);
			Game.Gl.DeleteShader(shader);
		}
		_shaders = Array.Empty<uint>();
	}

	public void Dispose() {
		FreeShaders();
		if (_program != 0) { Game.Gl.DeleteProgram(_program); _program = 0; }
	}
}
