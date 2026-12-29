#version 330 core

// Random patterns that stick to the surfaces of the world: the base for brush hairs, wobbly edges and pigment.
// A pattern fixed to the screen would swim over the objects as soon as the camera moves ("shower door effect").
// Here the noise is calculated from the world position, so it moves with the surface. Its size follows the
// distance: near and far, a brush stroke covers the same number of pixels, as on a real canvas.
// The eye can follow a pattern only up to a certain speed. The road below a fast car moves by many strokes per
// frame, there the pattern would only flicker: it is faded out.
uniform sampler2D gPosition;
uniform sampler2D gNormal;
uniform sampler2D gColor;               // alpha 0 = no geometry (sky)

uniform vec3 uCameraPosition;
uniform mat4 uInverseViewProjection;    // screen position -> world position, for the sky
uniform mat4 uPreviousViewProjection;   // of the last frame: where was this point on the screen?
uniform vec2 uScreenSize;
uniform float uPixelSize;               // size of a pixel at a distance of 1 meter
uniform float uMediumSize;              // width of a brush stroke or a wobble in pixels

// Moving objects carry their pattern with them: inside these boxes the position is measured from the object.
const int MaxObjects = 16;
uniform int uObjectCount;
uniform mat4 uObjectInverse[MaxObjects];    // world -> object, scaled so that the box reaches from -1 to 1
uniform vec3 uObjectSize[MaxObjects];       // half the size of the box in meters

in vec2 uv;
out vec4 outNoise;      // r = brush hairs (fine), g, b = strokes or wobble (medium), a = pigment (large), all 0..1

// four random values 0..1 for a point of the grid
vec4 random(ivec3 p)
{
    uvec3 q = uvec3(p) * uvec3(1597334673u, 3812015801u, 2798796415u);
    uint n = (q.x ^ q.y ^ q.z) * 1597334673u;
    n = (n ^ (n >> 15)) * 2246822519u;
    n ^= n >> 13;
    return vec4(n & 255u, (n >> 8) & 255u, (n >> 16) & 255u, n >> 24) / 255.0;
}

// value noise: random values at the grid points, smooth in between
vec4 noise(vec3 p)
{
    ivec3 i = ivec3(floor(p));
    vec3 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    vec4 bottom = mix(mix(random(i), random(i + ivec3(1, 0, 0)), f.x),
                      mix(random(i + ivec3(0, 1, 0)), random(i + ivec3(1, 1, 0)), f.x), f.y);
    vec4 top = mix(mix(random(i + ivec3(0, 0, 1)), random(i + ivec3(1, 0, 1)), f.x),
                   mix(random(i + ivec3(0, 1, 1)), random(i + ivec3(1, 1, 1)), f.x), f.y);
    return mix(bottom, top, f.z);
}

// Noise with cells of about 'size' meters. The size may only change in steps (powers of 2), otherwise the
// pattern would flow while the distance changes; between two steps, one fades into the other. Every step has its own place in
// the noise, but the same one from both sides: otherwise there would be hard edges where one step ends and the next begins.
vec4 noiseOfSize(vec3 p, float size)
{
    float level = log2(size);
    float number = floor(level), cell = exp2(number);
    float blend = fract(level);
    vec4 value = mix(noise(p / cell + number * 17.0), noise(p / (cell * 2.0) + (number + 1.0) * 17.0), blend) - 0.5;
    // the mean of two random values varies less than one value alone: bring back the contrast
    return clamp(value / sqrt(blend * blend + (1.0 - blend) * (1.0 - blend)) + 0.5, 0.0, 1.0);
}

void main()
{
    vec3 position;      // where the pattern is read
    float pixel;        // how many meters of the surface a pixel covers
    vec3 worldPosition; // to find the point in the last frame
    bool isMoving = false;
    if (texture(gColor, uv).a == 0.0)
    {
        // the sky is a sphere around the camera
        vec4 farPoint = vec4(uv * 2.0 - 1.0, 1.0, 1.0) * uInverseViewProjection;
        position = normalize(farPoint.xyz / farPoint.w - uCameraPosition);
        pixel = uPixelSize;
        worldPosition = uCameraPosition + position * 1000.0;
    }
    else
    {
        position = worldPosition = texture(gPosition, uv).xyz;
        vec3 toCamera = uCameraPosition - position;
        float distance = length(toCamera);
        // seen at a flat angle, a pixel covers more of the surface
        float facing = max(abs(dot(texture(gNormal, uv).xyz, toCamera / distance)), 0.06);
        pixel = uPixelSize * distance / sqrt(facing);

        for (int i = 0; i < uObjectCount; i++)
        {
            vec3 local = (vec4(position, 1.0) * uObjectInverse[i]).xyz;
            if (all(lessThan(abs(local), vec3(1.0))))
            {
                position = local * uObjectSize[i] + float(i) * 31.0;
                isMoving = true;
                break;
            }
        }
    }

    // Movement since the last frame in pixels. Objects that move themselves are left out: mostly the camera
    // follows them, so they are almost still on the screen.
    vec4 previous = vec4(worldPosition, 1.0) * uPreviousViewProjection;
    float movement = isMoving ? 0.0 : length((previous.xy / max(previous.w, 0.01) * 0.5 + 0.5 - uv) * uScreenSize);
    float strength = 1.0 - smoothstep(8.0, 50.0, movement * 1080.0 / uScreenSize.y);

    vec4 medium = noiseOfSize(position, pixel * uMediumSize);
    vec4 large = noiseOfSize(position + 5.0, pixel * 110.0);
    outNoise.r = noiseOfSize(position, pixel * 2.6).r;
    outNoise.gb = medium.rg;
    outNoise.a = clamp(large.r * 0.65 + medium.b * 0.35, 0.0, 1.0);
    outNoise = mix(vec4(0.5), outNoise, strength);
}
