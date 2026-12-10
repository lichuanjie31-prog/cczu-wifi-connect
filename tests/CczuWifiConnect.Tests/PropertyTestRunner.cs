using System.Diagnostics;

namespace CczuWifiConnect.Tests;

public static class Prop
{
    public static int PassedSuites { get; private set; }
    public static int TotalCases { get; private set; }
    public static int FailedSuites { get; private set; }

    public static void ForAll<T>(string name, int iterations, Func<Random, T> gen, Func<T, (bool Ok, string? Reason)> check, int seed = 20261210)
    {
        var rng = new Random(seed);
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++)
        {
            var sample = gen(rng);
            var (ok, reason) = check(sample);
            if (!ok)
            {
                FailedSuites++;
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"[FAIL] {name} (case #{i}, seed={seed}): {reason} | sample={sample}");
                Console.ResetColor();
                return;
            }
        }
        sw.Stop();
        PassedSuites++;
        TotalCases += iterations;
        Console.WriteLine($"[PASS] {name} ({iterations} cases, {sw.ElapsedMilliseconds} ms)");
    }

    public static async Task CheckAsync(string name, Func<Task<(bool Ok, string? Reason)>> body)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var (ok, reason) = await body();
            sw.Stop();
            if (!ok)
            {
                FailedSuites++;
                Console.WriteLine($"[FAIL] {name}: {reason}");
                return;
            }
            PassedSuites++;
            TotalCases++;
            Console.WriteLine($"[PASS] {name} ({sw.ElapsedMilliseconds} ms)");
        }
        catch (Exception ex)
        {
            FailedSuites++;
            Console.WriteLine($"[FAIL] {name}: {ex.Message}");
        }
    }
}
