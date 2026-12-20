using System;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class FaultTrackerTests
    {
        [Test]
        public void FirstFailure_IsLogged_ButNotYetFaulted()
        {
            var t = new FaultTracker();
            Assert.AreEqual(FaultAction.LogFailure, t.RecordFailure());
            Assert.IsFalse(t.IsFaulted);
            Assert.AreEqual(FaultAction.None, t.RecordFailure());
            Assert.IsFalse(t.IsFaulted);
        }

        [Test]
        public void ThirdConsecutiveFailure_Faults()
        {
            var t = new FaultTracker();
            t.RecordFailure(); t.RecordFailure(); t.RecordFailure();
            Assert.IsTrue(t.IsFaulted);
        }

        [Test]
        public void LogsOnlyEveryHundredth()
        {
            var t = new FaultTracker();
            int logged = 0;
            for (int i = 0; i < 1000; i++)
            {
                if (t.RecordFailure() == FaultAction.LogFailure)
                {
                    logged++;
                }
            }

            Assert.AreEqual(11, logged); // #1, #100, #200 ... #1000
        }

        [Test]
        public void Success_ResetsAndReportsRecoveryOnce()
        {
            var t = new FaultTracker();
            t.RecordFailure(); t.RecordFailure(); t.RecordFailure();
            Assert.AreEqual(FaultAction.LogRecovery, t.RecordSuccess());
            Assert.IsFalse(t.IsFaulted);
            Assert.AreEqual(0, t.ConsecutiveFailures);
            Assert.AreEqual(FaultAction.None, t.RecordSuccess());
        }

        [Test]
        public void SingleGlitch_NeverShowsError()
        {
            var t = new FaultTracker();
            for (int i = 0; i < 50; i++)
            {
                t.RecordFailure();
                Assert.IsFalse(t.IsFaulted);
                t.RecordSuccess();
            }
        }

        [Test]
        public void InvalidArguments_Throw()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new FaultTracker(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new FaultTracker(3, 0));
        }
    }
}
