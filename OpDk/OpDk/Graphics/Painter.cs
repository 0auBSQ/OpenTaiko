using System.Drawing;
using System.Numerics;
using Silk.NET.Maths;
using Silk.NET.OpenGLES;

namespace OpDk;

/// <summary>A part of a picture on the screen, with every value it can have.</summary>
public struct Sprite {
	public Texture? Picture;
	/// <summary>Part of the picture in its pixels; all of it when empty.</summary>
	public RectangleF Part;
	/// <summary>Where the origin goes on the screen.</summary>
	public float X, Y;
	public float ScaleX, ScaleY;
	/// <summary>In degrees, counterclockwise like <see cref="Texture.SetRotation"/>, around the origin.</summary>
	public float Angle;
	/// <summary>Point of the part that lies on X, Y: 0, 0 = top left, 0.5, 0.5 = centre.</summary>
	public float OriginX, OriginY;
	public Color4 Tint;
	public BlendType Blend;
	public bool FlipX, FlipY;

	public Sprite(Texture? picture, float x, float y) {
		this = default;
		(Picture, X, Y, ScaleX, ScaleY, Tint) = (picture, x, y, 1, 1, new Color4(1, 1, 1, 1));
	}
}

/// <summary>2D drawing in the size of the game, from the top left, in the order of the calls.
/// Pictures and shapes are collected and drawn together; positions may lie between two pixels.</summary>
public sealed class Painter : IDisposable {
	private const string VS = @"#version 100
precision highp float;
attribute vec2 aPosition;
attribute vec2 aUV;
attribute vec4 aColour;
attribute vec4 aEdge;
uniform mat4 camera;
varying vec2 uv;
varying vec4 colour;
varying vec4 edge;
void main() {
	uv = aUV;
	edge = aEdge;
	colour = aColour;
	gl_Position = camera * vec4(aPosition, 0.0, 1.0);
}";
	private const string FS = @"#version 100
precision highp float;
uniform sampler2D picture;
varying vec2 uv;
varying vec4 colour;
varying vec4 edge;
void main() {
	vec4 c = texture2D(picture, clamp(uv, edge.xy, edge.zw)) * colour;
	gl_FragColor = vec4(min(c.rgb, vec3(1.0)) * c.a, c.a);
}";
	private const int Floats = 12, MaxVertices = 16384, MaxIndices = 32768;

	private static GL Gl => Game.Gl;
	private static Painter? _open;   // the painter holding undrawn vertices
	/// <summary>Draws what is collected; called before anything else draws or changes the drawing state.</summary>
	internal static void Settle() => _open?.Flush();

	private readonly float[] _vertices = new float[MaxVertices * Floats];
	private readonly ushort[] _indices = new ushort[MaxIndices];
	private int _vertexCount, _indexCount;
	private CTexture? _texture;   // null = plain colour
	private BlendType _blend;
	private uint _program, _vao, _vbo, _ebo, _white;
	private int _cameraAt;

	/// <summary>Draw calls of the last frame.</summary>
	public int DrawCalls { get; private set; }
	private int _calls;
	internal void EndFrame() {
		Settle();
		(DrawCalls, _calls) = (_calls, 0);
	}

