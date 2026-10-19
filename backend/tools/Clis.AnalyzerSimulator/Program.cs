if (args is ["--help"] or ["-h"])
{
    Console.WriteLine("Usage: Clis.AnalyzerSimulator [--help]");
    Console.WriteLine("Displays the local development simulator status. No analyzer protocol is configured.");
    return 0;
}

if (args.Length > 0)
{
    Console.Error.WriteLine("Unknown option. Use --help.");
    return 2;
}

Console.WriteLine("CLIS Analyzer Simulator");
Console.WriteLine();
Console.WriteLine("Mode: Development");
Console.WriteLine("Status: Ready");
Console.WriteLine();
Console.WriteLine("No analyzer protocol configured yet.");
return 0;
