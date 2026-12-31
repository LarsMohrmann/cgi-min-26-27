using Engine.Animation;
using Engine.Geometry;
using OpenTK.Mathematics;
using SharpGLTF.Schema2;
using StbImageSharp;
using N = System.Numerics;

namespace Engine.Gltf;

// An image in memory, RGBA with 8 bits each, first row = top row
public sealed record GltfImage(int Width, int Height, byte[] Pixels);

// The surface of a part, already in the form of the GBufferMaterial of the engine.
public sealed class GltfMaterial
{
    public string? Name { get; init; }
    public Vector3 Color { get; init; } = Vector3.One;      // sRGB, only without ColorTexture
    public GltfImage? ColorTexture { get; init; }
    public GltfImage? NormalMap { get; init; }
    public float Metalness { get; init; } = 1;              // metalness and roughness only without MaskMap
    public float Roughness { get; init; } = 1;
    public GltfImage? MaskMap { get; init; }
    public float OcclusionStrength { get; init; } = 1;
    public Vector3 EmissionColor { get; init; }
    public GltfImage? EmissionMap { get; init; }
}

// Bones: only if a skeleton moves this part, then for every vertex of the mesh
public sealed record GltfPart(string Name, Geometry.MeshData Mesh, GltfMaterial Material, BoneWeights[]? Bones = null);

// A 3D model from a .glb or .gltf file, the common exchange format of Blender, of asset shops and of AI model
// generators. Unlike .obj it contains the materials (PBR) and images. The file is read with the library
// SharpGLTF; here its content is translated for the engine. No OpenGL is needed until Upload().
// All meshes with the same material are joined into one part, so a model needs as few draw calls as possible.
// A figure can have a skeleton with animations, see GltfResources.CreateNode.
// Not supported: a second skeleton, animated nodes without a skeleton, and transparency; Warnings says what was left out.
public sealed class GltfModel
{
    private readonly List<string> _warnings = new();

    public IReadOnlyList<GltfPart> Parts { get; }
    public IReadOnlyList<string> Warnings => _warnings;
    public Box3 Bounds { get; }                         // of a figure: in the pose in which it was modelled
    public Skeleton? Skeleton { get; }
    public IReadOnlyDictionary<string, AnimationClip> Animations { get; } = new Dictionary<string, AnimationClip>();

    // Upload once, then create as many nodes from it as you like.
    public GltfResources Upload() => new(this);

    public static GltfModel Load(string path) => new(path);

    private GltfModel(string path)
    {
        ModelRoot root = Read(path);
        Skin? skin = root.LogicalSkins.FirstOrDefault();
        if (skin?.JointsCount > Skeleton.MaxBones)
        {
            _warnings.Add($"Skeletons with more than {Skeleton.MaxBones} bones are not supported, the model stays in its basic pose.");
            skin = null;
        }
        if (root.LogicalSkins.Count > 1) _warnings.Add("Only the first skeleton is supported.");
        if (skin is not null)
        {
            Skeleton = GltfAnimations.ReadSkeleton(skin);
            Animations = root.LogicalAnimations.Select(a => GltfAnimations.ReadClip(a, skin, _warnings)).OfType<AnimationClip>().DistinctBy(clip => clip.Name).ToDictionary(clip => clip.Name);
        }
        else if (root.LogicalAnimations.Count > 0) _warnings.Add("Animations without a skeleton are not supported.");

        // collect the triangles of all nodes by material, in the coordinates of the whole model
        var geometry = new Dictionary<(int, bool), (List<Vertex> Vertices, List<uint> Indices, List<BoneWeights> Bones, Material? Material)>();
        foreach (Node node in root.LogicalNodes.Where(n => n.Mesh is not null && IsInScene(root, n)))
            foreach (MeshPrimitive primitive in node.Mesh.Primitives)
            {
                // The skeleton alone says where a figure is, the place of its node does not count (rule of glTF)
                bool hasBones = skin is not null && node.Skin == skin && primitive.GetVertexAccessor("JOINTS_0") is not null;
                (int, bool) key = (primitive.Material?.LogicalIndex ?? -1, hasBones);
                if (!geometry.TryGetValue(key, out var target))
                    geometry[key] = target = (new(), new(), new(), primitive.Material);
                AddTriangles(primitive, hasBones ? N.Matrix4x4.Identity : node.WorldMatrix, target.Vertices, target.Indices, hasBones ? target.Bones : null);
            }

        var parts = new List<GltfPart>();
        foreach (var (vertices, indices, bones, material) in geometry.Values.Where(g => g.Indices.Count > 0))
        {
            string name = string.IsNullOrWhiteSpace(material?.Name) ? $"part {parts.Count + 1}" : material.Name;
            parts.Add(new GltfPart(name, new Geometry.MeshData(vertices.ToArray(), indices.ToArray()), Translate(material, name), bones.Count > 0 ? bones.ToArray() : null));
        }
        if (parts.Count == 0) throw new InvalidDataException("The model contains no triangles.");
        Parts = parts;

        Box3 bounds = parts[0].Mesh.Bounds;
        foreach (GltfPart part in parts)
            bounds = new Box3(Vector3.ComponentMin(bounds.Min, part.Mesh.Bounds.Min), Vector3.ComponentMax(bounds.Max, part.Mesh.Bounds.Max));
        Bounds = bounds;
    }

