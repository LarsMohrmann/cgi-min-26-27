# Runs in Blender: a sitting person as a file in which one can set the pose by hand, and the way back.
#   blender -b --python pose.py -- create FIGURE.glb POSE.blend
#   blender -b --python pose.py -- export POSE.blend POSE.npz          humans.py uses it if it is called PEOPLE/agnes_pose.npz
# Rotate the bones in pose mode. The skirt does not follow the legs here, humans.py lets it fall over them again.
import sys
import bpy
import numpy as np

command, source, target = sys.argv[sys.argv.index("--") + 1:]


def box(name, middle, size, display):
    """Only to see where she sits, cannot be selected"""
    bpy.ops.mesh.primitive_cube_add(size=1, location=middle)
    thing = bpy.context.object
    thing.name, thing.scale, thing.display_type, thing.hide_select = name, size, display, True


if command == "create":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=source)
    skeleton = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    bpy.context.scene.frame_set(0)
    bpy.context.view_layer.update()
    # the beginning of the animation becomes the pose
    pose = {bone.name: bone.matrix_basis.copy() for bone in skeleton.pose.bones}
    skeleton.animation_data_clear()
    for bone in skeleton.pose.bones:
        bone.matrix_basis = pose[bone.name]
        bone.custom_shape = None
    skeleton.name, skeleton.show_in_front, skeleton.data.display_type = "Skeleton", True, "STICK"
    # the bench in the middle, and the table of the tavern as a wire frame. She looks along -y
    box("Bench", (0, 0, 0.45), (1.8, 0.42, 0.1), "TEXTURED")
    box("Table of the tavern", (0, -0.85, 0.78), (2.3, 0.95, 0.09), "WIRE")
    for o in bpy.data.objects:
        if o.type == "MESH" and o.parent is not None: o.hide_select = True
    for action in list(bpy.data.actions): bpy.data.actions.remove(action)
    bpy.ops.object.select_all(action="DESELECT")
    skeleton.select_set(True)
    bpy.context.view_layer.objects.active = skeleton
    bpy.ops.object.mode_set(mode="POSE")
    bpy.ops.file.pack_all()
    bpy.ops.wm.save_as_mainfile(filepath=target)
else:
    bpy.ops.wm.open_mainfile(filepath=source)
    skeleton = bpy.data.objects["Skeleton"]
    # how every bone is turned and moved compared to its rest pose, for row vectors and with y up
    axes = np.array([[1, 0, 0, 0], [0, 0, 1, 0], [0, -1, 0, 0], [0, 0, 0, 1.0]])
    changes = [axes @ np.array(bone.matrix @ bone.bone.matrix_local.inverted()) @ axes.T for bone in skeleton.pose.bones]
    np.savez(target, bones=[bone.name for bone in skeleton.pose.bones], changes=np.array(changes).transpose(0, 2, 1))
