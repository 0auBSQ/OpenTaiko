using Silk.NET.OpenGLES;

namespace OpDk;

public static class ShaderHelper {
	public static uint CreateShader(string code, ShaderType shaderType) {
		uint shader = StartShader(code, shaderType);
		Game.Gl.GetShader(shader, ShaderParameterName.CompileStatus, out int status);
		if (status != (int)GLEnum.True) {
			string log = Game.Gl.GetShaderInfoLog(shader);
			Game.Gl.DeleteShader(shader);
			throw new Exception($"{shaderType} failed to compile:{log}");
		}
		return shader;
	}

	internal static uint StartShader(string code, ShaderType shaderType) {
		uint shader = Game.Gl.CreateShader(shaderType);
		Game.Gl.ShaderSource(shader, code);
		Game.Gl.CompileShader(shader);
		return shader;
	}

	public static uint CreateShaderProgram(uint vertexShader, uint fragmentShader) {
		uint program = Game.Gl.CreateProgram();

		Game.Gl.AttachShader(program, vertexShader);
		Game.Gl.AttachShader(program, fragmentShader);

		Game.Gl.LinkProgram(program);

		Game.Gl.GetProgram(program, ProgramPropertyARB.LinkStatus, out int linkStatus);

		if (linkStatus != (int)GLEnum.True) {
			string log = Game.Gl.GetProgramInfoLog(program);
			Game.Gl.DeleteProgram(program);
			throw new Exception($"Program failed to link:{log}");
		}

		Game.Gl.DetachShader(program, vertexShader);
		Game.Gl.DetachShader(program, fragmentShader);

		return program;
	}

	/// <summary>Start a program without waiting for the driver: see <see cref="PendingProgram"/>.</summary>
	public static PendingProgram BeginProgram(string vertexCode, string fragmentCode)
		=> new((vertexCode, ShaderType.VertexShader), (fragmentCode, ShaderType.FragmentShader));

	/// <summary>Start a compute program (ES 3.1) without waiting for the driver.</summary>
	public static PendingProgram BeginComputeProgram(string computeCode)
		=> new((computeCode, ShaderType.ComputeShader));

	public static uint CreateShaderProgramFromSource(string vertexCode, string fragmentCode) {
		using var pending = BeginProgram(vertexCode, fragmentCode);
		return pending.Finish();
	}

	/// <summary>Compile and link an ES 3.1 compute shader. Needs GraphicsInfo.Compute.</summary>
	public static uint CreateComputeProgramFromSource(string computeCode) {
		using var pending = BeginComputeProgram(computeCode);
		return pending.Finish();
	}
}
