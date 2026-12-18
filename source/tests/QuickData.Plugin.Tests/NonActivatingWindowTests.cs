using System;
using System.Threading;
using System.Windows.Forms;

namespace QuickData.Plugin.Tests
{
    [NUnit.Framework.TestFixture]
    [NUnit.Framework.Apartment(ApartmentState.STA)]
    public class NonActivatingWindowTests
    {
        [NUnit.Framework.Test]
        public void HasNoActivateStyle()
        {
            using var f = new QuickDataForm(new FakeSource(), new MemoryStore());
            NUnit.Framework.Assert.IsTrue((f.ExtendedStyle & 0x08000000) != 0, "WS_EX_NOACTIVATE");
            NUnit.Framework.Assert.IsTrue((f.ExtendedStyle & 0x00000080) != 0, "WS_EX_TOOLWINDOW");
        }

        [NUnit.Framework.Test]
        public void MouseClick_DoesNotActivate()
        {
            using var f = new QuickDataForm(new FakeSource(), new MemoryStore());
            f.Show();
            Application.DoEvents();
            NUnit.Framework.Assert.AreEqual((IntPtr)3, f.SendTestMessage(0x0021), "WM_MOUSEACTIVATE -> MA_NOACTIVATE");
            f.Close();
        }
    }
}
