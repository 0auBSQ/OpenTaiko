using NLua;

namespace OpenTaiko {
	internal class CLuaStageScript : CLuaScript {

		// Used to identify the lua stage, 
		internal string _stageName;

		// set by STAGES:SetNamespace, also from the top of Script.lua (which runs inside the base constructor)
		internal string StageNamespace = "";
		internal Dictionary<object, object>? StageNamespaceInfo = null;

		// set by STAGES:SetResolution: the resolution the stage is made for, 0 x 0 for the skin's
		internal int ResolutionWidth = 0;
		internal int ResolutionHeight = 0;

		// Activation / Deactivation (when met/unmet)
		private NamedLuaFunction lfActivate = new("activate");
		private NamedLuaFunction lfDeactivate = new("deactivate");
		// Main loops 
		private NamedLuaFunction lfUpdate = new("update");
		private NamedLuaFunction lfDraw = new("draw");
		private readonly object?[] _updateArgs = new object?[1];
		// Extra events
		private NamedLuaFunction lfOnStart = new("onStart");
		private NamedLuaFunction lfAfterSongEnum = new("afterSongEnum");
		private NamedLuaFunction lfOnDestroy = new("onDestroy");

		private Func<string, string?, string?, int>? StageExitCallBack;

		#region [CStage/CActivity events]

		public void Update(long timestamp) {
			SetArg(_updateArgs, 0, timestamp);
			RunLuaCode(lfUpdate, _updateArgs);
		}

		public void Draw() {
			RunLuaCode(lfDraw);
		}

		// Synchronous activate (non-transition mounts): drain the coroutine to completion.
		public void Activate() {
			BeginActivate();
			while (StepActivate(out _)) { }
		}

		// Incremental activate (transition-driven): runs `activate` as a coroutine so a heavy activate + its
		// LOADING:Add/Tick blocks spread across frames behind the loading bar instead of freezing.
		public void BeginActivate() {
			// Refresh globals that are populated by TextureLoader after script construction.
			LuaScript["CHARACTERLIST"] = OpenTaiko.Tx?.LuaCharacterDb;
			LuaScript["PUCHICHARALIST"] = OpenTaiko.Tx?.LuaPuchicharaDb;
			// No full collection after activate: the active stage allocates every frame, so its own collector
			// clears what activate left, without a full-heap pause on every stage entry
			tBeginYieldable(lfActivate, collectWhenDone: false);
		}
		public bool StepActivate(out float progress) => tStepYieldable(out progress);

		public void Deactivate() {
			RunLuaCode(lfDeactivate);
		}

		#endregion

		#region [Extra events]

		// onStart runs as a coroutine (BeginOnStart + StepOnStart per frame) so heavy loading spreads across
		// frames instead of freezing the render thread.
		public void BeginOnStart() => tBeginYieldable(lfOnStart);
		public bool StepOnStart(out float progress) => tStepYieldable(out progress);

		public void AfterSongsEnum() {
			// a skin reload rebuilds these lists after script construction (as in BeginActivate)
			LuaScript["CHARACTERLIST"] = OpenTaiko.Tx?.LuaCharacterDb;
			LuaScript["PUCHICHARALIST"] = OpenTaiko.Tx?.LuaPuchicharaDb;
			RunLuaCode(lfAfterSongEnum);
		}

		public void OnDestroy() {
			RunLuaCode(lfOnDestroy);
		}

		#endregion



		public void AttachExitCallBack(Func<string, string?, string?, int> cb) {
			StageExitCallBack = cb;
		}

		// Exit is a raw Lua C function (registered in the ctor), not an NLua delegate: NLua can't pad a
		// fixed-arity delegate, but scripts call Exit() / Exit("play") / Exit("title", nil) / Exit(t,n,"fade")
		// with 0-3 args. Reads the stack directly so any arity + nil is fine.
		//   target — "title"/"play"/"stage"/"legacy" (missing ⇒ "title"); name — module/legacy key;
		//   transition — Transitions/ module name (omitted ⇒ default).
		// Static + [MonoPInvokeCallback] so the native->managed thunk is AOT-pre-generated (iOS forbids JIT).
		// The owning instance (for StageExitCallBack) is resolved from the calling Lua state via _exitInstances.
		private static readonly KeraLua.LuaFunction _exitCFunction = ExitFromLua;   // kept alive while registered
		private static readonly System.Collections.Concurrent.ConcurrentDictionary<IntPtr, CLuaStageScript> _exitInstances = new();
		private sealed class ExitMapEntry : IDisposable {
			private readonly IntPtr _key;
			public ExitMapEntry(IntPtr key) { _key = key; }
			public void Dispose() => _exitInstances.TryRemove(_key, out _);
		}
		[MonoPInvokeCallback(typeof(KeraLua.LuaFunction))]
		private static int ExitFromLua(IntPtr statePtr) {
			try {
				var L = KeraLua.Lua.FromIntPtr(statePtr);
				int n = L.GetTop();
				_exitInstances.TryGetValue(L.MainThread?.Handle ?? statePtr, out var self);
				string target = (n >= 1 && !L.IsNoneOrNil(1)) ? (L.ToString(1) ?? "title") : "title";
				string? name = (n >= 2 && !L.IsNoneOrNil(2)) ? L.ToString(2) : null;
				string? transition = (n >= 3 && !L.IsNoneOrNil(3)) ? L.ToString(3) : null;
				int rv = self?.StageExitCallBack != null ? self.StageExitCallBack(target, name, transition) : 0;
				L.PushInteger(rv);
				return 1;
			} catch (Exception e) {
				System.Diagnostics.Trace.TraceError("Exit() failed: " + e);
				return 0;
			}
		}


		// Handle resources independently in Lua stages
		public CLuaStageScript(string dir, string name, string? texturesDir = null, string? soundsDir = null, bool loadAssets = false) : base(dir, texturesDir, soundsDir, loadAssets) {
			_stageName = name;

			try {
				lfUpdate.Load(LuaScript);
				lfDraw.Load(LuaScript);
				lfActivate.Load(LuaScript);
				lfDeactivate.Load(LuaScript);
				lfOnStart.Load(LuaScript);
				lfAfterSongEnum.Load(LuaScript);
				lfOnDestroy.Load(LuaScript);

				// Call "return Exit(target, name, transition)" in the Lua stage's update function to exit the
				// stage. Registered as a raw C function (see ExitFromLua) so any arg count / nils work.
				// Map this Lua state to this instance so the static Exit C function finds StageExitCallBack.
				_exitInstances[LuaScript.State.Handle] = this;
				listDisposables.Add(new ExitMapEntry(LuaScript.State.Handle));
				LuaScript.State.Register("Exit", _exitCFunction);

			} catch (Exception e) {
				Crash(e, $"initializing {nameof(CLuaStageScript)}");
			}

		}

	}
}
