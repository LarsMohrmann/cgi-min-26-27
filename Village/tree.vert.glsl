#version 330 core

layout(location = 0) in vec3 localPosition;
layout(location = 1) in vec3 localNormal;
layout(location = 2) in vec2 texCoord;      // see TreeShape
layout(location = 5) in vec4 instance;      // position and height

uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProjection;

out vec3 fragPosition;
out vec3 fragNormal;
out vec2 partAndLight;
flat out vec2 chance;       // two random values for this tree

void main()
{
    vec4 worldPosition = vec4(localPosition * instance.w + instance.xyz, 1.0) * uModel;
    fragPosition = worldPosition.xyz;
    fragNormal = (vec4(localNormal, 0.0) * uModel).xyz;
    partAndLight = texCoord;
    // the same place gives the same values, whatever mesh the tree is drawn with
    vec2 foot = floor((vec4(instance.xyz, 1.0) * uModel).xz * 8.0 + 0.5);
    chance = fract(sin(vec2(dot(foot, vec2(12.99, 78.23)), dot(foot, vec2(39.35, 11.14)))) * 4375.85);
    gl_Position = worldPosition * uView * uProjection;
}
