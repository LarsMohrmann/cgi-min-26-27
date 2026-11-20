using Engine.OpenGL;
using OpenTK.Graphics.OpenGL4;

namespace Engine.Deferred;

// The light passes add up the light of all light sources here. The texture stores 16-bit floats
// ("HDR", high dynamic range): values above 1.0 are kept, so a surface lit by several bright lights
// does not simply end at white. The tone mapping pass (DeferredRendering.ToneMapToScreen) later
// brings the values into the range 0..1 of the screen.
public sealed class LightBuffer : IDisposable
{
    private int _framebuffer;

    public int Width { get; }
    public int Height { get; }

    public Texture HdrTexture { get; }

    public LightBuffer(int width, int height)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        Width = width;
        Height = height;

        _framebuffer = GL.GenFramebuffer();
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);

        HdrTexture = Texture.CreateRenderTarget(width, height, PixelInternalFormat.Rgba16f, PixelFormat.Rgba, PixelType.Float);
        GL.FramebufferTexture(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, HdrTexture.Handle, 0);

        // no depth buffer: the light passes do not use the depth test
        FramebufferErrorCode status = GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        if (status != FramebufferErrorCode.FramebufferComplete)
            throw new InvalidOperationException($"The light buffer could not be created: {status}");
    }

    // All following draw calls render into the light buffer.
    internal void Bind()
    {
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
    }

    public void Dispose()
    {
        HdrTexture.Dispose();
        if (_framebuffer != 0) GL.DeleteFramebuffer(_framebuffer);
        _framebuffer = 0;
    }
}
