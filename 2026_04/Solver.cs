using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace AoC;

[DefaultInput("test")]
[Expected("test", Part1 = 16)]
[Expected("test2", Part2 = 16)]
[Expected("live", Part1 = 8039, Part2 = 1765)]
public static class Solver
{
    // Benchmark: 92.117 microseconds (0.092 117 ms)
    //            error 0.6149 us | stddev 0.5752 us | median 91.935 us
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
                //if (!DoesFit(line, pattern[..p])) continue;
                if (!DoesFitVec256(line, pattern[..p])) continue;

                sum += p;
                break;
            }
        }
        return sum;
    }

    // Benchmark: 6.284 microseconds (0.006 284 ms)
    //            error 0.0353 us | stddev 0.0331 us | median 6.283 us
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
            // check normal vrsion for what those do
            // Vec256 versions were made with Claude assist to help out and check for errors

            //if (HasConflict(code, p)) continue;
            if (HasConflictVec256(code, p)) continue;

            //if (DoesFit(code, pattern[..p])) return p;
            if (DoesFitVec256(code, pattern[..p])) return p;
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


    // true when two known colors that stand exactly p apart are different, so p can not be the pattern length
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

    // the first p colors are the pattern, every next block of p colors is merged into it.
    // '?' in the pattern means that the color of this slot is not known yet
    private static bool DoesFitVec256(ReadOnlySpan<byte> line, Span<byte> pattern)
    {
        var p = pattern.Length;
        line[..p].CopyTo(pattern);

        var unknown = Vector256.Create((byte)'?');
        ref var known = ref MemoryMarshal.GetReference(pattern);

        for (var start = p; start < line.Length; start += p)
        {
            var block = line.Slice(start, Math.Min(p, line.Length - start));
            ref var colors = ref MemoryMarshal.GetReference(block);
            var i = 0;

            if (Vector256.IsHardwareAccelerated)
            {
                for (; i <= block.Length - 32; i += 32)
                {
                    var a = Vector256.LoadUnsafe(ref known, (nuint)i);
                    var b = Vector256.LoadUnsafe(ref colors, (nuint)i);

                    var notKnownYet = Vector256.Equals(a, unknown);
                    var fine = Vector256.Equals(a, b) | notKnownYet | Vector256.Equals(b, unknown);
                    if (fine != Vector256<byte>.AllBitsSet) return false;

                    // take the color from the block where the pattern had none
                    Vector256.ConditionalSelect(notKnownYet, b, a).StoreUnsafe(ref known, (nuint)i);
                }
            }

            // the rest of the block, less than 32 colors
            for (; i < block.Length; i++)
            {
                var a = pattern[i];
                var b = block[i];
                if (a == '?') pattern[i] = b;
                else if (b != '?' && b != a) return false;
            }
        }

        return true;
    }

}
