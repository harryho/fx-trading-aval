using System.Collections.Generic;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Fxpa.Core.Session;

namespace Fxpa.App;

/// <summary>
/// What the workspace holds, for a trader reporting a fault: the
/// diagnostics snapshot as it stood when the dialog opened, as text that
/// can be selected and copied.
/// </summary>
public sealed class DiagnosticsDialog : Window
{
    private readonly TextBox _text = new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        BorderThickness = new Thickness(0),
    };

    private readonly Button _close = new() { Content = "Close", IsDefault = true, IsCancel = true, MinWidth = Chrome.Em(5) };

    public DiagnosticsDialog(WorkspaceSnapshot snapshot)
        : this(snapshot, new List<KeyValuePair<string, string>>())
    {
    }

    public DiagnosticsDialog(WorkspaceSnapshot snapshot, IReadOnlyList<KeyValuePair<string, string>> hostFacts)
    {
        Title = "Diagnostics";
        Width = Chrome.Em(36);
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var lines = new StringBuilder();
        foreach (KeyValuePair<string, string> line in snapshot.Describe())
        {
            lines.Append(line.Key).Append(": ").Append(line.Value).Append('\n');
        }

        foreach (KeyValuePair<string, string> line in hostFacts)
        {
            lines.Append(line.Key).Append(": ").Append(line.Value).Append('\n');
        }

        _text.Text = lines.ToString().TrimEnd('\n');
        _close.HorizontalAlignment = HorizontalAlignment.Right;
        _close.HorizontalContentAlignment = HorizontalAlignment.Center;
        _close.Margin = new Thickness(0, Chrome.Em(0.8), 0, 0);
        _close.Click += (_, _) => Close();

        var body = new StackPanel { Margin = new Thickness(Chrome.Em(1)) };
        body.Children.Add(_text);
        body.Children.Add(_close);
        Content = body;
    }

    /// <summary>The lines the dialog shows.</summary>
    public string Lines => _text.Text ?? string.Empty;

    public Button CloseButton => _close;
}
