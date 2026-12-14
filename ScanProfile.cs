using System.IO;
using System.Net;
using System.Text.Json;

namespace WarpscoutGui;

internal enum ConfigFormat { Native, Mihomo, Xray, SingBox }

public sealed class ScanProfile
{
    public string Proto { get; set; } = "wg";
    public string AccountPath { get; set; } = CoreService.ResolveAccountPath();
    public Awg31Options Awg31 { get; set; } = new();
    public Dictionary<string, string> Options { get; set; } = [];
    public List<Dictionary<string, string>>? Interfaces { get; set; }
    internal bool Legacy { get; init; }
    internal string? ExcludedNodes { get; private set; }
    internal string? ConfigPath { get; private set; }
    internal string? ReportPath { get; private set; }
    internal string? NativePath { get; private set; }
    internal bool Enabled(string key) => Options.GetValueOrDefault(key)?.ToLowerInvariant() is "true" or "1" or "t";
    internal bool Chain => Options.ContainsKey("through");
    internal string OuterProto => Options.GetValueOrDefault("outer-proto", Proto);
    internal bool IsMasque => !Chain && Proto is "masque" or "masque-h2";
    internal bool NeedsCapture => Chain || Enabled("gen-junk") || Options.ContainsKey("gen-i1");
    internal bool AwaitingProfile => NeedsCapture && Interfaces == null;
    internal string YamlLabel => Chain ? "Mihomo (.yaml)" : "Throne / Mihomo (.yaml)";
    internal string[] Dns => Enabled("no-dns") ? [] :
        Options.GetValueOrDefault("dns", Enabled("ipv6") ? "2606:4700:4700::1111,2606:4700:4700::1001" : "1.1.1.1,1.0.0.1")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    internal static ScanProfile FromArguments(string proto, string[] args, string coreVersion = "",
        ICollection<string>? forwarded = null)
    {
        var p = new ScanProfile();
        var values = new Dictionary<string, string>();
        forwarded?.Add("scan");
        forwarded?.Add("-stream-json");
        bool hasCommand = string.Equals(args.FirstOrDefault(), "scan", StringComparison.OrdinalIgnoreCase);
        for (int i = hasCommand ? 1 : 0; i < args.Length; i++)
        {
            var token = args[i];
            var pair = token.TrimStart('-').Split('=', 2);
            if (!token.StartsWith('-') || pair[0].Length == 0 || token.StartsWith("---")) throw Invalid();
            var key = pair[0] switch
            {
                "6" => "ipv6", "a" => "account", "p" => "proto", "o" => "output", _ => pair[0]
            };
            if (key is "json" or "stream-json") continue;
            bool toggle = key is "ipv6" or "gen-junk" or "disable-cookies" or "random-trailers" or "no-report"
                or "P" or "tun-ping" or "speed" or "f" or "full" or "best" or "table-off" or "no-dns"
                or "plain" or "emoji" or "help" or "h";
            // Go consumes the next token as a value even if it looks like another flag.
            var value = pair.Length == 2 ? pair[1] : "true";
            if (pair.Length == 1 && !toggle)
            {
                if (++i == args.Length) throw Invalid();
                value = args[i];
            }
            values[key] = value;
            if (key != "account")
            {
                forwarded?.Add(token);
                if (pair.Length == 1 && !toggle) forwarded?.Add(value);
            }
        }

        if (values.TryGetValue("account", out var account)) p.AccountPath = Path.GetFullPath(account);
        forwarded?.Add("-a");
        forwarded?.Add(p.AccountPath);
        p.ExcludedNodes = values.GetValueOrDefault("exclude-node");
        p.ConfigPath = values.GetValueOrDefault("conf");
        if (!On("no-report")) p.ReportPath = values.GetValueOrDefault("output");
        if (p.ConfigPath?.StartsWith('-') == true || p.ReportPath?.StartsWith('-') == true) throw Invalid();
        if (values.GetValueOrDefault("conf-type", "native") == "native") p.NativePath = p.ConfigPath;

        // Persist only profile options, never the entire command line.
        foreach (var key in new[] { "ipv6", "no-dns", "table-off", "gen-junk", "dns", "mtu", "masque-sni",
            "masque-attempts", "through", "inner-proto", "gen-i1", "i1", "jc", "jmin", "jmax" })
            if (values.TryGetValue(key, out var value) && (value.Length > 0 || key == "i1"))
                p.Options[key] = value;

        p.Proto = values.GetValueOrDefault("proto", proto);
        if (p.Chain)
        {
            p.Options["outer-proto"] = p.Proto;
            p.Proto = values.GetValueOrDefault("inner-proto", "wg");
        }
        bool modern = (p.OuterProto == "awg31" || p.Proto == "awg31") &&
            CoreService.TryParseCoreVersion(coreVersion, out var version) && version >= new Version(0, 18, 0);
        bool On(string key) => values.GetValueOrDefault(key)?.ToLowerInvariant() is "true" or "1" or "t";
        p.Awg31 = new()
        {
            Padding = values.GetValueOrDefault("padding", modern ? "16-128" : ""),
            RekeyAfter = values.GetValueOrDefault("rekey-after", ""),
            RekeyTimeout = values.GetValueOrDefault("rekey-timeout", ""),
            RejectAfter = values.GetValueOrDefault("reject-after", ""),
            KeepaliveTimeout = values.GetValueOrDefault("keepalive-timeout", ""),
            MaxHandshakes = values.GetValueOrDefault("max-handshakes", ""),
            DisableCookies = On("disable-cookies"),
            RandomTrailers = values.ContainsKey("random-trailers") ? On("random-trailers") : modern
        };
        return p;
    }

