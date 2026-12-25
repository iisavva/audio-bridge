using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AudioBridge
{
    sealed class Palette
    {
        public bool Dark;
        public Color Window, Card, Input, Button, ButtonHover, ButtonPressed, Border, Text, Muted;
        public Color Accent, AccentHover, AccentPressed, AccentText, OnAccent, Success, Danger, Boost;
    }

    // Dark Glass monochrome palette (with status-only color) + clean Light fallback.
    // Controls read Theme.Current while painting, so a theme switch only needs
    // colours reassigned on stock controls + Invalidate.
    static class Theme
    {
        static readonly Palette DarkPalette = new Palette
        {
            Dark = true,
            Window = Hex(0x0B0C10), Card = Hex(0x12141B), Input = Hex(0x0E1016),
            Button = Hex(0x1B1E28), ButtonHover = Hex(0x252936), ButtonPressed = Hex(0x151820),
            Border = Hex(0x262A36), Text = Hex(0xF0F2F7), Muted = Hex(0x8E95A6),
            Accent = Hex(0xE8ECF4), AccentHover = Hex(0xFFFFFF), AccentPressed = Hex(0xCFD6E4),
            AccentText = Hex(0xD8DEE9), OnAccent = Hex(0x0B0C10),
            Success = Hex(0x43B581), Danger = Hex(0xF0616A), Boost = Hex(0xF0B232)
        };

        static readonly Palette LightPalette = new Palette
        {
            Dark = false,
            Window = Hex(0xEDF0F7), Card = Hex(0xFFFFFF), Input = Hex(0xF1F4FA),
            Button = Hex(0xE2E7F2), ButtonHover = Hex(0xD3DAEA), ButtonPressed = Hex(0xC6CEE1),
            Border = Hex(0xD3D9E6), Text = Hex(0x1E2433), Muted = Hex(0x5F6980),
            Accent = Hex(0x2F6BDE), AccentHover = Hex(0x3D78EA), AccentPressed = Hex(0x2759BD),
            AccentText = Hex(0x2A62CF), OnAccent = Color.White,
            Success = Hex(0x1F8B4C), Danger = Hex(0xD13A40), Boost = Hex(0xC98A12)
        };

        public const string UiFont = "Segoe UI";
        public const string BoldFont = "Segoe UI Semibold";
        public const string IconFont = "Segoe MDL2 Assets";

        public static Palette Current = LightPalette;
        public static event Action Changed;

        // Screen scale: 1 at 100%, 1.5 at 150%. Layout is scaled by WinForms
        // (AutoScaleMode.Dpi); hand-drawn sizes go through S().
        public static float Scale = 1F;
        // Preview only: pretend the screen is scaled without changing Windows.
        public static float Simulated = 1F;

        public static void InitScale()
        {
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) Scale = g.DpiX / 96F * Simulated; }
            catch { Scale = Simulated; }
        }

        public static SizeF BaseDpi { get { return new SizeF(96F / Simulated, 96F / Simulated); } }
        public static int S(float value) { return (int)Math.Round(value * Scale); }
        public static Font Font(string family, float size) { return new Font(family, size * Simulated); }

        static Color Hex(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }

        // Saved choice wins; otherwise follow the Windows app theme.
        public static void Load()
        {
            bool dark = false;
            if (Settings.ThemeName != null) dark = Settings.ThemeName == "dark";
            else
            {
                try
                {
                    object value = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
                    dark = value is int && (int)value == 0;
                }
                catch { }
            }
            Current = dark ? DarkPalette : LightPalette;
        }

        public static void Set(bool dark, bool save)
        {
            Current = dark ? DarkPalette : LightPalette;
            if (save)
            {
                Settings.ThemeName = dark ? "dark" : "light";
                Settings.Save();
            }
            var handler = Changed;
            if (handler != null) handler();
        }

        public static void Toggle() { Set(!Current.Dark, true); }

        public static Color Blend(Color from, Color to, float amount)
        {
            return Color.FromArgb(255,
                (int)Math.Round(from.R + (to.R - from.R) * amount),
                (int)Math.Round(from.G + (to.G - from.G) * amount),
                (int)Math.Round(from.B + (to.B - from.B) * amount));
        }

        // Colour a control sits on: a card if any ancestor is one, else the window.
        public static Color SurfaceOf(Control control)
        {
            for (Control parent = control.Parent; parent != null; parent = parent.Parent)
                if (parent is Card) return Current.Card;
            return Current.Window;
        }

        public static void Prepare(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRound(Graphics g, Color color, RectangleF r, float radius)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var path = Round(r, radius))
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, path);
        }

        public static void DrawRound(Graphics g, Color color, float width, RectangleF r, float radius)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var path = Round(r, radius))
            using (var pen = new Pen(color, width))
                g.DrawPath(pen, path);
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr window, string application, string idList);

        [DllImport("user32.dll")]
        internal static extern bool ValidateRect(IntPtr window, IntPtr rect);

        // Title bar & thin border follow the theme where Windows allows it; failures are cosmetic.
        public static void ApplyWindow(Form form)
        {
            if (!form.IsHandleCreated) return;
            try
            {
                int dark = Current.Dark ? 1 : 0;
                DwmSetWindowAttribute(form.Handle, 20, ref dark, 4);
                int border = ColorTranslator.ToWin32(Current.Border);
                DwmSetWindowAttribute(form.Handle, 34, ref border, 4);
                int caption = ColorTranslator.ToWin32(Current.Window);
                DwmSetWindowAttribute(form.Handle, 35, ref caption, 4);
                int text = ColorTranslator.ToWin32(Current.Text);
                DwmSetWindowAttribute(form.Handle, 36, ref text, 4);
            }
            catch { }
        }

        public static void ApplyScrollbars(Control control)
        {
            if (!control.IsHandleCreated) return;
            try { SetWindowTheme(control.Handle, Current.Dark ? "DarkMode_Explorer" : "Explorer", null); }
            catch { }
        }
    }

    enum TrayState { Idle, Connected, Waiting, Error }

    static class AppIcon
    {
        public static void Paint(Graphics g, RectangleF r)
        {
            Theme.Prepare(g);
            float radius = r.Width * 0.27F;
            var inset = new RectangleF(r.X + 0.5F, r.Y + 0.5F, Math.Max(1, r.Width - 1), Math.Max(1, r.Height - 1));
            using (var path = Theme.Round(inset, radius))
            using (var brush = new LinearGradientBrush(inset, Color.FromArgb(40, 44, 56), Color.FromArgb(16, 18, 24), 60F))
                g.FillPath(brush, path);
            Theme.DrawRound(g, Color.FromArgb(64, 255, 255, 255), Math.Max(1F, r.Width * 0.03F), inset, radius);
            // Four level bars: two sources meeting in one output.
            float[] heights = { 0.30F, 0.56F, 0.40F, 0.22F };
            float bar = r.Width * 0.105F;
            float gap = r.Width * 0.085F;
            float x = r.X + (r.Width - (bar * 4 + gap * 3)) / 2 + bar / 2;
            float middle = r.Y + r.Height / 2;
            using (var pen = new Pen(Color.FromArgb(240, 242, 247), bar) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                foreach (float h in heights)
                {
                    float half = r.Height * h / 2;
                    g.DrawLine(pen, x, middle - half, x, middle + half);
                    x += bar + gap;
                }
            }
        }

        public static Icon Create(int size) { return Create(size, TrayState.Idle); }

        // Tray variant: a state dot in the corner so the icon alone tells
        // connected / reconnecting / failed apart.
        public static Icon Create(int size, TrayState state)
        {
            using (var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.Transparent);
                    Paint(g, new RectangleF(0, 0, size, size));
                    if (state != TrayState.Idle)
                    {
                        Color dot = state == TrayState.Connected ? Color.FromArgb(67, 200, 120)
                            : state == TrayState.Waiting ? Color.FromArgb(245, 180, 50) : Color.FromArgb(240, 80, 90);
                        float d = size * 0.5F;
                        var spot = new RectangleF(size - d, size - d, d, d);
                        using (var ring = new SolidBrush(Color.FromArgb(20, 24, 36))) g.FillEllipse(ring, spot);
                        spot.Inflate(-size * 0.06F, -size * 0.06F);
                        using (var brush = new SolidBrush(dot)) g.FillEllipse(brush, spot);
                    }
                }
                return Icon.FromHandle(bitmap.GetHicon());
            }
        }
    }

    sealed class LogoBox : Control
    {
        public LogoBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.SurfaceOf(this));
            int side = Math.Min(Width, Height);
            AppIcon.Paint(e.Graphics, new RectangleF((Width - side) / 2F, (Height - side) / 2F, side, side));
        }
    }

    // Rounded surface that groups related controls.
    sealed class Card : TableLayoutPanel
    {
        public Card()
        {
            ColumnCount = 1;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Padding = new Padding(18, 12, 18, 16);
            Margin = new Padding(0, 0, 0, 12);
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            g.Clear(p.Window);
            Theme.Prepare(g);
            var r = new RectangleF(0.5F, 0.5F, Width - 1, Height - 1);
            float radius = Theme.S(12);
            Theme.FillRound(g, p.Card, r, radius);
            Theme.DrawRound(g, p.Border, 1, r, radius);
            if (p.Dark && Width > radius * 2)
            {
                using (var pen = new Pen(Color.FromArgb(22, 255, 255, 255), 1))
                    g.DrawLine(pen, radius, 1.5F, Width - radius, 1.5F);
            }
        }
    }

    enum ButtonKind { Primary, Secondary, Ghost, Icon }

    sealed class FlatButton : Button
    {
        public ButtonKind Kind = ButtonKind.Secondary;
        bool hover;
        bool down;

        public FlatButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Cursor = Cursors.Hand;
            Margin = new Padding(0, 0, 8, 0);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            if (Kind == ButtonKind.Icon) return new Size(Theme.S(36), Theme.S(36));
            var text = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            return new Size(text.Width + Theme.S(Kind == ButtonKind.Ghost ? 20 : 34), Theme.S(Kind == ButtonKind.Ghost ? 26 : 36));
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            Color surface = Theme.SurfaceOf(this);
            g.Clear(surface);
            Theme.Prepare(g);

            Color fill, fore;
            if (Kind == ButtonKind.Primary)
            {
                fill = down ? p.AccentPressed : hover ? p.AccentHover : p.Accent;
                fore = p.OnAccent;
            }
            else if (Kind == ButtonKind.Secondary)
            {
                fill = down ? p.ButtonPressed : hover ? p.ButtonHover : p.Button;
                fore = p.Text;
            }
            else
            {
                fill = down ? p.ButtonPressed : hover ? p.Button : surface;
                fore = Kind == ButtonKind.Icon ? p.Muted : p.AccentText;
                if (hover && Kind == ButtonKind.Icon) fore = p.Text;
            }
            if (!Enabled)
            {
                fill = Kind == ButtonKind.Ghost || Kind == ButtonKind.Icon ? surface : Theme.Blend(fill, surface, 0.6F);
                fore = Theme.Blend(fore, fill, 0.55F);
            }

            var r = new RectangleF(0.5F, 0.5F, Width - 1, Height - 1);
            float radius = Kind == ButtonKind.Icon ? Height / 2F : Theme.S(8);
            Theme.FillRound(g, fill, r, radius);
            if (p.Dark && (Kind == ButtonKind.Secondary || Kind == ButtonKind.Icon) && Enabled)
            {
                Color rim = hover ? Color.FromArgb(52, 255, 255, 255) : p.Border;
                Theme.DrawRound(g, rim, 1, r, radius);
            }
            if (Focused && ShowFocusCues)
                Theme.DrawRound(g, p.AccentText, 1.5F, new RectangleF(1.5F, 1.5F, Width - 3, Height - 3), radius);

            TextRenderer.DrawText(g, Text, Font, ClientRectangle, fore, fill,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    sealed class ToggleSwitch : CheckBox
    {
        public ToggleSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            var text = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            return new Size(Theme.S(40 + 10) + text.Width + Theme.S(4), Theme.S(28));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            Color surface = Theme.SurfaceOf(this);
            g.Clear(surface);
            Theme.Prepare(g);

            float trackWidth = Theme.S(40), trackHeight = Theme.S(22), inset = Theme.S(3);
            float top = (Height - trackHeight) / 2F;
            var track = new RectangleF(1, top, trackWidth, trackHeight);
            Color trackColor = Checked ? p.Accent : (p.Dark ? p.Button : Theme.Blend(p.Muted, surface, 0.45F));
            if (!Enabled) trackColor = Theme.Blend(trackColor, surface, 0.55F);
            Theme.FillRound(g, trackColor, track, trackHeight / 2F);
            if (p.Dark && !Checked)
                Theme.DrawRound(g, p.Border, 1, track, trackHeight / 2F);
            float knob = trackHeight - inset * 2;
            float knobX = Checked ? track.Right - knob - inset : track.X + inset;
            Color knobColor = Checked ? p.OnAccent : (p.Dark ? p.Text : Color.White);
            if (!Enabled) knobColor = Theme.Blend(knobColor, trackColor, 0.45F);
            using (var brush = new SolidBrush(knobColor))
                g.FillEllipse(brush, knobX, top + inset, knob, knob);
            if (Focused && ShowFocusCues)
                Theme.DrawRound(g, p.AccentText, 1.5F, new RectangleF(0, top - 1, trackWidth + 2, trackHeight + 2), trackHeight / 2F + 1);

            int textLeft = Theme.S(50);
            var textArea = new Rectangle(textLeft, 0, Math.Max(0, Width - textLeft), Height);
            TextRenderer.DrawText(g, Text, Font, textArea, Enabled ? p.Text : p.Muted, surface,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    // Replacement for TrackBar: same Value/ValueChanged contract, themed
    // painting and a marker where plain volume ends and amplification begins.
    sealed class VolumeSlider : Control
    {
        int minimum;
        int maximum = 200;
        int current;

        public int Mark = 100;
        public int SmallChange = 1;
        public int LargeChange = 5;
        public event EventHandler ValueChanged;

        public VolumeSlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Height = 36;
            AccessibleRole = AccessibleRole.Slider;
        }

        int Edge { get { return Theme.S(12); } }

        public int Minimum { get { return minimum; } set { minimum = value; Value = current; Invalidate(); } }
        public int Maximum { get { return maximum; } set { maximum = value; Value = current; Invalidate(); } }

        public int Value
        {
            get { return current; }
            set
            {
                int next = Math.Max(minimum, Math.Min(maximum, value));
                if (next == current) return;
                current = next;
                Invalidate();
                var handler = ValueChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        float Position(int value)
        {
            float span = Math.Max(1, maximum - minimum);
            return Edge + (Width - Edge * 2) * (value - minimum) / span;
        }

        void SetFromPoint(int x)
        {
            float span = Math.Max(1, Width - Edge * 2);
            Value = minimum + (int)Math.Round((x - Edge) / span * (maximum - minimum));
        }

        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            SetFromPoint(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (e.Button == MouseButtons.Left && Capture) SetFromPoint(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Invalidate(); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Value += Math.Sign(e.Delta) * LargeChange;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
                case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Left: case Keys.Down: Value -= SmallChange; break;
                case Keys.Right: case Keys.Up: Value += SmallChange; break;
                case Keys.PageDown: Value -= LargeChange; break;
                case Keys.PageUp: Value += LargeChange; break;
                case Keys.Home: Value = minimum; break;
                case Keys.End: Value = maximum; break;
                default: return;
            }
            e.Handled = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            Color surface = Theme.SurfaceOf(this);
            g.Clear(surface);
            Theme.Prepare(g);

            float u = Theme.Scale;
            float middle = Height / 2F;
            float left = Edge, right = Width - Edge;
            float thumb = Position(current);
            float mark = Position(Mark);
            float rail = 6 * u;
            Color railColor = p.Dark ? p.Button : p.ButtonHover;
            Color accent = Enabled ? p.Accent : Theme.Blend(p.Muted, surface, 0.5F);
            Color boost = Enabled ? p.Boost : accent;

            Theme.FillRound(g, railColor, new RectangleF(left, middle - rail / 2, right - left, rail), rail / 2);
            if (thumb > left)
                Theme.FillRound(g, accent, new RectangleF(left, middle - rail / 2, Math.Min(thumb, mark) - left, rail), rail / 2);
            if (current > Mark)
                Theme.FillRound(g, boost, new RectangleF(mark, middle - rail / 2, thumb - mark, rail), rail / 2);

            if (Mark > minimum && Mark < maximum)
                using (var pen = new Pen(Theme.Blend(p.Muted, surface, 0.25F), Math.Max(1, 2 * u)))
                    g.DrawLine(pen, mark, middle + 8 * u, mark, middle + 12 * u);

            if (Focused && ShowFocusCues)
                using (var pen = new Pen(p.AccentText, 2))
                    g.DrawEllipse(pen, thumb - 12 * u, middle - 12 * u, 24 * u, 24 * u);

            Color knob = current > Mark ? boost : accent;
            Color centerDot = (current > Mark || !p.Dark) ? Color.White : p.OnAccent;
            if (!Enabled) centerDot = Theme.Blend(centerDot, surface, 0.5F);
            using (var brush = new SolidBrush(surface))
                g.FillEllipse(brush, thumb - 10 * u, middle - 10 * u, 20 * u, 20 * u);
            using (var brush = new SolidBrush(knob))
                g.FillEllipse(brush, thumb - 8 * u, middle - 8 * u, 16 * u, 16 * u);
            using (var brush = new SolidBrush(centerDot))
                g.FillEllipse(brush, thumb - 3.5F * u, middle - 3.5F * u, 7 * u, 7 * u);
        }
    }

    // Live level of the phone stream: answers "is any sound arriving at all".
    sealed class LevelMeter : Control
    {
        float level;

        public LevelMeter()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Height = 16;
        }

        // 0..1; the bar falls back smoothly instead of flickering.
        public float Level
        {
            get { return level; }
            set
            {
                float next = Math.Max(Math.Max(0, Math.Min(1, value)), level * 0.82F);
                if (next < 0.004F) next = 0;
                if (Math.Abs(next - level) < 0.002F) return;
                level = next;
                Invalidate();
            }
        }

        public void Reset() { if (level != 0) { level = 0; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            Color surface = Theme.SurfaceOf(this);
            g.Clear(surface);
            Theme.Prepare(g);
            float u = Theme.Scale;
            float edge = Theme.S(12);
            float height = 4 * u;
            var rail = new RectangleF(edge, (Height - height) / 2F, Width - edge * 2, height);
            Theme.FillRound(g, p.Dark ? p.Button : p.ButtonHover, rail, height / 2);
            if (level > 0)
            {
                // Square root: quiet passages stay visible.
                float width = Math.Max(height, rail.Width * (float)Math.Sqrt(level));
                Theme.FillRound(g, level > 0.97F ? p.Boost : p.Success, new RectangleF(rail.X, rail.Y, width, height), height / 2);
            }
        }
    }

    // Drop-down list painted by the app; the native control keeps keyboard,
    // accessibility and popup behaviour.
    sealed class ThemedCombo : ComboBox
    {
        public string Placeholder = "";

        public ThemedCombo()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            ItemHeight = Theme.S(28);
        }

        protected override void WndProc(ref Message m)
        {
            const int WmPaint = 0x000F, WmEraseBackground = 0x0014, WmPrintClient = 0x0318;
            if (m.Msg == WmPaint && m.WParam == IntPtr.Zero)
            {
                PaintSelf();
                Theme.ValidateRect(Handle, IntPtr.Zero);
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WmPrintClient || m.Msg == WmPaint)
            {
                using (var g = Graphics.FromHdc(m.WParam)) PaintTo(g);
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WmEraseBackground) { m.Result = (IntPtr)1; return; }
            base.WndProc(ref m);
        }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }

        void PaintSelf()
        {
            if (!IsHandleCreated || Width <= 0 || Height <= 0) return;
            using (var target = Graphics.FromHwnd(Handle))
            using (var buffer = BufferedGraphicsManager.Current.Allocate(target, ClientRectangle))
            {
                PaintTo(buffer.Graphics);
                buffer.Render(target);
            }
        }

        void PaintTo(Graphics g)
        {
            var p = Theme.Current;
            Color surface = Theme.SurfaceOf(this);
            g.Clear(surface);
            Theme.Prepare(g);
            var r = new RectangleF(0.5F, 0.5F, Width - 1, Height - 1);
            Theme.FillRound(g, p.Input, r, Theme.S(8));
            Theme.DrawRound(g, Focused ? p.Accent : p.Border, 1, r, Theme.S(8));

            bool empty = SelectedItem == null;
            string text = empty ? Placeholder : GetItemText(SelectedItem);
            Color fore = empty || !Enabled ? p.Muted : p.Text;
            int pad = Theme.S(12), arrow = Theme.S(34);
            TextRenderer.DrawText(g, text, Font, new Rectangle(pad, 0, Math.Max(0, Width - pad - arrow), Height), fore, p.Input,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            using (var icons = Theme.Font(Theme.IconFont, 8F))
                TextRenderer.DrawText(g, "", icons, new Rectangle(Width - arrow, 0, arrow - Theme.S(6), Height), p.Muted, p.Input,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            // The closed control is painted in PaintSelf; only list rows here.
            if ((e.State & DrawItemState.ComboBoxEdit) != 0) { PaintSelf(); return; }
            if (e.Index < 0) return;
            var p = Theme.Current;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            Color back = selected ? p.Accent : p.Input;
            using (var brush = new SolidBrush(back)) e.Graphics.FillRectangle(brush, e.Bounds);
            int pad = Theme.S(12);
            var area = new Rectangle(e.Bounds.X + pad, e.Bounds.Y, Math.Max(0, e.Bounds.Width - pad - 4), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, area, selected ? p.OnAccent : p.Text, back,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    // Connection state line: coloured dot and tinted background instead of
    // relying on text colour alone.
    sealed class StatusPill : Control
    {
        bool error;

        public StatusPill()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Height = 60;
            AccessibleRole = AccessibleRole.StatusBar;
        }

        public bool Error { get { return error; } set { error = value; Invalidate(); } }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); AccessibleName = Text; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            g.Clear(Theme.SurfaceOf(this));
            Theme.Prepare(g);
            Color state = error ? p.Danger : p.Success;
            Color back = Theme.Blend(state, p.Card, p.Dark ? 0.84F : 0.90F);
            var r = new RectangleF(0.5F, 0.5F, Width - 1, Height - 1);
            Theme.FillRound(g, back, r, Theme.S(12));
            Theme.DrawRound(g, Theme.Blend(state, p.Card, 0.6F), 1, r, Theme.S(12));
            float dot = Theme.S(10);
            using (var brush = new SolidBrush(state))
                g.FillEllipse(brush, Theme.S(18), (Height - dot) / 2F, dot, dot);

            var flags = TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            int left = Theme.S(40);
            int width = Math.Max(10, Width - left - Theme.S(16));
            Size size = TextRenderer.MeasureText(g, Text, Font, new Size(width, int.MaxValue), flags);
            int height = Math.Min(size.Height, Height - 8);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(left, (Height - height) / 2, width, height), p.Text, back, flags | TextFormatFlags.EndEllipsis);
        }
    }

    sealed class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Current.Card; } }
        public override Color MenuBorder { get { return Theme.Current.Border; } }
        public override Color MenuItemBorder { get { return Theme.Current.ButtonHover; } }
        public override Color MenuItemSelected { get { return Theme.Current.ButtonHover; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.Current.ButtonHover; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.Current.ButtonHover; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Current.Card; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Current.Card; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Current.Card; } }
        public override Color SeparatorDark { get { return Theme.Current.Border; } }
        public override Color SeparatorLight { get { return Theme.Current.Card; } }
    }

    sealed class MenuRenderer : ToolStripProfessionalRenderer
    {
        public MenuRenderer() : base(new MenuColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Current.Text : Theme.Current.Muted;
            base.OnRenderItemText(e);
        }

        public static ContextMenuStrip Menu()
        {
            return new ContextMenuStrip { Renderer = new MenuRenderer(), ShowImageMargin = false, Font = Theme.Font(Theme.UiFont, 9.5F) };
        }
    }
}
