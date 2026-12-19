namespace QuickData.Plugin
{
    /// <summary>Black cards, bright statuses and light borders, for a screen in direct sun.</summary>
    internal sealed class HighContrast : Palette
    {
        public HighContrast() : base("High contrast")
        {
            Background = Rgb(0x000000);
            Border = Rgb(0x454A55);
            ChromeLine = Rgb(0x2A2D34);
            FooterText = Rgb(0xB0B7C2);
            TealTop = Rgb(0x00626F);
            TealBottom = Rgb(0x00525D);
            Slate = Rgb(0x111111);
            SlateLabel = Rgb(0xC8CDD6);
            Navy = Rgb(0x0A1A33);
            NavyLabel = Rgb(0xC8D2E4);
            Track = Rgb(0x000000);
            GpsGood = Rgb(0x0B7A1E);
            LabelAlpha = 0.9;
            Green = Rgb(0x7CFF4D);
            Yellow = Rgb(0xFFE01A);
            Red = Rgb(0xFF5252);
            Blue = Rgb(0x1F6FEB);
            Cold = Rgb(0x8EC5FF);
            ModeOther = Rgb(0x2A2A2A);
            ButtonBack = Rgb(0x1C1C1C);
            ButtonHover = Rgb(0x3A3A3A);
        }
    }
}
