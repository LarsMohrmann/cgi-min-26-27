#version 330 core

layout(location = 0) in vec3 localPosition;
layout(location = 2) in vec2 texCoord;      // x = 0 at the ground .. 1 at the tip, y = 1 for the blossom of a flower
layout(location = 5) in vec4 instance;      // position and scale of this tuft (see Mesh)

uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProjection;
uniform vec3 uCameraPosition;
uniform float uTime;

out vec3 fragPosition;
out vec3 fragColor;

// The next functions are the same as in terrain.frag.glsl, so that the grass has the color of the ground below it.
float random(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

float noise(vec2 p)
{
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(random(i), random(i + vec2(1, 0)), f.x), mix(random(i + vec2(0, 1)), random(i + vec2(1, 1)), f.x), f.y);
}

float hills(vec2 p)
{
    return noise(p) * 0.5 + noise(p * 2.1 + 7.0) * 0.27 + noise(p * 4.3 + 31.0) * 0.15 + noise(p * 8.7 + 3.0) * 0.08;
}

void main()
{
    vec3 place = (vec4(instance.xyz, 1.0) * uModel).xyz;
    vec2 p = place.xz;
    float height = place.y, large = hills(p / 60.0), small = hills(p / 7.0);
    vec3 grass = mix(vec3(0.33, 0.45, 0.16), vec3(0.60, 0.57, 0.28), smoothstep(0.35, 0.7, large));
    grass = mix(grass, vec3(0.20, 0.36, 0.13), smoothstep(0.45, 0.75, small) * 0.7);
    grass = mix(grass, vec3(0.40, 0.42, 0.24), smoothstep(60.0, 190.0, height + large * 60.0));
    float shore = 1.0 - smoothstep(0.5, 1.9, height + (small - 0.5) * 1.6);

    // no grass on gravel, and smaller in the distance, so that nothing appears suddenly
    float size = instance.w * (1.0 - smoothstep(0.25, 0.7, shore));
    size *= 1.0 - smoothstep(38.0, 70.0, distance(place, uCameraPosition));

    // every tuft is turned differently
    float chance = random(floor(p * 50.0)), angle = chance * 6.2832;
    vec3 blade = localPosition * size;
    blade.xz = vec2(blade.x * cos(angle) - blade.z * sin(angle), blade.x * sin(angle) + blade.z * cos(angle));
    // the wind runs over the meadow in waves; the foot stands still
    float wind = sin(uTime * 1.7 + p.x * 0.35 + p.y * 0.2) * 0.6 + sin(uTime * 3.1 + p.x * 0.9 - p.y * 0.6 + angle) * 0.4;
    blade.xz += vec2(0.045, 0.02) * wind * texCoord.x * texCoord.x * size;

    // darker at the ground, lighter at the tip
    fragColor = grass * mix(0.72, 1.28, texCoord.x) * (0.9 + 0.2 * chance);
    if (texCoord.y > 0.5) fragColor = chance < 0.4 ? vec3(0.95, 0.93, 0.88) : chance < 0.75 ? vec3(0.95, 0.76, 0.18) : vec3(0.56, 0.38, 0.78);

    gl_Position = vec4(place + blade, 1.0) * uView * uProjection;
    // For the G-buffer the blade lies flat on the ground. The watercolor look draws an outline wherever something is in
    // front of something else: around every single blade, the meadow would become black.
    fragPosition = place + vec3(blade.x, 0.0, blade.z);
}
