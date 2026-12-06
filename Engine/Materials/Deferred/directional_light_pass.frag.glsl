#version 330 core

// the G-buffer textures
uniform sampler2D gColor;       // albedo (sRGB, as in the texture), alpha 0 = no geometry
uniform sampler2D gNormal;
uniform sampler2D gPosition;
uniform sampler2D gMaterial;    // metalness in r, roughness in g, ambient occlusion in b, receives shadows in a

// shadows (CascadedShadowMap); uCascadeCount = 0: no shadows
uniform sampler2DArrayShadow uShadowMap;   // one depth texture per cascade
uniform int uCascadeCount;
uniform mat4 uCascadeViewProjection[4];    // world position -> light view of each cascade
uniform float uCascadeSplits[4];           // where each cascade ends (distance along the view direction)
uniform float uCascadeTexelSize[4];        // size of one shadow map texel in world units
uniform float uShadowTexelSize;            // 1 / resolution of the shadow map
uniform float uNormalOffset;               // in texels, against shadow acne
uniform vec3 uCameraForward;

// set by the renderer: camera position and the directional light
uniform vec3 uCameraPosition;
uniform vec3 uLightDirection;       // from the surface towards the light
uniform vec3 uLightAmbientColor;
uniform vec3 uLightDiffuseColor;    // the color of the light ("radiance"), may be greater than 1

in vec2 uv;
out vec4 outColor;

const float PI = 3.14159265359;

// ---- Cook-Torrance BRDF (the same functions are in point_light_pass.frag.glsl) ----

// D: normal distribution function (Trowbridge-Reitz GGX).
// How many microfacets are aligned to the halfway vector H?
float DistributionGGX(vec3 N, vec3 H, float roughness)
{
    float a      = roughness * roughness;   // alpha = roughness^2, so that roughness looks more linear
    float a2     = a * a;
    float NdotH  = max(dot(N, H), 0.0);
    float NdotH2 = NdotH * NdotH;

    float nom   = a2;
    float denom = (NdotH2 * (a2 - 1.0) + 1.0);
    denom       = PI * denom * denom;

    return nom / denom;
}

// G: geometry function (Schlick-GGX) for one direction: microfacets that shadow each other.
float GeometrySchlickGGX(float NdotV, float k)
{
    float nom   = NdotV;
    float denom = NdotV * (1.0 - k) + k;

    return nom / denom;
}

// Smith's method: the view direction (obstruction) and the light direction (shadowing).
float GeometrySmith(vec3 N, vec3 V, vec3 L, float k)
{
    float NdotV = max(dot(N, V), 0.0);
    float NdotL = max(dot(N, L), 0.0);
    float ggx1 = GeometrySchlickGGX(NdotV, k);
    float ggx2 = GeometrySchlickGGX(NdotL, k);

    return ggx1 * ggx2;
}

// F: Fresnel-Schlick. How much light is reflected (instead of refracted) at this angle?
vec3 fresnelSchlick(float cosTheta, vec3 F0)
{
    return F0 + (1.0 - F0) * pow(clamp(1.0 - cosTheta, 0.0, 1.0), 5.0);
}

// The light from direction L that is reflected towards the camera (V), per unit of radiance:
// (kD * albedo / PI + specular) * cos(theta)
vec3 cookTorrance(vec3 N, vec3 V, vec3 L, vec3 albedo, float metalness, float roughness)
{
    vec3 H = normalize(V + L);
    float NdotL = max(dot(N, L), 0.0);
    float NdotV = max(dot(N, V), 0.0);

    // base reflectivity: 0.04 for non-metals (dielectrics), the albedo for metals
    vec3 F0 = vec3(0.04);
    F0 = mix(F0, albedo, metalness);

    float D = DistributionGGX(N, H, roughness);
    float k = (roughness + 1.0) * (roughness + 1.0) / 8.0;     // k for direct lighting
    float G = GeometrySmith(N, V, L, k);
    vec3  F = fresnelSchlick(max(dot(H, V), 0.0), F0);

    // specular part: DFG / (4 * dot(n, v) * dot(n, l)); + 0.0001 avoids a division by zero
    vec3 specular = D * G * F / (4.0 * NdotV * NdotL + 0.0001);

    // energy conservation: the reflected part (kS = F) cannot be refracted;
    // metals absorb the refracted light, they have no diffuse part
    vec3 kS = F;
    vec3 kD = (vec3(1.0) - kS) * (1.0 - metalness);

    // diffuse part: Lambert, divided by PI
    vec3 diffuse = kD * albedo / PI;

    return (diffuse + specular) * NdotL;
}

// 1 = lit, 0 = in shadow (values in between at the edges)
float shadowVisibility(vec3 worldPosition, vec3 N)
{
    if (uCascadeCount == 0) return 1.0;

    // which cascade? the distance along the view direction of the camera
    float depth = dot(worldPosition - uCameraPosition, uCameraForward);
    int cascade = -1;
    for (int i = 0; i < uCascadeCount; i++)
    {
        if (depth < uCascadeSplits[i])
        {
            cascade = i;
            break;
        }
    }
    if (cascade < 0) return 1.0;    // further away than the last cascade: no shadow

    // move the position a little along the normal, so that a surface does not shadow itself ("acne")
    vec3 position = worldPosition + N * uNormalOffset * uCascadeTexelSize[cascade];

    // into the light view of the cascade: -1..1 -> 0..1 (texture coordinate and depth)
    vec4 lightSpace = vec4(position, 1.0) * uCascadeViewProjection[cascade];
    vec3 coord = lightSpace.xyz / lightSpace.w * 0.5 + 0.5;
    if (coord.z > 1.0) return 1.0;

    // PCF: 3 x 3 comparisons around the point, averaged - softer edges. Each texture() already
    // compares with the stored depth (sampler...Shadow) and filters the four neighbors.
    float visibility = 0.0;
    for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
            visibility += texture(uShadowMap, vec4(coord.xy + vec2(x, y) * uShadowTexelSize, float(cascade), coord.z));
    return visibility / 9.0;
}

void main()
{
    // surface color from the G-buffer; alpha 0 = no geometry, the background stays as it is
    vec4 surfaceColor = texture(gColor, uv);
    if (surfaceColor.a == 0.0) discard;

    // textures are stored in sRGB (gamma corrected); the lighting needs linear values
    vec3 albedo = pow(surfaceColor.rgb, vec3(2.2));

    vec3 N = texture(gNormal, uv).rgb;
    vec4 material = texture(gMaterial, uv);
    float metalness = material.r;
    float roughness = max(material.g, 0.05);    // roughness 0 would give an infinitely small highlight

    // view vector is the camera position - the position in world space
    vec3 worldPosition = texture(gPosition, uv).rgb;
    vec3 V = normalize(uCameraPosition - worldPosition);

    // shadow: only for surfaces that receive shadows (material.a), only the direct light is blocked
    float visibility = mix(1.0, shadowVisibility(worldPosition, N), material.a);

    // the directional light has the same radiance everywhere
    vec3 radiance = uLightDiffuseColor;
    vec3 color = cookTorrance(N, V, uLightDirection, albedo, metalness, roughness) * radiance * visibility;

    // very simple ambient light (without image based lighting)
    color += uLightAmbientColor * albedo * material.b;    // b = ambient occlusion

    // linear HDR value, written into the light buffer; tone mapping and gamma come at the end
    outColor = vec4(color, 1.0);
}
