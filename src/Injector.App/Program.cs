using Avalonia;
using Avalonia.Headless;
using Avalonia.Skia;

namespace Injector.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (Environment.GetEnvironmentVariable("INJECTOR_SELFTEST") == "1") return SelfTest.RunEngine();
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>();
        // The UI self test needs no screen: it runs on Avalonia's headless platform (also what the CI runners use).
        return Environment.GetEnvironmentVariable("INJECTOR_UITEST") == "1"
            ? builder.UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            : builder.UsePlatformDetect();
    }
}