    private static ModelRoot Read(string path)
    {
        // A .gltf file can refer to other files. Only files next to it (or below) are read, so that a
        // downloaded model cannot get at anything else on the computer.
        string folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        ReadContext context = ReadContext.Create(name =>
        {
            string file = Path.GetFullPath(Path.Combine(folder, Uri.UnescapeDataString(name)));
            if (!file.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"The model refers to '{name}' outside of its folder.");
            return File.ReadAllBytes(file);
        });
        try
        {
            return context.ReadSchema2(Path.GetFileName(path));
        }
        catch (Exception exception) when (exception is not (IOException or InvalidDataException))
        {
            string reason = exception.Message.Split("Model generated by")[0].Trim();
            throw new InvalidDataException($"{Path.GetFileName(path)} is not a valid glTF file: {reason}", exception);
        }
    }

    private static bool IsInScene(ModelRoot root, Node node)
    {
        Scene? scene = root.DefaultScene ?? root.LogicalScenes.FirstOrDefault();
        if (scene is null) return true;
        while (node.VisualParent is not null) node = node.VisualParent;
        return scene.VisualChildren.Contains(node);
    }

    // ----- geometry -----------------------------------------------------------------------------------

    private static void AddTriangles(MeshPrimitive primitive, N.Matrix4x4 world, List<Vertex> vertices, List<uint> indices, List<BoneWeights>? bones)
    {
        IList<N.Vector3>? positions = primitive.GetVertexAccessor("POSITION")?.AsVector3Array();
        if (positions is null) return;
        IList<N.Vector3>? normals = primitive.GetVertexAccessor("NORMAL")?.AsVector3Array();
        IList<N.Vector2>? texCoords = primitive.GetVertexAccessor("TEXCOORD_0")?.AsVector2Array();

        IList<N.Vector4>? joints = primitive.GetVertexAccessor("JOINTS_0")?.AsVector4Array(), weights = primitive.GetVertexAccessor("WEIGHTS_0")?.AsVector4Array();

        // normals need the inverse transposed matrix, otherwise they are wrong after uneven scaling
        N.Matrix4x4.Invert(world, out N.Matrix4x4 inverse);
        N.Matrix4x4 normalMatrix = N.Matrix4x4.Transpose(inverse);
        bool mirrored = world.GetDeterminant() < 0;
        bool doubleSided = primitive.Material?.DoubleSided ?? false;

        void Add(int i, N.Vector3 normal)
        {
            // the first row of an image is at v = 0 in glTF, but at v = 1 in the engine
            N.Vector2 uv = texCoords is null ? N.Vector2.Zero : texCoords[i];
            vertices.Add(new Vertex(ToOpenTk(N.Vector3.Transform(positions[i], world)), ToOpenTk(normal), new Vector2(uv.X, 1 - uv.Y)));
            if (bones is null) return;
            N.Vector4 joint = joints![i], weight = weights![i];
            weight /= weight.X + weight.Y + weight.Z + weight.W;        // rounded in the file
            bones.Add(new BoneWeights(new Vector4i((int)joint.X, (int)joint.Y, (int)joint.Z, (int)joint.W), new Vector4(weight.X, weight.Y, weight.Z, weight.W)));
        }

        N.Vector3 Normal(int i)
        {
            N.Vector3 n = N.Vector3.TransformNormal(normals![i], normalMatrix);
            return n.LengthSquared() > 0 ? N.Vector3.Normalize(n) : N.Vector3.UnitY;
        }

        // The engine draws only front sides. Double-sided surfaces (leaves, cloth) get their back as extra triangles.
        foreach (bool back in doubleSided ? new[] { false, true } : [false])
        {
            uint first = (uint)vertices.Count;
            float side = back ? -1 : 1;
            if (normals is not null)
                for (int i = 0; i < positions.Count; i++) Add(i, side * Normal(i));

            foreach ((int a, int second, int third) in primitive.GetTriangleIndices())
            {
                (int b, int c) = mirrored != back ? (third, second) : (second, third);
                if (normals is not null)
                {
                    indices.AddRange([first + (uint)a, first + (uint)b, first + (uint)c]);
                    continue;
                }
                // without normals the surface is flat: every triangle gets its own corners
                N.Vector3 pa = N.Vector3.Transform(positions[a], world);
                N.Vector3 flat = N.Vector3.Cross(N.Vector3.Transform(positions[b], world) - pa, N.Vector3.Transform(positions[c], world) - pa);
                if (flat.LengthSquared() == 0) continue;
                foreach (int corner in new[] { a, b, c })
                {
                    indices.Add((uint)vertices.Count);
                    Add(corner, N.Vector3.Normalize(flat));
                }
            }
        }
    }

    private static Vector3 ToOpenTk(N.Vector3 v) => new(v.X, v.Y, v.Z);

    // ----- materials ----------------------------------------------------------------------------------

