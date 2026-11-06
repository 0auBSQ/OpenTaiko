using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FDK;
using FDK.ExtensionMethods;
using SkiaSharp;
using Color = System.Drawing.Color;

namespace OpenTaiko;

internal class CTja : CActivity {
	// 定数

	private int nNowReadLine;
	// Class

	[Flags]
	public enum EBPMPointType {
		// lower bits: passive (parsing-time timing + information)
		InitBpm = 0, // deny merging with all

		// timing is realigned after merging
		BranchEnd = 1 << 0,
		DelayStart = 1 << 1,
		DelayEnd = 1 << 2,
		Scroll = 1 << 3,
		ScrollMode = 1 << 4,
		Measure = 1 << 5,
		HiSpeed = 1 << 6, // #HISPEED: the visual beat advances at a new rate from here

		// higher bits: merging control

		// timing is rounded in Jiro1 mode
		Bpm = 1 << 10, // merging (last) + Bpm => realign (last) to Bpm
		BpmMeasEnd = 1 << 11, // merging BpmMeasEnd + (next) => realign (next) to BpmMeasEnd, priority over Bpm

		BpmAtDiv = 1 << 12, // controls forced NMScroll, deny merging with itself
		DelayStop = 1 << 13, // deny merging with all
	}
	public class CBPM {
		public required double dbBPMValue;
		public required EBPMPointType point_type;
		public int time_signness = 1;
		public double ms_delay_duration;
		public double bpm_change_time;
		public Complex bpm_change_bmscroll_time; // the visual beat, complex-valued in case of non-real-valued #HISPEED
		public Complex hispeed = 1.0; // #HISPEED in effect from this point: the visual beat advances at hispeed × BPM
		public Complex bpm_change_scroll;
		public EScrollMode scroll_mode;
		public ECourse bpm_change_course = ECourse.eNormal;
		public CBPM? next_bpm_change;
		public int nInternalNumber;
		public int nNotationTopNumber;
		public Complex th16BeatDrift; // Extra drift for compatibity modes

		private static string strRePlusIm(Complex value) => $"{value.Real:0.00}+{value.Imaginary:0.00}i";

		public override string ToString() {
			StringBuilder builder = new StringBuilder(0x80);
			builder.Append($"CBPM#{this.nInternalNumber}(chipOrder#{this.nNotationTopNumber})({this.point_type}");
			if (this.ms_delay_duration != 0)
				builder.Append($" {this.ms_delay_duration} ms");
			builder.Append($"), ");
			builder.Append((time_signness >= 0) ? $"{this.bpm_change_time:0.00} ms~" : $"~ {this.bpm_change_time:0.00} ms");
			builder.Append($", Beat: {strRePlusIm(this.bpm_change_bmscroll_time)} 16ths, Branch: {this.bpm_change_course}, ");
			builder.Append($"{this.scroll_mode}, BPM:{this.dbBPMValue}, HiSpeed:{strRePlusIm(this.hispeed)}, Scroll:{strRePlusIm(this.bpm_change_scroll)}, ");
			builder.Append($"Drift:{strRePlusIm(this.th16BeatDrift)}");
			return builder.ToString();
		}

		public static int GetTimeSignness(float measure_m, float measure_s, double bpm)
			=> (measure_m != 0 && bpm != 0) ? Math.Sign((measure_s / measure_m) / bpm)
				: (measure_m != 0) ? Math.Sign(measure_s / measure_m)
				: (bpm != 0) ? Math.Sign(measure_s / bpm)
				: Math.Sign(measure_s);
	}
	private int GetTimeSignnessAtDefCursor() => CBPM.GetTimeSignness(this.fNow_Measure_m, this.fNow_Measure_s, this.dbNowBPM);
	/// <summary>
	/// 判定ライン移動命令
	/// </summary>
	public class CJPOSSCROLL {
		public double msMoveDt;
		public double pxOrigX;
		public double pxOrigY;
		public double pxMoveDx;
		public double pxMoveDy;
		public int nInternalNumber;
		public int nNotationTopNumber;
		public CChip? chip;

		public override string ToString() {
			StringBuilder builder = new StringBuilder(0x80);
			if (this.nInternalNumber != this.nNotationTopNumber) {
				builder.Append(string.Format("CJPOSSCROLL{0}(内部{1})", CTja.tZZ(this.nNotationTopNumber), this.nInternalNumber));
			} else {
				builder.Append(string.Format("CJPOSSCROLL{0}", CTja.tZZ(this.nNotationTopNumber)));
			}
			builder.Append(string.Format(", JPOSSCROLL:{0}", this.msMoveDt / 1000));
			return builder.ToString();
		}
	}

	public enum EBranchCondBig {
		Both,
		RegOnly,
		BigOnly,
	}

	public static string EnumToTjaString(string type, EBranchCondBig big) => big switch {
		EBranchCondBig.RegOnly => $"{type.ToLower()}-{type.ToUpper()}",
		EBranchCondBig.BigOnly => type.ToUpper(),
		EBranchCondBig.Both or _ => type.ToLower(),
	};

	public static string EnumToTjaString(Exam.Type type, EBranchCondBig big) => EnumToTjaString(type switch {
		Exam.Type.Accuracy => "p",
		Exam.Type.PercentPerfect => "pp",
		Exam.Type.JudgeBad => "jb",
		Exam.Type.Roll => "r",
		Exam.Type.BalloonHits => "rb",
		Exam.Type.Score => "s",
		// uniqsub extensions, renamed to dan-i type
		Exam.Type.JudgePerfect => "jp",
		Exam.Type.JudgeGood => "jg",
		// non-traditional syntax
		Exam.Type.None or _ => "",
	}, big);

	public class CWAV : IDisposable {
		public bool bUseAsBGM;
		public List<int> listThisWAVUseChannelNumberSet = new List<int>(16);
		public int nChipSize = 100;
		public int nPosition;
		public long[] nPauseTime = new long[OpenTaiko.ConfigIni.nPoliphonicSounds];    // 4
		public int SongVol = CSound.DefaultSongVol;
		public LoudnessMetadata? SongLoudnessMetadata = null;
		public int nCurrentPlaybackSoundNumber;
		public long[] nPlaybackStartTime = new long[OpenTaiko.ConfigIni.nPoliphonicSounds];    // 4
		public int nInternalNumber;
		public int nNotationTopNumber;
		public CSound?[] rSound = new CSound[OpenTaiko.ConfigIni.nPoliphonicSounds];     // 4
		public string strCommentText = "";
		public string strFileName = "";
		public bool bDoNotUseAsBGM {
			get {
				return !this.bUseAsBGM;
			}
			set {
				this.bUseAsBGM = !value;
			}
		}
		public bool bIsDrumsSound = false;
		public bool bIsSESound = false;
		public bool bIsBGMSound = false;
		public CChip? PlayChip = null;
		/// <summary>
		/// When non-zero, the audio file is seeked to this position (ms) at the moment
		/// playback begins.  Used by the Dan builder to skip silence at the start of
		/// songs that have a large OFFSET (firstNoteTimeDb ≫ srcBgmTimeDb), so the
		/// BGM chip can be clamped to nextsongTime while the audio remains in sync
		/// with the note chips.
		/// </summary>
		public long nInitialSeekMs = 0;

		public override string ToString() {
			var sb = new StringBuilder(128);

			if (this.nNotationTopNumber == this.nInternalNumber) {
				sb.Append(string.Format("CWAV{0}: ", CTja.tZZ(this.nNotationTopNumber)));
			} else {
				sb.Append(string.Format("CWAV{0}(内部{1}): ", CTja.tZZ(this.nNotationTopNumber), this.nInternalNumber));
			}
			sb.Append(
				$"{nameof(SongVol)}:{this.SongVol}, {nameof(LoudnessMetadata.Integrated)}:{this.SongLoudnessMetadata?.Integrated}, {nameof(LoudnessMetadata.TruePeak)}:{this.SongLoudnessMetadata?.TruePeak}, 位置:{this.nPosition}, サイズ:{this.nChipSize}, BGM:{(this.bUseAsBGM ? 'Y' : 'N')}, File:{this.strFileName}, Comment:{this.strCommentText}");

			return sb.ToString();
		}

		#region [ Dispose-Finalize パターン実装 ]
		//-----------------
		public void Dispose() {
			this.Dispose(true);
			GC.SuppressFinalize(this);
		}
		public void Dispose(bool bAlsoReleaseManagedResource) {
			if (this.bDisposedDone)
				return;

			if (bAlsoReleaseManagedResource) {
				for (int i = 0; i < OpenTaiko.ConfigIni.nPoliphonicSounds; i++) // 4
				{
					if (this.rSound[i] != null)
						OpenTaiko.SoundManager.tDisposeSound(this.rSound[i]);
					this.rSound[i] = null;

					if ((i == 0) && OpenTaiko.ConfigIni.bOutputCreationReleaseLog)
						Trace.TraceInformation("サウンドを解放しました。({0})({1})", this.strCommentText, this.strFileName);
				}
			}

			this.bDisposedDone = true;
		}
		~CWAV() {
			this.Dispose(false);
		}
		//-----------------
		#endregion

		#region [ private ]
		//-----------------
		private bool bDisposedDone;
		//-----------------
		#endregion
	}

	[Serializable]
	public class DanSongs {
		[NonSerialized]
		[JsonIgnore]  // Runtime GL texture, rebuilt on demand. Not part of the mobile JSON cache.
		public CTexture? TitleTex;
		[NonSerialized]
		[JsonIgnore]
		public CTexture? SubTitleTex;
		public string Title = null!;
		public string SubTitle = null!;
		public string FileName = null!;
		public string Genre = null!;
		public int ScoreInit;
		public int ScoreDiff;
		public int Level;
		public double LevelDecimal = -1;   // the level as written, decimals kept; -1 when only Level is known
		public int Difficulty;
		[Obsolete("use List_DanSongs.Count")] public static int Number = 0;
		public bool bTitleShow; // true if hidden, false if shown
		public Dan_C?[] Dan_C = new Dan_C?[CExamInfo.cMaxExam];

		[NonSerialized]
		[JsonIgnore]  // Runtime audio handle, reloaded on demand. Not part of the mobile JSON cache.
		public CWAV? Wave;

		[NonSerialized]
		[JsonIgnore]  // Runtime: the song a dan built at runtime took this section from
		public CSongListNode? SourceNode;
	}

	public struct STLYRIC {
		public long Time;
		public SKBitmap? TextTex; // allow null for skin-less test
		public string Text;
		public int index;

		public override string ToString() => $"{nameof(STLYRIC)}#{index + 1} ({Time} ms): [{Text}]";
	}


	// 構造体

	public enum ECourse {
		eNormal,
		eExpert,
		eMaster
	}

	public enum ELevelIcon {
		eMinus = 0,
		eNone,
		ePlus
	}

	public enum ESide {
		eNormal,
		eEx,
		eBoth,
	}

	public static ESide strConvertSide(string strSide)
		=> (int.TryParse(strSide, out int res) && Enum.IsDefined(typeof(ESide), res)) ? (ESide)res : strSide.ToLower() switch {
			"normal" => ESide.eNormal,
			"ex" or "extra" => ESide.eEx,
			"both" => ESide.eBoth,
			_ => throw new ArgumentOutOfRangeException(nameof(strSide), strSide, "Out of recognized values (Normal (0), Extra/Ex (1), Both (2))"),
		};

	public enum ETjaCompat {
		Jiro1 = 1,
		Jiro2 = 2,
		TMG = 4,
		TJAP3 = 3,
		OOS = 0, // sim default need to be 0
	}

	// Properties


	public class CBranchPointInfo {
		public CChip? chipBranchStart;
		public int nMeasureCount;
		public double dbTime, dbTimeLast;
		public Complex dbBMScrollTime, dbBMScrollTimeLast;
		public double dbBPM;
		public float fMeasure_s;
		public float fMeasure_m;
	}

	public class CBranchScrollState {
		public EGameType? eGameType;
		public EScrollMode eScrollMode;
		public Complex dbSCROLL;
		public Complex dbHISPEED = 1.0;
		public int nScrollDirection;
		public int[] bBARLINECUE = [0, 0];
		public double dbMoveWaitTime;
		public double dbAppearTime;
		public bool bGOGOTIME;
	}

	/// <summary>
	/// 分岐開始時の情報を記録するためのあれ 2020.04.21
	/// </summary>
	public CBranchPointInfo cBranchStart = new CBranchPointInfo();
	public CBranchPointInfo cBranchEnd = new CBranchPointInfo();
	public CBranchScrollState[] BranchScrollStates = [new(), new(), new()];

	public int nBGMAdjust {
		get;
		private set;
	} = 0;

	public int nPlayerSide = 0; //2017.08.14 kairera0467 引数で指定する
	public bool bLoadChart;
	public string ARTIST = "";
	public string BACKGROUND = "";
	public double BASEBPM = double.NaN; // NaN for "not specified"
	public double BPM = 120.0;
	public double MinBPM;
	public double MaxBPM;
	public string COMMENT = "";
	public string GENRE = "";
	public string MAKER = "";
	public bool EXPLICIT = false;
	public string SELECTBG = "";
	public bool HIDDENLEVEL;
	public int LEVEL = 0;
	public bool bLyrics = false;
	public ESide SIDE = ESide.eBoth;
	public ETjaCompat COMPAT = ETjaCompat.OOS;
	public CSongUniqueID uniqueID = null!;

	public class QueryableCourseMetadata {
		public string NOTESDESIGNER = "";
		public int LEVELtaiko = -1;
		// The LEVEL value with its fractional part preserved (e.g. 12.888). LEVELtaiko is the truncated int.
		// -1 mirrors LEVELtaiko for hidden/unset levels.
		public double LEVELtaikoDecimal = -1;
		public ELevelIcon LEVELtaikoIcon = ELevelIcon.eNone;
		public EGameType? GameType;

		public bool bHasBranch = false;
		public bool bHIDDENBRANCH = false; //2016.04.01 kairera0467 選曲画面上、譜面分岐開始前まで譜面分岐の表示を隠す

		public int nScoreMode = -1;
		// TODO: Calculate the proper score automatically
		public int[] nScoreInit = [300, 1000]; // { non-Shin-uchi, Shin-uchi }
		public int nScoreDiff = 120;
		public bool[] bScorePointAssigned = [false, false, false]; // { non-Shin-uchi init, Shin-uchi, non-Shin-uchi diff }

	// Custom metadata handlers
		public Dictionary<string, string> CustomMetadata = new Dictionary<string, string>();
	};

	public Dictionary<string, string> GlobalCustomMetadata = new Dictionary<string, string>();

	public QueryableCourseMetadata[] SongListCourseMetadata = Enumerable.Range(0, (int)Difficulty.Total).Select(_ => new QueryableCourseMetadata()).ToArray();
	public QueryableCourseMetadata PlayerSideMetadata = new QueryableCourseMetadata();

	// Tower lifes
	public int LIFE;

	public string? TOWERTYPE;

	public int DANTICK = 0;
	public Color DANTICKCOLOR = Color.White;

	private const int idxListVDBgMovie1to = 1; // video list index 1 is for BGMOVIE:
	private const int idxListVDBga1to = idxListVDBgMovie1to + 1;
	public Dictionary<int, CVideoDecoder>? listVD;
	public List<CBPM> listBPM = null!; // Initial 3 for each branch
	public List<CChip> listChip = null!; // increasing time > chip priority > definition order
	public List<CChip> listBarLineChip = null!; // increasing definition order
	public List<CChip> listNoteChip = null!; // increasing definition order
	public List<CChip>[] listChip_Branch = null!;
	public List<CChip> listBRANCH = null!; // increasing time > definition order (consistent with listChip)
	public Dictionary<int, CWAV> listWAV = null!;
	public List<CJPOSSCROLL> listJPOSSCROLL = null!;
	public List<DanSongs> List_DanSongs = null!;
	private EScrollMode eScrollMode;

	public const int nMaxSoundCount = 4;
	public const int nMeasureResolution = 384;
	public const double msDanNextSongDelay = 6200.0;

	/// <summary>
	/// Sentinel file path placed in <c>SongMount.rChosenScore.ファイル情報.ファイルの絶対パス</c>
	/// when the song loading stage should use <see cref="OpenTaiko.DanBuilderPrebuiltTja"/> instead
	/// of reading a TJA file from disk.
	/// </summary>
	public const string DanBuilderSentinelPath = "::dan_builder::";
	public string PANEL = "";
	public string PATH_WAV = "";
	public string? PREIMAGE = null;
	public string PREVIEW = "";
	public string? strHashofDTXFile;
	public string strFileName = "";
	public string strFullPath = "";
	public string strFolderPath = "";
	public CLocalizationData SUBTITLE = new CLocalizationData();
	public CLocalizationData TITLE = new CLocalizationData();
	public double dbDTXVPlaySpeed = 1.0f;
	public int nDemoBGMOffset;

	private int nCurrentMeasureCount = 0; // 0: pre-#START, >= 1: post-#START (reset and updated when parsing either player-side headers or notechart definition)
	private int iNowMeasureAllBranches = 0;
	private int iDivNowMeasure = 0; // only used for parsing warnings
	private int? nDivsNowMeasure => divsPerMeasureAllBranches?[iNowMeasureAllBranches]; // unaccessible during parsing player-side headers

	private int[] nNowRollCountBranch = new int[3] { -1, -1, -1 };

	private int[] nRollChip_temp = new int[3];
	private int msOFFSET_Abs = 0; // from initial measure to music begin
	private bool isOFFSET_Negative = false;
	private int msMOVIEOFFSET_Abs = 0; // from music begin to video begin
	private bool isMOVIEOFFSET_Negative = false;
	public int msMovieOffset => this.isMOVIEOFFSET_Negative ? -this.msMOVIEOFFSET_Abs : this.msMOVIEOFFSET_Abs;
	private double dbNowBPM = 120.0;

	public bool[] bHasBranchDan = new bool[1] { false };

	//分岐関連
	private ECourse nCurrentCourse = ECourse.eNormal;

	public int nNotesCount_Common = 0;

	public int[] nDan_NotesCount = new int[1];
	public int[] nDan_AdLibCount = new int[1];
	public int[] nDan_MineCount = new int[1];
	public int[] nDan_BalloonHitCount = new int[1];
	public int[] nDan_BarRollCount = new int[1];

	public int[] nNotesCount_Branch = new int[3]; // [iBranch], including common
	public int nTotalAdLib;
	public int nTotalMine;
	public CChip[] pDan_LastChip = new CChip[1];

	private List<int>? divsPerMeasureAllBranches = null; // [iMeasureAllBranches] // null when parsing headers

	// Difficulty.Total for the pre-COURSE: default scope
	// -1 for the inaccessible difficulty due to unrecognized argument to COURSE:
	private int nowCourseScope = (int)Difficulty.Total;
	public int nReferenceDifficulty {
		get => (nowCourseScope >= 0 && nowCourseScope < (int)Difficulty.Total) ? nowCourseScope : (int)Difficulty.Oni;
		set => nowCourseScope = value;
	}

	public float fNow_Measure_s = 4.0f;
	public float fNow_Measure_m = 4.0f;
	public double dbNowTime = double.NegativeInfinity; // make pre-#START commands already occur in the beginning
	public Complex dbNowBMScrollTime = double.NegativeInfinity;
	public Complex dbNowScroll = 1.0;
	public Complex dbNowHiSpeed = 1.0; // #HISPEED: the visual beat advances at this × BPM, Y being the imaginary part
	public double dbLastTime = double.NegativeInfinity; // for TaikoJiro 1 #DELAY stops' beginning time
	public Complex dbLastBMScrollTime = double.NegativeInfinity;
	private EGameType? nowGameType = null;

	public bool isAfterLastBpmPoint = false; // set to true whenever this.dbNowTime is changed (except for rounding)
	public bool isBpmChangeInsertedBeforeDiv = false;
	public bool isBpmChangedMeasure = false;
	public double msLastBpmChangeTime = 0.0;
	public CBPM?[] lastBpmChanges = [null, null, null];

	public int[] bBARLINECUE = new int[2]; //命令を入れた次の小節の操作を実現するためのフラグ。0 = mainflag, 1 = cuetype
	public bool bMeasureLineInsert = false;

	//Normal Regular Masterにしたいけどここは我慢。
	private List<int>[] listBalloon_Branch = null!; // [3] for common
	private byte[] listBalloon_Branch_defined = Enumerable.Repeat<byte>(0, 4).ToArray(); // [3] for common; 0 = not defined, 1 = defined for previous player sides, 2 = defined for current player sides

	public List<SKBitmap> listLyric = null!; // lyric lines from #LYRIC, not including #LYRIC for songs having loaded lyric file
	public List<STLYRIC> listLyric2 = null!; // lyric lines from loaded lyric files
	public List<int>? IdxLyric2AtSongEnds = null; // null: not specified

	//public Dictionary<double, CChip> kusudaMAP = new Dictionary<double, CChip>();

	// If lyric file is used (VTT/LRC) for the i-th song, ignore #LYRIC commands for the i-th song
	public List<bool> usingLyricsFile = [];

	private int[] listBalloon_Branch_iLast = Enumerable.Repeat(-1, 4).ToArray(); // [3] for common

	public string[] scenePresets = [];

	public bool[] bChartExists = new bool[(int)Difficulty.Total];

	private const string dlmtSpace = " ";
	private const string dlmtEnter = "\n";

	private int nScrollDirection = 0;
	//2015.09.18 kairera0467
	//バタフライスライドみたいなアレをやりたいがために実装。
	//次郎2みたいな複素数とかは意味不明なので、方向を指定してスクロールさせることにした。
	//0:通常
	//1:上
	//2:下
	//3:右上
	//4:右下
	//5:左
	//6:左上
	//7:左下

	public string? strBGIMAGE_PATH = null;
	public string? strBGVIDEO_PATH = null;

	// In TJA notation but scaled to ms
	public double msSuddenShowOffset = 0;
	public double msSuddenMoveOffset = 0;

	public string? strBGM_PATH = null;
	public int SongVol;
	public LoudnessMetadata? SongLoudnessMetadata = null;

	public bool bGOGOTIME; //2018.03.11 kairera0467

	public bool[] IsBranchBarDraw = new bool[4]; // 仕様変更により、黄色lineの表示法を変更.2020.04.21.akasoko26
	public bool IsEndedBranching = true; // BRANCHENDが呼び出されたかどうか
	public Dan_C?[] Dan_C = new Dan_C?[CExamInfo.cMaxExam];

	public bool IsEnabledFixSENote;
	public int FixSENote;
	public bool IsEnabledPartnerNote;
	public bool IsEnabledNoteIf;
	public string? PendingNoteIfTrigger;
	public bool PendingNoteIfGlow;
	public bool IsEnabledGiantNote;
	public string? PendingGiantNoteOkTrigger;
	public string? PendingGiantNoteGoodTrigger;
	public bool PendingGiantNoteLink;
	public string? PendingCommandIfTrigger;
	public GaugeIncreaseMode GaugeIncreaseMode = GaugeIncreaseMode.Normal;

	#region [ EXTENDED VARiABLES ]
	public Dictionary<string, CSongObject> listObj = null!;
	public Dictionary<string, CTexture?> listTextures = null!;
	public Dictionary<string, CTexture> listOriginalTextures = null!;
	#endregion

	#region [ OpenTaiko-Exclusive TJA Extension Data ]

	public enum ECutSceneRepeatMode {
		UntilFirstUnmet = -1,
		FirstMet = 0,
		EverytimeMet = 1,
	}

	[Serializable]
	public class CutSceneDef {
		public required string FullPath;
		public BestPlayRecords.EClearStatus ClearRequirement = BestPlayRecords.EClearStatus.NONE;
		public string RequirementRange = "me";
		public ECutSceneRepeatMode RepeatMode = ECutSceneRepeatMode.FirstMet;
	}

	public CutSceneDef? CutSceneIntro;
	public List<CutSceneDef> CutSceneOutros = [];

	public static HGaugeMethods.EGaugeType? strConvertForceGauge(string strGaugeType) => strGaugeType.ToLower() switch {
		"none" => null,
		"normal" => HGaugeMethods.EGaugeType.NORMAL,
		"hard" => HGaugeMethods.EGaugeType.HARD,
		"extreme" => HGaugeMethods.EGaugeType.EXTREME,
		_ => throw new ArgumentOutOfRangeException(nameof(strGaugeType), strGaugeType, "Out of recognized values (None, Normal, Hard, Extreme)"),
	};

	public HGaugeMethods.EGaugeType? forceGauge = null;

	public enum EBoomRule {
		Scal,
		Ratio,
		Fatal,
	}

	public static EBoomRule strConvertBoomRule(string strBoomRule) => strBoomRule.ToLower() switch {
		"scal" => EBoomRule.Scal,
		"ratio" => EBoomRule.Ratio,
		"fatal" => EBoomRule.Fatal,
		_ => throw new ArgumentOutOfRangeException(nameof(strBoomRule), strBoomRule, "Out of recognized values (Scal, Ratio, Fatal)"),
	};

	public EBoomRule boomRule = EBoomRule.Scal;
	public float boomRuleValue = 4f;

	#endregion

	#region [Triggers and Counters]

	public CLocalCounters LocalCounters = new CLocalCounters();
	public CLocalTriggers LocalTriggers = new CLocalTriggers();

	#endregion




	// Constructor

	public CTja() {
		this.TITLE.SetString("default", "");
		this.SUBTITLE.SetString("default", "");

		this.nPolyphonicSounds = OpenTaiko.ConfigIni.nPoliphonicSounds;
		this.SongVol = CSound.DefaultSongVol;

		Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture; // Change default culture to invariant, fixes (Purota)
	}
	// sessionSheet: the (player count, side) whose sheet is loaded, instead of this session's (a watched replay's)
	public CTja(string strFileName, ETjaCompat? compatMode = null, Difficulty difficulty = Difficulty.Easy, int nPlayerSide = 0, bool loadChart = false, int nBGMAdjust = 0,
		(int Count, int Side)? sessionSheet = null)
		: this() {
		this.Activate(loadChart);
		if (compatMode != null)
			this.COMPAT = compatMode.Value; // default compat mode set by song folder
		this.sessionSheet = sessionSheet;
		this.tInput(strFileName, difficulty, nPlayerSide, loadChart, nBGMAdjust);
	}
	private (int Count, int Side)? sessionSheet;


	// メソッド

	public void tAVILoad() {
		if (this.bLoadChart) {
			if (this.listVD != null) {
				foreach (CVideoDecoder cvd in this.listVD.Values) {
					cvd.InitRead();
					cvd.dbPlaySpeed = OpenTaiko.ConfigIni.SongPlaybackSpeed;
				}
			}
		}
	}

	public void tWavePlaybackPositionAutoCorrection() {
		foreach (CWAV cwav in this.listWAV.Values) {
			this.tWavePlaybackPositionAutoCorrection(cwav);
		}
	}
	public void tWavePlaybackPositionAutoCorrection(CWAV wc) {
		if (wc.rSound[0] != null && wc.rSound[0]!.TotalPlayTime >= 5000) {
			for (int i = 0; i < nPolyphonicSounds; i++) {
				if ((wc.rSound[i] != null) && (wc.rSound[i]!.IsPlaying)) {
					long nCurrentTime = SoundManager.PlayTimer.SystemTimeMsReal;
					if (nCurrentTime > wc.nPlaybackStartTime[i]) {
						long nAbsTimeFromStartPlaying = nCurrentTime - wc.nPlaybackStartTime[i];
						// nInitialSeekMs: added by the Dan builder when the BGM chip is
						// clamped forward in time (to avoid playing during a previous song).
						// Seeking ahead by this amount keeps the audio in sync with the notes.
						long nSeekMs = nAbsTimeFromStartPlaying + wc.nInitialSeekMs;
						// WASAPI/ASIO用↓
						if (!OpenTaiko.stageGameScreen.bPAUSE) {
							if (wc.rSound[i]!.IsPaused) wc.rSound[i]!.Resume(nSeekMs);
							else wc.rSound[i]!.tSetPosition(nSeekMs);
						} else {
							wc.rSound[i]!.Pause();
						}
					}
				}
			}
		}
	}
	public void tWavPlaybackStop(int nWaveInternalNumber) {
		tWavPlaybackStop(nWaveInternalNumber, false);
	}
	public void tWavPlaybackStop(int nWaveInternalNumber, bool bAlsoRemoveFromMixer) {
		if (this.listWAV.TryGetValue(nWaveInternalNumber, out CWAV? cwav)) {
			for (int i = 0; i < nPolyphonicSounds; i++) {
				if (cwav.rSound[i] != null && cwav.rSound[i]!.IsPlaying) {
					if (bAlsoRemoveFromMixer) {
						cwav.rSound[i]!.tStopAndRemoveFromMixer();
					} else {
						cwav.rSound[i]!.StopReset();
					}
				}
				cwav.nPauseTime[i] = long.MinValue; // prevent unpause
			}
		}
	}
	public void tWAVLoad(CWAV cwav) {
		string str = string.IsNullOrEmpty(this.PATH_WAV) ? this.strFolderPath : this.PATH_WAV;
		str = str + cwav.strFileName;

		try {
			#region [ 同時発音数を、チャンネルによって変える ]

			int nPoly = nPolyphonicSounds;
			if (OpenTaiko.SoundManager.GetCurrentSoundDeviceType() != "DirectSound") // DShowでの再生の場合はミキシング負荷が高くないため、
			{
				// チップのライフタイム管理を行わない
				if (cwav.bIsSESound) nPoly = 1;
				else if (cwav.bIsBGMSound) nPoly = 1;
			}

			if (cwav.bIsBGMSound) nPoly = 1;

			#endregion

			for (int i = 0; i < nPoly; i++) {
				try {
					CSound.ReadSongFileWhole = true;
					try {
						cwav.rSound[i] = OpenTaiko.SoundManager.tCreateSound(str, ESoundGroup.SongPlayback);
					} finally {
						CSound.ReadSongFileWhole = false;
					}

					if (!OpenTaiko.ConfigIni.bDynamicBassMixerManagement) {
						cwav.rSound[i]!.AddBassSoundFromMixer();
					}

					// force chart end for all players when the WAVE of last song ends
					if (i == 0 && cwav.rSound[i] != null) {
						var chipBgm = cwav.PlayChip;
						bool isLastSongWave = (nReferenceDifficulty == (int)Difficulty.Dan) ?
							(this.List_DanSongs.Count > 0) && (cwav.nInternalNumber == this.List_DanSongs.Last().Wave!.nInternalNumber)
							: (cwav.nInternalNumber == 1);
						if (chipBgm != null && isLastSongWave) {
							for (int iPlayer = 0; iPlayer < OpenTaiko.ConfigIni.nPlayerCount; ++iPlayer)
								OpenTaiko.GetTJA(iPlayer)!.InsertEndOfChartChips(chipBgm.dbSoundTimems + cwav.rSound[i]!.TotalPlayTime, this.nCurrentMeasureCount, msFadeOutDelay: 0, sortListChip: true);
						}
					}

					if (OpenTaiko.ConfigIni.bOutputCreationReleaseLog) {
						Trace.TraceInformation("サウンドを作成しました。({3})({0})({1})({2}bytes)", cwav.strCommentText, str,
							cwav.rSound[0]!.SoundBufferSize, cwav.rSound[0]!.IsStreamPlay ? "Stream" : "OnMemory");
					}
				} catch (Exception e) {
					cwav.rSound[i] = null;
					Trace.TraceError("Failed to create the sound. ({0})({1})", cwav.strCommentText, str);
					Trace.TraceError(e.ToString());
				}
			}
		} catch (Exception exception) {
			Trace.TraceError("Failed to load the sound. ({0})({1})", cwav.strCommentText, str);
			Trace.TraceError(exception.ToString());

			for (int j = 0; j < nPolyphonicSounds; j++) {
				cwav.rSound[j] = null;
			}

			//continue;
		}
	}

