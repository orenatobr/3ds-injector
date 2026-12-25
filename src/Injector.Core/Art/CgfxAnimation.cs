namespace Injector.Core.Art;

/// <summary>One transform channel of a bone (scale, Euler rotation or translation, per axis).</summary>
public enum CgfxChannel
{
    /// <summary>Scale on X.</summary>
    ScaleX,
    /// <summary>Scale on Y.</summary>
    ScaleY,
    /// <summary>Scale on Z.</summary>
    ScaleZ,
    /// <summary>Rotation around X (radians).</summary>
    RotationX,
    /// <summary>Rotation around Y (radians).</summary>
    RotationY,
    /// <summary>Rotation around Z (radians).</summary>
    RotationZ,
    /// <summary>Translation on X.</summary>
    TranslationX,
    /// <summary>Translation on Y.</summary>
    TranslationY,
    /// <summary>Translation on Z.</summary>
    TranslationZ,
}

/// <summary>A keyframe: frame number, value and the Hermite tangents (slopes per frame).</summary>
/// <param name="Frame">Frame number.</param>
/// <param name="Value">Value at the frame.</param>
/// <param name="InSlope">Tangent arriving at the key.</param>
/// <param name="OutSlope">Tangent leaving the key.</param>
public readonly record struct CgfxKey(float Frame, float Value, float InSlope, float OutSlope);

/// <summary>How values between two keys are computed.</summary>
public enum CgfxInterpolation
{
    /// <summary>Hold the value of the earlier key.</summary>
    Step,
    /// <summary>Straight line between the keys.</summary>
    Linear,
    /// <summary>Cubic Hermite curve through the keys using their tangents.</summary>
    Hermite,
}

/// <summary>A curve of keyframes for one channel.</summary>
/// <param name="keys">Keys sorted by frame (one key for a constant channel).</param>
/// <param name="interpolation">How values between keys are computed.</param>
public sealed class CgfxCurve(CgfxKey[] keys, CgfxInterpolation interpolation)
{
    /// <summary>The keys, sorted by frame.</summary>
    public CgfxKey[] Keys { get; } = keys;

    /// <summary>How values between keys are computed.</summary>
    public CgfxInterpolation Interpolation { get; } = interpolation;

    /// <summary>Value at <paramref name="frame"/>, held before the first key and after the last.</summary>
    public float Evaluate(float frame)
    {
        var k = Keys;
        if (k.Length == 0) return 0;
        if (k.Length == 1 || frame <= k[0].Frame) return k[0].Value;
        var last = k[^1];
        if (frame >= last.Frame) return last.Value;
        var i = 0;
        while (i < k.Length - 2 && k[i + 1].Frame <= frame) i++;
        var a = k[i];
        var b = k[i + 1];
        var span = b.Frame - a.Frame;
        if (span <= 0) return b.Value;
        var t = (frame - a.Frame) / span;
        if (Interpolation == CgfxInterpolation.Step) return a.Value;
        if (Interpolation == CgfxInterpolation.Linear) return a.Value + (b.Value - a.Value) * t;
        var t2 = t * t;
        var t3 = t2 * t;
        var m0 = a.OutSlope * span;
        var m1 = b.InSlope * span;
        return (2 * t3 - 3 * t2 + 1) * a.Value + (t3 - 2 * t2 + t) * m0 + (-2 * t3 + 3 * t2) * b.Value + (t3 - t2) * m1;
    }
}

/// <summary>A track: one channel of one bone (named as the bone) driven by a curve.</summary>
/// <param name="Target">Bone name.</param>
/// <param name="Channel">Which transform channel.</param>
/// <param name="Curve">The curve.</param>
public sealed record CgfxTrack(string Target, CgfxChannel Channel, CgfxCurve Curve);

/// <summary>A skeletal animation: tracks on bones, a frame count at 30 fps, and whether it loops.</summary>
/// <param name="Name">Animation name.</param>
/// <param name="FrameCount">Length in frames.</param>
/// <param name="Loop">True to repeat after the last frame.</param>
/// <param name="Tracks">The tracks.</param>
public sealed record CgfxAnimation(string Name, float FrameCount, bool Loop, IReadOnlyList<CgfxTrack> Tracks)
{
    /// <summary>The frame rate the 3DS HOME Menu plays animations at.</summary>
    public const float FramesPerSecond = 30f;

    /// <summary>Frame that plays <paramref name="seconds"/> after the start, wrapped to the length when the animation loops.</summary>
    public float FrameAt(double seconds)
    {
        var f = (float)(Math.Max(0, seconds) * FramesPerSecond);
        if (FrameCount <= 0) return 0;
        return Loop ? f % FrameCount : Math.Min(f, FrameCount);
    }
}
