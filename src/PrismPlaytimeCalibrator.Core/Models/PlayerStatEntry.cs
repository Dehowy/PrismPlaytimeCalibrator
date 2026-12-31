using PrismPlaytimeCalibrator.Core.Services;

namespace PrismPlaytimeCalibrator.Core.Models;

/// <summary>
/// 单个世界的单个玩家统计记录。
/// </summary>
public sealed class PlayerStatEntry
{
    public required string WorldName { get; init; }
    public required string SavesFolderLabel { get; init; }
    public required string StatFilePath { get; init; }
    public required string PlayerUuid { get; init; }
    public string? PlayerName { get; init; }
    public long Ticks { get; init; }
    public PlayTimeKeyType KeyType { get; init; }
    public string? ErrorMessage { get; init; }
    public DateTime LastWriteTimeUtc { get; init; }

    public long Seconds => TimeFormatHelper.TicksToSeconds(Ticks);

    public string DisplayPlayer
    {
        get
        {
            if (string.IsNullOrEmpty(PlayerUuid))
            {
                return "-";
            }

            if (!string.IsNullOrWhiteSpace(PlayerName))
            {
                var shortUuid = PlayerUuid.Length > 8 ? PlayerUuid[..8] : PlayerUuid;
                return $"{PlayerName} ({shortUuid})";
            }

            return PlayerUuid;
        }
    }
}
