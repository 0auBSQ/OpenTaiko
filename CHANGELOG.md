# Changelog

## [0.7.0.29] - 2026-12-27 (Beta)

- [Feat] 3D engine refactoring, fixes and additions (Less laggy My Room and fix broken lighting)

## [0.7.0.28] - 2026-12-20 (Beta)

- [Chore] Add extra nameplates its cool stuff please update

## [0.7.0.27] - 2026-12-17 (Beta)

- [Enhancement] Minor memory and performance enhancements for textures and 3d elements
- [Experimental] Move post process shaders on the 3D engine to be sendable from Lua modules (no incidence on current OWM stages)

## [0.7.0.26] - 2026-12-13 (Beta)

- [Feat] Optional #NEXTSONG field to play a video full screen before that dan song's reveal (e.g. `#NEXTSONG Title,Subtitle,Genre,song.ogg,350,80,10,3,true,video.webm`), skipped if the dan is already failed by then
- [Enhance] Play WebM videos (VP8/VP9) with their transparency
- [Fix] WebM videos having no length

## [0.7.0.25] - 2026-12-12 (Beta)

- [Feat] Add dan and tower unlock conditions: dan clear status and gold (dc), dan songs reached (dr), tower badge (tb), highest tower floor reached (currently with any mods but might be rebalanced in the future) (tf) and tower lives left on a clear (tl)
- [Enhance] Genre unlock conditions (sg) now show the genre's folder title (box.def TITLE localized) instead of the raw genre name, falling back to the genre name
- [Fix] .optktct towers no longer copy their linked song's genre and jacket
- [Fix] Read a .optktct tower's Unlock.json from its own folder instead of its linked song's folder

## [0.7.0.24] - 2026-12-12 (Beta)

- [Fix] Student palette in my room carrying over when changing characters

## [0.7.0.23] - 2026-12-12 (Beta)

- [Fix] Ignore input override on Windows to prevent mojibake paste due to weird .NET ANSI != UTF-8 schenanigans

## [0.7.0.22] - 2026-12-12 (Beta)

- [Feat] Provide a Lua call for hidden dan songs until they are reached

## [0.7.0.21] - 2026-12-06 (Beta)

- [Enhance] Refine skin validation: Warn and allow missing preview image; log all missing required stages

## [0.7.0.20] - 2026-11-23 (Beta)

- [Feat] Add INPUT extra methods in the Lua API to get input events in the input thread

## [0.7.0.19] - 2026-11-23 (Beta)

- [Feat] Add CONFIG:GlobalOffsetMs to the Lua API

## [0.7.0.18] - 2026-11-22 (Beta)

- [Fix] Add the replay version 700 that handles multiplayer charts (Player Side) and bongos game mode

## [0.7.0.17] - 2026-11-22 (Beta)

- [Fix] Fix missing dlls not included in the release zip

## [0.7.0.16] - 2026-11-21 (Beta)

- [Fix] Attach clipboard on Linux (969)
- [Fix] Update window title on sound device change (963)

## [0.7.0.15] - 2026-11-21 (Beta)

- [Fix] Catch failure to load FFmpeg and/or lmdb libraries and allow to run the game with those disabled when it happens (at a specified tradeoff)

## [0.7.0.14] - 2026-11-21 (Beta)

- [Fix] Fix rare glitched text glitch due to stale memory on the text renderer

## [0.7.0.13] - 2026-11-20 (Beta)

- [Fix] Fix issue causing misses on other players autoplays

## [0.7.0.12] - 2026-11-19 (Beta)

- [Fix] Move theme settings to global to prevent them being wiped on skin update
- [Fix] Results Background were still parsed through the legacy Backgrounds folder and script which is unintended behavior

## [0.7.0.11] - 2026-11-16 (Beta)

- [Feat] Add a background state command allowing to hide Dancers and Mobs for custom game modes
- [Enhancement] Reduce the polygon count of the Jukebox in My Room
- [Chore] Add `--stage` in command line to open the game directly on a given global stage to facilitate their testing
- [Chore] 3D engine additions for experimental/unreleased stages yet (no changes in my room/tower select) and minor optimizations

## [0.7.0.10] - 2026-11-13 (Beta)

- [Fix] Add an effort value for charts to avoid rewarding too much charts with very little notecount and very high set level

## [0.7.0.9] - 2026-11-13 (Beta)

- [Feat] Add new nameplates and hide the name of secret nameplate types until obtained to prevent spoilers
- [Fix] Tower play length bonus (for coins) now take account of the song speed in its calculation

## [0.7.0.8] - 2026-11-13 (Beta)

- [Fix] `LuaVideo` volume defaulted to play at full volume regardless of volume settings, until manually adjusted to different volume after initialized
- [Fix] "Collection was modified" exception was possible when changing volume settings while opening video with audio
- [Fix] `CSound`: Ensure using playable stream instead of decoding-only stream when mixer is not used, for all sound APIs
- [Fix] `CSound` stream was not freed when `TempoCreate` or `ChannelGetAttribute` failed for non-user `CSound`s
- [Enhance] Increase sound panning precision to float and Volume precision to double
- [Test] Check for mastered volume in `VideoAudioTests.VideoPacketsMuxedAheadOfAudio_StillStart()`
- [Chore] Fix edited `git add -p` patches to existing codes with trailing spaces could not be applied because NVim respects .editorconfig and removed the trailing space

## [0.7.0.7] - 2026-11-08 (Beta)

- [Feat] Add extra my room items
- [Enhancement] Minor global modules UI enhancements
- [Enhancement] Contacts page in the phone for numbers you got from other characters

## [0.7.0.6] - 2026-11-07 (Beta)

- [Enhancement] 3D engine minor additions and optimizations

## [0.7.0.5] - 2026-11-04 (Beta)

- [Feat] Allow to sell no longer used furniture via the recycle bin
- [Feat] Support decimal difficulties on dans
- [Feat] Support custom metadata on .optktci/m/t charts
- [Enhancement] Improve My Room's Workbench UI and make the Placeholder Matrix colorable

## [0.7.0.4] - 2026-11-04 (Beta)

- [Enhancement] Various minor additions reducing lag spikes

## [0.7.0.3] - 2026-11-03 (Beta)

- [Feat] Add a Chart Videos tab in My Room's TV

## [0.7.0.2] - 2026-11-01 (Beta)

- [Fix] Characters and Puchis didn't provide custom unlock texts and hidden indexes on their API

## [0.7.0.1] - 2026-11-01 (Beta)

- [Fix] Ignore skins older than 0.7.0.0 to prevent missing _boot obscure issues
- [Fix] Autobuild script did exclude recursively folders with Songs excluding actually important stages folders

## [0.7.0.0] - 2026-11-01 (Beta)

(Note that 0.6.0 skins are no longer supported from this version)

### Major changes

- New My Room: decorate your own room, play your songs on the jukebox, rewatch cutscenes and visit the rooms of other local players
- Pagoda of the Unknown, in The Fox Dojo: climb a run of randomized Dan floors, with Ume's story along the way
- Intro Nokon: a music quiz where you name the song from its intro, for 1 to 5 players
- Replays: watch your best plays again from song select
- Port to .NET 10

### New features

- OpenTaiko's General Store: spend your coins on new goods refreshed daily
- Online Lobby (Beta): play together through a room code (off by default, as sharing a room code shares your IP address)
- Event Mode: a kiosk mode for conventions, with a play limit and a timer on the song choice (OWM specific)
- Custom Stages menu, to play stages made by the community
- New result screens (regular, Dan and Survival Mode) and a new Survival Mode select
- Search, sort and favourites in song select, plus a "Recommended for beginners" folder
- Note and judgement skins, selectable in the settings
- Hidden and Flashlight in the Stealth mod, and the Dynamic Beat fun mod
- Master Volume, Window Mode (windowed, fullscreen or borderless) and Render Resolution settings
- Characters can come in several colour palettes, and AI Battle has its own opponent character
- Chart compatibility modes (`COMPAT:`), so charts written for TaikoJiro or TJAPlayer3 play as their charters intended, plus new TJA commands
- Experimental support for `.osu` charts via the `.optktci` format
- `.optktcm` and `.optktct` formats to make Dan and Tower charts from existing charts
- Game event broadcasting, for stream overlays and other tools
- Export gameplay videos from the command line
- Something cool if you gather the 4 keys...
- Full Lua API for skins, stages and characters, documented in nine languages

### Changed features

