using NLua;

namespace OpDk;

/// <summary>Lua tables and functions as the engine reads them.</summary>
internal static class LuaValues {
	internal static void Install() {
		Table.Foreign = v => v is LuaTable t ? new LuaTableView(t) : null;
		Callbacks.Foreign = f => f is LuaFunction fn ? fn.Call : null;
	}
}

// reads the Lua table itself, no copy
internal sealed class LuaTableView : Table {
	private readonly LuaTable _table;
	internal LuaTableView(LuaTable table) { _table = table; }

	private static object? Value(object? v) => v is LuaTable t ? new LuaTableView(t) : v;

	// by the exact key: the string indexer splits it at dots
	protected override object? Read(object key) => Value(_table[key]);
	public override int Count => _table.Keys.Count;
	public override IEnumerable<object> Keys => _table.Keys.Cast<object>();
	public override IEnumerable<object?> Values => _table.Values.Cast<object?>().Select(Value);
	public override IEnumerator<KeyValuePair<object, object>> GetEnumerator() {
		var rows = _table.GetEnumerator();
		while (rows.MoveNext()) yield return new(rows.Key, Value(rows.Value)!);
	}
	public override void Dispose() => _table.Dispose();
}
