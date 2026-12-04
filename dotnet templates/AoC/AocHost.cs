using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Filters;
using BenchmarkDotNet.Loggers;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;
using Perfolizer.Horology;
namespace AoC;


public static class AocHost
{
    public static async Task RunAsync(string[] Args, Type SolverType)
    {
        var DefaultInputKind = GetDefaultInputKind(SolverType);
        AocConfig Config = AocConfig.Parse(Args, DefaultInputKind);

        if (Config.Benchmark)
        {
            var BenchmarkArgs = FilterBenchmarkArgs(Args);
            BenchmarkRunner.Run<AocBenchmarks>(CreateBenchmarkConfig(), BenchmarkArgs);
            return;
        }

        var Title = await AocTitle.TryGetTitleAsync(Config);

        if (string.Equals(Config.InputKind, AllInputs, StringComparison.OrdinalIgnoreCase))
        {
            await RunAllAsync(Config, SolverType, Title);
            return;
        }

        await AocInput.EnsureExistsAsync(Config);
        var Results = SolveInput(SolverType, Config, OnlyExpected: false);

        PrintHeader(Config, Title);
        foreach (var Result in Results)
            PrintResult(Result.Name, Result.Value, Result.Expected);
    }

    // BenchmarkDotNet's defaults, with our console logger in place of the default one.
    // the rest (columns, filter) comes from the [Config] attribute on AocBenchmarks
    private static IConfig CreateBenchmarkConfig()
    {
        var Defaults = DefaultConfig.Instance;
        return ManualConfig.CreateEmpty()
            .AddColumnProvider(Defaults.GetColumnProviders().ToArray())
            .AddExporter(Defaults.GetExporters().ToArray())
            .AddAnalyser(Defaults.GetAnalysers().ToArray())
            .AddValidator(Defaults.GetValidators().ToArray())
            .AddLogger(new UnitUnderTableLogger());
    }

    // --input=all (or [DefaultInput("all")]) runs every input that has an [Expected] attribute
    private const string AllInputs = "all";

    // Runs the inputs in the order of the [Expected] attributes.
    // For each input only the parts given in its attribute are run, so every printed result is either green or red.
    private static async Task RunAllAsync(AocConfig Config, Type SolverType, string? Title)
    {
        PrintHeader(Config, Title);

        var InputKinds = SolverType.GetCustomAttributes<ExpectedAttribute>(inherit: false)
            .Select(Attr => Attr.InputKind)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (InputKinds.Count == 0)
        {
            Console.WriteLine($"{SolverType.Name} has no [Expected] attributes, nothing to run.");
            return;
        }

        var Passed = 0;
        var Total = 0;
        foreach (var InputKind in InputKinds)
        {
            var InputConfig = Config.WithInputKind(InputKind);
            Console.WriteLine(InputKind);

            try
            {
                await AocInput.EnsureExistsAsync(InputConfig);
            }
            catch (Exception Error)
            {
                // a missing input does not stop the other inputs
                var OldColor = Console.ForegroundColor;
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"  {Error.Message}");
                Console.ForegroundColor = OldColor;
                continue;
            }

            foreach (var Result in SolveInput(SolverType, InputConfig, OnlyExpected: true))
            {
                PrintResult("  " + Result.Name, Result.Value, Result.Expected);
                Total++;
                if (Result.Value.ToString() == Result.Expected) Passed++;
            }
        }

