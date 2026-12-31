using System.Collections.ObjectModel;
using PrismPlaytimeCalibrator.Core.Models;
using PrismPlaytimeCalibrator.Core.Services;

namespace PrismPlaytimeCalibrator.App.ViewModels;

public sealed class InstanceViewModel : ObservableObject
{
    private readonly Action _onBatchSelectionChanged;
    private readonly Func<CalibrationMode> _getMode;
    private bool _isBatchSelected;
    private bool _hasBackup;

    public InstanceViewModel(
        PrismInstanceInfo model,
        bool hasBackup,
        Func<CalibrationMode> getMode,
        Action onBatchSelectionChanged)
    {
        Model = model;
        _hasBackup = hasBackup;
        _getMode = getMode;
        _onBatchSelectionChanged = onBatchSelectionChanged;

        StatEntries = new ObservableCollection<StatEntryViewModel>(
            model.StatEntries.Select(e => new StatEntryViewModel(e, OnStatEntrySelectionChanged)));
    }

    public PrismInstanceInfo Model { get; }

    public ObservableCollection<StatEntryViewModel> StatEntries { get; }

    public string DisplayName => Model.DisplayName;
    public string FolderName => Model.FolderName;
    public string FolderPath => Model.FolderPath;
    public string InstanceCfgPath => Model.InstanceCfgPath;
    public string GroupName => Model.GroupName;
    public string McVersion => Model.McVersion;
    public bool RecordGameTime => Model.RecordGameTime;
    public bool CountGameTime => Model.CountGameTime;
    public bool HasGameTimeWarning => !Model.RecordGameTime || !Model.CountGameTime;

    public string GameTimeWarningText
    {
        get
        {
            var items = new List<string>();
            if (!Model.RecordGameTime) items.Add("RecordGameTime=false");
            if (!Model.CountGameTime) items.Add("CountGameTime=false");
            return items.Count == 0
                ? string.Empty
                : $"提示：此实例在 instance.cfg 中已关闭游玩时长记录/统计（{string.Join("，", items)}）。";
        }
    }

    public bool HasBackup
    {
        get => _hasBackup;
        set => SetProperty(ref _hasBackup, value);
    }

    public bool IsBatchSelected
    {
        get => _isBatchSelected;
        set
        {
            if (SetProperty(ref _isBatchSelected, value))
            {
                _onBatchSelectionChanged();
            }
        }
    }

    public void SetBatchSelectedSilent(bool value)
    {
        SetProperty(ref _isBatchSelected, value, nameof(IsBatchSelected));
    }

    public long PrismTotalSeconds => Model.PrismTotalSeconds;
    public string PrismDurationDisplay => TimeFormatHelper.FormatDuration(Model.PrismTotalSeconds);
    public string PrismSecondsDisplay => $"{Model.PrismTotalSeconds:N0} 秒";

    public bool HasStats => StatEntries.Any(e => e.IsSelectable);

    public int ValidStatCount => StatEntries.Count(e => e.IsSelectable);

    public int SelectedStatCount => StatEntries.Count(e => e.IsSelectable && e.IsSelected);

    /// <summary>
    /// 先累加所有已勾选条目的刻数，避免逐世界四舍五入产生误差。
    /// </summary>
    public long SelectedTicks => StatEntries
        .Where(e => e.IsSelectable && e.IsSelected)
        .Sum(e => e.Ticks);

    public long SelectedWorldSeconds => TimeFormatHelper.TicksToSeconds(SelectedTicks);

    public string SelectedWorldDurationDisplay => TimeFormatHelper.FormatDuration(SelectedWorldSeconds);

    public string SelectedWorldDetailDisplay =>
        $"{SelectedWorldSeconds:N0} 秒  ({TimeFormatHelper.FormatTicks(SelectedTicks)})";

    public long DeltaSeconds => SelectedWorldSeconds - Model.PrismTotalSeconds;

    public string DeltaDisplay => HasStats
        ? TimeFormatHelper.FormatSignedDelta(DeltaSeconds)
        : "无有效统计";

    public long PreviewTargetSeconds => TryComputeTargetSeconds(_getMode(), out var target) ? target : long.MaxValue;

    public string PreviewFormulaText
    {
        get
        {
            var mode = _getMode();
            var prismDur = TimeFormatHelper.FormatDuration(Model.PrismTotalSeconds);
            if (!TryComputeTargetSeconds(mode, out var target))
            {
                return $"{Model.PrismTotalSeconds:N0} 秒 + {SelectedWorldSeconds:N0} 秒  →  超出数值范围（无法累加）";
            }

            var targetDur = TimeFormatHelper.FormatDuration(target);

            if (mode == CalibrationMode.Overwrite)
            {
                return $"{Model.PrismTotalSeconds:N0} 秒 ({prismDur})  →  {target:N0} 秒 ({targetDur})";
            }

            return $"{Model.PrismTotalSeconds:N0} 秒 + {SelectedWorldSeconds:N0} 秒  →  {target:N0} 秒 ({targetDur})";
        }
    }

