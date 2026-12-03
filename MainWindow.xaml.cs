using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ClaudeUpdateWidget.Services;
using Microsoft.Win32;

namespace ClaudeUpdateWidget;

public partial class MainWindow : Window
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "ClaudeUpdateWidget";

    private readonly Settings _settings = Settings.Load();
    private readonly CancellationTokenSource _closing = new();
    private readonly Product[] _products;
    private readonly DispatcherTimer _timer;

    public MainWindow()
    {
        InitializeComponent();

        // --no-auto: check versions only for this run, without changing the saved preference.
        _settings.CheckOnly = Environment.GetCommandLineArgs().Contains("--no-auto");

        var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ClaudeUpdateWidget/1.0");
        _products = [new ClaudeCodeProduct(http, _settings), new ClaudeDesktopProduct(http, _settings)];
        Rows.ItemsSource = _products;

        AutoUpdateItem.IsChecked = _settings.AutoUpdate && !_settings.CheckOnly;
        AutoUpdateItem.IsEnabled = !_settings.CheckOnly;
        using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
            StartupItem.IsChecked = key?.GetValue(RunValue) is not null;

        RestorePosition();

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMinutes(Math.Max(5, _settings.CheckIntervalMinutes)),
        };
        _timer.Tick += async (_, _) => await CheckAllAsync();

        SourceInitialized += (_, _) => DesktopLayer.Attach(this);
        Loaded += async (_, _) =>
        {
            _timer.Start();
            await CheckAllAsync();
        };
        Closed += (_, _) => _closing.Cancel();
    }

    private async Task CheckAllAsync()
    {
        try
        {
            await Task.WhenAll(_products.Select(p => p.RefreshAsync(false, _closing.Token)));
            CheckedText.Text = $"checked {DateTime.Now:HH:mm}";
        }
        catch (OperationCanceledException) { /* closing */ }
    }

    private async void Action_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not Product product) return;
        (product as ClaudeDesktopProduct)?.ApproveAdmin();
        try { await product.RefreshAsync(true, _closing.Token); }
        catch (OperationCanceledException) { /* closing */ }
    }

    private async void CheckNow_Click(object sender, RoutedEventArgs e) => await CheckAllAsync();

    private async void AutoUpdate_Click(object sender, RoutedEventArgs e)
    {
        _settings.AutoUpdate = AutoUpdateItem.IsChecked;
        _settings.Save();
        if (_settings.AutoUpdate) await CheckAllAsync();
    }

    private void Startup_Click(object sender, RoutedEventArgs e)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (StartupItem.IsChecked) key.SetValue(RunValue, $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue(RunValue, throwOnMissingValue: false);
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void Drag(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is Button) return;
        DragMove(); // returns when the mouse button is released
        _settings.Left = Left;
        _settings.Top = Top;
        _settings.Save();
    }

    private void RestorePosition()
    {
        var area = SystemParameters.WorkArea;
        var left = _settings.Left ?? area.Right - Width - 16;
        var top = _settings.Top ?? area.Top + 16;

        // Fall back to the primary screen if the saved spot is on a monitor that's gone.
        var screens = new Rect(
            SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (!screens.Contains(new Point(left + 40, top + 20)))
            (left, top) = (area.Right - Width - 16, area.Top + 16);

        (Left, Top) = (left, top);
    }
}
