using System.Diagnostics;
using SkiaSharp;

namespace OpDk;

/// <summary>Textures from files and bitmaps; null with a log entry when one can't be made.</summary>
public static class TextureFiles {
	public static CTexture? FromFile(string fileName, bool bBlackTransparent = false, int maxDimension = 0) {
		if (!EngineHost.Current.Running()) {
			return null;
		}
		if (EngineHost.Current.LogAllocations()) Trace.TraceInformation($"[ALLOC_TEX] {fileName}");
		// a missing file costs an exception otherwise, very slow under a debugger
		if (!CTexture.FileExistsCached(fileName)) {
			Trace.TraceWarning("Could not find specified texture file. ({0})", fileName);
			return null;
		}
		try {
			return new CTexture(fileName, bBlackTransparent, maxDimension);
		} catch (CTextureCreateFailedException e) {
			Trace.TraceError(e.ToString());
			Trace.TraceError("Texture generation has failed. ({0})", fileName);
			return null;
		} catch (FileNotFoundException) {
			Trace.TraceWarning("Could not find specified texture file. ({0})", fileName);
			return null;
		}
	}

	public static CTexture? FromBitmap(SKBitmap bitmap, bool bBlackTransparent = false) {
		if (!EngineHost.Current.Running()) {
			return null;
		}
		if (bitmap == null) {
			Trace.TraceError("Texture generation has failed. (bitmap==null)");
			return null;
		}
		try {
			return new CTexture(bitmap, bBlackTransparent);
		} catch (CTextureCreateFailedException e) {
			Trace.TraceError(e.ToString());
			Trace.TraceError("Texture generation has failed. (txData)");
			return null;
		}
	}
}
