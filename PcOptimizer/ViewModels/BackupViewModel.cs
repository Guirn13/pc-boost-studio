using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcOptimizer.Services;

namespace PcOptimizer.ViewModels;

public partial class BackupViewModel : ObservableObject
{
    private readonly BackupService _backupService;
    private readonly WindowsServiceManager _serviceManager;
    private readonly RegistryTweakManager _tweakManager;
    private readonly PowerPlanManager _powerPlanManager;
    private readonly ServicesViewModel _servicesVm;
    private readonly GamingTweaksViewModel _gamingVm;
    private readonly Action<string> _notify;
    private readonly Action _onChanged;

    [ObservableProperty]
    private string _backupStatusText = "Nenhum backup salvo ainda.";

    [ObservableProperty]
    private string _backupPath = string.Empty;

    [ObservableProperty]
    private bool _hasBackup;

    [ObservableProperty]
    private bool _isBusy;

    public BackupViewModel(
        BackupService backupService,
        WindowsServiceManager serviceManager,
        RegistryTweakManager tweakManager,
        PowerPlanManager powerPlanManager,
        ServicesViewModel servicesVm,
        GamingTweaksViewModel gamingVm,
        Action<string> notify,
        Action onChanged)
    {
        _backupService = backupService;
        _serviceManager = serviceManager;
        _tweakManager = tweakManager;
        _powerPlanManager = powerPlanManager;
        _servicesVm = servicesVm;
        _gamingVm = gamingVm;
        _notify = notify;
        _onChanged = onChanged;
        BackupPath = _backupService.BackupFilePath;
    }

    public void RefreshStatus()
    {
        var snap = _backupService.LoadBackup();
        HasBackup = snap is not null;
        BackupStatusText = snap is not null
            ? $"Backup salvo em {snap.CreatedAt:dd/MM/yyyy HH:mm} ({snap.ServiceStartModes.Count} serviços e {snap.AppliedTweaks.Count} otimizações registradas)."
            : "Nenhum backup salvo ainda. Um backup automático é criado antes da primeira alteração.";
    }

    [RelayCommand]
    private void SaveCurrentSnapshot()
    {
        _backupService.SaveBackup(_servicesVm.AllServices, _gamingVm.Tweaks, _powerPlanManager);
        RefreshStatus();
        _notify("Snapshot atual salvo como backup!");
    }

    [RelayCommand]
    private async Task CreateRestorePointAsync()
    {
        IsBusy = true;
        try
        {
            var result = await _backupService.CreateWindowsRestorePointAsync();
            _notify(result.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RestoreFromBackupAsync()
    {
        var snap = _backupService.LoadBackup();
        if (snap is null)
        {
            _notify("Nenhum arquivo de backup encontrado para restaurar.");
            return;
        }

        IsBusy = true;
        try
        {
            int restoredServices = 0;
            int restoredTweaks = 0;

            await Task.Run(() =>
            {
                foreach (var svc in _servicesVm.AllServices.Where(s => s.ExistsOnSystem))
                {
                    if (snap.ServiceStartModes.TryGetValue(svc.ServiceName, out var originalMode))
                    {
                        var shouldDisable = originalMode == 4;
                        var res = _serviceManager.SetServiceDisabled(svc, shouldDisable, originalMode);
                        if (res.Success) restoredServices++;
                    }
                }

                foreach (var tweak in _gamingVm.Tweaks)
                {
                    if (snap.AppliedTweaks.TryGetValue(tweak.Id, out var wasApplied))
                    {
                        var res = _tweakManager.ApplyTweak(tweak, wasApplied);
                        if (res.Success) restoredTweaks++;
                    }
                }
            });

            _onChanged();
            _notify($"Restauração concluída! {restoredServices} serviços e {restoredTweaks} ajustes restaurados.");
        }
        finally
        {
            IsBusy = false;
        }
    }
}
