#version 330 core

// Plants without textures: every tree has its own shade of green, and it is darker inside than outside.
uniform vec3 uLeafColor;
uniform float uReceiveShadows;

in vec3 fragPosition;
in vec3 fragNormal;
in vec2 partAndLight;
flat in vec2 chance;

layout(location = 0) out vec4 gColor;
layout(location = 1) out vec3 gPosition;
layout(location = 2) out vec4 gNormal;
layout(location = 3) out vec4 gMaterial;    // metalness, roughness, occlusion, receives shadows
layout(location = 4) out vec4 gEmission;

void main()
{
    vec3 normal = normalize(fragNormal);
    float light = partAndLight.y;

    vec3 color = vec3(0.30, 0.23, 0.17);                        // bark
    if (partAndLight.x > 1.5)                                   // stone, with moss on top
        color = mix(vec3(0.47, 0.46, 0.45) * (0.8 + 0.4 * chance.x), vec3(0.34, 0.40, 0.20), smoothstep(0.6, 0.95, normal.y) * chance.y);
    else if (partAndLight.x > 0.5)                              // leaves: some trees are yellowish, some bluish
        color = uLeafColor * (0.75 + 0.5 * chance.x) * mix(vec3(1.15, 1.02, 0.7), vec3(0.88, 1.0, 1.08), chance.y);

    gColor = vec4(color * mix(0.45, 1.1, light), 1.0);
    gPosition = fragPosition;
    gNormal = vec4(normal, 1.0);
    gMaterial = vec4(0.0, 0.95, mix(0.5, 1.0, light), uReceiveShadows);
    gEmission = vec4(0.0, 0.0, 0.0, 1.0);
}
