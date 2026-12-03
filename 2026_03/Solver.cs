namespace AoC;

#pragma warning disable CS0162

[DefaultInput("live")]

[Expected("live", Part1 = 327, Part2 = 1242)]

[Expected("test01", Part1 = 1)]
[Expected("test02", Part1 = 1)]
[Expected("test03", Part1 = 1)]
[Expected("test04", Part1 = 1)]

[Expected("test05", Part1 = 2)]
[Expected("test06", Part1 = 2)]
[Expected("test07", Part1 = 2)]
[Expected("test08", Part1 = 2)]

[Expected("test09", Part1 = 5)]

[Expected("test10", Part1 = 30)]

[Expected("test11", Part2 = 1)]
[Expected("test12", Part2 = 1)]
[Expected("test13", Part2 = 1)]
[Expected("test14", Part2 = 1)]

[Expected("test15", Part2 = 6)]
[Expected("test16", Part2 = 6)]

[Expected("test17", Part2 = 5)]

[Expected("test18", Part2 = 196)]

public static class Solver
{
    // Benchmark: 76.68 microseconds (0.076 680 ms)
    //            error 0.556 us | stddev 0.520 us | median 76.64 us
    //            no heap bytes allocated
    public static long SolvePart1(string FilePath, ReadOnlySpan<byte> FileContent)
    {
        var stride = FileContent.IndexOf((byte)'\n') + 1;
        if (stride == 0) return 0;

        var width = stride - 1;
        if (width > 0 && FileContent[width - 1] == '\r') width--;
        if (width == 0) return 0;

        var height = FileIO.GetLinesCount(FileContent);

        var sum = 0L;

        for (var y = 0; y < height; y++)
        {
            var row = y * stride;
            for (var x = 0; x < width; x++)
            {
                if (FileContent[row + x] != '#') continue;
                var max = Math.Min(width - 1 - x, height - 1 - y);
                for (var s = 1; s <= max; s++)
                {
                    if (FileContent[row + x + s] != '#') continue;
                    var bottom = row + s * stride;
                    if (FileContent[bottom + x] != '#') continue;
                    if (FileContent[bottom + x + s] != '#') continue;

                    sum++;
                }
            }
        }

        return sum;
    }

    // Benchmark: 2.202 milliseconds (2.201 580 ms)
    //            error 7.167 us | stddev 6.353 us | median 2,200.31 us
    //            no heap bytes allocated
    public static long SolvePart2_OG_Slow(string FilePath, ReadOnlySpan<byte> FileContent)
    {
        var stride = FileContent.IndexOf((byte)'\n') + 1;
        if (stride == 0) return 0;

        var width = stride - 1;
        if (width > 0 && FileContent[width - 1] == '\r') width--;
        if (width == 0) return 0;

        var height = FileIO.GetLinesCount(FileContent);

        var sum = 0L;

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (FileContent[y * stride + x] != '#') continue;
                var maxdy = Math.Min(x, height - 1 - y);
                for (var dy = 0; dy <= maxdy; dy++)
                {
                    var maxdx = Math.Min(width - 1 - x, height - 1 - y - dy);
                    for (var dx = 1; dx <= maxdx; dx++)
                    {
                        var ba = (y + dy) * stride + x + dx;
                        if (FileContent[ba] != '#') continue;

                        var da = (y + dx) * stride + x - dy;
                        if (FileContent[da] != '#') continue;

                        var cb = (y + dy + dx) * stride + x + dx - dy;
                        if (FileContent[cb] != '#') continue;

                        sum++;
                    }
                }
            }
        }
        return sum;
    }


    // Benchmark: 522.4 microseconds (0.522 370 ms)
    //            error 4.268 us | stddev 3.783 us | median 521.38 us
    //            no heap bytes allocated
    public static long SolvePart2(string FilePath, ReadOnlySpan<byte> FileContent)
    {
        var stride = FileContent.IndexOf((byte)'\n') + 1;
        if (stride == 0) return 0;

        var width = stride - 1;
        if (width > 0 && FileContent[width - 1] == '\r') width--;
        if (width == 0) return 0;

        var height = FileIO.GetLinesCount(FileContent);
        var treesCount = FileContent.Count((byte)'#');

        var widthP1 = width + 1;
        var tableSizeP1 = height * widthP1;

        // x (column) of each tree
        Span<int> treeXc = treesCount <= short.MaxValue ? stackalloc int[treesCount] : new int[treesCount];
        // after[row,x] > index (to treeXc) of the first tree of this row at column x or later
        Span<int> after = tableSizeP1 <= short.MaxValue ? stackalloc int[tableSizeP1] : new int[tableSizeP1];

        var n = 0;
        for (var y = 0; y < height; y++)
        {
            var row = FileContent.Slice(y * stride, width);
            var tableRow = y * widthP1;
            for (var x = 0; x < width; x++)
            {
                after[tableRow + x] = n;
                if (row[x] == '#') treeXc[n++] = x;
            }
            after[tableRow + width] = n;
        }

        var sum = 0L;
        for (var y = 0; y < height; y++)
        {
            var rowsBelow = height - 2 - y;
            var rowEnd = after[y * widthP1 + width];
            for (var a = after[y * widthP1]; a < rowEnd; a++)
            {
                var x = treeXc[a];
                var maxdy = Math.Min(x, rowsBelow);

                for (var dy = 0; dy <= maxdy; dy++)
                {
                    var maxdx = height - 1 - y - dy;
                    var tableRow = (y + dy) * widthP1;

                    // trees of a row in columns c1..c2 -> treeXc[after[row,c1]] up to but not including treeXc[after[row,c2+1]]
                    var b = after[tableRow + x + 1];
                    var bEnd = after[tableRow + Math.Min(x + maxdx, width - 1) + 1];

                    for (; b < bEnd; b++)
                    {
                        var dx = treeXc[b] - x;

                        var da = (y + dx) * stride + x - dy;
                        if (FileContent[da] != '#') continue;

                        var cb = (y + dy + dx) * stride + x + dx - dy;
                        if (FileContent[cb] != '#') continue;

                        sum++;
                    }

                }

            }
        }
        return sum;
    }
}
