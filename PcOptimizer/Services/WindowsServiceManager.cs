using System.Diagnostics;
using System.ServiceProcess;
using Microsoft.Win32;
using PcOptimizer.Models;

namespace PcOptimizer.Services;

public class WindowsServiceManager
{
    public List<ServiceTweakItem> GetCuratedServices()
    {
        var items = new List<ServiceTweakItem>
        {
            new()
            {
                ServiceName = "DiagTrack",
                DisplayName = "Telemetria do Windows (DiagTrack)",
                Description = "Envia dados de diagnóstico e uso para a Microsoft em segundo plano.",
                Category = "Privacidade & Telemetria",
                Risk = TweakRiskLevel.Safe
            },
            new()
            {
                ServiceName = "dmwappushservice",
                DisplayName = "Roteamento Push WAP (Telemetria)",
                Description = "Serviço auxiliar de telemetria e mensagens push do Windows.",
                Category = "Privacidade & Telemetria",
                Risk = TweakRiskLevel.Safe
            },
            new()
            {
                ServiceName = "MapsBroker",
                DisplayName = "Gerenciador de Mapas Baixados",
                Description = "Atualiza mapas offline em segundo plano. Desnecessário em PCs desktop.",
                Category = "Segundo Plano",
                Risk = TweakRiskLevel.Safe
            },
            new()
            {
                ServiceName = "Fax",
                DisplayName = "Serviço de Fax",
                Description = "Permite enviar e receber fax pelo Windows.",
                Category = "Recursos Legados",
                Risk = TweakRiskLevel.Safe
            },
            new()
            {
                ServiceName = "RetailDemo",
                DisplayName = "Modo Demonstração de Loja",
                Description = "Usado apenas em computadores expostos em lojas de varejo.",
                Category = "Segundo Plano",
                Risk = TweakRiskLevel.Safe
            },
            new()
            {
                ServiceName = "RemoteRegistry",
                DisplayName = "Registro Remoto",
                Description = "Permite que usuários remotos modifiquem o Registro deste PC.",
                Category = "Segurança",
                Risk = TweakRiskLevel.Safe
            },
            new()
            {
                ServiceName = "SysMain",
                DisplayName = "SysMain (Superfetch)",
                Description = "Pré-carrega apps na RAM. Em SSDs modernos pode gerar escritas extras em disco.",
                Category = "Desempenho & Disco",
                Risk = TweakRiskLevel.Moderate
            },
            new()
            {
                ServiceName = "WSearch",
                DisplayName = "Windows Search (Indexação)",
                Description = "Indexa arquivos continuamente em segundo plano. Desativar reduz uso de disco/CPU, mas deixa buscas no Explorer mais lentas.",
                Category = "Desempenho & Disco",
                Risk = TweakRiskLevel.Moderate
            },
            new()
            {
                ServiceName = "Spooler",
                DisplayName = "Spooler de Impressão",
                Description = "Gerencia filas de impressão. Desative apenas se você NÃO usa impressora nem 'Imprimir para PDF'.",
                Category = "Periféricos",
                Risk = TweakRiskLevel.Moderate
            },
            new()
            {
                ServiceName = "XblAuthManager",
                DisplayName = "Gerenciador de Autenticação Xbox Live",
                Description = "Desative apenas se não usa Xbox Game Pass, Microsoft Store para jogos ou Xbox Bar.",
                Category = "Xbox & Jogos",
                Risk = TweakRiskLevel.Advanced
            },
            new()
            {
                ServiceName = "XblGameSave",
                DisplayName = "Salvamento de Jogos Xbox Live",
                Description = "Sincroniza saves na nuvem do Xbox. Desative só se não usa jogos da Microsoft/Xbox.",
                Category = "Xbox & Jogos",
                Risk = TweakRiskLevel.Advanced
            },
            new()
            {
                ServiceName = "XboxNetApiSvc",
                DisplayName = "Serviço de Rede Xbox Live",
                Description = "Multiplayer da rede Xbox Live. Desative apenas se joga somente Steam/Epic/etc.",
                Category = "Xbox & Jogos",
                Risk = TweakRiskLevel.Advanced
            }
        };

        foreach (var item in items)
        {
            RefreshServiceState(item);
        }

        return items;
    }

    public void RefreshServiceState(ServiceTweakItem item)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{item.ServiceName}", false);
            if (key is null)
            {
                item.ExistsOnSystem = false;
                item.IsDisabled = false;
                item.StatusText = "Não instalado";
                return;
            }

            var startMode = Convert.ToInt32(key.GetValue("Start", 3));
            item.ExistsOnSystem = true;
            item.OriginalStartMode = startMode;
            item.IsDisabled = startMode == 4;

            using var sc = new ServiceController(item.ServiceName);
            var runningState = sc.Status switch
            {
                ServiceControllerStatus.Running => "Em execução",
                ServiceControllerStatus.Stopped => "Parado",
                ServiceControllerStatus.Paused => "Pausado",
                _ => sc.Status.ToString()
            };

            var startLabel = startMode switch
            {
                2 => "Automático",
                3 => "Manual",
                4 => "Desativado",
                _ => $"Modo {startMode}"
            };

            item.StatusText = $"{startLabel} • {runningState}";
        }
        catch
        {
            item.ExistsOnSystem = false;
            item.StatusText = "Indisponível";
        }
    }

    public (bool Success, string Message) SetServiceDisabled(ServiceTweakItem item, bool disable, int? restoreStartMode = null)
    {
        if (!item.ExistsOnSystem)
            return (false, $"Serviço {item.ServiceName} não existe neste sistema.");

        try
        {
            var targetMode = disable ? "disabled" : MapStartModeToSc(restoreStartMode ?? 3);
            var exitCode = RunSc($"config \"{item.ServiceName}\" start= {targetMode}");
            if (exitCode != 0)
                return (false, $"Falha ao configurar {item.ServiceName} (código {exitCode}). Execute como Administrador.");

            if (disable)
            {
                TryStopService(item.ServiceName);
            }

            RefreshServiceState(item);
            return (true, disable
                ? $"{item.DisplayName} desativado."
                : $"{item.DisplayName} restaurado ({targetMode}).");
        }
        catch (Exception ex)
        {
            return (false, $"Erro em {item.ServiceName}: {ex.Message}");
        }
    }

    public int? ReadStartMode(string serviceName)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{serviceName}", false);
        var val = key?.GetValue("Start");
        return val is null ? null : Convert.ToInt32(val);
    }

    private static void TryStopService(string serviceName)
    {
        try
        {
            using var sc = new ServiceController(serviceName);
            if (sc.Status != ServiceControllerStatus.Stopped && sc.Status != ServiceControllerStatus.StopPending)
            {
                sc.Stop();
                sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(5));
            }
        }
        catch
        {
            // Alguns serviços protegidos só param após reiniciar o Windows
        }
    }

    private static string MapStartModeToSc(int mode) => mode switch
    {
        2 => "auto",
        3 => "demand",
        4 => "disabled",
        _ => "demand"
    };

    private static int RunSc(string arguments)
    {
        var psi = new ProcessStartInfo("sc.exe", arguments)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using var proc = Process.Start(psi);
        proc?.WaitForExit(10_000);
        return proc?.ExitCode ?? -1;
    }
}
