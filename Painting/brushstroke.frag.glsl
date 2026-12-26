#version 330 core

// The traces of one brush: many hairs side by side. Each has its own amount of paint, so it ends a little earlier or
// later than the others and leaves a furrow.
flat in vec3 strokeColor;
flat in float strokeSeed;
flat in vec2 strokeSize;        // half length and half width in pixels
in vec2 strokePosition;         // along and across, -1..1

out vec4 outColor;              // rgb = color, a = height of the paint

float random(float x) { return fract(sin(x * 91.345 + strokeSeed * 7.13) * 4375.5453); }

float noise(float x)
{
    float i = floor(x), f = fract(x);
    return mix(random(i), random(i + 1.0), f * f * (3.0 - 2.0 * f));
}

void main()
{
    float along = strokePosition.x, across = strokePosition.y;

    // hairs about 3 pixels wide, in small brushes thinner; they wander a little
    float hairs = noise((across + 0.08 * sin(along * 3.0 + strokeSeed)) * max(strokeSize.y / 1.6, 2.5) + 50.0);
    float bundles = noise(across * 2.5 + 20.0);

    // round brush: the hairs in the middle reach further; at the end the brush is running dry
    float end = sqrt(max(1.0 - across * across, 0.0)) * (0.80 + 0.20 * hairs);
    if (abs(along) > end) discard;
    if (along > 0.45 && hairs < (along - 0.45) * 0.9) discard;
    if (abs(across) > 0.86 + 0.14 * noise(along * 5.0 + 90.0)) discard;

    // the brush pushes the paint to the sides
    float ridge = smoothstep(0.55, 0.9, abs(across)) * 0.25;
    float height = 0.30 + 0.35 * hairs + 0.20 * bundles + ridge - 0.15 * along;
    vec3 color = strokeColor * (1.0 + (hairs - 0.5) * 0.14 + (bundles - 0.5) * 0.12);
    float gray = dot(color, vec3(0.299, 0.587, 0.114));
    outColor = vec4(clamp(color, 0.0, 1.0), height * (0.6 + 0.4 * gray));
}
