#version 330 core

in vec2 uv;
in vec4 vertexColor;
out vec4 outColor;

// the font atlas stores a distance per texel instead of a color (signed distance field):
// 0.5 = exactly on the outline of the letter, more = inside, less = outside
uniform sampler2D uFontAtlas;

// outline around the letters, in distance units (0 = none, up to about 0.4)
uniform float uOutlineWidth;
uniform vec4 uOutlineColor;

// makes the edge blurry, e.g. for a soft shadow (0 = sharp)
uniform float uSoftness;

void main()
{
    float distance = texture(uFontAtlas, uv).r;

    // How much does the distance change from one screen pixel to the next? The edge is that wide,
    // so the letters stay sharp (and smooth) at every size.
    float edge = 0.7 * fwidth(distance);

    // inside the letter: 1, outside: 0, smooth transition at the edge
    float fill = smoothstep(0.5 - edge - uSoftness, 0.5 + edge, distance);

    // the outline is the same test, only further outside
    float outline = smoothstep(0.5 - uOutlineWidth - edge - uSoftness, 0.5 - uOutlineWidth + edge, distance);

    // share of the letter in the visible part (1 without outline)
    float fillShare = fill / max(outline, 0.0001);

    vec4 color = mix(uOutlineColor, vertexColor, fillShare);
    outColor = vec4(color.rgb, color.a * outline);
}
