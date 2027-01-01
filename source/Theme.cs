using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FoundFootage
{
    // Light and dark colors. Windows Forms has no dark mode of its own, so a few controls are drawn here.
    public static class Theme
    {
        public static bool Dark { get; private set; }

        static Color Pick(int light, int dark) { return Color.FromArgb(unchecked((int)0xFF000000) | (Dark ? dark : light)); }
        public static Color Window { get { return Pick(0xF8F9FB, 0x202020); } }
        public static Color Page { get { return Pick(0xFFFFFF, 0x2B2B2B); } }
        public static Color Input { get { return Pick(0xFFFFFF, 0x383838); } }
        public static Color Text { get { return Pick(0x1E2228, 0xF0F0F0); } }
        public static Color Muted { get { return Pick(0x555C66, 0xB4B4B4); } }
        public static Color Border { get { return Pick(0xACB0B8, 0x6A6A6A); } }
        public static Color Good { get { return Pick(0x005C3C, 0x7FD6A8); } }
        public static Color Bad { get { return Pick(0xB02A1E, 0xFF9A8C); } }
        public static Color Warn { get { return Pick(0x965400, 0xF2BE6A); } }
        public static Color Heading { get { return Pick(0x005499, 0x7CC0FF); } }
        public static Color Selected { get { return Pick(0xD6E8FA, 0x2F4F6F); } }
        public static Color HeaderBack { get { return Pick(0xEEF1F5, 0x383838); } }
        public static Color Accent { get { return Pick(0x0067C0, 0x4CA6F0); } }

        // "light", "dark" or "system"
        public static void Choose(string setting)
        {
            Dark = !SystemInformation.HighContrast && (setting == "dark" || setting == "system" && WindowsIsDark());
            Mode();
        }
        public static bool WindowsIsDark()
        {
            object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
            return v is int && (int)v == 0;
        }

        // Labels tagged Quiet are greyer; the button tagged Main keeps its blue.
        public const string Quiet = "quiet", Main = "main";

        public static void Apply(Control c)
        {
            if (c is Form) { c.BackColor = Window; c.ForeColor = Text; }
            else if (c is TabPage || c is Panel) c.BackColor = Page;
            else if (c is TextBox || c is ComboBox || c is ListBox) { c.BackColor = Input; c.ForeColor = Text; }
            else if (c is GroupPicker) { c.BackColor = Input; c.ForeColor = Text; ((Button)c).FlatAppearance.BorderColor = Border; }
            else if (c is LinkLabel) ((LinkLabel)c).LinkColor = ((LinkLabel)c).ActiveLinkColor = Heading;
            else if (c is Label && (c.Tag as string) == Quiet) c.ForeColor = Muted;
            else if (c is Button && (c.Tag as string) != Main)
            {
                var b = (Button)c;
                b.FlatStyle = Dark ? FlatStyle.Flat : FlatStyle.Standard;
                b.FlatAppearance.BorderColor = Border;
                b.Paint -= PaintOff; if (Dark) b.Paint += PaintOff;
                if (Dark) { b.BackColor = Color.FromArgb(62, 62, 62); b.ForeColor = Text; }
                else { b.ForeColor = Text; b.BackColor = SystemColors.Control; b.UseVisualStyleBackColor = true; }
            }
            else if (c is CheckBox || c is RadioButton) { c.Paint -= PaintMark; if (Dark) c.Paint += PaintMark; }
            c.HandleCreated -= Native; c.HandleCreated += Native;
            if (c.IsHandleCreated) Native(c, EventArgs.Empty);
            foreach (Control child in c.Controls) Apply(child);
            c.Invalidate();
        }

        public static void Menu(ToolStrip m) { m.Renderer = new ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = false }; m.BackColor = Input; m.ForeColor = Text; }
        class MenuColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Input; } }
            public override Color ImageMarginGradientBegin { get { return Input; } }
            public override Color ImageMarginGradientMiddle { get { return Input; } }
            public override Color ImageMarginGradientEnd { get { return Input; } }
            public override Color MenuItemSelected { get { return Selected; } }
            public override Color MenuItemBorder { get { return Selected; } }
            public override Color MenuBorder { get { return Border; } }
            public override Color SeparatorDark { get { return Border; } }
            public override Color SeparatorLight { get { return Input; } }
        }

        public static void Tips(ToolTip t)
        {
            t.Draw -= DrawTip;
            t.OwnerDraw = Dark; t.BackColor = Dark ? Input : SystemColors.Info; t.ForeColor = Dark ? Text : SystemColors.InfoText;
            if (Dark) t.Draw += DrawTip;
        }
        static void DrawTip(object s, DrawToolTipEventArgs e) { e.DrawBackground(); e.DrawBorder(); e.DrawText(); }

        // Windows writes a grayed-out button's name almost black, which can't be read on a dark button.
        static void PaintOff(object s, PaintEventArgs e)
        {
            var b = (Button)s;
            if (b.Enabled) return;
            var r = b.ClientRectangle; r.Inflate(-2, -2);
            using (var back = new SolidBrush(b.BackColor)) e.Graphics.FillRectangle(back, r);
            TextRenderer.DrawText(e.Graphics, b.Text, b.Font, r, Color.FromArgb(145, 145, 145), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        // ---- tick boxes and dots ----
        static void PaintMark(object s, PaintEventArgs e)
        {
            var c = (Control)s;
            int z = (int)Math.Round(13 * e.Graphics.DpiX / 96f);
            using (var b = new SolidBrush(c.Parent == null ? Page : c.Parent.BackColor)) e.Graphics.FillRectangle(b, 0, 0, z + 1, c.Height);
            var at = new Rectangle(0, (c.Height - z) / 2, z, z);
            if (c is RadioButton) Dot(e.Graphics, at, ((RadioButton)c).Checked); else Tick(e.Graphics, at, ((CheckBox)c).Checked);
        }

        public static void Tick(Graphics g, Rectangle r, bool on)
        {
            var old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            var box = new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1);
            using (var b = new SolidBrush(on ? Accent : Input)) g.FillRectangle(b, box);
            using (var p = new Pen(on ? Accent : Color.FromArgb(150, 150, 150))) g.DrawRectangle(p, box);
            if (on)
                using (var p = new Pen(Dark ? Color.Black : Color.White, r.Width / 7f))
                    g.DrawLines(p, new[] { new PointF(r.X + r.Width * .22f, r.Y + r.Height * .48f), new PointF(r.X + r.Width * .42f, r.Y + r.Height * .68f), new PointF(r.X + r.Width * .76f, r.Y + r.Height * .28f) });
            g.SmoothingMode = old;
        }

        public static void Dot(Graphics g, Rectangle r, bool on)
        {
            var old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            var box = new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1);
            using (var b = new SolidBrush(on ? Accent : Input)) g.FillEllipse(b, box);
            using (var p = new Pen(on ? Accent : Color.FromArgb(150, 150, 150))) g.DrawEllipse(p, box);
            if (on) using (var b = new SolidBrush(Dark ? Color.Black : Color.White)) g.FillEllipse(b, r.X + r.Width * .29f, r.Y + r.Height * .29f, r.Width * .38f, r.Height * .38f);
            g.SmoothingMode = old;
        }

        // ---- asking Windows for its own dark title bars, drop-downs and scroll bars ----
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string ids);
        [DllImport("uxtheme.dll", EntryPoint = "#133")] static extern bool AllowDarkModeForWindow(IntPtr h, bool allow);
        [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
        [DllImport("uxtheme.dll", EntryPoint = "#136")] static extern void FlushMenuThemes();
        [DllImport("user32.dll")] static extern bool GetComboBoxInfo(IntPtr h, ref ComboInfo info);
        [StructLayout(LayoutKind.Sequential)] struct ComboInfo { public int Size, L1, T1, R1, B1, L2, T2, R2, B2, State; public IntPtr Combo, Item, List; }

        // Numbers 133 to 136 aren't documented by Microsoft, so they're only used on Windows versions known to have them.
        static readonly bool supported = Build() >= 18362;
        static int Build() { int n; return int.TryParse(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", "0") as string, out n) ? n : 0; }

        [DllImport("user32.dll")] static extern IntPtr GetWindowDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr area, IntPtr region, int flags);

        // Windows gives lists and tall text boxes a white edge in dark mode, so draw over it.
        public static void Edge(Control c)
        {
            if (!Dark || c is TickList) return;
            IntPtr dc = GetWindowDC(c.Handle);
            if (dc == IntPtr.Zero) return;
            try
            {
                using (var g = Graphics.FromHdc(dc))
                using (var outer = new Pen(Border))
                using (var inner = new Pen(Input))
                { g.DrawRectangle(outer, 0, 0, c.Width - 1, c.Height - 1); g.DrawRectangle(inner, 1, 1, c.Width - 3, c.Height - 3); }
            }
            finally { ReleaseDC(c.Handle, dc); }
        }

        static void Mode()
        {
            if (!supported) return;
            try { SetPreferredAppMode(Dark ? 2 : 3); FlushMenuThemes(); } catch (EntryPointNotFoundException) { }
        }

        static void Native(object s, EventArgs e)
        {
            var c = (Control)s;
            if (!supported) return;
            try
            {
                if (c is Form) { int on = Dark ? 1 : 0; DwmSetWindowAttribute(c.Handle, 20, ref on, 4); return; }
                if (!(c is TextBox || c is ComboBox || c is ListBox || c is ScrollBar || c is Panel)) return;   // a TabPage is a Panel too
                AllowDarkModeForWindow(c.Handle, Dark);
                bool field = c is ComboBox || c is TextBox && !((TextBox)c).Multiline;
                SetWindowTheme(c.Handle, Dark ? field ? "DarkMode_CFD" : "DarkMode_Explorer" : null, null);
                RedrawWindow(c.Handle, IntPtr.Zero, IntPtr.Zero, 0x401);   // edges too
                if (c is ComboBox)
                {
                    var info = new ComboInfo { Size = Marshal.SizeOf(typeof(ComboInfo)) };
                    if (GetComboBoxInfo(c.Handle, ref info)) { AllowDarkModeForWindow(info.List, Dark); SetWindowTheme(info.List, Dark ? "DarkMode_Explorer" : null, null); }
                }
            }
            catch (EntryPointNotFoundException) { } catch (DllNotFoundException) { }
        }
    }

    // Tabs that are drawn here in dark mode and by Windows in light mode.
    // A page that only scrolls up and down. It starts out tiny, and Windows would keep the sideways bar from that.
    public class TallPage : TabPage
    {
        [DllImport("user32.dll")] static extern bool ShowScrollBar(IntPtr h, int bar, bool show);
        public TallPage(string title) : base(title) { }
        void NoSideways() { if (IsHandleCreated && !HScroll) ShowScrollBar(Handle, 0, false); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); NoSideways(); }
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); NoSideways(); }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); NoSideways(); }
    }

    public class ThemedTabs : TabControl
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        IntPtr font;

        public void Restyle()
        {
            if (GetStyle(ControlStyles.UserPaint) == Theme.Dark) { Invalidate(true); return; }
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, Theme.Dark);
            if (IsHandleCreated) RecreateHandle();
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Windows sizes the tabs from this font, and isn't told about it when we do the drawing.
            if (GetStyle(ControlStyles.UserPaint)) { if (font == IntPtr.Zero) font = Font.ToHfont(); SendMessage(Handle, 0x30, font, (IntPtr)1); SendMessage(Handle, 0x1D, IntPtr.Zero, IntPtr.Zero); }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Window);
            if (TabCount == 0) return;
            var body = DisplayRectangle; body.Inflate(3, 3);
            using (var b = new SolidBrush(Theme.Page)) e.Graphics.FillRectangle(b, body);
            using (var p = new Pen(Color.FromArgb(80, 80, 80)))
            {
                e.Graphics.DrawRectangle(p, body.X, body.Y, body.Width - 1, body.Height - 1);
                for (int i = 0; i < TabCount; i++)
                {
                    var r = GetTabRect(i); bool on = i == SelectedIndex;
                    if (on) { r.Y -= 2; r.Height += 3; }
                    using (var b = new SolidBrush(on ? Theme.Page : Theme.Window)) e.Graphics.FillRectangle(b, r);
                    e.Graphics.DrawLines(p, new[] { new Point(r.Left, r.Bottom - 1), new Point(r.Left, r.Top), new Point(r.Right - 1, r.Top), new Point(r.Right - 1, r.Bottom - 1) });
                    TextRenderer.DrawText(e.Graphics, TabPages[i].Text, Font, r, on ? Theme.Text : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    if (on && Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(r, -3, -3), Theme.Text, Theme.Page);
                }
            }
        }
        protected override void Dispose(bool disposing) { base.Dispose(disposing); if (font != IntPtr.Zero) { DeleteObject(font); font = IntPtr.Zero; } }
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    }

    // Windows can't draw a dark date box, so its normal picture is recolored: white becomes dark, black becomes light.
    public class ThemedDate : DateTimePicker
    {
        [StructLayout(LayoutKind.Sequential)] struct PaintInfo { public IntPtr Dc; public int Erase, L, T, R, B, Restore, Update; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Reserved; }
        [DllImport("user32.dll")] static extern IntPtr BeginPaint(IntPtr h, out PaintInfo p);
        [DllImport("user32.dll")] static extern bool EndPaint(IntPtr h, ref PaintInfo p);

        protected override void WndProc(ref Message m)
        {
            if (!Theme.Dark || Width < 1 || Height < 1) { base.WndProc(ref m); return; }
            if (m.Msg == 0x14) { m.Result = (IntPtr)1; return; }
            if (m.Msg == 0xF)
            {
                PaintInfo p; BeginPaint(Handle, out p);
                try { using (var g = Graphics.FromHdc(p.Dc)) Draw(g); } finally { EndPaint(Handle, ref p); }
                return;
            }
            if (m.Msg == 0x318) { using (var g = Graphics.FromHdc(m.WParam)) Draw(g); return; }
            base.WndProc(ref m);
        }

        void Draw(Graphics target)
        {
            using (var normal = new Bitmap(Width, Height))
            {
                using (var g = Graphics.FromImage(normal))
                {
                    g.Clear(Color.White);
                    IntPtr dc = g.GetHdc();
                    try { var print = Message.Create(Handle, 0x318, dc, (IntPtr)4); base.WndProc(ref print); } finally { g.ReleaseHdc(dc); }
                }
                float back = Theme.Input.R / 255f, front = Theme.Text.R / 255f, k = back - front;
                var recolor = new ColorMatrix(new[] {
                    new[] { .30f * k, .30f * k, .30f * k, 0, 0 }, new[] { .59f * k, .59f * k, .59f * k, 0, 0 }, new[] { .11f * k, .11f * k, .11f * k, 0, 0 },
                    new[] { 0f, 0, 0, 1, 0 }, new[] { front, front, front, 0, 1 } });
                using (var a = new ImageAttributes())
                {
                    a.SetColorMatrix(recolor);
                    target.DrawImage(normal, new Rectangle(0, 0, Width, Height), 0, 0, Width, Height, GraphicsUnit.Pixel, a);
                }
            }
        }
    }

    public class ThemedText : TextBox
    {
        protected override void WndProc(ref Message m) { base.WndProc(ref m); if (m.Msg == 0x85 && Multiline) Theme.Edge(this); }
    }

    // Lists whose selected row stays readable in both modes.
    public class ThemedList : ListBox
    {
        public Func<int, bool> Faded;   // rows shown in grey italics
        public ThemedList() { DrawMode = DrawMode.OwnerDrawFixed; }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); ItemHeight = Font.Height; }
        protected override void WndProc(ref Message m) { base.WndProc(ref m); if (m.Msg == 0x85) Theme.Edge(this); }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            bool on = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(on ? Theme.Dark ? Theme.Selected : SystemColors.Highlight : Theme.Input)) e.Graphics.FillRectangle(b, e.Bounds);
            bool faded = Faded != null && Faded(e.Index);
            using (var f = new Font(Font, faded ? FontStyle.Italic : FontStyle.Regular))
                TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), f, e.Bounds, on && !Theme.Dark ? SystemColors.HighlightText : faded ? Theme.Muted : Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    // The tick lists inside the File type and Look in drop-downs.
    public class TickList : CheckedListBox
    {
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (!Theme.Dark || e.Index < 0 || e.Index >= Items.Count) { base.OnDrawItem(e); return; }
            using (var b = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Theme.Selected : Theme.Input)) e.Graphics.FillRectangle(b, e.Bounds);
            int z = Math.Min(e.Bounds.Height - 2, (int)Math.Round(13 * e.Graphics.DpiX / 96f));
            Theme.Tick(e.Graphics, new Rectangle(e.Bounds.X + 2, e.Bounds.Y + (e.Bounds.Height - z) / 2, z, z), GetItemChecked(e.Index));
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, Rectangle.FromLTRB(e.Bounds.X + z + 5, e.Bounds.Y, e.Bounds.Right, e.Bounds.Bottom), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}
