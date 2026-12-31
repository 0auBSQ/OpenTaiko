namespace OpenTaiko;

/// <summary>The game's own Lua globals.</summary>
internal static class GameGlobals {
	internal static void Register(CLuaScript script) {
		string dir = script.strDir;
		bool writable = script.IsWritable;

		script["info"] = new CLuaInfo(dir);
		script["NET"] = new Rooms();   // P2P online core (OpenTaiko Online protocol)
		script["VIDEO"] = new Videos(script.Owned<Video>(), dir);
		script["AVIUTL2"] = new AviUtl2Projects(script.Owned<AviUtl2Project>(), dir);   // AviUtl2 projects (.aup2), played like a video
		script["INPUT"] = new LuaInputFunc();
		script["REPLAY"] = new LuaReplayFunc();   // list a chart's replays + start watching one
		script["NAMEPLATE"] = new LuaNameplateFunc();
		script["NAMEPLATESLIST"] = new LuaNameplatesDatabase();
		script["CONFIG"] = writable ? new LuaConfigIniFunc() : new LuaROConfigIniFunc();
		script["SONGMOUNT"] = new LuaSongMountFunc(dir);   // read the song the host just confirmed (for online sync)
		script["THEME"] = new LuaThemeFunc(writable);
		script["DATABASE"] = writable ? new DataStores(dir) : new ReadOnlyDataStores(dir);
		script["SQL"] = new SqlDatabases(dir, writable);
		script["CHARACTER"] = new LuaCharacterFunc();
		script["STORAGE"] = new LuaStorageFunc(dir, writable);
		script["PLAYSTATE"] = new LuaPlayStateFunc();
		script["LANG"] = new LuaLangFunc();
		script["MODICONS"] = new LuaModIconsFunc();
		script["HITSOUNDSLIST"] = new LuaHitsoundsDatabase();
		script["VIRTUALSLOTS"] = new LuaVirtualSlotManager(writable);
		script["DANBUILDER"] = new LuaDanBuildFunc(writable);
		Refresh(script);

		if (writable)
			script["GetSaveFile"] = (Func<int, LuaSaveFile?>)GetSaveFile;
		else
			script["GetSaveFile"] = (Func<int, LuaROSaveFile?>)GetROSaveFile;
		script["RequestSongList"] = (Func<LuaSongListSettings, LuaSongList>)(settings => new LuaSongList(settings));
		script["GenerateSongListSettings"] = (Delegate)LuaSongListSettings.Generate;
		script["IsSongsEnumerating"] = (Func<bool>)(() => OpenTaiko.EnumSongs?.IsEnumerating ?? false);
		// IsSongsEnumerating is also false before the scan starts
		script["IsSongsEnumDone"] = (Func<bool>)(() => OpenTaiko.EnumSongs?.IsSongListEnumCompletelyDone ?? false);
	}

	// lists made by the texture loader, after a script or on a skin reload
	internal static void Refresh(CLuaScript script) {
		script["PUCHICHARALIST"] = OpenTaiko.Tx?.LuaPuchicharaDb;
		script["CHARACTERLIST"] = OpenTaiko.Tx?.LuaCharacterDb;
	}

	private static bool IsPlayer(int player) {
		if (player >= 0 && player < OpenTaiko.MAX_PLAYERS) return true;
		LogNotification.PopError($"Invalid player index in lua module, expected [0,{OpenTaiko.MAX_PLAYERS - 1}]");
		return false;
	}
	internal static LuaROSaveFile? GetROSaveFile(int player)
		=> IsPlayer(player) ? new LuaROSaveFile(OpenTaiko.SaveFileInstances[player], player) : null;
	internal static LuaSaveFile? GetSaveFile(int player)
		=> IsPlayer(player) ? new LuaSaveFile(OpenTaiko.SaveFileInstances[player], player) : null;
}
