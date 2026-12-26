#version 330 core

// Fog: the further away a surface is, the more it is covered by the color of the fog.
// Drawn over the lit image with alpha blending: result = image * (1 - alpha) + fog color * alpha.
uniform sampler2D gPosition;
uniform sampler2D gColor;       // alpha 0 = no geometry (sky)

uniform vec3 uCameraPosition;
uniform vec3 uFogColor;
uniform float uFogDensity;      // per meter

in vec2 uv;
out vec4 outColor;

void main()
{
    // the sky stays as it is
    if (texture(gColor, uv).a == 0.0) discard;

    float distance = length(texture(gPosition, uv).rgb - uCameraPosition);
    // exponential fog: every meter swallows the same part of the remaining light
    outColor = vec4(uFogColor, 1.0 - exp(-distance * uFogDensity));
}
