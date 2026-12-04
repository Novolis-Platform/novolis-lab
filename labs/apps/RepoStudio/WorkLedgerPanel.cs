using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Novolis.IO.Paths;
using Novolis.Workspaces.Ledger;
using Novolis.Workspaces.Ledger.DotNet;
using Novolis.Workspaces.Ledger.Git;

namespace RepoStudio;

/// <summary>Shows the active work item, footprint, and package-graph impact.</summary>
internal sealed class WorkLedgerPanel : UserControl
{
    readonly TextBlock _active = new() { Text = "No active work item", TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _outcome = new() { Opacity = 0.85, TextWrapping = TextWrapping.Wrap };
    readonly TextBox _footprint = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap };
    readonly TextBox _impact = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap };

    public WorkLedgerPanel()
    {
        Content = new DockPanel
        {
            LastChildFill = true,
            Margin = new Thickness(6),
            Children =
            {
                new StackPanel
                {
                    Spacing = 6,
                    [DockPanel.DockProperty] = Dock.Top,
                    Children =
                    {
                        new TextBlock { Text = "Active", FontWeight = FontWeight.SemiBold },
                        _active,
                        _outcome,
                        new TextBlock { Text = "Footprint", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) },
                    },
                },
                new Grid
                {
                    RowDefinitions = new RowDefinitions("*,*"),
                    Children =
                    {
                        _footprint,
                        new DockPanel
                        {
                            [Grid.RowProperty] = 1,
                            LastChildFill = true,
                            Children =
                            {
                                new TextBlock
                                {
                                    Text = "Impact",
                                    FontWeight = FontWeight.SemiBold,
                                    Margin = new Thickness(0, 8, 0, 4),
                                    [DockPanel.DockProperty] = Dock.Top,
                                },
                                _impact,
                            },
                        },
                    },
                },
            },
        };
    }

    public void Refresh()
    {
        try
        {
            var checkout = CheckoutRoot.Resolve();
            var ledger = WorkLedger.Open(Path.Combine(checkout, "novolis-governance", "work"));
            var active = ledger.TryGetActive();
            if (active is null)
            {
                _active.Text = "No active work item";
                _outcome.Text = "Open one with novolis-work open.";
                _footprint.Text = "";
                _impact.Text = "";
                return;
            }

            _active.Text = $"{active.Id}  {active.Title}";
            _outcome.Text = active.Outcome;
            var snapshot = GitForestSnapshot.Capture(checkout);
            var footprint = snapshot.Footprint(active);
            _footprint.Text = string.Join(Environment.NewLine, footprint.ChangedRepos);
            var impact = DotNetForestImpact.Compute(footprint, checkout);
            _impact.Text = string.Join(Environment.NewLine, impact.Nodes);
        }
        catch (Exception ex)
        {
            _active.Text = "Ledger error";
            _outcome.Text = ex.Message;
            _footprint.Text = "";
            _impact.Text = "";
        }
    }
}