	private unsafe void Prepare() {
		if (_program != 0) return;
		_program = ShaderHelper.CreateShaderProgramFromSource(VS, FS);
		_cameraAt = Gl.GetUniformLocation(_program, "camera");
		Gl.UseProgram(_program);
		Gl.Uniform1(Gl.GetUniformLocation(_program, "picture"), 0);
		_vao = Gl.GenVertexArray();
		_vbo = Gl.GenBuffer();
		_ebo = Gl.GenBuffer();
		Gl.BindVertexArray(_vao);
		Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
		Gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
		void Part(string name, int size, int at) {
			uint place = (uint)Gl.GetAttribLocation(_program, name);
			Gl.EnableVertexAttribArray(place);
			Gl.VertexAttribPointer(place, size, VertexAttribPointerType.Float, false, Floats * sizeof(float), (void*)(at * sizeof(float)));
		}
		Part("aPosition", 2, 0);
		Part("aUV", 2, 2);
		Part("aColour", 4, 4);
		Part("aEdge", 4, 8);
		Gl.BindVertexArray(0);
		Gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
		_white = Gl.GenTexture();
		Gl.ActiveTexture(TextureUnit.Texture0);
		Gl.BindTexture(TextureTarget.Texture2D, _white);
		uint one = 0xFFFFFFFF;
		Gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba, 1, 1, 0, PixelFormat.Rgba, PixelType.UnsignedByte, &one);
		Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
		Gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
	}

	private unsafe void Flush() {
		_open = null;
		var (vertices, indices, texture) = (_vertexCount, _indexCount, _texture);
		_vertexCount = _indexCount = 0;
		_texture = null;
		if (indices == 0 || texture is { Pointer: 0 }) return;
		Prepare();
		BlendHelper.SetPremultipliedBlend(_blend);
		Gl.UseProgram(_program);
		var camera = Game.Camera;
		Gl.UniformMatrix4(_cameraAt, 1, false, (float*)&camera);
		Gl.ActiveTexture(TextureUnit.Texture0);
		Gl.BindTexture(TextureTarget.Texture2D, texture?.Pointer ?? _white);
		Gl.BindVertexArray(_vao);
		Gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
		Gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
		fixed (float* v = _vertices) Gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(vertices * Floats * sizeof(float)), v, BufferUsageARB.StreamDraw);
		fixed (ushort* i = _indices) Gl.BufferData(BufferTargetARB.ElementArrayBuffer, (nuint)(indices * sizeof(ushort)), i, BufferUsageARB.StreamDraw);
		Gl.DrawElements(PrimitiveType.Triangles, (uint)indices, DrawElementsType.UnsignedShort, (void*)0);
		Gl.BindVertexArray(0);
		Gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
		BlendHelper.SetBlend(BlendType.Normal);
		_calls++;
	}

	// room for one piece; true when it can be added
	private bool Begin(CTexture? texture, BlendType blend, int vertices, int indices) {
		if (vertices > MaxVertices || indices > MaxIndices) throw new ArgumentException("The shape has too many points");
		if (_open != null && (_open != this || _texture != texture || _blend != blend || _vertexCount + vertices > MaxVertices || _indexCount + indices > MaxIndices)) Settle();
		(_open, _texture, _blend) = (this, texture, blend);
		return true;
	}
	private static readonly Vector4 Whole = new(-1e6f, -1e6f, 1e6f, 1e6f);
	private void Vertex(float x, float y, float u, float v, Color4 c, in Vector4 edge) {
		int at = _vertexCount++ * Floats;
		_vertices[at] = x / GameWindowSize.Width * 2 - 1;
		_vertices[at + 1] = 1 - y / GameWindowSize.Height * 2;
		_vertices[at + 2] = u;
		_vertices[at + 3] = v;
		_vertices[at + 4] = c.Red;
		_vertices[at + 5] = c.Green;
		_vertices[at + 6] = c.Blue;
		_vertices[at + 7] = c.Alpha;
		edge.CopyTo(_vertices, at + 8);
	}
	private void Triangle(int a, int b, int c) {
		_indices[_indexCount++] = (ushort)a;
		_indices[_indexCount++] = (ushort)b;
		_indices[_indexCount++] = (ushort)c;
	}

	// ---- pictures

	public void Draw(Texture? picture, float x, float y) => Draw(new Sprite(picture, x, y));
	public void Draw(ReadOnlySpan<Sprite> sprites) {
		foreach (ref readonly var s in sprites) Draw(s);
	}
	public void Draw(in Sprite s) {
		var texture = s.Picture?._texture;
		if (texture == null || s.Picture!.Loaded == false) return;
		texture.TouchForDraw();
		if (texture.Pointer == 0) return;   // its pixels are still on their way
		var size = texture.szImageSize;
		var part = s.Part.Width == 0 || s.Part.Height == 0 ? new RectangleF(0, 0, size.Width, size.Height) : s.Part;
		float w = part.Width * s.ScaleX, h = part.Height * s.ScaleY;
		float left = -s.OriginX * w, top = -s.OriginY * h;
		float u0 = part.Left / size.Width, u1 = part.Right / size.Width, v0 = part.Top / size.Height, v1 = part.Bottom / size.Height;
		// neighbours and the other side of the picture stay out of a smoothed edge
		bool cut = part.Left >= 0 && part.Top >= 0 && part.Right <= size.Width && part.Bottom <= size.Height;
		float halfU = Math.Min(0.5f, part.Width / 2) / size.Width, halfV = Math.Min(0.5f, part.Height / 2) / size.Height;
		var edge = cut ? new Vector4(u0 + halfU, v0 + halfV, u1 - halfU, v1 - halfV) : Whole;
		if (s.FlipX) (u0, u1) = (u1, u0);
		if (s.FlipY) (v0, v1) = (v1, v0);
		var (sin, cos) = s.Angle == 0 ? (0f, 1f) : MathF.SinCos(s.Angle * MathF.PI / 180);
		Begin(texture, s.Blend, 4, 6);
		int first = _vertexCount;
		for (int i = 0; i < 4; i++) {
			float px = left + ((i & 1) == 0 ? 0 : w), py = top + (i < 2 ? 0 : h);
			Vertex(s.X + px * cos + py * sin, s.Y - px * sin + py * cos, (i & 1) == 0 ? u0 : u1, i < 2 ? v0 : v1, s.Tint, edge);
		}
		Triangle(first, first + 1, first + 2);
		Triangle(first + 2, first + 1, first + 3);
	}

	/// <summary>The picture of a 3D scene after its Render.</summary>
	public void Draw(Scene3D scene, float x, float y) {
		Settle();
		scene.Draw((int)x, (int)y);
	}

	// ---- shapes

	public void Rectangle(float x, float y, float w, float h, Color4 colour, BlendType blend = BlendType.Normal)
		=> Polygon([new(x, y), new(x + w, y), new(x + w, y + h), new(x, y + h)], colour, blend);
	/// <summary>A rectangle with round corners, top colour to bottom colour.</summary>
	/// <param name="soft">Width of the smooth border outside: 1 for a clean edge, more for a shadow.</param>
	public void Rounded(float x, float y, float w, float h, float radius, Color4 top, Color4? bottom = null, float soft = 1, BlendType blend = BlendType.Normal) {
		if (w <= 0 || h <= 0) return;
		var below = bottom ?? top;
		float r = Math.Clamp(radius, 0, Math.Min(w, h) / 2);
		soft = Math.Max(0.01f, soft);
		// the edge lies in the middle of the smooth border when it is thin
		float inside = Math.Min(soft, 1) / 2, outside = soft - inside;
		int steps = Math.Clamp((int)(MathF.Sqrt(r + outside) * 2.5f), 3, 24), n = (steps + 1) * 4;
		Begin(null, blend, n * 2 + 1, n * 9);
		int first = _vertexCount;
		Vertex(x + w / 2, y + h / 2, 0, 0, ColorMath.Mix(top, below, 0.5f), Whole);
		for (int i = 0; i < n; i++) {
			int corner = i / (steps + 1);
			var (sin, cos) = MathF.SinCos((corner + (float)(i % (steps + 1)) / steps) * MathF.PI / 2);
			float cx = corner is 0 or 3 ? x + w - r : x + r, cy = corner is 0 or 1 ? y + h - r : y + r;
			float near = r - inside, far = r + outside;
			var c = ColorMath.Mix(top, below, Math.Clamp((cy + sin * near - y) / h, 0, 1));
			Vertex(cx + cos * near, cy + sin * near, 0, 0, c, Whole);
			Vertex(cx + cos * far, cy + sin * far, 0, 0, ColorMath.Fade(c, 0), Whole);
			int at = first + 1 + i * 2, next = first + 1 + (i + 1) % n * 2;
			Triangle(first, at, next);
			Triangle(at, at + 1, next);
			Triangle(next, at + 1, next + 1);
		}
	}
	/// <summary>The border of a rectangle, on its inside.</summary>
	public void Frame(float x, float y, float w, float h, float thickness, Color4 colour, BlendType blend = BlendType.Normal) {
		float t = Math.Min(thickness, Math.Min(w, h) / 2);
		if (t <= 0) return;
		Rectangle(x, y, w, t, colour, blend);
		Rectangle(x, y + h - t, w, t, colour, blend);
		Rectangle(x, y + t, t, h - 2 * t, colour, blend);
		Rectangle(x + w - t, y + t, t, h - 2 * t, colour, blend);
	}
	public void Line(float x0, float y0, float x1, float y1, float thickness, Color4 colour, BlendType blend = BlendType.Normal) {
		var along = new Vector2(x1 - x0, y1 - y0);
		if (along == Vector2.Zero) return;
		var side = new Vector2(-along.Y, along.X) * (thickness / 2 / along.Length());
		Vector2 a = new(x0, y0), b = new(x1, y1);
		Polygon([a + side, b + side, b - side, a - side], colour, blend);
	}
	public void Circle(float x, float y, float radius, Color4 colour, BlendType blend = BlendType.Normal) {
		if (radius <= 0) return;
		int n = Steps(radius);
		Span<Vector2> points = stackalloc Vector2[n];
		for (int i = 0; i < n; i++) points[i] = On(x, y, radius, i, n);
		Polygon(points, colour, blend);
	}
	/// <summary>A circle line, on the inside of the radius.</summary>
	public void Ring(float x, float y, float radius, float thickness, Color4 colour, BlendType blend = BlendType.Normal) {
		if (radius <= 0 || thickness <= 0) return;
		int n = Steps(radius);
		float inner = Math.Max(0, radius - thickness);
		Begin(null, blend, n * 2, n * 6);
		int first = _vertexCount;
		for (int i = 0; i < n; i++) {
			Vector2 a = On(x, y, radius, i, n), b = On(x, y, inner, i, n);
			Vertex(a.X, a.Y, 0, 0, colour, Whole);
			Vertex(b.X, b.Y, 0, 0, colour, Whole);
			int at = first + i * 2, next = first + (i + 1) % n * 2;
			Triangle(at, next, at + 1);
			Triangle(at + 1, next, next + 1);
		}
	}
	private static int Steps(float radius) => Math.Clamp((int)(MathF.Sqrt(radius) * 6), 12, 128);
	private static Vector2 On(float x, float y, float r, int i, int n) {
		var (sin, cos) = MathF.SinCos(i * 2 * MathF.PI / n);
		return new(x + r * cos, y + r * sin);
	}

	/// <summary>A filled shape without dents (convex), its points in order.</summary>
	public void Polygon(ReadOnlySpan<Vector2> points, Color4 colour, BlendType blend = BlendType.Normal) {
		if (points.Length < 3) return;
		Begin(null, blend, points.Length, (points.Length - 2) * 3);
		int first = _vertexCount;
		foreach (var p in points) Vertex(p.X, p.Y, 0, 0, colour, Whole);
		for (int i = 2; i < points.Length; i++) Triangle(first, first + i - 1, first + i);
	}

	// ---- text

	/// <summary>Text with a font of <see cref="Assets.GlyphFont"/>. Anchors: topleft, top, topright, left, center ...</summary>
	/// <returns>The right edge of the text.</returns>
	public float Text(GlyphFont font, string text, float x, float y, Rgba? colour = null, Rgba? outline = null, string anchor = "topleft", float scale = 1, float maxWidth = 0, float angle = 0, float opacity = 1) {
		// the font keeps an empty border on the left, right and bottom: moved out of the way here
		float pad = CFontRenderer.TextPadding * scale;
		float dx = anchor.EndsWith("left") ? -pad : anchor.EndsWith("right") ? pad : 0;
		float dy = anchor.StartsWith("bottom") ? pad : anchor.StartsWith("top") ? 0 : pad / 2;
		var (sin, cos) = angle == 0 ? (0f, 1f) : MathF.SinCos(angle * MathF.PI / 180);
		return (float)font.Draw(text, x + dx * cos + dy * sin, y - dx * sin + dy * cos, colour, outline, opacity, scale, maxWidth > 0 ? maxWidth + 2 * pad : 0, anchor, 0, angle) - pad;
	}

	// ---- view

	private static readonly Graphics State = new();
	/// <summary>Cuts everything outside of this rectangle until <see cref="ClearClip"/>.</summary>
	public void Clip(float x, float y, float w, float h) => State.SetClip(x, y, w, h);
	public void ClearClip() => State.ClearClip();

	/// <summary>What is drawn next is seen by a camera: the point x, y of the world lies in the middle of the screen.</summary>
	public void View(float x, float y, float zoom = 1, float angle = 0) {
		Settle();
		float w = GameWindowSize.Width, h = GameWindowSize.Height;
		Game.Camera = Matrix4X4.CreateScale(w / 2, h / 2, 1f)
			* Matrix4X4.CreateTranslation(w / 2 - x, y - h / 2, 0f)
			* Matrix4X4.CreateRotationZ(angle * MathF.PI / 180)
			* Matrix4X4.CreateScale(zoom * 2 / w, zoom * 2 / h, 1f);
	}
	/// <summary>Back to the plain screen; also done before every frame.</summary>
	public void ClearView() {
		Settle();
		Game.Camera = Matrix4X4<float>.Identity;
	}

	public void Dispose() {
		if (_open == this) _open = null;
		_vertexCount = _indexCount = 0;
		if (_program == 0) return;
		Gl.DeleteProgram(_program);
		Gl.DeleteVertexArray(_vao);
		Gl.DeleteBuffer(_vbo);
		Gl.DeleteBuffer(_ebo);
		Gl.DeleteTexture(_white);
		_program = 0;
	}
}
