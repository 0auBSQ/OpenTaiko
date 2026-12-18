using System.Diagnostics;
using System.Text.RegularExpressions;

namespace OpenTaiko {
	internal class CTExpression {
		private string _expr;
		private int _pos;
		public int _player { get; private set; }
		public SaveFile? _sfref { get; private set; }

		[Serializable]
		public class ExprError(string? message = null, Exception? innerException = null) : Exception(message, innerException) {
		}

		public class ExprUnexpectedError : ExprError {
			public ExprUnexpectedError(string expected, CTExpression expr, Exception? innerException = null)
				: this(expected, expr.Current, expr.Remain, innerException)
				{
			}
			public ExprUnexpectedError(string expected, char current, string remain, Exception? innerException = null)
				: base($"Expected {expected}, got {((current == '\0') ? "end of input" : $"{current} of {remain}")}", innerException)
				{
			}
		}

		public static bool TryEvaluate(string strExpr, int player, out double value) {
			try {
				value = Evaluate(strExpr, player);
				return true;
			} catch (ExprError ex) {
				value = 0;
				Trace.TraceWarning($"<{nameof(CTExpression)}> Returned {value} due to unrecognized syntax in [{strExpr}] for player {player}: {ex.Message}");
				return false;
			} catch (Exception ex) {
				value = 0;
				Trace.TraceWarning($"<{nameof(CTExpression)}> Returned {value} due to an error when evaluating [{strExpr}] for player {player}: {ex}");
				return false;
			}
		}

		public static double Evaluate(string strExpr, int player) {
			var expr = new CTExpression(strExpr, player);
			expr.ResolveAllVariables();
			double value = expr.ParseExpression();
			expr.CheckNoRemain();
			return value;
		}

		private void ResolveAllVariables() {
			string pattern = @"<([^<>]*)>";
			string expr = this._expr;
			while (Regex.IsMatch(expr, pattern)) {
				expr = Regex.Replace(expr, pattern, match => {
					string[] parts = match.Groups[1].Value.Split(':');
					string name = parts[0].Trim();
					List<string> args = new List<string>();
					for (int i = 1; i < parts.Length; i++)
						args.Add(parts[i].Trim());
					return $" {CTExprVariables.ResolveVariable(this, name, args).ToString()} "; // prevent concatenating
				});
			}
			this._expr = string.Join(" ", expr.Split(default(string[]), StringSplitOptions.RemoveEmptyEntries));
		}

		private CTExpression(string expr, int player) {
			this._expr = expr;
			this._pos = 0;
			this._player = player;
			this._sfref = OpenTaiko.SaveFileInstances.ElementAtOrDefault(this._player);
		}

		private char Current => _pos < _expr.Length ? _expr[_pos] : '\0';
		private string Remain => _expr.Substring(_pos);
		private void Next() => _pos++;

		private void CheckNoRemain() {
			if (Current == ' ')
				Next();
			if (_pos < _expr.Length)
				throw new ExprUnexpectedError("end of input", this);
		}

		private bool Match(char expected) {
			if (Current == ' ')
				Next();
			if (Current == expected) {
				Next();
				return true;
			}
			return false;
		}

		private double ParseExpression() => ParseOr();

		private double ParseOr() {
			double left = ParseXor();
			while (Match('|')) {
				bool bLeft = ToBool(left);
				bool bRight = ToBool(ParseXor());
				left = (bLeft || bRight) ? 1 : 0;
			}
			return left;
		}

		private double ParseXor() {
			double left = ParseAnd();
			while (Match('^')) {
				bool bLeft = ToBool(left);
				bool bRight = ToBool(ParseAnd());
				left = (bLeft ^ bRight) ? 1 : 0;
			}
			return left;
		}

		private double ParseAnd() {
			double left = ParseEquality();
			while (Match('&')) {
				bool bLeft = ToBool(left);
				bool bRight = ToBool(ParseEquality());
				left = (bLeft && bRight) ? 1 : 0;
			}
			return left;
		}

		private double ParseEquality() {
			double left = ParseComparison();
			while (true) {
				if (Match('=')) {
					if (!Match('='))
						throw new ExprUnexpectedError("'=='", this);
					double right = ParseComparison();
					left = right == left ? 1 : 0;
				} else if (Match('!')) {
					if (!Match('='))
						throw new ExprUnexpectedError("'!='", this);
					double right = ParseComparison();
					left = right != left ? 1 : 0;
				} else return left;
			}
		}

		private double ParseComparison() {
			double left = ParseAddSub();
			while (true) {
				if (Match('>')) {
					if (Match('=')) {
						double right = ParseAddSub();
						left = left >= right ? 1 : 0;
					} else {
						double right = ParseAddSub();
						left = left > right ? 1 : 0;
					}
				} else if (Match('<')) {
					if (Match('=')) {
						double right = ParseAddSub();
						left = left <= right ? 1 : 0;
					} else {
						double right = ParseAddSub();
						left = left < right ? 1 : 0;
					}
				} else return left;
			}
		}

		private double ParseAddSub() {
			double left = ParseMulDiv();
			while (true) {
				if (Match('+')) {
					double right = ParseMulDiv();
					left += right;
				} else if (Match('-')) {
					double right = ParseMulDiv();
					left -= right;
				} else return left;
			}
		}

		private double ParseMulDiv() {
			double left = ParseUnary();
			while (true) {
				if (Match('*')) {
					double right = ParseUnary();
					left *= right;
				} else if (Match('/')) {
					double right = ParseUnary();
					left /= right;
				} else return left;
			}
		}

		private double ParseUnary() {
			if (Match('-')) {
				double left = ParseUnary();
				left = -left;
				return left;
			}
			if (Match('!')) {
				bool bLeft = ToBool(ParseUnary());
				double left = !bLeft ? 1 : 0;
				return left;
			}
			return ParseFunctionCall();
		}

		private double ParseFunctionCall() {
			double left = ParsePrimary();
			while (Match('(')) // function call (with function represented by a number index)
			{
				var args = new List<double>();
				while (true) {
					args.Add(ParseExpression());
					if (Match(':')) continue;
					if (Match(')')) break;
					throw new ExprUnexpectedError("':' or ')'", this);
				}
				left = DoFunc(left, args);
			}
			return left;
		}

		private double ParsePrimary() {
			if (Match('(')) {
				double val = ParseExpression();
				if (!Match(')')) throw new ExprUnexpectedError("')'", this);
				return val;
			}

			int start = _pos;
			while (char.IsDigit(Current) || Current == '.') Next();
			if (start == _pos)
				throw new ExprUnexpectedError("number (digits and '.')", this);
			string strLeft = _expr.Substring(start, _pos - start);
			if (!double.TryParse(strLeft, out double left))
				throw new ExprUnexpectedError("number (digits and '.')", this);
			return left;
		}

		private bool ToBool(double value) {
			if (value != 0 && value != 1)
				Trace.TraceInformation($"<{this.GetType().Name}> {nameof(ToBool)}: Logical value {value} treated as 1 when evaluating [{this._expr}] for player {this._player}");
			bool bLeft = value != 0;
			return bLeft;
		}

		private double DoFunc(double idxFunc, List<double> args) {
			return CTExprFunctions.DoFunc(this, idxFunc, args);
		}
	}
}
