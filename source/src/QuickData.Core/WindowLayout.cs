using System;
using System.Collections.Generic;

namespace QuickData.Core
{
    /// <summary>Simple float rectangle, independent of System.Drawing.</summary>
    public readonly struct Box : IEquatable<Box>
    {
        /// <summary>Creates a box.</summary>
        public Box(float x, float y, float width, float height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        /// <summary>Left.</summary>
        public float X { get; }
        /// <summary>Top.</summary>
        public float Y { get; }
        /// <summary>Width.</summary>
        public float Width { get; }
        /// <summary>Height.</summary>
        public float Height { get; }
        /// <summary>Right edge.</summary>
        public float Right => X + Width;
        /// <summary>Bottom edge.</summary>
        public float Bottom => Y + Height;

        /// <summary>True when the point lies inside.</summary>
        public bool Contains(float px, float py) => px >= X && px < Right && py >= Y && py < Bottom;

        /// <summary>Exact equality (no reflection, no allocation).</summary>
        public bool Equals(Box other) => X == other.X && Y == other.Y && Width == other.Width && Height == other.Height;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is Box b && Equals(b);

        /// <inheritdoc/>
        public override int GetHashCode() => ((X.GetHashCode() * 31 + Y.GetHashCode()) * 31 + Width.GetHashCode()) * 31 + Height.GetHashCode();

        /// <summary>Equality operator.</summary>
        public static bool operator ==(Box a, Box b) => a.Equals(b);

        /// <summary>Inequality operator.</summary>
        public static bool operator !=(Box a, Box b) => !a.Equals(b);
    }

    /// <summary>Area of the window under the mouse, used for dragging and resizing a borderless window.</summary>
    public enum HitZone
    {
        /// <summary>Ordinary client area.</summary>
        Client,
        /// <summary>Title bar: drag to move.</summary>
        Caption,
        /// <summary>Always-on-top pin button.</summary>
        PinButton,
        /// <summary>Close button.</summary>
        CloseButton,
        /// <summary>Left edge.</summary>
        Left,
        /// <summary>Right edge.</summary>
        Right,
        /// <summary>Top edge.</summary>
        Top,
        /// <summary>Bottom edge.</summary>
        Bottom,
        /// <summary>Top-left corner.</summary>
        TopLeft,
        /// <summary>Top-right corner.</summary>
        TopRight,
        /// <summary>Bottom-left corner.</summary>
        BottomLeft,
        /// <summary>Bottom-right corner.</summary>
        BottomRight,
        /// <summary>Menu button ("⋯"): opens the window's menu with a left click.</summary>
        MenuButton,
    }

    /// <summary>
    /// Geometry of the card layout for a given size and DPI, in client pixels:
    /// title bar, then three cards (flight: altitude/ground speed/vertical speed/distance;
    /// power: battery/current/used/remaining; mode), then the footer. All text sizes depend on DPI only. When the
    /// window is enlarged the extra height is shared equally by the eight value rows and the mode card, and the
    /// cards widen; fonts never change.
    /// </summary>
    public sealed class WindowLayout
    {
        /// <summary>Design width at 96 DPI.</summary>
        public const float BaseWidth = 134f;
        /// <summary>Design title-bar height at 96 DPI.</summary>
        public const float BaseTitle = 20f;
        /// <summary>Design footer height at 96 DPI.</summary>
        public const float BaseFooter = 18f;
        /// <summary>Padding around the cards at 96 DPI.</summary>
        public const float BasePad = 6f;
        /// <summary>Gap between cards at 96 DPI.</summary>
        public const float BaseGap = 6f;
        /// <summary>Vertical padding inside a value card at 96 DPI.</summary>
        public const float BaseCardPadY = 2f;
        /// <summary>Height of one value row (value over label) at 96 DPI.</summary>
        public const float BaseValueRow = 56f;
        /// <summary>Height of the mode card at 96 DPI.</summary>
        public const float BaseModeCard = 56f;
        /// <summary>Rows in the flight card.</summary>
        public const int FlightRows = 4;
        /// <summary>Rows in the power card.</summary>
        public const int PowerRows = 2;
        /// <summary>Height of each bar card (battery, time) at 96 DPI: header line, bar, sub line.</summary>
        public const float BaseGauge = 62f;
        /// <summary>Extra height of the time card for its Range line at 96 DPI.</summary>
        public const float BaseRangeRow = 18f;
        /// <summary>Height of the GPS strip under the mode card at 96 DPI.</summary>
        public const float BaseGpsStrip = 30f;
        /// <summary>Height of the GPS health line under the GPS strip at 96 DPI.</summary>
        public const float BaseGpsHealth = 22f;
        /// <summary>Design client height at 96 DPI.</summary>
        public const float BaseHeight =
            BaseTitle + BaseFooter + (2 * BasePad) + (4 * BaseGap) +
            (2 * BaseCardPadY) + (FlightRows * BaseValueRow) +
            (2 * BaseCardPadY) + (PowerRows * BaseValueRow) +
            (2 * BaseGauge) + BaseRangeRow + BaseGap +
            BaseModeCard + BaseGpsStrip + BaseGap + BaseGpsHealth;
        /// <summary>Minimum client width at 96 DPI: the design width, so text never has to shrink.</summary>
        public const float MinWidth = BaseWidth;
        /// <summary>Largest window width at 96 DPI.</summary>
        public const float MaxWidth = BaseWidth * 4;
        /// <summary>Largest window height at 96 DPI.</summary>
        public const float MaxHeight = BaseHeight * 2.5f;
        /// <summary>Minimum client height at 96 DPI: the design height, so text never has to shrink.</summary>
        public const float MinHeight = BaseHeight;

        private readonly Dictionary<FieldId, Box> _rows = new Dictionary<FieldId, Box>();

        /// <summary>Computes the layout.</summary>
        /// <param name="width">Client width in pixels.</param>
        /// <param name="height">Client height in pixels.</param>
        /// <param name="dpiScale">Monitor DPI / 96.</param>
        public WindowLayout(float width, float height, float dpiScale)
        {
            if (float.IsNaN(dpiScale) || dpiScale <= 0)
            {
                dpiScale = 1f;
            }

            float d = dpiScale;
            Width = Math.Max(1f, width);
            Height = Math.Max(1f, height);
            Dpi = d;
            ContentScale = d; // text size depends on DPI only

            float title = BaseTitle * d;
            float footer = BaseFooter * d;
            Title = new Box(0, 0, Width, title);
            Footer = new Box(0, Math.Max(title, Height - footer), Width, footer);

            // Extra height beyond the design height is shared by the value rows and the mode card
            // (the GPS strip keeps its height).
            float extra = Math.Max(0, Height - (BaseHeight * d)) / ((FlightRows + PowerRows) + 1); // bar cards keep their height
            float row = (BaseValueRow * d) + extra;
            float pad = BasePad * d;
            float gap = BaseGap * d;
            float cardPadY = BaseCardPadY * d;
            float cardX = pad;
            float cardW = Math.Max(1f, Width - (2 * pad));

            float y = title + pad;
            FlightCard = new Box(cardX, y, cardW, (2 * cardPadY) + (FlightRows * row));
            _rows[FieldId.Altitude] = new Box(cardX, y + cardPadY, cardW, row);
            _rows[FieldId.GroundSpeed] = new Box(cardX, y + cardPadY + row, cardW, row);
            _rows[FieldId.VerticalSpeed] = new Box(cardX, y + cardPadY + (2 * row), cardW, row);
            _rows[FieldId.DistanceToHome] = new Box(cardX, y + cardPadY + (3 * row), cardW, row);

            y = FlightCard.Bottom + gap;
            PowerCard = new Box(cardX, y, cardW, (2 * cardPadY) + (PowerRows * row));
            _rows[FieldId.BatteryVoltage] = new Box(cardX, y + cardPadY, cardW, row);
            _rows[FieldId.Current] = new Box(cardX, y + cardPadY + row, cardW, row);

            y = PowerCard.Bottom + gap;
            BatteryCard = new Box(cardX, y, cardW, BaseGauge * d);
            (Box head, Box bar, Box sub) = GaugeParts(BatteryCard, d);
            _rows[FieldId.RemainingPercent] = head;
            BatteryBar = bar;
            _rows[FieldId.UsedAh] = sub;

            y = BatteryCard.Bottom + gap;
            TimeCard = new Box(cardX, y, cardW, (BaseGauge + BaseRangeRow) * d);
            (head, bar, sub) = GaugeParts(TimeCard, d);
            _rows[FieldId.TimeLeft] = head;
            TimeBar = bar;
            _rows[FieldId.ManualEta] = sub;
            _rows[FieldId.Range] = new Box(sub.X, sub.Y + (BaseRangeRow * d), sub.Width, sub.Height);

            y = TimeCard.Bottom + gap;
            ModeCard = new Box(cardX, y, cardW, (BaseModeCard * d) + extra);
            _rows[FieldId.Mode] = ModeCard;

            y = ModeCard.Bottom + gap;
            GpsStrip = new Box(cardX, y, cardW, BaseGpsStrip * d);
            _rows[FieldId.GpsFix] = GpsStrip;

            y = GpsStrip.Bottom + gap;
            GpsHealthLine = new Box(cardX, y, cardW, BaseGpsHealth * d);
            _rows[FieldId.GpsHealth] = GpsHealthLine;

            float btn = 18f * d;
            float btnH = 16f * d;
            float btnY = (title - btnH) / 2f;
            CloseButton = new Box(Width - (6f * d) - btn, btnY, btn, btnH);
            PinButton = new Box(CloseButton.X - btn, btnY, btn, btnH);
            MenuButton = new Box(PinButton.X - btn, btnY, btn, btnH);
            ResizeBorder = Math.Max(4f, 5f * d);
        }

        /// <summary>Client width.</summary>
        public float Width { get; }
        /// <summary>Client height.</summary>
        public float Height { get; }
        /// <summary>DPI scale.</summary>
        public float Dpi { get; }
        /// <summary>Scale for all text: the DPI scale only (independent of window size).</summary>
        public float ContentScale { get; }
        /// <summary>Title bar.</summary>
        public Box Title { get; }
        /// <summary>Battery card: remaining %, its bar, charge used.</summary>
        public Box BatteryCard { get; }

        /// <summary>Battery bar track (whole-pixel edges).</summary>
        public Box BatteryBar { get; }

        /// <summary>Time card: time left, its bar, manual ETA.</summary>
        public Box TimeCard { get; }

        /// <summary>Time bar track (whole-pixel edges).</summary>
        public Box TimeBar { get; }

        /// <summary>Width of a bar track in whole pixels (the painter and the repaint check use the same value).</summary>
        public static int TrackPixels(Box bar) => Math.Max(0, (int)Math.Round(bar.Width, MidpointRounding.AwayFromZero));

        /// <summary>Header line, bar track (snapped to whole pixels) and sub line of a bar card.</summary>
        private (Box Head, Box Bar, Box Sub) GaugeParts(Box card, float d)
        {
            var head = new Box(card.X, card.Y + (6 * d), card.Width, 20 * d);
            float bx = (float)Math.Round(card.X + CardPadX, MidpointRounding.AwayFromZero);
            float by = (float)Math.Round(card.Y + (30 * d), MidpointRounding.AwayFromZero);
            float bw = (float)Math.Round(Math.Max(1, card.Width - (2 * CardPadX)), MidpointRounding.AwayFromZero);
            float bh = (float)Math.Max(2, Math.Round(8 * d, MidpointRounding.AwayFromZero));
            var bar = new Box(bx, by, bw, bh);
            var sub = new Box(card.X, card.Y + (43 * d), card.Width, 14 * d);
            return (head, bar, sub);
        }
        /// <summary>GPS fix strip under the mode card.</summary>
        public Box GpsStrip { get; }
        /// <summary>GPS health line under the GPS strip.</summary>
        public Box GpsHealthLine { get; }
        /// <summary>Footer bar.</summary>
        public Box Footer { get; }
        /// <summary>Pin button.</summary>
        public Box PinButton { get; }
        /// <summary>Menu button ("⋯"), left of the pin.</summary>
        public Box MenuButton { get; }
        /// <summary>Close button.</summary>
        public Box CloseButton { get; }
        /// <summary>Thickness of the invisible resize border.</summary>
        public float ResizeBorder { get; }
        /// <summary>Card with altitude, speed and distance.</summary>
        public Box FlightCard { get; }
        /// <summary>Card with battery voltage and current.</summary>
        public Box PowerCard { get; }
        /// <summary>Card showing the flight mode.</summary>
        public Box ModeCard { get; }

        /// <summary>The area of one field: a value row inside its card, or the mode card.</summary>
        public Box Row(FieldId id) => _rows[id];

        /// <summary>Value font size in pixels.</summary>
        public float ValueFontPx => 18f * ContentScale;
        /// <summary>Label font size in pixels (label under the value).</summary>
        public float LabelFontPx => 9.5f * ContentScale;
        /// <summary>Unit size beside a value, pixels (about half the value).</summary>
        public float UnitFontPx => 10f * ContentScale;
        /// <summary>Time left size, pixels.</summary>
        public float TimeFontPx => 17f * ContentScale;
        /// <summary>Mode font size in pixels.</summary>
        public float ModeFontPx => 18f * ContentScale;
        /// <summary>Bar card main value (Battery %, Time left) size in pixels.</summary>
        public float GaugeValueFontPx => 15.5f * ContentScale;
        /// <summary>Manual ETA value size in pixels.</summary>
        public float GaugeMarginFontPx => 12.5f * ContentScale;
        /// <summary>Used value size in pixels.</summary>
        public float GaugeSmallFontPx => 11f * ContentScale;
        /// <summary>Bar card label size in pixels.</summary>
        public float GaugeLabelFontPx => 9.5f * ContentScale;
        /// <summary>GPS fix text size in pixels.</summary>
        public float GpsFontPx => 13.5f * ContentScale;
        /// <summary>GPS health line text size, pixels.</summary>
        public float GpsHealthFontPx => 10.5f * ContentScale;
        /// <summary>Title font size in pixels.</summary>
        public float ChromeFontPx => 11f * Dpi;
        /// <summary>Footer font size in pixels.</summary>
        public float FooterFontPx => 9.5f * Dpi;
        /// <summary>Horizontal text padding inside the title bar and footer.</summary>
        public float ChromePadX => 11f * Dpi;
        /// <summary>Diameter of the link-status dot in the title bar.</summary>
        public float StatusDot => 6f * Dpi;
        /// <summary>Horizontal text padding inside a card.</summary>
        public float CardPadX => 8f * Dpi;
        /// <summary>Corner radius of the cards.</summary>
        public float CardRadius => 7f * Dpi;

        /// <summary>Classifies a client-area point for dragging, resizing and buttons.</summary>
        public HitZone HitTest(float x, float y)
        {
            float b = ResizeBorder;
            bool left = x < b;
            bool right = x >= Width - b;
            bool top = y < b * 0.66f;
            bool bottom = y >= Height - b;

            // First match wins: corners, then edges, then the title-bar buttons, then the title bar.
            return top && left ? HitZone.TopLeft
                : top && right ? HitZone.TopRight
                : bottom && left ? HitZone.BottomLeft
                : bottom && right ? HitZone.BottomRight
                : top ? HitZone.Top
                : bottom ? HitZone.Bottom
                : left ? HitZone.Left
                : right ? HitZone.Right
                : CloseButton.Contains(x, y) ? HitZone.CloseButton
                : PinButton.Contains(x, y) ? HitZone.PinButton
                : MenuButton.Contains(x, y) ? HitZone.MenuButton
                : Title.Contains(x, y) ? HitZone.Caption
                : HitZone.Client;
        }
    }
}
