using System.Text;
using MacroHid.Core;
using MacroHid.Runtime;

internal static class UnlockerConfigTests
{
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    private static void Fails(Action action) { try { action(); } catch (InvalidOperationException) { return; } catch (IOException) { return; } throw new Exception("Expected failure"); }
    internal static void Run()
    {
        string directory = Path.Combine(Path.GetTempPath(), "Macro 配置 测试 " + Guid.NewGuid().ToString("N"));
        string oldRoot = UnlockerConfiguration.Root;
        string oldSettingsDirectory = UnlockerConfiguration.SettingsDirectory;
        Directory.CreateDirectory(directory); UnlockerConfiguration.Root = Path.Combine(directory, "state");
        UnlockerConfiguration.SettingsDirectory = Path.Combine(directory, "settings");
        try
        {
            foreach (var encoding in new[] { new UTF8Encoding(false), new UTF8Encoding(true), Encoding.Unicode, Encoding.BigEndianUnicode, Encoding.Latin1 })
            {
                const string content = "; 中文说明\r\n[Settings]\r\nenableFps = 1\r\ntargetFps = 0151 ; keep\r\nother=151\r\n";
                byte[] before = encoding.GetPreamble().Concat(encoding.GetBytes(content)).ToArray();
                var ini = new FpsIni(before, FpsBackend.Ky3);
                Require(ini.Target == 151 && ini.Enabled, "parse encoding");
                byte[] expected = encoding.GetPreamble().Concat(encoding.GetBytes(content.Replace("0151 ;", "60 ;"))).ToArray();
                Require(ini.WithTarget(60).SequenceEqual(expected), "preserve bytes/BOM/comments/newlines");
            }
            Fails(() => _ = new FpsIni(Encoding.UTF8.GetBytes("[Settings]\ntargetFps=151\ntargetFps=60\nenableFps=1"), FpsBackend.Ky3).Target);
            Fails(() => _ = new FpsIni(Encoding.UTF8.GetBytes("[Settings]\ntargetFps=abc"), FpsBackend.Ky3).Target);
            Fails(() => _ = new FpsIni(Encoding.UTF8.GetBytes("[Other]\ntargetFps=151"), FpsBackend.Ky3).Target);
            string fufu = Path.Combine(directory, "config.ini");
            const string initial = "[FpsUnlock]\r\nValue = 1\r\n[TargetFps]\r\nValue = 10000\r\n[Other]\r\nValue = 7\r\n";
            File.WriteAllText(fufu, initial, new UTF8Encoding(false));
            using (var owner = new ConfigFpsChannel(fufu, FpsBackend.Fufu))
            {
                using var other = new ConfigFpsChannel(fufu, FpsBackend.Fufu);
                owner.Write(117); owner.Write(0); Require(owner.Read() == 999, "set/update");
                Fails(() => other.Write(60));
                owner.Restore(10000);
            }
            Require(File.ReadAllText(fufu) == initial, "exact restore and neighbors");
            using (var crashed = new ConfigFpsChannel(fufu, FpsBackend.Fufu)) { crashed.Write(117); crashed.Write(60); }
            Require(UnlockerConfiguration.RecoverPending().Count == 1, "recover record");
            Require(File.ReadAllText(fufu) == initial, "crash restores initial not last update");
            using (var owner = new ConfigFpsChannel(fufu, FpsBackend.Fufu))
            {
                owner.Write(117);
                File.WriteAllText(fufu, initial.Replace("10000", "90"));
                Fails(owner.Check); Fails(() => owner.Restore(10000));
            }
            Require(new FpsIni(File.ReadAllBytes(fufu), FpsBackend.Fufu).Target == 90, "external target preserved");
            Require(Directory.GetFiles(UnlockerConfiguration.Root, "*.conflict-*").Length == 1, "conflict archived");
            File.WriteAllText(fufu, initial);
            using (var crashed = new ConfigFpsChannel(fufu, FpsBackend.Fufu)) crashed.Write(117);
            File.WriteAllText(fufu, initial.Replace("10000", "90"));
            Require(UnlockerConfiguration.RecoverPending().Single().Contains("保留"), "crash external conflict");
            string ky3 = Path.Combine(directory, "dll_config.ini");
            File.WriteAllText(ky3, "[Settings]\nenableFps=1\ntargetFps=151\nother=45\n");
            using (var owner = new ConfigFpsChannel(ky3, FpsBackend.Ky3))
            {
                owner.Write(29); Require(new FpsIni(File.ReadAllBytes(ky3), FpsBackend.Ky3).Target == 29, "KY3 accepts targets below 30");
                owner.Write(1); Require(new FpsIni(File.ReadAllBytes(ky3), FpsBackend.Ky3).Target == 1, "KY3 accepts 1 FPS");
                Fails(() => owner.Write(1001)); Fails(() => owner.Write(-1)); owner.Write(60);
                DateTime stamp = File.GetLastWriteTimeUtc(ky3); owner.Write(60);
                Require(File.GetLastWriteTimeUtc(ky3) == stamp, "same target no disk write");
                File.AppendAllText(ky3, "newSetting=1\n"); owner.Restore(151);
                Require(File.ReadAllText(ky3).EndsWith("newSetting=1\n"), "preserve concurrent unrelated setting");
            }
            using (var owner = new ConfigFpsChannel(ky3, FpsBackend.Ky3))
            {
                using var acquired = new ManualResetEventSlim();
                var shortWriter = Task.Run(() =>
                {
                    using var file = new FileStream(ky3, FileMode.Open, FileAccess.Read, FileShare.None);
                    acquired.Set(); Thread.Sleep(60);
                });
                acquired.Wait(); owner.Write(60); shortWriter.GetAwaiter().GetResult();
                owner.Write(60);
                using (var locked = new FileStream(ky3, FileMode.Open, FileAccess.Read, FileShare.None)) Fails(() => owner.Restore(151));
                Require(Directory.GetFiles(UnlockerConfiguration.Root, "*.recovery.json").Length == 1, "failed restore retains recovery");
                owner.Restore(151);
            }
            GameMemoryFpsSession.ResetForTests();
            try
            {
                GameMemoryFpsSession.TestOpenChannel = () => new ConfigFpsChannel(ky3, FpsBackend.Ky3);
                using (var scope = new PlaybackEffectScope())
                {
                    Require(GameMemoryFpsSession.TryApply(new(60, YsrFpsAction.Start, FpsBackend.Ky3), out _), "real config session start");
                    using (var otherScope = new PlaybackEffectScope())
                    {
                        Require(!GameMemoryFpsSession.TryStop(out _), "scope prevents foreign restore");
                        Require(GameMemoryFpsSession.RestoreOnShutdown(out _), "shutdown restores across scopes");
                    }
                }
                Require(new FpsIni(File.ReadAllBytes(ky3), FpsBackend.Ky3).Target == 151, "shutdown actual config restore");
                using (var scope = new PlaybackEffectScope())
                    Require(GameMemoryFpsSession.TryApply(new(60, YsrFpsAction.Start, FpsBackend.Ky3), out _), "scope start");
                Require(new FpsIni(File.ReadAllBytes(ky3), FpsBackend.Ky3).Target == 151, "scope cleanup actual config restore");
                using var faulted = new ManualResetEventSlim();
                Action<FpsBackend, string> handler = (backend, _) => { if (backend == FpsBackend.Ky3) faulted.Set(); };
                UnlockerConfiguration.Faulted += handler;
                try
                {
                    using var scope = new PlaybackEffectScope();
                    Require(GameMemoryFpsSession.TryApply(new(60, YsrFpsAction.Start, FpsBackend.Ky3), out _), "monitor start");
                    ConfigFpsChannel.ReplaceTarget(ky3, FpsBackend.Ky3, 60, 90);
                    Require(faulted.Wait(TimeSpan.FromSeconds(5)), "background monitor reports conflict");
                    Require(GameMemoryFpsSession.LastError?.Contains("其他程序") == true, "monitor records conflict");
                    Require(GameMemoryFpsSession.TryStop(out _), "conflicting session released");
                    Require(new FpsIni(File.ReadAllBytes(ky3), FpsBackend.Ky3).Target == 90, "monitor never overwrites external target");
                }
                finally { UnlockerConfiguration.Faulted -= handler; }
            }
            finally { GameMemoryFpsSession.ResetForTests(); }
            string another = Path.Combine(directory, "second"); Directory.CreateDirectory(another);
            File.WriteAllText(Path.Combine(directory, UnlockerConfiguration.PluginName(FpsBackend.Ky3)), "fixture");
            File.Copy(ky3, Path.Combine(another, "dll_config.ini"));
            File.WriteAllText(Path.Combine(another, UnlockerConfiguration.PluginName(FpsBackend.Ky3)), "fixture");
            Require(UnlockerConfiguration.FindDirectories(FpsBackend.Ky3, new[] { directory, another }).Length == 2, "multiple candidates");
            Require(UnlockerConfiguration.FindDirectories(FpsBackend.Ky3, new[] { directory, directory }).Length == 1, "deduplicate");
            UnlockerConfiguration.AtomicText(Path.Combine(UnlockerConfiguration.Root, "settings.json"),
                System.Text.Json.JsonSerializer.Serialize(new UnlockerSettings(directory, directory)));
            Require(UnlockerConfiguration.Load().Ky3Directory == directory, "Studio falls back to Workbench settings");
            UnlockerConfiguration.Save(new(directory, another, true));
            Require(UnlockerConfiguration.Load() == new UnlockerSettings(directory, another, true), "local settings persistence");
            UnlockerConfiguration.ValidateKy3(directory);
            UnlockerConfiguration.Save(new(directory, directory, false));
            Fails(() => ConfigFpsChannel.Open(FpsBackend.Ky3).Dispose());
            UnlockerConfiguration.Save(new(directory, directory));
            CheckConfigPlayback(directory, ky3, FpsBackend.Ky3, "[Settings]\nenableFps=1\ntargetFps=116\nother=45\n");
            File.WriteAllText(ky3, "[Settings]\nenableFps=1\ntargetFps=12\n");
            using (var crashed = ConfigFpsChannel.Open(FpsBackend.Ky3)) crashed.Write(178);
            Require(UnlockerConfiguration.RecoverPending().Count == 1
                && UnlockerConfiguration.ReadConfigurationTarget(FpsBackend.Ky3, directory) == 12,
                "recover KY3 original targets below 30 FPS");
            string fufuDll = Path.Combine(directory, UnlockerConfiguration.PluginName(FpsBackend.Fufu));
            File.WriteAllText(fufuDll, "first Fufu build fixture");
            CheckConfigPlayback(directory, fufu, FpsBackend.Fufu, initial.Replace("10000", "120"));
            File.WriteAllText(fufu, initial);
            using (var owner = ConfigFpsChannel.Open(FpsBackend.Fufu))
            {
                owner.Write(178);
                Require(owner.Read() == 178, "Fufu config can be updated without a recognized DLL hash");
                File.WriteAllText(fufuDll, "updated Fufu build fixture");
                owner.Write(179);
                Require(owner.Read() == 179, "Fufu DLL updates do not disrupt config writes");
                owner.Restore(10000);
            }
            Require(File.ReadAllText(fufu) == initial, "Fufu still restores the original config");
            foreach (string invalid in new[]
            {
                initial.Replace("Value = 1\r\n", "Value = 0\r\n"),
                initial.Replace("[TargetFps]", "[OtherTarget]"),
                initial.Replace("Value = 10000", "Value = 10000\r\nValue = 178"),
                initial.Replace("Value = 10000", "Value = 100001")
            })
            {
                File.WriteAllText(fufu, invalid);
                Fails(() => ConfigFpsChannel.Open(FpsBackend.Fufu).Dispose());
                Require(File.ReadAllText(fufu) == invalid, "invalid Fufu config is rejected before writes");
            }
            string? fixture = Environment.GetEnvironmentVariable("MACROHID_KY3_PATCH_FIXTURE");
            var fixtures = (Environment.GetEnvironmentVariable("MACROHID_KY3_PATCH_FIXTURES") ?? fixture ?? "")
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < fixtures.Length; i++)
            {
                string variantRoot = Path.Combine(directory, "variant-" + i);
                Directory.CreateDirectory(variantRoot);
                PatchTests(fixtures[i], variantRoot);
            }
            if (fixtures.Length > 1)
            {
                // A launcher update can leave a valid backup from an older supported build.
                string current = Path.Combine(directory, "updated-plugin.dll");
                byte[] latest = File.ReadAllBytes(fixtures[0]);
                File.WriteAllBytes(current, latest);
                File.WriteAllBytes(current + ".macro-original.bak", File.ReadAllBytes(fixtures[1]));
                Ky3ReloadPatch.TestGameRunning = () => false;
                Ky3ReloadPatch.Install(current);
                Require(File.ReadAllBytes(current + ".macro-original.bak").SequenceEqual(latest), "stale supported backup refreshed to current original");
                Ky3ReloadPatch.Restore(current);
                Require(File.ReadAllBytes(current).SequenceEqual(latest), "updated plugin restored without downgrading");
            }
        }
        finally
        {
            Ky3ReloadPatch.TestGameRunning = null; UnlockerConfiguration.Root = oldRoot;
            UnlockerConfiguration.SettingsDirectory = oldSettingsDirectory;
            // Only the freshly created test directory is removed.
            if (!Path.GetFullPath(directory).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) throw new Exception("Unsafe test cleanup path");
            Directory.Delete(directory, true);
        }
    }
    private static void CheckConfigPlayback(string directory, string path, FpsBackend backend, string initial)
    {
        File.WriteAllText(path, initial);
        var dll = Path.Combine(directory, UnlockerConfiguration.PluginName(backend));
        var before = File.ReadAllBytes(dll);
        void Apply(int fps, YsrFpsAction action)
        {
            if (!YsrFpsSession.TryApply(new(fps, action, backend), out string? error))
                throw new Exception($"{backend} {action}: {error}");
        }
        using (new PlaybackEffectScope())
        {
            Apply(60, YsrFpsAction.Start);
            Require(UnlockerConfiguration.ReadConfigurationTarget(backend, directory) == 60, "apply via normal playback");
            Apply(178, YsrFpsAction.Start);
            Require(UnlockerConfiguration.ReadConfigurationTarget(backend, directory) == 178, "update target");
            Apply(0, YsrFpsAction.Stop);
            Require(File.ReadAllText(path) == initial, "explicit restore uses first target");
            Apply(0, YsrFpsAction.Start);
            Require(UnlockerConfiguration.ReadConfigurationTarget(backend, directory) == 999, "zero maps to unlimited");
        }
        Require(File.ReadAllText(path) == initial, "playback cleanup restores original config");
        Require(File.ReadAllBytes(dll).SequenceEqual(before), "config mode never changes the plugin");
        using var owner = ConfigFpsChannel.Open(backend);
        File.WriteAllText(path, backend == FpsBackend.Ky3
            ? initial.Replace("enableFps=1", "enableFps=0") : initial.Replace("Value = 1\r\n", "Value = 0\r\n"));
        Fails(() => owner.Write(owner.Read()));
        Fails(() => ConfigFpsChannel.Open(backend).Dispose());
    }

    private static void PatchTests(string fixture, string root)
    {
        byte[] original = File.ReadAllBytes(fixture), patched = Ky3ReloadPatch.Build(original);
        string patchedPath = Path.Combine(root, "patched-check.dll"); File.WriteAllBytes(patchedPath, patched);
        Require(Ky3ReloadPatch.Inspect(patchedPath) == Ky3PatchState.Patched, "exact known patch");
        Require(original.Length == patched.Length, "size preserved");
        Fails(() => Ky3ReloadPatch.Build(patched));
        var altered = (byte[])original.Clone(); altered[^1] ^= 1; Fails(() => Ky3ReloadPatch.Build(altered));
        string plugin = Path.Combine(root, UnlockerConfiguration.PluginName(FpsBackend.Ky3));
        string config = Path.Combine(root, UnlockerConfiguration.ConfigName(FpsBackend.Ky3));
        const string configuration = "[Settings]\r\nenableFps=1\r\ntargetFps=151\r\n";
        File.WriteAllBytes(plugin, original);
        File.WriteAllText(config, configuration);
        UnlockerConfiguration.Save(new(Ky3Directory: root, AllowSlowKy3: true));
        UnlockerConfiguration.ValidateKy3(root);
        Require(File.ReadAllBytes(plugin).SequenceEqual(original), "fallback validation does not patch DLL");
        UnlockerConfiguration.Save(new(Ky3Directory: root, AllowSlowKy3: false));
        Fails(() => UnlockerConfiguration.ValidateKy3(root));
        File.WriteAllBytes(plugin, patched);
        UnlockerConfiguration.ValidateKy3(root);
        Require(File.ReadAllText(config) == configuration, "version validation does not modify configuration");
        string dll = Path.Combine(root, "patch-test.dll"); File.WriteAllBytes(dll, original);
        Ky3ReloadPatch.TestGameRunning = () => true; Fails(() => Ky3ReloadPatch.Install(dll));
        Require(File.ReadAllBytes(dll).SequenceEqual(original), "game-running rejection");
        Ky3ReloadPatch.TestGameRunning = () => false;
        using (var locked = new FileStream(dll, FileMode.Open, FileAccess.Read, FileShare.Read)) Fails(() => Ky3ReloadPatch.Install(dll));
        Require(File.ReadAllBytes(dll).SequenceEqual(original) && !File.Exists(dll + ".macro-original.bak"), "failed install unchanged");
        Ky3ReloadPatch.Install(dll); Ky3ReloadPatch.Install(dll);
        Require(Ky3ReloadPatch.Inspect(dll) == Ky3PatchState.Patched, "repeat install");
        Require(File.ReadAllBytes(dll + ".macro-original.bak").SequenceEqual(original), "backup exact");
        Ky3ReloadPatch.Restore(dll); Require(File.ReadAllBytes(dll).SequenceEqual(original), "restore DLL");
        Console.WriteLine($"PASS verified KY3 fixture {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(original))}: configuration validation, patch and exact restore");
    }
}
