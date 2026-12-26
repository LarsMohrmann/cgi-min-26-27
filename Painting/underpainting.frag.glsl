#version 330 core

// Below the brush strokes: thin paint in the colors of the image, a little darker, as painters begin a picture.
uniform sampler2D uImage;       // simplified by the Kuwahara filter

in vec2 uv;
out vec4 outColor;              // rgb = color, a = height of the paint

void main()
{
    outColor = vec4(texture(uImage, uv).rgb * 0.94, 0.12);
}
