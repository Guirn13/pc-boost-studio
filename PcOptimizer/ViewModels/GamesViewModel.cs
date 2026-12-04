using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PcOptimizer.Models;
using PcOptimizer.Services;

namespace PcOptimizer.ViewModels;

public partial class GamesViewModel : ObservableObject
{
    private readonly GameLibraryService _libraryService;
    private readonly GameBoosterService _boosterService;
    private readonly Action<string> _notify;
    private readonly Action _onStateChanged;

    private readonly List<GameItem> _allGames = new();
    private bool _isLoadingSettings;

    public ObservableCollection<GameItem> FilteredGames { get; } = new();

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    private bool _isBusy;

    public bool IsNotBusy => !IsBusy;

    [ObservableProperty]
    private bool _hasGames;

    [ObservableProperty]
    private int _totalGamesCount;

    [ObservableProperty]
    private bool _hasActiveBoostSession;

    [ObservableProperty]
    private string _activeBoostGameName = string.Empty;

    [ObservableProperty]
    private string _activeBoostSummary = string.Empty;

    // Configurações do perfil de Boost Máximo
    [ObservableProperty]
    private bool _enableUltimatePowerPlan = true;

    [ObservableProperty]
    private bool _optimizeRamBeforeLaunch = true;

    [ObservableProperty]
    private bool _forceHighPerformanceGpu = true;

    [ObservableProperty]
    private bool _setHighCpuPriority = true;

    [ObservableProperty]
    private bool _enableWindowsGameMode = true;

    [ObservableProperty]
    private bool _restorePowerPlanOnExit = true;

    [ObservableProperty]
    private bool _closeHeavyBackgroundApps = false;

    [ObservableProperty]
    private string _heavyAppsToClose = GameBoostProfile.DefaultHeavyApps;

    public GamesViewModel(
        GameLibraryService libraryService,
        GameBoosterService boosterService,
        Action<string> notify,
        Action onStateChanged)
    {
        _libraryService = libraryService;
        _boosterService = boosterService;
        _notify = notify;
        _onStateChanged = onStateChanged;
    }

    public void Load()
    {
        _isLoadingSettings = true;
        try
        {
            var store = _libraryService.LoadStore();
            EnableUltimatePowerPlan = store.BoostProfile.EnableUltimatePowerPlan;
            OptimizeRamBeforeLaunch = store.BoostProfile.OptimizeRamBeforeLaunch;
            ForceHighPerformanceGpu = store.BoostProfile.ForceHighPerformanceGpu;
            SetHighCpuPriority = store.BoostProfile.SetHighCpuPriority;
            EnableWindowsGameMode = store.BoostProfile.EnableWindowsGameMode;
            RestorePowerPlanOnExit = store.BoostProfile.RestorePowerPlanOnExit;
            CloseHeavyBackgroundApps = store.BoostProfile.CloseHeavyBackgroundApps;
            HeavyAppsToClose = string.IsNullOrWhiteSpace(store.BoostProfile.HeavyAppsToClose)
                ? GameBoostProfile.DefaultHeavyApps
                : store.BoostProfile.HeavyAppsToClose;

            _allGames.Clear();
            foreach (var game in store.Games)
            {
                if (!string.IsNullOrWhiteSpace(game.ExecutablePath))
                    game.DisableFullscreenOptimizations = GameBoosterService.IsFullscreenOptimizationsDisabled(game.ExecutablePath);
                _allGames.Add(game);
            }
            ApplyFilter();
        }
        finally
        {
            _isLoadingSettings = false;
        }
    }

    public async Task InitializeAsync()
    {
        Load();
        if (_allGames.Count == 0)
        {
            await DetectGamesAsync();
        }
    }

    partial void OnSearchQueryChanged(string value) => ApplyFilter();

    partial void OnEnableUltimatePowerPlanChanged(bool value) => PersistSettings();
    partial void OnOptimizeRamBeforeLaunchChanged(bool value) => PersistSettings();
    partial void OnForceHighPerformanceGpuChanged(bool value) => PersistSettings();
    partial void OnSetHighCpuPriorityChanged(bool value) => PersistSettings();
    partial void OnEnableWindowsGameModeChanged(bool value) => PersistSettings();
    partial void OnRestorePowerPlanOnExitChanged(bool value) => PersistSettings();
    partial void OnCloseHeavyBackgroundAppsChanged(bool value) => PersistSettings();
    partial void OnHeavyAppsToCloseChanged(string value) => PersistSettings();

    private GameBoostProfile BuildProfile() => new()
    {
        EnableUltimatePowerPlan = EnableUltimatePowerPlan,
        OptimizeRamBeforeLaunch = OptimizeRamBeforeLaunch,
        ForceHighPerformanceGpu = ForceHighPerformanceGpu,
        SetHighCpuPriority = SetHighCpuPriority,
        EnableWindowsGameMode = EnableWindowsGameMode,
        RestorePowerPlanOnExit = RestorePowerPlanOnExit,
        CloseHeavyBackgroundApps = CloseHeavyBackgroundApps,
        HeavyAppsToClose = HeavyAppsToClose
    };

    private void PersistSettings()
    {
        if (_isLoadingSettings)
            return;

        _libraryService.SaveStore(BuildProfile(), _allGames);
    }

    private void ApplyFilter()
    {
        var query = SearchQuery?.Trim() ?? string.Empty;

        var items = string.IsNullOrWhiteSpace(query)
            ? _allGames.OrderByDescending(g => g.LastPlayedUtc.HasValue)
                       .ThenByDescending(g => g.LastPlayedUtc)
                       .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            : _allGames.Where(g =>
                    g.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    g.Platform.Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase);

        FilteredGames.Clear();
        foreach (var item in items)
        {
            FilteredGames.Add(item);
        }

        TotalGamesCount = _allGames.Count;
        HasGames = _allGames.Count > 0;
    }

