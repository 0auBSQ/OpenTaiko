
namespace OpDk {
	public class PixelSize {
		public int Width;
		public int Height;

		public PixelSize() {
			Width = 0;
			Height = 0;
		}

		public PixelSize(int width, int height) {
			Width = width;
			Height = height;
		}
	}
	public class Sizes {
		public Sizes() { }

		public PixelSize CreateSize(int width, int height) {
			return new PixelSize(width, height);
		}
	}
}
