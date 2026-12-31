namespace PrismPlaytimeCalibrator.Core.Models;

/// <summary>
/// 跨整合包游玩时间转移模式。
/// </summary>
public enum PlaytimeTransferMode
{
    /// <summary>
    /// 移动模式：将源整合包 Prism 记录的 totalTimePlayed 整笔转出（源归零、目标累加）。
    /// </summary>
    Move,

    /// <summary>
    /// 复制模式：目标整合包增加，源整合包保持不变。
    /// </summary>
    Copy
}

public static class PlaytimeTransferModeExtensions
{
    public static string ToDisplayName(this PlaytimeTransferMode mode) => mode switch
    {
        PlaytimeTransferMode.Move => "转移 (Move)",
        PlaytimeTransferMode.Copy => "复制 (Copy)",
        _ => mode.ToString()
    };
}
