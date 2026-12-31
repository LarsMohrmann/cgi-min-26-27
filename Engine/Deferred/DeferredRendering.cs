using Engine.Geometry;
using Engine.Lighting;
using Engine.Materials;
using Engine.Materials.Deferred;
using Engine.OpenGL;
using Engine.Scenes;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace Engine.Deferred;

// Deferred rendering with physically based lighting (PBR):
//  0. Shadows (optional): DrawShadowMap() for every cascade of a CascadedShadowMap.
//  1. Geometry pass: BeginGeometryPass(), then draw all objects with a GBufferMaterial.
//     Nothing is lit yet; color, position, normal, metalness and roughness of every pixel end up in the G-buffer.
//  2. Light pass into the light buffer (HDR), every light adds its part (additive blending):
//     DrawDirectionalLight() and DrawEnvironmentLight() draw a fullscreen quad that lights every pixel,
//     DrawPointLight() a sphere and DrawSpotLight() a cone as light volume. The environment light also draws the sky.
//  3. ToneMapToScreen(): the emission of the G-buffer is added to the light buffer, then bloom (optional),
//     tone mapping and gamma correction, from the light buffer onto the
//     screen - or, with FXAA, into an image that EndFrame() brings onto the screen.
//  4. Transparent objects: BeginTransparentPass(), then draw them forward, sorted from back to front.
//  5. EndFrame(): anti-aliasing with FXAA (only if Fxaa is switched on), then the ImageEffect (only if there is one).
// Effort: number of objects + number of lights (instead of objects * lights in forward rendering).
// The draw calls go through the OpenGlRenderer, so the camera and the directional light are taken from there.
public sealed class DeferredRendering : IDisposable
{
    private const int ConeSegments = 24;

    // the fullscreen passes need no camera; the renderer still expects one
    private static readonly Camera ScreenCamera = new(Vector3.Zero, -Vector3.UnitZ);

    private readonly OpenGlRenderer _renderer;
    private readonly Mesh _fullscreenQuad;
    private readonly Mesh _lightVolume;
    private readonly Mesh _coneVolume;

    private readonly DirectionalLightPassMaterial _directionalLightMaterial = new();
    private readonly PointLightPassMaterial _pointLightMaterial = new();
    private readonly SpotLightPassMaterial _spotLightMaterial = new();
    private readonly EnvironmentLightPassMaterial _environmentLightMaterial = new();
    private readonly ToneMappingMaterial _toneMappingMaterial = new();
    private readonly BloomBrightPassMaterial _bloomBrightMaterial = new();
    private readonly BloomDownsampleMaterial _bloomDownsampleMaterial = new();
    private readonly BloomUpsampleMaterial _bloomUpsampleMaterial = new();
    private readonly FxaaMaterial _fxaaMaterial = new();
    private readonly ShadowCasterMaterial _shadowCasterMaterial = new();
    private readonly EmissionPassMaterial _emissionMaterial = new();
    private readonly FogMaterial _fogMaterial = new();

    // a shadow map with a single texel, bound when there are no shadows (the shader needs a valid texture)
    private readonly CascadedShadowMap _noShadows = new([1.0f], 1);
    private readonly GBufferDebugMaterial _debugMaterial = new();

    // has the light buffer of this frame already been brought onto the screen?
    private bool _toneMapped;

    // has the environment light of this frame drawn the sky (instead of the background color)?
    private bool _skyDrawn;

    // bloom: a chain of smaller and smaller textures (1/2, 1/4, 1/8, ... of the screen size)
    private List<RenderTarget> _bloomMips;

    // with FXAA or an image effect the tone mapping renders into this image (and the transparent objects),
    // EndFrame() reads it
    private RenderTarget _image;

    // the image between FXAA and the image effect, only created if both are used
    private RenderTarget? _smoothedImage;

