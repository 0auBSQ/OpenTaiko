namespace OpDk.Native;

/// <summary>Objects given out as numbers: a place in the table and a check part that changes with every use of the place.</summary>
internal static class Handles {
	private struct Place { public object? Item; public uint Check; public int More; public ulong Owner; public HashSet<ulong>? Parts; }
	private static Place[] _places = new Place[256];
	private static readonly Stack<int> _free = new();
	private static int _used;
	private static readonly Dictionary<object, ulong> _known = new(ReferenceEqualityComparer.Instance);

	/// <param name="owner">Freed with this object, 0 for none.</param>
	internal static ulong Add(object? item, ulong owner = 0) {
		if (item == null) return 0;
		if (_known.TryGetValue(item, out ulong have)) return have;
		if (!_free.TryPop(out int at)) {
			at = _used++;
			if (at == _places.Length) Array.Resize(ref _places, at * 2);
		}
		ref var p = ref _places[at];
		p.Item = item;
		// never 0, and small enough for languages whose numbers hold 53 bits
		p.Check = (p.Check + 1) % 0xFFFFF;
		ulong made = (ulong)(p.Check + 1) << 32 | (uint)at;
		p.Owner = owner;
		if (Find(owner) != null) (_places[(int)(uint)owner].Parts ??= []).Add(made);
		return _known[item] = made;
	}

	internal static object? Find(ulong handle) {
		uint at = (uint)handle;
		if (at >= (uint)_used) return null;
		ref var p = ref _places[at];
		return p.Item != null && p.Check + 1 == handle >> 32 ? p.Item : null;
	}

	/// <summary>For objects that several calls give out: freed with the last <see cref="Release"/>.</summary>
	internal static ulong AddShared(object item) {
		bool again = _known.TryGetValue(item, out ulong have);
		if (!again) return Add(item);
		_places[(int)(uint)have].More++;
		return have;
	}
	/// <summary>The object to free, null while others still use it.</summary>
	internal static object? Release(ulong handle) {
		if (Find(handle) == null) return null;
		ref var p = ref _places[(int)(uint)handle];
		if (p.More == 0) return Remove(handle);
		p.More--;
		return null;
	}

	internal static object? Remove(ulong handle) {
		if (Find(handle) is not { } item) return null;
		int at = (int)(uint)handle;
		var (parts, owner) = (_places[at].Parts, _places[at].Owner);
		(_places[at].Item, _places[at].Parts, _places[at].More) = (null, null, 0);
		_free.Push(at);
		_known.Remove(item);
		if (Find(owner) != null) _places[(int)(uint)owner].Parts?.Remove(handle);
		foreach (ulong part in parts ?? []) Remove(part);
		return item;
	}

	/// <summary>Forgets everything; old numbers stay invalid.</summary>
	internal static void Clear() {
		for (int i = 0; i < _used; i++) {
			if (_places[i].Item == null) continue;
			(_places[i].Item, _places[i].Parts, _places[i].More) = (null, null, 0);
			_free.Push(i);
		}
		_known.Clear();
	}
	internal static int Count => _known.Count;
	internal static int PartsOf(ulong handle) => Find(handle) == null ? 0 : _places[(int)(uint)handle].Parts?.Count ?? 0;
}
