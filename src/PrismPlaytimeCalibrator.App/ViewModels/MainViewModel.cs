using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Data;
using Microsoft.Win32;
using PrismPlaytimeCalibrator.Core.Models;
using PrismPlaytimeCalibrator.Core.Services;

namespace PrismPlaytimeCalibrator.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private const string AllGroupsLabel = "全部分组";

    private readonly PrismLocatorService _locator = new();
    private readonly PrismScannerService _scanner = new();
    private readonly BackupService _backupService = new();
    private readonly PlaytimeTransferService _transferService;
    private readonly ICollectionView _instancesView;

    private CancellationTokenSource? _scanCts;
    private string _prismProgramDir = string.Empty;
    private string _instancesDir = string.Empty;
    private string _programStatusText = "正在检测...";
    private bool _isProgramFound;
    private bool _isPrismRunning;
    private bool _isBusy;
    private string _searchText = string.Empty;
    private string _selectedGroup = AllGroupsLabel;
    private bool _onlyWithStats;
    private bool _onlyWithDiff;
    private InstanceViewModel? _selectedInstance;
    private InstanceViewModel? _selectedTransferTarget;
    private PlaytimeTransferMode _transferMode = PlaytimeTransferMode.Move;
    private CalibrationMode _selectedMode = CalibrationMode.Overwrite;
    private string _statusText = "就绪";

    public MainViewModel()
    {
        _transferService = new PlaytimeTransferService(_backupService);
        Instances = [];
        Groups = [AllGroupsLabel];
        TransferTargets = [];

        _instancesView = CollectionViewSource.GetDefaultView(Instances);
        _instancesView.Filter = FilterInstance;

        AutoLocateCommand = new AsyncRelayCommand(AutoLocateAndScanAsync);
        ScanCommand = new AsyncRelayCommand(ScanInstancesAsync, () => !string.IsNullOrWhiteSpace(InstancesDir));
        BrowseProgramDirCommand = new RelayCommand(BrowseProgramDir);
        BrowseInstancesDirCommand = new RelayCommand(BrowseInstancesDir);
        CheckPrismRunningCommand = new RelayCommand(CheckPrismRunning);

        SelectAllFilteredInstancesCommand = new RelayCommand(SelectAllFilteredInstances);
        ClearBatchSelectionCommand = new RelayCommand(ClearBatchSelection);

        SelectAllWorldsCommand = new RelayCommand(
            () => SelectedInstance?.SelectAllValidStats(),
            () => SelectedInstance?.HasStats == true);
        DeselectAllWorldsCommand = new RelayCommand(
            () => SelectedInstance?.DeselectAllStats(),
            () => SelectedInstance?.HasStats == true);
        SelectMaxWorldCommand = new RelayCommand(
            () => SelectedInstance?.SelectMaxTickStat(),
            () => SelectedInstance?.HasStats == true);

        ApplyCurrentCommand = new RelayCommand(ApplyCurrent, CanApplyCurrent);
        ApplyBatchCommand = new RelayCommand(ApplyBatch, CanApplyBatch);
        RestoreLatestBackupCommand = new RelayCommand(RestoreLatestBackup, CanRestoreLatestBackup);
        TransferPlaytimeCommand = new RelayCommand(ExecuteTransferPlaytime, CanTransferPlaytime);

        OpenInstanceFolderCommand = new RelayCommand(OpenInstanceFolder, () => SelectedInstance is not null);
        OpenInstanceCfgCommand = new RelayCommand(OpenInstanceCfg, () => SelectedInstance is not null);
        OpenBackupsFolderCommand = new RelayCommand(OpenBackupsFolder);
    }

    public ObservableCollection<InstanceViewModel> Instances { get; }
    public ICollectionView InstancesView => _instancesView;
    public ObservableCollection<string> Groups { get; }
    public ObservableCollection<InstanceViewModel> TransferTargets { get; }

    public string PrismProgramDir
    {
        get => _prismProgramDir;
        set
        {
            if (SetProperty(ref _prismProgramDir, value))
            {
                UpdateProgramStatus();
            }
        }
    }

    public string InstancesDir
    {
        get => _instancesDir;
        set
        {
            if (SetProperty(ref _instancesDir, value))
            {
                ScanCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string ProgramStatusText
    {
        get => _programStatusText;
        private set => SetProperty(ref _programStatusText, value);
    }

    public bool IsProgramFound
    {
        get => _isProgramFound;
        private set => SetProperty(ref _isProgramFound, value);
    }

    public bool IsPrismRunning
    {
        get => _isPrismRunning;
        private set => SetProperty(ref _isPrismRunning, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                RaiseActionCommands();
            }
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                _instancesView.Refresh();
                OnPropertyChanged(nameof(FilteredSummaryText));
            }
        }
    }

    public string SelectedGroup
    {
        get => _selectedGroup;
        set
        {
            if (SetProperty(ref _selectedGroup, value ?? AllGroupsLabel))
            {
                _instancesView.Refresh();
                OnPropertyChanged(nameof(FilteredSummaryText));
            }
        }
    }

    public bool OnlyWithStats
    {
        get => _onlyWithStats;
        set
        {
            if (SetProperty(ref _onlyWithStats, value))
            {
                _instancesView.Refresh();
                OnPropertyChanged(nameof(FilteredSummaryText));
            }
        }
    }

    public bool OnlyWithDiff
    {
        get => _onlyWithDiff;
        set
        {
            if (SetProperty(ref _onlyWithDiff, value))
            {
                _instancesView.Refresh();
                OnPropertyChanged(nameof(FilteredSummaryText));
            }
        }
    }

    public InstanceViewModel? SelectedInstance
    {
        get => _selectedInstance;
        set
        {
            var previous = _selectedInstance;
            if (SetProperty(ref _selectedInstance, value))
            {
                if (previous is not null)
                {
                    previous.PropertyChanged -= OnSelectedInstancePropertyChanged;
                }

                if (_selectedInstance is not null)
                {
                    _selectedInstance.PropertyChanged += OnSelectedInstancePropertyChanged;
                }

                OnPropertyChanged(nameof(HasSelectedInstance));
                RebuildTransferTargets();
                RefreshTransferPreview();
                RaiseActionCommands();
            }
        }
    }

    public bool HasSelectedInstance => _selectedInstance is not null;

    public InstanceViewModel? SelectedTransferTarget
    {
        get => _selectedTransferTarget;
        set
        {
            if (SetProperty(ref _selectedTransferTarget, value))
            {
                RefreshTransferPreview();
                RaiseActionCommands();
            }
        }
    }

    public PlaytimeTransferMode TransferMode
    {
        get => _transferMode;
        set
        {
            if (SetProperty(ref _transferMode, value))
            {
                OnPropertyChanged(nameof(IsTransferMoveMode));
                OnPropertyChanged(nameof(IsTransferCopyMode));
                RefreshTransferPreview();
                RaiseActionCommands();
            }
        }
    }

    public bool IsTransferMoveMode
    {
        get => _transferMode == PlaytimeTransferMode.Move;
        set
        {
            if (value)
            {
                TransferMode = PlaytimeTransferMode.Move;
            }
        }
    }

    public bool IsTransferCopyMode
    {
        get => _transferMode == PlaytimeTransferMode.Copy;
        set
        {
            if (value)
            {
                TransferMode = PlaytimeTransferMode.Copy;
            }
        }
    }

    public string TransferPreviewText
    {
        get
        {
            if (SelectedInstance is null)
            {
                return "请先在左侧选择源实例。";
            }

            if (SelectedInstance.PrismTotalSeconds <= 0)
            {
                return "当前源实例 Prism 记录的游玩时间为 0 秒，没有可转移的游玩时间。";
            }

            if (SelectedTransferTarget is null)
            {
                return "请选择目标整合包实例。";
            }

            try
            {
                var preview = _transferService.Preview(
                    TransferMode,
                    SelectedInstance.Model,
                    SelectedTransferTarget.Model);
                if (!preview.Success || !string.IsNullOrWhiteSpace(preview.ErrorMessage))
                {
                    return $"预检未通过：{preview.ErrorMessage ?? "无法执行转移"}";
                }

                var sb = new StringBuilder();
                var sourceSummary = TransferMode == PlaytimeTransferMode.Move
                    ? $"源 {preview.SourceCfgBeforeSeconds:N0} 秒 → {preview.SourceAfterSeconds:N0} 秒 ({TimeFormatHelper.FormatDuration(preview.SourceAfterSeconds)})"
                    : $"源保持不变 ({preview.SourceCfgBeforeSeconds:N0} 秒)";
                sb.Append(
                    $"{sourceSummary}  |  " +
                    $"目标 {preview.TargetBeforeSeconds:N0} 秒 → {preview.TargetAfterSeconds:N0} 秒 ({TimeFormatHelper.FormatDuration(preview.TargetAfterSeconds)})  |  " +
                    $"转移 {preview.TransferredSeconds:N0} 秒 ({TimeFormatHelper.FormatDuration(preview.TransferredSeconds)})");

                if (!string.IsNullOrWhiteSpace(preview.Warning))
                {
                    sb.Append($"\n⚠ {preview.Warning}");
                }

                return sb.ToString();
            }
            catch (Exception ex)
            {
                return $"预览失败：{ex.Message}";
            }
        }
    }

    public CalibrationMode SelectedMode
    {
        get => _selectedMode;
        set
        {
            if (SetProperty(ref _selectedMode, value))
            {
                foreach (var inst in Instances)
                {
                    inst.RefreshPreview();
                }

                OnPropertyChanged(nameof(ModeDescription));
                RefreshTransferPreview();
                RaiseActionCommands();
            }
        }
    }

    public string ModeDescription => SelectedMode == CalibrationMode.Overwrite
        ? "覆盖模式：将实例的 totalTimePlayed 直接替换为已勾选世界的游玩时长总和。"
        : "累加模式：保留 Prism 原有 totalTimePlayed，并在其基础上加上已勾选世界的游玩时长总和。";

    public int BatchSelectedCount => Instances.Count(i => i.IsBatchSelected);

    public string BatchButtonText => $"批量校准已勾选 ({BatchSelectedCount})";

    public string FilteredSummaryText
    {
        get
        {
            var visibleCount = _instancesView.Cast<object>().Count();
            return $"显示 {visibleCount} / {Instances.Count} 个实例";
        }
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public AsyncRelayCommand AutoLocateCommand { get; }
    public AsyncRelayCommand ScanCommand { get; }
    public RelayCommand BrowseProgramDirCommand { get; }
    public RelayCommand BrowseInstancesDirCommand { get; }
    public RelayCommand CheckPrismRunningCommand { get; }

    public RelayCommand SelectAllFilteredInstancesCommand { get; }
    public RelayCommand ClearBatchSelectionCommand { get; }

    public RelayCommand SelectAllWorldsCommand { get; }
    public RelayCommand DeselectAllWorldsCommand { get; }
    public RelayCommand SelectMaxWorldCommand { get; }

    public RelayCommand ApplyCurrentCommand { get; }
    public RelayCommand ApplyBatchCommand { get; }
    public RelayCommand RestoreLatestBackupCommand { get; }
    public RelayCommand TransferPlaytimeCommand { get; }

    public RelayCommand OpenInstanceFolderCommand { get; }
    public RelayCommand OpenInstanceCfgCommand { get; }
    public RelayCommand OpenBackupsFolderCommand { get; }

    public async Task InitializeAsync()
    {
        await AutoLocateAndScanAsync();
    }

    private async Task AutoLocateAndScanAsync()
    {
        var located = _locator.AutoLocate();
        PrismProgramDir = located.ProgramDir ?? string.Empty;
        InstancesDir = located.InstancesDir ?? string.Empty;
        CheckPrismRunning();

        if (!string.IsNullOrWhiteSpace(InstancesDir) && Directory.Exists(InstancesDir))
        {
            StatusText = $"自动定位成功：{located.DetectionSummary}，正在扫描实例...";
            await ScanInstancesAsync();
        }
        else
        {
            StatusText = $"自动定位完成：{located.DetectionSummary}，请手动选择实例目录。";
        }
    }

    private async Task ScanInstancesAsync()
    {
        if (string.IsNullOrWhiteSpace(InstancesDir) || !Directory.Exists(InstancesDir))
        {
            StatusText = "实例目录不存在，请重新选择有效的 instances 文件夹。";
            return;
        }

        _scanCts?.Cancel();
        _scanCts?.Dispose();
        _scanCts = new CancellationTokenSource();
        var ct = _scanCts.Token;

        var previousSelectedFolder = SelectedInstance?.FolderName;
        IsBusy = true;
        StatusText = "正在扫描整合包实例与世界统计文件...";

        try
        {
            var scanned = await _scanner.ScanInstancesAsync(InstancesDir, ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            Instances.Clear();
            foreach (var info in scanned)
            {
                var hasBackup = _backupService.ListBackupsForInstance(info.InstanceCfgPath).Count > 0;
                Instances.Add(new InstanceViewModel(info, hasBackup, () => SelectedMode, OnBatchSelectionChanged));
            }

            RebuildGroups();
            _instancesView.Refresh();

            if (!string.IsNullOrEmpty(previousSelectedFolder))
            {
                SelectedInstance = Instances.FirstOrDefault(i =>
                    string.Equals(i.FolderName, previousSelectedFolder, StringComparison.OrdinalIgnoreCase))
                    ?? _instancesView.Cast<InstanceViewModel>().FirstOrDefault();
            }
            else
            {
                SelectedInstance = _instancesView.Cast<InstanceViewModel>().FirstOrDefault();
            }

            RebuildTransferTargets();

            int totalValidStats = Instances.Sum(i => i.ValidStatCount);
            int instancesWithStats = Instances.Count(i => i.HasStats);
            StatusText = $"扫描完成：共 {Instances.Count} 个实例，其中 {instancesWithStats} 个含有效统计，累计 {totalValidStats} 条游玩时间记录。";
            OnPropertyChanged(nameof(FilteredSummaryText));
            OnPropertyChanged(nameof(BatchSelectedCount));
            OnPropertyChanged(nameof(BatchButtonText));
        }
        catch (OperationCanceledException)
        {
            // 被新的扫描取消
        }
        catch (Exception ex)
        {
            StatusText = $"扫描失败：{ex.Message}";
            MessageBox.Show($"扫描实例目录时发生错误：\n{ex.Message}", "扫描失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsBusy = false;
            CheckPrismRunning();
        }
    }

    private void RebuildGroups()
    {
        var previousGroup = SelectedGroup;
        var distinctGroups = Instances
            .Select(i => i.GroupName)
            .Where(g => !string.IsNullOrWhiteSpace(g))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(g => g == "未分组" ? 1 : 0)
            .ThenBy(g => g, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        Groups.Clear();
        Groups.Add(AllGroupsLabel);
        foreach (var group in distinctGroups)
        {
            Groups.Add(group);
        }

        SelectedGroup = Groups.Contains(previousGroup) ? previousGroup : AllGroupsLabel;
    }

    private void RebuildTransferTargets()
    {
        var previousTargetFolder = SelectedTransferTarget?.FolderName;
        var currentSourceFolder = SelectedInstance?.FolderName;

        var candidates = Instances
            .Where(i => string.IsNullOrEmpty(currentSourceFolder)
                        || !string.Equals(i.FolderName, currentSourceFolder, StringComparison.OrdinalIgnoreCase))
            .OrderBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        TransferTargets.Clear();
        foreach (var candidate in candidates)
        {
            TransferTargets.Add(candidate);
        }

        if (!string.IsNullOrEmpty(previousTargetFolder))
        {
            SelectedTransferTarget = TransferTargets.FirstOrDefault(i =>
                string.Equals(i.FolderName, previousTargetFolder, StringComparison.OrdinalIgnoreCase))
                ?? TransferTargets.FirstOrDefault();
        }
        else
        {
            SelectedTransferTarget = TransferTargets.FirstOrDefault();
        }

        RefreshTransferPreview();
    }

    private void OnSelectedInstancePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(InstanceViewModel.PrismTotalSeconds))
        {
            RefreshTransferPreview();
            RaiseActionCommands();
        }
        else if (e.PropertyName is nameof(InstanceViewModel.SelectedStatCount))
        {
            RaiseActionCommands();
        }
    }

    private void RefreshTransferPreview()
    {
        OnPropertyChanged(nameof(TransferPreviewText));
    }

    private bool FilterInstance(object obj)
    {
        if (obj is not InstanceViewModel inst)
        {
            return false;
        }

        if (OnlyWithStats && !inst.HasStats)
        {
            return false;
        }

        if (OnlyWithDiff && (!inst.HasStats || inst.DeltaSeconds == 0))
        {
            return false;
        }

        if (!string.Equals(SelectedGroup, AllGroupsLabel, StringComparison.Ordinal) &&
            !string.Equals(inst.GroupName, SelectedGroup, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var keyword = SearchText.Trim();
            var match = inst.DisplayName.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                        || inst.FolderName.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                        || inst.McVersion.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                        || inst.GroupName.Contains(keyword, StringComparison.OrdinalIgnoreCase);
            if (!match)
            {
                return false;
            }
        }

        return true;
    }

    private void UpdateProgramStatus()
    {
        if (string.IsNullOrWhiteSpace(PrismProgramDir))
        {
            IsProgramFound = false;
            ProgramStatusText = "未找到程序目录";
            return;
        }

        var exePath = Path.Combine(PrismProgramDir, "prismlauncher.exe");
        if (File.Exists(exePath))
        {
            IsProgramFound = true;
            ProgramStatusText = "已找到 prismlauncher.exe";
        }
        else
        {
            IsProgramFound = false;
            ProgramStatusText = "目录中未找到 prismlauncher.exe";
        }
    }

    private void CheckPrismRunning()
    {
        IsPrismRunning = _locator.IsPrismRunning();
    }

    private void BrowseProgramDir()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择 Prism Launcher 安装目录",
            InitialDirectory = Directory.Exists(PrismProgramDir) ? PrismProgramDir : null
        };

        if (dialog.ShowDialog() == true)
        {
            PrismProgramDir = dialog.FolderName;
            StatusText = $"已设置 Prism 程序目录：{PrismProgramDir}";
        }
    }

    private void BrowseInstancesDir()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择 Prism 实例目录 (instances)",
            InitialDirectory = Directory.Exists(InstancesDir) ? InstancesDir : null
        };

        if (dialog.ShowDialog() == true)
        {
            InstancesDir = dialog.FolderName;
            _ = ScanInstancesAsync();
        }
    }

    private void SelectAllFilteredInstances()
    {
        foreach (var inst in _instancesView.Cast<InstanceViewModel>())
        {
            if (inst.HasStats)
            {
                inst.SetBatchSelectedSilent(true);
            }
        }

        OnBatchSelectionChanged();
    }

    private void ClearBatchSelection()
    {
        foreach (var inst in Instances)
        {
            inst.SetBatchSelectedSilent(false);
        }

        OnBatchSelectionChanged();
    }

    private void OnBatchSelectionChanged()
    {
        OnPropertyChanged(nameof(BatchSelectedCount));
        OnPropertyChanged(nameof(BatchButtonText));
        ApplyBatchCommand.RaiseCanExecuteChanged();
    }

    private bool CanApplyCurrent() =>
        !IsBusy && SelectedInstance is not null && SelectedInstance.HasStats && SelectedInstance.SelectedStatCount > 0;

    private bool CanApplyBatch() =>
        !IsBusy && Instances.Any(i => i.IsBatchSelected && i.HasStats && i.SelectedStatCount > 0);

    private bool CanRestoreLatestBackup() =>
        !IsBusy && SelectedInstance is not null && SelectedInstance.HasBackup;

    private bool CanTransferPlaytime() =>
        !IsBusy
        && SelectedInstance is not null
        && SelectedInstance.PrismTotalSeconds > 0
        && SelectedTransferTarget is not null;

    private void ApplyCurrent()
    {
        if (SelectedInstance is null || !SelectedInstance.HasStats || SelectedInstance.SelectedStatCount <= 0)
        {
            return;
        }

        ApplyToInstances([SelectedInstance]);
    }

    private void ApplyBatch()
    {
        var targets = Instances
            .Where(i => i.IsBatchSelected && i.HasStats && i.SelectedStatCount > 0)
            .ToList();

        if (targets.Count == 0)
        {
            MessageBox.Show("请先在左侧列表中勾选至少一个含有已选统计记录的实例。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        ApplyToInstances(targets);
    }

    private void ApplyToInstances(List<InstanceViewModel> targets)
    {
        CheckPrismRunning();
        if (IsPrismRunning)
        {
            var runningConfirm = MessageBox.Show(
                "检测到 Prism Launcher (prismlauncher.exe) 正在运行！\n\n" +
                "Prism 运行期间可能会在内存中缓存游玩时间，并在退出时覆写 instance.cfg，导致本次校准失效。\n\n" +
                "建议先关闭 Prism Launcher。是否仍要强制继续写入？",
                "警告：Prism Launcher 正在运行",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);

            if (runningConfirm != MessageBoxResult.Yes)
            {
                StatusText = "已取消写入（Prism Launcher 正在运行）。";
                return;
            }
        }

        var mode = SelectedMode;
        var summaryBuilder = new StringBuilder();
        summaryBuilder.AppendLine($"更改方式：{mode.ToDisplayName()}");
        summaryBuilder.AppendLine($"即将修改 {targets.Count} 个实例的 instance.cfg（写入前自动备份）：");
        summaryBuilder.AppendLine();

        const int maxPreviewLines = 15;
        for (int i = 0; i < Math.Min(targets.Count, maxPreviewLines); i++)
        {
            var inst = targets[i];
            if (inst.TryComputeTargetSeconds(mode, out var targetSeconds))
            {
                summaryBuilder.AppendLine(
                    $"• {inst.DisplayName}\n  {inst.PrismTotalSeconds:N0} 秒 ({inst.PrismDurationDisplay})  →  {targetSeconds:N0} 秒 ({TimeFormatHelper.FormatDuration(targetSeconds)})");
            }
            else
            {
                summaryBuilder.AppendLine(
                    $"• {inst.DisplayName}\n  {inst.PrismTotalSeconds:N0} 秒 ({inst.PrismDurationDisplay})  →  超出数值范围（将被跳过）");
            }
        }

        if (targets.Count > maxPreviewLines)
        {
            summaryBuilder.AppendLine($"...以及其余 {targets.Count - maxPreviewLines} 个实例。");
        }

        var confirm = MessageBox.Show(
            summaryBuilder.ToString(),
            "确认校准游玩时间",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);

        if (confirm != MessageBoxResult.Yes)
        {
            StatusText = "已取消校准操作。";
            return;
        }

        int successCount = 0;
        var errors = new List<string>();

        foreach (var inst in targets)
        {
            try
            {
                if (!File.Exists(inst.InstanceCfgPath))
                {
                    errors.Add($"{inst.DisplayName}: 缺少 instance.cfg");
                    continue;
                }

                var diskCfg = InstanceConfigService.ReadConfig(inst.InstanceCfgPath);
                if (diskCfg.TotalTimePlayedSeconds != inst.PrismTotalSeconds)
                {
                    errors.Add($"{inst.DisplayName}: instance.cfg 在扫描后已被外部修改（磁盘为 {diskCfg.TotalTimePlayedSeconds:N0} 秒，扫描缓存为 {inst.PrismTotalSeconds:N0} 秒），请重新扫描后再校准");
                    continue;
                }

                if (!inst.TryComputeTargetSeconds(mode, out var targetSeconds))
                {
                    errors.Add($"{inst.DisplayName}: 累加后的游玩时间超出范围");
                    continue;
                }

                _backupService.CreateBackup(inst.Model, targetSeconds, mode);
                InstanceConfigService.UpdateTotalTimePlayed(inst.InstanceCfgPath, targetSeconds);
                inst.UpdatePrismSeconds(targetSeconds, hasBackup: true);
                successCount++;
            }
            catch (Exception ex)
            {
                errors.Add($"{inst.DisplayName}: {ex.Message}");
            }
        }

        _instancesView.Refresh();
        RaiseActionCommands();

        if (errors.Count == 0)
        {
            StatusText = $"校准完成：已成功更新 {successCount} 个实例（{mode.ToDisplayName()}），原始文件已自动备份。";
            MessageBox.Show(
                $"已成功校准 {successCount} 个实例的游玩时间！\n\n备份位置：\n{_backupService.BackupsRootDir}",
                "校准成功",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        else
        {
            StatusText = $"校准完成：成功 {successCount} 个，失败 {errors.Count} 个。";
            MessageBox.Show(
                $"成功 {successCount} 个，失败 {errors.Count} 个：\n\n{string.Join("\n", errors)}",
                "部分校准失败",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void RestoreLatestBackup()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        var latest = _backupService.ListBackupsForInstance(SelectedInstance.InstanceCfgPath).FirstOrDefault();
        if (latest is null)
        {
            SelectedInstance.HasBackup = false;
            RaiseActionCommands();
            MessageBox.Show("当前实例没有可用的备份记录。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var confirm = MessageBox.Show(
            $"确定要恢复实例「{SelectedInstance.DisplayName}」的上次备份吗？\n\n" +
            $"备份时间：{latest.CreatedAt:yyyy-MM-dd HH:mm:ss}\n" +
            $"将恢复 totalTimePlayed：{SelectedInstance.PrismTotalSeconds:N0} 秒  →  {latest.PreviousTotalSeconds:N0} 秒",
            "确认恢复备份",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            _backupService.RestoreBackup(latest);
            var reloaded = InstanceConfigService.ReadConfig(SelectedInstance.InstanceCfgPath);
            var stillHasBackup = _backupService.ListBackupsForInstance(SelectedInstance.InstanceCfgPath).Count > 0;
            SelectedInstance.UpdatePrismSeconds(reloaded.TotalTimePlayedSeconds, stillHasBackup);
            _instancesView.Refresh();
            RaiseActionCommands();
            StatusText = $"已恢复「{SelectedInstance.DisplayName}」的备份（{latest.CreatedAt:yyyy-MM-dd HH:mm:ss}），totalTimePlayed={reloaded.TotalTimePlayedSeconds:N0} 秒。";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"恢复备份失败：\n{ex.Message}", "恢复失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ExecuteTransferPlaytime()
    {
        if (SelectedInstance is null || SelectedTransferTarget is null)
        {
            return;
        }

        var source = SelectedInstance;
        var target = SelectedTransferTarget;
        var mode = TransferMode;
        var modeLabel = mode == PlaytimeTransferMode.Move ? "移动 (Move)" : "复制 (Copy)";

        CheckPrismRunning();
        if (IsPrismRunning)
        {
            var runningConfirm = MessageBox.Show(
                "检测到 Prism Launcher (prismlauncher.exe) 正在运行！\n\n" +
                "Prism 运行期间可能会在内存中缓存游玩时间，并在退出时覆写 instance.cfg，导致本次游玩时间转移失效。\n\n" +
                "建议先关闭 Prism Launcher。是否仍要强制继续转移？",
                "警告：Prism Launcher 正在运行",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);

            if (runningConfirm != MessageBoxResult.Yes)
            {
                StatusText = "已取消游玩时间转移（Prism Launcher 正在运行）。";
                return;
            }
        }

        try
        {
            var preview = _transferService.Preview(mode, source.Model, target.Model);
            if (!preview.Success || !string.IsNullOrWhiteSpace(preview.ErrorMessage))
            {
                var err = preview.ErrorMessage ?? "预检未通过，无法执行转移。";
                StatusText = $"转移预检失败：{err}";
                MessageBox.Show(err, "无法执行转移", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var summary = new StringBuilder();
            summary.AppendLine($"转移模式：{modeLabel}");
            summary.AppendLine($"转移时长：{preview.TransferredSeconds:N0} 秒 ({TimeFormatHelper.FormatDuration(preview.TransferredSeconds)})");
            summary.AppendLine();
            summary.AppendLine($"• 源实例：{preview.SourceDisplayName}");
            summary.AppendLine(mode == PlaytimeTransferMode.Move
                ? $"  {preview.SourceCfgBeforeSeconds:N0} 秒 ({TimeFormatHelper.FormatDuration(preview.SourceCfgBeforeSeconds)})  →  {preview.SourceAfterSeconds:N0} 秒 ({TimeFormatHelper.FormatDuration(preview.SourceAfterSeconds)})"
                : $"  保持不变（{preview.SourceCfgBeforeSeconds:N0} 秒 / {TimeFormatHelper.FormatDuration(preview.SourceCfgBeforeSeconds)}）");
            summary.AppendLine($"• 目标实例：{preview.TargetDisplayName}");
            summary.AppendLine($"  {preview.TargetBeforeSeconds:N0} 秒 ({TimeFormatHelper.FormatDuration(preview.TargetBeforeSeconds)})  →  {preview.TargetAfterSeconds:N0} 秒 ({TimeFormatHelper.FormatDuration(preview.TargetAfterSeconds)})");

            if (!string.IsNullOrWhiteSpace(preview.Warning))
            {
                summary.AppendLine();
                summary.AppendLine($"警告：{preview.Warning}");
            }

            summary.AppendLine();
            summary.Append("写入前会自动备份相关实例的 instance.cfg，是否确认执行？");

            var confirm = MessageBox.Show(
                summary.ToString(),
                "确认转移游玩时间",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No);

            if (confirm != MessageBoxResult.Yes)
            {
                StatusText = "已取消游玩时间转移。";
                return;
            }

            var result = _transferService.Transfer(mode, source.Model, target.Model);
            if (result.Success)
            {
                var reloadedSource = InstanceConfigService.ReadConfig(source.InstanceCfgPath);
                source.UpdatePrismSeconds(reloadedSource.TotalTimePlayedSeconds, hasBackup: true);
                source.RefreshComputedProperties();

                var reloadedTarget = InstanceConfigService.ReadConfig(target.InstanceCfgPath);
                target.UpdatePrismSeconds(reloadedTarget.TotalTimePlayedSeconds, hasBackup: true);
                target.RefreshComputedProperties();

                _instancesView.Refresh();
                RefreshTransferPreview();
                RaiseActionCommands();

                StatusText = $"游玩时间转移完成（{modeLabel}）：{result.SourceDisplayName} → {result.TargetDisplayName}，共 {result.TransferredSeconds:N0} 秒。";

                var successMsg = new StringBuilder();
                successMsg.AppendLine($"已成功完成游玩时间转移（{modeLabel}）！");
                successMsg.AppendLine();
                successMsg.AppendLine(mode == PlaytimeTransferMode.Move
                    ? $"源实例「{result.SourceDisplayName}」：{result.SourceCfgBeforeSeconds:N0} 秒 → {reloadedSource.TotalTimePlayedSeconds:N0} 秒"
                    : $"源实例「{result.SourceDisplayName}」：保持不变（{result.SourceCfgBeforeSeconds:N0} 秒）");
                successMsg.AppendLine($"目标实例「{result.TargetDisplayName}」：{result.TargetBeforeSeconds:N0} 秒 → {reloadedTarget.TotalTimePlayedSeconds:N0} 秒");
                if (!string.IsNullOrWhiteSpace(result.Warning))
                {
                    successMsg.AppendLine();
                    successMsg.AppendLine($"提示：{result.Warning}");
                }

                successMsg.AppendLine();
                successMsg.Append($"备份位置：\n{_backupService.BackupsRootDir}");

                MessageBox.Show(
                    successMsg.ToString(),
                    "转移成功",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            else
            {
                SyncInstanceFromDiskSafe(source);
                SyncInstanceFromDiskSafe(target);
                _instancesView.Refresh();
                RefreshTransferPreview();
                RaiseActionCommands();

                var errMsg = new StringBuilder();
                if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
                {
                    errMsg.AppendLine(result.ErrorMessage);
                }

                if (!string.IsNullOrWhiteSpace(result.Warning))
                {
                    errMsg.AppendLine($"警告：{result.Warning}");
                }

                var detail = errMsg.Length > 0 ? errMsg.ToString().Trim() : "转移失败，原因未知。";
                StatusText = $"游玩时间转移失败：{detail}";
                MessageBox.Show(detail, "转移失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            StatusText = $"游玩时间转移失败：{ex.Message}";
            MessageBox.Show($"执行游玩时间转移时发生错误：\n{ex.Message}", "转移失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SyncInstanceFromDiskSafe(InstanceViewModel instance)
    {
        try
        {
            var hasBackup = _backupService.ListBackupsForInstance(instance.InstanceCfgPath).Count > 0;
            if (File.Exists(instance.InstanceCfgPath))
            {
                var reloaded = InstanceConfigService.ReadConfig(instance.InstanceCfgPath);
                instance.UpdatePrismSeconds(reloaded.TotalTimePlayedSeconds, hasBackup);
            }
            else
            {
                instance.HasBackup = hasBackup;
            }
        }
        catch
        {
            // 同步失败不影响错误提示展示
        }
    }

    private void OpenInstanceFolder()
    {
        if (SelectedInstance is null || !Directory.Exists(SelectedInstance.FolderPath))
        {
            return;
        }

        TryStartProcess(SelectedInstance.FolderPath);
    }

    private void OpenInstanceCfg()
    {
        if (SelectedInstance is null || !File.Exists(SelectedInstance.InstanceCfgPath))
        {
            return;
        }

        TryStartProcess("notepad.exe", SelectedInstance.InstanceCfgPath);
    }

    private void OpenBackupsFolder()
    {
        Directory.CreateDirectory(_backupService.BackupsRootDir);
        TryStartProcess(_backupService.BackupsRootDir);
    }

    private static void TryStartProcess(string fileName, string? arguments = null)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                UseShellExecute = true
            };
            if (!string.IsNullOrEmpty(arguments))
            {
                psi.Arguments = $"\"{arguments}\"";
            }

            Process.Start(psi);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"无法打开目标：\n{ex.Message}", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void RaiseActionCommands()
    {
        SelectAllWorldsCommand.RaiseCanExecuteChanged();
        DeselectAllWorldsCommand.RaiseCanExecuteChanged();
        SelectMaxWorldCommand.RaiseCanExecuteChanged();
        ApplyCurrentCommand.RaiseCanExecuteChanged();
        ApplyBatchCommand.RaiseCanExecuteChanged();
        RestoreLatestBackupCommand.RaiseCanExecuteChanged();
        TransferPlaytimeCommand.RaiseCanExecuteChanged();
        OpenInstanceFolderCommand.RaiseCanExecuteChanged();
        OpenInstanceCfgCommand.RaiseCanExecuteChanged();
        ScanCommand.RaiseCanExecuteChanged();
    }
}
