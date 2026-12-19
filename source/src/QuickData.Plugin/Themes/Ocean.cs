namespace QuickData.Plugin
{
    /// <summary>Cooler blue family with a blue flight card; RTL is violet so it does not blend with the card.</summary>
    internal sealed class Ocean : Palette
    {
        public Ocean() : base("Ocean")
        {
            Background = Rgb(0x0B1622);
            Border = Rgb(0x243649);
            ChromeLine = Rgb(0x162434);
            TealTop = Rgb(0x1B6AAE);
            TealBottom = Rgb(0x155A95);
            Slate = Rgb(0x14263A);
            SlateLabel = Rgb(0xA9BACD);
            Navy = Rgb(0x0F2236);
            NavyLabel = Rgb(0xA9BACD);
            Track = Rgb(0x08111B);
            GpsGood = Rgb(0x23753A);
            LabelAlpha = 0.88;
            Blue = Rgb(0x7A5AF0);
            Violet = Rgb(0xE08AD6);
            ModeAltHoldTop = Rgb(0xC65BB8);
            ModeAltHoldBottom = Rgb(0xA2409A);
            ModeOther = Rgb(0x1B3047);
        }
    }
}
