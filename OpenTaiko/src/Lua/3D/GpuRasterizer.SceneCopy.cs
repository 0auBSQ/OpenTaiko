using System;
using System.Diagnostics;
using Silk.NET.OpenGLES;

namespace OpenTaiko {
	// copy of the solid scene and the sky for blended materials, once a pass
	internal sealed partial class GpuRasterizer {
		private const int UNIT_SCENE_DEPTH = 11, UNIT_SCENE_COLOR = 13, SCENE_LEVELS = 7;
		private int _copySerial = -1;
		private bool _copyWrites;          // see-through surfaces write depth
		private static GL? s_noSceneGl;    // context that cannot copy it
		private bool SceneCopied => _copySerial == _passSerial;

		private static bool ReadsScene(SceneObject o) {
			static bool Any(Material?[]? looks) => looks != null && Array.Exists(looks, m => m?.ReadsScene == true);
			return o.HasLook && (o.Look?.ReadsScene == true || Any(o.PartLooks) || Any(o.FileLooks));
		}
		private static MatKey SceneKey(MatKey key, Material m) =>
			m.ReadsScene ? key with { Bits = (ulong)MaterialKeys.Clean((MatBits)key.Bits | MatBits.SceneCopy) } : key;

		// after the sky, before the first see-through draw. Mirrors and environment faces do without
		private void CopyScene(Lua3DScene s) {
			if (s._liveLooks == 0 || s._rttPass || _envFace || s_noSceneGl == Gl) return;
			if (!_trans.Exists(ReadsScene) && !_overlay.Exists(ReadsScene)) return;
			if (SoftDepth(s) == 0) return;
			var size = _size;
			var format = _samples > 0 ? size.Ms!.Format : _hdr ? size.Hdr!.Format : InternalFormat.Rgba8;
			uint target = (uint)Gl.GetInteger(GLEnum.DrawFramebufferBinding);
			if (size.Scene != null && size.Scene.Format != format) FreeSceneCopy(size);
			bool fresh = size.Scene == null;
			var t = size.Scene ??= MakeSceneCopy(size, format);
			if (fresh) while (Gl.GetError() != GLEnum.NoError) { }
			Gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, target);
			Gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, t.Fbo);
			Gl.BlitFramebuffer(0, 0, size.W, size.H, 0, 0, size.W, size.H, (uint)ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Nearest);
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, target);
			Gl.ActiveTexture(TextureUnit.Texture0);
			BindTexture(t.Texture);
			Gl.GenerateMipmap(TextureTarget.Texture2D);
			BindTexture(0);
			if (fresh && Gl.GetError() is var error && error != GLEnum.NoError) {
				Trace.TraceWarning($"The scene cannot be copied ({error}): glass is only blended");
				s_noSceneGl = Gl;
				FreeSceneCopy(size);
				return;
			}
			size.SceneUsed = _frame;
			_copySerial = _passSerial;
			_counts.SceneCopies++;
			// silhouettes behind walls test against the depth of the solid scene
			_copyWrites = !_sprBatches.Exists(b => b.Obj.XrayAlpha > 0);
		}
		private PassTarget MakeSceneCopy(SizeTargets size, InternalFormat format) {
			var t = new PassTarget { Texture = Gl.GenTexture(), Fbo = Gl.GenFramebuffer(), Width = size.W, Height = size.H, Format = format };
			_counts.Targets++;
			Gl.ActiveTexture(TextureUnit.Texture0);
			SetSampling(t, (int)GLEnum.LinearMipmapNearest, (int)GLEnum.Linear);
			BindTexture(t.Texture);
			uint levels = (uint)Math.Min(SCENE_LEVELS, System.Numerics.BitOperations.Log2((uint)Math.Max(size.W, size.H)) + 1);
			Gl.TexStorage2D(TextureTarget.Texture2D, levels, (SizedInternalFormat)format, (uint)size.W, (uint)size.H);
			BindTexture(0);
			Gl.BindFramebuffer(FramebufferTarget.Framebuffer, t.Fbo);
			Gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, t.Texture, 0);
			return t;
		}
		// both units at every change of program: other materials use them too
		private void SceneUnits() {
			OnUnit(UNIT_SCENE_DEPTH, TextureTarget.Texture2D, _size.SoftDepth);
			OnUnit(UNIT_SCENE_COLOR, TextureTarget.Texture2D, _size.Scene!.Texture);
			_lookUnits &= ~(1u << UNIT_SCENE_DEPTH | 1u << UNIT_SCENE_COLOR);
		}
		private void FreeSceneCopy(SizeTargets size) {
			if (size.Scene != null) FreeTarget(size.Scene);
			size.Scene = null;
			_copySerial = -1;
		}
		private void PruneSceneCopy() {
			foreach (var size in _sizes) if (size.Scene != null && _frame - size.SceneUsed > Lua3DScene.SpareFrames) FreeSceneCopy(size);
		}
		private static long SceneCopyBytes(SizeTargets size) => BytesOf(size.Scene) * 4 / 3;
	}
}
