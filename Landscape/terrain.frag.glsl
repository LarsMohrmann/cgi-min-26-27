#version 330 core

// The ground needs no textures and no texture coordinates: what grows where follows from height and slope, and
// noise makes the borders irregular.
uniform vec3 uCameraPosition;
uniform float uReceiveShadows;
uniform float uLowest;          // everything below is left out (for the mirror image in the lake)

in vec3 fragPosition;
in vec3 fragNormal;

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

// several sizes on top of each other, 0..1
float hills(vec2 p)
{
    return noise(p) * 0.5 + noise(p * 2.1 + 7.0) * 0.27 + noise(p * 4.3 + 31.0) * 0.15 + noise(p * 8.7 + 3.0) * 0.08;
}

void main()
{
    if (fragPosition.y < uLowest) discard;

    vec3 normal = normalize(fragNormal);
    float height = fragPosition.y;
    vec2 p = fragPosition.xz;
    float large = hills(p / 60.0), small = hills(p / 7.0);

    // the meadow: fresh and dry grass, with patches of flowers near the lake
    vec3 grass = mix(vec3(0.33, 0.45, 0.16), vec3(0.60, 0.57, 0.28), smoothstep(0.35, 0.7, large));
    grass = mix(grass, vec3(0.20, 0.36, 0.13), smoothstep(0.45, 0.75, small) * 0.7);
    // higher up it is drier and darker
    grass = mix(grass, vec3(0.40, 0.42, 0.24), smoothstep(60.0, 190.0, height + large * 60.0));

    // rock in layers that are a little tilted
    float layers = noise(vec2(height * 0.16 + p.x * 0.02 + small * 1.5, 0.5));
    vec3 rock = mix(vec3(0.33, 0.32, 0.34), vec3(0.54, 0.49, 0.45), layers);
    rock *= 0.85 + 0.3 * small;
    vec3 gravel = mix(vec3(0.62, 0.57, 0.47), vec3(0.48, 0.45, 0.40), small);
    vec3 snow = vec3(0.93, 0.95, 0.98);

    // steep = rock
    float steepness = 1.0 - normal.y;
    float rocky = smoothstep(0.20, 0.33, steepness + (small - 0.5) * 0.14 + smoothstep(120.0, 330.0, height) * 0.12);
    float snowy = smoothstep(150.0, 260.0, height + (large - 0.5) * 170.0 + (small - 0.5) * 60.0) * (1.0 - smoothstep(0.36, 0.60, steepness + (small - 0.5) * 0.15));
    float shore = 1.0 - smoothstep(0.5, 1.9, height + (small - 0.5) * 1.6);

    vec3 color = mix(grass, rock, rocky);
    color = mix(color, gravel, shore);
    color = mix(color, snow, snowy);
    // below the water
    color *= mix(1.0, 0.45, smoothstep(0.0, -1.5, height));

    // small bumps: the normal is tilted by the slope of the noise. In the distance they would only flicker.
    float near = 1.0 - smoothstep(60.0, 400.0, distance(fragPosition, uCameraPosition));
    float bump = mix(0.25, 1.2, rocky) * (1.0 - 0.7 * snowy) * near;
    vec2 slope = vec2(hills(p / 3.0 + vec2(0.05, 0.0)) - hills(p / 3.0), hills(p / 3.0 + vec2(0.0, 0.05)) - hills(p / 3.0)) / 0.15;
    normal = normalize(normal - vec3(slope.x, 0.0, slope.y) * bump);

    gColor = vec4(color, 1.0);
    gPosition = fragPosition;
    gNormal = vec4(normal, 1.0);
    gMaterial = vec4(0.0, mix(0.95, 0.65, snowy), 1.0, uReceiveShadows);
    gEmission = vec4(0.0, 0.0, 0.0, 1.0);
}
