using Engine.Geometry;
using Engine.Lighting;
using Engine.Materials.Deferred;
using Engine.OpenGL;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace Engine.Deferred;

// Deferred rendering with physically based lighting (PBR):
//  1. Geometry pass: BeginGeometryPass(), then draw all objects with a GBufferMaterial.
//     Nothing is lit yet; color, position, normal, metalness and roughness of every pixel end up in the G-buffer.
//  2. Light pass into the light buffer (HDR), every light adds its part (additive blending):
//     DrawDirectionalLight() and DrawEnvironmentLight() draw a fullscreen quad that lights every pixel,
//     DrawPointLight() a sphere as light volume. The environment light also draws the sky.
//  3. ToneMapToScreen(): tone mapping and gamma correction, from the light buffer onto the screen.
//  4. Transparent objects: BeginTransparentPass(), then draw them forward, sorted from back to front.
// Effort: number of objects + number of lights (instead of objects * lights in forward rendering).
// The draw calls go through the OpenGlRenderer, so the camera and the directional light are taken from there.
public sealed class DeferredRendering : IDisposable
{
    // the fullscreen passes need no camera; the renderer still expects one
    private static readonly Camera ScreenCamera = new(Vector3.Zero, -Vector3.UnitZ);

    private readonly OpenGlRenderer _renderer;
    private readonly Mesh _fullscreenQuad;
    private readonly Mesh _lightVolume;

    private readonly DirectionalLightPassMaterial _directionalLightMaterial = new();
    private readonly PointLightPassMaterial _pointLightMaterial = new();
    private readonly EnvironmentLightPassMaterial _environmentLightMaterial = new();
    private readonly ToneMappingMaterial _toneMappingMaterial = new();
    private readonly GBufferDebugMaterial _debugMaterial = new();

    // has the light buffer of this frame already been brought onto the screen?
    private bool _toneMapped;

    // has the environment light of this frame drawn the sky (instead of the background color)?
    private bool _skyDrawn;

    public DeferredRendering(OpenGlRenderer renderer, int width, int height)
    {
        _renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
        _fullscreenQuad = new Mesh(Primitives.CreateFullscreenQuad());
        _lightVolume = new Mesh(Primitives.CreateSphere(1.0f));
        GBuffer = new GBuffer(width, height);
        LightBuffer = new LightBuffer(width, height);
    }

    public GBuffer GBuffer { get; private set; }
    public LightBuffer LightBuffer { get; private set; }

    // Color of the screen where no object is drawn.
    public Vector3 BackgroundColor { get; set; } = new(0.025f, 0.035f, 0.06f);

    // Brightness factor before the tone mapping (like the exposure of a camera).
    public float Exposure { get; set; } = 1.0f;

    // Can be switched off to see what they do (ToneMapToScreen).
    public bool ToneMapping { get; set; } = true;
    public bool GammaCorrection { get; set; } = true;

    // The buffers must have the size of the screen; call this whenever the window size changes.
    public void Resize(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        GBuffer.Dispose();
        LightBuffer.Dispose();
        GBuffer = new GBuffer(width, height);
        LightBuffer = new LightBuffer(width, height);
    }

    // 1. Geometry pass: all following draw calls render into the G-buffer.
    //    The light buffer is cleared here, the light passes only add to it.
    public void BeginGeometryPass()
    {
        _toneMapped = false;
        _skyDrawn = false;
        LightBuffer.Bind();
        GL.ClearColor(0, 0, 0, 0);
        GL.Clear(ClearBufferMask.ColorBufferBit);

        GBuffer.Bind();
        GL.ClearColor(0, 0, 0, 0);
        GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

        GL.Disable(EnableCap.Blend);
        GL.Enable(EnableCap.DepthTest);
        GL.DepthMask(true);
        GL.Enable(EnableCap.CullFace);
        GL.CullFace(TriangleFace.Back);
    }

    // 2a. Light pass, directional light: a fullscreen quad, added to the light buffer.
    public void DrawDirectionalLight(Camera camera)
    {
        BeginFullscreenLightPass();
        _directionalLightMaterial.GBuffer = GBuffer;
        _renderer.Draw(_fullscreenQuad, _directionalLightMaterial, Matrix4.Identity, camera);
    }

    // 2b. Light pass, environment (image based lighting): a fullscreen quad, added to the light buffer.
    //     Pixels without geometry get the sky of the environment instead of the background color.
    public void DrawEnvironmentLight(EnvironmentMap environment, Camera camera)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(camera);

