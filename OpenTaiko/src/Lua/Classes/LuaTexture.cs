using System.Diagnostics;
using FDK;

namespace OpenTaiko {
	public class LuaTexture : IDisposable {
		protected internal CTexture? _texture = null;
		protected internal HashSet<LuaTexture>? _disposeList = null;
		public uint Pointer => _texture != null ? _texture.Pointer : 0;

		// One-time GPU→CPU readback cache (a texture's pixels rarely change). Consumers
		// that composite this texture on the CPU (LuaCanvas paste, Lua3DScene register)
		// use this so a repeated paste/stamp does not hammer glReadPixels every call.
		private byte[]? _pixCache;
		private int _pcW, _pcH;
		private bool _pixRead;   // asked for before: worth keeping
		internal bool HasFile => _texture?.ImageReloader(1, 1) != null;
		internal byte[]? GetCachedPixels(out int w, out int h, bool retain = true) {
			if (_pixCache != null) { w = _pcW; h = _pcH; return _pixCache; }
			var pixels = _texture?.ReadImageRGBA(out _pcW, out _pcH);   // from the file when it has one: no need to wait for the upload
			w = _pcW; h = _pcH;
			if (retain || _pixRead) _pixCache = pixels;
			_pixRead = true;
			return pixels;
		}

		public LuaTexture() {
			_texture = null;
		}
		public LuaTexture(CTexture? texture) {
			_texture = texture;
			SetWrapMode("Repeat");
		}


		#region Drawing
		// Coordinates are doubles so callers can draw at sub-pixel positions — the engine's t2DDraw/
		// t2DScaledDraw take floats and never floor, so a smoothly-moving/rotating sprite doesn't snap
		// pixel-to-pixel (which reads as jitter). Integer args from existing callers behave unchanged.
		/// <summary>Draw a tinted image at the top left in pixels or around its centre at a relative scale.</summary>
		public void DrawPiece(double x, double y, double w, double h, bool centre, float angle, float opacity, float r, float g, float b) {
			if (!Loaded || _texture.UploadPending || Width <= 0 || Height <= 0) return;
			SetColor(r, g, b);
			SetOpacity(opacity);
			SetRotation(angle);
			SetScale((float)(centre ? w : w / Width), (float)(centre ? h : h / Height));
			try {
				DrawAtAnchor(x, y, centre ? "center" : "topleft");
			} finally {
				if (angle != 0) SetRotation(0);
				SetScale(1, 1);
			}
		}

		/// <summary>Draw a rotated source rectangle at its centre and reset opacity, rotation and scale.</summary>
		public void DrawCropAtCenter(double x, double y, int sx, int sy, int w, int h, float kx, float ky, float angle, float opacity) {
			if (!Ready || w <= 0 || h <= 0) return;
			SetColor(1, 1, 1);
			SetOpacity(opacity);
			SetScale(kx, ky);
			SetRotation(angle);
			try {
				DrawRectAtAnchor(x, y, sx, sy, w, h, "center");
			} finally {
				SetRotation(0);
				SetScale(1, 1);
				SetOpacity(1);
			}
		}

		public void Draw(double x, double y) {
			_texture?.t2DDraw((float)x, (float)y);
		}
		public void DrawRect(double x, double y, int rect_x, int rect_y, int rect_width, int rect_height) {
			_texture?.t2DDraw((float)x, (float)y, new System.Drawing.RectangleF(rect_x, rect_y, rect_width, rect_height));
		}
		public void DrawAtAnchor(double x, double y, string anchor) {
			if (_texture == null || _texture.UploadPending) return;   // nothing to show yet: skip the size read too
			DrawRectAtAnchor(x, y, 0, 0, Width, Height, anchor);
		}
		public void DrawRectAtAnchor(double x, double y, int rect_x, int rect_y, int rect_width, int rect_height, string anchor) {
			CTexture.RefPnt ref_anchor = anchor.ToLower() switch {
				"topleft" => CTexture.RefPnt.UpLeft,
				"top" => CTexture.RefPnt.Up,
				"topright" => CTexture.RefPnt.UpRight,
				"left" => CTexture.RefPnt.Left,
				"center" => CTexture.RefPnt.Center,
				"right" => CTexture.RefPnt.Right,
				"bottomleft" => CTexture.RefPnt.DownLeft,
				"bottom" => CTexture.RefPnt.Down,
				"bottomright" => CTexture.RefPnt.DownRight,
				_ => CTexture.RefPnt.UpLeft
			};

			_texture?.t2DScaledDraw(ref_anchor, (float)x, (float)y, new(rect_x, rect_y, rect_width, rect_height));
		}
		#endregion
		#region Gets
		// a loaded texture always has its real size, even before its pixels arrive; a disposed one reads as missing
		[System.Diagnostics.CodeAnalysis.MemberNotNullWhen(true, nameof(_texture))]
		public bool Loaded => _texture != null && !_texture.IsDisposed;
		public bool Ready => Loaded && !_texture.UploadPending;   // drawing it now shows the image
		public virtual int Height => Loaded ? _texture.szTextureSize.Height : -1;
		public virtual int Width => Loaded ? _texture.szTextureSize.Width : -1;

