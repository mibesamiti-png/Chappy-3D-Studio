"""Create two original, synthetic Phase 0 inputs in real Blender.

Run Blender 4.4.3:
    blender --background --factory-startup --python-exit-code 7 \
      --python tools/make_blender_fixtures.py -- artifacts/fixtures
No user models or third-party artwork are read.
"""
import json
import math
import struct
import sys
from pathlib import Path

import bpy


def clean():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def material(name, color):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1.0)
    mat.use_nodes = True
    mat.node_tree.nodes.get("Principled BSDF").inputs["Base Color"].default_value = (*color, 1.0)
    return mat


def box(name, location, size, mat):
    bpy.ops.mesh.primitive_cube_add(size=1, location=location)
    obj = bpy.context.object
    obj.name = name
    obj.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    obj.data.materials.append(mat)
    return obj


def export(path):
    result = bpy.ops.export_scene.gltf(filepath=str(path), export_format="GLB",
                                       export_yup=True, export_skins=True)
    if "FINISHED" not in result:
        raise RuntimeError(f"Export failed for {path}")


def build_room(path):
    clean()
    wood = material("Warm wood", (0.45, 0.24, 0.12))
    plaster = material("Ivory plaster", (0.83, 0.8, 0.69))
    fabric = material("Ocean blue", (0.08, 0.34, 0.43))
    box("RoomFloor", (0, 0, -0.1), (8, 6, 0.2), wood)
    box("BackWall", (0, 2.9, 1.6), (8, 0.2, 3.2), plaster)
    box("SideWall", (-3.9, 0, 1.6), (0.2, 6, 3.2), plaster)
    box("BenchSeat", (1.8, 1.75, 0.45), (2.2, 0.85, 0.3), fabric)
    box("BenchBack", (1.8, 2.12, 0.85), (2.2, 0.2, 0.7), fabric)
    box("BenchLegLeft", (0.95, 1.75, 0.15), (0.15, 0.6, 0.3), wood)
    box("BenchLegRight", (2.65, 1.75, 0.15), (0.15, 0.6, 0.3), wood)
    export(path)


def build_character(path):
    clean()
    amber = material("Amber enamel", (0.72, 0.29, 0.09))
    graphite = material("Graphite joints", (0.12, 0.16, 0.22))
    arm = bpy.data.armatures.new("StudioTestRig")
    rig = bpy.data.objects.new("StudioTestRig", arm)
    bpy.context.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")

    def bone(name, head, tail, parent=None):
        b = arm.edit_bones.new(name)
        b.head, b.tail = head, tail
        if parent:
            b.parent = arm.edit_bones[parent]
        return b

    bone("Torso", (0, 0, 0.85), (0, 0, 1.55))
    bone("Head", (0, 0, 1.55), (0, 0, 2.0), "Torso")
    for s, prefix in ((-1, "Left"), (1, "Right")):
        bone(prefix + "UpperArm", (s * 0.30, 0, 1.44), (s * 0.68, 0, 1.44), "Torso")
        bone(prefix + "Forearm", (s * 0.68, 0, 1.44), (s * 1.02, 0, 1.44), prefix + "UpperArm")
        bone(prefix + "Thigh", (s * 0.16, 0, 0.85), (s * 0.16, 0, 0.49), "Torso")
        bone(prefix + "Shin", (s * 0.16, 0, 0.49), (s * 0.16, 0, 0.10), prefix + "Thigh")
    bpy.ops.object.mode_set(mode="OBJECT")

    def rigid(name, bone_name, at, size, mat):
        obj = box(name, at, size, mat)
        group = obj.vertex_groups.new(name=bone_name)
        group.add(list(range(len(obj.data.vertices))), 1.0, "REPLACE")
        mod = obj.modifiers.new("Skin", "ARMATURE")
        mod.object = rig
        obj.parent = rig

    rigid("RobotBody", "Torso", (0, 0, 1.20), (0.55, 0.34, 0.62), amber)
    rigid("RobotHead", "Head", (0, 0, 1.77), (0.43, 0.4, 0.40), amber)
    for s, prefix in ((-1, "Left"), (1, "Right")):
        rigid(prefix + "ArmMesh", prefix + "UpperArm", (s * 0.49, 0, 1.44), (0.36, 0.18, 0.18), amber)
        rigid(prefix + "ForearmMesh", prefix + "Forearm", (s * 0.85, 0, 1.44), (0.32, 0.16, 0.16), graphite)
        rigid(prefix + "ThighMesh", prefix + "Thigh", (s * 0.16, 0, 0.67), (0.24, 0.25, 0.36), amber)
        rigid(prefix + "ShinMesh", prefix + "Shin", (s * 0.16, 0, 0.295), (0.21, 0.25, 0.37), graphite)
        rigid(prefix + "FootMesh", prefix + "Shin", (s * 0.16, -0.09, 0.075), (0.24, 0.42, 0.15), graphite)
    export(path)


def inspect_glb(path):
    raw = path.read_bytes()
    magic, version, length = struct.unpack_from("<4sII", raw)
    assert (magic, version, length) == (b"glTF", 2, len(raw))
    chunk_len, chunk_type = struct.unpack_from("<II", raw, 12)
    assert chunk_type == 0x4E4F534A and 20 + chunk_len <= len(raw)
    doc = json.loads(raw[20:20 + chunk_len].decode("utf-8"))
    assert doc["asset"]["version"] == "2.0"
    return doc


def round_trip(room, character):
    room_doc = inspect_glb(room)
    char_doc = inspect_glb(character)
    room_names = {n.get("name") for n in room_doc["nodes"]}
    assert {"RoomFloor", "BackWall", "SideWall", "BenchSeat"} <= room_names
    assert len(room_doc["materials"]) >= 3
    assert len(char_doc.get("skins", [])) >= 1
    joints = {char_doc["nodes"][i].get("name") for skin in char_doc["skins"] for i in skin["joints"]}
    assert {"Torso", "Head", "LeftUpperArm", "RightShin"} <= joints

    clean()
    bpy.ops.import_scene.gltf(filepath=str(room))
    floors = [o for o in bpy.data.objects if o.name == "RoomFloor" and o.type == "MESH"]
    assert len(floors) == 1
    assert all(math.isclose(a, b, abs_tol=0.002) for a, b in zip(floors[0].dimensions, (8, 6, 0.2)))
    clean()
    bpy.ops.import_scene.gltf(filepath=str(character))
    rigs = [o for o in bpy.data.objects if o.type == "ARMATURE"]
    assert rigs and any(len(r.data.bones) >= 10 for r in rigs)
    skinned = [o for o in bpy.data.objects if o.type == "MESH"
               and any(m.type == "ARMATURE" for m in o.modifiers)]
    assert skinned
    return {
        "blender_version": bpy.app.version_string,
        "status": "blender_glb_roundtrip_pass",
        "room_nodes": len(room_doc["nodes"]),
        "room_materials": len(room_doc["materials"]),
        "room_floor_dimensions_m": [8, 6, 0.2],
        "character_glb_joints": sorted(joints),
        "character_reimported_skin_meshes": len(skinned),
        "vrm_validation": "not_run",
        "unity_validation": "not_run",
    }


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if len(args) != 1:
        raise RuntimeError("Provide exactly one output directory after --.")
    out = Path(args[0]).resolve()
    out.mkdir(parents=True, exist_ok=True)
    room = out / "studio-room.glb"
    character = out / "studio-robot.glb"
    build_room(room)
    build_character(character)
    report = round_trip(room, character)
    (out / "report.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print("STUDIO_BLENDER_FIXTURE_PASS", json.dumps(report))
