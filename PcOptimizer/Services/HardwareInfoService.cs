using System.Management;
using PcOptimizer.Models;

namespace PcOptimizer.Services;

public class HardwareInfoService
{
    public HardwareSummary GetSummary()
    {
        var summary = new HardwareSummary();

        try
        {
            using var cpuSearcher = new ManagementObjectSearcher("SELECT Name FROM Win32_Processor");
            foreach (var obj in cpuSearcher.Get())
            {
                summary.CpuName = obj["Name"]?.ToString()?.Trim() ?? "CPU Desconhecida";
                break;
            }
        }
        catch
        {
            summary.CpuName = "Não foi possível detectar CPU";
        }

        try
        {
            var gpus = new List<string>();
            using var gpuSearcher = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController");
            foreach (var obj in gpuSearcher.Get())
            {
                var name = obj["Name"]?.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(name))
                    gpus.Add(name);
            }

            // Prioriza GPU dedicada (AMD, NVIDIA ou Intel Arc) se houver mais de uma
            var dedicated = gpus.FirstOrDefault(g => g.Contains("RTX", StringComparison.OrdinalIgnoreCase)
                                                  || g.Contains("GTX", StringComparison.OrdinalIgnoreCase)
                                                  || g.Contains("GeForce", StringComparison.OrdinalIgnoreCase)
                                                  || g.Contains("Quadro", StringComparison.OrdinalIgnoreCase)
                                                  || g.Contains("RX ", StringComparison.OrdinalIgnoreCase)
                                                  || g.Contains("Arc", StringComparison.OrdinalIgnoreCase));
            summary.GpuName = dedicated ?? (gpus.Count > 0 ? string.Join(" / ", gpus) : "GPU Desconhecida");
        }
        catch
        {
            summary.GpuName = "Não foi possível detectar GPU";
        }

        try
        {
            using var osSearcher = new ManagementObjectSearcher("SELECT Caption, TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem");
            foreach (var obj in osSearcher.Get())
            {
                summary.OsVersion = obj["Caption"]?.ToString()?.Trim() ?? summary.OsVersion;
                var totalKb = Convert.ToDouble(obj["TotalVisibleMemorySize"]);
                var freeKb = Convert.ToDouble(obj["FreePhysicalMemory"]);
                summary.TotalRamGb = Math.Round(totalKb / (1024 * 1024), 1);
                summary.UsedRamGb = Math.Round((totalKb - freeKb) / (1024 * 1024), 1);
                break;
            }
        }
        catch
        {
            summary.TotalRamGb = 0;
            summary.UsedRamGb = 0;
        }

        return summary;
    }
}
