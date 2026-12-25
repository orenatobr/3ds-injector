using System.Numerics;
using Injector.Core.Formats;
using SkiaSharp;

namespace Injector.Core.Art;

/// <summary>
/// Software renderer for the 3D model of a banner: poses the skeleton at a time, rasterizes the triangles with a depth buffer,
/// samples the textures and runs the texture environment stages per pixel. The HOME Menu's own camera and lighting are not in
/// the file, so the model is framed automatically from the front and lit flat (see <see cref="BannerScene"/>).
/// </summary>
public static class BannerRenderer
{
    /// <summary>
    /// Renders the banner's model at <paramref name="timeSeconds"/> into a new <paramref name="width"/> x <paramref name="height"/>
    /// bitmap with a transparent background. Parsing and texture decoding are repeated on every call; use
    /// <see cref="BannerScene.Load"/> to render many frames of one banner.
    /// </summary>
    /// <exception cref="InjectorException">The banner's model cannot be read.</exception>
    public static SKBitmap Render(Banner banner, double timeSeconds, int width, int height)
    {
        using var scene = BannerScene.Load(banner);
        return scene.Render(timeSeconds, width, height);
    }
}

/// <summary>
/// A banner's model, parsed and with its textures decoded once, ready to render frame after frame. Not thread safe: render from
/// one thread at a time.
/// </summary>
/// <remarks>
/// Approximations: the camera is a perspective camera on +Z looking at the middle of the animation's extent, the lighting is flat
/// (the vertex colour and the texture environment decide the colour), Smooth-skinned meshes follow their first bone, and
/// semi-transparent pixels are blended in draw order (they do not write depth).
/// </remarks>
public sealed class BannerScene : IDisposable
{
    private const float Fov = 0.5f; // vertical field of view in radians (about 29 degrees)
    private const float Fps = CgfxAnimation.FramesPerSecond;

    private readonly CgfxModel model;
    private readonly Dictionary<string, Texel> textures;
    private readonly MaterialInfo[] materials;
    private readonly string[] boneNames;
    private readonly List<Vector3> framePoints = [];
    private Vector3 center;

    private BannerScene(CgfxModel model, Dictionary<string, Texel> textures)
    {
        this.model = model;
        this.textures = textures;
        boneNames = model.Bones.Select(b => b.Name).ToArray();
        materials = model.Materials.Select(m => new MaterialInfo(m, textures)).ToArray();
    }

    /// <summary>Most texels a banner may decode in total (real banners use about 100 thousand).</summary>
    private const long MaxTexels = 4L * 1024 * 1024;

    /// <summary>Length of the animation in seconds (0 when the model has none); it loops when the animation loops.</summary>
    public double Duration { get; private set; }

    /// <summary>Parses the banner's model and decodes its textures.</summary>
    /// <exception cref="InjectorException">The banner's model cannot be read.</exception>
    public static BannerScene Load(Banner banner)
    {
        var cgfx = new Cgfx(banner.Cgfx);
        var models = cgfx.Models();
        if (models.Count == 0) throw new InjectorException("The banner model has no model in it.");
        var textures = new Dictionary<string, Texel>();
        long texels = 0;
        foreach (var (name, t) in cgfx.Textures())
        {
            // Only a texture of a possible size counts: a negative or huge size must not skew the total.
            try { Pica.CheckTexture(cgfx.Data, t.Offset, t.Width, t.Height, t.Format); }
            catch (InjectorException) { continue; }
            texels += (long)t.Width * t.Height;
            if (texels > MaxTexels) throw new InjectorException("The banner model has too many texels.");
            try
            {
                using var bmp = Pica.Decode(cgfx.Data, t.Offset, t.Width, t.Height, t.Format);
                textures[name] = Texel.From(bmp);
            }
            catch (InjectorException) { }
        }
        var scene = new BannerScene(models[0], textures);
        scene.Duration = models[0].Animations.Count > 0 ? models[0].Animations[0].FrameCount / Fps : 0;
        scene.Frame();
        return scene;
    }

