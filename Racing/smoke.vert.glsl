#version 330 core

layout(location = 0) in vec3 localPosition;
layout(location = 1) in vec3 localNormal;
layout(location = 3) in vec3 alphaValue;    // see SmokeMaterial: x = alpha
layout(location = 4) in vec3 color;

uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProjection;

out vec3 normal;
out vec4 vertexColor;

void main()
{
    normal = localNormal;       // the clouds are already in world space
    vertexColor = vec4(color, alphaValue.x);
    gl_Position = vec4(localPosition, 1.0) * uModel * uView * uProjection;
}
