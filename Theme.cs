using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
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

    // Two calm blue palettes. Controls read Theme.Current while painting, so a
    // theme switch only needs colours reassigned on stock controls + Invalidate.
    static class Theme
    {
        static readonly Palette DarkPalette = new Palette
        {
            Dark = true,
            Window = Hex(0x1B1F2C), Card = Hex(0x252B3B), Input = Hex(0x171B27),
            Button = Hex(0x343C52), ButtonHover = Hex(0x3F4862), ButtonPressed = Hex(0x2D3447),
            Border = Hex(0x343C52), Text = Hex(0xE7EAF3), Muted = Hex(0x98A2B8),
            Accent = Hex(0x3F76E8), AccentHover = Hex(0x4D84F5), AccentPressed = Hex(0x3465CC),
            AccentText = Hex(0x8DB0FF), OnAccent = Color.White,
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

        static string FilePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AudioBridge", "theme.txt"); }
        }

        static Color Hex(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }

        // Saved choice wins; otherwise follow the Windows app theme.
        public static void Load()
        {
            bool dark = false;
            bool known = false;
            try
            {
                if (File.Exists(FilePath))
                {
                    string saved = File.ReadAllText(FilePath).Trim().ToLowerInvariant();
                    if (saved == "dark" || saved == "light") { dark = saved == "dark"; known = true; }
                }
            }
            catch { }
            if (!known)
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
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    File.WriteAllText(FilePath, dark ? "dark" : "light");
                }
                catch { }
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
            using (var path = Round(r, radius))
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, path);
        }

        public static void DrawRound(Graphics g, Color color, float width, RectangleF r, float radius)
        {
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

        // Title bar follows the theme where Windows allows it; failures are cosmetic.
        public static void ApplyWindow(Form form)
        {
            if (!form.IsHandleCreated) return;
            try
            {
                int dark = Current.Dark ? 1 : 0;
                DwmSetWindowAttribute(form.Handle, 20, ref dark, 4);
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

    static class AppIcon
    {
        public static void Paint(Graphics g, RectangleF r)
        {
            Theme.Prepare(g);
            using (var path = Theme.Round(r, r.Width * 0.27F))
            using (var brush = new LinearGradientBrush(r, Color.FromArgb(92, 148, 255), Color.FromArgb(44, 92, 212), 60F))
                g.FillPath(brush, path);
            // Four level bars: two sources meeting in one output.
            float[] heights = { 0.30F, 0.56F, 0.40F, 0.22F };
            float bar = r.Width * 0.105F;
            float gap = r.Width * 0.085F;
            float x = r.X + (r.Width - (bar * 4 + gap * 3)) / 2 + bar / 2;
            float middle = r.Y + r.Height / 2;
            using (var pen = new Pen(Color.White, bar) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                foreach (float h in heights)
                {
                    float half = r.Height * h / 2;
                    g.DrawLine(pen, x, middle - half, x, middle + half);
                    x += bar + gap;
                }
            }
        }

        public static Icon Create(int size)
        {
            using (var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.Transparent);
                    Paint(g, new RectangleF(0, 0, size, size));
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
            Theme.FillRound(g, p.Card, r, 12);
            if (!p.Dark) Theme.DrawRound(g, p.Border, 1, r, 12);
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
            if (Kind == ButtonKind.Icon) return new Size(36, 36);
            var text = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            return new Size(text.Width + 34, 36);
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
            float radius = Kind == ButtonKind.Icon ? Height / 2F : 8;
            Theme.FillRound(g, fill, r, radius);
            if (Focused && ShowFocusCues)
                Theme.DrawRound(g, p.AccentText, 2, new RectangleF(1.5F, 1.5F, Width - 3, Height - 3), radius);

            TextRenderer.DrawText(g, Text, Font, ClientRectangle, fore, fill,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    sealed class ToggleSwitch : CheckBox
    {
        const int TrackWidth = 40;
        const int TrackHeight = 22;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            var text = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            return new Size(TrackWidth + 10 + text.Width + 4, 28);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            Color surface = Theme.SurfaceOf(this);
            g.Clear(surface);
            Theme.Prepare(g);

            float top = (Height - TrackHeight) / 2F;
            var track = new RectangleF(1, top, TrackWidth, TrackHeight);
            Color trackColor = Checked ? p.Accent : Theme.Blend(p.Muted, surface, 0.45F);
            if (!Enabled) trackColor = Theme.Blend(trackColor, surface, 0.55F);
            Theme.FillRound(g, trackColor, track, TrackHeight / 2F);
            float knob = TrackHeight - 6;
            float knobX = Checked ? track.Right - knob - 3 : track.X + 3;
            using (var brush = new SolidBrush(Color.White))
                g.FillEllipse(brush, knobX, top + 3, knob, knob);
            if (Focused && ShowFocusCues)
                Theme.DrawRound(g, p.AccentText, 2, new RectangleF(0, top - 1, TrackWidth + 2, TrackHeight + 2), TrackHeight / 2F + 1);

            var textArea = new Rectangle(TrackWidth + 10, 0, Math.Max(0, Width - TrackWidth - 10), Height);
            TextRenderer.DrawText(g, Text, Font, textArea, Enabled ? p.Text : p.Muted, surface,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    // Replacement for TrackBar: same Value/ValueChanged contract, themed
    // painting and a marker where plain volume ends and amplification begins.
    sealed class VolumeSlider : Control
    {
        const int Edge = 12;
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

            float middle = Height / 2F;
            float left = Edge, right = Width - Edge;
            float thumb = Position(current);
            float mark = Position(Mark);
            Color rail = p.Dark ? p.Button : p.ButtonHover;
            Color accent = Enabled ? p.Accent : Theme.Blend(p.Muted, surface, 0.5F);
            Color boost = Enabled ? p.Boost : accent;

            Theme.FillRound(g, rail, new RectangleF(left, middle - 3, right - left, 6), 3);
            if (thumb > left)
                Theme.FillRound(g, accent, new RectangleF(left, middle - 3, Math.Min(thumb, mark) - left, 6), 3);
            if (current > Mark)
                Theme.FillRound(g, boost, new RectangleF(mark, middle - 3, thumb - mark, 6), 3);

            if (Mark > minimum && Mark < maximum)
                using (var pen = new Pen(Theme.Blend(p.Muted, surface, 0.25F), 2))
                    g.DrawLine(pen, mark, middle + 8, mark, middle + 12);

            if (Focused && ShowFocusCues)
                using (var pen = new Pen(p.AccentText, 2))
                    g.DrawEllipse(pen, thumb - 12, middle - 12, 24, 24);

            Color knob = current > Mark ? boost : accent;
            using (var brush = new SolidBrush(surface))
                g.FillEllipse(brush, thumb - 10, middle - 10, 20, 20);
            using (var brush = new SolidBrush(knob))
                g.FillEllipse(brush, thumb - 8, middle - 8, 16, 16);
            using (var brush = new SolidBrush(Enabled ? Color.White : Theme.Blend(Color.White, surface, 0.5F)))
                g.FillEllipse(brush, thumb - 3.5F, middle - 3.5F, 7, 7);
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
            ItemHeight = 28;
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
            {
                var p = Theme.Current;
                Color surface = Theme.SurfaceOf(this);
                g.Clear(surface);
                Theme.Prepare(g);
                var r = new RectangleF(0.5F, 0.5F, Width - 1, Height - 1);
                Theme.FillRound(g, p.Input, r, 8);
                Theme.DrawRound(g, Focused ? p.Accent : p.Border, 1, r, 8);

                bool empty = SelectedItem == null;
                string text = empty ? Placeholder : GetItemText(SelectedItem);
                Color fore = empty || !Enabled ? p.Muted : p.Text;
                TextRenderer.DrawText(g, text, Font, new Rectangle(12, 0, Math.Max(0, Width - 44), Height), fore, p.Input,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                using (var icons = new Font(Theme.IconFont, 8F))
                    TextRenderer.DrawText(g, "", icons, new Rectangle(Width - 34, 0, 28, Height), p.Muted, p.Input,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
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
            var area = new Rectangle(e.Bounds.X + 12, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 16), e.Bounds.Height);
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
            Theme.FillRound(g, back, r, 12);
            Theme.DrawRound(g, Theme.Blend(state, p.Card, 0.6F), 1, r, 12);
            using (var brush = new SolidBrush(state))
                g.FillEllipse(brush, 18, Height / 2F - 5, 10, 10);

            var flags = TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            int width = Math.Max(10, Width - 40 - 16);
            Size size = TextRenderer.MeasureText(g, Text, Font, new Size(width, int.MaxValue), flags);
            int height = Math.Min(size.Height, Height - 8);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(40, (Height - height) / 2, width, height), p.Text, back, flags | TextFormatFlags.EndEllipsis);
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
            return new ContextMenuStrip { Renderer = new MenuRenderer(), ShowImageMargin = false, Font = new Font(Theme.UiFont, 9.5F) };
        }
    }

    // The connection steps live behind the "?" button instead of the main window.
    sealed class HelpForm : Form
    {
        public HelpForm()
        {
            var p = Theme.Current;
            Text = "Как подключить телефон";
            Font = new Font(Theme.UiFont, 10F);
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(540, 350);
            BackColor = p.Window;
            ForeColor = p.Text;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20, 18, 20, 18), ColumnCount = 1, RowCount = 3 };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            var steps = new Card { Dock = DockStyle.Top, AutoSize = true, BackColor = p.Card, ColumnCount = 2 };
            steps.ColumnStyles.Clear();
            steps.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
            steps.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            string[] lines =
            {
                "Выбери наушники или колонки как выход звука Windows.",
                "На Android выбери этот ПК для «Мультимедиа» в настройках Bluetooth.",
                "Запусти звук на телефоне и на ПК."
            };
            for (int i = 0; i < lines.Length; i++)
            {
                steps.Controls.Add(new Label
                {
                    Text = (i + 1).ToString(), Dock = DockStyle.Fill, Height = 44, Margin = new Padding(0),
                    Font = new Font(Theme.BoldFont, 15F), ForeColor = p.AccentText, TextAlign = ContentAlignment.MiddleLeft
                }, 0, i);
                steps.Controls.Add(new Label
                {
                    Text = lines[i], Dock = DockStyle.Fill, Height = 44, Margin = new Padding(0),
                    ForeColor = p.Text, TextAlign = ContentAlignment.MiddleLeft
                }, 1, i);
            }
            root.Controls.Add(steps);

            root.Controls.Add(new Label
            {
                Text = "Принимается звук, который Android отправляет как мультимедиа.\r\n\r\n"
                    + "Звонки идут через «Связь с телефоном». Часть сигналов Android может звучать только на телефоне.",
                Dock = DockStyle.Fill, Margin = new Padding(2, 6, 2, 0), ForeColor = p.Muted, Font = new Font(Theme.UiFont, 9.5F)
            });

            var close = new FlatButton { Text = "Понятно", Kind = ButtonKind.Primary, AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(0), Font = new Font(Theme.BoldFont, 10F) };
            close.Click += delegate { Close(); };
            root.Controls.Add(close);
            AcceptButton = close;
            CancelButton = close;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(this);
        }
    }
}
