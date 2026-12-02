using System.Numerics;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

// the original versions are kept below the early returns on purpose, so "unreachable code" is expected here
#pragma warning disable CS0162

namespace AoC;

[DefaultInput("live")]
[Expected("test1", Part1 = 16)]
[Expected("test2", Part1 = 11)]
[Expected("test3", Part1 = 30)]
[Expected("test4", Part1 = 35)]
[Expected("test5", Part2 = 32)]
[Expected("test6", Part2 = 33)]
[Expected("test7", Part2 = 55)]
[Expected("test8", Part2 = 103)]
[Expected("live",  Part1 = 3546, Part2 = 5761)]
public static class Solver
{
    // Benchmark: 876.4 nanoseconds (0.000 876 ms)
    //            error 6.46 ns | stddev 6.04 ns | median 878.7 ns
    //            no heap bytes allocated
    public static long SolvePart1(string FilePath, ReadOnlySpan<byte> FileContent)
    {
        return SolvePart1Vector(FileContent);

        var curr = 0;
        long sum = 0;

        for (var c = 0; c < FileContent.Length; c++)
        {
            // get color's distance from 0
            var clr = (char)FileContent[c];
            var target = clr switch
            {
                'r' => 0,
                'o' => 1,
                'y' => 2,
                'g' => 3,
                'b' => 4,
                'v' => 5,
                _ => -1
            };
            if (target < 0) break;

            // distance from current to specified color
            var dist = (target - curr + 5) % 6 + 1;

            sum += dist;
            curr = target;
        }

        return sum;
    }


    // Benchmark: 2.800 microseconds (0.002 800 ms)
    //            error 0.016 us | stddev 0.015 us | median 2.797 us
    //            no heap bytes allocated
    public static long SolvePart2(string FilePath, ReadOnlySpan<byte> FileContent)
    {
        return SolvePart2Vector(FileContent);

        // we do not care about program order anymore,
        // we care how much instructions of each color we have
        // and how much we have in total
        Span<int> colors = stackalloc int[6];
        colors.Clear();
        var total = 0;
        for (var c = 0; c < FileContent.Length; c++)
        {
            var clr = (char)FileContent[c];
            var clrIndex = clr switch
            {
                'r' => 0,
                'o' => 1,
                'y' => 2,
                'g' => 3,
                'b' => 4,
                'v' => 5,
                _ => -1
            };
            if (clrIndex < 0) break;
            colors[clrIndex]++;
            total++;
        }

        var curr = 0;
        long sum = 0;

        while(total > 0)
        {
            // look for the longest possible move
            for (var dist = 6; dist >= 1; dist--)
            {
                var target = (curr + dist) % 6;

                // if no colors of this distance are left, try one less
                if (colors[target] == 0) continue;

                // we have the color, use it and advance
                colors[target]--;
                total--; // we have used one color
                sum += dist;
                curr = target;

                // go back, look for next best move
                break;
            }
        }

        return sum;
    }

    // Part 1, 32 instructions at a time (AVX2).
    // The cost of an instruction depends only on its color and on the color before it,
    // so the costs can be computed independently of each other and then summed.
    //
    // Benchmark: 37.40 nanoseconds (0.000 037 ms)
    //            error 0.261 ns | stddev 0.232 ns | median 37.42 ns
    //            no heap bytes allocated
    private static unsafe long SolvePart1Vector(ReadOnlySpan<byte> FileContent)
    {
        if (!Avx2.IsSupported) throw new PlatformNotSupportedException("AVX2 is needed");

        var length = FileContent.Length;
        if (length == 0) return 0;

        // (letter >> 1) & 15 is different for each of the six letters: b=1 g=3 o=7 r=9 v=11 y=12
        // slot:                             0  b  2  g  4  5  6  o  8  r 10  v  y 13 14 15
        var colorHalf = Vector128.Create((byte)0, 4, 0, 3, 0, 0, 0, 1, 0, 0, 0, 5, 2, 0, 0, 0);
        // the letter each slot stands for; the other slots hold a byte that can never land in them,
        // so comparing with the input tells colors from everything else (line ending, zero padding)
        var letterHalf = Vector128.Create((byte)0xFF, (byte)'b', 0xFF, (byte)'g', 0xFF, 0xFF, 0xFF, (byte)'o', 0xFF, (byte)'r', 0xFF, (byte)'v', (byte)'y', 0xFF, 0xFF, 0);
        // (target - curr + 5) is 0..10, the cost is that modulo 6, plus 1
        var costHalf = Vector128.Create((byte)1, 2, 3, 4, 5, 6, 1, 2, 3, 4, 5, 0, 0, 0, 0, 0);

        var colorOfSlot = Vector256.Create(colorHalf, colorHalf);
        var letterOfSlot = Vector256.Create(letterHalf, letterHalf);
        var costOfStep = Vector256.Create(costHalf, costHalf);
        var lowNibble = Vector256.Create((byte)0x0F);
        var five = Vector256.Create((byte)5);

        // the last, shorter block is copied here; the zeros after it are not colors, so the program ends there
        var tail = stackalloc byte[64];
        new Span<byte>(tail, 64).Clear();

        fixed (byte* content = FileContent)
        {
            // the first instruction starts from color 0 and has nothing before it, so it is done by hand
            var first = content[0] switch
            {
                (byte)'r' => 0,
                (byte)'o' => 1,
                (byte)'y' => 2,
                (byte)'g' => 3,
                (byte)'b' => 4,
                (byte)'v' => 5,
                _ => -1
            };
            if (first < 0) return 0;
            long sum = (first + 5) % 6 + 1;

            var sums = Vector256<long>.Zero;

            // i is the first instruction of the block, the one before it is always there
            var i = 1;
            while (true)
            {
                var block = content + i - 1;
                if (i + 32 > length)
                {
                    FileContent.Slice(i - 1).CopyTo(new Span<byte>(tail, 64));
                    block = tail;
                }

                var before = Avx.LoadVector256(block);
                var current = Avx.LoadVector256(block + 1);

                var slotBefore = Avx2.And(Avx2.ShiftRightLogical(before.AsUInt16(), 1).AsByte(), lowNibble);
                var slotCurrent = Avx2.And(Avx2.ShiftRightLogical(current.AsUInt16(), 1).AsByte(), lowNibble);

                // one bit per byte, set when the byte is a color
                var colors = (uint)Avx2.MoveMask(Avx2.CompareEqual(Avx2.Shuffle(letterOfSlot, slotCurrent), current));

                var step = Avx2.Add(Avx2.Subtract(Avx2.Shuffle(colorOfSlot, slotCurrent), Avx2.Shuffle(colorOfSlot, slotBefore)), five);
                var costs = Avx2.Shuffle(costOfStep, step);

                if (colors != uint.MaxValue)
                {
                    // the program ends inside this block: keep only the instructions before the end
                    var count = BitOperations.TrailingZeroCount(~colors);
                    var keep = Avx2.CompareGreaterThan(Vector256.Create((sbyte)count), Vector256<sbyte>.Indices).AsByte();
                    costs = Avx2.And(costs, keep);
                    sums = Avx2.Add(sums, Avx2.SumAbsoluteDifferences(costs, Vector256<byte>.Zero).AsInt64());
                    break;
                }

                sums = Avx2.Add(sums, Avx2.SumAbsoluteDifferences(costs, Vector256<byte>.Zero).AsInt64());
                i += 32;
            }

            return sum + Vector256.Sum(sums);
        }
    }

