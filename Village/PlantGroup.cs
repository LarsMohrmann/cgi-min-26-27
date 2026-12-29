using Engine.OpenGL;
using Engine.Scenes;
using OpenTK.Mathematics;

namespace Village;

// Level of detail: a few trees that stand close together. Near the camera they are drawn with all their leaves, far away with a simple
// mesh. meshes: the same trees for Detail.Near, Middle and Far; a group that nobody can come close to only has the last one.
internal sealed class PlantGroup(SceneNode node, Mesh[] meshes)
{
    private static readonly float[] Distances = [52, 95];      // meters to the middle of the group: up to here Near, up to here Middle
    private const float Tolerance = 3;                          // otherwise it could change with every little step

    private int _detail = (int)Detail.Far;

    public void Update(Vector3 camera)
    {
        if (meshes.Length == 1) return;
        float distance = (node.Position - camera).Length;
        while (_detail > 0 && distance < Distances[_detail - 1]) _detail--;
        while (_detail < Distances.Length && distance > Distances[_detail] + Tolerance) _detail++;
        node.Mesh = meshes[_detail];
    }
}
