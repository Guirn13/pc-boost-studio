using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcOptimizer.Models;
using PcOptimizer.Services;

namespace PcOptimizer.ViewModels;

public partial class StartupViewModel : ObservableObject
{
    private readonly StartupManagerService _startupService;
    private readonly Action<string> _notify;

    private List<StartupAppItem> _allApps = new();
    public ObservableCollection<StartupAppItem> FilteredApps { get; } = new();

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private string _summaryText = "Carregando programas da inicialização...";

    [ObservableProperty]
    private bool _isBusy;

    public StartupViewModel(StartupManagerService startupService, Action<string> notify)
    {
        _startupService = startupService;
        _notify = notify;
    }

    [RelayCommand]
    public void Load()
    {
        _allApps = _startupService.GetStartupApps();
        ApplyFilter();
        UpdateSummary();
    }

    partial void OnSearchQueryChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        FilteredApps.Clear();
        var q = SearchQuery.Trim();

        foreach (var app in _allApps)
        {
            if (string.IsNullOrEmpty(q)
                || app.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                || app.Command.Contains(q, StringComparison.OrdinalIgnoreCase)
                || app.ScopeLabel.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                FilteredApps.Add(app);
            }
        }
    }

    private void UpdateSummary()
    {
        var enabledCount = _allApps.Count(a => a.IsEnabled);
        SummaryText = $"{_allApps.Count} programas encontrados ({enabledCount} ativos na inicialização).";
    }

    [RelayCommand]
    private void ToggleStartupApp(StartupAppItem? item)
    {
        if (item is null)
            return;

        var result = _startupService.SetStartupEnabled(item, item.IsEnabled);
        UpdateSummary();
        _notify(result.Message);
    }
}
