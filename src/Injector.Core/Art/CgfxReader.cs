using System.Numerics;
using System.Text;
using Injector.Core.Formats;

namespace Injector.Core.Art;

/// <summary>
/// Reads the models of a CGFX file. Offsets follow the layout of the CGFX format (self-relative pointers, a count before
/// each pointer for lists and dictionaries). Only what a banner needs is read: geometry, skeleton, texture slots, texture
/// environment, face culling and skeletal animations.
/// </summary>
internal sealed class CgfxReader(byte[] d)
{
    private const uint TypeSkeletal = 0x40000092;
    private const uint TypeAttribute = 0x40000001, TypeInterleaved = 0x40000002, TypeFixed = 0x80000000;
    private const int GlUnsignedByte = 0x1401, GlShort = 0x1402, GlUnsignedShort = 0x1403, GlFloat = 0x1406, GlByte = 0x1400;
    private const int ChannelStartBit = 6, InexistentStartBit = 16;

    /// <summary>Most bones accepted (the pose is solved parent first, so this also bounds the depth of that walk).</summary>
    private const int MaxBones = 1024;

    /// <summary>Reads every model of the file.</summary>
    public IReadOnlyList<CgfxModel> ReadModels() => Bin.Guard(ReadModelsCore, "The banner model");

    private List<CgfxModel> ReadModelsCore()
    {
        if (d.Length < 0x30 || !d.AsSpan(0, 4).SequenceEqual("CGFX"u8) || !d.AsSpan(0x14, 4).SequenceEqual("DATA"u8))
            throw new InjectorException("The banner model is not a CGFX file.");
        var headerRevision = U32(8);
        var animations = ReadAnimations(headerRevision);
        var models = new List<CgfxModel>();
        foreach (var (name, obj) in Dict(0x1C))
        {
            var skeleton = U32(obj) == TypeSkeletal ? Ptr(obj + 0xE0) : -1;
            var bones = skeleton < 0 ? new List<CgfxBone>() : ReadBones(skeleton);
            var materials = ReadMaterials(Dict(obj + 0xBC).Select(m => m.Obj).ToList());
            var shapes = ReadList(obj + 0xC4).Select(ReadShape).ToList();
            var meshes = new List<CgfxMesh>();
            foreach (var m in ReadList(obj + 0xB4))
            {
                var shapeIndex = I32(m + 0x18);
                if (shapeIndex < 0 || shapeIndex >= shapes.Count) continue;
                // Meshes can share a shape: every use of it costs its triangles again, so it is charged each time.
                Spend(1 + shapes[shapeIndex].SubMeshes.Sum(sm => 1L + sm.Triangles.Length));
                meshes.Add(new CgfxMesh(shapes[shapeIndex], I32(m + 0x1C), d[m + 0x24] != 0, d[m + 0x25]));
            }
            models.Add(new CgfxModel(name, bones, meshes, materials, animations));
        }
        return models;
    }

    private uint U32(int o) => BitConverter.ToUInt32(d, o);

    private int I32(int o) => BitConverter.ToInt32(d, o);

    private float F32(int o) => BitConverter.ToSingle(d, o);

    private Vector3 Vec3(int o) => new(F32(o), F32(o + 4), F32(o + 8));

    private Vector2 Vec2(int o) => new(F32(o), F32(o + 4));

    /// <summary>Target of the self-relative pointer stored at <paramref name="slot"/>, or -1 for a null pointer.</summary>
    private int Ptr(int slot)
    {
        var v = U32(slot);
        return v == 0 ? -1 : slot + (int)v;
    }

    private string Str(int slot)
    {
        var at = Ptr(slot);
        if (at < 0) return "";
        var end = Array.IndexOf(d, (byte)0, at);
        return Encoding.ASCII.GetString(d, at, (end < 0 ? d.Length : end) - at);
    }

    /// <summary>Largest list or dictionary the reader accepts: real banner models have a few dozen entries.</summary>
    private const int MaxEntries = 4096;

    /// <summary>
    /// Total work one file may ask for: one unit per list entry or vertex and one per four bytes of buffer read. Each table is
    /// small on its own, but pointers can alias (many entries pointing at the same big buffer), so the sum is capped too.
    /// A real banner uses a few thousand units.
    /// </summary>
    private const long MaxWork = 4_000_000;

    private long work;

    private void Spend(long units)
    {
        work += units;
        if (work > MaxWork) throw new InjectorException("The banner model is too big or repeats its data.");
    }

