namespace PrismPlaytimeCalibrator.Core.Models;

/// <summary>
/// 自动定位 Prism Launcher 程序与实例目录的结果。
/// </summary>
public sealed class PrismPathsResult
{
    public string? ProgramDir { get; init; }
    public string? ExecutablePath { get; init; }
    public string? DataDir { get; init; }
    public string? InstancesDir { get; init; }
    public bool IsPortable { get; init; }
    public bool ProgramFound => !string.IsNullOrEmpty(ExecutablePath) && File.Exists(ExecutablePath);
    public bool InstancesFound => !string.IsNullOrEmpty(InstancesDir) && Directory.Exists(InstancesDir);
    public string DetectionSummary { get; init; } = string.Empty;
}
