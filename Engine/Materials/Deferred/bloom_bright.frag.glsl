#version 330 core

// Bloom, step 1: only the bright parts of the HDR image are kept (the "high range" colors).
uniform sampler2D uHdrTexture;
uniform float uThreshold;   // brightness from which on a color glows

in vec2 uv;
out vec4 outColor;

void main()
{
    vec3 color = texture(uHdrTexture, uv).rgb;

    // brightness as perceived by the eye (green counts most)
    float brightness = dot(color, vec3(0.2126, 0.7152, 0.0722));

    // only the part above the threshold glows; a soft transition instead of a hard cut avoids
    // flickering of small highlights. Very bright single pixels (the sun) are limited.
    float factor = max(brightness - uThreshold, 0.0) / max(brightness, 0.0001);
    outColor = vec4(min(color * factor, vec3(50.0)), 1.0);
}