        Console.WriteLine(new string('-', 40));
        Console.WriteLine($"{Passed} of {Total} as expected");
    }

    // Runs both parts on one input. With OnlyExpected a part without an expected value for this input is skipped.
    private static List<(string Name, long Value, string? Expected)> SolveInput(Type SolverType, AocConfig Config, bool OnlyExpected)
    {
        var FilePath = AocInput.ResolveInputPath(Config);

        // file content, read only when some part has a version that takes it
        byte[]? Input = null;

        var Results = new List<(string Name, long Value, string? Expected)>();
        for (var Part = 1; Part <= 2; Part++)
        {
            var Expected = GetExpectedResult(SolverType, Part, Config.InputKind);
            if (OnlyExpected && Expected is null) continue;

            var PathMethod = AocSolvers.FindPathVersion(SolverType, Part);
            var SpanMethod = AocSolvers.FindSpanVersion(SolverType, Part);

            if (PathMethod is null && SpanMethod is null)
                throw new InvalidOperationException($"{SolverType.Name} has no SolvePart{Part}(string) and no SolvePart{Part}(string, ReadOnlySpan<byte>)");

            // when a part has both versions, both are run and the names say which is which
            var Both = PathMethod is not null && SpanMethod is not null;

            if (PathMethod is not null)
            {
                var Solve = PathMethod.CreateDelegate<PathSolver>();
                Results.Add(($"Part {Part}" + (Both ? " (file)" : ""), Solve(FilePath), Expected));
            }

            if (SpanMethod is not null)
            {
                var Solve = SpanMethod.CreateDelegate<SpanSolver>();
                Input ??= File.ReadAllBytes(FilePath);
                Results.Add(($"Part {Part}" + (Both ? " (span)" : ""), Solve(FilePath, Input), Expected));
            }
        }

        return Results;
    }
    private static string? GetDefaultInputKind(Type SolverType)
    {
        var Attr = SolverType.GetCustomAttribute<DefaultInputAttribute>(inherit: false);
        return Attr?.InputKind;
    }

    // expected results are on the solver class, one [Expected] per input
    // null when nothing is given for this input and part
    private static string? GetExpectedResult(Type SolverType, int Part, string inputKind)
    {
        foreach (var attr in SolverType.GetCustomAttributes<ExpectedAttribute>(inherit: false))
        {
            if (!string.Equals(attr.InputKind, inputKind, StringComparison.OrdinalIgnoreCase))
                continue;

            if (Part == 1 && attr.HasPart1) return attr.Part1.ToString();
            if (Part == 2 && attr.HasPart2) return attr.Part2.ToString();
        }

        return null;
    }

    private static string[] FilterBenchmarkArgs(string[] Args)
    {
        var List = new List<string>(Args.Length);

        foreach (string Arg in Args)
        {
            if (Arg.StartsWith("--benchmark", StringComparison.OrdinalIgnoreCase) ||
                Arg.Equals("--bench", StringComparison.OrdinalIgnoreCase) ||
                Arg.StartsWith("--input=", StringComparison.OrdinalIgnoreCase) ||
                Arg.StartsWith("--inputFile=", StringComparison.OrdinalIgnoreCase) ||
                Arg.StartsWith("--year=", StringComparison.OrdinalIgnoreCase) ||
                Arg.StartsWith("--day=", StringComparison.OrdinalIgnoreCase))
            {
                continue; // these are handled by AocConfig, not BenchmarkDotNet
            }

            List.Add(Arg);
        }

        return List.ToArray();
    }

    private static void PrintHeader(AocConfig Config, string? Title)
    {
        if (!string.IsNullOrEmpty(Title))
            Console.WriteLine($"AoC {Config.Year} Day {Config.Day:00}: {Title} ({Config.InputKind})");
        else
            Console.WriteLine($"AoC {Config.Year} Day {Config.Day:00} ({Config.InputKind})");

        Console.WriteLine(new string('-', 40));
    }
    private static void PrintResult(string Name, long Value, string? expected)
    {
        var result = Value.ToString();
        var ok = result == expected;

        // a wrong result also says what it should be and how far off it is (result minus expected)
        var note = "";
        if (expected is not null && !ok)
        {
            note = $" (expected {expected}";
            if (long.TryParse(expected, out var wanted))
                note += $", difference {Value - wanted:+#;-#;0}";
            note += ")";
        }

        var oldC = Console.ForegroundColor;
        // green or red only when there is an expected value to compare with, otherwise the color stays as it was
        if (expected is not null)
            Console.ForegroundColor = ok ? ConsoleColor.Green : ConsoleColor.Red;
        Console.WriteLine($"{Name}: {result}{note}");
        Console.ForegroundColor = oldC;
    }
}

// --------------------------------------------------
// Solver versions
// Each part can have a version that takes the file path (and reads the file its own way),
// a version that also takes the already loaded file content, or both. Both have the same name.
// --------------------------------------------------

public delegate long PathSolver(string FilePath);
public delegate long SpanSolver(string FilePath, ReadOnlySpan<byte> Input);

public static class AocSolvers
{
    public static MethodInfo? FindPathVersion(Type SolverType, int Part) => Find(SolverType, Part, typeof(string));
    public static MethodInfo? FindSpanVersion(Type SolverType, int Part) => Find(SolverType, Part, typeof(string), typeof(ReadOnlySpan<byte>));