    private GltfMaterial Translate(Material? material, string name)
    {
        if (material is null) return new GltfMaterial();    // the default of glTF: white, rough metal

        if (material.Alpha != AlphaMode.OPAQUE) _warnings.Add($"{name}: transparency is not supported, the surface is drawn opaque.");
        MaterialChannel? color = material.FindChannel("BaseColor");
        MaterialChannel? metalRough = material.FindChannel("MetallicRoughness");
        MaterialChannel? occlusion = material.FindChannel("Occlusion");
        MaterialChannel? emission = material.FindChannel("Emissive");

        N.Vector4 factor = color?.Color ?? N.Vector4.One;
        GltfImage? colorImage = Image(color, name);
        float metalness = Factor(metalRough, "MetallicFactor", 1), roughness = Factor(metalRough, "RoughnessFactor", 1);
        GltfImage? metalRoughImage = Image(metalRough, name), occlusionImage = Image(occlusion, name);
        N.Vector4 glow = emission?.Color ?? N.Vector4.Zero;
        float glowStrength = Factor(emission, "EmissiveStrength", 1);

        return new GltfMaterial
        {
            Name = name,
            Color = new Vector3(ToSrgb(factor.X), ToSrgb(factor.Y), ToSrgb(factor.Z)),
            ColorTexture = colorImage is null ? null : Tint(colorImage, factor),
            NormalMap = Image(material.FindChannel("Normal"), name),
            Metalness = metalness,
            Roughness = roughness,
            MaskMap = metalRoughImage is null && occlusionImage is null ? null : MaskMap(metalRoughImage, occlusionImage, metalness, roughness),
            OcclusionStrength = Factor(occlusion, "OcclusionStrength", 1),
            EmissionColor = new Vector3(glow.X, glow.Y, glow.Z) * glowStrength,
            EmissionMap = Image(emission, name)
        };
    }

    private static float Factor(MaterialChannel? channel, string name, float otherwise) =>
        channel?.Parameters.FirstOrDefault(p => p.Name == name)?.Value is float value ? value : otherwise;

    private GltfImage? Image(MaterialChannel? channel, string material)
    {
        if (channel?.Texture?.PrimaryImage?.Content is not { IsEmpty: false } content) return null;
        if (channel.Value.TextureCoordinate != 0) _warnings.Add($"{material}: only the first set of texture coordinates is supported.");
        if (channel.Value.TextureTransform is not null) _warnings.Add($"{material}: moved or scaled textures (KHR_texture_transform) are not supported.");
        if (!content.IsPng && !content.IsJpg)
        {
            _warnings.Add($"{material}: only PNG and JPEG images are supported, not {content.MimeType}.");
            return null;
        }
        StbImage.stbi_set_flip_vertically_on_load(0);
        ImageResult image = ImageResult.FromMemory(content.Content.ToArray(), ColorComponents.RedGreenBlueAlpha);
        return new GltfImage(image.Width, image.Height, image.Data);
    }

    // glTF multiplies the image by a color. The engine does not, so the image is multiplied here; the
    // factor is linear, the image is sRGB.
    private static GltfImage Tint(GltfImage image, N.Vector4 factor)
    {
        if (factor is { X: 1, Y: 1, Z: 1 }) return image;
        var pixels = (byte[])image.Pixels.Clone();
        for (int channel = 0; channel < 3; channel++)
        {
            float f = ToSrgb(factor[channel]);      // (image^2.2 * factor)^(1/2.2) = image * factor^(1/2.2)
            for (int i = channel; i < pixels.Length; i += 4) pixels[i] = ToByte(pixels[i] / 255f * f);
        }
        return image with { Pixels = pixels };
    }

    // glTF: green = roughness, blue = metalness, and the occlusion in red of its own image.
    // Engine (Unity): red = metalness, green = occlusion, alpha = smoothness (1 - roughness).
    private static GltfImage MaskMap(GltfImage? metalRough, GltfImage? occlusion, float metalness, float roughness)
    {
        GltfImage size = metalRough ?? occlusion!;
        var pixels = new byte[size.Width * size.Height * 4];
        for (int y = 0; y < size.Height; y++)
            for (int x = 0; x < size.Width; x++)
            {
                int i = (y * size.Width + x) * 4;
                float rough = roughness, metal = metalness;
                if (metalRough is not null)
                {
                    rough *= metalRough.Pixels[i + 1] / 255f;
                    metal *= metalRough.Pixels[i + 2] / 255f;
                }
                pixels[i] = ToByte(metal);
                pixels[i + 1] = occlusion is null ? (byte)255
                    : occlusion.Pixels[(y * occlusion.Height / size.Height * occlusion.Width + x * occlusion.Width / size.Width) * 4];
                pixels[i + 3] = ToByte(1 - rough);
            }
        return new GltfImage(size.Width, size.Height, pixels);
    }

    private static float ToSrgb(float linear) => MathF.Pow(Math.Clamp(linear, 0, 1), 1 / 2.2f);
    private static byte ToByte(float value) => (byte)MathF.Round(Math.Clamp(value, 0, 1) * 255);
}
