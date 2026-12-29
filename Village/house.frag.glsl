#version 330 core

// Houses: color, normal and roughness from the trim sheet
uniform sampler2D uColorTexture;
uniform sampler2D uSurfaceTexture;      // red, green = normal, blue = roughness
uniform vec3 uPlasterColor;             // every house is painted differently
uniform float uReceiveShadows;

in vec3 fragPosition;
in mat3 fragTBN;
in vec2 uv;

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
    vec3 color = texture(uColorTexture, uv).rgb;
    if (uv.y > 0.75) color *= uPlasterColor;                    // the uppermost quarter of the sheet is plaster

    // Large patches that do not repeat with the texture: they are what remains visible below brush strokes
    float across = dot(fragPosition.xz, vec2(0.7, 0.7));
    color *= 0.88 + 0.24 * noise(vec2(across, fragPosition.y) * 0.55);

    vec3 surface = texture(uSurfaceTexture, uv).rgb;
    vec2 slope = surface.xy * 2.0 - 1.0;
    vec3 normal = fragTBN * vec3(slope, sqrt(max(1.0 - dot(slope, slope), 0.0)));

    gColor = vec4(color, 1.0);
    gPosition = fragPosition;
    gNormal = vec4(normalize(normal), 1.0);
    gMaterial = vec4(0.0, surface.b, 1.0, uReceiveShadows);
    gEmission = vec4(0.0, 0.0, 0.0, 1.0);
}