    internal void AppendSocksArgs(ICollection<string> args, string endpoint)
    {
        string[] basic = ["socks", "-e", endpoint, "-p", OuterProto, "-P", "1080", "-a", AccountPath];
        foreach (var arg in basic) args.Add(arg);
        if (Chain)
        {
            args.Add("-through");
            args.Add(Interfaces?.FirstOrDefault()?.GetValueOrDefault("Endpoint") ?? Options["through"]);
            args.Add("-inner-proto");
            args.Add(Proto);
        }
        if (IsMasque)
        {
            foreach (var key in new[] { "masque-sni", "masque-attempts" })
                if (Options.TryGetValue(key, out var value)) args.Add($"-{key}={value}");
        }
        if (OuterProto is "awg" or "awg31" || Proto is "awg" or "awg31")
        {
            if ((Enabled("gen-junk") || Options.ContainsKey("gen-i1")) && Interfaces == null)
                throw new InvalidOperationException(Strings.Instance.ProfileNeeded);
            var captured = Interfaces?.FirstOrDefault(f => f.ContainsKey("Jc"));
            foreach (var name in new[] { "Jc", "Jmin", "Jmax", "I1" })
            {
                var key = name.ToLowerInvariant();
                var value = captured == null ? Options.GetValueOrDefault(key) : captured.GetValueOrDefault(name);
                if (name == "I1" && captured != null && value == null) value = "none";
                if (value != null) args.Add($"-{key}={value}");
            }
        }
        if (OuterProto == "awg31" || Proto == "awg31")
        {
            if (Awg31.FindFirstInvalidRange() is { } bad)
                throw new InvalidOperationException(Strings.Instance.Awg31InvalidRangeErr(bad.Flag, bad.Value));
            Awg31.AppendCliArgs(args);
        }
    }

    internal IEnumerable<ConfigFormat> Formats(bool batch = false)
    {
        if (AwaitingProfile) yield break;
        if (!batch) yield return ConfigFormat.Native;
        if (Enabled("table-off")) yield break;
        if (batch) yield return ConfigFormat.Mihomo;
        if (Chain && Proto != "wg") yield break;
        yield return ConfigFormat.Xray;
        if (Proto == "wg" && OuterProto == "wg" && !Options.ContainsKey("dns"))
            yield return ConfigFormat.SingBox;
    }

    // Only the core knows the actual generated junk and the two addresses of a chain.
    internal void ReadNative(string text)
    {
        var sections = new List<Dictionary<string, string>>();
        var ranges = Awg31.GetRangeFields().Select(f => f.ConfKey).ToHashSet();
        foreach (var line in text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (line == "[Interface]") { sections.Add([]); continue; }
            var pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (sections.Count == 0 || pair.Length != 2) continue;
            var key = pair[0];
            if (key is "Address" or "DNS" or "MTU" or "Table" or "Jc" or "Jmin" or "Jmax" or "I1"
                or "DisableCookies" or "RandomTrailers" or "Endpoint" or "AllowedIPs" or "PersistentKeepalive"
                || ranges.Contains(key))
                sections[^1][key] = pair[1];
        }
        if (sections.Count != (Chain ? 2 : 1)) throw Invalid();
        for (int i = 0; i < sections.Count; i++)
        {
            var f = sections[i];
            foreach (var key in new[] { "Address", "Endpoint", "AllowedIPs", "PersistentKeepalive" })
                if (string.IsNullOrWhiteSpace(f.GetValueOrDefault(key))) throw Invalid();
            var proto = i == 0 ? OuterProto : Proto;
            if (proto is "awg" or "awg31")
                foreach (var key in new[] { "Jc", "Jmin", "Jmax" })
                    if (!int.TryParse(f.GetValueOrDefault(key), out _)) throw Invalid();
            SplitEndpoint(f["Endpoint"]);
        }
        Interfaces = sections;
    }

