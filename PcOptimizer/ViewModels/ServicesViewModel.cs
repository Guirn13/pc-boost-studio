using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcOptimizer.Models;
using PcOptimizer.Services;

namespace PcOptimizer.ViewModels;

public partial class ServicesViewModel : ObservableObject
{
    private readonly WindowsServiceManager _serviceManager;
    private readonly BackupService _backupService;
    private readonly Func<IEnumerable<SystemTweakItem>> _getTweaks;
    private readonly PowerPlanManager _powerPlanManager;
    private readonly Action<string> _notify;
    private readonly Action _onChanged;

    public List<ServiceTweakItem> AllServices { get; private set; } = new();
    public ObservableCollection<ServiceTweakItem> FilteredServices { get; } = new();

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    public ServicesViewModel(
        WindowsServiceManager serviceManager,
        BackupService backupService,
        Func<IEnumerable<SystemTweakItem>> getTweaks,
        PowerPlanManager powerPlanManager,
        Action<string> notify,
        Action onChanged)
    {
        _serviceManager = serviceManager;
        _backupService = backupService;
        _getTweaks = getTweaks;
        _powerPlanManager = powerPlanManager;
        _notify = notify;
        _onChanged = onChanged;
    }

    public void Load()
    {
        AllServices = _serviceManager.GetCuratedServices();
        ApplyFilter();
    }

    partial void OnSearchQueryChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        FilteredServices.Clear();
        var query = SearchQuery.Trim();

        foreach (var item in AllServices)
        {
            if (string.IsNullOrEmpty(query)
                || item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
                || item.ServiceName.Contains(query, StringComparison.OrdinalIgnoreCase)
                || item.Category.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                FilteredServices.Add(item);
            }
        }
    }

    [RelayCommand]
    private void ToggleService(ServiceTweakItem? item)
    {
        if (item is null || !item.ExistsOnSystem)
            return;

        _backupService.EnsureInitialBackup(AllServices, _getTweaks(), _powerPlanManager);

        var backup = _backupService.LoadBackup();
        int? originalMode = backup is not null && backup.ServiceStartModes.TryGetValue(item.ServiceName, out var mode)
            ? mode
            : 3;

        var result = _serviceManager.SetServiceDisabled(item, item.IsDisabled, originalMode);
        _notify(result.Message);
        _onChanged();
    }

    [RelayCommand]
    public async Task DisableSafeServicesAsync()
    {
        IsBusy = true;
        try
        {
            _backupService.EnsureInitialBackup(AllServices, _getTweaks(), _powerPlanManager);
            int changed = 0;

            await Task.Run(() =>
            {
                foreach (var svc in AllServices.Where(s => s.ExistsOnSystem && s.Risk == TweakRiskLevel.Safe && !s.IsDisabled))
                {
                    var res = _serviceManager.SetServiceDisabled(svc, true);
                    if (res.Success) changed++;
                }
            });

            _notify(changed > 0
                ? $"{changed} serviços seguros foram desativados."
                : "Todos os serviços seguros já estavam desativados.");
            _onChanged();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task RefreshAllAsync()
    {
        IsBusy = true;
        try
        {
            await Task.Run(() =>
            {
                foreach (var svc in AllServices)
                    _serviceManager.RefreshServiceState(svc);
            });
            _onChanged();
            _notify("Lista de serviços atualizada.");
        }
        finally
        {
            IsBusy = false;
        }
    }
}
