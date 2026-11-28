#version 330 core

// the sum of all lights (linear, HDR: values can be greater than 1)
uniform sampler2D uHdrTexture;
// the blurred bright parts (bloom), half size
uniform sampler2D uBloomTexture;
// the color texture of the G-buffer: alpha 0 = no geometry, the background color is shown
uniform sampler2D gColor;

uniform vec3 uBackgroundColor;
uniform float uUseBackgroundColor;  // 0 = the light buffer already has a sky (environment light)
uniform float uBloomIntensity;      // 0 = no bloom
uniform float uExposure;
uniform int uOperator;              // 0 = Reinhard, 1 = Exposure, 2 = ACES (ToneMappingOperator)
uniform float uToneMapping;         // 1 = on, 0 = off (only cut off at 1.0)
uniform float uGammaCorrection;     // 1 = on, 0 = off

in vec2 uv;
out vec4 outColor;

// filmic curve, approximation of the ACES curve by Krzysztof Narkowicz
vec3 aces(vec3 x)
{
    return clamp((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14), 0.0, 1.0);
}

void main()
{
    if (uUseBackgroundColor > 0.5 && texture(gColor, uv).a == 0.0)
    {
        outColor = vec4(uBackgroundColor, 1.0);
        return;
    }

    // the glow of the bright parts is added to the HDR image
    vec3 color = texture(uHdrTexture, uv).rgb + texture(uBloomTexture, uv).rgb * uBloomIntensity;

    // tone mapping: 0..infinity becomes 0..1
    if (uToneMapping > 0.5)
    {
        if (uOperator == 0)
            color = color * uExposure / (color * uExposure + vec3(1.0));   // Reinhard
        else if (uOperator == 1)
            color = vec3(1.0) - exp(-color * uExposure);                  // exposure
        else
            color = aces(color * uExposure);                              // ACES
    }
    else
    {
        color *= uExposure;
    }

    // gamma correction: the screen expects sRGB values, the light was calculated in linear space
    if (uGammaCorrection > 0.5)
        color = pow(color, vec3(1.0 / 2.2));

    outColor = vec4(clamp(color, 0.0, 1.0), 1.0);
}
