using Engine.Materials.ImageBasedLighting;
using Engine.OpenGL;
using OpenTK.Mathematics;
using StbImageSharp;

namespace Engine.Lighting;

// The environment as light source ("image based lighting", IBL): every direction of a panorama is a
// light. From one HDR panorama, four maps are calculated on the GPU when it is loaded:
//   Sky          the environment as HDR cube map (also drawn as background)
//   Irradiance   diffuse part: the light of the whole hemisphere around a normal (small cube map)
//   Specular     specular part: the environment blurred for one roughness per mip level
//   BrdfLookup   2D texture for the specular part (scale and bias for F0, "split sum")
// Use it with DeferredRendering.DrawEnvironmentLight().
public sealed class EnvironmentMap : IDisposable
{
    private float _intensity = 1.0f;

    private EnvironmentMap(CubeTexture sky, CubeTexture irradiance, CubeTexture specular, Texture brdfLookup,
                           Vector3 sunDirection)
    {
        SunDirection = sunDirection;
        Sky = sky;
        Irradiance = irradiance;
        Specular = specular;
        BrdfLookup = brdfLookup;
    }

    public CubeTexture Sky { get; }
    public CubeTexture Irradiance { get; }
    public CubeTexture Specular { get; }
    public Texture BrdfLookup { get; }

    // Direction towards the brightest point of the panorama (usually the sun), e.g. for a
    // DirectionalLight that fits the environment.
    public Vector3 SunDirection { get; }

    // Brightness factor of the environment light (and of the sky).
    public float Intensity
    {
        get => _intensity;
        set => _intensity = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    // Loads an HDR panorama (.hdr, equirectangular, e.g. from polyhaven.com) and calculates all maps.
    // Call it in Initialize; it takes a moment (a fraction of a second on a current GPU).
    public static EnvironmentMap FromHdrFile(string path, int skySize = 512, int irradianceSize = 32,
                                             int specularSize = 256, int specularMipLevels = 6)
    {
        return FromImage(Texture.LoadHdrImage(path), skySize, irradianceSize, specularSize, specularMipLevels);
    }

    // The same from pixels in memory (RGB, 3 floats per pixel, may be greater than 1), for a sky that is calculated in
    // code. Like Texture.FromPixels, the first row is the top row (straight up, +Y), the last one is straight down.
    // The columns go once around the Y axis: the middle one is +X, a quarter of the width further right is +Z.
    public static EnvironmentMap FromPixels(int width, int height, float[] rgbPixels, int skySize = 512, int irradianceSize = 32,
                                            int specularSize = 256, int specularMipLevels = 6)
    {
        ArgumentNullException.ThrowIfNull(rgbPixels);
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        if (rgbPixels.Length != width * height * 3)
            throw new ArgumentException("Expected width * height * 3 floats.", nameof(rgbPixels));

        // OpenGL expects the first row at the bottom
        int rowLength = width * 3;
        var flipped = new float[rgbPixels.Length];
        for (int row = 0; row < height; row++)
            Array.Copy(rgbPixels, row * rowLength, flipped, (height - 1 - row) * rowLength, rowLength);

        var image = new ImageResultFloat { Width = width, Height = height, Data = flipped };
        return FromImage(image, skySize, irradianceSize, specularSize, specularMipLevels);
    }

    private static EnvironmentMap FromImage(ImageResultFloat image, int skySize, int irradianceSize, int specularSize, int specularMipLevels)
    {
        Vector3 sunDirection = FindBrightestDirection(image);
        using Texture panorama = Texture.FromHdrImage(image);
        using var precomputation = new EnvironmentPrecomputation();

        CubeTexture sky = precomputation.PanoramaToCube(panorama, skySize);
        CubeTexture irradiance = precomputation.Irradiance(sky, irradianceSize);
        CubeTexture specular = precomputation.Prefilter(sky, specularSize, specularMipLevels);
        Texture brdfLookup = precomputation.BrdfLookupTexture(256);
        return new EnvironmentMap(sky, irradiance, specular, brdfLookup, sunDirection);
    }

    // The brightest pixel of the panorama, converted into a direction (the inverse of the mapping in
    // equirect_to_cube.frag.glsl: x = longitude, y = latitude).
    private static Vector3 FindBrightestDirection(ImageResultFloat image)
    {
        float[] data = image.Data;
        int brightest = 0;
        float maxBrightness = -1.0f;
        for (int i = 0; i < image.Width * image.Height; i++)
        {
            float brightness = 0.2126f * data[i * 3] + 0.7152f * data[i * 3 + 1] + 0.0722f * data[i * 3 + 2];
            if (brightness > maxBrightness)
            {
                maxBrightness = brightness;
                brightest = i;
            }
        }

        float u = (brightest % image.Width + 0.5f) / image.Width;
        float v = (brightest / image.Width + 0.5f) / image.Height;
        float longitude = (u - 0.5f) * 2.0f * MathF.PI;
        float latitude = (v - 0.5f) * MathF.PI;
        return new Vector3(MathF.Cos(latitude) * MathF.Cos(longitude), MathF.Sin(latitude),
                           MathF.Cos(latitude) * MathF.Sin(longitude));
    }

    public void Dispose()
    {
        Sky.Dispose();
        Irradiance.Dispose();
        Specular.Dispose();
        BrdfLookup.Dispose();
    }
}
