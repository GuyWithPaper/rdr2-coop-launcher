// RDR2CoopLauncherSetup.exe: the launcher's installer, one file to hand to a friend. It carries the
// launcher inside it, puts it in the user's own programs folder with Start menu and desktop shortcuts and
// an entry in Windows' list of apps (Installed.cs), and opens it. No questions and no administrator
// rights; the launcher then keeps itself up to date (Updater.cs) and sets the game up (Setup.cs).
// --no-launch installs without opening the launcher and without a message box: a failure goes to
// %TEMP%\rdr2coop-launcher-setup.log and the exit code is 1.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace CoopLauncher
{
    static class Installer
    {
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                Installed.Install(Carried());
                if (!args.Contains("--no-launch")) Process.Start(new ProcessStartInfo(Installed.Exe) { UseShellExecute = true, WorkingDirectory = Installed.Folder });
                return 0;
            }
            catch (Exception e)
            {
                if (args.Contains("--no-launch"))
                {
                    try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "rdr2coop-launcher-setup.log"), e.ToString()); } catch (Exception) { }
                    return 1;
                }
                MessageBox.Show("The launcher couldn't be installed.\n\n" + e.Message + "\n\nClose the launcher if it's open, then run this again.",
                                Installed.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
        }

        // The launcher's exe, built into this one (Installer.csproj: EmbeddedResource).
        static byte[] Carried()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(Installed.ExeName) ?? throw new Exception("This installer has no launcher inside it."))
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }
    }
}
