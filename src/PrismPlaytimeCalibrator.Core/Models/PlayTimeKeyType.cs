namespace PrismPlaytimeCalibrator.Core.Models;

/// <summary>
/// 识别到的 Minecraft 统计文件游玩时间键值类型。
/// </summary>
public enum PlayTimeKeyType
{
    /// <summary>1.17 及以后：stats["minecraft:custom"]["minecraft:play_time"]</summary>
    MinecraftPlayTime,

    /// <summary>1.13–1.16：stats["minecraft:custom"]["minecraft:play_one_minute"]</summary>
    MinecraftPlayOneMinute,

    /// <summary>1.12.2 及更老：顶层扁平 stat.playOneMinute</summary>
    StatPlayOneMinute,

    /// <summary>JSON 合法，但未包含已知的游玩时间键。</summary>
    NotFound,

    /// <summary>世界存在（如含 level.dat），但不存在 stats/*.json 文件。</summary>
    NoStatsFile,

    /// <summary>文件读取或 JSON 解析失败。</summary>
    ParseError
}

public static class PlayTimeKeyTypeExtensions
{
    public static string ToDisplayName(this PlayTimeKeyType keyType) => keyType switch
    {
        PlayTimeKeyType.MinecraftPlayTime => "1.17+ (minecraft:play_time)",
        PlayTimeKeyType.MinecraftPlayOneMinute => "1.13–1.16 (minecraft:play_one_minute)",
        PlayTimeKeyType.StatPlayOneMinute => "≤1.12.2 (stat.playOneMinute)",
        PlayTimeKeyType.NotFound => "未找到游玩时间键值",
        PlayTimeKeyType.NoStatsFile => "无统计文件",
        PlayTimeKeyType.ParseError => "解析错误",
        _ => keyType.ToString()
    };

    public static string ToShortKey(this PlayTimeKeyType keyType) => keyType switch
    {
        PlayTimeKeyType.MinecraftPlayTime => "minecraft:play_time",
        PlayTimeKeyType.MinecraftPlayOneMinute => "minecraft:play_one_minute",
        PlayTimeKeyType.StatPlayOneMinute => "stat.playOneMinute",
        PlayTimeKeyType.NotFound => "未找到",
        PlayTimeKeyType.NoStatsFile => "无统计",
        PlayTimeKeyType.ParseError => "错误",
        _ => keyType.ToString()
    };

    public static bool IsValidPlayTime(this PlayTimeKeyType keyType) =>
        keyType is PlayTimeKeyType.MinecraftPlayTime
            or PlayTimeKeyType.MinecraftPlayOneMinute
            or PlayTimeKeyType.StatPlayOneMinute;
}
