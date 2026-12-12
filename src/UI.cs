using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RoTrap
{
    // Progress window: updates Roblox if needed, applies mods, starts the game.
    class LaunchForm : Form
    {
        readonly Label status = Theme.Label("Starting...", 24, 82, 412, 24, true);
        readonly RedBar bar = new RedBar { Left = 24, Top = 110, Width = 412, Height = 8 };
        readonly CancellationTokenSource cancel = new CancellationTokenSource();
        readonly Settings settings;
        readonly string uri;
        readonly bool force, installOnly;
        bool busy = true;

        public LaunchForm(Settings settings, string uri, bool force, bool installOnly)
        {
            this.settings = settings; this.uri = uri; this.force = force; this.installOnly = installOnly;
            Theme.Prepare(this, 460, 180);
            var stop = new FlatButton("Cancel", 336, 128, 100, 32);
            stop.Click += (s, e) => Close();
            var title = Theme.Label("RoTrap", 82, 26, 300, 40, false, 18f, true);
            var logo = new Panel { Left = 24, Top = 22, Width = 46, Height = 46 };
            logo.Paint += (s, e) => { Theme.Smooth(e.Graphics); Theme.Logo(e.Graphics, new RectangleF(0, 0, logo.Width - 1, logo.Height - 1)); };
            Controls.AddRange(new Control[] { logo, title, status, bar, stop });
            foreach (Control c in Controls) c.Scale(new SizeF(Theme.Scale, Theme.Scale));
            Shown += async (s, e) => await Run();
            FormClosing += (s, e) => { if (busy) { cancel.Cancel(); e.Cancel = true; status.Text = "Cancelling..."; } };
        }

        void Report(Progress p)
        {
            if (cancel.IsCancellationRequested) return;
            status.Text = p.Status;
            bar.Value = p.Percent;
        }

        async Task Run()
        {
            // Only one RoTrap may change the game files at a time.
            var gate = new Mutex(false, "RoTrap.Install");
            bool owned = false;
            try
            {
                try { owned = gate.WaitOne(0); } catch (AbandonedMutexException) { owned = true; }
                if (!owned) throw new Exception("RoTrap is already installing or starting Roblox.");
                if (force && Installer.RobloxRunning()) throw new Exception("Close Roblox before reinstalling it.");

                // The mutex belongs to the UI thread, and every await below returns to it.
                var installer = new Installer();
                string version = await installer.EnsureLatest(settings, new Progress<Progress>(Report), cancel.Token, force);

                status.Text = "Applying mods...";
                bar.Value = -1;
                try { await Task.Run(() => Mods.Apply(version, settings)); }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is UnauthorizedAccessException) || !Installer.RobloxRunning()) throw;
                    Log.Write("Mods not re-applied while Roblox is open: " + ex.Message);
                }

                await InstallWebView(version);
                if (settings.HandleLinks) // Roblox's installer may have taken them back
                    try { Windows.RegisterLinks(); }
                    catch (Exception ex) { Log.Write("Could not register links: " + ex.Message); }
                cancel.Token.ThrowIfCancellationRequested();

                if (!installOnly)
                {
                    status.Text = "Launching Roblox...";
                    string dir = Installer.VersionDir(version);
                    string exe = Path.Combine(dir, Installer.PlayerExe);
                    try { Windows.SetFastGpu(exe, settings.FastGpu); }
                    catch (Exception ex) { Log.Write("Could not set GPU preference: " + ex.Message); }
                    using (var p = Process.Start(new ProcessStartInfo(exe, uri ?? "") { WorkingDirectory = dir, UseShellExecute = false }))
                    {
                        if (settings.HighPriority)
                            try { p.PriorityClass = ProcessPriorityClass.High; }
                            catch (Exception ex) { Log.Write("Windows or Roblox refused the priority change: " + ex.Message); }
                        await Task.Delay(4000);
                    }
                }
                busy = false;
                Close();
            }
            catch (OperationCanceledException)
            {
                busy = false;
                if (!cancel.IsCancellationRequested) Theme.Error("The connection to Roblox timed out. Please try again.");
                Close();
            }
            catch (Exception ex)
            {
                busy = false;
                if (!cancel.IsCancellationRequested)
                {
                    Log.Write(ex.ToString());
                    Theme.Error(ex.Message);
                }
                Close();
            }
            finally
            {
                if (owned) gate.ReleaseMutex();
                gate.Dispose();
            }
        }

        async Task InstallWebView(string version)
        {
            string setup = Path.Combine(Installer.VersionDir(version), "WebView2RuntimeInstaller", "MicrosoftEdgeWebview2Setup.exe");
            if (Environment.OSVersion.Platform != PlatformID.Win32NT || Windows.HasWebView2() || !File.Exists(setup)) return;
            if (MessageBox.Show("Roblox needs Microsoft Edge WebView2, which is not installed. Install it now?", "RoTrap",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            status.Text = "Installing WebView2...";
            await Task.Run(() => { using (var p = Process.Start(setup, "/silent /install")) p.WaitForExit(); });
        }
    }

    class MainForm : Form
    {
        const int SideWidth = 204, ContentWidth = 680, FullHeight = 580;

        readonly Settings settings = Settings.Load();
        readonly Panel content = new Panel();
        readonly List<NavButton> nav = new List<NavButton>();
        Hero hero;

        public MainForm()
        {
            Theme.Prepare(this, SideWidth + ContentWidth, FullHeight);
            var side = new Panel { Left = 0, Top = 0, Width = SideWidth, Height = FullHeight, BackColor = Theme.Side };
            side.Paint += (s, e) =>
            {
                var g = e.Graphics;
                Theme.Smooth(g);
                Theme.Logo(g, new RectangleF(Theme.S(20), Theme.S(24), Theme.S(38), Theme.S(38)));
                using (var font = Theme.Font(17f, true))
                using (var white = new SolidBrush(Theme.Text))
                    g.DrawString("RoTrap", font, white, Theme.S(66), Theme.S(27));
                using (var line = new Pen(Theme.Edge))
                {
                    g.DrawLine(line, side.Width - 1, 0, side.Width - 1, side.Height);
                    g.DrawLine(line, Theme.S(20), side.Height - Theme.S(68), side.Width - Theme.S(20), side.Height - Theme.S(68));
                }
            };
            Func<Panel>[] pages = { PlayPage, ModsPage, BoostPage, FlagsPage, SettingsPage };
            string[] names = { "Play", "Mods", "Boost", "FastFlags", "Settings" };
            for (int i = 0; i < pages.Length; i++)
            {
                var page = pages[i];
                var b = new NavButton(names[i], 14, 92 + i * 48, 176, 42);
                b.Click += (s, e) => Open((NavButton)s, page);
                nav.Add(b);
                side.Controls.Add(b);
            }
            side.Controls.Add(Theme.Label("RoTrap v.1.0", 20, FullHeight - 56, 170, 20, false, 9.5f, true));
            side.Controls.Add(Theme.Label("made by: rasp", 20, FullHeight - 34, 170, 20, true, 8.5f));
            side.Scale(new SizeF(Theme.Scale, Theme.Scale));
            content.SetBounds(Theme.S(SideWidth), 0, Theme.S(ContentWidth), Theme.S(FullHeight));
            Controls.Add(side);
            Controls.Add(content);
            Open(nav[0], pages[0]);
            Shown += (s, e) => OfferInstall();
        }

        void Open(NavButton selected, Func<Panel> build)
        {
            foreach (var b in nav) b.Selected = b == selected;
            var old = content.Controls.Cast<Control>().ToList();
            hero = null;
            var page = build();
            page.SetBounds(0, 0, ContentWidth, FullHeight);
            page.Scale(new SizeF(Theme.Scale, Theme.Scale));
            content.Controls.Add(page);
            page.BringToFront(); // cover the old page before removing it, to avoid flicker
            foreach (var c in old) { content.Controls.Remove(c); c.Dispose(); }
        }

        static Panel Page(string title, string subtitle)
        {
            var p = new Panel { BackColor = Theme.Back };
            p.Controls.Add(Theme.Label(title, 28, 20, 600, 42, false, 20f, true));
            p.Controls.Add(Theme.Label(subtitle, 32, 64, 610, 22, true));
            var line = new Panel { Left = 34, Top = 90, Width = 36, Height = 3, BackColor = Theme.Accent };
            p.Controls.Add(line);
            return p;
        }

        // A card with a title and a short explanation; controls go on its right side.
        static Card Row(Panel page, int y, string title, string detail)
        {
            var c = new Card(32, y, 616, 68);
            c.Controls.Add(Theme.Label(title, 20, 13, 300, 22, false, 10f, true));
            c.Controls.Add(Theme.Label(detail, 20, 37, 330, 20, true, 8.5f));
            page.Controls.Add(c);
            return c;
        }

        Toggle Switch(Card card, bool value, Action<bool> changed)
        {
            var t = new Toggle(value, 548, 21);
            t.CheckedChanged += (s, e) => Guard(() => { changed(t.Checked); settings.Save(); });
            card.Controls.Add(t);
            return t;
        }

        FlatButton Action(Control parent, string text, int x, int y, int w, Action click)
        {
            var b = new FlatButton(text, x, y, w, 36);
            b.Click += (s, e) => Guard(click);
            parent.Controls.Add(b);
            return b;
        }

        void Guard(Action action)
        {
            try { action(); }
            catch (Exception ex) { Log.Write(ex.ToString()); Theme.Error(ex.Message); }
        }

        void Launch(bool force, bool installOnly)
        {
            settings.Save();
            Hide();
            using (var f = new LaunchForm(settings, null, force, installOnly)) f.ShowDialog();
            Show();
            Open(nav[0], PlayPage);
        }

        string VersionText()
        {
            return Installer.IsInstalled(settings.InstalledVersion)
                ? "Roblox is installed and will be updated automatically."
                : "Roblox is not installed yet. The first launch downloads it.";
        }

        static void Tile(Panel page, int x, string caption, string value)
        {
            var c = new Card(x, 332, 196, 86);
            c.Controls.Add(Theme.Label(caption, 18, 16, 160, 18, true, 8.5f));
            var v = Theme.Label(value, 18, 40, 166, 30, false, 14f, true);
            v.AutoEllipsis = true;
            c.Controls.Add(v);
            page.Controls.Add(c);
        }

        Panel PlayPage()
        {
            var p = Page("Play", "Starts Roblox, updating it first when there is a new version.");
            hero = new Hero(32, 108, 616, 208) { Status = VersionText() };
            var play = new FlatButton("LAUNCH ROBLOX", 28, 132, 240, 52) { Primary = true, Font = Theme.Font(12f, true) };
            play.Click += (s, e) => Guard(() => Launch(false, false));
            hero.Controls.Add(play);
            p.Controls.Add(hero);

            Tile(p, 32, "ROBLOX", Installer.IsInstalled(settings.InstalledVersion) ? "Installed" : "Not yet");
            Tile(p, 242, "MODS", settings.ApplyMods ? "Enabled" : "Off");
            int flags = settings.ApplyFlags ? settings.Flags.Count : 0;
            Tile(p, 452, "FASTFLAGS", flags == 0 ? "None" : flags + " set");

            var card = Row(p, 434, "Maintenance", "Update or repair your copy of Roblox.");
            card.Controls[0].Width = card.Controls[1].Width = 244; // leave room for two buttons
            Action(card, "Check for updates", 268, 16, 160, () => Launch(false, true));
            Action(card, "Reinstall Roblox", 438, 16, 160, () => Launch(true, true));
            p.Controls.Add(Theme.Label("RoTrap is an unofficial launcher, not made or endorsed by Roblox. Game files come from Roblox's own servers.", 34, 536, 620, 24, true, 8f));
            return p;
        }

        static void OpenFolder(string path)
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        string Pick(string filter)
        {
            using (var d = new OpenFileDialog { Filter = filter })
                return d.ShowDialog(this) == DialogResult.OK ? d.FileName : null;
        }

        Panel ModsPage()
        {
            var p = Page("Mods", "Replace game files. Changes apply the next time you launch.");
            Switch(Row(p, 108, "Apply mods", "Turn off to play with the original game files."), settings.ApplyMods, v => settings.ApplyMods = v);

            string cursorDir = Path.Combine(Paths.Mods, "content", "textures", "Cursors", "KeyboardMouse");
            string[] cursors = { "ArrowCursor.png", "ArrowFarCursor.png" };
            var cursor = Row(p, 186, "Custom cursor", "A 64x64 PNG image works best.");
            Action(cursor, "Choose image", 352, 16, 140, () =>
            {
                var file = Pick("PNG image|*.png");
                if (file == null) return;
                Directory.CreateDirectory(cursorDir);
                foreach (var name in cursors) File.Copy(file, Path.Combine(cursorDir, name), true);
                MessageBox.Show("Cursor saved.", "RoTrap");
            });
            Action(cursor, "Reset", 502, 16, 96, () =>
            {
                foreach (var name in cursors) File.Delete(Path.Combine(cursorDir, name));
                MessageBox.Show("Default cursor restored from the next launch.", "RoTrap");
            });

            var font = Row(p, 264, "Custom font", FontText());
            var fontDetail = (Label)font.Controls[1];
            Action(font, "Choose font", 352, 16, 140, () =>
            {
                var file = Pick("Fonts|*.ttf;*.otf");
                if (file == null) return;
                Directory.CreateDirectory(Paths.Base);
                string copy = Path.Combine(Paths.Base, "CustomFont" + Path.GetExtension(file).ToLowerInvariant());
                File.Copy(file, copy, true);
                settings.CustomFont = copy;
                settings.Save();
                fontDetail.Text = FontText();
            });
            Action(font, "Reset", 502, 16, 96, () => { settings.CustomFont = ""; settings.Save(); fontDetail.Text = FontText(); });

            Action(Row(p, 342, "Mods folder", "For any other file you want to replace."), "Open folder", 458, 16, 140, () => OpenFolder(Paths.Mods));
            p.Controls.Add(Theme.Label("Use the same layout as the Roblox folder, for example content\\sounds\\<file name> or content\\textures\\<file name>. Delete a file from the Mods folder to get the original back.", 34, 424, 610, 44, true, 8.5f));
            return p;
        }

        string FontText() { return settings.CustomFont.Length > 0 ? "Your own font is on." : "Using Roblox's default fonts."; }

        Panel BoostPage()
        {
            var p = Page("Boost", "FPS tweaks apply the next time you launch. Results depend on your PC.");
            Switch(Row(p, 108, "Low-detail graphics", "Lowest textures, 1x anti-aliasing, no grass."), Boost.PresetOn(settings), v => Boost.SetPreset(settings, v));
            Switch(Row(p, 186, "High-performance graphics card", "Mainly helps laptops with two graphics chips."), settings.FastGpu, v =>
            {
                settings.FastGpu = v;
                if (!v) Windows.SetFastGpu(null, false);
            });
            Switch(Row(p, 264, "High CPU priority", "A small gain at most."), settings.HighPriority, v => settings.HighPriority = v);

            var card = new Card(32, 342, 616, 206);
            card.Controls.Add(Theme.Label("Connection check", 20, 18, 300, 22, false, 10f, true));
            var test = new FlatButton("Check my ping", 438, 14, 160, 36) { Primary = true };
            var result = Theme.Label("Shows whether lag comes from your Wi-Fi or your internet. It does not reroute or speed up your connection.", 20, 62, 576, 130, true);
            test.Click += async (s, e) =>
            {
                if (!test.Enabled) return;
                test.Enabled = false;
                result.Text = "Testing, this takes a few seconds...";
                string text;
                try { text = await Boost.CheckConnection(); }
                catch (Exception ex) { Log.Write(ex.ToString()); text = "The test failed: " + ex.Message; }
                if (result.IsDisposed) return; // the user switched pages
                result.Text = text;
                test.Enabled = true;
            };
            card.Controls.AddRange(new Control[] { test, result });
            p.Controls.Add(card);
            return p;
        }

        Panel FlagsPage()
        {
            var p = Page("FastFlags", "Roblox only reads flags on its allowlist and silently ignores all others.");
            var card = new Card(32, 108, 616, 240);
            card.Controls.Add(Theme.Label("Apply FastFlags", 20, 14, 300, 22, false, 10f, true));
            var apply = new Toggle(settings.ApplyFlags, 548, 11);
            apply.CheckedChanged += (s, e) => Guard(() => { settings.ApplyFlags = apply.Checked; settings.Save(); });
            card.Controls.Add(apply);
            p.Controls.Add(card);

            var box = new Card(32, 358, 616, 156);
            var editor = new TextBox { Left = 14, Top = 12, Width = 588, Height = 132, Multiline = true, ScrollBars = ScrollBars.Vertical,
                BackColor = Theme.Card, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9.5f) };
            editor.HandleCreated += (s, e) => Theme.DarkScrollBars(editor.Handle);
            box.Controls.Add(editor);
            p.Controls.Add(box);
            Action refresh = () => editor.Text = "{" + Environment.NewLine + string.Join("," + Environment.NewLine,
                settings.Flags.Select(f => "  " + Quote(f.Key) + ": " + Quote(f.Value)).ToArray()) + Environment.NewLine + "}";

            Action<string, int, string[], string[], Func<string>, Action<string>> preset = (title, y, labels, values, get, set) =>
            {
                card.Controls.Add(Theme.Label(title, 20, y + 5, 240, 22, true));
                var picker = new Picker(labels, Math.Max(0, Array.IndexOf(values, get())), 368, y, 230);
                picker.Picked += i => Guard(() => { set(values[i]); settings.Save(); refresh(); });
                card.Controls.Add(picker);
            };

            preset("Anti-aliasing (MSAA)", 46, new[] { "Automatic", "1x", "2x", "4x" }, new[] { null, "1", "2", "4" },
                () => Get("FIntDebugForceMSAASamples"), v => Set("FIntDebugForceMSAASamples", v));
            preset("Texture quality", 83, new[] { "Automatic", "0 (lowest)", "1", "2", "3 (highest)" }, new[] { null, "0", "1", "2", "3" },
                () => Get("DFIntTextureQualityOverride"),
                v => { Set("DFIntTextureQualityOverride", v); Set("DFFlagTextureQualityOverrideEnabled", v == null ? null : "True"); });
            string[] apis = { "FFlagDebugGraphicsPreferD3D11", "FFlagDebugGraphicsPreferVulkan", "FFlagDebugGraphicsPreferOpenGL" };
            preset("Renderer", 120, new[] { "Automatic", "Direct3D 11", "Vulkan", "OpenGL" }, new[] { null, apis[0], apis[1], apis[2] },
                () => apis.FirstOrDefault(a => Get(a) == "True"), v => { foreach (var a in apis) Set(a, a == v ? "True" : null); });
            preset("Display scaling", 157, new[] { "Default", "Ignore Windows scaling" }, new[] { null, "True" },
                () => Get("DFFlagDisableDPIScale"), v => Set("DFFlagDisableDPIScale", v));
            preset("Sky", 194, new[] { "Default", "Plain gray" }, new[] { null, "True" },
                () => Get("FFlagDebugSkyGray"), v => Set("FFlagDebugSkyGray", v));

            Action(p, "Save JSON", 32, 526, 130, () =>
            {
                var flags = FastFlags.Parse(editor.Text);
                var ignored = flags.Keys.Where(k => !FastFlags.Allowed.Contains(k)).ToList();
                settings.Flags = flags;
                settings.Save();
                MessageBox.Show(ignored.Count == 0 ? "Saved." : "Saved, but Roblox will ignore these because they are not on its allowlist:\n\n" + string.Join("\n", ignored.ToArray()), "RoTrap");
                Open(nav[3], FlagsPage);
            }).Primary = true;
            Action(p, "Show allowed flags", 172, 526, 170, () => MessageBox.Show(string.Join("\n", FastFlags.Allowed), "Allowed FastFlags"));
            refresh();
            return p;
        }

        static string Quote(string s) { return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }
        string Get(string flag) { string v; return settings.Flags.TryGetValue(flag, out v) ? v : null; }
        void Set(string flag, string value) { if (value == null) settings.Flags.Remove(flag); else settings.Flags[flag] = value; }

        Panel SettingsPage()
        {
            var p = Page("Settings", "Installation and troubleshooting.");
            Action(Row(p, 108, "Install RoTrap", "Adds shortcuts and opens Play links."), "Install", 458, 16, 140, () =>
            {
                DoInstall();
                MessageBox.Show("Installed. Play buttons on roblox.com now open RoTrap.", "RoTrap");
                Open(nav[4], SettingsPage);
            }).Primary = true;
            Switch(Row(p, 186, "Website Play button", "Open roblox.com Play links with RoTrap."), settings.HandleLinks, v =>
            {
                if (v) Windows.RegisterLinks(); else Windows.UnregisterLinks();
                settings.HandleLinks = v;
            });
            Action(Row(p, 264, "Files and log", "Useful when something goes wrong."), "Open folder", 458, 16, 140, () => OpenFolder(Paths.Base));
            Action(Row(p, 342, "Remove RoTrap", "Deletes RoTrap, its Roblox copy and mods."), "Uninstall", 458, 16, 140, () => { if (Program.Uninstall()) Close(); });
            var look = Row(p, 420, "Window opacity", "");
            var percent = (Label)look.Controls[1];
            Action show = () => percent.Text = Theme.Opacity + "% (100% is solid)";
            var slider = new Slider(70, 100, settings.Opacity, 378, 21, 220);
            slider.Changed += v => { Theme.Opacity = v; Theme.ApplyWindowStyle(this); show(); };
            slider.Released += v => Guard(() => { settings.Opacity = v; settings.Save(); });
            look.Controls.Add(slider);
            show();
            return p;
        }

        void DoInstall()
        {
            Windows.Install();
            settings.HandleLinks = true;
            settings.AskedToInstall = true;
            settings.Save();
        }

        void OfferInstall()
        {
            if (settings.AskedToInstall || Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            Guard(() =>
            {
                settings.AskedToInstall = true;
                settings.Save();
                if (MessageBox.Show("Install RoTrap? This adds shortcuts and makes Play buttons on roblox.com open RoTrap. You can undo it in Settings.",
                        "RoTrap", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    DoInstall();
            });
        }
    }

    static class Program
    {
        public static bool Uninstall()
        {
            if (Installer.RobloxRunning()) { Theme.Error("Close Roblox first."); return false; }
            if (MessageBox.Show("Remove RoTrap, its Roblox copy, mods and settings?", "RoTrap", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return false;
            Windows.Uninstall();
            MessageBox.Show("RoTrap was removed. To play without it, reinstall Roblox from roblox.com if the Play button does nothing.", "RoTrap");
            Windows.DeleteSelfAfterExit();
            return true;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) SetProcessDPIAware();
            using (var screen = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = screen.DpiX / 96f;
            try
            {
                Theme.Opacity = Settings.Load().Opacity;
                string arg = args.Length > 0 ? args[0] : null;
                if (arg == "--uninstall") Uninstall();
                else if (arg == null) Application.Run(new MainForm());
                else if (arg == "--launch") Application.Run(new LaunchForm(Settings.Load(), null, false, false));
                else if (LaunchUri.IsValid(arg)) Application.Run(new LaunchForm(Settings.Load(), arg, false, false));
                else Theme.Error("RoTrap did not understand that link.");
            }
            catch (Exception ex)
            {
                Log.Write(ex.ToString());
                Theme.Error(ex.Message);
            }
        }
    }
}
