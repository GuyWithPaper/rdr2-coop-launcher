// Everything the game folder needs before co-op can run, done by the launcher itself so the player
// isn't sent off to do it: ScriptHookRDR2 (the one file the mod's own installer was tested with,
// checked by its SHA-256), the co-op mod (this group's own build: see ModBuild below), ScriptHookRDRDotNet.asi out of the way, the scripts
// folder made writable for the player, and for a host the Windows Firewall rule. The steps follow
// tools/WinSetup/RDR2CoopSetup.cs and src/Mod/Updater.cs.
// A game under Program Files can't be written to without administrator rights: then the launcher
// starts itself once more through Windows' permission prompt (Elevated below) and that copy does the work.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using RDR2Coop.Net;

namespace CoopLauncher
{
    /// <summary>What one game folder still needs.</summary>
    sealed class Plan
    {
        public bool ScriptHook, Mod, DotNetHook, OldCopy, Rights, Firewall;
        /// <summary>With Mod: only the mod's own dll is behind (the loader and runtime under it are the right ones).</summary>
        public bool LightMod;
        /// <summary>The mod's folder (RDR2Coop\) can't be written to as this user.</summary>
        public bool ModFolderLocked;
        /// <summary>The game folder itself can't be written to as this user.</summary>
        public bool Locked;
        public bool Files => ScriptHook || Mod || DotNetHook || OldCopy;
        public bool Any => Files || Rights || Firewall;
        bool WholeFolder => ScriptHook || DotNetHook || OldCopy || (Mod && !LightMod);
        public bool NeedsAdmin => Rights || Firewall || (WholeFolder && Locked) || (Mod && LightMod && ModFolderLocked);
    }

    static class Setup
    {
        const string ShrUrl = "https://www.dev-c.com/files/ScriptHookRDR2_1.0.1491.17.zip";
        const string ShrPage = "https://www.dev-c.com/rdr2/scripthookrdr2/";
        const string ShrSha256 = "a3be69dcd33e6cffe316d7c17ee5c4f7fcedf0c7b7fa8cf68177398e6594c39f";   // runs inside the game: only the tested file
        const string Releases = "https://github.com/BigCheeseThe3st/rdr2-coop/releases";   // the mod's official releases
        const string Custom = "https://github.com/GuyWithPaper/rdr2-coop-launcher/releases/download/mod";   // this group's build of the mod
        const string MarkFile = "custom-build.txt";   // in RDR2Coop\: which build the launcher put there
        const string FirewallRule = "RDR2 Co-op server";
        const string Top = "RDR2-Coop/";   // the top folder in the mod's zip
        const int MaxZip = 120 << 20;

        // ---------------------------------------------------------------- which mod

        /// <summary>The co-op mod this launcher installs: the group's own build of RDR2Coop.dll (release-mod.ps1 publishes it
        /// with mod.txt: the official release it sits on, the build's name, the dll's SHA-256). The loader, the .NET runtime
        /// and the rest come from that official release's zip, checked against the mod's release key as the mod's own
        /// updater does; the group's dll then replaces the official one. Everyone in a session needs the same build, so
        /// every launcher moves its game to the published one before it starts the game.</summary>
        public sealed class ModBuild
        {
            public string Base, Id, Sha;
            public string Mark => Base + " " + Id;
        }

        static ModBuild _wanted;

        public static ModBuild Wanted()
        {
            if (_wanted != null) return _wanted;
            var lines = Encoding.UTF8.GetString(Get(Custom + "/mod.txt", 4096, null, null)).Replace("\r", "").Split('\n').Select(l => l.Trim()).ToArray();
            bool Plain(string s) => s.Length > 0 && s.Length <= 40 && s.All(c => char.IsLetterOrDigit(c) || c == '.' || c == '-');   // they go into addresses and a file
            if (lines.Length < 3 || !Plain(lines[0]) || !Plain(lines[1]) || lines[2].Length != 64 || !lines[2].All(Uri.IsHexDigit))
                throw new Exception("The co-op mod's build list couldn't be read. Try again in a minute.");
            return _wanted = new ModBuild { Base = lines[0], Id = lines[1], Sha = lines[2].ToLowerInvariant() };
        }

