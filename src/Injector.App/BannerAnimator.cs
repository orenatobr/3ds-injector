using System.Diagnostics;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Injector.Core.Art;
using Injector.Core.Formats;

namespace Injector.App;

/// <summary>
/// Plays the 3D banner in the preview: a timer asks for a frame about 30 times a second, the frame is rendered on a background
/// thread and shown on the UI thread. A frame is skipped while the previous one is still being rendered, so a slow machine lowers
/// the frame rate instead of queueing work.
/// </summary>
internal sealed class BannerAnimator : IDisposable
{
    private const int Width = 256, Height = 144;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch _clock = new();
    private readonly Action<Bitmap> _show;
    private readonly List<BannerScene> _retired = [];
    private BannerScene? _scene, _inFlight;
    private bool _visible, _disposed;

    /// <summary>Creates an animator that hands each frame to <paramref name="show"/> on the UI thread.</summary>
    public BannerAnimator(Action<Bitmap> show)
    {
        _show = show;
        _timer.Tick += (_, _) => Tick();
    }

    /// <summary>Plays <paramref name="scene"/> from its start (<c>null</c> stops the animation and keeps the flat picture).</summary>
    public void SetScene(BannerScene? scene)
    {
        if (_disposed)
        {
            scene?.Dispose();
            return;
        }
        if (_scene is { } old)
        {
            // A frame may still be rendering from the old scene: it is released when that frame is done.
            if (ReferenceEquals(old, _inFlight)) _retired.Add(old);
            else old.Dispose();
        }
        _scene = scene;
        _clock.Restart();
        if (scene is null) _timer.Stop();
        else if (_visible) _timer.Start();
    }

    /// <summary>Runs the timer while the window is visible and stops it when the window is hidden.</summary>
    public void SetVisible(bool visible)
    {
        _visible = visible;
        if (!visible || _scene is null) _timer.Stop();
        else _timer.Start();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        if (_inFlight is null) ReleaseAll();
    }

    private void Tick()
    {
        var scene = _scene;
        if (_inFlight is not null || scene is null) return;
        _inFlight = scene;
        var seconds = _clock.Elapsed.TotalSeconds;
        _ = Task.Run(() =>
        {
            using var frame = scene.Render(seconds, Width, Height);
            return Injector.Core.Art.Images.Png(frame);
        }).ContinueWith(t => Dispatcher.UIThread.Post(() => Finish(scene, t.IsCompletedSuccessfully ? t.Result : null)));
    }

    private void Finish(BannerScene rendered, byte[]? png)
    {
        _inFlight = null;
        if (_retired.Remove(rendered)) rendered.Dispose();
        if (_disposed)
        {
            ReleaseAll();
            return;
        }
        if (!ReferenceEquals(rendered, _scene) || png is null) return;
        using var stream = new MemoryStream(png);
        _show(new Bitmap(stream));
    }

    private void ReleaseAll()
    {
        _scene?.Dispose();
        _scene = null;
        foreach (var r in _retired) r.Dispose();
        _retired.Clear();
    }

    /// <summary>Parses a banner and loads it for animation, or returns <c>null</c> when it cannot be rendered.</summary>
    public static BannerScene? TryLoad(byte[] bannerFile)
    {
        try
        {
            var banner = Banner.TryParse(bannerFile);
            return banner is null ? null : BannerScene.Load(banner);
        }
        catch (Exception e) when (e is InjectorException or ArgumentException or IndexOutOfRangeException or OverflowException or InvalidOperationException)
        {
            // Damaged or unexpected model: the preview keeps the flat picture.
            return null;
        }
    }
}
