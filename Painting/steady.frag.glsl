#version 330 core

// Calms the image before it is painted: every stroke takes its color and its direction from the image, and in the
// image small things (leaves, stones) change a little with every movement of the camera. So we find the same point of
// the world in the last frame and mix both. As the result is used again in the next frame, this is an average over
// many frames. Only the image below the strokes is averaged, never the strokes: they stay sharp.
uniform sampler2D uImage;
uniform sampler2D uHistory;             // result of the last frame: rgb = color, a = distance in front of the camera
uniform sampler2D gPosition;
uniform sampler2D gColor;               // alpha 0 = no geometry (sky)

uniform vec3 uCameraPosition;
uniform mat4 uViewProjection;
uniform mat4 uInverseViewProjection;
uniform mat4 uPreviousViewProjection;
uniform float uAmount;                  // part of the last frame, 0 = none

// moving objects (see painting_noise) were at another place in the last frame: they are not mixed
const int MaxObjects = 16;
uniform int uObjectCount;
uniform mat4 uObjectInverse[MaxObjects];

in vec2 uv;
out vec4 outColor;

void main()
{
    vec3 color = texture(uImage, uv).rgb;
    float amount = uAmount;

    vec3 position = texture(gPosition, uv).xyz;
    if (texture(gColor, uv).a == 0.0)
    {
        vec4 farPoint = vec4(uv * 2.0 - 1.0, 1.0, 1.0) * uInverseViewProjection;
        position = uCameraPosition + normalize(farPoint.xyz / farPoint.w - uCameraPosition) * 10000.0;
    }
    for (int i = 0; i < uObjectCount; i++)
        if (all(lessThan(abs((vec4(position, 1.0) * uObjectInverse[i]).xyz), vec3(1.0)))) amount = 0.0;

    vec4 previous = vec4(position, 1.0) * uPreviousViewProjection;
    vec2 place = previous.xy / max(previous.w, 0.01) * 0.5 + 0.5;
    if (previous.w <= 0.01 || any(lessThan(place, vec2(0.0))) || any(greaterThan(place, vec2(1.0)))) amount = 0.0;

    // Something else was there: another distance, or a clearly different color (people, fire)
    vec4 history = texture(uHistory, place);
    amount *= 1.0 - smoothstep(0.03, 0.08, abs(history.a / previous.w - 1.0));
    amount *= 1.0 - smoothstep(0.15, 0.40, distance(history.rgb, color));

    outColor = vec4(mix(color, history.rgb, amount), (vec4(position, 1.0) * uViewProjection).w);
}
