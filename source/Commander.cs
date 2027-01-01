using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace FoundFootage
{
    // Hands a list of files to Total Commander, which shows it as search results in a new tab.
    public static class Commander
    {
        [StructLayout(LayoutKind.Sequential)] struct CopyData { public IntPtr Id; public int Size; public IntPtr Data; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, ref CopyData l, int flags, int ms, out IntPtr result);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        public static string Find()
        {
            var folders = new List<string> { Environment.GetEnvironmentVariable("COMMANDER_PATH") };
            foreach (string key in new[] { @"HKEY_CURRENT_USER\Software\Ghisler\Total Commander", @"HKEY_LOCAL_MACHINE\SOFTWARE\Ghisler\Total Commander", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Ghisler\Total Commander" })
                folders.Add(Registry.GetValue(key, "InstallDir", null) as string);
            foreach (string f in folders)
                if (!string.IsNullOrEmpty(f))
                    foreach (string exe in new[] { "TOTALCMD64.EXE", "TOTALCMD.EXE" })
                    {
                        string p = Path.Combine(Environment.ExpandEnvironmentVariables(f), exe);
                        if (File.Exists(p)) return p;
                    }
            return null;
        }

        // Loading a list from outside arrived in version 10.52.
        public static bool NewEnough(string exe) { var v = FileVersionInfo.GetVersionInfo(exe); return v.FileMajorPart > 10 || v.FileMajorPart == 10 && v.FileMinorPart >= 52; }

        // A fresh name each time, so an older results tab keeps its own list. Lists older than a week are cleared out.
        public static string NewListFile()
        {
            string folder = Path.Combine(Path.GetTempPath(), "FoundFootage");
            Directory.CreateDirectory(folder);
            foreach (string old in Directory.GetFiles(folder, "Results *.txt"))
                if (File.GetLastWriteTime(old) < DateTime.Now.AddDays(-7)) try { File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return Path.Combine(folder, "Results " + DateTime.Now.ToString("yyyy-MM-dd HHmmss fff") + ".txt");
        }

        // Returns null if it worked, otherwise what went wrong.
        public static string Show(string exe, string listFile)
        {
            IntPtr h = FindWindow("TTOTAL_CMD", null);
            if (h != IntPtr.Zero) return SendTo(h, listFile);
            // "New tab" (/T) must not be used here: it stops the list from loading while Total Commander is starting.
            try { Process.Start(new ProcessStartInfo(exe, "\"LOADLIST:" + listFile + "\"") { UseShellExecute = false }); return null; }
            catch (Win32Exception ex) { return "Total Commander didn't open: " + ex.Message; }
        }

        public static string SendTo(IntPtr h, string listFile)
        {
            if (!IsWindowEnabled(h)) return "Total Commander is waiting on a box that's open. Close that, then try again.";
            // Documented by Total Commander: id "CD", then left path, return, right path, zero, and the flags S (active side) and T (new tab).
            var bytes = new List<byte> { 0xEF, 0xBB, 0xBF };
            bytes.AddRange(Encoding.UTF8.GetBytes("LOADLIST:" + listFile + "\r\0ST\0"));
            IntPtr mem = Marshal.AllocHGlobal(bytes.Count), answer;
            try
            {
                Marshal.Copy(bytes.ToArray(), 0, mem, bytes.Count);
                var cd = new CopyData { Id = (IntPtr)('C' + 256 * 'D'), Size = bytes.Count, Data = mem };
                if (SendMessageTimeout(h, 0x4A, IntPtr.Zero, ref cd, 2, 20000, out answer) == IntPtr.Zero)
                    return Marshal.GetLastWin32Error() == 5 ? "Total Commander is running as administrator, so Windows won't let it take the list." : "Total Commander didn't answer. It may be busy.";
            }
            finally { Marshal.FreeHGlobal(mem); }
            if (IsIconic(h)) ShowWindow(h, 9);
            SetForegroundWindow(h);
            return null;
        }
    }
}
