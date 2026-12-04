using System.Diagnostics;
using System.Text.RegularExpressions;

namespace PcOptimizer.Services;

public class PowerPlanManager
{
    public const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
    public const string HighPerformanceGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    public const string UltimatePerformanceTemplateGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";

    public (string Guid, string Name) GetActivePowerPlan()
    {
        var output = RunPowerCfg("/getactivescheme");
        var guidMatch = Regex.Match(output, @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})");
        var nameMatch = Regex.Match(output, @"\((.+?)\)");

        var guid = guidMatch.Success ? guidMatch.Groups[1].Value : string.Empty;
        var name = nameMatch.Success ? nameMatch.Groups[1].Value : "Desconhecido";
        return (guid, name);
    }

    public string GetPowerPlanKey(string guid, string name)
    {
        if (string.Equals(guid, BalancedGuid, StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Equilibrado", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Balanced", StringComparison.OrdinalIgnoreCase))
        {
            return "Balanced";
        }

        if (string.Equals(guid, HighPerformanceGuid, StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Alto Desempenho", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("High performance", StringComparison.OrdinalIgnoreCase))
        {
            return "HighPerformance";
        }

        if (string.Equals(guid, UltimatePerformanceTemplateGuid, StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Desempenho Máximo", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Ultimate Performance", StringComparison.OrdinalIgnoreCase))
        {
            return "UltimatePerformance";
        }

        return "Other";
    }

    public (bool Success, string Message) SetBalanced()
    {
        var code = RunPowerCfgExitCode($"/setactive {BalancedGuid}");
        return code == 0
            ? (true, "Plano de energia 'Equilibrado' ativado.")
            : (false, "Não foi possível ativar o plano Equilibrado.");
    }

    public (bool Success, string Message) SetHighPerformance()
    {
        var code = RunPowerCfgExitCode($"/setactive {HighPerformanceGuid}");
        if (code != 0)
        {
            RunPowerCfg($"/duplicatescheme {HighPerformanceGuid}");
            code = RunPowerCfgExitCode($"/setactive {HighPerformanceGuid}");
        }

        return code == 0
            ? (true, "Plano de energia 'Alto Desempenho' ativado.")
            : (false, "Não foi possível ativar Alto Desempenho.");
    }

    public (bool Success, string Message) SetUltimatePerformance()
    {
        var list = RunPowerCfg("/list");
        var existingUltimate = Regex.Match(list, @"([0-9a-fA-F\-]{36})\s+\((?:Desempenho Máximo|Ultimate Performance)");

        string targetGuid;
        if (existingUltimate.Success)
        {
            targetGuid = existingUltimate.Groups[1].Value;
        }
        else
        {
            var dup = RunPowerCfg($"/duplicatescheme {UltimatePerformanceTemplateGuid}");
            var created = Regex.Match(dup, @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})");
            if (!created.Success)
                return (false, "Não foi possível criar o plano Desempenho Máximo.");

            targetGuid = created.Groups[1].Value;
        }

        var code = RunPowerCfgExitCode($"/setactive {targetGuid}");
        return code == 0
            ? (true, "Plano 'Desempenho Máximo' ativado!")
            : (false, "Falha ao ativar Desempenho Máximo.");
    }

    public (bool Success, string Message) SetPowerPlanByGuid(string guid, string? friendlyName = null)
    {
        if (string.IsNullOrWhiteSpace(guid))
            return (false, "GUID de plano de energia inválido.");

        var code = RunPowerCfgExitCode($"/setactive {guid}");
        var label = string.IsNullOrWhiteSpace(friendlyName) ? guid : friendlyName;
        return code == 0
            ? (true, $"Plano de energia '{label}' restaurado.")
            : (false, $"Não foi possível restaurar o plano '{label}'.");
    }

    private static string RunPowerCfg(string args)
    {
        try
        {
            var psi = new ProcessStartInfo("powercfg.exe", args)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = Process.Start(psi);
            var output = proc?.StandardOutput.ReadToEnd() ?? string.Empty;
            proc?.WaitForExit(5000);
            return output;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static int RunPowerCfgExitCode(string args)
    {
        try
        {
            var psi = new ProcessStartInfo("powercfg.exe", args)
            {
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(5000);
            return proc?.ExitCode ?? -1;
        }
        catch
        {
            return -1;
        }
    }
}