    private Dictionary<string, string> InterfaceFields(AccountData account)
    {
        bool v6 = Enabled("ipv6");
        var ip = v6 ? account.IPv6 : string.IsNullOrWhiteSpace(account.IPv4) ? "172.16.0.2" : account.IPv4;
        if (string.IsNullOrWhiteSpace(ip)) throw Invalid();
        var f = new Dictionary<string, string> { ["Address"] = ip + (v6 ? "/128" : "/32") };
        var dns = Dns;
        if (dns.Length > 0) f["DNS"] = string.Join(", ", dns);
        if (Options.TryGetValue("mtu", out var mtu) && mtu != "0") f["MTU"] = mtu;
        if (Enabled("table-off")) f["Table"] = "off";
        if (Proto is "awg" or "awg31")
        {
            f["Jc"] = Options.GetValueOrDefault("jc", "6");
            f["Jmin"] = Options.GetValueOrDefault("jmin", "10");
            f["Jmax"] = Options.GetValueOrDefault("jmax", "50");
            var i1 = Options.GetValueOrDefault("i1", CoreService.DefaultAwgI1);
            if (i1 is not ("" or "none")) f["I1"] = i1;
        }
        if (Proto == "awg31")
        {
            if (Awg31.FindFirstInvalidRange() is { } bad)
                throw new InvalidOperationException(Strings.Instance.Awg31InvalidRangeErr(bad.Flag, bad.Value));
            foreach (var (_, key, value) in Awg31.GetRangeFields())
                if (!string.IsNullOrWhiteSpace(value)) f[key] = value.Trim();
            if (Awg31.DisableCookies) f["DisableCookies"] = "on";
            if (Awg31.RandomTrailers) f["RandomTrailers"] = "on";
        }
        f["AllowedIPs"] = v6 ? "::/0" : "0.0.0.0/0";
        f["PersistentKeepalive"] = "25";
        return f;
    }

    private static string Native(Dictionary<string, string> fields)
    {
        var lines = new List<string> { "[Interface]", "PrivateKey = " + fields["PrivateKey"] };
        foreach (var (name, value) in fields)
            if (name is not ("PrivateKey" or "PublicKey" or "Endpoint" or "AllowedIPs" or "PersistentKeepalive"))
                lines.Add($"{name} = {value}");
        lines.Add("");
        lines.Add("[Peer]");
        foreach (var key in new[] { "PublicKey", "Endpoint", "AllowedIPs", "PersistentKeepalive" })
            lines.Add($"{key} = {fields[key]}");
        lines.Add("");
        return string.Join(Environment.NewLine, lines);
    }

    private static InvalidOperationException Invalid() => new(Strings.Instance.InvalidProfile);

    private AccountData ExportAccount(ConfigFormat format, bool batch)
    {
        if (AwaitingProfile) throw new InvalidOperationException(Strings.Instance.ProfileNeeded);
        if (!Formats(batch).Contains(format) || (Interfaces != null && Interfaces.Count != (Chain ? 2 : 1)))
            throw Invalid();
        return CoreService.ReadAccount(AccountPath) ?? throw new InvalidOperationException(Strings.Instance.AccountMissingErr);
    }

    private Dictionary<string, string> WireGuardFields(AccountData account, bool outer)
    {
        var keys = outer ? account.Outer : account;
        if (string.IsNullOrWhiteSpace(keys?.PrivateKey) || string.IsNullOrWhiteSpace(keys.PeerPublicKey))
            throw new InvalidOperationException(Strings.Instance.AccountMissingErr);
        // Keep keys and selected endpoints out of the saved profile.
        var fields = Interfaces == null ? InterfaceFields(account)
            : new Dictionary<string, string>(outer ? Interfaces[0] : Interfaces[^1]);
        fields["PrivateKey"] = keys.PrivateKey;
        fields["PublicKey"] = keys.PeerPublicKey;
        return fields;
    }

    internal string Export(string endpoint, ConfigFormat format)
    {
        var account = ExportAccount(format, batch: false);
        if (format != ConfigFormat.Native) return ExportClients(account, format, [(endpoint, null)]);
        if (IsMasque)
            return CoreService.RenderMasque(account.Masque ?? throw new InvalidOperationException(Strings.Instance.MasqueMissingErr),
                endpoint, Proto);

        var fields = WireGuardFields(account, false);
        fields["Endpoint"] = endpoint;
        if (!Chain) return Native(fields);
        return "# WARP-in-WARP: split into outer and inner interfaces before use.\r\n" +
            Native(WireGuardFields(account, true)) + Environment.NewLine + Native(fields);
    }

