#version 330 core

// FXAA (fast approximate anti-aliasing): a post processing effect on the finished image.
// Edges are found by differences in brightness (luma); along an edge the pixel is blurred.
uniform sampler2D uTexture;     // the finished image (after tone mapping and gamma)
uniform vec2 uTexelSize;        // 1 / screen size

in vec2 uv;
out vec4 outColor;

#define FXAA_REDUCE_MIN (1.0 / 128.0)
#define FXAA_REDUCE_MUL (1.0 / 8.0)
#define FXAA_SPAN_MAX 8.0

void main()
{
    // the pixel and its four diagonal neighbors
    vec3 rgbNW = texture(uTexture, uv + vec2(-1.0, -1.0) * uTexelSize).rgb;
    vec3 rgbNE = texture(uTexture, uv + vec2( 1.0, -1.0) * uTexelSize).rgb;
    vec3 rgbSW = texture(uTexture, uv + vec2(-1.0,  1.0) * uTexelSize).rgb;
    vec3 rgbSE = texture(uTexture, uv + vec2( 1.0,  1.0) * uTexelSize).rgb;
    vec3 rgbM  = texture(uTexture, uv).rgb;

    // brightness (luma) of the five pixels
    vec3 luma = vec3(0.299, 0.587, 0.114);
    float lumaNW = dot(rgbNW, luma);
    float lumaNE = dot(rgbNE, luma);
    float lumaSW = dot(rgbSW, luma);
    float lumaSE = dot(rgbSE, luma);
    float lumaM  = dot(rgbM,  luma);

    float lumaMin = min(lumaM, min(min(lumaNW, lumaNE), min(lumaSW, lumaSE)));
    float lumaMax = max(lumaM, max(max(lumaNW, lumaNE), max(lumaSW, lumaSE)));

    // direction of the edge: perpendicular to the change in brightness
    vec2 dir;
    dir.x = -((lumaNW + lumaNE) - (lumaSW + lumaSE));
    dir.y =  ((lumaNW + lumaSW) - (lumaNE + lumaSE));

    float dirReduce = max((lumaNW + lumaNE + lumaSW + lumaSE) * (0.25 * FXAA_REDUCE_MUL), FXAA_REDUCE_MIN);
    float rcpDirMin = 1.0 / (min(abs(dir.x), abs(dir.y)) + dirReduce);
    dir = clamp(dir * rcpDirMin, vec2(-FXAA_SPAN_MAX), vec2(FXAA_SPAN_MAX)) * uTexelSize;

    // two samples close to the pixel along the edge ...
    vec3 rgbA = 0.5 * (texture(uTexture, uv + dir * (1.0 / 3.0 - 0.5)).rgb +
                       texture(uTexture, uv + dir * (2.0 / 3.0 - 0.5)).rgb);
    // ... and two more further away
    vec3 rgbB = rgbA * 0.5 + 0.25 * (texture(uTexture, uv + dir * -0.5).rgb +
                                     texture(uTexture, uv + dir *  0.5).rgb);

    // if the wider blur leaves the brightness range of the neighbors, it went across the edge: use the narrow one
    float lumaB = dot(rgbB, luma);
    if (lumaB < lumaMin || lumaB > lumaMax)
        outColor = vec4(rgbA, 1.0);
    else
        outColor = vec4(rgbB, 1.0);
}