	public static string tZZ(int n) {
		if (n < 0 || n >= 36 * 36)
			return "!!";    // オーバー／アンダーフロー。

		// n を36進数2桁の文字列にして返す。

		string str = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
		return new string(new char[] { str[n / 36], str[n % 36] });
	}

	// the character effect Minesweeper reads its factors from: the player's own character's
	public static DBCharacter.CharacterEffect FunModEffectOf(int player) {
		var chara = OpenTaiko.Tx.Characters[OpenTaiko.SaveFileInstances[player].data.Character];
		// The selected character or its effect data can be null (e.g. on iOS, or if Effects.json failed to
		// load), so fall back to default effect values so fun-mods still apply.
		return chara?.effect ?? new DBCharacter.CharacterEffect();
	}

	// draws: one in 0..99 per listChip element (ChartModDraws)
	public void tApplyFunMods(EFunMods eFun, int[] draws, DBCharacter.CharacterEffect effect) {
		var bombFactor = Math.Max(1, Math.Min(100, effect.BombFactor));
		var fuseRollFactor = Math.Max(0, Math.Min(100, effect.FuseRollFactor));

		switch (eFun) {
			case EFunMods.Minesweeper:
				for (int i = 0; i < this.listChip.Count; i++) {
					var chip = this.listChip[i];
					if (NotesManager.IsMissableNote(chip) && draws[i] < bombFactor)
						chip.nChannelNo = 0x1C;
					else if (NotesManager.IsBalloon(chip) && draws[i] < fuseRollFactor)
						chip.nChannelNo = 0x1D;
				}
				break;
			case EFunMods.Avalanche:
				for (int i = 0; i < this.listChip.Count; i++)
					this.listChip[i].dbSCROLL *= (draws[i] + 50) / (double)100;
				break;
			case EFunMods.DynamicBeat:
			case EFunMods.None:
			default:
				break;
		}
	}

	public void tInitLocalStores(int player = 0) {
		LocalCounters = new CLocalCounters(player);
		LocalTriggers = new CLocalTriggers(player);
	}

	// player: the one who plays this chart (a TCI chart's nPlayerSide is always 0); draws: one in 0..99 per listChip
	// element (ChartModDraws)
	public void tRandomizeTaikoChips(int player, ERandomMode eRandom, int[] draws) {
		//2016.02.11 kairera0467

		switch (eRandom) {
			case ERandomMode.Mirror:
				foreach (var chip in this.listChip) {
					switch (chip.nChannelNo) { // 100% flip
						case 0x11:
							chip.nChannelNo = 0x12;
							break;
						case 0x12:
							chip.nChannelNo = 0x11;
							break;
						case 0x13:
							chip.nChannelNo = 0x14;
							chip.nSenote = 6;
							break;
						case 0x14:
							chip.nChannelNo = 0x13;
							chip.nSenote = 5;
							break;
					}
				}
				break;
			case ERandomMode.Random:
				for (int i = 0; i < this.listChip.Count; i++) {
					var chip = this.listChip[i];
					int n = draws[i];

					if (n >= 0 && n <= 20) { // 21% flip
						switch (chip.nChannelNo) {
							case 0x11:
								chip.nChannelNo = 0x12;
								break;
							case 0x12:
								chip.nChannelNo = 0x11;
								break;
							case 0x13:
								chip.nChannelNo = 0x14;
								chip.nSenote = 6;
								break;
							case 0x14:
								chip.nChannelNo = 0x13;
								chip.nSenote = 5;
								break;
						}
					}
				}
				break;
			case ERandomMode.SuperRandom:
				for (int i = 0; i < this.listChip.Count; i++) {
					var chip = this.listChip[i];
					int n = draws[i];

					if (n >= 0 && n <= 50) { // 51% flip
						switch (chip.nChannelNo) {
							case 0x11:
								chip.nChannelNo = 0x12;
								break;
							case 0x12:
								chip.nChannelNo = 0x11;
								break;
							case 0x13:
								chip.nChannelNo = 0x14;
								chip.nSenote = 6;
								break;
							case 0x14:
								chip.nChannelNo = 0x13;
								chip.nSenote = 5;
								break;
						}
					}
				}
				break;
			case ERandomMode.MirrorRandom:
				for (int i = 0; i < this.listChip.Count; i++) {
					var chip = this.listChip[i];
					int n = draws[i];

					if (n >= 0 && n <= 80) { // 81% flip
						switch (chip.nChannelNo) {
							case 0x11:
								chip.nChannelNo = 0x12;
								break;
							case 0x12:
								chip.nChannelNo = 0x11;
								break;
							case 0x13:
								chip.nChannelNo = 0x14;
								chip.nSenote = 6;
								break;
							case 0x14:
								chip.nChannelNo = 0x13;
								chip.nSenote = 5;
								break;
						}
					}
				}
				break;
			case ERandomMode.Off:
			default:
				break;
		}

		if (PuchiChara.tGetEffect(player).AllPurple) {
			foreach (var chip in this.listChip) {
				if (chip.nChannelNo is 0x13 or 0x1A or 0x14 or 0x1B) {
					chip.nChannelNo = 0x101;
				}
			}
		}

		if (eRandom != ERandomMode.Off) {
			#region[ list作成 ]
			//ひとまずチップだけのリストを作成しておく。
			List<CChip> listNoteOnlyList;
			listNoteOnlyList = new List<CChip>();

			foreach (CChip chip in this.listChip) {
				if (chip.nChannelNo >= 0x11 && chip.nChannelNo < 0x18) {
					listNoteOnlyList.Add(chip);
				}
			}
			#endregion

			this.tSenotes_Core_V2(listNoteOnlyList);
		}
	}

	#region [ チップの再生と停止 ]
	public void tChipPlayback(CChip pChip, long nPlaybackStartSystemTimems) {
		if (OpenTaiko.ConfigIni.bNoAudioIfNot1xSpeed && OpenTaiko.ConfigIni.nSongSpeed != 20)
			return;

		if (pChip.nIntValue_InternalNumber >= 0) {
			if (this.listWAV.TryGetValue(pChip.nIntValue_InternalNumber, out CWAV? wc)) {
				int index = wc.nCurrentPlaybackSoundNumber = (wc.nCurrentPlaybackSoundNumber + 1) % nPolyphonicSounds;
				if ((wc.rSound[0] != null) &&
					(wc.rSound[0]!.IsStreamPlay || wc.rSound[index] == null)) {
					index = wc.nCurrentPlaybackSoundNumber = 0;
				}
				CSound? sound = wc.rSound[index];
				if (sound != null) {
					sound.PlaySpeed = OpenTaiko.ConfigIni.SongPlaybackSpeed;
					// 再生速度によって、WASAPI/ASIOで使う使用mixerが決まるため、付随情報の設定(音量/PAN)は、再生速度の設定後に行う

					// 2018-08-27 twopointzero - DON'T attempt to load (or queue scanning) loudness metadata here.
					//                           This code is called right after loading the .tja, and that code
					//                           will have just made such an attempt.
					OpenTaiko.SongGainController!.Set(wc.SongVol, wc.SongLoudnessMetadata, sound);

					sound.SoundPosition = wc.nPosition;
					sound.PlayStart(SoundManager.PlayTimer.SystemTimeToFrameworkTime(nPlaybackStartSystemTimems));
				}
				wc.nPlaybackStartTime[wc.nCurrentPlaybackSoundNumber] = nPlaybackStartSystemTimems;
				this.tWavePlaybackPositionAutoCorrection(wc);
			}
		}
	}
	public void tUpdateDynamicBeatSpeed(double newSpeed) {
		if (this.listWAV == null) return;
		// pause/resume and the BGM adjust keys seek to (time since the start) x speed: rebase the start so that
		// product stays where the sound is
		long now = SoundManager.PlayTimer.SystemTimeMs;
		foreach (CWAV cwav in this.listWAV.Values) {
			for (int i = 0; i < nPolyphonicSounds; i++) {
				CSound? sound = cwav.rSound[i];
				if (sound == null || !sound.IsPlaying) continue;
				cwav.nPlaybackStartTime[i] = tRebasedPlaybackStartTime(cwav.nPlaybackStartTime[i], now, sound.PlaySpeed, newSpeed);
				sound.SetSpeedWhilePlaying(newSpeed);
			}
		}
		if (this.listVD != null) {
			foreach (CVideoDecoder video in this.listVD.Values)
				video.dbPlaySpeed = newSpeed;
		}
	}

	// the start time at which (now - start) x newSpeed is the position (now - start) x oldSpeed reached
	internal static long tRebasedPlaybackStartTime(long start, long now, double oldSpeed, double newSpeed)
		=> (newSpeed > 0 && now > start) ? now - (long)Math.Round((now - start) * oldSpeed / newSpeed) : start;

	public void tEachAutoPlaySoundChipPlaybackTimeChange(int nBGMAdjustIncDecValue) {
		this.nBGMAdjust += nBGMAdjustIncDecValue;

		for (int i = 0; i < this.listChip.Count; i++) {
			int nChannelNumber = this.listChip[i].nChannelNo;
			if (((
					 (nChannelNumber == 1) ||
					 ((0x61 <= nChannelNumber) && (nChannelNumber <= 0x69))
				 ) ||
				 ((0x70 <= nChannelNumber) && (nChannelNumber <= 0x79))
				) ||
				(((0x80 <= nChannelNumber) && (nChannelNumber <= 0x89)) || ((0x90 <= nChannelNumber) && (nChannelNumber <= 0x92)))
			   ) {
				this.listChip[i].dbSoundTimems += nBGMAdjustIncDecValue;
			}
		}
		foreach (CWAV cwav in this.listWAV.Values) {
			for (int j = 0; j < nPolyphonicSounds; j++) {
				if ((cwav.rSound[j] != null) && cwav.rSound[j]!.IsPlaying) {
					cwav.nPlaybackStartTime[j] += nBGMAdjustIncDecValue;
				}
			}
		}
	}
	public void tAllChipPlaybackPause() {
		foreach (CWAV cwav in this.listWAV.Values) {
			for (int i = 0; i < nPolyphonicSounds; i++) {
				if ((cwav.rSound[i] != null) && cwav.rSound[i]!.IsPlaying) {
					cwav.rSound[i]!.Pause();
					cwav.nPauseTime[i] = SoundManager.PlayTimer.SystemTimeMs;
				}
			}
		}
	}
	public void tAllChipPlaybackReOpen() {
		foreach (CWAV cwav in this.listWAV.Values) {
			for (int i = 0; i < nPolyphonicSounds; i++) {
				// paused: pause >= play time (do resume)
				// stopped: pause < play time (do not resume)
				if ((cwav.rSound[i] != null) && cwav.rSound[i]!.IsPaused && cwav.nPauseTime[i] >= cwav.nPlaybackStartTime[i]) {
					cwav.rSound[i]!.Resume(cwav.nPauseTime[i] - cwav.nPlaybackStartTime[i]);
					cwav.nPlaybackStartTime[i] += SoundManager.PlayTimer.SystemTimeMs - cwav.nPauseTime[i];
				}
			}
		}
	}
	public void tStopAllChips() {
		if (this.listWAV == null) return;
		foreach (CWAV cwav in this.listWAV.Values) {
			this.tWavPlaybackStop(cwav.nInternalNumber);
		}
	}
	public void tStopAllChipsAndRemoveFromMixer() {
		if (this.listWAV == null) return;
		foreach (CWAV cwav in this.listWAV.Values) {
			this.tWavPlaybackStop(cwav.nInternalNumber, true);
		}
	}
	#endregion

	public void tInput(string file_name, Difficulty difficulty, int nPlayerSide, bool loadChart, int nBGMAdjust) {
		if (this.IsDeActivated || (loadChart && !this.bLoadChart))
			this.Activate(loadChart); // ensure Activate() is called; ensure Activate(true) is called if this.bLoadChart will be true

		this.strFullPath = Path.GetFullPath(file_name);
		this.strFileName = Path.GetFileName(this.strFullPath);
		this.strFolderPath = Path.GetDirectoryName(this.strFullPath) + Path.DirectorySeparatorChar;

		// Unique ID parsing/generation
		this.uniqueID = new CSongUniqueID(this.strFolderPath + @$"{Path.DirectorySeparatorChar}uniqueID.json");

		try {
			this.nPlayerSide = nPlayerSide;
			this.bLoadChart = loadChart;
			this.tProcessAllText(CJudgeTextEncoding.ReadTextFile(file_name), difficulty, nBGMAdjust);
		} catch (Exception ex) {
			Trace.TraceError("Oh? It seems there was an error. Oh brother.");
			Trace.TraceError(ex.ToString());
			Trace.TraceError("An exception occurred, but processing will continue. (79ff8639-9b3c-477f-bc4a-f2eea9784860)");
		}
	}
	public void tProcessAllText(string? strAllInputString, Difficulty Difficulty, int nBGMAdjust) {
		// the chart must be initialize even when the chart file is empty
		if (strAllInputString == null) {
			this.AddWarn("Failed to find or decode the chart file. Continued by loading an empty chart.");
			strAllInputString = "";
		} else if (string.IsNullOrEmpty(strAllInputString)) {
			this.AddWarn("The chart file is empty. Continued by loading an empty chart.");
		}

		{
			#region [ 初期化 ]
			for (int j = 0; j < 36 * 36; j++) {
				this.nInfiniteWAV![j] = -j;
				this.nInfiniteBPM![j] = -j;
				this.nInfinitePAN![j] = -10000 - j;
				this.nInfiniteSIZE![j] = -j;
			}
			this.bStackSkipIfToEndif = new Stack<bool>();
			this.bStackSkipIfToEndif.Push(false);
			for (int k = 0; k < 7; k++) {
				this.nRESULTIMAGEPriority[k] = 0;
				this.nRESULTMOVIEPriority[k] = 0;
				this.nRESULTSOUNDPriority[k] = 0;
			}
			#endregion
			#region [ 入力/行解析 ]
			#region[初期化]
			this.dbNowScroll = 1.0;
			this.nCurrentCourse = ECourse.eNormal;
			#endregion
			this.tInput_V4(strAllInputString, Difficulty);

			#endregion
			this.nInfiniteWAV = null;
			this.nInfiniteBPM = null;
			this.nInfinitePAN = null;
			this.nInfiniteSIZE = null;
			if (this.bLoadChart) {
				#region [ CWAV初期化 ]
				foreach (CWAV cwav in this.listWAV.Values) {
					if (cwav.nChipSize < 0) {
						cwav.nChipSize = 100;
					}
					if (cwav.nPosition <= -10000) {
						cwav.nPosition = 0;
					}
				}
				#endregion
				#region [ チップ倍率設定 ]						// #28145 2012.4.22 yyagi 二重ループを1重ループに変更して高速化)
				foreach (CChip chip in this.listChip) {
					if (this.listWAV.TryGetValue(chip.nIntValue_InternalNumber, out CWAV? cwav)) {
						chip.dbChipSizeRatio = ((double)cwav.nChipSize) / 100.0;
					}
				}
				#endregion
				if (this.listChip.Count > 0) {
					this.listChip.Sort();
					// 高速化のためにはこれを削りたいが、listChipの最後がn発声位置の終端である必要があるので、
					// 保守性確保を優先してここでのソートは残しておく
					// なお、093時点では、このソートを削除しても動作するようにはしてある。
					// (ここまでの一部チップ登録を、listChip.Add(c)から同Insert(0,c)に変更してある)
					// これにより、数ms程度ながらここでのソートも高速化されている。
				}
				if (this.listBRANCH.Count > 0) {
					this.listBRANCH.Sort();
				}
				#region [ 発声時刻の計算 ]
				double bpm = this.BASEBPM;

				long[] origListLyricTime = this.listLyric2.Select(x => x.Time).ToArray();

				// BPM point post-process: link next BPM change
				if (this.COMPAT is ETjaCompat.Jiro1 or ETjaCompat.TMG) {
					Array.Fill(this.lastBpmChanges, null);
					for (int i = this.listBPM.Count; i-- > 0;) {
						CBPM bpmPoint = this.listBPM[i];
						bpmPoint.next_bpm_change = this.lastBpmChanges[(int)bpmPoint.bpm_change_course];
						if (bpmPoint.point_type.HasFlag(EBPMPointType.BpmAtDiv)) {
							this.lastBpmChanges[(int)bpmPoint.bpm_change_course] = bpmPoint;
						}
					}
				}

				// TaikoJiro 1 behavior: A BPM change truncates notes' (not bar lines'?) beat to pixels. Ref: https://note.com/lime_5137/n/n672c0a41495d
				if (this.COMPAT is ETjaCompat.Jiro1) {
					Array.Fill(this.lastBpmChanges, null);
					foreach (CBPM bpmPoint in this.listBPM) {
						var branch = bpmPoint.bpm_change_course;
						CBPM? lastBpmChange = this.lastBpmChanges[(int)branch];
						if (lastBpmChange == null) {
							if (bpmPoint.point_type == EBPMPointType.InitBpm)
								this.lastBpmChanges[(int)bpmPoint.bpm_change_course] = bpmPoint;
							continue;
						}

						if (!(bpmPoint.point_type.HasFlag(EBPMPointType.BpmAtDiv) || bpmPoint.point_type.HasFlag(EBPMPointType.BpmMeasEnd))) {
							bpmPoint.th16BeatDrift = lastBpmChange.th16BeatDrift;
							continue;
						}

						// TaikoJiro 1 4-beat distance = Math.Min(512, Math.Round(512 * NotedistRate) + 1)
						// NotedistRate: 1.0 (=> 512) for Notedist=0, 0.9 (=> 462) for Notedist=1, 0.82 (=> 421) for Notedist=2
						// Notedist=2 is seen in most charts
						// NOTICE: still inaccurate despite the drift between BPM changes seems correct
						// might be also affected by the incomplete negative delay simulation
						const double pxTh16Beats_Jiro1NoteDist2 = 421 / 16.0;
						var dPxJiro1Hs1 = pxTh16Beats_Jiro1NoteDist2 * (bpmPoint.bpm_change_bmscroll_time - lastBpmChange.bpm_change_bmscroll_time);
						var dPxJiro1 = bpmPoint.bpm_change_scroll * dPxJiro1Hs1;
						Complex dPxJiro1Fix = new(dPxJiro1.Real % 1, dPxJiro1.Imaginary % 1);
						bpmPoint.th16BeatDrift = (bpmPoint.bpm_change_scroll == 0) ?
							lastBpmChange.th16BeatDrift
							: lastBpmChange.th16BeatDrift - dPxJiro1Fix / bpmPoint.bpm_change_scroll / pxTh16Beats_Jiro1NoteDist2;

						this.lastBpmChanges[(int)bpmPoint.bpm_change_course] = bpmPoint;
					}
				}

				// Chip post-process:
				// * Offset chips from RawTjaTime To TjaTime; see RawTjaTimeToTjaTimeMusic()
				// * TaikoJiro 1 behavior: Notes' scrolling BPM and HBScroll beat (but not time) are re-adjusted to the active timing
				//   (also affect notes' time in TaikoJiro 2 (?))
				// * Truncate movement of unfinished JPosScrolls and calculate resulting source coordination for deterministic behavior
				CJPOSSCROLL? lastJPosScroll = null;
				foreach (CChip chip in this.listChip) {
					int ch = chip.nChannelNo;

					// placeholder values
					CBPM bpmPoint = listBPM[0];
					Complex th16_beat = 0;
					if (this.COMPAT is not (ETjaCompat.TJAP3 or ETjaCompat.OOS)) {
						bpmPoint = CStagePlayScreenCommon.GetNowPBPMPoint(this, chip.dbSoundTimems, chip.nBranch, ignoreDelay: true);
						th16_beat = CStagePlayScreenCommon.GetNowPBMTime(bpmPoint, chip.dbSoundTimems, this.COMPAT);
					}

					switch (ch) {
						case 0x01: {
								if (this.isOFFSET_Negative == false)
									chip.dbSoundTimems += this.msOFFSET_Abs;

								#region[listlyric2の時間合わせ]
								if (this.IdxLyric2AtSongEnds != null && this.IdxLyric2AtSongEnds.Count > 0) {
									bool isWave = (chip.nIntValue_InternalNumber == idxListWAVWave1to);
									if (!(isWave && this.List_DanSongs.Count > 0)) { // any #NEXTSONG skips WAVE:
										int idxLyricFile = isWave ? 0 : chip.nIntValue_InternalNumber - (idxListWAVWave1to + 1);
										if (idxLyricFile >= 0 && idxLyricFile < this.IdxLyric2AtSongEnds.Count) {
											int idxStart = (idxLyricFile == 0) ? 0 : this.IdxLyric2AtSongEnds[idxLyricFile - 1];
											int idxEnd = this.IdxLyric2AtSongEnds[idxLyricFile];
											for (int ind = idxStart; ind < idxEnd; ind++) {
												STLYRIC lyrictmp = this.listLyric2[ind];
												lyrictmp.Time = origListLyricTime[ind].SaturatingAdd(chip.nSoundTimems);
												this.listLyric2[ind] = lyrictmp;
											}
										}
									}
								}
								#endregion
								continue;
							}
						case 0x02:  // BarLength
						{
								if (this.isOFFSET_Negative)
									chip.dbSoundTimems += this.msOFFSET_Abs;
								continue;
							}
						case 0x03:  // Initial BPM
						{
								if (this.isOFFSET_Negative)
									chip.dbSoundTimems += this.msOFFSET_Abs;
								// this.dbNowBPM has already been initialized
								continue;
							}
						case 0x04:  // BGA (レイヤBGA1)
						case 0x07:  // レイヤBGA2
							break;


						case 0x55:
						case 0x56:
						case 0x57:
						case 0x58:
						case 0x59:
						case 0x60:
							break;

						case 0x05:  // Extended Object (非対応)
						case 0x06:  // Missアニメ (非対応)
						case 0x5A:  // 未定義
						case 0x5b:  // 未定義
						case 0x5c:  // 未定義
						case 0x5d:  // 未定義
						case 0x5e:  // 未定義
						case 0x5f:  // 未定義
						{
								continue;
							}
						case 0x08:  // 拡張BPM
						{
								if (this.isOFFSET_Negative)
									chip.dbSoundTimems += this.msOFFSET_Abs;
								if (this.COMPAT is ETjaCompat.TJAP3 or ETjaCompat.OOS && this.listBPM.ElementAtOrDefault(chip.nIntValue_InternalNumber) is CBPM cBPM && cBPM == chip.bpmPoint) {
									bpm = cBPM.dbBPMValue;
									this.dbNowBPM = bpm;
								}
								continue;
							}
						case 0x54:  // 動画再生
						{
								if (this.isOFFSET_Negative == false)
									chip.dbSoundTimems += this.msOFFSET_Abs;
								continue;
							}
						case 0x97:
						case 0x98:
						case 0x99: {
								if (this.isOFFSET_Negative) {
									chip.dbSoundTimems += this.msOFFSET_Abs;
								}
								continue;
							}
						case 0x9A: {

								if (this.isOFFSET_Negative) {
									chip.dbSoundTimems += this.msOFFSET_Abs;
								}
								continue;
							}
						case 0x9D: {
								continue;
							}
						case 0xDC: {
								if (this.isOFFSET_Negative)
									chip.dbSoundTimems += this.msOFFSET_Abs;
								continue;
							}
						case 0xDE: {
								if (this.isOFFSET_Negative) {
									chip.dbSoundTimems += this.msOFFSET_Abs;
									chip.nBranchTimems += this.msOFFSET_Abs;
								}
								continue;
							}
						case 0x52: {
								if (this.isOFFSET_Negative) {
									chip.dbSoundTimems += this.msOFFSET_Abs;
									chip.nBranchTimems += this.msOFFSET_Abs;
								}
								continue;
							}
						case 0xDF: {
								if (this.isOFFSET_Negative)
									chip.dbSoundTimems += this.msOFFSET_Abs;
								continue;
							}
						case 0xE0: {
								continue;
							}
						case 0xE2: { // #JPOSSCROLL
								if (this.isOFFSET_Negative)
									chip.dbSoundTimems += this.msOFFSET_Abs;

								// calculate accumulated movement by time order (not definition order)
								CJPOSSCROLL jposs = this.listJPOSSCROLL[chip.nIntValue_InternalNumber];
								if (lastJPosScroll == null) {
									jposs.pxOrigX = 0;
									jposs.pxOrigY = 0;
								} else {
									if (lastJPosScroll.msMoveDt > 0) {
										double msLastMoveDt = lastJPosScroll.msMoveDt;
										double msCanMove = double.Max(0, chip.dbSoundTimems - lastJPosScroll.chip!.dbSoundTimems);
										// truncate movement of last JPosScroll if unfinished
										if (msCanMove < msLastMoveDt) {
											double lastMoveRate = msCanMove / msLastMoveDt;
											lastJPosScroll.msMoveDt = msCanMove;
											lastJPosScroll.pxMoveDx *= lastMoveRate;
											lastJPosScroll.pxMoveDy *= lastMoveRate;
										}
									}
									jposs.pxOrigX = lastJPosScroll.pxOrigX + lastJPosScroll.pxMoveDx;
									jposs.pxOrigY = lastJPosScroll.pxOrigY + lastJPosScroll.pxMoveDy;
								}
								lastJPosScroll = jposs;
								continue;
							}
						default: {
								// query using raw tja time
								// pre-calculated HBScroll beat distance when the note should move
								if (NotesManager.IsHittableNote(chip)
									&& chip.msMoveOffset < float.PositiveInfinity
									&& chip.eScrollMode is EScrollMode.BMScroll or EScrollMode.HBScroll
									) {
									var msMoveTime = chip.dbSoundTimems - chip.msMoveOffset;
									var bpmDefMove = CStagePlayScreenCommon.GetNowPBPMPoint(this, msMoveTime, chip.nBranch, ignoreDelay: true);
									var th16BeatMove = CStagePlayScreenCommon.GetNowPBMTime(bpmDefMove, msMoveTime, this.COMPAT);
									var bpmDef = CStagePlayScreenCommon.GetNowPBPMPoint(this, chip.dbSoundTimems, chip.nBranch, ignoreDelay: true);
									var th16Beat = CStagePlayScreenCommon.GetNowPBMTime(bpmDef, chip.dbSoundTimems, this.COMPAT);
									chip.th16DBeatPreMove = th16Beat - th16BeatMove;
								}

								if (this.isOFFSET_Negative)
									chip.dbSoundTimems += this.msOFFSET_Abs;
								if (this.COMPAT is ETjaCompat.TJAP3 or ETjaCompat.OOS) {
									chip.dbBPM = bpm;
								} else {
									chip.fBMSCROLLTime = th16_beat;
									chip.bpmPoint = bpmPoint;
									chip.dbBPM = bpmPoint.dbBPMValue;
									chip.dbHISPEED = bpmPoint.hispeed;
									chip.dbSCROLL = bpmPoint.bpm_change_scroll;
									chip.eScrollMode = bpmPoint.scroll_mode;
								}
								continue;
							}
					}
				}
				// NOTE: Fairly Ad-hoc solution for the 2-5P missing in autoplay issue, to keep an eye on
				// re-sort: OFFSET moves music and note chips apart
				this.listChip.Sort();
				#endregion

				#region[listlyricを時間順に並び替え。]
				this.listLyric2.Sort((lhs, rhs) => (lhs.Time, lhs.index).CompareTo((rhs.Time, rhs.index)));
				#endregion

				this.nBGMAdjust = 0;
				this.tEachAutoPlaySoundChipPlaybackTimeChange(nBGMAdjust);

				#region [ チップの種類を分類し、対応するフラグを立てる ]
				foreach (CChip chip in this.listChip) {
					if ((chip.nChannelNo == 0x01 && this.listWAV.TryGetValue(chip.nIntValue_InternalNumber, out CWAV? cwav)) && !cwav.listThisWAVUseChannelNumberSet.Contains(chip.nChannelNo)) {
						cwav.listThisWAVUseChannelNumberSet.Add(chip.nChannelNo);

						int c = chip.nChannelNo >> 4;
						switch (c) {
							case 0x01:
								cwav.bIsDrumsSound = true; break;
							case 0x06:
							case 0x07:
							case 0x08:
							case 0x09:
								cwav.bIsSESound = true; break;
							case 0x00:
								if (chip.nChannelNo == 0x01) {
									cwav.bIsBGMSound = true; break;
								}
								break;
						}
					}
				}
				#endregion
				#region[ seNotes計算 ]
				if (this.PlayerSideMetadata.bHasBranch)
					this.tSetSenotes_branch();
				else
					this.tSetSenotes();

				#endregion
				#region [ bLogDTX詳細ログ出力 ]
				if (OpenTaiko.ConfigIni.bOutputDetailedDTXLog) {
					foreach (CWAV cwav in this.listWAV.Values) {
						Trace.TraceInformation(cwav.ToString());
					}
					foreach (CBPM cbpm3 in this.listBPM) {
						Trace.TraceInformation(cbpm3.ToString());
					}
					foreach (CChip chip in this.listChip) {
						Trace.TraceInformation(chip.ToString());
					}
				}
				#endregion
				int nIntValueManager = 0;
				foreach (CChip chip in this.listChip) {
					if (chip.nChannelNo != 0x54)
						chip.nIntValue = nIntValueManager;
					nIntValueManager++;
				}

			}
		}
	}

	/// <summary>
	/// <paramref name="nMode"/> == 0: preserve notechart symbols
	/// <paramref name="nMode"/> == 1: preserve notechart symbols, commands, and EXAM headers
	/// </summary>
	/// <returns>A single TJA line without certain commands and headers, or null if nothing left</returns>
	private static string? RemoveCommandFromTJALine(string input, int nMode) {
		// 18/11/11 AioiLight 譜面にSpace、スペース、Tab等が入っているとおかしくなるので修正。
		// 多分コマンドもスペースが抜かれちゃっているが、コマンド行を除く譜面を返すので大丈夫(たぶん)。
		string line = input.Trim();

		if (nMode == 0) {
			if (!string.IsNullOrEmpty(line) && NotesManager.IsLikelyNoteDataLine(line)) {
				return line;
			}
		} else if (nMode == 1) {
			if (!string.IsNullOrEmpty(line) && (
				line.Substring(0, 1) == "#"
				|| line.StartsWith("EXAM")
				|| NotesManager.IsLikelyNoteDataLine(line)
			)) {
				return line;
			}
		}
		return null;
	}

