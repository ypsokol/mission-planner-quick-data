using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using QuickData.Core;

namespace QuickData.Plugin
{
    /// <summary>
    /// The battery settings window: edits a copy of the profiles; only Save hands them back. An ordinary
    /// window with ordinary text boxes: unlike the Quick Data window it takes the keyboard while it is used.
    /// Every handler runs through the Quick Data window's guard.
    /// </summary>
    internal sealed class BatterySettingsForm : Form
    {
        private readonly List<BatteryProfile> _profiles;
        private readonly Action<string, Action> _guarded;
        private readonly Action<IReadOnlyList<BatteryProfile>, BatteryProfile> _save;
        private readonly Func<Size, Point> _place;
#pragma warning disable CA2213 // child controls: the form disposes them
        private readonly TableLayoutPanel _grid = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 4, Dock = DockStyle.Fill };
        private readonly Label _packWarn = MakeLabel(string.Empty);
        private readonly Label _packCrit = MakeLabel(string.Empty);
#pragma warning restore CA2213
        private readonly Font _font = new Font(QuickDataRenderer.TextFamily, 9f);
        private const string NoError = " "; // keeps the line's height, so the window does not jump
        private int _index;   // the profile in the fields
        private bool _filling; // the window itself is changing the fields

        // The fields are internal so tests can type into them.
        internal ComboBox Profile { get; } = MakeList();
        internal ComboBox Series { get; } = MakeList();
        internal TextBox ProfileName { get; } = new TextBox { MaxLength = BatteryProfile.MaxNameLength };
        internal TextBox Capacity { get; } = new TextBox();
        internal TextBox ExtraLoad { get; } = new TextBox();
        internal TextBox CellWarn { get; } = new TextBox();
        internal TextBox CellCrit { get; } = new TextBox();
        internal TextBox CurrentWarn { get; } = new TextBox();
        internal TextBox CurrentCrit { get; } = new TextBox();
        internal TextBox SpeedWarn { get; } = new TextBox();
        internal TextBox SpeedCrit { get; } = new TextBox();
        internal Button NewButton { get; } = MakeButton("New");
        internal Button DeleteButton { get; } = MakeButton("Delete");
        internal Button SaveButton { get; } = MakeButton("Save");
        internal Button CancelEdit { get; } = MakeButton("Cancel");
        internal Label Error { get; } = MakeLabel(NoError);

        /// <param name="profiles">Saved profiles (may be empty); the list is copied, its profiles are never changed.</param>
        /// <param name="inUse">The values in use now.</param>
        /// <param name="paramCapacityAh">BATT_CAPACITY, Ah; NaN when not known.</param>
        /// <param name="guarded">Runs a handler so that no exception reaches Mission Planner.</param>
        /// <param name="save">Takes the edited list and the selected profile.</param>
        /// <param name="place">Where a window of this size goes on the screen.</param>
        internal BatterySettingsForm(IReadOnlyList<BatteryProfile> profiles, BatteryProfile inUse, double paramCapacityAh,
            Action<string, Action> guarded, Action<IReadOnlyList<BatteryProfile>, BatteryProfile> save, Func<Size, Point> place)
        {
            _place = place;
            _guarded = guarded;
            _save = save;
            _profiles = profiles.ToList();
            _index = _profiles.FindIndex(p => BatteryProfile.SameName(p.Name, inUse.Name));
            if (_index < 0)
            {
                _index = 0;
                if (_profiles.Count < BatteryProfile.MaxProfiles) // one more than the most would push the last one out
                {
                    _profiles.Insert(0, inUse); // nothing saved yet, or the profile in use is not in the list
                }
            }

            SetUpWindow();
            BuildRows(paramCapacityAh);
            ShowProfileList();
            ShowSelected();
            Subscribe();
        }

        private void SetUpWindow()
        {
            Text = "Battery settings";
            Font = _font;
            AutoScaleMode = AutoScaleMode.None; // every size follows from the font
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true; // the Quick Data window normally is: do not open behind it
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            BackColor = Theme.Background;
            ForeColor = Theme.TitleText;
            Padding = new Padding(8);
        }

