using System;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class BatteryProfileTests
    {
        private static BatteryProfile Good(string name = "Winter 14S") => BatteryProfile.From(new QuickDataOptions(), name);

        [Test]
        public void Defaults_AreTheBuiltInValues_AndValid()
        {
            QuickDataOptions o = QuickDataOptions.Load(new MemoryStore());
            Assert.AreEqual(14, o.Cells);
            Assert.AreEqual(100, o.InterfaceSizePct);
            Assert.IsNull(o.ProfileName);
            Assert.AreEqual(47.9, o.BatteryCriticalV, 1e-9, "unchanged until the pilot saves something");
            Assert.IsNull(Good().Problem());
        }

        [TestCase(QuickDataOptions.KeyCells, "12", 12, 100)]
        [TestCase(QuickDataOptions.KeyCells, "31", 14, 100)]
        [TestCase(QuickDataOptions.KeyCells, "x", 14, 100)]
        [TestCase(QuickDataOptions.KeyInterfaceSize, "75", 14, 75)]
        [TestCase(QuickDataOptions.KeyInterfaceSize, "10", 14, 100)]
        [TestCase(QuickDataOptions.KeyInterfaceSize, "x", 14, 100)]
        public void SavedValue_IsRead_AnythingElseIsTheDefault(string key, string text, int cells, int size)
        {
            var store = new MemoryStore();
            store.Write(key, text);
            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(cells, o.Cells);
            Assert.AreEqual(size, o.InterfaceSizePct);
        }

        [Test]
        public void List_RoundTrips_WithACyrillicName()
        {
            BatteryProfile a = Good("Зима 14S"), b = Good("Test = 12S");
            a.CapacityAh = 122.5;
            b.Cells = 12;
            b.WarningV = 42;
            b.CriticalV = 41.04;
            b.ExtraLoadW = 0;
            string text = BatteryProfile.FormatAll(new[] { a, b });
            var read = BatteryProfile.ParseAll(text);
            Assert.AreEqual(2, read.Count);
            Assert.AreEqual("Зима 14S", read[0].Name);
            Assert.AreEqual(122.5, read[0].CapacityAh, 1e-12);
            Assert.AreEqual(12, read[1].Cells);
            Assert.AreEqual(41.04, read[1].CriticalV, 1e-12);
            Assert.AreEqual(text, BatteryProfile.FormatAll(read));
        }

        [Test]
        public void DamagedAndRepeatedEntries_AreSkipped_TheOthersStay()
        {
            string good = BatteryProfile.FormatAll(new[] { Good("A") });
            string text = "|junk|" + good + "|" + good.Replace("A;14", "a;14") + "|" + good.Replace("A;14", "B;fourteen") + "|"
                + good.Replace("A;14", "C;99") + "|" + good.Replace("A;", "D;");
            Assert.AreEqual("A,D", string.Join(",", BatteryProfile.ParseAll(text).Select(p => p.Name)));
            Assert.AreEqual(0, BatteryProfile.ParseAll(null).Count);
            Assert.AreEqual(BatteryProfile.MaxProfiles,
                BatteryProfile.ParseAll(BatteryProfile.FormatAll(Enumerable.Range(0, 15).Select(i => Good("P" + i.ToString(CultureInfo.InvariantCulture))))).Count);
        }

        [Test]
        public void DamagedText_NeverThrows_AndGivesOnlyUsableProfiles()
        {
            string good = BatteryProfile.FormatAll(new[] { Good("A"), Good("Зима"), Good("C") });
            const string Alphabet = "|;.,-0123456789eENaZ=\t\0 ";
            var r = new Random(7);
            for (int i = 0; i < 20000; i++)
            {
                char[] c = good.ToCharArray();
                for (int n = r.Next(1, 12); n > 0; n--)
                {
                    c[r.Next(c.Length)] = Alphabet[r.Next(Alphabet.Length)];
                }

                var list = BatteryProfile.ParseAll(new string(c, 0, r.Next(c.Length + 1)));
                Assert.IsTrue(list.All(p => p.Problem() is null));
                Assert.AreEqual(list.Count, BatteryProfile.ParseAll(BatteryProfile.FormatAll(list)).Count, "what is read can be saved again");
            }
        }

        [Test]
        public void EveryWrongValue_IsNamed()
        {
            void Wrong(string start, Action<BatteryProfile> change)
            {
                BatteryProfile p = Good();
                change(p);
                Assert.IsTrue((p.Problem() ?? "none").StartsWith(start, StringComparison.Ordinal), start + " / " + p.Problem());
            }

            Wrong("Give", p => p.Name = "  ");
            Wrong("Name", p => p.Name = "a;b");
            Wrong("Name", p => p.Name = "a|b");
            Wrong("Name", p => p.Name = "a\nb");
            Wrong("Name", p => p.Name = new string('x', 31));
            Wrong("Series", p => p.Cells = 0);
            Wrong("Series", p => p.Cells = 31);
            Wrong("Capacity", p => p.CapacityAh = double.NaN);
            Wrong("Capacity", p => p.CapacityAh = -1);
            Wrong("Extra load", p => p.ExtraLoadW = 2001);
            Wrong("Cell voltage: 1", p => p.WarningV = double.NaN);
            Wrong("Cell voltage: 1", p => p.CriticalV = 3.42); // a cell voltage where the pack's belongs
            Wrong("Cell voltage: red", p => p.CriticalV = p.WarningV);
            Wrong("Current: 1", p => p.CurrentWarningA = 0);
            Wrong("Current: red", p => p.CurrentCriticalA = p.CurrentWarningA);
            Wrong("Ground speed: 1", p => p.GroundSpeedCriticalMps = 201);
            Wrong("Ground speed: red", p => p.GroundSpeedWarningMps = 40);
        }

        [TestCase("3.5", 3.5)]
        [TestCase(" 3,5 ", 3.5)]
        [TestCase("250", 250)]
        [TestCase("", double.NaN)]
        [TestCase("1,234.5", double.NaN)]
        [TestCase("abc", double.NaN)]
        [TestCase("NaN", double.NaN)]
        [TestCase("Infinity", double.NaN)]
        public void Numbers_TakeADotOrAComma(string text, double expected)
        {
            Assert.IsTrue(expected.Equals(BatteryProfile.ParseNumber(text)), text);
        }

        [Test]
        public void CellVoltageTimesSeries_DecidesTheColour_AlsoAfterARestart()
        {
            var store = new MemoryStore();
            var o = new QuickDataOptions();
            BatteryProfile p = Good("12S");
            p.Cells = 12;
            p.WarningV = BatteryProfile.PackVolts(3.5, 12);
            p.CriticalV = BatteryProfile.PackVolts(3.42, 12);
            p.Apply(o, store);
            foreach (QuickDataOptions used in new[] { o, QuickDataOptions.Load(store) })
            {
                var presenter = new TelemetryPresenter(used, CultureInfo.InvariantCulture);
                Assert.AreEqual(Tone.Good, presenter.VoltageTone(42.0));
                Assert.AreEqual(Tone.Warning, presenter.VoltageTone(41.99));
                Assert.AreEqual(Tone.Warning, presenter.VoltageTone(41.04));
                Assert.AreEqual(Tone.Critical, presenter.VoltageTone(41.03));
                Assert.AreEqual("12S", used.ProfileName);
            }
        }

        [Test]
        public void EveryAppliedValue_IsReadBackAtTheNextStart()
        {
            var store = new MemoryStore();
            var p = new BatteryProfile
            {
                Name = "X",
                Cells = 6,
                CapacityAh = 22,
                WarningV = 21,
                CriticalV = 20,
                CurrentWarningA = 101,
                CurrentCriticalA = 102,
                GroundSpeedWarningMps = 11,
                GroundSpeedCriticalMps = 12,
                ExtraLoadW = 5,
            };
            p.Apply(new QuickDataOptions(), store);
            Assert.AreEqual(BatteryProfile.FormatAll(new[] { p }), BatteryProfile.FormatAll(new[] { BatteryProfile.From(QuickDataOptions.Load(store), "X") }));
        }

        [Test]
        public void LargestAndSmallestAllowedValues_SurviveARestart_OneStepFurtherIsRefused()
        {
            var most = new BatteryProfile
            {
                Name = new string('x', 30),
                Cells = QuickDataOptions.MaxCells,
                CapacityAh = QuickDataOptions.MaxCapacityAh,
                WarningV = BatteryProfile.PackVolts(5, QuickDataOptions.MaxCells),
                CriticalV = BatteryProfile.PackVolts(4.9, QuickDataOptions.MaxCells),
                CurrentWarningA = QuickDataOptions.MaxCurrentA - 1,
                CurrentCriticalA = QuickDataOptions.MaxCurrentA,
                GroundSpeedWarningMps = QuickDataOptions.MaxGroundSpeedMps - 1,
                GroundSpeedCriticalMps = QuickDataOptions.MaxGroundSpeedMps,
                ExtraLoadW = QuickDataOptions.MaxExtraLoadW,
            };
            var least = new BatteryProfile
            {
                Name = "x",
                Cells = 1,
                CapacityAh = 0,
                WarningV = 1.1,
                CriticalV = 1,
                CurrentWarningA = 1,
                CurrentCriticalA = 2,
                GroundSpeedWarningMps = 1,
                GroundSpeedCriticalMps = 2,
                ExtraLoadW = 0,
            };
            foreach (BatteryProfile p in new[] { most, least })
            {
                Assert.IsNull(p.Problem());
                var store = new MemoryStore();
                p.Apply(new QuickDataOptions(), store);
                Assert.AreEqual(BatteryProfile.FormatAll(new[] { p }),
                    BatteryProfile.FormatAll(new[] { BatteryProfile.From(QuickDataOptions.Load(store), p.Name) }), "a saved value is never dropped at the next start");
            }

            void Refused(BatteryProfile from, Action<BatteryProfile> change)
            {
                BatteryProfile p = from.Copy(from.Name);
                change(p);
                Assert.IsNotNull(p.Problem());
            }

            Refused(most, p => p.Cells++);
            Refused(most, p => p.CapacityAh++);
            Refused(most, p => p.WarningV++);
            Refused(most, p => p.CurrentCriticalA++);
            Refused(most, p => p.GroundSpeedCriticalMps++);
            Refused(most, p => p.ExtraLoadW++);
            Refused(least, p => p.CriticalV -= 0.1);
            Refused(least, p => p.CurrentWarningA -= 0.5);
            Refused(least, p => p.GroundSpeedWarningMps -= 0.5);
            Refused(least, p => p.ExtraLoadW--);
        }
    }
}
