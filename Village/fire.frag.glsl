#version 330 core

// One particle: a drop with a frayed edge. It glows itself, no light falls on it.
uniform float uCalm;        // 1 = less red at the tips
uniform float uGlow;        // brightness for the eye at this time of day

in vec3 fragPosition;
in vec2 corner;
flat in float heat;
flat in float seed;
flat in float isSpark;

layout(location = 0) out vec4 gColor;
layout(location = 1) out vec3 gPosition;
layout(location = 2) out vec4 gNormal;
layout(location = 3) out vec4 gMaterial;    // metalness, roughness, occlusion, receives shadows
layout(location = 4) out vec4 gEmission;

void main()
{
    // narrow at the top, round at the bottom
    float width = mix(1.0, 0.25, smoothstep(-0.3, 1.0, corner.y));
    float edge = length(vec2(corner.x / width, corner.y)) + 0.12 * sin(corner.y * 7.0 + seed * 5.0) * (1.0 - isSpark);
    if (edge > 1.0) discard;

    // hot = yellow, in the middle and at the wood; then orange, and dark red where it goes out
    float hot = isSpark > 0.5 ? 0.75 : clamp(heat * 1.05 - 0.55 * edge * edge + 0.16 * sin(seed * 3.0), 0.0, 1.0);
    hot = mix(hot, 0.38 + 0.50 * hot, uCalm * (1.0 - isSpark));
    vec3 color = mix(vec3(0.42, 0.045, 0.004), vec3(1.0, 0.22, 0.018), smoothstep(0.0, 0.42, hot));
    color = mix(color, vec3(1.35, 0.60, 0.09), smoothstep(0.42, 0.95, hot));

    gColor = vec4(0.0, 0.0, 0.0, 1.0);
    gPosition = fragPosition;
    gNormal = vec4(0.0, 1.0, 0.0, 1.0);
    gMaterial = vec4(0.0, 1.0, 1.0, 0.0);
    gEmission = vec4(color * uGlow * mix(1.0, 0.72, uCalm), 1.0);
}
