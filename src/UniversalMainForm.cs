using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AkkuSaver
{
    /// <summary>Einfaches Bedienfenster für herstellerspezifische Nicht-Dell-Schnittstellen.</summary>
    internal sealed class UniversalMainForm : Form
    {
        private readonly IChargeController _controller;
        private readonly IChargeControllerInfo _info;
        private readonly Label _status;
        private readonly Label _device;
        private readonly Label _persistence;
        private readonly NumericUpDown _start;
        private readonly NumericUpDown _stop;
        private readonly Button _apply;
        private readonly Button _reset;
        private readonly Button _copyError;
        private bool _busy;
        private string _lastError;
        private BiosState _state;
        private bool _dpiScaled;

        public UniversalMainForm(IChargeController controller)
        {
            _controller = controller;
            _info = controller as IChargeControllerInfo;
            if (_info == null) throw new ArgumentException("Für dieses Fenster werden Controller-Informationen benötigt.");

            Text = "Akku-Saver";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            AutoScaleMode = AutoScaleMode.None;
            MaximizeBox = false;
            MinimizeBox = true;
            ClientSize = new Size(520, 420);
            BackColor = Color.FromArgb(0xF1, 0xF5, 0xF9);
            Font = new Font("Segoe UI", 10f);

            Label title = MakeLabel("Akku-Saver", 24, 18, 470, 38, 22f, true, Color.FromArgb(0x0F, 0x17, 0x2A));
            Controls.Add(title);
            _device = MakeLabel(_info.DisplayName, 26, 60, 468, 24, 10f, false, Color.FromArgb(0x64, 0x74, 0x8B));
            Controls.Add(_device);

            Panel card = new Panel();
            card.Location = new Point(24, 98);
            card.Size = new Size(472, 205);
            card.BackColor = Color.White;
            card.BorderStyle = BorderStyle.FixedSingle;
            Controls.Add(card);

            Label caption = MakeLabel(_info.LimitLabel, 20, 16, 430, 30, 15f, true, Color.FromArgb(0x0F, 0x17, 0x2A));
            card.Controls.Add(caption);
            _status = MakeLabel("Einstellungen werden gelesen…", 20, 54, 430, 36, 11f, true, Color.FromArgb(0x51, 0x65, 0x7B));
            card.Controls.Add(_status);

            _start = new NumericUpDown();
            _start.Location = new Point(24, 113);
            _start.Size = new Size(92, 28);
            _start.Minimum = 0;
            _start.Maximum = 99;
            _start.Visible = _info.UiKind == ChargeUiKind.Thresholds;
            card.Controls.Add(_start);
            Label startCaption = MakeLabel("Wieder laden ab (%)", 24, 145, 190, 22, 9.5f, false, Color.FromArgb(0x64, 0x74, 0x8B));
            startCaption.Visible = _info.UiKind == ChargeUiKind.Thresholds;
            card.Controls.Add(startCaption);

            _stop = new NumericUpDown();
            _stop.Location = new Point(236, 113);
            _stop.Size = new Size(92, 28);
            _stop.Minimum = 1;
            _stop.Maximum = 100;
            _stop.Value = 80;
            _stop.Visible = _info.UiKind == ChargeUiKind.Thresholds;
            card.Controls.Add(_stop);
            Label stopCaption = MakeLabel("Laden stoppen bei (%)", 236, 145, 205, 22, 9.5f, false, Color.FromArgb(0x64, 0x74, 0x8B));
            stopCaption.Visible = _info.UiKind == ChargeUiKind.Thresholds;
            card.Controls.Add(stopCaption);

            _apply = new Button();
            _apply.Location = new Point(24, 365);
            _apply.Size = new Size(310, 42);
            _apply.Text = _info.UiKind == ChargeUiKind.Thresholds ? "Ladegrenze übernehmen" : "Erhaltungsmodus aktivieren";
            _apply.UseVisualStyleBackColor = true;
            _apply.Click += async delegate { await ApplyAsync(); };
            Controls.Add(_apply);

            _reset = new Button();
            _reset.Location = new Point(344, 365);
            _reset.Size = new Size(152, 42);
            _reset.Text = "Normales Laden";
            _reset.UseVisualStyleBackColor = true;
            _reset.Click += async delegate { await ResetAsync(); };
            Controls.Add(_reset);

            _persistence = MakeLabel(_info.PersistenceNote, 26, 311, 468, 40, 9f, false, Color.FromArgb(0x64, 0x74, 0x8B));
            Controls.Add(_persistence);

            _copyError = new Button();
            _copyError.Location = new Point(344, 311);
            _copyError.Size = new Size(152, 40);
            _copyError.Text = "Fehlertext kopieren";
            _copyError.Visible = false;
            _copyError.UseVisualStyleBackColor = true;
            _copyError.Click += delegate
            {
                if (string.IsNullOrEmpty(_lastError)) return;
                try
                {
                    Clipboard.SetText(_lastError);
                    _copyError.Text = "Fehlertext kopiert";
                }
                catch
                {
                    MessageBox.Show(this, _lastError, "Akku-Saver – Fehlerdetails", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            Controls.Add(_copyError);
            Shown += async delegate { await LoadStateAsync(); };
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (_dpiScaled) return;
            _dpiScaled = true;
            float scale;
            using (Graphics graphics = CreateGraphics()) scale = graphics.DpiX / 96f;
            if (scale <= 1.01f) return;
            ScaleControls(Controls, scale);
            ClientSize = new Size((int)Math.Round(520f * scale), (int)Math.Round(420f * scale));
            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(workArea.X + (workArea.Width - Width) / 2,
                workArea.Y + (workArea.Height - Height) / 2);
        }

        private static void ScaleControls(Control.ControlCollection controls, float scale)
        {
            foreach (Control control in controls)
            {
                control.Location = new Point((int)Math.Round(control.Left * scale), (int)Math.Round(control.Top * scale));
                control.Size = new Size((int)Math.Round(control.Width * scale), (int)Math.Round(control.Height * scale));
                if (control.HasChildren) ScaleControls(control.Controls, scale);
            }
        }

        private static Label MakeLabel(string text, int x, int y, int width, int height, float size, bool bold, Color color)
        {
            Label label = new Label();
            label.AutoSize = false;
            label.Text = text;
            label.Location = new Point(x, y);
            label.Size = new Size(width, height);
            label.ForeColor = color;
            label.Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.AutoEllipsis = true;
            return label;
        }

        private async Task LoadStateAsync()
        {
            if (_busy) return;
            SetBusy(true);
            try
            {
                BiosState state = await Task.Run(delegate { return _controller.ReadState(); });
                ShowState(state);
            }
            catch (Exception ex)
            {
                _state = null;
                ShowError(ex.Message);
                _apply.Enabled = false;
                _reset.Enabled = false;
                _start.Enabled = false;
                _stop.Enabled = false;
            }
            finally { SetBusy(false); }
        }

        private async Task ApplyAsync()
        {
            if (_busy || _state == null || _state.ReadOnly) return;
            SetBusy(true);
            _status.Text = "Änderung wird an die Hersteller-Schnittstelle gesendet…";
            try
            {
                int start = (int)_start.Value;
                int stop = (int)_stop.Value;
                BiosState state = await Task.Run(delegate { return _controller.ApplyCustom(start, stop); });
                ShowState(state);
                _status.Text = "Änderung übernommen und zurückgelesen.";
            }
            catch (Exception ex)
            {
                ShowError(ex.Message);
            }
            finally { SetBusy(false); }
        }

        private async Task ResetAsync()
        {
            if (_busy || _state == null || _state.ReadOnly) return;
            SetBusy(true);
            _status.Text = "Normaler Lademodus wird gesetzt…";
            try
            {
                BiosState state = await Task.Run(delegate { return _controller.ApplyStandard(); });
                ShowState(state);
                _status.Text = "Normales Laden ist aktiv.";
            }
            catch (Exception ex)
            {
                ShowError(ex.Message);
            }
            finally { SetBusy(false); }
        }

        private void ShowError(string message)
        {
            _lastError = message ?? string.Empty;
            _status.Text = _lastError;
            _status.ForeColor = Color.FromArgb(0xDC, 0x26, 0x26);
            _persistence.Visible = false;
            _copyError.Text = "Fehlertext kopieren";
            _copyError.Visible = true;
        }

        private void ShowState(BiosState state)
        {
            _state = state;
            _lastError = null;
            _persistence.Visible = true;
            _copyError.Visible = false;
            _status.ForeColor = Color.FromArgb(0x15, 0x80, 0x3D);
            if (_info.UiKind == ChargeUiKind.Thresholds)
            {
                _start.Minimum = state.StartMin;
                _start.Maximum = state.StartMax;
                _stop.Minimum = state.StopMin;
                _stop.Maximum = state.StopMax;
                _start.Value = Math.Max(_start.Minimum, Math.Min(_start.Maximum, state.Start));
                _stop.Value = Math.Max(_stop.Minimum, Math.Min(_stop.Maximum, state.Stop));
                _status.Text = state.IsCustom
                    ? "Aktiv · Start " + state.Start + " % · Stopp " + state.Stop + " %"
                    : "Keine eigene Ladegrenze aktiv.";
            }
            else
            {
                _status.Text = state.LimitActive
                    ? "Aktiv · " + state.LimitLabel + " (ca. " + state.FixedLimit + " %)"
                    : "Nicht aktiv · normales Laden";
                _apply.Text = state.LimitActive ? "Erhaltungsmodus aktiv" : "Erhaltungsmodus aktivieren";
            }
            bool canEdit = !state.ReadOnly;
            _apply.Enabled = canEdit && (_info.UiKind == ChargeUiKind.Thresholds || !state.LimitActive);
            _reset.Enabled = canEdit && (_info.UiKind == ChargeUiKind.Thresholds || state.LimitActive);
            _start.Enabled = canEdit && _info.UiKind == ChargeUiKind.Thresholds;
            _stop.Enabled = canEdit && _info.UiKind == ChargeUiKind.Thresholds;
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            UseWaitCursor = busy;
            if (busy)
            {
                _apply.Enabled = false;
                _reset.Enabled = false;
                _start.Enabled = false;
                _stop.Enabled = false;
            }
            else if (_state == null)
            {
                _apply.Enabled = false;
                _reset.Enabled = false;
                _start.Enabled = false;
                _stop.Enabled = false;
            }
            else
            {
                bool thresholds = _info.UiKind == ChargeUiKind.Thresholds;
                bool canEdit = !_state.ReadOnly;
                _apply.Enabled = canEdit && (thresholds || !_state.LimitActive);
                _reset.Enabled = canEdit && (thresholds || _state.LimitActive);
                _start.Enabled = canEdit && thresholds;
                _stop.Enabled = canEdit && thresholds;
            }
        }
    }
}
