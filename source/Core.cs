using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace FoundFootage
{
    // Everything the form collects, with no user interface attached.
    public class SearchSpec
    {
        public string Name = "", Extensions = "", LookIn = "", Exclude = "", Containing = "";
        public bool NoSubfolders, WholeName, MatchCase, EntirePath, SkipSystem;
        public string MinSize = "", MaxSize = "", MinUnit = "KB", MaxUnit = "KB";
        public DateTime? NewerThan, OlderThan;
        public string TypeMacro = "";   // e.g. "ext:mp3;wav"
        public string Kind = "";        // "file:", "folder:" or ""

        public string AnyWords = "", Phrase = "", StartsWith = "", EndsWith = "", Pattern = "", Raw = "", FolderHolding = "";
        public string Artist = "", Album = "", SongTitle = "", Recent = "", Duplicates = "";
        public bool WholeWords, Accents, EmptyFolders, OpenedBefore;
        public DateTime? CreatedFrom, CreatedBefore, OpenedFrom, OpenedBeforeDate;
        public string LengthMin = "", LengthMax = "", DepthMin = "", DepthMax = "", ItemsMin = "", ItemsMax = "", WidthMin = "", HeightMin = "";
        public string AttributesOnly = "", AttributesNot = "";   // letters, e.g. "HS"

        // True when Everything has to read the files themselves, which can take minutes.
        public bool Slow
        {
            get
            {
                return (Containing + Artist + Album + SongTitle + WidthMin + HeightMin + AttributesOnly + AttributesNot).Trim() != ""
                    || CreatedFrom.HasValue || CreatedBefore.HasValue || OpenedFrom.HasValue || OpenedBeforeDate.HasValue;
            }
        }
    }

    public static class QueryBuilder
    {
        // Turns the form into Everything's search language. Throws FormatException with a readable message.
        public static string Build(SearchSpec s)
        {
            var parts = new List<string>();
            if (s.Kind != "") parts.Add(s.Kind);
            if (s.TypeMacro != "") parts.Add(s.TypeMacro);

            string letters = (s.MatchCase ? "case:" : "") + (s.Accents ? "diacritics:" : "");
            string mods = letters + (s.WholeWords ? "ww:" : "") + (s.EntirePath ? "path:" : "");
            string name = s.Name.Trim();
            if (name != "")
            {
                if (s.WholeName) parts.Add(mods + "wfn:\"" + name.Replace("\"", "") + "\"");
                else
                {
                    var words = new List<string>();
                    foreach (string t in Tokens(name))
                    {
                        if (t == "|" || mods == "") words.Add(t);
                        else if (t.StartsWith("!")) words.Add("!" + mods + t.Substring(1));
                        else words.Add(mods + t);
                    }
                    string joined = string.Join(" ", words.ToArray());
                    parts.Add(words.Contains("|") ? "<" + joined + ">" : joined);
                }
            }

            var any = new List<string>();
            foreach (string t in Tokens(s.AnyWords)) if (t != "|") any.Add(mods + t);
            if (any.Count > 0) parts.Add("<" + string.Join(" | ", any.ToArray()) + ">");
            Quoted(parts, mods, s.Phrase, "Exact phrase");
            Quoted(parts, letters + "startwith:", s.StartsWith, "Starts with");
            Quoted(parts, letters + "endwith:", s.EndsWith, "Ends with");
            string pattern = s.Pattern.Trim();
            if (pattern != "")
            {
                try { new System.Text.RegularExpressions.Regex(pattern); }
                catch (ArgumentException) { throw new FormatException("The pattern (regex) isn't complete or has a mistake in it."); }
                Quoted(parts, letters + "regex:", pattern, "Pattern");
            }

            var exts = Extensions(s.Extensions);
            if (exts.Count > 0) parts.Add(Ext(exts));

            var places = new List<string>();
            foreach (string p in Folders(s.LookIn))
            {
                if (p.Contains("\"")) throw new FormatException("\"Look in\" can't have a quote mark in the middle of a folder name.");
                bool full = p.StartsWith("\\\\") || (p.Length > 1 && p[1] == ':');
                if (s.NoSubfolders)
                {
                    if (!full) throw new FormatException("\"No subfolders\" needs a full folder path, such as D:\\Music.");
                    places.Add("parent:\"" + p + "\"");
                }
                else places.Add("\"" + (full ? "" : "\\") + p + "\"");
            }
            if (places.Count == 1) parts.Add(places[0]);
            if (places.Count > 1) parts.Add("<" + string.Join(" | ", places.ToArray()) + ">");

            string min = Size(s.MinSize, s.MinUnit, "Minimum"), max = Size(s.MaxSize, s.MaxUnit, "Maximum");
            if (min != "" && max != "" && Bytes(s.MinSize, s.MinUnit) > Bytes(s.MaxSize, s.MaxUnit))
                throw new FormatException("The minimum size is bigger than the maximum size.");
            if (min != "") parts.Add("size:>=" + min);
            if (max != "") parts.Add("size:<=" + max);

            Dates(parts, "dm:", s.NewerThan, s.OlderThan, "\"Newer than\" must be an earlier date than \"Older than\".");

            foreach (string t in Tokens(s.Exclude))
                if (t != "|") parts.Add("!" + t.TrimStart('!'));
            if (s.SkipSystem)
                parts.Add("!\"C:\\Windows\\\" !\"C:\\Program Files\\\" !\"C:\\Program Files (x86)\\\" !\"C:\\ProgramData\\\" !\"\\AppData\\\" !\"\\$Recycle.Bin\\\""
                    .Replace("C:", Environment.GetEnvironmentVariable("SystemDrive") ?? "C:"));

            Range(parts, "len:", s.LengthMin, s.LengthMax, "Name length");
            Range(parts, "parents:", s.DepthMin, s.DepthMax, "Folders deep");
            Range(parts, "childcount:", s.ItemsMin, s.ItemsMax, "Items in folder");
            Quoted(parts, "child:", s.FolderHolding, "Folder holding");
            if (s.EmptyFolders) parts.Add("empty:");
            if (s.OpenedBefore) parts.Add("runcount:>0");
            if (s.Recent != "") parts.Add(s.Recent);
            if (s.Duplicates != "") parts.Add(s.Duplicates);
            if (s.Raw.Trim() != "") parts.Add("<" + s.Raw.Trim() + ">");

            // From here on Everything has to read the disk.
            if (s.AttributesOnly != "") parts.Add("attrib:" + s.AttributesOnly);
            foreach (char a in s.AttributesNot) parts.Add("!attrib:" + a);
            Dates(parts, "dc:", s.CreatedFrom, s.CreatedBefore, "\"Created from\" must be an earlier date than the \"Before\" next to it.");
            Dates(parts, "da:", s.OpenedFrom, s.OpenedBeforeDate, "\"Opened from\" must be an earlier date than the \"Before\" next to it.");
            Range(parts, "width:", s.WidthMin, "", "Picture width");
            Range(parts, "height:", s.HeightMin, "", "Picture height");
            Quoted(parts, "artist:", s.Artist, "Artist");
            Quoted(parts, "album:", s.Album, "Album");
            Quoted(parts, "title:", s.SongTitle, "Song title");

            // Last, so Everything only opens files that already passed the quick tests.
            string text = s.Containing.Trim();
            if (text.Contains("\"")) throw new FormatException("\"Containing text\" can't include quote marks.");
            if (text != "") parts.Add((s.MatchCase ? "case:" : "") + "content:\"" + text + "\"");
            return string.Join(" ", parts.ToArray());
        }

        static void Quoted(List<string> parts, string function, string text, string label)
        {
            text = text.Trim();
            if (text == "") return;
            if (text.Contains("\"")) throw new FormatException("\"" + label + "\" can't include quote marks.");
            parts.Add(function + "\"" + text + "\"");
        }

        static void Range(List<string> parts, string function, string min, string max, string label)
        {
            int a = Whole(min, label), b = Whole(max, label);
            if (a >= 0 && b >= 0 && a > b) throw new FormatException(label + ": the first number is bigger than the second.");
            if (a >= 0) parts.Add(function + ">=" + a);
            if (b >= 0) parts.Add(function + "<=" + b);
        }

        static int Whole(string text, string label)
        {
            if (text.Trim() == "") return -1;
            decimal n;
            if (!Number(text, out n) || n != Math.Floor(n) || n > int.MaxValue) throw new FormatException(label + " needs to be a whole number.");
            return (int)n;
        }

        // Reads a number typed the way this PC writes them, such as 1,500.5 or 1.500,5. Windows would read 1.5 as 15
        // where a dot separates thousands, so a lone dot or comma that can't be a thousands separator counts as a decimal point.
        public static bool Number(string text, out decimal n)
        {
            string t = text.Trim();
            var f = CultureInfo.CurrentCulture.NumberFormat;
            string g = Regex.Escape(f.NumberGroupSeparator), d = Regex.Escape(f.NumberDecimalSeparator);
            if (f.NumberGroupSeparator.Trim() == "") { t = Regex.Replace(t, @"(?<=[0-9])\s(?=[0-9]{3}(?![0-9]))", ""); g = "(?!)"; }
            if (Regex.IsMatch(t, "^([0-9]+|[0-9]{1,3}(" + g + "[0-9]{2,3})*" + g + "[0-9]{3})(" + d + "[0-9]*)?$|^" + d + "[0-9]+$"))
                return decimal.TryParse(t, NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out n);
            n = 0;
            return Regex.IsMatch(t, "^[0-9]*[.,][0-9]+$") && decimal.TryParse(t.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out n);
        }

        static void Dates(List<string> parts, string function, DateTime? from, DateTime? before, string wrongOrder)
        {
            if (from.HasValue && before.HasValue && from.Value.Date >= before.Value.Date)
                throw new FormatException(wrongOrder);
            if (from.HasValue) parts.Add(function + ">=" + from.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            if (before.HasValue) parts.Add(function + "<" + before.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        // Accepts "mp3 wav", "*.mp3; .wav", one per line and so on.
        public static List<string> Extensions(string text)
        {
            var list = new List<string>();
            foreach (string e in text.Split(new[] { ';', ',', ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string x = e.Trim().TrimStart('*', '.').ToLowerInvariant();
                if (x != "" && x.IndexOfAny("\"|<>=".ToCharArray()) < 0 && !list.Contains(x)) list.Add(x);
            }
            return list;
        }

        // "(none)" means files without an extension, which Everything writes as an empty one.
        public const string NoExtension = "(none)";
        static string Ext(List<string> list)
        {
            var l = new List<string>(list);
            if (l.Remove(NoExtension)) l.Insert(0, "");
            return "ext:" + string.Join(";", l.ToArray());
        }

        // Several file groups together: a file may belong to any one of them.
        public static string Groups(IEnumerable<FileGroup> groups)
        {
            var plain = new List<string>(); var alternatives = new List<string>();
            foreach (var g in groups)
            {
                var exts = Extensions(g.Extensions);
                if (exts.Count == 0) throw new FormatException("The file group \"" + g.Name + "\" has no extensions. Add some in Settings.");
                var folders = Folders(g.Folders);
                if (folders.Count == 0) { foreach (string e in exts) if (!plain.Contains(e)) plain.Add(e); continue; }
                var quoted = new List<string>();
                foreach (string f in folders) quoted.Add("\"" + f + "\"");
                alternatives.Add("<" + Ext(exts) + " <" + string.Join(" | ", quoted.ToArray()) + ">>");
            }
            if (plain.Count > 0) alternatives.Insert(0, Ext(plain));
            return alternatives.Count == 0 ? "" : alternatives.Count == 1 ? alternatives[0] : "<" + string.Join(" | ", alternatives.ToArray()) + ">";
        }

        public static List<string> Folders(string text)
        {
            var list = new List<string>();
            foreach (string raw in text.Split(';'))
            {
                string p = raw.Trim().Trim('"').Trim().Replace('/', '\\');
                if (p == "" || p == "All drives") continue;
                if (!p.StartsWith("\\\\")) p = p.TrimStart('\\');
                list.Add(p.TrimEnd('\\') + "\\");
            }
            return list;
        }

        // Splits on spaces, keeping "quoted phrases" whole and | separate.
        static List<string> Tokens(string text)
        {
            var list = new List<string>(); var cur = new StringBuilder(); bool q = false;
            foreach (char c in text)
            {
                if (c == '"') q = !q;
                if (!q && (c == ' ' || c == '|'))
                {
                    if (cur.Length > 0) { list.Add(cur.ToString()); cur.Length = 0; }
                    if (c == '|') list.Add("|");
                }
                else cur.Append(c);
            }
            if (q) cur.Append('"');
            if (cur.Length > 0) list.Add(cur.ToString());
            while (list.Count > 0 && list[0] == "|") list.RemoveAt(0);
            while (list.Count > 0 && list[list.Count - 1] == "|") list.RemoveAt(list.Count - 1);
            return list;
        }

        static decimal Bytes(string text, string unit)
        {
            decimal n;
            if (!Number(text, out n) || n > 1000000000000m) return -1;
            decimal m = unit == "GB" ? 1073741824m : unit == "MB" ? 1048576m : unit == "KB" ? 1024m : 1m;
            return Math.Floor(n * m);
        }

        static string Size(string text, string unit, string label)
        {
            if (text.Trim() == "") return "";
            decimal b = Bytes(text, unit);
            if (b < 0) throw new FormatException(label + " size needs to be a number.");
            return b.ToString("0", CultureInfo.InvariantCulture);
        }
    }

    public class ResultRow { public string Name, Folder; public bool IsFolder; public long Size; public DateTime? Modified; }

    // Asks the running copy of Everything how many items match.
    public class EverythingClient : NativeWindow, IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct CopyData { public IntPtr Id; public int Size; public IntPtr Data; }
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, ref CopyData l, int flags, int ms, out IntPtr result);
        const int WM_COPYDATA = 0x4A;

        public event Action<int, int, string[]> Reply;   // request id, total matches, first few full paths

        public event Action<int, int, List<ResultRow>> Rows;   // request id, total matches, one page of results (null if the answer made no sense)

        public EverythingClient() { CreateHandle(new CreateParams()); }
        public void Dispose() { DestroyHandle(); }
        public static bool Running { get { return Engine.Window != IntPtr.Zero; } }

        public bool Ask(string query, int id, int maxResults)
        {
            IntPtr target = Engine.Window;
            if (target == IntPtr.Zero) return false;
            byte[] text = Encoding.Unicode.GetBytes(query + "\0");
            var buf = new byte[20 + text.Length];
            BitConverter.GetBytes(Handle.ToInt32()).CopyTo(buf, 0);
            BitConverter.GetBytes(id).CopyTo(buf, 4);
            BitConverter.GetBytes(maxResults).CopyTo(buf, 16);
            text.CopyTo(buf, 20);
            return Send(target, 2, buf);
        }

        // Same, but returns names, folders, sizes and dates, one page at a time. The answer arrives through Rows.
        // Use odd ids here and even ids for Ask so the two kinds of answer can't be mixed up.
        public bool AskRows(string query, int id, int offset, int count, int sort)
        {
            IntPtr target = Engine.Window;
            if (target == IntPtr.Zero) return false;
            byte[] text = Encoding.Unicode.GetBytes(query + "\0");
            var buf = new byte[28 + text.Length];
            int[] head = { Handle.ToInt32(), id, 0, offset, count, 0x53, sort };   // 0x53 = name, path, size, date modified
            Buffer.BlockCopy(head, 0, buf, 0, 28);
            text.CopyTo(buf, 28);
            return Send(target, 18, buf);
        }

        bool Send(IntPtr target, int kind, byte[] buf)
        {
            IntPtr mem = Marshal.AllocHGlobal(buf.Length);
            try
            {
                Marshal.Copy(buf, 0, mem, buf.Length);
                var cd = new CopyData { Id = (IntPtr)kind, Size = buf.Length, Data = mem };
                IntPtr res;
                return SendMessageTimeout(target, WM_COPYDATA, Handle, ref cd, 2, 2000, out res) != IntPtr.Zero && res != IntPtr.Zero;
            }
            finally { Marshal.FreeHGlobal(mem); }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_COPYDATA)
            {
                var cd = (CopyData)Marshal.PtrToStructure(m.LParam, typeof(CopyData));
                int replyId = unchecked((int)cd.Id.ToInt64());
                if (cd.Data == IntPtr.Zero || cd.Size < 20 || cd.Size > 500000000) { base.WndProc(ref m); return; }
                if (replyId % 2 != 0)
                {
                    var r = new byte[cd.Size];
                    Marshal.Copy(cd.Data, r, 0, r.Length);
                    if (Rows != null) Rows(replyId, BitConverter.ToInt32(r, 0), ReadRows(r));
                    m.Result = (IntPtr)1;
                    return;
                }
                if (replyId % 2 == 0 && cd.Size >= 28)
                {
                    var b = new byte[cd.Size];
                    Marshal.Copy(cd.Data, b, 0, b.Length);
                    int total = BitConverter.ToInt32(b, 8), n = BitConverter.ToInt32(b, 20);
                    var items = new List<string>();
                    for (int i = 0; i < n && 40L + i * 12L <= b.Length; i++)
                        items.Add(Text(b, BitConverter.ToInt32(b, 36 + i * 12)) + "\\" + Text(b, BitConverter.ToInt32(b, 32 + i * 12)));
                    if (Reply != null) Reply(replyId, total, items.ToArray());
                    m.Result = (IntPtr)1;
                    return;
                }
            }
            base.WndProc(ref m);
        }

        // Any program can send this window a message, so nothing in the answer is trusted until it's checked.
        public static List<ResultRow> ReadRows(byte[] b)
        {
            try { return Unpack(b); }
            catch (ArgumentException) { return null; } catch (IndexOutOfRangeException) { return null; } catch (OverflowException) { return null; }
        }

        static List<ResultRow> Unpack(byte[] b)
        {
            int n = BitConverter.ToInt32(b, 4), flags = BitConverter.ToInt32(b, 12);
            // Everything may leave out sizes or dates if it doesn't keep them, but names and folders have to be there.
            if ((flags & 3) != 3 || (flags & ~0x53) != 0 || n < 0 || n > (b.Length - 20) / 8) return null;
            var rows = new List<ResultRow>(n);
            for (int i = 0; i < n; i++)
            {
                int at = BitConverter.ToInt32(b, 20 + i * 8 + 4);
                var row = new ResultRow { IsFolder = (BitConverter.ToInt32(b, 20 + i * 8) & 1) != 0 };
                row.Name = Counted(b, ref at); row.Folder = Counted(b, ref at);
                row.Size = -1;
                if ((flags & 0x10) != 0) { row.Size = BitConverter.ToInt64(b, at); at += 8; }
                long t = (flags & 0x40) != 0 ? BitConverter.ToInt64(b, at) : 0;
                if (t > 0 && t < 2650467743999999999L) row.Modified = DateTime.FromFileTime(t);
                rows.Add(row);
            }
            return rows;
        }

        static string Counted(byte[] b, ref int at)
        {
            int chars = BitConverter.ToInt32(b, at);
            if (chars < 0 || chars > (b.Length - at - 4) / 2) throw new ArgumentException();
            string s = Encoding.Unicode.GetString(b, at + 4, chars * 2);
            at += 4 + chars * 2 + 2;
            return s;
        }

        static string Text(byte[] b, int at)
        {
            if (at < 0 || at >= b.Length) return "";
            int end = at;
            while (end + 1 < b.Length && (b[end] != 0 || b[end + 1] != 0)) end += 2;
            return Encoding.Unicode.GetString(b, at, end - at);
        }
    }
}
