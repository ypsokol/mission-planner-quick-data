using System;
using System.Collections.Generic;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    using System.Globalization;

    [TestFixture]
    public class CurrentColourTests
    {
        private static TelemetryPresenter P(QuickDataOptions? o = null) =>
            new TelemetryPresenter(o ?? new QuickDataOptions(), CultureInfo.InvariantCulture);

        // Spec (2.5.22): green below 250 A, yellow 250 A up to 280 A, red at 280 A and above.
        [TestCase(0.0, Tone.Good)]
        [TestCase(200.0, Tone.Good)]
        [TestCase(249.9, Tone.Good)]
        [TestCase(250.0, Tone.Warning)]
        [TestCase(270.0, Tone.Warning)]
        [TestCase(279.9, Tone.Warning)]
        [TestCase(280.0, Tone.Critical)]
        [TestCase(327.0, Tone.Critical)]
        [TestCase(450.0, Tone.Critical)]
        [TestCase(-5.0, Tone.Normal)]
        [TestCase(double.NaN, Tone.Inactive)]
        public void Thresholds(double amps, Tone expected) => Assert.AreEqual(expected, P().CurrentTone(amps));

        [Test]
        public void ColourUsesAverage_TextUsesInstant()
        {
            var s = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 10, 5, 100, 50, 410.0, "AUTO", "COM5", 57600);
            DisplayField f = P().Build(s, 210.0).Field(FieldId.Current);
            Assert.AreEqual("410.00", f.Value);
            Assert.AreEqual(Tone.Good, f.Tone, "a spike to 410 A with a 210 A average stays green");
        }

        [Test]
        public void NoAverage_FallsBackToInstant()
        {
            var s = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 10, 5, 100, 50, 330.0, "AUTO", "COM5", 57600);
            Assert.AreEqual(Tone.Critical, P().Build(s, null).Field(FieldId.Current).Tone);
            Assert.AreEqual(Tone.Critical, P().Build(s, double.NaN).Field(FieldId.Current).Tone);
        }

        [Test]
        public void Stale_CurrentIsGrey()
        {
            var s = new TelemetrySnapshot(true, TimeSpan.FromSeconds(9), 10, 5, 100, 50, 330.0, "AUTO", "COM5", 57600);
            Assert.AreEqual(Tone.Inactive, P().Build(s, 330.0).Field(FieldId.Current).Tone);
        }

        [Test]
        public void OptionsLoad_DefaultsAndValidation()
        {
            var store = new MemoryStore();
            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(250.0, o.CurrentWarningA, 1e-9);
            Assert.AreEqual(280.0, o.CurrentCriticalA, 1e-9);
            Assert.AreEqual(3.0, o.CurrentAverageSeconds, 1e-9);

            store.Write(QuickDataOptions.KeyCurrentWarning, "350");
            store.Write(QuickDataOptions.KeyCurrentCritical, "300");
            store.Write(QuickDataOptions.KeyCurrentAverage, "99");
            o = QuickDataOptions.Load(store);
            Assert.AreEqual(250.0, o.CurrentWarningA, 1e-9);
            Assert.AreEqual(280.0, o.CurrentCriticalA, 1e-9);
            Assert.AreEqual(3.0, o.CurrentAverageSeconds, 1e-9);

            store.Write(QuickDataOptions.KeyCurrentWarning, "250");
            store.Write(QuickDataOptions.KeyCurrentCritical, "300");
            store.Write(QuickDataOptions.KeyCurrentAverage, "0");
            o = QuickDataOptions.Load(store);
            Assert.AreEqual(250.0, o.CurrentWarningA, 1e-9);
            Assert.AreEqual(300.0, o.CurrentCriticalA, 1e-9);
            Assert.AreEqual(0.0, o.CurrentAverageSeconds, 1e-9);
        }

        [Test]
        public void OptionsRoundTrip()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyCurrentWarning, "260");
            store.Write(QuickDataOptions.KeyCurrentCritical, "300");
            store.Write(QuickDataOptions.KeyCurrentAverage, "5");
            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(260.0, o.CurrentWarningA, 1e-9);
            Assert.AreEqual(300.0, o.CurrentCriticalA, 1e-9);
            Assert.AreEqual(5.0, o.CurrentAverageSeconds, 1e-9);
        }
    }
}
