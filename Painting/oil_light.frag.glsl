#version 330 core

// Oil, step 2: light on the painting. The paint has a height, so there are normals: like a normal map, but
// calculated from the differences of the neighbors. A lamp at the top left lights them. Where the paint is thin,
// the canvas can be seen.
uniform sampler2D uStrokes;     // rgb = color, a = height of the paint
uniform vec2 uTexelSize;
uniform float uScale;           // size of the canvas threads relative to an image with 1080 rows
uniform float uRelief;
uniform float uCanvas;
uniform int uEdge;              // PaintingEdge: 0 = none, 1 = vignette, 2 = canvas, 3 = dark canvas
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

float random(float x) { return fract(sin(x * 78.233) * 43758.5453); }

float noise(float x)
{
    float i = floor(x), f = fract(x);
    return mix(random(i), random(i + 1.0), f * f * (3.0 - 2.0 * f));
}

// Is there paint at this distance from one side of the canvas? Every stroke ends at another place, and at its end the
// brush is almost dry: only some of its hairs still leave paint.
float paintAtSide(float distance, float along, float side)
{
    along += side * 1000.0 + 0.15 * distance;       // the strokes are not exactly perpendicular to the side
    float hairs = noise(along / 2.2) * 0.6 + noise(along / 7.0) * 0.4;
    float paint = 0.0;
    for (int layer = 0; layer < 2; layer++)         // two rows of strokes that overlap
    {
        float stroke = along / 46.0 + 0.5 * float(layer);
        float across = abs(fract(stroke) - 0.5) * 2.0;
        float end = 6.0 + 30.0 * random(floor(stroke) + 57.0 * float(layer)) + 14.0 * across * across * across;
        paint = max(paint, smoothstep(0.0, 0.3, hairs - (end - distance) / 11.0));
    }
    return paint;
}

// 1 = paint, 0 = bare canvas. It is fixed to the screen, so the border is calm while the picture moves.
float painted(vec2 pixel)
{
    if (uEdge < 2) return 1.0;
    vec2 p = pixel / uScale, other = 1.0 / uTexelSize / uScale - p;
    if (min(min(p.x, p.y), min(other.x, other.y)) > 60.0) return 1.0;
    return paintAtSide(p.x, p.y, 1.0) * paintAtSide(other.x, p.y, 2.0) * paintAtSide(p.y, p.x, 3.0) * paintAtSide(other.y, p.x, 4.0);
}

float height(vec2 offset)
{
    float paint = texture(uStrokes, uv + offset * uTexelSize).a * painted(gl_FragCoord.xy + offset);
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

    if (uEdge > 0)
    {
        // darker towards the corners, the eye stays in the middle
        vec2 fromMiddle = (uv - 0.5) * 2.0;
        color *= 1.0 - (uEdge == 1 ? 0.55 : 0.35) * smoothstep(0.45, 1.9, dot(fromMiddle, fromMiddle));
        vec3 linen = uEdge == 3 ? vec3(0.10, 0.075, 0.055) : vec3(0.74, 0.67, 0.55);
        color = mix(linen, color, painted(gl_FragCoord.xy));
    }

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
