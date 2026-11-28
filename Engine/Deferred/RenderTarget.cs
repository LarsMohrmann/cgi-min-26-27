using Engine.OpenGL;
using OpenTK.Graphics.OpenGL4;

namespace Engine.Deferred;

// An offscreen framebuffer with one color texture and an optional depth buffer, used by the
// post processing steps (bloom textures, the image before FXAA). Linear filtering, so that a
// texture with half the size can be read smoothly on the full screen.
internal sealed class RenderTarget : IDisposable
{
    private int _framebuffer;
    private int _depthBuffer;

    public RenderTarget(int width, int height, PixelInternalFormat internalFormat, bool withDepth)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        Width = width;
        Height = height;

        _framebuffer = GL.GenFramebuffer();
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);

        ColorTexture = Texture.CreateRenderTarget(width, height, internalFormat, PixelFormat.Rgba, PixelType.Float);
        GL.BindTexture(TextureTarget.Texture2D, ColorTexture.Handle);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.BindTexture(TextureTarget.Texture2D, 0);
        GL.FramebufferTexture(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, ColorTexture.Handle, 0);

        if (withDepth)
        {
            // same format as the G-buffer, so that its depth can be copied here
            _depthBuffer = GL.GenRenderbuffer();
            GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _depthBuffer);
            GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, RenderbufferStorage.Depth24Stencil8, width, height);
            GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment,
                RenderbufferTarget.Renderbuffer, _depthBuffer);
        }

        FramebufferErrorCode status = GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        if (status != FramebufferErrorCode.FramebufferComplete)
            throw new InvalidOperationException($"The render target could not be created: {status}");
    }

    public int Width { get; }
    public int Height { get; }
    public Texture ColorTexture { get; }
    public int Framebuffer => _framebuffer;

    // All following draw calls render into this target (with a viewport of its size).
    public void Bind()
    {
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
        GL.Viewport(0, 0, Width, Height);
    }

    public void Dispose()
    {
        ColorTexture.Dispose();
        if (_depthBuffer != 0) GL.DeleteRenderbuffer(_depthBuffer);
        if (_framebuffer != 0) GL.DeleteFramebuffer(_framebuffer);
        _depthBuffer = 0;
        _framebuffer = 0;
    }
}