    private static MethodInfo? Find(Type SolverType, int Part, params Type[] ParameterTypes)
    {
        var Method = SolverType.GetMethod($"SolvePart{Part}", BindingFlags.Public | BindingFlags.Static, ParameterTypes);
        return Method is not null && Method.ReturnType == typeof(long) ? Method : null;
    }
}

// --------------------------------------------------
// Configuration (CLI only)
// --------------------------------------------------

public sealed class AocConfig
{
    public int Year { get; init; }
    public int Day { get; init; }

    /// <summary>
    /// "test" -> test.txt
    /// "live" -> live.txt
    /// otherwise treated as literal file path.
    /// </summary>
    public string InputKind { get; init; } = "live";

    /// <summary>
    /// Optional explicit path. If set, overrides InputKind mapping.
    /// </summary>
    public string? InputFileOverride { get; init; }

    public bool Benchmark { get; init; }

    /// <summary>
    /// AoC session cookie value (e.g. from AOC_SESSION env var).
    /// </summary>
    public string? SessionToken { get; init; }

    // same settings for another input, used when all inputs are run one after another
    public AocConfig WithInputKind(string InputKind) => new AocConfig
    {
        Year = Year,
        Day = Day,
        InputKind = InputKind,
        InputFileOverride = null,
        Benchmark = Benchmark,
        SessionToken = SessionToken
    };

    public static AocConfig Parse(string[] args, string? DefaultInputKind = null)
    {
        // Defaults baked into the template (replaced by dotnet new)
        int year = AOC_YEAR;
        int day = AOC_DAY;

        string InputKind = string.IsNullOrEmpty(DefaultInputKind) ? "live" : DefaultInputKind;
        string? inputFileOverride = null;
        bool benchmark = false;

        string? session = Environment.GetEnvironmentVariable("AOC_SESSION");

        foreach (string arg in args)
        {
            if (arg.StartsWith("--year=", StringComparison.OrdinalIgnoreCase))
            {
                year = int.Parse(arg.AsSpan("--year=".Length));
            }
            else if (arg.StartsWith("--day=", StringComparison.OrdinalIgnoreCase))
            {
                day = int.Parse(arg.AsSpan("--day=".Length));
            }
            else if (arg.StartsWith("--input=", StringComparison.OrdinalIgnoreCase))
            {
                InputKind = arg.Substring("--input=".Length);
            }
            else if (arg.StartsWith("--inputFile=", StringComparison.OrdinalIgnoreCase))
            {
                inputFileOverride = arg.Substring("--inputFile=".Length);
            }
            else if (arg.Equals("--bench", StringComparison.OrdinalIgnoreCase) || arg.Equals("--benchmark", StringComparison.OrdinalIgnoreCase))
            {
                benchmark = true;
            }
        }

        return new AocConfig
        {
            Year = year,
            Day = day,
            InputKind = InputKind,
            InputFileOverride = inputFileOverride,
            Benchmark = benchmark,
            SessionToken = session
        };
    }
}

// --------------------------------------------------
// Input loader + AoC downloader
// --------------------------------------------------

public static class AocInput
{
    internal static string ProjectRoot
    {
        get
        {
            // normally the exe is in <project>\bin\<config>\<tfm>
            string Root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));

            // BenchmarkDotNet runs a copy from <project>\bin\<config>\<tfm>\<guid>\bin\<config>\<tfm>,
            // so three levels up is its temp folder and the real project is four more levels up
            string BenchmarkRoot = Path.GetFullPath(Path.Combine(Root, "..", "..", "..", ".."));
            if (!File.Exists(Path.Combine(Root, "AocHost.cs")) && File.Exists(Path.Combine(BenchmarkRoot, "AocHost.cs")))
                return BenchmarkRoot;