	/// <summary>
	/// Preprocess TJA string:
	/// * Replace tabs with spaces
	/// * Remove comments and empty lines
	/// * Read file-scope headers
	/// </summary>
	/// <param name="strTja"></param>
	/// <returns></returns>
	private string preprocessTjaStr(string strTja) {
		// replace each tab with a space
		unsafe {
			fixed (char* s = strTja) {
				for (int i = 0; i < strTja.Length; i++) {
					if (s[i] == '\t')
						s[i] = ' ';
				}
			}
		}

		// Rebuild string
		var sb = new StringBuilder();
		// .NET 9+: foreach (Range range in span.Split(dlmtEnter))
		for (int off = 0, eol; off < strTja.Length; off = eol + 1) {
			eol = strTja.IndexOf(dlmtEnter, off);
			if (eol < 0)
				eol = strTja.Length;
			// Remove comments
			int idxComment = strTja.IndexOf("//", off, eol - off);
			if (idxComment < 0)
				idxComment = eol;
			// Skip empty lines
			if (idxComment <= off)
				continue;

			string line = strTja.Substring(off, idxComment - off);

			//2015.05.21 kairera0467
			//ヘッダの読み込みは譜面全体から該当する命令を探す。
			//少し処理が遅くなる可能性はあるが、ここは正確性を重視する。
			//点数などの指定は後から各コースで行うので問題は無いだろう。
			this.TryParseGlobalHeader(line);

			sb.Append(line + dlmtEnter);
		}
		return sb.ToString();
	}


	private const RegexOptions CourseSectionSplitRegexOptions =
		RegexOptions.Compiled |
		RegexOptions.CultureInvariant |
		RegexOptions.IgnoreCase |
		RegexOptions.Multiline |
		RegexOptions.Singleline;
	private const string CoursePrefixRegexPattern = @"^COURSE\s*:";
	private static readonly Regex CourseSplitRegex = new Regex($"(?={CoursePrefixRegexPattern})", CourseSectionSplitRegexOptions);

	/// <summary>
	/// コースごとに譜面を分割する。
	/// </summary>
	/// <param name="strTJA"></param>
	/// <returns>各コースの譜面(string[5])</returns>
	private string[] tSplitChartByCourse(string strTJA) {
		string[] strCourseTJA = new string[(int)Difficulty.Total + 1]; // last for global

		string[] courseSections = CourseSplitRegex.Split(strTJA);
		//tja内に「COURSE」があればここを使う。
		for (int n = 0; n < courseSections.Length; n++) {
			if (string.IsNullOrEmpty(courseSections[n]))
				continue;

			int nCourse = (int)Difficulty.Total;
			if (n > 0) {
				// courseSections[n] (n > 1) starts with `COURSE` + `:`
				int valueStart = courseSections[n].IndexOf(':') + 1;

				int eol = courseSections[n].IndexOf(dlmtEnter);
				if (eol < 0)
					eol = courseSections[n].Length;

				string strCourse = courseSections[n].Substring(valueStart, eol - valueStart);
				try {
					nCourse = strConvertCourse(strCourse);
				} catch (ArgumentOutOfRangeException) {
					nCourse = -1; // TaikoJiro 1 compatibility: unknown difficulties becomes inaccessible
					// already warned at TryParseGlobalHeader()
				}
			}
			if (nCourse >= 0) {
				strCourseTJA[nCourse] ??= "";
				strCourseTJA[nCourse] += courseSections[n];
			}
		}

		return strCourseTJA;
	}

	/// <summary>
	/// 新型。
	/// ○未実装
	/// _「COURSE」定義が無い譜面は未対応
	/// 　→ver2015082200で対応完了。
	///
	/// </summary>
	/// <param name="strInput">譜面のデータ</param>
	private void tInput_V4(string strInput, Difficulty difficulty) {
		{
			strInput = this.preprocessTjaStr(strInput);

			#region[譜面]

			Difficulty nLoadCourse = difficulty;
			int nChartCount = 0; //2017.07.22 kairera0467 tjaに含まれる譜面の数

			//まずはコースごとに譜面を分割。
			var strSplitChart = this.tSplitChartByCourse(strInput);
			string globalCourse = strSplitChart[(int)Difficulty.Total];
			bool hasGlobalCourse = !string.IsNullOrEmpty(globalCourse);
			// check difficulty availability and fix availability for song select
			for (int i = 0; i < (int)Difficulty.Total; i++) {
				if (this.bChartExists[i]) {
					nChartCount++;
					this.SongListCourseMetadata[i].LEVELtaiko = Math.Max(0, this.SongListCourseMetadata[i].LEVELtaiko);
					// keep the decimal aligned with the truncated level; fall back to the int when no decimal was parsed
					this.SongListCourseMetadata[i].LEVELtaikoDecimal = this.SongListCourseMetadata[i].LEVELtaikoDecimal >= 0
						? Math.Max(0, this.SongListCourseMetadata[i].LEVELtaikoDecimal)
						: this.SongListCourseMetadata[i].LEVELtaiko;
				} else {
					this.SongListCourseMetadata[i].LEVELtaiko = -1;
					this.SongListCourseMetadata[i].LEVELtaikoDecimal = -1;
				}
			}

			#region[ 読み込ませるコースを決定 ]
			for (int n = 0; n < (int)Difficulty.Total; ++n) {
				var iDiff = (int)(difficulty + n) % (int)Difficulty.Total;
				if (this.bChartExists[iDiff]) {
					nLoadCourse = (Difficulty)iDiff;
					break;
				}
			}
			this.nReferenceDifficulty = (int)nLoadCourse;
			#endregion

			//指定したコースの譜面の命令を消去する。
			var (strUpperHeaders, strCourse) = CDTXStyleExtractor.tSessionChart(
				globalCourse, strSplitChart[(int)nLoadCourse],
				nLoadCourse,
				this.sessionSheet?.Count ?? (OpenTaiko.ConfigIni.bAIBattleMode ? 1 : OpenTaiko.ConfigIni.nPlayerCount),
				this.sessionSheet?.Side ?? this.nPlayerSide,
				this.strFullPath);

			//ここで1行の文字数をカウント。配列にして返す。
			int divPerMeasure = 0;
			try {
				foreach ((string part, bool forCurrentPlayerSide) in new[] { (strUpperHeaders, false), (strCourse, true) }) {
					using StringReader reader = new(part);
					for (string? line; (line = reader.ReadLine()) != null;) {
						if (!String.IsNullOrEmpty(line)) {
							this.TryParsePlayerSideHeader(line, forCurrentPlayerSide);
						}
					}
				}

				this.divsPerMeasureAllBranches = new List<int>();
				{
					using StringReader reader = new(strCourse);
					for (string? line; (line = reader.ReadLine()) != null;) {
						line = RemoveCommandFromTJALine(line, 0);
						if (String.IsNullOrEmpty(line))
							continue;
						if (!line.Contains(',') && !String.IsNullOrEmpty(line)) {
							divPerMeasure += line.Count(char.IsAsciiLetterOrDigit);
						} else {
							this.divsPerMeasureAllBranches.Add(divPerMeasure + line.Count(char.IsAsciiLetterOrDigit));
							divPerMeasure = 0;
						}
					}
				}
				this.divsPerMeasureAllBranches.Add(divPerMeasure); // after last comma
			} catch (Exception ex) {
				Trace.TraceError(ex.ToString());
				Trace.TraceError("An exception occurred; continuing. (9e401212-0b78-4073-88d0-f7e791f36a91)");
			}

			//読み込み部分本体に渡す譜面を作成。
			//0:ヘッダー情報 1:#START以降 となる。個数の定義は後からされるため、ここでは省略。
			this.nCurrentMeasureCount = 0; // pre-#START
			this.iNowMeasureAllBranches = 0;
			try {
				{
					using StringReader reader = new(strCourse);
					bool endReached = false;
					for (string? line; (line = reader.ReadLine()) != null;) {
						line = RemoveCommandFromTJALine(line, 1);
						if (String.IsNullOrEmpty(line))
							continue;
						nNowReadLine++;
						if (this.tInput_LineParseChart_V4(line)) {
							endReached = true;
							break;
						}
					}
					this.EndChartDefinitionBody(endReached); // handled here as #END might be missing
				}

				// Retrieve all the global exams (non individual) at the end
				if (List_DanSongs.Count > 0) {
					for (int i = 0; i < CExamInfo.cMaxExam; i++) {
						if (Dan_C[i] != null && List_DanSongs[0].Dan_C[i] == null) {
							List_DanSongs[0].Dan_C[i] = Dan_C[i];
						}
					}
				}

			} catch (Exception ex) {
				Trace.TraceError(ex.ToString());
				Trace.TraceError("An exception occurred; continuing. (2da1e880-6b63-4e82-b018-bf18c3568335)");
			}
			#endregion
		}
	}

	private static readonly Regex CommandAndArgumentRegex =
		new Regex(@"^(#[A-Z]+)(?:\s?)(.+?)?$", RegexOptions.Compiled);

	private static readonly Regex FormatExceptionMessageRegex =
		new Regex(@"^The input string '(.*?)' was not in a correct format\.", RegexOptions.Compiled);

	private static readonly Regex ArgumentOutOfRangeExceptionRegex =
		new Regex(@"^(.*?)(?: \(Parameter '(.*?)'\))?\r?\nActual value was (.*?)\.(?!\S)", RegexOptions.Compiled); // allow the value to have inner dots (.) not before inner-spaces

	private static string GetTjaErrorReason(Exception? ex, bool noArgName = false, bool noArgValue = false) {
		switch (ex) {
			case null:
				return "";
			case NthArgError:
				return GetTjaErrorReason(ex.InnerException, noArgName, noArgValue);
			case IndexOutOfRangeException:
				return "Too few arguments";
			case ArgumentOutOfRangeException: {
					if (noArgName || noArgValue) {
						var match = ArgumentOutOfRangeExceptionRegex.Match(ex.Message);
						if (match.Success) {
							StringBuilder sb = new();
							sb.Append(match.Groups[1].ToString());
							if (!noArgName)
								sb.Append($" (Parameter '{match.Groups[2].ToString()}')");
							if (!noArgValue)
								sb.Append($": [{match.Groups[3]}]");
							return sb.ToString();
						}
					}
					return ex.Message;
				}
			case FormatException: {
					string? expectedType = null;
					if (ex.TargetSite?.Name == "ParseComplex") {
						expectedType = "Complex Number";
					} else if (ex.TargetSite?.DeclaringType?.FullName?.StartsWith("System.") ?? false) {
						expectedType = ex.TargetSite.DeclaringType.FullName.Substring("System.".Length);
					}

					var match = FormatExceptionMessageRegex.Match(ex.Message);
					StringBuilder sb = new();
					if (!string.IsNullOrEmpty(expectedType)) {
						sb.Append($"Bad {expectedType} format");
					} else {
						sb.Append("Bad format");
					}
					if (!noArgValue && match.Success) {
						sb.Append($": [{match.Groups[1]}]");
					}
					return sb.ToString();
				}

			default:
				return ex.Message;
		}
	}

	private void AddWarn(string msg, Exception? ex = null, string? input = null) {
		StringBuilder sb = new($"[{strFileName}]: {msg}");
		if (this.nCurrentMeasureCount > 0) { // post-#START
			sb.Append(" | ");
			if (!this.IsEndedBranching)
				sb.Append($"Branch {this.nCurrentCourse}, ");
			sb.Append($"Measure {this.nCurrentMeasureCount}");
			var nDivs = nDivsNowMeasure;
			if (nDivs != null) // parsing notechart definition
				sb.Append($", Division {this.iDivNowMeasure + 1}/{nDivs}");
		}
		if (!string.IsNullOrEmpty(input))
			sb.Append($" | Input: [{input}]");

		if (this.bLoadChart)
			LogNotification.PopWarning(sb.ToString());
		else
			Trace.TraceWarning(sb.ToString());
		Trace.TraceWarning($"TJA file: '{strFullPath}', at {(Difficulty)this.nReferenceDifficulty}, line {nNowReadLine}" + ((ex == null) ? "" : $", Error: {ex.ToString()}"));
	}

	private static string FormatArgumentName(int? argIdx, string? argName)
		=> (argIdx == null ? "" : $" {argIdx + 1}")
			+  (string.IsNullOrEmpty(argName) ? "" : $" ({argName})");
	private static string FormatReasons(Exception? ex, string? reason, string? argumentFull, bool noArgName = false, bool noArgValue = false)
		=> string.Join(" | ", new[] {
			GetTjaErrorReason(ex, noArgName, noArgValue),
			reason,
			(argumentFull == null) ? null : $"Full arguments: [{argumentFull}]",
		}.Where(x => !string.IsNullOrEmpty(x)));
	private void AddCommandError(string command, string? arg, string? reason = null, Exception? ex = null, int? idxArg = null, string? argName = null, string? argsFull = null)
		=> AddWarn($"Bad {command} argument{FormatArgumentName(idxArg, argName)}: [{arg}]: {FormatReasons(ex, reason, argsFull, argName != null, arg != null)}", ex);

	private void AddArgError(string command, string argName, string argValue, string? reason = null, Exception? ex = null)
		=> AddCommandError(command, argValue, reason, ex, argName: argName);
	private void AddArgError(string command, string? argsFull, int idxArg, string? argName, string argValue, string? reason = null, Exception? ex = null)
		=> AddCommandError(command, argValue, reason, ex, idxArg: idxArg, argName: argName, argsFull: argsFull);
	private void AddArgError(NthArgError ex)
		=> AddCommandError(ex.Command, ex.ArgValue, ex.Reason, ex.InnerException, idxArg: ex.idxArgument, argName: ex.ArgName, argsFull: ex.ArgsFull);

	[Serializable]
	public class NthArgError : Exception {
		public string Command;
		public string? ArgsFull = null;
		public int? idxArgument = null;
		public string? ArgName = null, ArgValue = null;
		public string Reason;

		public NthArgError(string command, string? argValue, string? argName, string reason = "", Exception? innerException = null) : base("", innerException) {
			this.Command = command;
			this.ArgName = argName;
			this.ArgValue = argValue;
			this.Reason = reason;
		}
		public NthArgError(string command, string? argsFull, int? idxArg, string? argName, string? argValue, string reasonExtra = "", Exception? innerException = null) : base("", innerException) {
			this.Command = command;
			this.ArgsFull = argsFull;
			this.idxArgument = idxArg;
			this.ArgName = argName;
			this.ArgValue = argValue;
			this.Reason = reasonExtra;
		}
	}

	private static void ParseArg(string command, string? argsFull, int? idxArg, ReadOnlySpan<string> argValues, string argName, Action<string> parseAndSet, string reasonFail = "") {
		string? argValue = null;
		try {
			argValue = argValues[idxArg ?? 0];
			parseAndSet(argValue);
		} catch (Exception ex) {
			throw new NthArgError(command, argsFull, idxArg, argName, argValue, reasonFail, ex);
		}
	}
	private static void ParseArg(string command, string argValue, string argName, Action<string> parseAndSet, string reasonFail = "")
		=> ParseArg(command, null, null, [argValue], argName, parseAndSet, reasonFail);
	private static void ParseArg(string command, string argsFull, ReadOnlySpan<string> argValues, int idxArg, string argName, Action<string> parseAndSet, string reasonFail = "")
		=> ParseArg(command, argsFull, idxArg, argValues, argName, parseAndSet, reasonFail);

	private void TryArg(Action action) {
		try {
			action();
		} catch (NthArgError ex) {
			this.AddArgError(ex);
		}
	}


	public static string[] SplitComma(string input) {
		var result = new List<string>();
		var workingIndex = 0;
		for (int i = 0; i < input.Length; i++) {
			if (input[i].Equals(',')) // カンマにぶち当たった
			{
				if (i - 1 >= 0 && input[i - 1].Equals('\\')) {
					input = input.Remove(i - 1, 1);
					--i;
				} else {
					// workingIndexから今の位置までをリストにブチ込む
					result.Add(input.Substring(workingIndex, i - workingIndex));
					// workingIndexに今の位置+1を代入
					workingIndex = i + 1;
				}
			}
			if (i + 1 == input.Length) // 最後に
			{
				result.Add(input.Substring(workingIndex, input.Length - workingIndex));
			}
		}
		return result.ToArray();
	}

	private static bool TokenizeCommand(string InputText, out string command, out string argumentFull, out string argument) {
		#region [Split comma and arguments values]
		var match = CommandAndArgumentRegex.Match(InputText);
		if (!match.Success) {
			command = argumentFull = argument = "";
			return false;
		}

		command = match.Groups[1].Value;
		var argumentMatchGroup = match.Groups[2];
		argumentFull = argumentMatchGroup.Success ? argumentMatchGroup.Value : "";

		// For handling arguments ending in a ` `-or-`,`-containing string, use argumentFull

		// remove trailing whitespaces and commas
		argument = argumentFull.TrimEnd([',', ' ']);
		return true;
		#endregion
	}

	private (bool success, bool endReached) TryParseCommand(string InputText) {
		if (!TokenizeCommand(InputText, out string command, out string argumentFull, out string argument))
			return (false, false);

		try {
			return (true, this.ParseCommand(command, argument, argumentFull));
		} catch (NthArgError ex) {
			this.AddArgError(ex);
		} catch (Exception ex) {
			this.AddCommandError(command, argumentFull, ex: ex);
		}
		return (false, false);
	}

	private static void ThrowIfNaNForTiming(double value, [CallerArgumentExpression(nameof(value))] string? paramName = null) {
		if (double.IsNaN(value))
			throw new ArgumentOutOfRangeException(paramName, value, "NaN is forbidden for timing commands");
	}

