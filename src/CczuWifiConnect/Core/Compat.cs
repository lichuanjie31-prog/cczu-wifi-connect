using System.Diagnostics;

namespace CczuWifiConnect.Core;

/// <summary>.NET Framework 4.8 缺少的少量方法。</summary>
internal static class Compat
{
    private static readonly Random Rng = new();

    public static long TickMs => Stopwatch.GetTimestamp() / (Stopwatch.Frequency / 1000);
    public static int NextRandom(int min, int max) { lock (Rng) return Rng.Next(min, max); }
    public static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    public static double Clamp(double value, double min, double max) => value < min ? min : value > max ? max : value;
    public static bool IsAsciiLetterOrDigit(char c) => c is >= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z';
    public static bool IsAsciiHexDigit(char c) => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';
    public static bool Contains(this string s, string value, StringComparison comparison) => s.IndexOf(value, comparison) >= 0;
}
