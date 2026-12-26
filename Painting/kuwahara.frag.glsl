#version 330 core

// Anisotropic Kuwahara filter (Kyprianidis et al.): turns an image into areas of paint with sharp edges.
// The surroundings of the pixel are divided into 8 sectors like a cake. Every sector has a mean color and a
// variance; sectors without an edge inside have a small variance and win. So the image is smoothed, but never
// across an edge. "Anisotropic": the cake is stretched along the direction of the brush.
uniform sampler2D uImage;
uniform sampler2D uTensor;      // blurred structure tensor
uniform vec2 uTexelSize;
uniform float uRadius;          // in pixels

in vec2 uv;
out vec4 outColor;              // rgb = color

const float Sharpness = 8.0;

void main()
{
    // The eigenvectors of the tensor are the directions across and along the edges, the eigenvalues say how
    // strong the changes are there.
    vec3 g = texture(uTensor, uv).xyz;
    float root = sqrt((g.x - g.z) * (g.x - g.z) + 4.0 * g.y * g.y);
    float strong = 0.5 * (g.x + g.z + root), weak = 0.5 * (g.x + g.z - root);
    // same angle for +direction and -direction, therefore the half of atan
    float across = 0.5 * atan(2.0 * g.y, g.x - g.z);
    vec2 along = vec2(-sin(across), cos(across));
    float anisotropy = (strong - weak) / max(strong + weak, 1e-7);

    // the ellipse: up to twice as long along the brush, and narrower across
    float stretch = 1.0 + anisotropy;
    float a = uRadius * stretch, b = uRadius / stretch;
    ivec2 size = ivec2(ceil(sqrt(a * a * along * along + b * b * along.yx * along.yx)));

    vec4 mean[8];       // rgb = sum of the colors, a = sum of the weights
    vec3 square[8];
    for (int k = 0; k < 8; k++) { mean[k] = vec4(0.0); square[k] = vec3(0.0); }

    // every second pixel in both directions; the linear filter of the texture reads the ones in between
    // (in small images every pixel). The loops begin at a multiple of the step, so that the pixel itself is included.
    int stride = uRadius < 4.0 ? 1 : 2;
    size = size / stride * stride;
    for (int y = -size.y; y <= size.y; y += stride)
    for (int x = -size.x; x <= size.x; x += stride)
    {
        // position in the ellipse, as if it were a circle with the radius 1
        vec2 offset = vec2(x, y);
        vec2 v = vec2(dot(offset, along) / a, dot(offset, vec2(-along.y, along.x)) / b);
        float distance = dot(v, v);
        if (distance > 1.0) continue;

        vec3 color = texture(uImage, uv + (offset + (stride == 2 ? 0.5 : 0.0)) * uTexelSize).rgb;
        // Weights of the 8 sectors: polynomials that are cheap to calculate and overlap a little
        // (4 sectors, then the same turned by 45 degrees)
        float weights[8];
        float sum = 0.0;
        vec2 p = v * 2.0;
        vec2 t = 0.33 - 3.77 * p * p * 0.25;
        float z;
        z = max(0.0,  p.y + t.x); sum += weights[0] = z * z;
        z = max(0.0, -p.x + t.y); sum += weights[2] = z * z;
        z = max(0.0, -p.y + t.x); sum += weights[4] = z * z;
        z = max(0.0,  p.x + t.y); sum += weights[6] = z * z;
        p = sqrt(0.5) * vec2(p.x - p.y, p.x + p.y);
        t = 0.33 - 3.77 * p * p * 0.25;
        z = max(0.0,  p.y + t.x); sum += weights[1] = z * z;
        z = max(0.0, -p.x + t.y); sum += weights[3] = z * z;
        z = max(0.0, -p.y + t.x); sum += weights[5] = z * z;
        z = max(0.0,  p.x + t.y); sum += weights[7] = z * z;

        float gauss = exp(-3.125 * distance) / max(sum, 1e-5);
        for (int k = 0; k < 8; k++)
        {
            float weight = weights[k] * gauss;
            mean[k] += vec4(color * weight, weight);
            square[k] += color * color * weight;
        }
    }

    // mix the sectors: the smaller the variance, the more it counts
    vec4 result = vec4(0.0);
    for (int k = 0; k < 8; k++)
    {
        if (mean[k].a <= 0.0) continue;
        vec3 color = mean[k].rgb / mean[k].a;
        vec3 variance = abs(square[k] / mean[k].a - color * color);
        float deviation = sqrt(variance.r + variance.g + variance.b);
        float weight = 1.0 / (1.0 + pow(deviation * 60.0, Sharpness));
        result += vec4(color, 1.0) * max(weight, 1e-12);
    }
    outColor = vec4(result.rgb / result.a, 1.0);
}
