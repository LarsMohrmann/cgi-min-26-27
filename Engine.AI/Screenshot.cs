using OpenTK.Graphics.OpenGL4;
using StbImageWriteSharp;

namespace Engine.AI;

// Saves what is currently on the screen as a PNG file, so that an AI agent (or a test) can look at it.
public static class Screenshot
{
    // Call these at the end of Render: after SwapBuffers the content of the back buffer is undefined.
    public static void SavePng(string path, int width, int height)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using FileStream stream = File.Create(path);
        new ImageWriter().WritePng(ReadPixels(width, height), width, height, ColorComponents.RedGreenBlue, stream);
    }

    // The image as JPEG in memory: about ten times smaller than PNG, for sending it to an AI agent.
    public static byte[] ToJpeg(int width, int height, int quality = 90)
    {
        using var stream = new MemoryStream();
        new ImageWriter().WriteJpg(ReadPixels(width, height), width, height, ColorComponents.RedGreenBlue, stream, quality);
        return stream.ToArray();
    }

    private static byte[] ReadPixels(int width, int height)
    {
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
        return flipped;
    }
}
