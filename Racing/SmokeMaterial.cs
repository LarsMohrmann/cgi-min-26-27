using Engine.Geometry;
using Engine.Materials;
using Engine.OpenGL;
using OpenTK.Mathematics;

namespace Racing;

// Transparent, softly lit clouds. Every vertex has its own color and transparency; as the vertices of the engine
// have no color, it is stored in the bitangent and the alpha value in the tangent, which are not needed here.
internal sealed class SmokeMaterial : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(SmokeMaterial), "smoke.vert.glsl", "smoke.frag.glsl");

    public SmokeMaterial() => BlendMode = BlendMode.AlphaBlend;

    public Vector3 ToSun { get; set; } = Vector3.UnitY;
    public Vector3 Light { get; set; } = Vector3.One;
    public Vector3 Shadow { get; set; } = new(0.7f);

    protected override ShaderSource ShaderSource => Source;

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetVector3("uToSun", ToSun);
        shader.SetVector3("uLight", Light);
        shader.SetVector3("uShadow", Shadow);
    }

    public static Vertex Vertex(Vector3 position, Vector3 normal, Vector3 color, float alpha) =>
        new(position, normal, Vector2.Zero, new Vector3(alpha, 0, 0), color);
}