        /// <summary>The build the launcher last installed in this game ("base id"), or null: none, or a mod put there by other means.</summary>
        public static string InstalledMark(string game)
        {
            try { string f = Path.Combine(game, "RDR2Coop", MarkFile); return File.Exists(f) ? File.ReadAllText(f).Trim() : null; }
            catch (Exception) { return null; }
        }

        // ---------------------------------------------------------------- what's needed

        public static Plan Check(Install i, bool hosting, string port)
        {
            string scripts = Path.Combine(i.Game, "scripts"), folder = Path.Combine(i.Game, "RDR2Coop");
            ModBuild want = null;
            try { want = Wanted(); } catch (Exception) { }   // no internet: a game that has the mod plays with what it has
            string have = InstalledMark(i.Game);
            bool mod = !i.HasMod || (want != null && have != want.Mark);
            return new Plan
            {
                ScriptHook = !i.HasScriptHook,
                Mod = mod,
                LightMod = mod && i.HasMod && want != null && have != null && have.StartsWith(want.Base + " "),
                ModFolderLocked = Directory.Exists(folder) && !CanWrite(folder),
                DotNetHook = i.HasDotNetHook,
                OldCopy = File.Exists(Path.Combine(scripts, "RDR2Coop.dll")),
                Locked = !CanWrite(i.Game),
                Rights = !Directory.Exists(scripts) ? !CanWrite(i.Game) : !CanWrite(scripts),
                Firewall = hosting && !FirewallOpen(port),
            };
        }

        public static bool GameRunning() => Process.GetProcessesByName("RDR2").Length > 0;

        static bool CanWrite(string folder)
        {
            try
            {
                string probe = Path.Combine(folder, ".coop-launcher-" + Guid.NewGuid().ToString("N"));
                File.WriteAllBytes(probe, new byte[0]);
                File.Delete(probe);
                return true;
            }
            catch (Exception) { return false; }
        }

        // ---------------------------------------------------------------- doing it

        /// <summary>Does every step of the plan; say() gets a line for the player as it goes. Throws with a
        /// message for the player when a step can't be done. 'user' is the player's SID (for the scripts folder).</summary>
        public static void Run(Install i, Plan plan, string port, string user, Action<string> say)
        {
            if (plan.Files && GameRunning()) throw new Exception("Close the game first: its files can't be changed while it runs.");
            string scripts = Path.Combine(i.Game, "scripts");
            if (plan.ScriptHook) InstallScriptHook(i.Game, say);
            if (plan.Mod) InstallMod(i.Game, plan.LightMod, say);
            Directory.CreateDirectory(scripts);
            if (plan.OldCopy) File.Delete(Path.Combine(scripts, "RDR2Coop.dll"));   // the ScriptHookRDR2DotNet build: two copies would both join and fight
            if (plan.DotNetHook)
            {
                say("Switching ScriptHookRDRDotNet off (the mod runs those scripts itself)");
                string shdn = Path.Combine(i.Game, "ScriptHookRDRDotNet.asi");
                File.Delete(shdn + ".off");
                File.Move(shdn, shdn + ".off");
            }
            if (plan.Rights && user != null)
            {
                // The player's settings and the mod's log live in scripts\, and the mod updates itself in RDR2Coop\:
                // under Program Files neither can be written without this.
                say("Letting you save settings in the game folder");
                foreach (var folder in new[] { scripts, Path.Combine(i.Game, "RDR2Coop") })
                    if (Directory.Exists(folder)) Tool("icacls", "\"" + folder + "\" /grant \"*" + user + ":(OI)(CI)M\" /T /C /Q");
            }
            if (plan.Firewall)
            {
                say("Letting friends through Windows Firewall");
                Tool("netsh", "advfirewall firewall delete rule name=\"" + FirewallRule + "\"");
                if (!Tool("netsh", "advfirewall firewall add rule name=\"" + FirewallRule + "\" dir=in action=allow protocol=UDP localport=" + port +
                                   " program=\"" + Path.Combine(i.Game, "RDR2.exe") + "\" profile=any"))
                    say("Windows Firewall wasn't changed: allow RDR2 when Windows asks");
            }
        }

