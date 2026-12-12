namespace CczuWifiConnect.Core;

public sealed record CampusPreset(string Name, string Ssid);

/// <summary>已支持的校区。各校区共用同一套认证门户，目前只有 Wi-Fi 名称不同。</summary>
public static class Campuses
{
    public static readonly CampusPreset Cczu = new("常州大学", "CCZU-CMCC");
    public static readonly CampusPreset Jlg = new("江理工", "CMCC-JLG");
    public static readonly IReadOnlyList<CampusPreset> All = [Cczu, Jlg];

    /// <summary>按 Wi-Fi 名称找校区（不区分大小写）；自定义名称返回 null。</summary>
    public static CampusPreset? FindBySsid(string? ssid)
        => All.FirstOrDefault(c => c.Ssid.Equals((ssid ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    public static string DisplayName(string? ssid) => FindBySsid(ssid)?.Name ?? "校园网";
}
