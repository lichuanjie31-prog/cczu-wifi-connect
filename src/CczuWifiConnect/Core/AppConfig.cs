using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CczuWifiConnect.Core;

public sealed class AppConfig
{
    public const string DefaultSsid = "CCZU-CMCC", DefaultPortalHost = "211.103.11.101", DefaultAc = "0011.0519.250.00";

    [JsonPropertyName("ssid")] public string Ssid { get; set; } = DefaultSsid;
    [JsonPropertyName("username")] public string Username { get; set; } = "";
    [JsonPropertyName("password")] public string Password { get; set; } = "";
    [JsonPropertyName("portalHost")] public string PortalHost { get; set; } = DefaultPortalHost;
    [JsonPropertyName("portalPagePort")] public int PortalPagePort { get; set; } = 1028;
    [JsonPropertyName("portalApiPort")] public int PortalApiPort { get; set; } = 801;
    [JsonPropertyName("defaultAcName")] public string DefaultAcName { get; set; } = DefaultAc;
    [JsonPropertyName("autoCloseSeconds")] public int AutoCloseSeconds { get; set; } = 3;

    public static string ConfigPath => Path.Combine(AppContext.BaseDirectory, "config.json");
    public static string LogPath => Path.Combine(AppContext.BaseDirectory, "cczu-connect.log");
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static AppConfig LoadOrCreate()
    {
        try
        {
            if (File.Exists(ConfigPath) && JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(ConfigPath), JsonOpts) is { } cfg)
            { cfg.Normalize(); return cfg; }
        }
        catch { }
        var d = new AppConfig(); d.Normalize(); d.TrySave(); return d;
    }

    public void Normalize()
    {
        Ssid = string.IsNullOrWhiteSpace(Ssid) ? DefaultSsid : Ssid.Trim();
        Username = (Username ?? "").Trim();
        Password = (Password ?? "").Trim();
        PortalHost = SanitizeHost(PortalHost);
        PortalPagePort = PortalPagePort is > 0 and <= 65535 ? PortalPagePort : 1028;
        PortalApiPort = PortalApiPort is > 0 and <= 65535 ? PortalApiPort : 801;
        DefaultAcName = string.IsNullOrWhiteSpace(DefaultAcName) ? DefaultAc : DefaultAcName.Trim();
        AutoCloseSeconds = Math.Clamp(AutoCloseSeconds, 0, 60);
    }

    public static string SanitizeHost(string? raw)
    {
        var s = (raw ?? "").Trim();
        if (s.Length == 0) return DefaultPortalHost;
        if (Uri.TryCreate(s.Contains("://", StringComparison.Ordinal) ? s : $"http://{s}", UriKind.Absolute, out var u) && !string.IsNullOrWhiteSpace(u.Host))
            return u.Host;
        var host = s.Split(['/', '?', '#', ':'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        return string.IsNullOrWhiteSpace(host) || host.Any(char.IsWhiteSpace) ? DefaultPortalHost : host;
    }

    public bool TrySave() { try { Normalize(); File.WriteAllText(ConfigPath, JsonSerializer.Serialize(this, JsonOpts)); return true; } catch { return false; } }
}
