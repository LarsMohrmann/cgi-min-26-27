#version 330 core

// the G-buffer textures
uniform sampler2D gColor;       // albedo (sRGB, as in the texture), alpha 0 = no geometry
uniform sampler2D gNormal;
uniform sampler2D gPosition;
uniform sampler2D gMaterial;    // metalness in r, roughness in g, ambient occlusion in b

// the maps of the EnvironmentMap
uniform samplerCube uSky;
uniform samplerCube uIrradianceMap;
uniform samplerCube uSpecularMap;
uniform sampler2D uBrdfLookup;
uniform float uSpecularMaxLod;   // last mip level of the specular map = roughness 1
uniform float uIntensity;

// set by the renderer / DeferredRendering
uniform vec3 uCameraPosition;
uniform mat4 uInverseViewProjection;   // screen position -> world position, for the sky

in vec2 uv;
out vec4 outColor;

// Fresnel-Schlick with roughness: rough surfaces reflect less at grazing angles. For image based
// lighting there is no single halfway vector, so N.V is used.
vec3 fresnelSchlickRoughness(float cosTheta, vec3 F0, float roughness)
{
    return F0 + (max(vec3(1.0 - roughness), F0) - F0) * pow(clamp(1.0 - cosTheta, 0.0, 1.0), 5.0);
}

void main()
{
    vec4 surfaceColor = texture(gColor, uv);

    // no geometry: draw the sky. The direction from the camera through this pixel comes from the
    // inverse view-projection matrix (a point on the far plane in world space).
    if (surfaceColor.a == 0.0)
    {
        vec4 farPoint = vec4(uv * 2.0 - 1.0, 1.0, 1.0) * uInverseViewProjection;
        vec3 direction = normalize(farPoint.xyz / farPoint.w - uCameraPosition);
        outColor = vec4(textureLod(uSky, direction, 0.0).rgb * uIntensity, 1.0);
        return;
    }

    // textures are stored in sRGB (gamma corrected); the lighting needs linear values
    vec3 albedo = pow(surfaceColor.rgb, vec3(2.2));

    vec3 N = texture(gNormal, uv).rgb;
    vec4 material = texture(gMaterial, uv);
    float metalness = material.r;
    float roughness = material.g;

    vec3 V = normalize(uCameraPosition - texture(gPosition, uv).rgb);
    vec3 R = reflect(-V, N);              // the direction the surface reflects
    float NdotV = max(dot(N, V), 0.0);

    vec3 F0 = vec3(0.04);
    F0 = mix(F0, albedo, metalness);
    vec3 F = fresnelSchlickRoughness(NdotV, F0, roughness);

    // energy conservation as in the light pass
    vec3 kS = F;
    vec3 kD = (vec3(1.0) - kS) * (1.0 - metalness);

    // diffuse: the irradiance in the direction of the normal (already integrated over the hemisphere)
    vec3 irradiance = texture(uIrradianceMap, N).rgb;
    vec3 diffuse = irradiance * albedo;

    // specular: the blurred environment in the reflection direction - the rougher, the higher the mip level
    vec3 prefilteredColor = textureLod(uSpecularMap, R, roughness * uSpecularMaxLod).rgb;
    vec2 brdf = texture(uBrdfLookup, vec2(NdotV, roughness)).rg;
    vec3 specular = prefilteredColor * (F * brdf.x + brdf.y);

    // ambient occlusion: creases and gaps receive less light from the environment
    float occlusion = material.b;

    outColor = vec4((kD * diffuse + specular) * occlusion * uIntensity, 1.0);
}