    // Part 2: the colors are counted 32 bytes at a time (AVX2), and then the program is not walked
    // instruction by instruction. The longest move is 6, which stays on the same color. So once we
    // arrive on a color, all its other instructions follow at 6 each, and only then do we look for
    // the next color. That is at most six jumps for the whole program.
    //
    // Benchmark: 92.15 nanoseconds (0.000 092 ms)
    //            error 0.254 ns | stddev 0.198 ns | median 92.17 ns
    //            no heap bytes allocated
    private static unsafe long SolvePart2Vector(ReadOnlySpan<byte> FileContent)
    {
        if (!Avx2.IsSupported) throw new PlatformNotSupportedException("AVX2 is needed");

        var length = FileContent.Length;

        var red = Vector256.Create((byte)'r');
        var orange = Vector256.Create((byte)'o');
        var yellow = Vector256.Create((byte)'y');
        var green = Vector256.Create((byte)'g');
        var blue = Vector256.Create((byte)'b');
        var violet = Vector256.Create((byte)'v');

        Span<long> colors = stackalloc long[6];
        colors.Clear();

        // the last, shorter block is copied here; the zeros after it are not colors, so the program ends there
        var tail = stackalloc byte[32];
        new Span<byte>(tail, 32).Clear();

        fixed (byte* content = FileContent)
        {
            var i = 0;
            while (true)
            {
                var block = content + i;
                if (i + 32 > length)
                {
                    FileContent.Slice(i).CopyTo(new Span<byte>(tail, 32));
                    block = tail;
                }

                var current = Avx.LoadVector256(block);

                // one bit per byte, set when the byte is that color
                var isRed = (uint)Avx2.MoveMask(Avx2.CompareEqual(current, red));
                var isOrange = (uint)Avx2.MoveMask(Avx2.CompareEqual(current, orange));
                var isYellow = (uint)Avx2.MoveMask(Avx2.CompareEqual(current, yellow));
                var isGreen = (uint)Avx2.MoveMask(Avx2.CompareEqual(current, green));
                var isBlue = (uint)Avx2.MoveMask(Avx2.CompareEqual(current, blue));
                var isViolet = (uint)Avx2.MoveMask(Avx2.CompareEqual(current, violet));

                // when the program ends inside this block, only the bytes before the end are counted
                var isColor = isRed | isOrange | isYellow | isGreen | isBlue | isViolet;
                var ends = isColor != uint.MaxValue;
                var keep = ends ? (1u << BitOperations.TrailingZeroCount(~isColor)) - 1 : uint.MaxValue;

                colors[0] += BitOperations.PopCount(isRed & keep);
                colors[1] += BitOperations.PopCount(isOrange & keep);
                colors[2] += BitOperations.PopCount(isYellow & keep);
                colors[3] += BitOperations.PopCount(isGreen & keep);
                colors[4] += BitOperations.PopCount(isBlue & keep);
                colors[5] += BitOperations.PopCount(isViolet & keep);

                if (ends) break;
                i += 32;
            }
        }

        var curr = 0;
        long sum = 0;

        while (true)
        {
            // look for the longest possible move
            var dist = 6;
            while (dist >= 1 && colors[(curr + dist) % 6] == 0) dist--;

            // no colors left at all
            if (dist == 0) return sum;

            // one move to get to this color, then all its other instructions at 6 each
            var target = (curr + dist) % 6;
            sum += dist + 6 * (colors[target] - 1);
            colors[target] = 0;
            curr = target;
        }
    }
}
