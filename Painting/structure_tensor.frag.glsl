#version 330 core

// In which direction does the painter move the brush? Along the edges of the image. The gradient (gx, gy) of the
// brightness points across an edge. It cannot simply be averaged: the gradients of the two sides of a line point
// in opposite directions and would cancel out. The products gx*gx, gx*gy, gy*gy (the "structure tensor") are
// the same for both and can be blurred in the next pass.
uniform sampler2D uImage;
uniform sampler2D uNoise;
uniform sampler2D gPosition;
uniform sampler2D gNormal;
uniform sampler2D gColor;       // alpha 0 = no geometry (sky)
uniform vec2 uTexelSize;        // 1 / size of this render target (half the screen size)

uniform mat4 uView;

in vec2 uv;
out vec4 outTensor;             // gx*gx, gx*gy, gy*gy

vec3 image(float x, float y) { return texture(uImage, uv + vec2(x, y) * uTexelSize).rgb; }

// direction on the screen of a direction in the world
vec2 toScreen(vec3 position, vec3 direction)
{
    vec3 p = (vec4(position, 1.0) * uView).xyz;
    vec3 d = (vec4(direction, 0.0) * uView).xyz;
    vec2 screen = d.xy * -p.z + p.xy * d.z;     // derivative of p.xy / -p.z
    return screen / max(length(screen), 1e-5);
}

// the tensor of an edge in this direction: its gradient is perpendicular to it
vec3 tensorOf(vec2 direction) { return vec3(direction.y * direction.y, -direction.x * direction.y, direction.x * direction.x); }

void main()
{
    // Sobel filter for all three color channels
    vec3 gx = (image(1, -1) + 2.0 * image(1, 0) + image(1, 1) - image(-1, -1) - 2.0 * image(-1, 0) - image(-1, 1)) / 4.0;
    vec3 gy = (image(-1, 1) + 2.0 * image(0, 1) + image(1, 1) - image(-1, -1) - 2.0 * image(0, -1) - image(1, -1)) / 4.0;
    vec3 tensor = vec3(dot(gx, gx), dot(gx, gy), dot(gy, gy));

    // Areas of one color have no edges. There the brush follows the surface: down along slopes and walls,
    // sideways on flat ground and in the sky. It is weak, so every real edge wins.
    vec2 sideways = vec2(1.0, 0.0);
    vec3 surface = tensorOf(sideways);
    if (texture(gColor, uv).a > 0.0)
    {
        vec3 normal = texture(gNormal, uv).xyz;
        vec3 down = vec3(0.0, -1.0, 0.0) + normal * normal.y;   // the part of "down" that lies in the surface
        float slope = length(down);
        if (slope > 0.01)
            surface = mix(surface, tensorOf(toScreen(texture(gPosition, uv).xyz, down / slope)), smoothstep(0.1, 0.5, slope));
    }
    // no hand paints perfectly parallel strokes: turn the direction a little
    float angle = (texture(uNoise, uv).a - 0.5) * 1.6;
    float c = cos(2.0 * angle), s = sin(2.0 * angle);
    float halfDifference = (surface.x - surface.z) * 0.5, middle = (surface.x + surface.z) * 0.5;
    float turned = halfDifference * c - surface.y * s;
    surface = vec3(middle + turned, halfDifference * s + surface.y * c, middle - turned);

    outTensor = vec4(tensor + surface * 0.0008, 1.0);
}
