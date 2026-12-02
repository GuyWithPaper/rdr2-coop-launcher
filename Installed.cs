// Where the launcher lives once installed, and putting it there or taking it away again. Used by the
// installer (installer/Installer.cs puts the exe in place) and by the launcher itself (--uninstall, which
// is what Windows' "Installed apps" list runs). Everything is per user: no administrator rights, nothing
// outside the user's own folders and registry. The game and the co-op mod are never touched here.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace CoopLauncher
{
    static class Installed
    {
        public const string Name = "RDR2 Co-op Launcher", ExeName = "RDR2CoopLauncher.exe";
        const string ShortcutName = "RDR2 Co-op.lnk";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\RDR2CoopLauncher";

        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name);
        public static string Exe => Path.Combine(Folder, ExeName);
        static string StartLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ShortcutName);
        static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName);

        /// <summary>The exe into its folder, shortcuts in the Start menu and on the desktop, and an entry in Windows' list of apps.</summary>
        public static void Install(byte[] exe)
        {
            Directory.CreateDirectory(Folder);
            string aside = SetAside(Exe);
            try { File.WriteAllBytes(Exe, exe); }
            catch (Exception) { if (aside != null && !File.Exists(Exe)) File.Move(aside, Exe); throw; }
            ClearAside(Exe);

            Shortcut(StartLink);
            Shortcut(DesktopLink);
            using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", Name);
                k.SetValue("DisplayVersion", FileVersionInfo.GetVersionInfo(Exe).ProductVersion ?? "");
                k.SetValue("Publisher", Name);
                k.SetValue("DisplayIcon", Exe);
                k.SetValue("InstallLocation", Folder);
                k.SetValue("UninstallString", "\"" + Exe + "\" --uninstall");
                k.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        /// <summary>Shortcuts, the apps-list entry and the launcher's folder go (the folder a moment after this exe has closed).</summary>
        public static void Uninstall()
        {
            foreach (var link in new[] { StartLink, DesktopLink })
                try { File.Delete(link); } catch (Exception) { }
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            string mine = Process.GetCurrentProcess().MainModule.FileName;
            if (!string.Equals(Path.GetFullPath(mine), Path.GetFullPath(Exe), StringComparison.OrdinalIgnoreCase)) return;   // run from somewhere else: its own file stays
            Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + Folder + "\"")
                { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() });
        }

        /// <summary>Moves an exe out of the way so a new one can take its name: an open exe can't be overwritten but can be
        /// renamed. Returns where it went (exe.old, or exe.old1.. when an earlier one is still open), null when there was none.</summary>
        public static string SetAside(string exe)
        {
            if (!File.Exists(exe)) return null;
            ClearAside(exe);
            for (int n = 0; ; n++)
            {
                string aside = exe + ".old" + (n == 0 ? "" : n.ToString());
                if (File.Exists(aside)) continue;   // still open somewhere: the next name
                File.Move(exe, aside);
                return aside;
            }
        }

        /// <summary>Deletes the exes set aside earlier; one that is still open stays until the next time.</summary>
        public static void ClearAside(string exe)
        {
            try
            {
                foreach (var f in Directory.GetFiles(Path.GetDirectoryName(exe), Path.GetFileName(exe) + ".old*"))
                    try { File.Delete(f); } catch (Exception) { }
            }
            catch (Exception) { }
        }

        // A .lnk to the installed exe, made the way Explorer does (no reference to add: the shell object by name).
        static void Shortcut(string path)
        {
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            object link = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
            void Set(string name, object value) => link.GetType().InvokeMember(name, BindingFlags.SetProperty, null, link, new[] { value });
            Set("TargetPath", Exe);
            Set("WorkingDirectory", Folder);
            Set("IconLocation", Exe + ",0");
            Set("Description", "Play Red Dead Redemption 2's story with friends");
            link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }
    }
}