	// returns whether `#END` is reached
	private bool ParseCommand(string command, string argument, string argumentFull) {
		if (command == "#START") {
			InitializeChartDefinitionBody();
		} else if (command == "#END") {
			// handled at end of input
			return true;
		} else if (command == "#BPMCHANGE") {
			double dbBPM = 0;
			ParseArg(command, argument, "bpm_real", arg => ThrowIfNaNForTiming(dbBPM = arg.ParseReal()));
			this.dbNowBPM = dbBPM;

			if (dbBPM > MaxBPM) {
				MaxBPM = dbBPM;
			} else if (dbBPM < MinBPM) {
				MinBPM = dbBPM;
			}

			if (this.COMPAT is ETjaCompat.Jiro1) {
				// TaikoJiro 1 behavior: A BPM change truncates elapsed time to ms. Ref: https://note.com/lime_5137/n/n672c0a41495d
				this.msLastBpmChangeTime = this.dbNowTime = this.msLastBpmChangeTime + Math.Truncate(this.dbNowTime - this.msLastBpmChangeTime);
			}
			bool isAfterLastBpmPoint = this.isAfterLastBpmPoint;
			this.ForEachCurrentBranch(branch => {
				var bpmPoint = this.SetBPMPointAtDefCursor(branch, EBPMPointType.Bpm, isAfterLastBpmPoint: isAfterLastBpmPoint);
				this.listChip.Add(this.NewEventChipAtDefCursor(0x08, bpmPoint?.nInternalNumber ?? -1, branch: branch));
				this.listChip.Add(this.NewEventChipAtDefCursor(0x9C, bpmPoint?.nInternalNumber ?? -1, branch: branch));
			});

			this.isBpmChangeInsertedBeforeDiv = true;
			this.isBpmChangedMeasure = true;
		} else if (command == "#SCROLL") {
			double[] dbComplexNum = new double[2];
			//2016.08.13 kairera0467 複素数スクロールもどきのテスト
			//iが入っていた場合、複素数スクロールとみなす。
			ParseArg(command, argument, "rate_complex", arg => {
				if (arg.Contains('i'))
					this.tParsedComplexNumber(arg, ref dbComplexNum);
				else
					dbComplexNum[0] = arg.ParseReal();
			});

			this.dbNowScroll = new(dbComplexNum[0], dbComplexNum[1]);

			this.SetBPMPointAtDefCursor(EBPMPointType.Scroll);

			//チップ追加して割り込んでみる。
			var chip = this.NewEventChipAtDefCursor(0x9D);
			chip.nSoundPos -= 1;
			chip.dbSCROLL = new(dbComplexNum[0], dbComplexNum[1]);

			// チップを配置。

			this.listChip.Add(chip);
		} else if (command == "#HISPEED") {
			// #HISPEED x, x real or complex: from here the visual beat advances at x × BPM, as #BPMCHANGE x×BPM
			// with #MEASURE x×measure would, without their 0 or infinite BPM; a complex x turns the direction of
			// every note, on top of each note's own #SCROLL
			double[] dbHiSpeed = new double[2];
			ParseArg(command, argument, "rate_complex", arg => {
				if (argument.Contains('i'))
					this.tParsedComplexNumber(arg, ref dbHiSpeed);
				else
					dbHiSpeed[0] = arg.ParseReal();
			});
			this.dbNowHiSpeed = new(dbHiSpeed[0], dbHiSpeed[1]);

			this.SetBPMPointAtDefCursor(EBPMPointType.HiSpeed);
		} else if (command == "#MEASURE") {
			if (this.iDivNowMeasure != 0)
				this.AddWarn($"Mid-measure {command} has parser-dependent behaviors; applied immediately");
			double[] dbLength = new double[2];
			ParseArg(command, argument, "timeSignature_fractionReal", arg => {
				var strArray = arg.Split(new char[] { '/' }, 2);
				dbLength[0] = strArray[0].ParseReal();
				dbLength[1] = strArray[1].ParseReal();
				ThrowIfNaNForTiming(dbLength[0] / dbLength[1]);
			});

			double dbMeasureLengthScale = dbLength[0] / dbLength[1];
			this.fNow_Measure_m = (float)dbLength[1];
			this.fNow_Measure_s = (float)dbLength[0];

			this.SetBPMPointAtDefCursor(EBPMPointType.Measure);

			this.listChip.Add(this.NewEventChipAtDefCursor(0x02, 1, argDb: dbMeasureLengthScale));
		} else if (command == "#DELAY") {
			double nDELAY = 0;
			ParseArg(command, argument, "secDelay_real", arg => ThrowIfNaNForTiming(nDELAY = arg.ParseReal()));
			nDELAY *= 1000;
			if (this.COMPAT is ETjaCompat.Jiro1 or ETjaCompat.Jiro2) {
				nDELAY = Math.Truncate(nDELAY);
			}

			//チップ追加して割り込んでみる。
			var chip = this.NewEventChipAtDefCursor(0xDC);
			// チップを配置。

			if (nDELAY < 0) {
				// place the destination (earlier) BPM point first
				var (timeSrc, beatSrc) = (this.dbNowTime, this.dbNowBMScrollTime);
				this.dbNowTime += nDELAY;
				this.AdvanceBMScrollTime(nDELAY);
				var (timeDest, beatDest) = (this.dbNowTime, this.dbNowBMScrollTime);
				this.SetBPMPointAtDefCursor(EBPMPointType.DelayEnd, isAfterLastBpmPoint: true);

				// temporarily restore timing to place the source (later) BPM point
				(this.dbNowTime, this.dbNowBMScrollTime) = (timeSrc, beatSrc);
				this.SetBPMPointAtDefCursor(EBPMPointType.DelayStart, nDELAY, isAfterLastBpmPoint: true);

				// restore timing to destination
				(this.dbNowTime, this.dbNowBMScrollTime) = (timeDest, beatDest);
				this.isAfterLastBpmPoint = true;

				// offset next stops' time
				this.dbLastTime += nDELAY;
				this.dbLastBMScrollTime += nDELAY * this.dbNowBPM / 15000 * this.dbNowHiSpeed;
			} else if (nDELAY > 0) {
				if (this.COMPAT is ETjaCompat.TJAP3 or ETjaCompat.OOS) {
					this.SetBPMPointAtDefCursor(EBPMPointType.DelayStart, nDELAY);
					this.dbNowTime += nDELAY;
					this.AdvanceBMScrollTime(nDELAY);
					this.SetBPMPointAtDefCursor(EBPMPointType.DelayEnd, isAfterLastBpmPoint: true);
				} else {
					// TaikoJiro 1 behavior: a short stop is fired at the start of the last div
					// TODO: If end at-or-after the 1st next BPM change, move the stop to start at that BPM change
					// If still at-or-after the 2nd next BPM change after moving, move to that BPM change, and so on
					// Notice that the stop can be rearranged after later placed shorter stops.
					var (timeSrc, beatSrc) = (this.dbNowTime, this.dbNowBMScrollTime);
					(this.dbNowTime, this.dbNowBMScrollTime) = (this.dbLastTime, this.dbLastBMScrollTime);
					this.SetBPMPointAtDefCursor(EBPMPointType.DelayStop, nDELAY);
					this.dbNowTime += nDELAY;
					this.SetBPMPointAtDefCursor(EBPMPointType.DelayEnd, isAfterLastBpmPoint: true);

					// restore timing to destination and reapply delay
					(this.dbNowTime, this.dbNowBMScrollTime) = (timeSrc, beatSrc);
					this.dbNowTime += nDELAY;
					this.isAfterLastBpmPoint = true;

					// offset next stops' time
					this.dbLastTime += nDELAY;
				}
			}

			this.listChip.Add(chip);
		} else if (command == "#GOGOSTART") {
			this.bGOGOTIME = true;
			this.listChip.Add(this.NewEventChipAtDefCursor(0x9E, 1));
		} else if (command == "#GOGOEND") {
			this.bGOGOTIME = false;
			this.listChip.Add(this.NewEventChipAtDefCursor(0x9F, 1));
		} else if (command == "#BGAON") {
			var commandData = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			int index = 2;
			ParseArg(command, argument, commandData, 0, "indexBGA_2digits", arg => index = strConvertBGAIndex(arg) + idxListVDBga1to);

			var chip = this.NewEventChipAtDefCursor(0x54, index, index);
			ParseArg(command, argument, commandData, 1, "msSeek_real", arg => chip.VideoStartTimeMs = (int)(arg.ParseRealF() * 1000));
			this.listChip.Add(chip);
		} else if (command == "#BGAOFF") {
			int index = 2;
			ParseArg(command, argument, "indexBGA_2digits", arg => index = strConvertBGAIndex(arg.Trim()) + idxListVDBga1to);
			this.listChip.Add(this.NewEventChipAtDefCursor(0x55, index, index));
		} else if (command == "#CAMVMOVESTART") {
			//starts vertical camera moving: <start x> to <end y>
			this.ParseArgCamStartCommand(command, argument, 0xA0, ref this.currentCamVMoveChip, "#CAMVMOVEEND");
		} else if (command == "#CAMVMOVEEND") {
			//ends vertical camera moving
			this.ParseArgCamEndCommand(command, argument, 0xA1, ref this.currentCamVMoveChip, "#CAMVMOVESTART");
		} else if (command == "#CAMHMOVESTART") {
			//starts horizontal camera moving: <start x> to <end x>
			this.ParseArgCamStartCommand(command, argument, 0xA2, ref this.currentCamHMoveChip, "#CAMHMOVEEND");
		} else if (command == "#CAMHMOVEEND") {
			//ends horizontal camera moving
			this.ParseArgCamEndCommand(command, argument, 0xA3, ref this.currentCamHMoveChip, "#CAMHMOVESTART");
		} else if (command == "#CAMZOOMSTART") {
			//starts zooming in/out the screen: <start value> to <end value>
			this.ParseArgCamStartCommand(command, argument, 0xA4, ref this.currentCamZoomChip, "#CAMZOOMEND");
		} else if (command == "#CAMZOOMEND") {
			//stops zooming
			this.ParseArgCamEndCommand(command, argument, 0xA5, ref this.currentCamZoomChip, "#CAMZOOMSTART");
		} else if (command == "#CAMROTATIONSTART") {
			//starts rotating the screen: <start degrees> to <end degrees>
			this.ParseArgCamStartCommand(command, argument, 0xA6, ref this.currentCamRotateChip, "#CAMROTATIONEND");
		} else if (command == "#CAMROTATIONEND") {
			//stops screen rotation
			this.ParseArgCamEndCommand(command, argument, 0xA7, ref this.currentCamRotateChip, "#CAMROTATIONSTART");
		} else if (command == "#CAMVSCALESTART") {
			//starts rotating the screen: <start degrees> to <end degrees>
			this.ParseArgCamStartCommand(command, argument, 0xA8, ref this.currentCamVScaleChip, "#CAMVSCALEEND");
		} else if (command == "#CAMVSCALEEND") {
			//ends vertical camera scaling
			this.ParseArgCamEndCommand(command, argument, 0xA9, ref this.currentCamVScaleChip, "#CAMVSCALESTART");
		} else if (command == "#CAMHSCALESTART") {
			//starts horizontal camera scale changing: <start scale> to <end scale>
			this.ParseArgCamStartCommand(command, argument, 0xB0, ref this.currentCamHScaleChip, "#CAMHSCALEEND");
		} else if (command == "#CAMHSCALEEND") {
			//ends horizontal camera scaling
			this.ParseArgCamEndCommand(command, argument, 0xB1, ref this.currentCamHScaleChip, "#CAMHSCALESTART");
		} else if (command == "#BORDERCOLOR") {
			//sets border color
			//arguments: <r>,<g>,<b>
			var chip = this.NewEventChipAtDefCursor(0xB2, 1);

			string[] args = argument.Split(',');
			float r = 0, g = 0, b = 0;
			ParseArg(command, argument, args, 0, "red255_real", arg => r = arg.ParseRealF());
			ParseArg(command, argument, args, 1, "green255_real", arg => g = arg.ParseRealF());
			ParseArg(command, argument, args, 2, "blue255_real", arg => b = arg.ParseRealF());
			chip.borderColor = new Color4(r / 255, g / 255, b / 255, 1f);

			// チップを配置。
			this.listChip.Add(chip);
		} else if (command == "#CAMHOFFSET") {
			//sets camera x offset: <offset>
			this.ParseArgCamSetCommand(command, argument, 0xB3, this.currentCamHMoveChip, "#CAMHMOVEEND");
		} else if (command == "#CAMVOFFSET") {
			//sets camera y offset: <offset>
			this.ParseArgCamSetCommand(command, argument, 0xB4, this.currentCamVMoveChip, "#CAMVMOVEEND");
		} else if (command == "#CAMZOOM") {
			//sets camera zoom factor: <zoom factor>
			this.ParseArgCamSetCommand(command, argument, 0xB5, this.currentCamZoomChip, "#CAMZOOMEND");
		} else if (command == "#CAMROTATION") {
			//sets camera rotation: <degrees>
			this.ParseArgCamSetCommand(command, argument, 0xB6, this.currentCamRotateChip, "#CAMROTATIONEND");
		} else if (command == "#CAMHSCALE") {
			//sets camera x scale: <scale>
			this.ParseArgCamSetCommand(command, argument, 0xB7, this.currentCamHScaleChip, "#CAMHSCALEEND");
		} else if (command == "#CAMVSCALE") {
			//sets camera y scale: <scale>
			this.ParseArgCamSetCommand(command, argument, 0xB8, this.currentCamVScaleChip, "#CAMVSCALEEND");
		} else if (command == "#CAMRESET") {
			//resets camera properties
			var chip = this.NewEventChipAtDefCursor(0xB9, 1);
			chip.objEaseType = Easing.PointType.InOut;
			this.listChip.Add(chip);
		} else if (command == "#ENABLEDORON") {
			this.listChip.Add(this.NewEventChipAtDefCursor(0xBA, 1));
		} else if (command == "#DISABLEDORON") {
			this.listChip.Add(this.NewEventChipAtDefCursor(0xBB, 1));
		} else if (command == "#ADDOBJECT") {
			//adds object
			var chip = this.NewEventChipAtDefCursor(0xBC, 1);

			string[] args = argumentFull.Split(',', StringSplitOptions.TrimEntries);

			ParseArg(command, argument, args, 0, "strObjName", arg => ArgumentException.ThrowIfNullOrEmpty(chip.strObjName = arg));
			ParseArg(command, argument, args, 1, "pxX_real", arg => chip.fObjX = arg.ParseRealF());
			ParseArg(command, argument, args, 2, "pxY_real", arg => chip.fObjY = arg.ParseRealF());
			var txPath = this.strFolderPath + args[3];
			Trace.TraceInformation("" + this.bLoadChart);
			if (this.bLoadChart) {
				var obj = new CSongObject(chip.strObjName, chip.fObjX, chip.fObjY, txPath);
				this.listObj.Add(args[0], obj);
			}

			// チップを配置。
			this.listChip.Add(chip);
		} else if (command == "#REMOVEOBJECT") {
			//removes object
			var chip = this.NewEventChipAtDefCursor(0xBD, 1);
			ParseArg(command, argument, "strObjName", arg => ArgumentException.ThrowIfNullOrEmpty(chip.strObjName = arg.Trim()));
			this.listChip.Add(chip);
		} else if (command == "#OBJVMOVESTART") {
			//starts vertical object movement: <start y> to <end y>
			this.ParseArgObjStartCommand(command, argument, 0xBE, "vmove", "#OBJVMOVEEND");
		} else if (command == "#OBJVMOVEEND") {
			//ends vertical camera moving
			this.ParseArgObjEndCommand(command, argument, 0xBF, "vmove", "#OBJVMOVESTART");
		} else if (command == "#OBJHMOVESTART") {
			//starts horizontal object movement: <start x> to <end x>
			this.ParseArgObjStartCommand(command, argument, 0xC0, "hmove", "#OBJHMOVEEND");
		} else if (command == "#OBJHMOVEEND") {
			//ends horizontal camera moving
			this.ParseArgObjEndCommand(command, argument, 0xC1, "hmove", "#OBJHMOVESTART");
		} else if (command == "#OBJVSCALESTART") {
			this.ParseArgObjStartCommand(command, argument, 0xC2, "vscale", "#OBJVSCALEEND");
		} else if (command == "#OBJVSCALEEND") {
			this.ParseArgObjEndCommand(command, argument, 0xC3, "vscale", "#OBJVSCALESTART");
		} else if (command == "#OBJHSCALESTART") {
			this.ParseArgObjStartCommand(command, argument, 0xC4, "hscale", "#OBJHSCALEEND");
		} else if (command == "#OBJHSCALEEND") {
			this.ParseArgObjEndCommand(command, argument, 0xC5, "hscale", "#OBJHSCALESTART");
		} else if (command == "#OBJROTATIONSTART") {
			this.ParseArgObjStartCommand(command, argument, 0xC6, "rotation", "#OBJROTATIONEND");
		} else if (command == "#OBJROTATIONEND") {
			this.ParseArgObjEndCommand(command, argument, 0xC7, "rotation", "#OBJROTATIONSTART");
		} else if (command == "#OBJOPACITYSTART") {
			this.ParseArgObjStartCommand(command, argument, 0xC8, "opacity", "#OBJOPACITYEND");
		} else if (command == "#OBJOPACITYEND") {
			this.ParseArgObjEndCommand(command, argument, 0xC9, "opacity", "#OBJOPACITYSTART");
		} else if (command == "#OBJCOLOR") {
			var chip = this.NewEventChipAtDefCursor(0xCA, 1);

			string[] args = argument.Split(',');
			ParseArg(command, argument, args, 0, "strObjName", arg => ArgumentException.ThrowIfNullOrEmpty(chip.strObjName = arg));
			float r = 0, g = 0, b = 0;
			ParseArg(command, argument, args, 1, "red255_real", arg => r = arg.ParseRealF());
			ParseArg(command, argument, args, 2, "green255_real", arg => g = arg.ParseRealF());
			ParseArg(command, argument, args, 3, "blue255_real", arg => b = arg.ParseRealF());
			chip.borderColor = new Color4(r / 255, g / 255, b / 255, 1f);

			// チップを配置。
			this.listChip.Add(chip);
		} else if (command == "#OBJY") {
			this.ParseArgObjSetCommand(command, argument, 0xCB, "vmove", "#OBJVMOVEEND");
		} else if (command == "#OBJX") {
			this.ParseArgObjSetCommand(command, argument, 0xCC, "hmove", "#OBJHMOVEEND");
		} else if (command == "#OBJVSCALE") {
			this.ParseArgObjSetCommand(command, argument, 0xCD, "vscale", "#OBJVSCALEEND");
		} else if (command == "#OBJHSCALE") {
			this.ParseArgObjSetCommand(command, argument, 0xCE, "hscale", "#OBJHSCALEEND");
		} else if (command == "#OBJROTATION") {
			this.ParseArgObjSetCommand(command, argument, 0xCF, "rotation", "#OBJROTATIONEND");
		} else if (command == "#OBJOPACITY") {
			this.ParseArgObjSetCommand(command, argument, 0xD0, "opacity", "#OBJOPACITYEND");
		} else if (command == "#CHANGETEXTURE") {
			var chip = this.NewEventChipAtDefCursor(0xD1, 1);

			string[] args = argumentFull.Split(',');
			ParseArg(command, argument, args, 0, "pathTextureDefault",
				arg => ArgumentException.ThrowIfNullOrEmpty(chip.strTargetTxName = arg
					.Replace('/', Path.DirectorySeparatorChar)
					.Replace('\\', Path.DirectorySeparatorChar)));
			ParseArg(command, argument, args, 1, "pathTextureOverride", arg => chip.strNewPath = string.IsNullOrEmpty(arg) ? arg : this.strFolderPath + arg);

			if (this.bLoadChart) {
				if (!this.listOriginalTextures.ContainsKey(chip.strTargetTxName)) {
					OpenTaiko.Tx.trackedTextures.TryGetValue(chip.strTargetTxName, out CTexture? oldTx);
					this.listOriginalTextures.Add(chip.strTargetTxName, new CTexture(oldTx!));
				}
				if (!this.listTextures.ContainsKey(chip.strNewPath)) {
					CTexture? tx = OpenTaiko.Tx.TxCSong(chip.strNewPath);
					this.listTextures.Add(chip.strNewPath, tx);
				}
			}

			// チップを配置。
			this.listChip.Add(chip);
		} else if (command == "#RESETTEXTURE") {
			var chip = this.NewEventChipAtDefCursor(0xD2, 1);
			ParseArg(command, argument, "pathTextureDefault",
				arg => ArgumentException.ThrowIfNullOrEmpty(chip.strTargetTxName = arg
					.Replace('/', Path.DirectorySeparatorChar)
					.Replace('\\', Path.DirectorySeparatorChar)));
			this.listChip.Add(chip);
		} else if (command == "#SETCONFIG") {
			var chip = this.NewEventChipAtDefCursor(0xD3, 1);
			ParseArg(command, argument, "keyEqualValue_str", arg => {
				string[] split = arg.Split('=', 2, StringSplitOptions.TrimEntries);
				if (split.Length < 2 || string.IsNullOrEmpty(split[0]))
					throw new FormatException($"The input string '{arg}' was not in a correct format. Expected 'key=value'");
				chip.strConfigValue = arg;
			});
			this.listChip.Add(chip);
		} else if (command == "#OBJANIMSTART") {
			var chip = this.NewEventChipAtDefCursor(0xD4, 1);

			string[] args = argument.Split(',', StringSplitOptions.TrimEntries);
			ParseArg(command, argument, args, 0, "strObjName", arg => ArgumentException.ThrowIfNullOrEmpty(chip.strObjName = arg));
			ParseArg(command, argument, args, 1, "msFrameDuration_real", arg => chip.dbAnimInterval = arg.ParseReal());

			// チップを配置。
			this.listChip.Add(chip);
		} else if (command == "#OBJANIMSTARTLOOP") {
			var chip = this.NewEventChipAtDefCursor(0xD5, 1);

			string[] args = argument.Split(',', StringSplitOptions.TrimEntries);
			ParseArg(command, argument, args, 0, "strObjName", arg => ArgumentException.ThrowIfNullOrEmpty(chip.strObjName = arg));
			ParseArg(command, argument, args, 1, "msFrameDuration_real", arg => chip.dbAnimInterval = arg.ParseReal());

			// チップを配置。
			this.listChip.Add(chip);
		} else if (command == "#OBJANIMEND") {
			var chip = this.NewEventChipAtDefCursor(0xD6, 1);
			ParseArg(command, argument, "strObjName", arg => ArgumentException.ThrowIfNullOrEmpty(chip.strObjName = arg.Trim()));
			this.listChip.Add(chip);
		} else if (command == "#OBJFRAME") {
			var chip = this.NewEventChipAtDefCursor(0xD7, 1);

			string[] args = argument.Split(',', StringSplitOptions.TrimEntries);
			ParseArg(command, argument, args, 0, "strObjName", arg => ArgumentException.ThrowIfNullOrEmpty(chip.strObjName = arg));
			ParseArg(command, argument, args, 1, "idxFrame_int", arg => chip.intFrame = int.Parse(arg));

			// チップを配置。
			this.listChip.Add(chip);
		} else if (command == "#GAMETYPE") {
			ParseArg(command, argument, "enumGameType_str", arg => this.nowGameType = strConvertGameType(arg));
			this.listChip.Add(this.NewEventChipAtDefCursor(0xD8, 1));
		} else if (command == "#SPLITLANE") {
			this.listChip.Add(this.NewEventChipAtDefCursor(0xD9, 1));
		} else if (command == "#MERGELANE") {
			this.listChip.Add(this.NewEventChipAtDefCursor(0xE3, 1));
		} else if (command == "#BARLINE") {
			var chip = this.NewScrolledChipAtDefCursor(0xE4, 0, 1, this.nCurrentCourse);
			chip.bHideBarLine = false;
			this.listChip.Add(chip);
			this.listBarLineChip.Add(chip);
		} else if (command == "#SECTION") {
			this.listChip.Add(this.NewEventChipAtDefCursor(0xDD, 1)); //分岐:条件リセット
		} else if (command == "#BRANCHSTART") {
			if (this.iDivNowMeasure != 0)
				this.AddWarn($"Mid-measure {command} has parser-dependent behaviors; judged at head of current measure and colored the bar line for the next measure");

			//分岐:分岐スタート
			#region [ 譜面分岐のパース方法を作り直し ]
			this.PlayerSideMetadata.bHasBranch = true;
			this.GotoBranchEnd();

			//名前と条件Aの間に,が無いと正常に動作しなくなる.2020.04.23.akasoko26
			// insert comma (,) between condition type and value if not exists
			argument = Regex.Replace(argument, @"(?<=^\s*[a-zA-Z]+)\s*(?=\d)", ",");

			// empty or unrecognized argument format: none
			var (eType, eBig) = (Exam.Type.None, EBranchCondBig.Both);
			var eRange = CTExprRange.MoreOrEqual;

			double[] nNum = new double[2];
			string? pendingLcKey = null, pendingLt1Key = null, pendingLt2Key = null;
			if (!string.IsNullOrWhiteSpace(argument)) {
				var arguments = argument.Split(',', StringSplitOptions.TrimEntries);
				try {
					string strCond = "";
					string strCondArg = "";
					ParseArg(command, argument, arguments, 0, "enumCondition_str", arg => {
						var parts = arg.Split(':', 2, StringSplitOptions.TrimEntries);
						strCond = parts[0];
						if (parts.Length > 1)
							strCondArg = parts[1];
					});

					if (strCond.Equals("lc", StringComparison.OrdinalIgnoreCase)) {
						// Local counter branch: #BRANCHSTART lc:key,v1,v2[,op]
						ParseArg(command, argument, arguments, 0, "keyLocalCounter_str", arg => {
							if (string.IsNullOrEmpty(strCondArg))
								throw new FormatException($"The input string '{arg}' was not in a correct format. Expected 'lc:key'");
							pendingLcKey = strCondArg;
						});
						ParseArg(command, argument, arguments, 1, "valueExpert_real", arg => nNum[0] = arg.ParseReal());
						ParseArg(command, argument, arguments, 2, "valueMaster_real", arg => nNum[1] = arg.ParseReal());
						(eType, eBig) = (Exam.Type.LocalCounter, EBranchCondBig.Both);
						eRange = CTExprRange.MoreOrEqual;
						if (arguments.Length > 3) {
							ParseArg(command, argument, arguments, 3, "enumRequireRange_str", arg => eRange = arg switch {
								"<" or "l" => CTExprRange.Less,
								">" => CTExprRange.More,
								"==" or "eq" => CTExprRange.Equal,
								"!=" or "ne" => CTExprRange.NotEqual,
								"<=" or "le" => CTExprRange.LessOrEqual,
								">=" or "m" or "me" => CTExprRange.MoreOrEqual,
								_ => throw new ArgumentOutOfRangeException("strRange", arg, "Specified an out-of-recognized value (l/<, le/<=, eq/==, m/me/>=, >, ne/!=)"),
							});
						}
					} else if (strCond.Equals("lt", StringComparison.OrdinalIgnoreCase)) {
						// Local trigger branch: #BRANCHSTART lt,expertTrigger,masterTrigger
						ParseArg(command, argument, arguments, 1, "keyLocalTriggerExpertMet_str", arg => ArgumentException.ThrowIfNullOrEmpty(pendingLt1Key = arg));
						ParseArg(command, argument, arguments, 2, "keyLocalTriggerMasterMet_str", arg => ArgumentException.ThrowIfNullOrEmpty(pendingLt2Key = arg));
						(eType, eBig) = (Exam.Type.LocalTrigger, EBranchCondBig.Both);
					} else {
						ParseArg(command, argument, arguments, 1, "valueExpert_real", arg => nNum[0] = arg.ParseReal());
						ParseArg(command, argument, arguments, 2, "valueMaster_real", arg => nNum[1] = arg.ParseReal());

						// only check first character for case
						ParseArg(command, argument, arguments, 0, "enumCondition_str", arg => {
							var bigOnlyIfUpper = char.IsUpper(arg.FirstOrDefault()) ? EBranchCondBig.BigOnly : EBranchCondBig.Both;
							(eType, eBig) = arg.ToLower() switch {
								"p" => (Exam.Type.Accuracy, bigOnlyIfUpper), // lower p: traditional condition
								"pp" => (Exam.Type.PercentPerfect, bigOnlyIfUpper),
								"jb" => (Exam.Type.JudgeBad, bigOnlyIfUpper),
								"r" => (Exam.Type.Roll, bigOnlyIfUpper), // lower r: traditional condition
								"rb" => (Exam.Type.BalloonHits, bigOnlyIfUpper),
								"s" => (Exam.Type.Score, EBranchCondBig.Both), // traditional condition (case-insensive)
																			   // TJAP2fPC extensions, Akasoko modification
								"d" => (Exam.Type.JudgePerfect, EBranchCondBig.BigOnly),
								// uniqsub extensions, renamed to dan-i type
								"jp" => (Exam.Type.JudgePerfect, bigOnlyIfUpper),
								"jg" => (Exam.Type.JudgeGood, bigOnlyIfUpper),
								// unrecognized condition
								_ => throw new ArgumentOutOfRangeException("strCond", arg, "Out of recognized values (p, pp, jp, jg, jb, r, rb, s, d; or upper-case variants)"),
							};
						});

						eRange = CTExprRange.MoreOrEqual;
						if (arguments.Length > 3) {
							ParseArg(command, argument, arguments, 3, "enumRange_str", arg => eRange = arg switch {
								"l" => CTExprRange.Less,
								"m" => CTExprRange.MoreOrEqual,
								_ => throw new ArgumentOutOfRangeException("strRange", arg, "Specified an out-of-recognized value (l, m)"),
							});
						}
					}
				} catch (Exception ex) {
					eType = Exam.Type.None;
					pendingLcKey = pendingLt1Key = pendingLt2Key = null;
					this.AddCommandError(command, argument, $"Treated as \"keep current branch\" condition", ex);
				}
			}

			#region [ 一小節前の分岐開始Chip ]
			bool isGenericRollCond = eType is Exam.Type.Roll or Exam.Type.BalloonHits;
			var JudgeChipTime = this.GetBranchJudgeChipTime(isGenericRollCond);

			var chip = new CChip();
			chip.idxDefine = this.listChip.Count;
			chip.nChannelNo = 0xDE;
			chip.dbSoundTimems = JudgeChipTime.msTime;
			chip.nSoundPos = JudgeChipTime.th384MeasurePos;
			chip.fNow_Measure_m = JudgeChipTime.chip?.fNow_Measure_m ?? 4;
			chip.fNow_Measure_s = JudgeChipTime.chip?.fNow_Measure_s ?? 4;
			chip.dbSCROLL = JudgeChipTime.chip?.dbSCROLL ?? 1;
			chip.dbBPM = JudgeChipTime.chip?.dbBPM ?? this.listBPM[0].dbBPMValue;
			chip.idxBranchSection = this.listBRANCH.Count + 1; // will be inserted

			chip.nBranchTimems = this.dbNowTime;
			chip.eBranchCondition = (eType, eBig);
			chip.eBranchConditionRange = eRange;
			chip.nBranchCondition1_Professional = nNum[0];// listに追加していたが仕様を変更。
			chip.nBranchCondition2_Master = nNum[1];// ""
			chip.hasLevelHold = new bool[3];
			chip.BranchLcKey = pendingLcKey;
			chip.BranchLt1Key = pendingLt1Key;
			chip.BranchLt2Key = pendingLt2Key;
			this.listChip.Add(chip);
			this.listBRANCH.Add(chip);
			cBranchStart.chipBranchStart = chip;
			#endregion

			for (int i = 0; i < 3; i++)
				IsBranchBarDraw[i] = true;//3コース分の黄色小説線表示㋫ラブ

			IsEndedBranching = (this.COMPAT is not ETjaCompat.Jiro1); // Treat the part before #N/E/M as common section
			#endregion

			// handle here for the correct dan-i song index
			if (this.nReferenceDifficulty == (int)Difficulty.Dan) {
				this.bHasBranchDan[List_DanSongs.Count - 1] = true;
			}
		} else if (command == "#N") {
			this.SwitchBranch(command, ECourse.eNormal);
		} else if (command == "#E") {
			this.SwitchBranch(command, ECourse.eExpert);
		} else if (command == "#M") {
			this.SwitchBranch(command, ECourse.eMaster);
		} else if (command == "#LEVELHOLD") {
			var chip = this.NewEventChipAtDefCursor(0xE1, 1);
			chip.nSoundPos -= 1;
			this.listChip.Add(chip);
			if (!this.IsEndedBranching && this.cBranchStart.chipBranchStart != null) {
				// lock up branch at branch switching
				this.cBranchStart.chipBranchStart.hasLevelHold[(int)this.nCurrentCourse] = true;
				chip.hasLevelHold = [false];
			} else {
				// lock up branch at chip
				chip.hasLevelHold = [true];
			}
		} else if (command == "#BRANCHEND") {
			this.GotoBranchEnd();

			//End用チャンネルをEmptyから引っ張ってきた。
			var GoBranch = this.NewEventChipAtDefCursor(0x52, 1);
			GoBranch.nSoundPos -= 1;
			this.listChip.Add(GoBranch);
		} else if (command == "#BARLINEOFF") {
			var chip = this.NewEventChipAtDefCursor(0xE0, 1);
			chip.nSoundPos -= 1;
			chip.dbSoundTimems += 1;
			chip.nBranch = this.nCurrentCourse;
			this.bBARLINECUE[0] = 1;

			this.listChip.Add(chip);
		} else if (command == "#BARLINEON") {
			var chip = this.NewEventChipAtDefCursor(0xE0, 2);
			chip.nSoundPos -= 1;
			chip.dbSoundTimems += 1;
			chip.nBranch = this.nCurrentCourse;
			this.bBARLINECUE[0] = 0;

			this.listChip.Add(chip);
		} else if (command == "#LYRIC" && !usingLyricsFile.ElementAtOrDefault(Math.Max(0, List_DanSongs.Count - 1)) && OpenTaiko.ConfigIni.nPlayerCount < 4) // Ignore #LYRIC if a lyric file for the song is already loaded
		{
			if (this.bLoadChart && this.pfLyricsFont != null)//起動時に重たくなってしまう問題の修正用
				this.listLyric.Add(this.pfLyricsFont.DrawText(argumentFull, OpenTaiko.Skin.Game_Lyric_ForeColor, OpenTaiko.Skin.Game_Lyric_BackColor, null, 30));

			var chip = this.NewEventChipAtDefCursor(0xF1, this.listLyric.Count - 1);
			this.listChip.Add(chip);
			this.bLyrics = true;
		} else if (command == "#DIRECTION") {
			double dbSCROLL = 0;
			ParseArg(command, argument, "enumScrollDirection_real", arg => dbSCROLL = arg.ParseReal());
			this.nScrollDirection = (int)dbSCROLL;

			//チップ追加して割り込んでみる。
			var chip = this.NewEventChipAtDefCursor(0xF2, 0);
			chip.nSoundPos -= 1;
			chip.nScrollDirection = (int)dbSCROLL;

			// チップを配置。

			this.listChip.Add(chip);
		} else if (command == "#SUDDEN") {
			var strArray = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			double dbAppearTime = 0;
			ParseArg(command, argument, strArray, 0, "msShowOffset_real", arg => dbAppearTime = arg.ParseReal());
			double dbMoveWaitTime = 0;
			ParseArg(command, argument, strArray, 1, "msMoveOffset_real", arg => dbMoveWaitTime = arg.ParseReal());
			this.msSuddenShowOffset = 1000 * dbAppearTime;
			this.msSuddenMoveOffset = 1000 * dbMoveWaitTime;

			//チップ追加して割り込んでみる。
			var chip = this.NewEventChipAtDefCursor(0xF3, 0);
			chip.nSoundPos -= 1;
			this.SetChipSudden(chip);

			// チップを配置。

			this.listChip.Add(chip);
		} else if (command == "#JPOSSCROLL") {
			var strArray = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			double msMoveDt = 0;
			ParseArg(command, argument, strArray, 0, "secDuration_real", arg => msMoveDt = double.Max(0, 1000 * arg.ParseReal()));
			double pxMoveDx = 0;
			double pxMoveDy = 0;
			ParseArg(command, argument, strArray, 1, "pxDistance_complex", arg => {
				if (arg.Contains('i')) {
					double[] dbComplexNum = new double[2];
					this.tParsedComplexNumber(arg, ref dbComplexNum);
					pxMoveDx = dbComplexNum[0];
					pxMoveDy = dbComplexNum[1];
				} else
					pxMoveDx = arg.ParseReal();
			});


			int nMoveDirection = 0;
			if (strArray.Length >= 3)
				ParseArg(command, argument, strArray, 2, "boolReverse_int", arg => nMoveDirection = int.Parse(arg));
			if (nMoveDirection == 0) { // same move direction as notes in `#SCROLL x+yi`
				pxMoveDx = -pxMoveDx;
				pxMoveDy = -pxMoveDy;
			}

			//チップ追加して割り込んでみる。
			var chip = this.NewEventChipAtDefCursor(0xE2, this.listJPOSSCROLL.Count);
			chip.nSoundPos -= 1;

			// チップを配置。
			this.listJPOSSCROLL.Add(new CJPOSSCROLL() {
				nInternalNumber = this.listJPOSSCROLL.Count,
				nNotationTopNumber = 0,
				msMoveDt = msMoveDt,
				pxMoveDx = pxMoveDx,
				pxMoveDy = pxMoveDy,
				chip = chip,
			});
			this.listChip.Add(chip);
		} else if (command == "#SENOTECHANGE") {
			ParseArg(command, argument, "enumSENote_int", arg => FixSENote = int.Parse(arg));
			IsEnabledFixSENote = true;
		} else if (command == "#PARTNERNOTE") {
			IsEnabledPartnerNote = true;
		} else if (command == "#COMMANDIF") {
			PendingCommandIfTrigger = argument.Trim();
		} else if (command == "#NOTEIF") {
			// #NOTEIF <local trigger>,<glows>
			var parts = argument.Split(',', 2, StringSplitOptions.TrimEntries);
			ParseArg(command, argument, parts, 0, "keyLocalTrigger_str", arg => PendingNoteIfTrigger = arg);
			IsEnabledNoteIf = true;
			PendingNoteIfGlow = false;
			if (parts.Length > 1)
				this.TryArg(() => ParseArg(command, argument, parts, 1, "boolGrow", arg => PendingNoteIfGlow = bool.Parse(arg), "Defaulted it to false"));
		} else if (command == "#GIANTNOTE") {
			var parts = argument.Split(',', 3, StringSplitOptions.TrimEntries);
			IsEnabledGiantNote = true;
			PendingGiantNoteOkTrigger = parts.Length > 0 && !string.IsNullOrEmpty(parts[0]) ? parts[0] : null;
			PendingGiantNoteGoodTrigger = parts.Length > 1 && !string.IsNullOrEmpty(parts[1]) ? parts[1] : null;
			PendingGiantNoteLink = false;
			if (parts.Length > 2)
				this.TryArg(() => ParseArg(command, argument, parts, 2, "boolGoodTriggerOk", arg => PendingGiantNoteLink = bool.Parse(arg), "Defaulted it to false"));
		} else if (command == "#STOREC") {
			var parts = argument.Split(',', 2, StringSplitOptions.TrimEntries);
			var chip = this.NewEventChipAtDefCursor(0xEA);
			ParseArg(command, argument, parts, 0, "keyLocalCounterWritten_str", arg => ArgumentException.ThrowIfNullOrEmpty(chip.StoreCKey = arg));
			ParseArg(command, argument, parts, 1, "storeExpression_str", arg => chip.StoreCExpression = arg);
			chip.CommandIfTrigger = PendingCommandIfTrigger;
			PendingCommandIfTrigger = null;
			this.listChip.Add(chip);
		} else if (command == "#STORET") {
			var parts = argument.Split(',', 2, StringSplitOptions.TrimEntries);
			var chip = this.NewEventChipAtDefCursor(0xEB);
			ParseArg(command, argument, parts, 0, "keyLocalTriggerWritten_str", arg => ArgumentException.ThrowIfNullOrEmpty(chip.StoreTKey = arg));
			ParseArg(command, argument, parts, 1, "storeExpression_str", arg => chip.StoreTExpression = arg);
			chip.CommandIfTrigger = PendingCommandIfTrigger;
			PendingCommandIfTrigger = null;
			this.listChip.Add(chip);
		} else if (command == "#ELEVATEC") {
			var chip = this.NewEventChipAtDefCursor(0xEC);
			ParseArg(command, argument, "keyLocalCounterToGlobal_str", arg => ArgumentException.ThrowIfNullOrEmpty(chip.ElevateCKey = arg.Trim()));
			chip.CommandIfTrigger = PendingCommandIfTrigger;
			PendingCommandIfTrigger = null;
			this.listChip.Add(chip);
		} else if (command == "#ELEVATET") {
			var chip = this.NewEventChipAtDefCursor(0xED);
			ParseArg(command, argument, "keyLocalTriggerToGlobal_str", arg => ArgumentException.ThrowIfNullOrEmpty(chip.ElevateTKey = arg.Trim()));
			chip.CommandIfTrigger = PendingCommandIfTrigger;
			PendingCommandIfTrigger = null;
			this.listChip.Add(chip);
		} else if (command == "#SONGJUMP") {
			var parts = argument.Split(',', 2, StringSplitOptions.TrimEntries);
			var chip = this.NewEventChipAtDefCursor(0xEE);
			ParseArg(command, argument, parts, 0, "uniqueIdSongTarget_str", arg => ArgumentException.ThrowIfNullOrEmpty(chip.SongJumpUniqueId = arg));
			chip.SongJumpDifficulty = 3;
			if (parts.Length > 1) {
				this.TryArg(() => ParseArg(command, argument, parts, 1, "enumDifficultyType", arg => chip.SongJumpDifficulty = strConvertCourse(arg),
					$"Defaulted it to {chip.SongJumpDifficulty}"));
			}
			chip.CommandIfTrigger = PendingCommandIfTrigger;
			PendingCommandIfTrigger = null;
			this.listChip.Add(chip);
		} else if (command == "#NEXTSONG") {
			if ((Difficulty)this.nReferenceDifficulty != Difficulty.Dan)
				this.AddWarn($"{command} is for {Difficulty.Dan} difficulty, but the chart is declared as {(Difficulty)this.nReferenceDifficulty} difficulty");
			// prevent branch section across songs
			this.GotoBranchEnd(forced: true);

			var chip = this.NewEventChipAtDefCursor(0x9B, List_DanSongs.Count);
			this.listChip.Add(chip);

			for (int ib = 0; ib < 3; ++ib) {
				this.listChip_Branch[ib].Add(chip); // for per-song gen-4 Shin-uchi score calculation
			}

			// 6.2秒ディレイ
			this.dbNowTime += msDanNextSongDelay;
			this.AdvanceBMScrollTime(msDanNextSongDelay);
			this.isAfterLastBpmPoint = true;

			AddPreBakedMusicPreTimeMs(); // 段位の幕が開いてからの遅延。

			// find last note in each branch
			Array.Resize(ref this.pDan_LastChip, List_DanSongs.Count + 1);
			if (List_DanSongs.Count > 0) {
				this.pDan_LastChip[List_DanSongs.Count - 1] = this.FindLastHittableOrChip(chip);
			}

			var strArray = SplitComma(argumentFull); // \,をエスケープ処理するメソッドだぞっ
			var dansongs = new DanSongs();

			// basic fields
			dansongs.Title = (strArray.Length > 0) ? strArray[0] : "";
			dansongs.SubTitle = (strArray.Length > 1) ? strArray[1] : "";
			dansongs.Genre = (strArray.Length > 2) ? strArray[2] : "";
			dansongs.FileName = (strArray.Length > 3) ? strArray[3] : "";

			// required by TJAP3
			dansongs.ScoreInit = -1;
			if (strArray.Length > 4 && !string.IsNullOrWhiteSpace(strArray[4]))
				this.TryArg(() => ParseArg(command, argumentFull, strArray, 4, "scoreInit_int", arg => dansongs.ScoreInit = int.Parse(arg), $"Defaulted it to {dansongs.ScoreInit}"));
			dansongs.ScoreDiff = -1;
			if (strArray.Length > 5 && !string.IsNullOrWhiteSpace(strArray[5]))
				this.TryArg(() => ParseArg(command, argumentFull, strArray, 5, "scoreDiff_int", arg => dansongs.ScoreDiff = int.Parse(arg), $"Defaulted it to {dansongs.ScoreDiff}"));

			// optional in TJAP3-Dev-ReW and OpTk; the level may have decimals, like a chart's LEVEL
			dansongs.LevelDecimal = dansongs.Level = 10;
			if (strArray.Length > 6 && !string.IsNullOrWhiteSpace(strArray[6])) {
				this.TryArg(() => ParseArg(command, argumentFull, strArray, 6, "level_real", arg => {
					double level = arg.ParseReal();
					dansongs.Level = Math.Max(0, (int)level);
					dansongs.LevelDecimal = Math.Max(0, level);
				}, $"Defaulted it to {dansongs.LevelDecimal}"));
			}
			dansongs.Difficulty = 3;
			if (strArray.Length > 7 && !string.IsNullOrWhiteSpace(strArray[7]))
				this.TryArg(() => ParseArg(command, argumentFull, strArray, 7, "enumDifficultyType", arg => dansongs.Difficulty = strConvertCourse(arg), $"Defaulted it to {(Difficulty)dansongs.Difficulty} ({dansongs.Difficulty})"));
			dansongs.bTitleShow = false;
			if (strArray.Length > 8 && !string.IsNullOrWhiteSpace(strArray[8]))
				this.TryArg(() => ParseArg(command, argumentFull, strArray, 8, "boolHideTitle", arg => dansongs.bTitleShow = bool.Parse(arg), $"Defaulted it to {dansongs.bTitleShow}"));

			// silence `WAVE:` playback if `WAVE:` is not for the initial part of the chart
			bool chartInitial = this.List_DanSongs.Count == 0 && this.nCurrentMeasureCount == 1 && this.iDivNowMeasure == 0;
			if (chartInitial && this.listWAV.TryGetValue(idxListWAVWave1to, out var wavWave))
				wavWave.strFileName = "";

			var chipBgm = this.NewEventChipAtDefCursor(0x01, this.nInternalNumberWAV1to, 0x01);

			dansongs.Wave = new CWAV {
				nInternalNumber = this.nInternalNumberWAV1to,
				nNotationTopNumber = this.nInternalNumberWAV1to,
				nChipSize = this.nInfiniteSIZE![this.nInternalNumberWAV1to],
				nPosition = this.nInfinitePAN![this.nInternalNumberWAV1to],
				SongVol = this.SongVol,
				SongLoudnessMetadata = this.SongLoudnessMetadata,
				strFileName = CDTXCompanionFileFinder.FindFileName(this.strFolderPath, strFileName, dansongs.FileName),
				strCommentText = "TJA BGM",
				PlayChip = chipBgm,
			};
			dansongs.Wave.SongLoudnessMetadata = LoudnessMetadataScanner.LoadForAudioPath(dansongs.Wave.strFileName);
			List_DanSongs.Add(dansongs);

			this.listWAV.Add(this.nInternalNumberWAV1to, dansongs.Wave);
			this.nInternalNumberWAV1to++;


			Array.Resize(ref bHasBranchDan, List_DanSongs.Count);
			Array.Resize(ref nDan_NotesCount, List_DanSongs.Count);
			Array.Resize(ref nDan_AdLibCount, List_DanSongs.Count);
			Array.Resize(ref nDan_MineCount, List_DanSongs.Count);
			Array.Resize(ref nDan_BalloonHitCount, List_DanSongs.Count);
			Array.Resize(ref nDan_BarRollCount, List_DanSongs.Count);
			bHasBranchDan[List_DanSongs.Count - 1] = false;

			// チップを配置。
			this.listChip.Add(chipBgm);
		} else if (command == "#NMSCROLL") {
			eScrollMode = EScrollMode.Normal;
			this.SetBPMPointAtDefCursor(EBPMPointType.ScrollMode);

			var chip = this.NewEventChipAtDefCursor(0x09);
			chip.nSoundPos -= 1;
			this.listChip.Add(chip);
		} else if (command == "#BMSCROLL") {
			eScrollMode = EScrollMode.BMScroll;
			this.SetBPMPointAtDefCursor(EBPMPointType.ScrollMode);

			var chip = this.NewEventChipAtDefCursor(0x0A);
			chip.nSoundPos -= 1;
			this.listChip.Add(chip);
		} else if (command == "#HBSCROLL") {
			eScrollMode = EScrollMode.HBScroll;
			this.SetBPMPointAtDefCursor(EBPMPointType.ScrollMode);

			var chip = this.NewEventChipAtDefCursor(0x0B);
			chip.nSoundPos -= 1;
			this.listChip.Add(chip);
		}
		return false;
	}

