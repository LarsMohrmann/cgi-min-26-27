#version 330 core

layout(location = 0) in vec3 localPosition;
layout(location = 1) in vec3 localNormal;
layout(location = 2) in vec2 texCoord;      // x = part (0 = bark, 1 = leaves, 2 = stone), y = 0 deep inside .. 1 outside
layout(location = 5) in vec4 instance;      // position and scale of this plant (see Mesh)

uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProjection;

out vec3 fragPosition;
out vec3 fragNormal;
out vec2 partAndLight;
flat out vec2 chance;       // two random values for this plant

void main()
{
    vec4 worldPosition = vec4(localPosition * instance.w + instance.xyz, 1.0) * uModel;
    fragPosition = worldPosition.xyz;
    fragNormal = (vec4(localNormal, 0.0) * uModel).xyz;
    partAndLight = texCoord;
    chance = fract(sin(vec2(dot(instance.xz, vec2(12.99, 78.23)), dot(instance.xz, vec2(39.35, 11.14)))) * 4375.85);
    gl_Position = worldPosition * uView * uProjection;
}
