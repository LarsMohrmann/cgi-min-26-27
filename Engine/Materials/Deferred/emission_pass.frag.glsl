#version 330 core

// The light a surface emits itself is simply added to the light buffer (additive blending).
uniform sampler2D gColor;       // alpha 0 = no geometry
uniform sampler2D gEmission;    // linear HDR color

in vec2 uv;
out vec4 outColor;

void main()
{
    if (texture(gColor, uv).a == 0.0) discard;
    outColor = vec4(texture(gEmission, uv).rgb, 1.0);
}