    /// <summary>Checks the size and place of a table before anything is allocated for it.</summary>
    private void CheckTable(int count, long start, int entrySize)
    {
        if (count > MaxEntries || start < 0 || start + (long)entrySize * count > d.Length)
            throw new InjectorException("The banner model has a damaged table.");
        Spend(Math.Max(count, 0));
    }

    /// <summary>Object targets of a list of object pointers stored at <paramref name="field"/> (count, then pointer).</summary>
    private List<int> ReadList(int field)
    {
        var count = I32(field);
        if (count <= 0) return [];
        var start = field + 4 + (int)U32(field + 4);
        CheckTable(count, start, 4);
        var result = new List<int>(count);
        for (var i = 0; i < count; i++)
        {
            var slot = start + 4 * i;
            result.Add(Ptr(slot));
        }
        return result;
    }

    /// <summary>Integer values of a list of values stored at <paramref name="field"/> (count, then pointer).</summary>
    private List<int> ReadIntList(int field)
    {
        var count = I32(field);
        if (count <= 0) return [];
        var start = field + 4 + (int)U32(field + 4);
        CheckTable(count, start, 4);
        var result = new List<int>(count);
        for (var i = 0; i < count; i++) result.Add(I32(start + 4 * i));
        return result;
    }

    /// <summary>Entries (name, object) of the dictionary stored at <paramref name="field"/>, in dictionary order.</summary>
    private List<(string Name, int Obj)> Dict(int field)
    {
        var count = I32(field);
        var result = new List<(string, int)>();
        if (count <= 0) return result;
        var dict = field + 4 + (int)U32(field + 4);
        CheckTable(count, dict + 0xC + 16L, 16);
        if (!d.AsSpan(dict, 4).SequenceEqual("DICT"u8)) throw new InjectorException("The banner model has a damaged dictionary.");
        for (var i = 1; i <= count; i++)
        {
            var node = dict + 0xC + 16 * i;
            result.Add((Str(node + 8), Ptr(node + 12)));
        }
        return result;
    }

    private List<CgfxBone> ReadBones(int skeleton)
    {
        var bones = new List<CgfxBone>();
        var entries = Dict(skeleton + 0x18);
        if (entries.Count > MaxBones) throw new InjectorException("The banner model has too many bones.");
        foreach (var (_, obj) in entries)
        {
            bones.Add(new CgfxBone(
                Str(obj),
                I32(obj + 8),
                I32(obj + 0xC),
                Vec3(obj + 0x20),
                Vec3(obj + 0x2C),
                Vec3(obj + 0x38),
                I32(obj + 0xD4)));
        }
        return bones.OrderBy(b => b.Index).ToList();
    }

    private List<CgfxMaterial> ReadMaterials(List<int> objects) => objects.Select(ReadMaterial).ToList();

    private CgfxMaterial ReadMaterial(int m)
    {
        var name = Str(m + 0xC);
        var culling = (U32(m + 0x108) & 0xF) switch
        {
            0 => CgfxCulling.Front,
            1 => CgfxCulling.Back,
            _ => CgfxCulling.None,
        };

        var slots = new List<CgfxTextureSlot>();
        for (var i = 0; i < 3; i++)
        {
            var mapper = Ptr(m + 0x274 + 4 * i);
            if (mapper < 0) continue;
            var texRef = Ptr(mapper + 8);
            if (texRef < 0) continue;
            var (wrapU, wrapV) = Wrap(mapper + 0x10);
            var coord = m + 0x16C + 88 * i;
            var mapping = U32(coord + 4) switch
            {
                1 => CgfxMapping.CameraCubeEnv,
                2 => CgfxMapping.CameraSphereEnv,
                3 => CgfxMapping.Projection,
                4 => CgfxMapping.Shadow,
                5 => CgfxMapping.ShadowBox,
                _ => CgfxMapping.UvCoordinate,
            };
            slots.Add(new CgfxTextureSlot(Str(texRef + 0x18), wrapU, wrapV, I32(coord), mapping, Vec2(coord + 0x10), Vec2(coord + 0x1C)));
        }

        var stages = new CgfxTevStage[6];
        var shader = Ptr(m + 0x288);
        for (var s = 0; s < stages.Length; s++)
            stages[s] = ReadStage(shader < 0 ? -1 : shader + 0x2C + 28 * s);
        return new CgfxMaterial(name, slots.ToArray(), culling, stages);
    }

