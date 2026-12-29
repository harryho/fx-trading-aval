using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;
using Avalonia.Themes.Simple;

namespace Fxpa.App;

public class SmokeApp : Application
{
    public override void Initialize()
    {
        // Without a theme a stock control has no template: it draws
        // nothing and takes a click only on its text.
        Styles.Add(new SimpleTheme());

        // The theme sizes its text from these three; the windows and the
        // lists they open take the same size, so one number scales all.
        Resources["FontSizeSmall"] = Chrome.Em(0.85);
        Resources["FontSizeNormal"] = Chrome.FontSize;
        Resources["FontSizeLarge"] = Chrome.Em(1.3);
        Styles.Add(new Style(x => x.Is<TopLevel>())
        {
            Setters = { new Setter(TemplatedControl.FontSizeProperty, Chrome.FontSize) },
        });
    }
}
