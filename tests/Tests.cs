using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using RoTrap;

class Sync : IProgress<Progress> { public void Report(Progress p) { } }

class Tests
{
    static int failed;
    static void Check(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (!ok) failed++; }
    static bool Throws(Action a) { try { a(); return false; } catch { return true; } }

    static byte[] Zip(params string[] pairs)
    {
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
            for (int i = 0; i < pairs.Length; i += 2)
                using (var w = new StreamWriter(z.CreateEntry(pairs[i]).Open())) w.Write(pairs[i + 1]);
        return ms.ToArray();
    }

    static int Main()
    {
        Paths.Base = Path.Combine(Path.GetTempPath(), "rotrap-test-" + Guid.NewGuid().ToString("N"));
        var files = new Dictionary<string, byte[]>();
        var version = "version-abc123";
        Action<string> publish = v =>
        {
            var app = Zip("RobloxPlayerBeta.exe", "fake");
            var fonts = Zip("families\\Arial.json", "{\"faces\":[{\"assetId\": \"rbxasset://fonts/arial.ttf\"}]}");
            var tex = Zip("Cursors\\KeyboardMouse\\ArrowCursor.png", "original");
            var m = new StringBuilder("v0\r\n");
            foreach (var p in new[] { new { n = "RobloxApp.zip", d = app }, new { n = "content-fonts.zip", d = fonts },
                                      new { n = "content-textures2.zip", d = tex }, new { n = "RobloxPlayerInstaller.exe", d = app } })
            {
                var tmp = Path.GetTempFileName(); File.WriteAllBytes(tmp, p.d);
                m.Append(p.n + "\r\n" + Installer.Md5(tmp) + "\r\n" + p.d.Length + "\r\n100\r\n"); File.Delete(tmp);
                files["/channel/common/" + v + "-" + p.n] = p.d;
            }
            files["/channel/common/" + v + "-rbxPkgManifest.txt"] = Encoding.UTF8.GetBytes(m.ToString());
            files["/version"] = Encoding.UTF8.GetBytes("{\"clientVersionUpload\":\"" + v + "\"}");
        };
        publish(version);

        var listener = new HttpListener();
        listener.Prefixes.Add("http://127.0.0.1:18765/"); listener.Start();
        new Thread(() =>
        {
            while (listener.IsListening)
            {
                try
                {
                    var c = listener.GetContext(); byte[] body;
                    if (files.TryGetValue(c.Request.Url.AbsolutePath, out body)) c.Response.OutputStream.Write(body, 0, body.Length);
                    else c.Response.StatusCode = 404;
                    c.Response.Close();
                }
                catch { }
            }
        }) { IsBackground = true }.Start();

        var installer = new Installer { VersionUrl = "http://127.0.0.1:18765/version", Mirrors = new[] { "http://127.0.0.1:18765/bad", "http://127.0.0.1:18765" } };
        var s = new Settings();
        var got = installer.EnsureLatest(s, new Sync(), CancellationToken.None, false).Result;
        var dir = Installer.VersionDir(got);
        var cursor = Path.Combine(dir, "content/textures/Cursors/KeyboardMouse/ArrowCursor.png");
        var family = Path.Combine(dir, "content/fonts/families/Arial.json");
        var flags = Path.Combine(dir, "ClientSettings/ClientAppSettings.json");
        Check(got == version && Installer.IsInstalled(got) && File.Exists(cursor), "install from mirror fallback, backslash zip paths");
        Check(Settings.Load().InstalledVersion == version, "settings persisted");

        var mod = Path.Combine(Paths.Mods, "content/textures/Cursors/KeyboardMouse/ArrowCursor.png");
        Directory.CreateDirectory(Path.GetDirectoryName(mod)); File.WriteAllText(mod, "modded");
        File.WriteAllText(Path.Combine(Paths.Mods, "evil.dll"), "x");
        var font = Path.Combine(Paths.Base, "CustomFont.ttf"); File.WriteAllText(font, "font");
        s.CustomFont = font; s.Flags["FIntDebugForceMSAASamples"] = "4";
        Mods.Apply(got, s); Mods.Apply(got, s);
        Check(File.ReadAllText(cursor) == "modded", "mod applied");
        Check(File.ReadAllText(family).Contains("RoTrapCustomFont.ttf"), "font family rewritten");
        Check(File.ReadAllText(flags).Contains("\"FIntDebugForceMSAASamples\":\"4\""), "flags written");
        Check(!File.Exists(Path.Combine(dir, "evil.dll")), "dll mods skipped");
        s.ApplyMods = false; s.ApplyFlags = false; Mods.Apply(got, s);
        Check(File.ReadAllText(cursor) == "original" && File.ReadAllText(family).Contains("arial.ttf") && !File.Exists(flags), "everything restored");

        files.Remove("/version");
        Check(installer.EnsureLatest(s, new Sync(), CancellationToken.None, false).Result == version, "offline uses installed copy");

        publish("version-def456");
        var next = installer.EnsureLatest(s, new Sync(), CancellationToken.None, false).Result;
        Check(next == "version-def456" && !Directory.Exists(dir), "update installs new and removes old");

        publish("version-bad000");
        files["/channel/common/version-bad000-RobloxApp.zip"] = new byte[] { 1, 2, 3 };
        foreach (var f in Directory.GetFiles(Paths.Downloads)) File.Delete(f);
        Check(Throws(() => installer.EnsureLatest(s, new Sync(), CancellationToken.None, false).Wait())
              && !Installer.IsInstalled("version-bad000") && s.InstalledVersion == next, "corrupt download rejected");

        var zip = Path.GetTempFileName(); File.WriteAllBytes(zip, Zip("..\\..\\escape.txt", "x"));
        Check(Throws(() => Installer.Extract(zip, Path.Combine(Paths.Base, "a/b"))), "zip path traversal blocked");
        Check(LaunchUri.IsValid("roblox-player:1+launchmode:play+gameinfo:abc") && LaunchUri.IsValid("roblox://placeId=1")
              && !LaunchUri.IsValid("roblox-player:x\" --evil") && !LaunchUri.IsValid("http://x"), "link validation");
        Check(Throws(() => FastFlags.Parse("{\"a\":{}}")) && FastFlags.Parse("{\"a\":true}")["a"] == "True" && FastFlags.Allowed.Length == 18, "flag parsing");

        var bs = new Settings { ApplyFlags = false };
        bs.Flags["FFlagDebugSkyGray"] = "True";
        Boost.SetPreset(bs, true);
        bool on = Boost.PresetOn(bs) && bs.ApplyFlags;
        Boost.SetPreset(bs, false);
        Check(on && bs.Flags.Count == 1 && System.Linq.Enumerable.All(new[] { "FIntFRMMaxGrassDistance", "FIntDebugForceMSAASamples" }, f => Array.IndexOf(FastFlags.Allowed, f) >= 0), "performance preset on and off");
        var ping = Boost.Summarise(new long[] { 20, -1, 30, 20 });
        Check(ping.Lost == 1 && ping.Jitter == 10 && Boost.Advice(null, ping).Contains("unsteady"), "ping summary and advice");

        listener.Stop(); Directory.Delete(Paths.Base, true); File.Delete(zip);
        return failed;
    }
}