	private static int strConvertBGAIndex(string strIndex) {
		try {
			return (10 * int.Parse(strIndex[0].ToString())) + int.Parse(strIndex[1].ToString());
		} catch (IndexOutOfRangeException) {
			throw new ArgumentOutOfRangeException(nameof(strIndex), strIndex, $"The input string '{strIndex}' was not in a correct format. Expected 2 digits");
		}
	}

	private CChip FindLastHittableOrChip(CChip chip) {
		CChip[] lastChips = [chip, chip, chip];
		bool[] lastIsHittables = [false, false, false];
		for (int i = this.listChip.Count; i-- > 0;) {
			CChip chipI = this.listChip[i].start;
			if (chipI.dbSoundTimems > chip.dbSoundTimems)
				continue;
			chipI.ForEachTargetBranch(branch => {
				int ibReal = (int)branch;
				if (!lastIsHittables[ibReal]) {
					lastChips[ibReal] = chipI.end;
					lastIsHittables[ibReal] = NotesManager.IsHittableNote(chipI);
				}
			});
			if (lastIsHittables.All(b => b))
				break; // all are hittable or has reached the last `#NEXTSONG`
		}
		CChip lastChip = lastChips.MaxBy(chip => chip.dbSoundTimems)!;
		return (lastChip.dbSoundTimems > chip.dbSoundTimems) ? chip : lastChip;
	}

	private void SetBPMPointAtDefCursor(EBPMPointType pointType, double msDelayDuration = 0, bool? isAfterLastBpmPoint = null) {
		isAfterLastBpmPoint ??= this.isAfterLastBpmPoint;
		this.ForEachCurrentBranch(branch => this.SetBPMPointAtDefCursor(branch, pointType, msDelayDuration, isAfterLastBpmPoint: isAfterLastBpmPoint));
	}

	// If called directly, isAfterLastBpmPoint is required except for InitBpm
	private CBPM? SetBPMPointAtDefCursor(ECourse branch, EBPMPointType pointType, double msDelayDuration = 0, bool? isAfterLastBpmPoint = null) {
		if (this.nCurrentMeasureCount <= 0) // ignore pre-#START BPM points as they will be "merged" into InitBpm
			return null;

		isAfterLastBpmPoint ??= this.isAfterLastBpmPoint;
		// deduplicate BPM points
		CBPM? bpmPoint = null;
		if (!isAfterLastBpmPoint.Value && pointType != EBPMPointType.InitBpm) {
			var lastBPMPoint = this.lastBpmChanges[(int)branch];
			if (lastBPMPoint != null && lastBPMPoint.point_type != EBPMPointType.InitBpm // keep initial timing unchanged
				&& !(pointType.HasFlag(EBPMPointType.BpmAtDiv) && lastBPMPoint.point_type.HasFlag(EBPMPointType.BpmAtDiv)) // keep separated so that forced NMScrolls work
				&& !(pointType.HasFlag(EBPMPointType.DelayStop) || lastBPMPoint.point_type.HasFlag(EBPMPointType.DelayStop)) // keep stops isolated
				&& msDelayDuration == 0 // keep delay info
				) {
				// update last BPM point in-place, to keep CChip.bpmPoint valid
				bpmPoint = lastBPMPoint;
				// discard doubly-rounded timing (Jiro1) / update to rounded timing (Jiro1)
				var (alignToLast, alignToNow) = (BitOperations.Log2((uint)pointType) == BitOperations.Log2((uint)EBPMPointType.Bpm)) ?
					 (BitOperations.Log2((uint)lastBPMPoint.point_type) != BitOperations.Log2((uint)EBPMPointType.BpmMeasEnd), false)
					 : (false, BitOperations.Log2((uint)lastBPMPoint.point_type) < BitOperations.Log2((uint)EBPMPointType.BpmMeasEnd));
				if (alignToLast) {
					this.dbNowTime = lastBPMPoint.bpm_change_time;
					this.dbNowBMScrollTime = lastBPMPoint.bpm_change_bmscroll_time;
				} else if (alignToNow) {
					lastBPMPoint.bpm_change_time = this.dbNowTime;
					lastBPMPoint.bpm_change_bmscroll_time = this.dbNowBMScrollTime;
				}
				pointType |= lastBPMPoint.point_type;
			}
		}
		bool update = (bpmPoint != null);
		if (bpmPoint != null) {
			bpmPoint.point_type = pointType;
			bpmPoint.dbBPMValue = this.dbNowBPM;
		} else {
			bpmPoint = new() {
				point_type = pointType,
				bpm_change_course = branch,
				nInternalNumber = this.listBPM.Count,
				nNotationTopNumber = this.listChip.Count,
				bpm_change_time = this.dbNowTime,
				bpm_change_bmscroll_time = this.dbNowBMScrollTime,
				dbBPMValue = this.dbNowBPM,
				ms_delay_duration = msDelayDuration,
			};
		}

		bpmPoint.time_signness = this.GetTimeSignnessAtDefCursor();
		bpmPoint.hispeed = this.dbNowHiSpeed;
		bpmPoint.bpm_change_scroll = this.dbNowScroll;
		bpmPoint.scroll_mode = this.eScrollMode;

		if (!update) {
			this.listBPM.Add(bpmPoint);
			this.lastBpmChanges[(int)branch] = bpmPoint;
		}
		this.isAfterLastBpmPoint = false;
		return bpmPoint;
	}

	private void ParseArgCamSetCommand(string command, string argument, int channelNo, CChip? camChip, string commandEnd) {
		if (camChip == null) {
			var chip = this.NewEventChipAtDefCursor(channelNo, 1);
			ParseArg(command, argument, "valueEnd_real", arg => chip.fObjStart = chip.fObjEnd = arg.ParseRealF());
			chip.objEaseType = Easing.PointType.InOut;
			// チップを配置。
			this.listChip.Add(chip);
		} else {
			this.AddCommandError(command, argument, $"Missing {commandEnd}");
		}
	}

	private void ParseArgCamStartCommand(string command, string argument, int channelNo, ref CChip? camChip,
		string commandEnd
	) {
		if (camChip == null) {
			//starts camera attribute changing
			//arguments: <start value>,<end value>,<easing type>,<calc type>
			var chip = this.NewEventChipAtDefCursor(channelNo, 0);

			string[] args = argument.Split(',', StringSplitOptions.TrimEntries);
			ParseArg(command, argument, args, 0, "valueStart_real", arg => chip.fObjStart = arg.ParseRealF());
			ParseArg(command, argument, args, 1, "valueEnd_real", arg => chip.fObjEnd = arg.ParseRealF());
			ParseArg(command, argument, args, 2, "enumEasePointType_str", arg => chip.objEaseType = TjaArgToEasingPointType(arg));
			ParseArg(command, argument, args, 3, "enumEaseCalcType_str", arg => chip.objCalcType = TjaArgToEasingCalcType(arg));

			camChip = chip;

			// チップを配置。
			this.listChip.Add(chip);
		} else {
			this.AddCommandError(command, argument, $"Missing {commandEnd}");
		}
	}

	private void ParseArgCamEndCommand(string command, string argument, int channelNo, ref CChip? camChip, string commandStart) {
		if (camChip != null) {
			//ends camera attribute changing
			var chip = this.NewEventChipAtDefCursor(channelNo, 1);

			var index = this.listChip.IndexOf(camChip);
			var msDiff = chip.dbSoundTimems - camChip.dbSoundTimems;

			camChip.fObjTimeMs = msDiff;
			this.listChip[index] = camChip;

			camChip = null;

			// チップを配置。
			this.listChip.Add(chip);
		} else {
			this.AddCommandError(command, argument, $"Missing {commandStart}");
		}
	}

	private void ParseArgObjSetCommand(string command, string argument, int channelNo, string animationKey, string commandEnd) {
		string[] args = argument.Split(',', StringSplitOptions.TrimEntries);
		string name = "";
		ParseArg(command, argument, args, 0, "strObjName", arg => ArgumentException.ThrowIfNullOrEmpty(name = arg));

		if (!currentObjAnimations.ContainsKey($"{animationKey}_{name}")) {
			var chip = this.NewEventChipAtDefCursor(channelNo, 0);
			chip.strObjName = args[0];
			ParseArg(command, argument, args, 1, $"{animationKey}End_real", arg => chip.fObjStart = chip.fObjEnd = arg.ParseRealF());
			chip.objEaseType = Easing.PointType.InOut;

			// チップを配置。
			this.listChip.Add(chip);
		} else {
			this.AddCommandError(command, argument, $"Missing {commandEnd} {name}");
		}
	}

	private void ParseArgObjStartCommand(string command, string argument, int channelNo, string animationKey, string commandEnd) {
		string[] args = argument.Split(',', StringSplitOptions.TrimEntries);
		string name = "";
		ParseArg(command, argument, args, 0, "strObjName", arg => ArgumentException.ThrowIfNullOrEmpty(name = arg));

		if (!currentObjAnimations.ContainsKey($"{animationKey}_{name}")) {
			//starts attribute changing
			//arguments: <start value>,<end value>,<easing type>,<calc type>
			var chip = this.NewEventChipAtDefCursor(channelNo, 0);
			chip.strObjName = args[0];
			ParseArg(command, argument, args, 1, $"{animationKey}Start_real", arg => chip.fObjStart = arg.ParseRealF());
			ParseArg(command, argument, args, 2, $"{animationKey}End_real", arg => chip.fObjEnd = arg.ParseRealF());
			ParseArg(command, argument, args, 3, "enumEasePointType_str", arg => chip.objEaseType = TjaArgToEasingPointType(arg));
			ParseArg(command, argument, args, 4, "enumEaseCalcType_str", arg => chip.objCalcType = TjaArgToEasingCalcType(arg));

			currentObjAnimations.Add($"{animationKey}_{name}", chip);

			// チップを配置。
			this.listChip.Add(chip);
		} else {
			this.AddCommandError(command, argument, $"Missing {commandEnd} {name}");
		}
	}

	private void ParseArgObjEndCommand(string command, string argument, int channelNo, string animationKey, string commandStart) {
		string name = "";
		ParseArg(command, argument, "strObjName", arg => ArgumentException.ThrowIfNullOrEmpty(name = arg.Trim()));

		if (currentObjAnimations.ContainsKey($"{animationKey}_{name}")) {
			//ends attribute changing
			var chip = this.NewEventChipAtDefCursor(channelNo, 1);
			chip.strObjName = argument;

			currentObjAnimations.TryGetValue($"{animationKey}_{name}", out CChip? startChip);

			var index = this.listChip.IndexOf(startChip!);
			var msDiff = chip.dbSoundTimems - startChip!.dbSoundTimems;

			startChip.fObjTimeMs = msDiff;
			this.listChip[index] = startChip;

			currentObjAnimations.Remove($"{animationKey}_{name}");

			// チップを配置。
			this.listChip.Add(chip);
		} else {
			this.AddCommandError(command, argument, $"Missing {commandStart} {name}");
		}
	}

	public static Easing.PointType TjaArgToEasingPointType(string strEasePointType)
		=> strEasePointType.ToUpper() switch {
			"IN" => Easing.PointType.In,
			"OUT" => Easing.PointType.Out,
			"IN_OUT" => Easing.PointType.InOut,
			_ => throw new ArgumentOutOfRangeException(nameof(strEasePointType), strEasePointType, "Out of recognized values (IN, OUT, IN_OUT)"),
		};


	public static Easing.CalcType TjaArgToEasingCalcType(string strEaseCalcType)
		=> strEaseCalcType.ToUpper() switch {
			"CUBIC" => Easing.CalcType.Cubic,
			"QUARTIC" => Easing.CalcType.Quartic,
			"QUINTIC" => Easing.CalcType.Quintic,
			"SINUSOIDAL" => Easing.CalcType.Sinusoidal,
			"EXPONENTIAL" => Easing.CalcType.Exponential,
			"CIRCULAR" => Easing.CalcType.Circular,
			"LINEAR" => Easing.CalcType.Linear,
			"QUADRATIC" => Easing.CalcType.Quadratic,
			_ => throw new ArgumentOutOfRangeException(nameof(strEaseCalcType), strEaseCalcType, "Out of recognized values (CUBIC, QUARTIC, QUINTIC, SINUSOIDAL, EXPONENTIAL, CIRCULAR, LINEAR, QUADRATIC)"),
		};

	private void InitializeChartDefinitionBody() {
		if (this.nCurrentMeasureCount > 0)
			return; // already initialized
		this.nCurrentMeasureCount = 1; // post-#START

		// apply global offset
		var msOFFSET_Signed = this.isOFFSET_Negative ? -this.msOFFSET_Abs : this.msOFFSET_Abs;
		msOFFSET_Signed += OpenTaiko.ConfigIni.nGlobalOffsetMs;
		this.msOFFSET_Abs = Math.Abs(msOFFSET_Signed);
		this.isOFFSET_Negative = (msOFFSET_Signed < 0);

		// reset time
		this.dbLastTime = this.dbNowTime = 0;
		this.dbLastBMScrollTime = this.dbNowBMScrollTime = 0;
		this.dbNowHiSpeed = 1.0;

		// add initial SCROLL chip
		this.listChip.Add(this.NewEventChipAtDefCursor(0x9D, argInt: 0x00));

		// apply initial BPM
		if (double.IsNaN(this.BASEBPM)) { // missing `BPM:`
			this.MinBPM = this.MaxBPM = this.BASEBPM = this.dbNowBPM;
			this.AddWarn($"No valid BPM: headers are specified. Defaulted it to {this.BASEBPM}");
		}
		for (int ib = 0; ib < 3; ++ib) {
			CBPM bpmPointInit = this.SetBPMPointAtDefCursor((ECourse)ib, EBPMPointType.InitBpm)!;

			if (ib == 0) {
				// add initial BPM chip
				this.listChip.Add(this.NewEventChipAtDefCursor(0x03, 1, 0x00));
			}

			// add initial BPMCHANGE chip
			// Previously this was set up with the first BPMCHANGE during chip post-processing as a part of DTX processing.
			// However, `BPM:` in TJA is usually used for the actually initial BPM,
			// and HBScroll gimmicks regarding `BPM:` are also supported in TaikoJiro,
			// so it is now handled here for simplicity.
			this.listChip.Add(this.NewEventChipAtDefCursor(0x08, bpmPointInit.nInternalNumber, 0, branch: (ECourse)ib)); // 拡張BPM
		}

		this.isBpmChangeInsertedBeforeDiv = false;
		this.isAfterLastBpmPoint = false;
		this.isBpmChangedMeasure = false;
		this.msLastBpmChangeTime = this.dbNowTime;
		// add music start chip
		//#STARTと同時に鳴らすのはどうかと思うけどしゃーなしだな。
		var chipBgm = this.NewEventChipAtDefCursor(0x01, 1, 0x01);
		if (this.listWAV.TryGetValue(idxListWAVWave1to, out var wavBgm))
			wavBgm.PlayChip = chipBgm;
		this.listChip.Add(chipBgm);

		// add movie start chip
		var chipMovie = this.NewEventChipAtDefCursor(0x54, 1, 0x01);
		chipMovie.dbSoundTimems += (this.isMOVIEOFFSET_Negative ? -this.msMOVIEOFFSET_Abs : this.msMOVIEOFFSET_Abs);
		this.listChip.Add(chipMovie);
		// Prevent undefined position when `#N/#E/#M` appears without `#BRANCHSTART`
		this.SaveBranchPoint();
	}

	private void EndChartDefinitionBody(bool endReached) {
		if (this.nCurrentMeasureCount <= 0) { // empty chart with missing #START
			this.AddWarn("Missing #START command at the start of notechart definition");
			this.InitializeChartDefinitionBody();
		}
		if (this.iDivNowMeasure > 0)
			this.AddWarn("Missing measure-ending comma (,) at the end of the last measure of the notechart definition");
		if (!endReached)
			this.AddWarn("Missing #END command at the end of notechart definition");

		// prevent ending too early for some branches
		this.GotoBranchEnd(forced: true);

		// TaikoJiro compatibility: #END ends unended rolls
		for (int i = 0; i < 3; i++) {
			if (this.nNowRollCountBranch[i] >= 0) {
				ECourse branch = (ECourse)i;
				if (branch == ECourse.eNormal || this.PlayerSideMetadata.bHasBranch) {
					this.AddWarn(this.PlayerSideMetadata.bHasBranch ?
						$"An unended roll in branch {branch} is ended by #END."
						: $"An unended roll is ended by #END."
					);
				}
				InsertNoteAtDefCursor(NotesManager.ENoteType.EndRoll, 0, 1, branch);
			}
		}

		// ignore unused extra lyrics files
		var nSongs = Math.Max(1, this.List_DanSongs?.Count ?? 0); // the first is for the whole chart if no #NEXTSONG in the chart
		if (this.IdxLyric2AtSongEnds != null && nSongs < this.IdxLyric2AtSongEnds.Count) {
			var idxLyrics2End = this.IdxLyric2AtSongEnds[nSongs - 1];
			this.listLyric2.RemoveRange(idxLyrics2End, this.listLyric2.Count - idxLyrics2End);
		}

		this.InsertEndOfChartChips(this.dbNowTime, this.nCurrentMeasureCount, msFadeOutDelay: 1000); //2016.07.16 kairera0467 終了時から1秒後に設置するよう変更。
	}

	private void InsertEndOfChartChips(double msTjaTimeRaw, int measurePos, int msFadeOutDelay, bool sortListChip = false) {
		//ためしに割り込む。
		// チップを配置。
		var gameFadeOutChip = this.NewEventChipAtDefCursor(0xFF, 1, argInt: 0xFF);
		gameFadeOutChip.nSoundPos = ((measurePos + 2) * 384);
		gameFadeOutChip.dbSoundTimems = (msTjaTimeRaw + msFadeOutDelay);
		this.InsertChipOrdered(gameFadeOutChip, sortListChip);

		// last note before end of chart
		var lastChip = this.FindLastHittableOrChip(gameFadeOutChip);
		if (nReferenceDifficulty == (int)Difficulty.Dan) {
			Array.Resize(ref this.pDan_LastChip, List_DanSongs.Count);
			if (List_DanSongs.Count > 0) {
				this.pDan_LastChip[List_DanSongs.Count - 1] = lastChip;
			}
		}

		var chartEndChip = this.NewEventChipAtDefCursor(0xFF, 1, argInt: 0);
		chartEndChip.nSoundPos = lastChip.nSoundPos;
		chartEndChip.dbSoundTimems = Math.Min(lastChip.dbSoundTimems + 2000, gameFadeOutChip.dbSoundTimems);
		this.InsertChipOrdered(chartEndChip, sortListChip);
	}

	private void InsertChipOrdered(CChip gameFadeOutChip, bool sortListChip = false) {
		int idx = this.listChip.Count;
		if (sortListChip) {
			idx = this.listChip.BinarySearch(gameFadeOutChip);
			if (idx < 0)
				idx = ~idx;
		}
		this.listChip.Insert(idx, gameFadeOutChip);
	}

	private void ForEachCurrentBranch(Action<ECourse> action)
		=> CChip.ForEachTargetBranch(this.IsEndedBranching, this.nCurrentCourse, action);

	private void SaveBranchPoint() {
		#region [ 記録する ]
		// end = start in case of empty branch section
		this.cBranchStart.chipBranchStart = null;
		this.cBranchEnd.nMeasureCount = this.cBranchStart.nMeasureCount = this.nCurrentMeasureCount;
		this.cBranchEnd.dbTime = this.cBranchStart.dbTime = this.dbNowTime;
		this.cBranchEnd.dbTimeLast = this.cBranchStart.dbTimeLast = this.dbLastTime;
		this.cBranchEnd.dbBMScrollTime = this.cBranchStart.dbBMScrollTime = this.dbNowBMScrollTime;
		this.cBranchEnd.dbBMScrollTimeLast = this.cBranchStart.dbBMScrollTimeLast = this.dbLastBMScrollTime;
		this.cBranchEnd.dbBPM = this.cBranchStart.dbBPM = this.dbNowBPM;
		this.cBranchEnd.fMeasure_s = this.cBranchStart.fMeasure_s = this.fNow_Measure_s;
		this.cBranchEnd.fMeasure_m = this.cBranchStart.fMeasure_m = this.fNow_Measure_m;
		this.SaveBranchScrollState();
		#endregion
	}

	private void UpdateBranchEndPoint() {
		// TaikoJiro 1 behavior: use timing command from the first-defined branch
		// TJAP3/OOS: use last-defined branch
		if (this.COMPAT is ETjaCompat.TJAP3 or ETjaCompat.OOS || this.cBranchEnd.nMeasureCount == this.cBranchStart.nMeasureCount) { // first defined non-empty branch
			this.cBranchEnd.fMeasure_s = this.fNow_Measure_s;
			this.cBranchEnd.fMeasure_m = this.fNow_Measure_m;
			this.cBranchEnd.dbBPM = this.dbNowBPM; // TODO: TaikoJiro 1 behavior: Make BPM work cross-branch
		}
		// Use the end of the branch with most defined measures
		if (this.nCurrentMeasureCount >= this.cBranchEnd.nMeasureCount) {
			// consider #DELAY when tie
			if (this.nCurrentMeasureCount > this.cBranchEnd.nMeasureCount || this.dbNowTime > this.cBranchEnd.dbTime) {
				this.cBranchEnd.nMeasureCount = this.nCurrentMeasureCount;
				this.cBranchEnd.dbTime = this.dbNowTime;
				this.cBranchEnd.dbTimeLast = this.dbLastTime;
				this.cBranchEnd.dbBMScrollTime = this.dbNowBMScrollTime;
				this.cBranchEnd.dbBMScrollTimeLast = this.dbLastBMScrollTime;
			}
		}
	}

	private void SwitchBranch(string command, ECourse branch) {
		if (this.iDivNowMeasure != 0)
			this.AddWarn($"Mid-measure {command} has parser-dependent behaviors; notes within the current measure in all branches will be misplaced");

		this.ResetNoteSymbolOneShotCommands(endOfSection: true);

		#region [ 記録した情報をNow~に適応 ]
		this.UpdateBranchEndPoint();
		this.SaveBranchScrollState();
		this.IsEndedBranching = false;
		this.nCurrentCourse = branch;
		this.nCurrentMeasureCount = this.cBranchStart.nMeasureCount;
		this.dbNowTime = this.cBranchStart.dbTime;
		this.dbLastTime = this.cBranchStart.dbTimeLast;
		this.dbNowBMScrollTime = this.cBranchStart.dbBMScrollTime;
		this.dbLastBMScrollTime = this.cBranchStart.dbBMScrollTimeLast;
		this.dbNowBPM = this.cBranchStart.dbBPM;
		this.fNow_Measure_s = this.cBranchStart.fMeasure_s;
		this.fNow_Measure_m = this.cBranchStart.fMeasure_m;
		this.isAfterLastBpmPoint = true;
		this.RestoreBranchScrollState();
		#endregion
	}

	private void GotoBranchEnd(bool forced = false) {
		this.ResetNoteSymbolOneShotCommands(endOfSection: true);

		this.UpdateBranchEndPoint();
		// TJAP3/OOS: keep timing at the end of the last-defined branch
		if (this.COMPAT is not (ETjaCompat.TJAP3 or ETjaCompat.OOS) || forced) {
			this.nCurrentMeasureCount = this.cBranchEnd.nMeasureCount;
			this.dbNowTime = this.cBranchEnd.dbTime;
			this.dbLastTime = this.cBranchEnd.dbTimeLast;
			this.dbNowBMScrollTime = this.cBranchEnd.dbBMScrollTime;
			this.dbLastBMScrollTime = this.cBranchEnd.dbBMScrollTimeLast;
			this.dbNowBPM = this.cBranchEnd.dbBPM;
			this.fNow_Measure_s = this.cBranchEnd.fMeasure_s;
			this.fNow_Measure_m = this.cBranchEnd.fMeasure_m;
			this.isAfterLastBpmPoint = true;
		}

		#region [ workaround: fix inconsistent BPM & beat position ]
		// TODO: TaikoJiro 1 behavior: Make `#BPMCHANGE`s work cross-branch for notes' timing
		bool isAfterLastBpmPoint = this.isAfterLastBpmPoint;
		for (int i = 0; i < 3; ++i) {
			this.SetBPMPointAtDefCursor((ECourse)i, EBPMPointType.BranchEnd, isAfterLastBpmPoint: isAfterLastBpmPoint);
		}
		#endregion

		this.SaveBranchPoint();

		this.IsEndedBranching = true;
		this.nCurrentCourse = ECourse.eNormal;
		// use last-defined scroll state for handling forced-route charts
	}

	private void SaveBranchScrollState() {
		this.ForEachCurrentBranch(branch => {
			var branchState = this.BranchScrollStates[(int)branch];
			branchState.eGameType = this.nowGameType;
			branchState.eScrollMode = this.eScrollMode;
			branchState.dbSCROLL = this.dbNowScroll;
			branchState.dbHISPEED = this.dbNowHiSpeed;
			branchState.nScrollDirection = this.nScrollDirection;
			Array.Copy(this.bBARLINECUE, branchState.bBARLINECUE, 2);
			branchState.dbMoveWaitTime = this.msSuddenMoveOffset;
			branchState.dbAppearTime = this.msSuddenShowOffset;
			branchState.bGOGOTIME = this.bGOGOTIME;
		});
	}

	private void RestoreBranchScrollState() { // only used when branched
		var branchState = this.BranchScrollStates[(int)this.nCurrentCourse];
		this.nowGameType = branchState.eGameType;
		this.eScrollMode = branchState.eScrollMode;
		this.dbNowScroll = branchState.dbSCROLL;
		this.dbNowHiSpeed = branchState.dbHISPEED;
		this.nScrollDirection = branchState.nScrollDirection;
		Array.Copy(branchState.bBARLINECUE, this.bBARLINECUE, 2);
		this.msSuddenMoveOffset = branchState.dbMoveWaitTime;
		this.msSuddenShowOffset = branchState.dbAppearTime;
		this.bGOGOTIME = branchState.bGOGOTIME;
	}

	/// <summary>
	/// 一小節前の小節線情報を返すMethod 2020.04.21.akasoko26
	/// </summary>
	/// <param name="delayForRoll"></param>
	/// <returns></returns>
	private (CChip? chip, double msTime, int th384MeasurePos) GetBranchJudgeChipTime(bool delayForRoll) {
		//2020.04.20 c一小節前の小節線情報を返すMethodを追加
		//連打分岐時は現在の小節以降の連打の終わり部分の時刻を取得する
		//--して取得しないとだめよ～ダメダメ💛
		//:damedane:

		// For charts starts with a branch, judge before the start of each song AND after the previous song
		// TaikoJiro behavior: All roll bodies in the last measure count into judgement

		(CChip chip, double msTime, int th384MeasurePos)?[] judgeChipTimes = [null, null, null];
		CChip?[] lastRollEnds = [null, null, null];

		if (delayForRoll) {
			// Check not-yet-ended rolls
			for (int ib = 0; ib < 3; ++ib) {
				if (this.nNowRollCountBranch[ib] >= 0) {
					CChip head = this.listChip_Branch[ib][this.nNowRollCountBranch[ib]];
					return (head, this.dbNowTime, this.nCurrentMeasureCount * 384);
				}
			}
		}

		// find the default branch judge time for each branch
		for (int i = this.listChip.Count; i-- > 0;) {
			CChip chip = this.listChip[i];
			switch (chip.nChannelNo) {
				// chips used as default judgement time
				case 0x9B: // `#NEXTSONG`, cannot judge earlier
					for (int ib = 0; ib < 3; ++ib)
						judgeChipTimes[ib] ??= (chip, chip.dbSoundTimems + msDanNextSongDelay, chip.nSoundPos);
					i = 0; // end searching
					continue;
				case 0x50: // real bar line
					judgeChipTimes[(int)chip.nBranch] ??= (chip, chip.dbSoundTimems, chip.nSoundPos);
					if (judgeChipTimes.All(x => x != null))
						i = 0; // end searching
					continue;

				// delayed judgement time for rolls
				case 0x18: // roll end
					if (!delayForRoll)
						continue;
					chip.ForEachTargetBranch(branch => {
						if (judgeChipTimes[(int)branch] == null)
							lastRollEnds[(int)branch] ??= chip;
					});
					continue;
			}
		}

		// use the most late judge time
		var judgeChipTime = judgeChipTimes.Where(x => x != null).MaxBy(x => x!.Value.msTime);
		// fallback: judge 4 beats before chart start
		judgeChipTime ??= (null, 0 - Math.Abs(4 * 60000.0 / this.BASEBPM), 0);
		var judgeChipTimeMin = judgeChipTime;

		if (delayForRoll) {
			var lastRollEnd = lastRollEnds.Where(x => x != null).MaxBy(x => x!.dbSoundTimems);
			if (lastRollEnd != null && lastRollEnd.dbSoundTimems > judgeChipTime.Value.msTime)
				judgeChipTime = (lastRollEnd, lastRollEnd.dbSoundTimems, lastRollEnd.nSoundPos); // judge at end of last roll
		}

		// judging at or after last measure, and (if possible) at or before branch point
		return (judgeChipTime.Value.chip,
			Math.Max(judgeChipTimeMin.Value.msTime, Math.Min(judgeChipTime.Value.msTime, this.dbNowTime)),
			Math.Max(judgeChipTimeMin.Value.th384MeasurePos, Math.Min(judgeChipTime.Value.th384MeasurePos, this.nCurrentMeasureCount * 384))
		);
	}

