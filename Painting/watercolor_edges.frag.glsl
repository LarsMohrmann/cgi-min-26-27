#version 330 core

// Watercolor, step 2: where are the borders of the painted areas? Where the surface turns (normal), where something
// is in front of something else (position), and where the color changes. The first two come from the G-buffer and
// find edges between areas of the same color, too.
uniform sampler2D uImage;
uniform sampler2D gPosition;
uniform sampler2D gNormal;
uniform sampler2D gColor;       // alpha 0 = no geometry (sky)
uniform vec2 uTexelSize;        // of the full image
uniform vec3 uCameraPosition;
uniform float uPixelSize;       // size of a pixel at a distance of 1 meter

in vec2 uv;
out vec4 outEdge;               // r = strength of the edge

void main()
{
    vec3 color = texture(uImage, uv).rgb;
    vec3 position = texture(gPosition, uv).xyz;
    vec3 normal = texture(gNormal, uv).xyz;
    float covered = texture(gColor, uv).a;
    float pixel = uPixelSize * length(position - uCameraPosition);

    float edge = 0.0;
    vec2 neighbors[4] = vec2[](vec2(1, 0), vec2(-1, 0), vec2(0, 1), vec2(0, -1));
    for (int i = 0; i < 4; i++)
    {
        vec2 at = uv + neighbors[i] * uTexelSize * 1.5;
        edge = max(edge, smoothstep(0.10, 0.45, distance(texture(uImage, at).rgb, color)));

        float neighborCovered = texture(gColor, at).a;
        if (covered != neighborCovered) edge = 1.0;                 // against the sky
        if (covered == 0.0 || neighborCovered == 0.0) continue;

        edge = max(edge, 0.7 * smoothstep(0.25, 0.8, 1.0 - dot(texture(gNormal, at).xyz, normal)));
        // distance of the neighbor from the plane of this surface: 0 on the same flat surface, however
        // steep it is seen; far more than some pixels = another object
        float away = abs(dot(texture(gPosition, at).xyz - position, normal));
        edge = max(edge, smoothstep(6.0, 20.0, away / pixel));
    }
    outEdge = vec4(edge, 0.0, 0.0, 1.0);
}
