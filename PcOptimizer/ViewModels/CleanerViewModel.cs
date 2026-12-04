using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcOptimizer.Models;
using PcOptimizer.Services;

namespace PcOptimizer.ViewModels;

public partial class CleanerViewModel : ObservableObject
{
    private readonly TempCleanerService _cleanerService;
    private readonly NetworkAndDiskService _networkDiskService;
    private readonly Action<string> _notify;

    public ObservableCollection<CleanTargetItem> Targets { get; } = new();

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _totalFoundText = "Clique em Analisar para verificar";

    [ObservableProperty]
    private bool _isHibernationEnabled;

    [ObservableProperty]
    private string _hibernationStatusText = "Verificando...";

    public CleanerViewModel(
        TempCleanerService cleanerService,
        NetworkAndDiskService networkDiskService,
        Action<string> notify)
    {
        _cleanerService = cleanerService;
        _networkDiskService = networkDiskService;
        _notify = notify;

        foreach (var target in _cleanerService.GetTargets())
            Targets.Add(target);

        RefreshStorageStatus();
    }

    public void RefreshStorageStatus()
    {
        var status = _networkDiskService.GetHibernationStatus();
        IsHibernationEnabled = status.IsEnabled;
        HibernationStatusText = status.StatusText;
    }

    [RelayCommand]
    public async Task ScanAsync()
    {
        IsBusy = true;
        try
        {
            await _cleanerService.ScanAsync(Targets);
            var totalBytes = Targets.Sum(t => t.SizeBytes);
            var totalFiles = Targets.Sum(t => t.FileCount);
            TotalFoundText = $"Total encontrado: {CleanTargetItem.FormatBytes(totalBytes)} ({totalFiles} arquivos)";
            _notify("Análise de arquivos temporários concluída.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CleanSelectedAsync()
    {
        IsBusy = true;
        try
        {
            var result = await _cleanerService.CleanAsync(Targets);
            await _cleanerService.ScanAsync(Targets);
            var totalBytes = Targets.Sum(t => t.SizeBytes);
            var totalFiles = Targets.Sum(t => t.FileCount);
            TotalFoundText = $"Restante (em uso): {CleanTargetItem.FormatBytes(totalBytes)} ({totalFiles} arquivos)";
            _notify($"Limpeza concluída! Liberados {CleanTargetItem.FormatBytes(result.FreedBytes)} ({result.DeletedFiles} arquivos removidos, {result.SkippedFiles} em uso).");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task DisableHibernationAsync()
    {
        IsBusy = true;
        try
        {
            var res = await _networkDiskService.SetHibernationAsync(false);
            RefreshStorageStatus();
            _notify(res.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task EnableHibernationAsync()
    {
        IsBusy = true;
        try
        {
            var res = await _networkDiskService.SetHibernationAsync(true);
            RefreshStorageStatus();
            _notify(res.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task OptimizeSsdTrimAsync()
    {
        IsBusy = true;
        _notify("Executando otimização TRIM no SSD do sistema...");
        try
        {
            var res = await _networkDiskService.OptimizeSsdTrimAsync();
            _notify(res.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
