// The launcher keeps itself current: every time it opens it reads the newest release's latest.txt from
// this project's GitHub page (the version on line one, the exe's SHA-256 on line two; release.ps1 writes
// it), and when that version is newer it downloads the release's RDR2CoopLauncher.exe, checks it against
// the SHA-256 and puts it in this exe's place. A running exe can't be overwritten on Windows but can be
// renamed, so the old one becomes RDR2CoopLauncher.exe.old and is deleted at the next start.
// What is trusted here is GitHub over HTTPS and whoever can publish releases on this project; the SHA-256
// only catches a damaged download. No network, no release yet, or a folder that can't be written to:
// the launcher carries on as it is.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace CoopLauncher
{
    static class Updater
    {
        const string Releases = "https://github.com/GuyWithPaper/rdr2-coop-launcher/releases";
        const string Asset = "RDR2CoopLauncher.exe";
        const int MaxExe = 30 << 20;

        static string Exe => Process.GetCurrentProcess().MainModule.FileName;

        /// <summary>This build's version (Launcher.csproj's Version), as major.minor.patch.</summary>
        public static Version Current
        {
            get { var v = Assembly.GetExecutingAssembly().GetName().Version; return new Version(v.Major, v.Minor, Math.Max(v.Build, 0)); }
        }

        /// <summary>The exe an earlier update left behind.</summary>
        public static void CleanUp()
        {
            try { File.Delete(Exe + ".old"); File.Delete(Exe + ".new"); } catch (Exception) { }
        }

        /// <summary>Installs the newest release over this exe when it is newer. Returns its version, or null when
        /// there is nothing newer. Throws when the update couldn't be read, checked or put in place.</summary>
        public static string Update()
        {
            var lines = Encoding.UTF8.GetString(Get(Releases + "/latest/download/latest.txt", 4096, 8000)).Replace("\r", "").Split('\n');
            string text = lines[0].Trim(), sha = lines.Length > 1 ? lines[1].Trim().ToLowerInvariant() : "";
            // The version goes into a download address: figures and dots only.
            if (text.Length == 0 || text.Length > 20 || !text.All(c => char.IsDigit(c) || c == '.') || !Version.TryParse(text, out Version found))
                throw new Exception("latest.txt isn't understood");
            if (new Version(found.Major, found.Minor, Math.Max(found.Build, 0)) <= Current) return null;

            byte[] exe = Get(Releases + "/download/v" + text + "/" + Asset, MaxExe, 60000);
            string got;
            using (var h = SHA256.Create()) got = string.Concat(h.ComputeHash(exe).Select(b => b.ToString("x2")));
            if (sha.Length != 64 || got != sha) throw new Exception("the download doesn't match the release's checksum");

            string mine = Exe;
            File.WriteAllBytes(mine + ".new", exe);
            File.Delete(mine + ".old");
            File.Move(mine, mine + ".old");
            try { File.Move(mine + ".new", mine); }
            catch (Exception) { File.Move(mine + ".old", mine); throw; }   // back as it was
            return text;
        }

        /// <summary>Opens the exe now in place (the new one after Update).</summary>
        public static void Restart() => Process.Start(new ProcessStartInfo(Exe) { UseShellExecute = true });

        static byte[] Get(string url, int max, int timeoutMs)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "RDR2CoopLauncher/" + Current;
            using (var resp = req.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var ms = new MemoryStream())
            {
                var buf = new byte[81920];
                for (int n; (n = s.Read(buf, 0, buf.Length)) > 0;)
                {
                    ms.Write(buf, 0, n);
                    if (ms.Length > max) throw new IOException("download too large");
                }
                return ms.ToArray();
            }
        }
    }
}
