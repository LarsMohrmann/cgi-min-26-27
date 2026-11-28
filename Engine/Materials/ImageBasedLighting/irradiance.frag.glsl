#version 330 core

// Step 2: diffuse irradiance. For every direction N the light of the whole hemisphere around N is
// added up, weighted with cos(theta) - the integral of the reflectance equation as a Riemann sum.
uniform samplerCube uEnvironment;
uniform int uFace;
uniform float uSourceLod;     // a smaller mip level of the environment is enough (and avoids noise)

in vec2 uv;
out vec4 outColor;

const float PI = 3.14159265359;

// The direction from the center of the cube through the pixel uv (0..1) of cube map side face
// (0 = +X, 1 = -X, 2 = +Y, 3 = -Y, 4 = +Z, 5 = -Z), as OpenGL defines the sides.
vec3 cubeDirection(int face, vec2 uv)
{
    vec2 st = uv * 2.0 - 1.0;
    vec3 direction;
    if (face == 0)      direction = vec3( 1.0, -st.y, -st.x);
    else if (face == 1) direction = vec3(-1.0, -st.y,  st.x);
    else if (face == 2) direction = vec3( st.x,  1.0,  st.y);
    else if (face == 3) direction = vec3( st.x, -1.0, -st.y);
    else if (face == 4) direction = vec3( st.x, -st.y,  1.0);
    else                direction = vec3(-st.x, -st.y, -1.0);
    return normalize(direction);
}

void main()
{
    vec3 N = cubeDirection(uFace, uv);

    // tangent space around N
    vec3 up = abs(N.y) < 0.999 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
    vec3 right = normalize(cross(up, N));
    up = cross(N, right);

    vec3 irradiance = vec3(0.0);
    float sampleCount = 0.0;
    float sampleDelta = 0.025;
    for (float phi = 0.0; phi < 2.0 * PI; phi += sampleDelta)
    {
        for (float theta = 0.0; theta < 0.5 * PI; theta += sampleDelta)
        {
            // spherical coordinates -> direction in tangent space -> direction in world space
            vec3 tangentSample = vec3(sin(theta) * cos(phi), sin(theta) * sin(phi), cos(theta));
            vec3 sampleDirection = tangentSample.x * right + tangentSample.y * up + tangentSample.z * N;

            // cos(theta): light from the side counts less; sin(theta): rings near the pole are smaller
            irradiance += textureLod(uEnvironment, sampleDirection, uSourceLod).rgb * cos(theta) * sin(theta);
            sampleCount++;
        }
    }

    // * PI: then the light pass can use irradiance * albedo (the 1 / PI of Lambert is already in it)
    irradiance = PI * irradiance / sampleCount;
    outColor = vec4(irradiance, 1.0);
}
