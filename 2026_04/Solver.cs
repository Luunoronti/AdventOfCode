using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace AoC;

[DefaultInput("test")]
[Expected("test", Part1 = 16)]
[Expected("test2", Part2 = 16)]
[Expected("live", Part1 = 8039, Part2 = 1765)]
public static class Solver
{
    // Benchmark: 98.80 microseconds (0.098 800 ms)
    //            error 0.311 us | stddev 0.291 us | median 98.72 us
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

    // Benchmark: 71.06 microseconds (0.071 060 ms)
    //            error 0.381 us | stddev 0.357 us | median 71.07 us
    //            no heap bytes allocated
    public static long SolvePart2(string FilePath, ReadOnlySpan<byte> FileContent)
    {
        var code = FileIO.MergeLines(FileContent, stackalloc byte[FileContent.Length]);
        var len = code.Length;

        Span<byte> pattern = stackalloc byte[len];

        for (var p = 1; p <= len; p++)
        {
            // HasConflict calls are not required
            // and are here for optimization only
            
            //if (HasConflict(code, p)) continue;  // this makes the solver 4 times faster
            if (HasConflictVec256(code, p)) continue;  // this makes the solver 10 times faster

            if (DoesFit(code, pattern[..p])) return p;
        }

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

    
    private static bool HasConflict(ReadOnlySpan<byte> line, int p)
    {
        for (var i = 0; i + p < line.Length; i++)
        {
            var a = line[i];
            var b = line[i + p];
            if (a != b && a != '?' && b != '?') return true;
        }
        return false;
    }


    private static bool HasConflictVec256(ReadOnlySpan<byte> line, int p)
    {
        var pairs = line.Length - p;
        var i = 0;

        if (Vector256.IsHardwareAccelerated && pairs >= 32)
        {
            ref var first = ref MemoryMarshal.GetReference(line);
            var unknown = Vector256.Create((byte)'?');

            // 32 pairs at once. the last byte read is i + p + 31, still inside the line
            for (; i <= pairs - 32; i += 32)
            {
                var a = Vector256.LoadUnsafe(ref first, (nuint)i);
                var b = Vector256.LoadUnsafe(ref first, (nuint)(i + p));

                // pair is fine when both are equal or at least one of them is unknown
                var fine = Vector256.Equals(a, b) | Vector256.Equals(a, unknown) | Vector256.Equals(b, unknown);
                if (fine != Vector256<byte>.AllBitsSet) return true;
            }
        }

        // the rest, less than 32 pairs
        for (; i < pairs; i++)
        {
            var a = line[i];
            var b = line[i + p];
            if (a != b && a != '?' && b != '?') return true;
        }

        return false;
    }

}
