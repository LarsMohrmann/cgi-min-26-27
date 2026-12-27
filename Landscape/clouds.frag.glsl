#version 330 core

// Clouds without any geometry ("ray marching"): for every pixel of the sky we walk along the line of sight through a
// layer of air, step by step, and collect how much cloud there is and how much sunlight reaches it.
uniform sampler2D gColor;                   // alpha 0 = no geometry (sky)
uniform sampler2D gPosition;                // in the world
uniform float uShadowsOnGround;             // 0 = draw the clouds in the sky, 1 = draw their shadows on the ground
uniform mat4 uInverseViewProjection;        // screen position -> world position
uniform vec3 uCameraPosition;
uniform vec3 uSunDirection;
uniform vec3 uLitColor;                     // linear HDR
uniform vec3 uShadowColor;
uniform float uTime;

in vec2 uv;
out vec4 outColor;

const float Bottom = 1000.0, Top = 1600.0;  // the layer of the clouds, in meters
const int Steps = 48;

// a rotation: every size of noise is turned, otherwise the straight lines of the grid would become visible
const mat3 Turn = mat3(0.00, 0.80, 0.60, -0.80, 0.36, -0.48, -0.60, -0.48, 0.64);

float random(vec3 p)
{
    p = fract(p * 0.1031);
    p += dot(p, p.zyx + 31.32);
    return fract((p.x + p.y) * p.z);
}

// smooth random values between the corners of a grid, 0..1
float noise(vec3 p)
{
    vec3 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    vec4 x = mix(vec4(random(i), random(i + vec3(0, 1, 0)), random(i + vec3(0, 0, 1)), random(i + vec3(0, 1, 1))),
                 vec4(random(i + vec3(1, 0, 0)), random(i + vec3(1, 1, 0)), random(i + vec3(1, 0, 1)), random(i + vec3(1, 1, 1))), f.x);
    vec2 y = mix(x.xz, x.yw, f.y);
    return mix(y.x, y.y, f.z);
}

// How dense is the cloud here? 0 = clear air
float density(vec3 p)
{
    float height = (p.y - Bottom) / (Top - Bottom);
    if (height < 0.0 || height > 1.0) return 0.0;
    p.xz += uTime * vec2(9.0, 3.0);         // the wind, in meters per second

    // flat at the bottom, round at the top
    float shape = smoothstep(0.0, 0.12, height) * (1.0 - height * height * 0.42);

    // large noise decides where a cloud is, small noise makes its lumps
    vec3 q = Turn * p / 720.0 + 3.7;
    float cloud = noise(q) * 0.62;
    if ((cloud + 0.38) * shape < 0.54) return 0.0;      // clear air, whatever the small noise says: saves time
    q = Turn * q * 2.8;
    cloud += noise(q) * 0.25;
    q = Turn * q * 2.7;
    cloud += noise(q) * 0.13;
    return clamp((cloud * shape - 0.54) * 8.0, 0.0, 1.0);
}

// From a place on the ground we walk towards the sun through the layer: how much cloud is in between?
void drawShadow()
{
    vec3 ground = texture(gPosition, uv).xyz;
    vec3 from = ground + uSunDirection * (Bottom - ground.y) / uSunDirection.y;
    vec3 through = uSunDirection * (Top - Bottom) / uSunDirection.y;
    float cloud = 0.0;
    for (int i = 0; i < 6; i++) cloud += density(from + through * (float(i) + 0.5) / 6.0);
    // some light always comes from the sky, therefore the shadow is not black
    outColor = vec4(uShadowColor * 0.03, 0.62 * smoothstep(0.0, 1.6, cloud));
}

void main()
{
    bool isSky = texture(gColor, uv).a == 0.0;
    if (isSky == (uShadowsOnGround > 0.5)) discard;
    if (!isSky)
    {
        drawShadow();
        return;
    }

    vec4 far = vec4(uv * 2.0 - 1.0, 1.0, 1.0) * uInverseViewProjection;
    vec3 direction = normalize(far.xyz / far.w - uCameraPosition);
    if (direction.y < 0.03) discard;        // at the horizon the way through the layer would be endless

    // where the line of sight enters and leaves the layer
    float start = max((Bottom - uCameraPosition.y) / direction.y, 0.0), end = (Top - uCameraPosition.y) / direction.y;
    if (end < 0.0) discard;
    float stepLength = min((end - start) / float(Steps), 85.0);
    // every pixel starts a little differently, otherwise the steps would be visible as layers
    float offset = fract(52.98 * fract(dot(gl_FragCoord.xy, vec2(0.0671, 0.00584))));

    float clear = 1.0;                      // part of the light that still comes through from behind
    vec3 color = vec3(0.0);
    for (int i = 0; i < Steps && clear > 0.02; i++)
    {
        vec3 p = uCameraPosition + direction * (start + (float(i) + offset) * stepLength);
        float here = density(p);
        if (here <= 0.0) continue;

        // is there more cloud between this place and the sun?
        float shade = density(p + uSunDirection * 70.0) + density(p + uSunDirection * 180.0);
        float sun = exp(-1.3 * shade);
        float covered = 1.0 - exp(-here * stepLength * 0.02);
        color += clear * covered * mix(uShadowColor, uLitColor, sun);
        clear *= 1.0 - covered;
    }

    float alpha = 1.0 - clear;
    if (alpha < 0.004) discard;
    // distant clouds fade into the sky
    float haze = smoothstep(0.05, 0.16, direction.y);
    outColor = vec4(color / alpha, alpha * haze);
}
