using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CczuWifiConnect.Core;

public static partial class AppLogger
{
    private const long MaxLogBytes = 256 * 1024;
    private static readonly ConcurrentQueue<string> Queue = new();
    private static int _draining;

    [GeneratedRegex(@"(user_password|password|passwd|pwd|upass)=([^&\s]+)", RegexOptions.IgnoreCase)] private static partial Regex QuerySecretRe();
    [GeneratedRegex(@"(""(?:user_password|password|passwd|pwd|upass)""\s*:\s*"")((?:\\.|[^""])*)("")", RegexOptions.IgnoreCase)] private static partial Regex JsonSecretRe();

    public static string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        if (text.IndexOf("pass", StringComparison.OrdinalIgnoreCase) < 0 && text.IndexOf("pwd", StringComparison.OrdinalIgnoreCase) < 0) return text;
        return JsonSecretRe().Replace(QuerySecretRe().Replace(text, "$1=***"), "$1***$3");
    }

    public static void Info(string m) => Enqueue("INFO", m);
    public static void Warn(string m) => Enqueue("WARN", m);
    public static void Error(string m) => Enqueue("ERR ", m);
    public static void Flush() => Drain();

    private static void Enqueue(string level, string msg)
    {
        Queue.Enqueue($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {Redact(msg)}{Environment.NewLine}");
        if (Interlocked.Exchange(ref _draining, 1) == 0) ThreadPool.UnsafeQueueUserWorkItem(_ => Drain(), null);
    }

    private static void Drain()
    {
        try
        {
            while (true)
            {
                var sb = new StringBuilder();
                while (Queue.TryDequeue(out var line)) sb.Append(line);
                if (sb.Length > 0)
                {
                    try
                    {
                        var path = AppConfig.LogPath;
                        var info = new FileInfo(path);
                        if (info.Exists && info.Length > MaxLogBytes) File.WriteAllText(path, sb.ToString());
                        else File.AppendAllText(path, sb.ToString());
                    }
                    catch { }
                }
                Volatile.Write(ref _draining, 0);
                if (Queue.IsEmpty || Interlocked.Exchange(ref _draining, 1) != 0) break;
            }
        }
        catch { Volatile.Write(ref _draining, 0); }
    }
}
