namespace AoC;

[DefaultInput("live")]
public static class Solver
{
    // benchmark results, live input:
    // | Version | Mean (ms) | Mean     | Error    | StdDev   | Median   | Allocated |
    // |-------- |----------:|---------:|---------:|---------:|---------:|----------:|
    // | stack   |  0.042 ms | 41.79 us | 0.419 us | 0.392 us | 41.90 us |         - |
    [ExpectedResult("test1", 16)]
    [ExpectedResult("test2", 33)]
    [ExpectedResult("test3", 55)]
    [ExpectedResult("test4", 103)]
    [ExpectedResult("live", 3546)]
    public static unsafe long SolvePart1(string FilePath)
    {
        ReadOnlySpan<byte> buffer = stackalloc byte[FileIO.GetFileSize(FilePath)];
        FileIO.ReadToBuffer(FilePath, buffer);

        var curr = 0;
        long sum = 0;

        for (var c = 0; c < buffer.Length; c++)
        {
            // get color's distance from 0
            var clr = (char)buffer[c];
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


    // benchmark results, live input:
    // | Version | Mean (ms) | Mean     | Error    | StdDev   | Median   | Allocated |
    // |-------- |----------:|---------:|---------:|---------:|---------:|----------:|
    // | stack   |  0.043 ms | 43.41 us | 0.177 us | 0.165 us | 43.34 us |         - |
    [ExpectedResult("test5", 32)]
    [ExpectedResult("test6", 33)]
    [ExpectedResult("test7", 55)]
    [ExpectedResult("test8", 103)]
    [ExpectedResult("live", 5761)]
    public static unsafe long SolvePart2(string FilePath)
    {
        ReadOnlySpan<byte> buffer = stackalloc byte[FileIO.GetFileSize(FilePath)];
        FileIO.ReadToBuffer(FilePath, buffer);

        // we do not care about program order anymore,
        // we care how much instructions of each color we have
        // and how much we have in total
        Span<int> colors = stackalloc int[6];
        colors.Clear();
        var total = 0;
        for (var c = 0; c < buffer.Length; c++)
        {
            var clr = (char)buffer[c];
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