        static void InstallScriptHook(string game, Action<string> say)
        {
            string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "rdr2-coop");
            Directory.CreateDirectory(cache);
            string zip = Path.Combine(cache, "ScriptHookRDR2_1.0.1491.17.zip");
            if (!File.Exists(zip) || Sha256(File.ReadAllBytes(zip)) != ShrSha256)
            {
                byte[] data = Get(ShrUrl, 20 << 20, done => say("Downloading ScriptHookRDR2" + Size(done)), ShrPage);
                if (Sha256(data) != ShrSha256)
                    throw new Exception("The ScriptHookRDR2 download isn't the file the mod was tested with, so it wasn't installed. Get it from " + ShrPage);
                File.WriteAllBytes(zip, data);
            }
            say("Installing ScriptHookRDR2");
            using (var z = ZipFile.OpenRead(zip))
                foreach (var name in new[] { "bin/ScriptHookRDR2.dll", "bin/dinput8.dll" })
                    (z.GetEntry(name) ?? throw new Exception("ScriptHookRDR2's zip has no " + name)).ExtractToFile(Path.Combine(game, Path.GetFileName(name)), true);
        }

        // light: the official release under the build is already there, only the group's dll is fetched.
        static void InstallMod(string game, bool light, Action<string> say)
        {
            say("Looking up the co-op mod");
            var want = Wanted();
            if (!light)
            {
                string v = want.Base, url = Releases + "/download/v" + v + "/RDR2-Coop-" + v + ".zip";
                byte[] sig = Get(url + ".sig", 4096, null, null);
                byte[] zip = Get(url, MaxZip, done => say("Downloading co-op mod " + v + Size(done)), null);
                if (!UpdateCheck.Verify(zip, sig, UpdateCheck.ReleaseKey))
                    throw new Exception("The co-op mod download isn't signed with the mod's release key, so it wasn't installed.");
                say("Installing co-op mod " + v);
                UnpackMod(zip, game);
            }
            byte[] dll = Get(Custom + "/RDR2Coop.dll", 20 << 20, done => say("Downloading your group's co-op build " + want.Id), null);
            if (Sha256(dll) != want.Sha) throw new Exception("The co-op build download doesn't match its checksum, so it wasn't installed. Try again in a minute.");
            say("Installing your group's co-op build " + want.Id);
            string folder = Path.Combine(game, "RDR2Coop"), to = Path.Combine(folder, "RDR2Coop.dll");
            File.WriteAllBytes(to + ".new", dll);
            if (File.Exists(to)) File.Replace(to + ".new", to, null); else File.Move(to + ".new", to);
            File.WriteAllText(Path.Combine(folder, MarkFile), want.Mark);
        }

        /// <summary>The mod's zip into the game folder: RDR2Coop\ (cleared first, its backup\ kept), RDR2Coop.asi last so the
        /// loader never starts beside half a folder, and scripts\RDR2Coop.ini only when the player has none.</summary>
        public static void UnpackMod(byte[] zip, string game)
        {
            string root = Path.GetFullPath(game).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            using (var z = new ZipArchive(new MemoryStream(zip)))
            {
                var asi = z.GetEntry(Top + "RDR2Coop.asi") ?? throw new Exception("The mod's zip has no RDR2Coop.asi.");
                string folder = Path.Combine(root, "RDR2Coop");
                if (Directory.Exists(folder))
                {
                    foreach (var d in Directory.GetDirectories(folder))
                        if (!string.Equals(Path.GetFileName(d), "backup", StringComparison.OrdinalIgnoreCase)) Directory.Delete(d, true);
                    foreach (var f in Directory.GetFiles(folder)) File.Delete(f);
                }
                foreach (var e in z.Entries)
                    if (e.FullName.StartsWith(Top + "RDR2Coop/", StringComparison.Ordinal) && !e.FullName.EndsWith("/")) Extract(e, root, e.FullName.Substring(Top.Length));
                string ini = Path.Combine(root, "scripts", "RDR2Coop.ini");
                var theirs = z.GetEntry(Top + "scripts/RDR2Coop.ini");
                if (theirs != null && (!File.Exists(ini) || !File.ReadAllText(ini).Contains("Server="))) Extract(theirs, root, "scripts/RDR2Coop.ini");
                Extract(asi, root, "RDR2Coop.asi");
            }
        }

