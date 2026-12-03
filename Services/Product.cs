using System.ComponentModel;
using System.Net.Http;
using System.Runtime.CompilerServices;

namespace ClaudeUpdateWidget.Services;

/// <summary>One updatable app, and the state its row in the widget binds to.</summary>
public abstract class Product : INotifyPropertyChanged
{
    protected readonly HttpClient Http;
    protected readonly Settings Settings;

    private string _installed = "—", _latest = "—", _status = "Waiting…";
    private string? _actionText, _failedVersion;
    private double _percent;
    private bool _showProgress, _indeterminate, _busy;

    protected Product(HttpClient http, Settings settings) => (Http, Settings) = (http, settings);

    public abstract string Name { get; }

    public string Installed { get => _installed; private set => Set(ref _installed, value); }
    public string Latest { get => _latest; private set => Set(ref _latest, value); }
    public string Status { get => _status; protected set => Set(ref _status, value); }
    public string? ActionText { get => _actionText; protected set => Set(ref _actionText, value); }
    public double Percent { get => _percent; private set => Set(ref _percent, value); }
    public bool ShowProgress { get => _showProgress; private set => Set(ref _showProgress, value); }
    public bool Indeterminate { get => _indeterminate; private set => Set(ref _indeterminate, value); }

    protected abstract Task<Version?> GetInstalledAsync(CancellationToken ct);
    protected abstract Task<Version> GetLatestAsync(CancellationToken ct);
    protected abstract Task UpdateAsync(Version target, CancellationToken ct);

    /// <summary>True if this version is installed but only takes effect after a restart.</summary>
    protected virtual bool IsStaged(Version target) => false;

    /// <summary>Checks versions, then updates if asked to (button) or allowed to (auto-update).</summary>
    public async Task RefreshAsync(bool userRequestedUpdate, CancellationToken ct)
    {
        if (_busy) return;
        _busy = true;
        Version? latest = null;
        try
        {
            ActionText = null;
            Status = "Checking…";
            var installed = await GetInstalledAsync(ct);
            Installed = installed?.ToString() ?? "not installed";
            latest = await GetLatestAsync(ct);
            Latest = latest.ToString();

            if (installed is null)
            {
                Status = "Not installed";
            }
            else if (installed >= latest)
            {
                Status = "Up to date";
            }
            else if (IsStaged(latest))
            {
                Status = "Ready — applies when the app restarts";
            }
            else if (userRequestedUpdate || (Settings.AutoUpdate && !Settings.CheckOnly && _failedVersion != latest.ToString()))
            {
                await UpdateAsync(latest, ct);
                Installed = (await GetInstalledAsync(ct))?.ToString() ?? Installed;
                _failedVersion = null;
            }
            else
            {
                Status = "Update available";
                ActionText = "Update";
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            // Don't auto-retry the same version in a loop; the Retry button still works.
            _failedVersion = latest?.ToString();
            Status = e.Message;
            ActionText = "Retry";
        }
        finally
        {
            ShowProgress = false;
            _busy = false;
        }
    }

    protected IProgress<DownloadProgress> DownloadReporter()
    {
        ShowProgress = true;
        Indeterminate = false;
        Percent = 0;
        Status = "Starting download…";
        return new Progress<DownloadProgress>(p =>
        {
            const double MB = 1024 * 1024;
            Percent = p.Total > 0 ? 100.0 * p.Received / p.Total : 0;
            var speed = p.BytesPerSecond > 0 ? $" · {p.BytesPerSecond / MB:0.0} MB/s" : "";
            Status = $"Downloading {Percent:0}% · {p.Received / MB:0} / {p.Total / MB:0} MB{speed}";
        });
    }

    /// <summary>Shows a phase after the download; a null percent means "length unknown".</summary>
    protected void ShowPhase(string status, double? percent = null)
    {
        void Apply()
        {
            ShowProgress = true;
            Indeterminate = percent is null;
            Percent = percent ?? 0;
            Status = status;
        }

        // Install progress arrives on background threads.
        var dispatcher = System.Windows.Application.Current.Dispatcher;
        if (dispatcher.CheckAccess()) Apply();
        else dispatcher.BeginInvoke(Apply);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
