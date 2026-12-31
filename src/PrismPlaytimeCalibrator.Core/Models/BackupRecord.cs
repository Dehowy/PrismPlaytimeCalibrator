namespace PrismPlaytimeCalibrator.Core.Models;

/// <summary>
/// instance.cfg 自动备份记录。
/// </summary>
public sealed class BackupRecord
{
    public required string BackupFilePath { get; init; }
    public required string OriginalCfgPath { get; init; }
    public required string InstanceFolderName { get; init; }
    public required string InstanceDisplayName { get; init; }
    public DateTime CreatedAt { get; init; }
    public long PreviousTotalSeconds { get; init; }
    public long NewTotalSeconds { get; init; }
    public CalibrationMode Mode { get; init; }
}
