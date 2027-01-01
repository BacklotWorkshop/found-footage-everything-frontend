using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace FoundFootage
{
    // The Pages part of Settings: unused options on the left, a small picture of each page on the right, and dragging between them.
    public partial class SettingsForm
    {
        readonly List<string>[] pages;           // option ids on each page, in order; page 0 = not used
        OptionList unused; PagePlan plan; PageStrip strip; Panel frame; ComboBox topic; TextBox pageName; Label help;
        Button add, remove, up, down;
        int page = 1;                            // the page being arranged

        void BuildPages()
        {
            var p = Page("Pages");
            Lab(p, "Options you can add:", 10, 10, 210, 20);
            topic = new ComboBox { Location = new Point(S(10), S(32)), Width = S(210), DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Kind of option to list" };
            topic.Items.Add("All options");
            foreach (var o in options.All) if (!topic.Items.Contains(o.Topic)) topic.Items.Add(o.Topic);
            topic.SelectedIndex = 0;
            p.Controls.Add(topic);
            unused = new OptionList { Location = new Point(S(10), S(62)), Size = new Size(S(210), S(316)), IntegralHeight = false, AccessibleName = "Options you can add" };
            p.Controls.Add(unused);

            add = Btn(p, "Add  \u203A", 228, 170, 78, delegate { AddSelected(); });
            remove = Btn(p, "\u2039  Remove", 228, 204, 78, delegate { RemoveSelected(); });

            Lab(p, "Your pages. Drag options here and into the order you want:", 314, 10, 428, 20);
            strip = new PageStrip(S) { Location = new Point(S(314), S(32)), Size = new Size(S(428), S(29)), Names = set.PageNames };
            p.Controls.Add(strip);
            frame = new Panel { Location = new Point(S(314), S(60)), Size = new Size(S(428), S(318)), AutoScroll = true, BorderStyle = BorderStyle.FixedSingle };
            plan = new PagePlan(S);
            frame.Controls.Add(plan); p.Controls.Add(frame);

            Lab(p, "Page name:", 314, 391, 72, 20);
            pageName = Box(p, 388, 388, 166, 0); pageName.MaxLength = 24;
            up = Btn(p, "Move up", 564, 386, 86, delegate { Shift(-1); });
            down = Btn(p, "Move down", 656, 386, 86, delegate { Shift(1); });
            Btn(p, "Original layout", 314, 432, 138, delegate { LoadLayout(null); SetNames(new Settings().PageNames); page = 1; ShowPage(null); });
            Btn(p, "Import layout...", 459, 432, 138, delegate { Import(); });
            Btn(p, "Export layout...", 604, 432, 138, delegate { Export(); });
            help = Lab(p, "", 10, 386, 292, 80); help.Tag = Theme.Quiet;

            topic.SelectedIndexChanged += delegate { ListUnused(null); };
            strip.Picked += i => { page = i + 1; ShowPage(null); };
            pageName.TextChanged += delegate { if (!filling) { set.PageNames[page - 1] = pageName.Text; strip.Invalidate(); } };
            unused.SelectedIndexChanged += delegate { if (!filling && unused.Chosen != null) plan.Select(null); Buttons(); };
            unused.DoubleClick += delegate { AddSelected(); };
            unused.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { AddSelected(); e.Handled = true; } };
            plan.SelectionChanged += delegate { if (!filling && plan.Selected != null) { filling = true; unused.SelectedIndex = -1; filling = false; } Buttons(); };
            plan.RemoveAsked += delegate { RemoveSelected(); };
            plan.ShiftAsked += Shift;

            unused.Pressed += (o, at) => Hold(o, at); unused.Moved += Drag; unused.Released += Drop; unused.Lost += EndDrag;
            plan.Pressed += (o, at) => Hold(o, at); plan.Moved += Drag; plan.Released += Drop; plan.Lost += EndDrag;
            unused.MouseMove += delegate(object s, MouseEventArgs e) { int i = unused.IndexFromPoint(e.Location); Tip(unused, i >= 0 && i < unused.Items.Count && unused.GetItemRectangle(i).Contains(e.Location) ? unused.Items[i] as SearchOption : null); };
            plan.MouseMove += delegate(object s, MouseEventArgs e) { Tip(plan, plan.At(e.Location)); };
            unused.MouseLeave += delegate { Tip(unused, null); }; plan.MouseLeave += delegate { Tip(plan, null); };
            follow.Tick += delegate { if (dragging) Track(true); };
            FormClosed += delegate { EndDrag(); follow.Dispose(); tips.Dispose(); };
            ShowPage(null);
        }

        // ---- hover tips ----
        readonly ToolTip tips = new ToolTip { InitialDelay = 450, ReshowDelay = 150, AutoPopDelay = 20000 };
        SearchOption tipped;
        void Tip(Control c, SearchOption o)
        {
            if (held != null) o = null;   // not while dragging
            if (o == tipped) return;
            tipped = o;
            tips.SetToolTip(c, o == null ? "" : Wrap(o.Title + "\n" + About(o)));
        }
        static string About(SearchOption o) { return o.Help + (o.Slow ? " Slow: Everything has to read the files themselves." : "") + (o.Available ? "" : " Your version of Everything doesn't have this one, so it stays hidden."); }
        // Windows doesn't break long tips into lines by itself here.
        static string Wrap(string text)
        {
            var b = new System.Text.StringBuilder(); int n = 0;
            foreach (string w in text.Replace("\n", " \n ").Split(' '))
            {
                if (w == "") continue;
                if (w == "\n") { b.Append('\n'); n = 0; continue; }
                if (n > 0 && n + w.Length > 58) { b.Append('\n'); n = 0; }
                if (n > 0) { b.Append(' '); n++; }
                b.Append(w); n += w.Length;
            }
            return b.ToString();
        }

        void SetNames(string[] names) { set.PageNames = names; strip.Names = names; }

        // Shows the page being arranged and the options that are left over.
        void ShowPage(string select)
        {
            filling = true;
            strip.Current = page - 1; strip.Invalidate();
            pageName.Text = set.PageNames[page - 1];
            plan.Show(pages[page].ConvertAll(id => byId[id]), frame.Size);
            plan.Select(select != null && pages[page].Contains(select) ? byId[select] : null);
            filling = false;
            ListUnused(select);
            if (plan.Selected != null) ScrollTo(plan.Selected);
        }

        void ListUnused(string select)
        {
            filling = true;
            int top = unused.TopIndex;
            unused.BeginUpdate(); unused.Items.Clear();
            string last = null;
            foreach (var o in options.All)
            {
                if (!o.Available || PageOf(o.Id) != 0 || topic.SelectedIndex > 0 && o.Topic != topic.Text) continue;
                if (topic.SelectedIndex == 0 && o.Topic != last) unused.Items.Add(last = o.Topic);
                unused.Items.Add(o);
            }
            unused.EndUpdate();
            if (select != null && unused.Items.Contains(byId[select])) unused.SelectedItem = byId[select];
            else if (top < unused.Items.Count) unused.TopIndex = top;
            filling = false;
            Buttons();
        }

        void Buttons()
        {
            var o = held ?? plan.Selected ?? unused.Chosen;
            int i = plan.Selected == null ? -1 : pages[page].IndexOf(plan.Selected.Id);
            add.Enabled = unused.Chosen != null; remove.Enabled = up.Enabled = down.Enabled = i >= 0;
            if (i == 0) up.Enabled = false;
            if (i == pages[page].Count - 1) down.Enabled = false;
            help.Text = o == null ? "Click an option to see what it does." : About(o);
        }

        // Puts an option on a page (0 = not used) at a place in the order.
        public void Put(string id, int to, int index)
        {
            int was = PageOf(id), old = pages[was].IndexOf(id);
            pages[was].RemoveAt(old);
            if (was == to && old < index) index--;
            pages[to].Insert(Math.Max(0, Math.Min(index, pages[to].Count)), id);
            if (to > 0) page = to;
            else if (topic.SelectedIndex > 0 && topic.Text != byId[id].Topic) { filling = true; topic.SelectedIndex = 0; filling = false; }   // so it can be seen landing in the list
            ShowPage(id);
        }

        void AddSelected()
        {
            var o = unused.Chosen; if (o == null) return;
            int at = unused.SelectedIndex;
            Put(o.Id, page, int.MaxValue);
            // Leave the next one ready, so several can be added in a row.
            while (at < unused.Items.Count && !(unused.Items[at] is SearchOption)) at++;
            if (unused.Focused && at < unused.Items.Count) unused.SelectedIndex = at;
        }
        void RemoveSelected() { if (plan.Selected != null) Put(plan.Selected.Id, 0, int.MaxValue); }
        void Shift(int by)
        {
            if (plan.Selected == null) return;
            string id = plan.Selected.Id; int i = pages[page].IndexOf(id);
            if (i + by >= 0 && i + by < pages[page].Count) Put(id, page, by > 0 ? i + 2 : i - 1);
        }
        void ScrollTo(SearchOption o)
        {
            var r = plan.BoundsOf(o); int top = -frame.AutoScrollPosition.Y;
            if (r.Top < top) frame.AutoScrollPosition = new Point(0, r.Top - S(6));
            else if (r.Bottom > top + frame.ClientSize.Height) frame.AutoScrollPosition = new Point(0, r.Bottom - frame.ClientSize.Height + S(6));
        }

        // ---- dragging ----
        SearchOption held; bool dragging; Point pressed, mouse;
        int dropPage = -1, dropIndex, hover = -1; DateTime hoverSince;
        DragLabel ghost;
        readonly Timer follow = new Timer { Interval = 50 };   // keeps scrolling while the mouse is held still near an edge

        void Hold(SearchOption o, Point at) { held = o; pressed = at; dragging = false; Tip(unused, null); tips.SetToolTip(plan, ""); tips.SetToolTip(unused, ""); Buttons(); }
        void Drag(Point at)
        {
            if (held == null) return;
            if (!dragging)
            {
                if (Math.Abs(at.X - pressed.X) < S(5) && Math.Abs(at.Y - pressed.Y) < S(5)) return;
                dragging = true;
                ghost = new DragLabel(held.Title, Font, S); ghost.Location = new Point(at.X + S(12), at.Y + S(8)); ghost.Show(this);
                follow.Start();
            }
            mouse = at; Track(false);
        }

        void Track(bool tick)
        {
            ghost.Location = new Point(mouse.X + S(12), mouse.Y + S(8));
            dropPage = -1; plan.Marker = Rectangle.Empty;
            int over = strip.At(strip.PointToClient(mouse));
            if (over != hover) { hover = over; hoverSince = DateTime.Now; }
            strip.Target = over;
            if (over >= 0)
            {
                dropPage = over + 1; dropIndex = int.MaxValue;
                // Waiting on a page tab opens that page, so the option can be put in an exact spot.
                if (over != page - 1 && (DateTime.Now - hoverSince).TotalMilliseconds > 500) { page = over + 1; ShowPage(null); }
            }
            else if (frame.RectangleToScreen(frame.ClientRectangle).Contains(mouse))
            {
                int y = frame.PointToClient(mouse).Y, step = y < S(20) ? -S(10) : y > frame.ClientSize.Height - S(20) ? S(10) : 0;
                if (tick && step != 0) frame.AutoScrollPosition = new Point(0, Math.Max(0, -frame.AutoScrollPosition.Y + step));
                dropPage = page; dropIndex = plan.Hit(plan.PointToClient(mouse));
            }
            else if (PageOf(held.Id) > 0 && unused.RectangleToScreen(unused.ClientRectangle).Contains(mouse)) dropPage = 0;
            Cursor.Current = dropPage >= 0 ? Cursors.Hand : Cursors.No;
        }

        void Drop(Point at)
        {
            if (dragging) { mouse = at; Track(false); }
            var o = held; int to = dragging ? dropPage : -1, index = dropIndex;
            EndDrag();
            if (o != null && to >= 0) Put(o.Id, to, index);
        }

        void EndDrag()
        {
            held = null; if (!IsDisposed) Buttons();
            if (!dragging) return;
            dragging = false; follow.Stop(); dropPage = hover = -1;
            ghost.Close(); ghost.Dispose(); ghost = null;
            if (!plan.IsDisposed) plan.Marker = Rectangle.Empty;
            if (!strip.IsDisposed) strip.Target = -1;
            Cursor.Current = Cursors.Default;
        }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (dragging && k == Keys.Escape) { EndDrag(); return true; }   // cancels the drag, not the window
            return base.ProcessCmdKey(ref m, k);
        }

        // ---- a layout in a file of its own, to keep or share ----
        const string LayoutFilter = "Layout files (*.ini)|*.ini|All files (*.*)|*.*";
        void Export()
        {
            using (var d = new SaveFileDialog { Title = "Export layout", Filter = LayoutFilter, FileName = "My layout.ini" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                if (string.Equals(Path.GetFullPath(d.FileName), Path.GetFullPath(Settings.FilePath), StringComparison.OrdinalIgnoreCase)) { Say("That is the program's own settings file. Please pick another name."); return; }
                try { SaveLayout(d.FileName); } catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; Say("The layout wasn't saved: " + ex.Message); }
            }
        }
        void Import()
        {
            using (var d = new OpenFileDialog { Title = "Import layout", Filter = LayoutFilter })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { if (!OpenLayout(d.FileName)) Say("There is no layout in that file, so nothing was changed."); }
                catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; Say("The layout wasn't opened: " + ex.Message); }
            }
        }
        void Say(string text) { MessageBox.Show(this, text, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }

        public void SaveLayout(string file) { Settings.WriteLayout(file, set.PageNames, CurrentLayout()); }
        public bool OpenLayout(string file)
        {
            var s = Settings.Read(file);
            if (s.Layout == null || !s.Layout.Exists(x => x.Value > 0 && byId.ContainsKey(x.Key))) return false;
            LoadLayout(s.Layout); SetNames(s.PageNames); page = 1; ShowPage(null);
            return true;
        }
        List<KeyValuePair<string, int>> CurrentLayout()
        {
            var l = new List<KeyValuePair<string, int>>();
            for (int i = 1; i <= pages.Length; i++) foreach (string id in pages[i % pages.Length]) l.Add(new KeyValuePair<string, int>(id, i % pages.Length));
            return l;
        }
    }

    // The left-hand list, with a heading above each kind of option.
    public class OptionList : ThemedList
    {
        public event Action<SearchOption, Point> Pressed;
        public event Action<Point> Moved, Released;
        public event Action Lost;
        bool holding;

        public SearchOption Chosen { get { return SelectedItem as SearchOption; } }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); ItemHeight = Font.Height * 5 / 4; }

        static Point At(Message m) { int v = unchecked((int)m.LParam.ToInt64()); return new Point((short)(v & 0xFFFF), (short)(v >> 16)); }
        protected override void WndProc(ref Message m)
        {
            // Windows' own list would change the selected row while dragging, so it isn't told about those moves.
            if (holding && m.Msg == 0x200) { if (((int)m.WParam & 1) != 0) { Moved(PointToScreen(At(m))); return; } }
            if (holding && (m.Msg == 0x113 || m.Msg == 0x118)) return;
            if (m.Msg == 0x202 && holding) { holding = false; Released(PointToScreen(At(m))); }
            base.WndProc(ref m);
            if (m.Msg == 0x201)
            {
                int i = IndexFromPoint(At(m));
                var o = i >= 0 && i < Items.Count ? Items[i] as SearchOption : null;
                if (o != null) { holding = true; Pressed(o, PointToScreen(At(m))); }
            }
            if (m.Msg == 0x215 && holding) { holding = false; Lost(); }
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            var o = Items[e.Index] as SearchOption;
            bool on = o != null && (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(on ? Theme.Selected : Theme.Input)) e.Graphics.FillRectangle(b, e.Bounds);
            var r = e.Bounds; int pad = Font.Height / 4; r.X += pad; r.Width -= pad;
            const TextFormatFlags f = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            if (o == null) { using (var bold = new Font(Font, FontStyle.Bold)) TextRenderer.DrawText(e.Graphics, (string)Items[e.Index], bold, r, Theme.Heading, f); return; }
            r.X += pad * 3; r.Width -= pad * 3;
            TextRenderer.DrawText(e.Graphics, o.Title + (o.Slow ? "  (slow)" : ""), Font, r, Theme.Text, f);
        }
    }

    // The row of page names above the picture.
    public class PageStrip : Control
    {
        readonly Func<int, int> S;
        public string[] Names; public int Current; int target = -1;
        public event Action<int> Picked;
        public int Target { set { if (target != value) { target = value; Invalidate(); } } }

        public PageStrip(Func<int, int> s) { S = s; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); AccessibleName = "Pages"; }
        Rectangle Tab(int i) { int gap = S(4), w = (Width - gap * (Names.Length - 1)) / Names.Length; return new Rectangle(i * (w + gap), 0, i == Names.Length - 1 ? Width - i * (w + gap) : w, Height); }
        public int At(Point p) { for (int i = 0; i < Names.Length; i++) if (Tab(i).Contains(p)) return i; return -1; }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); Pick(At(e.Location)); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Left) Pick(Current - 1); else if (e.KeyCode == Keys.Right) Pick(Current + 1); base.OnKeyDown(e); }
        void Pick(int i) { if (i >= 0 && i < Names.Length && i != Current) Picked(i); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Page);
            using (var p = new Pen(Theme.Border)) { var c = Tab(Current); e.Graphics.DrawLine(p, 0, Height - 1, c.Left, Height - 1); e.Graphics.DrawLine(p, c.Right - 1, Height - 1, Width, Height - 1); }
            for (int i = 0; i < Names.Length; i++)
            {
                var r = Tab(i); bool on = i == Current;
                using (var b = new SolidBrush(i == target ? Theme.Selected : on ? Theme.Page : Theme.HeaderBack)) e.Graphics.FillRectangle(b, r.X, r.Y, r.Width, on ? r.Height : r.Height - 1);
                using (var p = new Pen(Theme.Border)) e.Graphics.DrawLines(p, new[] { new Point(r.Left, r.Bottom), new Point(r.Left, r.Top), new Point(r.Right - 1, r.Top), new Point(r.Right - 1, r.Bottom) });
                if (on) using (var b = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(b, r.X, r.Y, r.Width, S(3));
                TextRenderer.DrawText(e.Graphics, Names[i], Font, Rectangle.Inflate(r, -S(4), 0), on ? Theme.Text : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                if (on && Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(r, -S(5), -S(5)), Theme.Text, Theme.Page);
            }
        }
    }

    // A small picture of one page. The tiles wrap exactly as the boxes do in the main window.
    public class PagePlan : Control
    {
        readonly Func<int, int> S;
        List<SearchOption> items = new List<SearchOption>(); readonly List<Rectangle> tiles = new List<Rectangle>();
        Rectangle marker; bool holding;
        public SearchOption Selected { get; private set; }
        public event Action SelectionChanged, RemoveAsked, Lost;
        public event Action<int> ShiftAsked;
        public event Action<SearchOption, Point> Pressed;
        public event Action<Point> Moved, Released;

        public PagePlan(Func<int, int> s)
        {
            S = s;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            TabStop = true; AccessibleName = "Options on this page"; AccessibleRole = AccessibleRole.List;
        }

        public void Show(List<SearchOption> list, Size room)
        {
            items = list; marker = Rectangle.Empty;
            int w = room.Width - 2, h = Place(w);
            if (h > room.Height - 2) { w -= SystemInformation.VerticalScrollBarWidth; h = Place(w); }
            Size = new Size(w, Math.Max(h, room.Height - 2));
            Invalidate();
        }

        int Place(int width)
        {
            tiles.Clear();
            int edge = S(6), inner = width - 2 * edge, x = 0, y = edge, row = 0;
            foreach (var o in items)
            {
                if (x + o.Span > 12) { y += row; x = row = 0; }
                int left = edge + inner * x / 12, right = edge + inner * (x + o.Span) / 12, h = S(24) * Math.Max(1, (int)Math.Round(o.Box.Height / (double)S(OptionSet.LineH)));
                tiles.Add(new Rectangle(left + S(2), y + S(2), right - left - S(4), h - S(4)));
                x += o.Span; row = Math.Max(row, h);
            }
            return y + row + edge;
        }

        public SearchOption At(Point p) { int i = tiles.FindIndex(t => t.Contains(p)); return i < 0 ? null : items[i]; }
        public Rectangle BoundsOf(SearchOption o) { int i = items.IndexOf(o); return i < 0 ? Rectangle.Empty : tiles[i]; }
        public Rectangle Marker { set { if (marker != value) { marker = value; Invalidate(); } } }
        public void Select(SearchOption o)
        {
            Selected = o; AccessibleDescription = o == null ? "" : "Selected: " + o.Title;
            Invalidate(); if (SelectionChanged != null) SelectionChanged();
        }

        // Where a dropped option would go, and a bar to show it.
        public int Hit(Point p)
        {
            int i = 0; bool after = false;
            for (; i < items.Count; i++)
            {
                var t = tiles[i]; bool full = items[i].Span == 12;
                int top = t.Top - S(2);
                if (p.Y < top) break;                                   // above this row, so after everything before it
                int bottom = top; for (int k = 0; k < items.Count; k++) if (tiles[k].Top == t.Top) bottom = Math.Max(bottom, tiles[k].Bottom + S(2));
                if (p.Y < bottom && (full ? p.Y < t.Top + t.Height / 2 : p.X < t.Left + t.Width / 2)) { after = false; break; }
                after = p.Y < bottom || i == items.Count - 1;           // the bar belongs beside the one just passed
            }
            if (items.Count == 0) { Marker = new Rectangle(S(8), S(8), Width - S(16), S(3)); return 0; }
            int by = after ? i - 1 : Math.Min(i, items.Count - 1);
            var r = tiles[by];
            Marker = items[by].Span == 12 ? new Rectangle(r.Left, after ? r.Bottom + S(1) : r.Top - S(3), r.Width, S(3)) : new Rectangle(after ? r.Right + S(1) : r.Left - S(3), r.Top, S(3), r.Height);
            return i;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus(); base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int i = tiles.FindIndex(t => t.Contains(e.Location));
            Select(i < 0 ? null : items[i]);
            if (i >= 0) { holding = true; Pressed(items[i], PointToScreen(e.Location)); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (holding) Moved(PointToScreen(e.Location)); else Cursor = tiles.Exists(t => t.Contains(e.Location)) ? Cursors.SizeAll : Cursors.Default;
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { if (holding) { holding = false; Released(PointToScreen(e.Location)); } base.OnMouseUp(e); }
        protected override void OnMouseCaptureChanged(EventArgs e) { if (holding && !Capture) { holding = false; Lost(); } base.OnMouseCaptureChanged(e); }

        protected override bool IsInputKey(Keys k) { var c = k & Keys.KeyCode; return c == Keys.Up || c == Keys.Down || c == Keys.Left || c == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int by = e.KeyCode == Keys.Up || e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Down || e.KeyCode == Keys.Right ? 1 : 0;
            if (e.KeyCode == Keys.Delete) RemoveAsked();
            else if (by != 0 && e.Control) ShiftAsked(by);
            else if (by != 0 && items.Count > 0) Select(items[Math.Max(0, Math.Min(items.Count - 1, (Selected == null ? by > 0 ? -1 : items.Count : items.IndexOf(Selected)) + by))]);
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Theme.Page);
            if (items.Count == 0) TextRenderer.DrawText(g, "Drag options here.\n\nA page with nothing on it isn't shown.", Font, ClientRectangle, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < items.Count; i++)
            {
                var r = tiles[i]; var o = items[i]; bool on = o == Selected;
                Tile(g, r, on, S);
                // Two columns of dots, the usual sign for "this can be dragged".
                using (var b = new SolidBrush(Theme.Border)) for (int k = 0; k < 6; k++) g.FillEllipse(b, r.X + S(5) + k % 2 * S(4), r.Y + r.Height / 2 - S(5) + k / 2 * S(4), S(2), S(2));
                TextRenderer.DrawText(g, o.Title, Font, Rectangle.FromLTRB(r.X + S(14), r.Y, r.Right - S(2), r.Bottom), o.Available ? Theme.Text : Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
            g.SmoothingMode = SmoothingMode.None;
            if (!marker.IsEmpty) using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, marker);
        }

        public static void Tile(Graphics g, Rectangle r, bool on, Func<int, int> S)
        {
            int d = S(6); var box = new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1);
            using (var path = new GraphicsPath())
            {
                path.AddArc(box.X, box.Y, d, d, 180, 90); path.AddArc(box.Right - d, box.Y, d, d, 270, 90); path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90); path.AddArc(box.X, box.Bottom - d, d, d, 90, 90); path.CloseFigure();
                using (var b = new SolidBrush(on ? Theme.Selected : Theme.HeaderBack)) g.FillPath(b, path);
                using (var p = new Pen(on ? Theme.Accent : Theme.Border)) g.DrawPath(p, path);
            }
        }
    }

    // The name that follows the mouse while dragging.
    public class DragLabel : Form
    {
        readonly Func<int, int> S;
        public DragLabel(string text, Font font, Func<int, int> s)
        {
            S = s; Text = text; Font = font; AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Opacity = .9; DoubleBuffered = true;
            Size = new Size(TextRenderer.MeasureText(text, font).Width + S(16), S(24));
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x20 | 0x80; return c; } }   // never takes the focus or the mouse
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Selected);
            using (var p = new Pen(Theme.Accent)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}
