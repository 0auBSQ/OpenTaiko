using System;
using System.Globalization;
using System.Linq;

namespace OpDk {
	// tone curve and exposure
	public partial class Scene3D {
		private static readonly string[] Curves = { "none", "neutral", "aces", "agx", "custom" };
		internal const int CustomCurve = 4;
		internal int _tone;              // index into Curves
		internal string _toneSrc = "";
		internal int _toneRev;           // of _toneSrc
		internal readonly float[] _toneUser = new float[16];
		internal double _exposure = 1;
		internal bool _autoExposure;
		internal double _autoMin = 0.25, _autoMax = 4, _autoKey = 0.18, _autoSpeed = 2, _autoBias;
		internal string? _bloomFrom;
		internal double _bloomAmount = 0.05;
		internal int _table = -1, _tableSize;   // 0 = height of the image
		internal double _tableAmount = 1;
		internal bool _forceHdr, _keepAlpha;

		internal bool _linearLight;

		// needs the linear float target
		internal bool AsksHdr => _tone != 0 || _bloomFrom != null || _table >= 0 || _exposure != 1 || _autoExposure || _forceHdr || _linearPass;
		// mirror and portal views on the GPU: asked for, or needed for values above 1, linear light and the orthographic view
		internal bool GpuViews => _reflectGpu || ((AsksHdr || _linearLight || _orthoHeight > 0) && !_reflectGpuFailed);

		/// <summary>Set the tone curve and keep the other settings: "none" (default), "neutral", "aces", "agx" or "custom".</summary>
		public void SetToneMap(string? curve) => Curve(curve, _toneSrc);

		/// <summary>Change the settings the table names: curve, source, bloom, bloomAmount, table, tableSize,
		/// tableAmount, hdr, alpha.</summary>
		public void SetToneMap(object? options) {
			if (options is string curve) { SetToneMap(curve); return; }
			var t = Table.Expect(options, "SetToneMap");
			if (t == null) { SetToneMap("none"); return; }
			var o = new OptionReader("SetToneMap", t, "curve", "source", "bloom", "bloomAmount", "table", "tableSize", "tableAmount", "hdr", "alpha");
			string source = o.Text("source", _toneSrc);
			string? bloom = o.Text("bloom", _bloomFrom ?? "");
			double bloomAmount = o.Number("bloomAmount", _bloomAmount, 0, 1000), tableAmount = o.Number("tableAmount", _tableAmount, 0, 1);
			int table = (int)o.Number("table", _table, int.MinValue, int.MaxValue), tableSize = (int)o.Number("tableSize", _tableSize, 0, 256);
			bool hdr = o.Flag("hdr", _forceHdr), alpha = o.Flag("alpha", _keepAlpha);
			Curve(o.Text("curve", Curves[_tone]), source);
			_bloomFrom = bloom == "" ? null : bloom; _bloomAmount = bloomAmount;
			_table = Math.Max(table, -1); _tableSize = tableSize; _tableAmount = tableAmount;
			_forceHdr = hdr; _keepAlpha = alpha;
		}
		private void Curve(string? name, string source) {
			int curve = Array.IndexOf(Curves, name ?? "none");
			if (curve < 0) throw new ArgumentException($"SetToneMap: unknown curve '{name}'");
			if (curve == CustomCurve && string.IsNullOrWhiteSpace(source)) throw new ArgumentException("SetToneMap: curve 'custom' needs 'source'");
			_tone = curve;
			if (source != _toneSrc) { _toneSrc = source; _toneRev++; }
		}

		/// <summary>Set uToneUser[slot] (0..3) of a custom curve.</summary>
		public void SetToneUniform(int slot, double x, double y, double z, double w) {
			if (slot < 0 || slot > 3) return;
			int k = slot * 4;
			_toneUser[k] = (float)x; _toneUser[k + 1] = (float)y; _toneUser[k + 2] = (float)z; _toneUser[k + 3] = (float)w;
		}

		/// <summary>A number: multiply the light before the tone curve, 0 to 1000, 1 = off. A table: follow the brightness of
		/// the picture; it changes the settings it names: auto, min, max, key, speed, bias.</summary>
		// one method for both: NLua may take a number for a table
		public void SetExposure(object value) {
			if (Table.Of(value) is Table options) { AutoExposure(options); return; }
			double k = value is double or float or long or int ? Convert.ToDouble(value) : throw new ArgumentException("SetExposure: a number or a table of options expected");
			if (double.IsNaN(k)) throw new ArgumentException("SetExposure: not a number");
			_exposure = Math.Clamp(k, 0, 1000);
			_autoExposure = false;
		}
		private void AutoExposure(Table options) {
			var o = new OptionReader("SetExposure", options, "auto", "min", "max", "key", "speed", "bias");
			bool on = o.Flag("auto", _autoExposure);
			double min = o.Number("min", _autoMin, 0.0001, 1000), max = o.Number("max", _autoMax, 0.0001, 1000), key = o.Number("key", _autoKey, 0.0001, 100);
			double speed = o.Number("speed", _autoSpeed, 0, 1000), bias = o.Number("bias", _autoBias, -16, 16);
			if (min > max) throw new ArgumentException("SetExposure: 'min' is above 'max'");
			(_autoMin, _autoMax, _autoKey, _autoSpeed, _autoBias) = (min, max, key, speed, bias);
			if (on) _exposure = 1;
			_autoExposure = on;
		}

		/// <summary>Light in linear light instead of display values. Light and glow numbers then count as linear. Off by default.</summary>
		public void SetLinearLight(bool on) => _linearLight = on;

		/// <summary>Reads an options table; an unknown key or a wrong type is an error.</summary>
		internal readonly struct OptionReader {
			private readonly string _call;
			private readonly Table _table;
			internal OptionReader(string call, Table table, params string[] keys) {
				_call = call; _table = table;
				foreach (object? key in table.Keys)
					if (key is not string name || !keys.Contains(name)) throw new ArgumentException($"{call}: unknown key '{key}'");
			}
			internal ArgumentException Wrong(string key, string want) => new($"{_call}: '{key}' must be {want}");
			internal string Text(string key, string other) => _table[key] switch { null => other, string s => s, _ => throw Wrong(key, "a string") };
			internal bool Flag(string key, bool other) => _table[key] switch { null => other, bool b => b, _ => throw Wrong(key, "true or false") };
			internal double Number(string key, double other, double min, double max) {
				double v = _table[key] switch { null => other, double d => d, long l => l, _ => throw Wrong(key, "a number") };
				if (!(v >= min && v <= max)) throw Wrong(key, string.Create(CultureInfo.InvariantCulture, $"from {min} to {max}"));
				return v;
			}
			/// <summary>True for space = "linear".</summary>
			internal bool Linear() => Text("space", "display") switch { "display" => false, "linear" => true, _ => throw Wrong("space", "'display' or 'linear'") };
		}
	}
}
