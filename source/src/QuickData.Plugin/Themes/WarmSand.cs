namespace QuickData.Plugin
{
    /// <summary>Brown and olive cards with amber text, softer on the eyes in long sessions.</summary>
    internal sealed class WarmSand : Palette
    {
        public WarmSand() : base("Warm sand")
        {
            Background = Rgb(0x1F1A14);
            Border = Rgb(0x3A3228);
            ChromeLine = Rgb(0x2A241C);
            FooterText = Rgb(0x9A917F);
            TealTop = Rgb(0x7A6A3A);
            TealBottom = Rgb(0x665830);
            Slate = Rgb(0x2B261E);
            SlateLabel = Rgb(0xC2B8A3);
            Navy = Rgb(0x2A241B);
            NavyLabel = Rgb(0xC2B8A3);
            Track = Rgb(0x171310);
            GpsGood = Rgb(0x3A7536);
            LabelAlpha = 0.88;
            Green = Rgb(0x9ACD5B);
            Yellow = Rgb(0xF2C14E);
            Red = Rgb(0xFF7066);
            Blue = Rgb(0x3F7FD0);
            ModeOther = Rgb(0x3A3328);
            ButtonBack = Rgb(0x2D271F);
            ButtonHover = Rgb(0x40382C);
        }
    }
}
