#version 330 core

// Watercolor, step 3: pigment on paper. Watercolors are transparent: the light goes through the paint, is
// reflected by the white paper and goes through the paint again. Twice as much pigment = color * color.
uniform sampler2D uWash;
uniform sampler2D uEdges;       // sharp
uniform sampler2D uWideEdges;   // blurred
uniform sampler2D uNoise;
uniform vec2 uTexelSize;
uniform float uScale;           // relative to an image with 1080 rows
uniform float uAspectRatio;
uniform float uPaperAge;        // 0 = white, 1 = very old and yellow

in vec2 uv;
out vec4 outColor;

const vec3 Paper = vec3(0.985, 0.97, 0.93), OldPaper = vec3(0.90, 0.77, 0.53);

// Every layer of noise is turned by another angle, otherwise one would see the straight lines of its grid as tiles.
const mat2 Turn = mat2(0.80, 0.60, -0.60, 0.80);

float random(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }

float paperNoise(vec2 p)
{
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(random(i), random(i + vec2(1, 0)), f.x), mix(random(i + vec2(0, 1)), random(i + vec2(1, 1)), f.x), f.y);
}

// height of the rough paper, 0..1. The sheet lies still, so this one is fixed to the screen.
float paper(vec2 pixel)
{
    pixel /= uScale;
    vec2 p = Turn * pixel, q = Turn * p, r = Turn * q;
    return paperNoise(p / 2.7) * 0.45 + paperNoise(q / 1.7 + 40.0) * 0.35 + paperNoise(r / 1.1 + 80.0) * 0.20;
}

// Old paper is yellow, but not everywhere the same: with cloudy patches, and brown at the borders where air and light reach it
vec3 paperColor(vec2 pixel, float toBorder)
{
    vec2 p = Turn * pixel / uScale, q = Turn * p, r = Turn * q;
    float patches = paperNoise(p / 330.0) * 0.5 + paperNoise(q / 140.0 + 20.0) * 0.3 + paperNoise(r / 45.0 + 60.0) * 0.2;
    float brown = 0.30 * smoothstep(0.35, 0.75, patches) + 0.45 * exp(-toBorder * 14.0);
    return mix(Paper, OldPaper * mix(vec3(1.0), vec3(0.86, 0.75, 0.56), brown), uPaperAge);
}

void main()
{
    vec4 noise = texture(uNoise, uv);
    float grain = paper(gl_FragCoord.xy);
    float slope = grain - paper(gl_FragCoord.xy + vec2(-1.2, 1.2) * uScale);

    // the hand trembles and the water flows: wobbly borders
    vec2 wobble = (noise.gb - 0.5) * 7.0 * uScale + (grain - 0.5) * 1.5 * uScale;
    vec2 at = uv + wobble * uTexelSize;
    vec3 color = texture(uWash, at).rgb;
    float sharp = texture(uEdges, at).r, wide = texture(uWideEdges, at).r;

    // more water: colors become lighter, the brightest areas stay paper
    float brightness = dot(color, vec3(0.299, 0.587, 0.114));
    color = mix(vec3(brightness), color, 1.25);
    color = mix(color, vec3(1.0), 0.16 + 0.55 * smoothstep(0.62, 0.95, brightness + (noise.a - 0.5) * 0.35));
    color = clamp(color, 0.03, 1.0);

    // Amount of pigment, 1 = normal. The drying water carries it to the borders, it settles in the pits of the
    // paper, and it was never spread evenly.
    float density = 1.0;
    density += (noise.a - 0.5) * 1.3;
    density += (0.5 - grain) * 0.55;
    density += sharp * 0.6 + wide * 1.3;
    color = pow(color, vec3(max(density, 0.15)));

    // the paint ends before the sheet does, with an uneven border
    vec2 toBorder = min(uv, 1.0 - uv) * vec2(uAspectRatio, 1.0);
    float border = min(toBorder.x, toBorder.y) + (paperNoise(gl_FragCoord.xy / (45.0 * uScale)) - 0.5) * 0.022 + (grain - 0.5) * 0.012;
    color = mix(vec3(1.0), color, smoothstep(0.012, 0.018, border));

    outColor = vec4(paperColor(gl_FragCoord.xy, min(toBorder.x, toBorder.y)) * color * (1.0 + slope * 0.16), 1.0);
}
