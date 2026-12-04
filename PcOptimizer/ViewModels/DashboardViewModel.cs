using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcOptimizer.Models;
using PcOptimizer.Services;

namespace PcOptimizer.ViewModels;

public partial class DashboardViewModel : ObservableObject
{
    private readonly HardwareInfoService _hardwareService;
    private readonly ServicesViewModel _servicesVm;
    private readonly GamingTweaksViewModel _gamingVm;
    private readonly PowerPlanManager _powerPlanManager;
    private readonly Action<string> _notify;

    [ObservableProperty]
    private HardwareSummary _hardware = new();

    [ObservableProperty]
    private string _activePowerPlan = "Detectando...";

    [ObservableProperty]
    private int _disabledServicesCount;

    [ObservableProperty]
    private int _totalServicesCount;

    [ObservableProperty]
    private int _appliedTweaksCount;

    [ObservableProperty]
    private int _totalTweaksCount;

    [ObservableProperty]
    private bool _isBusy;

    public DashboardViewModel(
        HardwareInfoService hardwareService,
        ServicesViewModel servicesVm,
        GamingTweaksViewModel gamingVm,
        PowerPlanManager powerPlanManager,
        Action<string> notify)
    {
        _hardwareService = hardwareService;
        _servicesVm = servicesVm;
        _gamingVm = gamingVm;
        _powerPlanManager = powerPlanManager;
        _notify = notify;
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        IsBusy = true;
        try
        {
            Hardware = await Task.Run(() => _hardwareService.GetSummary());
            ActivePowerPlan = await Task.Run(() => _powerPlanManager.GetActivePowerPlan().Name);
            UpdateCounters();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void UpdateCounters()
    {
        TotalServicesCount = _servicesVm.AllServices.Count(s => s.ExistsOnSystem);
        DisabledServicesCount = _servicesVm.AllServices.Count(s => s.ExistsOnSystem && s.IsDisabled);
        TotalTweaksCount = _gamingVm.Tweaks.Count;
        AppliedTweaksCount = _gamingVm.Tweaks.Count(t => t.IsApplied);
    }

    [RelayCommand]
    private async Task ApplySafeGamingProfileAsync()
    {
        IsBusy = true;
        try
        {
            await _servicesVm.DisableSafeServicesAsync();
            await _gamingVm.ApplyAllSafeTweaksAsync();
            var powerResult = _powerPlanManager.SetHighPerformance();
            await RefreshAsync();
            _notify($"Perfil Jogos (Seguro) aplicado! {powerResult.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }
}
