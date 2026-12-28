#version 330 core

// Clouds without thickness: a pattern of noise on a flat layer high above the ground. For every pixel only one place has to
// be calculated, clouds.frag.glsl needs up to 48. Below them one sees no depth, but for a painting it is enough.
uniform sampler2D gColor;                   // alpha 0 = no geometry (sky)
uniform sampler2D gPosition;                // in the world
uniform float uShadowsOnGround;             // 0 = draw the clouds in the sky, 1 = draw their shadows on the ground
uniform mat4 uInverseViewProjection;        // screen position -> world position
uniform vec3 uCameraPosition;
uniform vec3 uSunDirection;
uniform vec3 uLitColor;                     // linear HDR
uniform vec3 uShadowColor;
uniform float uTime;
uniform float uCover;                       // 0 = some clouds, 0.35 = no gap between them
uniform vec4 uHorizon;                      // color of the sky at the horizon, a = how much of it
uniform vec4 uFlash;                        // lightning behind the clouds: direction and strength

in vec2 uv;
out vec4 outColor;

const float Height = 1200.0;                // of the layer, in meters

// a rotation: every size of noise is turned, otherwise the straight lines of the grid would become visible
const mat2 Turn = mat2(0.80, 0.60, -0.60, 0.80);

float random(vec2 p)
{
    vec3 q = fract(p.xyx * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

float noise(vec2 p)
{
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(random(i), random(i + vec2(1, 0)), f.x), mix(random(i + vec2(0, 1)), random(i + vec2(1, 1)), f.x), f.y);
}

// How thick is the cloud at this place of the layer? 0 = clear sky, about 1 = thick
float cloud(vec2 p)
{
    p = Turn * (p + uTime * vec2(9.0, 3.0)) / 900.0 + 5.3;      // the wind, in meters per second
    float sum = 0.0, size = 0.56;
    for (int i = 0; i < 4; i++)
    {
        sum += noise(p) * size;
        p = Turn * p * 2.4 + 1.7;
        size *= 0.45;
    }
    return max(sum - 0.50 + uCover, 0.0) * 3.2;
}

void main()
{
    bool isSky = texture(gColor, uv).a == 0.0;
    if (isSky == (uShadowsOnGround > 0.5)) discard;
    vec2 toSun = uSunDirection.xz / uSunDirection.y;
    if (!isSky)
    {
        // from the ground towards the sun: which place of the layer is in between?
        vec3 ground = texture(gPosition, uv).xyz;
        float thickness = cloud(ground.xz + toSun * (Height - ground.y));
        // some light always comes from the sky, therefore the shadow is not black
        outColor = vec4(uShadowColor * 0.03, 0.62 * smoothstep(0.0, 0.5, thickness));
        return;
    }

    vec4 far = vec4(uv * 2.0 - 1.0, 1.0, 1.0) * uInverseViewProjection;
    vec3 direction = normalize(far.xyz / far.w - uCameraPosition);

    // the sky at the horizon
    float horizon = uHorizon.a * (1.0 - smoothstep(0.0, 0.40, direction.y));
    vec3 horizonColor = uHorizon.rgb;

    vec2 place = uCameraPosition.xz + direction.xz / direction.y * (Height - uCameraPosition.y);
    float thickness = direction.y < 0.03 ? 0.0 : cloud(place);

    // Thick places are gray below. Where the cloud becomes thinner towards the sun, its side is lit.
    float slope = thickness - cloud(place + normalize(toSun) * 130.0);
    float sun = clamp(1.0 - 0.75 * thickness + 0.9 * slope, 0.0, 1.0);
    // distant clouds fade into the sky
    float haze = smoothstep(0.05, 0.16, direction.y);
    float covered = smoothstep(0.0, 0.22, thickness) * haze;
    vec3 color = mix(uShadowColor, uLitColor, sun);

    // Lightning shines through the clouds, most of all where it strikes. Thick places stay darker.
    float near = pow(max(dot(direction, uFlash.xyz), 0.0), 10.0);
    vec3 flash = vec3(0.16, 0.20, 0.36) * uFlash.w * (0.25 + 1.0 * near);
    color += flash * (1.3 - 0.8 * min(thickness, 1.0));
    horizonColor += flash * 0.6;

    // the clouds are in front of the horizon
    float alpha = 1.0 - (1.0 - covered) * (1.0 - horizon);
    if (alpha <= 0.0) discard;
    outColor = vec4((color * covered + horizonColor * horizon * (1.0 - covered)) / alpha, alpha);
}
