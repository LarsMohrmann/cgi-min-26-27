#version 330 core

// for everything with the trim sheet
layout(location = 0) in vec3 localPosition;
layout(location = 1) in vec3 localNormal;
layout(location = 2) in vec2 texCoord;
layout(location = 3) in vec3 localTangent;
layout(location = 4) in vec3 localBitangent;

uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProjection;

out vec3 fragPosition;      // in the world
out mat3 fragTBN;
out vec2 uv;

void main()
{
    vec4 worldPosition = vec4(localPosition, 1.0) * uModel;
    fragPosition = worldPosition.xyz;
    fragTBN = mat3((vec4(localTangent, 0.0) * uModel).xyz, (vec4(localBitangent, 0.0) * uModel).xyz, (vec4(localNormal, 0.0) * uModel).xyz);
    uv = texCoord;
    gl_Position = worldPosition * uView * uProjection;
}
