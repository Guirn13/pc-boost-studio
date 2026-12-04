using Microsoft.Win32;
using PcOptimizer.Models;

namespace PcOptimizer.Services;

public class RegistryTweakManager
{
    public List<SystemTweakItem> GetCuratedTweaks()
    {
        var list = new List<SystemTweakItem>
        {
            new()
            {
                Id = "disable_gamedvr",
                Name = "Desativar Game DVR (Gravação em 2º Plano)",
                Description = "Impede o Windows de gravar jogos em segundo plano. Ajuda a reduzir quedas de FPS e uso da RX 580.",
                Category = "Jogos & GPU (RX 580)",
                Risk = TweakRiskLevel.Safe
            },
            new()
            {
                Id = "disable_power_throttling",
                Name = "Desativar Power Throttling",
                Description = "Evita que o Windows reduza o clock da CPU em processos de fundo. Ideal para desktops Ryzen 5 5600G.",
                Category = "Desempenho & CPU (Ryzen)",
                Risk = TweakRiskLevel.Safe
            },
            new()
            {
                Id = "disable_background_apps",
                Name = "Desativar Apps UWP em Segundo Plano",
                Description = "Impede que aplicativos da Microsoft Store fiquem rodando e consumindo RAM quando fechados.",
                Category = "Memória & Sistema",
                Risk = TweakRiskLevel.Safe
            },
            new()
            {
                Id = "disable_telemetry_reg",
                Name = "Reduzir Telemetria no Registro",
                Description = "Define AllowTelemetry = 0 nas políticas de coleta de dados do Windows.",
                Category = "Privacidade",
                Risk = TweakRiskLevel.Safe
            },
            new()
            {
                Id = "disable_mouse_accel",
                Name = "Desativar Aceleração do Mouse",
                Description = "Desativa 'Aprimorar precisão do ponteiro' para mira mais consistente em jogos FPS.",
                Category = "Jogos & GPU (RX 580)",
                Risk = TweakRiskLevel.Safe
            },
            new()
            {
                Id = "disable_transparency",
                Name = "Desativar Efeitos de Transparência",
                Description = "Remove efeitos de vidro/blur da barra de tarefas e janelas, deixando a interface mais ágil.",
                Category = "Visual & Latência",
                Risk = TweakRiskLevel.Safe
            },
            new()
            {
                Id = "mmcss_gaming_priority",
                Name = "Prioridade de GPU e Frametime (MMCSS)",
                Description = "Ajusta SystemResponsiveness e prioridade de GPU/CPU no agendador multimídia do Windows para melhorar os 1% Low FPS e reduzir engasgos.",
                Category = "Jogos & GPU (RX 580)",
                Risk = TweakRiskLevel.Safe
            },
            new()
            {
                Id = "disable_network_throttling",
                Name = "Desativar Limitação de Rede (Network Throttling)",
                Description = "Remove o limite padrão do Windows de pacotes de rede durante tarefas multimídia/jogos, reduzindo oscilações de ping.",
                Category = "Rede & Ping",
                Risk = TweakRiskLevel.Safe
            },
            new()
            {
                Id = "disable_nagle",
                Name = "Desativar Algoritmo de Nagle (TCPNoDelay)",
                Description = "Envia pacotes TCP imediatamente sem agrupar em buffer nas interfaces de rede ativas, reduzindo latência em jogos online.",
                Category = "Rede & Ping",
                Risk = TweakRiskLevel.Safe
            }
        };

        foreach (var item in list)
        {
            RefreshTweakState(item);
        }

        return list;
    }

    public void RefreshTweakState(SystemTweakItem item)
    {
        item.IsApplied = IsTweakApplied(item.Id);
        item.StatusText = item.IsApplied ? "Otimizado" : "Padrão do Windows";
    }

    public bool IsTweakApplied(string id)
    {
        try
        {
            return id switch
            {
                "disable_gamedvr" => ReadDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled") == 0,
                "disable_power_throttling" => ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff") == 1,
                "disable_background_apps" => ReadDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled") == 1,
                "disable_telemetry_reg" => ReadDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry") == 0,
                "disable_mouse_accel" => ReadString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseSpeed") == "0",
                "disable_transparency" => ReadDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency") == 0,
                "mmcss_gaming_priority" => IsMmcssGamingApplied(),
                "disable_network_throttling" => ReadDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex") == -1,
                "disable_nagle" => IsNagleDisabled(),
                _ => false
            };
        }
        catch
        {
            return false;
        }
    }

