using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Injector.App;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            desktop.MainWindow = window;
            if (Environment.GetEnvironmentVariable("INJECTOR_UITEST") == "1")
                window.Opened += async (_, _) => desktop.Shutdown(await UiSelfTest.RunAsync(window));
        }
        base.OnFrameworkInitializationCompleted();
    }
}
