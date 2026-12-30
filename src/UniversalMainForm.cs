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
        private readonly Label _startCaption;
        private readonly Label _stopCaption;
        private readonly NumericUpDown _start;
        private readonly NumericUpDown _stop;
        private readonly Button _apply;
        private readonly Button _reset;
        private readonly Button _copyError;
        private readonly Timer _warningTimer;
        private readonly NotifyIcon _notifyIcon;
        private bool _busy;
        private bool _dpiScaled;
        private bool _manualWarningMode;
        private bool _manualWarningsEnabled;
        private bool _haveWarningZone;
        private int _lastWarningZone;
        private int _manualStart = 70;
        private int _manualStop = 80;
        private PowerLineStatus _lastPowerLine;
        private string _lastError;
        private BiosState _state;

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
            _startCaption = MakeLabel("Wieder laden ab (%)", 24, 145, 190, 22, 9.5f, false, Color.FromArgb(0x64, 0x74, 0x8B));
            _startCaption.Visible = _info.UiKind == ChargeUiKind.Thresholds;
            card.Controls.Add(_startCaption);

            _stop = new NumericUpDown();
            _stop.Location = new Point(236, 113);
            _stop.Size = new Size(92, 28);
            _stop.Minimum = 1;
            _stop.Maximum = 100;
            _stop.Value = 80;
            _stop.Visible = _info.UiKind == ChargeUiKind.Thresholds;
            card.Controls.Add(_stop);
            _stopCaption = MakeLabel("Laden stoppen bei (%)", 236, 145, 205, 22, 9.5f, false, Color.FromArgb(0x64, 0x74, 0x8B));
            _stopCaption.Visible = _info.UiKind == ChargeUiKind.Thresholds;
            card.Controls.Add(_stopCaption);

            _apply = new Button();
            _apply.Location = new Point(24, 365);
            _apply.Size = new Size(310, 42);
            _apply.Text = _info.UiKind == ChargeUiKind.Thresholds ? "Ladegrenze übernehmen" : "Erhaltungsmodus aktivieren";
            _apply.UseVisualStyleBackColor = true;
            _apply.Click += async delegate
            {
                if (_manualWarningMode) StartManualWarnings();
                else await ApplyAsync();
            };
            Controls.Add(_apply);

            _reset = new Button();
            _reset.Location = new Point(344, 365);
            _reset.Size = new Size(152, 42);
            _reset.Text = "Normales Laden";
            _reset.UseVisualStyleBackColor = true;
            _reset.Click += async delegate
            {
                if (_manualWarningMode) StopManualWarnings();
                else await ResetAsync();
            };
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

            _warningTimer = new Timer();
            _warningTimer.Interval = 10000;
            _warningTimer.Tick += delegate { CheckManualWarnings(); };

            _notifyIcon = new NotifyIcon();
            _notifyIcon.Text = "Akku-Saver – Akku-Erinnerungen";
            try { _notifyIcon.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { _notifyIcon.Icon = SystemIcons.Application; }
            if (_notifyIcon.Icon == null) _notifyIcon.Icon = SystemIcons.Application;
            _notifyIcon.DoubleClick += delegate
            {
                Show();
                WindowState = FormWindowState.Normal;
                Activate();
            };

            Shown += async delegate { await LoadStateAsync(); };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_warningTimer != null) _warningTimer.Dispose();
                if (_notifyIcon != null)
                {
                    _notifyIcon.Visible = false;
                    _notifyIcon.Dispose();
                }
            }
            base.Dispose(disposing);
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
                EnterManualWarningMode();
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

        private void EnterManualWarningMode()
        {
            _manualWarningMode = true;
            _manualWarningsEnabled = false;
            _haveWarningZone = false;
            _manualStart = 70;
            _manualStop = 80;

            _start.Minimum = 0;
            _start.Maximum = 99;
            _start.Value = _manualStart;
            _start.Visible = true;
            _startCaption.Visible = true;
            _start.Enabled = true;

            _stop.Minimum = 1;
            _stop.Maximum = 100;
            _stop.Value = _manualStop;
            _stop.Visible = true;
            _stopCaption.Visible = true;
            _stop.Enabled = true;

            _apply.Text = "Erinnerungen starten";
            _reset.Text = "Erinnerungen stoppen";
            _apply.Enabled = true;
            _reset.Enabled = false;
            _status.Text = "Keine bestätigte Ladeschnittstelle. Manueller Erinnerungsmodus verfügbar.";
            _status.ForeColor = Color.FromArgb(0xB4, 0x53, 0x09);
            _persistence.Text = "Nur Warnung: Akku-Saver muss geöffnet bleiben. Das Laden wird nicht automatisch gestoppt.";
            _persistence.Size = new Size(300, 40);
            _persistence.Visible = true;
            _copyError.Visible = true;
        }

        private void StartManualWarnings()
        {
            if (!_manualWarningMode || _busy || _manualWarningsEnabled) return;
            int start = (int)_start.Value;
            int stop = (int)_stop.Value;
            if (start >= stop)
            {
                _status.Text = "Der Startwert muss kleiner als der Stoppwert sein.";
                _status.ForeColor = Color.FromArgb(0xDC, 0x26, 0x26);
                return;
            }

            _manualStart = start;
            _manualStop = stop;
            _manualWarningsEnabled = true;
            _haveWarningZone = false;
            _lastPowerLine = SystemInformation.PowerStatus.PowerLineStatus;
            _notifyIcon.Visible = true;
            _warningTimer.Start();
            _apply.Text = "Erinnerungen laufen";
            _status.Text = "Erinnerungen aktiv · Start " + start + " % · Stopp " + stop + " %";
            _status.ForeColor = Color.FromArgb(0x15, 0x80, 0x3D);
            _persistence.Text = "Nur Erinnerung – App geöffnet lassen. Keine automatische Ladebegrenzung.";
            SetBusy(false);
            CheckManualWarnings();
        }

        private void StopManualWarnings()
        {
            if (!_manualWarningMode || !_manualWarningsEnabled) return;
            _warningTimer.Stop();
            _notifyIcon.Visible = false;
            _manualWarningsEnabled = false;
            _haveWarningZone = false;
            _apply.Text = "Erinnerungen starten";
            _status.Text = "Erinnerungen pausiert.";
            _status.ForeColor = Color.FromArgb(0x64, 0x74, 0x8B);
            _persistence.Text = "Nur Warnung: Akku-Saver muss geöffnet bleiben. Das Laden wird nicht automatisch gestoppt.";
            SetBusy(false);
        }

        private void CheckManualWarnings()
        {
            if (!_manualWarningsEnabled) return;
            try
            {
                PowerStatus power = SystemInformation.PowerStatus;
                float raw = power.BatteryLifePercent;
                if (raw < 0f || raw > 1.001f ||
                    (power.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0) return;

                int percent = (int)Math.Round(raw * 100f);
                if (percent < 0) percent = 0;
                if (percent > 100) percent = 100;
                bool plugged = power.PowerLineStatus == PowerLineStatus.Online;
                bool charging = (power.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0;
                int zone = percent >= _manualStop ? 1 : (percent <= _manualStart ? -1 : 0);
                bool changedZone = !_haveWarningZone || zone != _lastWarningZone;
                bool justPluggedIn = plugged && _lastPowerLine != PowerLineStatus.Online;

                if (zone > 0 && plugged && (changedZone || justPluggedIn))
                {
                    _status.Text = "Stoppgrenze erreicht · " + percent + " % – Netzteil abziehen.";
                    _status.ForeColor = Color.FromArgb(0xB4, 0x53, 0x09);
                    ShowManualBalloon("Ladegrenze erreicht", "Akku bei " + percent + " %. Netzteil abziehen; Akku-Saver kann das Laden nicht automatisch stoppen.");
                }
                else if (zone < 0 && changedZone)
                {
                    _status.Text = "Startgrenze erreicht · " + percent + " % – Laden manuell prüfen.";
                    _status.ForeColor = Color.FromArgb(0xB4, 0x53, 0x09);
                    string text = plugged
                        ? (charging
                            ? "Akku bei " + percent + " %, unter dem Startwert. Er lädt bereits; Akku-Saver regelt den Ladevorgang nicht."
                            : "Akku bei " + percent + " %, unter dem Startwert. Prüfe Netzteil und Ladevorgang.")
                        : "Akku bei " + percent + " %, unter dem Startwert. Netzteil anschließen, falls du laden möchtest.";
                    ShowManualBalloon("Startgrenze erreicht", text);
                }
                else if (zone == 0 && changedZone)
                {
                    _status.Text = "Erinnerungen aktiv · Start " + _manualStart + " % · Stopp " + _manualStop + " %";
                    _status.ForeColor = Color.FromArgb(0x15, 0x80, 0x3D);
                }

                _lastWarningZone = zone;
                _haveWarningZone = true;
                _lastPowerLine = power.PowerLineStatus;
            }
            catch
            {
                _status.Text = "Akku-Ladestand momentan nicht verfügbar; Erinnerungen warten.";
                _status.ForeColor = Color.FromArgb(0xB4, 0x53, 0x09);
            }
        }

        private void ShowManualBalloon(string title, string text)
        {
            if (!_notifyIcon.Visible) return;
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = text;
            _notifyIcon.BalloonTipIcon = ToolTipIcon.Warning;
            _notifyIcon.ShowBalloonTip(8000);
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
            else if (_manualWarningMode)
            {
                _apply.Enabled = !_manualWarningsEnabled;
                _reset.Enabled = _manualWarningsEnabled;
                _start.Enabled = !_manualWarningsEnabled;
                _stop.Enabled = !_manualWarningsEnabled;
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
