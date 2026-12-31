using PrismPlaytimeCalibrator.Core.Models;

namespace PrismPlaytimeCalibrator.Core.Services;

/// <summary>
/// 跨整合包游玩时间转移核心服务：提供一致的预检/预览计算与带备份的安全写回。
/// 转移量取自源整合包 Prism 记录的 totalTimePlayed（instance.cfg，秒），与存档 stats 无关：
/// Move 时源归零、目标累加；Copy 时目标累加、源保持不变。
/// </summary>
public sealed class PlaytimeTransferService
{
    private readonly BackupService _backup;

    public PlaytimeTransferService(BackupService? backup = null)
    {
        _backup = backup ?? new BackupService();
    }

    /// <summary>
    /// 计算转移预览（不写任何文件，不生成备份）：用于 UI 实时预览转移结果。
    /// </summary>
    public TransferResult Preview(
        PlaytimeTransferMode mode,
        PrismInstanceInfo? source,
        PrismInstanceInfo? target)
    {
        var plan = PrepareTransfer(mode, source, target);
        return plan.Result;
    }

    /// <summary>
    /// 执行跨整合包游玩时间转移：预检 → 备份源 → 备份目标 → 写目标 →（Move 时）写源。
    /// </summary>
    public TransferResult Transfer(
        PlaytimeTransferMode mode,
        PrismInstanceInfo? source,
        PrismInstanceInfo? target)
    {
        var plan = PrepareTransfer(mode, source, target);
        if (!plan.Result.Success || source is null || target is null)
        {
            return plan.Result;
        }

        try
        {
            _backup.CreateBackup(source, plan.Result.SourceAfterSeconds, CalibrationMode.Overwrite);
        }
        catch (Exception ex)
        {
            return Fail(
                $"备份源整合包失败：{ex.Message}",
                source.DisplayName,
                target.DisplayName,
                plan.Result.SourceCfgBeforeSeconds,
                plan.Result.TargetBeforeSeconds);
        }

        BackupRecord targetBackup;
        try
        {
            targetBackup = _backup.CreateBackup(target, plan.Result.TargetAfterSeconds, CalibrationMode.Overwrite);
        }
        catch (Exception ex)
        {
            return Fail(
                $"备份目标整合包失败：{ex.Message}",
                source.DisplayName,
                target.DisplayName,
                plan.Result.SourceCfgBeforeSeconds,
                plan.Result.TargetBeforeSeconds);
        }

        try
        {
            InstanceConfigService.UpdateTotalTimePlayed(target.InstanceCfgPath, plan.Result.TargetAfterSeconds);
        }
        catch (Exception ex)
        {
            return Fail(
                $"写入目标整合包失败：{ex.Message}",
                source.DisplayName,
                target.DisplayName,
                plan.Result.SourceCfgBeforeSeconds,
                plan.Result.TargetBeforeSeconds);
        }

        if (mode == PlaytimeTransferMode.Move)
        {
            try
            {
                InstanceConfigService.UpdateTotalTimePlayed(source.InstanceCfgPath, plan.Result.SourceAfterSeconds);
            }
            catch (Exception ex)
            {
                string warning;
                long actualTargetAfter = plan.Result.TargetAfterSeconds;
                try
                {
                    _backup.RestoreBackup(targetBackup);
                    actualTargetAfter = plan.Result.TargetBeforeSeconds;
                    warning = "源归零失败，已自动将目标整合包回滚至转移前状态。";
                }
                catch (Exception rollbackEx)
                {
                    warning = $"目标已写入但源归零失败，且自动回滚目标失败（{rollbackEx.Message}），请使用备份手动恢复。";
                }

                return new TransferResult
                {
                    Success = false,
                    ErrorMessage = $"源整合包归零写入失败：{ex.Message}",
                    Warning = warning,
                    SourceDisplayName = source.DisplayName,
                    TargetDisplayName = target.DisplayName,
                    SourceCfgBeforeSeconds = plan.SourceCfgBeforeSeconds,
                    TargetBeforeSeconds = plan.Result.TargetBeforeSeconds,
                    TargetAfterSeconds = actualTargetAfter,
                    SourceAfterSeconds = plan.SourceCfgBeforeSeconds,
                    TransferredSeconds = 0
                };
            }
        }

        return plan.Result;
    }

