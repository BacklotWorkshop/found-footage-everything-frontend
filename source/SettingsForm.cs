using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace FoundFootage
{
    // Works on its own copy of the settings. Nothing changes until Apply or OK.
    public partial class SettingsForm : Form
    {
        readonly Settings set;
        readonly OptionSet options;
        readonly float dpi;
        readonly Dictionary<string, SearchOption> byId = new Dictionary<string, SearchOption>();
        public readonly ThemedTabs Tabs = new ThemedTabs();

        // File groups tab
        readonly List<FileGroup> groups = new List<FileGroup>();
        ListBox groupList; TextBox groupName, groupExt, groupFolders; CheckBox groupActive; bool filling;
        // Saved searches tab
        readonly List<SavedSearch> saved = new List<SavedSearch>();
        ListBox savedList;
        // General tab
        RadioButton blank, last, light, dark, system; CheckBox recent, showSent;

        int S(int v) { return (int)Math.Round(v * dpi); }

        public SettingsForm(Settings settings, OptionSet optionSet, float dpi)
        {
            set = settings; options = optionSet; this.dpi = dpi;
            foreach (var o in options.All) byId[o.Id] = o;
            Text = "Settings"; Font = new Font("Segoe UI", 9f); AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(S(780), S(560));
            Tabs.Location = new Point(S(10), S(10)); Tabs.Size = new Size(S(760), S(500));
            Controls.Add(Tabs);
            Btn(this, "OK", 480, 520, 90, delegate { if (Apply()) DialogResult = DialogResult.OK; });
            var cancel = Btn(this, "Cancel", 580, 520, 90, delegate { DialogResult = DialogResult.Cancel; });
            Btn(this, "Apply", 680, 520, 90, delegate { Apply(); });
            CancelButton = cancel;
            Tabs.Height = S(500);

            pages = new List<string>[set.PageNames.Length + 1];
            LoadLayout(set.Layout);
            foreach (var g in set.Groups) groups.Add(g.Copy());
            saved.AddRange(set.Saved);
            BuildPages(); BuildGroups(); BuildSaved(); BuildGeneral(); BuildAbout();
            Recolor();
        }

        // On a small screen, or with very large text, the window shrinks to fit and scrolls so OK can still be reached.
        public void Fit(Size screen)
        {
            // Windows may already have cut the window down, so work from the size it should be.
            var inside = new Size(S(780), S(560)); var whole = SizeFromClientSize(inside);
            if (whole.Width <= screen.Width && whole.Height <= screen.Height) return;
            AutoScrollMinSize = inside; AutoScroll = true;
            int bar = SystemInformation.VerticalScrollBarWidth;
            Size = new Size(Math.Min(whole.Width + bar, screen.Width), Math.Min(whole.Height + bar, screen.Height));
        }

        // Turns saved settings into a list of options for each page. Page 0 holds the ones that are off.
        public static List<string>[] Arrange(List<KeyValuePair<string, int>> layout, OptionSet options, int pageCount)
        {
            var result = new List<string>[pageCount + 1];
            for (int i = 0; i <= pageCount; i++) result[i] = new List<string>();
            var left = new List<string>();
            foreach (var o in options.All) left.Add(o.Id);
            if (layout != null) foreach (var p in layout) if (left.Remove(p.Key)) result[p.Value].Add(p.Key);
            foreach (var o in options.All) if (left.Contains(o.Id)) result[layout == null && o.Original ? 1 : 0].Add(o.Id);
            return result;
        }
        void LoadLayout(List<KeyValuePair<string, int>> layout) { Arrange(layout, options, set.PageNames.Length).CopyTo(pages, 0); }
        int PageOf(string id) { for (int i = 1; i < pages.Length; i++) if (pages[i].Contains(id)) return i; return 0; }

        // ---- small helpers ----
        TabPage Page(string t) { var p = new TabPage(t) ; Tabs.TabPages.Add(p); return p; }
        Button Btn(Control p, string t, int x, int y, int w, EventHandler click) { var b = new Button { Text = t, Location = new Point(S(x), S(y)), Size = new Size(S(w), S(28)), UseVisualStyleBackColor = true }; b.Click += click; p.Controls.Add(b); return b; }
        Label Lab(Control p, string t, int x, int y, int w, int h) { var l = new Label { Text = t, Location = new Point(S(x), S(y)), Size = new Size(S(w), S(h)), UseMnemonic = false }; p.Controls.Add(l); return l; }
        TextBox Box(Control p, int x, int y, int w, int h) { var t = new ThemedText { Location = new Point(S(x), S(y)), Width = S(w) }; if (h > 0) { t.Multiline = true; t.AcceptsReturn = true; t.ScrollBars = ScrollBars.Vertical; t.Height = S(h); } p.Controls.Add(t); return t; }
        ListBox List(Control p, int x, int y, int w, int h) { var l = new ThemedList { Location = new Point(S(x), S(y)), Size = new Size(S(w), S(h)), IntegralHeight = false }; p.Controls.Add(l); return l; }

        static void MoveItem<T>(List<T> list, int from, int to) { var x = list[from]; list.RemoveAt(from); list.Insert(to, x); }

        // ---- File groups ----
        void BuildGroups()
        {
            var p = Page("File groups");
            Lab(p, "These appear in the File type list. Change them, or make your own. The ones in italics are inactive, so they aren't listed.", 10, 10, 660, 20);
            groupList = List(p, 10, 34, 210, 356);
            ((ThemedList)groupList).Faded = i => i < groups.Count && !groups[i].Active;
            Btn(p, "New", 10, 396, 100, delegate { var g = new FileGroup { Name = Unique("New group") }; groups.Add(g); ShowGroups(groups.Count - 1); groupName.Focus(); groupName.SelectAll(); });
            Btn(p, "Delete", 120, 396, 100, delegate { int i = groupList.SelectedIndex; if (i >= 0) { groups.RemoveAt(i); ShowGroups(Math.Min(i, groups.Count - 1)); } });
            Btn(p, "Move up", 10, 430, 100, delegate { ShiftGroup(-1); });
            Btn(p, "Move down", 120, 430, 100, delegate { ShiftGroup(1); });
            Lab(p, "Name:", 240, 38, 90, 20); groupName = Box(p, 330, 35, 410, 0); groupName.MaxLength = 60;
            Lab(p, "Extensions:", 240, 72, 90, 20); groupExt = Box(p, 330, 69, 410, 150);
            Lab(p, "Separate with spaces: nki nkm ufs. For files without one: (none)", 330, 222, 410, 20).Tag = Theme.Quiet;
            Lab(p, "Only in these folders:", 240, 256, 86, 40); groupFolders = Box(p, 330, 253, 410, 90);
            Lab(p, "Optional, one folder per line. Useful for a common extension like dll, which would otherwise find thousands of Windows files.", 330, 346, 410, 40).Tag = Theme.Quiet;
            groupActive = new CheckBox { Text = "Active (show this group in the File type list)", Location = new Point(S(332), S(396)), AutoSize = true };
            p.Controls.Add(groupActive);
            groupActive.CheckedChanged += delegate { int i = groupList.SelectedIndex; if (!filling && i >= 0) { groups[i].Active = groupActive.Checked; groupList.Invalidate(); } };
            Btn(p, "Put back missing original groups", 330, 430, 230, delegate
            {
                foreach (var d in Settings.DefaultGroups()) if (!groups.Exists(g => Same(g.Name, d.Name))) groups.Add(d);
                ShowGroups(groupList.SelectedIndex);
            });
            groupList.SelectedIndexChanged += delegate { if (!filling) ShowGroup(); };
            EventHandler edit = delegate
            {
                int i = groupList.SelectedIndex; if (filling || i < 0) return;
                groups[i].Name = groupName.Text; groups[i].Extensions = groupExt.Text; groups[i].Folders = groupFolders.Text;
                if ((string)groupList.Items[i] != groupName.Text) { filling = true; groupList.Items[i] = groupName.Text; groupList.SelectedIndex = i; filling = false; }
            };
            groupName.TextChanged += edit; groupExt.TextChanged += edit; groupFolders.TextChanged += edit;
            ShowGroups(0);
        }
        static bool Same(string a, string b) { return a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase); }
        string Unique(string name) { string n = name; for (int i = 2; groups.Exists(g => Same(g.Name, n)); i++) n = name + " " + i; return n; }
        void ShowGroups(int select)
        {
            filling = true; groupList.Items.Clear(); foreach (var g in groups) groupList.Items.Add(g.Name);
            groupList.SelectedIndex = Math.Min(Math.Max(select, 0), groups.Count - 1); filling = false; ShowGroup();
        }
        void ShowGroup()
        {
            int i = groupList.SelectedIndex; filling = true;
            groupName.Enabled = groupExt.Enabled = groupFolders.Enabled = groupActive.Enabled = i >= 0;
            groupActive.Checked = i >= 0 && groups[i].Active;
            groupName.Text = i < 0 ? "" : groups[i].Name; groupExt.Text = i < 0 ? "" : string.Join(" ", QueryBuilder.Extensions(groups[i].Extensions).ToArray());
            groupFolders.Text = i < 0 ? "" : groups[i].Folders.Replace("\r", "").Replace("\n", ";").Replace(";", "\r\n"); filling = false;
        }
        void ShiftGroup(int by) { int i = groupList.SelectedIndex; if (i >= 0 && i + by >= 0 && i + by < groups.Count) { MoveItem(groups, i, i + by); ShowGroups(i + by); } }

        // ---- Saved searches ----
        void BuildSaved()
        {
            var p = Page("Saved searches");
            Lab(p, "To add one, fill in the main window and choose Saved, then Save this search.", 10, 10, 660, 20);
            savedList = List(p, 10, 34, 580, 426);
            Btn(p, "Rename...", 610, 34, 130, delegate
            {
                int i = savedList.SelectedIndex; if (i < 0) return;
                string n = AskName.Show(this, dpi, "Rename saved search", saved[i].Name); if (n == null) return;
                if (saved.Exists(x => x != saved[i] && Same(x.Name, n))) { MessageBox.Show(this, "Another saved search already has that name.", Text); return; }
                saved[i] = new SavedSearch { Name = n, Values = saved[i].Values }; ShowSaved(i);
            });
            Btn(p, "Delete", 610, 68, 130, delegate { int i = savedList.SelectedIndex; if (i >= 0) { saved.RemoveAt(i); ShowSaved(Math.Min(i, saved.Count - 1)); } });
            Btn(p, "Move up", 610, 116, 130, delegate { ShiftSaved(-1); });
            Btn(p, "Move down", 610, 150, 130, delegate { ShiftSaved(1); });
            ShowSaved(saved.Count > 0 ? 0 : -1);
        }
        void ShowSaved(int select) { savedList.Items.Clear(); foreach (var s in saved) savedList.Items.Add(s); savedList.SelectedIndex = select; }
        void ShiftSaved(int by) { int i = savedList.SelectedIndex; if (i >= 0 && i + by >= 0 && i + by < saved.Count) { MoveItem(saved, i, i + by); ShowSaved(i + by); } }

        // ---- General ----
        void BuildGeneral()
        {
            var p = Page("General");
            Lab(p, "When the program opens:", 14, 16, 400, 20);
            blank = new RadioButton { Text = "Start with a blank search", Location = new Point(S(28), S(40)), AutoSize = true, Checked = !set.StartWithLast };
            last = new RadioButton { Text = "Start with my last search", Location = new Point(S(28), S(66)), AutoSize = true, Checked = set.StartWithLast };
            p.Controls.Add(blank); p.Controls.Add(last);
            // A panel of their own, so these three don't switch off the two above.
            var group = new Panel { Location = new Point(S(14), S(104)), Size = new Size(S(500), S(108)) };
            p.Controls.Add(group);
            Lab(group, "Colors:", 0, 4, 400, 20);
            light = new RadioButton { Text = "Light", Location = new Point(S(14), S(28)), AutoSize = true, Checked = set.Colors == "light" };
            dark = new RadioButton { Text = "Dark", Location = new Point(S(14), S(54)), AutoSize = true, Checked = set.Colors == "dark" };
            system = new RadioButton { Text = "Same as Windows", Location = new Point(S(14), S(80)), AutoSize = true, Checked = set.Colors == "system" };
            group.Controls.Add(light); group.Controls.Add(dark); group.Controls.Add(system);
            recent = new CheckBox { Text = "Remember my recent names, extensions and folders", Location = new Point(S(16), S(228)), AutoSize = true, Checked = set.KeepRecent };
            p.Controls.Add(recent);
            Button wipe = null;
            wipe = Btn(p, "Clear them now", 380, 223, 140, delegate
            {
                if (MessageBox.Show(this, "Clear the recent names, extensions and folders from the drop-down lists?\n\nThis can't be undone. Your saved searches stay.", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                if (ClearRecent == null || ClearRecent()) { wipe.Text = "Cleared"; wipe.Enabled = false; }
            });
            showSent = new CheckBox { Text = "Show the search text that's sent to Everything, at the bottom of the window", Location = new Point(S(16), S(262)), AutoSize = true, Checked = set.ShowSent };
            p.Controls.Add(showSent);
            Lab(p, "Your settings are kept in this file:", 14, 304, 400, 20);
            var where = Box(p, 14, 326, 726, 0); where.ReadOnly = true; where.Text = Settings.FilePath;
            Btn(p, "Open that folder", 14, 358, 140, delegate { try { Directory.CreateDirectory(Settings.Folder); Process.Start("explorer.exe", "\"" + Settings.Folder + "\""); } catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); } });
        }

        // ---- About ----
        void BuildAbout()
        {
            var p = Page("About");
            var name = Lab(p, "Found Footage: Everything Frontend", 14, 18, 700, 28); name.Font = new Font("Segoe UI", 14f);
            Lab(p, "Version " + MainForm.VersionText, 14, 50, 700, 20);
            Link(p, "Found Footage on GitHub", "help, source code, new versions and bug reports", MainForm.HomePage, 78);
            Lab(p, "An easy search window for the free program Everything, with search options you can customize. Inspired by Locate32. It isn't made or endorsed by the makers of any of these programs.", 14, 110, 700, 40);
            Lab(p, "Version of Everything in use:", 14, 164, 700, 20);
            Lab(p, Engine.Describe(), 14, 186, 726, 40).Tag = Theme.Quiet;
            Lab(p, "Thanks to:", 14, 240, 700, 20);
            Link(p, "Everything", "by voidtools, which does all the searching", MainForm.EverythingPage, 264);
            Link(p, "Total Commander", "by Ghisler Software, which can show the results (optional)", "https://www.ghisler.com/", 290);
            Link(p, "Locate32", "by Janne Huttunen, which inspired the creation of this front end", "https://locate32.cogit.net/", 316);
        }
        void Link(Control p, string name, string about, string page, int y)
        {
            var l = new LinkLabel { Text = name, Location = new Point(S(28), S(y)), AutoSize = true };
            l.LinkClicked += delegate { MainForm.OpenPage(page); }; tips.SetToolTip(l, page);
            p.Controls.Add(l);
            Lab(p, about, 150, y, 590, 20).Tag = Theme.Quiet;
        }

        // ---- Apply and OK ----
        public event Func<bool> ClearRecent;   // happens right away, not on Apply
        public event Func<Settings, bool> Applied;   // the main window saves and shows the new settings; false if it couldn't
        public int PageShown { get { return Tabs.SelectedIndex == 0 ? page : 0; } }

        public bool Apply()
        {
            if (!Collect() || (Applied != null && !Applied(set))) return false;
            foreach (var g in groups) g.OldName = g.Name;   // later renames count from here
            ShowGroups(groupList.SelectedIndex);
            Recolor();
            return true;
        }
        public void Recolor() { Tabs.Restyle(); Theme.Apply(this); Theme.Tips(tips); }

        // Checks everything and gathers it into the settings.
        bool Collect()
        {
            for (int i = 0; i < set.PageNames.Length; i++)
            {
                set.PageNames[i] = set.PageNames[i].Trim();
                if (set.PageNames[i] == "") { Stop(0, "Page " + (i + 1) + " needs a name."); return false; }
            }
            bool any = false; for (int i = 1; i < pages.Length; i++) any |= pages[i].Count > 0;
            if (!any) { Stop(0, "Put at least one search option on a page."); return false; }
            for (int i = 0; i < groups.Count; i++)
            {
                var g = groups[i];
                g.Name = Settings.CleanName(g.Name);
                g.Extensions = string.Join(" ", QueryBuilder.Extensions(g.Extensions).ToArray());
                var folders = QueryBuilder.Folders(g.Folders.Replace("\r", "").Replace("\n", ";").Replace("|", "").Replace("\"", ""));
                g.Folders = string.Join(";", folders.ToArray());
                string wrong = g.Name == "" ? "A file group has no name." : g.Extensions == "" ? "The file group \"" + g.Name + "\" has no extensions."
                    : groups.FindIndex(x => Same(x.Name, g.Name)) != i ? "Two file groups are called \"" + g.Name + "\"." : null;
                if (wrong != null) { ShowGroups(i); Stop(1, wrong); return false; }
            }
            // Saved searches that use a renamed group follow it to the new name.
            foreach (var values in AllValues())
            {
                string v; if (!values.TryGetValue("type", out v)) continue;
                var names = v.Split(';');
                for (int i = 0; i < names.Length; i++) { var g = groups.Find(x => x.OldName == names[i]); if (g != null) names[i] = g.Name; }
                values["type"] = string.Join(";", names);
            }
            set.Layout = CurrentLayout();
            set.Groups = groups; set.Saved = saved; set.StartWithLast = last.Checked; set.KeepRecent = recent.Checked; set.ShowSent = showSent.Checked; set.Colors = dark.Checked ? "dark" : system.Checked ? "system" : "light";
            return true;
        }
        IEnumerable<Dictionary<string, string>> AllValues() { foreach (var s in saved) yield return s.Values; yield return set.Last; }
        void Stop(int tab, string message) { Tabs.SelectedIndex = tab; MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
    }

    // A one-box question.
    public static class AskName
    {
        public static string Show(IWin32Window owner, float dpi, string title, string start)
        {
            Func<int, int> S = v => (int)Math.Round(v * dpi);
            using (var f = new Form { Text = title, Font = new Font("Segoe UI", 9f), AutoScaleMode = AutoScaleMode.None, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(S(380), S(104)) })
            {
                f.Controls.Add(new Label { Text = "Name:", Location = new Point(S(12), S(18)), AutoSize = true });
                var box = new TextBox { Text = start, Location = new Point(S(62), S(15)), Width = S(304), MaxLength = 60 };
                var ok = new Button { Text = "OK", Location = new Point(S(180), S(62)), Size = new Size(S(88), S(28)), DialogResult = DialogResult.OK, UseVisualStyleBackColor = true };
                var no = new Button { Text = "Cancel", Location = new Point(S(278), S(62)), Size = new Size(S(88), S(28)), DialogResult = DialogResult.Cancel, UseVisualStyleBackColor = true };
                f.Controls.Add(box); f.Controls.Add(ok); f.Controls.Add(no); f.AcceptButton = ok; f.CancelButton = no;
                ok.Enabled = Settings.CleanName(start) != "";
                box.TextChanged += delegate { ok.Enabled = Settings.CleanName(box.Text) != ""; };
                Theme.Apply(f);
                return f.ShowDialog(owner) == DialogResult.OK ? Settings.CleanName(box.Text) : null;
            }
        }
    }
}
