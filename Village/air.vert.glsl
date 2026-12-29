#version 330 core

// a quad that covers the whole screen
layout(location = 0) in vec3 localPosition;
layout(location = 2) in vec2 texCoord;

out vec2 uv;

void main()
{
    uv = texCoord;
    gl_Position = vec4(localPosition, 1.0);
}
