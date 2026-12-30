#version 330 core

layout(location = 0) in vec3 localPosition;
layout(location = 1) in vec3 localNormal;
layout(location = 2) in vec2 texCoord;      // see TreeShape
layout(location = 5) in vec4 instance;      // position and height

uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProjection;
uniform float uTime;
uniform float uWind;        // 0 = calm, 1 = a light breeze

out vec3 fragPosition;
out vec3 fragNormal;
out vec2 partAndLight;
flat out vec2 chance;       // two random values for this tree

// How far the wind moves a point. It only depends on the place: so leaves stay at their branches, and a tree moves in the same way
// in all levels of detail. Slow and large movements, because brush strokes cannot follow small fast ones.
vec3 sway(vec3 place, float height, vec2 phase)
{
    const vec2 direction = vec2(-0.8, 0.6);
    float gust = 0.65 + 0.35 * sin(uTime * 0.55 - dot(place.xz, direction) * 0.06);     // gusts move over the forest
    // the trunk bends, most at the top
    float up = localPosition.y, outside = length(localPosition.xz);
    float bend = up * up * height * 0.009 * (0.6 + sin(uTime * 0.95 + phase.x * 6.28));
    vec3 moved = vec3(direction.x, 0.0, direction.y) * bend;
    // branches swing, most at their ends, neighbors almost together
    vec3 wave = sin(uTime * vec3(1.35, 1.75, 1.15) + place.yzx * 0.45 + place.zxy * 0.30 + phase.y * 6.28);
    moved += wave * vec3(1.0, 0.8, 1.0) * outside * height * 0.016;
    // and leaves tremble a little
    if (texCoord.x > 0.5) moved += 0.018 * sin(uTime * 3.3 + dot(place, vec3(1.9, 1.3, 1.6))) * vec3(0.6, 1.0, 0.6);
    return moved * gust * uWind;
}

void main()
{
    vec4 worldPosition = vec4(localPosition * instance.w + instance.xyz, 1.0) * uModel;
    fragNormal = (vec4(localNormal, 0.0) * uModel).xyz;
    partAndLight = texCoord;
    // the same place gives the same values, whatever mesh the tree is drawn with
    vec2 foot = floor((vec4(instance.xyz, 1.0) * uModel).xz * 8.0 + 0.5);
    chance = fract(sin(vec2(dot(foot, vec2(12.99, 78.23)), dot(foot, vec2(39.35, 11.14)))) * 4375.85);
    if (uWind > 0.0) worldPosition.xyz += sway(worldPosition.xyz, instance.w, chance);
    fragPosition = worldPosition.xyz;
    gl_Position = worldPosition * uView * uProjection;
}
