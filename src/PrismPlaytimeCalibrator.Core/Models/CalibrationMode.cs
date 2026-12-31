namespace PrismPlaytimeCalibrator.Core.Models;

/// <summary>
/// 校准写入模式。
/// </summary>
public enum CalibrationMode
{
    /// <summary>
    /// 覆盖模式：直接用选中世界的存档时长替换 totalTimePlayed。
    /// </summary>
    Overwrite,

    /// <summary>
    /// 累加模式：在 Prism 原有 totalTimePlayed 基础上累加选中世界的存档时长。
    /// </summary>
    Accumulate
}

public static class CalibrationModeExtensions
{
    public static string ToDisplayName(this CalibrationMode mode) => mode switch
    {
        CalibrationMode.Overwrite => "覆盖 (Overwrite)",
        CalibrationMode.Accumulate => "累加 (Accumulate)",
        _ => mode.ToString()
    };
}
