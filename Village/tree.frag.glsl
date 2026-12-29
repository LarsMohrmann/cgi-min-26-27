#version 330 core

// Bark and leaves without textures
uniform vec3 uLeafColor;
uniform vec3 uBarkColor;
uniform float uColorful;    // how much one tree differs from the next, 0..1
uniform vec3 uSunDirection;
uniform vec3 uSunColor;
uniform float uReceiveShadows;

in vec3 fragPosition;
in vec3 fragNormal;
flat in vec2 chance;
in vec2 partAndLight;       // x = 0: bark, 1 to 2: leaves with a random shade; y = 0 deep inside .. 1 outside

layout(location = 0) out vec4 gColor;
layout(location = 1) out vec3 gPosition;
layout(location = 2) out vec4 gNormal;
layout(location = 3) out vec4 gMaterial;    // metalness, roughness, occlusion, receives shadows
layout(location = 4) out vec4 gEmission;

void main()
{
    vec3 normal = normalize(fragNormal);
    float light = partAndLight.y;
    vec3 color = uBarkColor, through = vec3(0.0);
    if (partAndLight.x > 0.5)
    {
        float shade = fract(partAndLight.x);
        color = uLeafColor * mix(vec3(0.80, 0.86, 0.90), vec3(1.22, 1.14, 0.92), shade) * mix(0.50, 1.15, light);
        // some trees are light, some dark, some yellowish, some bluish
        color *= mix(vec3(1.0), (0.78 + 0.44 * chance.x) * mix(vec3(1.15, 1.02, 0.75), vec3(0.90, 1.0, 1.06), chance.y), uColorful);
        // Leaves are thin: when the sun stands behind them, they glow
        through = pow(color, vec3(2.2)) * uSunColor * max(dot(-normal, uSunDirection), 0.0) * light * 0.16;
    }

    gColor = vec4(color, 1.0);
    gPosition = fragPosition;
    gNormal = vec4(normal, 1.0);
    gMaterial = vec4(0.0, 0.95, mix(0.45, 1.0, light), uReceiveShadows);
    gEmission = vec4(through, 1.0);
}
