namespace QuickData.Plugin
{
    /// <summary>Neutral greys with a steel-blue flight card; calm, nothing competes with the status colours.</summary>
    internal sealed class Graphite : Palette
    {
        public Graphite() : base("Graphite")
        {
            Background = Rgb(0x17181B);
            Border = Rgb(0x2E3036);
            ChromeLine = Rgb(0x222428);
            TealTop = Rgb(0x3C6A8C);
            TealBottom = Rgb(0x2F5675);
            Slate = Rgb(0x26282D);
            SlateLabel = Rgb(0xB0B5BD);
            Navy = Rgb(0x23262B);
            NavyLabel = Rgb(0xB0B5BD);
            Track = Rgb(0x14161A);
            GpsGood = Rgb(0x2A7A43);
            LabelAlpha = 0.88;
            Blue = Rgb(0x4B8DD1);
            ModeOther = Rgb(0x33363D);
        }
    }
}
