namespace FDK;

public enum ESoundGroup {
	SoundEffect = 1,
	Voice = 2,
	SongPreview = 3,
	SongPlayback = 4,
	MenuMusic = 5,   // background music outside songs: the song playback level, or 0 when turned off
	Unknown = 0,
	Master = -1
}
