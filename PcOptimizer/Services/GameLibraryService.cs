using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PcOptimizer.Models;

namespace PcOptimizer.Services;

public class GameLibraryService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static readonly string[] IgnoredExeKeywords =
    {
        "unins", "uninst", "crash", "redist", "vcredist", "dxsetup", "dotnet",
        "setup", "install", "updater", "update", "launcher_helper", "cefprocess",
        "easyanticheat_setup", "battleye", "ue4prereq", "ueprereq", "vc_redist",
        "report", "helper", "benchmark", "config", "settings"
    };

    private readonly string _storeDirectory;
    private readonly string _storeFilePath;

    public GameLibraryService()
    {
        _storeDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PcOptimizer");
        _storeFilePath = Path.Combine(_storeDirectory, "games_library.json");
    }

    public GameLibraryStore LoadStore()
    {
        if (!File.Exists(_storeFilePath))
            return new GameLibraryStore();

        try
        {
            var json = File.ReadAllText(_storeFilePath);
            var store = JsonSerializer.Deserialize<GameLibraryStore>(json) ?? new GameLibraryStore();
            store.BoostProfile ??= new GameBoostProfile();
            store.Games ??= new List<GameItem>();

            foreach (var game in store.Games)
            {
                game.Icon = ExtractIcon(game.ExecutablePath);
            }

            return store;
        }
        catch
        {
            return new GameLibraryStore();
        }
    }

    public void SaveStore(GameBoostProfile profile, IEnumerable<GameItem> games)
    {
        try
        {
            Directory.CreateDirectory(_storeDirectory);
            var store = new GameLibraryStore
            {
                BoostProfile = profile,
                Games = games.ToList()
            };
            var json = JsonSerializer.Serialize(store, JsonOptions);
            File.WriteAllText(_storeFilePath, json);
        }
        catch
        {
            // Ignora falha pontual de escrita
        }
    }

    public GameItem CreateManualGame(string filePath)
    {
        var name = Path.GetFileNameWithoutExtension(filePath);
        var dir = Path.GetDirectoryName(filePath) ?? string.Empty;
        var ext = Path.GetExtension(filePath).ToLowerInvariant();

        var game = new GameItem
        {
            Name = CleanGameName(name),
            ExecutablePath = ext == ".exe" ? filePath : string.Empty,
            LaunchUri = ext != ".exe" ? filePath : string.Empty,
            InstallDirectory = dir,
            Platform = "Manual",
            ProcessName = ext == ".exe" ? Path.GetFileNameWithoutExtension(filePath) : string.Empty
        };

        if (!string.IsNullOrWhiteSpace(game.ExecutablePath))
            game.Icon = ExtractIcon(game.ExecutablePath);

        return game;
    }

    public Task<List<GameItem>> DetectInstalledGamesAsync()
    {
        return Task.Run(() =>
        {
            var detected = new List<GameItem>();
            detected.AddRange(ScanSteamGames());
            detected.AddRange(ScanEpicGames());
            detected.AddRange(ScanRiotGames());

            var unique = detected
                .GroupBy(g => !string.IsNullOrWhiteSpace(g.LaunchUri)
                    ? g.LaunchUri.ToLowerInvariant()
                    : g.ExecutablePath.ToLowerInvariant())
                .Select(g => g.First())
                .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var game in unique)
            {
                game.Icon = ExtractIcon(game.ExecutablePath);
            }

            return unique;
        });
    }

    private List<GameItem> ScanSteamGames()
    {
        var games = new List<GameItem>();
        var steamPath = GetSteamInstallPath();
        if (string.IsNullOrWhiteSpace(steamPath) || !Directory.Exists(steamPath))
            return games;

        var libraryPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            steamPath
        };

        var vdfPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdfPath))
        {
            try
            {
                var content = File.ReadAllText(vdfPath);
                foreach (Match match in Regex.Matches(content, @"""path""\s+""([^""]+)"""))
                {
                    var path = match.Groups[1].Value.Replace(@"\\", @"\");
                    if (Directory.Exists(path))
                        libraryPaths.Add(path);
                }
            }
            catch
            {
                // Ignora erro ao ler libraryfolders.vdf
            }
        }

        foreach (var libPath in libraryPaths)
        {
            var steamAppsDir = Path.Combine(libPath, "steamapps");
            if (!Directory.Exists(steamAppsDir))
                continue;

            IEnumerable<string> manifests;
            try
            {
                manifests = Directory.EnumerateFiles(steamAppsDir, "appmanifest_*.acf");
            }
            catch
            {
                continue;
            }

            foreach (var manifest in manifests)
            {
                try
                {
                    var text = File.ReadAllText(manifest);
                    var appId = MatchAcfField(text, "appid");
                    var name = MatchAcfField(text, "name");
                    var installDir = MatchAcfField(text, "installdir");

                    if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(name))
                        continue;

                    // Ignora Steamworks Common Redistributables e ferramentas Proton/Runtime
                    if (appId == "228980" ||
                        name.Contains("Redistributable", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("Proton ", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var gameDir = Path.Combine(steamAppsDir, "common", installDir);
                    var mainExe = Directory.Exists(gameDir) ? FindBestExecutable(gameDir, name) : string.Empty;

                    games.Add(new GameItem
                    {
                        Name = name.Trim(),
                        ExecutablePath = mainExe,
                        LaunchUri = $"steam://rungameid/{appId}",
                        InstallDirectory = gameDir,
                        Platform = "Steam",
                        ProcessName = !string.IsNullOrWhiteSpace(mainExe)
                            ? Path.GetFileNameWithoutExtension(mainExe)
                            : string.Empty
                    });
                }
                catch
                {
                    // Ignora manifest corrompido
                }
            }
        }

        return games;
    }

    private List<GameItem> ScanEpicGames()
    {
        var games = new List<GameItem>();
        var manifestsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");

        if (!Directory.Exists(manifestsDir))
            return games;

        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(manifestsDir, "*.item");
        }
        catch
        {
            return games;
        }

        foreach (var file in files)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;

                var displayName = root.TryGetProperty("DisplayName", out var dn) ? dn.GetString() : null;
                var installLocation = root.TryGetProperty("InstallLocation", out var il) ? il.GetString() : null;
                var launchExe = root.TryGetProperty("LaunchExecutable", out var le) ? le.GetString() : null;
                var appName = root.TryGetProperty("AppName", out var an) ? an.GetString() : null;

                if (string.IsNullOrWhiteSpace(displayName) || string.IsNullOrWhiteSpace(installLocation))
                    continue;

                var fullExe = !string.IsNullOrWhiteSpace(launchExe)
                    ? Path.Combine(installLocation, launchExe)
                    : FindBestExecutable(installLocation, displayName);

                if (!File.Exists(fullExe))
                    fullExe = FindBestExecutable(installLocation, displayName);

                games.Add(new GameItem
                {
                    Name = displayName.Trim(),
                    ExecutablePath = File.Exists(fullExe) ? fullExe : string.Empty,
                    LaunchUri = !string.IsNullOrWhiteSpace(appName)
                        ? $"com.epicgames.launcher://apps/{appName}?action=launch&silent=true"
                        : string.Empty,
                    InstallDirectory = installLocation,
                    Platform = "Epic Games",
                    ProcessName = File.Exists(fullExe)
                        ? Path.GetFileNameWithoutExtension(fullExe)
                        : string.Empty
                });
            }
            catch
            {
                // Ignora manifest inválido
            }
        }

        return games;
    }

    private List<GameItem> ScanRiotGames()
    {
        var games = new List<GameItem>();
        var riotInstallsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Riot Games", "RiotClientInstalls.json");

        string? riotClientExe = null;
        if (File.Exists(riotInstallsPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(riotInstallsPath));
                if (doc.RootElement.TryGetProperty("rc_default", out var rc))
                    riotClientExe = rc.GetString();
            }
            catch
            {
                // Ignora erro de leitura
            }
        }

        var knownRiotGames = new (string Folder, string Name, string ProductId, string ProcessHint)[]
        {
            (@"C:\Riot Games\VALORANT\live", "VALORANT", "valorant", "VALORANT-Win64-Shipping"),
            (@"C:\Riot Games\League of Legends", "League of Legends", "league_of_legends", "League of Legends")
        };

        foreach (var (folder, name, productId, processHint) in knownRiotGames)
        {
            if (!Directory.Exists(folder))
                continue;

            var exe = FindBestExecutable(folder, name);
            var launchTarget = !string.IsNullOrWhiteSpace(riotClientExe) && File.Exists(riotClientExe)
                ? riotClientExe
                : exe;

            if (string.IsNullOrWhiteSpace(launchTarget))
                continue;

            games.Add(new GameItem
            {
                Name = name,
                ExecutablePath = !string.IsNullOrWhiteSpace(exe) ? exe : launchTarget,
                LaunchUri = string.Empty,
                LaunchArguments = launchTarget == riotClientExe
                    ? $"--launch-product={productId} --launch-patchline=live"
                    : string.Empty,
                InstallDirectory = folder,
                Platform = "Riot Games",
                ProcessName = processHint
            });
        }

        return games;
    }

    private static string? GetSteamInstallPath()
    {
        try
        {
            using var cu = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            var path = cu?.GetValue("SteamPath")?.ToString();
            if (!string.IsNullOrWhiteSpace(path))
                return path.Replace('/', '\\');

            using var lm = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam");
            return lm?.GetValue("InstallPath")?.ToString();
        }
        catch
        {
            return null;
        }
    }

    private static string MatchAcfField(string content, string key)
    {
        var match = Regex.Match(content, $@"""{Regex.Escape(key)}""\s+""([^""]+)""", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    private static string FindBestExecutable(string directory, string gameName)
    {
        if (!Directory.Exists(directory))
            return string.Empty;

        try
        {
            var candidates = new List<(string Path, long Size, int Score)>();
            var cleanTokens = Regex.Split(gameName.ToLowerInvariant(), @"[^a-z0-9]+")
                .Where(t => t.Length >= 3)
                .ToArray();

            var topExes = Directory.EnumerateFiles(directory, "*.exe", SearchOption.TopDirectoryOnly);
            var subExes = EnumerateExecutablesLimitedDepth(directory, maxDepth: 3);

            foreach (var exe in topExes.Concat(subExes).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var fileName = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
                if (IgnoredExeKeywords.Any(k => fileName.Contains(k, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var info = new FileInfo(exe);
                if (info.Length < 100 * 1024) // ignora stubs muito pequenos (< 100 KB)
                    continue;

                int score = 0;
                if (Path.GetDirectoryName(exe)?.Equals(directory, StringComparison.OrdinalIgnoreCase) == true)
                    score += 30;
                if (fileName.Contains("shipping", StringComparison.OrdinalIgnoreCase))
                    score += 25;
                if (cleanTokens.Any(t => fileName.Contains(t, StringComparison.OrdinalIgnoreCase)))
                    score += 40;

                candidates.Add((exe, info.Length, score));
            }

            return candidates
                .OrderByDescending(c => c.Score)
                .ThenByDescending(c => c.Size)
                .Select(c => c.Path)
                .FirstOrDefault() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static IEnumerable<string> EnumerateExecutablesLimitedDepth(string rootDir, int maxDepth)
    {
        var results = new List<string>();
        var queue = new Queue<(string Dir, int Depth)>();
        queue.Enqueue((rootDir, 0));

        while (queue.Count > 0)
        {
            var (dir, depth) = queue.Dequeue();
            if (depth > maxDepth)
                continue;

            try
            {
                if (depth > 0)
                    results.AddRange(Directory.EnumerateFiles(dir, "*.exe"));

                if (depth < maxDepth)
                {
                    foreach (var sub in Directory.EnumerateDirectories(dir))
                    {
                        var folderName = Path.GetFileName(sub);
                        if (folderName.Equals("_CommonRedist", StringComparison.OrdinalIgnoreCase) ||
                            folderName.Equals("Redist", StringComparison.OrdinalIgnoreCase) ||
                            folderName.Equals("DirectX", StringComparison.OrdinalIgnoreCase))
                            continue;

                        queue.Enqueue((sub, depth + 1));
                    }
                }
            }
            catch
            {
                // Ignora pastas sem permissão
            }
        }

        return results;
    }

    private static string CleanGameName(string raw)
    {
        return raw.Replace('_', ' ').Replace('-', ' ').Trim();
    }

    #region Win32 Icon Extraction

    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string pszPath,
        uint dwFileAttributes,
        ref SHFILEINFO psfi,
        uint cbFileInfo,
        uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static ImageSource? ExtractIcon(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;

        var shinfo = new SHFILEINFO();
        var result = SHGetFileInfo(
            filePath,
            0,
            ref shinfo,
            (uint)Marshal.SizeOf<SHFILEINFO>(),
            SHGFI_ICON | SHGFI_LARGEICON);

        if (result == IntPtr.Zero || shinfo.hIcon == IntPtr.Zero)
            return null;

        try
        {
            var bitmap = Imaging.CreateBitmapSourceFromHIcon(
                shinfo.hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
        finally
        {
            DestroyIcon(shinfo.hIcon);
        }
    }

    #endregion
}