            return Root;
        }
    }
    
    // makes sure the input file is there (downloads the live one when needed), does not read it
    public static async Task EnsureExistsAsync(AocConfig config)
    {
        string filePath = ResolveInputPath(config);

        if (File.Exists(filePath))
            return;

        // If it's the live input file and doesn't exist yet: download it.
        if (IsLiveFile(config, filePath))
        {
            if (string.IsNullOrEmpty(config.SessionToken))
                {
                    Console.WriteLine("==========================================================================");
                    Console.WriteLine("Session cookie environment variable is not set.");
                    Console.WriteLine("You can set it from command line, using: ");
                    Console.WriteLine("     setx AOC_SESSION \"your-long-session-cookie\"   (Windows)    ");
                    Console.WriteLine("\nNote: you may need to restart terminal session.");
                    Console.WriteLine("==========================================================================");

                    throw new InvalidOperationException("AOC_SESSION environment variable (session cookie) is not set.");
                }

            await DownloadLiveAsync(config, filePath);
            return;
        }

        throw new FileNotFoundException($"Input file not found: {filePath}");
    }

   public static string ResolveInputPath(AocConfig Config)
    {
        string Root = ProjectRoot;

        if (!string.IsNullOrEmpty(Config.InputFileOverride))
        {
            return Path.IsPathRooted(Config.InputFileOverride) ? Config.InputFileOverride : Path.Combine(Root, Config.InputFileOverride);
        }

        string FileName = Config.InputKind switch
        {
            "test" => "test.txt",
            "live" => "live.txt",
            _      => Path.HasExtension(Config.InputKind) ? Config.InputKind : Config.InputKind + ".txt" // literal file name, .txt added when there is no extension
        };

        return Path.IsPathRooted(FileName) ? FileName : Path.Combine(Root, FileName);
    }


    private static bool IsLiveFile(AocConfig config, string filePath) => config.InputKind.Equals("live", StringComparison.OrdinalIgnoreCase) || string.Equals(Path.GetFileName(filePath), "live.txt", StringComparison.OrdinalIgnoreCase);

    private static async Task DownloadLiveAsync(AocConfig config, string filePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filePath) ?? ".");

        string url = $"https://adventofcode.com/{config.Year}/day/{config.Day}/input";

        var handler = new HttpClientHandler
        {
            CookieContainer = new CookieContainer()
        };

        handler.CookieContainer.Add(new Uri("https://adventofcode.com"), new Cookie("session", config.SessionToken!));

        using var client = new HttpClient(handler);
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("AocRunner", "1.0"));
        string body = await client.GetStringAsync(url);
        await File.WriteAllTextAsync(filePath, body);
    }
}

// --------------------------------------------------
// BenchmarkDotNet harness
// --------------------------------------------------
[Config(typeof(AoCConfig))]
public class AocBenchmarks
{
    private class AoCConfig : ManualConfig
    {
        public AoCConfig()
        {
            // one time column of our own, with a name that says what it is, instead of the built in Mean
            HideColumns("Mean");
            AddColumn(SolveTimeColumn.Instance, StatisticColumn.Error, StatisticColumn.StdDev, StatisticColumn.Median);
            AddDiagnoser(MemoryDiagnoser.Default);

            // only the versions the solver really has are benchmarked
            AddFilter(new SimpleFilter(Case => FindSolver(Case.Descriptor.WorkloadMethod.Name) is not null));
        }
    }

    // benchmark name -> solver method, null when the solver has no such version
    private static MethodInfo? FindSolver(string BenchmarkName) => BenchmarkName switch
    {
        nameof(Part1) => AocSolvers.FindPathVersion(typeof(Solver), 1),
        nameof(Part2) => AocSolvers.FindPathVersion(typeof(Solver), 2),
        nameof(Part1Span) => AocSolvers.FindSpanVersion(typeof(Solver), 1),
        nameof(Part2Span) => AocSolvers.FindSpanVersion(typeof(Solver), 2),
        _ => null
    };

    private PathSolver? _part1Path;
    private PathSolver? _part2Path;
    private SpanSolver? _part1Span;
    private SpanSolver? _part2Span;
    private byte[] _input = Array.Empty<byte>();
    string filePath = string.Empty;
    [GlobalSetup]
    public async Task Setup()
    {
        // no command line here: year and day are the defaults from AocConfig, the input is always live
        var config = AocConfig.Parse(Array.Empty<string>());
        await AocInput.EnsureExistsAsync(config);
        filePath = AocInput.ResolveInputPath(config);

        _part1Path = FindSolver(nameof(Part1))?.CreateDelegate<PathSolver>();
        _part2Path = FindSolver(nameof(Part2))?.CreateDelegate<PathSolver>();
        _part1Span = FindSolver(nameof(Part1Span))?.CreateDelegate<SpanSolver>();
        _part2Span = FindSolver(nameof(Part2Span))?.CreateDelegate<SpanSolver>();

        // the span versions get the file content loaded here, so reading the file is not measured
        if (_part1Span is not null || _part2Span is not null)
            _input = File.ReadAllBytes(filePath);
    }

