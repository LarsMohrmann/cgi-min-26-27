#version 330 core

uniform vec3 uToSun;
uniform vec3 uLight;        // color of the side that looks to the sun
uniform vec3 uShadow;       // color of the other side

in vec3 normal;
in vec4 vertexColor;
out vec4 outColor;

void main()
{
    // light shines through smoke, so it gets darker only slowly on the other side
    float light = dot(normalize(normal), uToSun) * 0.5 + 0.5;
    outColor = vec4(vertexColor.rgb * mix(uShadow, uLight, light), vertexColor.a);
}
