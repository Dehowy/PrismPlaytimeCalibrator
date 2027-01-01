using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using PrismPlaytimeCalibrator.App.Themes;
using PrismPlaytimeCalibrator.App.ViewModels;

namespace PrismPlaytimeCalibrator.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private bool _groupSyncQueued;
    private bool _transferTargetSyncQueued;

    public MainWindow()
    {
        InitializeComponent();
        _viewModel = new MainViewModel();
        DataContext = _viewModel;
        _viewModel.Groups.CollectionChanged += OnGroupsCollectionChanged;
        _viewModel.TransferTargets.CollectionChanged += OnTransferTargetsCollectionChanged;
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
    }

    private void OnGroupsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_groupSyncQueued)
        {
            return;
        }

        _groupSyncQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            _groupSyncQueued = false;
            var index = _viewModel.Groups.IndexOf(_viewModel.SelectedGroup);
            if (index >= 0 && GroupComboBox.SelectedIndex != index)
            {
                GroupComboBox.SelectedIndex = index;
            }
        });
    }

    private void OnTransferTargetsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_transferTargetSyncQueued)
        {
            return;
        }

        _transferTargetSyncQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            _transferTargetSyncQueued = false;
            if (_viewModel.SelectedTransferTarget is null)
            {
                return;
            }

            var index = _viewModel.TransferTargets.IndexOf(_viewModel.SelectedTransferTarget);
            if (index >= 0 && TransferTargetComboBox.SelectedIndex != index)
            {
                TransferTargetComboBox.SelectedIndex = index;
            }
        });
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        ThemeManager.ApplyWindowTitleBarTheme(this);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        await _viewModel.InitializeAsync();

        // Progressive disclosure: auto-open path settings only when auto-locate could not resolve valid paths.
        if (!_viewModel.IsProgramFound || string.IsNullOrWhiteSpace(_viewModel.InstancesDir))
        {
            PathDrawerToggle.IsChecked = true;
        }
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;

        if (e.Key == Key.F5 || (modifiers == ModifierKeys.Control && e.Key == Key.R))
        {
            if (_viewModel.ScanCommand.CanExecute(null))
            {
                _viewModel.ScanCommand.Execute(null);
                e.Handled = true;
            }
            return;
        }

        if (modifiers == ModifierKeys.Control && e.Key == Key.F)
        {
            FocusSearchBox();
            e.Handled = true;
            return;
        }

        if (modifiers == ModifierKeys.Control && e.Key == Key.OemComma)
        {
            PathDrawerToggle.IsChecked = PathDrawerToggle.IsChecked != true;
            e.Handled = true;
            return;
        }

        if (modifiers == ModifierKeys.Control && e.Key == Key.O)
        {
            if (_viewModel.OpenInstanceFolderCommand.CanExecute(null))
            {
                _viewModel.OpenInstanceFolderCommand.Execute(null);
                e.Handled = true;
            }
            return;
        }

        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.A)
        {
            if (_viewModel.SelectAllFilteredInstancesCommand.CanExecute(null))
            {
                _viewModel.SelectAllFilteredInstancesCommand.Execute(null);
                e.Handled = true;
            }
            return;
        }

        if (modifiers == ModifierKeys.Control && e.Key == Key.D1)
        {
            WorkbenchTabControl.SelectedIndex = 0;
            e.Handled = true;
            return;
        }

        if (modifiers == ModifierKeys.Control && e.Key == Key.D2)
        {
            WorkbenchTabControl.SelectedIndex = 1;
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && SearchTextBox.IsKeyboardFocusWithin && !string.IsNullOrEmpty(SearchTextBox.Text))
        {
            SearchTextBox.Clear();
            e.Handled = true;
        }
    }

    private void FocusSearchBox()
    {
        SearchTextBox.Focus();
        SearchTextBox.SelectAll();
    }

    private void OnFocusSearchMenuClick(object sender, RoutedEventArgs e) => FocusSearchBox();

    private void OnTogglePathPanelMenuClick(object sender, RoutedEventArgs e) =>
        PathDrawerToggle.IsChecked = PathDrawerToggle.IsChecked != true;

    private void OnSwitchToCalibrateTabClick(object sender, RoutedEventArgs e) =>
        WorkbenchTabControl.SelectedIndex = 0;

    private void OnSwitchToTransferTabClick(object sender, RoutedEventArgs e) =>
        WorkbenchTabControl.SelectedIndex = 1;

    private void OnExitMenuClick(object sender, RoutedEventArgs e) => Close();
}
