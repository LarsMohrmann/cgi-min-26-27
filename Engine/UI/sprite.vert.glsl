#version 330 core

// one vertex of a quad of the SpriteBatch: already in canvas units (x to the right, y down)
layout(location = 0) in vec2 canvasPosition;
layout(location = 1) in vec2 texCoord;
layout(location = 2) in vec4 color;

// orthographic projection: canvas units -> -1..1 (Canvas.ProjectionMatrix)
uniform mat4 uProjection;

out vec2 uv;
out vec4 vertexColor;

void main()
{
    uv = texCoord;
    vertexColor = color;
    // no model and no view matrix: the positions are already where they belong on the canvas
    gl_Position = vec4(canvasPosition, 0.0, 1.0) * uProjection;
}