    internal string Export(IReadOnlyList<EndpointItem> servers, ConfigFormat format)
    {
        if (servers.Count == 0) throw Invalid();
        var account = ExportAccount(format, batch: true);
        return ExportClients(account, format, servers.Select((row, i) =>
        {
            var location = string.Join(" ", new[] { row.Country, row.Node }.Where(s => !string.IsNullOrWhiteSpace(s)));
            return (row.Endpoint, (string?)$"WARP {(location.Length == 0 ? row.Endpoint : location)} {i + 1:D2}");
        }));
    }

    private string ExportClients(AccountData account, ConfigFormat format, IEnumerable<(string Endpoint, string? Name)> servers)
    {
        var entries = new List<Dictionary<string, object>>();
        if (IsMasque)
        {
            var m = account.Masque ?? throw new InvalidOperationException(Strings.Instance.MasqueMissingErr);
            foreach (var (endpoint, name) in servers) entries.Add(Masque(m, endpoint, format, name));
        }
        else
        {
            string? via = null;
            if (Chain)
            {
                var outer = WireGuard(WireGuardFields(account, true), format, null, null);
                via = (string)outer[format == ConfigFormat.Mihomo ? "name" : "tag"];
                entries.Add(outer);
            }
            var fields = WireGuardFields(account, false);
            foreach (var (endpoint, name) in servers)
            {
                fields["Endpoint"] = endpoint;
                entries.Add(WireGuard(fields, format, via, name));
            }
        }
        if (format == ConfigFormat.Mihomo)
        {
            // JSON objects are YAML flow mappings. Keep the proxies header for Clash subscription detection.
            return "proxies:\n" + string.Concat(entries.Select(entry => "  - " + JsonSerializer.Serialize(entry) + "\n"));
        }
        return JsonSerializer.Serialize(entries, new JsonSerializerOptions { WriteIndented = true });
    }

    private Dictionary<string, object> Masque(MasqueAccount m, string endpoint, ConfigFormat format, string? name)
    {
        var ip = Enabled("ipv6") ? m.IPv6 : m.IPv4;
        if (string.IsNullOrWhiteSpace(ip) || string.IsNullOrWhiteSpace(m.PrivateKey) || string.IsNullOrWhiteSpace(m.PeerPublicKey))
            throw Invalid();
        var (host, port) = SplitEndpoint(endpoint);
        bool h2 = Proto == "masque-h2";
        var sni = Options.GetValueOrDefault("masque-sni", "consumer-masque.cloudflareclient.com");
        if (format == ConfigFormat.Mihomo)
        {
            if (!System.Security.Cryptography.PemEncoding.TryFind(m.PeerPublicKey, out var pem)) throw Invalid();
            var proxy = new Dictionary<string, object>
            {
                ["name"] = name!, ["type"] = "masque", ["server"] = host, ["port"] = port,
                ["sni"] = sni, ["private-key"] = m.PrivateKey,
                ["public-key"] = Convert.ToBase64String(Convert.FromBase64String(m.PeerPublicKey[pem.Base64Data])),
                [Enabled("ipv6") ? "ipv6" : "ip"] = ip
            };
            if (h2) proxy["network"] = "h2";
            if (Options.TryGetValue("mtu", out var mtu) && mtu != "0") proxy["mtu"] = int.Parse(mtu);
            return MihomoOptions(proxy, Dns);
        }
        var settings = new Dictionary<string, object> { ["address"] = host, ["port"] = port };
        if (Dns.Length > 0) settings["remoteDNS"] = Dns;
        return new()
        {
            ["tag"] = name ?? (h2 ? "MASQUE H2 WARP" : "MASQUE H3 WARP"), ["protocol"] = "masque", ["settings"] = settings,
            ["streamSettings"] = new
            {
                method = "masque", security = "tls",
                tlsSettings = new { serverName = sni, alpn = new[] { h2 ? "h2" : "h3" } },
                masqueSettings = new { warp = new { privateKey = m.PrivateKey, publicKey = m.PeerPublicKey, address = new[] { ip } } }
            }
        };
    }

    private static Dictionary<string, object> MihomoOptions(Dictionary<string, object> proxy, string[] dns)
    {
        proxy["udp"] = true;
        if (dns.Length > 0)
        {
            proxy["remote-dns-resolve"] = true;
            proxy["dns"] = dns;
        }
        return proxy;
    }