		// run the action once the pixels are there; never inside the caller (a load phase waits for it)
		internal void WhenReady(Action action) {
			if (Loaded && _texture.UploadPending) _texture.WhenUploaded(action);
			else if (CAsyncLoad.ShouldDefer) CAsyncLoad.TrackRenderThread(action);
			else Game.AsyncActions.Enqueue(action);
		}
		public LuaVector2 GetScale() {
			return _texture != null ? new LuaVector2(_texture.vcScaleRatio.X, _texture.vcScaleRatio.Y) : new LuaVector2(0, 0);
		}
		public float GetOpacity() {
			return _texture?.Opacity / (float)255 ?? -1;
		}
		public (float Red, float Green, float Blue) GetColor() {
			return _texture != null ? new(_texture.color4.Red, _texture.color4.Green, _texture.color4.Blue) : new(0, 0, 0);
		}
		public float GetRotation() {
			return (float)((_texture?.fZRotation * 180 / Math.PI) ?? 0);
		}
		public string GetBlendMode() {
			return (_texture?.blendType ?? null) switch {
				BlendType.Normal => "Normal",
				BlendType.Add => "Add",
				BlendType.Multi => "Multi",
				BlendType.Sub => "Sub",
				BlendType.Screen => "Screen",
				_ => "???"
			};
		}
		public string GetWrapMode() {
			return (_texture?.WrapMode ?? null) switch {
				Silk.NET.OpenGLES.TextureWrapMode.ClampToEdge => "Edge",
				Silk.NET.OpenGLES.TextureWrapMode.ClampToBorder => "Border",
				Silk.NET.OpenGLES.TextureWrapMode.Repeat => "Repeat",
				Silk.NET.OpenGLES.TextureWrapMode.MirroredRepeat => "Mirror",
				_ => "???"
			};
		}
		#endregion
		#region Sets
		public void SetScale(float scale_x, float scale_y) {
			_texture?.tSetScale(scale_x, scale_y);
		}

		public void SetOpacity(float opacity) {
			_texture?.tUpdateOpacity((int)(opacity * 255));
		}
		public void SetColor(LuaColor color) {
			float toFloat(byte i) { return i / 255.0f; }
			_texture?.tUpdateColor4(new(toFloat(color.R), toFloat(color.G), toFloat(color.B), 1f));
		}
		public void SetColor(float red, float green, float blue) {
			_texture?.tUpdateColor4(new(red, green, blue, 1f));
		}
		public void SetRotation(float angle) {
			if (_texture != null) _texture.fZAxisCenterRotate = (float)(angle * Math.PI / 180);
		}
		public void SetBlendMode(string mode) {
			if (_texture != null) {
				switch (mode.ToLower()) {
					case "add": _texture.blendType = BlendType.Add; break;
					case "multi": _texture.blendType = BlendType.Multi; break;
					case "sub": _texture.blendType = BlendType.Sub; break;
					case "screen": _texture.blendType = BlendType.Screen; break;
					case "normal": _texture.blendType = BlendType.Normal; break;
				}
			}
		}
		public void SetWrapMode(string mode) {
			if (_texture != null) {
				switch (mode.ToLower()) {
					case "edge": _texture.WrapMode = Silk.NET.OpenGLES.TextureWrapMode.ClampToEdge; break;
					case "border": _texture.WrapMode = Silk.NET.OpenGLES.TextureWrapMode.ClampToBorder; break;
					case "repeat": _texture.WrapMode = Silk.NET.OpenGLES.TextureWrapMode.Repeat; break;
					case "mirror": _texture.WrapMode = Silk.NET.OpenGLES.TextureWrapMode.MirroredRepeat; break;
				};
			}
		}
		public void SetUseNoiseEffect(bool useNoiseEffect) {
			if (_texture != null) _texture.bUseNoiseEffect = useNoiseEffect;
		}
		/// <summary>Permanently assigns a gradient map to this texture instance.</summary>
		public void SetGradientMap(LuaGradientMap gm) {
			if (_texture != null) _texture.SetGradientMap(gm._gradientMap?.TextureId ?? 0, gm.BlendStrength);
		}
		/// <summary>Removes the per-instance gradient map.</summary>
		public void ClearGradientMap() => _texture?.ClearGradientMap();
		#endregion
		#region Dispose
		protected bool _disposedValue;
		protected virtual void Dispose(bool disposing) {
			if (!_disposedValue) {
				_pixCache = null;
				OpenTaiko.tDisposeSafely(ref _texture);
				_disposeList?.Remove(this);
				_disposedValue = true;
			}
		}
		public void Dispose() {
			Dispose(disposing: true);
			GC.SuppressFinalize(this);
		}
		#endregion
	}

