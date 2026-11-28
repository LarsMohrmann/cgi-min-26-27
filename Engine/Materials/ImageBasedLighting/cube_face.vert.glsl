#version 330 core

// A fullscreen quad that covers one side of a cube map (or the BRDF lookup texture).
layout(location = 0) in vec3 localPosition;
layout(location = 2) in vec2 texCoord;

out vec2 uv;

void main()
{
    uv = texCoord;
    gl_Position = vec4(localPosition, 1.0);
}
