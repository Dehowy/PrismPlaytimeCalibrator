using System.Text;
using PrismPlaytimeCalibrator.Core.Models;
using PrismPlaytimeCalibrator.Core.Services;

namespace PrismPlaytimeCalibrator.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        if (args.Any(a => string.Equals(a, "--smoke-real", StringComparison.OrdinalIgnoreCase)))
        {
            return await RunRealSmokeTestAsync();
        }

        Console.WriteLine("=== PrismPlaytimeCalibrator 单元测试 ===");
        Console.WriteLine();

        RunTest("1. MinecraftStatsParser - 1.17+ minecraft:play_time (真实样本)", TestStatsParserModern);
        RunTest("2. MinecraftStatsParser - 1.13–1.16 minecraft:play_one_minute", TestStatsParserMid);
        RunTest("3. MinecraftStatsParser - ≤1.12.2 扁平 stat.playOneMinute（数字 & 对象）", TestStatsParserLegacy);
        RunTest("4. MinecraftStatsParser - 优先级 play_time > play_one_minute > stat.playOneMinute", TestStatsParserPriority);
        RunTest("5. MinecraftStatsParser - 缺失键值 / 损坏 JSON / 负数钳制", TestStatsParserEdgeCases);
        RunTest("6. TimeFormatHelper - 多世界先累加刻再转换秒 & 格式化", TestTimeFormatAndRounding);
        RunTest("7. InstanceConfigService - 行级替换保留 CRLF / 无 BOM / [UI] 转义", TestInstanceConfigPreserveFormat);
        RunTest("8. InstanceConfigService - 缺少 totalTimePlayed 时插入 [General] 末尾", TestInstanceConfigInsertMissingKey);
        RunTest("9. PrismLocatorService - 解析相对/绝对 InstanceDir 与便携模式", TestPrismLocatorConfigParsing);
        await RunTestAsync("10. PrismScannerService - 模拟多版本整合包与分组/玩家缓存扫描", TestScannerMultiVersionAsync);
        RunTest("11. BackupService - 备份、修改与字节级还原", TestBackupAndRestore);
        RunTest("12. PlaytimeTransferService - 转移量取源 Prism 记录 totalTimePlayed（与存档统计无关）", TestTransferAmountFromPrismRecord);
        RunTest("13. PlaytimeTransferService - Move 转移源归零、目标累加 & 缺失键按 0 处理", TestTransferMove);
        RunTest("14. PlaytimeTransferService - Copy 转移目标增加且源文件字节不变", TestTransferCopy);
        RunTest("15. PlaytimeTransferService - 源 totalTimePlayed 为 0 或缺键时拒绝转移", TestTransferSourceRecordIsZero);
        RunTest("16. PlaytimeTransferService - 同实例 / 源或目标不存在 / 缺 instance.cfg 预检拒绝", TestTransferPrecheckFailures);
        RunTest("17. PlaytimeTransferService - 时间戳冲突检测拒绝写入并保证两侧不变", TestTransferTimestampConflict);
        RunTest("18. PlaytimeTransferService - 转移前自动为源与目标各生成一条备份", TestTransferBackupsCreated);
        RunTest("19. PlaytimeTransferService - 源无有效存档统计时仍按 Prism 记录转移", TestTransferNoValidStats);
        RunTest("20. PlaytimeTransferService - Move 后源归零，重复转移被拒绝", TestTransferRepeatAfterMoveRejected);

        Console.WriteLine();
        Console.WriteLine($"结果：通过 {_passed} 项，失败 {_failed} 项。");
        return _failed == 0 ? 0 : 1;
    }

    private static void RunTest(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}");
            Console.WriteLine($"       {ex.Message}");
        }
    }

    private static async Task RunTestAsync(string name, Func<Task> test)
    {
        try
        {
            await test();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}");
            Console.WriteLine($"       {ex.Message}");
        }
    }

    private static void TestStatsParserModern()
    {
        const string json = """
            {"stats":{"minecraft:custom":{"minecraft:time_since_rest":100,"minecraft:leave_game":1,"minecraft:play_time":100,"minecraft:time_since_death":100,"minecraft:total_world_time":361}},"DataVersion":3465}
            """;

        var result = MinecraftStatsParser.ParseJson(json);
        AssertEqual(PlayTimeKeyType.MinecraftPlayTime, result.KeyType, "KeyType");
        AssertEqual(100L, result.Ticks, "Ticks");
        AssertEqual(5L, TimeFormatHelper.TicksToSeconds(result.Ticks), "Seconds");
    }

    private static void TestStatsParserMid()
    {
        const string json = """
            {"stats":{"minecraft:custom":{"minecraft:play_one_minute":72000}},"DataVersion":2586}
            """;

        var result = MinecraftStatsParser.ParseJson(json);
        AssertEqual(PlayTimeKeyType.MinecraftPlayOneMinute, result.KeyType, "KeyType");
        AssertEqual(72000L, result.Ticks, "Ticks");
        AssertEqual(3600L, TimeFormatHelper.TicksToSeconds(result.Ticks), "Seconds");
    }

    private static void TestStatsParserLegacy()
    {
        const string flatNumberJson = """
            {"stat.walkOneCm":12345,"stat.playOneMinute":36000}
            """;

        var r1 = MinecraftStatsParser.ParseJson(flatNumberJson);
        AssertEqual(PlayTimeKeyType.StatPlayOneMinute, r1.KeyType, "Legacy number KeyType");
        AssertEqual(36000L, r1.Ticks, "Legacy number Ticks");
        AssertEqual(1800L, TimeFormatHelper.TicksToSeconds(r1.Ticks), "Legacy number Seconds");

        const string wrappedObjJson = """
            {"stat.playOneMinute":{"value":24000}}
            """;

        var r2 = MinecraftStatsParser.ParseJson(wrappedObjJson);
        AssertEqual(PlayTimeKeyType.StatPlayOneMinute, r2.KeyType, "Legacy wrapped KeyType");
        AssertEqual(24000L, r2.Ticks, "Legacy wrapped Ticks");
        AssertEqual(1200L, TimeFormatHelper.TicksToSeconds(r2.Ticks), "Legacy wrapped Seconds");
    }

    private static void TestStatsParserPriority()
    {
        const string bothNestedJson = """
            {"stats":{"minecraft:custom":{"minecraft:play_one_minute":999,"minecraft:play_time":200}},"stat.playOneMinute":888}
            """;

        var r = MinecraftStatsParser.ParseJson(bothNestedJson);
        AssertEqual(PlayTimeKeyType.MinecraftPlayTime, r.KeyType, "Priority KeyType");
        AssertEqual(200L, r.Ticks, "Priority Ticks");

        const string midOverLegacyJson = """
            {"stats":{"minecraft:custom":{"minecraft:play_one_minute":400}},"stat.playOneMinute":888}
            """;

        var r2 = MinecraftStatsParser.ParseJson(midOverLegacyJson);
        AssertEqual(PlayTimeKeyType.MinecraftPlayOneMinute, r2.KeyType, "Mid priority KeyType");
        AssertEqual(400L, r2.Ticks, "Mid priority Ticks");
    }

    private static void TestStatsParserEdgeCases()
    {
        var notFound = MinecraftStatsParser.ParseJson("""{"stats":{"minecraft:custom":{"minecraft:leave_game":3}}}""");
        AssertEqual(PlayTimeKeyType.NotFound, notFound.KeyType, "NotFound KeyType");
        AssertEqual(0L, notFound.Ticks, "NotFound Ticks");

        var corrupt = MinecraftStatsParser.ParseJson("{broken json");
        AssertEqual(PlayTimeKeyType.ParseError, corrupt.KeyType, "ParseError KeyType");
        AssertTrue(!string.IsNullOrWhiteSpace(corrupt.ErrorMessage), "ParseError should have message");

        var empty = MinecraftStatsParser.ParseJson("   ");
        AssertEqual(PlayTimeKeyType.ParseError, empty.KeyType, "Empty KeyType");

        var negative = MinecraftStatsParser.ParseJson("""{"stat.playOneMinute":-50}""");
        AssertEqual(PlayTimeKeyType.StatPlayOneMinute, negative.KeyType, "Negative KeyType");
        AssertEqual(0L, negative.Ticks, "Negative clamped to 0");
    }

    private static void TestTimeFormatAndRounding()
    {
        // 两个世界各 15 刻：逐个舍入是 1+1=2，若各 14 刻逐个舍入是 1+1=2 但总刻 28 => 1 秒
        long totalTicks = 14 + 14;
        AssertEqual(1L, TimeFormatHelper.TicksToSeconds(totalTicks), "Sum ticks before rounding (28 -> 1s)");
        AssertEqual(2L, TimeFormatHelper.TicksToSeconds(15 + 15), "Sum ticks before rounding (30 -> 2s)");
        AssertEqual(1L, TimeFormatHelper.TicksToSeconds(10), "Half second rounds away from zero");

        AssertEqual("0 秒", TimeFormatHelper.FormatDuration(0), "0s");
        AssertEqual("5 秒", TimeFormatHelper.FormatDuration(5), "5s");
        AssertEqual("43分 18秒", TimeFormatHelper.FormatDuration(43 * 60 + 18), "43m 18s");
        AssertEqual("2小时 43分 18秒", TimeFormatHelper.FormatDuration(9798), "9798s");
        AssertEqual("125小时 05分 02秒", TimeFormatHelper.FormatDuration(125 * 3600 + 302), "125h");
        AssertEqual("+2小时 10分 00秒", TimeFormatHelper.FormatSignedDelta(7800), "+delta");
        AssertEqual("-1小时 05分 12秒", TimeFormatHelper.FormatSignedDelta(-3912), "-delta");
        AssertEqual("一致 (0 秒)", TimeFormatHelper.FormatSignedDelta(0), "0 delta");
    }

    private static void TestInstanceConfigPreserveFormat()
    {
        var tempDir = CreateTempDir();
        try
        {
            var cfgPath = Path.Combine(tempDir, "instance.cfg");
            var originalText =
                "[General]\r\n" +
                "InstanceType=OneSix\r\n" +
                "name=GTL增强版 4.0 + HK3GTL1.4.8 + GTLEL0.2.1\r\n" +
                "totalTimePlayed=9798\r\n" +
                "lastTimePlayed=5388\r\n" +
                "RecordGameTime=true\r\n" +
                "CountGameTime=true\r\n" +
                "\r\n" +
                "[UI]\r\n" +
                "mods_Page\\ColumnSizes=\"{\\\"Last Modified\\\":100,\\\"Provider\\\":100}\"\r\n" +
                "mods_Page\\ColumnsOverride=false\r\n";

            var utf8NoBom = new UTF8Encoding(false);
            File.WriteAllBytes(cfgPath, utf8NoBom.GetBytes(originalText));

            var read = InstanceConfigService.ReadConfig(cfgPath);
            AssertEqual("GTL增强版 4.0 + HK3GTL1.4.8 + GTLEL0.2.1", read.Name, "Name");
            AssertEqual(9798L, read.TotalTimePlayedSeconds, "TotalTimePlayed");
            AssertTrue(read.HasTotalTimePlayedKey, "HasTotalTimePlayedKey");

            // 覆盖写入 5
            InstanceConfigService.UpdateTotalTimePlayed(cfgPath, 5);
            var updatedBytes = File.ReadAllBytes(cfgPath);
            AssertTrue(!(updatedBytes.Length >= 3 && updatedBytes[0] == 0xEF && updatedBytes[1] == 0xBB && updatedBytes[2] == 0xBF),
                "Should not add UTF-8 BOM");
            var updatedText = utf8NoBom.GetString(updatedBytes);
            var expectedText = originalText.Replace("totalTimePlayed=9798", "totalTimePlayed=5");
            AssertEqual(expectedText, updatedText, "Byte-exact preservation except totalTimePlayed");

            // 累加逻辑验证：5 + 100 = 105
            var reloaded = InstanceConfigService.ReadConfig(cfgPath);
            var accumulated = reloaded.TotalTimePlayedSeconds + 100;
            InstanceConfigService.UpdateTotalTimePlayed(cfgPath, accumulated);
            var reloaded2 = InstanceConfigService.ReadConfig(cfgPath);
            AssertEqual(105L, reloaded2.TotalTimePlayedSeconds, "Accumulated totalTimePlayed");
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    private static void TestInstanceConfigInsertMissingKey()
    {
        var tempDir = CreateTempDir();
        try
        {
            var cfgPath = Path.Combine(tempDir, "instance.cfg");
            var originalText =
                "[General]\r\n" +
                "InstanceType=OneSix\r\n" +
                "name=\"测试\\\"实例\\\"\"\r\n" +
                "\r\n" +
                "[UI]\r\n" +
                "mods_Page\\ColumnsOverride=false\r\n";

            var utf8NoBom = new UTF8Encoding(false);
            File.WriteAllBytes(cfgPath, utf8NoBom.GetBytes(originalText));

            var read = InstanceConfigService.ReadConfig(cfgPath);
            AssertEqual("测试\"实例\"", read.Name, "Unescaped Qt quoted name");
            AssertTrue(!read.HasTotalTimePlayedKey, "Should detect missing key");
            AssertEqual(0L, read.TotalTimePlayedSeconds, "Default totalTimePlayed");

            InstanceConfigService.UpdateTotalTimePlayed(cfgPath, 3600);
            var updatedText = utf8NoBom.GetString(File.ReadAllBytes(cfgPath));
            var expectedText =
                "[General]\r\n" +
                "InstanceType=OneSix\r\n" +
                "name=\"测试\\\"实例\\\"\"\r\n" +
                "totalTimePlayed=3600\r\n" +
                "\r\n" +
                "[UI]\r\n" +
                "mods_Page\\ColumnsOverride=false\r\n";
            AssertEqual(expectedText, updatedText, "Insert before blank line and [UI]");
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    private static void TestPrismLocatorConfigParsing()
    {
        var tempDir = CreateTempDir();
        try
        {
            var locator = new PrismLocatorService();

            // 相对路径 InstanceDir=instances
            var relInstances = Path.Combine(tempDir, "instances");
            Directory.CreateDirectory(relInstances);
            var cfgPath1 = Path.Combine(tempDir, "prismlauncher.cfg");
            File.WriteAllText(cfgPath1, "[General]\r\nInstanceDir=instances\r\n");

            var resolved1 = locator.ResolveInstancesDirFromConfig(tempDir, cfgPath1);
            AssertEqual(Path.GetFullPath(relInstances), resolved1, "Relative InstanceDir");

            // 绝对路径（正斜杠）
            var absInstances = Path.Combine(tempDir, "custom_instances");
            Directory.CreateDirectory(absInstances);
            var cfgPath2 = Path.Combine(tempDir, "prismlauncher2.cfg");
            File.WriteAllText(cfgPath2, $"[General]\r\nInstanceDir={absInstances.Replace('\\', '/')}\r\n");

            var resolved2 = locator.ResolveInstancesDirFromConfig(tempDir, cfgPath2);
            AssertEqual(Path.GetFullPath(absInstances), resolved2, "Absolute InstanceDir with forward slashes");

            // LastUsedInstDirForNewInstance 回退
            var cfgPath3 = Path.Combine(tempDir, "prismlauncher3.cfg");
            File.WriteAllText(cfgPath3, $"[General]\r\nInstanceDir=non_existent\r\nLastUsedInstDirForNewInstance={absInstances.Replace('\\', '/')}\r\n");
            var resolved3 = locator.ResolveInstancesDirFromConfig(tempDir, cfgPath3);
            AssertEqual(Path.GetFullPath(absInstances), resolved3, "Fallback LastUsedInstDirForNewInstance");
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    private static async Task TestScannerMultiVersionAsync()
    {
        var tempDir = CreateTempDir();
        try
        {
            var instancesDir = Path.Combine(tempDir, "instances");
            Directory.CreateDirectory(instancesDir);
            Directory.CreateDirectory(Path.Combine(instancesDir, "_MMC_TEMP"));

            File.WriteAllText(Path.Combine(instancesDir, "instgroups.json"), """
                {"formatVersion":"1","groups":{"GT":{"hidden":false,"instances":["Inst120","Inst112"]}}}
                """);

            // 实例 1：1.20.1 + minecraft/saves + usernamecache.json + 多玩家 + 无 stats 世界
            var inst120 = Path.Combine(instancesDir, "Inst120");
            Directory.CreateDirectory(Path.Combine(inst120, "minecraft", "saves", "WorldA", "stats"));
            Directory.CreateDirectory(Path.Combine(inst120, "minecraft", "saves", "EmptyWorld"));
            File.WriteAllText(Path.Combine(inst120, "instance.cfg"), "[General]\r\nname=现代测试包\r\ntotalTimePlayed=100\r\nlastLaunchTime=300\r\n");
            File.WriteAllText(Path.Combine(inst120, "mmc-pack.json"), """{"components":[{"uid":"net.minecraft","version":"1.20.1"}]}""");
            File.WriteAllText(Path.Combine(inst120, "minecraft", "usernamecache.json"), """{"420f939f-efe7-4d30-9418-cfbf6590cdd9":"Denghuowr"}""");
            File.WriteAllText(Path.Combine(inst120, "minecraft", "saves", "WorldA", "stats", "420f939f-efe7-4d30-9418-cfbf6590cdd9.json"),
                """{"stats":{"minecraft:custom":{"minecraft:play_time":2400}}}""");
            File.WriteAllText(Path.Combine(inst120, "minecraft", "saves", "WorldA", "stats", "00000000-0000-0000-0000-000000000001.json"),
                """{"stats":{"minecraft:custom":{"minecraft:play_time":600}}}""");
            File.WriteAllText(Path.Combine(inst120, "minecraft", "saves", "EmptyWorld", "level.dat"), "dummy");

            // 实例 2：1.16.5 + minecraft/saves + usercache.json
            var inst116 = Path.Combine(instancesDir, "Inst116");
            Directory.CreateDirectory(Path.Combine(inst116, "minecraft", "saves", "MidWorld", "stats"));
            File.WriteAllText(Path.Combine(inst116, "instance.cfg"), "[General]\r\nname=中代测试包\r\ntotalTimePlayed=50\r\nlastLaunchTime=200\r\n");
            File.WriteAllText(Path.Combine(inst116, "mmc-pack.json"), """{"components":[{"uid":"net.minecraft","cachedVersion":"1.16.5"}]}""");
            File.WriteAllText(Path.Combine(inst116, "minecraft", "usercache.json"), """[{"name":"Alex","uuid":"aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"}]""");
            File.WriteAllText(Path.Combine(inst116, "minecraft", "saves", "MidWorld", "stats", "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee.json"),
                """{"stats":{"minecraft:custom":{"minecraft:play_one_minute":12000}}}""");

            // 实例 3：1.12.2 + .minecraft/saves + stat.playOneMinute
            var inst112 = Path.Combine(instancesDir, "Inst112");
            Directory.CreateDirectory(Path.Combine(inst112, ".minecraft", "saves", "NovaWorld", "stats"));
            File.WriteAllText(Path.Combine(inst112, "instance.cfg"), "[General]\r\nname=NovaEngineering\r\ntotalTimePlayed=999\r\nlastLaunchTime=100\r\n");
            File.WriteAllText(Path.Combine(inst112, "mmc-pack.json"), """{"components":[{"uid":"net.minecraft","version":"1.12.2"}]}""");
            File.WriteAllText(Path.Combine(inst112, ".minecraft", "saves", "NovaWorld", "stats", "11111111-2222-3333-4444-555555555555.json"),
                """{"stat.playOneMinute":72000}""");

            var scanner = new PrismScannerService();
            var list = await scanner.ScanInstancesAsync(instancesDir);
            AssertEqual(3, list.Count, "Should scan 3 valid instances (skip _MMC_TEMP)");

            var m120 = list.First(i => i.FolderName == "Inst120");
            AssertEqual("GT", m120.GroupName, "Inst120 group");
            AssertEqual("1.20.1", m120.McVersion, "Inst120 version");
            AssertEqual(3, m120.StatEntries.Count, "Inst120 entries (2 players + 1 empty world)");
            var dengh = m120.StatEntries.First(e => e.PlayerName == "Denghuowr");
            AssertEqual(PlayTimeKeyType.MinecraftPlayTime, dengh.KeyType, "Inst120 KeyType");
            AssertEqual(2400L, dengh.Ticks, "Inst120 Ticks");
            AssertTrue(m120.StatEntries.Any(e => e.KeyType == PlayTimeKeyType.NoStatsFile && e.WorldName == "EmptyWorld"),
                "EmptyWorld placeholder");

            var m116 = list.First(i => i.FolderName == "Inst116");
            AssertEqual("未分组", m116.GroupName, "Inst116 ungrouped");
            AssertEqual("1.16.5", m116.McVersion, "Inst116 version");
            AssertEqual("Alex", m116.StatEntries[0].PlayerName, "Inst116 usercache name");
            AssertEqual(PlayTimeKeyType.MinecraftPlayOneMinute, m116.StatEntries[0].KeyType, "Inst116 KeyType");

            var m112 = list.First(i => i.FolderName == "Inst112");
            AssertEqual("GT", m112.GroupName, "Inst112 group");
            AssertEqual("1.12.2", m112.McVersion, "Inst112 version");
            AssertEqual(".minecraft", m112.StatEntries[0].SavesFolderLabel, "Inst112 .minecraft layout");
            AssertEqual(PlayTimeKeyType.StatPlayOneMinute, m112.StatEntries[0].KeyType, "Inst112 KeyType");
            AssertEqual(3600L, m112.StatEntries[0].Seconds, "Inst112 Seconds");
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    private static void TestBackupAndRestore()
    {
        var tempDir = CreateTempDir();
        try
        {
            var cfgPath = Path.Combine(tempDir, "instance.cfg");
            var backupRoot = Path.Combine(tempDir, "backups");
            var originalBytes = new UTF8Encoding(false).GetBytes("[General]\r\nname=BackupTest\r\ntotalTimePlayed=1234\r\n");
            File.WriteAllBytes(cfgPath, originalBytes);

            var instance = new PrismInstanceInfo
            {
                FolderName = "BackupTest",
                FolderPath = tempDir,
                DisplayName = "BackupTest",
                InstanceCfgPath = cfgPath,
                PrismTotalSeconds = 1234
            };

            var backupService = new BackupService(backupRoot);
            var record = backupService.CreateBackup(instance, 5678, CalibrationMode.Overwrite);
            AssertTrue(File.Exists(record.BackupFilePath), "Backup file should exist");

            InstanceConfigService.UpdateTotalTimePlayed(cfgPath, 5678);
            AssertEqual(5678L, InstanceConfigService.ReadConfig(cfgPath).TotalTimePlayedSeconds, "Updated value");

            var restored = backupService.RestoreLatestBackup(cfgPath);
            AssertTrue(restored is not null, "Should restore latest backup");
            var restoredBytes = File.ReadAllBytes(cfgPath);
            AssertTrue(originalBytes.SequenceEqual(restoredBytes), "Restored bytes must match original exactly");
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    private static async Task<int> RunRealSmokeTestAsync()
    {
        Console.WriteLine("=== 只读实机冒烟测试 (绝不修改任何真实文件) ===");
        var locator = new PrismLocatorService();
        var paths = locator.AutoLocate();

        Console.WriteLine($"程序目录: {paths.ProgramDir ?? "(未找到)"} | 存在={paths.ProgramFound}");
        Console.WriteLine($"可执行文件: {paths.ExecutablePath ?? "(未找到)"}");
        Console.WriteLine($"数据目录: {paths.DataDir ?? "(未找到)"} | 便携模式={paths.IsPortable}");
        Console.WriteLine($"实例目录: {paths.InstancesDir ?? "(未找到)"} | 存在={paths.InstancesFound}");
        Console.WriteLine($"定位摘要: {paths.DetectionSummary}");
        Console.WriteLine($"Prism 正在运行: {locator.IsPrismRunning()}");

        if (!paths.InstancesFound || string.IsNullOrEmpty(paths.InstancesDir))
        {
            Console.WriteLine("[FAIL] 未能定位到实例目录。");
            return 1;
        }

        var scanner = new PrismScannerService();
        var instances = await scanner.ScanInstancesAsync(paths.InstancesDir);
        Console.WriteLine($"扫描到实例总数: {instances.Count}");

        var keyStats = instances
            .SelectMany(i => i.StatEntries)
            .GroupBy(e => e.KeyType)
            .OrderBy(g => g.Key)
            .ToList();

        Console.WriteLine("各统计键值命中统计:");
        foreach (var group in keyStats)
        {
            Console.WriteLine($"  - {group.Key.ToDisplayName()}: {group.Count()} 条");
        }

        var parseErrors = instances
            .SelectMany(i => i.StatEntries.Where(e => e.KeyType == PlayTimeKeyType.ParseError).Select(e => (i.DisplayName, e)))
            .ToList();
        if (parseErrors.Count > 0)
        {
            Console.WriteLine("解析错误明细:");
            foreach (var (instName, entry) in parseErrors)
            {
                Console.WriteLine($"  [ERR] {instName} / {entry.WorldName} / {entry.StatFilePath}: {entry.ErrorMessage}");
            }
        }

        var gtl = instances.FirstOrDefault(i =>
            i.FolderName.Contains("GTL增强版 4.0", StringComparison.OrdinalIgnoreCase));
        if (gtl is not null)
        {
            Console.WriteLine();
            Console.WriteLine($"目标实例验证: {gtl.DisplayName}");
            Console.WriteLine($"  MC 版本: {gtl.McVersion}, 分组: {gtl.GroupName}");
            Console.WriteLine($"  Prism totalTimePlayed: {gtl.PrismTotalSeconds} 秒 ({TimeFormatHelper.FormatDuration(gtl.PrismTotalSeconds)})");
            foreach (var entry in gtl.StatEntries)
            {
                Console.WriteLine($"  世界={entry.WorldName}, 玩家={entry.DisplayPlayer}, 键={entry.KeyType.ToShortKey()}, 刻={entry.Ticks}, 秒={entry.Seconds}");
            }
        }
        else
        {
            Console.WriteLine("[WARN] 未找到 GTL增强版 4.0 实例。");
        }

        var nova = instances.FirstOrDefault(i =>
            i.FolderName.Contains("Nova", StringComparison.OrdinalIgnoreCase) ||
            i.DisplayName.Contains("Nova", StringComparison.OrdinalIgnoreCase));
        if (nova is not null)
        {
            Console.WriteLine();
            Console.WriteLine($"Nova 实例验证: {nova.DisplayName}");
            Console.WriteLine($"  MC 版本: {nova.McVersion}, 分组: {nova.GroupName}");
            Console.WriteLine($"  Prism totalTimePlayed: {nova.PrismTotalSeconds} 秒 ({TimeFormatHelper.FormatDuration(nova.PrismTotalSeconds)})");
            foreach (var entry in nova.StatEntries.Take(10))
            {
                Console.WriteLine($"  世界={entry.WorldName}, 布局={entry.SavesFolderLabel}, 玩家={entry.DisplayPlayer}, 键={entry.KeyType.ToShortKey()}, 刻={entry.Ticks}, 秒={entry.Seconds}");
            }
        }

        return 0;
    }

    private static string CreateTempDir()
    {
        var path = Path.Combine(Path.GetTempPath(), "PrismPlaytimeCalibratorTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void CleanupTempDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // 忽略临时目录清理错误
        }
    }

    private static void AssertEqual<T>(T expected, T actual, string label)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"{label} 断言失败：期望 [{expected}]，实际 [{actual}]");
        }
    }

    private static void AssertTrue(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"断言失败：{message}");
        }
    }

    private static PrismInstanceInfo CreateTransferTestInstance(
        string rootDir,
        string folderName,
        string displayName,
        long? totalTimePlayedInCfg,
        long cachedPrismTotalSeconds,
        List<PlayerStatEntry>? statEntries = null,
        bool createCfgFile = true)
    {
        var folderPath = Path.Combine(rootDir, folderName);
        Directory.CreateDirectory(folderPath);
        var cfgPath = Path.Combine(folderPath, "instance.cfg");

        if (createCfgFile)
        {
            var sb = new StringBuilder();
            sb.Append("[General]\r\n");
            sb.Append("InstanceType=OneSix\r\n");
            sb.Append($"name={displayName}\r\n");
            if (totalTimePlayedInCfg.HasValue)
            {
                sb.Append($"totalTimePlayed={totalTimePlayedInCfg.Value}\r\n");
            }
            sb.Append("\r\n[UI]\r\n");
            sb.Append("mods_Page\\ColumnsOverride=false\r\n");
            File.WriteAllBytes(cfgPath, new UTF8Encoding(false).GetBytes(sb.ToString()));
        }

        return new PrismInstanceInfo
        {
            FolderName = folderName,
            FolderPath = folderPath,
            DisplayName = displayName,
            InstanceCfgPath = cfgPath,
            PrismTotalSeconds = cachedPrismTotalSeconds,
            HasTotalTimePlayedKey = totalTimePlayedInCfg.HasValue,
            StatEntries = statEntries ?? []
        };
    }

    private static PlayerStatEntry CreateStatEntry(string worldName, string uuid, long ticks, PlayTimeKeyType keyType) => new()
    {
        WorldName = worldName,
        SavesFolderLabel = "minecraft",
        StatFilePath = Path.Combine("dummy", worldName, "stats", $"{uuid}.json"),
        PlayerUuid = uuid,
        Ticks = ticks,
        KeyType = keyType,
        LastWriteTimeUtc = DateTime.UtcNow
    };

    private static void TestTransferAmountFromPrismRecord()
    {
        var tempDir = CreateTempDir();
        try
        {
            // 转移量必须取源 Prism 记录 totalTimePlayed（100 秒），与存档 stats（各世界刻数/无效条目）无关
            var entries = new List<PlayerStatEntry>
            {
                CreateStatEntry("WorldA", "u1", 10, PlayTimeKeyType.MinecraftPlayTime),
                CreateStatEntry("WorldA", "u2", 10, PlayTimeKeyType.MinecraftPlayOneMinute),
                CreateStatEntry("WorldB", "u1", 10, PlayTimeKeyType.StatPlayOneMinute),
                CreateStatEntry("WorldC", "u3", 400, PlayTimeKeyType.NotFound),
                CreateStatEntry("WorldD", "", 400, PlayTimeKeyType.NoStatsFile),
                CreateStatEntry("WorldE", "u4", 400, PlayTimeKeyType.ParseError)
            };

            var source = CreateTransferTestInstance(tempDir, "SrcRecord", "源包", 100, 100, entries);
            var target = CreateTransferTestInstance(tempDir, "DstRecord", "目标包", 50, 50);

            var service = new PlaytimeTransferService(new BackupService(Path.Combine(tempDir, "backups")));
            var preview = service.Preview(PlaytimeTransferMode.Move, source, target);
            AssertTrue(preview.Success, "Preview should succeed");
            AssertEqual(100L, preview.SourceCfgBeforeSeconds, "Preview SourceCfgBeforeSeconds = cfg totalTimePlayed");
            AssertEqual(100L, preview.TransferredSeconds, "Preview TransferredSeconds = cfg totalTimePlayed");
            AssertEqual(150L, preview.TargetAfterSeconds, "Preview TargetAfterSeconds = 50 + 100");
            AssertEqual(0L, preview.SourceAfterSeconds, "Preview SourceAfterSeconds = 0 (Move)");

            // 源 cfg=10 秒时转移量就是 10 秒（存档统计 28 刻不会改变转移量）
            var source2 = CreateTransferTestInstance(tempDir, "SrcRecord2", "源包2", 10, 10,
            [
                CreateStatEntry("W1", "u1", 14, PlayTimeKeyType.MinecraftPlayTime),
                CreateStatEntry("W2", "u2", 14, PlayTimeKeyType.MinecraftPlayTime)
            ]);
            var preview2 = service.Preview(PlaytimeTransferMode.Move, source2, target);
            AssertTrue(preview2.Success, "Preview2 should succeed");
            AssertEqual(10L, preview2.TransferredSeconds, "Stats ticks must not influence transfer amount");
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    private static void TestTransferMove()
    {
        var tempDir = CreateTempDir();
        try
        {
            var backupService = new BackupService(Path.Combine(tempDir, "backups"));
            var service = new PlaytimeTransferService(backupService);

            var source = CreateTransferTestInstance(tempDir, "PackA", "整合包A", 500, 500,
            [
                CreateStatEntry("World1", "p1", 2000, PlayTimeKeyType.MinecraftPlayTime),
                CreateStatEntry("World2", "p1", 1000, PlayTimeKeyType.MinecraftPlayOneMinute)
            ]);
            var target = CreateTransferTestInstance(tempDir, "PackB", "整合包B", 200, 200);

            // 预览与执行结果应完全一致；转移量 = 源 Prism 记录 500 秒
            var preview = service.Preview(PlaytimeTransferMode.Move, source, target);
            var result = service.Transfer(PlaytimeTransferMode.Move, source, target);

            AssertTrue(preview.Success && result.Success, "Preview and Transfer should succeed");
            AssertEqual(preview.SourceCfgBeforeSeconds, result.SourceCfgBeforeSeconds, "Preview/Transfer SourceCfgBeforeSeconds");
            AssertEqual(preview.TargetBeforeSeconds, result.TargetBeforeSeconds, "Preview/Transfer TargetBeforeSeconds");
            AssertEqual(preview.TargetAfterSeconds, result.TargetAfterSeconds, "Preview/Transfer TargetAfterSeconds");
            AssertEqual(preview.SourceAfterSeconds, result.SourceAfterSeconds, "Preview/Transfer SourceAfterSeconds");
            AssertEqual(preview.TransferredSeconds, result.TransferredSeconds, "Preview/Transfer TransferredSeconds");

            AssertEqual(500L, result.SourceCfgBeforeSeconds, "SourceCfgBeforeSeconds = cfg record");
            AssertEqual(500L, result.TransferredSeconds, "TransferredSeconds = cfg record");
            AssertEqual(200L, result.TargetBeforeSeconds, "TargetBeforeSeconds");
            AssertEqual(700L, result.TargetAfterSeconds, "TargetAfterSeconds = 200 + 500");
            AssertEqual(0L, result.SourceAfterSeconds, "Move 后源归零");
            AssertTrue(result.Warning is null, "No warning expected");

            AssertEqual(700L, InstanceConfigService.ReadConfig(target.InstanceCfgPath).TotalTimePlayedSeconds, "Target cfg disk value");
            AssertEqual(0L, InstanceConfigService.ReadConfig(source.InstanceCfgPath).TotalTimePlayedSeconds, "Source cfg zeroed on disk");

            // 验证目标 cfg 缺失 totalTimePlayed 键时按 0 处理并写入
            var source2 = CreateTransferTestInstance(tempDir, "PackC", "整合包C", 300, 300,
            [
                CreateStatEntry("World1", "p1", 1200, PlayTimeKeyType.StatPlayOneMinute)
            ]);
            var targetMissingKey = CreateTransferTestInstance(tempDir, "PackD", "整合包D", null, 0);
            var r2 = service.Transfer(PlaytimeTransferMode.Move, source2, targetMissingKey);
            AssertTrue(r2.Success, "Transfer to target without totalTimePlayed key should succeed");
            AssertEqual(0L, r2.TargetBeforeSeconds, "Missing key target before = 0");
            AssertEqual(300L, r2.TargetAfterSeconds, "Missing key target after = 300");
            AssertEqual(300L, InstanceConfigService.ReadConfig(targetMissingKey.InstanceCfgPath).TotalTimePlayedSeconds, "Missing key target cfg written");
            AssertEqual(0L, InstanceConfigService.ReadConfig(source2.InstanceCfgPath).TotalTimePlayedSeconds, "Source2 cfg zeroed");
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    private static void TestTransferCopy()
    {
        var tempDir = CreateTempDir();
        try
        {
            var backupService = new BackupService(Path.Combine(tempDir, "backups"));
            var service = new PlaytimeTransferService(backupService);

            var source = CreateTransferTestInstance(tempDir, "CopySrc", "复制源", 500, 500,
            [
                CreateStatEntry("World1", "p1", 2400, PlayTimeKeyType.MinecraftPlayTime)
            ]);
            var target = CreateTransferTestInstance(tempDir, "CopyDst", "复制目标", 100, 100);
            var originalSourceBytes = File.ReadAllBytes(source.InstanceCfgPath);

            var result = service.Transfer(PlaytimeTransferMode.Copy, source, target);
            AssertTrue(result.Success, "Copy transfer should succeed");
            AssertTrue(result.Warning is null, "Copy transfer should have no warning");
            AssertEqual(500L, result.TransferredSeconds, "TransferredSeconds = cfg record");
            AssertEqual(600L, result.TargetAfterSeconds, "TargetAfterSeconds = 100 + 500");
            AssertEqual(500L, result.SourceAfterSeconds, "Copy SourceAfterSeconds unchanged");

            AssertEqual(600L, InstanceConfigService.ReadConfig(target.InstanceCfgPath).TotalTimePlayedSeconds, "Target cfg disk value");
            var afterSourceBytes = File.ReadAllBytes(source.InstanceCfgPath);
            AssertTrue(originalSourceBytes.SequenceEqual(afterSourceBytes), "Source cfg bytes must remain identical in Copy mode");
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    private static void TestTransferSourceRecordIsZero()
    {
        var tempDir = CreateTempDir();
        try
        {
            var backupService = new BackupService(Path.Combine(tempDir, "backups"));
            var service = new PlaytimeTransferService(backupService);

            // 源 cfg 显式 0 秒（存档统计再大也不算转移量）→ 拒绝
            var sourceZero = CreateTransferTestInstance(tempDir, "ZeroSrc", "零记录源", 0, 0,
            [
                CreateStatEntry("World1", "p1", 2000, PlayTimeKeyType.MinecraftPlayTime)
            ]);
            var target = CreateTransferTestInstance(tempDir, "ZeroDst", "目标包", 50, 50);

            var preview = service.Preview(PlaytimeTransferMode.Move, sourceZero, target);
            AssertTrue(!preview.Success, "Zero-record preview should fail");
            AssertEqual("源整合包没有可转移的游玩时间（Prism 记录的 totalTimePlayed 为 0）", preview.ErrorMessage, "Zero-record preview message");

            var result = service.Transfer(PlaytimeTransferMode.Move, sourceZero, target);
            AssertTrue(!result.Success, "Zero-record transfer should fail");
            AssertEqual(0L, result.TransferredSeconds, "Zero-record TransferredSeconds = 0");
            AssertEqual(50L, InstanceConfigService.ReadConfig(target.InstanceCfgPath).TotalTimePlayedSeconds, "Target untouched");
            AssertEqual(0, backupService.ListBackupsForInstance(sourceZero.InstanceCfgPath).Count, "No source backup");
            AssertEqual(0, backupService.ListBackupsForInstance(target.InstanceCfgPath).Count, "No target backup");

            // 源 cfg 缺失 totalTimePlayed 键 → 同样视为 0 秒拒绝
            var sourceMissingKey = CreateTransferTestInstance(tempDir, "NoKeySrc", "缺键源", null, 0,
            [
                CreateStatEntry("World1", "p1", 2000, PlayTimeKeyType.MinecraftPlayTime)
            ]);
            var missingKeyResult = service.Transfer(PlaytimeTransferMode.Move, sourceMissingKey, target);
            AssertTrue(!missingKeyResult.Success, "Missing-key source transfer should fail");
            AssertEqual("源整合包没有可转移的游玩时间（Prism 记录的 totalTimePlayed 为 0）", missingKeyResult.ErrorMessage, "Missing-key source message");
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    private static void TestTransferPrecheckFailures()
    {
        var tempDir = CreateTempDir();
        try
        {
            var backupService = new BackupService(Path.Combine(tempDir, "backups"));
            var service = new PlaytimeTransferService(backupService);

            var validSrc = CreateTransferTestInstance(tempDir, "ValidSrc", "有效源", 200, 200,
            [
                CreateStatEntry("World1", "p1", 2000, PlayTimeKeyType.MinecraftPlayTime)
            ]);
            var validDst = CreateTransferTestInstance(tempDir, "ValidDst", "有效目标", 100, 100);

            // 1. 同一实例拒绝
            var sameResult = service.Transfer(PlaytimeTransferMode.Move, validSrc, validSrc);
            AssertTrue(!sameResult.Success, "Same instance should fail");
            AssertEqual("源与目标不能是同一个实例", sameResult.ErrorMessage, "Same instance error message");

            // 2. 源不存在（目录不存在 & null）
            var missingSrc = new PrismInstanceInfo
            {
                FolderName = "NoSuchSrc",
                FolderPath = Path.Combine(tempDir, "NoSuchSrc"),
                DisplayName = "不存在的源",
                InstanceCfgPath = Path.Combine(tempDir, "NoSuchSrc", "instance.cfg"),
                PrismTotalSeconds = 100,
                StatEntries = [CreateStatEntry("W", "p1", 200, PlayTimeKeyType.MinecraftPlayTime)]
            };
            var missingSrcResult = service.Transfer(PlaytimeTransferMode.Move, missingSrc, validDst);
            AssertTrue(!missingSrcResult.Success, "Missing source dir should fail");
            AssertEqual("源整合包不存在", missingSrcResult.ErrorMessage, "Missing source error message");

            var nullSrcResult = service.Transfer(PlaytimeTransferMode.Move, null, validDst);
            AssertTrue(!nullSrcResult.Success, "Null source should fail");
            AssertEqual("源整合包不存在", nullSrcResult.ErrorMessage, "Null source error message");

            // 3. 目标不存在（目录不存在 & null）
            var missingDst = new PrismInstanceInfo
            {
                FolderName = "NoSuchDst",
                FolderPath = Path.Combine(tempDir, "NoSuchDst"),
                DisplayName = "不存在的目标",
                InstanceCfgPath = Path.Combine(tempDir, "NoSuchDst", "instance.cfg"),
                PrismTotalSeconds = 0
            };
            var missingDstResult = service.Transfer(PlaytimeTransferMode.Move, validSrc, missingDst);
            AssertTrue(!missingDstResult.Success, "Missing target dir should fail");
            AssertEqual("目标整合包不存在", missingDstResult.ErrorMessage, "Missing target error message");

            var nullDstResult = service.Transfer(PlaytimeTransferMode.Move, validSrc, null);
            AssertTrue(!nullDstResult.Success, "Null target should fail");
            AssertEqual("目标整合包不存在", nullDstResult.ErrorMessage, "Null target error message");

            // 4. 目标目录存在但缺 instance.cfg
            var dstNoCfg = CreateTransferTestInstance(tempDir, "HalfBakedDst", "半成品目标", null, 0, createCfgFile: false);
            var dstNoCfgResult = service.Transfer(PlaytimeTransferMode.Move, validSrc, dstNoCfg);
            AssertTrue(!dstNoCfgResult.Success, "Target without instance.cfg should fail");
            AssertEqual("目标整合包缺少 instance.cfg", dstNoCfgResult.ErrorMessage, "Target missing cfg error message");
            AssertTrue(!File.Exists(dstNoCfg.InstanceCfgPath), "Must not create missing target instance.cfg");

            // 5. 源目录存在但缺 instance.cfg
            var srcNoCfg = CreateTransferTestInstance(tempDir, "HalfBakedSrc", "半成品源", null, 0,
            [
                CreateStatEntry("W", "p1", 200, PlayTimeKeyType.MinecraftPlayTime)
            ], createCfgFile: false);
            var srcNoCfgResult = service.Transfer(PlaytimeTransferMode.Move, srcNoCfg, validDst);
            AssertTrue(!srcNoCfgResult.Success, "Source without instance.cfg should fail");
            AssertEqual("源整合包缺少 instance.cfg", srcNoCfgResult.ErrorMessage, "Source missing cfg error message");
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    private static void TestTransferTimestampConflict()
    {
        var tempDir = CreateTempDir();
        try
        {
            var backupService = new BackupService(Path.Combine(tempDir, "backups"));
            var service = new PlaytimeTransferService(backupService);

            var source = CreateTransferTestInstance(tempDir, "ConflictSrc", "冲突源", 500, 500,
            [
                CreateStatEntry("World1", "p1", 2000, PlayTimeKeyType.MinecraftPlayTime)
            ]);
            var target = CreateTransferTestInstance(tempDir, "ConflictDst", "冲突目标", 200, 200);

            // 模拟扫描后外部修改目标 cfg
            InstanceConfigService.UpdateTotalTimePlayed(target.InstanceCfgPath, 999);
            var sourceBytesBefore = File.ReadAllBytes(source.InstanceCfgPath);
            var targetBytesBefore = File.ReadAllBytes(target.InstanceCfgPath);

            var preview = service.Preview(PlaytimeTransferMode.Move, source, target);
            AssertTrue(!preview.Success, "Conflict preview should fail");
            AssertEqual("cfg 在扫描后已被外部修改（时间戳冲突）", preview.ErrorMessage, "Conflict preview error message");

            var result = service.Transfer(PlaytimeTransferMode.Move, source, target);
            AssertTrue(!result.Success, "Conflict transfer should fail");
            AssertEqual("cfg 在扫描后已被外部修改（时间戳冲突）", result.ErrorMessage, "Conflict transfer error message");
            AssertEqual(0L, result.TargetAfterSeconds, "Conflict TargetAfterSeconds should be 0");

            AssertTrue(sourceBytesBefore.SequenceEqual(File.ReadAllBytes(source.InstanceCfgPath)), "Source file untouched on conflict");
            AssertTrue(targetBytesBefore.SequenceEqual(File.ReadAllBytes(target.InstanceCfgPath)), "Target file untouched on conflict");
            AssertEqual(0, backupService.ListBackupsForInstance(source.InstanceCfgPath).Count, "No source backup on conflict");
            AssertEqual(0, backupService.ListBackupsForInstance(target.InstanceCfgPath).Count, "No target backup on conflict");

            // 再测源 cfg 被外部修改
            var source2 = CreateTransferTestInstance(tempDir, "ConflictSrc2", "冲突源2", 500, 500,
            [
                CreateStatEntry("World1", "p1", 2000, PlayTimeKeyType.MinecraftPlayTime)
            ]);
            var target2 = CreateTransferTestInstance(tempDir, "ConflictDst2", "冲突目标2", 200, 200);
            InstanceConfigService.UpdateTotalTimePlayed(source2.InstanceCfgPath, 777);
            var result2 = service.Transfer(PlaytimeTransferMode.Move, source2, target2);
            AssertTrue(!result2.Success, "Source external modification should also fail");
            AssertEqual("cfg 在扫描后已被外部修改（时间戳冲突）", result2.ErrorMessage, "Source conflict error message");
            AssertEqual(200L, InstanceConfigService.ReadConfig(target2.InstanceCfgPath).TotalTimePlayedSeconds, "Target2 untouched on source conflict");
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    private static void TestTransferBackupsCreated()
    {
        var tempDir = CreateTempDir();
        try
        {
            var backupService = new BackupService(Path.Combine(tempDir, "backups"));
            var service = new PlaytimeTransferService(backupService);

            var source = CreateTransferTestInstance(tempDir, "BakSrc", "备份源", 400, 400,
            [
                CreateStatEntry("World1", "p1", 1200, PlayTimeKeyType.MinecraftPlayTime)
            ]);
            var target = CreateTransferTestInstance(tempDir, "BakDst", "备份目标", 100, 100);

            var result = service.Transfer(PlaytimeTransferMode.Move, source, target);
            AssertTrue(result.Success, "Transfer should succeed");

            var srcBackups = backupService.ListBackupsForInstance(source.InstanceCfgPath);
            var dstBackups = backupService.ListBackupsForInstance(target.InstanceCfgPath);
            AssertEqual(1, srcBackups.Count, "Source backup count");
            AssertEqual(1, dstBackups.Count, "Target backup count");
            AssertEqual(CalibrationMode.Overwrite, srcBackups[0].Mode, "Source backup mode");
            AssertEqual(CalibrationMode.Overwrite, dstBackups[0].Mode, "Target backup mode");
            AssertEqual(400L, srcBackups[0].PreviousTotalSeconds, "Source backup PreviousTotalSeconds");
            AssertEqual(0L, srcBackups[0].NewTotalSeconds, "Source backup NewTotalSeconds");
            AssertEqual(100L, dstBackups[0].PreviousTotalSeconds, "Target backup PreviousTotalSeconds");
            AssertEqual(500L, dstBackups[0].NewTotalSeconds, "Target backup NewTotalSeconds");
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    private static void TestTransferNoValidStats()
    {
        var tempDir = CreateTempDir();
        try
        {
            var backupService = new BackupService(Path.Combine(tempDir, "backups"));
            var service = new PlaytimeTransferService(backupService);

            var source = CreateTransferTestInstance(tempDir, "EmptyStatSrc", "无统计源", 300, 300,
            [
                CreateStatEntry("WorldA", "", 0, PlayTimeKeyType.NoStatsFile),
                CreateStatEntry("WorldB", "p1", 1000, PlayTimeKeyType.NotFound),
                CreateStatEntry("WorldC", "p2", 1000, PlayTimeKeyType.ParseError)
            ]);
            var target = CreateTransferTestInstance(tempDir, "EmptyStatDst", "目标包", 100, 100);

            // 源没有有效存档统计（甚至全是无效条目），但 Prism 记录 300 秒 → 仍按 Prism 记录转移
            var result = service.Transfer(PlaytimeTransferMode.Move, source, target);
            AssertTrue(result.Success, "Transfer should succeed using Prism record even without valid stats");
            AssertEqual(300L, result.TransferredSeconds, "TransferredSeconds = cfg record");
            AssertEqual(400L, result.TargetAfterSeconds, "Target 100 + 300");
            AssertEqual(0L, result.SourceAfterSeconds, "Source zeroed");
            AssertEqual(400L, InstanceConfigService.ReadConfig(target.InstanceCfgPath).TotalTimePlayedSeconds, "Target cfg written");
            AssertEqual(0L, InstanceConfigService.ReadConfig(source.InstanceCfgPath).TotalTimePlayedSeconds, "Source cfg zeroed");
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    private static void TestTransferRepeatAfterMoveRejected()
    {
        var tempDir = CreateTempDir();
        try
        {
            var backupService = new BackupService(Path.Combine(tempDir, "backups"));
            var service = new PlaytimeTransferService(backupService);

            var source = CreateTransferTestInstance(tempDir, "RepeatSrc", "重复源", 250, 250,
            [
                CreateStatEntry("World1", "p1", 300, PlayTimeKeyType.MinecraftPlayTime)
            ]);
            var target = CreateTransferTestInstance(tempDir, "RepeatDst", "重复目标", 50, 50);

            var first = service.Transfer(PlaytimeTransferMode.Move, source, target);
            AssertTrue(first.Success, "First Move should succeed");
            AssertEqual(300L, InstanceConfigService.ReadConfig(target.InstanceCfgPath).TotalTimePlayedSeconds, "Target = 50 + 250");
            AssertEqual(0L, InstanceConfigService.ReadConfig(source.InstanceCfgPath).TotalTimePlayedSeconds, "Source = 0");

            // 模拟 UI 刷新后重新指向同一实例（扫描模型同步为 0 / 300）
            source.PrismTotalSeconds = 0;
            target.PrismTotalSeconds = 300;

            var second = service.Preview(PlaytimeTransferMode.Move, source, target);
            AssertTrue(!second.Success, "Second transfer from zeroed source should fail");
            AssertEqual("源整合包没有可转移的游玩时间（Prism 记录的 totalTimePlayed 为 0）", second.ErrorMessage, "Second transfer message");
            AssertEqual(300L, InstanceConfigService.ReadConfig(target.InstanceCfgPath).TotalTimePlayedSeconds, "Target unchanged after rejected repeat");
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }
}
