#version 330 core

uniform sampler2D uColorTexture;
uniform sampler2D uNormalMap;
uniform float uRoughness;
uniform float uMetalness;
uniform sampler2D uMaskMap;     // r = metalness, g = ambient occlusion, a = smoothness (Unity format)
uniform float uHasMaskMap;      // 1 = use the mask map instead of uMetalness / uRoughness
uniform float uOcclusionStrength;   // 0 = ignore the ambient occlusion of the mask map, 1 = full

in vec2 uv;
in vec3 fragPosition;
in mat3 fragTBN;

// four outputs at the same time, one for each color attachment of the G-buffer
layout(location = 0) out vec4 gColor;      // output to ColorAttachment0
layout(location = 1) out vec3 gPosition;   // output to ColorAttachment1
layout(location = 2) out vec4 gNormal;     // output to ColorAttachment2
layout(location = 3) out vec4 gMaterial;   // output to ColorAttachment3 (metalness, roughness, occlusion)

void main()
{
    // the color is stored as it is in the texture (sRGB); the light pass converts it into linear values.
    // alpha = 1 marks "there is geometry at this pixel"; the cleared background has alpha 0
    gColor = vec4(texture(uColorTexture, uv).rgb, 1.0);

    gPosition = fragPosition;

    // normal from the normal map, from tangent space into world space
    vec3 normal = texture(uNormalMap, uv).rgb;
    normal = normalize(normal * 2.0 - 1.0);
    normal = normalize(fragTBN * normal);
    gNormal = vec4(normal, 1.0);

    float metalness = uMetalness;
    float roughness = uRoughness;
    float occlusion = 1.0;
    if (uHasMaskMap > 0.5)
    {
        vec4 mask = texture(uMaskMap, uv);
        metalness = mask.r;
        occlusion = mix(1.0, mask.g, uOcclusionStrength);
        roughness = 1.0 - mask.a;      // the mask map stores the smoothness
    }
    gMaterial = vec4(metalness, roughness, occlusion, 1.0);
}
