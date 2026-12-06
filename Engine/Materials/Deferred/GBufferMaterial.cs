using Engine.OpenGL;
using OpenTK.Mathematics;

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
    private Texture? _maskMap;
    private float _occlusionStrength = 1.0f;
    private Texture? _emissionMap;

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

    // Optional mask map in the format of Unity's standard materials:
    //   red = metalness, green = ambient occlusion, blue = detail mask (not used), alpha = smoothness.
    // If it is set, Metalness and Roughness are taken from the texture (roughness = 1 - smoothness)
    // and the ambient occlusion darkens the environment light in creases and gaps.
    public Texture? MaskMap
    {
        get => _maskMap;
        set => _maskMap = value;
    }

    // How much the ambient occlusion of the mask map darkens: 0 = not at all (for mask maps whose
    // green channel is empty), 1 = fully.
    public float OcclusionStrength
    {
        get => _occlusionStrength;
        set => _occlusionStrength = Math.Clamp(value, 0.0f, 1.0f);
    }

    // Light the surface emits itself, e.g. a lamp, a screen or glowing lines: color * strength, values
    // greater than 1 are fine (HDR, they glow with bloom). Black = no emission. Emitting surfaces do not
    // light other objects; for that a light source is needed.
    public Vector3 EmissionColor { get; set; } = Vector3.Zero;

    // Brightness factor for the emission: EmissionColor * EmissionStrength ends up in the HDR light buffer.
    // Values well above 1 make the surface glow with bloom.
    public float EmissionStrength { get; set; } = 1.0f;

    // Optional: where the surface emits (white = full EmissionColor, black = nothing).
    public Texture? EmissionMap
    {
        get => _emissionMap;
        set => _emissionMap = value;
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
        // without mask map any valid texture is bound; the shader does not read it
        shader.SetTexture("uMaskMap", MaskMap ?? ColorTexture, 2);
        shader.SetFloat("uHasMaskMap", MaskMap is null ? 0.0f : 1.0f);
        shader.SetFloat("uOcclusionStrength", OcclusionStrength);
        shader.SetVector3("uEmissionColor", EmissionColor * EmissionStrength);
        shader.SetTexture("uEmissionMap", EmissionMap ?? ColorTexture, 3);
        shader.SetFloat("uHasEmissionMap", EmissionMap is null ? 0.0f : 1.0f);
    }
}
