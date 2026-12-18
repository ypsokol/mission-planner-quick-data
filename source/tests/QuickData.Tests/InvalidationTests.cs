using System;
using System.Collections.Generic;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class InvalidationTests
    {
        private static readonly WindowLayout L = new WindowLayout(260, WindowLayout.BaseHeight, 1f);
        private static readonly TelemetryPresenter P = new TelemetryPresenter(new QuickDataOptions(), System.Globalization.CultureInfo.InvariantCulture);

        private static ViewState S(double alt = 50, double volts = 50.2, string mode = "AUTO", double age = 0.2, double amps = 100) =>
            P.Build(new TelemetrySnapshot(true, TimeSpan.FromSeconds(age), alt, 5, 100, volts, amps, mode, "SYSID 1", 0));

        [Test]
        public void NoPrevious_RepaintsAll() => Assert.IsNull(Invalidation.Dirty(null, S(), L));

        [Test]
        public void NothingChanged_RepaintsNothing() => Assert.AreEqual(0, Invalidation.Dirty(S(), S(), L)!.Length);

        [Test]
        public void OnlyAltitudeChanged_RepaintsOnlyThatRow()
        {
            Box[] d = Invalidation.Dirty(S(alt: 50), S(alt: 51), L)!;
            Assert.AreEqual(1, d.Length);
            Assert.AreEqual(L.Row(FieldId.Altitude).Y, d[0].Y, 0.001);
        }

        [Test]
        public void ColourOnlyChange_RepaintsThatRow()
        {
            Box[] d = Invalidation.Dirty(S(amps: 100), S(amps: 100), L)!;
            Assert.AreEqual(0, d.Length);
            var a = P.Build(new TelemetrySnapshot(true, TimeSpan.FromSeconds(0.2), 50, 5, 100, 50.2, 100, "AUTO", "SYSID 1", 0), 100);
            var b = P.Build(new TelemetrySnapshot(true, TimeSpan.FromSeconds(0.2), 50, 5, 100, 50.2, 100, "AUTO", "SYSID 1", 0), 300);
            Box[] d2 = Invalidation.Dirty(a, b, L)!;
            Assert.AreEqual(1, d2.Length);
            Assert.AreEqual(L.Row(FieldId.Current).Y, d2[0].Y, 0.001);
        }

        [Test]
        public void ModeChange_RepaintsAll() => Assert.IsNull(Invalidation.Dirty(S(mode: "AUTO"), S(mode: "RTL"), L));

        [Test]
        public void LinkChange_RepaintsAll() => Assert.IsNull(Invalidation.Dirty(S(age: 0.2), S(age: 8), L));

        [Test]
        public void FooterChangeOnly_RepaintsOnlyTheFooter()
        {
            Box[] d = Invalidation.Dirty(S(age: 5.2), S(age: 6.2), L)!; // "No data 5 s" -> "No data 6 s"
            Assert.AreEqual(1, d.Length);
            Assert.AreEqual(L.Footer, d[0]);
        }

        [Test]
        public void ErrorState_RepaintsAll() => Assert.IsNull(Invalidation.Dirty(S(), TelemetryPresenter.BuildError("x"), L));

        [Test]
        public void NullArguments_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => Invalidation.Dirty(S(), null!, L));
            Assert.Throws<ArgumentNullException>(() => Invalidation.Dirty(S(), S(), null!));
        }
    }
}
