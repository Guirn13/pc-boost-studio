using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using PcOptimizer.Models;

namespace PcOptimizer.Services;

public class GameBoosterService
{
    private static readonly HashSet<string> NeverKillProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "smss", "csrss", "wininit", "services", "lsass",
        "svchost", "winlogon", "dwm", "explorer", "sihost", "taskhostw", "audiodg",
        "MsMpEng", "SecurityHealthService", "PcOptimizer",
        // Drivers de GPU (AMD, NVIDIA e Intel)
        "RadeonSoftware", "AMDRSServ", "atiesrxx", "atieclxx", "cncmd",
        "NVDisplay.Container", "nvcontainer", "NVIDIA Web Helper", "NVIDIA Share", "nvsphelper64",
        "igfxEM", "igfxTray", "igfxHK", "igfxCUIService", "OneApp.IGCC.WinService", "ArcControl",
        "steam", "steamwebhelper", "EpicGamesLauncher", "RiotClientServices"
    };

    private const string AppCompatLayersPath = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";
    private const string DisableFsoToken = "DISABLEDXMAXIMIZEDWINDOWEDMODE";

    private readonly PowerPlanManager _powerPlanManager;
    private readonly MemoryOptimizerService _memoryOptimizer;

    private string? _savedPowerPlanGuid;
    private string? _savedPowerPlanName;

    public GameBoosterService(PowerPlanManager powerPlanManager, MemoryOptimizerService memoryOptimizer)
    {
        _powerPlanManager = powerPlanManager;
        _memoryOptimizer = memoryOptimizer;
    }

    public async Task<GameBoostResult> LaunchOptimizedAsync(
        GameItem game,
        GameBoostProfile profile,
        Action<string>? onProgress = null,
        Action<GameItem, string>? onGameExited = null)
    {
        var result = new GameBoostResult();

        // 1. Plano de Energia: Desempenho Máximo (fallback para Alto Desempenho)
        if (profile.EnableUltimatePowerPlan)
        {
            onProgress?.Invoke("Ativando plano de energia Desempenho Máximo...");
            var (prevGuid, prevName) = _powerPlanManager.GetActivePowerPlan();
            result.PreviousPowerPlanGuid = prevGuid;
            result.PreviousPowerPlanName = prevName;

            if (string.IsNullOrWhiteSpace(_savedPowerPlanGuid))
            {
                _savedPowerPlanGuid = prevGuid;
                _savedPowerPlanName = prevName;
            }

            var powerRes = await Task.Run(() =>
            {
                var ultimate = _powerPlanManager.SetUltimatePerformance();
                if (ultimate.Success)
                    return (true, "Energia: Desempenho Máximo");

                var high = _powerPlanManager.SetHighPerformance();
                return high.Success
                    ? (true, "Energia: Alto Desempenho")
                    : (false, string.Empty);
            });

            if (powerRes.Item1)
                result.AppliedOptimizations.Add(powerRes.Item2);
        }

        // 2. Garantir Modo Jogo do Windows ativo
        if (profile.EnableWindowsGameMode)
        {
            if (EnableWindowsGameMode())
                result.AppliedOptimizations.Add("Modo Jogo do Windows");
        }

        // 3. Forçar GPU Dedicada (Alto Desempenho) no Windows para o executável do jogo
        if (profile.ForceHighPerformanceGpu && !string.IsNullOrWhiteSpace(game.ExecutablePath) && File.Exists(game.ExecutablePath))
        {
            if (ForceHighPerformanceGpu(game.ExecutablePath))
                result.AppliedOptimizations.Add("GPU Dedicada (Alto Desempenho)");
        }

        // 3.5. Ajuste por jogo: Desativar Otimizações de Tela Cheia (DX11)
        if (!string.IsNullOrWhiteSpace(game.ExecutablePath) && File.Exists(game.ExecutablePath))
        {
            if (game.DisableFullscreenOptimizations && SetFullscreenOptimizationsDisabled(game.ExecutablePath, true))
                result.AppliedOptimizations.Add("Sem Otim. Tela Cheia");
        }

        // 3.8. Fechar aplicativos pesados em segundo plano (se habilitado)
        if (profile.CloseHeavyBackgroundApps && !string.IsNullOrWhiteSpace(profile.HeavyAppsToClose))
        {
            onProgress?.Invoke("Encerrando aplicativos pesados em segundo plano...");
            var closedCount = await Task.Run(() =>
                CloseHeavyBackgroundApps(profile.HeavyAppsToClose, game.ProcessName));
            if (closedCount > 0)
                result.AppliedOptimizations.Add($"{closedCount} app(s) pesado(s) fechado(s)");
        }

        // 4. Liberar memória RAM + Standby Cache antes de abrir o jogo
        if (profile.OptimizeRamBeforeLaunch)
        {
            onProgress?.Invoke("Liberando memória RAM e cache Standby...");
            var (freedBytes, trimmed, _) = await _memoryOptimizer.OptimizeRamAsync();
            var freedMb = freedBytes / (1024.0 * 1024.0);
            result.AppliedOptimizations.Add(freedMb >= 1
                ? $"RAM + Standby ({freedMb:F0} MB)"
                : $"RAM + Standby ({trimmed} proc.)");
        }

        // 5. Iniciar o jogo
        onProgress?.Invoke($"Iniciando {game.Name}...");
        var (launched, proc, error) = StartGameProcess(game);
        if (!launched)
        {
            result.Success = false;
            result.Summary = $"Não foi possível iniciar '{game.Name}': {error}";
            return result;
        }

        result.Success = true;
        game.LastPlayedUtc = DateTime.UtcNow;
        game.IsRunning = true;

        var expectedProcessName = !string.IsNullOrWhiteSpace(game.ProcessName)
            ? game.ProcessName
            : (!string.IsNullOrWhiteSpace(game.ExecutablePath)
                ? Path.GetFileNameWithoutExtension(game.ExecutablePath)
                : string.Empty);

        // 6. Elevar prioridade de CPU e monitorar encerramento do jogo
        if (proc is not null && !proc.HasExited)
        {
            result.LaunchedProcessId = proc.Id;
            result.TrackedProcessName = proc.ProcessName;

            if (profile.SetHighCpuPriority && TrySetHighPriority(proc))
                result.AppliedOptimizations.Add("Prioridade CPU: Alta");

            _ = MonitorProcessAndRestoreAsync(proc, game, profile, onGameExited);
        }
        else if (!string.IsNullOrWhiteSpace(expectedProcessName))
        {
            // Jogos lançados via Steam/Epic URI: aguarda o processo real do jogo aparecer em segundo plano
            if (profile.SetHighCpuPriority)
                result.AppliedOptimizations.Add("Prioridade CPU: Alta (aguardando jogo)");

            _ = WaitAttachAndMonitorAsync(expectedProcessName, game, profile, onGameExited);
        }

        result.Summary = result.AppliedOptimizations.Count > 0
            ? $"{game.Name} iniciado com Boost Máximo ({string.Join(" • ", result.AppliedOptimizations)})."
            : $"{game.Name} iniciado.";

        return result;
    }

    public (bool Success, string Message) RestoreSavedPowerPlan()
    {
        if (string.IsNullOrWhiteSpace(_savedPowerPlanGuid))
            return (false, "Nenhum plano de energia anterior salvo para restaurar.");

        var guid = _savedPowerPlanGuid;
        var name = _savedPowerPlanName;
        _savedPowerPlanGuid = null;
        _savedPowerPlanName = null;

        return _powerPlanManager.SetPowerPlanByGuid(guid, name);
    }

    private static (bool Launched, Process? Process, string Error) StartGameProcess(GameItem game)
    {
        try
        {
            // Para jogos de launchers (Steam / Epic), prioriza o LaunchUri para manter DRM, saves em nuvem e overlay
            if (!string.IsNullOrWhiteSpace(game.LaunchUri))
            {
                var uriPsi = new ProcessStartInfo(game.LaunchUri)
                {
                    UseShellExecute = true
                };
                Process.Start(uriPsi);
                return (true, null, string.Empty);
            }

            if (string.IsNullOrWhiteSpace(game.ExecutablePath) || !File.Exists(game.ExecutablePath))
                return (false, null, "Executável não encontrado no disco.");

            var workingDir = !string.IsNullOrWhiteSpace(game.InstallDirectory) && Directory.Exists(game.InstallDirectory)
                ? game.InstallDirectory
                : Path.GetDirectoryName(game.ExecutablePath) ?? string.Empty;

            var psi = new ProcessStartInfo(game.ExecutablePath)
            {
                Arguments = game.LaunchArguments ?? string.Empty,
                WorkingDirectory = workingDir,
                UseShellExecute = true
            };

            var proc = Process.Start(psi);
            return (true, proc, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message);
        }
    }

    private async Task WaitAttachAndMonitorAsync(
        string processName,
        GameItem game,
        GameBoostProfile profile,
        Action<GameItem, string>? onGameExited)
    {
        Process? tracked = null;
        try
        {
            // Aguarda até 45 segundos pelo executável do jogo iniciar via Steam/Epic
            for (int i = 0; i < 30; i++)
            {
                await Task.Delay(1500);
                var matches = Process.GetProcessesByName(processName);
                if (matches.Length > 0)
                {
                    tracked = matches[0];
                    for (int j = 1; j < matches.Length; j++)
                        matches[j].Dispose();
                    break;
                }
            }

            if (tracked is null)
            {
                game.IsRunning = false;
                return;
            }

            if (profile.SetHighCpuPriority)
                TrySetHighPriority(tracked);

            await MonitorProcessAndRestoreAsync(tracked, game, profile, onGameExited);
        }
        catch
        {
            tracked?.Dispose();
            game.IsRunning = false;
        }
    }

    private async Task MonitorProcessAndRestoreAsync(
        Process proc,
        GameItem game,
        GameBoostProfile profile,
        Action<GameItem, string>? onGameExited)
    {
        try
        {
            await proc.WaitForExitAsync();
        }
        catch
        {
            // Processo encerrado ou sem acesso para aguardar
        }
        finally
        {
            proc.Dispose();
            game.IsRunning = false;

            string exitMessage = $"Sessão de '{game.Name}' encerrada.";
            if (profile.RestorePowerPlanOnExit && !string.IsNullOrWhiteSpace(_savedPowerPlanGuid))
            {
                var restore = RestoreSavedPowerPlan();
                if (restore.Success)
                    exitMessage = $"'{game.Name}' fechado. {restore.Message}";
            }

            onGameExited?.Invoke(game, exitMessage);
        }
    }

    private static bool TrySetHighPriority(Process proc)
    {
        try
        {
            if (!proc.HasExited)
            {
                proc.PriorityClass = ProcessPriorityClass.High;
                return true;
            }
        }
        catch
        {
            // Alguns jogos com anti-cheat bloqueiam alteração de prioridade; ignoramos com segurança
        }

        return false;
    }

    private static bool EnableWindowsGameMode()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\GameBar");
            key.SetValue("AutoGameModeEnabled", 1, RegistryValueKind.DWord);
            key.SetValue("AllowAutoGameMode", 1, RegistryValueKind.DWord);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool ForceHighPerformanceGpu(string exePath)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences");
            // GpuPreference=2 => Alto Desempenho (GPU Dedicada)
            key.SetValue(exePath, "GpuPreference=2;", RegistryValueKind.String);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsFullscreenOptimizationsDisabled(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return false;

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(AppCompatLayersPath, false);
            var raw = key?.GetValue(exePath)?.ToString() ?? string.Empty;
            return raw.Contains(DisableFsoToken, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool SetFullscreenOptimizationsDisabled(string? exePath, bool disable)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return false;

        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(AppCompatLayersPath, true);
            var existing = key.GetValue(exePath)?.ToString() ?? string.Empty;
            var tokens = existing
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(t => !t.Equals("~", StringComparison.Ordinal) &&
                            !t.Equals(DisableFsoToken, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (disable)
                tokens.Add(DisableFsoToken);

            if (tokens.Count == 0)
            {
                key.DeleteValue(exePath, throwOnMissingValue: false);
            }
            else
            {
                key.SetValue(exePath, "~ " + string.Join(' ', tokens), RegistryValueKind.String);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static int CloseHeavyBackgroundApps(string csvProcessNames, string? excludeProcessName)
    {
        var targets = csvProcessNames
            .Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase))
            .Where(s => !string.IsNullOrWhiteSpace(s) &&
                        !NeverKillProcesses.Contains(s) &&
                        !s.Equals(excludeProcessName, StringComparison.OrdinalIgnoreCase))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (targets.Count == 0)
            return 0;

        int closed = 0;
        var killedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (!targets.Contains(proc.ProcessName))
                    continue;

                proc.Kill(entireProcessTree: true);
                if (killedNames.Add(proc.ProcessName))
                    closed++;
            }
            catch
            {
                // Ignora processos já encerrados ou sem permissão
            }
            finally
            {
                proc.Dispose();
            }
        }

        return closed;
    }
}