    private static (string Host, int Port) SplitEndpoint(string endpoint)
    {
        if (!IPEndPoint.TryParse(endpoint, out var ep) || ep.Port == 0) throw Invalid();
        return (ep.Address.ToString(), ep.Port);
    }

    private Dictionary<string, object> WireGuard(Dictionary<string, string> f, ConfigFormat format, string? outer, string? name)
    {
        bool awg = f.ContainsKey("Jc");
        var tag = name ?? (awg ? "AWG WARP" : "WG WARP") + (!Chain ? "" : outer == null ? " OUTER" : "-in-WARP");
        var address = new[] { f["Address"] };
        var allowed = new[] { f["AllowedIPs"] };
        var mtu = int.Parse(f.GetValueOrDefault("MTU", "1280"));
        var keepAlive = int.Parse(f["PersistentKeepalive"]);
        var (host, port) = SplitEndpoint(f["Endpoint"]);
        var entry = new Dictionary<string, object> { ["tag"] = tag };
        if (format == ConfigFormat.SingBox)
        {
            if (awg) throw Invalid();
            entry["type"] = "wireguard";
            entry["mtu"] = mtu;
            entry["address"] = address;
            entry["private_key"] = f["PrivateKey"];
            entry["peers"] = new[] { new { address = host, port, public_key = f["PublicKey"], allowed_ips = allowed, persistent_keepalive_interval = keepAlive } };
            if (outer != null) entry["detour"] = outer;
            return entry;
        }
        var dns = f.GetValueOrDefault("DNS", "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (format == ConfigFormat.Mihomo)
        {
            var peer = new Dictionary<string, object>
            {
                ["server"] = host, ["port"] = port, ["public-key"] = f["PublicKey"],
                ["allowed-ips"] = allowed, ["persistent-keepalive"] = keepAlive
            };
            var proxy = new Dictionary<string, object>
            {
                ["name"] = tag, ["type"] = "wireguard", ["private-key"] = f["PrivateKey"],
                [f["Address"].Contains(':') ? "ipv6" : "ip"] = f["Address"].Split('/')[0],
                ["peers"] = new[] { peer }, ["persistent-keepalive"] = keepAlive
            };
            if (f.ContainsKey("MTU")) proxy["mtu"] = mtu;
            if (outer != null) proxy["dialer-proxy"] = outer;
            if (awg)
            {
                var options = new Dictionary<string, object>();
                if ((outer == null ? OuterProto : Proto) == "awg31") options["version"] = 3;
                AddAwg(options, f, true);
                proxy["amnezia-wg-option"] = options;
            }
            return MihomoOptions(proxy, dns);
        }
        var settings = new Dictionary<string, object>
        {
            ["secretKey"] = f["PrivateKey"], ["address"] = address, ["mtu"] = mtu,
            ["peers"] = new[] { new { publicKey = f["PublicKey"], endpoint = f["Endpoint"], allowedIPs = allowed, keepAlive } }
        };
        if (awg) AddAwg(settings, f, false);
        else if (dns.Length > 0) settings["remoteDNS"] = dns;
        entry["protocol"] = awg ? "amneziawg" : "wireguard";
        entry["settings"] = settings;
        if (outer != null) entry["streamSettings"] = new { sockopt = new { dialerProxy = outer } };
        return entry;
    }

    private void AddAwg(Dictionary<string, object> settings, Dictionary<string, string> f, bool mihomo)
    {
        foreach (var name in new[] { "Jc", "Jmin", "Jmax" }) settings[name.ToLowerInvariant()] = int.Parse(f[name]);
        for (int i = 1; i <= 4; i++)
        {
            if (!mihomo || i <= 2) settings["s" + i] = 0;
            settings["h" + i] = mihomo ? i : i.ToString();
        }
        if (f.TryGetValue("I1", out var i1)) settings["i1"] = i1;
        foreach (var (_, name, _) in Awg31.GetRangeFields())
            if (f.TryGetValue(name, out var value))
                settings[(mihomo ? JsonNamingPolicy.KebabCaseLower : JsonNamingPolicy.CamelCase).ConvertName(name)] = value;
        if (mihomo)
        {
            if (f.GetValueOrDefault("RandomTrailers") == "on") settings["random-trailers"] = true;
            if (f.GetValueOrDefault("DisableCookies") == "on") settings["disable-cookies"] = true;
        }
        else
        {
            settings["randomTrailers"] = f.GetValueOrDefault("RandomTrailers") == "on";
            settings["disableCookies"] = f.GetValueOrDefault("DisableCookies") == "on";
        }
    }
}
