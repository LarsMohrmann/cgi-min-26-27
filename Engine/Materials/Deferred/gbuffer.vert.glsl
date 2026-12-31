#version 330 core

// input from the VAO (attribute locations, see Mesh.cs)
layout(location = 0) in vec3 localPosition;
layout(location = 1) in vec3 localNormal;
layout(location = 2) in vec2 texCoord;
layout(location = 3) in vec3 localTangent;
layout(location = 4) in vec3 localBitangent;
layout(location = 5) in vec4 instance;      // position and scale; (0, 0, 0, 1) for a mesh without instances
layout(location = 6) in ivec4 bones;        // only for a mesh with a skeleton: four bones that move this vertex
layout(location = 7) in vec4 boneWeights;   // and how much, together 1

// the matrices are set by the renderer for each draw call
uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProjection;

uniform int uBoneCount;                     // 0 = no skeleton
uniform mat3x4 uBones[70];                  // Skeleton.MaxBones; mat4 without its last column (0, 0, 0, 1)

out vec2 uv;
out vec3 fragPosition;
out mat3 fragTBN;

void main()
{
    vec3 position = localPosition, tangent = localTangent, bitangent = localBitangent, normal = localNormal;
    if (uBoneCount > 0)
    {
        // "skinning": the average of the matrices of the four bones moves the vertex
        mat3x4 bone = uBones[bones.x] * boneWeights.x + uBones[bones.y] * boneWeights.y + uBones[bones.z] * boneWeights.z + uBones[bones.w] * boneWeights.w;
        position = vec4(position, 1.0) * bone;
        tangent = vec4(tangent, 0.0) * bone;
        bitangent = vec4(bitangent, 0.0) * bone;
        normal = vec4(normal, 0.0) * bone;
    }

    // TBN matrix in world space, as in the NormalMappingMaterial
    vec3 T = normalize((vec4(tangent, 0.0) * uModel).xyz);
    vec3 B = normalize((vec4(bitangent, 0.0) * uModel).xyz);
    vec3 N = normalize((vec4(normal, 0.0) * uModel).xyz);
    fragTBN = mat3(T, B, N);

    uv = texCoord;

    // the position in world space is written into the G-buffer
    vec4 worldPosition = vec4(position * instance.w + instance.xyz, 1.0) * uModel;
    fragPosition = worldPosition.xyz;

    gl_Position = worldPosition * uView * uProjection;
}
