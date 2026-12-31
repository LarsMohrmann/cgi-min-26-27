#version 330 core

// Shadow map: the object seen from the light (orthographic projection of the cascade).
layout(location = 0) in vec3 localPosition;
layout(location = 5) in vec4 instance;      // position and scale; (0, 0, 0, 1) for a mesh without instances
layout(location = 6) in ivec4 bones;        // only for a mesh with a skeleton: four bones that move this vertex
layout(location = 7) in vec4 boneWeights;   // and how much, together 1

uniform mat4 uModel;                 // set by the renderer
uniform mat4 uLightViewProjection;   // view * projection of the light for this cascade
uniform int uBoneCount;                     // 0 = no skeleton
uniform mat3x4 uBones[70];                  // Skeleton.MaxBones; mat4 without its last column (0, 0, 0, 1)

void main()
{
    vec3 position = localPosition;
    if (uBoneCount > 0)
    {
        mat3x4 bone = uBones[bones.x] * boneWeights.x + uBones[bones.y] * boneWeights.y + uBones[bones.z] * boneWeights.z + uBones[bones.w] * boneWeights.w;
        position = vec4(position, 1.0) * bone;
    }
    gl_Position = vec4(position * instance.w + instance.xyz, 1.0) * uModel * uLightViewProjection;
}
