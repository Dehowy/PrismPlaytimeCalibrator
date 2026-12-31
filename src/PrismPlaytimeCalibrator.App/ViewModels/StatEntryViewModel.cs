using PrismPlaytimeCalibrator.Core.Models;
using PrismPlaytimeCalibrator.Core.Services;

namespace PrismPlaytimeCalibrator.App.ViewModels;

public sealed class StatEntryViewModel : ObservableObject
{
    private readonly Action _onSelectionChanged;
    private bool _isSelected;

    public StatEntryViewModel(PlayerStatEntry model, Action onSelectionChanged)
    {
        Model = model;
        _onSelectionChanged = onSelectionChanged;
        _isSelected = model.KeyType.IsValidPlayTime();
    }

    public PlayerStatEntry Model { get; }

    public bool IsSelectable => Model.KeyType.IsValidPlayTime();

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            var effective = IsSelectable && value;
            if (SetProperty(ref _isSelected, effective))
            {
                _onSelectionChanged();
            }
        }
    }

    public void SetSelectedSilent(bool value)
    {
        var effective = IsSelectable && value;
        if (SetProperty(ref _isSelected, effective, nameof(IsSelected)))
        {
            // 不触发外部逐行重算，由调用方统一刷新
        }
    }

    public string WorldName => Model.WorldName;
    public string SavesFolderLabel => Model.SavesFolderLabel;
    public string DisplayPlayer => Model.DisplayPlayer;
    public PlayTimeKeyType KeyType => Model.KeyType;
    public string KeyTypeBadge => Model.KeyType.ToShortKey();
    public string KeyTypeTooltip => string.IsNullOrWhiteSpace(Model.ErrorMessage)
        ? $"{Model.KeyType.ToDisplayName()}\n路径：{Model.StatFilePath}"
        : $"{Model.KeyType.ToDisplayName()}\n错误：{Model.ErrorMessage}\n路径：{Model.StatFilePath}";

    public long Ticks => Model.Ticks;
    public string TicksDisplay => IsSelectable ? TimeFormatHelper.FormatTicks(Model.Ticks) : "-";
    public long Seconds => Model.Seconds;
    public string DurationDisplay => IsSelectable
        ? TimeFormatHelper.FormatDuration(Model.Seconds)
        : (Model.KeyType == PlayTimeKeyType.ParseError ? "解析失败" : "-");

    public string SecondsDisplay => IsSelectable ? $"{Model.Seconds:N0} 秒" : "-";
}
