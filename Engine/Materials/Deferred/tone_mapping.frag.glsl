#version 330 core

// the sum of all lights (linear, HDR: values can be greater than 1)
uniform sampler2D uHdrTexture;
// the color texture of the G-buffer: alpha 0 = no geometry, the background color is shown
uniform sampler2D gColor;

uniform vec3 uBackgroundColor;
uniform float uUseBackgroundColor;  // 0 = the light buffer already has a sky (environment light)
uniform float uExposure;
uniform float uToneMapping;      // 1 = on, 0 = off (only cut off at 1.0)
uniform float uGammaCorrection;  // 1 = on, 0 = off

in vec2 uv;
out vec4 outColor;

void main()
{
    if (uUseBackgroundColor > 0.5 && texture(gColor, uv).a == 0.0)
    {
        outColor = vec4(uBackgroundColor, 1.0);
        return;
    }

    vec3 color = texture(uHdrTexture, uv).rgb * uExposure;

    // Reinhard tone mapping: 0..infinity becomes 0..1, bright values are compressed
    if (uToneMapping > 0.5)
        color = color / (color + vec3(1.0));

    // gamma correction: the screen expects sRGB values, the light was calculated in linear space
    if (uGammaCorrection > 0.5)
        color = pow(color, vec3(1.0 / 2.2));

    outColor = vec4(clamp(color, 0.0, 1.0), 1.0);
}
