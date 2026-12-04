using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using Microsoft.Win32;
using PcOptimizer.Models;

namespace PcOptimizer.Services;

public class NetworkAndDiskService
{
    public Task<(bool Success, string Message)> FlushDnsAsync()
    {
        return Task.Run(() =>
        {
            var code = RunCommandExitCode("ipconfig.exe", "/flushdns");
            return code == 0
                ? (true, "Cache DNS limpo com sucesso (ipconfig /flushdns).")
                : (false, "Não foi possível limpar o cache DNS.");
        });
    }

    public Task<(bool Success, string Message)> SetDnsAsync(string providerName, string? primaryDns, string? secondaryDns)
    {
        return Task.Run(() =>
        {
            var activeInterfaces = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n =>
                    n.OperationalStatus == OperationalStatus.Up &&
                    (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                     n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) &&
                    !n.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase) &&
                    !n.Description.Contains("Loopback", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (activeInterfaces.Count == 0)
                return (false, "Nenhuma interface de rede ativa (Ethernet/Wi-Fi) encontrada.");

            int updated = 0;
            foreach (var nic in activeInterfaces)
            {
                if (string.IsNullOrWhiteSpace(primaryDns))
                {
                    if (RunCommandExitCode("netsh.exe", $"interface ipv4 set dnsservers name=\"{nic.Name}\" source=dhcp") == 0)
                        updated++;
                }
                else
                {
                    var p1 = RunCommandExitCode("netsh.exe", $"interface ipv4 set dnsservers name=\"{nic.Name}\" static {primaryDns} primary validate=no");
                    if (p1 == 0)
                    {
                        if (!string.IsNullOrWhiteSpace(secondaryDns))
                        {
                            RunCommandExitCode("netsh.exe", $"interface ipv4 add dnsservers name=\"{nic.Name}\" {secondaryDns} index=2 validate=no");
                        }
                        updated++;
                    }
                }
            }

            if (updated == 0)
                return (false, "Não foi possível alterar o DNS (verifique se o app está como Administrador).");

            RunCommandExitCode("ipconfig.exe", "/flushdns");

            return string.IsNullOrWhiteSpace(primaryDns)
                ? (true, $"DNS restaurado para Automático (DHCP) em {updated} adaptador(es).")
                : (true, $"DNS {providerName} ({primaryDns}) aplicado em {updated} adaptador(es) e cache limpo!");
        });
    }

    public (string Key, string DisplayName) GetActiveDnsProvider()
    {
        try
        {
            var activeInterfaces = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n =>
                    n.OperationalStatus == OperationalStatus.Up &&
                    (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                     n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) &&
                    !n.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase) &&
                    !n.Description.Contains("Loopback", StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var nic in activeInterfaces)
            {
                using var key = Registry.LocalMachine.OpenSubKey(
                    $@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{nic.Id}", false);
                var nameServer = key?.GetValue("NameServer")?.ToString()?.Trim();

                if (string.IsNullOrWhiteSpace(nameServer))
                    continue;

                var servers = nameServer
                    .Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);

                if (servers.Contains("1.1.1.1") || servers.Contains("1.0.0.1"))
                    return ("Cloudflare", "Cloudflare (1.1.1.1)");

                if (servers.Contains("8.8.8.8") || servers.Contains("8.8.4.4"))
                    return ("Google", "Google (8.8.8.8)");

                return ("Custom", $"Personalizado ({servers[0]})");
            }

            if (activeInterfaces.Count > 0)
                return ("Auto", "Automático (DHCP)");
        }
        catch
        {
            // Ignora erro de leitura de DNS
        }

        return ("Unknown", "Desconhecido");
    }

    public (bool IsEnabled, long HiberFileBytes, string StatusText) GetHibernationStatus()
    {
        bool regEnabled = false;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power", false);
            var val = key?.GetValue("HibernateEnabled");
            regEnabled = val is not null && Convert.ToInt32(val) == 1;
        }
        catch
        {
            // Ignora erro de leitura
        }

        long fileBytes = 0;
        try
        {
            var hiberPath = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\", "hiberfil.sys");
            if (File.Exists(hiberPath))
            {
                fileBytes = new FileInfo(hiberPath).Length;
                regEnabled = true;
            }
        }
        catch
        {
            // Ignora caso não consiga ler tamanho do hiberfil.sys
        }

        var statusText = regEnabled
            ? (fileBytes > 0
                ? $"Ativada (ocupando {CleanTargetItem.FormatBytes(fileBytes)} no SSD)"
                : "Ativada")
            : "Desativada (espaço liberado no SSD)";

        return (regEnabled, fileBytes, statusText);
    }

    public Task<(bool Success, string Message)> SetHibernationAsync(bool enable)
    {
        return Task.Run(() =>
        {
            var arg = enable ? "/h on" : "/h off";
            var code = RunCommandExitCode("powercfg.exe", arg);
            if (code != 0)
                return (false, "Não foi possível alterar a hibernação (execute como Administrador).");

            return enable
                ? (true, "Hibernação do Windows reativada.")
                : (true, "Hibernação desativada! Espaço do hiberfil.sys liberado no SSD.");
        });
    }

    public Task<(bool Success, string Message)> OptimizeSsdTrimAsync()
    {
        return Task.Run(() =>
        {
            var drive = (Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\").TrimEnd('\\');
            var code = RunCommandExitCode("defrag.exe", $"{drive} /L", timeoutMs: 60000);
            return code == 0
                ? (true, $"Otimização TRIM concluída no disco {drive}!")
                : (false, $"Não foi possível executar TRIM no disco {drive} (verifique permissão Admin).");
        });
    }

    private static int RunCommandExitCode(string fileName, string args, int timeoutMs = 15000)
    {
        try
        {
            var psi = new ProcessStartInfo(fileName, args)
            {
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(timeoutMs);
            return proc?.ExitCode ?? -1;
        }
        catch
        {
            return -1;
        }
    }
}