	// returns whether `#END` is reached
	private bool tInput_LineParseChart_V4(string InputText) {
		if (!String.IsNullOrEmpty(InputText)) {
			if (InputText.StartsWith("#")) {
				// Call orders here
				return this.TryParseCommand(InputText).endReached;
			} else if (InputText.StartsWith("EXAM")) {
				this.TryDanExamLoad(InputText);
				return false;
			} else {
				int nTextCount = this.nDivsNowMeasure!.Value;
				if (this.bMeasureLineInsert == false) {
					// 小節線にもやってあげないと
					if (this.nCurrentMeasureCount <= 0) {
						this.AddWarn("Missing #START command at the start of notechart definition");
						this.InitializeChartDefinitionBody();
					}
					if (this.nCurrentMeasureCount == 1 && (Difficulty)this.nReferenceDifficulty == Difficulty.Dan && List_DanSongs.Count <= 0)
						this.AddWarn($"Note symbols placed before the first #NEXTSONG command in {Difficulty.Dan} difficulty", input: InputText);

					this.ForEachCurrentBranch((branch) => {
						int iBranch = (int)branch;
						CChip chip = this.NewScrolledChipAtDefCursor(0x50, 0, Math.Max(1, nTextCount), branch);
						chip.nIntValue = this.listNoteChip.Count - 1;
						chip.nIntValue_InternalNumber = this.nCurrentMeasureCount;
						chip.bHideBarLine = this.bBARLINECUE[0] == 1;
						#region [ 作り直し ]
						if (this.IsBranchBarDraw[iBranch])
							chip.bBranch = true;
						#endregion

						this.listChip.Add(chip);
						this.listBarLineChip.Add(chip);

						#region [ 作り直し ]
						this.IsBranchBarDraw[iBranch] = false;
						#endregion
					});

					this.bMeasureLineInsert = true;
				}

				for (int n = 0; n < InputText.Length; n++) {
					string inputChar = InputText.Substring(n, 1);
					if (inputChar == ",") {
						if (nTextCount == 0)
							this.GotoNextDiv(1);
						++this.iNowMeasureAllBranches;
						this.nCurrentMeasureCount++;
						this.iDivNowMeasure = 0;
						this.bMeasureLineInsert = false;
						if (this.COMPAT is ETjaCompat.Jiro1 && this.isBpmChangedMeasure) {
							// TaikoJiro 1 behavior: A BPM change truncates time duration of containing measure to ms. Ref: https://note.com/lime_5137/n/n672c0a41495d
							this.msLastBpmChangeTime = this.dbNowTime = this.msLastBpmChangeTime + Math.Truncate(this.dbNowTime - this.msLastBpmChangeTime);
							// Sync BPM Point
							this.SetBPMPointAtDefCursor(EBPMPointType.BpmMeasEnd, isAfterLastBpmPoint: true);
						}
						this.isBpmChangedMeasure = false;
						return false;
					}
					if (string.IsNullOrWhiteSpace(inputChar)) {
						continue; // skip whitespaces
					}
					if (!char.IsAsciiLetterOrDigit(inputChar[0])) {
						if (nTextCount > 0 || n == 0) // skip further warnings if no valid note symbols in this measure
							this.AddWarn($"Invalid note symbol [{inputChar}] ignored, at symbol {n + 1}/{InputText.Length}", input: InputText);
						continue;
					}

					var noteType = NotesManager.GetNoteType(inputChar);

					if (noteType != NotesManager.ENoteType.Empty) {
						bool beforeInsertNote = true;
						this.ForEachCurrentBranch((branch) => {
							int iBranch = (int)branch;

							bool isRollHead = NotesManager.IsGenericRoll(noteType) && !NotesManager.IsRollEnd(noteType);
							if (this.nNowRollCountBranch[iBranch] >= 0) {
								if (isRollHead) {
									// repeated roll head; treated as blank and set Kusudama bonus border
									CChip chipHead = this.listChip_Branch[iBranch][this.nNowRollCountBranch[iBranch]];
									if (NotesManager.IsKusudama(chipHead))
										chipHead.msKusudamaBonusBorder = this.dbNowTime;
									return; // process this note symbol in the next branch
								}
								if (noteType != NotesManager.ENoteType.EndRoll) {
									// TaikoJiro compatibility: A non-roll ends an unended roll
									if (beforeInsertNote || !this.IsEndedBranching)
										this.AddWarn($"An unended roll is ended by a non-roll of type {noteType} ({inputChar})", input: InputText);
									InsertNoteAtDefCursor(NotesManager.ENoteType.EndRoll, this.iDivNowMeasure, nTextCount, branch);

								}
							}

							if (isRollHead) {
								// real roll head; predict chip index
								this.nNowRollCountBranch[iBranch] = listChip_Branch[iBranch].Count;
							}

							if (noteType is NotesManager.ENoteType.Unknown) {
								if (beforeInsertNote)
									this.AddWarn($"Unknown note symbol [{inputChar}] treated as a non-roll blank", input: InputText);
							} else {
								InsertNoteAtDefCursor(noteType, this.iDivNowMeasure, nTextCount, branch, beforeInsertNote);
							}
							beforeInsertNote = false;
						});
					}

					this.ResetNoteSymbolOneShotCommands();

					this.GotoNextDiv(nTextCount);
					++this.iDivNowMeasure;
				}
			}
		}
		return false;
	}

	// the visual beat (HBScroll/BMScroll) advances at #HISPEED × BPM: by a beat distance (a div) or by a time (a delay)
	private void AdvanceBMScrollBeat(double th16) {
		this.dbNowBMScrollTime += th16 * this.dbNowHiSpeed;
	}
	private void AdvanceBMScrollTime(double ms) => this.AdvanceBMScrollBeat(ms * this.dbNowBPM / 15000);

	private void GotoNextDiv(int nDivs) {
		if (this.isBpmChangeInsertedBeforeDiv) {
			// insert point to to truncate notes' beat later
			this.SetBPMPointAtDefCursor(EBPMPointType.BpmAtDiv);
			this.isBpmChangeInsertedBeforeDiv = false;
		}

		this.dbLastTime = this.dbNowTime;
		this.dbLastBMScrollTime = this.dbNowBMScrollTime;
		this.dbNowTime += (15000.0 / this.dbNowBPM * (this.fNow_Measure_s / this.fNow_Measure_m) * (16.0 / nDivs));
		this.AdvanceBMScrollBeat((this.fNow_Measure_s / this.fNow_Measure_m) * (16.0 / (double)nDivs));
		this.isAfterLastBpmPoint = true;
	}

	private void ResetNoteSymbolOneShotCommands(bool endOfSection = false) {
		if (endOfSection) {
			foreach (var (v, cmd) in new[] {
				(this.IsEnabledFixSENote, "#SENOTECHANGE"),
				(this.IsEnabledPartnerNote, "#PARTNERNOTE"),
				(this.IsEnabledNoteIf, "#NOTEIF"),
				(this.IsEnabledGiantNote, "#GIANTNOTE"),
				}) {
				if (v)
					this.AddWarn($"{cmd} is missing a following note symbol before switching branch or song, {(this.IsEndedBranching ? "" : $"in branch {this.nCurrentCourse} ")}at measure {this.nCurrentMeasureCount}.");
			}
		}
		this.IsEnabledFixSENote = this.IsEnabledPartnerNote = this.IsEnabledNoteIf = this.IsEnabledGiantNote = false;
		this.PendingNoteIfTrigger = this.PendingGiantNoteOkTrigger = this.PendingGiantNoteGoodTrigger = null;
		this.PendingGiantNoteLink = false;
		this.PendingNoteIfGlow = false;
	}

	private void SetChipSudden(CChip chip) {
		Func<double, double> roundMove = (this.COMPAT is ETjaCompat.TJAP3 or ETjaCompat.OOS) ? Math.Truncate : ms => ms;
		bool isNonDefaultShowOffset = (Math.Abs(Math.Truncate(this.msSuddenShowOffset)) >= 1);
		bool isNonDefaultMoveOffset = (Math.Abs(Math.Truncate(this.msSuddenMoveOffset)) >= 1);
		chip.msShowOffset = (isNonDefaultShowOffset ? this.msSuddenShowOffset : double.PositiveInfinity);
		chip.msMoveOffset = (isNonDefaultMoveOffset ? roundMove(this.msSuddenMoveOffset) : double.PositiveInfinity);
		chip.IsSuddenHideRoll = (isNonDefaultShowOffset && !isNonDefaultMoveOffset);
	}

	private CChip NewEventChipAtDefCursor(int channelNo, int argIndex = default, int argInt = default, double argDb = default, ECourse? branch = null)
		=> new() {
			nChannelNo = channelNo,
			eGameType = this.nowGameType,
			IsEndedBranching = this.IsEndedBranching,
			nBranch = branch ?? this.nCurrentCourse,
			idxDefine = this.listChip.Count,
			idxBranchSection = this.listBRANCH.Count,
			nSoundPos = (this.nCurrentMeasureCount * 384),
			bpmPoint = this.lastBpmChanges[(int)(branch ?? this.nCurrentCourse)],
			dbBPM = this.dbNowBPM,
			dbSCROLL = this.dbNowScroll,
			dbHISPEED = this.dbNowHiSpeed,
			dbSoundTimems = this.dbNowTime,
			fBMSCROLLTime = this.dbNowBMScrollTime,
			fNow_Measure_m = this.fNow_Measure_m,
			fNow_Measure_s = this.fNow_Measure_s,
			nIntValue = argInt,
			dbDoubleValue = argDb,
			nIntValue_InternalNumber = argIndex,
		};

	private CChip NewScrolledChipAtDefCursor(int channelNo, int iDiv, int divsPerMeasure, ECourse branch) {
		CChip chip = this.NewEventChipAtDefCursor(channelNo, branch: branch);
		chip.nSoundPos = (int)((this.nCurrentMeasureCount * 384.0) + ((384.0 * iDiv) / divsPerMeasure));
		chip.nTextCount = divsPerMeasure;
		chip.eScrollMode = this.eScrollMode;
		chip.bVisible = (branch == ECourse.eNormal);
		return chip;
	}

	private void InsertNoteAtDefCursor(NotesManager.ENoteType noteType, int iDiv, int divsPerMeasure, ECourse branch, bool firstInsertedForDiv = false) {
		int iBranch = (int)branch;

		CChip chip = this.NewScrolledChipAtDefCursor(NotesManager.ToChannelNo(noteType), iDiv, divsPerMeasure, branch);
		chip.IsMissed = false;
		chip.bHit = false;
		chip.bShow = true;
		chip.bShowSudden = true;
		chip.dbSoundPos = this.dbNowTime;
		chip.nIntValue = (int)noteType;
		chip.nIntValue_InternalNumber = this.listNoteChip.Count;
		chip.nScrollDirection = this.nScrollDirection;
		this.SetChipSudden(chip);
		chip.bGOGOTIME = this.bGOGOTIME;
		// #PARTNERNOTE marks any note but the roll family (rolls, balloons, kusudamas, roll ends), which only use it up
		chip.IsPartnerNote = NotesManager.IsJointedNote(chip)
			|| (this.IsEnabledPartnerNote && !NotesManager.IsGenericRoll(noteType));
		// #GIANTNOTE, like #PARTNERNOTE, takes any note but the roll family
		chip.IsGiantNote = this.IsEnabledGiantNote && !NotesManager.IsGenericRoll(noteType);
		chip.NoteIfTrigger = this.IsEnabledNoteIf ? this.PendingNoteIfTrigger : null;
		chip.NoteIfGlow = this.IsEnabledNoteIf && this.PendingNoteIfGlow;
		chip.GiantNoteOkTrigger = chip.IsGiantNote ? this.PendingGiantNoteOkTrigger : null;
		chip.GiantNoteGoodTrigger = chip.IsGiantNote ? this.PendingGiantNoteGoodTrigger : null;
		chip.GiantNoteLink = chip.IsGiantNote && this.PendingGiantNoteLink;

		if (NotesManager.IsGenericBalloon(chip)) {
			//this.n現在のコースをswitchで分岐していたため風船の値がうまく割り当てられていない 2020.04.21 akasoko26
			// NOTICE: prefer BALLOON: unless branched ones are intended; consider compat mode when ambiguous
			var listBalloon_Branch_maxDefined = this.listBalloon_Branch_defined.Max();
			var listBalloon_Branch_isDefined = this.listBalloon_Branch_defined.Select(x => x > 0 && x == listBalloon_Branch_maxDefined).ToArray();
			var (useCommon, useCommonAsNor) = listBalloon_Branch_isDefined switch {
				// expected [nor, exp, mas, common]
				{ Length: not 4 } => (false, false),
				// none of BALLOONEXP/MAS: defined -> use common
				[false, false, false, _] => (true, false),
				// BALLOON: defined, BALLOONNOR: defined -> use commmon
				[true, _, _, true] => (true, false),
				// BALLOON: defined, BALLOONNOR: undefined, any of BALLOONEXP/MAS: defined -> ambiguous; use BALLOON: as branched if TJAP3 / OOS
				[false, _, _, true] => (this.COMPAT is ETjaCompat.TJAP3 or ETjaCompat.OOS) ? (false, true) : (true, false),
				// BALLOON: undefined, any of BALLOONNOR/EXP/MAS: defined -> use branched
				[_, _, _, false] => (false, false),
			};
			++this.listBalloon_Branch_iLast[iBranch];
			if (firstInsertedForDiv)
				++this.listBalloon_Branch_iLast[3];

			var listBalloon = this.listBalloon_Branch[(useCommon || (useCommonAsNor && branch == ECourse.eNormal)) ? 3 : iBranch];
			var iBalloon = this.listBalloon_Branch_iLast[useCommon ? 3 : iBranch];
			if (iBalloon < listBalloon.Count) {
				chip.nBalloon = listBalloon[iBalloon];
			} else {
				if (firstInsertedForDiv || !useCommon) {
					StringBuilder msg = new($"Undefined pop count defaulted to 5 hits for note {noteType} ({NotesManager.ToNoteChar(noteType)}) | Pop count used {iBalloon + 1} / defined {listBalloon.Count}");
					if (!useCommon)
						msg.Append($"(for {branch})");
					this.AddWarn(msg.ToString());
				}
				chip.nBalloon = 5;
			}
		}
		if (NotesManager.IsRollEnd(chip)) {
			if (this.nNowRollCountBranch[iBranch] < 0) {
				// stray roll end; treated as blank
				return; // process this note symbol in the next branch
			}

			CChip chipHead = this.listChip_Branch[iBranch][this.nNowRollCountBranch[iBranch]];
			chip.start = chipHead;
			chipHead.end = chip;

			chip.msShowOffset = chipHead.msShowOffset;
			chip.msMoveOffset = chipHead.msMoveOffset;

			// TaikoJiro behavior: Default special balloon bonus border
			if (NotesManager.IsKusudama(chipHead) && !(chipHead.msKusudamaBonusBorder < double.PositiveInfinity))
				chipHead.msKusudamaBonusBorder = double.Lerp(chipHead.dbSoundTimems, chip.dbSoundTimems, 0.6);

			// treat branched head + non-branched end = branched head + end
			if (!chipHead.IsEndedBranching)
				chip.IsEndedBranching = false;

			this.nNowRollCountBranch[iBranch] = -1;
		}

		if (IsEnabledFixSENote) {
			chip.IsFixedSENote = true;
			chip.nSenote = FixSENote - 1;
		}

		#region[ 固定される種類のsenotesはここで設定しておく。 ]
		chip.nSenote = noteType switch {
			NotesManager.ENoteType.DonBig => 5,
			NotesManager.ENoteType.KaBig => 6,
			NotesManager.ENoteType.Roll => 7,
			NotesManager.ENoteType.RollPa => 7,
			NotesManager.ENoteType.RollBig => 0xA,
			NotesManager.ENoteType.RollClap => 0xA,
			NotesManager.ENoteType.Balloon => 0xB,
			NotesManager.ENoteType.EndRoll => 0xC,
			NotesManager.ENoteType.BalloonEx => 0xB,
			NotesManager.ENoteType.DonHand => 5,
			NotesManager.ENoteType.KaHand => 6,
			NotesManager.ENoteType.BalloonFuze => 0xB,
			NotesManager.ENoteType.Kadon => 5,
			_ => chip.nSenote,
		};
		#endregion


		if (NotesManager.IsMissableNote(chip)) {
			//譜面分岐がない譜面でも値は加算されてしまうがしゃあない
			//分岐を開始しない間は共通譜面としてみなす。
			this.nNotesCount_Branch[iBranch]++;
			if (branch == (IsEndedBranching ? ECourse.eNormal : ECourse.eMaster)) {
				if (this.nReferenceDifficulty == (int)Difficulty.Dan) {
					this.nDan_NotesCount[List_DanSongs.Count - 1]++;
				}
				if (IsEndedBranching) {
					this.nNotesCount_Common++;
				}
			}
		} else if (NotesManager.IsADLIB(chip)) {
			if (branch == (IsEndedBranching ? ECourse.eNormal : ECourse.eMaster)) {
				this.nTotalAdLib++;
				if (this.nReferenceDifficulty == (int)Difficulty.Dan)
					this.nDan_AdLibCount[List_DanSongs.Count - 1]++;
			}
		} else if (NotesManager.IsMine(chip)) {
			if (branch == (IsEndedBranching ? ECourse.eNormal : ECourse.eMaster)) {
				this.nTotalMine++;
				if (this.nReferenceDifficulty == (int)Difficulty.Dan)
					this.nDan_MineCount[List_DanSongs.Count - 1]++;
			}
		} else if (NotesManager.IsGenericBalloon(chip)) {
			if (branch == (IsEndedBranching ? ECourse.eNormal : ECourse.eMaster) && this.nReferenceDifficulty == (int)Difficulty.Dan) {
				this.nDan_BalloonHitCount[List_DanSongs.Count - 1] += chip.nBalloon;
				if (NotesManager.IsFuzeRoll(chip))
					this.nDan_MineCount[List_DanSongs.Count - 1]++;
			}
		} else if (NotesManager.IsGenericRoll(chip) && !NotesManager.IsRollEnd(chip)) {
			if (branch == (IsEndedBranching ? ECourse.eNormal : ECourse.eMaster) && this.nReferenceDifficulty == (int)Difficulty.Dan) {
				this.nDan_BarRollCount[List_DanSongs.Count - 1]++;
			}
		}

		if (chip.IsEndedBranching) {
			this.listChip_Branch[iBranch].Add(chip);
			if (branch == ECourse.eNormal) {
				this.listChip.Add(chip);
				this.listNoteChip.Add(chip);
			}
		} else {
			this.listChip_Branch[(int)chip.nBranch].Add(chip);
			this.listChip.Add(chip);
			this.listNoteChip.Add(chip);
		}
	}

	private void TryParsePlayerSideHeader(string InputText, bool forCurrentPlaySide) {
		// pre-#START commands
		if (TokenizeCommand(InputText, out string command, out string commandArgumentFull, out string commandArgument)) {
			// might be from previous player-sides || post-#START and a normal command, ignore
			if (!forCurrentPlaySide || this.nCurrentMeasureCount > 0)
				return;
			// placeholder for future player-side commands
			if (command == "#START") {
				this.nCurrentMeasureCount = 1; // post-#START
			}
			return;
		}

		string[] strArray = InputText.Split(new char[] { ':' }, 2);
		string strCommandName = "";
		string strCommandParam = "";

		if (strArray.Length == 2) {
			strCommandName = strArray[0].Trim();
			strCommandParam = strArray[1].Trim();
		}
		try {
			this.ParsePerPlayerSideHeader(strCommandName, strCommandParam, forCurrentPlaySide);
		} catch (NthArgError ex) {
			this.AddArgError(ex);
		} catch (Exception ex) {
			this.AddCommandError(strCommandName, strCommandParam, ex: ex);
		}
	}

	/// <summary>
	/// 難易度ごとによって変わるヘッダ値を読み込む。
	/// (BALLOONなど。)
	/// </summary>
	/// <param name="InputText"></param>
	private void ParsePerPlayerSideHeader(string strCommandName, string strCommandParam, bool forCurrentPlaySide) {
		// note: at this stage, this.nowCourseScope != Difficulty.Total

		// Add current player-side custom headers to dictionary, including those having a set behaviour
		if (strCommandName.StartsWith(".")) {
			this.PlayerSideMetadata.CustomMetadata[strCommandName] = strCommandParam;
		}

		if (strCommandName.Equals("SIDE")) {
			ParseArg(strCommandName, strCommandParam, "enumSide_str", arg => this.SIDE = strConvertSide(arg));
		} else if (strCommandName.Equals("LIFE")) {
			ParseArg(strCommandName, strCommandParam, "nLifes_real", arg => this.LIFE = (int)arg.ParseReal());
		} else if (strCommandName.Equals("TOWERTYPE")) {
			this.TOWERTYPE = string.IsNullOrEmpty(strCommandParam) ? null : strCommandParam;
		} else if (strCommandName.Equals("DANTICK")) {
			ParseArg(strCommandName, strCommandParam, "idxTick_real", arg => this.DANTICK = (int)arg.ParseReal());
		} else if (strCommandName.Equals("DANTICKCOLOR")) {
			ParseArg(strCommandName, strCommandParam, "htmlTickColorLiteral_str", arg => this.DANTICKCOLOR = ColorTranslator.FromHtml(arg));
		} else if (strCommandName.Equals("BALLOON")) {
			ParseBalloon(strCommandName, strCommandParam, forCurrentPlaySide, 3);
		} else if (strCommandName.Equals("BALLOONNOR")) {
			ParseBalloon(strCommandName, strCommandParam, forCurrentPlaySide, (int)ECourse.eNormal);
		} else if (strCommandName.Equals("BALLOONEXP")) {
			ParseBalloon(strCommandName, strCommandParam, forCurrentPlaySide, (int)ECourse.eExpert);
		} else if (strCommandName.Equals("BALLOONMAS")) {
			ParseBalloon(strCommandName, strCommandParam, forCurrentPlaySide, (int)ECourse.eMaster);
		} else if (strCommandName.Equals(".FORCEGAUGE")) {
			ParseArg(strCommandName, strCommandParam, "enumHardGaugeType_str", arg => this.forceGauge = strConvertForceGauge(arg));
		} else if (strCommandName.Equals(".BOOMRULE")) {
			string[] args = strCommandParam.Split(',', StringSplitOptions.TrimEntries);
			ParseArg(strCommandName, strCommandParam, args, 0, "enumBoomRule_str", arg => this.boomRule = strConvertBoomRule(arg));
			this.boomRuleValue = this.boomRule switch {
				EBoomRule.Scal => 4f,
				EBoomRule.Ratio => 1f,
				EBoomRule.Fatal or _ => 1,
			};
			if (args.Length > 1)
				ParseArg(strCommandName, strCommandParam, args, 1, "valueBoomRule_real", arg => this.boomRuleValue = arg.ParseRealF());
		} else {
			this.ParseQueryableCourseMetadata([this.PlayerSideMetadata], strCommandName, strCommandParam);
		}
	}

	// The score headers contains all difficulties and needed to be parsed for global header as well
	private void ParseQueryableCourseMetadata(IEnumerable<QueryableCourseMetadata> metadatas, string strCommandName, string strCommandParam) {
		if (strCommandName.Equals("GAME")) {
			EGameType gameType = 0;
			ParseArg(strCommandName, strCommandParam, "enumGameType_str", arg => gameType = strConvertGameType(arg));
			foreach (var metadata in metadatas) {
				metadata.GameType = gameType;
				if (metadatas.FirstOrDefault() == this.PlayerSideMetadata)
					this.nowGameType = metadata.GameType;
			}
		} else if (strCommandName.Equals("LEVEL")) {
			double level_dec = 0;
			ParseArg(strCommandName, strCommandParam, "level_real", arg => level_dec = arg.ParseReal());
			var level = Math.Max(0, (int)level_dec);
			// detect decimal places small than 1
			var matchFrac = DecimalPlaceRegex.Match(strCommandParam);
			if (matchFrac != null && matchFrac.Success) {
				int decimalPlaces = matchFrac.Groups[1].Length;
				int exponential = (matchFrac.Groups[2].Length > 0) ? int.Parse(matchFrac.Groups[2].ValueSpan) : 0;
				if (exponential - decimalPlaces < 0) {
					double frac_part = level_dec % 1; // threshold is 2's division, can compare directly; otherwise needs decimal comparison
					var icon = (frac_part >= 0.5) ? ELevelIcon.ePlus : ELevelIcon.eMinus;
					foreach (var metadata in metadatas)
						metadata.LEVELtaikoIcon = icon;
				}
			}
			this.LEVEL = (int)level;
			foreach (var metadata in metadatas) {
				metadata.LEVELtaiko = (int)level;
				metadata.LEVELtaikoDecimal = Math.Max(0, level_dec);
			}
		} else if (strCommandName.Equals("SCOREMODE")) {
			int value = 0;
			ParseArg(strCommandName, strCommandParam, "enumScoreMode_int", arg => value = int.Parse(arg));
			foreach (var metadata in metadatas)
				metadata.nScoreMode = value;
		} else if (strCommandName.Equals("SCOREINIT")) {
			string[] scoreinit = strCommandParam.Split(',');

			ParseArg(strCommandName, strCommandParam, scoreinit, 0, "scoreNonShinUchi_int", arg => {
				if (string.IsNullOrWhiteSpace(arg))
					return; // TODO: Insert a placeholder value to Calculate the proper score automatically

				var value = int.Parse(arg);
				foreach (var metadata in metadatas) {
					metadata.nScoreInit[0] = value;
					metadata.bScorePointAssigned[0] = true;
				}
			});

			if (scoreinit.Length < 2) {
				// TODO: Insert a placeholder value to Calculate the proper score automatically
			} else {
				ParseArg(strCommandName, strCommandParam, scoreinit, 1, "scoreShinUchi_int", arg => {
					if (string.IsNullOrWhiteSpace(arg))
						return; // TODO: Insert a placeholder value to Calculate the proper score automatically

					var value = int.Parse(arg);
					foreach (var metadata in metadatas) {
						metadata.nScoreInit[1] = value;
						metadata.bScorePointAssigned[2] = true;
					}
				});
			}
		} else if (strCommandName.Equals("SCOREDIFF")) {
			if (string.IsNullOrWhiteSpace(strCommandParam)) {
				// TODO: Insert a placeholder value to Calculate the proper score automatically
			} else {
				int value = 0;
				ParseArg(strCommandName, strCommandParam, "scoreNonShinUchi_int", arg => value = int.Parse(arg));
				foreach (var metadata in metadatas) {
					metadata.nScoreDiff = value;
					metadata.bScorePointAssigned[1] = true;
				}
			}
		} else if (strCommandName.Equals("HIDDENBRANCH")) {
			//2016.04.01 kairera0467 パラメーターは
			bool value = false;
			ParseArg(strCommandName, strCommandParam, "boolHideBranch_int", arg => value = int.Parse(arg) != 0);
			foreach (var metadata in metadatas)
				metadata.bHIDDENBRANCH = value;
		} else if (strCommandName.StartsWith("NOTESDESIGNER")) {
			string strDiff = strCommandName.Substring("NOTESDESIGNER".Length);
			if (this.nowCourseScope == (int)Difficulty.Total && strDiff != "") { // before COURSE:, with diff, set target difficulty's default
				ParseArg(strCommandName, strCommandParam, null, [strDiff], "enumDifficultyTypeSuffix_int", arg => {
					int diff = int.Parse(arg);
					if ((Difficulty)diff is not (>= 0 and < Difficulty.Total))
						throw new ArgumentOutOfRangeException(nameof(diff), diff, $"Value must be between 0 ({(Difficulty)0}) and {(int)(Difficulty.Total - 1)} ({Difficulty.Total - 1})");
					this.SongListCourseMetadata[diff].NOTESDESIGNER = strCommandParam;
				}) ;
			} else { // after COURSE:, ignore diff and apply to current difficulty
				foreach (var metadata in metadatas)
					metadata.NOTESDESIGNER = strCommandParam;
			}
		}
	}

	private void TryDanExamLoad(string input) {
		string[] strArray = input.Split(new char[] { ':' }, 2);
		string strCommandName = "";
		string strCommandParam = "";

		if (strArray.Length == 2) {
			strCommandName = strArray[0].Trim();
			strCommandParam = strArray[1].Trim();
		}

		try {
			this.tDanExamLoad(strCommandName, strCommandParam);
		} catch (Exception ex) {
			this.AddCommandError(strCommandName, strCommandParam, ex: ex);
		}
	}

	private void tDanExamLoad(string strCommandName, string strCommandParam) {
		// Adapt to EXAM until 7, optimise condition

		if (strCommandName.StartsWith("EXAM")) {
			int examNumber = 0;
			ParseArg(strCommandName, strCommandParam, null, [strCommandName.Substring(4)], "idxExamSuffix_int", arg => examNumber = int.Parse(arg) - 1);

			var splitExam = strCommandParam.Split(',');
			Exam.Type examType = 0;
			ParseArg(strCommandName, strCommandParam, splitExam, 0, "enumExamType_str", arg => examType = arg switch {
				"jp" => Exam.Type.JudgePerfect,
				"jg" => Exam.Type.JudgeGood,
				"jb" => Exam.Type.JudgeBad,
				"s" => Exam.Type.Score,
				"r" => Exam.Type.Roll,
				"h" => Exam.Type.Hit,
				"c" => Exam.Type.Combo,
				"a" => Exam.Type.Accuracy,
				"ja" => Exam.Type.JudgeADLIB,
				"jm" => Exam.Type.JudgeMine,
				"g" => Exam.Type.Gauge,
				_ => throw new ArgumentOutOfRangeException("strExamType", arg, "Out of recognized values (jp, jg, jb, s, r, h, c, a, ja, jm, g)"),
			});
			// check arguments regardless of whether the result is used
			int[] examValue = new int[2];
			ParseArg(strCommandName, strCommandParam, splitExam, 1, "valueRedPass_int", arg => examValue[0] = int.Parse(arg));
			ParseArg(strCommandName, strCommandParam, splitExam, 2, "valueGoldPass_int", arg => examValue[1] = int.Parse(arg));

			Exam.Range examRange = 0;
			ParseArg(strCommandName, strCommandParam, splitExam, 3, "enumRangeExam_str", arg => examRange = arg switch {
				"l" => Exam.Range.Less,
				"m" => Exam.Range.More,
				_ => throw new ArgumentOutOfRangeException("strExamRange", arg, "Out of recognized values (l, m)"),
			});

			if (!(examNumber >= 0 && examNumber < CExamInfo.cMaxExam)) {
				this.AddWarn($"[{strCommandName}] is ignored. Only EXAM{0 + 1} to EXAM{CExamInfo.cMaxExam} are used by the game.");
				return;
			}

			if (Dan_C[examNumber] == null)
				Dan_C[examNumber] = new Dan_C(examType, examValue, examRange);

			if (List_DanSongs.Count > 0)
				List_DanSongs[List_DanSongs.Count - 1].Dan_C[examNumber] = new Dan_C(examType, examValue, examRange);
		}
	}

