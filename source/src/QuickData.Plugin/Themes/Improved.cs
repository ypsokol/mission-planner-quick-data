namespace QuickData.Plugin
{
    /// <summary>The default theme: teal flight card on one family of dark navy cards.</summary>
    internal sealed class Improved : Palette
    {
        public Improved() : base("Improved")
        {
            Background = Rgb(0x1C1E24);
            TealTop = Rgb(0x167C8A);
            TealBottom = Rgb(0x10686F);
            Slate = Rgb(0x1D2C3D);
            SlateLabel = Rgb(0xB4BDC9);
            Navy = Rgb(0x1D2C3D);
            NavyLabel = Rgb(0xB4C1D0);
            Track = Rgb(0x131B27);
            GpsGood = Rgb(0x23753A);
            LabelAlpha = 0.88;
            ModeOther = Rgb(0x2A2D36);
        }
    }
}
