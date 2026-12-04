namespace AoC;

[DefaultInput("test")]
[Expected("test", Part1 = 16)]
[Expected("test2", Part2 = 16)]
[Expected("live", Part1 = 8039, Part2 = 1765)]
public static class Solver
{
    // Benchmark: 100.6 microseconds (0.100 600 ms)
    //            error 0.51 us | stddev 0.46 us | median 100.6 us
    //            no heap bytes allocated
    public static long SolvePart1(string FilePath, ReadOnlySpan<byte> FileContent)
    {
        Span<byte> pattern = FileContent.Length <= short.MaxValue ? stackalloc byte[FileContent.Length] : new byte[FileContent.Length];

        var sum = 0;
        var rest = FileContent;

        while (FileIO.TryReadLine(ref rest, out var line, SkipEmpty: true))
        {
            for (var p = 1; p <= line.Length; p++)
            {
                if (!DoesFit(line, pattern[..p])) continue;

                sum += p;
                break;
            }
        }
        return sum;
    }

    // Benchmark: 898.1 microseconds (0.898 100 ms)
    //            error 2.11 us | stddev 1.87 us | median 898.0 us
    //            no heap bytes allocated
    public static long SolvePart2(string FilePath, ReadOnlySpan<byte> FileContent)
    {
        var code = FileIO.MergeLines(FileContent, stackalloc byte[FileContent.Length]);
        var len = code.Length;

        Span<byte> pattern = stackalloc byte[len];

        for (var p = 1; p <= len; p++)
            if (DoesFit(code, pattern[..p])) return p;

        return 0;
    }


    private static bool DoesFit(ReadOnlySpan<byte> line, Span<byte> pattern)
    {
        pattern.Clear();

        var slot = 0;
        for (var i = 0; i < line.Length; i++)
        {
            var clr = line[i];
            if (clr != '?')
            {
                if (pattern[slot] == 0) pattern[slot] = clr;
                else if (pattern[slot] != clr) return false;
            }

            slot++;
            if (slot == pattern.Length) slot = 0;
        }
        return true;
    }

}