    public string StatsStatusText
    {
        get
        {
            if (StatEntries.Count == 0)
            {
                return "无存档";
            }

            if (ValidStatCount == 0)
            {
                if (StatEntries.Any(e => e.KeyType == PlayTimeKeyType.ParseError))
                {
                    return "解析错误";
                }

                if (StatEntries.Any(e => e.KeyType == PlayTimeKeyType.NoStatsFile))
                {
                    return "无统计文件";
                }

                return "未找到键值";
            }

            var keyTypes = StatEntries
                .Where(e => e.IsSelectable)
                .Select(e => e.KeyType.ToShortKey())
                .Distinct()
                .ToList();

            var label = $"{ValidStatCount} 条";
            if (keyTypes.Count == 1)
            {
                label += $" · {ShortenVersionTag(StatEntries.First(e => e.IsSelectable).KeyType)}";
            }
            else if (keyTypes.Count > 1)
            {
                label += " · 混合版本";
            }

            return label;
        }
    }

    public string WorldCountSummary
    {
        get
        {
            var worlds = StatEntries.Select(e => e.WorldName).Distinct().Count();
            return $"{worlds} 个世界 / {StatEntries.Count} 条记录（已选 {SelectedStatCount} 条有效）";
        }
    }

    public bool TryComputeTargetSeconds(CalibrationMode mode, out long targetSeconds)
    {
        if (mode == CalibrationMode.Accumulate)
        {
            try
            {
                targetSeconds = checked(Model.PrismTotalSeconds + SelectedWorldSeconds);
                return true;
            }
            catch (OverflowException)
            {
                targetSeconds = 0;
                return false;
            }
        }

        targetSeconds = SelectedWorldSeconds;
        return true;
    }

    public long ComputeTargetSeconds(CalibrationMode mode) => mode switch
    {
        CalibrationMode.Overwrite => SelectedWorldSeconds,
        CalibrationMode.Accumulate => checked(Model.PrismTotalSeconds + SelectedWorldSeconds),
        _ => SelectedWorldSeconds
    };

    public void UpdatePrismSeconds(long newSeconds, bool hasBackup)
    {
        Model.PrismTotalSeconds = newSeconds;
        Model.HasTotalTimePlayedKey = true;
        _hasBackup = hasBackup;
        RefreshComputedProperties();
    }

    public void SelectAllValidStats()
    {
        foreach (var entry in StatEntries)
        {
            entry.SetSelectedSilent(true);
        }

        RefreshComputedProperties();
    }

    public void DeselectAllStats()
    {
        foreach (var entry in StatEntries)
        {
            entry.SetSelectedSilent(false);
        }

        RefreshComputedProperties();
    }

    public void SelectMaxTickStat()
    {
        var maxEntry = StatEntries
            .Where(e => e.IsSelectable)
            .OrderByDescending(e => e.Ticks)
            .FirstOrDefault();

        foreach (var entry in StatEntries)
        {
            entry.SetSelectedSilent(entry == maxEntry);
        }

        RefreshComputedProperties();
    }

    public void RefreshPreview()
    {
        OnPropertyChanged(nameof(PreviewTargetSeconds));
        OnPropertyChanged(nameof(PreviewFormulaText));
    }

    public void RefreshComputedProperties()
    {
        OnPropertyChanged(nameof(PrismTotalSeconds));
        OnPropertyChanged(nameof(PrismDurationDisplay));
        OnPropertyChanged(nameof(PrismSecondsDisplay));
        OnPropertyChanged(nameof(SelectedStatCount));
        OnPropertyChanged(nameof(SelectedTicks));
        OnPropertyChanged(nameof(SelectedWorldSeconds));
        OnPropertyChanged(nameof(SelectedWorldDurationDisplay));
        OnPropertyChanged(nameof(SelectedWorldDetailDisplay));
        OnPropertyChanged(nameof(DeltaSeconds));
        OnPropertyChanged(nameof(DeltaDisplay));
        OnPropertyChanged(nameof(PreviewTargetSeconds));
        OnPropertyChanged(nameof(PreviewFormulaText));
        OnPropertyChanged(nameof(WorldCountSummary));
        OnPropertyChanged(nameof(HasBackup));
    }

    private void OnStatEntrySelectionChanged()
    {
        RefreshComputedProperties();
    }

    private static string ShortenVersionTag(PlayTimeKeyType keyType) => keyType switch
    {
        PlayTimeKeyType.MinecraftPlayTime => "1.17+",
        PlayTimeKeyType.MinecraftPlayOneMinute => "1.13–1.16",
        PlayTimeKeyType.StatPlayOneMinute => "≤1.12.2",
        _ => ""
    };
}