    /// <summary>
    /// Wrap modes of a texture mapper (PICA values: 0 clamp to edge, 1 clamp to border, 2 repeat, 3 mirror). The mapper's
    /// command block sets the border colour (register 0x81) and the filter word that follows it (register 0x83) holds the wraps.
    /// </summary>
    private (int U, int V) Wrap(int commands)
    {
        for (var i = 0; i + 2 < 14; i++)
        {
            if ((U32(commands + 4 * (i + 1)) & 0xFFFF) != 0x81) continue;
            var filter = U32(commands + 4 * (i + 2));
            return ((int)(filter >> 12) & 3, (int)(filter >> 8) & 3);
        }
        return (2, 2);
    }

    /// <summary>A texture environment stage: constant, then the six PICA words source, register, operand, combiner, colour, scale.</summary>
    private CgfxTevStage ReadStage(int at)
    {
        if (at < 0) return Passthrough();
        var src = U32(at + 4);
        var operand = U32(at + 0xC);
        var combiner = U32(at + 0x10);
        var constant = U32(at + 0x14);
        var scale = U32(at + 0x18);
        var color = new[]
        {
            (CgfxTevSource)(src & 0xF), (CgfxTevSource)((src >> 4) & 0xF), (CgfxTevSource)((src >> 8) & 0xF),
        };
        var alpha = new[]
        {
            (CgfxTevSource)((src >> 16) & 0xF), (CgfxTevSource)((src >> 20) & 0xF), (CgfxTevSource)((src >> 24) & 0xF),
        };
        var colorOps = new[] { (int)(operand & 0xF), (int)((operand >> 4) & 0xF), (int)((operand >> 8) & 0xF) };
        var alphaOps = new[] { (int)((operand >> 12) & 7), (int)((operand >> 16) & 7), (int)((operand >> 20) & 7) };
        return new CgfxTevStage(color, alpha, colorOps, alphaOps,
            (CgfxTevCombine)(combiner & 0xF), (CgfxTevCombine)((combiner >> 16) & 0xF),
            ScaleOf(scale & 3), ScaleOf((scale >> 16) & 3), constant);
    }

    private static float ScaleOf(uint v) => v switch { 1 => 2, 2 => 4, _ => 1 };

    private static CgfxTevStage Passthrough() => new(
        [CgfxTevSource.Previous, CgfxTevSource.FragmentPrimaryColor, CgfxTevSource.Constant],
        [CgfxTevSource.Previous, CgfxTevSource.FragmentPrimaryColor, CgfxTevSource.Constant],
        [0, 0, 0], [0, 0, 0],
        CgfxTevCombine.Replace, CgfxTevCombine.Replace, 1, 1, 0xFF000000);

    private CgfxShape ReadShape(int s)
    {
        var positionOffset = Vec3(s + 0x20);
        var subMeshes = ReadList(s + 0x2C).Select(ReadSubMesh).ToArray();
        var buffers = ReadList(s + 0x38);

        // Attribute sources: raw bytes, stride, element format, offset in the vertex, components, scale.
        var sources = new Dictionary<uint, VertexSource>();
        var fixedValues = new Dictionary<uint, Vector4>();
        var count = -1;
        foreach (var vb in buffers)
        {
            var type = U32(vb);
            var attrName = U32(vb + 4);
            if (type == TypeInterleaved)
            {
                var rawCount = I32(vb + 0x14);
                var raw = Bytes(vb + 0x18, rawCount);
                var stride = I32(vb + 0x24);
                foreach (var attr in ReadList(vb + 0x28))
                {
                    var src = Attribute(attr, raw, stride);
                    sources[U32(attr + 4)] = src;
                }
                if (stride > 0) count = Math.Max(count, rawCount / stride);
            }
            else if (type == TypeAttribute)
            {
                var attr = Attribute(vb, null, 0);
                var raw = Bytes(vb + 0x18, I32(vb + 0x14));
                var elementSize = Size(attr.Format) * attr.Elements;
                sources[attrName] = attr with { Raw = raw, Stride = elementSize, Offset = 0 };
                if (elementSize > 0) count = Math.Max(count, raw.Length / elementSize);
            }
            else if (type == TypeFixed)
            {
                var values = new float[Math.Clamp(I32(vb + 0x18), 0, 4)]; // a constant has at most four components
                var start = Ptr(vb + 0x1C);
                if (start >= 0) for (var i = 0; i < values.Length; i++) values[i] = F32(start + 4 * i);
                var v = new Vector4(0, 0, 0, 1);
                for (var i = 0; i < Math.Min(4, values.Length); i++) v[i] = values[i];
                fixedValues[attrName] = v;
            }
        }
        if (count < 0) count = 0;
        Spend(count);
        foreach (var sub in subMeshes)
            if (sub.Triangles.Any(i => i < 0 || i >= count))
                throw new InjectorException("The banner model has a face that points past its vertices.");

        var positions = new Vector3[count];
        var normals = count > 0 && (sources.ContainsKey(1) || fixedValues.ContainsKey(1)) ? new Vector3[count] : null;
        var colors = count > 0 && (sources.ContainsKey(3) || fixedValues.ContainsKey(3)) ? new Vector4[count] : null;
        var uvs = new Vector2[3][];
        for (var set = 0; set < 3; set++)
            uvs[set] = count > 0 && (sources.ContainsKey((uint)(4 + set)) || fixedValues.ContainsKey((uint)(4 + set))) ? new Vector2[count] : null!;

        for (var i = 0; i < count; i++)
        {
            positions[i] = Read(sources, 0, i, new Vector4(0, 0, 0, 1)).AsVector3() + positionOffset;
            if (normals is not null) normals[i] = Read(sources, 1, i, fixedValues.GetValueOrDefault(1u)).AsVector3();
            if (colors is not null) colors[i] = Read(sources, 3, i, fixedValues.GetValueOrDefault(3u, Vector4.One));
            for (var set = 0; set < 3; set++)
                if (uvs[set] is not null) uvs[set][i] = Read(sources, (uint)(4 + set), i, fixedValues.GetValueOrDefault((uint)(4 + set))).XY();
        }

        return new CgfxShape(positions, normals, colors, [uvs[0], uvs[1], uvs[2]], subMeshes);
    }

