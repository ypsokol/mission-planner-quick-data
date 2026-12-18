using System.Reflection;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using NUnit.Framework;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

namespace QuickData.Plugin.Tests
{
    [TestFixture]
    public class HitCodeTests
    {
        [TestCase(HitZone.Caption, 2)]
        [TestCase(HitZone.Client, 1)]
        [TestCase(HitZone.PinButton, 1)]
        [TestCase(HitZone.CloseButton, 1)]
        [TestCase(HitZone.Left, 10)]
        [TestCase(HitZone.Right, 11)]
        [TestCase(HitZone.Top, 12)]
        [TestCase(HitZone.TopLeft, 13)]
        [TestCase(HitZone.TopRight, 14)]
        [TestCase(HitZone.Bottom, 15)]
        [TestCase(HitZone.BottomLeft, 16)]
        [TestCase(HitZone.BottomRight, 17)]
        public void Mapping(HitZone zone, int code) => Assert.AreEqual(code, QuickDataForm.ToNativeHitCode(zone));
    }
}
