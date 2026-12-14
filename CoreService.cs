using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace WarpscoutGui;

public static class CoreService
{
    internal const string DefaultAwgI1 = "<r 2><b 0x858000010001000000000669636c6f756403636f6d0000010001c00c000100010000105a00044d583737>";
    public const string CoreGithubRepo = "vernette/warpscout";
    internal const string GithubLatestApi = $"https://api.github.com/repos/{CoreGithubRepo}/releases/latest";

    internal static readonly HttpClient Http = CreateHttpClient();
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    private static HttpClient CreateHttpClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("warpscout-gui/1.0");
        return c;
    }

    public static string AppDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WarpscoutGui");

    public static string DefaultDownloadedCorePath =>
        Path.Combine(AppDataDir, "bin", "warpscout.exe");

    public static string SettingsPath => Path.Combine(AppDataDir, "settings.json");

    public static AppSettings LoadSettings(string? path = null)
    {
        var target = string.IsNullOrWhiteSpace(path) ? SettingsPath : path;
        try
        {
            if (File.Exists(target))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(target));
                if (s != null)
                {
                    s.Awg31 ??= new Awg31Options();
                    if (s.SettingsVersion < AppSettings.CurrentSettingsVersion)
                    {
                        if (string.Equals(s.DefaultExitAction, "exit", StringComparison.OrdinalIgnoreCase))
                        {
                            s.MinimizeToTray = false;
                            s.MinimizeToTrayWithProxy = false;
                            s.WarnOnCloseWithProxy = false;
                        }
                        else
                        {
                            s.MinimizeToTray = false;
                            s.MinimizeToTrayWithProxy = true;
                            s.WarnOnCloseWithProxy = false;
                        }
                        s.SettingsVersion = AppSettings.CurrentSettingsVersion;
                        SaveSettings(s, target);
                    }
                    return s;
                }
            }
        }
        catch { }
        return new AppSettings { SettingsVersion = AppSettings.CurrentSettingsVersion };
    }

    public static void SaveSettings(AppSettings s, string? path = null)
    {
        var target = string.IsNullOrWhiteSpace(path) ? SettingsPath : path;
        try
        {
            if (s.SettingsVersion < AppSettings.CurrentSettingsVersion)
                s.SettingsVersion = AppSettings.CurrentSettingsVersion;
            var dir = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(s, IndentedJson);
            File.WriteAllText(target, json);
        }
        catch { }
    }

    public static string LastScanPath => Path.Combine(AppDataDir, "last-scan.json");

    public static SavedScan? LoadLastScan(string? path = null)
    {
        var target = string.IsNullOrWhiteSpace(path) ? LastScanPath : path;
        try
        {
            if (!File.Exists(target)) return null;
            var scan = JsonSerializer.Deserialize<SavedScan>(File.ReadAllText(target));
            if (scan == null || scan.Endpoints == null || scan.Endpoints.Count == 0)
                return null;
            scan.Endpoints = scan.Endpoints
                .Where(e => e != null && !string.IsNullOrWhiteSpace(e.Endpoint))
                .ToList();
            return scan.Endpoints.Count > 0 ? scan : null;
        }
        catch
        {
            return null;
        }
    }

    public static void SaveLastScan(SavedScan scan, string? path = null)
    {
        var target = string.IsNullOrWhiteSpace(path) ? LastScanPath : path;
        var tmp = target + ".tmp";
        try
        {
            var dir = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(scan, IndentedJson);
            File.WriteAllText(tmp, json);
            File.Move(tmp, target, overwrite: true);
        }
        catch { }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    public static string ResolveCorePath(AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.CorePath) && File.Exists(settings.CorePath))
            return Path.GetFullPath(settings.CorePath);

        string[] candidates =
        [
            DefaultDownloadedCorePath,
            Path.Combine(AppContext.BaseDirectory, "warpscout.exe"),
        ];

        foreach (var c in candidates)
        {
            try
            {
                if (File.Exists(c)) return Path.GetFullPath(c);
            }
            catch { }
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var full = Path.Combine(dir.Trim(), "warpscout.exe");
            if (File.Exists(full)) return full;
        }

        return "";
    }

    internal static bool ShouldAutoUpgradeCore(string resolvedCorePath, AppSettings settings, string? installedVersion = null)
    {
        if (string.IsNullOrWhiteSpace(resolvedCorePath))
            return true;
        if (!string.Equals(Path.GetFullPath(resolvedCorePath), Path.GetFullPath(DefaultDownloadedCorePath), StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.Equals(settings.CoreRepo, CoreGithubRepo, StringComparison.OrdinalIgnoreCase))
            return true;
        return TryParseCoreVersion(installedVersion, out var ver) && ver < new Version(0, 19, 0);
    }

    internal static bool TryParseCoreVersion(string? raw, out Version version) =>
        GuiUpdateService.TryParseVersion(raw, out version);

    public static async Task<string> GetCoreVersionAsync(string corePath)
    {
        if (string.IsNullOrWhiteSpace(corePath) || !File.Exists(corePath)) return "";
        try
        {
            var psi = new ProcessStartInfo(corePath, "version")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            using var p = Process.Start(psi);
            if (p == null) return "";
            var outTask = p.StandardOutput.ReadToEndAsync();
            await p.WaitForExitAsync();
            return (await outTask).Trim();
        }
        catch
        {
            return "";
        }
    }

    public static async Task<(string Path, string Version, bool Updated)> DownloadOrUpdateCoreAsync(
        string targetPath,
        string? currentCorePath,
        Action? onBeforeReplace,
        IProgress<(double percent, string status)> progress,
        CancellationToken ct,
        bool forceUpdate = false)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
            targetPath = DefaultDownloadedCorePath;

        var s = Strings.Instance;
        progress.Report((5, s.SearchingGithubRelease));
        using var relResp = await Http.GetAsync(GithubLatestApi, ct);
        if (!relResp.IsSuccessStatusCode)
            throw new InvalidOperationException(s.GithubApiError((int)relResp.StatusCode, relResp.ReasonPhrase));

        using var doc = await JsonDocument.ParseAsync(await relResp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var root = doc.RootElement;
        var tagName = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? "latest") : "latest";

        var checkPath = !string.IsNullOrWhiteSpace(currentCorePath) && File.Exists(currentCorePath)
            ? currentCorePath
            : targetPath;
        if (!forceUpdate && File.Exists(checkPath))
        {
            var installedVer = await GetCoreVersionAsync(checkPath);
            var normInstalled = installedVer.Trim().TrimStart('v', 'V');
            var normTag = tagName.Trim().TrimStart('v', 'V');
            if (!string.IsNullOrEmpty(normInstalled) &&
                string.Equals(normInstalled, normTag, StringComparison.OrdinalIgnoreCase))
            {
                progress.Report((100, s.CoreUpToDateStatus(installedVer)));
                return (checkPath, installedVer, false);
            }
        }

        var archSuffix = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "windows_arm64.zip" : "windows_amd64.zip";
        string? dlUrl = null;
        string? assetName = null;

        if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assetsEl.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "" : "";
                var url = asset.TryGetProperty("browser_download_url", out var uEl) ? uEl.GetString() : null;
                if (string.IsNullOrEmpty(url)) continue;

                if (name.Contains(archSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    assetName = name;
                    dlUrl = url;
                    break;
                }
                if (dlUrl == null && name.Contains("windows_amd64.zip", StringComparison.OrdinalIgnoreCase))
                {
                    assetName = name;
                    dlUrl = url;
                }
            }
        }

        if (string.IsNullOrEmpty(dlUrl))
            throw new InvalidOperationException(s.ArchiveNotFound(archSuffix, tagName));

        progress.Report((12, s.DownloadingAsset(assetName ?? tagName)));
        using var dlResp = await Http.GetAsync(dlUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!dlResp.IsSuccessStatusCode)
            throw new InvalidOperationException(s.DownloadHttpError((int)dlResp.StatusCode));

        var totalBytes = dlResp.Content.Headers.ContentLength ?? -1L;
        await using var netStream = await dlResp.Content.ReadAsStreamAsync(ct);
        using var ms = new MemoryStream();
        var buf = new byte[65536];
        long readTotal = 0;
        int n;
        while ((n = await netStream.ReadAsync(buf, ct)) > 0)
        {
            await ms.WriteAsync(buf.AsMemory(0, n), ct);
            readTotal += n;
            if (totalBytes > 0)
            {
                var pct = 12.0 + 78.0 * readTotal / totalBytes;
                progress.Report((pct, s.DownloadProgressWithTotal(tagName, readTotal, totalBytes)));
            }
            else
            {
                progress.Report((50, s.DownloadProgressNoTotal(tagName, readTotal)));
            }
        }

        progress.Report((92, s.ExtractingCore));
        ms.Position = 0;
        var destDir = Path.GetDirectoryName(targetPath) ?? Path.Combine(AppDataDir, "bin");
        Directory.CreateDirectory(destDir);
        var tmpExe = targetPath + ".tmp";
        try
        {
            using (var archive = new ZipArchive(ms, ZipArchiveMode.Read))
            {
                var entry = archive.Entries.FirstOrDefault(e =>
                    e.Name.Equals("warpscout.exe", StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException(s.CoreNotFoundInArchive);

                entry.ExtractToFile(tmpExe, overwrite: true);
            }

            onBeforeReplace?.Invoke();
            File.Move(tmpExe, targetPath, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(tmpExe)) File.Delete(tmpExe); } catch { }
        }
        progress.Report((100, s.CoreInstalledStatus(tagName)));

        var ver = await GetCoreVersionAsync(targetPath);
        return (targetPath, string.IsNullOrEmpty(ver) ? tagName : ver, true);
    }

    public static string ResolveAccountPath() => Path.Combine(AppDataDir, "warpscout-account.json");

    // Two different Windows paths can refer to the same file through a hard link.
    [StructLayout(LayoutKind.Sequential)]
    private struct FileId { public ulong Volume; public Guid Id; }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(Microsoft.Win32.SafeHandles.SafeFileHandle handle,
        int infoClass, out FileId info, int size);

    internal static void ValidatePaths(string account, string? config = null, string? report = null)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<FileId>();
        static string DirectoryPath(DirectoryInfo dir)
        {
            if (dir.Parent == null) return dir.FullName;
            if (dir.LinkTarget != null) return dir.ResolveLinkTarget(true)!.FullName;
            return Path.Combine(DirectoryPath(dir.Parent), dir.Name);
        }
        void Check(string? path)
        {
            if (string.IsNullOrEmpty(path)) return;
            var file = new FileInfo(path);
            if (file.Directory == null || !paths.Add(Path.Combine(DirectoryPath(file.Directory), file.Name))
                || (!file.Exists && file.LinkTarget != null))
                throw new InvalidOperationException(Strings.Instance.ProtectedFile);
            if (!file.Exists) return;
            using var handle = File.OpenHandle(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (!GetFileInformationByHandleEx(handle, 18 /* FileIdInfo */, out var id, Marshal.SizeOf<FileId>()))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            if (!ids.Add(id)) throw new InvalidOperationException(Strings.Instance.ProtectedFile);
        }
        Check(SettingsPath);
        Check(LastScanPath);
        Check(LastScanPath + ".tmp");
        Check(ResolveAccountPath());
        if (!paths.Comparer.Equals(Path.GetFullPath(account), ResolveAccountPath())) Check(account);
        Check(config);
        Check(report);
    }

    internal static void SaveConfig(string path, string content)
    {
        var target = Path.GetFullPath(path);
        var temp = Path.Combine(Path.GetDirectoryName(target)!, Path.GetRandomFileName());
        var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
            using (var writer = new StreamWriter(stream))
                writer.Write(content);
            if (File.Exists(target)) File.Replace(temp, target, null);
            else File.Move(temp, target);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    internal static (bool Save, string? Error) ScanCompletion(bool done, bool stopped, int exitCode, string stderr)
    {
        if (stopped) return (true, null);
        if (exitCode != 0)
            return (done, string.IsNullOrWhiteSpace(stderr) ? Strings.Instance.ProcessExitedCode(exitCode) : stderr);
        return (done, done ? null : Strings.Instance.ScanErrorDefault);
    }

    public static AccountData? ReadAccount(string accPath)
    {
        try
        {
            if (!File.Exists(accPath)) return null;
            var acc = JsonSerializer.Deserialize<AccountData>(File.ReadAllText(accPath));
            if (acc == null || string.IsNullOrWhiteSpace(acc.PrivateKey) || string.IsNullOrWhiteSpace(acc.PeerPublicKey))
                return null;
            return acc;
        }
        catch
        {
            return null;
        }
    }

    public static async Task EnsureAccountAsync(string corePath, string accPath, CancellationToken ct)
    {
        if (ReadAccount(accPath) != null) return;
        if (File.Exists(accPath)) throw new InvalidOperationException(Strings.Instance.AccountMissingErr);
        await RegisterAccountAsync(corePath, accPath, ct);
    }

    public static async Task<AccountData> RegisterAccountAsync(string corePath, string accPath, CancellationToken ct)
    {
        var s = Strings.Instance;
        if (string.IsNullOrWhiteSpace(corePath) || !File.Exists(corePath))
            throw new InvalidOperationException(s.CoreNotFoundErr);

        var dir = Path.GetDirectoryName(accPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var psi = new ProcessStartInfo(corePath)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("register");
        psi.ArgumentList.Add("-a");
        psi.ArgumentList.Add(accPath);
        psi.ArgumentList.Add("-plain");

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException(s.RegisterStartErr);
        var outTask = proc.StandardOutput.ReadToEndAsync(ct);
        var errTask = proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        var stdout = await outTask;
        var stderr = await errTask;

        if (proc.ExitCode != 0)
        {
            var errMsg = !string.IsNullOrWhiteSpace(stderr) ? stderr.Trim() : stdout.Trim();
            throw new InvalidOperationException(string.IsNullOrEmpty(errMsg) ? s.RegisterExitErr(proc.ExitCode) : errMsg);
        }

        return ReadAccount(accPath) ?? throw new InvalidOperationException(s.RegisterReadErr);
    }

    public static string ExportConfig(string accPath, string endpoint, string proto, Awg31Options? awg31 = null) =>
        new ScanProfile { AccountPath = accPath, Proto = proto, Awg31 = awg31 ?? new() }
            .Export(endpoint, ConfigFormat.Native);

    internal static string RenderMasque(MasqueAccount account, string endpoint, string proto)
    {
        var host = ExtractHost(endpoint);
        var isV6 = host.Contains(':');
        var obj = new Dictionary<string, object>
        {
            ["private_key"] = account.PrivateKey,
            ["endpoint_v4"] = (!isV6 && proto == "masque") ? host : "162.159.198.2",
            ["endpoint_v6"] = (isV6 && proto == "masque") ? host : "2606:4700:103::2",
            ["endpoint_pub_key"] = account.PeerPublicKey,
            ["id"] = account.ID,
            ["access_token"] = account.Token,
            ["ipv4"] = account.IPv4,
            ["ipv6"] = account.IPv6,
        };
        if (proto == "masque-h2")
            obj[isV6 ? "endpoint_h2_v6" : "endpoint_h2_v4"] = host;

        return JsonSerializer.Serialize(obj, IndentedJson);
    }

    internal static string ExtractHost(string endpoint)
    {
        if (endpoint.StartsWith('['))
        {
            var end = endpoint.IndexOf(']');
            if (end > 1) return endpoint[1..end];
        }
        var lastColon = endpoint.LastIndexOf(':');
        if (lastColon > 0 && endpoint.Count(c => c == ':') == 1)
            return endpoint[..lastColon];
        return endpoint;
    }
}
