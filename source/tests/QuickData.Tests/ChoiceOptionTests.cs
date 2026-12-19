using System;
using System.Linq;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class SwitchOptionTests
    {
        [Test]
        public void Defaults_AreCornersOff()
        {
            QuickDataOptions o = QuickDataOptions.Load(new MemoryStore());
            Assert.IsFalse(o.RoundedCorners);
        }

        [Test]
        public void SavedChoices_AreRead_AndOnlyTheirKeyIsWritten()
        {
            var store = new MemoryStore();
            QuickDataOptions.SaveChoice(store, QuickDataOptions.KeyRoundedCorners, true);
            Assert.AreEqual(1, store.Values.Count);
            Assert.IsTrue(QuickDataOptions.Load(store).RoundedCorners);
        }

        [Test]
        public void BadText_FallsBackToTheDefault()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyRoundedCorners, "7");
            Assert.IsFalse(QuickDataOptions.Load(store).RoundedCorners);
        }
    }

    [TestFixture]
    public class ThemeOptionTests
    {
        [Test]
        public void MissingOrBlank_IsNull()
        {
            var store = new MemoryStore();
            Assert.IsNull(QuickDataOptions.Load(store).ThemeName);
            store.Write(QuickDataOptions.KeyTheme, "   ");
            Assert.IsNull(QuickDataOptions.Load(store).ThemeName);
        }

        [Test]
        public void SavedName_IsRead_AndOnlyThatKeyIsWritten()
        {
            var store = new MemoryStore();
            QuickDataOptions.SaveChoice(store, QuickDataOptions.KeyTheme, "Graphite");
            Assert.AreEqual(1, store.Values.Count);
            Assert.AreEqual("Graphite", QuickDataOptions.Load(store).ThemeName);
        }

        [Test]
        public void ThemeKey_IsPrefixed()
        {
            Assert.IsTrue(QuickDataOptions.KeyTheme.StartsWith("QuickData_", StringComparison.Ordinal));
        }
    }

    [TestFixture]
    public class BackgroundOpacityOptionTests
    {
        [Test]
        public void Default_IsSolid()
        {
            Assert.AreEqual(100, QuickDataOptions.Load(new MemoryStore()).BackgroundOpacityPct);
        }

        [TestCase("80", 80)]
        [TestCase("0", 0)]
        [TestCase(" 40 ", 40)]
        [TestCase("33.6", 34)]
        [TestCase("150", 100)]
        [TestCase("-1", 100)]
        [TestCase("abc", 100)]
        public void SavedValue_IsRead_AnythingElseIsSolid(string text, int expected)
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyBackgroundOpacity, text);
            Assert.AreEqual(expected, QuickDataOptions.Load(store).BackgroundOpacityPct);
        }

        [Test]
        public void AChoice_WritesOnlyItsKey_AndRoundTrips()
        {
            var store = new MemoryStore();
            QuickDataOptions.SaveChoice(store, QuickDataOptions.KeyBackgroundOpacity, 60);
            Assert.AreEqual(1, store.Values.Count);
            Assert.AreEqual(60, QuickDataOptions.Load(store).BackgroundOpacityPct);
            Assert.IsTrue(QuickDataOptions.KeyBackgroundOpacity.StartsWith("QuickData_", StringComparison.Ordinal));
        }

        [Test]
        public void CapacityPresets_NowOfferTheTwoNewSizes()
        {
            var list = QuickDataOptions.Load(new MemoryStore()).CapacityPresetsAh;
            Assert.IsTrue(System.Linq.Enumerable.Contains(list, 122.0) && System.Linq.Enumerable.Contains(list, 125.0));
            Assert.AreEqual(8, list.Count);
        }
    }
}
