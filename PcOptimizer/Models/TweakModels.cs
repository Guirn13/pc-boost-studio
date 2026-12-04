using CommunityToolkit.Mvvm.ComponentModel;

namespace PcOptimizer.Models;

public enum TweakRiskLevel
{
    Safe,
    Moderate,
    Advanced
}

public partial class ServiceTweakItem : ObservableObject
{
    public required string ServiceName { get; init; }
    public required string DisplayName { get; init; }
    public required string Description { get; init; }
    public required string Category { get; init; }
    public TweakRiskLevel Risk { get; init; } = TweakRiskLevel.Safe;

    [ObservableProperty]
    private bool _isDisabled;

    [ObservableProperty]
    private bool _existsOnSystem = true;

    [ObservableProperty]
    private string _statusText = "Verificando...";

    [ObservableProperty]
    private int _originalStartMode = 3; // 2=Auto, 3=Manual, 4=Disabled
}

public partial class SystemTweakItem : ObservableObject
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Category { get; init; }
    public TweakRiskLevel Risk { get; init; } = TweakRiskLevel.Safe;

    [ObservableProperty]
    private bool _isApplied;

    [ObservableProperty]
    private string _statusText = "Padrão";
}

public class BackupSnapshot
{
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public Dictionary<string, int> ServiceStartModes { get; set; } = new();
    public Dictionary<string, bool> AppliedTweaks { get; set; } = new();
    public string? OriginalPowerPlanGuid { get; set; }
}

public class HardwareSummary
{
    public string CpuName { get; set; } = "Detectando...";
    public string GpuName { get; set; } = "Detectando...";
    public double TotalRamGb { get; set; }
    public double UsedRamGb { get; set; }
    public double RamUsagePercent => TotalRamGb > 0 ? Math.Round((UsedRamGb / TotalRamGb) * 100, 1) : 0;
    public string OsVersion { get; set; } = Environment.OSVersion.VersionString;
}

public partial class CleanTargetItem : ObservableObject
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string FolderPath { get; init; }

    [ObservableProperty]
    private bool _isSelected = true;

    [ObservableProperty]
    private long _sizeBytes;

    [ObservableProperty]
    private int _fileCount;

    public string FormattedSize => FormatBytes(SizeBytes);

    partial void OnSizeBytesChanged(long value) => OnPropertyChanged(nameof(FormattedSize));

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024):F1} MB";
        return $"{bytes / (1024.0 * 1024 * 1024):F2} GB";
    }
}
