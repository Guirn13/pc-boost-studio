using System.IO;
using PcOptimizer.Models;

namespace PcOptimizer.Services;

public class TempCleanerService
{
    public List<CleanTargetItem> GetTargets()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        return new List<CleanTargetItem>
        {
            new()
            {
                Id = "user_temp",
                Name = "Arquivos Temporários do Usuário (%TEMP%)",
                Description = "Arquivos temporários criados por programas e instaladores.",
                FolderPath = Path.GetTempPath(),
                IsSelected = true
            },
            new()
            {
                Id = "windows_temp",
                Name = "Temporários do Windows (Windows\\Temp)",
                Description = "Logs e arquivos temporários do próprio sistema operacional.",
                FolderPath = Path.Combine(windowsDir, "Temp"),
                IsSelected = true
            },
            new()
            {
                Id = "d3d_cache",
                Name = "Cache de Shaders DirectX",
                Description = "Cache compilado de shaders. Limpar pode resolver travamentos após atualizar drivers de vídeo (AMD, NVIDIA ou Intel).",
                FolderPath = Path.Combine(localAppData, "D3DSCache"),
                IsSelected = true
            },
            new()
            {
                Id = "prefetch",
                Name = "Windows Prefetch",
                Description = "Arquivos antigos de pré-carregamento do Windows (o sistema recria os necessários).",
                FolderPath = Path.Combine(windowsDir, "Prefetch"),
                IsSelected = false
            }
        };
    }

    public Task ScanAsync(IEnumerable<CleanTargetItem> targets)
    {
        return Task.Run(() =>
        {
            foreach (var target in targets)
            {
                long totalSize = 0;
                int count = 0;

                if (Directory.Exists(target.FolderPath))
                {
                    foreach (var file in SafeEnumerateFiles(target.FolderPath))
                    {
                        try
                        {
                            var info = new FileInfo(file);
                            totalSize += info.Length;
                            count++;
                        }
                        catch
                        {
                            // Ignora arquivos sem permissão
                        }
                    }
                }

                target.SizeBytes = totalSize;
                target.FileCount = count;
            }
        });
    }

    public Task<(long FreedBytes, int DeletedFiles, int SkippedFiles)> CleanAsync(IEnumerable<CleanTargetItem> targets)
    {
        return Task.Run(() =>
        {
            long freed = 0;
            int deleted = 0;
            int skipped = 0;

            foreach (var target in targets.Where(t => t.IsSelected))
            {
                if (!Directory.Exists(target.FolderPath))
                    continue;

                foreach (var file in SafeEnumerateFiles(target.FolderPath))
                {
                    try
                    {
                        var info = new FileInfo(file);
                        var len = info.Length;
                        info.Delete();
                        freed += len;
                        deleted++;
                    }
                    catch
                    {
                        skipped++;
                    }
                }

                TryDeleteEmptyDirectories(target.FolderPath);
            }

            return (freed, deleted, skipped);
        });
    }

    private static IEnumerable<string> SafeEnumerateFiles(string rootPath)
    {
        var dirs = new Stack<string>();
        dirs.Push(rootPath);

        while (dirs.Count > 0)
        {
            var current = dirs.Pop();
            string[] files;
            try
            {
                files = Directory.GetFiles(current);
            }
            catch
            {
                continue;
            }

            foreach (var f in files)
                yield return f;

            try
            {
                foreach (var sub in Directory.GetDirectories(current))
                    dirs.Push(sub);
            }
            catch
            {
                // Ignora subpastas protegidas
            }
        }
    }

    private static void TryDeleteEmptyDirectories(string rootPath)
    {
        try
        {
            foreach (var dir in Directory.GetDirectories(rootPath))
            {
                TryDeleteEmptyDirectories(dir);
                if (!Directory.EnumerateFileSystemEntries(dir).Any())
                {
                    Directory.Delete(dir, false);
                }
            }
        }
        catch
        {
            // Ignora pastas em uso
        }
    }
}