	private void ParseBalloon(string strCommandName, string strCommandParam, bool isForCurrentPlaySide, int iBranch) {
		string[] strParams = strCommandParam.Split(',');
		if (strParams.Length > 0 && string.IsNullOrWhiteSpace(strParams[^1])) // empty list, or trailing comma (,) (not trimmed for headers)
			Array.Resize(ref strParams, strParams.Length - 1);

		var listTmp = new List<int>(strParams.Length);
		int nSuccesses = 0;
		int nFailures = 0;
		for (int n = 0; n < strParams.Length; n++) {
			int nHitCount;
			try {
				nHitCount = int.Parse(strParams[n]);
				++nSuccesses;
			} catch (Exception ex) {
				nHitCount = 5;
				this.AddArgError(strCommandName, (nFailures > 0) ? null : strCommandParam, n, "nHits_int", strParams[n], $"Defaulted it to {nHitCount} hits", ex);
				++nFailures;
			}

			listTmp.Add(nHitCount);
		}
		if (nFailures == 0 || nSuccesses > 0) {
			// Arguments are valid, update balloon list
			this.listBalloon_Branch[iBranch] = listTmp;
			this.listBalloon_Branch_defined[iBranch] = (byte)(isForCurrentPlaySide ? 2 : 1);
		}
	}

	// Parsing (file-)global and COURSE-global headers
	private void TryParseGlobalHeader(string InputText) {
		if (TokenizeCommand(InputText, out string command, out string commandArgumentFull, out string commandArgument)) {
			if (command == "#START") {
				if (this.nowCourseScope >= 0)
					this.bChartExists[this.nReferenceDifficulty] = true;
			} else if (command == "#BRANCHSTART") {
				//2015.08.18 kairera0467
				//本来はヘッダ命令ではありませんが、難易度ごとに違う項目なのでここで読み込ませます。
				//Lengthのチェックをされる前ににif文を入れています。
				if (this.nowCourseScope >= 0)
					this.SongListCourseMetadata[this.nReferenceDifficulty].bHasBranch = true;
			}
			return;
		}

		//やべー。先頭にコメント行あったらやばいやん。
		string[] strArray = InputText.Split(new char[] { ':' }, 2);
		string strCommandName = "";
		string strCommandParam = "";

		//まずは「:」でSplitして割り当てる。
		if (strArray.Length == 2) {
			strCommandName = strArray[0].Trim();
			strCommandParam = strArray[1].Trim();
		}

		try {
			this.ParseGlobalHeader(strCommandName, strCommandParam);
		} catch (NthArgError ex) {
			this.AddArgError(ex);
		} catch (Exception ex) {
			this.AddCommandError(strCommandName, strCommandParam, ex: ex);
		}
	}

	// group 1: decimal places, group 2: exponential
	private static readonly Regex DecimalPlaceRegex = new Regex(@"[+-]?\d*(?:\.(\d+))?(?:e([+-]?\d+))?", RegexOptions.IgnoreCase);

	private void ParseGlobalHeader(string strCommandName, string strCommandParam) {
		// Add file-/course-global scope custom headers to dictionary, including those having a set behaviour
		if (strCommandName.StartsWith(".")) {
			if (this.nowCourseScope == (int)Difficulty.Total) {
				// NOTE: Only includes custom headers that are before ANY COURSE: metadata
				this.GlobalCustomMetadata[strCommandName] = strCommandParam;
			} else {
				// NOTE: Doesn't include (file-)global scope headers, to access them use the appropriate Lua API accessor
				if (this.nowCourseScope >= 0)
					this.SongListCourseMetadata[this.nReferenceDifficulty].CustomMetadata[strCommandName] = strCommandParam;
			}
		}

		bool checkGlobalness(object? saved) {
			if (this.nowCourseScope == (int)Difficulty.Total || saved == null)
				return true;
			this.AddWarn($"ignoring an extra post-COURSE {strCommandName} header, argument: {strCommandParam}");
			return false;
		}

		//パラメータを分別、そこから割り当てていきます。
		if (strCommandName.Equals("TITLE")) {
			this.TITLE.SetString("default", strCommandParam);
		} else if (strCommandName.StartsWith("TITLE")) {
			string _lang = strCommandName.Substring(5).ToLowerInvariant();
			this.TITLE.SetString(_lang, strCommandParam);
		} else if (strCommandName.Equals("SUBTITLE")) {
			if (strCommandParam.StartsWith("--") || strCommandParam.StartsWith("++"))
				this.SUBTITLE.SetString("default", strCommandParam.Substring(2));
			else
				this.SUBTITLE.SetString("default", strCommandParam);
		} else if (strCommandName.StartsWith("SUBTITLE")) {
			string _lang = strCommandName.Substring(8).ToLowerInvariant();
			this.SUBTITLE.SetString(_lang, strCommandParam);
		} else if (strCommandName.Equals("PREIMAGE")) {
			if (checkGlobalness(this.PREIMAGE))
				this.PREIMAGE = strCommandParam;
		} else if (strCommandName.Equals("BPM")) {
			if (strCommandParam.Contains(","))
				strCommandParam = strCommandParam.Replace(',', '.');

			double dbBPM = 0;
			ParseArg(strCommandName, strCommandParam, "bpm_real", arg => ThrowIfNaNForTiming(dbBPM = arg.ParseReal()));
			this.BPM = dbBPM;
			this.BASEBPM = dbBPM;
			this.MinBPM = dbBPM;
			this.MaxBPM = dbBPM;
			this.dbNowBPM = dbBPM;
		} else if (strCommandName.Equals("WAVE")) {
			if (checkGlobalness(this.strBGM_PATH)) {
				if (this.listWAV.TryGetValue(idxListWAVWave1to, out var wavPrev))
					wavPrev.Dispose();

				if (string.IsNullOrEmpty(strCommandParam)) {
					this.strBGM_PATH = "";
					this.SongLoudnessMetadata = null;
					this.listWAV.Remove(idxListWAVWave1to);
				} else {
					this.strBGM_PATH = CDTXCompanionFileFinder.FindFileName(this.strFolderPath, strFileName, strCommandParam);
					//tbWave.Text = strCommandParam;
					if (this.listWAV != null) {
						// 2018-08-27 twopointzero - DO attempt to load (or queue scanning) loudness metadata here.
						//                           TJAP3 is either launching, enumerating songs, or is about to
						//                           begin playing a song. If metadata is available, we want it now.
						//                           If is not yet available then we wish to queue scanning.
						var absoluteBgmPath = Path.Combine(this.strFolderPath, this.strBGM_PATH);
						this.SongLoudnessMetadata = LoudnessMetadataScanner.LoadForAudioPath(absoluteBgmPath);

						var wav = new CWAV() {
							nInternalNumber = idxListWAVWave1to,
							nNotationTopNumber = idxListWAVWave1to,
							nChipSize = this.nInfiniteSIZE![idxListWAVWave1to],
							nPosition = this.nInfinitePAN![idxListWAVWave1to],
							SongVol = this.SongVol,
							SongLoudnessMetadata = this.SongLoudnessMetadata,
							strFileName = this.strBGM_PATH,
							strCommentText = "TJA BGM",
						};

						this.listWAV[idxListWAVWave1to] = wav;
					}
				}
			}
		} else if (strCommandName.Equals("OFFSET")) {
			ParseArg(strCommandName, strCommandParam, "secOffsetToMusic_real", arg => this.msOFFSET_Abs = (int)(arg.ParseReal() * 1000));
			this.isOFFSET_Negative = this.msOFFSET_Abs < 0 ? true : false;

			if (this.isOFFSET_Negative == true)
				this.msOFFSET_Abs = this.msOFFSET_Abs * -1; //OFFSETは秒を加算するので、必ず正の数にすること。
															//tbOFFSET.Text = strCommandParam;
		} else if (strCommandName.Equals("MOVIEOFFSET")) {
			ParseArg(strCommandName, strCommandParam, "secOffsetFromMusic_real", arg => this.msMOVIEOFFSET_Abs = (int)(arg.ParseReal() * 1000));
			this.isMOVIEOFFSET_Negative = this.msMOVIEOFFSET_Abs < 0 ? true : false;

			if (this.isMOVIEOFFSET_Negative == true)
				this.msMOVIEOFFSET_Abs = this.msMOVIEOFFSET_Abs * -1; //OFFSETは秒を加算するので、必ず正の数にすること。
																	  //tbOFFSET.Text = strCommandParam;
		} else if (strCommandName.Equals("GAUGEINCR")) {
			ParseArg(strCommandName, strCommandParam, "enumGaugeIncreaseMode_str", arg => GaugeIncreaseMode = arg.ToLower() switch {
				"floor" => GaugeIncreaseMode.Floor,
				"round" => GaugeIncreaseMode.Round,
				"ceiling" => GaugeIncreaseMode.Ceiling,
				"notfix" => GaugeIncreaseMode.NotFix,
				"normal" => GaugeIncreaseMode.Normal,
				_ => throw new ArgumentOutOfRangeException("strGaugeIncreaseMode", arg, "Out of recognized values (Floor, Round, Ceiling, Notfix, Normal)"),
			});
		} else if (strCommandName.Equals("SONGVOL")) {
			ParseArg(strCommandName, strCommandParam, "percentVol_int", arg => this.SongVol = int.Parse(arg).Clamp(CSound.MinimumSongVol, CSound.MaximumSongVol));

			foreach (var kvp in this.listWAV) {
				kvp.Value.SongVol = this.SongVol;
			}
		} else if (strCommandName.Equals("SEVOL")) {
			//tbSeVol.Text = strCommandParam;
			ParseArg(strCommandName, strCommandParam, "percentVol_int", arg => _ = int.Parse(arg));
		} else if (strCommandName.Equals("COURSE")) {
			//this.n参照中の難易度 = Convert.ToInt16( strCommandParam );
			this.nowCourseScope = -1;
			ParseArg(strCommandName, strCommandParam, "enumDifficultyType", arg => this.nowCourseScope = strConvertCourse(arg), $"Defaulted it to the inaccessible difficulty ({this.nowCourseScope})");
		} else if (strCommandName.Equals("HEADSCROLL")) {
			//新定義:初期スクロール速度設定(というよりこのシステムに合わせるには必須。)
			//どうしても一番最初に1小節挿入されるから、こうするしかなかったんだ___

			ParseArg(strCommandName, strCommandParam, "rate_real", arg => this.dbNowScroll = arg.ParseReal());
		} else if (strCommandName.Equals("GENRE")) {
			//2015.03.28 kairera0467
			//ジャンルの定義。DTXから入力もできるが、tjaからも入力できるようにする。
			//日本語名だと選曲画面でバグが出るので、そこもどうにかしていく予定。
			this.GENRE = strCommandParam;
		} else if (strCommandName.Equals("MAKER")) {
			this.MAKER = strCommandParam;
		} else if (strCommandName.Equals("EXPLICIT")) {
			ParseArg(strCommandName, strCommandParam, "boolExplicit_int", arg => this.EXPLICIT = int.Parse(arg) != 0);
		} else if (strCommandName.Equals("SELECTBG")) {
			this.SELECTBG = strCommandParam;
		} else if (strCommandName.Equals("SCENEPRESET")) {
			this.scenePresets = SplitComma(strCommandParam);
		} else if (strCommandName.Equals("DEMOSTART")) {
			//2015.04.10 kairera0467
			ParseArg(strCommandName, strCommandParam, "secSongSeek_real", arg => this.nDemoBGMOffset = (int)(arg.ParseReal() * 1000.0));
		} else if (strCommandName.Equals("BGMOVIE")) {
			//2016.02.02 kairera0467
			//背景動画の定義。DTXから入力もできるが、tjaからも入力できるようにする。
			if (checkGlobalness(this.strBGVIDEO_PATH)) {
				if (this.listVD!.TryGetValue(idxListVDBgMovie1to, out var vdPrev))
					vdPrev.Dispose();

				if (string.IsNullOrEmpty(strCommandParam)) {
					this.strBGVIDEO_PATH = "";
					this.listVD!.Remove(idxListVDBgMovie1to);
				} else {
					this.strBGVIDEO_PATH = CDTXCompanionFileFinder.FindFileName(this.strFolderPath, strFileName, strCommandParam);

					string strVideoFilename;
					if (!string.IsNullOrEmpty(this.PATH_WAV))
						strVideoFilename = this.PATH_WAV + this.strBGVIDEO_PATH;
					else
						strVideoFilename = this.strFolderPath + this.strBGVIDEO_PATH;

					try {
						// Only open the native (FFmpeg) video decoder when the chart is actually being loaded
						// for play. During metadata enumeration (bLoadChart == false) the decoder is never used
						// (tAVILoad is itself gated on bLoadChart) and would leak native memory, since the parsed
						// CTja is discarded without Dispose. Enumeration still records strBGVIDEO_PATH above.
						// Only the first player's chart shows videos, so the other players' charts open none.
						if (this.bLoadChart && this.nPlayerSide == 0 && !CVideoDecoder.LibraryDisabled)
							this.listVD[idxListVDBgMovie1to] = new CVideoDecoder(strVideoFilename);
					} catch (Exception e) {
						this.AddWarn($"{strCommandName}: Exception when generating decoder for video {strVideoFilename}: {e.Message}; continued", e);
						this.listVD!.Remove(idxListVDBgMovie1to);
					}
				}
					}
				} else if (strCommandName.StartsWith("BGA")) {
			//2016.02.02 kairera0467
			//背景動画の定義。DTXから入力もできるが、tjaからも入力できるようにする。
			var indexText = strCommandName.Remove(0, 3);
			var index = 2;
			ParseArg(strCommandName, strCommandParam, null, [indexText], "indexBGASuffix_2digits", arg => index = strConvertBGAIndex(arg) + idxListVDBga1to);

			if (this.listVD!.TryGetValue(index, out var vdPrev))
				vdPrev.Dispose();

			if (string.IsNullOrEmpty(strCommandParam)) {
				this.listVD!.Remove(index);
			} else {
				string videoPath = CDTXCompanionFileFinder.FindFileName(this.strFolderPath, strFileName, strCommandParam);
				string strVideoFilename;
				if (!string.IsNullOrEmpty(this.PATH_WAV))
					strVideoFilename = this.PATH_WAV + videoPath;
				else
					strVideoFilename = this.strFolderPath + videoPath;
				try {
					// As with BGMOVIE: only open the native decoder for actual play, not metadata enumeration.
					if (this.bLoadChart && this.nPlayerSide == 0 && !CVideoDecoder.LibraryDisabled)
						this.listVD[index] = new CVideoDecoder(strVideoFilename);
				} catch (Exception e) {
					this.AddWarn($"{strCommandName}: Exception when generating decoder for video {strVideoFilename}: {e.Message}; continued.", e);
					this.listVD!.Remove(index);
				}
			}
		} else if (strCommandName.Equals("BGIMAGE")) {
			//2016.02.02 kairera0467
			if (checkGlobalness(this.strBGIMAGE_PATH))
				this.strBGIMAGE_PATH = strCommandParam;
		} else if (strCommandName.Equals(".CUTSCENE_INTRO")) { // .CUTSCENE_INTRO:<path>,<repeat?>
			string[] args = SplitComma(strCommandParam);
			string path = !(0 < args.Length) ? "" : CDTXCompanionFileFinder.FindFileName(this.strFolderPath, strFileName, args[0]);

			if (string.IsNullOrEmpty(path)) {
				this.CutSceneIntro = null;
			} else {
				string fullPath;
				if (!string.IsNullOrEmpty(this.PATH_WAV))
					fullPath = this.PATH_WAV + path;
				else
					fullPath = this.strFolderPath + path;

				ECutSceneRepeatMode repeatMode = ECutSceneRepeatMode.FirstMet;
				if (1 < args.Length && !string.IsNullOrEmpty(args[1])) {
					this.TryArg(() => ParseArg(strCommandName, strCommandParam, args, 1, "enumRepeatMode_int",
						arg => repeatMode = strConvertCutSceneRepeatMode(arg),
						$"Defaulted it to {repeatMode} ({(int)repeatMode})"));
				}

				this.CutSceneIntro = new() {
					FullPath = fullPath,
					RepeatMode = repeatMode,
				};
			}
		} else if (strCommandName.Equals(".CUTSCENE_OUTRO")) { // .CUTSCENE_OUTRO:<path>,<clear status>,<scope>,<repeat?>,...
			List<CutSceneDef> outros = new();
			string[] args = SplitComma(strCommandParam);
			for (int iArg = 0; iArg < args.Length; iArg += 4) {
				this.TryArg(() => {
					string path = !(iArg + 0 < args.Length) ? "" : CDTXCompanionFileFinder.FindFileName(this.strFolderPath, strFileName, args[iArg + 0]);

					if (!string.IsNullOrEmpty(path)) {
						string fullPath;
						if (!string.IsNullOrEmpty(this.PATH_WAV))
							fullPath = this.PATH_WAV + path;
						else
							fullPath = this.strFolderPath + path;

						BestPlayRecords.EClearStatus clearRequirement = BestPlayRecords.EClearStatus.NONE;
						if (iArg + 1 < args.Length && !string.IsNullOrEmpty(args[iArg + 1])) {
							this.TryArg(() => ParseArg(strCommandName, strCommandParam, args, iArg + 1, $"enumClearStatus_int_{iArg / 4}",
								arg => clearRequirement = (BestPlayRecords.EClearStatus)int.Parse(arg),
								$"Defaulted it to {clearRequirement} ({(int)clearRequirement})"));
						}

						string requirementRange = "me";
						if (iArg + 2 < args.Length) {
							this.TryArg(() => ParseArg(strCommandName, strCommandParam, args, iArg + 2, $"enumRangeClearStatus_str_{iArg / 4}",
								arg => requirementRange = arg.Trim() switch {
									"l" or "le" or "e" or "m" or "d" or "me" => arg.Trim(),
									_ => throw new ArgumentOutOfRangeException("strRange", arg, "Out of recognized values (l, le, e, m, d, me)"),
								},
								$"Defaulted it to {requirementRange}"));
						}

						ECutSceneRepeatMode repeatMode = ECutSceneRepeatMode.FirstMet;
						if (iArg + 3 < args.Length && !string.IsNullOrEmpty(args[iArg + 3])) {
							this.TryArg(() => ParseArg(strCommandName, strCommandParam, args, iArg + 3, $"enumRepeatMode_int_{iArg / 4}",
								arg => repeatMode = strConvertCutSceneRepeatMode(arg),
								$"Defaulted it to {repeatMode} ({(int)repeatMode})"));
						}

						outros.Add(new() {
							FullPath = fullPath,
							ClearRequirement = clearRequirement,
							RequirementRange = requirementRange,
							RepeatMode = repeatMode,
						});
					}
				});
			}
			this.CutSceneOutros = outros;
		} else if (strCommandName.Equals("LYRICS") || strCommandName.Equals("LYRICFILE")) {
			if (checkGlobalness(this.IdxLyric2AtSongEnds)) {
				bool isLoadingLyrics = this.bLoadChart && OpenTaiko.ConfigIni.nPlayerCount < 4;
				List<STLYRIC> listLyrics = [];
				List<int> idxLyric2AtSongEnds = [];

				int nEntries = 0;
				string[] files = SplitComma(strCommandParam);
				if (files.Length > 0 && string.IsNullOrWhiteSpace(files[^1])) // empty list, or trailing comma (,) (not trimmed for headers)
					Array.Resize(ref files, files.Length - 1);

				List<bool> isLyricFileLoaded = Enumerable.Repeat(false, files.Length).ToList();
				for (int i = 0; i < files.Length; i++) {
					if (string.IsNullOrEmpty(files[i])) {
						idxLyric2AtSongEnds.Add(listLyrics.Count);
						continue;
					}

					++nEntries;
					this.TryArg(() => ParseArg(strCommandName, strCommandParam, files, i, "pathLyricFile",
						arg => {
							try {
								string filePath = this.strFolderPath + arg;
								void checkFileExist(string path) {
									if (!File.Exists(path))
										throw new FileNotFoundException("Lyric file not found", path);
								}

								if (filePath.ToLower().EndsWith(".vtt")) {
									if (!isLoadingLyrics)
										return;
									checkFileExist(filePath);
									new VTTParser().ParseVTTFile(listLyrics, filePath, 0);
								} else if (filePath.ToLower().EndsWith(".lrc")) {
									if (!isLoadingLyrics)
										return;
									checkFileExist(filePath);
									this.LyricFileParser(listLyrics, filePath);
								} else {
									this.AddArgError(strCommandName, strCommandParam, i, null, arg, $"Unknown lyric file extension");
									return;
								}
								isLyricFileLoaded[i] = true;
							} finally {
								idxLyric2AtSongEnds.Add(listLyrics.Count);
							}
						},
						"Disabled the lyrics for its corresponding song"));
				}

				this.listLyric2 = listLyrics;
				this.IdxLyric2AtSongEnds = idxLyric2AtSongEnds;
				this.usingLyricsFile = isLyricFileLoaded;
				this.bLyrics = (nEntries > 0);
			}
		} else if (strCommandName.Equals("COMPAT")) {
			ParseArg(strCommandName, strCommandParam, "enumCompat_str", arg => this.COMPAT = strConvertTjaCompat(arg));
		} else {
			var metadatas = (this.nowCourseScope == (int)Difficulty.Total) ? this.SongListCourseMetadata
				: (this.nowCourseScope >= 0) ? [this.SongListCourseMetadata[this.nReferenceDifficulty]]
				: [];
			this.ParseQueryableCourseMetadata(metadatas, strCommandName, strCommandParam);
		}
	}

	public static ECutSceneRepeatMode strConvertCutSceneRepeatMode(string arg) => int.Parse(arg) switch {
		< 0 => ECutSceneRepeatMode.UntilFirstUnmet,
		> 0 => ECutSceneRepeatMode.EverytimeMet,
		0 or _ => ECutSceneRepeatMode.FirstMet,
	};

	public static ETjaCompat strConvertTjaCompat(string strCompatMode) => strCompatMode.ToLower() switch {
		"jiro1" => ETjaCompat.Jiro1,
		"jiro2" => ETjaCompat.Jiro2,
		"tmg" => ETjaCompat.TMG,
		"tjap3" => ETjaCompat.TJAP3,
		"oos" => ETjaCompat.OOS,
		_ => throw new ArgumentOutOfRangeException(nameof(strCompatMode), strCompatMode, "Out of recognized values (Jiro1, Jiro2, Tmg, Tjap3, Oos)"),
	};

	/// <summary>
	/// 指定した文字が数値かを返すメソッド
	/// </summary>
	/// <param name="str"></param>
	/// <returns></returns>
	public bool bIsNumber(char Char) {
		if ((Char >= '0') && (Char <= '9'))
			return true;
		else
			return false;
	}

	public static int strConvertCourse(string strDiff) {
		//2016.08.24 kairera0467
		//正規表現を使っているため、easyでもEASYでもOK。

		// 小文字大文字区別しない正規表現で仮対応。 (AioiLight)
		// 相変わらず原始的なやり方だが、正常に動作した。
		strDiff = strDiff.Trim();
		string[] Matchptn = new string[7] { "easy", "normal", "hard", "oni", "edit", "tower", "dan" };
		for (int i = 0; i < Matchptn.Length; i++) {
			if (string.Equals(strDiff, Matchptn[i], StringComparison.InvariantCultureIgnoreCase)) {
				return i;
			}
		}

		if (int.TryParse(strDiff, out int iDiff) && (iDiff >= 0 && iDiff <= 6)) {
			return iDiff;
		}
		throw new ArgumentOutOfRangeException(nameof(strDiff), strDiff, "Out of recognized values (Easy (0), Normal (1), Hard (2), Oni (3), Edit (4), Tower (5), Dan (6))");
	}

	public static EGameType strConvertGameType(string strGameType) => strGameType.ToLower() switch {
		"bongo" or "konga" => EGameType.Konga,
		"taiko" => EGameType.Taiko,
		_ => throw new ArgumentOutOfRangeException(nameof(strGameType), strGameType, "Out of recognized values (Taiko, Bongo/Konga)"),
	};

	/// <summary>
	/// Lyricファイルのパースもどき
	/// 自力で作ったので、うまくパースしてくれないかも
	/// </summary>
	/// <param name="strFilePath">lrcファイルのパス</param>
	private void LyricFileParser(List<STLYRIC> lrclist, string strFilePath)//lrcファイルのパース用
	{
		string str = CJudgeTextEncoding.ReadTextFile(strFilePath)!;
		Regex timeRegex = new Regex(@"^(\[)(\d{2})(:)(\d{2})([:.])(\d{2})(\])", RegexOptions.Multiline | RegexOptions.Compiled);
		Regex timeRegexO = new Regex(@"^(\[)(\d{2})(:)(\d{2})(\])", RegexOptions.Multiline | RegexOptions.Compiled);
		List<long> list;
		using StringReader reader = new(str);
		for (string? line; (line = reader.ReadLine()) != null;) {
			list = new List<long>();
			if (!String.IsNullOrEmpty(line)) {
				if (line.StartsWith("[")) {
					Match timestring = timeRegex.Match(line), timestringO = timeRegexO.Match(line);
					while (timestringO.Success || timestring.Success) {
						long time;
						if (timestring.Success) {
							time = Int32.Parse(timestring.Groups[2].Value) * 60000 + Int32.Parse(timestring.Groups[4].Value) * 1000 + Int32.Parse(timestring.Groups[6].Value) * 10;
							line = line.Remove(0, 10);
						} else if (timestringO.Success) {
							time = Int32.Parse(timestringO.Groups[2].Value) * 60000 + Int32.Parse(timestringO.Groups[4].Value) * 1000;
							line = line.Remove(0, 7);
						} else
							break;
						list.Add(time);
						timestring = timeRegex.Match(line);
						timestringO = timeRegexO.Match(line);
					}

					for (int listindex = 0; listindex < list.Count; listindex++) {
						STLYRIC stlrc;
						stlrc.Text = line;
						stlrc.TextTex = this.pfLyricsFont?.DrawText(line, OpenTaiko.Skin.Game_Lyric_ForeColor, OpenTaiko.Skin.Game_Lyric_BackColor, null, 30);
						stlrc.Time = list[listindex];
						stlrc.index = lrclist.Count;
						lrclist.Add(stlrc);
					}
				}
			}
		}
	}


	/// <summary>
	/// 複素数のパースもどき
	/// </summary>
	private void tParsedComplexNumber(string strScroll, ref double[] dbScroll) {
		var cpx = strScroll.ParseComplex();
		dbScroll[0] = cpx[0];
		dbScroll[1] = cpx[1];
	}

	private void tSetSenotes() {
		#region[ list作成 ]
		//ひとまずチップだけのリストを作成しておく。
		List<CChip> listNoteOnlyList;
		listNoteOnlyList = new List<CChip>();

		foreach (CChip chip in this.listChip) {
			if (NotesManager.IsHittableNote(chip) && !NotesManager.IsRollEnd(chip)) {
				listNoteOnlyList.Add(chip);
			}
		}
		#endregion

		//時間判定は、「次のチップの発声時刻」から「現在(過去)のチップの発声時刻」で引く必要がある。
		//逆にしてしまうと計算がとてつもないことになるので注意。

		try {
			this.tSenotes_Core_V2(listNoteOnlyList, true);
		} catch (Exception ex) {
			Trace.TraceError(ex.ToString());
			Trace.TraceError("An exception occurred; continuing. (b67473e4-1930-44f1-b320-4ead5786e74c)");
		}

	}

	/// <summary>
	/// 譜面分岐がある場合はこちらを使う
	/// </summary>
	private void tSetSenotes_branch() {
		#region[ list作成 ]
		//ひとまずチップだけのリストを作成しておく。
		List<CChip>[] listNoteOnlyList_Branch = new[] { new List<CChip>(), new List<CChip>(), new List<CChip>() };

		foreach (CChip chip in this.listChip) {
			if (NotesManager.IsHittableNote(chip) && !NotesManager.IsRollEnd(chip)) {
				listNoteOnlyList_Branch[(int)chip.nBranch].Add(chip);
			}
		}
		#endregion

		//forで処理。
		for (int n = 0; n < listNoteOnlyList_Branch.Length; n++) {
			this.tSenotes_Core_V2(listNoteOnlyList_Branch[n], true);
		}

	}

