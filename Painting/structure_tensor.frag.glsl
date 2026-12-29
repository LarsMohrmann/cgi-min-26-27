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
uniform vec3 uCameraPosition;
uniform bool uSeesInDarkness;   // for brush strokes: in dark places a small contrast is as important as a large one in the light

in vec2 uv;
out vec4 outTensor;             // gx*gx, gx*gy, gy*gy

vec3 image(float x, float y) { return texture(uImage, uv + vec2(x, y) * uTexelSize).rgb; }

// how far away is this place? As a logarithm: a difference of 0.15 is always about 15 % further
float depth(float x, float y)
{
    vec2 place = uv + vec2(x, y) * uTexelSize;
    return texture(gColor, place).a == 0.0 ? 8.0 : log(max(distance(texture(gPosition, place).xyz, uCameraPosition), 0.01));
}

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
    if (uSeesInDarkness)
    {
        vec3 around = (image(1, 0) + image(-1, 0) + image(0, 1) + image(0, -1)) / 4.0;
        float gain = clamp(0.5 / (max(around.r, max(around.g, around.b)) + 0.02), 1.0, 4.0);     // the same in brushstroke
        tensor *= gain * gain;
        // Where something ends in front of something far away there is an outline, even if haze makes both look the same.
        vec2 outline = vec2(depth(1, 0) - depth(-1, 0), depth(0, 1) - depth(0, -1));
        float size = length(outline);
        if (size > 0.15)
        {
            outline *= 0.16 / size;
            tensor += vec3(outline.x * outline.x, outline.x * outline.y, outline.y * outline.y);
        }
    }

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
