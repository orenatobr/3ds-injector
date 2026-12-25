using System.Numerics;
using Injector.Core.Formats;

namespace Injector.Core.Art;

/// <summary>A bone of a skeleton: its rest pose and its place in the hierarchy.</summary>
/// <param name="Name">Bone name (animation tracks address bones by it).</param>
/// <param name="Index">Index in the skeleton.</param>
/// <param name="ParentIndex">Index of the parent bone, or -1 for the root.</param>
/// <param name="Scale">Rest scale.</param>
/// <param name="Rotation">Rest rotation as Euler angles in radians (X, then Y, then Z).</param>
/// <param name="Translation">Rest translation.</param>
/// <param name="Billboard">Billboard mode (0 off, other values turn the bone to face the camera).</param>
public sealed record CgfxBone(string Name, int Index, int ParentIndex, Vector3 Scale, Vector3 Rotation, Vector3 Translation, int Billboard);

/// <summary>How a submesh is bound to the skeleton.</summary>
public enum CgfxSkinning
{
    /// <summary>Not skinned: the submesh follows its first bone.</summary>
    None,
    /// <summary>Rigid: the submesh follows its first bone (the vertices are in bone space).</summary>
    Rigid,
    /// <summary>Smooth: vertices are weighted between bones (not rendered by this reader).</summary>
    Smooth,
}

/// <summary>A group of triangles drawn with the same bones.</summary>
/// <param name="BoneIndices">Bones the submesh uses (the first one places it when not skinned).</param>
/// <param name="Skinning">How the bones apply.</param>
/// <param name="Triangles">Vertex indices, three per triangle (strips and fans already expanded).</param>
public sealed record CgfxSubMesh(int[] BoneIndices, CgfxSkinning Skinning, int[] Triangles);

/// <summary>The geometry of a shape: shared vertex arrays and the submeshes that index them.</summary>
public sealed class CgfxShape(Vector3[] positions, Vector3[]? normals, Vector4[]? colors, Vector2[]?[] texCoords, CgfxSubMesh[] subMeshes)
{
    /// <summary>Vertex positions (already offset by the shape's position offset).</summary>
    public Vector3[] Positions { get; } = positions;

    /// <summary>Vertex normals, or <c>null</c> when the shape has none.</summary>
    public Vector3[]? Normals { get; } = normals;

    /// <summary>Vertex colours, or <c>null</c> when the shape has none (the material's constant colour is used).</summary>
    public Vector4[]? Colors { get; } = colors;

    /// <summary>The three texture coordinate sets (entries are <c>null</c> when absent).</summary>
    public Vector2[]?[] TexCoords { get; } = texCoords;

    /// <summary>The submeshes.</summary>
    public CgfxSubMesh[] SubMeshes { get; } = subMeshes;
}

/// <summary>A texture bound to a material slot, with how it is addressed.</summary>
/// <param name="TextureName">Name of the texture in the file's texture table.</param>
/// <param name="WrapU">Horizontal wrap (PICA value: 0 clamp to edge, 1 clamp to border, 2 repeat, 3 mirror).</param>
/// <param name="WrapV">Vertical wrap, same values.</param>
/// <param name="UvSet">Texture coordinate set (0, 1 or 2) the slot reads.</param>
/// <param name="Mapping">How the coordinates are generated.</param>
/// <param name="Scale">Coordinate scale.</param>
/// <param name="Translation">Coordinate translation.</param>
public sealed record CgfxTextureSlot(string TextureName, int WrapU, int WrapV, int UvSet, CgfxMapping Mapping, Vector2 Scale, Vector2 Translation);

/// <summary>How texture coordinates of a slot are generated.</summary>
public enum CgfxMapping
{
    /// <summary>From the model's texture coordinates.</summary>
    UvCoordinate,
    /// <summary>Reflection vector cube map (approximated as a sphere map).</summary>
    CameraCubeEnv,
    /// <summary>Sphere map from the view-space normal (the "env" textures of the banners).</summary>
    CameraSphereEnv,
    /// <summary>Projected coordinates (approximated as model coordinates).</summary>
    Projection,
    /// <summary>Shadow mapping (not supported, drawn as UV coordinates).</summary>
    Shadow,
    /// <summary>Shadow box (not supported, drawn as UV coordinates).</summary>
    ShadowBox,
}

/// <summary>A texture environment source (PICA encoding).</summary>
public enum CgfxTevSource
{
    /// <summary>Vertex colour.</summary>
    PrimaryColor = 0,
    /// <summary>Lit vertex colour (drawn as the vertex colour).</summary>
    FragmentPrimaryColor = 1,
    /// <summary>Secondary colour (treated as white).</summary>
    FragmentSecondaryColor = 2,
    /// <summary>Texture slot 0.</summary>
    Texture0 = 3,
    /// <summary>Texture slot 1.</summary>
    Texture1 = 4,
    /// <summary>Texture slot 2.</summary>
    Texture2 = 5,
    /// <summary>Texture slot 3.</summary>
    Texture3 = 6,
    /// <summary>The stage's constant colour.</summary>
    Constant = 0xE,
    /// <summary>Result of the previous stage.</summary>
    Previous = 0xF,
}

