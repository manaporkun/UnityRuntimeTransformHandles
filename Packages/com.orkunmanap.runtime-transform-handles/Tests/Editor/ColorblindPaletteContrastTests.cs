using NUnit.Framework;
using UnityEngine;

namespace TransformHandles.Tests.Editor
{
    public class ColorblindPaletteContrastTests
    {
        private static readonly Color UnityDefaultCameraBackground = new Color(0x31 / 255f, 0x4d / 255f, 0x79 / 255f, 1f);
        private static readonly Color DarkViewportBackground = new Color(0x1e / 255f, 0x1e / 255f, 0x1e / 255f, 1f);

        private static float SrgbToLinear(float channel)
        {
            return channel <= 0.04045f
                ? channel / 12.92f
                : Mathf.Pow((channel + 0.055f) / 1.055f, 2.4f);
        }

        private static float RelativeLuminance(Color color)
        {
            return 0.2126f * SrgbToLinear(color.r)
                 + 0.7152f * SrgbToLinear(color.g)
                 + 0.0722f * SrgbToLinear(color.b);
        }

        private static float ContrastRatio(Color a, Color b)
        {
            var l1 = RelativeLuminance(a);
            var l2 = RelativeLuminance(b);
            var lighter = Mathf.Max(l1, l2);
            var darker = Mathf.Min(l1, l2);
            return (lighter + 0.05f) / (darker + 0.05f);
        }

        [Test]
        public void ColorblindSafe_preset_meets_wcag_3_to_1_contrast_against_default_and_dark_viewports()
        {
            var palette = HandleAppearance.ColorblindSafe;

            Assert.GreaterOrEqual(ContrastRatio(palette.xAxisColor, UnityDefaultCameraBackground), 3.0f, "X vs #314d79");
            Assert.GreaterOrEqual(ContrastRatio(palette.yAxisColor, UnityDefaultCameraBackground), 3.0f, "Y vs #314d79");
            Assert.GreaterOrEqual(ContrastRatio(palette.zAxisColor, UnityDefaultCameraBackground), 3.0f, "Z vs #314d79");
            Assert.GreaterOrEqual(ContrastRatio(palette.globalColor, UnityDefaultCameraBackground), 3.0f, "Global vs #314d79");

            Assert.GreaterOrEqual(ContrastRatio(palette.xAxisColor, DarkViewportBackground), 3.0f, "X vs dark viewport");
            Assert.GreaterOrEqual(ContrastRatio(palette.yAxisColor, DarkViewportBackground), 3.0f, "Y vs dark viewport");
            Assert.GreaterOrEqual(ContrastRatio(palette.zAxisColor, DarkViewportBackground), 3.0f, "Z vs dark viewport");
            Assert.GreaterOrEqual(ContrastRatio(palette.globalColor, DarkViewportBackground), 3.0f, "Global vs dark viewport");
        }

        [Test]
        public void CreateColorblindSafe_settings_matches_HandleAppearance_ColorblindSafe()
        {
            var settings = TransformHandleSettings.CreateColorblindSafe();
            try
            {
                var expected = HandleAppearance.ColorblindSafe;
                Assert.AreEqual(expected.xAxisColor, settings.XAxisColor);
                Assert.AreEqual(expected.yAxisColor, settings.YAxisColor);
                Assert.AreEqual(expected.zAxisColor, settings.ZAxisColor);
                Assert.AreEqual(expected.globalColor, settings.GlobalHandleColor);

                var roundTripped = settings.ToAppearance();
                Assert.AreEqual(expected.xAxisColor, roundTripped.xAxisColor);
                Assert.AreEqual(expected.yAxisColor, roundTripped.yAxisColor);
                Assert.AreEqual(expected.zAxisColor, roundTripped.zAxisColor);
                Assert.AreEqual(expected.globalColor, roundTripped.globalColor);
            }
            finally
            {
                Object.DestroyImmediate(settings);
            }
        }
    }
}
