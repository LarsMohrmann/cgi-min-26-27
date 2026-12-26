using Engine.OpenGL;

namespace Engine.Deferred;

// An effect on the finished image, the very last step of the deferred rendering (DeferredRendering.ImageEffect).
public interface IImageEffect
{
    // Reads the image (after tone mapping, transparent objects and FXAA) and draws the changed one onto the
    // screen (framebuffer 0). The G-buffer still holds position and normal of every pixel.
    void Draw(Texture image, GBuffer gBuffer);
}