    [Benchmark]
    public void Part1()
    {
        _part1Path!(filePath);
    }

    [Benchmark]
    public void Part2()
    {
        _part2Path!(filePath);
    }

    [Benchmark]
    public void Part1Span()
    {
        _part1Span!(filePath, _input);
    }

    [Benchmark]
    public void Part2Span()
    {
        _part2Span!(filePath, _input);
    }
}

// time of one solver call (mean of all measured calls), in the unit BenchmarkDotNet picked for the whole table
public sealed class SolveTimeColumn : IColumn
{
    public static IColumn Instance { get; } = new SolveTimeColumn();

    public string Id => "SolveTime";
    public string ColumnName => "Solve time";
    public string Legend => "Time of one solver call, mean of all measured calls";
    public bool AlwaysShow => true;
    public ColumnCategory Category => ColumnCategory.Statistics;
    public int PriorityInCategory => -10;
    public bool IsNumeric => true;
    public UnitType UnitType => UnitType.Time;

    public string GetValue(Summary summary, BenchmarkCase benchmarkCase) => GetValue(summary, benchmarkCase, summary.Style);

    public string GetValue(Summary summary, BenchmarkCase benchmarkCase, SummaryStyle style)
    {
        if (style.TimeUnit != null) TableUnit = style.TimeUnit;

        // the value itself is the standard Mean, so digits and separators match the other columns
        return StatisticColumn.Mean.GetValue(summary, benchmarkCase, style);
    }

    public bool IsAvailable(Summary summary) => true;
    public bool IsDefault(Summary summary, BenchmarkCase benchmarkCase) => false;

    // unit of the table that was built last, for the line UnitUnderTableLogger prints under it
    public static TimeUnit? TableUnit { get; private set; }
}

// console logger that prints the time unit right under the summary table, in the same form as the legend does.
// BenchmarkDotNet writes a table row piece by piece and then ends the line,
// so the table is over at the first line after a row that does not start with '|'
public sealed class UnitUnderTableLogger : ILogger
{
    private readonly ILogger Target = ConsoleLogger.Default;
    private bool LineStarted;
    private bool LineIsTableRow;
    private bool PreviousLineWasTableRow;

    public string Id => nameof(UnitUnderTableLogger);
    public int Priority => Target.Priority;

    // everything before the summary (build, every iteration, statistics of every benchmark) is left out.
    // only the name of the benchmark that starts and errors get through, so a long or failed run is not silent
    private bool Quiet = true;

    public void Write(LogKind logKind, string text)
    {
        if (Quiet)
        {
            if (logKind == LogKind.Error) Target.Write(logKind, text);
            return;
        }

        StartLine(text);
        Target.Write(logKind, text);
    }

    public void WriteLine()
    {
        if (Quiet) return;

        StartLine(string.Empty);
        EndLine();
        Target.WriteLine();
    }

    public void WriteLine(LogKind logKind, string text)
    {
        if (Quiet)
        {
            if (text.StartsWith("// * Summary *")) Quiet = false;
            else
            {
                if (logKind == LogKind.Error || text.StartsWith("// Benchmark: ")) Target.WriteLine(logKind, text);
                return;
            }
        }

        StartLine(text);
        EndLine();
        Target.WriteLine(logKind, text);
    }

    public void Flush() => Target.Flush();

    private void StartLine(string Text)
    {
        if (LineStarted) return;

        LineStarted = true;
        LineIsTableRow = Text.StartsWith('|');

        if (PreviousLineWasTableRow && !LineIsTableRow)
            WriteUnit();
    }

    private void EndLine()
    {
        PreviousLineWasTableRow = LineIsTableRow;
        LineStarted = false;
        LineIsTableRow = false;
    }

    private void WriteUnit()
    {
        var Unit = SolveTimeColumn.TableUnit;
        if (Unit is null) return;

        var Seconds = (Unit.NanosecondAmount / 1e9).ToString("0.#########", CultureInfo.InvariantCulture);
        Target.WriteLine(LogKind.Statistic, $"{"1 " + Unit.Name,-10} : 1 {Unit.Description} ({Seconds} sec)");
    }
}


