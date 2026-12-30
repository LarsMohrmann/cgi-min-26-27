#version 330 core

// the G-buffer textures
uniform sampler2D gColor;       // albedo (sRGB, as in the texture), alpha 0 = no geometry
uniform sampler2D gNormal;
uniform sampler2D gPosition;
uniform sampler2D gMaterial;    // metalness in r, roughness in g, ambient occlusion in b

// screen size in pixels, to calculate the texture coordinate from gl_FragCoord
uniform vec2 uScreenSize;

// set by the renderer
uniform vec3 uCameraPosition;

// the point light
uniform vec3 uPointLightPosition;
uniform float uPointLightRadius;
uniform vec3 uPointLightAmbientColor;
uniform vec3 uPointLightDiffuseColor;   // the color of the light ("radiance" at distance 0)

// the light can be limited to a box, e.g. a room: there all coordinates are between -1 and 1
uniform int uHasBox;
uniform mat4 uWorldToBox;

out vec4 outColor;

const float PI = 3.14159265359;

// ---- Cook-Torrance BRDF (the same functions are in directional_light_pass.frag.glsl) ----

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

void main()
{
    // screen coordinates in the range 0..1 = texture coordinate for the G-buffer textures
    vec2 fragmentScreenCoordinates = gl_FragCoord.xy / uScreenSize;

    vec4 surfaceColor = texture(gColor, fragmentScreenCoordinates);
    if (surfaceColor.a == 0.0) discard;

    // textures are stored in sRGB (gamma corrected); the lighting needs linear values
    vec3 albedo = pow(surfaceColor.rgb, vec3(2.2));

    vec3 N = texture(gNormal, fragmentScreenCoordinates).rgb;
    vec4 material = texture(gMaterial, fragmentScreenCoordinates);
    float metalness = material.r;
    float roughness = max(material.g, 0.05);

    // the world position of the surface at this pixel
    vec3 worldPosition = texture(gPosition, fragmentScreenCoordinates).rgb;
    if (uHasBox == 1 && any(greaterThan(abs((vec4(worldPosition, 1.0) * uWorldToBox).xyz), vec3(1.0)))) discard;
    vec3 V = normalize(uCameraPosition - worldPosition);

    // unlike the directional light, the light direction is different for every pixel
    vec3 posMid = uPointLightPosition - worldPosition;
    float distance = max(length(posMid), 0.0001);
    vec3 L = posMid / distance;

    // attenuation: physically the light gets weaker with 1 / distance^2 (+ 1 avoids infinite values
    // close to the light). The falloff fades it to 0 at the radius, so the light volume has no hard edge.
    float falloff = clamp(1.0 - pow(distance / uPointLightRadius, 4.0), 0.0, 1.0);
    float attenuation = falloff * falloff / (distance * distance + 1.0);

    vec3 radiance = uPointLightDiffuseColor * attenuation;
    vec3 color = cookTorrance(N, V, L, albedo, metalness, roughness) * radiance;
    color += uPointLightAmbientColor * albedo * attenuation * material.b;

    // the light buffer is blended additively (One, One): every light adds its part
    outColor = vec4(color, 1.0);
}