    private static TransferPlan PrepareTransfer(
        PlaytimeTransferMode mode,
        PrismInstanceInfo? source,
        PrismInstanceInfo? target)
    {
        var sourceDisplay = source?.DisplayName ?? "";
        var targetDisplay = target?.DisplayName ?? "";

        if (source is null || string.IsNullOrWhiteSpace(source.FolderPath) || !Directory.Exists(source.FolderPath))
        {
            return new TransferPlan(Fail("源整合包不存在", sourceDisplay, targetDisplay), 0);
        }

        if (target is null || string.IsNullOrWhiteSpace(target.FolderPath) || !Directory.Exists(target.FolderPath))
        {
            return new TransferPlan(Fail("目标整合包不存在", sourceDisplay, targetDisplay), 0);
        }

        if (!Enum.IsDefined(mode))
        {
            return new TransferPlan(Fail($"不支持的转移模式：{mode}", sourceDisplay, targetDisplay), 0);
        }

        if (IsSameInstance(source, target))
        {
            return new TransferPlan(Fail("源与目标不能是同一个实例", sourceDisplay, targetDisplay), 0);
        }

        if (string.IsNullOrWhiteSpace(source.InstanceCfgPath) || !File.Exists(source.InstanceCfgPath))
        {
            return new TransferPlan(Fail("源整合包缺少 instance.cfg", sourceDisplay, targetDisplay), 0);
        }

        if (string.IsNullOrWhiteSpace(target.InstanceCfgPath) || !File.Exists(target.InstanceCfgPath))
        {
            return new TransferPlan(Fail("目标整合包缺少 instance.cfg", sourceDisplay, targetDisplay), 0);
        }

        InstanceConfigData sourceCfg;
        InstanceConfigData targetCfg;
        try
        {
            sourceCfg = InstanceConfigService.ReadConfig(source.InstanceCfgPath);
            targetCfg = InstanceConfigService.ReadConfig(target.InstanceCfgPath);
        }
        catch (Exception ex)
        {
            return new TransferPlan(Fail($"读取 instance.cfg 失败：{ex.Message}", sourceDisplay, targetDisplay), 0);
        }

        long sourceCfgBefore = sourceCfg.TotalTimePlayedSeconds;
        long targetBefore = targetCfg.TotalTimePlayedSeconds;

        if (sourceCfgBefore != source.PrismTotalSeconds ||
            targetBefore != target.PrismTotalSeconds)
        {
            return new TransferPlan(
                Fail(
                    "cfg 在扫描后已被外部修改（时间戳冲突）",
                    sourceDisplay,
                    targetDisplay,
                    sourceCfgBefore,
                    targetBefore),
                sourceCfgBefore);
        }

        // 转移量 = 源整合包 Prism 记录的 totalTimePlayed（不是存档 stats 时长）
        if (sourceCfgBefore <= 0)
        {
            return new TransferPlan(
                Fail(
                    "源整合包没有可转移的游玩时间（Prism 记录的 totalTimePlayed 为 0）",
                    sourceDisplay,
                    targetDisplay,
                    sourceCfgBefore,
                    targetBefore),
                sourceCfgBefore);
        }

        long transferredSeconds = sourceCfgBefore;
        long targetAfter;
        try
        {
            targetAfter = checked(targetBefore + transferredSeconds);
        }
        catch (OverflowException)
        {
            return new TransferPlan(
                Fail(
                    "目标整合包累加后的游玩时间超出范围",
                    sourceDisplay,
                    targetDisplay,
                    sourceCfgBefore,
                    targetBefore),
                sourceCfgBefore);
        }

        // Move：源整笔转出后归零（转移量就是源的全部记录）；Copy：源保持不变。
        long sourceAfter = mode == PlaytimeTransferMode.Move ? 0 : sourceCfgBefore;

        var result = new TransferResult
        {
            Success = true,
            ErrorMessage = null,
            Warning = null,
            SourceDisplayName = sourceDisplay,
            TargetDisplayName = targetDisplay,
            SourceCfgBeforeSeconds = sourceCfgBefore,
            TargetBeforeSeconds = targetBefore,
            TargetAfterSeconds = targetAfter,
            SourceAfterSeconds = sourceAfter,
            TransferredSeconds = transferredSeconds
        };

        return new TransferPlan(result, sourceCfgBefore);
    }

    private static bool IsSameInstance(PrismInstanceInfo source, PrismInstanceInfo target)
    {
        if (string.Equals(source.FolderName, target.FolderName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return PathsEqual(source.FolderPath, target.FolderPath) ||
               PathsEqual(source.InstanceCfgPath, target.InstanceCfgPath);
    }

    private static bool PathsEqual(string? pathA, string? pathB)
    {
        if (string.IsNullOrWhiteSpace(pathA) || string.IsNullOrWhiteSpace(pathB))
        {
            return false;
        }

        try
        {
            var fullA = Path.GetFullPath(pathA).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var fullB = Path.GetFullPath(pathB).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(fullA, fullB, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return string.Equals(pathA, pathB, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static TransferResult Fail(
        string errorMessage,
        string sourceDisplayName,
        string targetDisplayName,
        long sourceCfgBeforeSeconds = 0,
        long targetBeforeSeconds = 0) => new()
        {
            Success = false,
            ErrorMessage = errorMessage,
            Warning = null,
            SourceDisplayName = sourceDisplayName,
            TargetDisplayName = targetDisplayName,
            SourceCfgBeforeSeconds = sourceCfgBeforeSeconds,
            TargetBeforeSeconds = targetBeforeSeconds,
            TargetAfterSeconds = 0,
            SourceAfterSeconds = 0,
            TransferredSeconds = 0
        };

    private sealed record TransferPlan(TransferResult Result, long SourceCfgBeforeSeconds);
}
