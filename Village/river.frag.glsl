#version 330 core

// A river that flows. The surface has its own coordinates (see River.cs): x = meters downstream, y = meters from the bank. The
// pattern moves along x, so it follows all bends of the river. It consists of long, soft streaks, larger than a brush stroke:
// small waves would flicker in the painted looks. Mirror image as in the lake of Landscape.
uniform vec3 uCameraPosition;
uniform float uTime;
uniform float uFlowSpeed;                   // meters per second, negative = the other way
uniform sampler2D uMirrorImage;             // linear HDR
uniform mat4 uMirrorViewProjection;
uniform float uReceiveShadows;

in vec3 fragPosition;
in vec3 fragNormal;                         // the direction downstream
in vec2 uv;

layout(location = 0) out vec4 gColor;
layout(location = 1) out vec3 gPosition;
layout(location = 2) out vec4 gNormal;
layout(location = 3) out vec4 gMaterial;    // metalness, roughness, occlusion, receives shadows
layout(location = 4) out vec4 gEmission;

float random(vec2 p)
{
    vec3 q = fract(p.xyx * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

float noise(vec2 p)
{
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(random(i), random(i + vec2(1, 0)), f.x), mix(random(i + vec2(0, 1)), random(i + vec2(1, 1)), f.x), f.y);
}

// One layer of streaks, -0.5..0.5. size: length and width in meters; speed: 1 = as fast as the river
float streaks(vec2 size, float speed, vec2 offset)
{
    vec2 p = vec2(uv.x - uTime * uFlowSpeed * speed, uv.y) / size + offset;
    // far away a streak is smaller than a pixel and would flicker: there only the average remains
    vec2 pixel = fwidth(uv) / size;
    return (noise(p) - 0.5) * (1.0 - smoothstep(0.25, 0.8, max(pixel.x, pixel.y)));
}

void main()
{
    // layers with different speeds: the pattern changes slowly while it drifts by
    float broad = streaks(vec2(17.0, 3.4), 1.0, vec2(3.7, 11.3));
    float middle = streaks(vec2(7.0, 1.3), 1.15, vec2(21.1, 5.9));
    float fine = streaks(vec2(2.6, 0.55), 0.9, vec2(9.4, 37.7));
    float pattern = 0.8 * broad + 1.0 * middle + 0.6 * fine;

    // the streaks are low waves: they pull the mirror image up and down a little
    vec3 normal = normalize(vec3(fragNormal.x, 0.0, fragNormal.z) * (0.14 * middle + 0.12 * fine) + vec3(0.0, 1.0, 0.0));

    float distanceToEye = distance(fragPosition, uCameraPosition);
    vec4 projected = vec4(fragPosition, 1.0) * uMirrorViewProjection;
    vec2 mirrorUv = projected.xy / projected.w * 0.5 + 0.5;
    // only upwards: further down the mirror image ends at the bank
    mirrorUv += vec2(0.01, 0.045) * vec2(broad + middle, broad + middle + 0.7) * min(10.0 / distanceToEye, 1.0);
    vec3 mirror = texture(uMirrorImage, clamp(mirrorUv, 0.002, 0.998)).rgb;

    // Fresnel: from above we look into the dark water, at a flat angle it is a mirror
    float facing = max(dot(normal, normalize(uCameraPosition - fragPosition)), 0.0);
    float fresnel = 0.03 + 0.70 * pow(1.0 - facing, 4.0);

    // Rough water mirrors less than smooth water, and it is paler: this makes the flow visible from every angle.
    float rough = smoothstep(-0.15, 0.45, pattern);
    vec3 water = mix(vec3(0.10, 0.20, 0.19), vec3(0.40, 0.52, 0.48), rough);
    fresnel *= mix(1.0, 0.35, rough);

    // pale lines of foam that drift along: they stay visible where the river mirrors a bright sky
    float foam = smoothstep(0.16, 0.34, streaks(vec2(5.0, 0.55), 1.0, vec2(51.3, 17.7)) + 0.35 * broad) * 0.55;
    water = mix(water, vec3(0.80, 0.86, 0.82), foam);
    fresnel *= 1.0 - foam;

    // The mirror image is already lit, therefore it is written as emission (see water.frag.glsl of Landscape).
    gColor = vec4(water * (1.0 - 0.6 * fresnel), 1.0);
    gPosition = fragPosition;
    gNormal = vec4(normal, 1.0);
    gMaterial = vec4(0.0, 1.0, 1.0, uReceiveShadows);
    gEmission = vec4(mirror * fresnel * 0.92, 1.0);
}
