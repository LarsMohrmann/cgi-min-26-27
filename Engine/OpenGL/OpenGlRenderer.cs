using Engine.Lighting;
using Engine.Materials;
using Engine.Scenes;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace Engine.OpenGL;

// Only here is it decided how mesh, material and camera are drawn together.
// The renderer compiles each material shader on first use and releases it in Dispose.
public sealed class OpenGlRenderer : IDisposable
{
    private readonly Dictionary<ShaderSource, ShaderProgram> _shaders = new();
    private float _aspectRatio = 1.0f;

    private DirectionalLight _directionalLight = new();

    // set while a scene node is drawn (SceneNode.ReceiveShadows), passed to shaders that use uReceiveShadows
    private bool _receiveShadows = true;

    // The light of the scene; it is passed to every shader that uses the uLight... uniforms.
    public DirectionalLight DirectionalLight
    {
        get => _directionalLight;
        set => _directionalLight = value ?? throw new ArgumentNullException(nameof(value));
    }

    public OpenGlRenderer()
    {
        GL.ClearColor(0.025f, 0.035f, 0.06f, 1.0f);
        GL.Enable(EnableCap.DepthTest);
        GL.Enable(EnableCap.CullFace);
        GL.CullFace(TriangleFace.Back);
        GL.FrontFace(FrontFaceDirection.Ccw);
    }

    public void Resize(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        GL.Viewport(0, 0, width, height);
        _aspectRatio = (float)width / height;
    }

    // Width / height of the screen (set by Resize).
    public float AspectRatio => _aspectRatio;

    // The view frustum of the camera with the current aspect ratio, for visibility tests.
    // It has to be recalculated whenever the camera moves or rotates.
    public Frustum GetFrustum(Camera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        return new Frustum(camera.ViewMatrix * camera.GetProjectionMatrix(_aspectRatio));
    }

    public void Clear() => GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

    // instances > 1: the mesh is drawn several times with one call. In the vertex shader, gl_InstanceID (0, 1, 2 ...)
    // tells the copies apart. A mesh with its own list of instances (see Mesh) does not need this.
    // bones: the matrices of a skeleton, only for a mesh with bones.
    public void Draw(Mesh mesh, Material material, Matrix4 modelMatrix, Camera camera, int instances = 1, Matrix4[]? bones = null)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(camera);

        ShaderProgram shader = GetShader(material.ShaderSource);
        shader.Use();
        material.ApplyUniforms(shader);
        // shaders that draw directly in screen coordinates (e.g. a fullscreen quad) do not use the matrices
        if (shader.HasUniform("uModel")) shader.SetMatrix4("uModel", modelMatrix);
        if (shader.HasUniform("uView")) shader.SetMatrix4("uView", camera.ViewMatrix);
        if (shader.HasUniform("uProjection")) shader.SetMatrix4("uProjection", camera.GetProjectionMatrix(_aspectRatio));
        if (shader.HasUniform("uCameraPosition")) shader.SetVector3("uCameraPosition", camera.Position);
        if (shader.HasUniform("uReceiveShadows")) shader.SetFloat("uReceiveShadows", _receiveShadows ? 1.0f : 0.0f);
        if (shader.HasUniform("uBoneCount"))
        {
            shader.SetInt("uBoneCount", bones?.Length ?? 0);
            if (bones is not null) shader.SetBones("uBones", bones);
        }
        SetLightUniforms(shader);

        // Transparent materials: blending on and no depth writes, so that objects behind them
        // (drawn later) are not hidden by the z-buffer. Opaque materials leave the blend state as it is.
        if (material.IsTransparent)
        {
            GL.Enable(EnableCap.Blend);
            if (material.BlendMode == BlendMode.Additive)
                GL.BlendFunc(BlendingFactor.One, BlendingFactor.One);
            else
                GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
            GL.DepthMask(false);
        }

        GL.BindVertexArray(mesh.VertexArray);
        if (instances == 1) instances = mesh.InstanceCount;
        if (instances == 1) GL.DrawElements(PrimitiveType.Triangles, mesh.IndexCount, DrawElementsType.UnsignedInt, 0);
        else GL.DrawElementsInstanced(PrimitiveType.Triangles, mesh.IndexCount, DrawElementsType.UnsignedInt, IntPtr.Zero, instances);
        GL.BindVertexArray(0);

        // never forget to disable blending when transparent rendering is done
        if (material.IsTransparent)
        {
            GL.DepthMask(true);
            GL.Disable(EnableCap.Blend);
        }

        // Materials with several textures switch the active texture unit; reset it for the next draw call.
        GL.ActiveTexture(TextureUnit.Texture0);
    }

    // Draws a node of the scene graph with its mesh, material and world matrix.
    public void Draw(SceneNode node, Camera camera)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Mesh is null || node.Material is null)
            throw new ArgumentException("The node has no mesh or no material.", nameof(node));
        _receiveShadows = node.ReceiveShadows;
        try
        {
            Draw(node.Mesh, node.Material, node.WorldMatrix, camera, bones: node.Bones);
        }
        finally
        {
            _receiveShadows = true;
        }
    }

    // Only shaders that use lighting declare these uniforms; all others are left untouched.
    private void SetLightUniforms(ShaderProgram shader)
    {
        if (shader.HasUniform("uLightDirection")) shader.SetVector3("uLightDirection", DirectionalLight.Direction);
        if (shader.HasUniform("uLightAmbientColor")) shader.SetVector3("uLightAmbientColor", DirectionalLight.AmbientColor);
        if (shader.HasUniform("uLightDiffuseColor")) shader.SetVector3("uLightDiffuseColor", DirectionalLight.DiffuseColor);
        if (shader.HasUniform("uLightSpecularColor")) shader.SetVector3("uLightSpecularColor", DirectionalLight.SpecularColor);
    }

    private ShaderProgram GetShader(ShaderSource source)
    {
        if (_shaders.TryGetValue(source, out ShaderProgram? shader)) return shader;

        shader = source.Compile();
        _shaders.Add(source, shader);
        return shader;
    }

    public void Dispose()
    {
        foreach (ShaderProgram shader in _shaders.Values) shader.Dispose();
        _shaders.Clear();
    }
}
