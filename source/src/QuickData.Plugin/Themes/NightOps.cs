namespace QuickData.Plugin
{
    /// <summary>Very dark and dimmed, less glare at dusk or in a dark ground station.</summary>
    internal sealed class NightOps : Palette
    {
        public NightOps() : base("Night ops")
        {
            Background = Rgb(0x0B0C0F);
            Border = Rgb(0x22252B);
            ChromeLine = Rgb(0x16181D);
            FooterText = Rgb(0x737B87);
            TealTop = Rgb(0x0F4A53);
            TealBottom = Rgb(0x0B3F47);
            Slate = Rgb(0x15171C);
            SlateLabel = Rgb(0x8F98A5);
            Navy = Rgb(0x12161C);
            NavyLabel = Rgb(0x8F98A5);
            Track = Rgb(0x0A0D12);
            GpsGood = Rgb(0x1F5E2D);
            LabelAlpha = 0.82;
            Green = Rgb(0x6FB04A);
            Yellow = Rgb(0xD9A93A);
            Red = Rgb(0xE0605F);
            Blue = Rgb(0x2866B8);
            TitleText = Rgb(0xC9CDD4);
            ModeOther = Rgb(0x1D2026);
            ModeAuto = Rgb(0x6E4723);
            ModeLoiter = Rgb(0x0A6B85);
            ModeDanger = Rgb(0x7E1822);
            ModeAltHoldTop = Rgb(0x6F55CC);
            ModeAltHoldBottom = Rgb(0x4E37AD);
        }
    }
}
