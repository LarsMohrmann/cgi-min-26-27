#version 330 core

// Grass, ways, the market square, the floor of the forest and the bank of the river. Only the market square has a
// texture. The terrain says how far it is to the border of a way, and noise makes the border irregular.
uniform float uReceiveShadows;
uniform sampler2D uPavingColor;
uniform sampler2D uPavingSurface;   // red, green = normal, blue = roughness, alpha = random number of the stone, 0 = gap
uniform vec3 uBeds[2];              // grass around the trees of the market square: x, z, radius
uniform float uLowest;          // everything below is left out (for the mirror image in the river)

in vec3 fragPosition;
in vec3 fragNormal;
in vec2 uv;                     // meters to the border of a way and of the market square, positive inside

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

    float height = fragPosition.y;
    vec2 p = fragPosition.xz;
    float large = hills(p / 40.0), small = hills(p / 6.0);

    vec3 grass = mix(vec3(0.33, 0.45, 0.16), vec3(0.56, 0.55, 0.27), smoothstep(0.35, 0.7, large));
    grass = mix(grass, vec3(0.21, 0.36, 0.13), smoothstep(0.45, 0.75, small) * 0.6);
    // outside of the village the ground rises: old leaves below the trees
    vec3 color = mix(grass, vec3(0.27, 0.23, 0.13) * (0.8 + 0.5 * small), smoothstep(2.4, 4.0, height));

    float border = (small - 0.5) * 1.8;
    vec3 way = vec3(0.68, 0.57, 0.34) * (0.80 + 0.35 * small);
    color = mix(color, way, smoothstep(-0.5, 0.5, uv.x + border));

    // the paved market square
    vec2 at = p / 4.0;              // the texture is 4 x 4 meters large
    vec3 square = texture(uPavingColor, at).rgb * (0.85 + 0.25 * large);
    float isPaved = smoothstep(-0.4, 0.4, uv.y + border * 0.6);

    // Around a tree the paving is broken: the closer to the tree, the more stones are missing, and grass grows in the gaps
    vec4 surface = texture(uPavingSurface, at);
    float bed = 1000.0;             // meters to the nearest border of a bed, negative inside
    for (int i = 0; i < uBeds.length(); i++) bed = min(bed, length(p - uBeds[i].xy) - uBeds[i].z);
    float missing = 1.0 - smoothstep(-1.4, 2.6, bed + (small - 0.5) * 3.0);
    isPaved *= smoothstep(-0.06, 0.06, surface.a - missing * 1.1 + 0.05);
    // hardly any grass grows directly at the trunk
    color = mix(color, vec3(0.36, 0.29, 0.18) * (0.8 + 0.4 * small), (1.0 - smoothstep(-3.2, -1.6, bed + (small - 0.5) * 2.0)) * 0.7);
    color = mix(color, square, isPaved);

    // the normal map lies flat on the ground: red = to the east, green = to the south
    vec2 slope = (surface.xy * 2.0 - 1.0) * isPaved;
    vec3 ground = normalize(fragNormal);
    vec3 normal = normalize(ground * sqrt(max(1.0 - dot(slope, slope), 0.0)) + vec3(slope.x, 0.0, slope.y));
    float roughness = mix(0.95, surface.b, isPaved);

    // sand at the river, dark below the water
    color = mix(color, vec3(0.50, 0.44, 0.31) * (0.8 + 0.4 * small), 1.0 - smoothstep(0.3, 1.2, height + (small - 0.5) * 0.8));
    color *= mix(1.0, 0.45, smoothstep(0.0, -1.5, height));

    gColor = vec4(color, 1.0);
    gPosition = fragPosition;
    gNormal = vec4(normal, 1.0);
    gMaterial = vec4(0.0, roughness, 1.0, uReceiveShadows);
    gEmission = vec4(0.0, 0.0, 0.0, 1.0);
}
