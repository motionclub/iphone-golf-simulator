"""baseball_tripo_dump.py: a Tripo retarget clip (skeleton-only GLB on a rigged Tripo body, Mixamo bone names) -> the joint data
baseball_mocap.py reads for a trial (blender/tripobaseball/<name>.npz, gitignored).

The npz holds, for every bone, its world position and world rotation per frame in a y-up right-handed frame (as a BVH: Blender's
(x, y, z) -> (x, z, -y)), with frame 0 the rig's REST pose (Tripo rigs rest in a T pose, as the CMU trials' frame 0) and the clip's
frames after it; each bone's tail is also given as <name>_end, and the thumb tips as LThumb_end / RThumb_end (the CMU names).

    Blender -b --factory-startup --python-exit-code 1 --python blender/scripts/baseball_tripo_dump.py -- --clip <glb> --out <npz>
"""
import bpy, sys, os
import numpy as np
from mathutils import Matrix

a = sys.argv[sys.argv.index('--') + 1:]; opt = {a[i].lstrip('-'): a[i + 1] for i in range(0, len(a), 2)}
FPS = 30
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene; sc.render.fps = FPS
bpy.ops.import_scene.gltf(filepath=os.path.abspath(opt['clip']))
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
act = arm.animation_data.action if arm.animation_data else None
assert act, 'the clip has no animation'
f0, f1 = [int(round(x)) for x in act.frame_range]
strip = lambda n: n.split(':')[-1].replace('mixamorig', '')
C = Matrix(((1, 0, 0), (0, 0, 1), (0, -1, 0)))     # Blender z-up -> y-up (x, z, -y)
bones = list(arm.pose.bones)
names = [strip(b.name) for b in bones]
parent = [names.index(strip(b.parent.name)) if b.parent else -1 for b in bones]


def sample(rest):
    pos, rot, end = [], [], []
    for b in bones:
        m = arm.matrix_world @ (b.bone.matrix_local if rest else b.matrix)
        tail = arm.matrix_world @ (b.bone.tail_local if rest else b.tail)
        r = (C @ m.to_3x3().normalized() @ C.transposed())
        pos.append(C @ m.to_translation()); rot.append(r); end.append(C @ tail)
    return np.array(pos), np.array([np.array(r) for r in rot]), np.array(end)


frames = []
frames.append(sample(True))
for f in range(f0, f1 + 1):
    sc.frame_set(f)
    frames.append(sample(False))
P = np.stack([p for p, _, _ in frames]); R = np.stack([r for _, r, _ in frames]); E = np.stack([e for _, _, e in frames])
out = os.path.abspath(opt['out']); os.makedirs(os.path.dirname(out), exist_ok=True)
np.savez(out, names=np.array(names), parent=np.array(parent), pos=P, rot=R, end=E, fps=FPS)
print('dumped', out, len(names), 'bones', P.shape[0] - 1, 'frames', 'names:', ' '.join(names))
