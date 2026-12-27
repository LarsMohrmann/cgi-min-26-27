#version 330 core

// The lake shows a mirror image: the scene was drawn before by a camera that is as far below the water as the real
// one is above it. What it sees at a point of the surface is what the point mirrors. The waves shift the image a little.
uniform vec3 uCameraPosition;
uniform float uTime;
uniform sampler2D uMirrorImage;             // linear HDR
uniform mat4 uMirrorViewProjection;
uniform float uReceiveShadows;

in vec3 fragPosition;

layout(location = 0) out vec4 gColor;
layout(location = 1) out vec3 gPosition;
layout(location = 2) out vec4 gNormal;
layout(location = 3) out vec4 gMaterial;    // metalness, roughness, occlusion, receives shadows
layout(location = 4) out vec4 gEmission;

// slope of a wave that runs in this direction
vec2 wave(vec2 direction, float waveLength, float steepness)
{
    float k = 6.2832 / waveLength;
    float phase = dot(normalize(direction), fragPosition.xz) * k + uTime * sqrt(9.81 * k) * 0.6;
    return normalize(direction) * cos(phase) * steepness;
}

void main()
{
    vec2 slope = wave(vec2(1.0, 0.4), 7.0, 0.020) + wave(vec2(0.3, 1.0), 4.3, 0.018)
               + wave(vec2(-0.7, 0.8), 2.1, 0.022) + wave(vec2(0.9, -0.5), 1.3, 0.020);
    // far away many waves fall into one pixel: on average the water is flat
    slope *= 1.0 - smoothstep(20.0, 250.0, distance(fragPosition, uCameraPosition)) * 0.85;

    vec3 normal = normalize(vec3(-slope.x, 1.0, -slope.y));

    vec4 projected = vec4(fragPosition, 1.0) * uMirrorViewProjection;
    vec2 mirrorUv = projected.xy / projected.w * 0.5 + 0.5;
    // waves pull the image mostly up and down
    mirrorUv += slope * vec2(0.25, 0.7) * min(60.0 / distance(fragPosition, uCameraPosition), 1.0);
    vec3 mirror = texture(uMirrorImage, clamp(mirrorUv, 0.002, 0.998)).rgb;

    // Fresnel: from above we look into the dark water, at a flat angle it is a mirror
    float facing = max(dot(normal, normalize(uCameraPosition - fragPosition)), 0.0);
    float fresnel = 0.03 + 0.97 * pow(1.0 - facing, 4.0);

    // The mirror image is already lit, therefore it is written as emission. The water itself is rough here, so that
    // the environment light does not mirror the sky a second time.
    gColor = vec4(vec3(0.10, 0.27, 0.28) * (1.0 - 0.6 * fresnel), 1.0);
    gPosition = fragPosition;
    gNormal = vec4(normal, 1.0);
    gMaterial = vec4(0.0, 1.0, 1.0, uReceiveShadows);
    gEmission = vec4(mirror * fresnel * 0.92, 1.0);
}
