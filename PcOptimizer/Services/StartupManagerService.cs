using Microsoft.Win32;
using PcOptimizer.Models;

namespace PcOptimizer.Services;

public class StartupManagerService
{
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunWow64Path = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedRunPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ApprovedRun32Path = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";

    public List<StartupAppItem> GetStartupApps()
    {
        var items = new List<StartupAppItem>();

        ReadRunKey(Registry.CurrentUser, RunPath, ApprovedRunPath, "Usuário Atual", false, false, items);
        ReadRunKey(Registry.LocalMachine, RunPath, ApprovedRunPath, "Sistema (64-bit)", true, false, items);
        ReadRunKey(Registry.LocalMachine, RunWow64Path, ApprovedRun32Path, "Sistema (32-bit)", true, true, items);

        return items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public (bool Success, string Message) SetStartupEnabled(StartupAppItem item, bool enable)
    {
        try
        {
            var root = item.IsLocalMachine ? Registry.LocalMachine : Registry.CurrentUser;
            var approvedPath = item.IsWow6432 ? ApprovedRun32Path : ApprovedRunPath;

            using var approvedKey = root.CreateSubKey(approvedPath, true);
            if (approvedKey is null)
                return (false, $"Não foi possível abrir a chave de aprovação para {item.Name}.");

            // Formato padrão do Gerenciador de Tarefas do Windows (12 bytes):
            // Byte 0 = 0x02 (Ativado) ou 0x03 (Desativado), bytes 4..11 = FILETIME quando desativado
            var data = new byte[12];
            data[0] = enable ? (byte)0x02 : (byte)0x03;

            if (!enable)
            {
                var fileTime = BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc());
                Array.Copy(fileTime, 0, data, 4, 8);
            }

            approvedKey.SetValue(item.Name, data, RegistryValueKind.Binary);

            item.IsEnabled = enable;
            item.StatusText = enable ? "Ativado na inicialização" : "Desativado na inicialização";

            return (true, enable
                ? $"'{item.Name}' ativado na inicialização do Windows."
                : $"'{item.Name}' desativado na inicialização do Windows.");
        }
        catch (Exception ex)
        {
            return (false, $"Erro ao alterar '{item.Name}': {ex.Message}");
        }
    }

    private static void ReadRunKey(
        RegistryKey root,
        string runPath,
        string approvedPath,
        string scopeLabel,
        bool isLocalMachine,
        bool isWow6432,
        List<StartupAppItem> target)
    {
        try
        {
            using var runKey = root.OpenSubKey(runPath, false);
            if (runKey is null)
                return;

            using var approvedKey = root.OpenSubKey(approvedPath, false);

            foreach (var valueName in runKey.GetValueNames())
            {
                if (string.IsNullOrWhiteSpace(valueName))
                    continue;

                var command = runKey.GetValue(valueName)?.ToString() ?? string.Empty;
                var enabled = IsApprovedEnabled(approvedKey, valueName);

                target.Add(new StartupAppItem
                {
                    Name = valueName,
                    Command = command,
                    ScopeLabel = scopeLabel,
                    IsLocalMachine = isLocalMachine,
                    IsWow6432 = isWow6432,
                    IsEnabled = enabled,
                    StatusText = enabled ? "Ativado na inicialização" : "Desativado na inicialização"
                });
            }
        }
        catch
        {
            // Ignora chaves sem acesso
        }
    }

    private static bool IsApprovedEnabled(RegistryKey? approvedKey, string valueName)
    {
        if (approvedKey is null)
            return true;

        if (approvedKey.GetValue(valueName) is byte[] bytes && bytes.Length > 0)
        {
            // No Windows, valores pares (0x02, 0x06) = Ativado; valores ímpares (0x03, 0x07) = Desativado
            return (bytes[0] % 2) == 0;
        }

        return true;
    }
}
