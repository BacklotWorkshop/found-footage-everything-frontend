using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace FoundFootage
{
    // One box on the form. Its value can be read and set as text, which is how searches are saved.
    public class Field
    {
        public string Key, Default = "";
        public bool Counts = true;   // false for the MB/KB lists: changing only those isn't a search
        public Func<string> Get;
        public Action<string> Set;
    }

    // One thing a person can switch on, move to another page or reorder in Settings.
    public class SearchOption
    {
        public string Id, Title, Topic, Help;
        public int Span;            // width out of 12
        public bool Original;       // on page 1 in the original layout
        public bool Slow;
        public Version Needs;       // the first Everything version that has this; null = any this program supports
        public bool Available { get { return Engine.Has(Needs); } }
        public Panel Box;
        public List<Field> Fields = new List<Field>();
        public bool IsSet { get { foreach (var f in Fields) if (f.Counts && f.Get() != f.Default) return true; return false; } }
        public override string ToString() { return Title; }
    }

    // A drop-down where several file groups can be ticked at once.
    public class GroupPicker : Button
    {
        readonly TickList list = new TickList { CheckOnClick = true, BorderStyle = BorderStyle.None, IntegralHeight = false };
        readonly ToolStripDropDown drop = new ToolStripDropDown { Padding = new Padding(1) };
        readonly ToolStripControlHost host;
        DateTime closed;
        bool filling;
        public event EventHandler Picked;
        public event EventHandler EditGroups;

        public GroupPicker()
        {
            FlatStyle = FlatStyle.Flat; BackColor = Color.White; TextAlign = ContentAlignment.MiddleLeft; UseMnemonic = false; AutoEllipsis = true;
            Padding = new Padding(0, 0, 14, 0);
            var panel = new Panel { BackColor = Color.White };
            var edit = new LinkLabel { Text = "Edit file groups...", Dock = DockStyle.Bottom, TextAlign = ContentAlignment.MiddleLeft };
            edit.Click += delegate { drop.Close(); if (EditGroups != null) EditGroups(this, EventArgs.Empty); };
            list.Dock = DockStyle.Fill;
            panel.Controls.Add(list); panel.Controls.Add(edit);
            host = new ToolStripControlHost(panel) { AutoSize = false, Margin = Padding.Empty, Padding = Padding.Empty };
            drop.Items.Add(host);
            drop.Closed += delegate { closed = DateTime.UtcNow; };
            list.ItemCheck += delegate(object s, ItemCheckEventArgs e)
            {
                if (filling) return;
                // The tick only changes after this event, so read it a moment later.
                BeginInvoke((Action)delegate { ShowText(); if (Picked != null) Picked(this, EventArgs.Empty); });
            };
            ShowText();
        }

        public void SetGroups(List<FileGroup> groups)
        {
            var on = Value;
            all = groups;
            Value = on;
        }

        List<FileGroup> all = new List<FileGroup>();
        public List<FileGroup> Chosen { get { var l = new List<FileGroup>(); foreach (FileGroup g in list.CheckedItems) l.Add(g); return l; } }

        // Names separated by semicolons. Names that no longer exist are listed in Missing.
        public string Missing = "";
        public string Value
        {
            get { var l = new List<string>(); foreach (var g in Chosen) l.Add(g.Name); return string.Join(";", l.ToArray()); }
            set
            {
                filling = true;
                var want = new List<string>(value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
                // An inactive group is only listed when a saved search needs it.
                list.Items.Clear();
                foreach (var g in all) { bool on = want.Remove(g.Name); if (g.Active || on) list.Items.Add(g, on); }
                Missing = string.Join(", ", want.ToArray());
                filling = false;
                ShowText();
            }
        }

        void ShowText()
        {
            var c = Chosen;
            Text = c.Count == 0 ? "Any type" : c.Count == 1 ? c[0].Name : c.Count + " types";
            AccessibleName = "File type: " + (c.Count == 0 ? "any" : Value);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if ((DateTime.UtcNow - closed).TotalMilliseconds < 200) return;   // this click just closed the list
            list.Font = Font;   // before measuring, or the list comes out too short
            int line = list.ItemHeight;
            host.Size = new Size(Math.Max(Width, line * 12), Math.Min(list.Items.Count, 20) * line + line * 2);
            Theme.Apply(host.Control); drop.BackColor = Theme.Border;
            drop.Show(this, 0, Height);
            list.Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int u = Math.Max(1, Height / 8), x = Width - u * 4, y = Height / 2 - u / 2;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(ForeColor)) e.Graphics.FillPolygon(b, new[] { new Point(x - u, y), new Point(x + u + 1, y), new Point(x, y + u + 1) });
        }
    }

    // The Look in box: type a folder, or open the list and tick any number of drives and recent folders.
    public class PlaceBox : ComboBox
    {
        public const string Everywhere = "All drives";
        readonly TickList list = new TickList { CheckOnClick = true, BorderStyle = BorderStyle.None, IntegralHeight = false };
        readonly ToolStripDropDown drop = new ToolStripDropDown { Padding = new Padding(1) };
        readonly ToolStripControlHost host;
        DateTime closed;
        bool filling;
        public List<string> Recent = new List<string>();

        public PlaceBox()
        {
            host = new ToolStripControlHost(list) { AutoSize = false, Margin = Padding.Empty, Padding = Padding.Empty };
            drop.Items.Add(host);
            drop.Closed += delegate { closed = DateTime.UtcNow; };
            list.ItemCheck += delegate(object s, ItemCheckEventArgs e)
            {
                if (filling) return;
                string item = (string)list.Items[e.Index]; bool on = e.NewValue == CheckState.Checked;
                // The tick only changes after this event, so update everything a moment later.
                BeginInvoke((Action)delegate { Toggle(item, on); ShowTicks(); });
            };
        }

        public static bool IsDrive(string p) { return p.Length == 3 && p[1] == ':' && p[2] == '\\'; }
        static bool Same(string a, string b) { return a.TrimEnd('\\').Equals(b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }

        // Each place in the box, written the way it is shown in the list.
        public static List<string> Split(string text)
        {
            var l = new List<string>();
            foreach (string f in QueryBuilder.Folders(text)) { string p = IsDrive(f) ? f.ToUpperInvariant() : f.TrimEnd('\\'); if (!l.Exists(x => Same(x, p))) l.Add(p); }
            return l;
        }

        public void Toggle(string item, bool on)
        {
            var now = Split(Text);
            if (item == Everywhere) now.Clear();
            else { now.RemoveAll(x => Same(x, item)); if (on) now.Add(item); }
            Text = now.Count == 0 ? Everywhere : string.Join("; ", now.ToArray());
        }

        public void FillList()
        {
            filling = true;
            list.Items.Clear(); list.Items.Add(Everywhere);
            foreach (var d in System.IO.DriveInfo.GetDrives()) list.Items.Add(d.Name);
            var folders = Split(Text); folders.AddRange(Recent);
            foreach (string f in folders)
            {
                bool there = false; foreach (string x in list.Items) there |= Same(x, f);
                if (!there) list.Items.Add(f);
            }
            filling = false;
            ShowTicks();
        }

        void ShowTicks()
        {
            filling = true;
            var now = Split(Text);
            for (int i = 0; i < list.Items.Count; i++) { string item = (string)list.Items[i]; list.SetItemChecked(i, i == 0 ? now.Count == 0 : now.Exists(x => Same(x, item))); }
            filling = false;
        }

        public void OpenList()
        {
            if (drop.Visible) { drop.Close(); return; }
            if ((DateTime.UtcNow - closed).TotalMilliseconds < 200) return;   // this click just closed the list
            list.Font = Font;
            FillList();
            Theme.Apply(list); drop.BackColor = Theme.Border;
            host.Size = new Size(Width - 4, Math.Min(list.Items.Count, 18) * list.ItemHeight + 4);
            drop.Show(this, 0, Height);
            list.Focus();
        }

        // Open our list instead of the ordinary one: arrow button, F4 or Alt+Down.
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x201 || m.Msg == 0x203) { Focus(); OpenList(); return; }
            base.WndProc(ref m);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F4 && !e.Alt || e.KeyCode == Keys.Down) { OpenList(); e.Handled = true; return; }
            base.OnKeyDown(e);
        }
    }

    // Builds every option once. The form then places them on whichever page the person chose.
    public class OptionSet
    {
        public readonly List<SearchOption> All = new List<SearchOption>();
        public readonly GroupPicker Types;
        public readonly ComboBox Name, Ext;
        public readonly PlaceBox Look = new PlaceBox();
        public event EventHandler Changed;
        public event EventHandler BrowseClicked;

        readonly float dpi;
        readonly ToolTip tips;
        readonly Dictionary<string, Field> fields = new Dictionary<string, Field>();
        SearchOption cur;
        public const int LineH = 30, PageW = 516;

        public int S(int v) { return (int)Math.Round(v * dpi); }
        public string this[string key] { get { return fields[key].Get(); } set { fields[key].Set(value); } }
        bool On(string key) { return fields[key].Get() == "yes"; }

        public OptionSet(float dpi, ToolTip tips)
        {
            this.dpi = dpi; this.tips = tips;
            const string nameT = "Name", placeT = "Place", sizeT = "Size and date", kindT = "Type and contents", listT = "Finding clutter", otherT = "Other";

            Add("name", "Named", nameT, 12, 1, true, "Words in any order. Use \"quotes\" for an exact phrase, * and ? as wildcards, | for either/or.");
            Label("&Named:", 0, 0); Name = Combo("name", 98, 0, 410, true);
            Add("ext", "Extensions", nameT, 12, 1, true, "One or more, for example: mp3 wav flac. Type (none) for files without one.");
            Label("E&xtensions:", 0, 0); Ext = Combo("ext", 98, 0, 410, true);
            Add("look", "Look in", placeT, 12, 2, true, "Click the arrow to tick one or more drives and folders, or type a folder. Separate several with a semicolon ( ; ).");
            Label("&Look in:", 0, 0); EditBox("look", Look, 98, 0, 324); fields["look"].Default = "All drives";
            var browse = new Button { Text = "&Browse...", Location = new Point(S(428), S(2)), Size = new Size(S(80), S(25)), UseVisualStyleBackColor = true };
            browse.Click += delegate { if (BrowseClicked != null) BrowseClicked(this, EventArgs.Empty); };
            cur.Box.Controls.Add(browse);
            Check("nosub", "No s&ubfolders", 98, 1);

            Add("size", "Size", sizeT, 6, 2, true, "The smallest and largest size to show.");
            foreach (string end in new[] { "min", "max" })
            {
                int y = end == "min" ? 0 : 1;
                Label(end == "min" ? "M&inimum size:" : "M&aximum size:", 0, y);
                Text(end, 98, y, 70);
                var u = Combo(end + "unit", 172, y, 62, false, "Bytes", "KB", "MB", "GB");
                fields[end + "unit"].Default = "MB"; fields[end + "unit"].Counts = false; u.Text = "MB";
            }
            Add("date", "Date modified", sizeT, 6, 3, true, "When the file was last changed. \"Newer than\" includes the day you pick; \"Older than\" means before it.");
            DatePair("newer", "N&ewer than:", "older", "&Older than:");
            Label("&Quick date:", 0, 2);
            var when = Combo("when", 98, 2, 150, false, "Any date", "Today", "Last 7 days", "Last 30 days", "Last 12 months", "Custom");
            LinkDates(when);

            Add("type", "File type", kindT, 6, 1, true, "Tick one or more groups of file types. You can make your own groups in Settings.");
            Label("File &type:", 0, 0);
            Types = new GroupPicker { Location = new Point(S(98), S(2)), Size = new Size(S(150), S(25)) };
            Place(Types);
            Types.Picked += Raise;
            Register("type", "", () => Types.Value, v => Types.Value = v);
            Add("kind", "Find files or folders", kindT, 6, 1, true, "Show only files, only folders, or both.");
            Label("Fin&d:", 0, 0); Combo("kind", 98, 0, 150, false, "Files and folders", "Files only", "Folders only");
            Add("exclude", "Leave out", nameT, 6, 1, true, "Leaves out anything with these words in its name. A folder path such as D:\\Old\\ works too.");
            Label("Lea&ve out:", 0, 0); Text("exclude", 98, 0, 150);
            Add("sort", "Sort results", otherT, 6, 1, true, "The order Everything lists the results in.");
            Label("Sort &results:", 0, 0); Combo("sort", 98, 0, 150, false, "Leave as is", "Name", "Newest first", "Oldest first", "Largest first", "Smallest first", "Folder");
            Add("containing", "Containing text", kindT, 12, 1, true, "Looks inside files. Narrow it with a folder or extension first.", true);
            Label("Containin&g text:", 0, 0); Text("containing", 98, 0, 410);
            Tick("whole", "Exact file name", nameT, true, "The Named box must be the complete file name.");
            Tick("case", "Match &case", nameT, true, "Capital and small letters must match.");
            Tick("path", "Use entire &path", nameT, true, "Looks for the Named words in the folder names too.");
            Tick("skipsys", "S&kip system folders", placeT, true, "Leaves out Windows, Program Files, ProgramData, AppData and the Recycle Bin.");

            // ---- everything below starts switched off ----
            Line("any", "Any of these words", nameT, 12, "Any words:", "Finds names with at least one of these words.");
            Line("phrase", "Exact phrase", nameT, 12, "Exact phrase:", "Finds names with exactly this text, spaces included.");
            Line("starts", "Name starts with", nameT, 6, "Starts with:", "The name must begin with this.");
            Line("ends", "Name ends with", nameT, 6, "Ends with:", "The name must end with this. Include the extension, for example: _final.wav");
            Tick("words", "Whole words only", nameT, false, "\"art\" won't match \"party\".");
            Tick("accents", "Match accents", nameT, false, "Treats e and é as different letters.");
            Line("pattern", "Pattern (regex)", nameT, 12, "Pattern (regex):", "For people who know regular expressions, for example: ^IMG_\\d+\\.jpg$");
            Between("length", "Name length", nameT, "Name length:", "How many characters the name has. Useful for finding names that are too long.");
            Between("depth", "Folders deep", placeT, "Folders deep:", "How many folders down the item is. 1 is directly on the drive.");

            Add("created", "Date created", sizeT, 6, 2, false, "When this copy of the file was made.", true);
            DatePair("createdfrom", "Created from:", "createdbefore", "Before:");
            Add("opened", "Date last opened", sizeT, 6, 2, false, "Windows doesn't always keep this date up to date.", true);
            DatePair("openedfrom", "Opened from:", "openedbefore", "Before:");
            Add("recent", "Recently changed", sizeT, 6, 1, false, "New, changed, renamed or moved files that Everything noticed, whatever their file date says. In Everything 1.5 this only works if \"Index recent changes\" is on in its own options.");
            Label("Recent change:", 0, 0); Combo("recent", 98, 0, 150, false, "Any time", "Last hour", "Today", "Last 7 days");

            Add("attributes", "Attributes", kindT, 12, 2, false, "Hidden, read-only and the other markings Windows puts on files.", true);
            string[] marks = { "Hidden", "System", "Read-only", "Archive", "Compressed", "Encrypted" };
            for (int i = 0; i < marks.Length; i++)
            {
                Label(marks[i] + ":", i % 3 * 172, i / 3);
                Combo("attr" + "HSRACE"[i], i % 3 * 172 + 78, i / 3, 84, false, "Any", "Only", "Leave out");
            }
            Add("picture", "Picture size", kindT, 6, 2, false, "The smallest picture width and height, in pixels.", true);
            Label("Wider than:", 0, 0); Text("width", 98, 0, 70); Label("Taller than:", 0, 1); Text("height", 98, 1, 70);
            Add("music", "Music tags", kindT, 12, 3, false, "The details stored inside music files.", true);
            Label("Artist:", 0, 0); Text("artist", 98, 0, 410); Label("Album:", 0, 1); Text("album", 98, 1, 410); Label("Song title:", 0, 2); Text("title", 98, 2, 410);

            Add("dupes", "Duplicates", listT, 6, 1, false, "Files that share a name or size with another file anywhere Everything looks. The same name or size doesn't prove they are identical. Everything 1.5 only compares the files your search finds, not the whole PC.");
            Label("Duplicates:", 0, 0); Combo("dupes", 98, 0, 150, false, "Don't check", "Same name", "Same size");
            Tick("empty", "Empty folders only", listT, false, "Shows folders with nothing in them.");
            Between("items", "Items in folder", listT, "Items in folder:", "Finds folders by how many things are directly inside.");
            Line("holding", "Folder holding a file", placeT, 6, "Folder holding:", "Finds folders that contain a file with this name, for example: *.nki");
            Tick("opened2", "Opened before", otherT, false, "Only things you've opened from Everything before.");
            Line("raw", "Extra search text", otherT, 12, "Extra search:", "Anything else in Everything's own search language, added as you type it.");
        }

        // ---- reading the form ----
        public SearchSpec Spec()
        {
            string only = "", not = "";
            foreach (char a in "HSRACE") { string v = this["attr" + a]; if (v == "Only") only += a; else if (v == "Leave out") not += a; }
            string kind = this["kind"], dupes = this["dupes"], recent = this["recent"];
            return new SearchSpec
            {
                Name = Name.Text, Extensions = Ext.Text, LookIn = Look.Text, NoSubfolders = On("nosub"),
                MinSize = this["min"], MaxSize = this["max"], MinUnit = this["minunit"], MaxUnit = this["maxunit"],
                NewerThan = Date("newer"), OlderThan = Date("older"),
                TypeMacro = QueryBuilder.Groups(Types.Chosen), Kind = kind == "Files only" ? "file:" : kind == "Folders only" ? "folder:" : "",
                Exclude = this["exclude"], Containing = this["containing"], WholeName = On("whole"), MatchCase = On("case"), EntirePath = On("path"), SkipSystem = On("skipsys"),
                AnyWords = this["any"], Phrase = this["phrase"], StartsWith = this["starts"], EndsWith = this["ends"], WholeWords = On("words"), Accents = On("accents"), Pattern = this["pattern"],
                LengthMin = this["lengthmin"], LengthMax = this["lengthmax"], DepthMin = this["depthmin"], DepthMax = this["depthmax"], ItemsMin = this["itemsmin"], ItemsMax = this["itemsmax"],
                CreatedFrom = Date("createdfrom"), CreatedBefore = Date("createdbefore"), OpenedFrom = Date("openedfrom"), OpenedBeforeDate = Date("openedbefore"),
                Recent = recent == "Last hour" ? "rc:last60minutes" : recent == "Today" ? "rc:today" : recent == "Last 7 days" ? "rc:last7days" : "",
                AttributesOnly = only, AttributesNot = not, WidthMin = this["width"], HeightMin = this["height"],
                Artist = this["artist"], Album = this["album"], SongTitle = this["title"],
                Duplicates = dupes == "Same name" ? "dupe:" : dupes == "Same size" ? "sizedupe:" : "",
                EmptyFolders = On("empty"), OpenedBefore = On("opened2"), FolderHolding = this["holding"], Raw = this["raw"]
            };
        }

        readonly Dictionary<string, DateTimePicker> pickers = new Dictionary<string, DateTimePicker>();
        DateTime? Date(string key) { var d = pickers[key]; return d.Checked ? d.Value.Date : (DateTime?)null; }

        // Only what differs from an empty form.
        public Dictionary<string, string> Values()
        {
            var v = new Dictionary<string, string>();
            foreach (var o in All) foreach (var f in o.Fields) if (f.Get() != f.Default) v[f.Key] = f.Get();
            return v;
        }

        public void Apply(Dictionary<string, string> values)
        {
            foreach (var o in All) foreach (var f in o.Fields) { string v; f.Set(values.TryGetValue(f.Key, out v) ? v : f.Default); }
        }

        // ---- building blocks ----
        void Add(string id, string title, string topic, int span, int lines, bool original, string help, bool slow = false)
        {
            cur = new SearchOption { Id = id, Title = title, Topic = topic, Span = span, Original = original, Help = help, Slow = slow };
            cur.Box = new Panel { Size = new Size(S(PageW * span / 12), S(lines == 1 && span == 4 ? 26 : LineH * lines)), BackColor = Theme.Page };
            All.Add(cur);
        }
        void Raise(object s, EventArgs e) { if (Changed != null) Changed(s, e); }
        void Register(string key, string def, Func<string> get, Action<string> set)
        {
            var f = new Field { Key = key, Default = def, Get = get, Set = set };
            cur.Fields.Add(f); fields.Add(key, f);
        }
        void Label(string text, int x, int line) { cur.Box.Controls.Add(new Label { Text = text, Location = new Point(S(x), S(line * LineH + 6)), AutoSize = true }); }
        void Place(Control c)
        {
            tips.SetToolTip(c, cur.Help + (cur.Slow ? " This can be slow." : ""));
            if (string.IsNullOrEmpty(c.AccessibleName) && !(c is CheckBox)) c.AccessibleName = cur.Title;
            cur.Box.Controls.Add(c);
        }
        ComboBox Combo(string key, int x, int line, int w, bool edit, params string[] items)
        {
            var c = new ComboBox { MaxDropDownItems = 20 };
            if (edit) { EditBox(key, c, x, line, w); return c; }
            c.Location = new Point(S(x), S(line * LineH + 3)); c.Width = S(w); c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.Items.AddRange(items); c.SelectedIndex = 0; c.SelectedIndexChanged += Raise;
            Place(c);
            Register(key, items[0], () => c.Text, v => c.SelectedIndex = Math.Max(0, c.Items.IndexOf(v)));
            return c;
        }
        void EditBox(string key, ComboBox c, int x, int line, int w)
        {
            c.Location = new Point(S(x), S(line * LineH + 3)); c.Width = S(w); c.DropDownStyle = ComboBoxStyle.DropDown;
            c.TextChanged += Raise; Place(c);
            Register(key, "", () => c.Text, v => { if (v == "") c.SelectedIndex = -1; c.Text = v; });
        }
        TextBox Text(string key, int x, int line, int w)
        {
            var c = new TextBox { Location = new Point(S(x), S(line * LineH + 3)), Width = S(w) };
            c.TextChanged += Raise; Place(c);
            Register(key, "", () => c.Text, v => c.Text = v);
            return c;
        }
        void Check(string key, string text, int x, int line)
        {
            var c = new CheckBox { Text = text, Location = new Point(S(x), S(line * LineH + 3)), AutoSize = true };
            c.CheckedChanged += Raise; Place(c);
            Register(key, "", () => c.Checked ? "yes" : "", v => c.Checked = v == "yes");
        }
        void Tick(string id, string text, string topic, bool original, string help) { Add(id, text.Replace("&", ""), topic, 4, 1, original, help); Check(id, text, 0, 0); }
        void Line(string id, string title, string topic, int span, string label, string help) { Add(id, title, topic, span, 1, false, help); Label(label, 0, 0); Text(id, 98, 0, span == 12 ? 410 : 150); }
        void Between(string id, string title, string topic, string label, string help)
        {
            Add(id, title, topic, 6, 1, false, help);
            Label(label, 0, 0); Text(id + "min", 98, 0, 60); Label("to", 166, 0); Text(id + "max", 188, 0, 60);
        }
        void DatePair(string a, string aLabel, string b, string bLabel)
        {
            for (int i = 0; i < 2; i++)
            {
                string key = i == 0 ? a : b;
                Label(i == 0 ? aLabel : bLabel, 0, i);
                var d = new ThemedDate { Location = new Point(S(98), S(i * LineH + 3)), Width = S(150), Format = DateTimePickerFormat.Short, ShowCheckBox = true, Checked = false };
                d.ValueChanged += Raise; Place(d);
                pickers[key] = d;
                Register(key, "", () => d.Checked ? d.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "", v =>
                {
                    DateTime t;
                    bool ok = DateTime.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
                    d.Value = ok ? t : DateTime.Today; d.Checked = ok;
                });
            }
        }

        // "Last 7 days" fills in the two dates; changing a date by hand switches it to Custom.
        // A saved search remembers "Last 7 days" itself, not the date it stood for that day.
        void LinkDates(ComboBox when)
        {
            bool linking = false;
            var newer = pickers["newer"]; var older = pickers["older"];
            when.SelectedIndexChanged += delegate
            {
                int i = when.SelectedIndex;
                if (linking || i == 5) return;
                linking = true;
                DateTime d = DateTime.Today;
                newer.Value = i == 2 ? d.AddDays(-7) : i == 3 ? d.AddDays(-30) : i == 4 ? d.AddMonths(-12) : d;
                newer.Checked = i > 0; older.Value = d; older.Checked = false;
                linking = false;
                Raise(when, EventArgs.Empty);
            };
            EventHandler byHand = delegate { if (linking) return; linking = true; when.SelectedIndex = newer.Checked || older.Checked ? 5 : 0; linking = false; };
            newer.ValueChanged += byHand; older.ValueChanged += byHand;

            var fn = fields["newer"]; var fo = fields["older"]; var fw = fields["when"];
            var plainNewer = fn.Get; var setNewer = fn.Set; var setOlder = fo.Set;
            fn.Get = () => when.SelectedIndex == 5 ? plainNewer() : "";
            fw.Get = () => when.SelectedIndex == 5 ? "Any date" : when.Text;
            fn.Set = v => { linking = true; setNewer(v); linking = false; };
            fo.Set = v => { linking = true; setOlder(v); linking = false; };
            fw.Set = v =>
            {
                int i = Math.Max(0, when.Items.IndexOf(v));
                linking = true; when.SelectedIndex = i > 0 ? 0 : newer.Checked || older.Checked ? 5 : 0; linking = false;
                if (i > 0) when.SelectedIndex = i;
            };
        }
    }
}
