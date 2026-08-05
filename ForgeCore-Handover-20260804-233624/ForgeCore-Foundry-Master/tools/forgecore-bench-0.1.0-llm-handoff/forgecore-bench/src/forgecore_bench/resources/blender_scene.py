"""ForgeCore-owned procedural Blender scene used by the external Blender adapter."""

import json
import math
import os
import time

import bpy


def configure_cycles(requested_device):
    selected_backend = "CPU"
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE_NEXT" if not hasattr(scene, "cycles") else "CYCLES"
    if scene.render.engine != "CYCLES" or requested_device != "GPU":
        return selected_backend
    try:
        preferences = bpy.context.preferences.addons["cycles"].preferences
        for backend in ("OPTIX", "CUDA", "HIP", "ONEAPI", "METAL"):
            try:
                preferences.compute_device_type = backend
                preferences.get_devices()
                usable = [device for device in preferences.devices if device.type != "CPU"]
                if usable:
                    for device in preferences.devices:
                        device.use = device in usable
                    scene.cycles.device = "GPU"
                    return backend
            except Exception:
                continue
    except Exception:
        pass
    scene.cycles.device = "CPU"
    return selected_backend


def add_material(name, color, metallic, roughness):
    material = bpy.data.materials.new(name)
    material.diffuse_color = (*color, 1.0)
    material.use_nodes = True
    shader = material.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (*color, 1.0)
    shader.inputs["Metallic IOR Level" if "Metallic IOR Level" in shader.inputs else "Metallic"].default_value = metallic
    shader.inputs["Roughness"].default_value = roughness
    return material


def build_scene(resolution, samples):
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    scene = bpy.context.scene
    scene.render.resolution_x = resolution
    scene.render.resolution_y = resolution
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.cycles.samples = samples
    scene.cycles.use_denoising = False
    scene.render.film_transparent = False
    scene.world.color = (0.025, 0.035, 0.055)

    copper = add_material("Copper", (0.42, 0.12, 0.035), 0.88, 0.24)
    ceramic = add_material("Ceramic", (0.72, 0.76, 0.82), 0.05, 0.18)
    floor = add_material("Floor", (0.055, 0.065, 0.08), 0.12, 0.3)

    bpy.ops.mesh.primitive_monkey_add(location=(0, 0, 1.15))
    subject = bpy.context.object
    subject.data.materials.append(copper)
    bpy.ops.object.modifier_add(type="SUBSURF")
    subject.modifiers[-1].levels = 3
    subject.modifiers[-1].render_levels = 3
    bpy.ops.object.shade_smooth()

    for index in range(12):
        angle = index * math.tau / 12
        bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=3, radius=0.18, location=(1.55 * math.cos(angle), 1.55 * math.sin(angle), 0.5 + (index % 3) * 0.32))
        bpy.context.object.data.materials.append(ceramic if index % 2 else copper)

    bpy.ops.mesh.primitive_plane_add(size=14, location=(0, 0, 0))
    bpy.context.object.data.materials.append(floor)

    bpy.ops.object.light_add(type="AREA", location=(3.5, -2.5, 5.5))
    bpy.context.object.data.energy = 1100
    bpy.context.object.data.shape = "DISK"
    bpy.context.object.data.size = 4.0
    bpy.ops.object.light_add(type="AREA", location=(-3.0, 1.0, 3.0))
    bpy.context.object.data.energy = 700
    bpy.context.object.data.size = 3.0

    bpy.ops.object.camera_add(location=(4.8, -6.2, 3.5), rotation=(math.radians(67), 0, math.radians(38)))
    camera = bpy.context.object
    scene.camera = camera
    direction = subject.location - camera.location
    camera.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    camera.data.lens = 52


device = os.environ.get("FORGEBENCH_BLENDER_DEVICE", "GPU").upper()
samples = max(1, int(os.environ.get("FORGEBENCH_BLENDER_SAMPLES", "64")))
resolution = max(64, int(os.environ.get("FORGEBENCH_BLENDER_RESOLUTION", "512")))
build_scene(resolution, samples)
backend = configure_cycles(device)
bpy.context.scene.cycles.samples = samples
started = time.perf_counter()
bpy.ops.render.render(write_still=False)
elapsed = time.perf_counter() - started
print(
    "FORGEBENCH_JSON="
    + json.dumps(
        {
            "render_seconds": elapsed,
            "engine": bpy.context.scene.render.engine,
            "requested_device": device,
            "selected_backend": backend,
            "samples": samples,
            "resolution": [resolution, resolution],
            "blender_version": bpy.app.version_string,
            "file_output": False,
        },
        separators=(",", ":"),
    )
)