    /// <summary>Where an attribute's values come from.</summary>
    private sealed record VertexSource(int Format, int Elements, float Scale, byte[]? Raw, int Stride, int Offset)
    {
    }

    /// <summary>Reads an attribute object: its element format, count, scale and offset within the vertex.</summary>
    private VertexSource Attribute(int attr, byte[]? raw, int stride) => new(
        (int)U32(attr + 0x24),
        I32(attr + 0x28),
        F32(attr + 0x2C),
        raw,
        stride,
        I32(attr + 0x30));

    private Vector4 Read(Dictionary<uint, VertexSource> sources, uint name, int vertex, Vector4 fallback)
    {
        if (!sources.TryGetValue(name, out var s) || s.Raw is null || s.Stride <= 0) return fallback;
        var at = vertex * s.Stride + s.Offset;
        var v = new Vector4(0, 0, 0, 1);
        for (var c = 0; c < Math.Min(4, s.Elements); c++)
            v[c] = Component(s.Raw, at + c * Size(s.Format), s.Format) * s.Scale;
        return v;
    }

    private static float Component(byte[] raw, int at, int format) => format switch
    {
        GlByte => (sbyte)raw[at],
        GlUnsignedByte => raw[at],
        GlShort => BitConverter.ToInt16(raw, at),
        GlUnsignedShort => BitConverter.ToUInt16(raw, at),
        _ => BitConverter.ToSingle(raw, at),
    };

    private static int Size(int format) => format switch
    {
        GlByte or GlUnsignedByte => 1,
        GlShort or GlUnsignedShort => 2,
        _ => 4,
    };

    private byte[] Bytes(int slot, int length)
    {
        var at = Ptr(slot);
        if (at < 0 || length <= 0) return [];
        Spend(length / 4 + 1);
        return d.AsSpan(at, length).ToArray();
    }

    private CgfxSubMesh ReadSubMesh(int sm)
    {
        var bones = ReadIntList(sm);
        var skinning = U32(sm + 8) switch
        {
            1 => CgfxSkinning.Rigid,
            2 => CgfxSkinning.Smooth,
            _ => CgfxSkinning.None,
        };
        var triangles = new List<int>();
        foreach (var face in ReadList(sm + 0xC))
        {
            foreach (var fd in ReadList(face))
            {
                if (d[fd + 5] == 0) continue;
                var format = (int)U32(fd);
                var mode = d[fd + 4];
                var raw = Bytes(fd + 0xC, I32(fd + 8));
                var indices = new List<int>();
                if (format == GlUnsignedShort)
                    for (var i = 0; i + 1 < raw.Length; i += 2) indices.Add(BitConverter.ToUInt16(raw, i));
                else
                    foreach (var b in raw) indices.Add(b);
                Expand(mode, indices, triangles);
            }
        }
        return new CgfxSubMesh(bones.ToArray(), skinning, triangles.ToArray());
    }

