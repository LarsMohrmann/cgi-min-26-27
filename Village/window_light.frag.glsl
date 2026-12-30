#version 330 core

// For the mirror image in the river: the light of the windows, see WindowLightMaterial
uniform sampler2D gEmission;

in vec2 uv;
out vec4 outColor;

void main()
{
    outColor = vec4(texture(gEmission, uv).rgb, 0.0);
}
