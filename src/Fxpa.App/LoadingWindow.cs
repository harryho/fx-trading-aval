using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Fxpa.App;

/// <summary>
/// The small window the program shows from its start until the
/// trader's window is up: the source's "Loading..." in its title, at
/// the source's size and in the middle of the screen. The source
/// fills it with a picture of a progress bar that never moves; here
/// it says the title's word again. It is closed by the program and by
/// nothing else, and it holds the trader no longer than the loading
/// takes.
/// </summary>
public sealed class LoadingWindow : Window
{
    public const string Words = "Loading…";

    private readonly TextBlock _words = new()
    {
        Text = Words,
        FontWeight = FontWeight.SemiBold,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public LoadingWindow()
    {
        Title = Words;
        Width = 329;
        Height = 46 + Chrome.Em(1);
        CanResize = false;
        ShowInTaskbar = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Chrome.Bar;
        Content = _words;
    }

    /// <summary>What the window says.</summary>
    public string Shown => _words.Text ?? string.Empty;
}

/// <summary>
/// What the program shows when the workspace could not be opened at
/// all: what went wrong, where the details are, and one button.
/// </summary>
public sealed class StartFailureDialog : Window
{
    private readonly TextBox _text = new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        BorderThickness = new Thickness(0),
    };

    private readonly Button _close = new() { Content = "Close", IsDefault = true, IsCancel = true, MinWidth = Chrome.Em(5) };

    public StartFailureDialog(string sentence)
    {
        Title = "FXPA could not start";
        Width = Chrome.Em(36);
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        _text.Text = sentence;
        _close.HorizontalAlignment = HorizontalAlignment.Right;
        _close.HorizontalContentAlignment = HorizontalAlignment.Center;
        _close.Margin = new Thickness(0, Chrome.Em(0.8), 0, 0);
        _close.Click += (_, _) => Close();
        var body = new StackPanel { Margin = new Thickness(Chrome.Em(1)) };
        body.Children.Add(_text);
        body.Children.Add(_close);
        Content = body;
    }

    public string Sentence => _text.Text ?? string.Empty;

    public Button CloseButton => _close;
}
