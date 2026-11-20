using Engine.OpenGL;

namespace Engine.Materials.Deferred;

// Material for the geometry pass of the deferred rendering: instead of a lit color it writes the
// surface properties into the G-buffer textures (color, world position, normal, metalness + roughness).
// The normal comes from a normal map, as in the NormalMappingMaterial. The light is added later
// by the light pass with physically based rendering (PBR, Cook-Torrance BRDF).
public sealed class GBufferMaterial : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(GBufferMaterial), "gbuffer.vert.glsl", "gbuffer.frag.glsl");

    private Texture _colorTexture;
    private Texture _normalMap;
    private float _roughness = 0.5f;
    private float _metalness;

    public GBufferMaterial(Texture colorTexture, Texture normalMap)
    {
        _colorTexture = colorTexture ?? throw new ArgumentNullException(nameof(colorTexture));
        _normalMap = normalMap ?? throw new ArgumentNullException(nameof(normalMap));
    }

    // The surface color ("albedo"); for metals it is also the color of the reflection.
    public Texture ColorTexture
    {
        get => _colorTexture;
        set => _colorTexture = value ?? throw new ArgumentNullException(nameof(value));
    }

    public Texture NormalMap
    {
        get => _normalMap;
        set => _normalMap = value ?? throw new ArgumentNullException(nameof(value));
    }

    // 0 = smooth (small, sharp highlight) ... 1 = rough (large, weak highlight)
    public float Roughness
    {
        get => _roughness;
        set => _roughness = Math.Clamp(value, 0.0f, 1.0f);
    }

    // 0 = non-metal (dielectric: plastic, stone, wood, ...), 1 = metal; values in between are rarely used
    public float Metalness
    {
        get => _metalness;
        set => _metalness = Math.Clamp(value, 0.0f, 1.0f);
    }

    // Until lecture 8 the light pass used Blinn-Phong with a shininess exponent. It is converted into a
    // roughness, so that older code still works: roughness = sqrt(2 / (shininess + 2)).
    [Obsolete("Use Roughness (0 = smooth, 1 = rough) and Metalness.")]
    public float Shininess
    {
        get => 2.0f / (_roughness * _roughness) - 2.0f;
        set
        {
            if (value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
            Roughness = MathF.Sqrt(2.0f / (value + 2.0f));
        }
    }

    protected internal override ShaderSource ShaderSource => Source;

    protected internal override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("uColorTexture", ColorTexture, 0);
        shader.SetTexture("uNormalMap", NormalMap, 1);
        shader.SetFloat("uRoughness", Roughness);
        shader.SetFloat("uMetalness", Metalness);
    }
}
