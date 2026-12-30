#version 330 core

// Houses: color, normal and roughness from the trim sheet
uniform sampler2D uColorTexture;
uniform sampler2D uSurfaceTexture;      // red, green = normal, blue = roughness
uniform vec3 uPlasterColor;             // every house is painted differently
uniform float uReceiveShadows;
uniform vec3 uWindowLight;              // black by day
uniform vec3 uGlassLight;               // behind colored panes

// The rooms of the house this belongs to (uOpeningCount = 0: none), all in the coordinates of the house.
// Openings = windows and door: middle and area. Light: a number, only the openings with the number of the room shine into it.
uniform int uRoomCount;
uniform vec4 uRoomLow[4];               // corner, and in w the number of its light
uniform vec3 uRoomHigh[4];
uniform int uOpeningCount;
uniform vec4 uOpenings[40];
uniform float uOpeningLight[40];
uniform mat4 uToHouse;
uniform vec2 uHouseSize;                // half width, half depth

in vec3 fragPosition;
in mat3 fragTBN;
in vec2 uv;

layout(location = 0) out vec4 gColor;
layout(location = 1) out vec3 gPosition;
layout(location = 2) out vec4 gNormal;
layout(location = 3) out vec4 gMaterial;    // metalness, roughness, occlusion, receives shadows
layout(location = 4) out vec4 gEmission;

float random(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

float noise(vec2 p)
{
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(random(i), random(i + vec2(1, 0)), f.x), mix(random(i + vec2(0, 1)), random(i + vec2(1, 1)), f.x), f.y);
}

// Which part of the light of the sky arrives here? Outside 1. In a room it comes through the openings: the larger they look from here,
// the brighter it is (like the form factor of radiosity). A little light goes everywhere, because the walls reflect it.
float skyLight(vec3 normal)
{
    if (uOpeningCount == 0) return 1.0;
    vec3 p = (vec4(fragPosition, 1.0) * uToHouse).xyz;
    float room = -1.0;
    for (int i = 0; i < uRoomCount; i++)
        if (all(greaterThan(p, uRoomLow[i].xyz)) && all(lessThan(p, uRoomHigh[i]))) room = uRoomLow[i].w;
    if (room < 0.0) return 1.0;
    vec3 n = normal * mat3(uToHouse);
    float light = 0.07;
    for (int i = 0; i < uOpeningCount; i++)
    {
        if (uOpeningLight[i] != room) continue;
        vec3 way = uOpenings[i].xyz - p;
        float squared = dot(way, way);
        vec3 l = way / sqrt(squared);
        bool isSide = abs(uOpenings[i].x) / uHouseSize.x > abs(uOpenings[i].z) / uHouseSize.y;       // in which wall is it?
        float seen = abs(isSide ? l.x : l.z);
        light += 2.5 * uOpenings[i].w * seen / (3.14159 * squared + uOpenings[i].w) * (0.3 + 0.7 * max(dot(n, l), 0.0));
    }
    return min(light, 1.0);
}

// Panes out of colored glass in lead. p: in meters
vec3 stainedGlass(vec2 p)
{
    const vec3 colors[5] = vec3[](vec3(0.04, 0.12, 0.75), vec3(0.75, 0.04, 0.05), vec3(0.95, 0.55, 0.08), vec3(0.05, 0.42, 0.20), vec3(0.10, 0.28, 0.85));
    vec2 q = vec2(p.x + p.y, p.x - p.y) / 0.42, cell = floor(q), edge = abs(fract(q) - 0.5);
    float lead = smoothstep(0.44, 0.40, max(edge.x, edge.y));
    return colors[int(random(cell) * 4.99)] * lead * (0.7 + 0.6 * random(cell + 7.0));
}

void main()
{
    vec3 color = texture(uColorTexture, uv).rgb;
    if (uv.y > 0.75) color *= uPlasterColor;                    // the uppermost quarter of the sheet is plaster

    // Large patches that do not repeat with the texture: they are what remains visible below brush strokes
    float across = dot(fragPosition.xz, vec2(0.7, 0.7));
    color *= 0.88 + 0.24 * noise(vec2(across, fragPosition.y) * 0.55);

    vec3 surface = texture(uSurfaceTexture, uv).rgb;
    vec2 slope = surface.xy * 2.0 - 1.0;
    vec3 normal = fragTBN * vec3(slope, sqrt(max(1.0 - dot(slope, slope), 0.0)));

    gColor = vec4(color, 1.0);
    gPosition = fragPosition;
    gNormal = vec4(normalize(normal), 1.0);
    gMaterial = vec4(0.0, surface.b, skyLight(normalize(normal)), uReceiveShadows);

    // Light behind the window: the lowest stripe of the sheet is glass, and there TimberHouse gives every window a number, 0 = dark.
    // A candle here, a fire there: every number has its own brightness (9 = a lantern). The lead between the panes stays a little darker.
    float window = uv.y < 0.0625 ? floor(uv.x + 0.25) : 0.0;
    if (window > 9.5)
    {
        gColor.rgb = vec3(0.02);
        gEmission = vec4(uGlassLight * stainedGlass(vec2((uv.x - 10.0) * 4.0, fragPosition.y)), 1.0);
        return;
    }
    float pane = smoothstep(0.02, 0.05, texture(uColorTexture, uv).b);
    gEmission = vec4(window > 0.0 ? uWindowLight * (window > 8.5 ? 1.7 : 0.55 + 0.75 * random(vec2(window, 3.0))) * mix(0.5, 1.0, pane) : vec3(0.0), 1.0);
}
