using Avalonia.Controls;

namespace Fxpa.App;

/// <summary>
/// The trader's window. It opens maximised, as the source's main form
/// does, and centred; the size it is given here is the one it takes when
/// the trader restores it.
/// </summary>
public sealed class TraderWindow : Window
{
    public const double RestoredWidth = 1024;
    public const double RestoredHeight = 640;

    public TraderWindow(WorkspaceControl workspace)
    {
        Title = "FXPA — the analysis session workspace";
        Width = RestoredWidth;
        Height = RestoredHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowState = WindowState.Maximized;
        Content = workspace;
    }
}
