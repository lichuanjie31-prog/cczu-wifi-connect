using Microsoft.Win32;

namespace CczuWifiConnect.Core;

/// <summary>开机自启动：写当前用户的 Run 启动项，不需要管理员权限。</summary>
public static class AutoStart
{
    public const string Argument = "--startup";
    private const string ValueName = "CCZU-WiFi-Connect";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // 任务管理器「启动应用」里的禁用标记，首字节为奇数表示已禁用
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private static string Command => $"\"{System.Reflection.Assembly.GetEntryAssembly()?.Location}\" {Argument}";

    /// <summary>只有启动项指向当前这个 exe 且未被系统禁用，才算已开启（exe 挪过位置后需要重新打开开关）。</summary>
    public static bool IsEnabled()
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            if (run?.GetValue(ValueName) is not string cmd || !cmd.Equals(Command, StringComparison.OrdinalIgnoreCase)) return false;
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return approved?.GetValue(ValueName) is not byte[] { Length: > 0 } flag || (flag[0] & 1) == 0;
        }
        catch { return false; }
    }

    public static bool TrySet(bool enabled, out string error)
    {
        error = "";
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled) run.SetValue(ValueName, Command);
            else run.DeleteValue(ValueName, false);
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, true);
            approved?.DeleteValue(ValueName, false);
            return true;
        }
        catch (Exception ex) { error = ex.Message; return false; }
    }

    /// <summary>静默启动结束后是否要弹窗：连上了、或根本没连上校园 Wi-Fi（多半不在学校）都不打扰。</summary>
    internal static bool NeedsWindow(ConnectionSnapshot result)
        => result.Phase == ConnectionPhase.Failed && (result.IsCredentialError || result.ActiveStep > 1);
}