- AI Battle opponents hit with more human-like timing and use the same randomized mods as you
- Level 3 and 5 judge zones retuned
- Auto-roll no longer depends on the frame rate, and its speed can be set
- Faster song loading and fewer lag spikes during play
- Text in any language displays correctly, falling back to other fonts for missing characters
- On Windows, the game follows changes of the audio output device
- Many crash, softlock and sound fixes, including Linux/Wayland startup and the Windows taskbar icon
- Base structure for iOS and Android future releases

## [0.6.0.112] - 2026-10-30 (Beta)

- [Fix] Network pinging can crash due to Math.Abs() negated long.MinValue when checking the timestamp

## [0.6.0.111] - 2026-09-12 (Beta)

- [Fix] Graphics Device and inputs not being properly initialized when used with OpenTaiko Hub 0.2 or newer

## [0.6.0.110] - 2026-09-05 (Beta)

- [Chore] Add EXFA unlocks to SongUnlockables.db3

## [0.6.0.109] - 2026-08-15 (Beta)

- [Fix] Song list enumeration not started at launch every next time since 0.6.0.108, because StartUp stage had always been mistreating system sound done loading as song list done enumerating long before exposed as a bug in 0.6.0.108
- [Fix] Lessen song list enumeration start condition to not rely on transition edge
- [Feat] Can now hit don on the main menu to enter the game by shrandonm (adapted)
- [Fix] Could not exit from song select screen if no songs are available
- [Fix] Unknown nameplate ID crashed 0.6.0 Heya screen
- [Fix] Stop replay from containing old inputs before retrying [0.6.1 backport]
- [Fix] Mac BASS audio driver configuration by shrandonm (adapted)
- [Fix] dx11 color issue [0.6.1 backport]

## [0.6.0.108] - 2026-07-18 (Beta)

* [Fix] MIDI input crashed, fixed by updating managed-midi to 1.10.2, which includes the fix for wrong WinMM MIDI header structure
* [Fix] Input thread concurrency crashed SDL event handling, fixed using modified window loop with mutex access to `DoEvents()`
* [Fix] Kusudama never downgraded to regular Balloon since 0.6.0.106
* [Fix] Rotated barline suddenly disappeared near left or right screen edges
* [Fix] built-in dev skin: Playing All-Perfect animation in 5P mode truncated out its SENote lane part forever
* [Feat] Restore the readme screen requiring <kbd>Enter</kbd> removed in 0.6.0.106 and allow song list enumeration at the screen
* [Chore] Pin release version in `linux_installer_standalone.bash` for release assets in auto build
* [Fix] speculative wayland fix [0.6.1 backport]

## [0.6.0.107] - 2026-05-23 (Beta)

- [Chore] Add Unlockables for Chapter 7 (and few more)

## [0.6.0.106] - 2026-05-01 (Beta)