	/// <summary>
	/// コア部分Ver2。TJAP2から移植しただけ。
	/// </summary>
	/// <param name="list音符のみのリスト"></param>
	private void tSenotes_Core_V2(List<CChip> listNoteOnlyList, bool ignoreSENote = false) {
		const int DATA = 3;
		int doco_count = 0;
		int[] sort = new int[7];
		double[] time = new double[7];
		double[] scroll = new double[7];
		double time_tmp;

		for (int i = 0; i < listNoteOnlyList.Count; i++) {
			for (int j = 0; j < 7; j++) {
				if (i + (j - 3) < 0) {
					sort[j] = -1;
					time[j] = -1000000000;
					scroll[j] = 1.0;
				} else if (i + (j - 3) >= listNoteOnlyList.Count) {
					sort[j] = -1;
					time[j] = 1000000000;
					scroll[j] = 1.0;
				} else {
					sort[j] = listNoteOnlyList[i + (j - 3)].nChannelNo;
					time[j] = listNoteOnlyList[i + (j - 3)].fBMSCROLLTime.Real;
					scroll[j] = listNoteOnlyList[i + (j - 3)].dbSCROLL.Real;
				}
			}
			time_tmp = time[DATA];
			for (int j = 0; j < 7; j++) {
				time[j] = (time[j] - time_tmp) * scroll[j];
				if (time[j] < 0) time[j] *= -1;
			}

			if (ignoreSENote && listNoteOnlyList[i].IsFixedSENote) continue;

			switch (listNoteOnlyList[i].nChannelNo) {
				case 0x11:

					//（左2より離れている｜）_右2_右ドン_右右4_右右ドン…
					if ((time[DATA - 1] > 2/* || (sort[DATA-1] != 1 && time[DATA-1] >= 2 && time[DATA-2] >= 4 && time[DATA-3] <= 5)*/) && time[DATA + 1] == 2 && sort[DATA + 1] == 1 && time[DATA + 2] == 4 && sort[DATA + 2] == 0x11 && time[DATA + 3] == 6 && sort[DATA + 3] == 0x11) {
						listNoteOnlyList[i].nSenote = 1;
						doco_count = 1;
						break;
					}
					//ドコドコ中_左2_右2_右ドン
					else if (doco_count != 0 && time[DATA - 1] == 2 && time[DATA + 1] == 2 && (sort[DATA + 1] == 0x11 || sort[DATA + 1] == 0x11)) {
						if (doco_count % 2 == 0)
							listNoteOnlyList[i].nSenote = 1;
						else
							listNoteOnlyList[i].nSenote = 2;
						doco_count++;
						break;
					} else {
						doco_count = 0;
					}

					//8分ドコドン
					if ((time[DATA - 2] >= 4.1 && time[DATA - 1] == 2 && time[DATA + 1] == 2 && time[DATA + 2] >= 4.1) && (sort[DATA - 1] == 0x11 && sort[DATA + 1] == 0x11)) {
						if (listNoteOnlyList[i].dbBPM >= 120.0) {
							listNoteOnlyList[i - 1].nSenote = 1;
							listNoteOnlyList[i].nSenote = 2;
							listNoteOnlyList[i + 1].nSenote = 0;
							break;
						} else if (listNoteOnlyList[i].dbBPM < 120.0) {
							listNoteOnlyList[i - 1].nSenote = 0;
							listNoteOnlyList[i].nSenote = 0;
							listNoteOnlyList[i + 1].nSenote = 0;
							break;
						}
					}

					//BPM120以下のみ
					//8分間隔の「ドドド」→「ドンドンドン」

					if (time[DATA - 1] >= 2 && time[DATA + 1] >= 2) {
						if (listNoteOnlyList[i].dbBPM < 120.0) {
							listNoteOnlyList[i].nSenote = 0;
							break;
						}
					}

					//ドコドコドン
					if (time[DATA - 3] >= 3.4 && time[DATA - 2] == 2 && time[DATA - 1] == 1 && time[DATA + 1] == 1 && time[DATA + 2] == 2 && time[DATA + 3] >= 3.4 && sort[DATA - 2] == 0x11 && sort[DATA - 1] == 0x11 && sort[DATA + 1] == 0x11 && sort[DATA + 2] == 0x11) {
						listNoteOnlyList[i - 2].nSenote = 1;
						listNoteOnlyList[i - 1].nSenote = 2;
						listNoteOnlyList[i + 0].nSenote = 1;
						listNoteOnlyList[i + 1].nSenote = 2;
						listNoteOnlyList[i + 2].nSenote = 0;
						i += 2;
						//break;
					}
					//ドコドン
					else if (time[DATA - 2] >= 2.4 && time[DATA - 1] == 1 && time[DATA + 1] == 1 && time[DATA + 2] >= 2.4 && sort[DATA - 1] == 0x11 && sort[DATA + 1] == 0x11) {
						listNoteOnlyList[i].nSenote = 2;
					}
					//右の音符が2以上離れている
					else if (time[DATA + 1] > 2) {
						listNoteOnlyList[i].nSenote = 0;
					}
					//右の音符が1.4以上_左の音符が1.4以内
					else if (time[DATA + 1] >= 1.4 && time[DATA - 1] <= 1.4) {
						listNoteOnlyList[i].nSenote = 0;
					}
					//右の音符が2以上_右右の音符が3以内
					else if (time[DATA + 1] >= 2 && time[DATA + 2] <= 3) {
						listNoteOnlyList[i].nSenote = 0;
					}
					//右の音符が2以上_大音符
					else if (time[DATA + 1] >= 2 && (sort[DATA + 1] == 0x13 || sort[DATA + 1] == 0x14)) {
						listNoteOnlyList[i].nSenote = 0;
					} else {
						listNoteOnlyList[i].nSenote = 1;
					}
					break;
				case 0x12:
					doco_count = 0;

					//BPM120以下のみ
					//8分間隔の「ドドド」→「ドンドンドン」
					if (time[DATA - 1] == 2 && time[DATA + 1] == 2) {
						if (listNoteOnlyList[i - 1].dbBPM < 120.0 && listNoteOnlyList[i].dbBPM < 120.0 && listNoteOnlyList[i + 1].dbBPM < 120.0) {
							listNoteOnlyList[i].nSenote = 3;
							break;
						}
					}

					//右の音符が2以上離れている
					if (time[DATA + 1] > 2) {
						listNoteOnlyList[i].nSenote = 3;
					}
					//右の音符が1.4以上_左の音符が1.4以内
					else if (time[DATA + 1] >= 1.4 && time[DATA - 1] <= 1.4) {
						listNoteOnlyList[i].nSenote = 3;
					}
					//右の音符が2以上_右右の音符が3以内
					else if (time[DATA + 1] >= 2 && time[DATA + 2] <= 3) {
						listNoteOnlyList[i].nSenote = 3;
					}
					//右の音符が2以上_大音符
					else if (time[DATA + 1] >= 2 && (sort[DATA + 1] == 0x13 || sort[DATA + 1] == 0x14)) {
						listNoteOnlyList[i].nSenote = 3;
					} else {
						listNoteOnlyList[i].nSenote = 4;
					}
					break;
				default:
					doco_count = 0;
					break;
			}
		}
	}

	/// <summary>
	/// サウンドミキサーにサウンドを登録_削除する時刻を事前に算出する
	/// </summary>
	public void PlanToAddMixerChannel() {
		if (OpenTaiko.SoundManager.GetCurrentSoundDeviceType() == "DirectSound") // DShowでの再生の場合はミキシング負荷が高くないため、
		{                                                                       // チップのライフタイム管理を行わない
			return;
		}

		List<CChip> listAddMixerChannel = new List<CChip>(128); ;
		List<CChip> listRemoveMixerChannel = new List<CChip>(128);
		List<CChip> listRemoveTiming = new List<CChip>(128);

		foreach (CChip pChip in listChip) {
			switch (pChip.nChannelNo) {
				// BGM, 演奏チャネル, 不可視サウンド, フィルインサウンド, 空打ち音はミキサー管理の対象
				// BGM:
				case 0x01:
					// Dr演奏チャネル
					//case 0x11:	case 0x12:	case 0x13:	case 0x14:	case 0x15:	case 0x16:	case 0x17:	case 0x18:	case 0x19:	case 0x1A:  case 0x1B:  case 0x1C:
					// Gt演奏チャネル
					//case 0x20:	case 0x21:	case 0x22:	case 0x23:	case 0x24:	case 0x25:	case 0x26:	case 0x27:	case 0x28:
					// Bs演奏チャネル
					//case 0xA0:	case 0xA1:	case 0xA2:	case 0xA3:	case 0xA4:	case 0xA5:	case 0xA6:	case 0xA7:	case 0xA8:
					// Dr不可視チップ
					//case 0x31:	case 0x32:	case 0x33:	case 0x34:	case 0x35:	case 0x36:	case 0x37:
					//case 0x38:	case 0x39:	case 0x3A:
					// Dr/Gt/Bs空打ち
					//case 0xB1:	case 0xB2:	case 0xB3:	case 0xB4:	case 0xB5:	case 0xB6:	case 0xB7:	case 0xB8:
					//case 0xB9:	case 0xBA:	case 0xBB:	case 0xBC:
					// フィルインサウンド
					//case 0x1F:	case 0x2F:	case 0xAF:
					// 自動演奏チップ
					//case 0x61:	case 0x62:	case 0x63:	case 0x64:	case 0x65:	case 0x66:	case 0x67:	case 0x68:	case 0x69:
					//case 0x70:	case 0x71:	case 0x72:	case 0x73:	case 0x74:	case 0x75:	case 0x76:	case 0x77:	case 0x78:	case 0x79:
					//case 0x80:	case 0x81:	case 0x82:	case 0x83:	case 0x84:	case 0x85:	case 0x86:	case 0x87:	case 0x88:	case 0x89:
					//case 0x90:	case 0x91:	case 0x92:

					#region [ 発音1秒前のタイミングを算出 ]
					int nSoundPrevMarginms = 1000, nSoundAfterMarginms = 800; {
						int ch = pChip.nChannelNo >> 4;
						if (ch == 0x02 || ch == 0x0A) {
							nSoundPrevMarginms = 800;
							nSoundPrevMarginms = 500;
						}
						if (ch == 0x06 || ch == 0x07 || ch == 0x08 || ch == 0x09) {
							nSoundPrevMarginms = 200;
							nSoundPrevMarginms = 500;
						}
					}
					#endregion
					#region [ 発音1秒前のタイミングを算出 ]
					double msAddMixerTime = 0;
					int nAddMixerPosition = 0;
					tSoundTimemsSoundPosGet(pChip.dbSoundTimems - nSoundPrevMarginms, out msAddMixerTime, out nAddMixerPosition);

					CChip c_AddMixer = new CChip() {
						nChannelNo = 0xDA,
						IsEndedBranching = true,
						nIntValue = pChip.nIntValue,
						nIntValue_InternalNumber = pChip.nIntValue_InternalNumber,
						dbSoundTimems = msAddMixerTime,
						nSoundPos = nAddMixerPosition,
						bPlayEndAfterPlaybackContinuesChip = false
					};
					listAddMixerChannel.Add(c_AddMixer);
					#endregion

					int duration = 0;
					if (listWAV.TryGetValue(pChip.nIntValue_InternalNumber, out CTja.CWAV? wc)) {
						duration = wc.rSound[0]?.TotalPlayTime ?? 0;
					}
					double msNewRemoveMixerTime;
					int nNewRemoveMixerPosition;
					tSoundTimemsSoundPosGet(pChip.dbSoundTimems + duration + nSoundAfterMarginms, out msNewRemoveMixerTime, out nNewRemoveMixerPosition);
					if (msNewRemoveMixerTime < pChip.dbSoundTimems + duration)   // 曲の最後でサウンドが切れるような場合は
					{
						CChip c_AddMixer_noremove = c_AddMixer;
						c_AddMixer_noremove.bPlayEndAfterPlaybackContinuesChip = true;
						listAddMixerChannel[listAddMixerChannel.Count - 1] = c_AddMixer_noremove;
						break;
					}

					#region [ 発音終了2秒後にmixerから削除するが、その前に再発音することになるのかを確認(再発音ならmixer削除タイミングを延期) ]
					int argInt = pChip.nIntValue_InternalNumber;
					int index = listRemoveTiming.FindIndex(cchip => cchip.nIntValue_InternalNumber == argInt);
					if (index >= 0)                                                 // 過去に同じチップで発音中のものが見つかった場合
					{                                                                   // 過去の発音のmixer削除を確定させるか、延期するかの2択。
						var msOldRemoveMixerTime = listRemoveTiming[index].dbSoundTimems;
						int nOldRemoveMixerPosition = listRemoveTiming[index].nSoundPos;

						if (pChip.dbSoundTimems - nSoundPrevMarginms <= msOldRemoveMixerTime)  // mixer削除前に、同じ音の再発音がある場合は、
						{                                                                   // mixer削除時刻を遅延させる(if-else後に行う)
																							//Debug.WriteLine( "remove TAIL of listAddMixerChannel. TAIL INDEX=" + listAddMixerChannel.Count );
																							//DebugOut_CChipList( listAddMixerChannel );
							listAddMixerChannel.RemoveAt(listAddMixerChannel.Count - 1);    // また、同じチップ音の「mixerへの再追加」は削除する
																							//Debug.WriteLine( "removed result:" );
																							//DebugOut_CChipList( listAddMixerChannel );
						} else                                                            // 逆に、時間軸上、mixer削除後に再発音するような流れの場合は
						{
							listRemoveMixerChannel.Add(listRemoveTiming[index]);    // mixer削除を確定させる
																					//Debug.WriteLine( "listRemoveMixerChannel:" );
																					//DebugOut_CChipList( listRemoveMixerChannel );
																					//listRemoveTiming.RemoveAt( index );
						}
						CChip c = new CChip()                                           // mixer削除時刻を更新(遅延)する
						{
							nChannelNo = 0xDB,
							IsEndedBranching = true,
							nIntValue = listRemoveTiming[index].nIntValue,
							nIntValue_InternalNumber = listRemoveTiming[index].nIntValue_InternalNumber,
							dbSoundTimems = msNewRemoveMixerTime,
							nSoundPos = nNewRemoveMixerPosition
						};
						listRemoveTiming[index] = c;
					} else                                                                // 過去に同じチップを発音していないor
					{                                                                   // 発音していたが既にmixer削除確定していたなら
						CChip c = new CChip()                                           // 新しくmixer削除候補として追加する
						{
							nChannelNo = 0xDB,
							IsEndedBranching = true,
							nIntValue = pChip.nIntValue,
							nIntValue_InternalNumber = pChip.nIntValue_InternalNumber,
							dbSoundTimems = msNewRemoveMixerTime,
							nSoundPos = nNewRemoveMixerPosition
						};
						listRemoveTiming.Add(c);
					}
					#endregion
					break;
			}
		}

		this.listChip.EnsureCapacity(this.listChip.Count + listAddMixerChannel.Count + listRemoveMixerChannel.Count + listRemoveTiming.Count);
		foreach (var chip in listAddMixerChannel.Concat(listRemoveMixerChannel).Concat(listRemoveTiming)) {
			chip.idxDefine = this.listChip.Count;
			this.listChip.Add(chip);
		}
		listChip.Sort();
	}
	private void DebugOut_CChipList(List<CChip> c) {
		for (int i = 0; i < c.Count; i++) {
			Debug.WriteLine(i + ": ch=" + c[i].nChannelNo.ToString("x2") + ", WAV番号=" + c[i].nIntValue + ", time=" + c[i].dbSoundTimems);
		}
	}
	private bool tSoundTimemsSoundPosGet(double nDesiredSoundTimems, out double nNewSoundTimems, out int nNewSoundPos) {
		// 発声時刻msから発声位置を逆算することはできないため、近似計算する。
		// 具体的には、希望発声位置前後の2つのチップの発声位置の中間を取る。

		int index_min = int.MaxValue, index_max = int.MaxValue;
		for (int i = 0; i < listChip.Count; i++)        // 希望発声位置前後の「前」の方のチップを検索
		{
			var dbSoundTimems = listChip[i].dbSoundTimems;
			if (dbSoundTimems >= nDesiredSoundTimems) {
				if (dbSoundTimems > nDesiredSoundTimems)
					--i; // is max chip
				index_min = i;
				index_max = i + 1;
				break;
			}
		}
		CChip? chip_min = listChip.ElementAtOrDefault(index_min);
		if (index_min < 0 || chip_min?.dbSoundTimems < nDesiredSoundTimems) { // not on chip nor exceeding end
			nNewSoundTimems = nDesiredSoundTimems;
			nNewSoundPos = chip_min?.nSoundPos ?? 0;
			return true;
		}

		bool isOutOfBound = (index_min >= listChip.Count); // 希望発声時刻に至らずに曲が終了してしまう場合
		if (index_max >= listChip.Count) {
			// listの最終項目の時刻をそのまま使用する
			//___のではダメ。BGMが尻切れになる。
			// そこで、listの最終項目の発声時刻msと発生位置から、希望発声時刻に相当する希望発声位置を比例計算して求める。
			index_min = index_max = listChip.Count - 1;
		}
		nNewSoundTimems = (listChip[index_max].dbSoundTimems + listChip[index_min].dbSoundTimems) / 2;
		nNewSoundPos = (listChip[index_max].nSoundPos + listChip[index_min].nSoundPos) / 2;
		return !isOutOfBound;
	}

	// CActivity 実装
	private CCachedFontRenderer? pfLyricsFont;
	public override void Activate() => Activate(loadChart: false);
	public void Activate(bool loadChart) {
		this.bLoadChart |= loadChart;
		if (this.bLoadChart) {
			//まさかこれが原因で曲の読み込みが停止するとは思わなかった...
			//どういうことかというとスキンを読み込むときに...いや厳密には
			//RefreshSkinを呼び出した後一回Disposeしてnullにして解放(その後にまたインスタンスを作成する)するんだけど
			//その時にここでTJAPlayer3.Skinを参照して例外が出ていたんだ....
			//いやいや! なんでTJAPlayer3.Skinをnullにした瞬間に参照されるんだ!と思った方もいるかもしれないですが
			//実は曲の読み込みはマルチスレッドで実行されているのでnullにした瞬間に参照される可能性も十分にある
			//それならアプリが終了するんじゃないかと思ったのだけどtryを使ってい曲の読み込みを続行していた...
			//いやーマルチスレッドって難しいね!
			// Skin can be null here (the skin-reload race described above, and headless test runs):
			// skip the lyric font then; normal loads create it as before.
			if (OpenTaiko.Skin != null) {
				this.pfLyricsFont = HPrivateFastFont.tInstantiateLyricFont(OpenTaiko.Skin.Game_Lyric_FontSize);
			}
		}
		this.listWAV = new Dictionary<int, CWAV>();
		this.listBPM = new();
		this.listJPOSSCROLL = new List<CJPOSSCROLL>();
		this.listVD = new Dictionary<int, CVideoDecoder>();
		this.listChip = new List<CChip>();
		this.listChip_Branch = new List<CChip>[3];
		this.listChip_Branch[0] = new List<CChip>();
		this.listChip_Branch[1] = new List<CChip>();
		this.listChip_Branch[2] = new List<CChip>();
		this.listBarLineChip = new List<CChip>();
		this.listNoteChip = new List<CChip>();
		this.listBalloon_Branch = Enumerable.Range(0, 4).Select(x => new List<int>()).ToArray();
		this.listBRANCH = new List<CChip>();
		this.listLyric = new List<SKBitmap>();
		this.listLyric2 = new List<STLYRIC>();
		this.List_DanSongs = new List<DanSongs>();
		this.listObj = new Dictionary<string, CSongObject>();
		this.listTextures = new Dictionary<string, CTexture?>();
		this.listOriginalTextures = new Dictionary<string, CTexture>();
		this.currentObjAnimations = new Dictionary<string, CChip>();

		this.CutSceneIntro = null;
		this.CutSceneOutros = [];

		base.Activate();
	}
	public override void DeActivate() {
		if (this.listWAV != null) {
			foreach (CWAV cwav in this.listWAV.Values) {
				cwav.Dispose();
			}
			this.listWAV.Clear();
		}
		if (this.listVD != null) {
			foreach (CVideoDecoder cvd in this.listVD.Values) {
				cvd.Dispose();
			}
			this.listVD.Clear();
		}
		this.listBPM?.Clear();
		this.listJPOSSCROLL?.Clear();
		this.List_DanSongs?.Clear();
		this.listChip?.Clear();
		this.listBarLineChip?.Clear();
		this.listNoteChip?.Clear();
		this.listBRANCH?.Clear();

		foreach (var listBalloon in this.listBalloon_Branch)
			listBalloon?.Clear();

		this.listLyric?.Clear();
		this.listLyric2?.Clear();
		this.IdxLyric2AtSongEnds?.Clear();

		if (this.listObj != null) {
			foreach (KeyValuePair<string, CSongObject> pair in this.listObj) {
				pair.Value.tDispose();
			}
			this.listObj.Clear();
		}

		if (this.listOriginalTextures != null) {
			foreach (KeyValuePair<string, CTexture> pair in this.listOriginalTextures) {
				string txPath = pair.Key;
				CTexture originalTx = pair.Value;
				OpenTaiko.Tx.trackedTextures.TryGetValue(txPath, out CTexture? oldTx);

				if (oldTx != originalTx) {
					oldTx!.UpdateTexture(originalTx, originalTx.szImageSize.Width, originalTx.szImageSize.Height);
				}
			}
			this.listOriginalTextures.Clear();
		}

		if (this.listTextures != null) {
			foreach (KeyValuePair<string, CTexture?> pair in this.listTextures) {
				pair.Value!.Dispose();
			}
			this.listTextures.Clear();
		}

		base.DeActivate();
	}
	public override void CreateManagedResource() {
		if (!base.IsDeActivated) {
			this.tAVILoad();
			base.CreateManagedResource();
		}
	}
	public override void ReleaseManagedResource() {
		if (!base.IsDeActivated) {
			if (this.listVD != null) {
				foreach (CVideoDecoder cvd in this.listVD.Values) {
					cvd.Dispose();
				}
				this.listVD = null;
			}
			OpenTaiko.tDisposeSafely(ref this.pfLyricsFont);
			base.ReleaseManagedResource();
		}
	}

	// その他

	#region [ private ]
	private Stack<bool> bStackSkipIfToEndif = null!;


	private int nPolyphonicSounds = 4;                          // #28228 2012.5.1 yyagi

	private const int idxListWAVWave1to = 1; // wav list index 1 is for WAVE:
	private int nInternalNumberWAV1to = idxListWAVWave1to + 1;
	private int[]? nInfiniteBPM = new int[36 * 36];
	private int[]? nInfinitePAN = new int[36 * 36];
	private int[]? nInfiniteSIZE = new int[36 * 36];
	private int[]? nInfiniteWAV = new int[36 * 36];
	private int[] nRESULTIMAGEPriority = new int[7];
	private int[] nRESULTMOVIEPriority = new int[7];
	private int[] nRESULTSOUNDPriority = new int[7];

	private CChip? currentCamVMoveChip;
	private CChip? currentCamHMoveChip;
	private CChip? currentCamRotateChip;
	private CChip? currentCamZoomChip;
	private CChip? currentCamVScaleChip;
	private CChip? currentCamHScaleChip;

	private Dictionary<string, CChip> currentObjAnimations = null!;

	/// <summary>
	/// 音源再生前の空白を追加するメソッド。
	/// </summary>
	private void AddPreBakedMusicPreTimeMs() {
		this.dbNowTime += OpenTaiko.ConfigIni.MusicPreTimeMs;
		this.AdvanceBMScrollTime(OpenTaiko.ConfigIni.MusicPreTimeMs);
		this.isAfterLastBpmPoint = true;
	}
	//-----------------
	#endregion

	// Time coordination converters

	// DefTime is the time relative to the initial measure of the first song.
	// RawTjaTime is time for chip.n発声時刻ms just before the post-processing of tja.t入力_V4().
	// * RawTjaTime is DefTime with additional initial padding time
	// MusicPreTimeMs is pre-baked to only Dan
	public double DefTimeToRawTjaTime(double msTime)
		=> (this.nReferenceDifficulty != (int)Difficulty.Dan) ? msTime
			: msTime + OpenTaiko.ConfigIni.MusicPreTimeMs;
	public double RawTjaTimeToDefTime(double msTime)
		=> (this.nReferenceDifficulty != (int)Difficulty.Dan) ? msTime
			: msTime - OpenTaiko.ConfigIni.MusicPreTimeMs;

	// TjaTime is the time for chip.n発声時刻ms after the post-processing of tja.t入力_V4().
	// * For positive msOFFSET, all and only music-time-relative events are delayed by msOFFSET_Abs.
	// * For negative msOFFSET, all and only note-time-relative events are delayed by msOFFSET_Abs.
	public double RawTjaTimeToTjaTimeMusic(double msTime)
		=> msTime + (!this.isOFFSET_Negative ? this.msOFFSET_Abs : 0);
	public double TjaTimeToRawTjaTimeMusic(double msTime)
		=> msTime - (!this.isOFFSET_Negative ? this.msOFFSET_Abs : 0);
	public double RawTjaTimeToTjaTimeNote(double msTime)
		=> msTime + (this.isOFFSET_Negative ? this.msOFFSET_Abs : 0);
	public double TjaTimeToRawTjaTimeNote(double msTime)
		=> msTime - (this.isOFFSET_Negative ? this.msOFFSET_Abs : 0);

	// GameTime is the real elapsed time of gameplay.
	// SongPlaybackSpeed scales the GameTime into the corresponding TjaTime
	// MusicPreTimeMs is applied in real time to non-Dan
	public double GameTimeToTjaTime(double msTime)
		=> GameDurationToTjaDuration((this.nReferenceDifficulty == (int)Difficulty.Dan) ?
			msTime
			: msTime - OpenTaiko.ConfigIni.MusicPreTimeMs);
	public double TjaTimeToGameTime(double msTime) {
		msTime = TjaDurationToGameDuration(msTime);
		return (this.nReferenceDifficulty == (int)Difficulty.Dan) ? msTime
			: msTime + OpenTaiko.ConfigIni.MusicPreTimeMs;
	}

	// GameDuration is time duration per beat.
	// These converters are unit-independent.
	public static double GameDurationToTjaDuration(double duration)
		=> duration * OpenTaiko.ConfigIni.SongPlaybackSpeed;
	public static double TjaDurationToGameDuration(double duration)
		=> duration / OpenTaiko.ConfigIni.SongPlaybackSpeed;

	public static CConfigIni.CTimingZones GameDurationToTjaDuration(CConfigIni.CTimingZones zone) => new(
		(int)GameDurationToTjaDuration(zone.nGoodZone),
		(int)GameDurationToTjaDuration(zone.nOkZone),
		(int)GameDurationToTjaDuration(zone.nBadZone));

	// BeatSpeed (including BPM) is the reciprocal of time duration per beat.
	public static double GameBeatSpeedToTjaBeatSpeed(double beatSpeed)
		=> beatSpeed / OpenTaiko.ConfigIni.SongPlaybackSpeed;
	public static double TjaBeatSpeedToGameBeatSpeed(double beatSpeed)
		=> beatSpeed * OpenTaiko.ConfigIni.SongPlaybackSpeed;

	public int GetListChipIndexOfMeasure(int iMeasure1to, ECourse? branch = null) {
		for (int i = 0; i < this.listChip.Count; i++) {
			CChip pChip = this.listChip[i];
			if (((iMeasure1to == 0) ? // initial song position
				pChip.dbSoundTimems >= 0
				: (pChip.nChannelNo == 0x50 && pChip.nIntValue_InternalNumber == iMeasure1to)
				&& (branch == null || pChip.IsForBranch(branch.Value)))
				) {
				return i;
			}
		}
		return 0; // 対象小節が存在しないなら、最初から再生
	}

	public void UpdateScrolledChipPosition(CChip chip, CBPM nowBpmPoint, double msTjaNowTime, Complex th16NowBeat, double scrollRate) {
		CChip velocityRefChip = NotesManager.GetVelocityRefChip(chip, this.COMPAT);
		if (velocityRefChip.eScrollMode is EScrollMode.BMScroll or EScrollMode.HBScroll
			&& (nowBpmPoint.point_type & EBPMPointType.DelayStop) == EBPMPointType.DelayStop
			) {
			msTjaNowTime = this.RawTjaTimeToTjaTimeNote(nowBpmPoint.bpm_change_time);
		}

		double msDTime = chip.dbSoundTimems - msTjaNowTime;
		var th16DBeat = chip.fBMSCROLLTime - th16NowBeat;
		if (this.COMPAT is ETjaCompat.Jiro1) {
			th16DBeat += chip.bpmPoint!.th16BeatDrift;
		}

		chip.bShowSudden = (!(velocityRefChip.IsSuddenHideRoll && NotesManager.IsGenericRoll(chip))
			&& (msTjaNowTime >= velocityRefChip.dbSoundTimems - velocityRefChip.msShowOffset));

		double msDTimeMove = msDTime;
		Complex th16DBeatMove = th16DBeat;
		bool isPreMove = NotesManager.IsHittableNote(chip) && msTjaNowTime < velocityRefChip.dbSoundTimems - velocityRefChip.msMoveOffset;
		if (isPreMove) {
			msDTimeMove = velocityRefChip.msMoveOffset + (chip.dbSoundTimems - velocityRefChip.dbSoundTimems);
			th16DBeatMove = velocityRefChip.th16DBeatPreMove + (chip.fBMSCROLLTime - velocityRefChip.fBMSCROLLTime);
		}
		
		bool forceNMScroll = this.GetScrolledChipForceNMScroll(velocityRefChip, nowBpmPoint, msTjaNowTime);
		EScrollMode scrollModeForced = forceNMScroll ? EScrollMode.Normal : velocityRefChip.eScrollMode;

		var scrollSpeed = ((scrollModeForced == EScrollMode.BMScroll) ? 1.0 : velocityRefChip.dbSCROLL) * scrollRate;
		var (dx, dy) = NotesManager.GetNoteXY(msDTimeMove, th16DBeatMove, velocityRefChip.dbBPM, scrollSpeed, scrollModeForced);

		// In TJAP3, #SUDDEN only affects horizontal scroll
		if (isPreMove && this.COMPAT is (ETjaCompat.TJAP3 or ETjaCompat.OOS))
			dy = NotesManager.GetNoteXY(msDTime, th16DBeat, velocityRefChip.dbBPM, scrollSpeed, scrollModeForced).y;

		(dx, dy) = this.ApplyNoteXYDirection(chip, dx, dy);

		chip.nHorizontalChipDistance = (int)dx;
		chip.nVerticalChipDistance = (int)dy;
	}

	public (double x, double y) ApplyNoteXYDirection(CChip chip, double dx, double dy) {
		if (this.COMPAT is ETjaCompat.TJAP3 && NotesManager.IsGenericRoll(chip))
			dy = 0; // TJAPlayer3 behavior: rolls never had vertical component
		else if (this.COMPAT is not (ETjaCompat.TJAP3 or ETjaCompat.OOS))
			dy = -dy; // the imaginary axis points up (screen -y), contrary to TJAP3/OOS behavior - points down (screen +y)

		// TJAP3 behavior: bar lines and roll-type notes are not affected by #DIRECTION		
		if (!(this.COMPAT == ETjaCompat.TJAP3 && (chip.nChannelNo == 0x50 || NotesManager.IsGenericRoll(chip)))) {
			var dyOrig = dy;
			(dx, dy) = chip.nScrollDirection switch {
				1 => (0, -dx), // ↓
				2 => (0, dx), // ↑
				3 => (dx, -dx), // ↙
				4 => (dx, +dx), // ↖
				5 => (-dx, 0), // →
				6 => (-dx, -dx), // ↘
				7 => (-dx, dx), // ↗
				0 or _ => (dx, dy), // ←
			};
			if (this.COMPAT is ETjaCompat.TJAP3 or ETjaCompat.OOS && dyOrig != 0) // TJAP3 behavior: vertical scrolling of non-real `#SCROLL` is kept
				dy = dyOrig;
		}

		return (dx, dy);
	}

	public bool GetScrolledChipForceNMScroll(CChip chip, CBPM bpmPointNow, double msTjaNowTime) {
		if (this.COMPAT is not (ETjaCompat.Jiro1 or ETjaCompat.TMG))
			return false;

		// TaikoJiro 1 behavior: HB/BMScroll Scrolled objects during delay do not move, including those forced to NMScroll
		if ((bpmPointNow.point_type & EBPMPointType.DelayStop) == EBPMPointType.DelayStop) {
			return this.TjaTimeToRawTjaTimeNote(chip.dbSoundTimems) <= bpmPointNow.bpm_change_time;
		}
		// Otherwise, scrolled objects past the judgement time are forced to NMScroll
		if (chip.dbSoundTimems <= msTjaNowTime)
			return true;

		// TaikoJiro 1 behavior: Scrolled objects defined non-before but occur before the next BPM Changes are forced to NMScroll
		return (bpmPointNow.next_bpm_change != null
			&& chip.bpmPoint!.nInternalNumber >= bpmPointNow.next_bpm_change!.nInternalNumber
			&& this.TjaTimeToRawTjaTimeNote(chip.dbSoundTimems) < bpmPointNow.next_bpm_change!.bpm_change_time
		);
	}
}