        static void Extract(ZipArchiveEntry e, string root, string rel)
        {
            string to = Path.GetFullPath(Path.Combine(root, rel));
            if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new Exception("A path outside the game folder in the zip: " + e.FullName);
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            using (var s = e.Open())
            using (var f = File.Create(to + ".new")) s.CopyTo(f);
            if (File.Exists(to)) File.Replace(to + ".new", to, null); else File.Move(to + ".new", to);
        }

        // ---------------------------------------------------------------- the firewall

        static bool FirewallOpen(string port)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo("netsh", "advfirewall firewall show rule name=\"" + FirewallRule + "\"")
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
                string text = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                return p.ExitCode == 0 && text.Contains(port);
            }
            catch (Exception) { return true; }   // can't tell: don't ask for administrator rights over it
        }

        static bool Tool(string exe, string args)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
                p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                return p.ExitCode == 0;
            }
            catch (Exception) { return false; }
        }

        // ---------------------------------------------------------------- with administrator rights

        /// <summary>Starts this exe again through Windows' permission prompt to carry out the plan; the lines it says land in
        /// 'status' (the last one "OK" or "FAIL: why"). Null when the player said no to the prompt.</summary>
        public static Process StartElevated(Install i, Plan plan, string port, string status)
        {
            var steps = new List<string>();
            if (plan.ScriptHook) steps.Add("hook");
            if (plan.Mod) steps.Add("mod");
            if (plan.LightMod) steps.Add("light");
            if (plan.DotNetHook) steps.Add("dotnet");
            if (plan.OldCopy) steps.Add("old");
            if (plan.Rights) steps.Add("rights");
            if (plan.Firewall) steps.Add("firewall");
            string args = string.Join(" ", new[] { "--setup", i.Game.TrimEnd('\\'), string.Join(",", steps), port, WindowsIdentity.GetCurrent().User.Value, status }
                                           .Select(a => "\"" + a + "\""));
            try
            {
                return Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, args) { UseShellExecute = true, Verb = "runas" });
            }
            catch (Win32Exception) { return null; }   // "No" at the prompt
        }

        /// <summary>The elevated copy: --setup game steps port user status.</summary>
        public static int Elevated(string[] a)
        {
            string status = a[5];
            void Say(string line) { try { File.AppendAllText(status, line + "\n"); } catch (Exception) { } }
            try
            {
                var steps = a[2].Split(',');
                var plan = new Plan { ScriptHook = steps.Contains("hook"), Mod = steps.Contains("mod"), LightMod = steps.Contains("light"), DotNetHook = steps.Contains("dotnet"),
                                      OldCopy = steps.Contains("old"), Rights = steps.Contains("rights"), Firewall = steps.Contains("firewall") };
                Run(new Install(a[1]), plan, a[3], a[4], Say);
                Say("OK");
                return 0;
            }
            catch (Exception e) { Say("FAIL: " + e.Message); return 1; }
        }

        // ---------------------------------------------------------------- downloads

        static byte[] Get(string url, int max, Action<long> progress, string referer)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = req.ReadWriteTimeout = 30000;
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) RDR2CoopLauncher";
            if (referer != null) req.Referer = referer;
            try
            {
                using (var resp = req.GetResponse())
                using (var s = resp.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    var buf = new byte[81920];
                    long said = -1;
                    for (int n; (n = s.Read(buf, 0, buf.Length)) > 0;)
                    {
                        ms.Write(buf, 0, n);
                        if (ms.Length > max) throw new Exception("The download from " + new Uri(url).Host + " is bigger than it should be, so it was stopped.");
                        if (progress != null && ms.Length >> 20 != said) progress(said = ms.Length >> 20);
                    }
                    return ms.ToArray();
                }
            }
            catch (WebException e) { throw new Exception("Couldn't download from " + new Uri(url).Host + " (" + e.Message + "). Check your internet connection and try again."); }
        }

        static string Size(long megabytes) => megabytes > 0 ? ", " + megabytes + " MB" : "";

        static string Sha256(byte[] data)
        {
            using (var sha = SHA256.Create()) return string.Concat(sha.ComputeHash(data).Select(b => b.ToString("x2")));
        }
    }
}
