#version 330 core

layout(location = 0) in vec3 localPosition;
layout(location = 1) in vec3 localNormal;

uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProjection;

out vec3 fragPosition;      // in the world
out vec3 fragNormal;

void main()
{
    vec4 worldPosition = vec4(localPosition, 1.0) * uModel;
    fragPosition = worldPosition.xyz;
    fragNormal = (vec4(localNormal, 0.0) * uModel).xyz;
    gl_Position = worldPosition * uView * uProjection;
}
