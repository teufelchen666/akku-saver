using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("Akku-Saver")]
[assembly: AssemblyDescription("Herstellerspezifische Ladegrenze für Laptop-Akkus unter Windows 11")]
[assembly: AssemblyProduct("Akku-Saver")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: ComVisible(false)]

namespace AkkuSaver
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                MessageBox.Show(
                    "Ein unerwarteter Fehler ist aufgetreten:\n\n" + e.Exception.Message,
                    "Akku-Saver", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };

            IChargeController controller = ChargeControllerFactory.Create();
            if (controller is DellChargeController)
            {
                using (MainForm form = new MainForm(controller))
                {
                    Application.Run(form);
                }
            }
            else
            {
                using (UniversalMainForm form = new UniversalMainForm(controller))
                {
                    Application.Run(form);
                }
            }
        }
    }

    /// <summary>
    /// Kompakte, vollständig selbst gezeichnete Oberfläche für die Ladegrenze.
    /// Alle Koordinaten sind in logischen Pixeln (96 DPI) angegeben und werden
    /// mit _s auf die tatsächliche Bildschirmskalierung umgerechnet.
    /// </summary>
    public sealed class MainForm : Form
    {
        private enum MessageKind { None, Neutral, Success, Error }

        private struct BatterySnapshot
        {
            public bool Known;
            public bool NoBattery;
            public bool Charging;
            public bool Online;
            public int Percent;
        }

        // ---------------- Farben ----------------
        private static readonly Color ColBack = Color.FromArgb(0xF1, 0xF5, 0xF9);
        private static readonly Color ColText = Color.FromArgb(0x0F, 0x17, 0x2A);
        private static readonly Color ColLabel = Color.FromArgb(0x33, 0x41, 0x55);
        private static readonly Color ColMuted = Color.FromArgb(0x64, 0x74, 0x8B);
        private static readonly Color ColDisabledText = Color.FromArgb(0x94, 0xA3, 0xB8);
        private static readonly Color ColBorder = Color.FromArgb(0xE2, 0xE8, 0xF0);
        private static readonly Color ColTrack = Color.FromArgb(0xE2, 0xE8, 0xF0);
        private static readonly Color ColAccent = Color.FromArgb(0x16, 0xA3, 0x4A);
        private static readonly Color ColAccentHover = Color.FromArgb(0x15, 0x80, 0x3D);
        private static readonly Color ColAccentPressed = Color.FromArgb(0x16, 0x65, 0x34);
        private static readonly Color ColAccentDark = Color.FromArgb(0x15, 0x80, 0x3D);
        private static readonly Color ColAccentLight = Color.FromArgb(0xDC, 0xFC, 0xE7);
        private static readonly Color ColPillGray = Color.FromArgb(0xF1, 0xF5, 0xF9);
        private static readonly Color ColChipBorder = Color.FromArgb(0xCB, 0xD5, 0xE1);
        private static readonly Color ColHoverGray = Color.FromArgb(0xF8, 0xFA, 0xFC);
        private static readonly Color ColAmber = Color.FromArgb(0xF5, 0x9E, 0x0B);
        private static readonly Color ColRed = Color.FromArgb(0xDC, 0x26, 0x26);

        // ---------------- Layout (logische Pixel) ----------------
        private const float ClientW = 560f;
        private const float ClientH = 678f;
        private const float CardX = 24f;
        private const float CardW = 512f;
        private const float CardBatteryY = 84f;
        private const float CardBatteryH = 136f;
        private const float CardLimitY = 236f;
        private const float CardLimitH = 326f;
        private const float InnerRight = 516f;
        private const float TrackX1 = 55f;
        private const float TrackX2 = 505f;
        private const float StopY = 337f;
        private const float StartY = 421f;
        private const float KnobR = 10.5f;
        private const float ChipW = 58f;
        private const float ChipH = 28f;
        private const float ChipGap = 8f;
        private const float ChipY = 456f;
        private const int MinGap = 5;

        private static readonly int[] PresetValues = new int[] { 60, 70, 80, 90 };
        private static readonly RectangleF ApplyRect = new RectangleF(44f, 500f, 304f, 44f);
        private static readonly RectangleF ResetRect = new RectangleF(360f, 500f, 156f, 44f);
        private static readonly RectangleF StopHitRect = new RectangleF(36f, 317f, 488f, 40f);
        private static readonly RectangleF StartHitRect = new RectangleF(36f, 401f, 488f, 40f);
        private static readonly RectangleF RefreshRect = new RectangleF(420f, 570f, 96f, 26f);

        // ---------------- Zustand ----------------
        private readonly IChargeController _controller;
        private float _s = 1f;
        private BiosState _state;
        private bool _stateLoaded;
        private bool _slidersInitialized;
        private bool _busy;
        private bool _initialLoadStarted;
        private int _stopValue = 80;
        private int _startValue = 75;
        private string _message;
        private MessageKind _messageKind = MessageKind.None;
        private string _hover;
        private string _pressed;
        private bool _draggingStop;
        private bool _draggingStart;

        // ---------------- Schriften ----------------
        private readonly Font _fTitle;
        private readonly Font _fSubtitle;
        private readonly Font _fPercent;
        private readonly Font _fStatusPrimary;
        private readonly Font _fStatusSecondary;
        private readonly Font _fCardTitle;
        private readonly Font _fLabel;
        private readonly Font _fSliderValue;
        private readonly Font _fRange;
        private readonly Font _fChip;
        private readonly Font _fButton;
        private readonly Font _fResetButton;
        private readonly Font _fPill;
        private readonly Font _fInfo;
        private readonly Font _fLink;
        private readonly Font _fMessage;
        private readonly Font _fSmall;

        private readonly Timer _timer;

        public MainForm(IChargeController controller)
        {
            if (controller == null) throw new ArgumentNullException("controller");
            _controller = controller;

            Text = "Akku-Saver";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(80, 60);
            ClientSize = new Size((int)ClientW, (int)ClientH);
            BackColor = ColBack;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            UpdateStyles();

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                // Kein eigenes Icon verfügbar (z. B. bei Vorschau-Builds).
            }

            _fTitle = new Font("Segoe UI", 22f, FontStyle.Bold, GraphicsUnit.Point);
            _fSubtitle = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            _fPercent = new Font("Segoe UI", 30f, FontStyle.Bold, GraphicsUnit.Point);
            _fStatusPrimary = new Font("Segoe UI Semibold", 10.5f, FontStyle.Regular, GraphicsUnit.Point);
            _fStatusSecondary = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            _fCardTitle = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Point);
            _fLabel = new Font("Segoe UI", 10.5f, FontStyle.Regular, GraphicsUnit.Point);
            _fSliderValue = new Font("Segoe UI", 15f, FontStyle.Bold, GraphicsUnit.Point);
            _fRange = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
            _fChip = new Font("Segoe UI Semibold", 9f, FontStyle.Regular, GraphicsUnit.Point);
            _fButton = new Font("Segoe UI Semibold", 10.5f, FontStyle.Regular, GraphicsUnit.Point);
            _fResetButton = new Font("Segoe UI Semibold", 10f, FontStyle.Regular, GraphicsUnit.Point);
            _fPill = new Font("Segoe UI Semibold", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
            _fInfo = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            _fLink = new Font("Segoe UI Semibold", 9f, FontStyle.Regular, GraphicsUnit.Point);
            _fMessage = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            _fSmall = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);

            _timer = new Timer();
            _timer.Interval = 2000;
            _timer.Tick += delegate
            {
                Invalidate(Rectangle.Round(R(CardX, CardBatteryY, CardW, CardBatteryH)));
            };
            _timer.Start();
        }

        // ------------------------------------------------------------------
        // Lebenszyklus
        // ------------------------------------------------------------------

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            using (Graphics g = CreateGraphics())
            {
                _s = g.DpiX / 96f;
            }
            if (_s <= 0f) _s = 1f;
            ClientSize = new Size((int)Math.Round(ClientW * _s), (int)Math.Round(ClientH * _s));
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + (wa.Height - Height) / 2);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!_initialLoadStarted)
            {
                _initialLoadStarted = true;
                LoadStateAsync(true);
            }
            UpdateCursor(HitTest(PointToClient(Cursor.Position)));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_timer != null) _timer.Dispose();
                DisposeFonts(_fTitle, _fSubtitle, _fPercent, _fStatusPrimary, _fStatusSecondary,
                    _fCardTitle, _fLabel, _fSliderValue, _fRange, _fChip, _fButton, _fResetButton,
                    _fPill, _fInfo, _fLink, _fMessage, _fSmall);
            }
            base.Dispose(disposing);
        }

        private static void DisposeFonts(params Font[] fonts)
        {
            foreach (Font f in fonts)
            {
                if (f != null) f.Dispose();
            }
        }

        // ------------------------------------------------------------------
        // Skalierung & Zeichen-Helfer
        // ------------------------------------------------------------------

        private float S(float v)
        {
            return v * _s;
        }

        private RectangleF R(float x, float y, float w, float h)
        {
            return new RectangleF(x * _s, y * _s, w * _s, h * _s);
        }

        private PointF ToLogical(Point p)
        {
            return new PointF(p.X / _s, p.Y / _s);
        }

        private static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d <= 0.01f)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private void FillRound(Graphics g, RectangleF rect, float radiusLogical, Color color)
        {
            using (GraphicsPath p = RoundRect(rect, radiusLogical * _s))
            using (SolidBrush b = new SolidBrush(color))
            {
                g.FillPath(b, p);
            }
        }

        private void StrokeRound(Graphics g, RectangleF rect, float radiusLogical, Color color, float widthLogical)
        {
            float w = Math.Max(1f, widthLogical * _s);
            RectangleF r = rect;
            r.Inflate(-w / 2f, -w / 2f);
            using (GraphicsPath p = RoundRect(r, Math.Max(0f, radiusLogical * _s - w / 2f)))
            using (Pen pen = new Pen(color, w))
            {
                g.DrawPath(pen, p);
            }
        }

        private void DrawText(Graphics g, string text, Font font, Color color, RectangleF logicalRect, ContentAlignment align)
        {
            RectangleF r = new RectangleF(logicalRect.X * _s, logicalRect.Y * _s, logicalRect.Width * _s, logicalRect.Height * _s);
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.FormatFlags |= StringFormatFlags.NoWrap;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                switch (align)
                {
                    case ContentAlignment.TopLeft:
                        sf.Alignment = StringAlignment.Near; sf.LineAlignment = StringAlignment.Near; break;
                    case ContentAlignment.TopCenter:
                        sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Near; break;
                    case ContentAlignment.TopRight:
                        sf.Alignment = StringAlignment.Far; sf.LineAlignment = StringAlignment.Near; break;
                    case ContentAlignment.MiddleLeft:
                        sf.Alignment = StringAlignment.Near; sf.LineAlignment = StringAlignment.Center; break;
                    case ContentAlignment.MiddleCenter:
                        sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center; break;
                    case ContentAlignment.MiddleRight:
                        sf.Alignment = StringAlignment.Far; sf.LineAlignment = StringAlignment.Center; break;
                    default:
                        sf.Alignment = StringAlignment.Near; sf.LineAlignment = StringAlignment.Near; break;
                }
                g.DrawString(text, font, b, r, sf);
            }
        }

        private void DrawWrapped(Graphics g, string text, Font font, Color color, RectangleF logicalRect)
        {
            RectangleF r = new RectangleF(logicalRect.X * _s, logicalRect.Y * _s, logicalRect.Width * _s, logicalRect.Height * _s);
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat sf = new StringFormat(StringFormat.GenericDefault))
            {
                sf.Alignment = StringAlignment.Near;
                sf.LineAlignment = StringAlignment.Near;
                sf.Trimming = StringTrimming.Word;
                g.DrawString(text, font, b, r, sf);
            }
        }

        private float MeasureLogical(Graphics g, string text, Font font)
        {
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.FormatFlags |= StringFormatFlags.NoWrap;
                return g.MeasureString(text, font, 4000, sf).Width / _s;
            }
        }

        // ------------------------------------------------------------------
        // Zeichnen
        // ------------------------------------------------------------------

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(ColBack);

            DrawHeader(g);
            DrawBatteryCard(g);
            DrawLimitCard(g);
            DrawFooter(g);
        }

        private void DrawHeader(Graphics g)
        {
            DrawText(g, "Akku-Saver", _fTitle, ColText, new RectangleF(24f, 13f, 420f, 40f), ContentAlignment.MiddleLeft);
            DrawText(g, "Ladegrenze für " + _controller.DeviceName, _fSubtitle, ColMuted,
                new RectangleF(25f, 55f, 500f, 20f), ContentAlignment.MiddleLeft);
        }

        private void DrawCard(Graphics g, RectangleF rect, float radius)
        {
            FillRound(g, rect, radius, Color.White);
            StrokeRound(g, rect, radius, ColBorder, 1f);
        }

        private static BatterySnapshot ReadBattery()
        {
            BatterySnapshot b = new BatterySnapshot();
            try
            {
                PowerStatus ps = SystemInformation.PowerStatus;
                b.NoBattery = (ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0;
                b.Charging = (ps.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0;
                b.Online = ps.PowerLineStatus == PowerLineStatus.Online;
                float p = ps.BatteryLifePercent;
                if (!b.NoBattery && p >= 0f && p <= 1.001f)
                {
                    b.Known = true;
                    b.Percent = (int)Math.Round(p * 100f);
                    if (b.Percent > 100) b.Percent = 100;
                    if (b.Percent < 0) b.Percent = 0;
                }
            }
            catch
            {
                b.Known = false;
            }
            return b;
        }

        private void DrawBatteryCard(Graphics g)
        {
            DrawCard(g, R(CardX, CardBatteryY, CardW, CardBatteryH), 16f);

            BatterySnapshot b = ReadBattery();
            int limit = (_state != null) ? _state.EffectiveStopLimit : 0;

            string pctText = b.Known ? b.Percent + " %" : "–";
            DrawText(g, pctText, _fPercent, ColText, new RectangleF(44f, 92f, 250f, 54f), ContentAlignment.MiddleLeft);

            string line1;
            string line2;
            Color dot;
            if (b.NoBattery || !b.Known)
            {
                line1 = "Kein Akku erkannt";
                line2 = "Batteriestatus nicht verfügbar";
                dot = ColMuted;
            }
            else if (b.Charging)
            {
                line1 = "Wird geladen";
                line2 = "Netzteil verbunden";
                dot = ColAccent;
            }
            else if (b.Online)
            {
                if (b.Percent >= 99)
                {
                    line1 = "Voll";
                    line2 = "Netzteil verbunden";
                    dot = ColAccent;
                }
                else if (limit > 0 && b.Percent >= limit)
                {
                    line1 = "Ladegrenze erreicht";
                    line2 = "Netzteil verbunden · Limit " + limit + " %";
                    dot = ColAccent;
                }
                else
                {
                    line1 = "Am Netzteil";
                    line2 = "Netzteil verbunden · lädt nicht";
                    dot = ColAmber;
                }
            }
            else
            {
                line1 = "Entlädt";
                line2 = "Netzteil nicht verbunden";
                dot = (b.Percent <= 20) ? ColRed : ColMuted;
            }

            DrawText(g, line1, _fStatusPrimary, ColLabel, new RectangleF(290f, 98f, 226f, 24f), ContentAlignment.MiddleRight);
            float line1W = MeasureLogical(g, line1, _fStatusPrimary);
            float dotCx = InnerRight - line1W - 11f;
            using (SolidBrush db = new SolidBrush(dot))
            {
                g.FillEllipse(db, S(dotCx - 4f), S(106f), S(8f), S(8f));
            }
            DrawText(g, line2, _fStatusSecondary, ColMuted, new RectangleF(270f, 122f, 246f, 20f), ContentAlignment.MiddleRight);

            // Batterie-Balken
            RectangleF track = R(44f, 156f, 472f, 18f);
            FillRound(g, track, 9f, ColTrack);
            float frac = b.Known ? Math.Max(0f, Math.Min(1f, b.Percent / 100f)) : 0f;
            if (frac > 0f)
            {
                float w = track.Width * frac;
                if (w < track.Height) w = track.Height;
                RectangleF fill = new RectangleF(track.X, track.Y, w, track.Height);
                bool low = b.Known && b.Percent <= 20;
                Color c1 = low ? Color.FromArgb(0xF8, 0x71, 0x71) : Color.FromArgb(0x34, 0xD3, 0x99);
                Color c2 = low ? Color.FromArgb(0xDC, 0x26, 0x26) : Color.FromArgb(0x16, 0xA3, 0x4A);
                using (GraphicsPath clip = RoundRect(track, 9f * _s))
                using (LinearGradientBrush lgb = new LinearGradientBrush(
                    new RectangleF(track.X - 1f, track.Y - 1f, track.Width + 2f, track.Height + 2f),
                    c1, c2, LinearGradientMode.Horizontal))
                {
                    GraphicsState st = g.Save();
                    g.SetClip(clip, CombineMode.Intersect);
                    g.FillRectangle(lgb, fill);
                    g.Restore(st);
                }
            }

            // Markierung der Ladegrenze
            if (limit > 0)
            {
                float tx = 44f + 472f * (limit / 100f);
                using (SolidBrush mb = new SolidBrush(ColText))
                {
                    PointF[] tri = new PointF[]
                    {
                        new PointF(S(tx - 5.5f), S(149f)),
                        new PointF(S(tx + 5.5f), S(149f)),
                        new PointF(S(tx), S(157f))
                    };
                    g.FillPolygon(mb, tri);
                }
                string lbl = "Ladegrenze " + limit + " %";
                float lw = MeasureLogical(g, lbl, _fRange);
                float lx = tx - lw / 2f;
                if (lx < 44f) lx = 44f;
                if (lx + lw > InnerRight) lx = InnerRight - lw;
                DrawText(g, lbl, _fRange, ColMuted, new RectangleF(lx, 178f, lw + 4f, 16f), ContentAlignment.TopLeft);
            }
        }

        private void DrawLimitCard(Graphics g)
        {
            DrawCard(g, R(CardX, CardLimitY, CardW, CardLimitH), 16f);

            bool loaded = _stateLoaded && _state != null;
            bool customOk = loaded && _state.CustomSupported;
            bool interactive = customOk && !_busy;

            DrawText(g, "Ladegrenze", _fCardTitle, ColText, new RectangleF(44f, 250f, 220f, 26f), ContentAlignment.MiddleLeft);

            // Status-Pille oben rechts
            bool active = loaded && _state.IsCustom;
            string pillText;
            if (!loaded) pillText = "–";
            else if (active) pillText = "Aktiv · " + _state.Stop + " %";
            else pillText = "Nicht aktiv";
            float pw = MeasureLogical(g, pillText, _fPill) + 26f;
            RectangleF pill = R(InnerRight - pw, 250f, pw, 26f);
            FillRound(g, pill, 13f, active ? ColAccentLight : ColPillGray);
            DrawText(g, pillText, _fPill, active ? ColAccentDark : ColMuted,
                new RectangleF(InnerRight - pw, 250f, pw, 26f), ContentAlignment.MiddleCenter);

            int stopMin = StopMin();
            int stopMax = StopMax();
            int startMin = StartMin();
            int startMax = StartMax();

            // Stopp-Slider
            DrawText(g, "Laden stoppen bei", _fLabel, ColLabel, new RectangleF(44f, 293f, 280f, 24f), ContentAlignment.MiddleLeft);
            DrawText(g, _stopValue + " %", _fSliderValue, interactive ? ColText : ColDisabledText,
                new RectangleF(396f, 288f, 120f, 34f), ContentAlignment.MiddleRight);
            float stopX = TrackX1 + (TrackX2 - TrackX1) * ((_stopValue - stopMin) / (float)(stopMax - stopMin));
            DrawSlider(g, StopY, stopX, interactive, _draggingStop || (interactive && _hover == "stop"));
            DrawText(g, stopMin + " %", _fRange, ColMuted, new RectangleF(44f, 349f, 70f, 16f), ContentAlignment.TopLeft);
            DrawText(g, stopMax + " %", _fRange, ColMuted, new RectangleF(446f, 349f, 70f, 16f), ContentAlignment.TopRight);

            // Start-Slider
            DrawText(g, "Wieder laden ab", _fLabel, ColLabel, new RectangleF(44f, 377f, 280f, 24f), ContentAlignment.MiddleLeft);
            DrawText(g, _startValue + " %", _fSliderValue, interactive ? ColText : ColDisabledText,
                new RectangleF(396f, 372f, 120f, 34f), ContentAlignment.MiddleRight);
            float startX = TrackX1 + (TrackX2 - TrackX1) * ((_startValue - startMin) / (float)(startMax - startMin));
            DrawSlider(g, StartY, startX, interactive, _draggingStart || (interactive && _hover == "start"));
            DrawText(g, startMin + " %", _fRange, ColMuted, new RectangleF(44f, 433f, 70f, 16f), ContentAlignment.TopLeft);
            DrawText(g, startMax + " %", _fRange, ColMuted, new RectangleF(446f, 433f, 70f, 16f), ContentAlignment.TopRight);

            // Schnellwahl
            DrawText(g, "Schnellwahl", _fSmall, ColMuted, new RectangleF(44f, 461f, 160f, 18f), ContentAlignment.MiddleLeft);
            for (int i = 0; i < PresetValues.Length; i++)
            {
                int v = PresetValues[i];
                RectangleF cr = R(ChipRect(i).X, ChipRect(i).Y, ChipRect(i).Width, ChipRect(i).Height);
                bool selected = (_stopValue == v);
                bool hov = interactive && _hover == ("chip" + i);
                Color bg, border, fg;
                if (!interactive)
                {
                    bg = Color.White; border = ColBorder; fg = ColDisabledText;
                }
                else if (selected)
                {
                    bg = hov ? Color.FromArgb(0xD1, 0xFA, 0xE5) : ColAccentLight;
                    border = Color.FromArgb(0x86, 0xEF, 0xAC);
                    fg = ColAccentDark;
                }
                else
                {
                    bg = hov ? ColHoverGray : Color.White;
                    border = hov ? ColDisabledText : ColChipBorder;
                    fg = ColLabel;
                }
                FillRound(g, cr, 14f, bg);
                StrokeRound(g, cr, 14f, border, 1f);
                DrawText(g, v + " %", _fChip, fg, ChipRect(i), ContentAlignment.MiddleCenter);
            }

            // Buttons
            bool applyEnabled = customOk && !_busy;
            bool resetEnabled = loaded && !_busy;

            {
                bool hov = applyEnabled && _hover == "apply";
                bool press = hov && _pressed == "apply";
                Color bg = !applyEnabled ? ColChipBorder : press ? ColAccentPressed : hov ? ColAccentHover : ColAccent;
                RectangleF ar = R(ApplyRect.X, ApplyRect.Y, ApplyRect.Width, ApplyRect.Height);
                FillRound(g, ar, 11f, bg);
                string applyText = _busy ? "Bitte warten…" : "Ladegrenze übernehmen";
                DrawText(g, applyText, _fButton, applyEnabled ? Color.White : Color.FromArgb(0xF8, 0xFA, 0xFC),
                    ApplyRect, ContentAlignment.MiddleCenter);
            }
            {
                bool hov = resetEnabled && _hover == "reset";
                bool press = hov && _pressed == "reset";
                Color bg = !resetEnabled ? Color.White : press ? Color.FromArgb(0xF1, 0xF5, 0xF9) : hov ? ColHoverGray : Color.White;
                Color border = resetEnabled ? ColChipBorder : ColBorder;
                Color fg = resetEnabled ? ColLabel : ColDisabledText;
                RectangleF rr = R(ResetRect.X, ResetRect.Y, ResetRect.Width, ResetRect.Height);
                FillRound(g, rr, 11f, bg);
                StrokeRound(g, rr, 11f, border, 1f);
                DrawText(g, "Standard (100 %)", _fResetButton, fg, ResetRect, ContentAlignment.MiddleCenter);
            }
        }

        private void DrawSlider(Graphics g, float cy, float knobX, bool enabled, bool hot)
        {
            RectangleF track = R(TrackX1, cy - 3f, TrackX2 - TrackX1, 6f);
            FillRound(g, track, 3f, enabled ? ColTrack : Color.FromArgb(0xEA, 0xEF, 0xF5));
            float fillW = Math.Max(0f, knobX - TrackX1);
            if (fillW > 0.5f)
            {
                RectangleF fill = R(TrackX1, cy - 3f, fillW, 6f);
                FillRound(g, fill, 3f, enabled ? ColAccent : ColChipBorder);
            }

            float r = (hot && enabled) ? 11.5f : KnobR;
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(26, 15, 23, 42)))
            {
                g.FillEllipse(sh, S(knobX - r), S(cy - r + 1.5f), S(r * 2f), S(r * 2f));
            }
            RectangleF knob = R(knobX - r, cy - r, r * 2f, r * 2f);
            using (SolidBrush kb = new SolidBrush(Color.White))
            {
                g.FillEllipse(kb, knob);
            }
            float penW = S(2.6f);
            using (Pen kp = new Pen(enabled ? (hot ? ColAccentDark : ColAccent) : ColDisabledText, penW))
            {
                g.DrawEllipse(kp, new RectangleF(knob.X + penW / 2f, knob.Y + penW / 2f,
                    knob.Width - penW, knob.Height - penW));
            }
        }

        private void DrawFooter(Graphics g)
        {
            string info;
            if (!_stateLoaded || _state == null) info = "Im BIOS: –";
            else info = "Im BIOS aktiv: " + DescribeState(_state);
            DrawText(g, info, _fInfo, ColLabel, new RectangleF(24f, 573f, 396f, 22f), ContentAlignment.MiddleLeft);

            bool linkEnabled = !_busy;
            bool linkHover = linkEnabled && _hover == "refresh";
            Color linkColor = !linkEnabled ? ColDisabledText : linkHover ? ColAccent : ColAccentDark;
            DrawText(g, "Aktualisieren", _fLink, linkColor, new RectangleF(410f, 573f, 106f, 22f), ContentAlignment.MiddleRight);
            if (linkHover)
            {
                float lw = MeasureLogical(g, "Aktualisieren", _fLink);
                float lx = InnerRight - lw;
                using (Pen up = new Pen(linkColor, Math.Max(1f, S(1f))))
                {
                    g.DrawLine(up, S(lx), S(593f), S(InnerRight), S(593f));
                }
            }

            if (!string.IsNullOrEmpty(_message))
            {
                Color mc = _messageKind == MessageKind.Error ? ColRed
                    : (_messageKind == MessageKind.Success ? ColAccentDark : ColMuted);
                DrawWrapped(g, _message, _fMessage, mc, new RectangleF(24f, 600f, 512f, 44f));
            }

            DrawText(g, "Die Ladegrenze wird im BIOS gespeichert und bleibt auch nach einem Neustart erhalten.",
                _fSmall, ColMuted, new RectangleF(24f, 648f, 512f, 18f), ContentAlignment.MiddleCenter);
        }

        private static string DescribeState(BiosState s)
        {
            if (s == null) return "–";
            if (string.Equals(s.Mode, "Custom", StringComparison.OrdinalIgnoreCase))
            {
                return "Benutzerdefiniert · Stopp " + s.Stop + " %, Start " + s.Start + " %";
            }
            if (string.Equals(s.Mode, "Standard", StringComparison.OrdinalIgnoreCase))
            {
                return "Standard · lädt bis 100 %";
            }
            if (string.Equals(s.Mode, "PrimAcUse", StringComparison.OrdinalIgnoreCase))
            {
                return "Primarily AC Use · ca. 80 %";
            }
            if (string.Equals(s.Mode, "Adaptive", StringComparison.OrdinalIgnoreCase))
            {
                return "Adaptiv · Dell regelt automatisch";
            }
            return s.Mode;
        }

        // ------------------------------------------------------------------
        // Wertebereiche & Slider-Logik
        // ------------------------------------------------------------------

        private int StartMin() { return (_stateLoaded && _state != null) ? _state.StartMin : 50; }
        private int StartMax() { return (_stateLoaded && _state != null) ? _state.StartMax : 95; }
        private int StopMin() { return (_stateLoaded && _state != null) ? _state.StopMin : 55; }
        private int StopMax() { return (_stateLoaded && _state != null) ? _state.StopMax : 100; }

        private static int ClampValue(int v, int min, int max)
        {
            if (max < min) max = min;
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private static RectangleF ChipRect(int i)
        {
            int n = PresetValues.Length;
            float total = n * ChipW + (n - 1) * ChipGap;
            float startX = InnerRight - total;
            return new RectangleF(startX + i * (ChipW + ChipGap), ChipY, ChipW, ChipH);
        }

        private bool CanSlide
        {
            get { return _stateLoaded && _state != null && _state.CustomSupported && !_busy; }
        }

        private int ValueFromMouseX(int mouseX, int min, int max)
        {
            float lx = mouseX / _s;
            float frac = (lx - TrackX1) / (TrackX2 - TrackX1);
            if (frac < 0f) frac = 0f;
            if (frac > 1f) frac = 1f;
            int v = (int)Math.Round(min + frac * (max - min));
            return ClampValue(v, min, max);
        }

        private void SetStopFromMouse(int mouseX)
        {
            int v = ValueFromMouseX(mouseX, StopMin(), StopMax());
            if (v == _stopValue) return;
            _stopValue = v;
            int maxStart = Math.Min(StartMax(), _stopValue - MinGap);
            if (_startValue > maxStart) _startValue = Math.Max(StartMin(), maxStart);
            ClearTransientMessage();
        }

        private void SetStartFromMouse(int mouseX)
        {
            int maxStart = Math.Min(StartMax(), _stopValue - MinGap);
            int v = ValueFromMouseX(mouseX, StartMin(), StartMax());
            if (v > maxStart) v = maxStart;
            if (v == _startValue) return;
            _startValue = v;
            ClearTransientMessage();
        }

        private void ApplyPreset(int value)
        {
            int stop = ClampValue(value, StopMin(), StopMax());
            if (stop != value) return;
            _stopValue = stop;
            int start = Math.Min(StartMax(), stop - MinGap);
            _startValue = Math.Max(StartMin(), start);
            ClearTransientMessage();
        }

        private void ClearTransientMessage()
        {
            if (_messageKind == MessageKind.Success || _messageKind == MessageKind.Neutral)
            {
                _message = null;
                _messageKind = MessageKind.None;
            }
        }

        // ------------------------------------------------------------------
        // Maus-/Tastatur-Interaktion
        // ------------------------------------------------------------------

        private string HitTest(Point p)
        {
            if (_busy) return null;
            PointF l = ToLogical(p);
            bool loaded = _stateLoaded && _state != null;
            if (loaded && _state.CustomSupported && ApplyRect.Contains(l)) return "apply";
            if (loaded && ResetRect.Contains(l)) return "reset";
            if (RefreshRect.Contains(l)) return "refresh";
            if (loaded && _state.CustomSupported)
            {
                for (int i = 0; i < PresetValues.Length; i++)
                {
                    if (ChipRect(i).Contains(l)) return "chip" + i;
                }
                if (StopHitRect.Contains(l)) return "stop";
                if (StartHitRect.Contains(l)) return "start";
            }
            return null;
        }

        private void UpdateCursor(string target)
        {
            if (target == "stop" || target == "start") Cursor = Cursors.SizeWE;
            else if (target != null) Cursor = Cursors.Hand;
            else Cursor = Cursors.Default;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_draggingStop)
            {
                SetStopFromMouse(e.X);
                Invalidate();
                return;
            }
            if (_draggingStart)
            {
                SetStartFromMouse(e.X);
                Invalidate();
                return;
            }
            string t = HitTest(e.Location);
            if (t != _hover)
            {
                _hover = t;
                UpdateCursor(t);
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || _busy) return;
            PointF lp = ToLogical(e.Location);
            if (CanSlide && StopHitRect.Contains(lp))
            {
                _draggingStop = true;
                Capture = true;
                SetStopFromMouse(e.X);
                Invalidate();
                return;
            }
            if (CanSlide && StartHitRect.Contains(lp))
            {
                _draggingStart = true;
                Capture = true;
                SetStartFromMouse(e.X);
                Invalidate();
                return;
            }
            string t = HitTest(e.Location);
            if (t != null)
            {
                _pressed = t;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (_draggingStop || _draggingStart)
            {
                _draggingStop = false;
                _draggingStart = false;
                Capture = false;
                _hover = HitTest(e.Location);
                UpdateCursor(_hover);
                Invalidate();
                return;
            }
            if (_pressed != null)
            {
                string was = _pressed;
                _pressed = null;
                string now = HitTest(e.Location);
                _hover = now;
                UpdateCursor(now);
                if (now == was) ExecuteTarget(was);
                Invalidate();
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
            {
                _draggingStop = false;
                _draggingStart = false;
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!_draggingStop && !_draggingStart && _hover != null)
            {
                _hover = null;
                UpdateCursor(null);
                Invalidate();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter)
            {
                if (!_busy && _stateLoaded && _state != null && _state.CustomSupported)
                {
                    e.Handled = true;
                    ApplyCustomAsync();
                }
            }
            else if (e.KeyCode == Keys.Escape)
            {
                Close();
            }
            else if (e.KeyCode == Keys.F5)
            {
                e.Handled = true;
                LoadStateAsync(false);
            }
        }

        private void ExecuteTarget(string target)
        {
            if (target == "apply") { ApplyCustomAsync(); return; }
            if (target == "reset") { ApplyStandardAsync(); return; }
            if (target == "refresh") { LoadStateAsync(false); return; }
            if (target != null && target.StartsWith("chip", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(target.Substring(4), out idx) && idx >= 0 && idx < PresetValues.Length)
                {
                    ApplyPreset(PresetValues[idx]);
                }
            }
        }

        // ------------------------------------------------------------------
        // Aktionen
        // ------------------------------------------------------------------

        private void SetMessage(string text, MessageKind kind)
        {
            _message = text;
            _messageKind = kind;
            Invalidate();
        }

        private void FinishBusy()
        {
            _busy = false;
            UseWaitCursor = false;
            UpdateCursor(HitTest(PointToClient(Cursor.Position)));
            Invalidate();
        }

        private async void LoadStateAsync(bool initial)
        {
            if (_busy) return;
            _busy = true;
            UseWaitCursor = true;
            _hover = null;
            _pressed = null;
            if (initial) SetMessage("BIOS-Einstellungen werden gelesen…", MessageKind.Neutral);
            Invalidate();
            try
            {
                BiosState st = await Task.Run(delegate { return _controller.ReadState(); });
                _state = st;
                _stateLoaded = true;
                if (initial || !_slidersInitialized)
                {
                    if (st.IsCustom)
                    {
                        _stopValue = ClampValue(st.Stop, st.StopMin, st.StopMax);
                        _startValue = ClampValue(st.Start, st.StartMin, Math.Min(st.StartMax, _stopValue - MinGap));
                    }
                    else
                    {
                        _stopValue = ClampValue(80, st.StopMin, st.StopMax);
                        _startValue = ClampValue(_stopValue - MinGap, st.StartMin, Math.Min(st.StartMax, _stopValue - MinGap));
                    }
                    _slidersInitialized = true;
                }
                if (initial)
                {
                    _message = null;
                    _messageKind = MessageKind.None;
                }
                else
                {
                    _message = "BIOS-Einstellungen aktualisiert.";
                    _messageKind = MessageKind.Neutral;
                }
            }
            catch (Exception ex)
            {
                if (initial)
                {
                    _stateLoaded = false;
                    _state = null;
                }
                _message = ex.Message;
                _messageKind = MessageKind.Error;
            }
            finally
            {
                FinishBusy();
            }
        }

        private async void ApplyCustomAsync()
        {
            if (_busy || !_stateLoaded || _state == null || !_state.CustomSupported) return;
            int start = _startValue;
            int stop = _stopValue;
            _busy = true;
            UseWaitCursor = true;
            _hover = null;
            _pressed = null;
            _message = "Ladegrenze wird übernommen…";
            _messageKind = MessageKind.Neutral;
            Invalidate();
            try
            {
                BiosState st = await Task.Run(delegate { return _controller.ApplyCustom(start, stop); });
                _state = st;
                _stateLoaded = true;
                _stopValue = st.Stop;
                _startValue = st.Start;
                _message = "Übernommen: Der Akku lädt bis " + st.Stop + " % und beginnt bei " + st.Start + " % wieder mit dem Laden.";
                _messageKind = MessageKind.Success;
            }
            catch (Exception ex)
            {
                _message = ex.Message;
                _messageKind = MessageKind.Error;
            }
            finally
            {
                FinishBusy();
            }
        }

        private async void ApplyStandardAsync()
        {
            if (_busy || !_stateLoaded || _state == null) return;
            _busy = true;
            UseWaitCursor = true;
            _hover = null;
            _pressed = null;
            _message = "Standardmodus wird gesetzt…";
            _messageKind = MessageKind.Neutral;
            Invalidate();
            try
            {
                BiosState st = await Task.Run(delegate { return _controller.ApplyStandard(); });
                _state = st;
                _stateLoaded = true;
                _message = "Zurückgesetzt: Der Akku lädt wieder bis 100 % (Standard).";
                _messageKind = MessageKind.Success;
            }
            catch (Exception ex)
            {
                _message = ex.Message;
                _messageKind = MessageKind.Error;
            }
            finally
            {
                FinishBusy();
            }
        }
    }
}
