#version 330 core

// The air between the camera and everything else. Dust and moisture shine when one looks towards the sun: there the haze has
// the color of the sun, on the other side it is cool. Low above the river and the meadows it is denser.
uniform sampler2D gColor;                   // alpha 0 = no geometry (sky)
uniform sampler2D gPosition;                // in the world
uniform mat4 uInverseViewProjection;        // screen position -> world position
uniform vec3 uCameraPosition;
uniform vec3 uSunDirection;
uniform vec3 uSunInImage;                   // 0 = the image of the sky has its sun at the right place
uniform float uIsBehindClouds;              // 1 = only the color of the clear sky, before the clouds are drawn
uniform vec4 uSkyColor;                     // a = how much of the sky it replaces
uniform vec3 uHazeColor;
uniform vec3 uGlowColor;                    // towards the sun
uniform float uDensity;                     // per meter

in vec2 uv;
out vec4 outColor;

void main()
{
    bool isSky = texture(gColor, uv).a == 0.0;
    vec4 far = vec4(uv * 2.0 - 1.0, 1.0, 1.0) * uInverseViewProjection;
    vec3 direction = normalize(far.xyz / far.w - uCameraPosition);
    float toSun = max(dot(direction, uSunDirection), 0.0);      // 1 = exactly in the direction of the sun

    if (uIsBehindClouds > 0.5)
    {
        // the sky around the sun and at the horizon keeps its own colors
        if (!isSky) discard;
        float replaced = uSkyColor.a * smoothstep(0.0, 0.25, direction.y);
        if (uSunInImage == vec3(0.0)) replaced *= 1.0 - 0.9 * pow(toSun, 24.0);
        else replaced = mix(replaced, 1.0, smoothstep(0.93, 0.99, dot(direction, uSunInImage)));
        // the new sun, about as large as the one in the image
        float disc = uSunInImage == vec3(0.0) ? 0.0 : smoothstep(0.9990, 0.9994, toSun);
        outColor = vec4(mix(uSkyColor.rgb, uGlowColor * 14.0, disc), max(replaced, disc));
        return;
    }
    if (isSky)
    {
        // a wide glow around the sun, also in front of the clouds
        outColor = vec4(uGlowColor, 0.30 * pow(toSun, 7.0) + 0.25 * pow(toSun, 60.0));
        return;
    }
    vec3 position = texture(gPosition, uv).xyz;
    float distance = length(position - uCameraPosition);
    float low = 1.0 + 1.5 * exp(-max(position.y, 0.0) / 6.0);
    // seen from high above most of the way is through clear air
    low /= 1.0 + max(uCameraPosition.y - 10.0, 0.0) / 50.0;
    // looking towards the sun the haze also seems to be denser
    float glow = pow(toSun, 3.0);
    outColor = vec4(mix(uHazeColor, uGlowColor, glow), 0.75 * (1.0 - exp(-distance * uDensity * low * (1.0 + glow))));
}
