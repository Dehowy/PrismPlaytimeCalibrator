using System.Diagnostics;
using Microsoft.Win32;
using PrismPlaytimeCalibrator.Core.Models;

namespace PrismPlaytimeCalibrator.Core.Services;

/// <summary>
/// 自动定位 Prism Launcher 程序安装目录、数据目录与实例文件夹。
/// </summary>
public sealed class PrismLocatorService
{
    private const string ExeName = "prismlauncher.exe";

    public PrismPathsResult AutoLocate()
    {
        string? exePath = FindPrismExecutable();
        string? programDir = exePath is not null ? Path.GetDirectoryName(exePath) : null;

        bool isPortable = !string.IsNullOrEmpty(programDir) &&
                          File.Exists(Path.Combine(programDir, "portable.txt"));

        string? dataDir = ResolveDataDir(programDir, isPortable);
        string? instancesDir = ResolveInstancesDir(dataDir);

        var summaryParts = new List<string>();
        if (exePath is not null)
        {
            summaryParts.Add(isPortable ? "已定位程序（便携模式）" : "已定位程序");
        }
        else
        {
            summaryParts.Add("未找到程序本体");
        }

        if (instancesDir is not null && Directory.Exists(instancesDir))
        {
            summaryParts.Add("已定位实例目录");
        }
        else
        {
            summaryParts.Add("未找到实例目录");
        }

        return new PrismPathsResult
        {
            ProgramDir = programDir,
            ExecutablePath = exePath,
            DataDir = dataDir,
            InstancesDir = instancesDir,
            IsPortable = isPortable,
            DetectionSummary = string.Join("，", summaryParts)
        };
    }

    /// <summary>
    /// 根据数据目录与 prismlauncher.cfg 解析实例目录路径。
    /// </summary>
    public string? ResolveInstancesDirFromConfig(string dataDir, string cfgPath)
    {
        if (!File.Exists(cfgPath))
        {
            return null;
        }

        var instanceDirValue = InstanceConfigService.ReadGeneralValue(cfgPath, "InstanceDir");
        var resolved = NormalizeConfigPath(dataDir, instanceDirValue);
        if (!string.IsNullOrEmpty(resolved) && Directory.Exists(resolved))
        {
            return resolved;
        }

        var lastUsed = InstanceConfigService.ReadGeneralValue(cfgPath, "LastUsedInstDirForNewInstance");
        var resolvedLast = NormalizeConfigPath(dataDir, lastUsed);
        if (!string.IsNullOrEmpty(resolvedLast) && Directory.Exists(resolvedLast))
        {
            return resolvedLast;
        }

        return null;
    }

    public bool IsPrismRunning()
    {
        try
        {
            var procs = Process.GetProcessesByName("prismlauncher");
            try
            {
                return procs.Length > 0;
            }
            finally
            {
                foreach (var p in procs)
                {
                    p.Dispose();
                }
            }
        }
        catch
        {
            return false;
        }
    }

    private static string? ResolveDataDir(string? programDir, bool isPortable)
    {
        if (isPortable && !string.IsNullOrEmpty(programDir))
        {
            return programDir;
        }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrEmpty(appData))
        {
            // 即使目录尚未存在也返回标准默认路径，便于 UI 展示与后续存在性提示
            return Path.Combine(appData, "PrismLauncher");
        }

        return null;
    }

    private string? ResolveInstancesDir(string? dataDir)
    {
        if (string.IsNullOrEmpty(dataDir))
        {
            return null;
        }

        var cfgPath = Path.Combine(dataDir, "prismlauncher.cfg");
        var fromCfg = ResolveInstancesDirFromConfig(dataDir, cfgPath);
        if (!string.IsNullOrEmpty(fromCfg))
        {
            return fromCfg;
        }

        // 即使目录尚未存在也返回默认 instances 路径，由调用方通过 Directory.Exists 判定是否找到
        return Path.Combine(dataDir, "instances");
    }

    private static string? NormalizeConfigPath(string dataDir, string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return null;
        }

        var cleaned = rawPath.Trim().Replace('/', Path.DirectorySeparatorChar);
        var combined = Path.IsPathRooted(cleaned)
            ? cleaned
            : Path.Combine(dataDir, cleaned);

        try
        {
            return Path.GetFullPath(combined);
        }
        catch
        {
            return combined;
        }
    }

    private static string? FindPrismExecutable()
    {
        var candidates = new List<string>();

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(localAppData))
        {
            candidates.Add(Path.Combine(localAppData, "Programs", "PrismLauncher"));
        }

        foreach (var regDir in EnumerateUninstallInstallLocations())
        {
            candidates.Add(regDir);
        }

        candidates.Add(@"C:\Program Files\PrismLauncher");
        candidates.Add(@"C:\Program Files (x86)\PrismLauncher");

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(userProfile))
        {
            candidates.Add(Path.Combine(userProfile, "scoop", "apps", "prismlauncher", "current"));
        }

        foreach (var dir in candidates)
        {
            var exe = TryGetExeInDir(dir);
            if (exe is not null)
            {
                return exe;
            }
        }

        return FindExeInPath();
    }

    private static string? TryGetExeInDir(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir))
        {
            return null;
        }

        try
        {
            var exePath = Path.Combine(dir.Trim().Trim('"'), ExeName);
            return File.Exists(exePath) ? Path.GetFullPath(exePath) : null;
        }
        catch
        {
            return null;
        }
    }

    private static IEnumerable<string> EnumerateUninstallInstallLocations()
    {
        const string uninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        const string wowUninstallKeyPath = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";

        var roots = new[]
        {
            (Registry.CurrentUser, uninstallKeyPath),
            (Registry.LocalMachine, uninstallKeyPath),
            (Registry.LocalMachine, wowUninstallKeyPath)
        };

        var results = new List<string>();

        foreach (var (root, path) in roots)
        {
            try
            {
                using var uninstallKey = root.OpenSubKey(path);
                if (uninstallKey is null)
                {
                    continue;
                }

                foreach (var subName in uninstallKey.GetSubKeyNames())
                {
                    try
                    {
                        using var subKey = uninstallKey.OpenSubKey(subName);
                        if (subKey is null)
                        {
                            continue;
                        }

                        var displayName = subKey.GetValue("DisplayName") as string;
                        if (string.IsNullOrEmpty(displayName) ||
                            !displayName.Contains("Prism Launcher", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var installLocation = subKey.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrWhiteSpace(installLocation))
                        {
                            results.Add(installLocation);
                        }

                        var displayIcon = subKey.GetValue("DisplayIcon") as string;
                        if (!string.IsNullOrWhiteSpace(displayIcon))
                        {
                            var iconPath = displayIcon.Split(',')[0].Trim().Trim('"');
                            var iconDir = Path.GetDirectoryName(iconPath);
                            if (!string.IsNullOrWhiteSpace(iconDir))
                            {
                                results.Add(iconDir);
                            }
                        }
                    }
                    catch
                    {
                        // 忽略无权访问的单个子项
                    }
                }
            }
            catch
            {
                // 忽略注册表访问异常
            }
        }

        return results;
    }

    private static string? FindExeInPath()
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathEnv))
        {
            return null;
        }

        foreach (var segment in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var exe = TryGetExeInDir(segment);
            if (exe is not null)
            {
                return exe;
            }
        }

        return null;
    }
}
