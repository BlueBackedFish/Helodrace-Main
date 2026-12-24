using Helodrace.Tests.RaidAIAnalysis;

Console.OutputEncoding = System.Text.Encoding.UTF8;
// analyze <capture folder> [clips]   suite <suite folder> <commit>   compare <original> <replay>   test
switch (args.FirstOrDefault())
{
    case "analyze" when args.Length >= 2:
        CaptureLog log = CaptureLog.Load(Path.GetFullPath(args[1]));
        List<Issue> issues = Detectors.Run(log);
        Reports.Write(log, issues, args.Length > 2 ? int.Parse(args[2]) : 12);
        Console.WriteLine($"{issues.Count} issues, {log.pawns.Count} pawns -> {Path.Combine(log.dir, "analysis.md")}");
        return 0;
    case "suite" when args.Length >= 2:
        Reports.Suite(args[1], args.Length > 2 ? args[2] : "?");
        return 0;
    case "compare" when args.Length >= 3:
        Console.WriteLine(Compare.Run(args[1], args[2]));
        return 0;
    case "test":
        return SelfTest.Run();
    default:
        Console.Error.WriteLine("analyze <capture folder> [clips] | suite <suite folder> <commit> | compare <original> <replay> | test");
        return 2;
}