        private void BuildRows(double paramCapacityAh)
        {
            for (int n = 1; n <= QuickDataOptions.MaxCells; n++)
            {
                Series.Items.Add(n.ToString(CultureInfo.InvariantCulture) + "S");
            }

            string capacityHint = paramCapacityAh > 0
                ? string.Format(CultureInfo.InvariantCulture, "Ah   empty = BATT_CAPACITY ({0:0.0} Ah)", paramCapacityAh)
                : "Ah   empty = BATT_CAPACITY";
            AddRow("Profile", Profile, 2);
            AddRow(string.Empty, NewButton, 1, DeleteButton);
            AddRow("Name", ProfileName, 2);
            AddRow("Series", Series, 1);
            AddRow("Capacity", Capacity, 1, MakeLabel(capacityHint), 2);
            AddRow("Extra load", ExtraLoad, 1, MakeLabel("W   0 = off"), 2);
            Label yellow = MakeLabel("yellow"), red = MakeLabel("red");
            yellow.ForeColor = Theme.Yellow;
            red.ForeColor = Theme.Red;
            AddRow(string.Empty, yellow, 1, red);
            AddLimitRow("Cell voltage below", CellWarn, CellCrit, "V");
            AddRow("   whole pack", _packWarn, 1, _packCrit, 1, "V");
            AddLimitRow("Current from", CurrentWarn, CurrentCrit, "A");
            AddLimitRow("Ground speed from", SpeedWarn, SpeedCrit, "m/s");
            Error.ForeColor = Theme.Red;
            int row = _grid.RowCount++;
            _grid.Controls.Add(Error, 0, row);
            _grid.SetColumnSpan(Error, _grid.ColumnCount);
            AddRow(string.Empty, SaveButton, 1, CancelEdit);
            Controls.Add(_grid);
            AcceptButton = SaveButton;
            CancelButton = CancelEdit;
        }

