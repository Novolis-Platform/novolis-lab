using Avalonia;
using Avalonia.Win32;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Novolis.Agent.Surface;
using SpaceflightHelm.Agent;
using SpaceflightHelm.Session;

namespace SpaceflightHelm;

internal static class Program
{
    internal static IHost ApplicationHost { get; private set; } = null!;
    internal static AgentSurface? HelmSurface { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        ApplicationHost = Host.CreateDefaultBuilder(args)
            .ConfigureServices(services =>
            {
                services.AddSingleton<HelmSession>();
                services.AddSingleton(sp => new SpaceflightHelmAgentHost(sp.GetRequiredService<HelmSession>()));
                services.AddTransient(sp => new MainWindow(
                    sp.GetRequiredService<HelmSession>(),
                    agentAttached: HelmSurface is not null));
            })
            .Build();

        ApplicationHost.Start();
        try
        {
            var host = ApplicationHost.Services.GetRequiredService<SpaceflightHelmAgentHost>();
            HelmSurface = AgentSurface.AttachAll(host, SpaceflightHelmSessionContract.Definition)
                          ?? AgentSurface.TryAttachFromEnvironment(host, SpaceflightHelmSessionContract.Definition);
            if (HelmSurface is not null)
                Console.WriteLine("SpaceflightHelm agent surface on http://127.0.0.1:18799 (helm.set / snapshot / pause).");
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            if (HelmSurface is not null)
                HelmSurface.DisposeAsync().AsTask().GetAwaiter().GetResult();
            ApplicationHost.StopAsync().GetAwaiter().GetResult();
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Wgl] })
            .LogToTrace();
}
