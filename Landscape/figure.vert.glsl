#version 330 core

layout(location = 0) in vec3 localPosition;
layout(location = 1) in vec3 localNormal;
layout(location = 2) in vec2 texCoord;      // x = number of the color

uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProjection;

out vec3 fragPosition;
out vec3 fragNormal;
out vec3 figurePosition;                    // on the figure, so that the pattern of the cloth moves with it
flat out int part;

void main()
{
    vec4 worldPosition = vec4(localPosition, 1.0) * uModel;
    fragPosition = worldPosition.xyz;
    fragNormal = (vec4(localNormal, 0.0) * uModel).xyz;
    figurePosition = localPosition;
    part = int(texCoord.x + 0.5);
    gl_Position = worldPosition * uView * uProjection;
}
