using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcOptimizer.Models;
using PcOptimizer.Services;

namespace PcOptimizer.ViewModels;

public partial class GamingTweaksViewModel : ObservableObject
{
    private readonly RegistryTweakManager _tweakManager;
    private readonly PowerPlanManager _powerPlanManager;
    private readonly BackupService _backupService;
    private readonly NetworkAndDiskService _networkDiskService;
    private readonly Func<IEnumerable<ServiceTweakItem>> _getServices;
    private readonly Action<string> _notify;
    private readonly Action _onChanged;

    public ObservableCollection<SystemTweakItem> Tweaks { get; } = new();

    [ObservableProperty]
    private string _activePowerPlanName = "Detectando...";

    [ObservableProperty]
    private string _activePowerPlanKey = string.Empty;

    [ObservableProperty]
    private string _activeDnsName = "Detectando...";

    [ObservableProperty]
    private string _activeDnsKey = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    public GamingTweaksViewModel(
        RegistryTweakManager tweakManager,
        PowerPlanManager powerPlanManager,
        BackupService backupService,
        NetworkAndDiskService networkDiskService,
        Func<IEnumerable<ServiceTweakItem>> getServices,
        Action<string> notify,
        Action onChanged)
    {
        _tweakManager = tweakManager;
        _powerPlanManager = powerPlanManager;
        _backupService = backupService;
        _networkDiskService = networkDiskService;
        _getServices = getServices;
        _notify = notify;
        _onChanged = onChanged;
    }

    public void Load()
    {
        Tweaks.Clear();
        foreach (var tweak in _tweakManager.GetCuratedTweaks())
            Tweaks.Add(tweak);

        RefreshActiveSelections();
    }

    public void RefreshActiveSelections()
    {
        var activePlan = _powerPlanManager.GetActivePowerPlan();
        ActivePowerPlanName = activePlan.Name;
        ActivePowerPlanKey = _powerPlanManager.GetPowerPlanKey(activePlan.Guid, activePlan.Name);

        var activeDns = _networkDiskService.GetActiveDnsProvider();
        ActiveDnsKey = activeDns.Key;
        ActiveDnsName = activeDns.DisplayName;
    }

    [RelayCommand]
    private void ToggleTweak(SystemTweakItem? item)
    {
        if (item is null)
            return;

        _backupService.EnsureInitialBackup(_getServices(), Tweaks, _powerPlanManager);
        var result = _tweakManager.ApplyTweak(item, item.IsApplied);
        _notify(result.Message);
        _onChanged();
    }

    [RelayCommand]
    public async Task ApplyAllSafeTweaksAsync()
    {
        IsBusy = true;
        try
        {
            _backupService.EnsureInitialBackup(_getServices(), Tweaks, _powerPlanManager);
            int applied = 0;

            await Task.Run(() =>
            {
                foreach (var tweak in Tweaks.Where(t => t.Risk == TweakRiskLevel.Safe && !t.IsApplied))
                {
                    var res = _tweakManager.ApplyTweak(tweak, true);
                    if (res.Success) applied++;
                }
            });

            _notify(applied > 0
                ? $"{applied} otimizações de desempenho aplicadas."
                : "Todas as otimizações seguras já estavam ativas.");
            _onChanged();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void SetBalancedPower()
    {
        var res = _powerPlanManager.SetBalanced();
        RefreshActiveSelections();
        _notify(res.Message);
        _onChanged();
    }

    [RelayCommand]
    private void SetHighPerformancePower()
    {
        var res = _powerPlanManager.SetHighPerformance();
        RefreshActiveSelections();
        _notify(res.Message);
        _onChanged();
    }

    [RelayCommand]
    private void SetUltimatePerformancePower()
    {
        var res = _powerPlanManager.SetUltimatePerformance();
        RefreshActiveSelections();
        _notify(res.Message);
        _onChanged();
    }

    [RelayCommand]
    private async Task FlushDnsAsync()
    {
        var res = await _networkDiskService.FlushDnsAsync();
        _notify(res.Message);
    }

    [RelayCommand]
    private async Task SetCloudflareDnsAsync()
    {
        _notify("Aplicando DNS Cloudflare (1.1.1.1 / 1.0.0.1)...");
        var res = await _networkDiskService.SetDnsAsync("Cloudflare", "1.1.1.1", "1.0.0.1");
        RefreshActiveSelections();
        _notify(res.Message);
    }

    [RelayCommand]
    private async Task SetGoogleDnsAsync()
    {
        _notify("Aplicando DNS Google (8.8.8.8 / 8.8.4.4)...");
        var res = await _networkDiskService.SetDnsAsync("Google", "8.8.8.8", "8.8.4.4");
        RefreshActiveSelections();
        _notify(res.Message);
    }

    [RelayCommand]
    private async Task ResetDnsAutoAsync()
    {
        _notify("Restaurando DNS automático (DHCP)...");
        var res = await _networkDiskService.SetDnsAsync("Automático", null, null);
        RefreshActiveSelections();
        _notify(res.Message);
    }
}
