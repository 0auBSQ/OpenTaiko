using System;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests;

// `#STOREC`/`T` expression parsing and evaluation
public class CounterTriggerExpressionTests {
	[Theory]
	[InlineData("5 + (3 * (<temp> + 2))", 5 + (3 * (0 + 2)))]
	public void ParsingAndEvaluate_Counter(string expr, double expected, int player = -1) {
		Assert.Equal(expected, CTExpression.Evaluate(expr, player));
	}

	[Theory]
	[InlineData("((3 + 4) * 2 > 10) & ((8 / 2) == 4)", ((3 + 4) * 2 > 10) && ((8 / 2) == 4))]
	[InlineData("(5 * (2 + 3) != 20) | ((1 + 1) * 2 == 4)", (5 * (2 + 3) != 20) || ((1 + 1) * 2 == 4))]
	[InlineData("!((3 + 2) < 4)", !((3 + 2) < 4))]
	[InlineData("!(2 + 2 == 4) | (3 ^ 3)", !(2 + 2 == 4) || ((3 != 0) ^ (3 != 0)))]
	[InlineData("(((1+2)*3)>8)^((4*2)<=8)", (((1 + 2) * 3) > 8) ^ ((4 * 2) <= 8))]
	[InlineData("(<a:val> + 3) * 2 > (<b:x:y> - 1)", (0 + 3) * 2 > (0 - 1))]
	[InlineData("((<x> + 2) * 5) == (10 + <x>)", ((0 + 2) * 5) == (10 + 0))]
	[InlineData("!(1 & 0) | (0 ^ 1)", !((1 != 0) & (0 != 0)) || ((0 != 0) ^ (1 != 0)))]
	[InlineData("!1 & 1 | 1", !(1 != 0) && (1 != 0) || (1 != 0))]
	[InlineData("!(1 | 0) & (1 ^ 0)", !((1 != 0) || (0 != 0)) && ((1 != 0) ^ (0 != 0)))]
	[InlineData("10 / (2 + 3) >= 2", 10 / (2 + 3) >= 2)]
	[InlineData("1 + 2 + 3 + 4 + 5 == 15", 1 + 2 + 3 + 4 + 5 == 15)]
	[InlineData("((2+3)*2 + 1) == (3*3 + 1)", ((2 + 3) * 2 + 1) == (3 * 3 + 1))]
	[InlineData("4 * (2 + (1 + 3)) > 20", 4 * (2 + (1 + 3)) > 20)]
	[InlineData("((<a:x:y> * 2 + 1) >= 1) & (3 < 4)", ((0 * 2 + 1) >= 1) && (3 < 4))]
	[InlineData("<foo:bar:baz> + 1 != 1", 0 + 1 != 1)]
	public void ParsingAndEvaluate_Trigger(string expr, bool expected, int player = -1) {
		Assert.Equal(expected, CTExpression.Evaluate(expr, player) != 0);
	}

	[Theory]
	[InlineData("<math:atan2>(<math:cos>(<lc:t>) * <math:pi> : <math:sin>(<lc:t>) * <math:pi>)", 0)]
	[InlineData("<func:select>(<math:get_random_int>(0 : 1) : <math:sin> : <math:cos>)(<lc:t>)", 0)]
	[InlineData("(<game:set_effect_attr> + <math:get_random_int>(0 : <game:effect_attr_count>))(42)", 0)]
	public void FunctionCallSyntax(string expr, double expected, int player = -1) {
		Assert.Equal(expected, CTExpression.Evaluate(expr, player));
	}

	[Theory]
	[InlineData("1.-0.7", 1.0 - 0.7)]
	[InlineData("42(0(69) : 11(45))", 0)] // Somehow someone managed to remember all the function indexes
	[InlineData("(8)(8)(8)", 0)]
	public void SpecialParsing_Counter(string expr, double expected, int player = -1) {
		Assert.Equal(expected, CTExpression.Evaluate(expr, player));
	}

	[Theory]
	[InlineData("\t40\t+\t2\t==\t42\t", 40 + 2 == 42)]
	[InlineData(" < jp > < < lc : perfect_count > < ( < jb > < < lc : bad_count > ) ", ((0 < 0) ? 1 : 0) < ((0 < 0) ? 1 : 0))]
	[InlineData(" 3 < < lc : perfect_count > < ( 1 < < lc : bad_count > ) ", ((3 < 0) ? 1 : 0) < ((1 < 0) ? 1 : 0))]
	public void SpecialParsing_Trigger(string expr, bool expected, int player = -1) {
		Assert.Equal(expected, CTExpression.Evaluate(expr, player) != 0);
	}

	[Theory]
	[InlineData("<a b>")]
	[InlineData("<:simplestyleSweat:>")]
	public void InvalidVariable_IsZero(string expr, int player = -1) {
		Assert.Equal(0, CTExpression.Evaluate(expr, player));
	}

	[Theory]
	[InlineData("<artist:Tanger>(:3)")]
	[InlineData("<math:max>(3 0 0)")]
	[InlineData("3+")]
	[InlineData("helloworld")]
	[InlineData("🥁")]
	[InlineData(" ")]
	[InlineData("")]
	[InlineData("<jp><lc>")] // no forming numbers by concatenating
	[InlineData("3<jp>")]
	[InlineData("()")] // function parentheses are not normal parentheses
	[InlineData("(1:1)")]
	public void InvalidSyntax_Error(string expr, int player = -1) {
		Assert.ThrowsAny<Exception>(() => CTExpression.Evaluate(expr, player));
	}
}