public static class AocTitle
{
    public static async Task<string?> TryGetTitleAsync(AocConfig Config)
    {
        string FilePath = Path.Combine(AocInput.ProjectRoot, "title.txt");

        // 1) Try cached title first
        if (File.Exists(FilePath))
        {
            string Cached = await File.ReadAllTextAsync(FilePath);
            if (!string.IsNullOrWhiteSpace(Cached))
                return Cached.Trim();
        }

        // 2) Download from AoC
        string Url = $"https://adventofcode.com/{Config.Year}/day/{Config.Day}";

        using var Client = new HttpClient();
        Client.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("AocRunner", "1.0"));

        string Html;
        try
        {
            Html = await Client.GetStringAsync(Url);
        }
        catch
        {
            // Network / HTTP error – just skip the title
            return null;
        }

        string? Title = ExtractTitle(Html);
        if (!string.IsNullOrEmpty(Title))
        {
            try
            {
                await File.WriteAllTextAsync(FilePath, Title);
            }
            catch
            {
                // Ignore caching errors
            }
        }

        return Title;
    }

    private static string? ExtractTitle(string Html)
    {
        const string H2Start = "<h2>";
        const string H2End = "</h2>";

        int StartIndex = Html.IndexOf(H2Start, StringComparison.OrdinalIgnoreCase);
        if (StartIndex < 0) return null;

        StartIndex += H2Start.Length;
        int EndIndex = Html.IndexOf(H2End, StartIndex, StringComparison.OrdinalIgnoreCase);
        if (EndIndex < 0) return null;

        string Inner = Html.Substring(StartIndex, EndIndex - StartIndex).Trim();

        // Typically: "--- Day 4: Title ---"
        if (Inner.StartsWith("---"))
            Inner = Inner.Trim('-').Trim();

        int ColonIndex = Inner.IndexOf(':');
        if (ColonIndex >= 0 && ColonIndex + 1 < Inner.Length)
            Inner = Inner[(ColonIndex + 1)..].Trim();

        // Remove trailing "---" if still present
        Inner = Inner.Trim('-').Trim();

        return Inner;
    }
}

// Expected results for one input, put on the solver class:
//     [Expected("test", Part1 = 16, Part2 = 25)]
//     [Expected("live", Part1 = 3546)]
// A part can be left out when there is no expected value for it.
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class ExpectedAttribute : Attribute
{
    private long _part1;
    private long _part2;

    public string InputKind { get; }

    public long Part1
    {
        get => _part1;
        set { _part1 = value; HasPart1 = true; }
    }

    public long Part2
    {
        get => _part2;
        set { _part2 = value; HasPart2 = true; }
    }

    // true only when the part was given in the attribute
    public bool HasPart1 { get; private set; }
    public bool HasPart2 { get; private set; }

    public ExpectedAttribute(string inputKind)
    {
        InputKind = inputKind;
    }
}

