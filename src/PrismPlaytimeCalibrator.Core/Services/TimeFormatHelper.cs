namespace PrismPlaytimeCalibrator.Core.Services;

/// <summary>
/// 游玩时间单位换算与中文格式化工具。
/// Minecraft 固定 20 刻 (ticks) = 1 秒。
/// </summary>
public static class TimeFormatHelper
{
    public const double TicksPerSecond = 20.0;

    public static long TicksToSeconds(long ticks)
    {
        if (ticks <= 0)
        {
            return 0;
        }

        return (long)Math.Round(ticks / TicksPerSecond, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// 将秒数格式化为不折算天数的中文时长（与 Prism ShowGameTimeWithoutDays=true 一致）。
    /// </summary>
    public static string FormatDuration(long totalSeconds)
    {
        if (totalSeconds <= 0)
        {
            return "0 秒";
        }

        long hours = totalSeconds / 3600;
        long minutes = (totalSeconds % 3600) / 60;
        long seconds = totalSeconds % 60;

        if (hours > 0)
        {
            return $"{hours}小时 {minutes:D2}分 {seconds:D2}秒";
        }

        if (minutes > 0)
        {
            return $"{minutes}分 {seconds:D2}秒";
        }

        return $"{seconds} 秒";
    }

    public static string FormatSignedDelta(long deltaSeconds)
    {
        if (deltaSeconds == 0)
        {
            return "一致 (0 秒)";
        }

        var sign = deltaSeconds > 0 ? "+" : "-";
        return $"{sign}{FormatDuration(Math.Abs(deltaSeconds))}";
    }

    public static string FormatTicks(long ticks) => $"{ticks:N0} 刻";
}