    public (bool Success, string Message) ApplyTweak(SystemTweakItem item, bool enableOptimization)
    {
        try
        {
            switch (item.Id)
            {
                case "disable_gamedvr":
                    WriteDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", enableOptimization ? 0 : 1);
                    WriteDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", enableOptimization ? 0 : 1);
                    break;

                case "disable_power_throttling":
                    WriteDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", enableOptimization ? 1 : 0);
                    break;

                case "disable_background_apps":
                    WriteDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", enableOptimization ? 1 : 0);
                    break;

                case "disable_telemetry_reg":
                    WriteDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", enableOptimization ? 0 : 1);
                    break;

                case "disable_mouse_accel":
                    WriteString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseSpeed", enableOptimization ? "0" : "1");
                    WriteString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseThreshold1", enableOptimization ? "0" : "6");
                    WriteString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseThreshold2", enableOptimization ? "0" : "10");
                    break;

                case "disable_transparency":
                    WriteDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", enableOptimization ? 0 : 1);
                    break;

                case "mmcss_gaming_priority":
                    WriteDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemResponsiveness", enableOptimization ? 0 : 20);
                    WriteDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "GPU Priority", 8);
                    WriteDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "Priority", enableOptimization ? 6 : 2);
                    WriteString(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "Scheduling Category", enableOptimization ? "High" : "Medium");
                    WriteString(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "SFIO Priority", enableOptimization ? "High" : "Normal");
                    break;

                case "disable_network_throttling":
                    // 0xFFFFFFFF (-1 como int) desativa throttling; 10 é o padrão do Windows
                    WriteDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex", enableOptimization ? unchecked((int)0xFFFFFFFF) : 10);
                    break;

                case "disable_nagle":
                    ApplyNagleSetting(enableOptimization);
                    break;

                default:
                    return (false, "Otimização desconhecida.");
            }

            RefreshTweakState(item);
            return (true, enableOptimization
                ? $"{item.Name} ativado com sucesso."
                : $"{item.Name} restaurado para o padrão.");
        }
        catch (Exception ex)
        {
            return (false, $"Erro ao aplicar {item.Name}: {ex.Message}");
        }
    }

    private static int? ReadDword(RegistryKey root, string path, string name)
    {
        using var key = root.OpenSubKey(path, false);
        var val = key?.GetValue(name);
        return val is null ? null : Convert.ToInt32(val);
    }

    private static string? ReadString(RegistryKey root, string path, string name)
    {
        using var key = root.OpenSubKey(path, false);
        return key?.GetValue(name)?.ToString();
    }

    private static void WriteDword(RegistryKey root, string path, string name, int value)
    {
        using var key = root.CreateSubKey(path, true);
        key.SetValue(name, value, RegistryValueKind.DWord);
    }

    private static void WriteString(RegistryKey root, string path, string name, string value)
    {
        using var key = root.CreateSubKey(path, true);
        key.SetValue(name, value, RegistryValueKind.String);
    }

    private static bool IsMmcssGamingApplied()
    {
        var resp = ReadDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemResponsiveness");
        var prio = ReadDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "Priority");
        return resp == 0 && prio == 6;
    }

    private static bool IsNagleDisabled()
    {
        try
        {
            using var interfaces = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces", false);
            if (interfaces is null)
                return false;

            foreach (var subName in interfaces.GetSubKeyNames())
            {
                using var sub = interfaces.OpenSubKey(subName, false);
                if (sub is null || !IsConfiguredIpInterface(sub))
                    continue;

                var ack = sub.GetValue("TcpAckFrequency");
                var noDelay = sub.GetValue("TCPNoDelay");
                if (ack is not null && Convert.ToInt32(ack) == 1 &&
                    noDelay is not null && Convert.ToInt32(noDelay) == 1)
                {
                    return true;
                }
            }
        }
        catch
        {
            // Ignora erro de leitura
        }

        return false;
    }

    private static void ApplyNagleSetting(bool disableNagle)
    {
        using var interfaces = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces", true);
        if (interfaces is null)
            return;

        foreach (var subName in interfaces.GetSubKeyNames())
        {
            using var sub = interfaces.OpenSubKey(subName, true);
            if (sub is null || !IsConfiguredIpInterface(sub))
                continue;

            if (disableNagle)
            {
                sub.SetValue("TcpAckFrequency", 1, RegistryValueKind.DWord);
                sub.SetValue("TCPNoDelay", 1, RegistryValueKind.DWord);
            }
            else
            {
                sub.DeleteValue("TcpAckFrequency", throwOnMissingValue: false);
                sub.DeleteValue("TCPNoDelay", throwOnMissingValue: false);
            }
        }
    }

    private static bool IsConfiguredIpInterface(RegistryKey sub)
    {
        var dhcpIp = sub.GetValue("DhcpIPAddress")?.ToString();
        if (!string.IsNullOrWhiteSpace(dhcpIp) && dhcpIp != "0.0.0.0")
            return true;

        if (sub.GetValue("IPAddress") is string[] ips &&
            ips.Any(ip => !string.IsNullOrWhiteSpace(ip) && ip != "0.0.0.0"))
            return true;

        return false;
    }
}
