using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Fxpa.App;

/// <summary>
/// The About dialog: the app's name, its version and its licence line, in
/// the source's own words.
/// </summary>
public sealed class AboutDialog : Window
{
    public const string ProductName = "Forex Professional Analyzer";
    public const string LicenceLine = "Copyright (c) 2005-2026 Harry Ho - MIT + No Claude License (MITNC-1.0)";

    private readonly Button _ok = new() { Content = "OK", IsDefault = true, IsCancel = true, MinWidth = Chrome.Em(5) };

    public AboutDialog()
    {
        Title = "About FXPA";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _ok.HorizontalAlignment = HorizontalAlignment.Right;
        _ok.HorizontalContentAlignment = HorizontalAlignment.Center;
        _ok.Margin = new Thickness(0, Chrome.Em(1), 0, 0);
        _ok.Click += (_, _) => Close();

        var body = new StackPanel { Margin = new Thickness(Chrome.Em(1.6)), MinWidth = Chrome.Em(24) };
        body.Children.Add(new TextBlock { Text = "FXPA", FontSize = Chrome.Em(1.8), FontWeight = FontWeight.Bold });
        body.Children.Add(new TextBlock { Text = ProductName, Margin = new Thickness(0, Chrome.Em(0.2), 0, 0) });
        body.Children.Add(new TextBlock { Text = VersionLine, Margin = new Thickness(0, Chrome.Em(0.8), 0, 0) });
        body.Children.Add(new TextBlock
        {
            Text = "The cross-platform edition, on Avalonia and .NET.",
            Foreground = Chrome.Muted,
        });
        body.Children.Add(new TextBlock
        {
            Text = LicenceLine,
            Foreground = Chrome.Muted,
            Margin = new Thickness(0, Chrome.Em(0.8), 0, 0),
        });
        body.Children.Add(_ok);
        Content = body;
    }

    public Button OkButton => _ok;

    /// <summary>The version the dialog names: the running app's own.</summary>
    public static string VersionLine
    {
        get
        {
            Version? version = typeof(AboutDialog).Assembly.GetName().Version;
            return "Version " + (version is null ? "unknown" : version.ToString(3));
        }
    }
}
