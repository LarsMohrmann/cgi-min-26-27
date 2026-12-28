#version 330 core

// The fire inside of a hut. A normal point light has no shadows: it would shine through the walls. Here no shadow map is
// needed, because the room is a simple box: we go from the pixel to the light and calculate where this line passes
// the wall. Light only arrives if there is a door or a window at that place.
const int MaxOpenings = 4;

uniform sampler2D gColor;           // alpha 0 = no geometry (sky)
uniform sampler2D gPosition;
uniform sampler2D gNormal;

uniform mat4 uWorldToHut;
uniform vec3 uLight;                // position, in coordinates of the hut
uniform vec3 uLightColor;
uniform vec3 uRoom;                 // half width, height, half length
uniform float uWallThickness;
uniform vec3 uOpeningCenter[MaxOpenings];
uniform vec3 uOpeningSize[MaxOpenings];     // half

in vec2 uv;
out vec4 outColor;

const float Radius = 11.0;

// How much light comes through a box of this size? 1 for points inside.
float through(vec3 p, vec2 size)
{
    size += 0.01;       // the walls themselves belong to the room
    vec3 toLight = uLight - p;
    toLight += vec3(1e-5) * vec3(equal(toLight, vec3(0.0)));
    // where the line enters the box; the light is inside, so it always does. Floor and roof need no test.
    vec2 enter = (-sign(toLight.xz) * size - p.xz) / toLight.xz;
    float t = max(enter.x, enter.y);
    if (t <= 0.0) return 1.0;
    vec3 hit = p + toLight * t;

    // a fire is not a point: the further away, the softer the edge
    float soft = 0.02 + 0.05 * length(hit - p);
    float light = 0.0;
    for (int i = 0; i < MaxOpenings; i++)
    {
        vec3 inside = uOpeningSize[i] - abs(hit - uOpeningCenter[i]);
        light = max(light, smoothstep(-soft, soft, min(inside.x, min(inside.y, inside.z))));
    }
    return light;
}

void main()
{
    vec4 color = texture(gColor, uv);
    if (color.a == 0.0) discard;
    vec3 p = (vec4(texture(gPosition, uv).xyz, 1.0) * uWorldToHut).xyz;
    vec3 toLight = uLight - p;
    float distance = length(toLight);
    if (distance > Radius) discard;

    vec3 normal = normalize((vec4(texture(gNormal, uv).xyz, 0.0) * uWorldToHut).xyz);
    float facing = max(dot(normal, toLight / distance), 0.0);
    // light that the walls of the room reflect: also on surfaces that look away from the fire
    bool isInside = abs(p.x) < uRoom.x + 0.01 && abs(p.z) < uRoom.z + 0.01 && p.y > -0.01 && p.y < uRoom.y;
    float bounce = isInside ? 0.16 : 0.0;

    float visible = through(p, uRoom.xz) * through(p, uRoom.xz + uWallThickness);
    // outside also the bright walls of the room shine through the openings, not only the fire
    if (!isInside) visible *= 3.0;
    float falloff = clamp(1.0 - pow(distance / Radius, 4.0), 0.0, 1.0);
    float attenuation = falloff * falloff / (distance * distance + 1.0);
    vec3 albedo = pow(color.rgb, vec3(2.2));
    outColor = vec4(albedo / 3.14159 * uLightColor * (facing * visible * attenuation + bounce / (distance + 1.0)), 1.0);
}
