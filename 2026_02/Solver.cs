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
}
