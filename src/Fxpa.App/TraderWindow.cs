using Avalonia.Controls;

namespace Fxpa.App;

/// <summary>
/// The trader's window. It opens maximised, as the source's main form
/// does, and centred; the size it is given here is the one it takes when
/// the trader restores it, and it cannot be made smaller than the tool
/// row and the chart can be read in.
/// </summary>
public sealed class TraderWindow : Window
{
    public const double RestoredWidth = 1024;
    public const double RestoredHeight = 640;
    public const double SmallestWidth = 800;
    public const double SmallestHeight = 600;

    public TraderWindow(WorkspaceControl workspace)
    {
        Title = "FXPA";
        Width = RestoredWidth;
        Height = RestoredHeight;
        MinWidth = SmallestWidth;
        MinHeight = SmallestHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowState = WindowState.Maximized;
        Content = workspace;
    }
}
