using OpenTK.Graphics.OpenGL4;
using StbImageWriteSharp;

namespace Engine.AI;

// Saves what is currently on the screen as a PNG file, so that an AI agent (or a test) can look at it.
public static class Screenshot
{
    // Call it at the end of Render: after SwapBuffers the content of the back buffer is undefined.
    public static void SavePng(string path, int width, int height)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // RGB without alpha: the alpha values left over from blending would make the image transparent
        var pixels = new byte[width * height * 3];
        GL.BindFramebuffer(FramebufferTarget.ReadFramebuffer, 0);
        GL.ReadBuffer(ReadBufferMode.Back);
        GL.PixelStore(PixelStoreParameter.PackAlignment, 1);    // rows without padding bytes
        GL.ReadPixels(0, 0, width, height, PixelFormat.Rgb, PixelType.UnsignedByte, pixels);
        GL.PixelStore(PixelStoreParameter.PackAlignment, 4);

        // OpenGL starts with the bottom row, image files with the top row
        int rowBytes = width * 3;
        var flipped = new byte[pixels.Length];
        for (int y = 0; y < height; y++)
            Array.Copy(pixels, y * rowBytes, flipped, (height - 1 - y) * rowBytes, rowBytes);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using FileStream stream = File.Create(path);
        new ImageWriter().WritePng(flipped, width, height, ColorComponents.RedGreenBlue, stream);
    }
}