[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
public sealed class DefaultInputAttribute : Attribute
{
    public string InputKind { get; }

    public DefaultInputAttribute(string inputKind)
    {
        InputKind = inputKind;
    }
}


public static partial class FileIO
{
    public static int GetFileSize(string FilePath)
    {
        var Handle = CreateFileW(FilePath, GenericRead, FileShareRead, IntPtr.Zero, OpenExisting, FileAttributeNormal, IntPtr.Zero);
        if (Handle == InvalidHandleValue) throw new InvalidOperationException("CreateFile failed");
        if (!GetFileSizeEx(Handle, out var FileSizeLong)) throw new InvalidOperationException("GetFileSizeEx failed");
        if (!CloseHandle(Handle)) throw new InvalidOperationException("CloseHandle failed");
        return (int)FileSizeLong;
    }

    public static unsafe int ReadToBuffer(string FilePath, ReadOnlySpan<byte> Buffer)
    {
        var Handle = CreateFileW(FilePath, GenericRead, FileShareRead, IntPtr.Zero, OpenExisting, FileAttributeNormal, IntPtr.Zero);
        if (Handle == InvalidHandleValue) throw new InvalidOperationException("CreateFile failed");
        var TotalRead = 0;

        fixed (byte* Pointer = Buffer)
        {
            var ptr = Pointer;
            while (true)
            {
                if (!ReadFile(Handle, ptr, Buffer.Length - TotalRead, out var Read, IntPtr.Zero)) throw new InvalidOperationException("ReadFile failed");
                if (Read == 0) break;
                TotalRead += Read;
                ptr += Read;
            }
        }
        if (TotalRead == 0) throw new InvalidOperationException("Input file is empty"); if (!CloseHandle(Handle)) throw new InvalidOperationException("CloseHandle failed");
        return TotalRead;
    }

    public static int GetLinesCount(ReadOnlySpan<byte> Buffer)
    {
        var boxesCount = 0;
        for (var c = 0; c < Buffer.Length; c++)
            if (Buffer[c] == '\n') boxesCount++;
        if (Buffer[^1] == '\n' || Buffer[^1] == '\r')
            return boxesCount;
        return boxesCount + 1;
    }

    // takes the next line off the front of Rest, without its line ending (\n or \r\n).
    // returns false when nothing is left. empty lines are returned too, unless SkipEmpty is set.
    // a file that ends with a line ending does not give one more empty line after it
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static bool TryReadLine(ref ReadOnlySpan<byte> Rest, out ReadOnlySpan<byte> Line, bool SkipEmpty = false)
    {
        while (Rest.Length > 0)
        {
            var end = Rest.IndexOf((byte)'\n');
            Line = end < 0 ? Rest : Rest[..end];
            Rest = end < 0 ? default : Rest[(end + 1)..];

            if (Line.Length > 0 && Line[^1] == '\r') Line = Line[..^1];
            if (Line.Length > 0 || !SkipEmpty) return true;
        }

        Line = default;
        return false;
    }

    // copies Content into Buffer without line endings (\n and \r), so all lines become one.
    // returns the used part of Buffer. Buffer must be at least as long as Content, the caller owns it:
    //   var code = FileIO.MergeLines(FileContent, stackalloc byte[FileContent.Length]);
    // 8 bytes at once: the bytes to keep are squeezed together with pext and written as one word
    public static Span<byte> MergeLines(ReadOnlySpan<byte> Content, Span<byte> Buffer)
    {
        // the fast loop writes without bounds checks, so this is checked once, here
        if (Buffer.Length < Content.Length) throw new ArgumentException("Buffer is shorter than Content", nameof(Buffer));

        var len = 0;
        var i = 0;

        if (Bmi2.X64.IsSupported && Vector128.IsHardwareAccelerated)
        {
            ref var source = ref MemoryMarshal.GetReference(Content);
            ref var target = ref MemoryMarshal.GetReference(Buffer);
            var lf = Vector128.Create((byte)'\n');
            var cr = Vector128.Create((byte)'\r');

            // a whole word is written every time, but len moves on only by the bytes that were kept.
            // len never gets ahead of i, so the write stays inside Buffer
            for (; i <= Content.Length - 8; i += 8)
            {
                var word = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref source, i));
                var bytes = Vector128.CreateScalar(word).AsByte();
                var endings = (Vector128.Equals(bytes, lf) | Vector128.Equals(bytes, cr)).AsUInt64().ToScalar();

                Unsafe.WriteUnaligned(ref Unsafe.Add(ref target, len), Bmi2.X64.ParallelBitExtract(word, ~endings));
                len += 8 - BitOperations.PopCount(endings) / 8;
            }
        }

        // the rest, and everything when there is no BMI2
        for (; i < Content.Length; i++)
        {
            var c = Content[i];
            if (c == '\n' || c == '\r') continue;
            Buffer[len++] = c;
        }

        return Buffer[..len];
    }

    private const uint GenericRead = 0x80000000;
    private const uint FileShareRead = 0x00000001;
    private const uint OpenExisting = 3;
    private const uint FileAttributeNormal = 0x80;
    private static readonly IntPtr InvalidHandleValue = new(-1);

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr CreateFileW(string FileName, uint DesiredAccess, uint ShareMode, IntPtr SecurityAttributes, uint CreationDisposition, uint FlagsAndAttributes, IntPtr TemplateFile);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool ReadFile(IntPtr FileHandle, byte* Buffer, int NumberOfBytesToRead, out int NumberOfBytesRead, IntPtr Overlapped);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetFileSizeEx(IntPtr FileHandle, out long FileSizeLong);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr Handle);
}
