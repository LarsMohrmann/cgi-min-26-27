using OpenTK.Graphics.OpenGL4;
using StbImageSharp;

namespace Engine.OpenGL;

// Cube map texture: six square images that form the inside of a cube. A 3D direction instead of
// a 2D UV coordinate picks the color (samplerCube in GLSL), e.g. for reflections of the environment.
public sealed class CubeTexture : IDisposable
{
    private int _handle;

    internal int Handle
    {
        get
        {
            if (_handle == 0) throw new ObjectDisposedException(nameof(CubeTexture));
            return _handle;
        }
    }

    private CubeTexture(int handle) => _handle = handle;

    // Edge length of the sides in pixels (mip level 0) and number of mip levels; 0 for loaded images.
    public int Size { get; private init; }
    public int MipLevels { get; private init; } = 1;

    // An empty cube map that is rendered into (e.g. the maps of an EnvironmentMap), with 16-bit floats (HDR).
    // All mip levels are allocated; with more than one level the shader can choose the level (textureLod).
    internal static CubeTexture CreateRenderTarget(int size, int mipLevels)
    {
        if (size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
        if (mipLevels < 1) throw new ArgumentOutOfRangeException(nameof(mipLevels));

        int handle = GL.GenTexture();
        GL.BindTexture(TextureTarget.TextureCubeMap, handle);
        for (int mip = 0; mip < mipLevels; mip++)
        {
            int mipSize = Math.Max(size >> mip, 1);
            for (int side = 0; side < 6; side++)
                GL.TexImage2D(TextureTarget.TextureCubeMapPositiveX + side, mip, PixelInternalFormat.Rgb16f,
                    mipSize, mipSize, 0, PixelFormat.Rgb, PixelType.Float, IntPtr.Zero);
        }

        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureMaxLevel, mipLevels - 1);
        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureMinFilter,
            (int)(mipLevels > 1 ? TextureMinFilter.LinearMipmapLinear : TextureMinFilter.Linear));
        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureWrapR, (int)TextureWrapMode.ClampToEdge);
        GL.BindTexture(TextureTarget.TextureCubeMap, 0);

        return new CubeTexture(handle) { Size = size, MipLevels = mipLevels };
    }

    // Calculates the smaller mip levels from level 0 (each one half the size, averaged).
    internal void GenerateMipmaps()
    {
        GL.BindTexture(TextureTarget.TextureCubeMap, Handle);
        GL.GenerateMipmap(GenerateMipmapTarget.TextureCubeMap);
        GL.BindTexture(TextureTarget.TextureCubeMap, 0);
    }

    // The six images in the order of the OpenGL cube map sides: +X, -X, +Y, -Y, +Z, -Z.
    public static CubeTexture FromFiles(string positiveX, string negativeX, string positiveY,
                                        string negativeY, string positiveZ, string negativeZ)
    {
        string[] files = [positiveX, negativeX, positiveY, negativeY, positiveZ, negativeZ];

        int handle = GL.GenTexture();
        GL.BindTexture(TextureTarget.TextureCubeMap, handle);

        // Unlike 2D textures, the sides of a cube map are NOT flipped: OpenGL expects the first row at the top.
        StbImage.stbi_set_flip_vertically_on_load(0);
        for (int i = 0; i < files.Length; i++)
        {
            using FileStream stream = File.OpenRead(files[i]);
            ImageResult image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
            GL.TexImage2D(TextureTarget.TextureCubeMapPositiveX + i, 0, PixelInternalFormat.Rgba8,
                image.Width, image.Height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, image.Data);
        }

        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureWrapR, (int)TextureWrapMode.ClampToEdge);
        GL.BindTexture(TextureTarget.TextureCubeMap, 0);

        return new CubeTexture(handle);
    }

    public void Dispose()
    {
        if (_handle == 0) return;
        GL.DeleteTexture(_handle);
        _handle = 0;
    }
}
