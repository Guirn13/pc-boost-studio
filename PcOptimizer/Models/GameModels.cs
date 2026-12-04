using System.Text.Json.Serialization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PcOptimizer.Models;

public partial class GameItem : ObservableObject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _executablePath = string.Empty;

    [ObservableProperty]
    private string _launchUri = string.Empty;

    [ObservableProperty]
    private string _launchArguments = string.Empty;

    [ObservableProperty]
    private string _installDirectory = string.Empty;

    [ObservableProperty]
    private string _platform = "Manual";

    [ObservableProperty]
    private string _processName = string.Empty;

    [ObservableProperty]
    private DateTime? _lastPlayedUtc;

    [ObservableProperty]
    private bool _disableFullscreenOptimizations;

    [ObservableProperty]
    [property: JsonIgnore]
    private bool _isRunning;

    [ObservableProperty]
    [property: JsonIgnore]
    private ImageSource? _icon;

    [JsonIgnore]
    public bool HasExecutablePath => !string.IsNullOrWhiteSpace(ExecutablePath);

    [JsonIgnore]
    public string LastPlayedText => LastPlayedUtc.HasValue
        ? $"Última sessão: {LastPlayedUtc.Value.ToLocalTime():dd/MM/yyyy HH:mm}"
        : "Nunca iniciado por aqui";

    [JsonIgnore]
    public string DisplayPath => !string.IsNullOrWhiteSpace(ExecutablePath)
        ? ExecutablePath
        : LaunchUri;

    partial void OnLastPlayedUtcChanged(DateTime? value)
    {
        OnPropertyChanged(nameof(LastPlayedText));
    }
}

public class GameBoostProfile
{
    public const string DefaultHeavyApps = "chrome, msedge, opera, brave, firefox, wallpaper32, wallpaper64, OneDrive";

    public bool EnableUltimatePowerPlan { get; set; } = true;
    public bool OptimizeRamBeforeLaunch { get; set; } = true;
    public bool ForceHighPerformanceGpu { get; set; } = true;
    public bool SetHighCpuPriority { get; set; } = true;
    public bool EnableWindowsGameMode { get; set; } = true;
    public bool RestorePowerPlanOnExit { get; set; } = true;
    public bool CloseHeavyBackgroundApps { get; set; } = false;
    public string HeavyAppsToClose { get; set; } = DefaultHeavyApps;
}

public class GameLibraryStore
{
    public GameBoostProfile BoostProfile { get; set; } = new();
    public List<GameItem> Games { get; set; } = new();
}

public class GameBoostResult
{
    public bool Success { get; set; }
    public string Summary { get; set; } = string.Empty;
    public List<string> AppliedOptimizations { get; set; } = new();
    public string? PreviousPowerPlanGuid { get; set; }
    public string? PreviousPowerPlanName { get; set; }
    public int? LaunchedProcessId { get; set; }
    public string? TrackedProcessName { get; set; }
}
