#version 330 core

// Shadow map: the object seen from the light (orthographic projection of the cascade).
layout(location = 0) in vec3 localPosition;

uniform mat4 uModel;                 // set by the renderer
uniform mat4 uLightViewProjection;   // view * projection of the light for this cascade

void main()
{
    gl_Position = vec4(localPosition, 1.0) * uModel * uLightViewProjection;
}
