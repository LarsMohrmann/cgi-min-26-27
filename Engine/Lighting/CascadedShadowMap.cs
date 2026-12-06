using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace Engine.Lighting;

// Shadows of the directional light with "cascaded shadow mapping": the view of the camera is divided
// into several ranges (cascades), near to far. For each cascade the scene is drawn from the direction of
// the light into a depth texture (orthographic, the light rays are parallel). Near cascades cover a small
// area, so their shadows are sharp; far cascades cover a large area with the same number of pixels.
//
// Per frame:  Update (in Update) → DeferredRendering.DrawShadowMap for every cascade (in Render)
//             → DeferredRendering.DrawDirectionalLight(camera, shadowMap) compares with the depth textures.
public sealed class CascadedShadowMap : IDisposable
{
    private int _texture;        // one depth texture per cascade, as layers of a texture array
    private int _framebuffer;
    private readonly float[] _splits;
    private readonly Matrix4[] _viewProjections;
    private readonly Frustum[] _frustums;
    private readonly float[] _texelSizes;

    // splitDistances: where each cascade ends, measured along the view direction of the camera,
    // e.g. [6, 18, 50]: cascade 0 from the camera to 6, cascade 1 to 18, cascade 2 to 50. Further away: no shadows.
    public CascadedShadowMap(float[] splitDistances, int resolution = 2048)
    {
        ArgumentNullException.ThrowIfNull(splitDistances);
        if (splitDistances.Length is < 1 or > 4) throw new ArgumentException("1 to 4 cascades are supported.", nameof(splitDistances));
        if (resolution <= 0) throw new ArgumentOutOfRangeException(nameof(resolution));
        for (int i = 1; i < splitDistances.Length; i++)
            if (splitDistances[i] <= splitDistances[i - 1]) throw new ArgumentException("The split distances must increase.", nameof(splitDistances));

        _splits = (float[])splitDistances.Clone();
        Resolution = resolution;
        _viewProjections = new Matrix4[_splits.Length];
        _frustums = new Frustum[_splits.Length];
        _texelSizes = new float[_splits.Length];

        // depth texture array: 32-bit float depth, the shader compares with it (sampler2DArrayShadow)
        _texture = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2DArray, _texture);
        GL.TexImage3D(TextureTarget.Texture2DArray, 0, PixelInternalFormat.DepthComponent32f,
            resolution, resolution, _splits.Length, 0, PixelFormat.DepthComponent, PixelType.Float, IntPtr.Zero);
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        // outside of the texture: depth 1 = "nothing in front", so no shadow
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToBorder);
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToBorder);
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureBorderColor, new[] { 1.0f, 1.0f, 1.0f, 1.0f });
        // the texture lookup compares the given depth with the stored one and returns 0 (shadow) or 1 (lit),
        // with linear filtering of the four neighbors a smooth value in between
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureCompareMode, (int)TextureCompareMode.CompareRefToTexture);
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureCompareFunc, (int)DepthFunction.Lequal);
        GL.BindTexture(TextureTarget.Texture2DArray, 0);

        // framebuffer with only a depth attachment (one layer of the array at a time, see Bind)
        _framebuffer = GL.GenFramebuffer();
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
        GL.FramebufferTextureLayer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, _texture, 0, 0);
        GL.DrawBuffer(DrawBufferMode.None);
        GL.ReadBuffer(ReadBufferMode.None);
        FramebufferErrorCode status = GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        if (status != FramebufferErrorCode.FramebufferComplete)
            throw new InvalidOperationException($"The shadow map could not be created: {status}");
    }

    public int CascadeCount => _splits.Length;
    public int Resolution { get; }
    public IReadOnlyList<float> SplitDistances => _splits;

    // How far the light camera starts in front of a cascade (towards the light). Objects even further away
    // still cast shadows: depth clamping (DeferredRendering.DrawShadowMap) flattens them onto the near plane.
    public float CasterDistance { get; set; } = 10.0f;

    // Against "shadow acne": the depth is pushed away from the light while drawing the shadow map
    // (slope scaled, GL.PolygonOffset), and the position is moved along its normal by this many texels
    // before the comparison.
    public float SlopeBias { get; set; } = 2.0f;
    public float NormalOffset { get; set; } = 1.5f;

    // View * projection of the light for a cascade (world position → shadow map), calculated by Update.
    public Matrix4 GetViewProjection(int cascade) => _viewProjections[cascade];

    // The area a cascade covers, for collecting the shadow casters (Scene.CollectVisible).
    public Frustum GetFrustum(int cascade) => _frustums[cascade];

    // Size of one shadow map texel in world units.
    public float GetTexelSize(int cascade) => _texelSizes[cascade];

    internal int TextureHandle => _texture != 0 ? _texture : throw new ObjectDisposedException(nameof(CascadedShadowMap));

    // Calculates the light view of every cascade for the current camera. lightDirection points from the
    // surface towards the light (as DirectionalLight.Direction). Call it in Update.
    public void Update(Camera camera, Vector3 lightDirection, float aspectRatio)
    {
        ArgumentNullException.ThrowIfNull(camera);
        Vector3 toLight = lightDirection.Normalized();

        Vector3 forward = (camera.Target - camera.Position).Normalized();
        Vector3 right = Vector3.Cross(forward, camera.Up).Normalized();
        Vector3 up = Vector3.Cross(right, forward);
        float tanY = MathF.Tan(MathHelper.DegreesToRadians(camera.FieldOfViewDegrees) / 2.0f);
        float tanX = tanY * aspectRatio;

        float near = camera.NearPlane;
        for (int i = 0; i < _splits.Length; i++)
        {
            float far = _splits[i];

            // 1. the part of the camera frustum between near and far: a bounding sphere around its 8 corners.
            //    A sphere has the same size in every direction, so the cascade does not change its size
            //    when the camera turns.
            Vector3 center = camera.Position + forward * ((near + far) * 0.5f);
            float radius = 0.0f;
            foreach (float d in new[] { near, far })
            foreach (float sx in new[] { -1.0f, 1.0f })
            foreach (float sy in new[] { -1.0f, 1.0f })
            {
                Vector3 corner = camera.Position + forward * d + right * (sx * tanX * d) + up * (sy * tanY * d);
                radius = MathF.Max(radius, (corner - center).Length);
            }
            radius = MathF.Ceiling(radius * 16.0f) / 16.0f;   // no tiny changes from frame to frame

            // 2. the light camera: orthographic, looking along the light rays at the center. It starts
            //    CasterDistance further towards the light; casters in front of it are flattened onto its near
            //    plane by depth clamping, so objects outside the view still cast shadows.
            Vector3 lightUp = MathF.Abs(toLight.Y) > 0.99f ? Vector3.UnitZ : Vector3.UnitY;
            Vector3 eye = center + toLight * (radius + CasterDistance);
            Matrix4 view = Matrix4.LookAt(eye, center, lightUp);
            Matrix4 projection = Matrix4.CreateOrthographicOffCenter(-radius, radius, -radius, radius,
                0.0f, 2.0f * radius + CasterDistance);

            // 3. snap to the texel grid: the shadow map only moves in steps of whole texels.
            //    Otherwise the edges of the shadows flicker whenever the camera moves ("shimmering").
            Vector4 origin = new Vector4(0, 0, 0, 1) * view * projection;
            float texelsPerUnit = Resolution / 2.0f;
            float offsetX = (MathF.Round(origin.X * texelsPerUnit) - origin.X * texelsPerUnit) / texelsPerUnit;
            float offsetY = (MathF.Round(origin.Y * texelsPerUnit) - origin.Y * texelsPerUnit) / texelsPerUnit;
            projection.M41 += offsetX;
            projection.M42 += offsetY;

            _viewProjections[i] = view * projection;
            _frustums[i] = new Frustum(_viewProjections[i], includeNearPlane: false);  // casters in front of it count
            _texelSizes[i] = 2.0f * radius / Resolution;
            near = far;
        }
    }

    // All following draw calls render into the depth texture of this cascade.
    internal void Bind(int cascade)
    {
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
        GL.FramebufferTextureLayer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, _texture, 0, cascade);
        GL.Viewport(0, 0, Resolution, Resolution);
    }

    public void Dispose()
    {
        if (_texture != 0) GL.DeleteTexture(_texture);
        if (_framebuffer != 0) GL.DeleteFramebuffer(_framebuffer);
        _texture = 0;
        _framebuffer = 0;
    }
}
