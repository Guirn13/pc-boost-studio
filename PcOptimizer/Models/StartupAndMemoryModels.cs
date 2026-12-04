using CommunityToolkit.Mvvm.ComponentModel;

namespace PcOptimizer.Models;

public partial class StartupAppItem : ObservableObject
{
    public required string Name { get; init; }
    public required string Command { get; init; }
    public required string ScopeLabel { get; init; }
    public required bool IsLocalMachine { get; init; }
    public required bool IsWow6432 { get; init; }

    [ObservableProperty]
    private bool _isEnabled = true;

    [ObservableProperty]
    private string _statusText = "Ativado na inicialização";
}

public class ProcessMemoryItem
{
    public int ProcessId { get; init; }
    public required string Name { get; init; }
    public long MemoryBytes { get; init; }
    public bool IsProtected { get; init; }
    public bool CanKill => !IsProtected;
    public string FormattedMemory => CleanTargetItem.FormatBytes(MemoryBytes);
}

public class MemoryStatusSnapshot
{
    public double TotalGb { get; init; }
    public double UsedGb { get; init; }
    public double AvailableGb { get; init; }
    public uint UsagePercent { get; init; }
}
