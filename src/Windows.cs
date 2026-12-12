using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace RoTrap
{
    // Everything that touches the Windows registry and shortcuts.
    public static class Windows
    {
        static readonly string[] Protocols = { "roblox", "roblox-player" };
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\RoTrap";
        const string BackupKey = @"Software\RoTrap\PreviousHandlers";

        public static string InstalledExe { get { return Path.Combine(Paths.Base, "RoTrap.exe"); } }
        static string StartMenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "RoTrap.lnk"); } }
        static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "RoTrap.lnk"); } }

        static void CopySelf()
        {
            string self = Assembly.GetExecutingAssembly().Location;
            Directory.CreateDirectory(Paths.Base);
            if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase))
                File.Copy(self, InstalledExe, true);
        }

        public static void Install()
        {
            CopySelf();
            Shortcut(StartMenuLink);
            Shortcut(DesktopLink);
            using (var key = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                key.SetValue("DisplayName", "RoTrap");
                key.SetValue("DisplayVersion", "1.0");
                key.SetValue("DisplayIcon", InstalledExe);
                key.SetValue("InstallLocation", Paths.Base);
                key.SetValue("UninstallString", "\"" + InstalledExe + "\" --uninstall");
                key.SetValue("NoModify", 1);
                key.SetValue("NoRepair", 1);
            }
            RegisterLinks();
        }

        static void Shortcut(string path)
        {
            try
            {
                Type type = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(type);
                object link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
                link.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { InstalledExe });
                link.GetType().InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Paths.Base });
                link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            }
            catch (Exception ex) { Log.Write("Shortcut failed: " + ex.Message); }
        }

        static string Command { get { return "\"" + InstalledExe + "\" \"%1\""; } }

        // Makes the Play button on roblox.com open RoTrap. The previous handler is remembered.
        public static void RegisterLinks()
        {
            CopySelf();
            foreach (var protocol in Protocols)
            {
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + protocol))
                using (var command = key.CreateSubKey(@"shell\open\command"))
                {
                    var previous = command.GetValue("") as string;
                    if (!string.IsNullOrEmpty(previous) && previous != Command)
                        using (var backup = Registry.CurrentUser.CreateSubKey(BackupKey))
                            backup.SetValue(protocol, previous);
                    key.SetValue("", "URL: Roblox Protocol");
                    key.SetValue("URL Protocol", "");
                    command.SetValue("", Command);
                }
            }
        }

        public static void UnregisterLinks()
        {
            foreach (var protocol in Protocols)
            {
                bool delete = false;
                using (var command = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + protocol + @"\shell\open\command", true))
                using (var backup = Registry.CurrentUser.OpenSubKey(BackupKey))
                {
                    if (command == null || (command.GetValue("") as string) != Command) continue;
                    var previous = backup == null ? null : backup.GetValue(protocol) as string;
                    if (previous != null) command.SetValue("", previous);
                    else delete = true;
                }
                if (delete) Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + protocol, false);
            }
        }

        const string GpuKey = @"Software\Microsoft\DirectX\UserGpuPreferences";
        const string FastGpuValue = "GpuPreference=2;";

        // The same setting as Windows Settings > Display > Graphics > High performance.
        // Only entries for RoTrap's own copies of Roblox are ever touched.
        public static void SetFastGpu(string exe, bool on)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(GpuKey))
            {
                foreach (var name in key.GetValueNames())
                    if (name.StartsWith(Paths.Versions, StringComparison.OrdinalIgnoreCase) && (key.GetValue(name) as string) == FastGpuValue)
                        key.DeleteValue(name);
                if (on && exe != null) key.SetValue(exe, FastGpuValue);
            }
        }

        public static void Uninstall()
        {
            SetFastGpu(null, false);
            UnregisterLinks();
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\RoTrap", false);
            foreach (var link in new[] { StartMenuLink, DesktopLink })
                if (File.Exists(link)) File.Delete(link);
            foreach (var dir in new[] { Paths.Versions, Paths.Downloads, Paths.Backups, Paths.Mods })
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            foreach (var file in new[] { Paths.SettingsFile, Paths.LogFile })
                if (File.Exists(file)) File.Delete(file);
            if (Directory.Exists(Paths.Base))
                foreach (var font in Directory.GetFiles(Paths.Base, "CustomFont.*")) File.Delete(font);
        }

        // A running program cannot delete itself, so a hidden command does it a moment after exit.
        public static void DeleteSelfAfterExit()
        {
            if (!File.Exists(InstalledExe)) return;
            Process.Start(new ProcessStartInfo("cmd.exe",
                "/c ping 127.0.0.1 -n 4 >nul & del /f /q \"" + InstalledExe + "\" & rmdir \"" + Paths.Base + "\"")
                { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
        }

        public static bool HasWebView2()
        {
            const string id = @"Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
            using (var a = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\" + id))
            using (var b = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\" + id))
            using (var c = Registry.CurrentUser.OpenSubKey(@"Software\" + id))
                return a != null || b != null || c != null;
        }
    }
}
