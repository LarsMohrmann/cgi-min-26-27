#version 330 core

// Bloom, step 3: from the smallest step back up. Each step is enlarged with a 3x3 tent filter and
// added (additive blending) to the next larger step. The result in the largest step contains the
// glow of all sizes: a bright core and a long, soft fringe.
uniform sampler2D uTexture;      // the next smaller step
uniform vec2 uTexelSize;         // 1 / size of uTexture

in vec2 uv;
out vec4 outColor;

void main()
{
    vec2 t = uTexelSize;
    // tent filter:  1 2 1
    //               2 4 2   / 16
    //               1 2 1
    vec3 color = texture(uTexture, uv).rgb * 4.0;
    color += (texture(uTexture, uv + vec2(-t.x, 0.0)).rgb + texture(uTexture, uv + vec2(t.x, 0.0)).rgb +
              texture(uTexture, uv + vec2(0.0, -t.y)).rgb + texture(uTexture, uv + vec2(0.0, t.y)).rgb) * 2.0;
    color += texture(uTexture, uv + vec2(-t.x, -t.y)).rgb + texture(uTexture, uv + vec2(t.x, -t.y)).rgb +
             texture(uTexture, uv + vec2(-t.x,  t.y)).rgb + texture(uTexture, uv + vec2(t.x,  t.y)).rgb;
    outColor = vec4(color / 16.0, 1.0);
}
