using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RokHud.Core.ProcessIntelligence;
using RokHud.Windows.Power;
using RokHud.Windows.Appearance;
using RokHud.Windows.Startup;
using Microsoft.Win32;

namespace RokHud.UI;

public partial class MainWindow : Window
{
    private readonly IProcessSnapshotProvider _snapshotProvider;
    private readonly PowerPlanProvider _powerPlanProvider = new();
    private readonly WallpaperProvider _wallpaperProvider = new();
    private readonly StartupItemProvider _startupItemProvider = new();
    private readonly ObservableCollection<ProcessRow> _processes = [];
    private ICollectionView _processView = null!;
    private readonly DispatcherTimer _refreshTimer;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private bool _isClosed;
    private DateTime _lastSnapshotAt;

    public MainWindow()
        : this(new ProcessSnapshotProvider())
    {
    }

    public MainWindow(IProcessSnapshotProvider snapshotProvider)
    {
        ArgumentNullException.ThrowIfNull(snapshotProvider);

        _snapshotProvider = snapshotProvider;
        InitializeComponent();
        UpdateOverviewSystemInfo();
        UpdateCurrentWallpaper();

        _processView = CollectionViewSource.GetDefaultView(_processes);
        _processView.SortDescriptions.Add(new SortDescription(nameof(ProcessRow.MemoryMiB), ListSortDirection.Descending));
        _processView.Filter = FilterProcess;
        ProcessGrid.ItemsSource = _processView;

        _refreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(3)
        };
        _refreshTimer.Tick += RefreshTimer_Tick;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            var useDarkMode = 1;
            _ = DwmSetWindowAttribute(
                handle,
                20,
                ref useDarkMode,
                sizeof(int));
        }
        catch (DllNotFoundException)
        {
            // Older Windows installations may not expose DWM APIs.
        }
        catch (EntryPointNotFoundException)
        {
            // Dark title-bar support is optional on older Windows builds.
        }
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(
        IntPtr windowHandle,
        int attribute,
        ref int attributeValue,
        int attributeSize);
    private void UpdateOverviewSystemInfo()
    {
        MachineNameText.Text = Environment.MachineName;
        WindowsVersionText.Text = Environment.OSVersion.Version.ToString();
        ProcessorCountText.Text = Environment.ProcessorCount.ToString();

        try
        {
            var systemRoot = Path.GetPathRoot(Environment.SystemDirectory);
            if (!string.IsNullOrEmpty(systemRoot))
            {
                var systemDrive = new DriveInfo(systemRoot);
                if (systemDrive.IsReady)
                {
                    var freeGiB = systemDrive.AvailableFreeSpace / 1024d / 1024d / 1024d;
                    SystemDriveText.Text = $"{freeGiB:F1} GiB свободно";
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            SystemDriveText.Text = "Недоступен";
        }
    }
    private void UpdateCurrentWallpaper()
    {
        try
        {
            var currentPath = _wallpaperProvider.GetCurrentWallpaper();
            CurrentWallpaperText.Text = string.IsNullOrWhiteSpace(currentPath)
                ? "Не задано"
                : Path.GetFileName(currentPath);
            CurrentWallpaperText.ToolTip = currentPath ?? "Не задано";
            CurrentWallpaperPreview.Source = null;
            WallpaperPreviewPlaceholder.Visibility = Visibility.Visible;

            if (!string.IsNullOrWhiteSpace(currentPath) && File.Exists(currentPath))
            {
                var preview = new BitmapImage();
                preview.BeginInit();
                preview.CacheOption = BitmapCacheOption.OnLoad;
                preview.DecodePixelWidth = 380;
                preview.UriSource = new Uri(currentPath, UriKind.Absolute);
                preview.EndInit();
                preview.Freeze();

                CurrentWallpaperPreview.Source = preview;
                WallpaperPreviewPlaceholder.Visibility = Visibility.Collapsed;
            }
        }
        catch (Exception ex)
        {
            CurrentWallpaperPreview.Source = null;
            WallpaperPreviewPlaceholder.Visibility = Visibility.Visible;
            CurrentWallpaperText.Text = "Не удалось прочитать текущие обои";
            CurrentWallpaperText.ToolTip = ex.Message;
        }
    }

    private void ChooseWallpaperButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выбери изображение для рабочего стола",
            Filter = "Изображения|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true)
            return;

        var confirmation = MessageBox.Show(
            $"Установить выбранное изображение как обои рабочего стола?\n\n{Path.GetFileName(dialog.FileName)}",
            "Подтверждение изменения",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirmation != MessageBoxResult.Yes)
            return;

        ChooseWallpaperButton.IsEnabled = false;
        try
        {
            _wallpaperProvider.SetWallpaper(dialog.FileName);
            UpdateCurrentWallpaper();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Не удалось изменить обои: {ex.Message}",
                "Ошибка",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            ChooseWallpaperButton.IsEnabled = true;
        }
    }
    private async Task RefreshPowerPlansAsync()
    {
        RefreshPowerPlansButton.IsEnabled = false;
        ApplyPowerPlanButton.IsEnabled = false;
        PowerPlanStatusText.Text = "Чтение планов питания…";

        try
        {
            var plans = await Task.Run(() => _powerPlanProvider.GetPowerPlans());
            PowerPlanComboBox.ItemsSource = plans;
            var activePlan = plans.FirstOrDefault(plan => plan.IsActive);
            PowerPlanComboBox.SelectedValue = activePlan?.Id;
            PowerPlanStatusText.Text = activePlan is null
                ? $"Найдено планов: {plans.Count}. Активный план не определён."
                : $"Активный план: {activePlan.Name}";
            UpdatePowerPlanActionState();
        }
        catch (Exception ex)
        {
            PowerPlanStatusText.Text = $"Не удалось прочитать планы питания: {ex.Message}";
        }
        finally
        {
            RefreshPowerPlansButton.IsEnabled = true;
        }
    }

    private void PowerPlanComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdatePowerPlanActionState();
    }

    private void UpdatePowerPlanActionState()
    {
        ApplyPowerPlanButton.IsEnabled =
            PowerPlanComboBox.SelectedItem is PowerPlanInfo selectedPlan
            && !selectedPlan.IsActive;
    }
    private async void RefreshPowerPlansButton_Click(object sender, RoutedEventArgs e)
    {
        await RefreshPowerPlansAsync();
    }

    private async void ApplyPowerPlanButton_Click(object sender, RoutedEventArgs e)
    {
        if (PowerPlanComboBox.SelectedItem is not PowerPlanInfo selectedPlan)
        {
            PowerPlanStatusText.Text = "Сначала выберите план питания.";
            return;
        }

        if (selectedPlan.IsActive)
        {
            PowerPlanStatusText.Text = $"Уже активен план «{selectedPlan.Name}».";
            return;
        }

        var confirmation = MessageBox.Show(
            $"Переключить Windows на план «{selectedPlan.Name}»? Это изменит только активный план питания.",
            "Подтверждение изменения",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirmation != MessageBoxResult.Yes)
            return;

        ApplyPowerPlanButton.IsEnabled = false;
        RefreshPowerPlansButton.IsEnabled = false;
        PowerPlanStatusText.Text = "Применение плана питания…";

        try
        {
            var activePlan = await Task.Run(
                () => _powerPlanProvider.SetActive(selectedPlan.Id));
            await RefreshPowerPlansAsync();
            PowerPlanStatusText.Text = $"Активен план: {activePlan.Name}";
        }
        catch (Exception ex)
        {
            PowerPlanStatusText.Text = $"Не удалось применить план: {ex.Message}";
        }
        finally
        {
            UpdatePowerPlanActionState();
            RefreshPowerPlansButton.IsEnabled = true;
        }
    }
    private async Task RefreshStartupItemsAsync()
    {
        RefreshStartupButton.IsEnabled = false;
        ToggleStartupButton.IsEnabled = false;
        StartupStatusText.Text = "Чтение автозагрузки пользователя…";
        try
        {
            var items = await Task.Run(() => _startupItemProvider.GetItems());
            StartupItemsGrid.ItemsSource = items;
            StartupStatusText.Text = $"Найдено записей: {items.Count}. Только текущий пользователь.";
            UpdateStartupActionState();
        }
        catch (Exception ex)
        {
            StartupStatusText.Text = $"Не удалось прочитать автозагрузку: {ex.Message}";
        }
        finally
        {
            RefreshStartupButton.IsEnabled = true;
        }
    }

    private void StartupItemsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateStartupActionState();
    }

    private void UpdateStartupActionState()
    {
        if (StartupItemsGrid?.SelectedItem is StartupItemInfo selected)
        {
            ToggleStartupButton.IsEnabled = true;
            ToggleStartupButton.Content = selected.IsEnabled ? "Отключить" : "Восстановить";
        }
        else if (ToggleStartupButton is not null)
        {
            ToggleStartupButton.IsEnabled = false;
            ToggleStartupButton.Content = "Отключить";
        }
    }

    private async void RefreshStartupButton_Click(object sender, RoutedEventArgs e)
    {
        await RefreshStartupItemsAsync();
    }

    private async void ToggleStartupButton_Click(object sender, RoutedEventArgs e)
    {
        if (StartupItemsGrid.SelectedItem is not StartupItemInfo selected)
            return;

        var action = selected.IsEnabled ? "отключить" : "восстановить";
        var detail = selected.IsEnabled
            ? "Запись будет перемещена в резервный раздел ROK HUD. Её можно будет восстановить."
            : "Запись будет возвращена в исходный раздел автозагрузки.";

        var confirmation = MessageBox.Show(
            $"Вы действительно хотите {action} «{selected.Name}»?\n\n{detail}\n\nКоманда: {selected.Command}",
            "Подтверждение изменения автозагрузки",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirmation != MessageBoxResult.Yes)
            return;

        ToggleStartupButton.IsEnabled = false;
        RefreshStartupButton.IsEnabled = false;
        StartupStatusText.Text = selected.IsEnabled ? "Отключение записи…" : "Восстановление записи…";
        try
        {
            await Task.Run(() => _startupItemProvider.SetEnabled(selected.Name, !selected.IsEnabled));
            await RefreshStartupItemsAsync();
            StartupStatusText.Text = selected.IsEnabled
                ? $"«{selected.Name}» отключена. Запись сохранена для восстановления."
                : $"«{selected.Name}» восстановлена в автозагрузке.";
        }
        catch (Exception ex)
        {
            StartupStatusText.Text = $"Не удалось изменить запись: {ex.Message}";
        }
        finally
        {
            RefreshStartupButton.IsEnabled = true;
            UpdateStartupActionState();
        }
    }

    private void NavigationButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string page })
        {
            return;
        }

        SetActivePage(page);
    }

    private void SetActivePage(string page)
    {
        OverviewPage.Visibility = page == "Overview" ? Visibility.Visible : Visibility.Collapsed;
        UpdateNavigationSelection(page);
        ProcessesPage.Visibility = page == "Processes" ? Visibility.Visible : Visibility.Collapsed;
        OptimizePage.Visibility = page == "Optimize" ? Visibility.Visible : Visibility.Collapsed;
        UpgradePage.Visibility = page == "Upgrade" ? Visibility.Visible : Visibility.Collapsed;
        ToolsPage.Visibility = page == "Tools" ? Visibility.Visible : Visibility.Collapsed;

        (PageTitle.Text, PageSubtitle.Text) = page switch
        {
            "Overview" => ("Обзор", "Состояние системы и быстрый доступ к функциям."),
            "Processes" => ("Процессы", "Мониторинг запущенных процессов в режиме только для чтения."),
            "Optimize" => ("Оптимизация", "Управление производительностью и системными настройками."),
            "Upgrade" => ("Оформление", "Темы и визуальная настройка Windows."),
            "Tools" => ("Инструменты", "Диагностика, обслуживание и восстановление."),
            _ => ("ROK HUD", "Windows Control")
        };

        if (page == "Processes")
        {
            _refreshTimer.Start();
            _ = RefreshProcessesAsync();
        }
        else
        {
            _refreshTimer.Stop();
        }

        if (page == "Optimize")
        {
            _ = RefreshPowerPlansAsync();
            _ = RefreshStartupItemsAsync();
        }
    }

    private void UpdateNavigationSelection(string activePage)
    {
        var buttons = new[]
        {
            (OverviewNavButton, "Overview"),
            (ProcessesNavButton, "Processes"),
            (OptimizeNavButton, "Optimize"),
            (UpgradeNavButton, "Upgrade"),
            (ToolsNavButton, "Tools")
        };

        foreach (var (button, page) in buttons)
        {
            var isActive = page == activePage;
            button.Background = isActive
                ? new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(57, 34, 42))
                : System.Windows.Media.Brushes.Transparent;
            button.Foreground = isActive
                ? System.Windows.Media.Brushes.White
                : new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(174, 183, 197));
        }
    }
    private void ProcessSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (ProcessSearchPlaceholder is not null)
        {
            ProcessSearchPlaceholder.Visibility = string.IsNullOrEmpty(ProcessSearchBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        _processView?.Refresh();
        UpdateProcessStatus();
    }

    private void UpdateProcessStatus()
    {
        if (_isClosed || ProcessStatus is null || _processView is null)
        {
            return;
        }

        var visibleCount = _processes.Count(row => FilterProcess(row));
        var updated = _lastSnapshotAt == default ? "ожидание первого снимка" : $"обновлено {_lastSnapshotAt:HH:mm:ss}";
        ProcessStatus.Text = $"Показано: {visibleCount} из {_processes.Count}  •  {updated}";
    }

    private bool FilterProcess(object item)
    {
        if (item is not ProcessRow row)
        {
            return false;
        }

        var query = ProcessSearchBox?.Text?.Trim();
        return string.IsNullOrEmpty(query)
            || row.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
            || row.Id.ToString().Contains(query, StringComparison.OrdinalIgnoreCase);
    }
    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        await RefreshProcessesAsync();
    }

    private async void RefreshTimer_Tick(object? sender, EventArgs e)
    {
        await RefreshProcessesAsync();
    }

    private async Task RefreshProcessesAsync()
    {
        if (_isClosed || ProcessesPage.Visibility != Visibility.Visible)
        {
            return;
        }

        if (!_refreshGate.Wait(0))
        {
            return;
        }

        RefreshButton.IsEnabled = false;
        ProcessStatus.Text = "Обновление списка…";

        try
        {
            var cancellationToken = _lifetime.Token;
            var snapshot = await Task.Run(
                () => _snapshotProvider.GetSnapshot(cancellationToken),
                cancellationToken);

            if (_isClosed || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            ApplySnapshot(snapshot);
            _lastSnapshotAt = DateTime.Now;
            UpdateProcessStatus();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // Expected when the window is closing.
        }
        catch (Exception)
        {
            if (!_isClosed)
            {
                ProcessStatus.Text = "Не удалось обновить список процессов.";
            }
        }
        finally
        {
            _refreshGate.Release();

            if (!_isClosed)
            {
                RefreshButton.IsEnabled = true;
            }
        }
    }

    private void ApplySnapshot(IReadOnlyList<ProcessSnapshotEntry> snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var currentById = _processes.ToDictionary(row => row.Id);
        var seenIds = new HashSet<int>();

        foreach (var entry in snapshot)
        {
            seenIds.Add(entry.Id);

            if (currentById.TryGetValue(entry.Id, out var existingRow))
            {
                existingRow.Update(entry);
            }
            else
            {
                _processes.Add(new ProcessRow(entry));
            }
        }

        for (var index = _processes.Count - 1; index >= 0; index--)
        {
            if (!seenIds.Contains(_processes[index].Id))
            {
                _processes.RemoveAt(index);
            }
        }
        _processView.Refresh();
    }

    protected override void OnClosed(EventArgs e)
    {
        _isClosed = true;
        _refreshTimer.Stop();
        _lifetime.Cancel();
        base.OnClosed(e);
    }
}
