using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace RoTrap
{
    public static class Paths
    {
        public static string Base = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RoTrap");
        public static string Versions { get { return Path.Combine(Base, "Versions"); } }
        public static string Downloads { get { return Path.Combine(Base, "Downloads"); } }
        public static string Mods { get { return Path.Combine(Base, "Mods"); } }
        public static string Backups { get { return Path.Combine(Base, "Backups"); } }
        public static string SettingsFile { get { return Path.Combine(Base, "settings.json"); } }
        public static string LogFile { get { return Path.Combine(Base, "rotrap.log"); } }

        // Joins a relative path to a root and refuses anything that would end up outside it.
        public static string Inside(string root, string relative)
        {
            string full = Path.GetFullPath(Path.Combine(root, relative.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar)));
            string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsafe file path: " + relative);
            return full;
        }
    }

    public static class Log
    {
        public static void Write(string message)
        {
            try
            {
                Directory.CreateDirectory(Paths.Base);
                if (File.Exists(Paths.LogFile) && new FileInfo(Paths.LogFile).Length > 512 * 1024) File.Delete(Paths.LogFile);
                File.AppendAllText(Paths.LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + message + Environment.NewLine);
            }
            catch { }
        }
    }

    public class Settings
    {
        public Dictionary<string, string> Flags { get; set; }
        public bool ApplyFlags { get; set; }
        public bool ApplyMods { get; set; }
        public bool HandleLinks { get; set; }
        public bool AskedToInstall { get; set; }
        public bool FastGpu { get; set; }
        public bool HighPriority { get; set; }
        public int Opacity { get; set; }
        public string InstalledVersion { get; set; }
        public string CustomFont { get; set; }

        public Settings()
        {
            Flags = new Dictionary<string, string>();
            ApplyFlags = true;
            ApplyMods = true;
            Opacity = 92;
            InstalledVersion = "";
            CustomFont = "";
        }

        public static Settings Load()
        {
            try
            {
                if (File.Exists(Paths.SettingsFile))
                {
                    var s = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(Paths.SettingsFile));
                    if (s != null)
                    {
                        if (s.Flags == null) s.Flags = new Dictionary<string, string>();
                        if (s.InstalledVersion == null) s.InstalledVersion = "";
                        if (s.CustomFont == null) s.CustomFont = "";
                        return s;
                    }
                }
            }
            catch (Exception ex) { Log.Write("Settings could not be read: " + ex.Message); }
            return new Settings();
        }

        public void Save()
        {
            Directory.CreateDirectory(Paths.Base);
            string temp = Paths.SettingsFile + ".tmp";
            File.WriteAllText(temp, new JavaScriptSerializer().Serialize(this));
            if (File.Exists(Paths.SettingsFile)) File.Delete(Paths.SettingsFile);
            File.Move(temp, Paths.SettingsFile);
        }
    }

    public static class FastFlags
    {
        // Roblox ignores every local flag that is not on its allowlist (list as of late 2026).
        public static readonly string[] Allowed =
        {
            "DFIntCSGLevelOfDetailSwitchingDistance",
            "DFIntCSGLevelOfDetailSwitchingDistanceL12",
            "DFIntCSGLevelOfDetailSwitchingDistanceL23",
            "DFIntCSGLevelOfDetailSwitchingDistanceL34",
            "FFlagHandleAltEnterFullscreenManually",
            "DFFlagTextureQualityOverrideEnabled",
            "DFIntTextureQualityOverride",
            "FIntDebugForceMSAASamples",
            "DFFlagDisableDPIScale",
            "FFlagDebugGraphicsPreferD3D11",
            "FFlagDebugSkyGray",
            "DFFlagDebugPauseVoxelizer",
            "DFIntDebugFRMQualityLevelOverride",
            "FIntFRMMaxGrassDistance",
            "FIntFRMMinGrassDistance",
            "FFlagDebugGraphicsPreferVulkan",
            "FFlagDebugGraphicsPreferOpenGL",
            "FIntGrassMovementReducedMotionFactor"
        };

        public static string ToJson(IDictionary<string, string> flags)
        {
            return new JavaScriptSerializer().Serialize(flags);
        }

        public static Dictionary<string, string> Parse(string json)
        {
            var raw = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            if (raw == null) throw new InvalidDataException("That is not a JSON object.");
            var result = new Dictionary<string, string>();
            foreach (var pair in raw)
            {
                if (pair.Value == null || !(pair.Value is string || pair.Value.GetType().IsPrimitive || pair.Value is decimal))
                    throw new InvalidDataException("Flag " + pair.Key + " must have a simple value.");
                result[pair.Key.Trim()] = Convert.ToString(pair.Value, System.Globalization.CultureInfo.InvariantCulture);
            }
            return result;
        }
    }

    public static class LaunchUri
    {
        public static bool IsValid(string arg)
        {
            if (string.IsNullOrEmpty(arg) || arg.Length > 8192) return false;
            if (!arg.StartsWith("roblox-player:", StringComparison.OrdinalIgnoreCase) &&
                !arg.StartsWith("roblox:", StringComparison.OrdinalIgnoreCase)) return false;
            // Spaces or quotes would let a web link smuggle extra command line arguments into Roblox.
            return !arg.Any(c => c == '"' || c == '\'' || char.IsWhiteSpace(c) || char.IsControl(c));
        }
    }

    public class Package
    {
        public string Name;
        public string Md5;
        public long PackedSize;
        public long Size;

        public static List<Package> ParseManifest(string text)
        {
            var lines = text.Replace("\r", "").Split('\n').Where(l => l.Length > 0).ToList();
            if (lines.Count == 0 || lines[0] != "v0") throw new InvalidDataException("Unknown Roblox package manifest format.");
            var list = new List<Package>();
            for (int i = 1; i + 3 < lines.Count; i += 4)
            {
                var p = new Package { Name = lines[i], Md5 = lines[i + 1].ToLowerInvariant(), PackedSize = long.Parse(lines[i + 2]), Size = long.Parse(lines[i + 3]) };
                if (!Regex.IsMatch(p.Name, @"^[A-Za-z0-9_.\-]+$") || !Regex.IsMatch(p.Md5, "^[0-9a-f]{32}$"))
                    throw new InvalidDataException("Bad entry in Roblox package manifest.");
                list.Add(p);
            }
            return list;
        }
    }

    public class Progress
    {
        public string Status;
        public int Percent; // -1 = unknown
        public Progress(string status, int percent) { Status = status; Percent = percent; }
    }

    public class Installer
    {
        public string VersionUrl = "https://clientsettingscdn.roblox.com/v2/client-version/WindowsPlayer";
        public string[] Mirrors =
        {
            "https://setup.rbxcdn.com",
            "https://setup-aws.rbxcdn.com",
            "https://setup-ak.rbxcdn.com",
            "https://s3.amazonaws.com/setup.roblox.com"
        };

        public const string PlayerExe = "RobloxPlayerBeta.exe";
        const string Marker = ".rotrap-complete";

        const string AppSettingsXml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<Settings>\r\n\t<ContentFolder>content</ContentFolder>\r\n\t<BaseUrl>http://www.roblox.com</BaseUrl>\r\n</Settings>\r\n";

        static readonly Dictionary<string, string> PackageDirs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "RobloxApp.zip", "" }, { "Libraries.zip", "" }, { "redist.zip", "" }, { "WebView2.zip", "" },
            { "shaders.zip", "shaders" }, { "ssl.zip", "ssl" },
            { "WebView2RuntimeInstaller.zip", "WebView2RuntimeInstaller" },
            { "content-avatar.zip", "content/avatar" }, { "content-configs.zip", "content/configs" },
            { "content-fonts.zip", "content/fonts" }, { "content-sky.zip", "content/sky" },
            { "content-sounds.zip", "content/sounds" }, { "content-textures2.zip", "content/textures" },
            { "content-models.zip", "content/models" },
            { "content-textures3.zip", "PlatformContent/pc/textures" },
            { "content-terrain.zip", "PlatformContent/pc/terrain" },
            { "content-platform-fonts.zip", "PlatformContent/pc/fonts" },
            { "content-platform-dictionaries.zip", "PlatformContent/pc/shared_compression_dictionaries" },
            { "extracontent-luapackages.zip", "ExtraContent/LuaPackages" },
            { "extracontent-translations.zip", "ExtraContent/translations" },
            { "extracontent-models.zip", "ExtraContent/models" },
            { "extracontent-textures.zip", "ExtraContent/textures" },
            { "extracontent-places.zip", "ExtraContent/places" }
        };

        readonly HttpClient http;

        public Installer()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            http = new HttpClient();
            http.Timeout = TimeSpan.FromMinutes(15);
            http.DefaultRequestHeaders.UserAgent.ParseAdd("RoTrap/1.0");
        }

        public static string VersionDir(string version) { return Path.Combine(Paths.Versions, version); }

        public static bool IsInstalled(string version)
        {
            return !string.IsNullOrEmpty(version)
                && File.Exists(Path.Combine(VersionDir(version), Marker))
                && File.Exists(Path.Combine(VersionDir(version), PlayerExe));
        }

        async Task<string> GetText(string url, CancellationToken token)
        {
            using (var response = await http.GetAsync(url, token))
            {
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync();
            }
        }

        public async Task<string> LatestVersion(CancellationToken token)
        {
            var json = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(await GetText(VersionUrl, token));
            object value;
            if (json == null || !json.TryGetValue("clientVersionUpload", out value) || !Regex.IsMatch(Convert.ToString(value), "^version-[0-9a-f]+$"))
                throw new InvalidDataException("Roblox returned an unexpected version response.");
            return (string)value;
        }

        // Makes sure the newest Roblox is on disk and returns its version id.
        // If Roblox's servers cannot be reached, an already installed copy is used.
        public async Task<string> EnsureLatest(Settings settings, IProgress<Progress> progress, CancellationToken token, bool force)
        {
            progress.Report(new Progress("Checking for Roblox updates...", -1));
            string version;
            try { version = await LatestVersion(token); }
            catch (Exception ex)
            {
                token.ThrowIfCancellationRequested();
                if (!force && IsInstalled(settings.InstalledVersion))
                {
                    Log.Write("Update check failed, using installed copy: " + ex.Message);
                    return settings.InstalledVersion;
                }
                throw new Exception("Could not reach Roblox to get the latest version.\n" + ex.Message, ex);
            }

            if (force || !IsInstalled(version)) await Install(version, progress, token);

            settings.InstalledVersion = version;
            settings.Save();
            return version;
        }

        async Task Install(string version, IProgress<Progress> progress, CancellationToken token)
        {
            string mirror = null, manifest = null;
            Exception last = null;
            foreach (var m in Mirrors)
            {
                try
                {
                    manifest = await GetText(m + "/channel/common/" + version + "-rbxPkgManifest.txt", token);
                    mirror = m;
                    break;
                }
                catch (Exception ex) { token.ThrowIfCancellationRequested(); last = ex; }
            }
            if (mirror == null) throw new Exception("Could not download the Roblox file list.\n" + (last == null ? "" : last.Message), last);

            // Non-zip entries are Roblox's own installer, which RoTrap replaces.
            var packages = Package.ParseManifest(manifest).Where(p => p.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)).ToList();
            var unknown = packages.Where(p => !PackageDirs.ContainsKey(p.Name)).Select(p => p.Name).ToList();
            if (unknown.Count > 0)
                throw new Exception("Roblox added new files that this RoTrap version does not know about:\n" + string.Join(", ", unknown));
            if (!packages.Any(p => p.Name == "RobloxApp.zip"))
                throw new InvalidDataException("The Roblox file list does not contain the game.");

            string dir = VersionDir(version);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            string backup = Path.Combine(Paths.Backups, version);
            if (Directory.Exists(backup)) Directory.Delete(backup, true);
            Directory.CreateDirectory(dir);
            Directory.CreateDirectory(Paths.Downloads);

            long total = Math.Max(1, packages.Sum(p => p.PackedSize));
            long done = 0;
            foreach (var p in packages)
            {
                token.ThrowIfCancellationRequested();
                string file = Path.Combine(Paths.Downloads, p.Md5);
                if (!File.Exists(file) || Md5(file) != p.Md5)
                    await Download(mirror + "/channel/common/" + version + "-" + p.Name, file, p, done, total, progress, token);
                done += p.PackedSize;
                progress.Report(new Progress("Installing " + p.Name + "...", (int)(done * 100 / total)));
                await Task.Run(() => Extract(file, Path.Combine(dir, PackageDirs[p.Name])), token);
            }

            File.WriteAllText(Path.Combine(dir, "AppSettings.xml"), AppSettingsXml);
            if (!File.Exists(Path.Combine(dir, PlayerExe))) throw new InvalidDataException("Installation finished but " + PlayerExe + " is missing.");
            File.WriteAllText(Path.Combine(dir, Marker), DateTime.UtcNow.ToString("o"));
            Cleanup(version, packages);
        }

        async Task Download(string url, string file, Package p, long done, long total, IProgress<Progress> progress, CancellationToken token)
        {
            string part = file + ".part";
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    using (var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token))
                    {
                        response.EnsureSuccessStatusCode();
                        using (var input = await response.Content.ReadAsStreamAsync())
                        using (var output = File.Create(part))
                        using (token.Register(() => input.Dispose()))
                        {
                            var buffer = new byte[81920];
                            long got = 0;
                            int read, shown = -1;
                            while ((read = await input.ReadAsync(buffer, 0, buffer.Length, token)) > 0)
                            {
                                await output.WriteAsync(buffer, 0, read, token);
                                got += read;
                                int percent = (int)Math.Min(100, (done + got) * 100 / total);
                                if (percent != shown) progress.Report(new Progress("Downloading Roblox...", shown = percent));
                            }
                        }
                    }
                    if (Md5(part) != p.Md5) throw new InvalidDataException("Downloaded file " + p.Name + " is corrupted.");
                    if (File.Exists(file)) File.Delete(file);
                    File.Move(part, file);
                    return;
                }
                catch (Exception ex)
                {
                    token.ThrowIfCancellationRequested();
                    Log.Write("Download attempt " + attempt + " for " + p.Name + " failed: " + ex.Message);
                    if (attempt >= 3) throw;
                    await Task.Delay(1000 * attempt, token);
                }
            }
        }

        public static string Md5(string file)
        {
            using (var md5 = MD5.Create())
            using (var stream = File.OpenRead(file))
                return BitConverter.ToString(md5.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        public static void Extract(string zip, string destination)
        {
            Directory.CreateDirectory(destination);
            using (var archive = ZipFile.OpenRead(zip))
            {
                foreach (var entry in archive.Entries)
                {
                    string name = entry.FullName.Replace('\\', '/').TrimStart('/');
                    if (name.Length == 0) continue;
                    string target = Paths.Inside(destination, name);
                    if (name.EndsWith("/")) { Directory.CreateDirectory(target); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    entry.ExtractToFile(target, true);
                }
            }
        }

        public static bool RobloxRunning()
        {
            return Process.GetProcessesByName("RobloxPlayerBeta").Length > 0;
        }

        static void Cleanup(string keepVersion, List<Package> keep)
        {
            var hashes = new HashSet<string>(keep.Select(p => p.Md5));
            foreach (var file in Directory.GetFiles(Paths.Downloads))
                if (!hashes.Contains(Path.GetFileName(file)))
                    try { File.Delete(file); } catch (Exception ex) { Log.Write(ex.Message); }

            if (RobloxRunning()) return; // never delete files from under a running game
            foreach (var dir in Directory.GetDirectories(Paths.Versions))
                if (Path.GetFileName(dir) != keepVersion)
                {
                    try
                    {
                        Directory.Delete(dir, true);
                        string backup = Path.Combine(Paths.Backups, Path.GetFileName(dir));
                        if (Directory.Exists(backup)) Directory.Delete(backup, true);
                    }
                    catch (Exception ex) { Log.Write("Could not remove old version: " + ex.Message); }
                }
        }
    }

    // Lays the Mods folder, custom font and FastFlags over an installed version, and can undo all of it.
    public static class Mods
    {
        const string FlagFile = "ClientSettings/ClientAppSettings.json";
        const string FontFile = "content/fonts/RoTrapCustomFont.ttf";

        public static void Apply(string version, Settings settings)
        {
            string dir = Installer.VersionDir(version);
            Restore(version);

            string backup = Path.Combine(Paths.Backups, version);
            string originals = Path.Combine(backup, "files");
            string manifest = Path.Combine(backup, "manifest.txt");
            Directory.CreateDirectory(originals);
            var touched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<string, Action<string>> put = (relative, write) =>
            {
                string target = Paths.Inside(dir, relative);
                if (touched.Add(relative))
                {
                    bool existed = File.Exists(target);
                    if (existed)
                    {
                        string saved = Paths.Inside(originals, relative);
                        Directory.CreateDirectory(Path.GetDirectoryName(saved));
                        File.Copy(target, saved, true);
                    }
                    File.AppendAllText(manifest, (existed ? "R|" : "A|") + relative + "\n");
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (File.Exists(target)) File.SetAttributes(target, FileAttributes.Normal);
                write(target);
            };

            if (settings.ApplyMods)
            {
                if (settings.CustomFont.Length > 0 && File.Exists(settings.CustomFont))
                {
                    put(FontFile, t => File.Copy(settings.CustomFont, t, true));
                    string families = Path.Combine(dir, "content", "fonts", "families");
                    if (Directory.Exists(families))
                        foreach (var json in Directory.GetFiles(families, "*.json"))
                        {
                            string changed = Regex.Replace(File.ReadAllText(json), "(\"assetId\"\\s*:\\s*\")[^\"]*(\")",
                                "${1}rbxasset://fonts/RoTrapCustomFont.ttf${2}");
                            put("content/fonts/families/" + Path.GetFileName(json), t => File.WriteAllText(t, changed));
                        }
                }

                if (Directory.Exists(Paths.Mods))
                {
                    string root = Path.GetFullPath(Paths.Mods).TrimEnd(Path.DirectorySeparatorChar);
                    foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                    {
                        string relative = file.Substring(root.Length + 1).Replace('\\', '/');
                        // Programs and libraries are not texture/sound mods; never drop them into the game.
                        string ext = Path.GetExtension(file).ToLowerInvariant();
                        if (ext == ".exe" || ext == ".dll") { Log.Write("Skipped mod file " + relative); continue; }
                        put(relative, t => File.Copy(file, t, true));
                    }
                }
            }

            if (settings.ApplyFlags && settings.Flags.Count > 0)
                put(FlagFile, t => File.WriteAllText(t, FastFlags.ToJson(settings.Flags)));
        }

        public static void Restore(string version)
        {
            string dir = Installer.VersionDir(version);
            string backup = Path.Combine(Paths.Backups, version);
            string manifest = Path.Combine(backup, "manifest.txt");
            if (!File.Exists(manifest)) return;

            foreach (var line in File.ReadAllLines(manifest))
            {
                if (line.Length < 3) continue;
                string relative = line.Substring(2);
                string target = Paths.Inside(dir, relative);
                if (File.Exists(target)) File.SetAttributes(target, FileAttributes.Normal);
                if (line[0] == 'A') { if (File.Exists(target)) File.Delete(target); }
                else
                {
                    string saved = Paths.Inside(Path.Combine(backup, "files"), relative);
                    if (File.Exists(saved)) File.Copy(saved, target, true);
                }
            }
            Directory.Delete(backup, true);
        }
    }
}
