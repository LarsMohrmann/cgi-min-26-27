#version 330 core

// Huts: a color for every part and a simple pattern that is calculated, no textures.
const int Plaster = 0, Timber = 1, Planks = 2, Thatch = 3, Stone = 4, Cloth = 5, Clay = 6, Flame = 7;     // HutPart
const vec3 Colors[8] = vec3[](vec3(0.80, 0.73, 0.60), vec3(0.30, 0.20, 0.13), vec3(0.47, 0.34, 0.22), vec3(0.66, 0.54, 0.31),
                              vec3(0.50, 0.48, 0.45), vec3(0.55, 0.16, 0.13), vec3(0.62, 0.33, 0.20), vec3(1.00, 0.62, 0.20));

uniform float uReceiveShadows;

in vec3 fragPosition;
in vec3 fragNormal;
in vec3 hutPosition;
in vec3 hutNormal;
in float skyLight;
flat in int part;

layout(location = 0) out vec4 gColor;
layout(location = 1) out vec3 gPosition;
layout(location = 2) out vec4 gNormal;
layout(location = 3) out vec4 gMaterial;    // metalness, roughness, occlusion, receives shadows
layout(location = 4) out vec4 gEmission;

float random(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

float noise(vec2 p)
{
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(random(i), random(i + vec2(1, 0)), f.x), mix(random(i + vec2(0, 1)), random(i + vec2(1, 1)), f.x), f.y);
}

void main()
{
    // a flat coordinate on the surface: along the wall and up, or on the floor from left to right and to the front
    vec3 n = abs(hutNormal);
    vec2 p = n.y > 0.8 ? hutPosition.xz : n.x > n.z ? hutPosition.zy : hutPosition.xy;

    vec3 color = Colors[part];
    if (part == Plaster) color *= 0.86 + 0.20 * noise(p * 1.7) + 0.08 * noise(p * 9.0);
    if (part == Timber) color *= 0.75 + 0.5 * noise(p * vec2(9.0, 3.0));
    if (part == Planks)
    {
        float plank = p.x / 0.19;
        color *= 0.80 + 0.35 * random(vec2(floor(plank), 3.0)) + 0.12 * noise(p * vec2(40.0, 2.5));
        color *= 0.55 + 0.45 * smoothstep(0.0, 0.07, min(fract(plank), 1.0 - fract(plank)));       // gap
    }
    if (part == Thatch)
    {
        // on the roof the straw runs down; at the front one sees its layers
        vec2 straw = n.z > 0.8 ? vec2((hutPosition.y + abs(hutPosition.x)) * 26.0, hutPosition.x * 3.0) : vec2(hutPosition.z * 22.0, hutPosition.y * 2.5);
        color *= 0.55 + 0.45 * noise(straw) + 0.30 * noise(hutPosition.zy * 1.3 + hutPosition.x);
    }
    if (part == Stone)
    {
        vec2 brick = p / vec2(0.36, 0.20);
        brick.x += 0.5 * mod(floor(brick.y), 2.0);
        vec2 edge = min(fract(brick), 1.0 - fract(brick));
        color *= 0.75 + 0.5 * random(floor(brick));
        color *= 0.6 + 0.4 * smoothstep(0.0, 0.10, min(edge.x * 1.8, edge.y));
    }
    if (part == Cloth) color = mix(color, vec3(0.78, 0.66, 0.42), step(0.72, fract(hutPosition.z * 3.2)));      // stripes

    gColor = vec4(color, 1.0);
    gPosition = fragPosition;
    gNormal = vec4(normalize(fragNormal), 1.0);
    gMaterial = vec4(0.0, 0.88, skyLight, uReceiveShadows);
    gEmission = vec4(part == Flame ? color * 6.0 : vec3(0.0), 1.0);
}
