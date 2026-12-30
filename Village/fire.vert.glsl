#version 330 core

// A fire out of particles. Every particle is a small square that looks at the camera. It is born at the wood, rises, becomes smaller and
// begins again. Nobody has to remember anything: the place of a particle follows from the time and its random numbers.
layout(location = 0) in vec3 localPosition;     // a corner, -1..1
layout(location = 5) in vec4 instance;          // three random numbers

uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProjection;
uniform float uTime;
uniform float uCalm;        // 1 = low flames

out vec3 fragPosition;
out vec2 corner;
flat out float heat;        // 1 = just born, 0 = burnt out
flat out float seed;
flat out float isSpark;

void main()
{
    vec3 chance = instance.xyz;
    isSpark = step(0.88, chance.z);

    float life = mix(0.75, 1.15, chance.y) * mix(1.0, 1.6, isSpark);
    float age = fract(uTime / life + chance.x * 7.0);                   // 0..1
    float cycle = floor(uTime / life + chance.x * 7.0);                // every life is a little different
    float angle = 6.2832 * fract(chance.x * 13.7 + cycle * 0.618), away = sqrt(fract(chance.y * 9.1 + cycle * 0.382));

    // flames lean together above the wood, and the tip moves to and fro
    // Some particles rise much higher than others: together with the frayed edges these are the tongues.
    float height = mix(0.6 + 0.7 * fract(chance.y * 5.3 + cycle * 0.71), 1.9, isSpark) * (1.0 - 0.35 * away) * pow(age, 0.85) * mix(1.0, 0.72, uCalm);
    vec2 side = vec2(cos(angle), sin(angle)) * away * 0.26 * mix(1.0 - 0.75 * age, 1.0 + age, isSpark);
    side += 0.15 * height * vec2(sin(uTime * 4.1 - height * 5.0 + angle * 0.5), cos(uTime * 3.3 - height * 4.0 + angle * 0.5)) + isSpark * 0.15 * age * sin(vec2(9.0, 7.0) * age + chance.xy * 20.0);
    float size = mix(0.125 * smoothstep(0.0, 0.15, age) * (1.0 - 0.75 * age), 0.022 * (1.0 - age * age), isSpark);

    vec4 center = vec4(side.x, height, side.y, 1.0) * uModel;
    size *= length(vec3(uModel[0][0], uModel[1][0], uModel[2][0]));     // the scale of the node
    // the axes of the camera in the world; flames are higher than wide
    fragPosition = center.xyz + mat3(uView) * vec3(localPosition.x * size, localPosition.y * size * mix(2.1, 1.0, isSpark), 0.0);
    corner = localPosition.xy;
    heat = 1.0 - age;
    seed = chance.x * 17.0 + cycle;
    gl_Position = vec4(fragPosition, 1.0) * uView * uProjection;
}
