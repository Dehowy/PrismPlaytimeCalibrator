using System.Text;

namespace PrismPlaytimeCalibrator.Core.Services;

public sealed class InstanceConfigData
{
    public string? Name { get; init; }
    public long TotalTimePlayedSeconds { get; init; }
    public bool HasTotalTimePlayedKey { get; init; }
    public long LastTimePlayedSeconds { get; init; }
    public long LastLaunchTimeMs { get; init; }
    public bool RecordGameTime { get; init; } = true;
    public bool CountGameTime { get; init; } = true;
}

/// <summary>
/// 读写 Prism Launcher 的 instance.cfg（Qt QSettings INI 格式）。
/// 采用行级原地替换，字节级保留 [UI] 等其余节与所有转义/反斜杠内容。
/// </summary>
public static class InstanceConfigService
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);

    public static InstanceConfigData ReadConfig(string cfgPath)
    {
        var bytes = File.ReadAllBytes(cfgPath);
        var (text, _) = DecodeUtf8(bytes);
        var lines = SplitLinesPreserveStructure(text);

        string? name = null;
        long totalTimePlayed = 0;
        bool hasTotalKey = false;
        long lastTimePlayed = 0;
        long lastLaunchTime = 0;
        bool recordGameTime = true;
        bool countGameTime = true;

        bool inGeneral = false;
        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.Trim();
            if (IsSectionHeader(trimmed, out var sectionName))
            {
                inGeneral = string.Equals(sectionName, "General", StringComparison.Ordinal);
                continue;
            }

            if (!inGeneral || trimmed.Length == 0 || trimmed.StartsWith(';') || trimmed.StartsWith('#'))
            {
                continue;
            }

            var eqIndex = rawLine.IndexOf('=');
            if (eqIndex <= 0)
            {
                continue;
            }

            var key = rawLine[..eqIndex].Trim();
            var value = rawLine[(eqIndex + 1)..];

            switch (key)
            {
                case "name":
                    name = UnescapeQtValue(value.Trim());
                    break;
                case "totalTimePlayed":
                    if (long.TryParse(value.Trim(), out var parsedTotal))
                    {
                        totalTimePlayed = parsedTotal < 0 ? 0 : parsedTotal;
                        hasTotalKey = true;
                    }
                    break;
                case "lastTimePlayed":
                    if (long.TryParse(value.Trim(), out var parsedLast))
                    {
                        lastTimePlayed = parsedLast < 0 ? 0 : parsedLast;
                    }
                    break;
                case "lastLaunchTime":
                    if (long.TryParse(value.Trim(), out var parsedLaunch))
                    {
                        lastLaunchTime = parsedLaunch;
                    }
                    break;
                case "RecordGameTime":
                    recordGameTime = ParseQtBool(value, defaultValue: true);
                    break;
                case "CountGameTime":
                    countGameTime = ParseQtBool(value, defaultValue: true);
                    break;
            }
        }

        return new InstanceConfigData
        {
            Name = name,
            TotalTimePlayedSeconds = totalTimePlayed,
            HasTotalTimePlayedKey = hasTotalKey,
            LastTimePlayedSeconds = lastTimePlayed,
            LastLaunchTimeMs = lastLaunchTime,
            RecordGameTime = recordGameTime,
            CountGameTime = countGameTime
        };
    }

    public static void UpdateTotalTimePlayed(string cfgPath, long newTotalSeconds)
    {
        if (newTotalSeconds < 0)
        {
            newTotalSeconds = 0;
        }

        var originalBytes = File.ReadAllBytes(cfgPath);
        var (text, hasBom) = DecodeUtf8(originalBytes);
        var newline = DetectLineEnding(text);
        var endsWithNewline = text.EndsWith("\r\n", StringComparison.Ordinal) || text.EndsWith('\n');

        var lines = SplitLinesPreserveStructure(text).ToList();
        var newLineEntry = $"totalTimePlayed={newTotalSeconds}";

        int generalStart = -1;
        int generalEnd = lines.Count;
        int existingKeyIndex = -1;

        bool inGeneral = false;
        for (int i = 0; i < lines.Count; i++)
        {
            var trimmed = lines[i].Trim();
            if (IsSectionHeader(trimmed, out var sectionName))
            {
                if (inGeneral)
                {
                    generalEnd = i;
                    break;
                }

                if (string.Equals(sectionName, "General", StringComparison.Ordinal))
                {
                    inGeneral = true;
                    generalStart = i;
                }

                continue;
            }

            if (!inGeneral)
            {
                continue;
            }

            var eqIndex = lines[i].IndexOf('=');
            if (eqIndex > 0)
            {
                var key = lines[i][..eqIndex].Trim();
                if (string.Equals(key, "totalTimePlayed", StringComparison.Ordinal))
                {
                    existingKeyIndex = i;
                    break;
                }
            }
        }

        if (existingKeyIndex >= 0)
        {
            lines[existingKeyIndex] = newLineEntry;
        }
        else if (generalStart >= 0)
        {
            // 在 [General] 节末尾（下一个 [Section] 及紧邻空行之前）插入
            int insertIndex = generalEnd;
            while (insertIndex > generalStart + 1 && string.IsNullOrWhiteSpace(lines[insertIndex - 1]))
            {
                insertIndex--;
            }

            lines.Insert(insertIndex, newLineEntry);
        }
        else
        {
            // 文件不存在 [General] 节，在顶部插入
            var prefix = new List<string> { "[General]", newLineEntry };
            if (lines.Count > 0 && !string.IsNullOrWhiteSpace(lines[0]))
            {
                prefix.Add(string.Empty);
            }

            lines.InsertRange(0, prefix);
        }

        var updatedText = string.Join(newline, lines);
        if (endsWithNewline)
        {
            updatedText += newline;
        }

        var encoding = hasBom ? Utf8WithBom : Utf8NoBom;
        var updatedBytes = encoding.GetBytes(updatedText);

        var dir = Path.GetDirectoryName(cfgPath);
        if (string.IsNullOrEmpty(dir))
        {
            throw new InvalidOperationException($"无法确定配置文件所在目录：{cfgPath}");
        }

        var tempPath = Path.Combine(dir, $"{Path.GetFileName(cfgPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(tempPath, updatedBytes);
            File.Move(tempPath, cfgPath, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // 忽略清理临时文件失败，保留原始异常
            }

            throw;
        }
    }

    public static string? ReadGeneralValue(string cfgPath, string targetKey)
    {
        if (!File.Exists(cfgPath))
        {
            return null;
        }

        var bytes = File.ReadAllBytes(cfgPath);
        var (text, _) = DecodeUtf8(bytes);
        bool inGeneral = false;

        foreach (var rawLine in SplitLinesPreserveStructure(text))
        {
            var trimmed = rawLine.Trim();
            if (IsSectionHeader(trimmed, out var sectionName))
            {
                inGeneral = string.Equals(sectionName, "General", StringComparison.Ordinal);
                continue;
            }

            if (!inGeneral || trimmed.Length == 0 || trimmed.StartsWith(';') || trimmed.StartsWith('#'))
            {
                continue;
            }

            var eqIndex = rawLine.IndexOf('=');
            if (eqIndex <= 0)
            {
                continue;
            }

            var key = rawLine[..eqIndex].Trim();
            if (string.Equals(key, targetKey, StringComparison.Ordinal))
            {
                return UnescapeQtValue(rawLine[(eqIndex + 1)..].Trim());
            }
        }

        return null;
    }

    internal static string UnescapeQtValue(string value)
    {
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
        {
            var inner = value[1..^1];
            var sb = new StringBuilder(inner.Length);
            for (int i = 0; i < inner.Length; i++)
            {
                char ch = inner[i];
                if (ch == '\\' && i + 1 < inner.Length)
                {
                    char next = inner[++i];
                    sb.Append(next switch
                    {
                        '\\' => '\\',
                        '"' => '"',
                        'n' => '\n',
                        'r' => '\r',
                        't' => '\t',
                        _ => next
                    });
                }
                else
                {
                    sb.Append(ch);
                }
            }

            return sb.ToString();
        }

        return value;
    }

    private static bool ParseQtBool(string raw, bool defaultValue)
    {
        var trimmed = raw.Trim();
        if (bool.TryParse(trimmed, out var b))
        {
            return b;
        }

        return trimmed switch
        {
            "1" => true,
            "0" => false,
            _ => defaultValue
        };
    }

    private static bool IsSectionHeader(string trimmedLine, out string sectionName)
    {
        if (trimmedLine.Length >= 2 && trimmedLine[0] == '[' && trimmedLine[^1] == ']')
        {
            sectionName = trimmedLine[1..^1].Trim();
            return true;
        }

        sectionName = string.Empty;
        return false;
    }

    private static (string Text, bool HasBom) DecodeUtf8(byte[] bytes)
    {
        bool hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        int offset = hasBom ? 3 : 0;
        var text = Encoding.UTF8.GetString(bytes, offset, bytes.Length - offset);
        return (text, hasBom);
    }

    private static string DetectLineEnding(string text)
    {
        int lfIndex = text.IndexOf('\n');
        if (lfIndex > 0 && text[lfIndex - 1] == '\r')
        {
            return "\r\n";
        }

        if (lfIndex >= 0)
        {
            return "\n";
        }

        return "\r\n";
    }

    private static string[] SplitLinesPreserveStructure(string text)
    {
        if (text.Length == 0)
        {
            return [];
        }

        var normalized = text;
        if (normalized.EndsWith("\r\n", StringComparison.Ordinal))
        {
            normalized = normalized[..^2];
        }
        else if (normalized.EndsWith('\n'))
        {
            normalized = normalized[..^1];
        }

        return normalized.Split(["\r\n", "\n"], StringSplitOptions.None);
    }
}