    public DeferredRendering(OpenGlRenderer renderer, int width, int height)
    {
        _renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
        _fullscreenQuad = new Mesh(Primitives.CreateFullscreenQuad());
        _lightVolume = new Mesh(Primitives.CreateSphere(1.0f));
        // The mesh has flat sides, which cut a little off the round cone: it is made as much wider as is missing.
        _coneVolume = new Mesh(Primitives.CreateCone(1.0f / MathF.Cos(MathF.PI / ConeSegments), 1.0f, ConeSegments));
        GBuffer = new GBuffer(width, height);
        LightBuffer = new LightBuffer(width, height);
        (_bloomMips, _image) = CreatePostProcessingTargets(width, height, BloomLevels);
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

    // Which curve brings the HDR values into the range of the screen.
    public ToneMappingOperator ToneMappingOperator { get; set; } = ToneMappingOperator.Exposure;

    // Bloom: colors brighter than the threshold glow. Intensity 0 = no bloom.
    public float BloomThreshold { get; set; } = 1.0f;
    public float BloomIntensity { get; set; }

    // Number of steps of the bloom chain (1/2 ... 1/64 of the screen size): more steps = wider glow.
    // Fixed when the buffers are created (constructor, Resize).
    public const int BloomLevels = 6;

    // Anti-aliasing with FXAA; if switched on, call EndFrame() at the end of Render.
    public bool Fxaa { get; set; }

    // An effect on the finished image (optional), e.g. to make it look painted. Needs EndFrame() like FXAA.
    // It is not disposed here: whoever created it has to do that.
    public IImageEffect? ImageEffect { get; set; }

    // is the image still changed in EndFrame()? Then it is not drawn directly onto the screen.
    private bool UsesImage => Fxaa || ImageEffect is not null;

    // The buffers must have the size of the screen; call this whenever the window size changes.
    public void Resize(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        GBuffer.Dispose();
        LightBuffer.Dispose();
        DisposePostProcessingTargets();
        GBuffer = new GBuffer(width, height);
        LightBuffer = new LightBuffer(width, height);
        (_bloomMips, _image) = CreatePostProcessingTargets(width, height, BloomLevels);
    }

    // 1. Geometry pass: all following draw calls render into the G-buffer.
    //    The light buffer is cleared here, the light passes only add to it.
    public void BeginGeometryPass()
    {
        _toneMapped = false;
        _skyDrawn = false;
        SetFullViewport();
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

    // 0. Shadows: draws the shadow casters into the depth texture of one cascade, seen from the light.
    //    Only nodes with CastShadows and an opaque material; call CascadedShadowMap.Update in Update before.
    public void DrawShadowMap(CascadedShadowMap shadows, int cascade, IEnumerable<SceneNode> casters)
    {
        ArgumentNullException.ThrowIfNull(shadows);
        ArgumentNullException.ThrowIfNull(casters);

        shadows.Bind(cascade);
        GL.Clear(ClearBufferMask.DepthBufferBit);
        GL.Disable(EnableCap.Blend);
        GL.Enable(EnableCap.DepthTest);
        GL.DepthMask(true);
        GL.Enable(EnableCap.CullFace);
        GL.CullFace(TriangleFace.Back);
        // against shadow acne: surfaces that are steep to the light get a larger depth offset
        GL.Enable(EnableCap.PolygonOffsetFill);
        // "pancaking": casters in front of the near plane of the light camera are not cut off, their depth is
        // clamped to the near plane - they still cast shadows, without a longer depth range
        GL.Enable(EnableCap.DepthClamp);
        GL.PolygonOffset(shadows.SlopeBias, shadows.SlopeBias);

        _shadowCasterMaterial.LightViewProjection = shadows.GetViewProjection(cascade);
        foreach (SceneNode node in casters)
        {
            if (!node.CastShadows || node.Mesh is null || node.Material is null || node.Material.IsTransparent) continue;
            _renderer.Draw(node.Mesh, _shadowCasterMaterial, node.WorldMatrix, ScreenCamera, bones: node.Bones);
        }

        GL.Disable(EnableCap.PolygonOffsetFill);
        GL.Disable(EnableCap.DepthClamp);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        SetFullViewport();
    }

    // 2a. Light pass, directional light: a fullscreen quad, added to the light buffer.
    //     With a shadow map, surfaces that receive shadows are compared with its depth textures.
    public void DrawDirectionalLight(Camera camera, CascadedShadowMap? shadows = null)
    {
        ArgumentNullException.ThrowIfNull(camera);

        BeginFullscreenLightPass();
        _directionalLightMaterial.GBuffer = GBuffer;
        _directionalLightMaterial.Shadows = shadows;
        _directionalLightMaterial.ShadowTexture = _noShadows;
        _directionalLightMaterial.CameraForward = (camera.Target - camera.Position).Normalized();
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

        BeginLightVolumePass();

        _pointLightMaterial.GBuffer = GBuffer;
        _pointLightMaterial.Light = light;
        Matrix4 model = Matrix4.CreateScale(light.Radius) * Matrix4.CreateTranslation(light.Position);
        _renderer.Draw(_lightVolume, _pointLightMaterial, model, camera);
    }

    // 2d. Light pass, spotlight: the same with a cone. Its tip is the light, it is as long as the range and as
    //     wide as the angle demands: radius = tan(angle) * length.
    public void DrawSpotLight(SpotLight light, Camera camera)
    {
        ArgumentNullException.ThrowIfNull(light);
        BeginLightVolumePass();

        _spotLightMaterial.GBuffer = GBuffer;
        _spotLightMaterial.Light = light;
        float radius = light.Range * MathF.Tan(MathHelper.DegreesToRadians(light.AngleDegrees));
        // the cone of the mesh opens downwards: the axes of the matrix turn -Y into the direction of the light
        Vector3 up = -light.Direction;
        Vector3 helper = MathF.Abs(up.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 right = Vector3.Cross(helper, up).Normalized();
        Vector3 forward = Vector3.Cross(right, up);
        var model = new Matrix4(new Vector4(right * radius, 0), new Vector4(up * light.Range, 0), new Vector4(forward * radius, 0), new Vector4(light.Position, 1));
        _renderer.Draw(_coneVolume, _spotLightMaterial, model, camera);
    }

    // 2e. Fog (optional), after all lights: distant surfaces fade into the color of the fog. It is a linear HDR
    //     value like the lights; the color of the sky at the horizon hides best where the world ends.
    //     density: part of the light that is lost per meter, e.g. 0.002 = half of it after 350 meters.
    public void DrawFog(Vector3 color, float density, Camera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        BeginFullscreenLightPass();
        GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _fogMaterial.GBuffer = GBuffer;
        _fogMaterial.Color = color;
        _fogMaterial.Density = density;
        _renderer.Draw(_fullscreenQuad, _fogMaterial, Matrix4.Identity, camera);
        GL.BlendFunc(BlendingFactor.One, BlendingFactor.One);
    }

    // 2f. An own fullscreen pass (optional), e.g. clouds: the material is drawn on a fullscreen quad over the light
    //     buffer. Its shader reads the G-buffer (alpha 0 in the color texture = sky) and writes a linear HDR color;
    //     alpha says how much it covers. The vertex shader gets a quad from -1 to 1 and needs no matrices.
    //     additive: the color is added like that of the other lights, alpha does not matter; for an own kind of light.
    public void DrawFullscreen(Material material, Camera camera, bool additive = false)
    {
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(camera);
        BeginFullscreenLightPass();
        if (!additive) GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _renderer.Draw(_fullscreenQuad, material, Matrix4.Identity, camera);
        GL.BlendFunc(BlendingFactor.One, BlendingFactor.One);
    }

    // 3. The light buffer holds linear HDR values (also greater than 1). Bloom lets the bright parts glow,
    //    tone mapping brings the values into the range 0..1, gamma correction converts them for the screen
    //    (sRGB). Drawn on a fullscreen quad - onto the screen, or into the image for FXAA.
    public void ToneMapToScreen()
    {
        DrawEmission();
        if (BloomIntensity > 0) DrawBloom();

        BeginScreenPass(UsesImage ? _image.Framebuffer : 0);
        _toneMappingMaterial.LightBuffer = LightBuffer;
        _toneMappingMaterial.BloomTexture = _bloomMips[0].ColorTexture;
        _toneMappingMaterial.BloomIntensity = BloomIntensity;
        _toneMappingMaterial.Operator = ToneMappingOperator;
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

        // with FXAA the transparent objects are drawn into the image, so that their edges are smoothed too
        int target = UsesImage ? _image.Framebuffer : 0;
        GBuffer.CopyDepthTo(target);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, target);
        SetFullViewport();

        GL.Disable(EnableCap.Blend);
        GL.Enable(EnableCap.DepthTest);
        GL.Enable(EnableCap.CullFace);
        GL.CullFace(TriangleFace.Back);
    }

    // 5. Anti-aliasing: FXAA reads the finished image and writes the smoothed image onto the screen - or, if there
    //    is an image effect, into another image that the effect reads.
    //    Does nothing without both (then the image is already on the screen).
    public void EndFrame()
    {
        if (!UsesImage || !_toneMapped) return;

        Texture image = _image.ColorTexture;
        if (Fxaa)
        {
            if (ImageEffect is not null)
                _smoothedImage ??= new RenderTarget(GBuffer.Width, GBuffer.Height, PixelInternalFormat.Rgba8, false);
            BeginScreenPass(ImageEffect is null ? 0 : _smoothedImage!.Framebuffer);
            _fxaaMaterial.Texture = image;
            _renderer.Draw(_fullscreenQuad, _fxaaMaterial, Matrix4.Identity, ScreenCamera);
            if (ImageEffect is not null) image = _smoothedImage!.ColorTexture;
        }
        if (ImageEffect is null) return;

        BeginScreenPass(0);
        ImageEffect.Draw(image, GBuffer);
    }

    // Debug view: shows one G-buffer texture instead of the lit image.
    public void ShowGBufferTexture(Texture texture, Camera camera)
    {
        BeginScreenPass(0);
        _debugMaterial.Texture = texture;
        _renderer.Draw(_fullscreenQuad, _debugMaterial, Matrix4.Identity, camera);
    }

    // Emission: the light the surfaces emit themselves (G-buffer) is added to the light buffer, before the
    // bloom - so bright emitting surfaces glow.
    private void DrawEmission()
    {
        BeginFullscreenLightPass();
        _emissionMaterial.GBuffer = GBuffer;
        _renderer.Draw(_fullscreenQuad, _emissionMaterial, Matrix4.Identity, ScreenCamera);
    }

    // Bloom with a chain of smaller and smaller textures ("mip chain", as in Unity and Unreal):
    //  1. the bright parts into the largest step (half the screen size),
    //  2. down: every step is made from the next larger one (13 samples),
    //  3. up: every step is enlarged and added to the next larger one (tent filter, additive blending).
    // The result is in the largest step. A wide glow costs about as much as one pass in half size,
    // because every step has only a quarter of the pixels of the step before.
    private void DrawBloom()
    {
        GL.Disable(EnableCap.Blend);
        GL.Disable(EnableCap.DepthTest);
        GL.Disable(EnableCap.CullFace);

        // 1. bright parts
        _bloomMips[0].Bind();
        _bloomBrightMaterial.HdrTexture = LightBuffer.HdrTexture;
        _bloomBrightMaterial.Threshold = BloomThreshold;
        _renderer.Draw(_fullscreenQuad, _bloomBrightMaterial, Matrix4.Identity, ScreenCamera);

        // 2. down
        for (int i = 1; i < _bloomMips.Count; i++)
        {
            _bloomMips[i].Bind();
            _bloomDownsampleMaterial.Texture = _bloomMips[i - 1].ColorTexture;
            _bloomDownsampleMaterial.KarisAverage = i == 1;
            _renderer.Draw(_fullscreenQuad, _bloomDownsampleMaterial, Matrix4.Identity, ScreenCamera);
        }

        // 3. up, added to the larger step
        GL.Enable(EnableCap.Blend);
        GL.BlendFunc(BlendingFactor.One, BlendingFactor.One);
        for (int i = _bloomMips.Count - 1; i > 0; i--)
        {
            _bloomMips[i - 1].Bind();
            _bloomUpsampleMaterial.Texture = _bloomMips[i].ColorTexture;
            _renderer.Draw(_fullscreenQuad, _bloomUpsampleMaterial, Matrix4.Identity, ScreenCamera);
        }
        GL.Disable(EnableCap.Blend);
        SetFullViewport();
    }

    private static (List<RenderTarget>, RenderTarget) CreatePostProcessingTargets(int width, int height, int bloomLevels)
    {
        var mips = new List<RenderTarget>();
        int w = width, h = height;
        for (int i = 0; i < bloomLevels; i++)
        {
            w = Math.Max(w / 2, 1);
            h = Math.Max(h / 2, 1);
            mips.Add(new RenderTarget(w, h, PixelInternalFormat.Rgba16f, false));
        }
        return (mips, new RenderTarget(width, height, PixelInternalFormat.Rgba8, true));
    }

    private void DisposePostProcessingTargets()
    {
        foreach (RenderTarget mip in _bloomMips)
            mip.Dispose();
        _image.Dispose();
        _smoothedImage?.Dispose();
        _smoothedImage = null;
    }

    // The full-screen passes use the size of the screen (the bloom passes use half the size).
    private void SetFullViewport() => GL.Viewport(0, 0, GBuffer.Width, GBuffer.Height);

    // Fullscreen light passes: additive blending into the light buffer, no depth test, no culling.
    private void BeginFullscreenLightPass()
    {
        LightBuffer.Bind();
        GL.Enable(EnableCap.Blend);
        GL.BlendFunc(BlendingFactor.One, BlendingFactor.One);
        GL.Disable(EnableCap.DepthTest);
        GL.Disable(EnableCap.CullFace);
    }

    // Light volumes (sphere, cone): additive blending into the light buffer.
    private void BeginLightVolumePass()
    {
        LightBuffer.Bind();
        GL.Enable(EnableCap.Blend);
        GL.BlendFunc(BlendingFactor.One, BlendingFactor.One);
        GL.Disable(EnableCap.DepthTest);
        // the back faces are drawn, so the light also works when the camera is inside the volume
        GL.Enable(EnableCap.CullFace);
        GL.CullFace(TriangleFace.Front);
    }

    // Back to the screen (or the image for FXAA): clear it and draw without depth test and culling
    // (the G-buffer already has the depth).
    private void BeginScreenPass(int framebuffer)
    {
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, framebuffer);
        SetFullViewport();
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
        DisposePostProcessingTargets();
        _noShadows.Dispose();
        _fullscreenQuad.Dispose();
        _lightVolume.Dispose();
        _coneVolume.Dispose();
    }
}
