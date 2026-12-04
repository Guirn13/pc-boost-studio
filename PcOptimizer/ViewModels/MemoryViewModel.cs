using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcOptimizer.Models;
using PcOptimizer.Services;

namespace PcOptimizer.ViewModels;

public partial class MemoryViewModel : ObservableObject
{
    private readonly MemoryOptimizerService _memoryService;
    private readonly Action<string> _notify;

    public ObservableCollection<ProcessMemoryItem> TopProcesses { get; } = new();

    [ObservableProperty]
    private MemoryStatusSnapshot _memory = new();

    [ObservableProperty]
    private string _lastCleanupSummary = "Clique em 'Limpar Memória RAM' para liberar o cache de processos em segundo plano.";

    [ObservableProperty]
    private bool _isBusy;

    public MemoryViewModel(MemoryOptimizerService memoryService, Action<string> notify)
    {
        _memoryService = memoryService;
        _notify = notify;
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        IsBusy = true;
        try
        {
            Memory = _memoryService.GetMemoryStatus();
            var processes = await _memoryService.GetTopMemoryProcessesAsync(25);

            TopProcesses.Clear();
            foreach (var p in processes)
                TopProcesses.Add(p);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CleanRamAsync()
    {
        IsBusy = true;
        try
        {
            var result = await _memoryService.OptimizeRamAsync();
            Memory = result.After;

            var freedText = CleanTargetItem.FormatBytes(result.FreedBytes);
            LastCleanupSummary = $"Última limpeza: ~{freedText} liberados ({result.TrimmedProcesses} processos otimizados). Uso atual: {Memory.UsedGb:F2} / {Memory.TotalGb:F2} GB ({Memory.UsagePercent}%).";
            _notify($"Memória RAM otimizada! ~{freedText} liberados.");

            var processes = await _memoryService.GetTopMemoryProcessesAsync(25);
            TopProcesses.Clear();
            foreach (var p in processes)
                TopProcesses.Add(p);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task PurgeStandbyListAsync()
    {
        IsBusy = true;
        try
        {
            var result = await _memoryService.PurgeStandbyListAsync();
            Memory = result.After;
            LastCleanupSummary = result.Message;
            _notify(result.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task KillProcessAsync(ProcessMemoryItem? item)
    {
        if (item is null)
            return;

        var result = _memoryService.KillProcess(item);
        _notify(result.Message);

        if (result.Success)
        {
            await RefreshAsync();
        }
    }
}
