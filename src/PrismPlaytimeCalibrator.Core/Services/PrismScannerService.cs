using System.Text;
using System.Text.Json;
using PrismPlaytimeCalibrator.Core.Models;

namespace PrismPlaytimeCalibrator.Core.Services;

/// <summary>
/// 扫描 Prism 实例目录中的所有整合包实例、版本信息及各世界玩家统计文件。
/// 注意：绝不读取 Prism 的 accounts.json，仅从实例自身的 usernamecache.json / usercache.json 解析玩家名。
/// </summary>
public sealed class PrismScannerService
{
    public Task<List<PrismInstanceInfo>> ScanInstancesAsync(string instancesDir, CancellationToken ct = default)
    {
        return Task.Run(() => ScanInstances(instancesDir, ct), ct);
    }

    public List<PrismInstanceInfo> ScanInstances(string instancesDir, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(instancesDir) || !Directory.Exists(instancesDir))
        {
            return [];
        }

        var groupMap = LoadInstanceGroups(Path.Combine(instancesDir, "instgroups.json"));
        var results = new List<PrismInstanceInfo>();

        foreach (var dir in Directory.EnumerateDirectories(instancesDir))
        {
            ct.ThrowIfCancellationRequested();

            var folderName = Path.GetFileName(dir);
            if (string.IsNullOrEmpty(folderName) ||
                string.Equals(folderName, "_MMC_TEMP", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var cfgPath = Path.Combine(dir, "instance.cfg");
            if (!File.Exists(cfgPath))
            {
                continue;
            }

            try
            {
                var instance = ScanSingleInstance(dir, folderName, cfgPath, groupMap, ct);
                results.Add(instance);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // 单个损坏实例不影响其他实例扫描
            }
        }

        // 默认按最近启动时间倒序，其次按显示名称排序
        return results
            .OrderByDescending(i => i.LastLaunchTimeMs)
            .ThenBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static PrismInstanceInfo ScanSingleInstance(
        string instanceDir,
        string folderName,
        string cfgPath,
        Dictionary<string, string> groupMap,
        CancellationToken ct)
    {
        var cfg = InstanceConfigService.ReadConfig(cfgPath);
        var displayName = string.IsNullOrWhiteSpace(cfg.Name) ? folderName : cfg.Name!;
        var groupName = groupMap.TryGetValue(folderName, out var g) ? g : "未分组";
        var mcVersion = ReadMinecraftVersion(Path.Combine(instanceDir, "mmc-pack.json"));

        var uuidNameCache = LoadPlayerNameCache(instanceDir);
        var statEntries = new List<PlayerStatEntry>();
        string? worldsRootPath = null;

        // 兼容 Prism 常用 minecraft/saves 与旧版 .minecraft/saves
        string[] gameFolderNames = ["minecraft", ".minecraft"];
        foreach (var gameFolder in gameFolderNames)
        {
            ct.ThrowIfCancellationRequested();

            var savesDir = Path.Combine(instanceDir, gameFolder, "saves");
            if (!Directory.Exists(savesDir))
            {
                continue;
            }

            worldsRootPath ??= savesDir;

            foreach (var worldDir in Directory.EnumerateDirectories(savesDir))
            {
                ct.ThrowIfCancellationRequested();

                var worldName = Path.GetFileName(worldDir);
                if (string.IsNullOrEmpty(worldName))
                {
                    continue;
                }

                var statsDir = Path.Combine(worldDir, "stats");
                var hasLevelDat = File.Exists(Path.Combine(worldDir, "level.dat"));
                var hasStatsDir = Directory.Exists(statsDir);

                if (!hasStatsDir && !hasLevelDat)
                {
                    continue;
                }

                var jsonFiles = hasStatsDir
                    ? Directory.EnumerateFiles(statsDir, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList()
                    : [];

                if (jsonFiles.Count == 0)
                {
                    if (hasLevelDat)
                    {
                        statEntries.Add(new PlayerStatEntry
                        {
                            WorldName = worldName,
                            SavesFolderLabel = gameFolder,
                            StatFilePath = string.Empty,
                            PlayerUuid = string.Empty,
                            PlayerName = null,
                            Ticks = 0,
                            KeyType = PlayTimeKeyType.NoStatsFile,
                            LastWriteTimeUtc = File.GetLastWriteTimeUtc(Path.Combine(worldDir, "level.dat"))
                        });
                    }

                    continue;
                }

                foreach (var jsonFile in jsonFiles)
                {
                    ct.ThrowIfCancellationRequested();

                    var uuid = Path.GetFileNameWithoutExtension(jsonFile);
                    var parseResult = MinecraftStatsParser.ParseFile(jsonFile);
                    uuidNameCache.TryGetValue(NormalizeUuid(uuid), out var playerName);

                    statEntries.Add(new PlayerStatEntry
                    {
                        WorldName = worldName,
                        SavesFolderLabel = gameFolder,
                        StatFilePath = jsonFile,
                        PlayerUuid = uuid,
                        PlayerName = playerName,
                        Ticks = parseResult.Ticks,
                        KeyType = parseResult.KeyType,
                        ErrorMessage = parseResult.ErrorMessage,
                        LastWriteTimeUtc = File.GetLastWriteTimeUtc(jsonFile)
                    });
                }
            }
        }

        // 有效统计排在前面，并按刻数倒序便于查看主存档
        statEntries = statEntries
            .OrderByDescending(e => e.KeyType.IsValidPlayTime())
            .ThenByDescending(e => e.Ticks)
            .ThenBy(e => e.WorldName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(e => e.DisplayPlayer, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new PrismInstanceInfo
        {
            FolderName = folderName,
            FolderPath = instanceDir,
            DisplayName = displayName,
            GroupName = groupName,
            McVersion = mcVersion,
            InstanceCfgPath = cfgPath,
            PrismTotalSeconds = cfg.TotalTimePlayedSeconds,
            HasTotalTimePlayedKey = cfg.HasTotalTimePlayedKey,
            LastTimePlayedSeconds = cfg.LastTimePlayedSeconds,
            LastLaunchTimeMs = cfg.LastLaunchTimeMs,
            RecordGameTime = cfg.RecordGameTime,
            CountGameTime = cfg.CountGameTime,
            WorldsRootPath = worldsRootPath,
            StatEntries = statEntries
        };
    }

    private static Dictionary<string, string> LoadInstanceGroups(string instGroupsPath)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(instGroupsPath))
        {
            return map;
        }

        try
        {
            var json = File.ReadAllText(instGroupsPath, Encoding.UTF8);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("groups", out var groupsElem) ||
                groupsElem.ValueKind != JsonValueKind.Object)
            {
                return map;
            }

            foreach (var groupProp in groupsElem.EnumerateObject())
            {
                if (groupProp.Value.ValueKind != JsonValueKind.Object ||
                    !groupProp.Value.TryGetProperty("instances", out var instArray) ||
                    instArray.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var instElem in instArray.EnumerateArray())
                {
                    var folder = instElem.GetString();
                    if (!string.IsNullOrWhiteSpace(folder))
                    {
                        map[folder] = groupProp.Name;
                    }
                }
            }
        }
        catch
        {
            // 分组文件损坏不影响扫描
        }

        return map;
    }

    private static string ReadMinecraftVersion(string mmcPackPath)
    {
        if (!File.Exists(mmcPackPath))
        {
            return "未知";
        }

        try
        {
            var json = File.ReadAllText(mmcPackPath, Encoding.UTF8);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("components", out var components) ||
                components.ValueKind != JsonValueKind.Array)
            {
                return "未知";
            }

            foreach (var comp in components.EnumerateArray())
            {
                if (comp.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                if (comp.TryGetProperty("uid", out var uidElem) &&
                    string.Equals(uidElem.GetString(), "net.minecraft", StringComparison.OrdinalIgnoreCase))
                {
                    if (comp.TryGetProperty("version", out var verElem) &&
                        !string.IsNullOrWhiteSpace(verElem.GetString()))
                    {
                        return verElem.GetString()!;
                    }

                    if (comp.TryGetProperty("cachedVersion", out var cachedElem) &&
                        !string.IsNullOrWhiteSpace(cachedElem.GetString()))
                    {
                        return cachedElem.GetString()!;
                    }
                }
            }
        }
        catch
        {
            // 忽略损坏的 mmc-pack.json
        }

        return "未知";
    }

    private static Dictionary<string, string> LoadPlayerNameCache(string instanceDir)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        string[] gameFolders = ["minecraft", ".minecraft"];
        foreach (var gameFolder in gameFolders)
        {
            var baseDir = Path.Combine(instanceDir, gameFolder);
            LoadUsernameCacheJson(Path.Combine(baseDir, "usernamecache.json"), map);
            LoadUserCacheJson(Path.Combine(baseDir, "usercache.json"), map);
        }

        return map;
    }

    private static void LoadUsernameCacheJson(string path, Dictionary<string, string> map)
    {
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            var json = File.ReadAllText(path, Encoding.UTF8);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                var name = prop.Value.GetString();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    map[NormalizeUuid(prop.Name)] = name;
                }
            }
        }
        catch
        {
            // 忽略损坏的缓存文件
        }
    }

    private static void LoadUserCacheJson(string path, Dictionary<string, string> map)
    {
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            var json = File.ReadAllText(path, Encoding.UTF8);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                if (item.TryGetProperty("uuid", out var uuidElem) &&
                    item.TryGetProperty("name", out var nameElem))
                {
                    var uuid = uuidElem.GetString();
                    var name = nameElem.GetString();
                    if (!string.IsNullOrWhiteSpace(uuid) && !string.IsNullOrWhiteSpace(name))
                    {
                        var key = NormalizeUuid(uuid);
                        map.TryAdd(key, name);
                    }
                }
            }
        }
        catch
        {
            // 忽略损坏的缓存文件
        }
    }

    private static string NormalizeUuid(string uuid) => uuid.Replace("-", string.Empty).Trim().ToLowerInvariant();
}
