using System.IO;
using System.Globalization;
using System.Web.Script.Serialization;

namespace CczuWifiConnect.Core;

public sealed class AppConfig
{
    public const string DefaultSsid = "CCZU-CMCC", DefaultPortalHost = "211.103.11.101", DefaultAc = "0011.0519.250.00";

    public string Campus { get; set; } = "cczu";
    public string Protocol { get; set; } = "eportal";   // eportal：常州大学/江理工；drcom：常工
    public string Carrier { get; set; } = "";            // 运营商后缀，如 @cmcc（仅 drcom 协议使用）
    public string Ssid { get; set; } = DefaultSsid;
    /// <summary>Ssid 留空时，上次认证成功所用的 Wi-Fi 名称；下次没连 Wi-Fi 时自动重连它。</summary>
    public string LastSsid { get; set; } = "";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string PortalHost { get; set; } = DefaultPortalHost;
    public int PortalPagePort { get; set; } = 1028;
    public int PortalApiPort { get; set; } = 801;
    public string DefaultAcName { get; set; } = DefaultAc;
    public int AutoCloseSeconds { get; set; } = 3;

    public bool IsDrcom => Protocol == "drcom";

    public static string ConfigPath => Path.Combine(AppContext.BaseDirectory, "config.json");
    public static string LogPath => Path.Combine(AppContext.BaseDirectory, "cczu-connect.log");

    public static AppConfig LoadOrCreate()
    {
        try
        {
            if (File.Exists(ConfigPath) && FromJson(File.ReadAllText(ConfigPath)) is { } cfg)
            { cfg.Normalize(); return cfg; }
        }
        catch { }
        var d = new AppConfig(); d.Normalize(); d.TrySave(); return d;
    }

    public void Normalize()
    {
        Protocol = (Protocol ?? "").Trim().Equals("drcom", StringComparison.OrdinalIgnoreCase) ? "drcom" : "eportal";
        Campus = (Campus ?? "").Trim().ToLowerInvariant();
        Carrier = IsSafeSuffix(Carrier) ? Carrier.Trim() : "";
        // drcom 协议的学校宿舍 Wi-Fi 名称各不相同，允许留空（表示用当前已连上的 Wi-Fi）
        Ssid = string.IsNullOrWhiteSpace(Ssid) ? (IsDrcom ? "" : DefaultSsid) : Ssid.Trim();
        LastSsid = (LastSsid ?? "").Trim();
        Username = (Username ?? "").Trim();
        Password = (Password ?? "").Trim();
        PortalHost = SanitizeHost(PortalHost);
        PortalPagePort = PortalPagePort is > 0 and <= 65535 ? PortalPagePort : 1028;
        PortalApiPort = PortalApiPort is > 0 and <= 65535 ? PortalApiPort : 801;
        DefaultAcName = string.IsNullOrWhiteSpace(DefaultAcName) ? DefaultAc : DefaultAcName.Trim();
        AutoCloseSeconds = Compat.Clamp(AutoCloseSeconds, 0, 60);
    }

    private static bool IsSafeSuffix(string? s)
        => string.IsNullOrWhiteSpace(s) || (s.Trim().Length <= 32 && s.Trim().All(c => Compat.IsAsciiLetterOrDigit(c) || c is '@' or '.' or '_' or '-'));

    public static string SanitizeHost(string? raw)
    {
        var s = (raw ?? "").Trim();
        if (s.Length == 0) return DefaultPortalHost;
        if (Uri.TryCreate(s.Contains("://", StringComparison.Ordinal) ? s : $"http://{s}", UriKind.Absolute, out var u) && !string.IsNullOrWhiteSpace(u.Host))
            return u.Host;
        var host = s.Split(new[] { '/', '?', '#', ':' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        return string.IsNullOrWhiteSpace(host) || host.Any(char.IsWhiteSpace) ? DefaultPortalHost : host;
    }

    public bool TrySave() { try { Normalize(); File.WriteAllText(ConfigPath, ToJson()); return true; } catch { return false; } }

    internal static AppConfig? FromJson(string json)
    {
        if (new JavaScriptSerializer().DeserializeObject(json) is not IDictionary<string, object> o) return null;
        var c = new AppConfig();
        string Text(string key, string fallback) => o.TryGetValue(key, out var v) ? v as string ?? "" : fallback;
        int Number(string key, int fallback) => o.TryGetValue(key, out var v) ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : fallback;
        c.Protocol = Text("protocol", c.Protocol); c.Carrier = Text("carrier", c.Carrier);
        c.Ssid = Text("ssid", c.Ssid); c.LastSsid = Text("lastSsid", c.LastSsid);
        // 老版本配置没有 campus 字段：按 Wi-Fi 名称推断
        c.Campus = o.ContainsKey("campus") ? Text("campus", c.Campus) : Campuses.FindBySsid(c.Ssid)?.Id ?? ""; c.Username = Text("username", c.Username); c.Password = Text("password", c.Password);
        c.PortalHost = Text("portalHost", c.PortalHost); c.DefaultAcName = Text("defaultAcName", c.DefaultAcName);
        c.PortalPagePort = Number("portalPagePort", c.PortalPagePort); c.PortalApiPort = Number("portalApiPort", c.PortalApiPort);
        c.AutoCloseSeconds = Number("autoCloseSeconds", c.AutoCloseSeconds);
        return c;
    }

    internal string ToJson()
    {
        var js = new JavaScriptSerializer();
        var fields = new (string Key, object Value)[]
        {
            ("campus", Campus), ("protocol", Protocol), ("carrier", Carrier), ("ssid", Ssid), ("lastSsid", LastSsid), ("username", Username), ("password", Password), ("portalHost", PortalHost),
            ("portalPagePort", PortalPagePort), ("portalApiPort", PortalApiPort), ("defaultAcName", DefaultAcName), ("autoCloseSeconds", AutoCloseSeconds)
        };
        return "{\r\n" + string.Join(",\r\n", fields.Select(f => $"  \"{f.Key}\": {js.Serialize(f.Value)}")) + "\r\n}";
    }
}
