using Engine.Geometry;
using Engine.OpenGL;
using OpenTK.Graphics.OpenGL4;

namespace Engine.Materials.ImageBasedLighting;

// Calculates the maps for image based lighting on the GPU (used by EnvironmentMap.FromHdrFile).
// Every map is drawn with a fullscreen quad: for a cube map once per side (and per mip level).
// The offline tools (CubeMapGen, cmft, Lys) calculate exactly the same integrals.
internal sealed class EnvironmentPrecomputation : IDisposable
{
    private static readonly ShaderSource EquirectToCubeSource =
        ShaderSource.FromEmbeddedResources(typeof(EnvironmentPrecomputation), "cube_face.vert.glsl", "equirect_to_cube.frag.glsl");
    private static readonly ShaderSource IrradianceSource =
        ShaderSource.FromEmbeddedResources(typeof(EnvironmentPrecomputation), "cube_face.vert.glsl", "irradiance.frag.glsl");
    private static readonly ShaderSource PrefilterSource =
        ShaderSource.FromEmbeddedResources(typeof(EnvironmentPrecomputation), "cube_face.vert.glsl", "prefilter.frag.glsl");
    private static readonly ShaderSource BrdfLutSource =
        ShaderSource.FromEmbeddedResources(typeof(EnvironmentPrecomputation), "cube_face.vert.glsl", "brdf_lut.frag.glsl");

    private readonly Mesh _quad = new(Primitives.CreateFullscreenQuad());
    private readonly int _framebuffer = GL.GenFramebuffer();
    private readonly int[] _previousViewport = new int[4];

    public EnvironmentPrecomputation()
    {
        // remember the viewport of the window, the passes change it
        GL.GetInteger(GetPName.Viewport, _previousViewport);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
        GL.Disable(EnableCap.DepthTest);
        GL.Disable(EnableCap.Blend);
        GL.Disable(EnableCap.CullFace);
        // filter across the edges of the cube map sides (otherwise blurred maps show seams)
        GL.Enable(EnableCap.TextureCubeMapSeamless);
    }

    // Step 1: panorama -> cube map (HDR), then the mip levels for the filtering steps.
    public CubeTexture PanoramaToCube(Texture panorama, int size)
    {
        int mipLevels = (int)Math.Log2(size) + 1;
        CubeTexture cube = CubeTexture.CreateRenderTarget(size, mipLevels);
        using ShaderProgram shader = EquirectToCubeSource.Compile();
        shader.Use();
        shader.SetTexture("uPanorama", panorama, 0);
        for (int face = 0; face < 6; face++)
        {
            shader.SetInt("uFace", face);
            DrawIntoCubeSide(cube, face, 0);
        }
        cube.GenerateMipmaps();
        return cube;
    }

    // Step 2: diffuse irradiance (small, the result is very smooth).
    public CubeTexture Irradiance(CubeTexture environment, int size)
    {
        CubeTexture irradiance = CubeTexture.CreateRenderTarget(size, 1);
        using ShaderProgram shader = IrradianceSource.Compile();
        shader.Use();
        shader.SetCubeTexture("uEnvironment", environment, 0);
        // read a mip level with about twice the resolution of the result
        shader.SetFloat("uSourceLod", MathF.Max(0.0f, MathF.Log2(environment.Size / (2.0f * size))));
        for (int face = 0; face < 6; face++)
        {
            shader.SetInt("uFace", face);
            DrawIntoCubeSide(irradiance, face, 0);
        }
        return irradiance;
    }

    // Step 3: specular part, one roughness per mip level (0 = mirror ... last level = roughness 1).
    public CubeTexture Prefilter(CubeTexture environment, int size, int mipLevels)
    {
        CubeTexture specular = CubeTexture.CreateRenderTarget(size, mipLevels);
        using ShaderProgram shader = PrefilterSource.Compile();
        shader.Use();
        shader.SetCubeTexture("uEnvironment", environment, 0);
        shader.SetFloat("uSourceSize", environment.Size);
        for (int mip = 0; mip < mipLevels; mip++)
        {
            shader.SetFloat("uRoughness", mip / (mipLevels - 1.0f));
            for (int face = 0; face < 6; face++)
            {
                shader.SetInt("uFace", face);
                DrawIntoCubeSide(specular, face, mip);
            }
        }
        return specular;
    }

    // Step 4: BRDF lookup texture (x = N.V, y = roughness; red = scale, green = bias for F0).
    public Texture BrdfLookupTexture(int size)
    {
        Texture lut = Texture.CreateRenderTarget(size, size, PixelInternalFormat.Rg16f, PixelFormat.Rg, PixelType.Float);
        GL.BindTexture(TextureTarget.Texture2D, lut.Handle);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.BindTexture(TextureTarget.Texture2D, 0);

        using ShaderProgram shader = BrdfLutSource.Compile();
        shader.Use();
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0,
            TextureTarget.Texture2D, lut.Handle, 0);
        GL.Viewport(0, 0, size, size);
        DrawQuad();
        return lut;
    }

    private void DrawIntoCubeSide(CubeTexture cube, int face, int mip)
    {
        int mipSize = Math.Max(cube.Size >> mip, 1);
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0,
            TextureTarget.TextureCubeMapPositiveX + face, cube.Handle, mip);
        GL.Viewport(0, 0, mipSize, mipSize);
        DrawQuad();
    }

    private void DrawQuad()
    {
        GL.BindVertexArray(_quad.VertexArray);
        GL.DrawElements(PrimitiveType.Triangles, _quad.IndexCount, DrawElementsType.UnsignedInt, 0);
        GL.BindVertexArray(0);
    }

    public void Dispose()
    {
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        GL.DeleteFramebuffer(_framebuffer);
        GL.Viewport(_previousViewport[0], _previousViewport[1], _previousViewport[2], _previousViewport[3]);
        GL.ActiveTexture(TextureUnit.Texture0);
        _quad.Dispose();
    }
}
