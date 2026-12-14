namespace CczuWifiConnect.Core;

public enum PortalKind { Eportal, DrcomLocal }

/// <summary>运营商选项：Suffix 会拼在账号后面（如 学号@cmcc）。</summary>
public sealed record Carrier(string Name, string Suffix);

/// <summary>
/// 一个校区的接入方式。Ssid 为空表示「不切换 Wi-Fi，直接用当前已连上的校园 Wi-Fi」。
/// </summary>
public sealed record CampusPreset(string Id, string Name, string Ssid, PortalKind Kind, string Host, int PagePort, int ApiPort, string AcName, IReadOnlyList<Carrier> Carriers, string AcIp = "", string AccountPrefix = "")
{
    public string Protocol => Kind == PortalKind.DrcomLocal ? "drcom" : "eportal";
}

public static class Campuses
{
    // 常州大学与江理工共用常州移动部署的 Dr.COM ePortal 门户，只有 Wi-Fi 名称不同
    public static readonly CampusPreset Cczu = new("cczu", "常州大学", "CCZU-CMCC", PortalKind.Eportal, "211.103.11.101", 1028, 801, "0011.0519.250.00", []);
    public static readonly CampusPreset Jlg = new("jlg", "江理工", "CMCC-JLG", PortalKind.Eportal, "211.103.11.101", 1028, 801, "0011.0519.250.00", []);

    // 常工：学校自建的 Dr.COM 本地认证（GET /drcom/login），宿舍楼 Wi-Fi 名称各不相同，所以不指定 SSID
    public static readonly CampusPreset Czit = new("czit", "常工", "", PortalKind.DrcomLocal, "172.19.0.1", 80, 801, "",
        [new("校园网", ""), new("中国移动", "@cmcc"), new("中国联通", "@unicom"), new("中国电信", "@telecom")]);

    // 徐工程：Dr.COM 4.x 门户（172.16.49.2），Wi-Fi 为 xzit-student；门户 API 的账号格式是 ",0,学号@运营商"，必须选运营商
    public static readonly CampusPreset Xzit = new("xzit", "徐工程", "xzit-student", PortalKind.DrcomLocal, "172.16.49.2", 80, 801, "BRAS",
        [new("中国移动", "@cmcc"), new("中国联通", "@unicom"), new("中国电信", "@telecom")], AcIp: "172.16.49.1", AccountPrefix: ",0,");

    public static readonly IReadOnlyList<CampusPreset> All = [Cczu, Jlg, Czit, Xzit];

    public static CampusPreset? FindById(string? id)
        => All.FirstOrDefault(c => c.Id.Equals((id ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>按 Wi-Fi 名称找校区（不区分大小写）；自定义名称、空名称返回 null。</summary>
    public static CampusPreset? FindBySsid(string? ssid)
    {
        var s = (ssid ?? "").Trim();
        return s.Length == 0 ? null : All.FirstOrDefault(c => c.Ssid.Length > 0 && c.Ssid.Equals(s, StringComparison.OrdinalIgnoreCase));
    }

    public static string DisplayName(AppConfig cfg) => (FindById(cfg.Campus) ?? FindBySsid(cfg.Ssid))?.Name ?? "校园网";
}
