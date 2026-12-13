#version 330 core

in vec2 uv;
in vec4 vertexColor;
out vec4 outColor;

uniform sampler2D uTexture;

void main()
{
    // the vertex color tints the sprite; its alpha makes it transparent (alpha blending)
    outColor = texture(uTexture, uv) * vertexColor;
}
