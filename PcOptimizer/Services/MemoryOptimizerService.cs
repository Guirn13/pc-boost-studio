using System.Diagnostics;
using System.Runtime.InteropServices;
using PcOptimizer.Models;

namespace PcOptimizer.Services;

public class MemoryOptimizerService
{
    private static readonly HashSet<string> ProtectedProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "smss", "csrss", "wininit", "services", "lsass",
        "svchost", "winlogon", "fontdrvhost", "dwm", "explorer", "sihost", "taskhostw",
        "RuntimeBroker", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost",
        "ctfmon", "audiodg", "MsMpEng", "SecurityHealthService", "PcOptimizer",
        // Drivers de GPU (AMD, NVIDIA e Intel)
        "RadeonSoftware", "AMDRSServ", "atiesrxx", "atieclxx", "cncmd",
        "NVDisplay.Container", "nvcontainer", "NVIDIA Web Helper", "NVIDIA Share", "nvsphelper64",
        "igfxEM", "igfxTray", "igfxHK", "igfxCUIService", "OneApp.IGCC.WinService", "ArcControl"
    };

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatusEx
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

    [DllImport("ntdll.dll")]
    private static extern int NtSetSystemInformation(
        int systemInformationClass,
        ref int systemInformation,
        int systemInformationLength);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupPrivilegeValue(string? lpSystemName, string lpName, out LUID lpLuid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AdjustTokenPrivileges(
        IntPtr tokenHandle,
        [MarshalAs(UnmanagedType.Bool)] bool disableAllPrivileges,
        ref TOKEN_PRIVILEGES newState,
        uint bufferLength,
        IntPtr previousState,
        IntPtr returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TOKEN_PRIVILEGES
    {
        public uint PrivilegeCount;
        public LUID Luid;
        public uint Attributes;
    }

    private const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
    private const uint TOKEN_QUERY = 0x0008;
    private const uint SE_PRIVILEGE_ENABLED = 0x00000002;
    private const int SystemMemoryListInformation = 80;
    private const int MemoryPurgeStandbyList = 4;

    public MemoryStatusSnapshot GetMemoryStatus()
    {
        var status = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status))
        {
            return new MemoryStatusSnapshot();
        }

        var totalGb = status.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
        var availGb = status.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
        var usedGb = totalGb - availGb;

        return new MemoryStatusSnapshot
        {
            TotalGb = Math.Round(totalGb, 2),
            AvailableGb = Math.Round(availGb, 2),
            UsedGb = Math.Round(usedGb, 2),
            UsagePercent = status.dwMemoryLoad
        };
    }

    public Task<(long FreedBytes, int TrimmedProcesses, MemoryStatusSnapshot After)> OptimizeRamAsync()
    {
        return Task.Run(() =>
        {
            var before = GetMemoryStatus();
            var beforeUsedBytes = (long)(before.UsedGb * 1024 * 1024 * 1024);
            int trimmed = 0;

            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    if (proc.Id <= 4)
                        continue;

                    if (EmptyWorkingSet(proc.Handle))
                    {
                        trimmed++;
                    }
                }
                catch
                {
                    // Processos protegidos pelo sistema são ignorados com segurança
                }
                finally
                {
                    proc.Dispose();
                }
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();

            TryPurgeStandbyList();

            var after = GetMemoryStatus();
            var afterUsedBytes = (long)(after.UsedGb * 1024 * 1024 * 1024);
            var freed = Math.Max(0, beforeUsedBytes - afterUsedBytes);

            return (freed, trimmed, after);
        });
    }

    public Task<(bool Success, long FreedBytes, MemoryStatusSnapshot After, string Message)> PurgeStandbyListAsync()
    {
        return Task.Run(() =>
        {
            var before = GetMemoryStatus();
            var beforeAvail = (long)(before.AvailableGb * 1024 * 1024 * 1024);

            var ok = TryPurgeStandbyList();

            var after = GetMemoryStatus();
            var afterAvail = (long)(after.AvailableGb * 1024 * 1024 * 1024);
            var freed = Math.Max(0, afterAvail - beforeAvail);

            var message = ok
                ? $"Cache Standby RAM limpo com sucesso! RAM disponível agora: {after.AvailableGb:F2} GB."
                : "Não foi possível limpar a Standby List (execute o PC Optimizer como Administrador).";

            return (ok, freed, after, message);
        });
    }

    public bool TryPurgeStandbyList()
    {
        try
        {
            if (!EnablePrivilege("SeProfileSingleProcessPrivilege"))
                return false;

            int command = MemoryPurgeStandbyList;
            int status = NtSetSystemInformation(SystemMemoryListInformation, ref command, sizeof(int));
            return status == 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool EnablePrivilege(string privilegeName)
    {
        if (!OpenProcessToken(Process.GetCurrentProcess().Handle, TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out var tokenHandle))
            return false;

        try
        {
            if (!LookupPrivilegeValue(null, privilegeName, out var luid))
                return false;

            var tp = new TOKEN_PRIVILEGES
            {
                PrivilegeCount = 1,
                Luid = luid,
                Attributes = SE_PRIVILEGE_ENABLED
            };

            return AdjustTokenPrivileges(tokenHandle, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero)
                   && Marshal.GetLastWin32Error() == 0;
        }
        finally
        {
            CloseHandle(tokenHandle);
        }
    }

    public Task<List<ProcessMemoryItem>> GetTopMemoryProcessesAsync(int limit = 25)
    {
        return Task.Run(() =>
        {
            var list = new List<ProcessMemoryItem>();

            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    if (proc.Id <= 4)
                        continue;

                    list.Add(new ProcessMemoryItem
                    {
                        ProcessId = proc.Id,
                        Name = proc.ProcessName,
                        MemoryBytes = proc.WorkingSet64,
                        IsProtected = ProtectedProcesses.Contains(proc.ProcessName)
                    });
                }
                catch
                {
                    // Ignora processos encerrados durante a leitura
                }
                finally
                {
                    proc.Dispose();
                }
            }

            return list
                .OrderByDescending(p => p.MemoryBytes)
                .Take(limit)
                .ToList();
        });
    }

    public (bool Success, string Message) KillProcess(ProcessMemoryItem item)
    {
        if (item.IsProtected)
            return (false, $"O processo '{item.Name}' é protegido pelo sistema e não pode ser encerrado.");

        try
        {
            using var proc = Process.GetProcessById(item.ProcessId);
            proc.Kill(entireProcessTree: true);
            proc.WaitForExit(3000);
            return (true, $"Processo '{item.Name}' (PID {item.ProcessId}) encerrado. Liberados ~{item.FormattedMemory}.");
        }
        catch (Exception ex)
        {
            return (false, $"Não foi possível encerrar '{item.Name}': {ex.Message}");
        }
    }
}
