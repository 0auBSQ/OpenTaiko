using System;
using System.Reflection;
using FDK;
using Silk.NET.Maths;
using Xunit;

namespace OpenTaikoTests {
	public class SpriteRotationFastPathTests {
		private static readonly Func<float, float, float, float, bool> CanSkip =
			typeof(CTexture).GetMethod("CanSkipSpriteRotation", BindingFlags.NonPublic | BindingFlags.Static)!
				.CreateDelegate<Func<float, float, float, float, bool>>();
		[Fact]
		public void GuardRejectsRotationsAndNonFiniteInputs() {
			Assert.False(CanSkip(0.1f, 16f / 9f, 1, 1));
			Assert.False(CanSkip(float.NaN, 1, 1, 1));
			Assert.False(CanSkip(0, 0, 1, 1));
			Assert.False(CanSkip(0, float.PositiveInfinity, 1, 1));
			Assert.False(CanSkip(0, 1, float.NaN, 1));
			Assert.False(CanSkip(0, 1, 1, float.NegativeInfinity));
			Assert.True(CanSkip(0, 1, -2, 0));
		}

		[Fact]
		public void SkippedMatricesMatchForExtremeFiniteScales() {
			float[] scales = [0f, -0f, float.Epsilon, -float.Epsilon, 1e-38f, float.MaxValue, -float.MaxValue];
			float[] aspects = [1f, 16f / 9f, 853f / 480f, 0.00001f, float.MaxValue];
			foreach (float aspect in aspects) {
				foreach (float scaleX in scales) {
					foreach (float scaleY in scales) {
						var matrix = Matrix4X4.CreateScale(scaleX, scaleY, 1f);
						if (!CanSkip(0, aspect, matrix.M11, matrix.M22)) continue;
						var original = matrix * (Matrix4X4.CreateScale(aspect, 1f, 1f) * Matrix4X4.CreateRotationZ(0f) * Matrix4X4.CreateScale(1f / aspect, 1f, 1f));
						Assert.Equal(original, matrix);
					}
				}
			}
		}

		[Fact]
		public void SkippedMatricesMatchOriginalAcrossScalesAndAspects() {
			var random = new Random(82416);
			int skipped = 0;
			for (int index = 0; index < 20000; index++) {
				float aspect = random.Next(1, 5000) / (float)random.Next(1, 5000);
				float scaleX = (float)(random.NextDouble() * 200 - 100);
				float scaleY = (float)(random.NextDouble() * 200 - 100);
				var matrix = Matrix4X4.CreateScale(scaleX, scaleY, 1f);
				if (!CanSkip(0, aspect, matrix.M11, matrix.M22)) continue;
				var original = matrix * (Matrix4X4.CreateScale(aspect, 1f, 1f) * Matrix4X4.CreateRotationZ(0f) * Matrix4X4.CreateScale(1f / aspect, 1f, 1f));
				Assert.Equal(original, matrix);
				skipped++;
			}
			Assert.True(skipped > 10000);
		}
	}
}