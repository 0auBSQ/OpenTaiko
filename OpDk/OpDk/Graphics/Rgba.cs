using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Drawing;
using System.Globalization;

namespace OpDk {
	public class Rgba {
		public byte R = 0xFF;
		public byte G = 0xFF;
		public byte B = 0xFF;
		public byte A = 0xFF;

		public Rgba(byte r, byte g, byte b, byte a = 0xFF) { R = r; G = g; B = b; A = a; }
		public Rgba(Color color) { R = color.R; G = color.G; B = color.B; A = color.A; }
		public Rgba(Color4 color) { R = (byte)(color.Red * 255); G = (byte)(color.Green * 255); B = (byte)(color.Blue * 255); A = (byte)(color.Alpha * 255); }
	}

	public class Colors {
		public Colors() { }

		public Rgba CreateColorFromRGBA(byte r, byte g, byte b, byte a = 0xFF) {
			return new Rgba(r, g, b, a);
		}

		public Rgba CreateColorFromARGB(byte a, byte r, byte g, byte b) {
			return new Rgba(r, g, b, a);
		}

		public Rgba CreateColorFromHex(string value) {
			Color color = int.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int result) ? Color.FromArgb(result) : Color.White;
			return new Rgba(color.R, color.G, color.B, color.A);
		}
	}
}
