using System.Diagnostics;
using System.IO;
using System.Text.Json;
using PcOptimizer.Models;

namespace PcOptimizer.Services;

public class BackupService
{
    private readonly string _backupDirectory;
    private readonly string _backupFilePath;

    public BackupService()
    {
        _backupDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PcOptimizer");
        _backupFilePath = Path.Combine(_backupDirectory, "backup_original.json");
    }

    public bool HasBackup => File.Exists(_backupFilePath);
    public string BackupFilePath => _backupFilePath;

    public BackupSnapshot? LoadBackup()
    {
        if (!File.Exists(_backupFilePath))
            return null;

        try
        {
            var json = File.ReadAllText(_backupFilePath);
            return JsonSerializer.Deserialize<BackupSnapshot>(json);
        }
        catch
        {
            return null;
        }
    }

    public BackupSnapshot EnsureInitialBackup(
        IEnumerable<ServiceTweakItem> services,
        IEnumerable<SystemTweakItem> tweaks,
        PowerPlanManager powerPlanManager)
    {
        var existing = LoadBackup();
        if (existing is not null)
            return existing;

        return SaveBackup(services, tweaks, powerPlanManager);
    }

    public BackupSnapshot SaveBackup(
        IEnumerable<ServiceTweakItem> services,
        IEnumerable<SystemTweakItem> tweaks,
        PowerPlanManager powerPlanManager)
    {
        Directory.CreateDirectory(_backupDirectory);

        var snapshot = new BackupSnapshot
        {
            CreatedAt = DateTime.Now,
            OriginalPowerPlanGuid = powerPlanManager.GetActivePowerPlan().Guid
        };

        foreach (var svc in services.Where(s => s.ExistsOnSystem))
        {
            snapshot.ServiceStartModes[svc.ServiceName] = svc.OriginalStartMode;
        }

        foreach (var tweak in tweaks)
        {
            snapshot.AppliedTweaks[tweak.Id] = tweak.IsApplied;
        }

        var json = JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_backupFilePath, json);
        return snapshot;
    }

    public Task<(bool Success, string Message)> CreateWindowsRestorePointAsync(string description = "PcOptimizer Backup")
    {
        return Task.Run(() =>
        {
            try
            {
                var cmd = $"Checkpoint-Computer -Description '{description.Replace("'", "")}' -RestorePointType 'MODIFY_SETTINGS'";
                var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -Command \"{cmd}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                using var proc = Process.Start(psi);
                var err = proc?.StandardError.ReadToEnd() ?? string.Empty;
                proc?.WaitForExit(60_000);

                if (proc?.ExitCode == 0)
                    return (true, "Ponto de Restauração do Windows criado com sucesso!");

                return (false, string.IsNullOrWhiteSpace(err)
                    ? "Não foi possível criar o Ponto de Restauração. Verifique se a Proteção do Sistema está ativa no disco C:."
                    : $"Aviso do Windows: {err.Trim()}");
            }
            catch (Exception ex)
            {
                return (false, $"Erro ao criar Ponto de Restauração: {ex.Message}");
            }
        });
    }
}
