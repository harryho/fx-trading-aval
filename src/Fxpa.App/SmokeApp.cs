using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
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

        // One scroll bar for every list: slim, all of it track, with a
        // thumb that can be seen. The theme's arrow buttons take a
        // short bar's whole length and leave its thumb no room; the
        // wheel, the keys and a click on the track already step.
        Styles.Add(new Style(x => x.OfType<ScrollBar>().Class(":vertical"))
        {
            Setters = { new Setter(Layoutable.WidthProperty, Chrome.ScrollBarWidth) },
        });
        Styles.Add(new Style(x => x.OfType<ScrollBar>().Class(":horizontal"))
        {
            Setters = { new Setter(Layoutable.HeightProperty, Chrome.ScrollBarWidth) },
        });
        foreach (string arrow in new[] { "PART_LineUpButton", "PART_LineDownButton" })
        {
            Styles.Add(new Style(x => x.OfType<ScrollBar>().Template().OfType<RepeatButton>().Name(arrow))
            {
                Setters = { new Setter(Visual.IsVisibleProperty, false) },
            });
        }

        Styles.Add(new Style(x => x.OfType<ScrollBar>().Class(":vertical").Template().OfType<Thumb>())
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, Chrome.Muted),
                new Setter(Layoutable.WidthProperty, Chrome.ScrollThumbWidth),
                new Setter(Layoutable.MinHeightProperty, Chrome.ScrollThumbLeast),
            },
        });
        Styles.Add(new Style(x => x.OfType<ScrollBar>().Class(":horizontal").Template().OfType<Thumb>())
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, Chrome.Muted),
                new Setter(Layoutable.HeightProperty, Chrome.ScrollThumbWidth),
                new Setter(Layoutable.MinWidthProperty, Chrome.ScrollThumbLeast),
            },
        });
    }
}