- [Fix] Custom metadata handling:
- [Fix] Course-global metadata (`.FORCEGAUGE`, `.BOOMRULE`) ignored non-selected difficulties and headers past the selected player-side
- [Fix] Respecifying custom metadata caused exception and prevented setting metadata, notably for overriding pre-`COURSE:` headers in individual COURSEs and for each player-side under same difficulty
- [Fix] Separate (actual in-game) player-side custom metadata from (on song list) course-global metadata
- [Fix] Separate and fix issues of (on song list) COURSE-global metadata and (in-game) player-side metadata:
- [Fix] Misjudging branched chart for deduplicating unended roll or unknown note warning
- [Fix] Make in-game LEVEL: use the value set for each player-side as in TaikoJiro (affects gauge difficulty and Discord gameplay status), making "deceptive star rating" work (0auBSQ/OpenTaiko#625)
- [Fix] `#NM`/`BM`/`HBSCROLL` before `#START` affects next player-sides' charts
- [Optimize+Enhance] Improve Kusudama multiplay matching:
- [Optimize] Speed up multiplay Kusudama matching
- [Enhance] Allow Kusudamas if in single play or if put almost consistently in branched section
- [Enhance] Downgrade Kusudama to balloon if length does not almost match
- [Enhance] Prevent multiple Kusudamas from matching to a single Kusudama and not downgrading to balloons
- [Fix+] Multiplayer Kusudama handling (+ details)
- [Fix] Properly handle overlapped Kusudamas as individual notes instead of accumulate pop count
- [Fix] P2+ character(s) could not return to default animation after Kusudama clear or fail
- [Enhance] Implement non-shin-uchi Potato (Kusudama) clear bonus (0auBSQ/OpenTaiko#297) (reduced bonus past bonus border, all players gain score when clear)
- [Enhance] Reduce score per Kusudama hit in multiplayer: 1: 100pts, 2: 50pts, 3: 30pts, 4-5: 20pts
- [Feat] Initial `#PARTNERNOTE` command support (0auBSQ/OpenTaiko#827) (only display notes' "hand"/link, if having neighbors)
- [Fix] Wrongly selected first pre-`COURSE:` (Oni) charts matching current player-side when the intended chart (possible not Oni) is defined after `COURSE:`
- [Feat] Support multiplayer chart beyond `STYLE:2` (accessible up to `STYLE:5` in game)
- [Fix] 0.6.0.103 broke log file output due to wrong initializing order, cause found by _griefsyndrome & stephen-huan (0auBSQ/OpenTaiko#917)
- [Fix] 0.6.0.103 made AI battle song-end animation played for AI
- [Fix] 0.6.0.103 caused abnormal long fading out when exiting AI battle after song-end animation has been played
- [Fix] AI battle sections were not finished and counted as failed when song ends before `#END`
- [Fix] Recorded high score included last scored hit twice
- [Fix] Gameplay failed immediately at start and notes seemed to be in `#SCROLL 0` after disabling Kanpeki mode after Kanpeki fail
- [Fix] Autorolls were not disabled when failed mid-song
- [Enhance] Stop counting judgements after failed mid-song
- [Optimize] Major optimizing for note-count-heavy charts:
- [Fix] Buffered input was never enabled until reloading Config.ini
- [DeFeat] Remove the option to disable buffered input (now always enabled) to simplify input handling
- [Feat] Allow finer input timestamp than draw FPS by polling input in a separate thread (period >= 1ms)
- [Chore] Fix (unused) `CLagLogger` was not excluding Bongo rolls
- [Fix] Report note hit offset was always positive
- [Fix] Mid-branch `#GAMETYPE` affected notes from other branches
- [Fix] Dan-i could give wrong result in result screen due to notes after song-end animation plays
- [Feat] prevent pause (<kbd>Esc</kbd> and <kbd>F1</kbd>) buffering (back-ported from 0.6.1)
- [Fix] Fuseroll explodes did not update Dan-i states immediately
- [Feat] Penalize Boom judgement as BAD in AI battle mode
- [Fix] Autoplay could still play hit-types notes after mid-song failure
- [Fix] Prevent mid-song failure from being treated in result screen and from being recorded as clear
- [Fix] Reloading song list in setting while song list is enumerating crashed the game, due to: 1. using no longer implemented `Thread.Abort()`; 2. resetting song index when song list is empty
- [Optimize] Speed up `OnlineLounge` song list update by avoiding removing list elements in middle
- [Feat] Properly remember cursor position in Dan-i and tower select menu (0auBSQ/OpenTaiko#664)
- [Feat] Remember cursor position in last entered descendant folders in Dan-i and tower selection screen
- [Fix] Dan-i and tower song select menu missed songs if a dan-i/tower root `box.def`'s song genre matches the keyword or if multiple dan-i/tower roots exist
- [Fix] Online song downloaded to wrong folder if the download folder is not placed in the root song folder
- [Enhance] Smoothen the animations in the song loading screen using async loading (back-ported from 0.6.1)
- [Perf] Stop creating a temporary list of the entire expanded song list every time the cursor moves in song select menu
- [Fix] Closing nested folder misplaced the selection cursor in TJAP3 folder mode (only show items in current folder)
- [Fix] Reloading song list or <kbd>Esc</kbd> at result screen made song selection cursor jump to the root song folder
- [Fix] Prevent desynced song state when closing song folder or reloading song list
- [Fix] Best scores database was not reloaded after running Import Score.ini Files command (0auBSQ/OpenTaiko#681)
- [Fix] `#GOGOSTART`/`END` in non-branched sections failed to set per-branch go-go state (for planned Jiro1 mode)
- [Fix] `.BOOMRULE:Ratio`: Branched bombs & fuzerolls used wrong branch for gauge penalty at-or-after branch judge point and before actual branch point
- [Enhance] Log C# stack trace for Lua errors
- [Chore] Simplify simple Lua function calling using `RunLuaCode` for `ScriptBG`
- [Fix] Calling missing Lua function now only emit a readable warning instead of hard error
- [Enhance] Refine Lua errors by properly including (simplified) script file path and class name
- [Fix] Pressing and releasing a key within 1 frame was ignored except for (now always buffered) gameplay input
- [Fix] <kbd>Esc</kbd> issues: Spamming <kbd>Esc</kbd> restart exit animation in gameplay quit, dan-i select (also fix characters flicking), my room, online lounge (also fix "Return to main menu" hid menu); fix tower exit sound overlapped with menu sound
- [Chore] Prevent caught exception for inserting implicit `#END` at music end if music does not exist or failed to load
- [Fix] (Puchi) Character index out-of-range crashes (backported from 0.6.1)
- [DeFeat] Remove the readme screen requiring <kbd>Enter</kbd> (backported from 0.6.1)
- [Fix] File-global header `HEADSCROLL:` had no effects
- [Chore] Show in-game `LEVEL:` and custom headers in `ImGui` debug window > Stage
- [Fix] Extra regular balloon was drawn above currently rolling Fuze roll
- [Enhance] Better Partner note display: Downgrade to non-Partner note if no neighbors (0auBSQ/OpenTaiko#829)
- [Enhance] Better Partner note display: Hide hands/links to non-neighbors
- [Chore] Simplify note drawing and update hands/links counter per frame, not per note
- [Fix] Frame-interval-dependent animations were inaccurate due to loss of sub-ms precision (character, dancer, Lua scripts using `DeltaTime`)
- [Fix] Partner note's links/hands misaligned by default except for SimpleStyle (720p)
- [Fix] built-in dev skin: Playing dan-i consecutively made dan-i end animation only play properly for the first time
- [Fix] Song title and gauge disappeared after failing mid-song or quitting song after song-end animation plays
- [Feat] Update/cancel song-end/mid-song-fail animation when clear/dan-i status changes
- [Fix] Red-passed less-type dan-i gauges failed to update to red-pass colors at end of play
- [Fix] Section score cleared after last AI battle section
- [Fix] Song-end/mid-song-fail animation failed to refresh on skin reload until played in different game mode (regular, Dan-i, Tower, & AI battle) (0auBSQ/OpenTaiko#914)
- [i18n] Localize the "Now enumerating songs. Please wait..." message
- [Chore] Fix line end broke scripts for Linux (0auBSQ/OpenTaiko#916)
- [Chore] Fix install-dotnet-sdk.sh did not install .NET 8.0 required by current OpenTaiko, but installed .NET 7.0 instead
- [Chore] replace singleton for floormanagement by play-scope instance (0.6.1)
- [Chore] move some important variables out of `CStageSongSelect` (0.6.1)
- [Chore] move currently selected song out of the song select class. (0.6.1)
- [Chore] Make `CActFIFO*` classes all derived from abstract `CActFIFOBase` (new)

## [0.6.0.105] - 2026-04-04 (Beta)

- [Enhancement] Increase the amount of coins obtained in Easy, Normal, Hard difficulties
- [Enhancement] Cap the level to 13 and the song speed to x2 in the coins calculation formula
- [Enhancement] Add the possibility to unlock Stormrider's Bolt and linebreak via coins to prevent a too long grind for the events
- [Enhancement] Make one of the unlock condition texts for the April Fools 2026 event clearer
- [Chore] Change the unlock condition for Another Reality from Full Combo Neptune's Lullaby to 200 Coins

## [0.6.0.104] - 2026-03-29 (Beta)

- [Feat] Getting a cutscene now sets a global trigger on results screen activation to be usable in unlockables (retroactive for cutscenes that play only once)
- [Chore] Keep a dictionary of all custom metadata (starting by .) in a chart for future usage in 0.6.1
- [Chore] Unlock conditions for and soar through the universe (ch6) and cocoa break (Dashy's Depictions)

## [0.6.0.103] - 2026-03-28 (Beta)

- [Feat] New TJA header `.FORCEGAUGE:`, which forces the gauge type for the player-side
- [Feat] New TJA header `.BOOMRULE:`, which specifies the gauge penalty of the BOOM judgement for the player-side
- [Feat] Multi-value `SCENEPRESET:` (separated by comma (`,`)) for TJA and box.def to randomly use one of specified scenes
- [Feat] Add new branch condition rules and ranges (based on (0auBSQ/OpenTaiko#807))
- [Feat] Rotate barlines according to scroll direction like in TaikoJiro2
- [Feat] Support reading `inf` and `infinity` (case-insensitive) in TJA as `Infinity`
- [Enhance] TJA `#BRANCHSTART:` Allow omitting comma (,) between multi-letter condition type and value, and reject unknown type or range
- [Enhance] Make the following header per-player-side: `GAME:`, `HIDDENBRANCH:`, `SIDE:`, `LIFE:`, `TOWERTYPE:`, `DANTICK:`, `DANTICKCOLOR:` (specifying them before the first `COURSE:` sets the default value of all difficulties)
- [Enhance] Make TJA NOTESDESIGNER headers per-player-side and respect difficulty number if defined before the first `COURSE:` in TJA
- [Enhance] Adjust gameplay stack order to be debug texts > fading-in/out > lyrics > training UI > OBJ > notes > background and training bar (from top layer to bottom layer)
- [Enhance] Make log more complete (Allow logging to file before reading Config.ini, log exception in some empty catches, set up inner exceptions in nested throws)
- [Fix] Big note branch score was not tracked
- [Fix] Game crashed when the played OBJ command contains non-registered obj name
- [Fix] Eased value for OBJ command was truncated to int
- [Fix] Not all OBJ/CAM command states were reset properly on retry
- [Fix] CAM commands failed to apply to the main screen
- [Fix] `#BORDERCOLOR` command had no effects
- [Fix] Lyrics and OBJs could not hide when retry or rewind
- [Fix] OBJ & CAM commands did not respect play speed
- [Fix] `#SUDDEN` move offset had no effects
- [Fix] `#ENABLEDORON` & `#DISABLEDORON` were not per-player and did not reset after retrying gameplay
- [Fix] `#SUDDEN` could not hide SENote and `#ENABLE`/`DISABLEDORON`, `#SUDDEN`, note hidden upon hit, & balloon appear during popping interfered with each other
- [Fix] TJA `#SCROLL` could not parse number containing Infinity successfully
- [Fix] TJA `#SUDDEN` could not handle Infinity values
- [Fix] `#DELAY Infinity` crashed the game
- [Fix] Could not select difficulties with `LEVEL:Infinity` or negative value (needs hard reloading song list)
- [Fix] `LEVEL:10.45` displayed as 10+, `LEVEL:12.95` as 12(-) (for examples) due to unintended rounding
- [Fix] COURSE-scope headers ignored the default scope before the first `COURSE:`, broken some charts made for TaikoJiro
- [Fix] Invalid commands starting with `#BRANCHSTART` made the difficulty treated as branched chart
- [Fix] Pre-COURSE LEVEL: broke difficulty available test (0auBSQ/OpenTaiko#625) (needs hard reloading)
- [Fix] Per-player-side headers beyond selected player-side chart not ignored, broke per-player-side BALLOON and other headers
- [Fix] Displayed puchi/character coin multiplier did not include rarity multiplier in Heya
- [Optimize] Stop processing finished or truncated OBJ/CAM commands
- [Chore] Decompose `EBranchConditionType` into `Exam.Type`, `EBranchCondBig`, & `Exam.Range`
- [Chore] Simplify CAM command handling during gameplay
- [Chore] Fix `CLang.GetExamName()` matched exam type by raw int and would break if Exam.Type changes

## [0.6.0.102] - 2026-03-24 (Beta)

- [Fix] 0.6.0.101 made Pause -> Resume made chart jumped to song start due to the main timer was not reset correctly

## [0.6.0.101] - 2026-03-24 (Beta)

- [Optimize] Skip texture loading when calling AddGraph() in BG Lua Script multiple times with same filepath
- [Chore] Allow tDisposeSafely() to handle CSound and (was handled by t安全にDisposeする() (lit. tDisposeSafely)) Array
- [Optimize] Only unload song-end/fail animations for non-in-use game modes after exiting gameplay screen
- [Fix] Prevent gameplay from starting/resuming when status reset is not complete
- [Fix] "Character doesn't miss" when missed in gameplay
- [Fix] Allow gameplay to continue when hard/Kanpeki failed in AI battle mode

## [0.6.0.100] - 2026-03-22 (Beta)

- [Fix] Refine gameplay time point and fix related issues (after climbed to tower top in tower mode, 2 seconds after last note, 1 second after `#END`, 0 seconds after music ends)
- [Fix] Stop aligning branch end (except at end of song) in TJAP3 or OOS compatibility mode
- [Fix] Prevent branch judge point before last measure (or `#NEXTSONG`, or 4 beats before chart start)
- [Fix] Every player now has individual lives in Kanpeki mode
- [Enhancement] Make mid-song fail animation play per player, and stop chart right when all players have failed [WARNING: skinners might need to update `<skin>/Graphics/5_Game/9_End/ClearFailed/Script.lua`]
- [Enhancement] Missing end-of-play animation/sounds now fallbacks to red-pass (for Dan-i mode) or regular chart's animation/sounds
- [Fix] Non-keyboard devices could not use some menus due to `CKeyAssign.KeyIsPressed()` could only detect keyboard inputs (0auBSQ/OpenTaiko#908)
- [Feat] Reimplement MIDI input using managed-midi, using TJAPlayer3-f's implementation as reference (0auBSQ/OpenTaiko#612)
- [Enhancement] Remember up to 36 (from 10) input devices per device type (Keyboard and Mouse remain not remembered)
- [Fix] Ensure gameplay inputs are processed in event timestamp order
- [Fix] In training mode, prevent pausing or (un)set bookmark during playing when the keybind is also player's game input (0auBSQ/OpenTaiko#903)
- [Fix] Prevent wrong judgement window due to wrongly using "actual player index"
- [Fix] Autoplay could only properly hit 1 note per frame, could miss when game lags, and could not handle multi-hit note misses properly
- [Fix] Displayed score became less than real score when exceeding 256 score increases in a frame
- [Fix] Played song speed was old one when first playing after adjusting song speed in training mode
- [Fix] Crashes on selecting undefined difficulties (`LEVEL` before `COURSE`), again
- [Fix] Towers with missing or negative `LIFE:` immediately failed player while having 5 lives (unless using Pause -> Retry)
- [Fix] Kanpeki fail in tower chart at top floor could be judged as pass
- [Fix] Disable Kanpeki mode in training mode
- [Fix] Adlib and bomb were neither hit by autoplay nor missed and broke Dan-i condition monitoring
- [Fix] Bomb and fuze roll did not trigger hard gauges and Kanpeki mode failure
- [Fix] Tight (notelock) mode did not give BAD for empty hits since 0.6.0.93
- [Fix] Lyrics from `#LYRICS` appeared at wrong time in Dan-i mode
- [Fix] Make TJA `LYRICFILE:` alias of `LYRICS:`
- [Fix] Warn and ignore bad characters from TJA note data, for handling ill-formed comment (ignore if not digit nor letter)
- [Fix] `box.def` parsing trimmed too many characters for values and allow omitting of colon (`:`)
- [Fix] Calling `AddGraph()` in BG Lua Script twice with same filepath caused exception
- [Fix] All BG Lua script errors are now logged and shown on screen
- [Fix] Force big note firework for balloon's flying note
- [Fix] AI battle section progression bar was negative before chart start
- [Fix] Bad note position precision for extremely big/small SCROLL combined with small/big BPM values
- [Fix] Clearing fuzeroll lacked character animation
- [Fix] Roll redness fading out speed depended on framerate
- [Fix] Notes and bar lines now continue at end of song and stop when failed in tower/Dan-i/Kanpeki failure, instead of simply disappearing
- [Fix] Balloon's and fuze's remaining pop count was semi-transparent after non-balloon roll count fading out
- [Fix] Revert `#DIRECTION` behavior to TJAP3 (keep vertical scrolling of non-real `#SCROLL`), accidentally changed in v0.6.0.56
- [Fix] Characters now play clear-out + miss-down animation when failed mid-song
- [Fix] Bugs related to song end or mid-song failure animation
- [Fix] Wrong character animation played when finishing tower
- [Fix] Draw pop select menu on top, above fading in/out
- [Fix] Opened Kusudama is now shown when pause menu is open
- [Optimize] Minor optimizing for note-count-heavy charts:
- [Optimize] Pre-build name-to-index lookup dictionary for puchi charas
- [Optimize] Cache double-to-integer converted chip time
- [Optimize] Only update `chip.nLag` when the note is actually judged
- [Optimize] Make `enum NoteType` values same as channelNo to reduce conversions
- [Optimize] Skip chip post processing of TJA parsing if is for song enumeration
- [Optimize] Make `listBPM` an actual List instead of a Dictionary (due to legacy DTX parsing)
- [Optimize] Only query all input devices for gameplay once instead of `EPad.Max` (38) times
- [Optimize] Replace `OrderBy()` with in-place sort stabilized by index to eliminate temporary list
- [Optimize] song-end animation could load twice or unused sound resources by only (un)loading at (De)`Activate()`
- [Chore] Extract and use `NotesManager.GetChipGameType()`
- [Chore] Remove unused fields in `CChip`
- [Chore] Simplify input device querying
- [Chore] Merge `enum EInputDevice` into FDK's `enum InputDeviceType`
- [Chore] Simplify key assignment defining and accessing

## [0.6.0.99] - 2026-02-13 (Beta)

- [Chore] Change the unlock conditions for Assimilation
- [Chore] Add unlock conditions for the Touhou Arrangements Vol.2 folder

## [0.6.0.98] - 2026-02-08 (Beta)

- [Hitsounds] Update the Taiko hitsounds
- [Hitsounds] Add Bol and Clap histsounds

## [0.6.0.97] - 2026-02-01 (Beta)

- [Fix] Fix some wrong song unlock conditions

## [0.6.0.96] - 2026-01-30 (Beta)

- [Chore] Add unlock conditions for Chapter 6 and Project Pentjet songs
- [Chore] Add unlock conditions for Nep05, Nep08, Nep09
- [Chore] DISCARDED_DISRUPTION now also requires clearing Zealous Seeker to unlock

## [0.6.0.95] - 2026-01-18 (Beta)

- [Feat] Basic support for broadcasting game events to external processes

## [0.6.0.94] - 2025-12-12 (Beta)

- [i18n] Update spanish translations

## [0.6.0.93] - 2025-11-05 (Beta)

- [Feat] Loosen note data line syntax for future compatibility (accept if starts with digit, reject if starts with `#` or contains `:`).
- [Feat] Support forcing initial game type using `GAME:` (applies to all charts for a difficulty).
- [Feat] Make notes’ `#GAMETYPE` fixed instead of changing at `#GAMETYPE`.
- [Feat] Make input judgement skip notes not consuming the input color, allowing hitting nearby Ka+Don as Don+Ka.
- [Feat] Prevent Clap inputs from triggering AdLibs, Mines, and empty BADs in Taiko mode.
- [Feat] Allow using both Bongo drums (Po and Pa) to hit Bongo-mode balloon-type notes (autoroll also uses both).
- [Feat] Give notes displayed over overlapped rolls higher judge priority, keeping earlier notes prioritized over later-defined rolls.
- [Feat] Allow early BAD judgement for notes over overlapped rolls.
- [Feat] Stop multi-hit notes from waiting for more hits if the first hit is already BAD.
- [Feat] Make autoplay simulate game input instead of judging notes individually.
- [Feat] Make autoroll hit Bongo D (Pink) rolls and Bongo balloon-type notes using Po & Pa alternatively.
- [Feat] Make battle AI hit bombs and miss fuze rolls by AI level’s Mine judgement percentage.
- [Feat] Hide fuze roll after it explodes.
- [Enhancement] Autoplay uses Left Blue + Right Red for Bongo D (Pink) instead of Left Red.
- [Fix] Regression 0.6.0.48 widened balloon-type notes’ head timing window (17ms) to BAD window.
- [Fix] Regression 0.6.0.90 broke training mode branch switching availability check.
- [Fix] Calculated gen-4 Shun-uchi score was too high due to limiting counted balloon-type hits to ≈0.06 hits/s (1/275.56x of expected speed).
- [Fix] Crash when a chart had any <16.6 hit/s balloons but no missable notes (previously only crashed for ≈<0.06 hit/s balloons).
- [Fix] Make `#GAMETYPE` argument case-insensitive.
- [Fix] Past notes were judged from nearest to oldest (except for AdLib & Bomb).
- [Fix] Ensure only AdLib & Bomb are judged from nearest to oldest.
- [Fix] Give future non-BAD more priority over past BAD.
- [Fix] Prevent missed notes from being judged.
- [Fix] Hitting every big note with big note judgement or KaDon/(Pink)D gave an empty BAD in note lock mode.
- [Fix] Multi-hit notes were not judged by the first hit.
- [Fix] Multi-hit notes and roll-type notes ignored input timestamp.
- [Fix] Ensure waiting multi-hit notes for past judgement are searched.
- [Fix] Empty BAD behavior in Tight (note lock) mode broke all players’ combo and lacked stage failure, Tower damage, and Dan-i combo break.
- [Fix] Single-hit big note closely followed by unhit notes was judged as miss.
- [Fix] Prevent hitting a roll from being mistaken as hitting a multi-hit note.
- [Fix] Balloon-type roll speed of puchi chara autoroll skill varied with song speed.
- [Fix] Autoplay was not single-hitting big notes when big note judgement disabled.
- [Fix] Autoplay used wrong hand for non-roll-type notes.
- [Fix] Make autoroll independent of rolled count and fix only first autoplayer hit Kusudama.
- [Fix] Game type (Taiko or Bongo) failed to reset when seeking within or exiting training mode.
- [Fix] Replay did not record inputs after last note.
- [Fix] Incorrect training mode branch switching point in empty measures (now uses last reached measure).
- [Fix] Autoroll hit flash was always red even for colored Bongo rolls.
- [Fix] Autoplay made big notes’ flying note small.
- [Fix] Autoplay played drum sounds for wrong player.
- [Fix] Ensure both lane flashes start when autoplay hits Purple or D (Pink) notes.
- [Fix] Wrong `#SPLITLANE` offset amount of Bongo rolls.
- [Fix] Bongo double and clap notes were not centered in `#SPLITLANE`.
- [Fix] Bongo double roll placed into Po (red) lane in `#SPLITLANE`.
- [Fix] SENotes calculation ignored Kusudama, Handed notes, Bomb, Adlib, and Konga rolls.
- [Fix] SENotes for `I` and `H` defaulted to Don/Pon.
- [Fix] Bongo double roll’s SENote was not small roll’s but Taiko big roll’s.
- [Fix] Bongo clap roll’s flying note was Pa (Yellow).
- [Fix] Prevent big note effects of Konga notes.
- [Fix] Prevent flying notes from changing when `#GAMETYPE` changes.
- [Fix] Hit flash colors were not adjusted to `#GAMETYPE` changes.
- [Fix] Hitting or missing Fuze roll or Bongo rolls made character emit runners.
- [Fix] Character’s miss animation did not play for BOOM judgement.
- [Fix] Big variant of note explosion around judge mark was never used.
- [Fix] Wrong roll counter number if multiple rolled bar rolls overlapped.
- [Fix] Notes waiting for more hits were not aligned vertically to judge mark.
- [Fix] Wrong flying note fade-out mask shape for Kadon and Konga notes.
- [Fix] Prevent AdLib hits from emitting flying notes.
- [Fix] Missing big note explosion around judge mark when hitting bigly OK.
- [Fix] Big note effects played for small hits on big notes.
- [Fix] Big roll’s flying notes lacked firework tail.
- [Fix] Overlapped judge text and explosions rendered twice.
- [Fix] Autoroll flying notes appeared doubled.
- [Fix] Input sound played when balloon-type note clear sound played.
- [Fix] Hitting balloon-type notes with real input played hit sound twice.

## [0.6.0.92] - 2025-10-20 (Beta)

- [HotFix] Fix gauge not decreasing correctly on miss due to the previous version

## [0.6.0.91] - 2025-10-20 (Beta)

- [HotFix] Fix non-branched charts had no gauge increment nor damage due to the previous version

## [0.6.0.90] - 2025-10-19 (Beta)

- [BugFix] - Fixed incorrect gauge increment or damage for notes near branching points
- [BugFix] - Fixed gauge damage rate typo in branched charts causing wrong GOOD rate
- [BugFix] - Fixed missing roll head processing for Bongo roll heads (I & H)
- [BugFix] - Fixed missing or broken branch transition animations
- [BugFix] - Fixed wrong color when branching to Normal with transparent background
- [BugFix] - Fixed branch text not fading out and inconsistent positioning
- [Enhancement] - Refined branch text animation with easing and resolution scaling
- [BugFix] - Fixed wrong starting branch after branched charts in Dan-i or training mode
- [BugFix] - Fixed missing initial branching animation for non-Normal HIDDENBRANCH charts
- [BugFix] - Fixed branch text not displaying if #LEVELHOLD appears before first branch
- [Feat] - Added branch text scroll animation into note lane
- [Feat] - Unhid branch after training mode branch switch for HIDDENBRANCH charts
- [Feat] - Ported and refined TJAP3(tpz)’s branch guide for non-autoplay P1
- [BugFix] - Fixed incorrect CalcType.Quintic EaseInOut() easing calculation
- [Feat] - Treated empty or unrecognized #BRANCHSTART as “keep current branch” for parsing safety
- [BugFix] - Made branch requirement judgment consistent with TaikoJiro
- [BugFix] - Fixed and refined branch judge point behavior and timing
- [BugFix] - Fixed unended rolls caused by branched roll head + non-branched roll end
- [BugFix] - Fixed incorrect branch change point timing and barline behavior
- [BugFix] - Fixed all branches’ notes displaying before first branch
- [Feat] - Made #BARLINE display per-branch
- [BugFix] - Fixed wrong character animation speed and scroll position between branch points
- [BugFix] - Replaced in-branch visibility check with CChip.bVisible
- [BugFix] - Fixed #LEVELHOLD applying to all branches instead of only its own
- [BugFix] - Improved TJA branch parsing correctness and missing definitions handling
- [Enhancement] - Ensured consistent BPM, time signatures, and branch alignment
- [Feat] - Handled branch changes by note definition order (Daijiro 2/3 behavior)
- [Feat] - Made several commands (#BARLINEOFF/ON, #GOGOSTART/END, #NM/BM/HBSCROLL, #DIRECTION) work per-branch
- [BugFix] - Fixed roll display and judgment across branches for re/disappearing rolls

## [0.6.0.89] - 2025-08-28 (Beta)

- [i18n] Update Spanish and Chinese texts

## [0.6.0.88] - 2025-08-12 (Beta)

- [i18n] Add Ch V & VI Nameplates & Unlockables Russian & Chinese Text

## [0.6.0.87] - 2025-08-09 (Beta)

- [Fix] note lane became transparent in training mode for charts with BGA/MOVIE (not played in training mode)
- [Fix] #BARLINE ignored scroll mode
- [Fix] fuze rolls were counted into bar roll length (beyond balloon hit count) for scoring and Dan-i exam monitoring
- [Fix] dan-i monitoring for AdLib, Mine, & Fuze roll notes was broken because these notes were not counted in TJA parsing due to wrong note type checking conditions
- [Fix] timing window of fuze roll was the same as bar rolls and not expectedly the same as regular balloons
- [Fix] music played too early when users retry after music plays and then pause + resume before music plays (although was able to resync when the music should play)
- [Fix] AI battle mode failed to use 2P layout due to the fix of 0.6.0.79
- [Fix] setting duplicated key binds for the same key overrode the next key bind under cursor by stopping shifting out removed key binds
- [Fix] hitting AdLibs at combo milestone retriggered combo milestone effects
- [Fix] players' animation failed to exit max-soul state after retrying
- [Fix] balloon/Kusu chara/puchi animation for charts with dense balloon-type notes, follow-up of 0.6.0.55
- [Fix] player chara & puchi animation ignored play speed
- [Fix] go-go judgemark fire, activated balloon, and number bubble for balloon and fuze rolls ignored JPosScroll

## [0.6.0.86] - 2025-08-07 (Beta)

- [Fix] Fix Rainbow gauges flickering

## [0.6.0.85] - 2025-08-02 (Beta)

- [Fix] Fix a crash that occurs when clearing a Dan that has a title less than 2 chars in length

## [0.6.0.84] - 2025-07-28 (Beta)

- [Feat] Implemented native OpenGL rendering for MacOS

## [0.6.0.83] - 2025-07-02 (Beta)

- Unlockables and nameplates update

## [0.6.0.82] - 2025-06-29 (Beta)

- [Chore] Add (future) ch6 nameplates

## [0.6.0.81] - 2025-06-24 (Beta)

- [Fix] Skip OS default fonts, fallback to packaged font instead

## [0.6.0.80] - 2025-06-18 (Beta)

- [Fix] Fix accuracy exam monitoring

## [0.6.0.79] - 2025-06-16 (Beta)

- [Fix] AI battle mode result mode bugs due to not treating player count as 1, including character's "success"/"failed" voice looped every frame infinitely
- [Fix] Result screen used hardcoded 80% gauge value for some success/failed animations and caused wrong animations for non–80%+-clear gauges

## [0.6.0.78] - 2025-06-16 (Beta)

- [Enhancement] Judge exam requirement reachability live for JudgeADLIB, JudgeMine, Roll, Hit, Accuracy, & Score (use gen-4 score, no live failure in non–gen-4-Shin-uchi score mode) exams (no live failure for branched songs) 
- [Enhancement] Monitor gauge exam status with gen-4 style standard; monitor near-failure, near-success, near-better-success status and add gauge exam status transition and blinking animation
- [Enhancement] Fade out past individual exams at 4th song and on
- [Fix] Exam last note determination
- [Fix] Miss jugements in auto were not counted in Dan exams
- [Fix] Dan exam visuals
- [Fix] Scoring issues in Dan charts (Balloons being treated as 1 hit in the score calculation formula)
- [Fix] Dan gameplay failed to move to the next song if the last defined branch before #NEXTSONG is not taken
- [Fix] First Dan song was the only song recognized as branched if the whole Dan contains any branched song even if not the first song

## [0.6.0.77] - 2025-06-15 (Beta)

- [Fix] Use SDL for Linux w/ Wayland fixing it not booting/booting with a blank window (GLFW is kept for Windows and Linux w/ X11)

## [0.6.0.76] - 2025-06-14 (Beta)

- [Fix] Fix gauge clear text sometimes being incorrectly scaled on blue 1P

## [0.6.0.75] - 2025-06-08 (Beta)

- [Enhancement] Add custom color support for VTT lyrics

## [0.6.0.74] - 2025-06-07 (Beta)

- [i18n] Global Trigger and Counter Russian and Chinese Text

## [0.6.0.73] - 2025-06-07 (Beta)

- [Fix] Note symbols after last comma (before #END) were treated as 16 divisions per measure
- [Fix] Unknown note symbols were treated as #NMSCROLL
- [Fix] Ignore inner whitespaces in note symbol lines (Jiro cross compatibility)
- [Fix] First arbitrary mid-line #START (e.g., TITLE:#START) to be recognized as #START by forbidding indentation of #START
- [Fix] Commented-out or in-argument COURSE: & #END affected parsing by requiring them to be at line head
- [Fix] COURSE: argument failed to be recognized when it has surrounding space(s)
- [Fix] 2-players chart took in AI battle mode
- [Fix] BALLOON headers could not reset balloon counts and failed to work per–player-side (Jiro cross compatibility)
- [Fix] Non–Shin-uchi score setting for non-P1 was forced to P1's
- [Fix] Make all #NEXTSONG argument soft-optional to prevent crashes due to ,s at line end ignored
- [Fix] TJA command trailing , trimming issues
- [Fix] Consecutive spaces in #JPOSSCROLL, #SUDDEN, & #BGAON terminates TJA parsing
- [Fix] 2nd colon (:) and on ignored for per-player-side and EXAM headers and remove handling of impossible cases
- [Fix] Crash when LogCards are frequently added into CVisualLogManager
- [Fix] Last-defined difficulty was used as the score setting difficulty, <cd> store-expr variable difficulty, and reported parsing difficulty
- [Fix] Reject invalid argument instead of using a default value for commands #BPMCHANGE, #SCROLL, #MEASURE, #DELAY, & CAM setter, and EXAM header
- [Enhancement] Multiple tja chart parsing performance improvements
- [Feat] Catch and report argument error per TJA header or command
- [Feat] Print and log every TJA parse warning right away
- [Feat] Use simplified message for printed TJA parse warnings

## [0.6.0.72] - 2025-06-05 (Beta)

- [Feat] Add Unlock conditions for Global counters and triggers

## [0.6.0.71] - 2025-06-04 (Beta)

- [Chore] Global Counters database commands
- [Chore] Few nameplates additions/renames
- [Feat] Now handles repeat mode for chart cutscenes

## [0.6.0.70] - 2025-06-03 (Beta)

- [Chore] Automatically update Saves.db to add the global counters table

## [0.6.0.69] - 2025-06-02 (Beta)

- [Feat] Add the unlock conditions "andcomb" and "orcomb" allowing combining multiple unlock conditions for a single asset

## [0.6.0.68] - 2025-05-31 (Beta)

- [Chore] Handle Global Triggers methods on save files

## [0.6.0.67] - 2025-05-31 (Beta)

- [Enhancement] Pause the BGA/MOVIE instead of hiding it for STAGE FAILED
- [BugFix] Crash when playing a song with any BGA/MOVIE ever played, then choose another song, then seek to after any BPM/MOVIE in this song should play before any such event plays, and then resume play
- [BugFix] BGIMAGE was drawn when BGA is shown or in training mode
- [BugFix] BGA/MOVIE window display did not hide on #BGAOFF or retrying
- [BugFix] BGIMAGE was overlapped by predefined background and was invisible

## [0.6.0.66] - 2025-05-30 (Beta)

- Reintroduce the 0.6.0.64 update with the crashes fixed

## [0.6.0.65] - 2025-05-30 (Beta)

- [Hotfix] Revert 0.6.0.64 due to unexpected crashes until a fix is proposed

## [0.6.0.64] - 2025-05-30 (Beta)

- Fix high BPM (e.g., 10^16) caused crash due to character frame index overflowed by huge-valued frame counter
- Fix looped character animation had each loop delayed to align to drawing frame
- Fix exiting Kusudama flew too far when BPM is high

## [0.6.0.63] - 2025-05-28 (Beta)

- Refactor code handling Unlockables

## [0.6.0.62] - 2025-05-27 (Beta)

- HB/BMScroll roll fix

## [0.6.0.61] - 2025-05-19 (Beta)

- Update NameplatesUnlockables.db3

## [0.6.0.60] - 2025-05-18 (Beta)

- Update SongUnlockables.db3

## [0.6.0.59] - 2025-05-09 (Beta)

- [Feat] Add .optksc as a file format, for creating shortcuts pointing to existing songs
- [Enhancement] Account for all localized text when using Search by Text feature in song select
- [Enhancement] Various minor optimizations on puchichara display, scene presets

## [0.6.0.58] - 2025-05-04 (Beta)

- [Hotfix] Revert 0.6.0.57 Silk.Net update due to unexpected crashes when inputing specific buttons

## [0.6.0.57] - 2025-05-03 (Beta)

This reverts commit 14f85feef88ae9858b4a13f0f2945daa7eb6be19.
This reverts commit e0cb6643f04bc83b100e7d48997eb448d0417836.
- [Chore] Update Silk.NET to 2.22

## [0.6.0.56] - 2025-05-03 (Beta)

- [Fix] Stretching-disabled rolls still stretched on scroll method changes
- [Fix] Stretching-disabled rolls have incorrect roll end SENote position

## [0.6.0.55] - 2025-05-02 (Beta)

- [Fix] Softlock when selecting any dan from the Dan Dojo select menu
- [Fix] Puchicharas suddenly disappearing after interacting with a Balloon or Kusudama
- [Enhancement] UTF-8 support for tja charts

## [0.6.0.54] - 2025-04-03 (Beta)

- Fix: Fade out on results screen was too long due to using the in-game fade-out preset

## [0.6.0.53] - 2025-04-01 (Beta)

- [Hotfix] Prevent null-reference crash due to cutscenes were undefined in pre-0.6.0.52 song list cache

## [0.6.0.52] - 2025-04-01 (Beta)

- Add .CUTSCENE_IN/OUTRO (custom OpenTaiko-exclusive TJA header for events/story mode) to play video cutscenes when starting a song (before loading screen) or after a cleared/failed play (after the results screen), skippable or pausable on the ESC/F1 menu
- Restore result screen fade-out transition
- Various minor refactoring

## [0.6.0.51] - 2025-04-01 (Beta)

- Fix: prevent crash due to video resource double-free access violation errors
- Fix multiplayer video crash due to wrongly reusing AVFormatContext
- Fix TJA `#BGAOFF` did not resume main video playback

## [0.6.0.50] - 2025-03-31 (Beta)

- Fix crash when rapidly closing the game twice
- Remove deprecated code related to DTXMania's set.def
- Fix songs without any parent `box.def` emptied out the entire song selection list due to null reference exception

## [0.6.0.49] - 2025-03-15 (Beta)

- [Fix] Stretch rolls are now also disabled on #BPMCHANGE
- [Fix] Color tags no longer appear on unlocked dan titles

## [0.6.0.48] - 2025-03-10 (Beta)

- [Feat] Support #JPOSSCROLL distance with fractional parts
- [Fix] Bar lines are now consistently drawn below notes.
- [Fix] Notes are now drawn according to their definition order
- [Fix] Re-enable Kusudamas in training mode
- [Fix] Prevent notes from being "played" during training mode seeking
- [Fix] Resuming in training mode will no longer remove unended rolls on the resuming point.
- [Fix] The "force certain rolls to be drawn above non-rolls" behavior, which caused unstable draw order, is now removed.
- [Fix] Negative-length Kusudama will no longer have its breaking animation played, unless it is hit during the pre–balloon-head 17ms judgement window before its end comes.

## [0.6.0.47] - 2025-03-05 (Beta)

- [Fix] AD-LIBs and bombs were invisible and unhittable if their horizontal speed is negative
- [Fix] Could only hit early for notes right before a negative-#SCROLL roll
- [Fix] Sometimes balloons got 1 extra hit despite not in autoplay

## [0.6.0.46] - 2025-02-23 (Beta)

- Disable stretching rolls until a format/option for them is decided

## [0.6.0.45] - 2025-02-21 (Beta)

- Fix crashes on undefined difficulties (LEVEL before COURSE)
- [Fix] No longer close the box and prevent the cursor being sent far for no reason after a after a completed play

## [0.6.0.44] - 2025-02-21 (Beta)

- Refactor CTJA & fix minor parsing issues

## [0.6.0.43] - 2025-02-20 (Beta)

- [Fix] Make 0 stars charts selectable on song select

## [0.6.0.42] - 2025-02-20 (Beta)

- Fix wrong notes' scrolling BPM when `#BPMCHANGE` is put at chart start due to wrong post-process order of 0x03 (initial BPM:) and 0x08 (#BPMCHANGE)
- Fix(CTja): only add initial-state chips once at `#START` to handle respecified/omitted/out-of-order headers
- Fix inaccurate time of chip 0x55 (#BGAOFF) time by stop reassigning chips' time by measure position during TJA post-process, excepts for 0xDD (#SECTION)
- Fix chip 0xDD (#SECTION) had unstable sorting order & inaccurate time by modifying assigned fields and stop reassigning chips' time by measure position during TJA post-process
- Fix: prevent music play failure when music (0x01) is the first chip due to wrong mixer-adding time calculated in CTja.t発声時刻msと発声位置を取得する() [tGetSoundTimeMsAndSoundPosition]
- Fix wrong chip time of invisible channels 0x02 (measure length), 0x03 (initial BPM), & 0x08 (internal BPM change)
- (Enhancement) Increase interpreted MusicPreTimeMs by 1.5 seconds from Config.ini
- Fix: ensure correct training mode measure count by setting CChip.bHit to true if and only if counted
- Feat: apply MusicPreTimeMs properly to gameplay retry & training mode resume
- Fix broken multiplayer Kusudama-to-Balloon conversion & training mode go-go marks due to inconsistent usage of n発声時刻ms vs. db発声時刻ms
- Fix training mode progress bars could exceed the frame
- Fix MOVIEOFFSET: not applied if negative, applied twice if positive, & wrongly applied to #BGAON

## [0.6.0.41] - 2025-02-08 (Beta)

- [Fix] SongPlaybackSpeed misused to initialize speed-independent animation values
- [Fix] entering training mode in non-1x play speed distorted displayed go-go time position
- [Fix] GetNowPBMTime() (notes' and bar lines' position variable in HB/BMScroll) returned wrong beat position for charts with positive OFFSET
- [Fix] ScriptBG Lua API gave wrong timestamp for charts with positive OFFSET:
- [Fix] global offset bug completely by moving OFFSET handling to #START, including:
=> Fix global offset was treated as positive when OFFSET: is not given in TJA
=> Fix wrong HB/BMScroll position before the initial measure when OFFSET: is not given in TJA or is given before BPM:
- [Fix] TJA+global offset wrongly re-applied on each dan song
- [Fix] Mini-Taiko input highlight fade-out animation speed varied by play speed
- [Fix] make initial song playback buffer play-speed-independent for regular charts
- [Fix] music silenced when resumed from x+% of the song at x% song speed
- [Chore] remove static extra (2 / PlaySpeed)-second delay beyond the song playback buffer
- [Chore] remove redundant initial song playback buffer for Dans
=> Save 3 seconds for retrying a Dan!

## [0.6.0.40] - 2025-01-31 (Beta)

- Force all kusudamas to regular balloon in training mode

## [0.6.0.39] - 2025-01-16 (Beta)

- The default font for most languages (when a skin doesn't include a font for that language) has been set to Noto Sans JP
- The font size for the Offset text on the Calibration screen can now be adjusted
- Fixed the user rename screen being off-center for resolutions other than 1920x1080
- Lua security update

## [0.6.0.38] - 2025-01-11 (Beta)

- Correctly load clear sounds & pan according to player count
- Adjust Korean translations (AsPho)

## [0.6.0.37] - 2025-01-07 (Beta)

- [Fix] Saves.db3 failures no longer cause crashes
- [Fix] Prevent crashes if FX Script.lua has Lua errors
- [Fix] Gameplay debug info now shows at the right place
- [Feat] LogNotification messages now show on screen top (FX and BG Lua script error, preimage-not-found warning, complex number format warning, modal-window-not-closed error, TJA parsing error)
- [Feat] BG Lua script errors are now logged
- [Feat] TJA parsing errors are now logged and as warnings.
- [Feat] TextConsole messages now respect to font height

## [0.6.0.36] - 2025-01-06 (Beta)

- Fix "all your best were belong to the last player"

## [0.6.0.35] - 2025-01-05 (Beta)

- Add Trigger & Thumbstick support for Gamepads

## [0.6.0.34] - 2025-01-05 (Beta)

- Support for custom song unlockable text
- No longer display "???" as unlockable message for Epic rarity assets

## [0.6.0.33] - 2025-01-03 (Beta)

- Add Chapiter 4 and NEP03/4 unlocks

## [0.6.0.32] - 2025-01-02 (Beta)

- Allow input devices to be recognized after plugging in past startup
- Fix joystick devices failing to send inputs (Fixes tatacons)
- Unsupported keyboard key inputs no longer crash the game
- Devices being plugged/unplugged are now logged

## [0.6.0.31] - 2024-12-30 (Beta)

- Change OpenTaiko.log's encoding to UTF-8
- Fallback to SkiaSharp's default typeface if all other methods fail
- Log Egl related errors

## [0.6.0.30] - 2024-12-22 (Beta)

- Set default Graphics Device type on first boot & only show supported Graphics Devices per OS

## [0.6.0.29] - 2024-12-19 (Beta)

- Adds a Search by Text new folder with a similar appearance to Search by Difficulty (Case-insensitive)

## [0.6.0.28] - 2024-12-12 (Beta)

- Russian text of Fix Input Timestamp Inaccuracy
- Chinese text minor changes and lining
- Text revision reminders in other languages
- Japanese text fixes
- Korean text of unlock conditions in playing, punctuations
- Make Dutch text JSON line index consistent

## [0.6.0.27] - 2024-12-09 (Beta)

- [Feat] Make bar drumrolls stretchable
- [Feat] Detect and hide screen-obscuring bar drumrolls when any tips are out of screen
- [Fix] fix bar drumroll end stuck at judgement mark if occurred at 0ms since #START
- [Fix] fix fuze rolls stretched back when exploded
- [Fix] fix balloon-type notes not stayed on judgement mark vertically during their duration
- [Fix] fix wrong drawn position of rotated bar-type roll tails

## [0.6.0.26] - 2024-12-08 (Beta)

- Fix Buffered Inputs
- Fix input lag on VSync
- Fix inputs being fps-restricted

## [0.6.0.25] - 2024-12-06 (Beta)

- Prevent CCounter from halting due to very large BPM

## [0.6.0.24] - 2024-12-04 (Beta)

- Remove broken DTX legacy beatline chips processing (0x51)

## [0.6.0.23] - 2024-12-02 (Beta)

- Fix end of bar drumrolls wrongly snapped to 1/16th (only visually) in HB/BMScroll
- Fix incorrect roll duration, missing rolls, or unended chart for rolls across branch sections
- Force unended roll to end at the first non-roll note after it or #END

## [0.6.0.22] - 2024-12-01 (Beta)

- Reset bar drumroll redness on retry or training-mode pause

## [0.6.0.21] - 2024-11-18 (Beta)

- Fix confirm/cancel keyboard inputs ending name change early

## [0.6.0.20] - 2024-11-16 (Beta)

- [i18n] Changing Name Menu in Chinese and Russian

## [0.6.0.19] - 2024-11-15 (Beta)

- Allow users to change their name via. Heya menu

## [0.6.0.18] - 2024-11-15 (Beta)

- Add Chinese and Russian Instrument Names

## [0.6.0.17] - 2024-11-12 (Beta)

- Make HitSounds.json per-folder instead of one central file
- Initialize new JSON file if one does not exist in that folder, using folder name as Hitsound name
- Add localization support for Hitsounds

## [0.6.0.16] - 2024-11-04 (Beta)

- Readable error message on screen instead of crashes before the startup screen (Missing skin, no audio device found, etc)
- Few code translation from japanese to english
- Minor refactoring on the stage change code to avoid repetitions (OpenTaiko.cs)

## [0.6.0.15] - 2024-11-02 (Beta)

- Korean translation by AsPho

## [0.6.0.14] - 2024-11-02 (Beta)

- Additional Nameplate titles

## [0.6.0.13] - 2024-11-01 (Beta)

- Unlockables with fulfilled conditions can be obtained directly on the select screen/my room by Decide input

## [0.6.0.12] - 2024-10-31 (Beta)

- Fix TJA not inserting timing space for `,`-only measures

## [0.6.0.11] - 2024-10-31 (Beta)

- Fix TJA newline after last note symbol and before `,` caused wrong note-symbols-per-measure calculation

## [0.6.0.10] - 2024-10-30 (Beta)

- Fix Softlocked in difficulty selection when any non P1 player has no key binds     * Now menu keys control the lowerest index operable player
- Fix P1 could have only use menu keys but not drum keys, if the key binds differ     * Now both work
- Fix Up and Down arrow keys controlled multiple players at once in gameplay option     * Now menu keys only control the lowerest index operable player

## [0.6.0.9] - 2024-10-29 (Beta)

- Fix crash when exiting title screen by Esc

## [0.6.0.8] - 2024-10-29 (Beta)

- Additional Chinese and Russian translations

## [0.6.0.7] - 2024-10-29 (Beta)

- Fix judge text drop frame when prev one remove

## [0.6.0.6] - 2024-10-28 (Beta)

- Add optional offset values for characters on menus and result screen

## [0.6.0.5] - 2024-10-28 (Beta)

- Fix big note judgement preventing early BAD of big notes in Easy window

## [0.6.0.4] - 2024-10-27 (Beta)

- Deprecate unused textures
- Fix tall preimages not being scaled correctly
- Fix Sort Songs menu not updating lang values

## [0.6.0.3] - 2024-10-27 (Beta)

- Fix wrong roll speed in non-1x play speed

## [0.6.0.2] - 2024-10-27 (Beta)

- Fix crash due to undefined mob, dancer, & runner

## [0.6.0.1] - 2024-10-27 (Beta)

- Fix Mob, Dancer, Runner appearing despite empty array on the scene preset
- Chapter IV nameplates and make Chapter III all-songs nameplates accessible (condition changed from 999 songs to 34)
- Japanese translations for some nameplates

## [0.6.0.0] - 2024-10-26 (Beta)

The first Beta version of OpenTaiko, including multiple structural changes!

(Note: The following logs also include all changes made on all 3 Pre 0.6.0 pre-releases (b1, b2 and b3))

### Major changes

- AI Battle Mode (b1)
- Regular Taiko mode playable up to 5 players (b1)
- 1080p (and any other resolution) support on skins (b1)
- Wider skinning support (b1)
- Port to .NET 7, including OpenGL support (b2)

### New features

- Kusudama support (9) (b1)
- Fuseroll support (D) (b1)
- Taiko Towers base select screen (b2)
- Diagonal/Vertical rolls support (b2)
- Wider STAGEPRESET support (b2)
- VTT lyric support (b2)
- Chart caching and faster song loading (b2)
- Folder system for Dan charts (b2)
- Character effects support (b2)
- Hard and Extreme gauges (b2)
- Major bug fixes
- Multiple UI/UX improvements
- Add extended .lua support including currently 2 new lua modules (Nameplates and Modals)
- Add support for unlockable songs
- Extended unlockables conditions support
- German translation from [@Morphclue](https://github.com/Morphclue)
- Russian translation from [@ExpedicHabbet](https://github.com/ExpedicHabbet).
- Dutch translation from [@ugyuu](https://www.youtube.com/@ugyuu).

### Changed features

- Fix easier gauges to have their actual clear percent (b2)
- Chart of 11 stars or more now have their special gauge based on clear % instead of fill/drop speed (b2)
- Deprecate score.ini files and move all scores to .sqlite3 databases

### Removed features

- Deprecate the "Open Encyclopedia" menu as it is deprecated and will be progressively replaced for html based documentation.

## [0.5.4.0] - 2022-07-01 (Alpha)

- Fix multiple bugs
- Online chart downloading via the Online Lounge
- Voice support for characters and puchicharas
- Multiple in-game hitsounds support
- Context box for Random song select
- Konga gamemode
- PREIMAGE metadata support
- Rework of in-game modifiers and modicons
- Purple notes (G), Bomb notes (C) and fix Joined notes (A and B) and ADLIBs (F)

## [0.5.3.1] - 2022-04-06 (Alpha)

- Fix multiple bugs
- Global characters and puchicharas
- Permanent recently played songs folder
- Easy/Normal timing zones
- Characters on menus and result screens
- Song search by difficulty feature

## [0.5.3.0] - 2022-03-09 (Alpha)

- Fix multiple bugs
- 1st version of the Dan result screen
- Dan chart supporting any count of songs
- Support of 2P Side
- Major 2P update (Please check discord for more details about it)
- Dan charts are now also selectable from the Taiko mode song select screen
- Add Modals
- 1st unlockables update
- Add Favorite songs folder
- Add Database files (Name and Author names for Characters and Puchichara)
- Chinese language support (WHMHammer)
- Remove SlimDX dependencies (Mr Ojii)
- Add SimpleStyle skin (feat. cien)
- Automatically generated unique ID addition for each song
- Fix Discord RPC
- Fix several config options issues (l1m0n3)

## [0.5.2.1] - 2021-12-04 (Alpha)

- Fix multiple bugs
- Add multiple levels of AI in addition of Auto
- Add Global offset
- Replace AUTO ROLL by Rolls speed

## [0.5.2.0] - 2021-11-26 (Alpha)

- Taiko Heya features
- Custom nameplates and character feature
- Make medals obtainable
- Make dan-i title unlockable
- Add multiple step textures
- Add Spanish translation (funnym0th)
- Add "Random option"
- UX/UI improvements
- Fast song loading
- Fix branched charts

## [0.5.1.0] - 2021-11-04 (Alpha)

- Add animations to dan-i dojo
- Add game end screen and icons
- Bug fix
- Multiple language support
- UI improvements
- Multiple layouts of song select screen

## [0.5.0.0] - 2021-10-24 (Alpha)

The first public Alpha version of OpenTaiko!

- Taiko Tower features (Background+Result screen backbone)
- "TOWERTYPE" in Tower charts (USe multiple skins for playing Towercharts)
- Add accuracy exam in dan-i dojo
- Add "#BOXCOLOR", "#BOXTYPE", "#BGCOLOR", "#BGTYPE", "#BOXCHARA in box.def

## [0.4.3.0] (Closed Alpha)

- Add Taiko Tower (Gameplay)

## [0.4.2.0] (Closed Alpha)

- Fix multiple bug and crash on song select screen
- Fix COURSE:Tower crashes, however Taiko Tower menu, LIFE management, and result screen is not implemented yet.

## [0.4.1.0] (Closed Alpha)

- Fix multiple bug and crashes on song select screen

## [0.4.0.0] (Closed Alpha)

- EXAM5, 6, 7 implementation
- Fix crash with EXAM numbers having spaces between
- Better code structuring on Dan-i dojo

## [0.3.4.2] (Closed Alpha)

- Add petit-chara on Dan-i select screen

## [0.3.4.1] (Closed Alpha)

- Fix bug with Mob animation speed

## [0.3.4.0] (Closed Alpha)

- Save dan-i dojo results
- Add achievement plate on dan-i select screen

## [0.3.3.0] (Closed Alpha)

- Fix dan-i dojo gauge appearance
- Add backbone for dan-i dojo result screen

## [0.3.2.0] (Closed Alpha)

- Fix results saving multiple time

## [0.3.1.0] (Closed Alpha)

- Fix P2 scorerank not showing

## [0.3.0.0] (Closed Alpha)

- Show petit-chara in menu
- In Nameplate.json file players could select petit-chara separately

## [0.2.0.0] (Closed Alpha)

- Fix song select screen bug
- Fix main menu bugs

## [0.1.0.0] (Closed Alpha)

- Result screen animation
