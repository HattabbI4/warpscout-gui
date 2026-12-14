using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;
using Wpf.Ui.Controls;
using Xunit;

namespace WarpscoutGui.Tests;

public sealed class WarpscoutTests : IDisposable
{
    private readonly string _tempDir;

    public WarpscoutTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"warpscout-gui-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        Strings.Instance.SetLanguage("ru");
    }

    public void Dispose()
    {
        Strings.Instance.SetLanguage("ru");
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
        }
    }

    private string WriteTempFile(string name, string content)
    {
        var path = Path.Combine(_tempDir, name);
        File.WriteAllText(path, content);
        return path;
    }

    private string WriteValidAccount(bool includeMasque = true, string ipv4 = "172.16.0.5")
    {
        var acc = new AccountData
        {
            ID = "acc-123",
            Token = "tok-xyz",
            PrivateKey = "priv-key-wg",
            PeerPublicKey = "peer-pub-wg",
            IPv4 = ipv4,
            IPv6 = "2606:4700:110::2",
            Masque = includeMasque
                ? new MasqueAccount
                {
                    ID = "masque-id",
                    Token = "masque-tok",
                    PrivateKey = "masque-priv",
                    PeerPublicKey = "masque-pub",
                    IPv4 = "172.16.0.10",
                    IPv6 = "2606:4700:110::10",
                }
                : null,
        };
        return WriteTempFile($"account-{Guid.NewGuid():N}.json", JsonSerializer.Serialize(acc));
    }

    // --- CoreService tests ---

    [Theory]
    [InlineData((int)ConfigFormat.Mihomo)]
    [InlineData((int)ConfigFormat.Xray)]
    [InlineData((int)ConfigFormat.SingBox)]
    public void BatchExport_PreservesOrderAndUniqueNamesForOneHundredPorts(int formatValue)
    {
        var format = (ConfigFormat)formatValue;
        var profile = ScanProfile.FromArguments("wg", ["-a", WriteValidAccount()]);
        var rows = Enumerable.Range(1, 100).Reverse().Select(port => new EndpointItem
        {
            Country = "DE", Node = "FRA", Endpoint = $"192.0.2.1:{port}"
        }).ToArray();
        var output = profile.Export(rows, format);
        using var doc = format == ConfigFormat.Mihomo ? ParseProxies(output) : JsonDocument.Parse(output);
        var entries = doc.RootElement.EnumerateArray().ToArray();
        Assert.Equal(100, entries.Length);
        var key = format == ConfigFormat.Mihomo ? "name" : "tag";
        Assert.Equal(100, entries.Select(e => e.GetProperty(key).GetString()).Distinct().Count());
        Assert.Equal("WARP DE FRA 01", entries[0].GetProperty(key).GetString());
        for (int i = 0; i < entries.Length; i++)
        {
            if (format == ConfigFormat.Xray)
                Assert.Equal(rows[i].Endpoint, entries[i].GetProperty("settings").GetProperty("peers")[0].GetProperty("endpoint").GetString());
            else
                Assert.Equal(100 - i, entries[i].GetProperty("peers")[0].GetProperty("port").GetInt32());
        }
    }

    private static JsonDocument ParseProxies(string yaml)
    {
        var lines = yaml.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("proxies:", lines[0]);
        Assert.All(lines.Skip(1), line => Assert.StartsWith("  - ", line));
        return JsonDocument.Parse("[" + string.Join(",", lines.Skip(1).Select(line => line[4..])) + "]");
    }

    [Fact]
    public void BatchYaml_EscapesNamesAndKeepsAwg31AndIPv6()
    {
        var profile = ScanProfile.FromArguments("awg31", ["-a", WriteValidAccount(), "-6", "-disable-cookies",
            "-mtu=1330", "-rekey-after=90", "-i1=<r 10>"], "0.19.0");
        EndpointItem[] rows = [new() { Endpoint = "[2001:db8::1]:500", Node = "A\"\nB" }, new() { Endpoint = "[2001:db8::2]:500" }];
        using var doc = ParseProxies(profile.Export(rows, ConfigFormat.Mihomo));
        var proxy = doc.RootElement[0];
        Assert.Equal("WARP A\"\nB 01", proxy.GetProperty("name").GetString());
        Assert.Contains(rows[1].Endpoint, doc.RootElement[1].GetProperty("name").GetString());
        Assert.Equal("2606:4700:110::2", proxy.GetProperty("ipv6").GetString());
        Assert.Equal("2001:db8::1", proxy.GetProperty("peers")[0].GetProperty("server").GetString());
        Assert.Equal(1330, proxy.GetProperty("mtu").GetInt32());
        var awg = proxy.GetProperty("amnezia-wg-option");
        Assert.Equal(3, awg.GetProperty("version").GetInt32());
        Assert.Equal("16-128", awg.GetProperty("content-padding-addition").GetString());
        Assert.Equal("90", awg.GetProperty("rekey-after-time").GetString());
        Assert.Equal("<r 10>", awg.GetProperty("i1").GetString());
        Assert.True(awg.GetProperty("disable-cookies").GetBoolean());
        Assert.True(awg.GetProperty("random-trailers").GetBoolean());
        Assert.DoesNotContain(ConfigFormat.SingBox, profile.Formats(true));
        Assert.Throws<InvalidOperationException>(() => profile.Export(rows, ConfigFormat.Native));
        Assert.Throws<InvalidOperationException>(() => profile.Export(Array.Empty<EndpointItem>(), ConfigFormat.Xray));
    }

    [Fact]
    public void BatchYaml_MasqueUsesPublicKeyBodyWithoutAccountToken()
    {
        var path = WriteValidAccount();
        var account = CoreService.ReadAccount(path)!;
        account.Masque!.PeerPublicKey = "-----BEGIN PUBLIC KEY-----\nAQID\n-----END PUBLIC KEY-----";
        File.WriteAllText(path, JsonSerializer.Serialize(account));
        var profile = ScanProfile.FromArguments("masque-h2", ["-a", path, "-no-dns"]);
        EndpointItem[] rows = [new() { Endpoint = "192.0.2.1:443" }, new() { Endpoint = "192.0.2.2:443" }];
        var yaml = profile.Export(rows, ConfigFormat.Mihomo);
        Assert.DoesNotContain("masque-tok", yaml);
        using var doc = ParseProxies(yaml);
        Assert.Equal("AQID", doc.RootElement[1].GetProperty("public-key").GetString());
        Assert.Equal("h2", doc.RootElement[0].GetProperty("network").GetString());
        Assert.False(doc.RootElement[0].TryGetProperty("dns", out _));
        using var xray = JsonDocument.Parse(profile.Export(rows, ConfigFormat.Xray));
        Assert.NotEqual(xray.RootElement[0].GetProperty("tag").GetString(), xray.RootElement[1].GetProperty("tag").GetString());
    }

    [Fact]
    public void SortColumns_UsesNumbersAndKeepsMissingMeasurementsLast()
    {
        var low = new EndpointItem { Endpoint = "192.0.2.2:500", PingMs = 8, Loss = 0, SpeedMbps = 9 };
        var high = new EndpointItem { Endpoint = "192.0.2.10:500", PingMs = 100, Loss = 20, SpeedMbps = 100 };
        var none = new EndpointItem();
        foreach (var column in new[] { "Speed", "Ping", "Loss", "Endpoint" })
        {
            Assert.True(EndpointItem.CompareColumn(low, high, column, false) < 0);
            Assert.True(EndpointItem.CompareColumn(low, high, column, true) > 0);
            if (column == "Endpoint") continue;
            Assert.True(EndpointItem.CompareColumn(low, none, column, false) < 0);
            Assert.True(EndpointItem.CompareColumn(low, none, column, true) < 0);
        }
        high.Endpoint = "192.0.2.2:2408";
        Assert.True(EndpointItem.CompareColumn(low, high, "Endpoint", false) < 0);
        high.Endpoint = "[2001:db8::1]:2408";
        Assert.True(EndpointItem.CompareColumn(low, high, "Endpoint", false) < 0);
        high.Endpoint = "192.0.2.2:80";
        Assert.True(EndpointItem.CompareColumn(low, high, "Endpoint", false) > 0);
        high.Endpoint = "unknown";
        Assert.True(EndpointItem.CompareColumn(low, high, "Endpoint", false) > 0);
    }

    [Fact]
    public void Selection_ShiftUsesSortedViewAndDoneKeepsOnlySurvivingAddresses()
    {
        var rows = new System.Collections.ObjectModel.ObservableCollection<EndpointItem>();
        var index = new Dictionary<string, EndpointItem>(StringComparer.OrdinalIgnoreCase);
        var view = new System.Windows.Data.ListCollectionView(rows);
        ScanEndpoint[] incoming = Enumerable.Range(1, 10).Select(i =>
            new ScanEndpoint { Endpoint = $"192.0.2.1:{i}", SpeedMbps = i == 2 ? 11 : i }).ToArray();
        MainWindow.ReplaceResults(rows, index, incoming, null);
        view.CustomSort = Comparer<EndpointItem>.Create((a, b) => EndpointItem.CompareColumn(a, b, "Speed", true));
        var first = index["192.0.2.1:2"];
        var last = index["192.0.2.1:9"];
        first.IsMarked = last.IsMarked = true;
        MainWindow.MarkRange(view, first, last);
        EndpointItem[] Selected() => view.Cast<EndpointItem>().Where(r => r.IsMarked).ToArray();
        Assert.Equal(["192.0.2.1:2", "192.0.2.1:10", "192.0.2.1:9"], Selected().Select(r => r.Endpoint));
        view.CustomSort = null;
        Assert.Equal([2, 9, 10], Selected().Select(r => int.Parse(r.Endpoint.Split(':')[1])));

        MainWindow.ReplaceResults(rows, index, incoming.Take(9).Reverse(), null);
        Assert.Equal(["192.0.2.1:9", "192.0.2.1:2"], Selected().Select(r => r.Endpoint));
        Assert.NotSame(first, index[first.Endpoint]);
        var profile = ScanProfile.FromArguments("wg", ["-a", WriteValidAccount()]);
        using var output = ParseProxies(profile.Export(Selected(), ConfigFormat.Mihomo));
        Assert.Equal([9, 2], output.RootElement.EnumerateArray().Select(p => p.GetProperty("peers")[0].GetProperty("port").GetInt32()));
        MainWindow.ReplaceResults(rows, index, [], null);
        MainWindow.ReplaceResults(rows, index, incoming, null);
        Assert.Empty(Selected());
    }

    [Theory]
    [InlineData("-through=192.0.2.1:500")]
    [InlineData("-gen-i1=dns")]
    [InlineData("-gen-junk")]
    public void MissingCapture_HidesAllConfigFormatsUntilProfileArrives(string option)
    {
        var profile = ScanProfile.FromArguments("awg", ["-a", WriteValidAccount(), option]);
        Assert.Empty(profile.Formats());
        Assert.Empty(profile.Formats(true));
        var saved = JsonSerializer.Deserialize<ScanProfile>(JsonSerializer.Serialize(profile))!;
        Assert.True(saved.AwaitingProfile);
        var ex = Assert.Throws<InvalidOperationException>(() => saved.Export("192.0.2.1:500", ConfigFormat.Native));
        Assert.Equal(Strings.Instance.ProfileNeeded, ex.Message);
        Assert.Equal(profile.Chain ? "Mihomo (.yaml)" : "Throne / Mihomo (.yaml)", profile.YamlLabel);
    }

    [Fact]
    public void SaveConfig_ReplacesOnlyAfterSuccessfulWriteAndCleansUpTemporaryFile()
    {
        var path = Path.Combine(_tempDir, "servers.yaml");
        CoreService.SaveConfig(path, "old");
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<IOException>(() => CoreService.SaveConfig(path, "new"));
        Assert.Equal("old", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_tempDir));
        CoreService.SaveConfig(path, "new");
        Assert.Equal("new", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_tempDir));
    }

    [Fact]
    public void ScanArguments_OnlyRemovesOutputFlagsAndKeepsValues()
    {
        var forwarded = new List<string>();
        var path = WriteValidAccount();
        var profile = ScanProfile.FromArguments("wg",
            ["scan", "-p", "awg31", "--json", "-conf", "json", "-o", "stream-json", "-a", path,
             "-exclude-node=FRA", "-stream-json=false", "-random-trailers=false"], "0.19.0", forwarded);
        Assert.Equal("awg31", profile.Proto);
        Assert.Equal("json", profile.ConfigPath);
        Assert.Equal("stream-json", profile.ReportPath);
        Assert.Equal("FRA", profile.ExcludedNodes);
        Assert.False(profile.Awg31.RandomTrailers);
        Assert.Equal(["scan", "-stream-json", "-p", "awg31", "-conf", "json", "-o", "stream-json",
            "-exclude-node=FRA", "-random-trailers=false", "-a", path], forwarded);
    }

    [Fact]
    public void Socks_UsesOuterAndInnerProtocolsAndTheirOptions()
    {
        var profile = ScanProfile.FromArguments("wg",
            ["--proto=awg31", "-through", "162.159.192.1:2408", "-inner-proto=wg",
             "-jc", "8", "-jmin", "12", "-jmax", "54", "-i1", "<r 12>", "-padding=20", "-speed"], "0.19.0");
        var args = new List<string>();
        profile.AppendSocksArgs(args, "162.159.192.2:500");
        Assert.Equal(["socks", "-e", "162.159.192.2:500", "-p", "awg31", "-P", "1080", "-a", profile.AccountPath,
            "-through", "162.159.192.1:2408", "-inner-proto", "wg", "-jc=8", "-jmin=12", "-jmax=54",
            "-i1=<r 12>", "-padding", "20", "-random-trailers"], args);
        args.Clear();
        ScanProfile.FromArguments("masque-h2", ["-masque-sni", "test.example", "-masque-attempts=3"])
            .AppendSocksArgs(args, "162.159.198.1:443");
        Assert.Contains("-masque-sni=test.example", args);
        Assert.Contains("-masque-attempts=3", args);
    }

    [Fact]
    public void GeneratedAwg_ReusesCapturedSettingsWithoutSavingKeys()
    {
        var profile = ScanProfile.FromArguments("awg31", ["-a", WriteValidAccount(), "-gen-junk", "-gen-i1=dns"], "0.19.0");
        const string endpoint = "162.159.192.7:500";
        Assert.Throws<InvalidOperationException>(() => profile.AppendSocksArgs(new List<string>(), endpoint));
        // warpscout v0.19.0 wgconf.go renderIface, with synthetic keys and I1.
        profile.ReadNative("""
            [Interface]
            Address = 172.16.0.5/32
            PrivateKey = fixture-private
            DNS = 1.1.1.1, 1.0.0.1
            Jc = 8
            Jmin = 12
            Jmax = 54
            I1 = <r 12><b 0xaabb>
            ContentPaddingAddition = 16-128
            RandomTrailers = on

            [Peer]
            PublicKey = fixture-public
            Endpoint = 162.159.192.1:2408
            AllowedIPs = 0.0.0.0/0
            PersistentKeepalive = 25
            """);
        var args = new List<string>();
        profile.AppendSocksArgs(args, endpoint);
        Assert.Contains("-jc=8", args);
        Assert.Contains("-i1=<r 12><b 0xaabb>", args);
        Assert.DoesNotContain("-gen-junk", args);
        var native = profile.Export(endpoint, ConfigFormat.Native);
        Assert.Contains("Endpoint = " + endpoint, native);
        Assert.Contains("PrivateKey = priv-key-wg", native);
        using var doc = JsonDocument.Parse(profile.Export(endpoint, ConfigFormat.Xray));
        Assert.Equal(8, doc.RootElement[0].GetProperty("settings").GetProperty("jc").GetInt32());
        var saved = JsonSerializer.Serialize(profile);
        Assert.DoesNotContain("fixture-private", saved);
        Assert.DoesNotContain("priv-key-wg", saved);
        Assert.DoesNotContain(endpoint, saved);
    }

    [Fact]
    public async Task EnsureAccount_DoesNotReplaceAnUnreadableAccount()
    {
        var path = WriteTempFile("existing.json", "incomplete");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CoreService.EnsureAccountAsync("missing.exe", path, CancellationToken.None));
        Assert.Equal(Strings.Instance.AccountMissingErr, error.Message);
        Assert.Equal("incomplete", File.ReadAllText(path));
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool CreateHardLink(string link, string existingFile, IntPtr securityAttributes);

    [Fact]
    public void ValidatePaths_RejectsHardLinkToAccount()
    {
        var path = WriteValidAccount();
        var alias = Path.Combine(_tempDir, "alias.conf");
        Assert.True(CreateHardLink(alias, path, IntPtr.Zero));
        Assert.Throws<InvalidOperationException>(() => CoreService.ValidatePaths(path, alias));
    }

    [Fact]
    public void ValidatePaths_RejectsConflictsBeforeAnyWrite()
    {
        var account = WriteValidAccount();
        var config = Path.Combine(_tempDir, "new.conf");
        var report = Path.Combine(_tempDir, "report.txt");
        CoreService.ValidatePaths(account, config, report);
        CoreService.ValidatePaths(account, Path.Combine(_tempDir, "new-dir", "result.conf"));
        Assert.Throws<InvalidOperationException>(() => CoreService.ValidatePaths(account, account));
        Assert.Throws<InvalidOperationException>(() => CoreService.ValidatePaths(account, config, account));
        Assert.Throws<InvalidOperationException>(() => CoreService.ValidatePaths(account, config, Path.Combine(_tempDir, ".", "NEW.conf")));
        Assert.Throws<InvalidOperationException>(() => CoreService.ValidatePaths(CoreService.SettingsPath));
        Assert.Throws<InvalidOperationException>(() => CoreService.ValidatePaths(account, CoreService.LastScanPath));
        Assert.Throws<InvalidOperationException>(() => CoreService.ValidatePaths(account, CoreService.ResolveAccountPath()));
        Assert.False(File.Exists(config));
        Assert.NotNull(CoreService.ReadAccount(account));
    }

    [Fact]
    public void GeneratedProfile_RejectsTruncatedOutput()
    {
        var profile = ScanProfile.FromArguments("awg", ["-gen-junk"]);
        Assert.Throws<InvalidOperationException>(() => profile.ReadNative("[Interface]\nPrivateKey = test\n"));
        Assert.Null(profile.Interfaces);
    }

    [Fact]
    public void ScanCompletion_LateWriteFailureKeepsServersAndReportsError()
    {
        var (save, error) = CoreService.ScanCompletion(true, false, 1, "failed to write config");
        Assert.True(save);
        Assert.Equal("failed to write config", error);
        Assert.False(CoreService.ScanCompletion(false, false, 1, "").Save);
        Assert.Null(CoreService.ScanCompletion(true, false, 0, "").Error);
        Assert.Null(CoreService.ScanCompletion(false, true, 1, "").Error);
    }

    [Fact]
    public void LegacyHistory_SnapshotsSettingsOnce()
    {
        var current = new Awg31Options { Padding = "5" };
        var profile = new SavedScan { Proto = "awg31" }.RestoreProfile(current);
        current.Padding = "42";
        Assert.True(profile.Legacy);
        Assert.Equal("5", profile.Awg31.Padding);
    }

    [Fact]
    public void ClientExport_WireGuardUsesSelectedPeerAndScanOptions()
    {
        var profile = ScanProfile.FromArguments("wg", ["--account=" + WriteValidAccount(), "-6", "-mtu", "1350"]);
        const string endpoint = "[2606:4700:d0::9]:2408";
        using var sing = JsonDocument.Parse(profile.Export(endpoint, ConfigFormat.SingBox));
        var entry = sing.RootElement[0];
        Assert.Equal("wireguard", entry.GetProperty("type").GetString());
        Assert.Equal("2606:4700:110::2/128", entry.GetProperty("address")[0].GetString());
        Assert.Equal(1350, entry.GetProperty("mtu").GetInt32());
        var peer = entry.GetProperty("peers")[0];
        Assert.Equal("2606:4700:d0::9", peer.GetProperty("address").GetString());
        Assert.Equal(2408, peer.GetProperty("port").GetInt32());
        Assert.Equal("::/0", peer.GetProperty("allowed_ips")[0].GetString());
        using var xray = JsonDocument.Parse(profile.Export(endpoint, ConfigFormat.Xray));
        var settings = xray.RootElement[0].GetProperty("settings");
        Assert.Equal(endpoint, settings.GetProperty("peers")[0].GetProperty("endpoint").GetString());
        Assert.Equal("priv-key-wg", settings.GetProperty("secretKey").GetString());
        Assert.Equal("2606:4700:4700::1111", settings.GetProperty("remoteDNS")[0].GetString());
        Assert.Throws<InvalidOperationException>(() => profile.Export("127.0.0.1:0", ConfigFormat.SingBox));
    }

    [Theory]
    [InlineData("masque", "h3")]
    [InlineData("masque-h2", "h2")]
    public void XrayMasque_UsesMasqueKeysAndAlpn(string proto, string alpn)
    {
        var profile = ScanProfile.FromArguments(proto, ["-a", WriteValidAccount(), "-masque-sni=test.example", "-no-dns"]);
        var json = profile.Export("162.159.198.1:443", ConfigFormat.Xray);
        Assert.DoesNotContain("masque-tok", json);
        Assert.DoesNotContain("priv-key-wg", json);
        using var doc = JsonDocument.Parse(json);
        var entry = doc.RootElement[0];
        Assert.False(entry.GetProperty("settings").TryGetProperty("remoteDNS", out _));
        var stream = entry.GetProperty("streamSettings");
        var tls = stream.GetProperty("tlsSettings");
        Assert.Equal(alpn, tls.GetProperty("alpn")[0].GetString());
        Assert.Equal("test.example", tls.GetProperty("serverName").GetString());
        Assert.Equal("masque-priv", stream.GetProperty("masqueSettings").GetProperty("warp").GetProperty("privateKey").GetString());
        Assert.DoesNotContain(ConfigFormat.SingBox, profile.Formats());
    }

    [Theory]
    [InlineData("awg", "0.19.0", false)]
    [InlineData("awg31", "0.17.0", false)]
    [InlineData("awg31", "0.19.0", true)]
    public void XrayAwg_PreservesCoreDefaults(string proto, string version, bool modern)
    {
        var profile = ScanProfile.FromArguments(proto, ["-a", WriteValidAccount(), "-jc=9", "-i1=none"], version);
        using var doc = JsonDocument.Parse(profile.Export("162.159.192.2:2408", ConfigFormat.Xray));
        var entry = doc.RootElement[0];
        Assert.Equal("amneziawg", entry.GetProperty("protocol").GetString());
        var s = entry.GetProperty("settings");
        Assert.Equal(9, s.GetProperty("jc").GetInt32());
        Assert.False(s.TryGetProperty("i1", out _));
        Assert.Equal("4", s.GetProperty("h4").GetString());
        Assert.Equal(0, s.GetProperty("s1").GetInt32());
        Assert.Equal(modern, s.GetProperty("randomTrailers").GetBoolean());
        Assert.Equal(modern, s.TryGetProperty("contentPaddingAddition", out var padding));
        if (modern) Assert.Equal("16-128", padding.GetString());
        Assert.Throws<InvalidOperationException>(() => profile.Export("162.159.192.2:2408", ConfigFormat.SingBox));
    }

    [Fact]
    public void Awg31_ExplicitOffOverridesNewDefaults()
    {
        var args = new List<string> { "-a", WriteValidAccount() };
        new Awg31Options { Padding = "0", DisableCookies = true }.AppendCliArgs(args);
        Assert.Contains("-random-trailers=false", args);
        var profile = ScanProfile.FromArguments("awg31", args.ToArray(), "v0.19.0");
        using var doc = JsonDocument.Parse(profile.Export("162.159.192.2:2408", ConfigFormat.Xray));
        var settings = doc.RootElement[0].GetProperty("settings");
        Assert.False(settings.GetProperty("randomTrailers").GetBoolean());
        Assert.True(settings.GetProperty("disableCookies").GetBoolean());
        Assert.Equal("0", settings.GetProperty("contentPaddingAddition").GetString());
    }

    [Fact]
    public void ClientExport_RejectsIncompatibleOptions()
    {
        Assert.Equal([ConfigFormat.Native], ScanProfile.FromArguments("wg", ["-table-off"]).Formats());
        Assert.DoesNotContain(ConfigFormat.SingBox, ScanProfile.FromArguments("wg", ["-dns=1.1.1.1"]).Formats());
        Assert.Empty(ScanProfile.FromArguments("wg", ["-through=x", "-inner-proto=awg"]).Formats());
    }

    [Fact]
    public void ClientExport_ChainRestoresKeysWithoutPersistingThem()
    {
        var path = WriteValidAccount();
        var account = CoreService.ReadAccount(path)!;
        account.Outer = new AccountData { PrivateKey = "outer-secret", PeerPublicKey = "outer-public" };
        File.WriteAllText(path, JsonSerializer.Serialize(account));
        var profile = ScanProfile.FromArguments("wg", ["-a", path, "-through=162.159.192.1:2408"]);
        // warpscout v0.19.0 wgconf.go renderIface, with synthetic keys.
        profile.ReadNative("""
            [Interface]
            Address = 172.16.0.5/32
            PrivateKey = fixture-private

            [Peer]
            PublicKey = fixture-public
            Endpoint = 162.159.192.1:2408
            AllowedIPs = 0.0.0.0/0
            PersistentKeepalive = 25

            [Interface]
            Address = 172.16.0.3/32
            PrivateKey = fixture-private
            DNS = 1.1.1.1, 1.0.0.1
            MTU = 1200

            [Peer]
            PublicKey = fixture-public
            Endpoint = 162.159.192.2:2408
            AllowedIPs = 0.0.0.0/0
            PersistentKeepalive = 25
            """);
        var saved = JsonSerializer.Serialize(profile);
        Assert.DoesNotContain("fixture-private", saved);
        Assert.DoesNotContain("fixture-public", saved);
        profile = JsonSerializer.Deserialize<ScanProfile>(saved)!;
        Assert.False(profile.AwaitingProfile);
        Assert.Contains(ConfigFormat.Mihomo, profile.Formats(true));
        const string selected = "162.159.192.3:500";
        using var sing = JsonDocument.Parse(profile.Export(selected, ConfigFormat.SingBox));
        var entries = sing.RootElement;
        Assert.Equal("outer-secret", entries[0].GetProperty("private_key").GetString());
        Assert.Equal("priv-key-wg", entries[1].GetProperty("private_key").GetString());
        Assert.Equal(500, entries[1].GetProperty("peers")[0].GetProperty("port").GetInt32());
        Assert.Equal("WG WARP OUTER", entries[1].GetProperty("detour").GetString());
        using var xray = JsonDocument.Parse(profile.Export(selected, ConfigFormat.Xray));
        var sockopt = xray.RootElement[1].GetProperty("streamSettings").GetProperty("sockopt");
        Assert.Equal("WG WARP OUTER", sockopt.GetProperty("dialerProxy").GetString());
        EndpointItem[] rows = [new() { Endpoint = selected }, new() { Endpoint = "192.0.2.9:500" }];
        foreach (var format in profile.Formats(true))
        {
            var output = profile.Export(rows, format);
            using var batch = format == ConfigFormat.Mihomo ? ParseProxies(output) : JsonDocument.Parse(output);
            Assert.Equal(3, batch.RootElement.GetArrayLength());
            var tag = batch.RootElement[0].GetProperty(format == ConfigFormat.Mihomo ? "name" : "tag").GetString();
            foreach (var inner in batch.RootElement.EnumerateArray().Skip(1))
            {
                var via = format switch
                {
                    ConfigFormat.Mihomo => inner.GetProperty("dialer-proxy"),
                    ConfigFormat.SingBox => inner.GetProperty("detour"),
                    _ => inner.GetProperty("streamSettings").GetProperty("sockopt").GetProperty("dialerProxy")
                };
                Assert.Equal(tag, via.GetString());
            }
        }
    }

    [Fact]
    public void CompareEndpoints_UsesDisplayedTunnelLatencyThenEndpointLatency()
    {
        var a = new EndpointItem { TunPingMs = 12.99, PingMs = 4 };
        var b = new EndpointItem { TunPingMs = 12.01, PingMs = 6 };
        Assert.True(MainWindow.CompareEndpoints(a, b) < 0);
        a.TunPingMs = 0.465;
        b.TunPingMs = 0.464;
        Assert.Equal(0.47, a.ShownPing);
        Assert.True(MainWindow.CompareEndpoints(a, b) > 0);
    }

    [Theory]
    [InlineData("162.159.192.1:2408", "162.159.192.1")]
    [InlineData("162.159.192.1", "162.159.192.1")]
    [InlineData("[2606:4700:d0::1]:2408", "2606:4700:d0::1")]
    [InlineData("2606:4700:d0::1", "2606:4700:d0::1")]
    public void ExtractHost_HandlesIpv4AndIpv6Endpoints(string endpoint, string expectedHost)
    {
        Assert.Equal(expectedHost, CoreService.ExtractHost(endpoint));
    }

    [Fact]
    public void ReadAccount_ReturnsNull_ForMissingMalformedOrIncompleteFiles()
    {
        var missingPath = Path.Combine(_tempDir, "does-not-exist.json");
        Assert.Null(CoreService.ReadAccount(missingPath));

        var malformedPath = WriteTempFile("malformed.json", "{not valid json");
        Assert.Null(CoreService.ReadAccount(malformedPath));

        var missingPrivKey = WriteTempFile("no-priv.json", """{"peer_public_key":"pub"}""");
        Assert.Null(CoreService.ReadAccount(missingPrivKey));

        var missingPeerKey = WriteTempFile("no-peer.json", """{"private_key":"priv"}""");
        Assert.Null(CoreService.ReadAccount(missingPeerKey));
    }

    [Fact]
    public void ReadAccount_ReturnsPopulatedAccount_WhenValid()
    {
        var accPath = WriteValidAccount(includeMasque: true);
        var acc = CoreService.ReadAccount(accPath);

        Assert.NotNull(acc);
        Assert.Equal("acc-123", acc.ID);
        Assert.Equal("priv-key-wg", acc.PrivateKey);
        Assert.Equal("peer-pub-wg", acc.PeerPublicKey);
        Assert.Equal("172.16.0.5", acc.IPv4);
        Assert.NotNull(acc.Masque);
        Assert.Equal("masque-id", acc.Masque.ID);
        Assert.Equal("masque-priv", acc.Masque.PrivateKey);
        Assert.Equal("masque-pub", acc.Masque.PeerPublicKey);
    }

    [Fact]
    public void ExportConfig_ThrowsWhenAccountMissing()
    {
        var missingPath = Path.Combine(_tempDir, "missing-acc.json");
        Assert.Throws<InvalidOperationException>(() =>
            CoreService.ExportConfig(missingPath, "162.159.192.1:2408", "wg"));
    }

    [Fact]
    public void ExportConfig_WireGuard_UsesFallbackIpv4AndOmitsAwgParams()
    {
        var accPath = WriteValidAccount(includeMasque: false, ipv4: "");
        var conf = CoreService.ExportConfig(accPath, "162.159.192.1:2408", "wg");

        Assert.Contains("[Interface]", conf);
        Assert.Contains("Address = 172.16.0.2/32", conf);
        Assert.Contains("PrivateKey = priv-key-wg", conf);
        Assert.Contains("DNS = 1.1.1.1, 1.0.0.1", conf);
        Assert.Contains("[Peer]", conf);
        Assert.Contains("PublicKey = peer-pub-wg", conf);
        Assert.Contains("Endpoint = 162.159.192.1:2408", conf);
        Assert.Contains("AllowedIPs = 0.0.0.0/0", conf);
        Assert.Contains("PersistentKeepalive = 25", conf);
        Assert.DoesNotContain("Jc =", conf);
        Assert.DoesNotContain("Jmin =", conf);
        Assert.DoesNotContain("Jmax =", conf);
        Assert.DoesNotContain("I1 =", conf);
    }

    [Fact]
    public void ExportConfig_AmneziaWg_IncludesAwgObfuscationParams()
    {
        var accPath = WriteValidAccount(includeMasque: false, ipv4: "172.16.0.9");
        var conf = CoreService.ExportConfig(accPath, "162.159.192.2:2408", "awg");

        Assert.Contains("Address = 172.16.0.9/32", conf);
        Assert.Contains("Jc = 6", conf);
        Assert.Contains("Jmin = 10", conf);
        Assert.Contains("Jmax = 50", conf);
        Assert.Contains("I1 = <r 2><b 0x858000010001000000000669636c6f756403636f6d0000010001c00c000100010000105a00044d583737>", conf);
    }

    [Fact]
    public void ExportConfig_Masque_ThrowsWhenMasqueMissing()
    {
        var accPath = WriteValidAccount(includeMasque: false);
        Assert.Throws<InvalidOperationException>(() =>
            CoreService.ExportConfig(accPath, "162.159.198.1:443", "masque"));
    }

    [Fact]
    public void ExportConfig_Masque_MapsIpv4AndIpv6EndpointsCorrectly()
    {
        var accPath = WriteValidAccount(includeMasque: true);

        var jsonV4 = CoreService.ExportConfig(accPath, "162.159.192.5:2408", "masque");
        using (var doc = JsonDocument.Parse(jsonV4))
        {
            var root = doc.RootElement;
            Assert.Equal("masque-priv", root.GetProperty("private_key").GetString());
            Assert.Equal("162.159.192.5", root.GetProperty("endpoint_v4").GetString());
            Assert.Equal("2606:4700:103::2", root.GetProperty("endpoint_v6").GetString());
            Assert.Equal("masque-pub", root.GetProperty("endpoint_pub_key").GetString());
            Assert.Equal("masque-id", root.GetProperty("id").GetString());
            Assert.Equal("masque-tok", root.GetProperty("access_token").GetString());
            Assert.False(root.TryGetProperty("endpoint_h2_v4", out _));
        }

        var jsonV6 = CoreService.ExportConfig(accPath, "[2606:4700:d0::1]:2408", "masque");
        using (var doc = JsonDocument.Parse(jsonV6))
        {
            var root = doc.RootElement;
            Assert.Equal("162.159.198.2", root.GetProperty("endpoint_v4").GetString());
            Assert.Equal("2606:4700:d0::1", root.GetProperty("endpoint_v6").GetString());
        }
    }

    [Fact]
    public void ExportConfig_MasqueH2_KeepsDefaultEndpointsAndSetsH2Field()
    {
        var accPath = WriteValidAccount(includeMasque: true);

        var jsonV4 = CoreService.ExportConfig(accPath, "162.159.192.5:443", "masque-h2");
        using (var doc = JsonDocument.Parse(jsonV4))
        {
            var root = doc.RootElement;
            Assert.Equal("162.159.198.2", root.GetProperty("endpoint_v4").GetString());
            Assert.Equal("2606:4700:103::2", root.GetProperty("endpoint_v6").GetString());
            Assert.Equal("162.159.192.5", root.GetProperty("endpoint_h2_v4").GetString());
            Assert.False(root.TryGetProperty("endpoint_h2_v6", out _));
        }

        var jsonV6 = CoreService.ExportConfig(accPath, "[2606:4700:d0::9]:443", "masque-h2");
        using (var doc = JsonDocument.Parse(jsonV6))
        {
            var root = doc.RootElement;
            Assert.Equal("162.159.198.2", root.GetProperty("endpoint_v4").GetString());
            Assert.Equal("2606:4700:103::2", root.GetProperty("endpoint_v6").GetString());
            Assert.Equal("2606:4700:d0::9", root.GetProperty("endpoint_h2_v6").GetString());
            Assert.False(root.TryGetProperty("endpoint_h2_v4", out _));
        }
    }

    [Fact]
    public void ResolveCorePath_ReturnsExplicitExistingPath_AndIgnoresMissingPath()
    {
        var fakeExe = WriteTempFile("warpscout-custom.exe", "stub");
        var settingsWithExisting = new AppSettings { CorePath = fakeExe };

        Assert.Equal(Path.GetFullPath(fakeExe), CoreService.ResolveCorePath(settingsWithExisting));

        var missingExe = Path.Combine(_tempDir, "non-existent-warpscout.exe");
        var resolved = CoreService.ResolveCorePath(new AppSettings { CorePath = missingExe });
        Assert.NotEqual(Path.GetFullPath(missingExe), resolved);
    }

    [Fact]
    public async Task MissingCoreBinary_GetCoreVersionReturnsEmpty_AndRegisterThrows()
    {
        var missingExe = Path.Combine(_tempDir, "missing-core.exe");
        var accPath = Path.Combine(_tempDir, "out-account.json");

        Assert.Equal("", await CoreService.GetCoreVersionAsync(""));
        Assert.Equal("", await CoreService.GetCoreVersionAsync(missingExe));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CoreService.RegisterAccountAsync("", accPath, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CoreService.RegisterAccountAsync(missingExe, accPath, CancellationToken.None));
    }

    // --- Models tests ---

    [Fact]
    public void AppSettings_DefaultsAndJsonRoundTrip()
    {
        var defaults = new AppSettings();
        Assert.Equal("", defaults.CorePath);
        Assert.Equal("", defaults.CoreRepo);
        Assert.Equal("ru", defaults.Language);
        Assert.True(defaults.ExcludeNodeEnabled);
        Assert.Equal("DME", defaults.ExcludedNode);
        Assert.False(defaults.MinimizeToTray);
        Assert.True(defaults.MinimizeToTrayWithProxy);
        Assert.False(defaults.WarnOnCloseWithProxy);
        Assert.Equal("", defaults.DefaultExitAction);
        Assert.Equal("-p awg -P -exclude-node DME", defaults.CustomScanFlags);

        var custom = new AppSettings
        {
            CorePath = @"C:\tools\warpscout.exe",
            CoreRepo = CoreService.CoreGithubRepo,
            Language = "en",
            ExcludeNodeEnabled = false,
            ExcludedNode = "FRA,AMS",
            MinimizeToTray = true,
            MinimizeToTrayWithProxy = false,
            WarnOnCloseWithProxy = true,
            DefaultExitAction = "exit",
            CustomScanFlags = "-p masque -P",
        };
        var roundTripped = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(custom));

        Assert.NotNull(roundTripped);
        Assert.Equal(custom.CorePath, roundTripped.CorePath);
        Assert.Equal(custom.CoreRepo, roundTripped.CoreRepo);
        Assert.Equal(custom.Language, roundTripped.Language);
        Assert.Equal(custom.ExcludeNodeEnabled, roundTripped.ExcludeNodeEnabled);
        Assert.Equal(custom.ExcludedNode, roundTripped.ExcludedNode);
        Assert.Equal(custom.MinimizeToTray, roundTripped.MinimizeToTray);
        Assert.Equal(custom.MinimizeToTrayWithProxy, roundTripped.MinimizeToTrayWithProxy);
        Assert.Equal(custom.WarnOnCloseWithProxy, roundTripped.WarnOnCloseWithProxy);
        Assert.Equal(custom.DefaultExitAction, roundTripped.DefaultExitAction);
        Assert.Equal(custom.CustomScanFlags, roundTripped.CustomScanFlags);

        var legacy = JsonSerializer.Deserialize<AppSettings>("""{"MinimizeToTray":false}""");
        Assert.NotNull(legacy);
        Assert.False(legacy.MinimizeToTray);
        Assert.True(legacy.MinimizeToTrayWithProxy);
    }

    [Fact]
    public void ScanStreamEvent_DeserializesNdjsonPayloads()
    {
        foreach (var phase in new[] { "ports", "tunnels", "speed" })
        {
            var progress = JsonSerializer.Deserialize<ScanStreamEvent>(
                $$"""{"event":"progress","phase":"{{phase}}","done":10,"total":100}""");
            Assert.NotNull(progress);
            Assert.Equal("progress", progress.Event);
            Assert.Equal(phase, progress.Phase);
            Assert.Equal(10, progress.Done);
            Assert.Equal(100, progress.Total);
        }

        var epEvent = JsonSerializer.Deserialize<ScanStreamEvent>(
            """{"event":"endpoint","endpoint":{"endpoint":"162.159.192.1:2408","ip":"162.159.192.1","port":2408,"seen_as":"US","node":"FRA","node_city":"Frankfurt","node_country":"DE","ping_ms":42.5,"tun_ping_ms":55.1,"loss_pct":12.5,"speed_mbps":123.4,"measured":true,"torn":false}}""");
        Assert.NotNull(epEvent);
        Assert.Equal("endpoint", epEvent.Event);
        Assert.NotNull(epEvent.Endpoint);
        Assert.Equal("162.159.192.1:2408", epEvent.Endpoint.Endpoint);
        Assert.Equal("US", epEvent.Endpoint.SeenAs);
        Assert.Equal("FRA", epEvent.Endpoint.Node);
        Assert.Equal("Frankfurt", epEvent.Endpoint.NodeCity);
        Assert.Equal("DE", epEvent.Endpoint.NodeCountry);
        Assert.Equal(42.5, epEvent.Endpoint.PingMs);
        Assert.Equal(55.1, epEvent.Endpoint.TunPingMs);
        Assert.Equal(12.5, epEvent.Endpoint.LossPct);
        Assert.Equal(123.4, epEvent.Endpoint.SpeedMbps);
        Assert.False(epEvent.Endpoint.Torn);

        var nullEpEvent = JsonSerializer.Deserialize<ScanStreamEvent>(
            """{"event":"endpoint","endpoint":{"endpoint":"162.159.192.2:2408","ip":"162.159.192.2","port":2408,"seen_as":null,"node":null,"node_city":null,"node_country":null,"ping_ms":null,"tun_ping_ms":null,"loss_pct":null,"speed_mbps":null,"measured":false,"torn":true}}""");
        Assert.NotNull(nullEpEvent?.Endpoint);
        Assert.Null(nullEpEvent.Endpoint.SeenAs);
        Assert.Null(nullEpEvent.Endpoint.Node);
        Assert.Null(nullEpEvent.Endpoint.NodeCity);
        Assert.Null(nullEpEvent.Endpoint.NodeCountry);
        Assert.Null(nullEpEvent.Endpoint.PingMs);
        Assert.Null(nullEpEvent.Endpoint.TunPingMs);
        Assert.Null(nullEpEvent.Endpoint.LossPct);
        Assert.Null(nullEpEvent.Endpoint.SpeedMbps);
        Assert.True(nullEpEvent.Endpoint.Torn);

        var done = JsonSerializer.Deserialize<ScanStreamEvent>(
            """{"event":"done","result":{"$schema":"https://raw.githubusercontent.com/vernette/warpscout/master/schema/warpscout-v1.schema.json","version":1,"proto":"awg","total":10,"working_count":1,"best":"162.159.192.1:2408","picks":[{"endpoint":"162.159.192.1:2408","ip":"162.159.192.1","port":2408,"seen_as":"US","node":"FRA","node_city":"Frankfurt","node_country":"DE","ping_ms":40,"tun_ping_ms":null,"loss_pct":null,"speed_mbps":null,"measured":false,"torn":false}],"working":[{"endpoint":"162.159.192.1:2408","ip":"162.159.192.1","port":2408,"seen_as":"US","node":"FRA","node_city":"Frankfurt","node_country":"DE","ping_ms":40,"tun_ping_ms":null,"loss_pct":null,"speed_mbps":null,"measured":false,"torn":false}],"torn":[]}}""");
        Assert.NotNull(done?.Result);
        Assert.Equal("done", done.Event);
        Assert.Equal("awg", done.Result.Proto);
        Assert.Equal(1, done.Result.WorkingCount);
        Assert.Equal("162.159.192.1:2408", done.Result.Best);
        Assert.NotNull(done.Result.Working);
        Assert.Single(done.Result.Working);
        Assert.Equal("FRA", done.Result.Working[0].Node);

        var zeroDone = JsonSerializer.Deserialize<ScanStreamEvent>(
            """{"event":"done","result":{"$schema":"https://raw.githubusercontent.com/vernette/warpscout/master/schema/warpscout-v1.schema.json","version":1,"proto":"awg","total":10,"working_count":0,"best":null,"picks":[],"working":[],"torn":[{"endpoint":"162.159.192.9:2408","ip":"162.159.192.9","port":2408,"seen_as":null,"node":null,"node_city":null,"node_country":null,"ping_ms":null,"tun_ping_ms":null,"loss_pct":100,"speed_mbps":null,"measured":true,"torn":true}]}}""");
        Assert.NotNull(zeroDone?.Result);
        Assert.Equal(0, zeroDone.Result.WorkingCount);
        Assert.Null(zeroDone.Result.Best);
        Assert.NotNull(zeroDone.Result.Working);
        Assert.Empty(zeroDone.Result.Working);
        Assert.NotNull(zeroDone.Result.Torn);
        Assert.Single(zeroDone.Result.Torn);
        Assert.True(zeroDone.Result.Torn[0].Torn);

        var err = JsonSerializer.Deserialize<ScanStreamEvent>(
            """{"event":"error","error":"network unreachable"}""");
        Assert.NotNull(err);
        Assert.Equal("error", err.Event);
        Assert.Equal("network unreachable", err.Error);
    }

    [Fact]
    public void EndpointItem_ComputedPropertiesAndFallbacks()
    {
        var prevCulture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            Strings.Instance.SetLanguage("en");
            var empty = new EndpointItem();
            Assert.Equal(9999, empty.EffectivePingMs);
            Assert.Equal("CF", empty.CountryBadge);
            Assert.Equal("Cloudflare", empty.DisplayLocation);
            Assert.Equal("—", empty.DisplayNode);
            Assert.Equal("—", empty.DisplayPing);
            Assert.Equal("—", empty.DisplayLoss);
            Assert.Equal("—", empty.DisplaySpeed);
            Assert.Equal(Strings.Instance.RowProxyStart, empty.ProxyButtonText);

            var withLocation = new EndpointItem
            {
                Endpoint = "162.159.192.1:2408",
                Country = "NL",
                Location = "Amsterdam, NL",
                Node = "AMS",
                PingMs = 64.4,
                Loss = 0,
                SpeedMbps = 85.24,
                IsProxied = true,
            };
            Assert.Equal(64.4, withLocation.EffectivePingMs);
            Assert.Equal("NL", withLocation.CountryBadge);
            Assert.Equal("Amsterdam, NL", withLocation.DisplayLocation);
            Assert.Equal("AMS", withLocation.DisplayNode);
            Assert.Equal("64 ms", withLocation.DisplayPing);
            Assert.Equal("0%", withLocation.DisplayLoss);
            withLocation.Loss = 2.6;
            Assert.Equal("3%", withLocation.DisplayLoss);
            Assert.Equal("85.2 Mbps", withLocation.DisplaySpeed);
            Assert.Equal(Strings.Instance.RowProxyActive, withLocation.ProxyButtonText);

            withLocation.City = "Schiphol";
            withLocation.TunPingMs = 71.8;
            Assert.Equal(71.8, withLocation.EffectivePingMs);
            Assert.Equal("Schiphol", withLocation.DisplayLocation);
            Assert.Equal("71 ms", withLocation.DisplayPing);
        }
        finally
        {
            CultureInfo.CurrentCulture = prevCulture;
        }
    }

    [Theory]
    [InlineData(50, 0, 52, 211, 153)]
    [InlineData(79.9, 0, 52, 211, 153)]
    [InlineData(80, 0, 251, 191, 36)]
    [InlineData(149.9, 0, 251, 191, 36)]
    [InlineData(150, 0, 248, 113, 113)]
    [InlineData(40, 120, 251, 191, 36)]
    [InlineData(0, 0, 248, 113, 113)]
    public void EndpointItem_PingBrushMatchesLatencyThresholds(
        double pingMs, double tunPingMs, byte r, byte g, byte b)
    {
        var item = new EndpointItem { PingMs = pingMs, TunPingMs = tunPingMs };
        var brush = Assert.IsType<SolidColorBrush>(item.PingBrush);
        Assert.Equal(System.Windows.Media.Color.FromRgb(r, g, b), brush.Color);
    }

    [Fact]
    public void EndpointItem_RaisesPropertyChangedOnUpdatesAndRefreshLocale()
    {
        var item = new EndpointItem();
        var changed = new List<string?>();
        item.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        item.PingMs = 45;
        Assert.Contains(nameof(EndpointItem.DisplayPing), changed);
        Assert.Contains(nameof(EndpointItem.PingBrush), changed);

        changed.Clear();
        item.TunPingMs = 60;
        Assert.Contains(nameof(EndpointItem.DisplayPing), changed);
        Assert.Contains(nameof(EndpointItem.PingBrush), changed);

        changed.Clear();
        item.Loss = 1;
        Assert.Equal([nameof(EndpointItem.DisplayLoss)], changed);

        changed.Clear();
        item.SpeedMbps = 10;
        Assert.Equal([nameof(EndpointItem.DisplaySpeed)], changed);

        changed.Clear();
        item.IsBest = true;
        Assert.Equal([nameof(EndpointItem.IsBest)], changed);

        changed.Clear();
        item.IsProxied = true;
        Assert.Contains(nameof(EndpointItem.IsProxied), changed);
        Assert.Contains(nameof(EndpointItem.ProxyButtonText), changed);

        changed.Clear();
        item.RefreshLocale();
        Assert.Equal(
            [nameof(EndpointItem.DisplayPing), nameof(EndpointItem.DisplaySpeed), nameof(EndpointItem.ProxyButtonText)],
            changed);
    }

    // --- Strings tests ---

    [Fact]
    public void Strings_SetLanguageSwitchesLocaleAndRaisesPropertyChangedOnlyOnChange()
    {
        var s = Strings.Instance;
        s.SetLanguage("ru");

        var events = new List<string?>();
        void Handler(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => events.Add(e.PropertyName);
        s.PropertyChanged += Handler;
        try
        {
            s.SetLanguage("ru");
            Assert.Empty(events);

            s.SetLanguage("en");
            Assert.Single(events);
            Assert.Equal(string.Empty, events[0]);
            Assert.True(s.IsEnglish);
            Assert.Equal("Scanner", s.NavScanner);
            Assert.Equal("ms", s.UnitMs);
            Assert.Equal("Mbps", s.UnitMbps);
            Assert.Equal("Active", s.RowProxyActive);
            Assert.Equal("v1.0 · Ready", s.StatusPillReady("v1.0"));
            Assert.Equal("Best server · DE Frankfurt (FRA)", s.BestServerTitle("DE", "Frankfurt", "FRA"));
            Assert.Equal("On", s.ToggleOn);
            Assert.Equal("Off", s.ToggleOff);
            Assert.Equal("AWG 3.1 options (3)", s.HeroAwg31Configured(3));

            s.SetLanguage("EN");
            Assert.Single(events);

            s.SetLanguage("ru");
            Assert.Equal(2, events.Count);
            Assert.False(s.IsEnglish);
            Assert.Equal("Сканер", s.NavScanner);
            Assert.Equal("мс", s.UnitMs);
            Assert.Equal("Мбит/с", s.UnitMbps);
            Assert.Equal("Активен", s.RowProxyActive);
            Assert.Equal("Вкл.", s.ToggleOn);
            Assert.Equal("Откл.", s.ToggleOff);
            Assert.Equal("параметры AWG 3.1 (3)", s.HeroAwg31Configured(3));
            Assert.Equal("v1.0 · Готов", s.StatusPillReady("v1.0"));
        }
        finally
        {
            s.PropertyChanged -= Handler;
        }
    }

    // --- MainWindow CLI & filter parsing tests ---

    [Fact]
    public void ParseExcludedNodes_SplitsNormalizesAndDeduplicates()
    {
        Assert.Equal(["DME", "FRA", "AMS"], MainWindow.ParseExcludedNodes("dme, fra; ams DME"));
        Assert.Empty(MainWindow.ParseExcludedNodes(null));
        Assert.Empty(MainWindow.ParseExcludedNodes(""));
        Assert.Empty(MainWindow.ParseExcludedNodes(" , ;  "));
    }

    [Fact]
    public void SplitCliArgs_HandlesFlagsQuotesAndWhitespace()
    {
        Assert.Equal(
            ["-p", "awg", "-P", "-exclude-node", "DME"],
            MainWindow.SplitCliArgs("-p awg -P -exclude-node DME"));

        Assert.Equal(
            ["-a", @"C:\My Folder\acc.json", "-exclude-node", "DME, FRA", "-jt", "20"],
            MainWindow.SplitCliArgs("""-a "C:\My Folder\acc.json" -exclude-node 'DME, FRA' -jt 20"""));

        Assert.Empty(MainWindow.SplitCliArgs(null));
        Assert.Empty(MainWindow.SplitCliArgs(""));
        Assert.Empty(MainWindow.SplitCliArgs("   \t  "));
    }

    // --- Last scan persistence & localization tests ---

    [Fact]
    public void LastScan_SaveAndLoadRoundTrip_AndHandlesInvalidFiles()
    {
        var missingPath = Path.Combine(_tempDir, "missing-scan.json");
        Assert.Null(CoreService.LoadLastScan(missingPath));

        var malformedPath = WriteTempFile("bad-scan.json", "{invalid");
        Assert.Null(CoreService.LoadLastScan(malformedPath));

        var emptyEndpointsPath = WriteTempFile("empty-scan.json", """{"ScannedAt":"2026-11-21T10:00:00+00:00","Proto":"awg","Endpoints":[]}""");
        Assert.Null(CoreService.LoadLastScan(emptyEndpointsPath));

        var scanPath = Path.Combine(_tempDir, "nested", "last-scan.json");
        var scannedAt = new DateTimeOffset(2026, 11, 21, 14, 5, 0, TimeSpan.FromHours(5));
        var scan = new SavedScan
        {
            ScannedAt = scannedAt,
            Proto = "masque",
            BestEndpoint = "162.159.198.2:443",
            Endpoints =
            [
                new SavedEndpoint
                {
                    Endpoint = "162.159.198.1:443",
                    Node = "FRA",
                    Country = "DE",
                    City = "Frankfurt",
                    Location = "Frankfurt, DE",
                    PingMs = 38.5,
                    TunPingMs = 44.2,
                    Loss = 0.0,
                    SpeedMbps = 95.4,
                },
                new SavedEndpoint { Endpoint = "   ", Node = "BAD" },
                new SavedEndpoint
                {
                    Endpoint = "162.159.198.2:443",
                    Node = "AMS",
                    Country = "NL",
                    City = "Amsterdam",
                    Location = "Amsterdam, NL",
                    PingMs = 41.0,
                    TunPingMs = 43.0,
                    Loss = null,
                    SpeedMbps = 120.8,
                },
            ],
        };

        CoreService.SaveLastScan(scan, scanPath);

        Assert.True(File.Exists(scanPath));
        Assert.False(File.Exists(scanPath + ".tmp"));

        var loaded = CoreService.LoadLastScan(scanPath);
        Assert.NotNull(loaded);
        Assert.Equal(scannedAt, loaded.ScannedAt);
        Assert.Equal("masque", loaded.Proto);
        Assert.Equal("162.159.198.2:443", loaded.BestEndpoint);
        Assert.Equal(2, loaded.Endpoints.Count);

        var first = loaded.Endpoints[0];
        Assert.Equal("162.159.198.1:443", first.Endpoint);
        Assert.Equal("FRA", first.Node);
        Assert.Equal("DE", first.Country);
        Assert.Equal("Frankfurt", first.City);
        Assert.Equal("Frankfurt, DE", first.Location);
        Assert.Equal(38.5, first.PingMs);
        Assert.Equal(44.2, first.TunPingMs);
        Assert.Equal(0.0, first.Loss);
        Assert.Equal(95.4, first.SpeedMbps);

        Assert.Equal("162.159.198.2:443", loaded.Endpoints[1].Endpoint);
        Assert.Null(loaded.Endpoints[1].Loss);
    }

    [Fact]
    public void Strings_LastScanTime_FormatsLocalizedDateAndTime()
    {
        var localOffset = TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 11, 21, 14, 5, 0));
        var otherOffset = localOffset == TimeSpan.Zero ? TimeSpan.FromHours(3) : TimeSpan.Zero;
        var timestamp = new DateTimeOffset(2026, 11, 21, 14, 5, 0, localOffset).ToOffset(otherOffset);

        Strings.Instance.SetLanguage("ru");
        Assert.Equal("Сканирование: 21.11.2026 14:05", Strings.Instance.LastScanTime(timestamp));

        Strings.Instance.SetLanguage("en");
        Assert.Equal("Scanned: 2026-11-21 14:05", Strings.Instance.LastScanTime(timestamp));
    }

    [Fact]
    public void EndpointItem_DisplaySpeed_UsesLocaleDecimalSeparator()
    {
        var prevLang = Strings.Instance.IsEnglish ? "en" : "ru";
        try
        {
            var item = new EndpointItem { SpeedMbps = 248.4 };

            Strings.Instance.SetLanguage("en");
            Assert.Equal("248.4 Mbps", item.DisplaySpeed);

            Strings.Instance.SetLanguage("ru");
            Assert.Equal("248,4 Мбит/с", item.DisplaySpeed);

            item.SpeedMbps = 0;
            Assert.Equal("—", item.DisplaySpeed);
        }
        finally
        {
            Strings.Instance.SetLanguage(prevLang);
        }
    }

    [Fact]
    public void GithubCorner_RepoUrlAndLocalizedStringsMatchRequirements()
    {
        Assert.Equal("https://github.com/HattabbI4/warpscout-gui", MainWindow.GithubRepoUrl);

        Strings.Instance.SetLanguage("ru");
        Assert.Equal("Поставить звезду", Strings.Instance.GithubStarText);

        Strings.Instance.SetLanguage("en");
        Assert.Equal("Star on GitHub", Strings.Instance.GithubStarText);
    }

    [Fact]
    public void ResolveCloseAction_MatchesDefaultProxyAndSettingsMatrix()
    {
        var defaults = new AppSettings();
        Assert.Equal(CloseAction.Exit, MainWindow.ResolveCloseAction(defaults, proxyActive: false));
        Assert.Equal(CloseAction.MinimizeToTray, MainWindow.ResolveCloseAction(defaults, proxyActive: true));

        var noProxyTray = new AppSettings
        {
            MinimizeToTray = false,
            MinimizeToTrayWithProxy = false,
            WarnOnCloseWithProxy = false,
        };
        Assert.Equal(CloseAction.Exit, MainWindow.ResolveCloseAction(noProxyTray, proxyActive: false));
        Assert.Equal(CloseAction.Exit, MainWindow.ResolveCloseAction(noProxyTray, proxyActive: true));

        var alwaysTray = new AppSettings
        {
            MinimizeToTray = true,
            MinimizeToTrayWithProxy = false,
            WarnOnCloseWithProxy = false,
        };
        Assert.Equal(CloseAction.MinimizeToTray, MainWindow.ResolveCloseAction(alwaysTray, proxyActive: false));
        Assert.Equal(CloseAction.MinimizeToTray, MainWindow.ResolveCloseAction(alwaysTray, proxyActive: true));

        var warnOnProxy = new AppSettings
        {
            MinimizeToTray = false,
            MinimizeToTrayWithProxy = true,
            WarnOnCloseWithProxy = true,
        };
        Assert.Equal(CloseAction.Exit, MainWindow.ResolveCloseAction(warnOnProxy, proxyActive: false));
        Assert.Equal(CloseAction.Prompt, MainWindow.ResolveCloseAction(warnOnProxy, proxyActive: true));
    }

    [Fact]
    public void Strings_TrayMinimizeAndNotificationStringsAreLocalized()
    {
        var s = Strings.Instance;

        s.SetLanguage("ru");
        var ruOption = s.TrayMinimizeOption;
        var ruTitle = s.TrayMinimizedTitle;
        var ruBody = s.TrayMinimizedBody;
        var ruProxyBody = s.TrayMinimizedProxyBody;
        Assert.False(string.IsNullOrWhiteSpace(ruOption));
        Assert.False(string.IsNullOrWhiteSpace(ruTitle));
        Assert.False(string.IsNullOrWhiteSpace(ruBody));
        Assert.False(string.IsNullOrWhiteSpace(ruProxyBody));

        s.SetLanguage("en");
        Assert.False(string.IsNullOrWhiteSpace(s.TrayMinimizeOption));
        Assert.False(string.IsNullOrWhiteSpace(s.TrayMinimizedTitle));
        Assert.False(string.IsNullOrWhiteSpace(s.TrayMinimizedBody));
        Assert.False(string.IsNullOrWhiteSpace(s.TrayMinimizedProxyBody));
        Assert.NotEqual(ruOption, s.TrayMinimizeOption);
        Assert.NotEqual(ruTitle, s.TrayMinimizedTitle);
        Assert.NotEqual(ruBody, s.TrayMinimizedBody);
        Assert.NotEqual(ruProxyBody, s.TrayMinimizedProxyBody);
    }

    [Fact]
    public void LoadSettings_MigratesLegacySettingsOnceAndPreservesPostMigrationChoices()
    {
        var settingsPath = Path.Combine(_tempDir, "legacy-settings.json");
        File.WriteAllText(settingsPath, """
            {
              "CorePath": "C:\\tools\\warpscout.exe",
              "Language": "en",
              "ExcludeNodeEnabled": true,
              "ExcludedNode": "DME",
              "MinimizeToTray": true,
              "WarnOnCloseWithProxy": true,
              "DefaultExitAction": ""
            }
            """);

        var migrated = CoreService.LoadSettings(settingsPath);
        Assert.Equal(AppSettings.CurrentSettingsVersion, migrated.SettingsVersion);
        Assert.Equal("en", migrated.Language);
        Assert.Equal(@"C:\tools\warpscout.exe", migrated.CorePath);
        Assert.False(migrated.MinimizeToTray);
        Assert.True(migrated.MinimizeToTrayWithProxy);
        Assert.False(migrated.WarnOnCloseWithProxy);

        var persisted = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(settingsPath));
        Assert.NotNull(persisted);
        Assert.Equal(AppSettings.CurrentSettingsVersion, persisted.SettingsVersion);

        // Choices made after migration must be preserved across reloads.
        migrated.MinimizeToTray = true;
        CoreService.SaveSettings(migrated, settingsPath);
        var reloaded = CoreService.LoadSettings(settingsPath);
        Assert.True(reloaded.MinimizeToTray);
        Assert.Equal(AppSettings.CurrentSettingsVersion, reloaded.SettingsVersion);

        // Legacy settings where the user explicitly chose "exit" keep both tray options off.
        var exitPath = Path.Combine(_tempDir, "legacy-exit-settings.json");
        File.WriteAllText(exitPath, """
            {
              "MinimizeToTray": true,
              "WarnOnCloseWithProxy": false,
              "DefaultExitAction": "exit"
            }
            """);
        var migratedExit = CoreService.LoadSettings(exitPath);
        Assert.Equal(AppSettings.CurrentSettingsVersion, migratedExit.SettingsVersion);
        Assert.False(migratedExit.MinimizeToTray);
        Assert.False(migratedExit.MinimizeToTrayWithProxy);
        Assert.False(migratedExit.WarnOnCloseWithProxy);
    }

    [Fact]
    public void NotifyIconDataSize_MatchesWin32StructLayout()
    {
        Assert.Equal(IntPtr.Size == 8 ? 976 : 956, MainWindow.NotifyIconDataSize);
    }

    [Fact]
    public void CoreService_TargetsUpstreamRepoAndDetectsAutoUpgrade()
    {
        Assert.Equal("vernette/warpscout", CoreService.CoreGithubRepo);
        Assert.Equal("https://api.github.com/repos/vernette/warpscout/releases/latest", CoreService.GithubLatestApi);

        Assert.True(CoreService.ShouldAutoUpgradeCore("", new AppSettings()));
        Assert.True(CoreService.ShouldAutoUpgradeCore(CoreService.DefaultDownloadedCorePath, new AppSettings { CoreRepo = "" }));
        Assert.False(CoreService.ShouldAutoUpgradeCore(CoreService.DefaultDownloadedCorePath, new AppSettings { CoreRepo = "vernette/warpscout" }));
        Assert.False(CoreService.ShouldAutoUpgradeCore(@"C:\custom\warpscout.exe", new AppSettings { CoreRepo = "" }));
    }

    [Fact]
    public void EndpointItem_FromScanEndpoint_MapsFullAndNullFields()
    {
        var full = EndpointItem.FromScanEndpoint(new ScanEndpoint
        {
            Endpoint = "162.159.192.1:2408",
            SeenAs = "NL",
            Node = "AMS",
            NodeCity = "Amsterdam",
            NodeCountry = "NL",
            PingMs = 35.4,
            TunPingMs = 41.2,
            LossPct = 5.0,
            SpeedMbps = 98.7,
        }, isProxied: true);
        Assert.Equal("162.159.192.1:2408", full.Endpoint);
        Assert.Equal("AMS", full.Node);
        Assert.Equal("NL", full.Country);
        Assert.Equal("Amsterdam", full.City);
        Assert.Equal("NL", full.Location);
        Assert.Equal(35.4, full.PingMs);
        Assert.Equal(41.2, full.TunPingMs);
        Assert.Equal(5.0, full.Loss);
        Assert.Equal(98.7, full.SpeedMbps);
        Assert.True(full.IsProxied);

        var sparse = EndpointItem.FromScanEndpoint(new ScanEndpoint { Endpoint = "162.159.192.2:2408" });
        Assert.Equal("", sparse.Node);
        Assert.Equal("", sparse.Country);
        Assert.Equal("", sparse.City);
        Assert.Equal("", sparse.Location);
        Assert.Equal(0, sparse.PingMs);
        Assert.Equal(0, sparse.TunPingMs);
        Assert.Null(sparse.Loss);
        Assert.Equal(0, sparse.SpeedMbps);
        Assert.False(sparse.IsProxied);
    }

    [Fact]
    public void CompareEndpoints_OrdersByLossThenEffectivePing()
    {
        var lowLossHighPing = new EndpointItem { Endpoint = "a", Loss = 0, TunPingMs = 120 };
        var higherLossLowPing = new EndpointItem { Endpoint = "b", Loss = 10, TunPingMs = 20 };
        var nullLossMediumPing = new EndpointItem { Endpoint = "c", Loss = null, PingMs = 60 };

        Assert.True(MainWindow.CompareEndpoints(lowLossHighPing, higherLossLowPing) < 0);
        Assert.True(MainWindow.CompareEndpoints(nullLossMediumPing, lowLossHighPing) < 0);
        Assert.True(MainWindow.CompareEndpoints(nullLossMediumPing, higherLossLowPing) < 0);
    }

    [Fact]
    public void Strings_V1StreamAndLogHelpers_FormatCleanly()
    {
        var s = Strings.Instance;
        s.SetLanguage("en");
        Assert.False(string.IsNullOrWhiteSpace(s.PhasePorts));
        Assert.False(string.IsNullOrWhiteSpace(s.PhaseTunnels));
        Assert.Equal("~ TORN 162.159.192.1:2408 (FRA)", s.LogEndpointTorn("162.159.192.1:2408", "FRA"));
        Assert.Equal("+ FOUND 162.159.192.1:2408 | — | ping=— tun=— loss=—", s.LogEndpointFound("162.159.192.1:2408", "", "", "—", null, null, null, ""));
        Assert.Equal("+ FOUND 162.159.192.1:2408 | DE Frankfurt (FRA) | ping=40ms tun=50ms loss=10%", s.LogEndpointFound("162.159.192.1:2408", "DE", "Frankfurt", "FRA", 40, 50, 10, ""));
        Assert.Equal("Done: 5 working servers, torn: 2, best: 162.159.192.1:2408", s.LogScanDone(5, "162.159.192.1:2408", 2));
        Assert.Equal("Done: 5 working servers, best: 162.159.192.1:2408", s.LogScanDone(5, "162.159.192.1:2408"));
    }

    // --- AmneziaWG 3.1 tests ---

    [Fact]
    public void ExportConfig_AmneziaWg31_IncludesBaseAnd31ParamsAndValidatesRanges()
    {
        var accPath = WriteValidAccount(includeMasque: false, ipv4: "172.16.0.12");

        var defaultConf = CoreService.ExportConfig(accPath, "162.159.192.3:2408", "awg31", new Awg31Options());
        Assert.Contains("Jc = 6", defaultConf);
        Assert.Contains("Jmin = 10", defaultConf);
        Assert.Contains("Jmax = 50", defaultConf);
        Assert.Contains("I1 = <r 2>", defaultConf);
        Assert.DoesNotContain("ContentPaddingAddition", defaultConf);
        Assert.DoesNotContain("DisableCookies", defaultConf);
        Assert.DoesNotContain("RandomTrailers", defaultConf);

        var opts = new Awg31Options
        {
            Padding = "16-128",
            RekeyAfter = "120",
            RekeyTimeout = "5",
            RejectAfter = "180",
            KeepaliveTimeout = "10",
            MaxHandshakes = "18",
            DisableCookies = true,
            RandomTrailers = true,
        };
        var fullConf = CoreService.ExportConfig(accPath, "162.159.192.3:2408", "awg31", opts);
        Assert.Contains("Jc = 6", fullConf);
        Assert.Contains("ContentPaddingAddition = 16-128", fullConf);
        Assert.Contains("RekeyAfterTime = 120", fullConf);
        Assert.Contains("RekeyTimeout = 5", fullConf);
        Assert.Contains("RejectAfterTime = 180", fullConf);
        Assert.Contains("KeepaliveTimeout = 10", fullConf);
        Assert.Contains("MaxHandshakeAttempts = 18", fullConf);
        Assert.Contains("DisableCookies = on", fullConf);
        Assert.Contains("RandomTrailers = on", fullConf);
        Assert.DoesNotContain("= true", fullConf);

        var invalidOpts = new Awg31Options { Padding = "128-16" };
        Assert.Throws<InvalidOperationException>(() =>
            CoreService.ExportConfig(accPath, "162.159.192.3:2408", "awg31", invalidOpts));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("0", true)]
    [InlineData("64", true)]
    [InlineData(" 16-128 ", true)]
    [InlineData("50-50", true)]
    [InlineData("128-16", false)]
    [InlineData("-1", false)]
    [InlineData("abc", false)]
    [InlineData("10-", false)]
    [InlineData("-10", false)]
    [InlineData("1-2-3", false)]
    [InlineData("10 - 20", false)]
    public void Awg31Options_IsValidRange_ValidatesSingleAndRangeFormats(string? raw, bool expected)
    {
        Assert.Equal(expected, Awg31Options.IsValidRange(raw));
    }

    [Fact]
    public void Awg31Options_FindInvalidAppendCliFormatSummaryAndParseRoundTrip()
    {
        var valid = new Awg31Options
        {
            Padding = " 16-128 ",
            RekeyAfter = "120",
            KeepaliveTimeout = "10-20",
            RandomTrailers = true,
            DisableCookies = true,
        };
        Assert.Null(valid.FindFirstInvalidRange());

        var cli = new List<string>();
        valid.AppendCliArgs(cli);
        Assert.Equal(
            ["-padding", "16-128", "-rekey-after", "120", "-keepalive-timeout", "10-20", "-disable-cookies", "-random-trailers"],
            cli);

        var summary = valid.FormatSummaryParts();
        Assert.Equal(
            ["padding 16-128", "rekey-after 120", "keepalive-timeout 10-20", "random-trailers", "disable-cookies"],
            summary);

        var parsed = ScanProfile.FromArguments("wg",
            ["scan", "-p", "awg31", "--padding=16-128", "-rekey-after", "120", "-rekey-timeout=5", "-reject-after", "180", "--keepalive-timeout", "10-20", "-max-handshakes", "18", "-disable-cookies", "-random-trailers=1", "-random-trailers=false"]).Awg31;
        Assert.Equal("16-128", parsed.Padding);
        Assert.Equal("120", parsed.RekeyAfter);
        Assert.Equal("5", parsed.RekeyTimeout);
        Assert.Equal("180", parsed.RejectAfter);
        Assert.Equal("10-20", parsed.KeepaliveTimeout);
        Assert.Equal("18", parsed.MaxHandshakes);
        Assert.True(parsed.DisableCookies);
        Assert.False(parsed.RandomTrailers);

        Assert.Throws<InvalidOperationException>(() => ScanProfile.FromArguments("awg31", ["-padding"]));

        var bad = new Awg31Options { Padding = "16-64", RejectAfter = " 200-100 " };
        var err = bad.FindFirstInvalidRange();
        Assert.NotNull(err);
        Assert.Equal("-reject-after", err.Value.Flag);
        Assert.Equal("200-100", err.Value.Value);
    }

    [Fact]
    public void AppSettings_RoundTripsAwg31OptionsAndDefaultsNull()
    {
        var settingsPath = Path.Combine(_tempDir, "awg31-settings.json");
        File.WriteAllText(settingsPath, """{"SettingsVersion":2,"Awg31":null}""");
        var loadedSettings = CoreService.LoadSettings(settingsPath);
        Assert.NotNull(loadedSettings.Awg31);

        loadedSettings.Awg31.Padding = "16-128";
        loadedSettings.Awg31.RekeyAfter = "120";
        loadedSettings.Awg31.RandomTrailers = true;
        CoreService.SaveSettings(loadedSettings, settingsPath);

        var reloaded = CoreService.LoadSettings(settingsPath);
        Assert.Equal("16-128", reloaded.Awg31.Padding);
        Assert.Equal("120", reloaded.Awg31.RekeyAfter);
        Assert.True(reloaded.Awg31.RandomTrailers);
        Assert.False(reloaded.Awg31.DisableCookies);
    }

    [Fact]
    public void ShouldAutoUpgradeCore_UpgradesDefaultCoreBelow0190_AndPreservesCustomOrCurrent()
    {
        var upstreamSettings = new AppSettings { CoreRepo = CoreService.CoreGithubRepo };

        Assert.True(CoreService.ShouldAutoUpgradeCore(CoreService.DefaultDownloadedCorePath, upstreamSettings, "v0.16.1"));
        Assert.True(CoreService.ShouldAutoUpgradeCore(CoreService.DefaultDownloadedCorePath, upstreamSettings, "0.16.9"));
        Assert.True(CoreService.ShouldAutoUpgradeCore(CoreService.DefaultDownloadedCorePath, upstreamSettings, "0.16"));
        Assert.True(CoreService.ShouldAutoUpgradeCore(CoreService.DefaultDownloadedCorePath, upstreamSettings, "v0.17"));
        Assert.True(CoreService.ShouldAutoUpgradeCore(CoreService.DefaultDownloadedCorePath, upstreamSettings, "v0.18.0"));
        Assert.False(CoreService.ShouldAutoUpgradeCore(CoreService.DefaultDownloadedCorePath, upstreamSettings, "v0.19.0"));
        Assert.False(CoreService.ShouldAutoUpgradeCore(CoreService.DefaultDownloadedCorePath, upstreamSettings, "v0.19.1-rc1"));
        Assert.False(CoreService.ShouldAutoUpgradeCore(CoreService.DefaultDownloadedCorePath, upstreamSettings, "dev"));
        Assert.False(CoreService.ShouldAutoUpgradeCore(@"C:\custom\warpscout.exe", upstreamSettings, "v0.16.1"));
    }

    [Fact]
    public void Strings_Awg31StringsAreLocalized()
    {
        var s = Strings.Instance;

        s.SetLanguage("ru");
        var ruTitle = s.Awg31CardTitle;
        var ruErr = s.Awg31InvalidRangeErr("-padding", "bad");
        var ruPaddingPh = s.Awg31PaddingPlaceholder;
        var ruRekeyPh = s.Awg31RekeyAfterPlaceholder;
        Assert.False(string.IsNullOrWhiteSpace(ruTitle));
        Assert.Contains("-padding", ruErr);
        Assert.Contains("awg31", s.AdvFlagsExamples);
        Assert.False(string.IsNullOrWhiteSpace(s.Awg31CardActiveDesc("padding 16-128")));
        Assert.Contains("16-128", ruPaddingPh);
        Assert.Contains("120", ruRekeyPh);
        Assert.Contains("180", s.Awg31RejectAfterPlaceholder);
        Assert.Contains("5", s.Awg31RekeyTimeoutPlaceholder);
        Assert.Contains("10", s.Awg31KeepaliveTimeoutPlaceholder);
        Assert.Contains("18", s.Awg31MaxHandshakesPlaceholder);

        s.SetLanguage("en");
        Assert.NotEqual(ruTitle, s.Awg31CardTitle);
        Assert.NotEqual(ruErr, s.Awg31InvalidRangeErr("-padding", "bad"));
        Assert.NotEqual(ruPaddingPh, s.Awg31PaddingPlaceholder);
        Assert.NotEqual(ruRekeyPh, s.Awg31RekeyAfterPlaceholder);
        Assert.Contains("16-128", s.Awg31PaddingPlaceholder);
        Assert.Contains("120", s.Awg31RekeyAfterPlaceholder);
        Assert.Contains("180", s.Awg31RejectAfterPlaceholder);
        Assert.Contains("5", s.Awg31RekeyTimeoutPlaceholder);
        Assert.Contains("10", s.Awg31KeepaliveTimeoutPlaceholder);
        Assert.Contains("18", s.Awg31MaxHandshakesPlaceholder);
        Assert.Contains("awg31", s.AdvFlagsExamples);
        Assert.Contains("padding 16-128", s.Awg31CardActiveDesc("padding 16-128"));
        Assert.False(string.IsNullOrWhiteSpace(s.Awg31PaddingTitle));
        Assert.False(string.IsNullOrWhiteSpace(s.Awg31RandomTrailersTitle));
        Assert.False(string.IsNullOrWhiteSpace(s.Awg31DisableCookiesTitle));
        Assert.False(string.IsNullOrWhiteSpace(s.Awg31TimingsHeader));
    }

    // --- GuiUpdateService tests ---

    [Theory]
    [InlineData("v0.5.0", true, "0.5.0")]
    [InlineData("0.5.0+abc123", true, "0.5.0")]
    [InlineData("v0.5.0-rc1", true, "0.5.0")]
    [InlineData("0.5", true, "0.5.0")]
    [InlineData("0.4.0.0", true, "0.4.0")]
    [InlineData("", false, "0.0.0")]
    [InlineData("not-a-version", false, "0.0.0")]
    public void TryParseVersion_NormalizesTagsAndRejectsInvalid(string raw, bool expectedOk, string expectedVer)
    {
        var ok = GuiUpdateService.TryParseVersion(raw, out var ver);
        Assert.Equal(expectedOk, ok);
        Assert.Equal(expectedVer, ver.ToString(3));
    }

    [Fact]
    public void ExtractChangelog_SelectsLanguageAllFallbackAndLegacyCommits()
    {
        const string bilingualBody = """
            <!-- changelog:ru -->
            ## Что нового

            ### ✨ Новое
            - Добавлено **автообновление**
            <!-- /changelog:ru -->

            ---

            <!-- changelog:en -->
            ## What's New

            ### ✨ New
            - Added **auto-update**
            <!-- /changelog:en -->

            ## Скачать / Download
            - [exe](https://example.com)
            """;

        var ru = GuiUpdateService.ExtractChangelog(bilingualBody, "ru");
        Assert.Contains("Добавлено **автообновление**", ru);
        Assert.DoesNotContain("## Что нового", ru);
        Assert.DoesNotContain("Added **auto-update**", ru);

        var en = GuiUpdateService.ExtractChangelog(bilingualBody, "en");
        Assert.Contains("Added **auto-update**", en);
        Assert.DoesNotContain("## What's New", en);

        const string allBody = "<!-- changelog:all -->\n- Unified change\n<!-- /changelog:all -->";
        Assert.Equal("- Unified change", GuiUpdateService.ExtractChangelog(allBody, "ru"));
        Assert.Equal("- Unified change", GuiUpdateService.ExtractChangelog(allBody, "en"));

        const string ruOnlyBody = "<!-- changelog:ru -->\n- Только русский\n<!-- /changelog:ru -->";
        Assert.Equal("- Только русский", GuiUpdateService.ExtractChangelog(ruOnlyBody, "en"));

        const string legacyBody = """
            ## Скачать

            - [warpscout-gui_0.3.0_windows_amd64_standalone.exe](https://example.com)

            ## Commits

            - feat: persist last scan results ([`c5f1e1b`](https://github.com/HattabbI4/warpscout-gui/commit/c5f1e1b))
            - fix: handle [corner](https://example.com) case

            **Full Changelog**: https://github.com/HattabbI4/warpscout-gui/compare/v0.2.1...v0.3.0
            """;
        var legacy = GuiUpdateService.ExtractChangelog(legacyBody, "ru");
        Assert.Equal("- feat: persist last scan results\n- fix: handle corner case", legacy);

        Assert.Equal("", GuiUpdateService.ExtractChangelog("", "ru"));
    }

    [Fact]
    public void ParseReleasesJson_FiltersDraftPrereleasePicksVariantAndSorts()
    {
        const string json = """
            [
              {
                "tag_name": "v0.6.0-beta1",
                "draft": false,
                "prerelease": true,
                "published_at": "2026-11-26T00:00:00Z",
                "assets": [
                  { "name": "warpscout-gui_0.6.0-beta1_windows_amd64_standalone.exe", "browser_download_url": "https://dl/pre.exe", "size": 100 }
                ]
              },
              {
                "tag_name": "v0.7.0",
                "draft": true,
                "prerelease": false,
                "published_at": "2026-11-27T00:00:00Z",
                "assets": [
                  { "name": "warpscout-gui_0.7.0_windows_amd64_standalone.exe", "browser_download_url": "https://dl/draft.exe", "size": 100 }
                ]
              },
              {
                "tag_name": "v0.4.0",
                "draft": false,
                "prerelease": false,
                "published_at": "2026-11-24T00:00:00Z",
                "body": "notes 0.4.0",
                "assets": [
                  { "name": "warpscout-gui_0.4.0_windows_amd64_lite.exe", "browser_download_url": "https://dl/040-lite.exe", "size": 6000000, "digest": "sha256:AAAA" },
                  { "name": "warpscout-gui_0.4.0_windows_amd64_standalone.exe", "browser_download_url": "https://dl/040-standalone.exe", "size": 69000000, "digest": "sha256:BBBB" }
                ]
              },
              {
                "tag_name": "v0.5.0",
                "draft": false,
                "prerelease": false,
                "published_at": "2026-11-25T00:00:00Z",
                "body": "notes 0.5.0",
                "assets": [
                  { "name": "warpscout-gui_0.5.0_windows_amd64_lite.exe", "browser_download_url": "https://dl/050-lite.exe", "size": 6100000, "digest": "sha256:CCCC" },
                  { "name": "warpscout-gui_0.5.0_windows_amd64_standalone.exe", "browser_download_url": "https://dl/050-standalone.exe", "size": 70000000, "digest": "sha256:DDDD" }
                ]
              }
            ]
            """;

        var standalone = GuiUpdateService.ParseReleasesJson(json, "standalone");
        Assert.Equal(2, standalone.Count);
        Assert.Equal("v0.5.0", standalone[0].TagName);
        Assert.Equal("https://dl/050-standalone.exe", standalone[0].DownloadUrl);
        Assert.Equal("dddd", standalone[0].Sha256Hex);
        Assert.Equal("v0.4.0", standalone[1].TagName);

        var lite = GuiUpdateService.ParseReleasesJson(json, "lite");
        Assert.Equal(2, lite.Count);
        Assert.Equal("https://dl/050-lite.exe", lite[0].DownloadUrl);
        Assert.Equal("cccc", lite[0].Sha256Hex);
    }

    [Theory]
    [InlineData("0.4.0", "0.5.0", false)]
    [InlineData("0.3.0", "0.5.0", false)]
    [InlineData("0.5.0", "0.5.0", false)]
    [InlineData("0.5.0", "0.6.0", true)]
    [InlineData("0.6.0", "0.5.0", true)]
    public void CanInstallOrRollback_EnforcesMinSelfUpdateVersion050(string targetRaw, string currentRaw, bool expected)
    {
        var target = Version.Parse(targetRaw);
        var current = Version.Parse(currentRaw);
        Assert.Equal(expected, GuiUpdateService.CanInstallOrRollback(target, current));
    }

    [Fact]
    public void VerifyDownloadedExe_ValidatesMzSizeAndSha256()
    {
        var goodBytes = new byte[] { (byte)'M', (byte)'Z', 0x90, 0x00, 0x03, 0x00 };
        var goodHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(goodBytes)).ToLowerInvariant();
        var goodPath = Path.Combine(_tempDir, "good.exe");
        File.WriteAllBytes(goodPath, goodBytes);

        GuiUpdateService.VerifyDownloadedExe(goodPath, goodBytes.Length, goodHash);

        Assert.Throws<InvalidOperationException>(() =>
            GuiUpdateService.VerifyDownloadedExe(goodPath, goodBytes.Length, new string('0', 64)));
        Assert.Throws<InvalidOperationException>(() =>
            GuiUpdateService.VerifyDownloadedExe(goodPath, goodBytes.Length + 1, goodHash));

        var badMagicBytes = new byte[] { (byte)'P', (byte)'K', 0x03, 0x04 };
        var badMagicHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(badMagicBytes));
        var badMagicPath = Path.Combine(_tempDir, "zip.exe");
        File.WriteAllBytes(badMagicPath, badMagicBytes);
        Assert.Throws<InvalidOperationException>(() =>
            GuiUpdateService.VerifyDownloadedExe(badMagicPath, badMagicBytes.Length, badMagicHash));
    }

    [Fact]
    public void BuildApplyScript_EscapesUnicodeSingleQuotesAndRelaunchFlag()
    {
        var current = @"C:\Users\Роман\O'Brien\warpscout-gui.exe";
        var staged = @"C:\Users\Роман\O'Brien\updates\staged-v0.6.0.exe";
        var meta = @"C:\Users\Роман\O'Brien\updates\staged.json";

        var withRelaunch = GuiUpdateService.BuildApplyScript(1234, current, staged, relaunch: true, meta);
        Assert.Contains(@"C:\Users\Роман\O''Brien\warpscout-gui.exe", withRelaunch);
        Assert.Contains("Start-Process -FilePath $current", withRelaunch);
        Assert.Contains("$pidToWait = 1234", withRelaunch);

        var withoutRelaunch = GuiUpdateService.BuildApplyScript(1234, current, staged, relaunch: false, meta);
        Assert.DoesNotContain("Start-Process", withoutRelaunch);

        var elevatedRelaunch = GuiUpdateService.BuildApplyScript(1234, current, staged, relaunch: true, meta, elevated: true);
        Assert.Contains("Start-Process -FilePath 'explorer.exe'", elevatedRelaunch);
    }

    [Fact]
    public void LoadCachedReleases_RejectsDifferentBuildVariantAndHydratesMatching()
    {
        var cachePath = Path.Combine(_tempDir, "cache.json");
        var cache = new GuiReleasesCache
        {
            ETag = "\"abc\"",
            BuildVariant = "lite",
            Releases = [new GuiReleaseInfo { TagName = "v0.6.0", VersionString = "0.6.0", DownloadUrl = "https://dl/lite.exe" }],
        };
        File.WriteAllText(cachePath, JsonSerializer.Serialize(cache));

        Assert.Null(GuiUpdateService.LoadCachedReleases("standalone", cachePath));

        var loaded = GuiUpdateService.LoadCachedReleases("lite", cachePath);
        Assert.NotNull(loaded);
        Assert.Single(loaded.Releases);
        Assert.Equal(new Version(0, 6, 0), loaded.Releases[0].Version);
    }

    [Fact]
    public void CleanupUpdatesDir_CleansJunkAndPreservesOnlyValidNewerStagedUpdate()
    {
        var updatesDir = Path.Combine(_tempDir, "updates");
        Directory.CreateDirectory(updatesDir);
        var fakeCurrentExe = Path.Combine(_tempDir, "warpscout-gui.exe");
        var bakPath = fakeCurrentExe + ".bak";
        File.WriteAllText(bakPath, "old");

        var partPath = Path.Combine(updatesDir, "warpscout-gui-0.6.0.exe.part");
        var pendingPath = Path.Combine(updatesDir, "pending-0.5.0.exe");
        var scriptPath = Path.Combine(updatesDir, "apply-update-123.ps1");
        var staleStagedPath = Path.Combine(updatesDir, "staged-0.5.0.exe");
        var validStagedPath = Path.Combine(updatesDir, "staged-0.6.0.exe");

        var validBytes = new byte[] { (byte)'M', (byte)'Z', 0x90, 0x00 };
        var validHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(validBytes)).ToLowerInvariant();
        File.WriteAllText(partPath, "part");
        File.WriteAllText(pendingPath, "pending");
        File.WriteAllText(scriptPath, "script");
        File.WriteAllBytes(staleStagedPath, validBytes);
        File.WriteAllBytes(validStagedPath, validBytes);

        var metaPath = Path.Combine(updatesDir, "staged.json");
        File.WriteAllText(metaPath, JsonSerializer.Serialize(new StagedGuiUpdate
        {
            TagName = "v0.6.0",
            VersionString = "0.6.0",
            FilePath = validStagedPath,
            Sha256Hex = validHash,
            AssetSize = validBytes.Length,
        }));

        var active = GuiUpdateService.CleanupUpdatesDir(new Version(0, 5, 0), updatesDir, fakeCurrentExe);
        Assert.NotNull(active);
        Assert.Equal("v0.6.0", active.TagName);
        Assert.False(File.Exists(bakPath));
        Assert.False(File.Exists(partPath));
        Assert.False(File.Exists(pendingPath));
        Assert.False(File.Exists(scriptPath));
        Assert.False(File.Exists(staleStagedPath));
        Assert.True(File.Exists(validStagedPath));
        Assert.True(File.Exists(metaPath));

        var afterUpgrade = GuiUpdateService.CleanupUpdatesDir(new Version(0, 6, 0), updatesDir, fakeCurrentExe);
        Assert.Null(afterUpgrade);
        Assert.False(File.Exists(validStagedPath));
        Assert.False(File.Exists(metaPath));
    }

    [Fact]
    public void IsSelfUpdateSupported_ChecksSingleFileAndExecutableName()
    {
        var singleDir = Path.Combine(_tempDir, "single");
        Directory.CreateDirectory(singleDir);
        var singleExe = Path.Combine(singleDir, "warpscout-gui.exe");
        File.WriteAllText(singleExe, "mz");
        Assert.True(GuiUpdateService.IsSelfUpdateSupported(singleExe));

        File.WriteAllText(Path.Combine(singleDir, "warpscout-gui.dll"), "dll");
        Assert.False(GuiUpdateService.IsSelfUpdateSupported(singleExe));

        var dotnetExe = Path.Combine(_tempDir, "dotnet.exe");
        File.WriteAllText(dotnetExe, "mz");
        Assert.False(GuiUpdateService.IsSelfUpdateSupported(dotnetExe));
    }

    [Fact]
    public void LoadSettings_DefaultsAutoUpdateGuiToTrueForLegacyJson()
    {
        var legacyPath = WriteTempFile("legacy-settings.json", """{"SettingsVersion":2,"Language":"en"}""");
        var loaded = CoreService.LoadSettings(legacyPath);

        Assert.True(loaded.AutoUpdateGui);
        Assert.Equal("en", loaded.Language);
    }

    [Fact]
    public void Strings_GuiUpdateStringsAreLocalized()
    {
        var s = Strings.Instance;
        s.SetLanguage("ru");
        var ruHeader = s.GuiUpdateSectionHeader;
        var ruBanner = s.GuiBannerAvailable("v0.5.0");
        var ruRollback = s.BtnRollback;

        Assert.False(string.IsNullOrWhiteSpace(ruHeader));
        Assert.Contains("v0.5.0", ruBanner);
        Assert.False(string.IsNullOrWhiteSpace(ruRollback));

        s.SetLanguage("en");
        Assert.NotEqual(ruHeader, s.GuiUpdateSectionHeader);
        Assert.NotEqual(ruBanner, s.GuiBannerAvailable("v0.5.0"));
        Assert.NotEqual(ruRollback, s.BtnRollback);
        Assert.Contains("v0.5.0", s.GuiBannerAvailable("v0.5.0"));
    }

    [Fact]
    public void AppResources_PreserveWpfUiCardAndToggleTemplates()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (System.Windows.Application.Current is not App app)
                {
                    app = new App();
                    app.InitializeComponent();
                }

                foreach (var targetType in new[] { typeof(CardControl), typeof(CardExpander), typeof(ToggleSwitch) })
                {
                    var style = Assert.IsType<Style>(app.TryFindResource(targetType));
                    Assert.NotNull(style.BasedOn);
                    Assert.NotNull(FindSetterValue(style, System.Windows.Controls.Control.TemplateProperty));
                }

                var toggleStyle = Assert.IsType<Style>(app.TryFindResource(typeof(ToggleSwitch)));
                Assert.NotNull(FindSetterValue(toggleStyle, System.Windows.Controls.Panel.BackgroundProperty));
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure != null)
            ExceptionDispatchInfo.Capture(failure).Throw();

        static object? FindSetterValue(Style? style, DependencyProperty property)
        {
            for (var cur = style; cur != null; cur = cur.BasedOn)
            {
                foreach (var item in cur.Setters)
                {
                    if (item is Setter setter && setter.Property == property)
                        return setter.Value;
                }
            }
            return null;
        }
    }

    [Fact]
    public void MainWindowXaml_KeepsSidebarToggleOutsideTitleBarAndEllipsisOutOfHorizontalStackPanels()
    {
        var doc = XDocument.Load(ResolveRepoFile("MainWindow.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";

        var elements = doc.Descendants().ToList();
        var btnToggle = elements.Single(e => e.Attribute(x + "Name")?.Value == "BtnToggleSidebar");
        var titleBar = elements.Single(e => e.Attribute(x + "Name")?.Value == "AppTitleBar");

        Assert.DoesNotContain(titleBar, btnToggle.Ancestors());
        Assert.Same(btnToggle.Parent, titleBar.Parent);
        Assert.NotEqual(btnToggle.Attribute("Grid.Column")?.Value, titleBar.Attribute("Grid.Column")?.Value);

        var brokenEllipsis = elements
            .Where(e => e.Name.LocalName == "TextBlock" && e.Attribute("TextTrimming")?.Value == "CharacterEllipsis")
            .Where(tb => tb.Parent is { Name.LocalName: "StackPanel" } sp && sp.Attribute("Orientation")?.Value == "Horizontal")
            .ToList();
        Assert.Empty(brokenEllipsis);

        static string ResolveRepoFile(string fileName, [CallerFilePath] string callerPath = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(callerPath)!, "..", fileName));
    }
}
