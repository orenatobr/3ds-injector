using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Injector.App;

/// <summary>Credits and licences.</summary>
public sealed class AboutWindow : Window
{
    private const string Text =
        "NewerSuperUltimateInjector turns Game Boy Advance and Nintendo 64 games into CIAs you can install on a 3DS with custom firmware.\n\n" +
        "Game Boy Advance: the Virtual Console injection method comes from New Super Ultimate Injector by Asdolo. This app does not " +
        "contain or use any of its files; it takes a Virtual Console CIA that you provide as the template.\n\n" +
        "Nintendo 64: every CIA carries a build of ctr64 by gl91306 (GPL-2.0, built on Mupen64Plus-Next and GLideN64), with the small " +
        "patches listed in the ctr64 folder of this project's repository, which also holds the corresponding source.\n\n" +
        "The window layout follows TeconMoon's WiiVC Injector and its macOS port.\n\n" +
        "This program is free software under the GNU General Public License version 2. Bring only games you own and dumped yourself.";

    public AboutWindow()
    {
        Title = "About NewerSuperUltimateInjector";
        Width = 560; SizeToContent = SizeToContent.Height; CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var ok = new Button { Content = "Close", HorizontalAlignment = HorizontalAlignment.Right };
        ok.Click += (_, _) => Close();
        Content = new StackPanel
        {
            Margin = new Thickness(24), Spacing = 14,
            Children =
            {
                new TextBlock { Text = $"NewerSuperUltimateInjector {MainWindow.Version}", FontSize = 20, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = Text, TextWrapping = TextWrapping.Wrap },
                ok,
            },
        };
    }
}
