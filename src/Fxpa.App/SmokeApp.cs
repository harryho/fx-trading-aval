using Avalonia;
using Avalonia.Themes.Simple;

namespace Fxpa.App;

public class SmokeApp : Application
{
    public override void Initialize()
    {
        // Without a theme a stock control has no template: it draws
        // nothing and takes a click only on its text.
        Styles.Add(new SimpleTheme());
    }
}
