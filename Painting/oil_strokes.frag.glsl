#version 330 core

// Oil, step 1: the brush strokes. From every pixel we walk along the direction of the brush and average what we
// meet ("line integral convolution"). Out of fine noise come long thin lines, the traces of the brush hairs;
// out of coarser noise come broad strokes. The colors are not averaged, that would only blur them: every hair
// carries the color from a little further ahead or behind, so the ends of the color areas are frayed.
uniform sampler2D uImage;       // simplified by the Kuwahara filter
uniform sampler2D uTensor;
uniform sampler2D uNoise;
uniform vec2 uTexelSize;
uniform float uStrokeLength;    // half the length in pixels

in vec2 uv;
out vec4 outColor;              // rgb = color, a = height of the paint

const int Steps = 14;           // in each of the two directions

vec2 brushDirection(vec2 position)
{
    vec3 g = texture(uTensor, position).xyz;
    float across = 0.5 * atan(2.0 * g.y, g.x - g.z);
    return vec2(-sin(across), cos(across));
}

void main()
{
    vec4 noise = texture(uNoise, uv);
    vec2 start = brushDirection(uv);

    float hairs = noise.r, strokes = noise.g, weights = 1.0;
    float stepLength = uStrokeLength / float(Steps);

    for (int side = -1; side <= 1; side += 2)
    {
        vec2 position = uv;
        vec2 direction = start * float(side);
        for (int i = 1; i <= Steps; i++)
        {
            position += direction * stepLength * uTexelSize;
            vec2 next = brushDirection(position);
            direction = dot(next, direction) < 0.0 ? -next : next;      // the tensor knows no forwards and backwards

            float weight = 1.0 - float(i) / float(Steps + 1);
            vec4 n = texture(uNoise, position);
            hairs += n.r * weight;
            strokes += n.g * weight;
            weights += weight;
        }
    }
    // an average of many random values is always close to 0.5: increase the contrast again
    hairs = clamp((hairs / weights - 0.5) * 3.2 + 0.5, 0.0, 1.0);
    strokes = clamp((strokes / weights - 0.5) * 3.0 + 0.5, 0.0, 1.0);

    float ahead = (hairs - 0.5) * 0.22 + (strokes - 0.5) * 0.16;
    vec3 color = texture(uImage, uv + start * ahead * uStrokeLength * uTexelSize).rgb;

    // every stroke is mixed a little differently: brighter or darker, warmer or colder
    float tone = strokes - 0.5;
    color *= 1.0 + tone * 0.20 + (hairs - 0.5) * 0.12;
    color *= 1.0 + vec3(0.10, 0.0, -0.08) * (noise.a - 0.5);
    // strong pigments
    float gray = dot(color, vec3(0.299, 0.587, 0.114));
    color = mix(vec3(gray), color, 1.22);

    // bright paint is put on thicker than dark paint, as the old masters did
    float height = hairs * 0.45 + strokes * 0.55;
    outColor = vec4(clamp(color, 0.0, 1.0), height * (0.55 + 0.45 * gray));
}
