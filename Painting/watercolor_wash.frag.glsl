#version 330 core

// Watercolor, step 1: a few layers of thin paint ("washes"). The brightness is reduced to some steps; the pigment
// noise shifts the borders between them, so they look like the edge of a wet area.
uniform sampler2D uImage;       // simplified by the Kuwahara filter
uniform sampler2D uNoise;
uniform float uLevels;

in vec2 uv;
out vec4 outColor;

void main()
{
    vec3 color = texture(uImage, uv).rgb;
    vec4 noise = texture(uNoise, uv);

    float brightness = dot(color, vec3(0.299, 0.587, 0.114));
    float level = brightness * uLevels + (noise.a - 0.5) * 0.9;
    // a soft staircase: flat steps with a short transition
    float stairs = floor(level) + smoothstep(0.35, 0.65, fract(level));
    float target = clamp(stairs / uLevels, 0.02, 1.0);
    outColor = vec4(clamp(color * mix(1.0, target / max(brightness, 0.02), 0.45), 0.0, 1.0), 1.0);
}
