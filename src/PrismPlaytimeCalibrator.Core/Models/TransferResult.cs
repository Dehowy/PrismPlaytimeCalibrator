namespace PrismPlaytimeCalibrator.Core.Models;

/// <summary>
/// 跨整合包游玩时间转移的预览或执行结果。
/// 转移量取自源整合包 Prism 记录的 totalTimePlayed（instance.cfg），不使用存档统计时长。
/// </summary>
public sealed class TransferResult
{
    /// <summary>是否通过预检（Preview）或成功完成写入（Transfer）。</summary>
    public bool Success { get; init; }

    /// <summary>预检失败或写入异常原因（源/目标不存在、同实例、缺 cfg、冲突、源记录为 0 等）。</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>非致命或半程告警信息（如目标已写入但源归零失败）。</summary>
    public string? Warning { get; init; }

    /// <summary>源整合包显示名称。</summary>
    public string SourceDisplayName { get; init; } = "";

    /// <summary>目标整合包显示名称。</summary>
    public string TargetDisplayName { get; init; } = "";

    /// <summary>源整合包 instance.cfg 写前 totalTimePlayed 原值（秒），即本次转移量；预检失败时为 0。</summary>
    public long SourceCfgBeforeSeconds { get; init; }

    /// <summary>目标整合包磁盘现读的 totalTimePlayed（秒）。</summary>
    public long TargetBeforeSeconds { get; init; }

    /// <summary>写入后的目标 totalTimePlayed（秒）；未写入或预检失败时为 0。</summary>
    public long TargetAfterSeconds { get; init; }

    /// <summary>Move 后源整合包新的 totalTimePlayed（秒，固定为 0）；Copy 模式为源当前值。</summary>
    public long SourceAfterSeconds { get; init; }

    /// <summary>本次计划/实际转移的游玩时间（秒）= 源 instance.cfg 写前 totalTimePlayed。</summary>
    public long TransferredSeconds { get; init; }
}
