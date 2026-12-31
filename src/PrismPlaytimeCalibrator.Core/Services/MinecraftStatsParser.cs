using System.Text;
using System.Text.Json;
using PrismPlaytimeCalibrator.Core.Models;

namespace PrismPlaytimeCalibrator.Core.Services;

public sealed record StatsParseResult(long Ticks, PlayTimeKeyType KeyType, string? ErrorMessage = null);

/// <summary>
/// 解析 Minecraft 各版本玩家统计 JSON 文件中的游玩时间（单位：刻）。
/// 优先级：
/// 1. 1.17+：stats["minecraft:custom"]["minecraft:play_time"]
/// 2. 1.13–1.16：stats["minecraft:custom"]["minecraft:play_one_minute"]
/// 3. ≤1.12.2：顶层扁平 stat.playOneMinute（兼容纯数字与 {"value": number}）
/// </summary>
public static class MinecraftStatsParser
{
    private static readonly JsonDocumentOptions ParseOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static StatsParseResult ParseFile(string filePath)
    {
        try
        {
            var json = File.ReadAllText(filePath, Encoding.UTF8);
            return ParseJson(json);
        }
        catch (Exception ex)
        {
            return new StatsParseResult(0, PlayTimeKeyType.ParseError, ex.Message);
        }
    }

    public static StatsParseResult ParseJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new StatsParseResult(0, PlayTimeKeyType.ParseError, "统计文件为空");
        }

        try
        {
            using var doc = JsonDocument.Parse(json, ParseOptions);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new StatsParseResult(0, PlayTimeKeyType.ParseError, "统计文件根节点不是 JSON 对象");
            }

            // 1.13+ 嵌套格式：stats -> minecraft:custom
            if (root.TryGetProperty("stats", out var statsElem) &&
                statsElem.ValueKind == JsonValueKind.Object &&
                statsElem.TryGetProperty("minecraft:custom", out var customElem) &&
                customElem.ValueKind == JsonValueKind.Object)
            {
                // 1.17+ 优先：minecraft:play_time
                if (customElem.TryGetProperty("minecraft:play_time", out var playTimeElem) &&
                    TryReadTicks(playTimeElem, out var playTimeTicks))
                {
                    return new StatsParseResult(playTimeTicks, PlayTimeKeyType.MinecraftPlayTime);
                }

                // 1.13–1.16：minecraft:play_one_minute
                if (customElem.TryGetProperty("minecraft:play_one_minute", out var playOneMinElem) &&
                    TryReadTicks(playOneMinElem, out var playOneMinTicks))
                {
                    return new StatsParseResult(playOneMinTicks, PlayTimeKeyType.MinecraftPlayOneMinute);
                }
            }

            // 1.12.2 及更老扁平格式：stat.playOneMinute
            if (root.TryGetProperty("stat.playOneMinute", out var legacyElem) &&
                TryReadTicks(legacyElem, out var legacyTicks))
            {
                return new StatsParseResult(legacyTicks, PlayTimeKeyType.StatPlayOneMinute);
            }

            return new StatsParseResult(0, PlayTimeKeyType.NotFound);
        }
        catch (JsonException ex)
        {
            return new StatsParseResult(0, PlayTimeKeyType.ParseError, ex.Message);
        }
        catch (Exception ex)
        {
            return new StatsParseResult(0, PlayTimeKeyType.ParseError, ex.Message);
        }
    }

    private static bool TryReadTicks(JsonElement element, out long ticks)
    {
        ticks = 0;

        if (element.ValueKind == JsonValueKind.Number)
        {
            return TryExtractNumber(element, out ticks);
        }

        // 兼容部分 mod 可能使用的 {"value": <number>} 包裹格式
        if (element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty("value", out var valueElem) &&
            valueElem.ValueKind == JsonValueKind.Number)
        {
            return TryExtractNumber(valueElem, out ticks);
        }

        return false;
    }

    private static bool TryExtractNumber(JsonElement element, out long ticks)
    {
        if (element.TryGetInt64(out var intVal))
        {
            ticks = intVal < 0 ? 0 : intVal;
            return true;
        }

        if (element.TryGetDouble(out var dblVal) && double.IsFinite(dblVal))
        {
            ticks = dblVal <= 0 ? 0 : (long)Math.Round(dblVal, MidpointRounding.AwayFromZero);
            return true;
        }

        ticks = 0;
        return false;
    }
}
