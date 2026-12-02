// Everything the launcher knows about the game on this PC, with no window: where RDR2 is,
// what of the mod is in it, the co-op settings in scripts\RDR2Coop.ini, and how to start it.
// Finding the game follows tools/WinSetup/RDR2CoopSetup.cs (GPL-3.0, like the rest of the repo).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RDR2Coop.Net;

namespace CoopLauncher
{
    /// <summary>The co-op settings the launcher shows: the [Coop] keys it reads and writes.</summary>
    sealed class Settings
    {
        public string Name = "Player", Server = "", Port = "27460", Password = "", RoomName = "";
        public bool Host, Public, Upnp = true;

        static bool Yes(string v) => v.StartsWith("y", StringComparison.OrdinalIgnoreCase);

        public static Settings Load(string iniPath)
        {
            var ini = Ini.Load(iniPath);
            var s = new Settings
            {
                Name = ini.Get("Coop", "Name", "Player"),
                Server = ini.Get("Coop", "Server", ""),
                Port = ini.Get("Coop", "Port", "27460"),
                Password = ini.Get("Coop", "Password", ""),
                RoomName = ini.Get("Coop", "RoomName", ""),
                Host = Yes(ini.Get("Coop", "RunServer", "No")),
                Public = Yes(ini.Get("Coop", "Public", "No")),
                Upnp = Yes(ini.Get("Coop", "UPnP", "Yes")),
            };
            if (s.Host) s.Server = "";   // a host's Server= is its own PC, nothing to show
            return s;
        }

        /// <summary>What's wrong with these settings, in words for the player, and which one ("Name", "Port",
        /// "Password", "Server"); null when they can be saved.</summary>
        public string Problem(out string field)
        {
            field = null;
            if (Name.Trim().Length == 0) { field = "Name"; return "Type your name first."; }
            if (!Host && Server.Trim().Length == 0) { field = "Server"; return "Type your host's address. They see it in their game when they press F10."; }
            if (Password.Trim().Length == 0) { field = "Password"; return Host ? "Choose a password. Your friends type the same one to join." : "Type the game's password. Your host chose it."; }
            if (!int.TryParse(Port.Trim(), out int port) || port < 1024 || port > 65535) { field = "Port"; return "The port is a number from 1024 to 65535. It's 27460 unless your host changed it."; }
            return null;
        }

        /// <summary>The [Coop] lines these settings become: the same keys the in-game menu writes.</summary>
        public Dictionary<string, string> ToCoop()
        {
            string port = Port.Trim(), password = Password.Trim();
            // UpdateCheck=No: the mod's own updater would put the official build back over the group's (Setup.cs keeps it current instead).
            var d = new Dictionary<string, string> { { "Name", Name.Trim() }, { "Port", port }, { "Password", password }, { "UpdateCheck", "No" } };
            if (Host)
            {
                d["RunServer"] = "Yes"; d["Server"] = "127.0.0.1"; d["HostPassword"] = password; d["HostPort"] = port;
                d["Public"] = Public ? "Yes" : "No"; d["UPnP"] = Upnp ? "Yes" : "No"; d["RoomName"] = RoomName.Trim();
            }
            else { d["RunServer"] = "No"; d["Server"] = Server.Trim(); }
            return d;
        }

        public void Save(string iniPath)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(iniPath));
            Ini.SetCoop(iniPath, ToCoop());
            // The released mod asks in game whether to send its logs to its developer when this is empty: answered No
            // here, so the question never comes up. A Yes or No already there (the co-op menu's switch) is kept.
            if (Ini.Load(iniPath).Get("Testing", "SendLogs", "").Trim().Length == 0)
                Ini.Set(iniPath, "Testing", new Dictionary<string, string> { { "SendLogs", "No" } });
        }
    }

    /// <summary>What's installed in one game folder.</summary>
    sealed class Install
    {
        public readonly string Game;
        public Install(string game) { Game = game; }

        string In(params string[] parts) => Path.Combine(new[] { Game }.Concat(parts).ToArray());

        public string IniPath => In("scripts", "RDR2Coop.ini");
        public string LogPath => In("scripts", "RDR2Coop.log");
        public bool HasGame => File.Exists(In("RDR2.exe"));
        public bool HasScriptHook => File.Exists(In("dinput8.dll")) && File.Exists(In("ScriptHookRDR2.dll"));
        public bool HasMod => File.Exists(In("RDR2Coop.asi")) && File.Exists(In("RDR2Coop", "RDR2Coop.dll"));
        /// <summary>ScriptHookRDR2DotNet beside the mod's own loader: the co-op link is off while it's there (README).</summary>
        public bool HasDotNetHook => File.Exists(In("ScriptHookRDRDotNet.asi"));
        public bool IsSteam => Game.IndexOf(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase) >= 0;
        public bool Ready => HasGame && HasScriptHook && HasMod;

        /// <summary>Starts the game the way its store expects: through Steam, or the game's own launcher exe.</summary>
        public void Start()
        {
            if (IsSteam) { Process.Start(new ProcessStartInfo("steam://rungameid/1174180") { UseShellExecute = true }); return; }
            string exe = File.Exists(In("PlayRDR2.exe")) ? In("PlayRDR2.exe") : In("RDR2.exe");
            Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Game, UseShellExecute = true });
        }
    }

    static class Games
    {
        const string RememberedIn = "RDR2CoopLauncher";

        /// <summary>Every RDR2 on this PC: Steam libraries, Rockstar Games Launcher, Epic, and the folder picked last time.</summary>
        public static List<string> Find()
        {
            var dirs = new List<string>();
            foreach (var steam in new[] { Reg(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath"),
                                          Reg(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath") })
            {
                if (steam == null) continue;
                dirs.Add(steam);
                string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                        dirs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            }
            var found = dirs.Select(d => Path.Combine(d, "steamapps", "common", "Red Dead Redemption 2")).ToList();
            found.Add(Reg(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Rockstar Games\Red Dead Redemption 2", "InstallFolder"));
            string epic = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
            if (Directory.Exists(epic))
                foreach (var item in Directory.GetFiles(epic, "*.item"))
                {
                    string text = File.ReadAllText(item);
                    var m = Regex.Match(text, "\"InstallLocation\"\\s*:\\s*\"([^\"]+)\"");
                    if (m.Success && text.Contains("Red Dead Redemption 2")) found.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
                }
            found.Insert(0, Remembered());
            return found.Where(d => !string.IsNullOrWhiteSpace(d)).Select(Clean).Where(d => File.Exists(Path.Combine(d, "RDR2.exe")))
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        static string Clean(string d)
        {
            try { return Path.GetFullPath(d).TrimEnd('\\'); } catch (Exception) { return d; }
        }

        static string Reg(string key, string value)
        {
            try { return Registry.GetValue(key, value, null) as string; } catch (Exception) { return null; }
        }

        static string RememberFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), RememberedIn, "game.txt");

        static string Remembered()
        {
            try { return File.Exists(RememberFile) ? File.ReadAllText(RememberFile).Trim() : null; } catch (Exception) { return null; }
        }

        /// <summary>The folder the player picked, for next time.</summary>
        public static void Remember(string game)
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(RememberFile)); File.WriteAllText(RememberFile, game); } catch (Exception) { }
        }
    }
}
