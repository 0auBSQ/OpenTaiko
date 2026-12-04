using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;

namespace OpenTaiko;

public sealed class LuaSongSearchSession {
	internal static LuaSongSearchSession Shared { get; } = new();
	private readonly List<LuaSongNode> nodes = [];
	private readonly List<SearchSong> entries = [];
	private LuaSongNode? root;
	private SearchSong[]? snapshot;
	private SearchQuery query;
	private bool hasQuery;
	private CancellationTokenSource? cancellation;
	private Task<int[]>? task;
	private int[]? results;
	private long sliceStart;

	public void BeginSlice() => sliceStart = Stopwatch.GetTimestamp();
	public bool HasSliceTime() => Stopwatch.GetElapsedTime(sliceStart).TotalMilliseconds < 1.0;

	public void Reset() {
		Cancel();
		nodes.Clear();
		entries.Clear();
		snapshot = null;
		hasQuery = false;
		root = null;
	}

	public void Begin(object? baseFolder) {
		Reset();
		root = baseFolder as LuaSongNode;
	}

	public void AddSong(object song, string title, string subtitle) {
		if (snapshot != null || song is not LuaSongNode node) return;
		var charts = new List<SearchChart>();
		for (int difficulty = 0; difficulty < 5; difficulty++) {
			var chart = node.GetChart(difficulty);
			if (chart != null) charts.Add(new SearchChart(difficulty, chart.Level, chart.NotesDesigner ?? ""));
		}
		AddSnapshot(node, title, subtitle, charts.ToArray());
	}

	internal void AddSnapshot(LuaSongNode node, string title, string subtitle, SearchChart[] charts) {
		if (snapshot != null) return;
		entries.Add(new SearchSong(nodes.Count, title ?? "", subtitle ?? "", (SearchChart[])charts.Clone()));
		nodes.Add(node);
	}

	public void FinishSnapshot() {
		if (snapshot != null) return;
		snapshot = entries.ToArray();
		entries.Clear();
		if (hasQuery) Start();
	}

	public void Request(int difficulty, int levelFrom, int levelTo, string title, string subtitle, string charter) {
		Cancel();
		query = new SearchQuery(difficulty, levelFrom, levelTo, title ?? "", subtitle ?? "", charter ?? "");
		hasQuery = true;
		if (snapshot != null) Start();
	}

	private void Start() {
		var tokenSource = new CancellationTokenSource();
		cancellation = tokenSource;
		var data = snapshot!;
		var currentQuery = query;
		var token = tokenSource.Token;
		task = Task.Run(() => SongSearchWorker.Search(data, currentQuery, token), token);
	}

	private void Cancel() {
		if (cancellation != null) {
			cancellation.Cancel();
			cancellation.Dispose();
			cancellation = null;
		}
		task = null;
		results = null;
	}

	public bool Poll() {
		if (results != null) return true;
		if (task == null || !task.IsCompleted) return false;
		if (task.IsFaulted) throw task.Exception!.GetBaseException();
		if (task.IsCanceled) return false;
		results = task.Result;
		return true;
	}

	public int Count => results?.Length ?? 0;
	public object? Result(int index) => results != null && index >= 0 && index < results.Length ? nodes[results[index]] : null;
	internal List<LuaSongNode> TakeResults(LuaSongNode? baseFolder) {
		var selected = results == null || root == null || !ReferenceEquals(root, baseFolder)
			? [] : results.Select(index => nodes[index]).ToList();
		Reset();
		return selected;
	}
}