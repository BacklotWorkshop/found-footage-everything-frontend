using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace FoundFootage
{
    public class FileGroup
    {
        public string Name = "", Extensions = "", Folders = "";
        public bool Active = true;   // inactive groups are kept, but not offered in the File type list
        public string OldName;   // set while editing, so saved searches can follow a rename
        public FileGroup Copy() { return new FileGroup { Name = Name, Extensions = Extensions, Folders = Folders, Active = Active, OldName = Name }; }
        public override string ToString() { return Name; }
    }

    public class SavedSearch
    {
        public string Name = "";
        public Dictionary<string, string> Values = new Dictionary<string, string>();
        public SavedSearch Copy() { return new SavedSearch { Name = Name, Values = new Dictionary<string, string>(Values) }; }
        public override string ToString() { return Name; }
    }

    // Everything the program remembers, kept in one ini file.
    public class Settings
    {
        public const string FileName = "FoundFootage.ini";
        public static string FolderOverride;   // for tests

        public string[] PageNames = { "Search", "Page 2", "Page 3" };
        public List<KeyValuePair<string, int>> Layout;   // option id and page (0 = off), in order; null = original layout
        public List<FileGroup> Groups = DefaultGroups();
        public List<SavedSearch> Saved = new List<SavedSearch>();
        public bool StartWithLast;
        public bool KeepRecent = true;   // remember recent names, extensions and folders
        public bool ShowSent;   // show the search text that goes to Everything
        public int? Left, Top;   // where the window was
        public string Instance = "";   // only set by hand, to use a second named copy of Everything
        public string Colors = "light";   // "light", "dark" or "system"
        public Dictionary<string, string> Last = new Dictionary<string, string>();
        public List<string> Names = new List<string>(), Extensions = new List<string>(), Places = new List<string>();

        static string ProgramFolder { get { return Path.GetDirectoryName(typeof(Settings).Assembly.Location); } }
        static string UserFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FoundFootage"); } }
        static string folder;

        // Next to the program when Windows allows it (portable), otherwise in the user's own settings folder.
        public static string Folder
        {
            get
            {
                if (FolderOverride != null) return FolderOverride;
                if (folder != null) return folder;
                try
                {
                    string probe = Path.Combine(ProgramFolder, "write test " + Guid.NewGuid().ToString("N") + ".tmp");
                    using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
                    folder = ProgramFolder;
                }
                catch (IOException) { folder = UserFolder; }
                catch (UnauthorizedAccessException) { folder = UserFolder; }
                return folder;
            }
        }
        public static string FilePath { get { return Path.Combine(Folder, FileName); } }

        // Reads the file again before changing it, so two open windows don't undo each other's changes.
        public static Settings Update(Action<Settings> change)
        {
            return InTurn(() => { var s = Load(); change(s); s.Save(); return s; });
        }

        // Several windows can be open, so they take turns with the file.
        static T InTurn<T>(Func<T> work)
        {
            using (var turn = new Mutex(false, "Found Footage settings"))
            {
                bool mine;
                try { mine = turn.WaitOne(3000); } catch (AbandonedMutexException) { mine = true; }
                try { return work(); } finally { if (mine) turn.ReleaseMutex(); }
            }
        }

        public static Settings Load()
        {
            return File.Exists(FilePath) ? Read(FilePath) : new Settings();
        }

        public static Settings Read(string file)
        {
            var s = new Settings(); int level = 0;
            string section = ""; SavedSearch saved = null;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                if (line.Trim() == "" || line.StartsWith(";")) continue;
                if (line.StartsWith("[") && line.TrimEnd().EndsWith("]"))
                {
                    section = line.Trim().Substring(1, line.Trim().Length - 2); saved = null;
                    if (section == "File groups") s.Groups = new List<FileGroup>();
                    else if (section == "Layout") s.Layout = new List<KeyValuePair<string, int>>();
                    else if (section.StartsWith("Saved search: ")) { saved = new SavedSearch { Name = section.Substring(14) }; s.Saved.Add(saved); }
                    continue;
                }
                int i = line.IndexOf('='); if (i < 1) continue;
                string k = line.Substring(0, i), v = line.Substring(i + 1);
                int n;
                if (saved != null) saved.Values[k] = v;
                else if (section == "Last search") s.Last[k] = v;
                else if (section == "Options") { if (k == "StartWith") s.StartWithLast = v.Trim() == "last"; else if (k == "Groups") int.TryParse(v, out level); else if (k == "Recent") s.KeepRecent = v.Trim() != "off"; else if (k == "ShowSearch") s.ShowSent = v.Trim() == "on"; else if (k == "Window") { var at = v.Split(','); int x, y; if (at.Length == 2 && int.TryParse(at[0], out x) && int.TryParse(at[1], out y)) { s.Left = x; s.Top = y; } } else if (k == "Instance") s.Instance = v.Replace("\"", "").Trim(); else if (k == "Colors" && (v.Trim() == "dark" || v.Trim() == "system")) s.Colors = v.Trim(); }
                else if (section == "Pages") { if (k.Length == 5 && int.TryParse(k.Substring(4), out n) && n >= 1 && n <= s.PageNames.Length && v.Trim() != "") s.PageNames[n - 1] = v.Trim(); }
                else if (section == "Layout") { if (int.TryParse(v, out n)) s.Layout.Add(new KeyValuePair<string, int>(k, n >= 0 && n <= s.PageNames.Length ? n : 0)); }
                else if (section == "File groups")
                {
                    var part = v.Split('|');   // extensions | folders | off
                    s.Groups.Add(new FileGroup { Name = k.Trim(), Extensions = part[0].Trim(), Folders = part.Length > 1 ? part[1].Trim() : "", Active = part.Length < 3 || part[2].Trim() != "off" });
                }
                else if (section == "History") { if (k == "name") s.Names.Add(v); else if (k == "ext") s.Extensions.Add(v); else if (k == "look") s.Places.Add(v); }
            }
            if (level < 2) s.UpgradeGroups();
            if (level < 3)
            {
                // The preset types moved out to Audio presets. A list someone has edited is left alone.
                var g = s.Groups.Find(x => x.Name == "Audio libraries" && x.Extensions == "nki nkm nkb nkx nkc nkr nkp nks nksn nksf nksr ncw nicnt nka nbkt ens mxsnd ufs vst3 clap aaxplugin fxp fxb vstpreset sf2 sfz exs rex rx2");
                if (g != null) g.Extensions = DefaultGroups().Find(x => x.Name == g.Name).Extensions;
            }
            return s;
        }

        // Brings file groups saved by a version from before December 31, 2026 up to date, once. Edited extensions are kept.
        void UpgradeGroups()
        {
            const string was = "Photoshop and graphics", now = "Design and graphics";
            var original = DefaultGroups();
            if (!Groups.Exists(g => g.Name == now))
            {
                foreach (var g in Groups) if (g.Name == was) g.Name = now;
                var all = new List<Dictionary<string, string>> { Last }; foreach (var x in Saved) all.Add(x.Values);
                foreach (var v in all) { string t; if (v.TryGetValue("type", out t)) v["type"] = string.Join(";", Array.ConvertAll(t.Split(';'), n => n == was ? now : n)); }
            }
            int at = Groups.FindIndex(g => g.Name == "Audio libraries") + 1; if (at == 0) at = Groups.Count;
            foreach (string name in new[] { "Audio presets", "Arturia presets" })
                if (!Groups.Exists(g => g.Name == name)) Groups.Insert(at++, original.Find(g => g.Name == name));
            foreach (var g in Groups) { var o = original.Find(x => x.Name == g.Name); if (o != null && !o.Active) g.Active = false; }
        }

        public void Save() { InTurn(() => { Write(); return true; }); }
        void Write()
        {
            var l = new List<string>();
            l.Add("; Settings for Found Footage. Delete this file to go back to the original setup.");
            l.Add("[Options]"); l.Add("StartWith=" + (StartWithLast ? "last" : "blank")); l.Add("Colors=" + Colors); l.Add("Groups=3"); l.Add("Recent=" + (KeepRecent ? "on" : "off")); l.Add("ShowSearch=" + (ShowSent ? "on" : "off")); if (Left.HasValue && Top.HasValue) l.Add("Window=" + Left + "," + Top); if (Instance != "") l.Add("Instance=" + Instance);
            AddLayout(l, PageNames, Layout);
            l.Add("[File groups]");
            foreach (var g in Groups) l.Add(g.Name + "=" + g.Extensions + (g.Folders == "" && g.Active ? "" : " | " + g.Folders) + (g.Active ? "" : " | off"));
            foreach (var s in Saved) { l.Add("[Saved search: " + s.Name + "]"); foreach (var p in s.Values) l.Add(p.Key + "=" + p.Value); }
            l.Add("[Last search]"); if (StartWithLast) foreach (var p in Last) l.Add(p.Key + "=" + p.Value);
            l.Add("[History]");
            foreach (string s in Names) l.Add("name=" + s);
            foreach (string s in Extensions) l.Add("ext=" + s);
            foreach (string s in Places) l.Add("look=" + s);

            // Write a new file first and then swap it in, so a crash can't leave half a file.
            Directory.CreateDirectory(Folder);
            string temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".new";   // its own name, in case two windows save at once
            try
            {
                File.WriteAllLines(temp, l.ToArray(), Encoding.UTF8);
                if (File.Exists(FilePath)) File.Replace(temp, FilePath, null); else File.Move(temp, FilePath);
            }
            finally { if (File.Exists(temp) && File.Exists(FilePath)) File.Delete(temp); }   // never the only copy
        }

        static void AddLayout(List<string> l, string[] names, List<KeyValuePair<string, int>> layout)
        {
            l.Add("[Pages]"); for (int i = 0; i < names.Length; i++) l.Add("Page" + (i + 1) + "=" + names[i]);
            if (layout != null) { l.Add("[Layout]"); foreach (var p in layout) l.Add(p.Key + "=" + p.Value); }
        }

        // Only the pages. No searches, folders or anything else personal.
        public static void WriteLayout(string file, string[] names, List<KeyValuePair<string, int>> layout)
        {
            var l = new List<string> { "; A page layout for Found Footage. Open it with Settings, Pages, Import layout." };
            AddLayout(l, names, layout);
            File.WriteAllLines(file, l.ToArray(), Encoding.UTF8);
        }

        // Names end up in the ini file, so a few characters aren't allowed.
        public static string CleanName(string name) { foreach (char c in "=|;[]\r\n\t") name = name.Replace(c, ' '); return name.Trim(); }

        static FileGroup G(string name, string ext) { return new FileGroup { Name = name, Extensions = ext }; }
        static FileGroup Off(string name, string ext, string folders = "") { return new FileGroup { Name = name, Extensions = ext, Folders = folders, Active = false }; }   // starts inactive, to keep the list short

        public static List<FileGroup> DefaultGroups()
        {
            return new List<FileGroup> {
                G("Audio", "mp3 wav flac aif aiff m4a aac ogg oga opus wma ape wv alac ac3 dts mka mid midi mpc ra au m3u m3u8 cda"),
                G("Video", "mp4 mkv avi mov wmv m4v mpg mpeg ts m2ts mts webm flv vob 3gp 3g2 ogv divx rm rmvb asf mpe m2v"),
                G("Pictures", "jpg jpeg png gif bmp webp tif tiff heic heif avif svg ico psd raw cr2 cr3 nef arw dng jfif tga jxl"),
                G("Documents", "pdf doc docx docm dot dotx odt rtf txt md xls xlsx xlsm xlsb ods csv ppt pptx pptm pps ppsx odp epub mobi azw3 htm html xps chm log xml"),
                G("Programs", "exe msi bat cmd com scr ps1 vbs msix appx lnk"),
                G("Zip and archives", "zip rar 7z tar gz tgz bz2 xz zst cab iso arj lzh z 001"),
                Off("Audio libraries", "nki nkm nkb nkx nkc nkr nks nksr ncw nicnt nka nbkt ens mxsnd ufs vst3 clap aaxplugin sf2 sfz exs rex rx2"),
                Off("Audio presets", "fxp fxb vstpreset aupreset serumpreset serumpack vital vitalbank nmsv nabs nfm8 nksf nksfx nksn nkp nrkt ksd h2p phaseplant spf sbf prt_omn mlt_omn pgtx arturiax bwpreset adv adg fst cst trackpreset tfx rfxchain ffp repatch preset patch aspreset floe-preset vcvm sbset at4p at5p tide baby cym securve"),
                Off("Arturia presets", "(none)", "C:\\ProgramData\\Arturia\\Presets\\"),   // Pigments and the rest have no extension at all
                Off("Unreal Engine", "uproject uplugin uasset umap uexp ubulk upk pak utoc ucas usf ush"),
                Off("Unity", "unity unitypackage prefab asset mat controller overridecontroller anim playable mask shader shadergraph shadersubgraph compute vfx asmdef physicmaterial cubemap rendertexture terrainlayer spriteatlas mixer inputactions fontsettings guiskin uxml uss unity3d assetbundle"),
                G("3D objects", "fbx obj mtl stl 3mf ply gltf glb blend ma mb max 3ds c4d lwo lws dae abc usd usda usdc usdz x3d wrl skp step stp iges igs ztl zpr zprj spp sbsar"),
                Off("Poser and DAZ", "pz3 pzz cr2 crz pp2 ppz pz2 p2z hr2 hrz hd2 hdz fc2 fcz lt2 ltz cm2 cmz mc6 mcz mt5 mz5 pmd obz bvh duf dsf dsa dsb dse daz"),
                G("Microsoft Office", "doc docx docm dot dotx dotm xls xlsx xlsm xlsb xlt xltx xltm xlam ppt pptx pptm pot potx potm pps ppsx ppsm mdb accdb accde one onetoc2 pub vsd vsdx mpp msg pst ost"),
                G("Design and graphics", "psd psb ai eps indd idml indt afphoto afdesign afpub xcf kra clip sai sai2 procreate cdr svg abr atn asl grd pat aseprite xd sketch"),
                G("E-books and comics", "epub mobi azw azw3 kfx prc fb2 lit djvu cbz cbr cb7 cbt"),
                G("Programming code", "cs cpp c cc h hpp py js jsx ts tsx java kt go rs rb php lua swift vb sh ps1 bat sql html css scss json xml yaml yml toml ipynb sln csproj vcxproj gd"),
                G("Disk images", "iso img cue nrg mdf mds ccd chd dmg vhd vhdx vmdk vdi qcow2 wim esd") };
        }
    }
}
