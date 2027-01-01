using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("Found Footage: Everything Frontend")]
[assembly: AssemblyProduct("Found Footage")]
[assembly: AssemblyCopyright("Copyright (c) 2027 BacklotWorkshop. MIT License.")]
[assembly: AssemblyVersion("0.7.0.0")]
[assembly: AssemblyInformationalVersion(FoundFootage.MainForm.VersionText)]

namespace FoundFootage
{
    public class MainForm : Form
    {
        public const string VersionText = "0.7.0 beta";   // the last number is for bug fixes
        public const string EverythingPage = "https://www.voidtools.com/downloads/";
        public const string HomePage = "https://github.com/BacklotWorkshop/found-footage-everything-frontend";
        readonly float dpi;
        readonly ToolTip tips = new ToolTip { AutoPopDelay = 15000 };
        public readonly OptionSet Options;
        public readonly ThemedTabs Tabs = new ThemedTabs();
        readonly List<List<SearchOption>> shown = new List<List<SearchOption>>();   // options on each visible tab
        readonly List<string> titles = new List<string>();
        readonly List<int> pageNumbers = new List<int>();   // which page each visible tab is
        readonly Button find, clear, saved, export, commander, settingsButton;
        readonly ContextMenuStrip savedMenu = new ContextMenuStrip();
        readonly Label status, note, sent;
        readonly TextBox preview;
        readonly Timer delay = new Timer { Interval = 300 }, retry = new Timer();
        readonly EverythingClient client = new EverythingClient();
        Settings set;
        int askId, tries; string asked; bool busy;

        static readonly string[] Sorts = { "", "-sort \"Name\" -sort-ascending", "-sort \"Date Modified\" -sort-descending",
            "-sort \"Date Modified\" -sort-ascending", "-sort \"Size\" -sort-descending", "-sort \"Size\" -sort-ascending", "-sort \"Path\" -sort-ascending" };
        static readonly int[] SortCodes = { 1, 1, 14, 13, 6, 5, 3 };   // the same orders, in the numbers Everything uses for exports
        static readonly string[] SortNames = { "Leave as is", "Name", "Newest first", "Oldest first", "Largest first", "Smallest first", "Folder" };

        int S(int v) { return (int)Math.Round(v * dpi); }

        public MainForm()
        {
            using (var g = CreateGraphics()) dpi = g.DpiX / 96f;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Segoe UI", 9f);
            Text = "Found Footage: Everything Frontend";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            Icon = SystemIcons.Application;
            try { Icon = Icon.ExtractAssociatedIcon(typeof(MainForm).Assembly.Location); } catch { }

            Options = new OptionSet(dpi, tips);
            Tabs.Location = new Point(S(10), S(10)); Tabs.Width = S(548);
            Controls.Add(Tabs);

            find = Side("&Find Now", delegate { FindNow(); });
            find.FlatStyle = FlatStyle.Flat; find.BackColor = Color.FromArgb(0, 103, 192); find.ForeColor = Color.White; find.Font = new Font("Segoe UI", 9f, FontStyle.Bold); find.FlatAppearance.BorderSize = 0; find.FlatAppearance.BorderColor = find.BackColor; find.Tag = Theme.Main;
            clear = Side("New &Search", delegate { ClearAll(); });
            saved = Side("Sa&ved  \u25BE", delegate { ShowSavedMenu(); });
            export = Side("Ex&port to CSV...", delegate { Export(); });
            commander = Side("Total Co&mmander", delegate { SendToCommander(); });
            string tc = Commander.Find();
            settingsButton = Side("Settin&gs...", delegate { OpenSettings(0); });
            int y = 32;
            commander.Visible = tc != null;
            foreach (var b in tc != null ? new[] { find, clear, saved, export, commander, settingsButton } : new[] { find, clear, saved, export, settingsButton }) { int h = b == find ? 34 : 30; b.Location = new Point(S(568), S(y)); b.Size = new Size(S(124), S(h)); y += h + (b == clear || b == commander || b == export && tc == null ? 18 : 6); }
            tips.SetToolTip(saved, "Your favorite searches. Pick one to run it.");
            tips.SetToolTip(export, "Saves the list of matching files, with folder, size and date, to a file Excel can open.");
            tips.SetToolTip(commander, "Shows the matching files in a new Total Commander tab; highlight one there and press Ctrl+B to go to its folder.");
            AcceptButton = find;

            status = new Label { Size = new Size(S(682), S(22)), Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), UseMnemonic = false, AutoEllipsis = true };
            note = new Label { Size = new Size(S(682), S(20)), UseMnemonic = false, AutoEllipsis = true };
            sent = new Label { Text = "Search sent to Everything:", AutoSize = true, Tag = Theme.Quiet };
            preview = new TextBox { Width = S(682), ReadOnly = true, TabStop = false };
            Controls.AddRange(new Control[] { status, note, sent, preview });

