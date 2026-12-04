using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcOptimizer.Services;

namespace PcOptimizer.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    public DashboardViewModel DashboardVm { get; }
    public GamesViewModel GamesVm { get; }
    public ServicesViewModel ServicesVm { get; }
    public StartupViewModel StartupVm { get; }
    public MemoryViewModel MemoryVm { get; }
    public GamingTweaksViewModel GamingVm { get; }
    public CleanerViewModel CleanerVm { get; }
    public BackupViewModel BackupVm { get; }

    [ObservableProperty]
    private object? _currentView;

    [ObservableProperty]
    private string _activePageKey = "Dashboard";

    [ObservableProperty]
    private string _statusMessage = "Pronto. Alterações criam backup automático antes de modificar o Windows.";

    [ObservableProperty]
    private bool _isAdmin;

    public MainWindowViewModel()
    {
        IsAdmin = AdminHelper.IsRunningAsAdministrator();

        var hardwareService = new HardwareInfoService();
        var serviceManager = new WindowsServiceManager();
        var startupService = new StartupManagerService();
        var memoryService = new MemoryOptimizerService();
        var tweakManager = new RegistryTweakManager();
        var powerPlanManager = new PowerPlanManager();
        var cleanerService = new TempCleanerService();
        var backupService = new BackupService();
        var networkDiskService = new NetworkAndDiskService();
        var gameLibraryService = new GameLibraryService();
        var gameBoosterService = new GameBoosterService(powerPlanManager, memoryService);

        GamesVm = new GamesViewModel(
            gameLibraryService,
            gameBoosterService,
            Notify,
            OnStateChanged);

        ServicesVm = new ServicesViewModel(
            serviceManager,
            backupService,
            () => GamingVm!.Tweaks,
            powerPlanManager,
            Notify,
            OnStateChanged);

        GamingVm = new GamingTweaksViewModel(
            tweakManager,
            powerPlanManager,
            backupService,
            networkDiskService,
            () => ServicesVm.AllServices,
            Notify,
            OnStateChanged);

        DashboardVm = new DashboardViewModel(
            hardwareService,
            ServicesVm,
            GamingVm,
            powerPlanManager,
            Notify);

        StartupVm = new StartupViewModel(startupService, Notify);
        MemoryVm = new MemoryViewModel(memoryService, Notify);
        CleanerVm = new CleanerViewModel(cleanerService, networkDiskService, Notify);

        BackupVm = new BackupViewModel(
            backupService,
            serviceManager,
            tweakManager,
            powerPlanManager,
            ServicesVm,
            GamingVm,
            Notify,
            OnStateChanged);

        ServicesVm.Load();
        StartupVm.Load();
        GamingVm.Load();
        GamesVm.Load();
        BackupVm.RefreshStatus();
        _ = DashboardVm.RefreshAsync();

        CurrentView = DashboardVm;
    }

    private void Notify(string message) => StatusMessage = message;

    private void OnStateChanged()
    {
        DashboardVm.UpdateCounters();
        GamingVm.Load();
        BackupVm.RefreshStatus();
    }

    [RelayCommand]
    private void Navigate(string pageKey)
    {
        ActivePageKey = pageKey;
        CurrentView = pageKey switch
        {
            "Dashboard" => DashboardVm,
            "Games" => GamesVm,
            "Services" => ServicesVm,
            "Startup" => StartupVm,
            "Memory" => MemoryVm,
            "Gaming" => GamingVm,
            "Cleaner" => CleanerVm,
            "Backup" => BackupVm,
            _ => DashboardVm
        };

        if (pageKey == "Dashboard")
            _ = DashboardVm.RefreshAsync();
        else if (pageKey == "Games" && !GamesVm.HasGames)
            _ = GamesVm.InitializeAsync();
        else if (pageKey == "Startup")
            StartupVm.Load();
        else if (pageKey == "Memory")
            _ = MemoryVm.RefreshAsync();
        else if (pageKey == "Gaming")
            GamingVm.RefreshActiveSelections();
        else if (pageKey == "Cleaner")
            CleanerVm.RefreshStorageStatus();
        else if (pageKey == "Backup")
            BackupVm.RefreshStatus();
    }
}
