using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace FoundFootage
{
    // Finds the copy of Everything to talk to, and works out what that version can do.
    public static class Engine
    {
        // 1.4.1 brought sizes and dates in answers to other programs, and many of the search functions.
        public static readonly Version Oldest = new Version(1, 4, 1);
        public static readonly Version Tested = new Version(1, 5);   // the newest series this program has been tested with
        const string Prefix = "EVERYTHING_TASKBAR_NOTIFICATION";

        // Normally empty. Set "Instance=name" in the ini file to use a second, named copy of Everything.
        public static string Wanted = "";

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, IntPtr l, int flags, int ms, out IntPtr result);

        // The ordinary copy if it's running, otherwise a named one (the 1.5a test version always has a name).
        public static IntPtr Window
        {
            get
            {
                if (Wanted != "") return FindWindow(Prefix + "_(" + Wanted + ")", null);
                IntPtr h = FindWindow(Prefix, null);
                if (h != IntPtr.Zero) return h;
                EnumWindows((w, l) => { if (!ClassOf(w).StartsWith(Prefix + "_(")) return true; h = w; return false; }, IntPtr.Zero);
                return h;
            }
        }
        static string ClassOf(IntPtr h) { var s = new StringBuilder(260); GetClassName(h, s, 260); return s.ToString(); }

        public static string Instance
        {
            get
            {
                if (Wanted != "") return Wanted;
                IntPtr h = Window;
                string c = h == IntPtr.Zero ? "" : ClassOf(h);
                return c.Length > Prefix.Length + 3 ? c.Substring(Prefix.Length + 2, c.Length - Prefix.Length - 3) : "";
            }
        }

        static IntPtr askedWindow; static Version askedVersion;

        // Null when Everything can't be found or doesn't say.
        public static Version Version
        {
            get
            {
                IntPtr h = Window;
                if (h == IntPtr.Zero)
                {
                    string exe = Installed();
                    if (exe == null) return null;
                    var v = FileVersionInfo.GetVersionInfo(exe);
                    return v.FileMajorPart == 0 ? null : new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart, v.FilePrivatePart);
                }
                if (h == askedWindow) return askedVersion;
                var n = new int[4];
                for (int i = 0; i < 4; i++)
                {
                    IntPtr r;
                    if (SendMessageTimeout(h, 0x400, (IntPtr)i, IntPtr.Zero, 2, 1000, out r) == IntPtr.Zero) return null;   // busy: ask again next time
                    n[i] = r.ToInt32();
                }
                askedWindow = h;
                return askedVersion = n[0] == 0 ? null : new Version(n[0], n[1], n[2], n[3]);
            }
        }

        // What to tell the person if this version is too old, otherwise null.
        public static string Problem
        {
            get
            {
                var v = Version;
                return v != null && v < Oldest ? "You have Everything " + v + ". This needs 1.4.1 or newer, which is a free update from voidtools.com." : null;
            }
        }

        public static bool Has(Version needed) { var v = Version; return needed == null || v != null && v >= needed; }

        // The program file of the running copy, so searches go to the same one that did the counting.
        public static string Program()
        {
            IntPtr h = Window; int pid;
            if (h != IntPtr.Zero && GetWindowThreadProcessId(h, out pid) != 0)
                try { using (var p = Process.GetProcessById(pid)) if (Path.GetFileName(p.MainModule.FileName).StartsWith("Everything", StringComparison.OrdinalIgnoreCase)) return p.MainModule.FileName; }
                catch (Win32Exception) { } catch (InvalidOperationException) { } catch (ArgumentException) { }
            return Installed();
        }

        static string Installed()
        {
            foreach (string root in new[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("ProgramFiles(x86)") })
                foreach (string name in new[] { "Everything", "Everything 1.5a" })
                {
                    string p = string.IsNullOrEmpty(root) ? null : In(Path.Combine(root, name));
                    if (p != null) return p;
                }
            // A portable copy next to this program.
            return In(Path.GetDirectoryName(typeof(Engine).Assembly.Location));
        }
        // Some 64-bit copies of 1.5 are called Everything64.exe.
        public static string In(string folder)
        {
            foreach (string exe in new[] { "Everything.exe", "Everything64.exe" }) { string p = Path.Combine(folder, exe); if (File.Exists(p)) return p; }
            return null;
        }

        // Shown in Settings.
        public static string Describe()
        {
            var v = Version;
            if (v == null) return "Everything wasn't found, or isn't answering.";
            string name = Instance == "" ? "" : " (copy named " + Instance + ")";
            if (v < Oldest) return "Everything " + v + name + ": too old. Version 1.4.1 or newer is needed.";
            return "Everything " + v + name + (new Version(v.Major, v.Minor) <= Tested ? ": supported." : ": newer than the 1.5 series this was tested with, so some things may behave differently.");
        }
    }
}
