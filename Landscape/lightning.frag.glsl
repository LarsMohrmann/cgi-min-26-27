#version 330 core

// A flash of lightning in the sky: a line from the clouds down behind the mountains. Noise moves it sideways, large bends
// and small ones. How bright a pixel is depends on its distance to the line. Added to the image.
uniform sampler2D gColor;                   // alpha 0 = no geometry (sky)
uniform mat4 uInverseViewProjection;        // screen position -> world position
uniform vec3 uCameraPosition;
uniform float uAngle;                       // direction, 0 = north
uniform float uStrength;
uniform float uSeed;                        // every stroke looks different

in vec2 uv;
out vec4 outColor;

const float Top = 0.46;                     // height in the sky where the line begins

float random(float x) { return fract(sin(x * 78.233 + uSeed * 3.7) * 43758.5453); }

float noise(float x)
{
    float i = floor(x), f = fract(x);
    return mix(random(i), random(i + 1.0), f) - 0.5;    // not smooth: lightning has corners
}

// how far the line is moved sideways at this height
float bend(float height) { return 0.16 * noise(height * 9.0) + 0.05 * noise(height * 31.0 + 50.0); }

float line(float distance, float width) { return smoothstep(width, 0.3 * width, distance) + 0.10 * exp(-distance / (7.0 * width)); }

void main()
{
    if (texture(gColor, uv).a > 0.0) discard;
    vec4 far = vec4(uv * 2.0 - 1.0, 1.0, 1.0) * uInverseViewProjection;
    vec3 direction = normalize(far.xyz / far.w - uCameraPosition);
    float height = direction.y;
    float side = atan(direction.x, -direction.z) - uAngle;
    side = mod(side + 3.14159, 6.28318) - 3.14159;
    if (height > Top || abs(side) > 0.6) discard;

    float light = line(abs(side - bend(height)), 0.0085);
    for (int i = 0; i < 4; i++)
    {
        // branches leave the main line, run to one side and end
        float from = Top * (0.9 - 0.17 * float(i)) , below = from - height, len = 0.10 + 0.10 * random(float(i) + 20.0);
        if (below < 0.0 || below > len) continue;
        float outward = (random(float(i) + 30.0) < 0.5 ? -1.0 : 1.0) * (0.5 + 0.5 * random(float(i) + 40.0));
        float place = bend(from) + outward * below + 0.5 * (bend(height + 7.0 * float(i + 1)) - bend(from + 7.0 * float(i + 1)));
        light += 0.6 * (1.0 - below / len) * line(abs(side - place), 0.005);
    }
    light *= smoothstep(Top, Top - 0.06, height);       // begins inside of the cloud
    outColor = vec4(vec3(0.75, 0.82, 1.0) * light * uStrength * 5.0, 1.0);
}
