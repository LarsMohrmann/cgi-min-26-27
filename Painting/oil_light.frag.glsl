#version 330 core

// Oil, step 2: light on the painting. The paint has a height, so there are normals: like a normal map, but
// calculated from the differences of the neighbors. A lamp at the top left lights them. Where the paint is thin,
// the canvas can be seen.
uniform sampler2D uStrokes;     // rgb = color, a = height of the paint
uniform vec2 uTexelSize;
uniform float uScale;           // size of the canvas threads relative to an image with 1080 rows
uniform float uRelief;
uniform float uCanvas;
uniform float uVignette;        // how much darker the corners are, 0 = not at all
uniform float uSmooth;          // 0.5 = smooth the steps at the edges of the colors, 0 = leave them

in vec2 uv;
out vec4 outColor;

// linen: horizontal and vertical threads that alternately lie on top
float canvas(vec2 pixel)
{
    vec2 thread = pixel / (3.2 * uScale);
    vec2 profile = abs(sin(thread * 3.14159265));
    bool horizontalOnTop = mod(floor(thread.x) + floor(thread.y), 2.0) < 1.0;
    return horizontalOnTop ? profile.y : profile.x;
}

float height(vec2 offset)
{
    float paint = texture(uStrokes, uv + offset * uTexelSize).a;
    float linen = canvas(gl_FragCoord.xy + offset);
    // thick paint fills the gaps between the threads
    return paint * uRelief + linen * uCanvas * (1.0 - smoothstep(0.25, 0.6, paint));
}

void main()
{
    // four points between the pixels: the linear filter of the texture averages the neighbors
    vec2 d = uSmooth * uTexelSize;
    vec3 color = 0.25 * (texture(uStrokes, uv + d).rgb + texture(uStrokes, uv - d).rgb
                       + texture(uStrokes, uv + vec2(d.x, -d.y)).rgb + texture(uStrokes, uv + vec2(-d.x, d.y)).rgb);

    // darker towards the corners: the eye stays in the middle, and the border of the screen cuts less hard
    vec2 fromMiddle = (uv - 0.5) * 2.0;
    color *= 1.0 - uVignette * smoothstep(0.45, 1.9, dot(fromMiddle, fromMiddle));

    vec2 slope = vec2(height(vec2(1, 0)) - height(vec2(-1, 0)), height(vec2(0, 1)) - height(vec2(0, -1))) * 0.5;
    vec3 normal = normalize(vec3(-slope, 1.0));
    vec3 toLight = normalize(vec3(-0.5, 0.7, 0.9));

    // diffuse light, 1 on flat paint
    float diffuse = max(dot(normal, toLight), 0.0) / toLight.z;
    // oil paint is glossy
    vec3 halfway = normalize(toLight + vec3(0.0, 0.0, 1.0));
    float shine = pow(max(dot(normal, halfway), 0.0), 60.0) - pow(halfway.z, 60.0);
    outColor = vec4(color * mix(1.0, diffuse, 0.75) + max(shine, 0.0) * 0.12 * (0.2 + color), 1.0);
}