    /// <summary>Appends the triangles of a primitive: 0 triangles, 1 strip, 2 fan (the last mode is geometry, ignored).</summary>
    private static void Expand(int mode, List<int> idx, List<int> output)
    {
        switch (mode)
        {
            case 0:
                for (var i = 0; i + 2 < idx.Count; i += 3) Triangle(output, idx[i], idx[i + 1], idx[i + 2]);
                break;
            case 1:
                for (var i = 0; i + 2 < idx.Count; i++)
                {
                    if (i % 2 == 0) Triangle(output, idx[i], idx[i + 1], idx[i + 2]);
                    else Triangle(output, idx[i + 1], idx[i], idx[i + 2]);
                }
                break;
            case 2:
                for (var i = 1; i + 1 < idx.Count; i++) Triangle(output, idx[0], idx[i], idx[i + 1]);
                break;
        }
    }

    private static void Triangle(List<int> output, int a, int b, int c)
    {
        output.Add(a);
        output.Add(b);
        output.Add(c);
    }

    private List<CgfxAnimation> ReadAnimations(uint headerRevision)
    {
        var result = new List<CgfxAnimation>();
        foreach (var (name, anim) in Dict(0x64))
        {
            var loop = U32(anim + 0x10) == 1;
            var frames = F32(anim + 0x14);
            var tracks = new List<CgfxTrack>();
            foreach (var (_, elem) in Dict(anim + 0x18))
            {
                var target = Str(elem + 4);
                var primitive = U32(elem + (headerRevision <= 0x05000000 ? 0x10 : 0x8));
                if (primitive != 5) continue; // only Transform elements are read (quaternion and matrix tracks are skipped)
                var content = elem + (headerRevision <= 0x05000000 ? 0x14 : 0xC);
                var flags = U32(elem);
                for (var k = 0; k < 10; k++)
                {
                    if (k == 6) continue;
                    var exists = (flags & (1u << (InexistentStartBit + k))) == 0;
                    if (!exists) continue;
                    var constant = (flags & (1u << (ChannelStartBit + k))) != 0;
                    var curve = ReadGroup(content + 4 * k, constant);
                    if (curve is null) continue;
                    tracks.Add(new CgfxTrack(target, (CgfxChannel)(k < 6 ? k : k - 1), curve));
                }
            }
            result.Add(new CgfxAnimation(name, frames, loop, tracks));
        }
        return result;
    }

    /// <summary>Reads a keyframe group stored at a slot (inline constant, or a pointer to a group). Null if the format is not supported.</summary>
    private CgfxCurve? ReadGroup(int slot, bool constant)
    {
        if (constant) return new CgfxCurve([new CgfxKey(0, F32(slot), 0, 0)], CgfxInterpolation.Step);
        var g = Ptr(slot);
        if (g < 0) return null;
        var curveFlags = U32(g + 0xC);
        if ((curveFlags & 2) != 0) return new CgfxCurve([new CgfxKey(0, F32(g + 0x10), 0, 0)], CgfxInterpolation.Step);
        var curve = Ptr(g + 0x14);
        if (curve < 0) return null;
        var formatFlags = U32(curve + 8);
        var keyCount = I32(curve + 0xC);
        if (keyCount < 0 || keyCount > d.Length / 8) return null;
        var quantization = formatFlags >> 5;
        var linear = (formatFlags & 4) != 0;
        var hermite128 = quantization == 0;
        var unifiedHermite96 = quantization == 3;
        var stepLinear64 = quantization == 6;
        if (!hermite128 && !unifiedHermite96 && !stepLinear64) return null;
        var keys = new CgfxKey[keyCount];
        var at = curve + 0x14;
        for (var i = 0; i < keyCount; i++)
        {
            if (hermite128)
            {
                keys[i] = new CgfxKey(F32(at), F32(at + 4), F32(at + 8), F32(at + 12));
                at += 16;
            }
            else if (unifiedHermite96)
            {
                // One slope serves both tangents.
                keys[i] = new CgfxKey(F32(at), F32(at + 4), F32(at + 8), F32(at + 8));
                at += 12;
            }
            else
            {
                keys[i] = new CgfxKey(F32(at), F32(at + 4), 0, 0);
                at += 8;
            }
        }
        var mode = !stepLinear64 ? CgfxInterpolation.Hermite : linear ? CgfxInterpolation.Linear : CgfxInterpolation.Step;
        return new CgfxCurve(keys, mode);
    }
}

internal static class CgfxVectorExtensions
{
    public static Vector3 AsVector3(this Vector4 v) => new(v.X, v.Y, v.Z);

    public static Vector2 XY(this Vector4 v) => new(v.X, v.Y);
}
