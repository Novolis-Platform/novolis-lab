// dotnet run --file d:\novolis\novolis-lab\labs\cad\CalypsoCad\scripts\verify-calypso-fab-release.cs
#:property TargetFramework=net11.0
#:property PublishAot=false
#:property PackAsTool=false
#:property ManagePackageVersionsCentrally=false
#:property ImplicitUsings=enable
#:property Nullable=enable
#:include ../Session/CalypsoInputs.cs
using CalypsoCad.Session;
using System.Diagnostics;

var buildOption = args.Contains("--no-build") ? " --no-build" : "";
var project = Path.Combine(CalypsoInputs.Project, "CalypsoCad.csproj");
var psi = new ProcessStartInfo("dotnet")
{
    Arguments = $"run{buildOption} --project \"{project}\" -- --fab-release",
    UseShellExecute = false,
    RedirectStandardOutput = true,
    RedirectStandardError = true,
    CreateNoWindow = true,
};
using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start CalypsoCad");
var stdout = proc.StandardOutput.ReadToEnd();
var stderr = proc.StandardError.ReadToEnd();
proc.WaitForExit();
if (proc.ExitCode != 0)
{
    Console.Error.WriteLine(stderr);
    Console.Error.WriteLine(stdout);
    Environment.Exit(proc.ExitCode);
}

psi.Arguments = $"run{buildOption} --project \"{project}\" -- --acceptance";
using var acc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start acceptance");
stdout = acc.StandardOutput.ReadToEnd();
stderr = acc.StandardError.ReadToEnd();
acc.WaitForExit();
Console.WriteLine(stdout);
if (acc.ExitCode != 0)
{
    Console.Error.WriteLine(stderr);
    Environment.Exit(acc.ExitCode);
}

if (!stdout.Contains("fab release:", StringComparison.Ordinal))
{
    Console.Error.WriteLine("Acceptance did not run fab release checks.");
    Environment.Exit(1);
}

if (stdout.Contains("FAIL fab release:", StringComparison.Ordinal))
{
    Console.Error.WriteLine("Fab release checks failed.");
    Environment.Exit(1);
}

var arrangement = new ProcessStartInfo("dotnet")
{
    Arguments = $"run --file \"{Path.Combine(CalypsoInputs.Project, "scripts", "verify-calypso-arrangement.cs")}\"",
    UseShellExecute = false,
    RedirectStandardOutput = true,
    RedirectStandardError = true,
    CreateNoWindow = true,
};
using var arr = Process.Start(arrangement) ?? throw new InvalidOperationException("Failed to start arrangement verify");
stdout = arr.StandardOutput.ReadToEnd();
stderr = arr.StandardError.ReadToEnd();
arr.WaitForExit();
Console.WriteLine(stdout);
if (arr.ExitCode != 0)
{
    Console.Error.WriteLine(stderr);
    Environment.Exit(arr.ExitCode);
}

var visual = new ProcessStartInfo("dotnet")
{
    Arguments = $"run --file \"{Path.Combine(CalypsoInputs.Project, "scripts", "verify-calypso-visual-gate.cs")}\"{(args.Contains("--skip-emit") ? " -- --skip-emit" : "")}",
    UseShellExecute = false,
    RedirectStandardOutput = true,
    RedirectStandardError = true,
    CreateNoWindow = true,
};
using var vis = Process.Start(visual) ?? throw new InvalidOperationException("Failed to start visual gate");
stdout = vis.StandardOutput.ReadToEnd();
stderr = vis.StandardError.ReadToEnd();
vis.WaitForExit();
Console.WriteLine(stdout);
if (vis.ExitCode != 0)
{
    Console.Error.WriteLine(stderr);
    Environment.Exit(vis.ExitCode);
}

Console.WriteLine("Calypso fab release verify OK");
