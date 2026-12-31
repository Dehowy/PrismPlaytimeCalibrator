using System.Text;
using System.Text.Json;
using PrismPlaytimeCalibrator.Core.Models;

namespace PrismPlaytimeCalibrator.Core.Services;

/// <summary>
/// 管理 instance.cfg 的自动备份与恢复。
/// </summary>
public sealed class BackupService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string BackupsRootDir { get; }

    public BackupService(string? backupsRootDir = null)
    {
        BackupsRootDir = string.IsNullOrWhiteSpace(backupsRootDir)
            ? Path.Combine(AppContext.BaseDirectory, "backups")
            : backupsRootDir;
    }

    public BackupRecord CreateBackup(PrismInstanceInfo instance, long newTotalSeconds, CalibrationMode mode)
    {
        Directory.CreateDirectory(BackupsRootDir);

        var timestamp = DateTime.Now;
        var sanitized = SanitizeFolderName(instance.FolderName);
        var uniqueSuffix = Guid.NewGuid().ToString("N")[..6];
        var backupFolderName = $"{timestamp:yyyyMMdd_HHmmss_fff}_{sanitized}_{uniqueSuffix}";
        var backupDir = Path.Combine(BackupsRootDir, backupFolderName);
        Directory.CreateDirectory(backupDir);

        var backupCfgPath = Path.Combine(backupDir, "instance.cfg");
        File.Copy(instance.InstanceCfgPath, backupCfgPath, overwrite: true);

        var record = new BackupRecord
        {
            BackupFilePath = backupCfgPath,
            OriginalCfgPath = Path.GetFullPath(instance.InstanceCfgPath),
            InstanceFolderName = instance.FolderName,
            InstanceDisplayName = instance.DisplayName,
            CreatedAt = timestamp,
            PreviousTotalSeconds = instance.PrismTotalSeconds,
            NewTotalSeconds = newTotalSeconds,
            Mode = mode
        };

        var metaPath = Path.Combine(backupDir, "meta.json");
        var metaJson = JsonSerializer.Serialize(record, JsonOptions);
        File.WriteAllText(metaPath, metaJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        return record;
    }

    public List<BackupRecord> ListBackupsForInstance(string instanceCfgPath)
    {
        if (!Directory.Exists(BackupsRootDir))
        {
            return [];
        }

        string targetNormalized;
        try
        {
            targetNormalized = Path.GetFullPath(instanceCfgPath);
        }
        catch
        {
            targetNormalized = instanceCfgPath;
        }

        var records = new List<BackupRecord>();
        foreach (var dir in Directory.EnumerateDirectories(BackupsRootDir))
        {
            var metaPath = Path.Combine(dir, "meta.json");
            if (!File.Exists(metaPath))
            {
                continue;
            }

            try
            {
                var json = File.ReadAllText(metaPath, Encoding.UTF8);
                var record = JsonSerializer.Deserialize<BackupRecord>(json);
                if (record is null || !File.Exists(record.BackupFilePath))
                {
                    continue;
                }

                string originalNormalized;
                try
                {
                    originalNormalized = Path.GetFullPath(record.OriginalCfgPath);
                }
                catch
                {
                    originalNormalized = record.OriginalCfgPath;
                }

                if (string.Equals(originalNormalized, targetNormalized, StringComparison.OrdinalIgnoreCase))
                {
                    records.Add(record);
                }
            }
            catch
            {
                // 忽略损坏的备份元数据
            }
        }

        return records.OrderByDescending(r => r.CreatedAt).ToList();
    }

    public BackupRecord? RestoreLatestBackup(string instanceCfgPath)
    {
        var latest = ListBackupsForInstance(instanceCfgPath).FirstOrDefault();
        if (latest is null)
        {
            return null;
        }

        RestoreBackup(latest);
        return latest;
    }

    public void RestoreBackup(BackupRecord record)
    {
        if (!File.Exists(record.BackupFilePath))
        {
            throw new FileNotFoundException("找不到备份文件", record.BackupFilePath);
        }

        var targetDir = Path.GetDirectoryName(record.OriginalCfgPath);
        if (string.IsNullOrEmpty(targetDir))
        {
            throw new InvalidOperationException($"无效的原配置文件路径：{record.OriginalCfgPath}");
        }

        Directory.CreateDirectory(targetDir);
        var tempPath = Path.Combine(targetDir, $"{Path.GetFileName(record.OriginalCfgPath)}.{Guid.NewGuid():N}.restore.tmp");
        try
        {
            File.Copy(record.BackupFilePath, tempPath, overwrite: true);
            File.Move(tempPath, record.OriginalCfgPath, overwrite: true);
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

    private static string SanitizeFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (var ch in name)
        {
            sb.Append(invalid.Contains(ch) ? '_' : ch);
        }

        var result = sb.ToString().Trim().TrimEnd('.');
        if (result.Length > 48)
        {
            result = result[..48].TrimEnd('.');
        }

        return string.IsNullOrWhiteSpace(result) ? "instance" : result;
    }
}
