using System.Drawing;

namespace OpDk;

/// <summary>A picture cut into frames of one size, counted from the top left, row by row.</summary>
public sealed class SpriteSheet {
	public Texture Picture { get; }
	private readonly int _w, _h, _border, _gap;

	/// <param name="border">Pixels around all frames.</param>
	/// <param name="gap">Pixels between two frames.</param>
	public SpriteSheet(Texture picture, int frameWidth, int frameHeight, int border = 0, int gap = 0) {
		if (frameWidth < 1 || frameHeight < 1) throw new ArgumentException("A frame needs a size");
		(Picture, _w, _h, _border, _gap) = (picture, frameWidth, frameHeight, border, gap);
	}

	public int Columns => Fit(Picture.Width, _w);
	public int Rows => Fit(Picture.Height, _h);
	public int Count => Columns * Rows;
	private int Fit(int all, int one) => Math.Max(0, (all - 2 * _border + _gap) / (one + _gap));

	/// <summary>The part of a frame for <see cref="Sprite.Part"/>.</summary>
	public RectangleF this[int frame] {
		get {
			if (frame < 0 || frame >= Count) throw new ArgumentOutOfRangeException(nameof(frame), $"There are {Count} frames");
			return new RectangleF(_border + frame % Columns * (_w + _gap), _border + frame / Columns * (_h + _gap), _w, _h);
		}
	}
}

/// <summary>Frames shown one after another.</summary>
public sealed class Animation {
	private readonly int[] _frames;
	public float PerSecond { get; }
	public bool Loop { get; }

	public Animation(float perSecond, bool loop, params int[] frames) {
		if (frames.Length == 0 || !(perSecond > 0)) throw new ArgumentException("An animation needs frames and a speed");
		(_frames, PerSecond, Loop) = (frames, perSecond, loop);
	}
	/// <summary>Frames from first to last.</summary>
	public static Animation Of(int first, int last, float perSecond, bool loop = true)
		=> new(perSecond, loop, Enumerable.Range(first, Math.Max(0, last - first + 1)).ToArray());

	public float Length => _frames.Length / PerSecond;
	/// <summary>The frame shown this many seconds after the start.</summary>
	public int At(float seconds) {
		int i = (int)Math.Floor(Math.Max(0, seconds) * (double)PerSecond);
		return _frames[Loop ? i % _frames.Length : Math.Min(i, _frames.Length - 1)];
	}
	public bool Over(float seconds) => !Loop && seconds >= Length;
}
