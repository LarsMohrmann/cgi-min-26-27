using Engine.Animation;
using Engine.Materials.Deferred;
using Engine.OpenGL;
using Engine.Scenes;

namespace Engine.Gltf;

// The meshes, textures and materials of a model on the GPU. Dispose it when no node uses it any more.
//   GltfResources lamp = GltfModel.Load("lamp.glb").Upload();
//   _scene.Add(lamp.CreateNode("Lamp"));
// A figure with a skeleton gets an animator, which has to be updated in every frame:
//   var animator = new Animator(figure.Skeleton!);
//   animator.Play(figure.Animations["Walk"]);
//   _scene.Add(figure.CreateNode("Figure", animator));
public sealed class GltfResources : IDisposable
{
    private readonly List<IDisposable> _resources = new();
    private readonly Dictionary<GltfImage, Texture> _textures = new(ReferenceEqualityComparer.Instance);
    private readonly List<(string Name, Mesh Mesh, GBufferMaterial Material)> _parts = new();

    public Skeleton? Skeleton { get; }
    public IReadOnlyDictionary<string, AnimationClip> Animations { get; }

    internal GltfResources(GltfModel model)
    {
        (Skeleton, Animations) = (model.Skeleton, model.Animations);
        foreach (GltfPart part in model.Parts)
        {
            Mesh mesh = part.Bones is null ? new Mesh(part.Mesh) : new Mesh(part.Mesh, part.Bones);
            mesh.Name = part.Name;
            _resources.Add(mesh);
            _parts.Add((part.Name, mesh, CreateMaterial(part.Material)));
        }
    }

    // The materials by their names in the file, e.g. to switch a lamp on and off (EmissionStrength).
    public IReadOnlyDictionary<string, GBufferMaterial> Materials => _parts.ToDictionary(p => p.Name, p => p.Material);

    // A node that draws the model: with one part the node itself, otherwise it has a child for every part.
    // With a material, it replaces the materials of the model.
    public SceneNode CreateNode(string name, GBufferMaterial? material = null)
    {
        var node = new SceneNode(name);
        if (_parts.Count == 1)
        {
            (node.Mesh, node.Material) = (_parts[0].Mesh, material ?? _parts[0].Material);
            return node;
        }
        foreach (var part in _parts) node.AddChild(new SceneNode($"{name} / {part.Name}", part.Mesh, material ?? part.Material));
        return node;
    }

    // A figure whose bones are moved by the animator
    public SceneNode CreateNode(string name, Animator animator)
    {
        ArgumentNullException.ThrowIfNull(animator);
        SceneNode node = CreateNode(name);
        foreach (SceneNode part in node.Children.Append(node)) part.Bones = animator.Matrices;
        return node;
    }

    private GBufferMaterial CreateMaterial(GltfMaterial m)
    {
        static byte Byte(float value) => (byte)MathF.Round(value * 255);
        Texture color = Upload(m.ColorTexture, m.Name, "color")
            ?? Keep(Texture.FromColor(Byte(m.Color.X), Byte(m.Color.Y), Byte(m.Color.Z)));
        return new GBufferMaterial(color, Upload(m.NormalMap, m.Name, "normal") ?? Keep(Texture.FromColor(128, 128, 255)))
        {
            Metalness = m.Metalness,
            Roughness = m.Roughness,
            MaskMap = Upload(m.MaskMap, m.Name, "mask"),
            OcclusionStrength = m.OcclusionStrength,
            EmissionColor = m.EmissionColor,
            EmissionMap = Upload(m.EmissionMap, m.Name, "emission")
        };
    }

    private Texture? Upload(GltfImage? image, string? material, string use)
    {
        if (image is null) return null;
        if (!_textures.TryGetValue(image, out Texture? texture))
            _textures[image] = texture = Keep(Texture.FromPixels(image.Width, image.Height, image.Pixels));
        texture.Name ??= $"{material} {use}";
        return texture;
    }

    private Texture Keep(Texture texture)
    {
        _resources.Add(texture);
        return texture;
    }

    public void Dispose()
    {
        foreach (IDisposable resource in _resources) resource.Dispose();
        _resources.Clear();
    }
}