        BeginFullscreenLightPass();
        _environmentLightMaterial.GBuffer = GBuffer;
        _environmentLightMaterial.Environment = environment;
        // screen position -> world position: the inverse of view * projection
        Matrix4 viewProjection = camera.ViewMatrix * camera.GetProjectionMatrix((float)GBuffer.Width / GBuffer.Height);
        _environmentLightMaterial.InverseViewProjection = viewProjection.Inverted();
        _renderer.Draw(_fullscreenQuad, _environmentLightMaterial, Matrix4.Identity, camera);
        _skyDrawn = true;
    }

    // 2c. Light pass, point light: the sphere around the light is drawn into the light buffer with
    // additive blending, so every light adds its part (BlendingFactor.One, BlendingFactor.One).
    public void DrawPointLight(PointLight light, Camera camera)
    {
        ArgumentNullException.ThrowIfNull(light);

        LightBuffer.Bind();
        GL.Enable(EnableCap.Blend);
        GL.BlendFunc(BlendingFactor.One, BlendingFactor.One);
        GL.Disable(EnableCap.DepthTest);
        // the back faces of the sphere are drawn, so the light also works when the camera is inside the sphere
        GL.Enable(EnableCap.CullFace);
        GL.CullFace(TriangleFace.Front);

        _pointLightMaterial.GBuffer = GBuffer;
        _pointLightMaterial.Light = light;
        Matrix4 model = Matrix4.CreateScale(light.Radius) * Matrix4.CreateTranslation(light.Position);
        _renderer.Draw(_lightVolume, _pointLightMaterial, model, camera);
    }

    // 3. The light buffer holds linear HDR values (also greater than 1). Tone mapping brings them into the
    //    range 0..1, gamma correction converts them for the screen (sRGB). Drawn on a fullscreen quad.
    public void ToneMapToScreen()
    {
        BeginScreenPass();
        _toneMappingMaterial.LightBuffer = LightBuffer;
        _toneMappingMaterial.GBuffer = GBuffer;
        _toneMappingMaterial.BackgroundColor = BackgroundColor;
        _toneMappingMaterial.UseBackgroundColor = !_skyDrawn;
        _toneMappingMaterial.Exposure = Exposure;
        _toneMappingMaterial.ToneMapping = ToneMapping;
        _toneMappingMaterial.GammaCorrection = GammaCorrection;
        _renderer.Draw(_fullscreenQuad, _toneMappingMaterial, Matrix4.Identity, ScreenCamera);
        _toneMapped = true;
    }

    // 4. Transparent objects (forward, after the tone mapping): the depth of the opaque objects is copied
    //    from the G-buffer to the screen, so that transparent objects behind opaque ones are hidden.
    //    Then draw the transparent objects from back to front with the renderer (RenderList.Transparent);
    //    the renderer enables blending for transparent materials.
    //    (Simplification: they are drawn onto the finished screen image, not into the HDR light buffer.)
    public void BeginTransparentPass()
    {
        // code from lecture 8 calls this directly after the lights
        if (!_toneMapped) ToneMapToScreen();

        GBuffer.CopyDepthToScreen();

        GL.Disable(EnableCap.Blend);
        GL.Enable(EnableCap.DepthTest);
        GL.Enable(EnableCap.CullFace);
        GL.CullFace(TriangleFace.Back);
    }

    // Debug view: shows one G-buffer texture instead of the lit image.
    public void ShowGBufferTexture(Texture texture, Camera camera)
    {
        BeginScreenPass();
        _debugMaterial.Texture = texture;
        _renderer.Draw(_fullscreenQuad, _debugMaterial, Matrix4.Identity, camera);
    }

    // Fullscreen light passes: additive blending into the light buffer, no depth test, no culling.
    private void BeginFullscreenLightPass()
    {
        LightBuffer.Bind();
        GL.Enable(EnableCap.Blend);
        GL.BlendFunc(BlendingFactor.One, BlendingFactor.One);
        GL.Disable(EnableCap.DepthTest);
        GL.Disable(EnableCap.CullFace);
    }

    // Back to the screen: clear it and draw without depth test and culling (the G-buffer already has the depth).
    private void BeginScreenPass()
    {
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        GL.ClearColor(BackgroundColor.X, BackgroundColor.Y, BackgroundColor.Z, 1.0f);
        GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

        GL.Disable(EnableCap.Blend);
        GL.Disable(EnableCap.DepthTest);
        GL.Disable(EnableCap.CullFace);
    }

    public void Dispose()
    {
        GBuffer.Dispose();
        LightBuffer.Dispose();
        _fullscreenQuad.Dispose();
        _lightVolume.Dispose();
    }
}