            set = LoadSettings();
            Engine.Wanted = set.Instance;
            Recolor();
            foreach (string n in set.Names) Options.Name.Items.Add(n);
            foreach (string n in set.Extensions) Options.Ext.Items.Add(n);
            Options.Look.Recent = set.Places;
            Options.Types.SetGroups(set.Groups);
            Arrange();
            PutBack();
            ClearAll();
            // Follow Windows if someone switches it while this is open.
            Microsoft.Win32.UserPreferenceChangedEventHandler follow = delegate { if (set.Colors == "system" && IsHandleCreated) BeginInvoke((Action)delegate { bool was = Theme.Dark; Theme.Choose(set.Colors); if (Theme.Dark != was) { Recolor(); foreach (Form f in Application.OpenForms) if (f is SettingsForm) ((SettingsForm)f).Recolor(); } }); };
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += follow;
            FormClosed += delegate { Microsoft.Win32.SystemEvents.UserPreferenceChanged -= follow; };
            if (set.StartWithLast) Fill(set.Last);

            Options.Changed += Changed;
            Options.BrowseClicked += Browse;
            Options.Types.EditGroups += delegate { OpenSettings(1); };
            delay.Tick += delegate { delay.Stop(); Count(); };
            retry.Tick += delegate { retry.Stop(); AskAgain(); };
            client.Reply += GotCount;
            client.Rows += GotRows;
            FormClosing += delegate(object s, FormClosingEventArgs e) { StopExport(null); KeepLast(); KeepPlace(); };
            FormClosed += delegate { delay.Stop(); retry.Stop(); client.Dispose(); };
            Shown += delegate { FocusFirst(); };
        }

        Button Side(string text, EventHandler click) { var b = new Button { Text = text, UseVisualStyleBackColor = true }; b.Click += click; Controls.Add(b); return b; }

        void Recolor()
        {
            Theme.Choose(set.Colors);
            Tabs.Restyle();
            Theme.Apply(this);
            foreach (var o in Options.All) if (o.Box.Parent == null) Theme.Apply(o.Box);   // the ones that aren't on a page right now
            Theme.Menu(savedMenu); Theme.Tips(tips);
            note.ForeColor = Theme.Warn;
            status.ForeColor = problemShown ? Theme.Bad : Theme.Good;
        }
        bool problemShown;