    /// <summary>Renders the model at <paramref name="timeSeconds"/> into a new premultiplied bitmap of the given size (transparent around the model).</summary>
    public SKBitmap Render(double timeSeconds, int width, int height)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "The image size must be positive.");
        var frame = new Framebuffer(width, height);
        var camera = MakeCamera(width, height);
        var world = Pose(timeSeconds);
        for (var mi = 0; mi < model.Meshes.Count; mi++)
        {
            var mesh = model.Meshes[mi];
            if (!mesh.Visible || mesh.MaterialIndex < 0 || mesh.MaterialIndex >= materials.Length) continue;
            var shape = mesh.Shape;
            var mat = materials[mesh.MaterialIndex];
            foreach (var sub in shape.SubMeshes)
            {
                var m = BoneMatrix(world, sub);
                var tris = sub.Triangles;
                for (var t = 0; t + 2 < tris.Length; t += 3)
                {
                    var v0 = Project(shape, tris[t], m, camera);
                    var v1 = Project(shape, tris[t + 1], m, camera);
                    var v2 = Project(shape, tris[t + 2], m, camera);
                    frame.Triangle(v0, v1, v2, mat);
                }
            }
        }
        return frame.ToBitmap();
    }

    /// <summary>Releases the decoded textures (the scene cannot be rendered afterwards).</summary>
    public void Dispose() => textures.Clear();

    /// <summary>Frames the model: the centre of the posed geometry over the whole animation, and the points that must stay in view.</summary>
    private void Frame()
    {
        var samples = Duration > 0 ? 16 : 1;
        // Meshes may share one big shape, so the points kept are a fixed number however many indices the model lists.
        long total = 0;
        foreach (var mesh in model.Meshes)
            if (mesh.Visible) foreach (var sub in mesh.Shape.SubMeshes) total += sub.Triangles.Length;
        var stride = (int)(total * samples / 200_000) + 1;
        var seen = 0L;
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        for (var s = 0; s < samples; s++)
        {
            var world = Pose(Duration * s / samples);
            foreach (var mesh in model.Meshes)
            {
                if (!mesh.Visible) continue;
                foreach (var sub in mesh.Shape.SubMeshes)
                {
                    var m = BoneMatrix(world, sub);
                    foreach (var t in sub.Triangles)
                    {
                        if (seen++ % stride != 0) continue;
                        var p = Vector3.Transform(mesh.Shape.Positions[t], m);
                        framePoints.Add(p);
                        min = Vector3.Min(min, p);
                        max = Vector3.Max(max, p);
                    }
                }
            }
        }
        center = framePoints.Count > 0 ? (min + max) / 2 : Vector3.Zero;
        // The extent of the model is what matters, so a thinned set of points is enough to fit it.
        if (framePoints.Count > 2000)
        {
            var step = framePoints.Count / 2000 + 1;
            var thinned = framePoints.Where((_, i) => i % step == 0).ToList();
            framePoints.Clear();
            framePoints.AddRange(thinned);
        }
    }

    /// <summary>Camera for a frame size: a perspective view from +Z that keeps every framed point in view.</summary>
    private Camera MakeCamera(int width, int height)
    {
        var tanV = MathF.Tan(Fov / 2);
        var tanH = tanV * width / height;
        var dist = 1f;
        foreach (var p in framePoints)
        {
            var rel = p - center;
            var need = rel.Z + Math.Max(MathF.Abs(rel.X) / tanH, MathF.Abs(rel.Y) / tanV);
            if (need > dist) dist = need;
        }
        return new Camera(width / 2f, height / 2f, height / 2f / tanV, dist * 1.08f, center);
    }

    /// <summary>World matrix of every bone at a time (row vectors: local * parent).</summary>
    private Matrix4x4[] Pose(double seconds)
    {
        var bones = model.Bones;
        var scale = bones.Select(b => b.Scale).ToArray();
        var rot = bones.Select(b => b.Rotation).ToArray();
        var trans = bones.Select(b => b.Translation).ToArray();
        if (model.Animations.Count > 0)
        {
            var anim = model.Animations[0];
            var frame = anim.FrameAt(seconds);
            foreach (var track in anim.Tracks)
            {
                var bone = Array.IndexOf(boneNames, track.Target);
                if (bone < 0) continue;
                var v = track.Curve.Evaluate(frame);
                switch (track.Channel)
                {
                    case CgfxChannel.ScaleX: scale[bone].X = v; break;
                    case CgfxChannel.ScaleY: scale[bone].Y = v; break;
                    case CgfxChannel.ScaleZ: scale[bone].Z = v; break;
                    case CgfxChannel.RotationX: rot[bone].X = v; break;
                    case CgfxChannel.RotationY: rot[bone].Y = v; break;
                    case CgfxChannel.RotationZ: rot[bone].Z = v; break;
                    case CgfxChannel.TranslationX: trans[bone].X = v; break;
                    case CgfxChannel.TranslationY: trans[bone].Y = v; break;
                    case CgfxChannel.TranslationZ: trans[bone].Z = v; break;
                }
            }
        }
        var world = new Matrix4x4[bones.Count];
        var done = new bool[bones.Count];
        for (var i = 0; i < bones.Count; i++) Solve(i);
        return world;

        void Solve(int i)
        {
            if (done[i]) return;
            done[i] = true;
            var local = Matrix4x4.CreateScale(scale[i])
                * Matrix4x4.CreateRotationX(rot[i].X)
                * Matrix4x4.CreateRotationY(rot[i].Y)
                * Matrix4x4.CreateRotationZ(rot[i].Z)
                * Matrix4x4.CreateTranslation(trans[i]);
            var parent = bones[i].ParentIndex;
            if (parent >= 0 && parent < bones.Count)
            {
                Solve(parent);
                // Y-axial billboards keep their place under the parent but face the viewer (camera on +Z): they ignore the parent's rotation.
                var billboard = bones[i].Billboard == 6 || bones[i].Billboard == 7;
                world[i] = billboard
                    ? Matrix4x4.CreateScale(scale[i]) * Matrix4x4.CreateTranslation(Vector3.Transform(trans[i], world[parent]))
                    : local * world[parent];
            }
            else world[i] = local;
        }
    }

    private static Matrix4x4 BoneMatrix(Matrix4x4[] world, CgfxSubMesh sub) =>
        sub.BoneIndices.Length > 0 && sub.BoneIndices[0] >= 0 && sub.BoneIndices[0] < world.Length
            ? world[sub.BoneIndices[0]]
            : Matrix4x4.Identity;

    /// <summary>A vertex after projection: screen position, 1/depth and the attributes interpolated in perspective.</summary>
    private readonly record struct Vert(float X, float Y, float InvDepth, Vector2 Uv0, Vector2 Uv1, Vector2 Uv2, Vector3 Normal, Vector4 Color);

    private static Vert Project(CgfxShape shape, int i, Matrix4x4 m, Camera cam)
    {
        var p = Vector3.Transform(shape.Positions[i], m) - cam.Center;
        var depth = cam.Distance - p.Z;
        if (depth < 1e-3f) depth = 1e-3f;
        var n = shape.Normals is null ? Vector3.UnitZ : Vector3.TransformNormal(shape.Normals[i], m);
        if (n.LengthSquared() > 1e-12f) n = Vector3.Normalize(n);
        return new Vert(
            cam.Cx + cam.Focal * p.X / depth,
            cam.Cy - cam.Focal * p.Y / depth,
            1 / depth,
            Coord(shape.TexCoords[0], i),
            Coord(shape.TexCoords[1], i),
            Coord(shape.TexCoords[2], i),
            n,
            shape.Colors is { } colors && i < colors.Length ? colors[i] : Vector4.One);
    }

    private static Vector2 Coord(Vector2[]? set, int i) => set is not null && i < set.Length ? set[i] : Vector2.Zero;

    /// <summary>Projection of the scene: the screen centre, focal length, camera distance and the point the camera looks at.</summary>
    private readonly record struct Camera(float Cx, float Cy, float Focal, float Distance, Vector3 Center);

    /// <summary>A decoded texture: its texels in rows from the top, and the PICA sampling.</summary>
    private sealed class Texel(SKColor[] pixels, int width, int height)
    {
        public static Texel From(SKBitmap bmp) => new(bmp.Pixels, bmp.Width, bmp.Height);

        /// <summary>Bilinear sample at a coordinate (0 to 1 across the texture) with PICA wrap modes (0 clamp, 1 border, 2 repeat, 3 mirror).</summary>
        public Vector4 Sample(float u, float v, int wrapU, int wrapV)
        {
            var fx = u * width - 0.5f;
            var fy = v * height - 0.5f;
            var x0 = (int)MathF.Floor(fx);
            var y0 = (int)MathF.Floor(fy);
            var ax = fx - x0;
            var ay = fy - y0;
            var xa = Wrap(x0, width, wrapU);
            var xb = Wrap(x0 + 1, width, wrapU);
            var ya = Wrap(y0, height, wrapV);
            var yb = Wrap(y0 + 1, height, wrapV);
            return Vector4.Lerp(
                Vector4.Lerp(At(xa, ya), At(xb, ya), ax),
                Vector4.Lerp(At(xa, yb), At(xb, yb), ax),
                ay);
        }

        private Vector4 At(int x, int y)
        {
            var c = pixels[y * width + x];
            return new Vector4(c.Red, c.Green, c.Blue, c.Alpha) / 255f;
        }

        private static int Wrap(int i, int n, int mode)
        {
            switch (mode)
            {
                case 2: // repeat
                    return ((i % n) + n) % n;
                case 3: // mirror
                    {
                        var period = 2 * n;
                        var k = ((i % period) + period) % period;
                        return k < n ? k : period - 1 - k;
                    }
                default: // clamp to edge (a border colour is approximated by the edge)
                    return Math.Clamp(i, 0, n - 1);
            }
        }
    }

    /// <summary>What a material draws: its texture slots, its texture environment and its face culling.</summary>
    private sealed class MaterialInfo
    {
        public MaterialInfo(CgfxMaterial material, Dictionary<string, Texel> textures)
        {
            Culling = material.Culling;
            Stages = material.Stages;
            Slots = new Slot?[3];
            for (var i = 0; i < Math.Min(3, material.Textures.Length); i++)
            {
                var t = material.Textures[i];
                Slots[i] = new Slot(textures.GetValueOrDefault(t.TextureName), t);
            }
            Active = Stages.Select(s => !(s.ColorCombine == CgfxTevCombine.Replace && s.ColorSources[0] == CgfxTevSource.Previous
                && s.AlphaCombine == CgfxTevCombine.Replace && s.AlphaSources[0] == CgfxTevSource.Previous)).ToArray();
        }

        public CgfxCulling Culling { get; }

        public CgfxTevStage[] Stages { get; }

        public Slot?[] Slots { get; }

        public bool[] Active { get; }

        /// <summary>A texture slot: its texture (null when the texture is missing) and how its coordinates are generated.</summary>
        public sealed record Slot(Texel? Texture, CgfxTextureSlot Desc);
    }

    /// <summary>The frame being drawn: premultiplied colour, and depth as 1/distance (larger is nearer).</summary>
    private sealed class Framebuffer(int width, int height)
    {
        private readonly Vector4[] color = new Vector4[width * height];
        private readonly float[] depth = new float[width * height];

        /// <summary>Rasterizes one triangle: depth tested per pixel, attributes interpolated in perspective, shaded by the material.</summary>
        public void Triangle(Vert v0, Vert v1, Vert v2, MaterialInfo mat)
        {
            var area = Edge(v0.X, v0.Y, v1.X, v1.Y, v2.X, v2.Y);
            if (MathF.Abs(area) < 1e-6f) return;
            var front = area < 0; // counter-clockwise on screen (y up) is the front face
            if (mat.Culling == CgfxCulling.Back && !front) return;
            if (mat.Culling == CgfxCulling.Front && front) return;

            var minX = Math.Max(0, (int)MathF.Floor(MathF.Min(v0.X, MathF.Min(v1.X, v2.X))));
            var maxX = Math.Min(width - 1, (int)MathF.Ceiling(MathF.Max(v0.X, MathF.Max(v1.X, v2.X))));
            var minY = Math.Max(0, (int)MathF.Floor(MathF.Min(v0.Y, MathF.Min(v1.Y, v2.Y))));
            var maxY = Math.Min(height - 1, (int)MathF.Ceiling(MathF.Max(v0.Y, MathF.Max(v1.Y, v2.Y))));
            for (var y = minY; y <= maxY; y++)
                for (var x = minX; x <= maxX; x++)
                {
                    var px = x + 0.5f;
                    var py = y + 0.5f;
                    var w0 = Edge(v1.X, v1.Y, v2.X, v2.Y, px, py) / area;
                    var w1 = Edge(v2.X, v2.Y, v0.X, v0.Y, px, py) / area;
                    var w2 = 1 - w0 - w1;
                    if (w0 < -1e-4f || w1 < -1e-4f || w2 < -1e-4f) continue;
                    var q = w0 * v0.InvDepth + w1 * v1.InvDepth + w2 * v2.InvDepth;
                    var index = y * width + x;
                    if (q <= depth[index]) continue;

                    var p0 = w0 * v0.InvDepth / q;
                    var p1 = w1 * v1.InvDepth / q;
                    var p2 = w2 * v2.InvDepth / q;
                    var c = Shade(mat,
                        v0.Uv0 * p0 + v1.Uv0 * p1 + v2.Uv0 * p2,
                        v0.Uv1 * p0 + v1.Uv1 * p1 + v2.Uv1 * p2,
                        v0.Uv2 * p0 + v1.Uv2 * p1 + v2.Uv2 * p2,
                        v0.Normal * p0 + v1.Normal * p1 + v2.Normal * p2,
                        v0.Color * p0 + v1.Color * p1 + v2.Color * p2);
                    var a = c.W;
                    if (a < 0.004f) continue;
                    if (a >= 0.5f) depth[index] = q;
                    color[index] = new Vector4(c.X * a, c.Y * a, c.Z * a, a) + color[index] * (1 - a);
                }
        }

        /// <summary>The frame as a premultiplied RGBA bitmap.</summary>
        public SKBitmap ToBitmap()
        {
            var bmp = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
            var pixels = new SKColor[color.Length];
            for (var i = 0; i < color.Length; i++)
            {
                var c = color[i];
                pixels[i] = new SKColor(Byte(c.X), Byte(c.Y), Byte(c.Z), Byte(c.W));
            }
            bmp.Pixels = pixels;
            return bmp;
        }

        private static byte Byte(float v) => (byte)Math.Clamp(MathF.Round(v * 255), 0, 255);

        private static float Edge(float ax, float ay, float bx, float by, float px, float py) => (bx - ax) * (py - ay) - (by - ay) * (px - ax);

        /// <summary>Runs the texture environment stages for one pixel and returns its colour and alpha (0 to 1).</summary>
        private static Vector4 Shade(MaterialInfo mat, Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector3 normal, Vector4 vertexColor)
        {
            var prev = vertexColor; // the previous stage of the first stage is the vertex colour
            for (var s = 0; s < mat.Stages.Length; s++)
            {
                if (!mat.Active[s]) continue;
                var st = mat.Stages[s];
                var constant = ColorOf(st.Constant);
                var rgbA = Operand(Fetch(st.ColorSources[0], mat, vertexColor, constant, prev, normal, uv0, uv1, uv2), st.ColorOperands[0]);
                var rgbB = Operand(Fetch(st.ColorSources[1], mat, vertexColor, constant, prev, normal, uv0, uv1, uv2), st.ColorOperands[1]);
                var rgbC = Operand(Fetch(st.ColorSources[2], mat, vertexColor, constant, prev, normal, uv0, uv1, uv2), st.ColorOperands[2]);
                var aA = AlphaOperand(Fetch(st.AlphaSources[0], mat, vertexColor, constant, prev, normal, uv0, uv1, uv2), st.AlphaOperands[0]);
                var aB = AlphaOperand(Fetch(st.AlphaSources[1], mat, vertexColor, constant, prev, normal, uv0, uv1, uv2), st.AlphaOperands[1]);
                var aC = AlphaOperand(Fetch(st.AlphaSources[2], mat, vertexColor, constant, prev, normal, uv0, uv1, uv2), st.AlphaOperands[2]);
                var rgb = Combine(st.ColorCombine, rgbA, rgbB, rgbC);
                var alpha = Combine(st.AlphaCombine, new Vector4(aA), new Vector4(aB), new Vector4(aC)).W;
                prev = new Vector4(
                    Math.Clamp(rgb.X * st.ColorScale, 0, 1),
                    Math.Clamp(rgb.Y * st.ColorScale, 0, 1),
                    Math.Clamp(rgb.Z * st.ColorScale, 0, 1),
                    Math.Clamp(alpha * st.AlphaScale, 0, 1));
            }
            return prev;
        }

        /// <summary>The colour of a source: a texture, the vertex colour, the stage constant or the previous stage.</summary>
        private static Vector4 Fetch(CgfxTevSource src, MaterialInfo mat, Vector4 vertexColor, Vector4 constant, Vector4 previous,
            Vector3 normal, Vector2 uv0, Vector2 uv1, Vector2 uv2) => src switch
        {
            CgfxTevSource.PrimaryColor or CgfxTevSource.FragmentPrimaryColor => vertexColor,
            CgfxTevSource.Texture0 => Texture(mat, 0, normal, uv0, uv1, uv2),
            CgfxTevSource.Texture1 => Texture(mat, 1, normal, uv0, uv1, uv2),
            CgfxTevSource.Texture2 => Texture(mat, 2, normal, uv0, uv1, uv2),
            CgfxTevSource.Constant => constant,
            CgfxTevSource.Previous => previous,
            _ => Vector4.One,
        };

        private static Vector4 ColorOf(uint rgba) => new(
            (rgba & 0xFF) / 255f, ((rgba >> 8) & 0xFF) / 255f, ((rgba >> 16) & 0xFF) / 255f, (rgba >> 24) / 255f);

        /// <summary>RGB operand: colour, one minus colour, alpha, one minus alpha (PICA).</summary>
        private static Vector4 Operand(Vector4 c, int op) => op switch
        {
            1 => Vector4.One - c,
            2 => new Vector4(c.W),
            3 => Vector4.One - new Vector4(c.W),
            _ => c,
        };

        /// <summary>Alpha operand: alpha or one minus alpha (PICA).</summary>
        private static float AlphaOperand(Vector4 c, int op) => op == 1 ? 1 - c.W : c.W;

        private static Vector4 Texture(MaterialInfo mat, int slot, Vector3 normal, Vector2 uv0, Vector2 uv1, Vector2 uv2)
        {
            if (slot >= mat.Slots.Length || mat.Slots[slot] is not { } s) return Vector4.One;
            var uv = Coordinates(s.Desc, normal, uv0, uv1, uv2);
            return s.Texture is null ? Vector4.One : s.Texture.Sample(uv.X, uv.Y, s.Desc.WrapU, s.Desc.WrapV);
        }

        private static Vector2 Coordinates(CgfxTextureSlot desc, Vector3 normal, Vector2 uv0, Vector2 uv1, Vector2 uv2)
        {
            if (desc.Mapping is CgfxMapping.CameraSphereEnv or CgfxMapping.CameraCubeEnv)
                return new Vector2(0.5f + 0.5f * normal.X, 0.5f - 0.5f * normal.Y);
            var uv = desc.UvSet switch { 1 => uv1, 2 => uv2, _ => uv0 };
            // The texture rows run from the bottom of the picture, so v is flipped to show the picture the right way up.
            return new Vector2(uv.X * desc.Scale.X + desc.Translation.X, 1 - (uv.Y * desc.Scale.Y + desc.Translation.Y));
        }

        /// <summary>The PICA combiners on colours (x, y, z) or alphas (w).</summary>
        private static Vector4 Combine(CgfxTevCombine mode, Vector4 a, Vector4 b, Vector4 c) => mode switch
        {
            CgfxTevCombine.Modulate => a * b,
            CgfxTevCombine.Add => a + b,
            CgfxTevCombine.AddSigned => a + b - new Vector4(0.5f),
            CgfxTevCombine.Interpolate => a * c + b * (Vector4.One - c),
            CgfxTevCombine.Subtract => a - b,
            CgfxTevCombine.DotProduct3Rgb or CgfxTevCombine.DotProduct3Rgba => new Vector4(4 * Vector3.Dot(
                new Vector3(a.X, a.Y, a.Z) - new Vector3(0.5f), new Vector3(b.X, b.Y, b.Z) - new Vector3(0.5f))),
            CgfxTevCombine.MultiplyAdd => a * b + c,
            CgfxTevCombine.AddMultiply => (a + b) * c,
            _ => a,
        };
    }
}
