#version 330 core

// Gaussian blur in one direction; two passes (horizontal, vertical) blur in both.
uniform sampler2D uTexture;
uniform vec2 uStep;         // one texel in the direction of the blur
uniform float uSigma;       // width of the blur in texels

in vec2 uv;
out vec4 outColor;

void main()
{
    int radius = int(ceil(uSigma * 2.0));
    vec4 sum = vec4(0.0);
    float weights = 0.0;
    for (int i = -radius; i <= radius; i++)
    {
        float weight = exp(-float(i * i) / (2.0 * uSigma * uSigma));
        sum += texture(uTexture, uv + uStep * float(i)) * weight;
        weights += weight;
    }
    outColor = sum / weights;
}
