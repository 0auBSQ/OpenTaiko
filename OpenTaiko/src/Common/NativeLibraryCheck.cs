namespace OpenTaiko;

// startup check of the optional native libraries (lmdb, ffmpeg)
internal static class NativeLibraryCheck {
	internal sealed record Failure(string FileName, string[] SideEffects);

	public static List<Failure> Run() {
		var failures = new List<Failure>();
		if (DataLibrary.Check() is { } lmdb)
			failures.Add(new Failure(lmdb, [
				"Some Lua Stages (Custom or not) might behave wrongly or no longer properly save data",
			]));
		if (VideoLibrary.Check() is { } ffmpeg)
			failures.Add(new Failure(ffmpeg, [
				"Videos will fail to play (whatever they are chart videos or cutscenes)",
			]));
		return failures;
	}
}
