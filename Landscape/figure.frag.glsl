#version 330 core

// People: one color for every part (skin, hair, cloth ...), no textures.
const int Hair = 1, Cloth = 2, SecondCloth = 3, Metal = 5;     // see Part in FigureShapes.cs

uniform vec3 uColors[8];
uniform float uGlow;                // > 0: shines by itself (flames)
uniform float uReceiveShadows;

in vec3 fragPosition;
in vec3 fragNormal;
in vec3 figurePosition;
flat in int part;

layout(location = 0) out vec4 gColor;
layout(location = 1) out vec3 gPosition;
layout(location = 2) out vec4 gNormal;
layout(location = 3) out vec4 gMaterial;    // metalness, roughness, occlusion, receives shadows
layout(location = 4) out vec4 gEmission;

float random(vec3 p) { return fract(sin(dot(p, vec3(127.1, 311.7, 74.7))) * 43758.5453); }

void main()
{
    vec3 color = uColors[part];
    // cloth and hair are not even: small patches in slightly different shades
    if (part == Cloth || part == SecondCloth) color *= 0.95 + 0.10 * random(floor(figurePosition * vec3(330.0, 260.0, 330.0)));
    if (part == Hair) color *= 0.8 + 0.4 * random(floor(vec3(atan(figurePosition.x, figurePosition.z) * 40.0, 0.0, 0.0)));

    gColor = vec4(color, 1.0);
    gPosition = fragPosition;
    gNormal = vec4(normalize(fragNormal), 1.0);
    gMaterial = part == Metal ? vec4(1.0, 0.38, 1.0, uReceiveShadows) : vec4(0.0, 0.8, 1.0, uReceiveShadows);
    gEmission = vec4(color * uGlow, 1.0);
}