/// <summary>How a texture environment stage combines its sources (PICA encoding).</summary>
public enum CgfxTevCombine
{
    /// <summary>The first source.</summary>
    Replace = 0,
    /// <summary>The first source times the second.</summary>
    Modulate = 1,
    /// <summary>The sum of the first two sources.</summary>
    Add = 2,
    /// <summary>The sum of the first two sources minus one half.</summary>
    AddSigned = 3,
    /// <summary>Interpolation between the first two sources by the third.</summary>
    Interpolate = 4,
    /// <summary>The first source minus the second.</summary>
    Subtract = 5,
    /// <summary>Dot product of the RGB sources.</summary>
    DotProduct3Rgb = 6,
    /// <summary>Dot product of the RGBA sources.</summary>
    DotProduct3Rgba = 7,
    /// <summary>First times second plus third.</summary>
    MultiplyAdd = 8,
    /// <summary>First plus second, times third.</summary>
    AddMultiply = 9,
}

/// <summary>One texture environment stage: where its colour and alpha come from, and how they are combined.</summary>
/// <param name="ColorSources">RGB sources (three operands).</param>
/// <param name="AlphaSources">Alpha sources (three operands).</param>
/// <param name="ColorOperands">RGB operand of each source (PICA: 0 colour, 1 one minus colour, 2 alpha, 3 one minus alpha).</param>
/// <param name="AlphaOperands">Alpha operand of each source (PICA: 0 alpha, 1 one minus alpha).</param>
/// <param name="ColorCombine">RGB combiner.</param>
/// <param name="AlphaCombine">Alpha combiner.</param>
/// <param name="ColorScale">RGB scale after combining (1, 2 or 4).</param>
/// <param name="AlphaScale">Alpha scale after combining (1, 2 or 4).</param>
/// <param name="Constant">Constant colour as R, G, B, A bytes.</param>
public sealed record CgfxTevStage(
    CgfxTevSource[] ColorSources,
    CgfxTevSource[] AlphaSources,
    int[] ColorOperands,
    int[] AlphaOperands,
    CgfxTevCombine ColorCombine,
    CgfxTevCombine AlphaCombine,
    float ColorScale,
    float AlphaScale,
    uint Constant);

/// <summary>Face culling of a material.</summary>
public enum CgfxCulling
{
    /// <summary>Both sides are drawn.</summary>
    None,
    /// <summary>Front faces are culled.</summary>
    Front,
    /// <summary>Back faces are culled (the normal case).</summary>
    Back,
}

/// <summary>A material: its texture slots, texture environment and face culling.</summary>
/// <param name="Name">Material name.</param>
/// <param name="Textures">Texture slots in use (slot order is kept, empty slots are skipped).</param>
/// <param name="Culling">Face culling.</param>
/// <param name="Stages">The six texture environment stages.</param>
public sealed record CgfxMaterial(string Name, CgfxTextureSlot[] Textures, CgfxCulling Culling, CgfxTevStage[] Stages);

/// <summary>A mesh: a shape drawn with a material, visible or not.</summary>
/// <param name="Shape">The geometry.</param>
/// <param name="MaterialIndex">Index into <see cref="CgfxModel.Materials"/>.</param>
/// <param name="Visible">Whether the mesh is drawn.</param>
/// <param name="RenderPriority">Draw order hint (higher draws later).</param>
public sealed record CgfxMesh(CgfxShape Shape, int MaterialIndex, bool Visible, int RenderPriority);

/// <summary>A model of a CGFX file: skeleton, meshes, materials and the skeletal animations that move the bones.</summary>
public sealed class CgfxModel(string name, IReadOnlyList<CgfxBone> bones, IReadOnlyList<CgfxMesh> meshes, IReadOnlyList<CgfxMaterial> materials, IReadOnlyList<CgfxAnimation> animations)
{
    /// <summary>Model name.</summary>
    public string Name { get; } = name;

    /// <summary>Bones ordered by index (empty for a model without skeleton).</summary>
    public IReadOnlyList<CgfxBone> Bones { get; } = bones;

    /// <summary>The meshes.</summary>
    public IReadOnlyList<CgfxMesh> Meshes { get; } = meshes;

    /// <summary>The materials.</summary>
    public IReadOnlyList<CgfxMaterial> Materials { get; } = materials;

    /// <summary>Skeletal animations of the file (the same list for each model of the file).</summary>
    public IReadOnlyList<CgfxAnimation> Animations { get; } = animations;
}