    [RelayCommand]
    private async Task DetectGamesAsync()
    {
        if (IsBusy)
            return;

        IsBusy = true;
        _notify("Procurando jogos instalados (Steam, Epic Games e Riot)...");

        try
        {
            var detected = await _libraryService.DetectInstalledGamesAsync();
            int added = 0;

            foreach (var game in detected)
            {
                bool alreadyExists = _allGames.Any(existing =>
                    (!string.IsNullOrWhiteSpace(game.LaunchUri) &&
                     existing.LaunchUri.Equals(game.LaunchUri, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(game.ExecutablePath) &&
                     existing.ExecutablePath.Equals(game.ExecutablePath, StringComparison.OrdinalIgnoreCase)) ||
                    existing.Name.Equals(game.Name, StringComparison.OrdinalIgnoreCase));

                if (!alreadyExists)
                {
                    _allGames.Add(game);
                    added++;
                }
            }

            if (added > 0)
            {
                _libraryService.SaveStore(BuildProfile(), _allGames);
                ApplyFilter();
                _notify($"{added} jogo(s) detectado(s) e adicionado(s) à biblioteca.");
            }
            else if (_allGames.Count > 0)
            {
                _notify($"Busca concluída. Todos os {_allGames.Count} jogos já estão na biblioteca.");
            }
            else
            {
                _notify("Nenhum jogo detectado automaticamente. Use 'Adicionar Jogo' para escolher o executável (.exe).");
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void AddGame()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Selecionar executável do jogo",
            Filter = "Executáveis e Atalhos (*.exe;*.lnk;*.url)|*.exe;*.lnk;*.url|Todos os arquivos (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
            return;

        var selectedPath = dialog.FileName;
        if (_allGames.Any(g =>
                g.ExecutablePath.Equals(selectedPath, StringComparison.OrdinalIgnoreCase) ||
                g.LaunchUri.Equals(selectedPath, StringComparison.OrdinalIgnoreCase)))
        {
            _notify("Este jogo já está na sua biblioteca.");
            return;
        }

        var game = _libraryService.CreateManualGame(selectedPath);
        _allGames.Add(game);
        _libraryService.SaveStore(BuildProfile(), _allGames);
        ApplyFilter();
        _notify($"Jogo '{game.Name}' adicionado à biblioteca!");
    }

    [RelayCommand]
    private async Task LaunchGameAsync(GameItem? game)
    {
        if (game is null || IsBusy)
            return;

        IsBusy = true;
        try
        {
            var profile = BuildProfile();
            var result = await _boosterService.LaunchOptimizedAsync(
                game,
                profile,
                onProgress: msg => Application.Current?.Dispatcher.Invoke(() => _notify(msg)),
                onGameExited: (exitedGame, exitMsg) =>
                {
                    Application.Current?.Dispatcher.Invoke(() =>
                    {
                        exitedGame.IsRunning = false;
                        if (ActiveBoostGameName == exitedGame.Name)
                        {
                            HasActiveBoostSession = false;
                            ActiveBoostGameName = string.Empty;
                            ActiveBoostSummary = string.Empty;
                        }

                        _notify(exitMsg);
                        _onStateChanged();
                    });
                });

            if (result.Success)
            {
                HasActiveBoostSession = true;
                ActiveBoostGameName = game.Name;
                ActiveBoostSummary = result.AppliedOptimizations.Count > 0
                    ? string.Join("  •  ", result.AppliedOptimizations)
                    : "Boost ativo";

                _libraryService.SaveStore(profile, _allGames);
                ApplyFilter();
                _onStateChanged();
            }

            _notify(result.Summary);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ToggleFullscreenOptimizations(GameItem? game)
    {
        if (game is null || string.IsNullOrWhiteSpace(game.ExecutablePath))
            return;

        var ok = GameBoosterService.SetFullscreenOptimizationsDisabled(
            game.ExecutablePath,
            game.DisableFullscreenOptimizations);

        if (ok)
        {
            _libraryService.SaveStore(BuildProfile(), _allGames);
            _notify(game.DisableFullscreenOptimizations
                ? $"Otimizações de Tela Cheia desativadas para '{game.Name}' (ideal para DX11)."
                : $"Otimizações de Tela Cheia restauradas para '{game.Name}'.");
        }
        else
        {
            _notify($"Não foi possível alterar Otimizações de Tela Cheia para '{game.Name}'.");
        }
    }

    [RelayCommand]
    private void RemoveGame(GameItem? game)
    {
        if (game is null)
            return;

        _allGames.Remove(game);
        _libraryService.SaveStore(BuildProfile(), _allGames);
        ApplyFilter();
        _notify($"'{game.Name}' removido da biblioteca.");
    }

    [RelayCommand]
    private void OpenInstallFolder(GameItem? game)
    {
        if (game is null)
            return;

        var folder = !string.IsNullOrWhiteSpace(game.InstallDirectory) && Directory.Exists(game.InstallDirectory)
            ? game.InstallDirectory
            : Path.GetDirectoryName(game.ExecutablePath);

        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            _notify("Pasta de instalação não encontrada.");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _notify($"Não foi possível abrir a pasta: {ex.Message}");
        }
    }

    [RelayCommand]
    private void RestorePowerPlanNow()
    {
        var (success, message) = _boosterService.RestoreSavedPowerPlan();
        HasActiveBoostSession = false;
        ActiveBoostGameName = string.Empty;
        ActiveBoostSummary = string.Empty;
        _notify(message);
        if (success)
            _onStateChanged();
    }
}
