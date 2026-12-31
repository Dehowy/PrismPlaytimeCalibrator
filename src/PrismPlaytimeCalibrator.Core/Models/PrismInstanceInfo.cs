namespace PrismPlaytimeCalibrator.Core.Models;

/// <summary>
/// Prism Launcher 单个实例及其存档游玩统计信息。
/// </summary>
public sealed class PrismInstanceInfo
{
    public required string FolderName { get; init; }
    public required string FolderPath { get; init; }
    public required string DisplayName { get; init; }
    public string GroupName { get; init; } = "未分组";
    public string McVersion { get; init; } = "未知";
    public required string InstanceCfgPath { get; init; }
    public long PrismTotalSeconds { get; set; }
    public bool HasTotalTimePlayedKey { get; set; }
    public long LastTimePlayedSeconds { get; set; }
    public long LastLaunchTimeMs { get; init; }
    public bool RecordGameTime { get; init; } = true;
    public bool CountGameTime { get; init; } = true;
    public string? WorldsRootPath { get; init; }
    public List<PlayerStatEntry> StatEntries { get; init; } = [];
}