        // ---- settings file ----
        Settings LoadSettings()
        {
            try { return Settings.Load(); }
            catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; Problem("I couldn't read the settings file, so I'm using the original setup for now.", ex); return new Settings(); }
        }
        bool Store(Action<Settings> change)
        {
            try { set = Settings.Update(change); return true; }
            catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; Problem("I couldn't save your settings.", ex); return false; }
        }
        void Problem(string what, Exception ex) { MessageBox.Show(this, what + "\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }

        // ---- placing the options on their pages ----
        void Arrange()
        {
            busy = true;
            Tabs.SuspendLayout();
            foreach (var o in Options.All) if (o.Box.Parent != null) o.Box.Parent.Controls.Remove(o.Box);
            while (Tabs.TabPages.Count > 0) { var old = Tabs.TabPages[0]; Tabs.TabPages.RemoveAt(0); old.Dispose(); }
            shown.Clear(); titles.Clear(); pageNumbers.Clear();
            var pages = SettingsForm.Arrange(set.Layout, Options, set.PageNames.Length);
            int tallest = 0;
            for (int p = 1; p < pages.Length; p++)
            {
                if (pages[p].Count == 0) continue;
                var tab = new TallPage(set.PageNames[p - 1]) { BackColor = Theme.Page, AutoScroll = true };
                var here = new List<SearchOption>();
                int x = 0, y = 8, row = 0, order = 0;
                foreach (string id in pages[p])
                {
                    var o = Options.All.Find(q => q.Id == id);
                    if (!o.Available) continue;   // this version of Everything doesn't have it
                    if (x + o.Span > 12) { y += row; x = row = 0; }
                    o.Box.Location = new Point(S(10 + OptionSet.PageW * x / 12), S(y));
                    o.Box.Width = S(10 + OptionSet.PageW * (x + o.Span) / 12) - o.Box.Left;   // ends where the next one starts, so rounding never makes them overlap
                    o.Box.TabIndex = order++;
                    tab.Controls.Add(o.Box);
                    // Leave room for the scroll bar a long page gets, or Windows adds a sideways one too.
                    if (o.Box.Right > S(520)) o.Box.Width = S(520) - o.Box.Left;
                    x += o.Span; row = Math.Max(row, (int)Math.Round(o.Box.Height / dpi));
                    here.Add(o);
                }
                tallest = Math.Max(tallest, y + row);
                if (here.Count == 0) { tab.Dispose(); continue; }
                Tabs.TabPages.Add(tab); shown.Add(here); titles.Add(tab.Text); pageNumbers.Add(p);
            }
            // Fit the tallest page, but never taller than the screen; a page that's too long scrolls.
            int room = (int)(Screen.FromControl(this).WorkingArea.Height / dpi) - (set.ShowSent ? 190 : 138);
            int h = Math.Min(Math.Max(tallest + 36, (int)Math.Ceiling(settingsButton.Bottom / dpi) - 8), room);   // at least as tall as the buttons
            Tabs.Height = S(h);
            int below = 10 + h + 8;
            status.Location = new Point(S(10), S(below)); note.Location = new Point(S(10), S(below + 22));
            sent.Location = new Point(S(10), S(below + 44)); preview.Location = new Point(S(10), S(below + 64));
            sent.Visible = preview.Visible = set.ShowSent;
            ClientSize = new Size(S(702), S(below + (set.ShowSent ? 100 : 48)));
            Tabs.ResumeLayout(true);
            Marks();
            busy = false;
        }

        // A dot on each tab that has something filled in, and a warning about options that aren't on any page.
        void Marks()
        {
            for (int i = 0; i < shown.Count; i++)
            {
                string t = titles[i] + (shown[i].Exists(o => o.IsSet) ? "  \u25CF" : "");
                if (Tabs.TabPages[i].Text != t) Tabs.TabPages[i].Text = t;
            }
            var hidden = new List<string>();
            foreach (var o in Options.All) if (o.IsSet && !shown.Exists(l => l.Contains(o))) hidden.Add(o.Title);
            note.Text = Options.Types.Missing != "" ? "This search used a file group that no longer exists: " + Options.Types.Missing
                : hidden.Count > 0 ? "Also using options that aren't on your pages: " + string.Join(", ", hidden.ToArray()) : "";
        }

        void FocusFirst()
        {
            if (shown.Count == 0) return;
            foreach (Control c in shown[0][0].Box.Controls) if (c.TabStop && !(c is Label)) { c.Focus(); break; }
            foreach (var c in new[] { Options.Name, Options.Ext, Options.Look }) if (!c.Focused) c.SelectionLength = 0;
        }

        // ---- filling and clearing ----
        void ClearAll() { Fill(new Dictionary<string, string>()); if (Tabs.TabPages.Count > 0) Tabs.SelectedIndex = 0; FocusFirst(); }
        void Fill(Dictionary<string, string> values)
        {
            busy = true;
            Options.Apply(values);
            foreach (var c in new[] { Options.Name, Options.Ext, Options.Look }) c.SelectionLength = 0;
            busy = false;
            Changed(null, null);
        }

        void OpenSettings(int tab)
        {
            using (var f = new SettingsForm(LoadSettings(), Options, dpi))
            {
                f.Tabs.SelectedIndex = tab;
                f.ClearRecent += ClearRecent;
                f.Applied += changed => UseSettings(changed, f.PageShown);
                // Beside this window where there's room, so the effect of Apply can be seen.
                var screen = Screen.FromControl(this).WorkingArea;
                bool right = screen.Right - Right >= Left - screen.Left;
                f.StartPosition = FormStartPosition.Manual;
                f.Fit(screen.Size);
                f.Location = new Point(Math.Max(screen.Left, right ? Math.Min(Right, screen.Right - f.Width) : Left - f.Width), Math.Max(screen.Top, Math.Min(Top, screen.Bottom - f.Height)));
                f.ShowDialog(this);
            }
        }

        // Saves settings from the Settings window and redraws this one, keeping whatever is filled in.
        public bool UseSettings(Settings copy, int showPage)
        {
            var renamed = new Dictionary<string, string>();
            foreach (var g in copy.Groups) if (g.OldName != null) renamed[g.OldName] = g.Name;
            // Copies, because the Settings window may stay open and keep changing its own.
            if (!Store(s =>
            {
                s.PageNames = (string[])copy.PageNames.Clone(); s.Layout = copy.Layout; s.Groups = copy.Groups.ConvertAll(g => g.Copy());
                s.Saved = copy.Saved.ConvertAll(x => x.Copy()); s.StartWithLast = copy.StartWithLast; s.Colors = copy.Colors; s.KeepRecent = copy.KeepRecent; s.ShowSent = copy.ShowSent; s.Last = new Dictionary<string, string>(copy.Last);
            })) return false;
            int current = Tabs.SelectedIndex >= 0 ? pageNumbers[Tabs.SelectedIndex] : 1;
            var values = Options.Values();
            string types;
            if (values.TryGetValue("type", out types))
            {
                var names = types.Split(';');
                for (int i = 0; i < names.Length; i++) if (renamed.ContainsKey(names[i])) names[i] = renamed[names[i]];
                values["type"] = string.Join(";", names);
            }
            busy = true; Options.Types.SetGroups(set.Groups); busy = false;
            int tall = Height;
            Arrange();
            if (Height > tall && WindowState == FormWindowState.Normal) Location = Inside(Screen.FromControl(this).WorkingArea, Left, Top);   // it grew, so keep the bottom on the screen
            Recolor();
            // An option that was just switched off shouldn't keep affecting the search.
            foreach (var o in Options.All) if (!shown.Exists(l => l.Contains(o))) foreach (var field in o.Fields) values.Remove(field.Key);
            Fill(values);
            int at = pageNumbers.IndexOf(showPage > 0 ? showPage : current);
            if (at >= 0) Tabs.SelectedIndex = at;
            return true;
        }

        // ---- saved searches ----
        void ShowSavedMenu()
        {
            set = LoadSettings();
            savedMenu.Items.Clear();
            foreach (var s in set.Saved)
            {
                var pick = s;
                savedMenu.Items.Add(new ToolStripMenuItem(s.Name.Replace("&", "&&"), null, delegate { RunSaved(pick); }));
            }
            if (set.Saved.Count == 0) savedMenu.Items.Add(new ToolStripMenuItem("No saved searches yet") { Enabled = false });
            savedMenu.Items.Add(new ToolStripSeparator());
            savedMenu.Items.Add(new ToolStripMenuItem("Save this search...", null, delegate { SaveSearch(); }) { Enabled = Options.Values().Count > 0 });
            savedMenu.Items.Add(new ToolStripMenuItem("Rename, delete or reorder...", null, delegate { OpenSettings(2); }) { Enabled = set.Saved.Count > 0 });
            savedMenu.Show(saved, new Point(0, saved.Height));
        }

        public void RunSaved(SavedSearch s)
        {
            Fill(s.Values);
            if (Options.Types.Missing == "") FindNow();   // otherwise it would search for far more than intended
        }

        void SaveSearch()
        {
            string name = AskName.Show(this, dpi, "Save this search", "");
            if (name == null) return;
            var old = set.Saved.Find(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (old != null && MessageBox.Show(this, "Replace the saved search \"" + old.Name + "\"?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            KeepSearch(name);
        }

        public void KeepSearch(string name)
        {
            var item = new SavedSearch { Name = name, Values = Options.Values() };
            Store(s =>
            {
                int i = s.Saved.FindIndex(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (i >= 0) s.Saved[i] = item; else s.Saved.Add(item);
            });
        }

        void KeepLast()
        {
            if (!set.StartWithLast) return;
            var v = Options.Values();
            Store(s => s.Last = v);
        }

        // ---- where the window goes ----
        void KeepPlace()
        {
            var at = WindowState == FormWindowState.Normal ? Location : RestoreBounds.Location;
            if (set.Left == at.X && set.Top == at.Y) return;
            try { set = Settings.Update(s => { s.Left = at.X; s.Top = at.Y; }); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }   // not worth a message while closing
        }
        void PutBack()
        {
            StartPosition = FormStartPosition.Manual;
            if (set.Left.HasValue && set.Top.HasValue)
            {
                // Only if its title bar would be on a screen that's still there.
                var title = new Rectangle(set.Left.Value + S(60), set.Top.Value, Width - S(120), S(30));
                foreach (var screen in Screen.AllScreens)
                    if (screen.WorkingArea.IntersectsWith(title)) { Location = Inside(screen.WorkingArea, set.Left.Value, set.Top.Value); return; }
            }
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = Inside(area, area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
        }
        Point Inside(Rectangle area, int x, int y) { return new Point(Math.Max(area.Left, Math.Min(x, area.Right - Width)), Math.Max(area.Top, Math.Min(y, area.Bottom - Height))); }

        // ---- recent names, extensions and folders ----
        public bool ClearRecent()
        {
            if (!Store(s => { s.Names.Clear(); s.Extensions.Clear(); s.Places.Clear(); })) return false;
            ShowRecent();
            return true;
        }
        void ShowRecent()
        {
            busy = true;
            Refill(Options.Name, set.Names, Options.Name.Text); Refill(Options.Ext, set.Extensions, Options.Ext.Text);
            Options.Look.Recent = set.Places;
            busy = false;
        }

        void Browse(object s, EventArgs e)
        {
            using (var d = new FolderBrowserDialog { Description = "Choose the folder to look in", ShowNewFolderButton = false })
            {
                var f = QueryBuilder.Folders(Options.Look.Text);
                if (f.Count > 0 && Directory.Exists(f[0])) d.SelectedPath = f[0];
                if (d.ShowDialog(this) == DialogResult.OK) Options.Look.Text = d.SelectedPath;   // replaces what was there
            }
        }

        // ---- what this version of Everything can do ----
        // True, with an explanation, if the search can't be trusted on the version that's running.
        bool Blocked()
        {
            string p = Engine.Problem;
            if (p == null)
            {
                var missing = Options.All.FindAll(o => o.IsSet && !o.Available);
                if (missing.Count > 0) p = "This search needs a newer Everything for: " + string.Join(", ", missing.ConvertAll(o => o.Title).ToArray());
            }
            if (p != null) Say(p, true);
            return p != null;
        }

        // Everything may have been started, updated or swapped while this window was open.
        Version seen;
        void NoticeVersion()
        {
            var v = Engine.Version;
            if (v == null || v.Equals(seen)) return;
            bool changed = seen != null; seen = v;
            if (changed && Options.All.Exists(o => o.Needs != null)) Arrange();
        }

        // ---- live match count ----
        void Changed(object s, EventArgs e)
        {
            if (busy) return;
            if (s == Options.Types) Options.Types.Missing = "";
            Marks(); askId += 4; retry.Stop(); delay.Stop(); delay.Start();   // askId + 2 is for the folder check
        }
        void Say(string t, bool problem) { status.Text = t; problemShown = problem; status.ForeColor = problem ? Theme.Bad : Theme.Good; }

        void Count()
        {
            if (exporting) return;
            string q; SearchSpec spec;
            NoticeVersion();
            if (Blocked()) { preview.Text = ""; return; }
            try { spec = Options.Spec(); q = QueryBuilder.Build(spec); }
            catch (FormatException ex) { preview.Text = ""; Say(ex.Message, true); return; }
            preview.Text = q;
            if (q == "") { Say("Fill in any boxes you like, then press Enter or Find Now.", false); return; }
            if (spec.Slow) { Say("Press Find Now. This one reads the files themselves, so it can take a while.", false); return; }
            asked = q; tries = 0;
            AskCount();
        }

        // Asks for the count, and sets a timer in case the question or the answer gets lost.
        void AskCount()
        {
            if (!client.Ask(asked, askId, 0)) Say(EverythingClient.Running ? "Everything is busy. Find Now will still work." : Engine.Program() == null ? "Everything isn't installed. Press Find Now to get it." : "Everything isn't running. Find Now will start it.", true);
            else if (tries > 0 || status.Text == "" || !char.IsDigit(status.Text[0])) Say("Counting...", false);
            retry.Interval = 4000 << Math.Min(tries, 2);   // 4, 8, then 16 seconds, as some searches really are slow
            retry.Start();
        }
        void AskAgain()
        {
            if (exporting) return;
            if (tries < 3) { tries++; AskCount(); }
            else if (EverythingClient.Running) Say("Everything hasn't sent a count. Find Now will still work.", true);   // a late answer still replaces this
        }

        void GotCount(int id, int total, string[] items)
        {
            if (exporting) return;
            if (id == askId + 2) { if (total == 0) Say("Nothing found. Everything has nothing indexed for that Look in location.", true); return; }
            if (id != askId) return;
            retry.Stop();
            Say(total == 0 ? (Options["recent"] != "Any time" && Engine.Has(new Version(1, 5)) ? "No matches. Is \"Index recent changes\" on in Everything's options?" : "No matches") : total == 1 ? "1 match" : total.ToString("N0") + " matches", total == 0);
            if (total == 0 && QueryBuilder.Folders(Options.Look.Text).Count > 0)
            {
                // Ask separately (not from inside Everything's own reply) whether the folder is known at all.
                BeginInvoke((Action)delegate
                {
                    if (id != askId) return;
                    client.Ask(QueryBuilder.Build(new SearchSpec { LookIn = Options.Look.Text }), id + 2, 0);
                });
            }
        }

        // ---- hand over to Everything ----
        public static string Arguments(string query, string sortArgs)
        {
            // The switches turn off any leftover toggles in Everything's window, so its list agrees with our count.
            string name = Engine.Instance;
            return (name == "" ? "" : "-instance \"" + name + "\" ") + "-nocase -nomatchpath -nowholeword -noregex -filter \"Everything\" " + sortArgs + " -s \"" + query.Replace("\"", "\"\"\"") + "\"";
        }

        int SortIndex { get { return Math.Max(0, Array.IndexOf(SortNames, Options["sort"])); } }

        void FindNow()
        {
            string q;
            if (Blocked()) return;
            try { q = QueryBuilder.Build(Options.Spec()); }
            catch (FormatException ex) { Say(ex.Message, true); return; }
            string exe = Engine.Program();
            if (exe == null)
            {
                if (MessageBox.Show(this, "I couldn't find Everything on this computer. It's a free program from voidtools, and this window needs it.\n\nOpen its download page?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) OpenPage(EverythingPage);
                return;
            }
            try { Process.Start(new ProcessStartInfo(exe, Arguments(q, Sorts[SortIndex])) { UseShellExecute = false }); }
            catch (Exception ex) { MessageBox.Show(this, "Everything didn't open: " + ex.Message, Text); return; }
            RememberEntries();
            if (problemShown) { delay.Stop(); delay.Start(); }   // it may have just been started, so count again
        }

        // Opens a web page in the usual browser.
        public static Action<string> OpenPage = page =>
        {
            try { Process.Start(page); } catch (Exception ex) { MessageBox.Show("Your browser didn't open: " + ex.Message + "\n\nThe page is " + page, "Found Footage"); }
        };

        void RememberEntries()
        {
            if (!set.KeepRecent) return;
            string n = Options.Name.Text, x = Options.Ext.Text, l = Options.Look.Text;
            Store(s =>
            {
                Remember(s.Names, n); Remember(s.Extensions, x);
                foreach (string p in PlaceBox.Split(l)) if (!PlaceBox.IsDrive(p)) Remember(s.Places, p);
            });
            ShowRecent();
        }

        static void Remember(List<string> list, string t)
        {
            if (t.Trim() == "") return;
            list.RemoveAll(o => o.Equals(t, StringComparison.OrdinalIgnoreCase));
            list.Insert(0, t);
            if (list.Count > 20) list.RemoveRange(20, list.Count - 20);
        }
        static void Refill(ComboBox c, List<string> items, string text) { c.Items.Clear(); c.Items.AddRange(items.ToArray()); c.Text = text; }

        // ---- export to CSV (the Total Commander list is gathered the same way) ----
        const int PageSize = 50000;
        bool exporting; int exportId = 1, exportSort; long exported; string exportQuery, exportFile; StreamWriter writer; bool toCommander;

        void Export()
        {
            if (exporting) { StopExport(toCommander ? "Cancelled. Nothing was sent to Total Commander." : "Export cancelled. Nothing was saved."); return; }
            string q;
            if (Blocked()) return;
            try { q = QueryBuilder.Build(Options.Spec()); }
            catch (FormatException ex) { Say(ex.Message, true); return; }
            if (q == "") { Say("Fill in at least one box first, so the export isn't every file you have.", true); return; }
            using (var d = new SaveFileDialog { Title = "Export results", Filter = "CSV file, opens in Excel (*.csv)|*.csv", FileName = "Search results " + DateTime.Now.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture) + ".csv" })
                if (d.ShowDialog(this) == DialogResult.OK) StartExport(q, d.FileName);
        }

        // ---- show the results in Total Commander ----
        const int ManyFiles = 20000;

        void SendToCommander()
        {
            string q;
            if (Blocked()) return;
            try { q = QueryBuilder.Build(Options.Spec()); }
            catch (FormatException ex) { Say(ex.Message, true); return; }
            if (q == "") { Say("Fill in at least one box first, so it isn't every file you have.", true); return; }
            string exe = Commander.Find();
            if (exe == null) { Say("I can't find Total Commander any more.", true); return; }
            if (!Commander.NewEnough(exe)) { MessageBox.Show(this, "This needs Total Commander 10.52 or newer.", Text); return; }
            string file;
            try { file = Commander.NewListFile(); }
            catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; Problem("I couldn't create the list for Total Commander.", ex); return; }
            StartExport(q, file, true);
        }

        public void StartExport(string query, string file, bool commanderList = false)
        {
            toCommander = commanderList;
            try { writer = new StreamWriter(file + ".partial", false, new UTF8Encoding(true)); }
            catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; Problem("I couldn't create that file.", ex); return; }
            exportQuery = query; exportFile = file; exportSort = SortCodes[SortIndex]; exported = 0; exporting = true; retry.Stop();
            exportId += 2;
            if (!toCommander) writer.WriteLine(string.Join(Comma, new[] { "Name", "Folder", "Full path", "Type", "Size in bytes", "Date modified" }));
            Tabs.Enabled = find.Enabled = clear.Enabled = saved.Enabled = commander.Enabled = settingsButton.Enabled = false;
            export.Text = toCommander ? "Cancel" : "Cancel export";
            Say(Doing, false);
            NextPage();
        }

        string Doing { get { return toCommander ? "Getting the list..." : "Exporting..."; } }
        void NextPage() { if (!client.AskRows(exportQuery, exportId, (int)exported, PageSize, exportSort)) StopExport("The export stopped because Everything isn't running or is busy."); }

        void GotRows(int id, int total, List<ResultRow> rows)
        {
            if (!exporting || id != exportId) return;
            if (rows == null) { BeginInvoke((Action)delegate { StopExport("The export stopped because Everything's answer didn't make sense. Please try again."); }); return; }
            // Let Everything finish its reply before writing the file or asking for more.
            BeginInvoke((Action)delegate
            {
                if (!exporting || id != exportId) return;
                try
                {
                    if (toCommander && exported == 0 && total > ManyFiles && MessageBox.Show(this, "That's " + total.ToString("N0") + " results. Total Commander looks up every one, so this could take a long time.\n\nSend them anyway?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    { StopExport("Nothing was sent to Total Commander. Narrow the search and try again."); return; }
                    foreach (var r in rows)
                        if (toCommander) writer.WriteLine((r.Folder == "" ? r.Name : r.Folder.TrimEnd('\\') + "\\" + r.Name) + (r.IsFolder ? "\\" : ""));   // it expects folders to end in a backslash
                        else writer.WriteLine(Csv(r.Name) + Comma + Csv(r.Folder) + Comma + Csv(r.Folder == "" ? r.Name : r.Folder.TrimEnd('\\') + "\\" + r.Name) + Comma + (r.IsFolder ? "Folder" : "File") + Comma
                            + (r.Size < 0 || r.IsFolder ? "" : r.Size.ToString(CultureInfo.InvariantCulture)) + Comma + (r.Modified.HasValue ? r.Modified.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : ""));
                    exported += rows.Count;
                    if (rows.Count > 0 && exported < total) { Say(Doing + " " + exported.ToString("N0") + " of " + total.ToString("N0"), false); NextPage(); return; }
                    writer.Dispose(); writer = null;
                    if (File.Exists(exportFile)) File.Delete(exportFile);
                    File.Move(exportFile + ".partial", exportFile);
                    if (toCommander)
                    {
                        if (exported == 0) { EndExport("No matches, so there was nothing to send.", true); return; }
                        string wrong = Commander.Show(Commander.Find(), exportFile);
                        if (wrong != null) { EndExport(wrong, true); return; }
                        EndExport((exported == 1 ? "1 result" : exported.ToString("N0") + " results") + " sent to Total Commander.", false);
                        return;
                    }
                    EndExport((exported == 1 ? "1 result" : exported.ToString("N0") + " results") + " saved to " + Path.GetFileName(exportFile) + (exported > 1048575 ? ". Excel only shows the first 1,048,576 rows." : ""), false);
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                    StopExport("The export stopped: " + ex.Message);
                }
            });
        }

        // Excel expects the separator chosen in Windows, which is a semicolon in much of Europe.
        static string Comma { get { string c = CultureInfo.CurrentCulture.TextInfo.ListSeparator.Trim(); return c == ";" ? c : ","; } }
        // A name that starts like a formula gets an apostrophe in front, so Excel shows it instead of running it.
        public static string Csv(string s) { return "\"" + (s != "" && "=+-@\t\r".IndexOf(s[0]) >= 0 ? "'" : "") + s.Replace("\"", "\"\"") + "\""; }

        void StopExport(string message)
        {
            if (!exporting) return;
            if (writer != null) { try { writer.Dispose(); } catch (IOException) { } writer = null; }
            try { File.Delete(exportFile + ".partial"); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            EndExport(message ?? "", true);
        }
        void EndExport(string message, bool problem)
        {
            exporting = false; exportId += 2;
            Tabs.Enabled = find.Enabled = clear.Enabled = saved.Enabled = commander.Enabled = settingsButton.Enabled = true;
            export.Text = "Ex&port to CSV...";
            Say(message, problem);
        }
        public string StatusText { get { return status.Text; } }
        public string NoteText { get { return note.Text; } }

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
