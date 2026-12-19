using System.Collections.Generic;

namespace QuickData.Core
{
    /// <summary>Colour role of a value. The renderer maps each role to a colour.</summary>
    public enum Tone
    {
        /// <summary>Ordinary value (white).</summary>
        Normal,
        /// <summary>Healthy state (green).</summary>
        Good,
        /// <summary>Approaching a limit (yellow).</summary>
        Warning,
        /// <summary>Beyond a limit (red).</summary>
        Critical,
        /// <summary>No data or stale data (grey).</summary>
        Inactive,
        /// <summary>Informational highlight (blue).</summary>
        Info,
        /// <summary>Mode highlight without a status meaning (violet: AltHold).</summary>
        Accent,
        /// <summary>A cold battery pack (light blue).</summary>
        Cold,
    }

    /// <summary>Overall link status shown by the title-bar dot and the footer.</summary>
    public enum LinkState
    {
        /// <summary>
        /// No vehicle data: Mission Planner is not connected, no packet has arrived yet, or none for
        /// 30 s. (Mission Planner creates a vehicle only when its packets arrive, and the plugin
        /// never looks at the serial port itself, so "connected but waiting" cannot be told apart.)
        /// </summary>
        Disconnected,
        /// <summary>Packets arriving normally.</summary>
        Ok,
        /// <summary>Port open but packets stopped.</summary>
        Stale,
        /// <summary>Reading telemetry keeps failing.</summary>
        Error,
    }

    /// <summary>The fields, in display order.</summary>
    public enum FieldId
    {
        /// <summary>Altitude.</summary>
        Altitude,
        /// <summary>Ground speed.</summary>
        GroundSpeed,
        /// <summary>Vertical speed, with an up or down arrow.</summary>
        VerticalSpeed,
        /// <summary>Distance to home.</summary>
        DistanceToHome,
        /// <summary>Battery voltage.</summary>
        BatteryVoltage,
        /// <summary>Battery current.</summary>
        Current,
        /// <summary>Charge used from the pack now fitted, Ah.</summary>
        UsedAh,
        /// <summary>Remaining battery, percent of BATT_CAPACITY.</summary>
        RemainingPercent,
        /// <summary>Flight time left at the average flying current.</summary>
        TimeLeft,
        /// <summary>Time to home at the current closing speed (manual return).</summary>
        ManualEta,
        /// <summary>Range left to the reserve at the energy per km flown, km.</summary>
        Range,
        /// <summary>Flight mode.</summary>
        Mode,
        /// <summary>GPS fix type.</summary>
        GpsFix,

        /// <summary>
        /// GPS health line: the receiver's accuracy (Value: position, Unit: speed), or an alert
        /// (Value: GLITCH / GPS BAD / JUMP n m, Unit: position accuracy).
        /// </summary>
        GpsHealth,
    }

    /// <summary>One header/value row.</summary>
    public sealed class DisplayField
    {
        /// <summary>Creates a row.</summary>
        public DisplayField(FieldId id, string header, string value, string unit, Tone tone)
        {
            Id = id;
            Header = header;
            Value = value;
            Unit = unit;
            Tone = tone;
        }

        /// <summary>Which field this is.</summary>
        public FieldId Id { get; }
        /// <summary>Label shown under the value (e.g. "Altitude").</summary>
        public string Header { get; }
        /// <summary>Formatted value, or "--".</summary>
        public string Value { get; }
        /// <summary>Unit suffix; empty for mode.</summary>
        public string Unit { get; }
        /// <summary>Colour role.</summary>
        public Tone Tone { get; }

        private string? _text;

        /// <summary>Value and unit as drawn ("98.03 m"); built once per row, not per frame.</summary>
        public string Text => _text ??= Unit.Length > 0 ? Value + " " + Unit : Value;

        /// <inheritdoc />
        public override string ToString() => $"{Header}: {Value} {Unit} [{Tone}]";
    }

    /// <summary>Everything the window needs to draw one frame.</summary>
    public sealed class ViewState
    {
        /// <summary>Creates a view state.</summary>
        public ViewState(IReadOnlyList<DisplayField> fields, LinkState link, string footerLeft, string footerRight, BarState? bars = null, Tone footerRightTone = Tone.Normal,
            bool currentAtLimit = false, TempState? temp = null)
        {
            Temp = temp ?? TempState.None;
            CurrentAtLimit = currentAtLimit;
            FooterRightTone = footerRightTone;
            Bars = bars ?? BarState.Empty;
            Fields = fields;
            Link = link;
            FooterLeft = footerLeft;
            FooterRight = footerRight;
        }

        /// <summary>What the battery and time bars show.</summary>
        public BarState Bars { get; }

        /// <summary>The battery temperature in the BATT row.</summary>
        public TempState Temp { get; }

        /// <summary>Rows in display order; always thirteen.</summary>
        public IReadOnlyList<DisplayField> Fields { get; }

        /// <summary>The row with the given id.</summary>
        /// <exception cref="KeyNotFoundException">No such row.</exception>
        public DisplayField Field(FieldId id)
        {
            foreach (DisplayField f in Fields)
            {
                if (f.Id == id)
                {
                    return f;
                }
            }

            throw new KeyNotFoundException(id.ToString());
        }
        /// <summary>Link status.</summary>
        public LinkState Link { get; }
        /// <summary>Footer left text (port).</summary>
        public string FooterLeft { get; }
        /// <summary>Footer right text (status).</summary>
        public string FooterRight { get; }

        /// <summary>Colour of the footer right text while the link is live (Good: a confirmation such as "Pack reset").</summary>
        public Tone FooterRightTone { get; }

        /// <summary>Show the "OVER 327 A" tag under Current.</summary>
        public bool CurrentAtLimit { get; }

        /// <summary>A copy with a different footer right text and colour.</summary>
        public ViewState WithFooterRight(string text, Tone tone) => new ViewState(Fields, Link, FooterLeft, text, Bars, tone, CurrentAtLimit, Temp);

        /// <summary>True when drawing <paramref name="other"/> would produce the same picture.</summary>
        public bool SameAs(ViewState? other)
        {
            if (other is null || other.Link != Link || other.FooterLeft != FooterLeft ||
                other.FooterRight != FooterRight || other.FooterRightTone != FooterRightTone ||
                other.CurrentAtLimit != CurrentAtLimit || other.Temp.Text != Temp.Text || other.Temp.Tone != Temp.Tone || other.Fields.Count != Fields.Count || !Bars.Equals(other.Bars))
            {
                return false;
            }

            for (int i = 0; i < Fields.Count; i++)
            {
                DisplayField a = Fields[i];
                DisplayField b = other.Fields[i];
                if (a.Id != b.Id || a.Value != b.Value || a.Unit != b.Unit || a.Tone != b.Tone || a.Header != b.Header)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
