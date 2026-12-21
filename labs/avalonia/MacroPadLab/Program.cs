using Avalonia;
using MacroPadLab.Agent;
using Novolis.Agent.Surface;

namespace MacroPadLab;

internal static class Program
{
    internal static AgentSurface? PadSurface { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            PadSurface?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            PadSurface = null;
        }
    }

    internal static void AttachAgentSurface(MainWindow window)
    {
        var host = new MacroPadLabAgentHost(window);
        PadSurface = AgentSurface.AttachAll(host, MacroPadLabSessionContract.Definition)
                     ?? AgentSurface.TryAttachFromEnvironment(host, MacroPadLabSessionContract.Definition);
        if (PadSurface is not null)
        {
            Console.WriteLine(
                "MacroPadLab agent surface on http://127.0.0.1:18801 " +
                "(pad.read / pad.stageEveryday / pad.writeStaged / pad.verify).");
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
