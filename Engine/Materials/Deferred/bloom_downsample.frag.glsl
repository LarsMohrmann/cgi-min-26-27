#version 330 core

// Bloom, step 2: the image is made smaller step by step (1/2, 1/4, 1/8, ...). Each step reads 13 values
// around the pixel of the larger image; the smaller the step, the larger the area one pixel stands for.
// (Jorge Jimenez, "Next Generation Post Processing in Call of Duty: Advanced Warfare", 2014)
uniform sampler2D uTexture;      // the next larger step
uniform vec2 uTexelSize;         // 1 / size of uTexture
uniform float uKarisAverage;     // 1 = first step: bright single pixels count less (no flickering)

in vec2 uv;
out vec4 outColor;

float luma(vec3 c)
{
    return dot(c, vec3(0.2126, 0.7152, 0.0722));
}

// average of a group of four values; with the Karis average bright groups get a smaller weight
vec3 group(vec3 p, vec3 q, vec3 r, vec3 s, out float weight)
{
    vec3 average = (p + q + r + s) * 0.25;
    weight = uKarisAverage > 0.5 ? 1.0 / (1.0 + luma(average)) : 1.0;
    return average;
}

void main()
{
    vec2 t = uTexelSize;
    // 13 samples:  a . b . c
    //              . j . k .
    //              d . e . f
    //              . l . m .
    //              g . h . i
    vec3 a = texture(uTexture, uv + t * vec2(-2.0,  2.0)).rgb;
    vec3 b = texture(uTexture, uv + t * vec2( 0.0,  2.0)).rgb;
    vec3 c = texture(uTexture, uv + t * vec2( 2.0,  2.0)).rgb;
    vec3 d = texture(uTexture, uv + t * vec2(-2.0,  0.0)).rgb;
    vec3 e = texture(uTexture, uv).rgb;
    vec3 f = texture(uTexture, uv + t * vec2( 2.0,  0.0)).rgb;
    vec3 g = texture(uTexture, uv + t * vec2(-2.0, -2.0)).rgb;
    vec3 h = texture(uTexture, uv + t * vec2( 0.0, -2.0)).rgb;
    vec3 i = texture(uTexture, uv + t * vec2( 2.0, -2.0)).rgb;
    vec3 j = texture(uTexture, uv + t * vec2(-1.0,  1.0)).rgb;
    vec3 k = texture(uTexture, uv + t * vec2( 1.0,  1.0)).rgb;
    vec3 l = texture(uTexture, uv + t * vec2(-1.0, -1.0)).rgb;
    vec3 m = texture(uTexture, uv + t * vec2( 1.0, -1.0)).rgb;

    // five overlapping groups of four: the inner one counts half, the four outer ones 1/8 each
    float w0, w1, w2, w3, w4;
    vec3 g0 = group(a, b, d, e, w0);
    vec3 g1 = group(b, c, e, f, w1);
    vec3 g2 = group(d, e, g, h, w2);
    vec3 g3 = group(e, f, h, i, w3);
    vec3 g4 = group(j, k, l, m, w4);
    w0 *= 0.125; w1 *= 0.125; w2 *= 0.125; w3 *= 0.125; w4 *= 0.5;

    vec3 color = (g0 * w0 + g1 * w1 + g2 * w2 + g3 * w3 + g4 * w4) / (w0 + w1 + w2 + w3 + w4);
    outColor = vec4(color, 1.0);
}
