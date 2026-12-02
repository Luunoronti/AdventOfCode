namespace AoC;

[DefaultInput("live")]
public static class Solver
{
    // benchmark results, live input:
    // | Version | Mean (ms) | Mean     | Error    | StdDev   | Median   | Gen0    | Gen1   | Allocated |
    // |-------- |----------:|---------:|---------:|---------:|---------:|--------:|-------:|----------:|
    // | stack   |  0.046 ms | 46.38 us | 0.354 us | 0.314 us | 46.49 us |       - |      - |         - |
    // | linq    |  0.090 ms | 90.30 us | 0.623 us | 0.553 us | 90.13 us | 12.8174 | 5.0049 | 237.49 KB |
    [ExpectedResult("test", 186276)]
    [ExpectedResult("live", 126865256)]
    public static unsafe long SolvePart1(string FilePath)
    {
        return Solve(FilePath, false);

        // return System.IO.File.ReadAllLines(FilePath)
        //     .Select(long.Parse)
        //     .GroupBy(n => n)
        //     .OrderByDescending(g => g.Count())
        //     .Take(3)
        //     .Aggregate(1L, (s, k) => s * k.Key);
    }

    // benchmark results, live input:
    // | Version | Mean (ms) | Mean     | Error    | StdDev   | Median   | Gen0    | Gen1   | Allocated |
    // |-------- |----------:|---------:|---------:|---------:|---------:|--------:|-------:|----------:|
    // | stack   |  0.046 ms | 46.15 us | 0.440 us | 0.412 us | 46.10 us |       - |      - |         - |
    // | linq    |  0.090 ms | 90.34 us | 0.630 us | 0.559 us | 90.45 us | 12.8174 | 5.0049 | 237.49 KB |
    [ExpectedResult("test", 193050)]
    [ExpectedResult("live", 22929900)]
    public static unsafe long SolvePart2(string FilePath)
    {
        return Solve(FilePath, true);

        // return System.IO.File.ReadAllLines(FilePath)
        //     .Select(long.Parse)
        //     .GroupBy(n => n)
        //     .OrderBy(g => g.Count())
        //     .Take(3)
        //     .Aggregate(1L, (s, k) => s * k.Key);
    }

    private static long Solve(string FilePath, bool LeastFrequent)
    {
        var fileSize = FileIO.GetFileSize(FilePath);
        ReadOnlySpan<byte> buffer = stackalloc byte[fileSize];
        FileIO.ReadToBuffer(FilePath, buffer);

        const int MaxValue = 1024;
        Span<int> counts = stackalloc int[MaxValue];
        counts.Clear();

        var c = 0;
        while (c < buffer.Length)
        {
            // skip line endings
            if (buffer[c] < '0' || buffer[c] > '9')
            {
                c++;
                continue;
            }

            var num = 0;
            while (c < buffer.Length && buffer[c] >= '0' && buffer[c] <= '9')
            {
                num = num * 10 + (buffer[c++] - '0');
            }

            counts[num]++;
        }

        // find 3 best
        var best1val = 0;
        var best2val = 0;
        var best3val = 0;
        var best1s = int.MinValue;
        var best2s = int.MinValue;
        var best3s = int.MinValue;

        for (var i = 0; i < MaxValue; i++)
        {
            var n = counts[i];
            if (n == 0) continue;

            // if LeastFrequent, flip the sign, so same comparisons work
            n = LeastFrequent ? -n : n;

            if (n > best1s)
            {
                best3val = best2val;
                best2val = best1val;
                best1val = i;
                best3s = best2s;
                best2s = best1s;
                best1s = n;
            }
            else if (n > best2s)
            {
                best3val = best2val;
                best2val = i;
                best3s = best2s;
                best2s = n;
            }
            else if (n > best3s)
            {
                best3val = i;
                best3s = n;
            }
        }

        return (long)best1val * best2val * best3val;
    }
}
