using System.Collections;

namespace OpDk;

/// <summary>Named options and lists: a Lua table, a dictionary or a list, read the same way.
/// Whole numbers read as long, others as double; a nested table reads as a Table.</summary>
public abstract class Table : IEnumerable<KeyValuePair<object, object>>, IDisposable {
	protected abstract object? Read(object key);
	public object? this[object key] => Read(key);
	public object? this[string key] => Read(key);
	public object? this[long index] => Read(index);
	public abstract int Count { get; }
	public abstract IEnumerable<object> Keys { get; }
	public abstract IEnumerable<object?> Values { get; }
	public abstract IEnumerator<KeyValuePair<object, object>> GetEnumerator();
	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	public virtual void Dispose() { }

	// tables of a script language, set by its host
	internal static Func<object, Table?>? Foreign;

	/// <summary>An optional table; anything else is an error.</summary>
	internal static Table? Expect(object? value, string call)
		=> value == null ? null : Of(value) ?? throw new ArgumentException($"{call}: a table expected");

	/// <summary>A table that has to be given.</summary>
	internal static Table Need(object? value, string call)
		=> Of(value) ?? throw new ArgumentException($"{call}: a table expected");

	/// <summary>The value as a table, null when it is none.</summary>
	public static Table? Of(object? value) => value switch {
		null => null,
		Table t => t,
		_ => Foreign?.Invoke(value) ?? value switch {
			IDictionary d => new Options(d),
			string or byte[] => null,
			IList l => new Options(l),
			_ => null,
		},
	};
}

/// <summary>Options written in code: new Options { ["quality"] = 2, ["size"] = new Options { 1, 2 } }.</summary>
public sealed class Options : Table {
	private readonly Dictionary<object, object> _rows = new();

	public Options() { }
	internal Options(IDictionary rows) {
		foreach (DictionaryEntry row in rows) this[row.Key] = row.Value;
	}
	internal Options(IList rows) {
		for (int i = 0; i < rows.Count; i++) Set((long)i + 1, rows[i]);
	}

	/// <summary>The next list entry; lists start at 1.</summary>
	public void Add(object? value) => Set((long)_rows.Count + 1, value);

	public new object? this[string key] { get => this[(object)key]; set => Set(key, value); }
	public new object? this[object key] { get => _rows.GetValueOrDefault(Key(key)); set => Set(key, value); }
	private void Set(object key, object? value) {
		if (Plain(value) is { } v) _rows[Key(key)] = v;
		else _rows.Remove(Key(key));
	}

	public override int Count => _rows.Count;
	public override IEnumerable<object> Keys => _rows.Keys;
	public override IEnumerable<object?> Values => _rows.Values;
	public override IEnumerator<KeyValuePair<object, object>> GetEnumerator() => _rows.GetEnumerator();
	protected override object? Read(object key) => _rows.GetValueOrDefault(Key(key));

	private static object Key(object key) => key switch {
		int or short or byte or uint => Convert.ToInt64(key),
		double d when d == Math.Floor(d) && Math.Abs(d) < 1e15 => (long)d,
		_ => key,
	};
	private static object? Plain(object? value) => value switch {
		int or short or byte or uint or sbyte or ushort => Convert.ToInt64(value),
		float f => (double)f,
		decimal m => (double)m,
		_ => Of(value) ?? value,
	};
}