        private void Subscribe()
        {
            Profile.SelectedIndexChanged += (s, e) => Run("profile list", SwitchProfile);
            Series.SelectedIndexChanged += (s, e) => Run("series", ShowPackVolts);
            CellWarn.TextChanged += (s, e) => Run("cell voltage", ShowPackVolts);
            CellCrit.TextChanged += (s, e) => Run("cell voltage", ShowPackVolts);
            NewButton.Click += (s, e) => Run("new profile", AddProfile);
            DeleteButton.Click += (s, e) => Run("delete profile", DeleteProfile);
            SaveButton.Click += (s, e) => Run("save battery settings", SaveAll);
            CancelEdit.Click += (s, e) => Run("cancel battery settings", Close);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Run("placing battery settings", () => Location = _place(Size)); // the size is known now, and nothing is shown yet
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                _font.Dispose();
            }
        }

        private void Run(string what, Action action)
        {
            if (!_filling)
            {
                _guarded(what, action);
            }
        }

        private static ComboBox MakeList() => new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };

        private static Button MakeButton(string text) => new Button
        {
            Text = text,
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.ButtonHover,
            ForeColor = Theme.TitleText,
        };

        private static Label MakeLabel(string text) => new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };

        private void AddRow(string label, Control first, int firstSpan, Control? second = null, int secondSpan = 1, string? unit = null)
        {
            int row = _grid.RowCount++;
            _grid.Controls.Add(MakeLabel(label), 0, row);
            Put(first, 1, row, firstSpan);
            if (second != null)
            {
                Put(second, 1 + firstSpan, row, secondSpan);
            }

            if (unit != null)
            {
                _grid.Controls.Add(MakeLabel(unit), 3, row);
            }
        }

        // One limit in its two colours; each field says which one it is (for screen readers).
        private void AddLimitRow(string label, TextBox yellow, TextBox red, string unit)
        {
            AddRow(label, yellow, 1, red, 1, unit);
            yellow.AccessibleName = label + ", yellow";
            red.AccessibleName = label + ", red";
        }

        private void Put(Control c, int column, int row, int span)
        {
            if (c is TextBox || c is ComboBox)
            {
                c.BackColor = Theme.Slate;
                c.ForeColor = Theme.Value;
                c.Width = Font.Height * 5 * span; // in proportion to the font, so it follows the Windows scale
            }

            _grid.Controls.Add(c, column, row);
            _grid.SetColumnSpan(c, span);
        }

        private void ShowProfileList()
        {
            _filling = true;
            try
            {
                Profile.Items.Clear();
                foreach (BatteryProfile p in _profiles)
                {
                    Profile.Items.Add(p.Name);
                }

                Profile.SelectedIndex = _index;
                NewButton.Enabled = _profiles.Count < BatteryProfile.MaxProfiles;
                DeleteButton.Enabled = _profiles.Count > 1;
            }
            finally
            {
                _filling = false;
            }
        }

        // Fields from the profile being edited.
        private void ShowSelected()
        {
            _filling = true;
            try
            {
                BatteryProfile p = _profiles[_index];
                ProfileName.Text = p.Name;
                Series.SelectedIndex = p.Cells - 1;
                Capacity.Text = p.CapacityAh > 0 ? Number(p.CapacityAh, "0.0##") : string.Empty;
                ExtraLoad.Text = Number(p.ExtraLoadW, "0.##");
                CellWarn.Text = CellText(p.WarningV, p.Cells);
                CellCrit.Text = CellText(p.CriticalV, p.Cells);
                CurrentWarn.Text = Number(p.CurrentWarningA, "0.##");
                CurrentCrit.Text = Number(p.CurrentCriticalA, "0.##");
                SpeedWarn.Text = Number(p.GroundSpeedWarningMps, "0.##");
                SpeedCrit.Text = Number(p.GroundSpeedCriticalMps, "0.##");
            }
            finally
            {
                _filling = false;
            }

            ShowPackVolts();
            Error.Text = NoError;
        }

        private static string Number(double v, string format) => v.ToString(format, CultureInfo.InvariantCulture);

        private int Cells => Series.SelectedIndex + 1;

        private void ShowPackVolts()
        {
            _packWarn.Text = VoltsOrDashes(PackVolts(CellWarn, _profiles[_index].WarningV));
            _packCrit.Text = VoltsOrDashes(PackVolts(CellCrit, _profiles[_index].CriticalV));
        }

        private static string VoltsOrDashes(double volts) => double.IsNaN(volts) ? "--" : Number(volts, "0.00");

        private static string CellText(double packVolts, int cells) => Number(packVolts / cells, "0.00#");

        // The field shows a rounded cell voltage: left as it is, the profile keeps its exact pack voltage.
        private double PackVolts(TextBox cell, double saved) =>
            Cells == _profiles[_index].Cells && cell.Text == CellText(saved, Cells)
                ? saved
                : BatteryProfile.PackVolts(BatteryProfile.ParseNumber(cell.Text), Cells);

        /// <summary>Pack voltages as shown (for tests).</summary>
        internal string PackText => _packWarn.Text + " / " + _packCrit.Text;

        // Fields into the profile being edited; false (with the reason shown) when something is wrong.
        private bool TryReadFields()
        {
            var p = new BatteryProfile
            {
                Name = ProfileName.Text.Trim(),
                Cells = Cells,
                CapacityAh = string.IsNullOrWhiteSpace(Capacity.Text) ? 0 : BatteryProfile.ParseNumber(Capacity.Text),
                ExtraLoadW = BatteryProfile.ParseNumber(ExtraLoad.Text),
                WarningV = PackVolts(CellWarn, _profiles[_index].WarningV),
                CriticalV = PackVolts(CellCrit, _profiles[_index].CriticalV),
                CurrentWarningA = BatteryProfile.ParseNumber(CurrentWarn.Text),
                CurrentCriticalA = BatteryProfile.ParseNumber(CurrentCrit.Text),
                GroundSpeedWarningMps = BatteryProfile.ParseNumber(SpeedWarn.Text),
                GroundSpeedCriticalMps = BatteryProfile.ParseNumber(SpeedCrit.Text),
            };
            string? problem = p.Problem()
                ?? (_profiles.Where((q, i) => i != _index).Any(q => BatteryProfile.SameName(q.Name, p.Name)) ? "This name is already used" : null);
            Error.Text = problem ?? NoError;
            if (problem != null)
            {
                return false;
            }

            _profiles[_index] = p;
            return true;
        }

        private void SwitchProfile()
        {
            int to = Profile.SelectedIndex;
            if (to == _index)
            {
                return;
            }

            bool taken = TryReadFields(); // keeps this profile's edits; a wrong value must be corrected first
            if (taken)
            {
                _index = to;
            }

            ShowProfileList();
            if (taken)
            {
                ShowSelected();
            }
        }

        private void AddProfile()
        {
            if (_profiles.Count >= BatteryProfile.MaxProfiles || !TryReadFields())
            {
                return;
            }

            int n = _profiles.Count + 1;
            while (_profiles.Any(p => BatteryProfile.SameName(p.Name, NewName(n))))
            {
                n++;
            }

            _profiles.Add(_profiles[_index].Copy(NewName(n)));
            _index = _profiles.Count - 1;
            ShowProfileList();
            ShowSelected();
            ProfileName.Focus();
            ProfileName.SelectAll();
        }

        private static string NewName(int n) => "Profile " + n.ToString(CultureInfo.InvariantCulture);

        private void DeleteProfile()
        {
            if (_profiles.Count <= 1)
            {
                return;
            }

            _profiles.RemoveAt(_index);
            _index = Math.Min(_index, _profiles.Count - 1);
            ShowProfileList();
            ShowSelected();
        }

        private void SaveAll()
        {
            if (TryReadFields())
            {
                _save(_profiles, _profiles[_index]);
                Close();
            }
        }
    }
}
