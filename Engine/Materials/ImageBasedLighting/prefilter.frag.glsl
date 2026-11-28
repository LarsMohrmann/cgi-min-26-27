#version 330 core

// Step 3: specular part. For one roughness (one mip level) the environment is blurred the way the
// GGX distribution spreads the reflection. Only the most important directions are sampled
// ("importance sampling"), far fewer than for the irradiance.
uniform samplerCube uEnvironment;
uniform int uFace;
uniform float uRoughness;
uniform float uSourceSize;    // edge length of the environment cube map (mip level 0)

in vec2 uv;
out vec4 outColor;

const float PI = 3.14159265359;
const uint SAMPLE_COUNT = 256u;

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

// the same normal distribution function as in the light pass
float DistributionGGX(vec3 N, vec3 H, float roughness)
{
    float a = roughness * roughness;
    float a2 = a * a;
    float NdotH = max(dot(N, H), 0.0);
    float denom = NdotH * NdotH * (a2 - 1.0) + 1.0;
    return a2 / (PI * denom * denom);
}

// Hammersley sequence: well distributed 2D points (i / n, bit-reversed i)
vec2 hammersley(uint i, uint n)
{
    uint bits = i;
    bits = (bits << 16u) | (bits >> 16u);
    bits = ((bits & 0x55555555u) << 1u) | ((bits & 0xAAAAAAAAu) >> 1u);
    bits = ((bits & 0x33333333u) << 2u) | ((bits & 0xCCCCCCCCu) >> 2u);
    bits = ((bits & 0x0F0F0F0Fu) << 4u) | ((bits & 0xF0F0F0F0u) >> 4u);
    bits = ((bits & 0x00FF00FFu) << 8u) | ((bits & 0xFF00FF00u) >> 8u);
    return vec2(float(i) / float(n), float(bits) * 2.3283064365386963e-10);
}

// a halfway vector H around N, distributed like the GGX distribution of this roughness
vec3 importanceSampleGGX(vec2 xi, vec3 N, float roughness)
{
    float a = roughness * roughness;
    float phi = 2.0 * PI * xi.x;
    float cosTheta = sqrt((1.0 - xi.y) / (1.0 + (a * a - 1.0) * xi.y));
    float sinTheta = sqrt(1.0 - cosTheta * cosTheta);
    vec3 H = vec3(cos(phi) * sinTheta, sin(phi) * sinTheta, cosTheta);

    vec3 up = abs(N.z) < 0.999 ? vec3(0.0, 0.0, 1.0) : vec3(1.0, 0.0, 0.0);
    vec3 tangent = normalize(cross(up, N));
    vec3 bitangent = cross(N, tangent);
    return normalize(tangent * H.x + bitangent * H.y + N * H.z);
}

void main()
{
    // simplification: view direction = reflection direction = normal
    vec3 N = cubeDirection(uFace, uv);
    vec3 V = N;

    if (uRoughness == 0.0)
    {
        outColor = vec4(textureLod(uEnvironment, N, 0.0).rgb, 1.0);
        return;
    }

    vec3 color = vec3(0.0);
    float totalWeight = 0.0;
    for (uint i = 0u; i < SAMPLE_COUNT; i++)
    {
        vec3 H = importanceSampleGGX(hammersley(i, SAMPLE_COUNT), N, uRoughness);
        vec3 L = normalize(2.0 * dot(V, H) * H - V);
        float NdotL = max(dot(N, L), 0.0);
        if (NdotL > 0.0)
        {
            // "filtered importance sampling": a direction that stands for a large solid angle reads
            // from a smaller mip level of the environment - fewer samples, no bright dots
            float NdotH = max(dot(N, H), 0.0);
            float HdotV = max(dot(H, V), 0.0);
            float pdf = DistributionGGX(N, H, uRoughness) * NdotH / (4.0 * HdotV) + 0.0001;
            float solidAngleTexel = 4.0 * PI / (6.0 * uSourceSize * uSourceSize);
            float solidAngleSample = 1.0 / (float(SAMPLE_COUNT) * pdf + 0.0001);
            float lod = 0.5 * log2(solidAngleSample / solidAngleTexel);

            color += textureLod(uEnvironment, L, max(lod, 0.0)).rgb * NdotL;
            totalWeight += NdotL;
        }
    }
    outColor = vec4(color / totalWeight, 1.0);
}
