#version 330 core

uniform float uReceiveShadows;

in vec3 fragPosition;
in vec3 fragColor;

layout(location = 0) out vec4 gColor;
layout(location = 1) out vec3 gPosition;
layout(location = 2) out vec4 gNormal;
layout(location = 3) out vec4 gMaterial;    // metalness, roughness, occlusion, receives shadows
layout(location = 4) out vec4 gEmission;

void main()
{
    gColor = vec4(fragColor, 1.0);
    gPosition = fragPosition;
    // All blades are lit like the ground. With their real normals every blade would have another brightness, and the
    // meadow would flicker.
    gNormal = vec4(0.0, 1.0, 0.0, 1.0);
    gMaterial = vec4(0.0, 0.95, 1.0, uReceiveShadows);
    gEmission = vec4(0.0, 0.0, 0.0, 1.0);
}
