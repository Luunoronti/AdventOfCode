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
        var FileSize = FileIO.GetFileSize(FilePath);
        ReadOnlySpan<byte> Buffer = stackalloc byte[FileSize];
        FileIO.ReadToBuffer(FilePath, Buffer);

        const int MaxValue = 1024;
        Span<int> Counts = stackalloc int[MaxValue];
        Counts.Clear();

        var c = 0;
        while (c < Buffer.Length)
        {
            // skip line endings
            if (Buffer[c] < '0' || Buffer[c] > '9')
            {
                c++;
                continue;
            }

            var num = 0;
            while (c < Buffer.Length && Buffer[c] >= '0' && Buffer[c] <= '9')
            {
                num = num * 10 + (Buffer[c++] - '0');
            }

            Counts[num]++;
        }

        // three best groups so far, Best1 is the best one
        var Best1Value = 0;
        var Best2Value = 0;
        var Best3Value = 0;
        var Best1Score = int.MinValue;
        var Best2Score = int.MinValue;
        var Best3Score = int.MinValue;

        for (var Value = 0; Value < MaxValue; Value++)
        {
            var Count = Counts[Value];
            if (Count == 0) continue;

            // for least frequent we flip the sign, so the same comparisons work
            var Score = LeastFrequent ? -Count : Count;

            if (Score > Best1Score)
            {
                // new best, move the other two one place down
                Best3Value = Best2Value;
                Best3Score = Best2Score;
                Best2Value = Best1Value;
                Best2Score = Best1Score;
                Best1Value = Value;
                Best1Score = Score;
            }
            else if (Score > Best2Score)
            {
                Best3Value = Best2Value;
                Best3Score = Best2Score;
                Best2Value = Value;
                Best2Score = Score;
            }
            else if (Score > Best3Score)
            {
                Best3Value = Value;
                Best3Score = Score;
            }
        }

        return (long)Best1Value * Best2Value * Best3Value;
    }
}
