using System;
using System.Collections.Generic;

namespace OpenTaiko {
	// for the live rays: models posed on the card, images in use
	internal sealed partial class RtScene {
		/// <summary>Models whose tree keeps its shape while the card moves its triangles. Null: none.</summary>
		internal Func<SceneObject, bool>? Poses;
		private bool Posed(SceneObject o) => Poses != null && o.Kind == 2 && o.Mesh?.Skin != null && Poses(o);

		/// <summary>Index position of every triangle of the tree's source list, by Parts of the object.</summary>
		internal readonly record struct PosedBlock(SceneObject Obj, Tree Tree, int[]? Parts) {
			internal int[] Starts() {
				var mesh = Obj.Mesh!; var to = new List<int>(Tree.TriCount);
				for (int i = 0; i < (Obj.MeshParts?.Length ?? mesh.Parts.Length); i++) {
					if (Parts != null && Array.IndexOf(Parts, i) < 0) continue;
					ref var part = ref mesh.Parts[Obj.MeshParts?[i] ?? i];
					for (int at = part.First; at < part.First + part.Count; at += 3) to.Add(at);
				}
				return to.ToArray();
			}
		}
		internal void PosedBlocks(List<PosedBlock> to) {
			to.Clear();
			if (Poses == null) return;
			foreach (var e in _live) if (!e.Baked && e.Obj is { } o && Posed(o)) to.Add(new(o, e.B, e.Parts));
		}

		/// <summary>A shown sprite faces the camera.</summary>
		internal bool Turns { get { foreach (var e in _live) if (e.Billboard) return true; return false; } }

		internal void UsedImages(List<(bool Sprite, int Id)> to) {
			to.Clear();
			for (int k = 0; k < _slotIds.Count && k < _slotUsed.Length; k++)
				if (_slotUsed[k]) to.Add((_slotIds[k] >= SpriteKey, (int)(_slotIds[k] & 0xFFFFFFFFL)));
		}
	}
}
