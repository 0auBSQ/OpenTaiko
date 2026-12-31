namespace OpDk;

/// <summary>
/// テクスチャの作成に失敗しました。
/// </summary>
public class CTextureCreateFailedException : Exception {
	public CTextureCreateFailedException() {
	}
	public CTextureCreateFailedException(string message)
		: base(message) {
	}
	public CTextureCreateFailedException(string message, Exception innerException)
		: base(message, innerException) {
	}
}
