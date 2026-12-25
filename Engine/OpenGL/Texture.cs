using OpenTK.Graphics.OpenGL4;
using StbImageSharp;

namespace Engine.OpenGL;

// 2D texture on the GPU. The pixel values are stored unchanged (RGBA, 8 bits per channel);
// there is no color space conversion (sRGB/gamma) for now.
public sealed class Texture : IDisposable
{
    private int _handle;

    public int Width { get; }
    public int Height { get; }

    // Where the texture comes from (file name or color), for debug output; may be null.
    public string? Name { get; set; }

    internal int Handle
    {
        get
        {
            if (_handle == 0) throw new ObjectDisposedException(nameof(Texture));
            return _handle;
        }
    }

    private Texture(int width, int height, byte[] rgbaPixels)
    {
        Width = width;
        Height = height;
        _handle = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2D, _handle);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, width, height, 0,
            PixelFormat.Rgba, PixelType.UnsignedByte, rgbaPixels);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.GenerateMipmap(GenerateMipmapTarget.Texture2D);
        GL.BindTexture(TextureTarget.Texture2D, 0);
    }

    // An empty texture that is rendered into (e.g. a G-buffer of the deferred rendering).
    // Nearest filtering: every pixel of the screen reads exactly its own texel.
    internal static Texture CreateRenderTarget(int width, int height, PixelInternalFormat internalFormat,
                                               PixelFormat format, PixelType type)
    {
        var texture = new Texture(width, height);
        GL.BindTexture(TextureTarget.Texture2D, texture._handle);
        GL.TexImage2D(TextureTarget.Texture2D, 0, internalFormat, width, height, 0, format, type, IntPtr.Zero);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        GL.BindTexture(TextureTarget.Texture2D, 0);
        return texture;
    }

    private Texture(int width, int height)
    {
        Width = width;
        Height = height;
        _handle = GL.GenTexture();
    }

    // Loads PNG, JPG, BMP, TGA and more. Image files start at the top left, OpenGL expects
    // the first row at the bottom – that is why the image is flipped vertically on load.
    public static Texture FromFile(string path)
    {
        StbImage.stbi_set_flip_vertically_on_load(1);
        using FileStream stream = File.OpenRead(path);
        ImageResult image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        return new Texture(image.Width, image.Height, image.Data) { Name = Path.GetFileName(path) };
    }

    // Loads an HDR image (Radiance .hdr, e.g. an environment panorama) with floating point values:
    // bright parts like the sun keep values far above 1.0. Stored as 16-bit floats (RGB16F).
    public static Texture FromHdrFile(string path) => FromHdrImage(LoadHdrImage(path));

    // The image is flipped like FromFile: the first row is the bottom row.
    internal static ImageResultFloat LoadHdrImage(string path)
    {
        StbImage.stbi_set_flip_vertically_on_load(1);
        using FileStream stream = File.OpenRead(path);
        return ImageResultFloat.FromStream(stream, ColorComponents.RedGreenBlue);
    }

    internal static Texture FromHdrImage(ImageResultFloat image)
    {
        var texture = new Texture(image.Width, image.Height);
        GL.BindTexture(TextureTarget.Texture2D, texture._handle);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgb16f, image.Width, image.Height, 0,
            PixelFormat.Rgb, PixelType.Float, image.Data);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.BindTexture(TextureTarget.Texture2D, 0);
        return texture;
    }

    // A texture from pixels in memory (RGBA, 4 bytes per pixel). Like an image file, the first row
    // is the top row; it is flipped like FromFile.
    public static Texture FromPixels(int width, int height, byte[] rgbaPixels)
    {
        ArgumentNullException.ThrowIfNull(rgbaPixels);
        if (rgbaPixels.Length != width * height * 4)
            throw new ArgumentException("Expected width * height * 4 bytes.", nameof(rgbaPixels));
        return new Texture(width, height, FlipRows(rgbaPixels, width * 4, height));
    }

    // A texture with one channel (red, 8 bits), e.g. the distance field of a font atlas.
    // The first row is the top row. Linear filtering without mipmaps, clamped at the edges.
    internal static Texture FromSingleChannel(int width, int height, byte[] pixels)
    {
        var texture = new Texture(width, height);
        GL.BindTexture(TextureTarget.Texture2D, texture._handle);
        // rows of 1 byte per pixel are not a multiple of 4 bytes; OpenGL expects 4 by default
        GL.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.R8, width, height, 0,
            PixelFormat.Red, PixelType.UnsignedByte, FlipRows(pixels, width, height));
        GL.PixelStore(PixelStoreParameter.UnpackAlignment, 4);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        GL.BindTexture(TextureTarget.Texture2D, 0);
        return texture;
    }

    // Clamped textures repeat their edge pixel instead of the opposite side of the image. Use this for
    // sprites and UI graphics: with Repeat, linear filtering mixes the other edge into the border.
    public void SetClampToEdge()
    {
        GL.BindTexture(TextureTarget.Texture2D, Handle);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        GL.BindTexture(TextureTarget.Texture2D, 0);
    }

    private static byte[] FlipRows(byte[] pixels, int rowBytes, int height)
    {
        var flipped = new byte[pixels.Length];
        for (int y = 0; y < height; y++)
            Array.Copy(pixels, y * rowBytes, flipped, (height - 1 - y) * rowBytes, rowBytes);
        return flipped;
    }

    // A texture with a single pixel of one color (values 0..255), e.g. a plain color for a material
    // that needs a texture, or a flat normal map: FromColor(128, 128, 255).
    public static Texture FromColor(byte red, byte green, byte blue, byte alpha = 255)
    {
        return new Texture(1, 1, [red, green, blue, alpha]) { Name = $"color({red}, {green}, {blue}, {alpha})" };
    }

    public void Dispose()
    {
        if (_handle == 0) return;
        GL.DeleteTexture(_handle);
        _handle = 0;
    }
}
