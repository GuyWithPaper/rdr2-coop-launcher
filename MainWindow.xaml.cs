// The launcher's one window (MainWindow.xaml draws it): what's in the game folder on the left, who you
// are and whether you host or join on the right, and one button that does the next useful thing.
// Whatever the game folder still needs (the mod, ScriptHookRDR2, permissions, the firewall rule: Setup.cs)
// the launcher does itself when that button is pressed; the player is only asked for what it can't know:
// their name, the password, and a host's address. It writes the same [Coop] lines the in-game F10 menu does.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace CoopLauncher
{
    public partial class MainWindow : Window
    {
        const string ModPage = "https://github.com/BigCheeseThe3st/rdr2-coop/releases";
        const string Tick = "IconCheck", Alert = "IconWarning", PlayGlyph = "IconPlay", GetGlyph = "IconDownload", FindGlyph = "IconFolder", Eye = "IconEye", EyeOff = "IconEyeOff";   // the icon geometries in MainWindow.xaml

        enum Next { FindGame, Setup, Play }

        Install _install;
        Next _next;
        bool _shown;   // the password in plain text
        bool _busy;    // setting the game folder up: one thing at a time
        bool _touched; // the player has clicked or typed: no restarting under their hands
        /// <summary>No movement: Windows' "show animations" is off, or the window is only being drawn to a picture.</summary>
        bool _still = !SystemParameters.ClientAreaAnimation;

        public MainWindow()
        {
            InitializeComponent();
            Minimise.Click += (s, e) => WindowState = WindowState.Minimized;
            CloseWindow.Click += (s, e) => Close();
            ChangeGame.Click += (s, e) => Browse();
            OpenFolder.Click += (s, e) => Open(_install?.Game, "Find the game first.");
            OpenLog.Click += (s, e) => Open(_install?.LogPath, "There's no log yet. The mod writes one when the game runs.");
            HostMode.Checked += (s, e) => ShowMode(true);
            JoinMode.Checked += (s, e) => { ShowMode(true); LookForLanGame(); };
            Reveal.Click += (s, e) => ShowPassword(!_shown);
            Go.Click += (s, e) => { if (_next == Next.FindGame) Browse(); else Proceed(true); };
            Second.Click += (s, e) => { if (_next == Next.Setup) Start(false); else Proceed(false); };
            foreach (var box in new[] { PlayerName, Server, Port, SecretShown, Room })
                box.TextChanged += (s, e) => ((Control)s).Tag = null;   // typing clears the field's error mark
            Secret.PasswordChanged += (s, e) => Secret.Tag = null;
            Loaded += (s, e) => ShowMode(false);   // the slide needs the control's real width
            PreviewMouseDown += (s, e) => _touched = true;
            PreviewKeyDown += (s, e) => _touched = true;
            Title = "RDR2 Co-op " + Updater.Current;

            var games = Games.Find();
            Pick(games.Count > 0 ? games[0] : null);
        }

        Brush Brush(string key) => (Brush)FindResource(key);

        // ---------------------------------------------------------------- the game folder

        void Pick(string game)
        {
            _install = game == null ? null : new Install(game);
            var s = _install == null ? new Settings() : Settings.Load(_install.IniPath);
            PlayerName.Text = s.Name; Server.Text = s.Server; Port.Text = s.Port; Room.Text = s.RoomName;
            Secret.Password = s.Password; SecretShown.Text = s.Password;
            Public.IsChecked = s.Public; Upnp.IsChecked = s.Upnp;
            (s.Host ? HostMode : JoinMode).IsChecked = true;
            foreach (var c in new Control[] { PlayerName, Server, Port, Secret, SecretShown }) c.Tag = null;
            ShowInstall();
            if (_next == Next.FindGame) Say("Point the launcher at your game folder to get going.", Brush("Muted"));
            else if (_next == Next.Setup) Say("One press installs what's missing, then starts the game.", Brush("Muted"));
            else Say(_install.IsSteam ? "The game starts through Steam." : "The game starts with its own launcher.", Brush("Muted"));
        }

        // What's in the game folder (left), and what the main button does about it.
        void ShowInstall()
        {
            StatusRows.Children.Clear();
            if (_install == null)
            {
                Row(false, "Red Dead Redemption 2 wasn't found");
                GamePath.Text = "Pick the folder with RDR2.exe";
                ChangeGame.Content = "Find it";
            }
            else
            {
                string build = Setup.InstalledMark(_install.Game);
                Row(_install.HasMod, !_install.HasMod ? "Co-op mod not installed yet" : build == null ? "Co-op mod installed" : "Co-op mod " + build.Replace(" ", ", build "));
                Row(_install.HasScriptHook, _install.HasScriptHook ? "ScriptHookRDR2 installed" : "ScriptHookRDR2 not installed yet");
                if (_install.HasDotNetHook) Row(false, "ScriptHookRDRDotNet.asi is in the way");
                GamePath.Text = _install.Game; GamePath.ToolTip = _install.Game;
                ChangeGame.Content = "Change";
            }
            OpenFolder.Visibility = _install == null ? Visibility.Collapsed : Visibility.Visible;

            _next = _install == null ? Next.FindGame : _install.Ready && !_install.HasDotNetHook ? Next.Play : Next.Setup;
            GoText.Text = _next == Next.Play ? "Play" : _next == Next.Setup ? "Set up and play" : "Find the game";
            GoGlyph.Tag = FindResource(_next == Next.Play ? PlayGlyph : _next == Next.Setup ? GetGlyph : FindGlyph);
            Second.Content = _next == Next.Setup ? "Start without co-op" : "Save settings";
            Second.Visibility = OpenLog.Visibility = _install == null ? Visibility.Collapsed : Visibility.Visible;
        }

        void Row(bool ok, string text)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 7) };
            row.Children.Add(new ContentControl { Style = (Style)FindResource("Icon"), Tag = FindResource(ok ? Tick : Alert), Width = 16, Height = 16, Foreground = Brush(ok ? "Good" : "Warn"), Margin = new Thickness(0, 0, 9, 0) });
            row.Children.Add(new TextBlock { Text = text, Foreground = Brush("Bone"), FontSize = 13.5 });
            StatusRows.Children.Add(row);
        }

        void Browse()
        {
            if (_busy) return;
            using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "The folder with RDR2.exe", ShowNewFolderButton = false })
            {
                if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                if (!File.Exists(Path.Combine(d.SelectedPath, "RDR2.exe"))) { Say("RDR2.exe isn't in that folder. Pick the one that has it.", Brush("Warn"), Alert); return; }
                Games.Remember(d.SelectedPath);
                Pick(d.SelectedPath);
            }
        }

        // ---------------------------------------------------------------- host or join

        // The lit half slides to the chosen side and that side's fields come up; the other side's go at once.
        void ShowMode(bool move)
        {
            bool host = HostMode.IsChecked == true;
            double to = host ? 0 : Mode.ActualWidth / 2;
            if (!move || _still) { ModeSlide.BeginAnimation(TranslateTransform.XProperty, null); ModeSlide.X = to; }
            else ModeSlide.BeginAnimation(TranslateTransform.XProperty, Glide(to, 220));

            var show = host ? HostPanel : JoinPanel; var hide = host ? JoinPanel : HostPanel;
            hide.BeginAnimation(OpacityProperty, null); hide.Visibility = Visibility.Hidden;
            show.Visibility = Visibility.Visible;
            var rise = (TranslateTransform)show.RenderTransform;
            if (!move || _still) { show.BeginAnimation(OpacityProperty, null); show.Opacity = 1; rise.BeginAnimation(TranslateTransform.YProperty, null); rise.Y = 0; return; }
            show.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            rise.Y = 6; rise.BeginAnimation(TranslateTransform.YProperty, Glide(0, 220));
        }

        // Fast off the mark and a long settle: cubic-bezier(0.23, 1, 0.32, 1).
        static DoubleAnimationUsingKeyFrames Glide(double to, int ms)
        {
            var a = new DoubleAnimationUsingKeyFrames();
            a.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), new KeySpline(0.23, 1, 0.32, 1)));
            return a;
        }

        // Joining with no address typed: a co-op game on the home network is found for the player.
        async void LookForLanGame()
        {
            if (_still || Server.Text.Trim().Length > 0) return;
            int port = int.TryParse(Port.Text.Trim(), out int p) && p >= 1024 && p <= 65535 ? p : 27460;
            var found = await Task.Run(() => Auto.FindLanGame(port));
            if (found == null || _busy || JoinMode.IsChecked != true || Server.Text.Trim().Length > 0) return;
            Server.Text = found.Address;
            Say($"Found \"{found.Name}\" on your network ({found.Players} of {found.Most} playing) and filled in its address.", Brush("Good"), Tick);
        }

        void ShowPassword(bool shown)
        {
            if (shown) SecretShown.Text = Secret.Password; else Secret.Password = SecretShown.Text;
            _shown = shown;
            SecretShown.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            Secret.Visibility = shown ? Visibility.Collapsed : Visibility.Visible;
            RevealGlyph.Tag = FindResource(shown ? EyeOff : Eye);
            Reveal.ToolTip = shown ? "Hide the password" : "Show the password";
            System.Windows.Automation.AutomationProperties.SetName(Reveal, (string)Reveal.ToolTip);
        }

        // ---------------------------------------------------------------- the launcher's own updates

        /// <summary>Every start: the newest release replaces this exe when it is newer (Updater.cs). The new one opens at
        /// once if the player hasn't touched anything yet, else it waits for the next start. Failures only go unsaid:
        /// the launcher works as it is.</summary>
        public async void UpdateSelf()
        {
            Updater.CleanUp();
            string version;
            try { version = await Task.Run(() => Updater.Update()); }
            catch (Exception) { return; }
            if (version == null) return;
            if (!_touched && !_busy)
            {
                try { Updater.Restart(); Close(); return; } catch (Exception) { }
            }
            Say("The launcher updated itself to " + version + ". You'll get it the next time you open it.", Brush("Good"), Tick);
        }

        // ---------------------------------------------------------------- set up, save and play

        Settings Typed() => new Settings { Name = PlayerName.Text, Server = Server.Text, Port = Port.Text, Password = _shown ? SecretShown.Text : Secret.Password,
                                           RoomName = Room.Text, Host = HostMode.IsChecked == true, Public = Public.IsChecked == true, Upnp = Upnp.IsChecked == true };

        // The settings as typed, or null with the field marked and the reason said. An empty port is the usual one.
        Settings Checked()
        {
            if (Port.Text.Trim().Length == 0) Port.Text = "27460";
            var s = Typed();
            string problem = s.Problem(out string field);
            if (problem == null) return s;
            Control at = field == "Name" ? PlayerName : field == "Server" ? Server : field == "Port" ? Port : _shown ? (Control)SecretShown : Secret;
            at.Tag = "error"; at.Focus();
            Say(problem, Brush("Warn"), Alert);
            return null;
        }

        // The main button (start = true) and Save settings: whatever the game folder still needs is done first,
        // without sending the player anywhere, then the settings are written and the game started.
        async void Proceed(bool start)
        {
            if (_busy || _install == null) return;
            var s = Checked();
            if (s == null) return;
            string port = s.Port.Trim();
            Busy(true, start ? "Checking" : "Saving");
            var plan = await Task.Run(() => Setup.Check(_install, s.Host, port));   // asks which mod build the group is on
            if (!start) plan.ScriptHook = plan.Mod = plan.DotNetHook = plan.OldCopy = plan.Firewall = false;   // saving only needs the folder writable
            string failed = null;
            if (plan.Any)
            {
                Busy(true);
                failed = await RunSetup(plan, port);
            }
            Busy(false);
            ShowInstall();
            if (failed != null) { Say(failed, Brush("Warn"), Alert); return; }
            try { s.Save(_install.IniPath); Games.Remember(_install.Game); }
            catch (Exception e) { Say("The settings couldn't be saved: " + e.Message, Brush("Warn"), Alert); return; }
            if (!start) Say("Saved. The game reads these settings when it starts.", Brush("Good"), Tick);
            else if (Setup.GameRunning()) Say("The game is already running. Your settings are saved: press Insert in the game to load them.", Brush("Good"), Tick);
            else Start(true);
        }

        // Carries the plan out: here when this user may write to the game folder, else in a copy of the launcher started
        // through Windows' permission prompt, whose progress is read from a file. Returns why it failed, or null.
        async Task<string> RunSetup(Plan plan, string port)
        {
            if (!plan.NeedsAdmin)
            {
                try
                {
                    await Task.Run(() => Setup.Run(_install, plan, port, null, line => Dispatcher.BeginInvoke(new Action(() => Say(line + "...", Brush("Muted"))))));
                    return null;
                }
                catch (Exception e) { return e.Message; }
            }
            string status = Path.Combine(Path.GetTempPath(), "rdr2coop-setup-" + Guid.NewGuid().ToString("N") + ".txt");
            Say("Windows is asking for permission to change the game folder. Choose Yes.", Brush("Muted"));
            var copy = Setup.StartElevated(_install, plan, port, status);
            if (copy == null) return "The game folder needs your permission to change. Press the button again and choose Yes when Windows asks.";
            string last = "";
            while (!copy.HasExited || last.Length == 0)
            {
                await Task.Delay(250);
                try { last = File.Exists(status) ? File.ReadAllLines(status).LastOrDefault(l => l.Length > 0) ?? "" : ""; } catch (IOException) { }
                if (last.Length > 0 && last != "OK" && !last.StartsWith("FAIL: ")) Say(last + "...", Brush("Muted"));
                if (copy.HasExited && last.Length == 0) { last = "FAIL: the setup stopped before it finished. Press the button to try again."; break; }
            }
            try { File.Delete(status); } catch (Exception) { }
            return last == "OK" ? null : last.StartsWith("FAIL: ") ? last.Substring(6) : "The setup stopped before it finished. Press the button to try again.";
        }

        void Busy(bool busy, string doing = "Setting up")
        {
            _busy = busy;
            Go.IsEnabled = Second.IsEnabled = ChangeGame.IsEnabled = !busy;
            if (busy) GoText.Text = doing;
        }

        void Start(bool coop)
        {
            if (_busy) return;
            try
            {
                _install.Start();
                Say(!coop ? "Starting the game without co-op."
                    : HostMode.IsChecked == true ? "Starting the game. Load your story save, then press F10 to see the address to send your friends."
                    : "Starting the game. Load a story save past Chapter 1 and you'll join your host.", Brush("Good"), Tick);
            }
            catch (Exception e) { Say("The game couldn't be started: " + e.Message, Brush("Warn"), Alert); }
        }

        void Open(string path, string missing)
        {
            if (path == null || !(File.Exists(path) || Directory.Exists(path))) { Say(missing, Brush("Warn"), Alert); return; }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        void Say(string text, Brush color, string glyph = null)
        {
            Note.Text = text; Note.Foreground = color;
            NoteGlyph.Tag = glyph == null ? null : FindResource(glyph); NoteGlyph.Foreground = color;
            NoteGlyph.Visibility = glyph == null ? Visibility.Collapsed : Visibility.Visible;
        }

        // ---------------------------------------------------------------- pictures of the window, for checking the layout

        /// <summary>Draws the window to a PNG in one of its states: join, host, error (Play with no host address),
        /// nogame (no game folder), ready (as if the mod were installed), busy (half way through setting up).</summary>
        public void Shot(string path, string state)
        {
            _still = true;
            Show();
            if (state == "nogame") Pick(null);
            if (state == "host" || state == "ready") HostMode.IsChecked = true;
            if (state == "ready")
            {
                PlayerName.Text = "Arthur"; Room.Text = "Sunday posse"; Secret.Password = "horseshoe";
                StatusRows.Children.Clear(); Row(true, "Co-op mod installed"); Row(true, "ScriptHookRDR2 installed");
                GoText.Text = "Play"; GoGlyph.Tag = FindResource(PlayGlyph); Second.Content = "Save settings";
                Say("The game starts with its own launcher.", Brush("Muted"));
            }
            if (state == "error") { JoinMode.IsChecked = true; Server.Text = ""; Checked(); }
            if (state == "busy") { Busy(true); Say("Downloading co-op mod 0.8.1, 14 MB...", Brush("Muted")); }
            ShowMode(false);
            UpdateLayout();
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var bmp = new RenderTargetBitmap((int)(Root.ActualWidth * 1.5), (int)(Root.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
            bmp.Render(Root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(path)) png.Save(f);
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 6 && args[0] == "--setup") return Setup.Elevated(args);   // the copy started with administrator rights (Setup.StartElevated)
            if (args.Length == 1 && args[0] == "--uninstall")   // what Windows' list of apps runs (Installed.cs)
            {
                if (MessageBox.Show("Remove the RDR2 Co-op Launcher from this PC?\n\nThe game and the co-op mod stay as they are.", Installed.Name,
                                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return 1;
                Installed.Uninstall();
                return 0;
            }
            if (args.Length == 1 && args[0] == "--update-only")   // update and leave, no window: 0 = updated, 1 = nothing newer, 2 = failed
            {
                Updater.CleanUp();
                try { return Updater.Update() != null ? 0 : 1; } catch (Exception) { return 2; }
            }
            if (args.Length == 3 && args[0] == "--unpack-test") { Setup.UnpackMod(File.ReadAllBytes(args[1]), args[2]); return 0; }   // the mod's zip into a folder, for tests
            var app = new Application();
            var window = new MainWindow();
            if (args.Length >= 2 && args[0] == "--shot") { window.Shot(args[1], args.Length > 2 ? args[2] : "join"); return 0; }
            window.UpdateSelf();
            return app.Run(window);
        }
    }
}
