using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Injector.Core.Art;
using Injector.Core.Formats;

namespace Injector.App;

/// <summary>
/// Plays the 3D banner in the preview: a timer asks for a frame about 30 times a second, the frame is rendered on a background
/// thread and shown on the UI thread. A frame is skipped while the previous one is still being rendered, so a slow machine lowers
/// the frame rate instead of queueing work.
/// </summary>
/// <remarks>
/// The frames are copied into one <see cref="WriteableBitmap"/> that stays the source of the image. Giving the image a new bitmap
/// for every frame (as an earlier version did, through a PNG) made the window lay itself out and redraw about 30 times a second
/// even while the banner rested, which showed as flickering colours. A frame identical to the one on screen is not drawn at all.
/// </remarks>
internal sealed class BannerAnimator : IDisposable
{
    private const int Width = 256, Height = 144;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch _clock = new();
    private readonly Action<Bitmap> _attach;
    private readonly Action _redraw;
    private readonly List<BannerScene> _retired = [];
    private BannerScene? _scene, _inFlight;
    private WriteableBitmap? _bitmap;
    private byte[]? _last;
    private bool _visible, _disposed, _attached;

    /// <summary>
    /// Creates an animator. <paramref name="attach"/> gives the bitmap that holds the frames to the image (once, and again after the
    /// image showed something else); <paramref name="redraw"/> asks the image to draw it again after the pixels changed.
    /// </summary>
    public BannerAnimator(Action<Bitmap> attach, Action redraw)
    {
        _attach = attach;
        _redraw = redraw;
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
        _attached = false; // the image shows the flat picture until the first frame of this scene arrives
        _last = null;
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
            return frame.Bytes; // premultiplied RGBA, Width x Height
        }).ContinueWith(t => Dispatcher.UIThread.Post(() => Finish(scene, t.IsCompletedSuccessfully ? t.Result : null)));
    }

    private void Finish(BannerScene rendered, byte[]? pixels)
    {
        _inFlight = null;
        if (_retired.Remove(rendered)) rendered.Dispose();
        if (_disposed)
        {
            ReleaseAll();
            return;
        }
        if (!ReferenceEquals(rendered, _scene) || pixels is null || pixels.Length != Width * Height * 4) return;
        if (_attached && _last is not null && _last.AsSpan().SequenceEqual(pixels)) return; // nothing moved: nothing to draw
        _last = pixels;
        _bitmap ??= new WriteableBitmap(new PixelSize(Width, Height), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Premul);
        using (var fb = _bitmap.Lock())
            for (var y = 0; y < Height; y++)
                Marshal.Copy(pixels, y * Width * 4, fb.Address + y * fb.RowBytes, Width * 4);
        if (!_attached)
        {
            _attached = true;
            _attach(_bitmap);
        }
        else _redraw();
    }

    private void ReleaseAll()
    {
        _scene?.Dispose();
        _scene = null;
        _bitmap?.Dispose();
        _bitmap = null;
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
