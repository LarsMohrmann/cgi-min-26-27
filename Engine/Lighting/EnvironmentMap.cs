using Engine.Materials.ImageBasedLighting;
using Engine.OpenGL;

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

    private EnvironmentMap(CubeTexture sky, CubeTexture irradiance, CubeTexture specular, Texture brdfLookup)
    {
        Sky = sky;
        Irradiance = irradiance;
        Specular = specular;
        BrdfLookup = brdfLookup;
    }

    public CubeTexture Sky { get; }
    public CubeTexture Irradiance { get; }
    public CubeTexture Specular { get; }
    public Texture BrdfLookup { get; }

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
        using Texture panorama = Texture.FromHdrFile(path);
        using var precomputation = new EnvironmentPrecomputation();

        CubeTexture sky = precomputation.PanoramaToCube(panorama, skySize);
        CubeTexture irradiance = precomputation.Irradiance(sky, irradianceSize);
        CubeTexture specular = precomputation.Prefilter(sky, specularSize, specularMipLevels);
        Texture brdfLookup = precomputation.BrdfLookupTexture(256);
        return new EnvironmentMap(sky, irradiance, specular, brdfLookup);
    }

    public void Dispose()
    {
        Sky.Dispose();
        Irradiance.Dispose();
        Specular.Dispose();
        BrdfLookup.Dispose();
    }
}
