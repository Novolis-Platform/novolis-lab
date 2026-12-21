using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;

namespace MacroPadLab;

public sealed class App : Application
{
    internal static AgentHost? UiAgent { get; private set; }

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        GraphicalProfile.Install(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            desktop.MainWindow = window;
            UiAgent = AgentHost.Attach(window, "novolis-avalonia-agent-macropadlab");
            Program.AttachAgentSurface(window);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
