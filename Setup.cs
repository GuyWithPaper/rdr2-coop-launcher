// Everything the game folder needs before co-op can run, done by the launcher itself so the player
// isn't sent off to do it: ScriptHookRDR2 (the one file the mod's own installer was tested with,
// checked by its SHA-256), the co-op mod (the newest release's zip, checked against the mod's release
// key exactly as the mod's own updater does), ScriptHookRDRDotNet.asi out of the way, the scripts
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
        /// <summary>The game folder itself can't be written to as this user.</summary>
        public bool Locked;
        public bool Files => ScriptHook || Mod || DotNetHook || OldCopy;
        public bool Any => Files || Rights || Firewall;
        public bool NeedsAdmin => Rights || Firewall || (Files && Locked);
    }

    static class Setup
    {
        const string ShrUrl = "https://www.dev-c.com/files/ScriptHookRDR2_1.0.1491.17.zip";
        const string ShrPage = "https://www.dev-c.com/rdr2/scripthookrdr2/";
        const string ShrSha256 = "a3be69dcd33e6cffe316d7c17ee5c4f7fcedf0c7b7fa8cf68177398e6594c39f";   // runs inside the game: only the tested file
        const string Releases = "https://github.com/BigCheeseThe3st/rdr2-coop/releases";
        const string FirewallRule = "RDR2 Co-op server";
        const string Top = "RDR2-Coop/";   // the top folder in the mod's zip
        const int MaxZip = 120 << 20;

        // ---------------------------------------------------------------- what's needed

        public static Plan Check(Install i, bool hosting, string port)
        {
            string scripts = Path.Combine(i.Game, "scripts");
            return new Plan
            {
                ScriptHook = !i.HasScriptHook,
                Mod = !i.HasMod,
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
            if (plan.Mod) InstallMod(i.Game, say);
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

        static void InstallMod(string game, Action<string> say)
        {
            say("Looking up the newest co-op mod");
            string latest = Encoding.UTF8.GetString(Get(Releases + "/latest/download/latest.txt", 1 << 16, null, null));
            if (!UpdateCheck.Parse(latest, out string v, out _, out _)) throw new Exception("The mod's release page couldn't be read. Try again in a minute.");
            string url = Releases + "/download/v" + v + "/RDR2-Coop-" + v + ".zip";
            byte[] sig = Get(url + ".sig", 4096, null, null);
            byte[] zip = Get(url, MaxZip, done => say("Downloading co-op mod " + v + Size(done)), null);
            if (!UpdateCheck.Verify(zip, sig, UpdateCheck.ReleaseKey))
                throw new Exception("The co-op mod download isn't signed with the mod's release key, so it wasn't installed.");
            say("Installing co-op mod " + v);
            UnpackMod(zip, game);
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
                var plan = new Plan { ScriptHook = steps.Contains("hook"), Mod = steps.Contains("mod"), DotNetHook = steps.Contains("dotnet"),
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