	public class LuaTextureFunc {
		private HashSet<LuaTexture> Textures;
		private string DirPath;

		public LuaTextureFunc(HashSet<LuaTexture> textures, string dirPath) {
			Textures = textures;
			DirPath = dirPath;
		}

		public LuaTexture CreateTexture() => new();
		internal LuaTexture CreateTexture(string path, bool autoDispose, int maxDimension = 0)
			=> CreateTextureFromAbsolutePath($@"{DirPath}{Path.DirectorySeparatorChar}{path}", autoDispose, maxDimension);

		// Options table shared by the texture-creating APIs: { maxSize = N } downscales the image at decode
		// time so its long side is at most N px (for big art drawn small, e.g. song jackets).
		internal static int tParseMaxSize(NLua.LuaTable options) {
			object? v = options?["maxSize"];
			if (v == null) return 0;
			try { return Math.Max(0, (int)Convert.ToDouble(v)); } catch { return 0; }
		}

		// Default: load ASYNCHRONOUSLY — the texture is blank (draws no-op) until the background decode + GL
		// upload finish, so a runtime load never freezes the render thread (it pops in when ready).
		public LuaTexture CreateTexture(string path) {
			bool prev = CTexture.AsyncLoad;
			CTexture.AsyncLoad = true;
			try { return CreateTexture(path, autoDispose: true); }
			finally { CTexture.AsyncLoad = prev; }
		}

		public LuaTexture CreateTexture(string path, NLua.LuaTable options) {
			bool prev = CTexture.AsyncLoad;
			CTexture.AsyncLoad = true;
			try { return CreateTexture(path, autoDispose: true, tParseMaxSize(options)); }
			finally { CTexture.AsyncLoad = prev; }
		}

		/// <summary>decode a stage image directly into a scene, with an optional long-side pixel limit.</summary>
		public (bool ok, int width, int height) RegisterSceneImage(Lua3DScene scene, int id, string path, bool sprite, bool outdoor, int maxSize) {
			bool ok = scene.RegisterFileImage(Path.Combine(DirPath, path.Replace('/', Path.DirectorySeparatorChar)),
				id, sprite, outdoor, maxSize, out int w, out int h);
			return (ok, w, h);
		}

		// Load synchronously (decode + GL upload inline), even during a load phase. Use when the pixels/size are
		// needed immediately — e.g. SCENE3D:RegisterSpriteFromTexture (GPU readback) — since an async texture has
		// no pixels yet (and would register an empty sprite).
		public LuaTexture CreateTextureSync(string path) {
			bool prev = CTexture.SyncForce;
			CTexture.SyncForce = true;
			try { return CreateTexture(path, autoDispose: true); }
			finally { CTexture.SyncForce = prev; }
		}

		internal LuaTexture CreateTextureFromAbsolutePath(string path, bool autoDispose, int maxDimension = 0) {
			string full_path = $@"{path.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)}";

			LuaTexture luatex = new();
			if (File.Exists(full_path)) {
				try {
					var tex = OpenTaiko.tTextureCreate(full_path, false, maxDimension);
					luatex = new LuaTexture(tex);
					Textures.Add(luatex);
					luatex._disposeList = this.Textures;   // leaves the list when disposed, even when a SHARED slot does it
				} catch (Exception e) {
					LogNotification.PopWarning($"Lua Texture failed to load: {e}");
					luatex?.Dispose();
					luatex = new();
				}
			} else if (Path.Exists(full_path)) {
				Trace.TraceWarning($"Lua Texture: '{full_path}' exists but is not a file.");
			} else {
				Trace.TraceWarning($"Lua Texture: '{full_path}' not found, returning empty texture.");
			}
			return luatex;
		}
		public LuaTexture CreateTextureFromAbsolutePath(string path) => CreateTextureFromAbsolutePath(path, autoDispose: true);
		public LuaTexture CreateTextureFromAbsolutePath(string path, NLua.LuaTable options) => CreateTextureFromAbsolutePath(path, autoDispose: true, tParseMaxSize(options));

		public bool Exists(string path) {
			// the cached directory listing: a localized-art probe (<name>_<code>.png) runs on every activation
			return CTexture.FileExistsCached($@"{DirPath}{Path.DirectorySeparatorChar}{path.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)}");
		}
	}
}
