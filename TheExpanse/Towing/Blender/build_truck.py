# Rebuilds TheExpanse's Space Tow Truck (Beulah) offline, from the game's own assets and the mod's assembly code
# (TowTruck.Build, TowArms.Build, TowTools.Fit, TowLights.Build/Housings/Flush), in its parked pose, and writes a .glb
# for Blender. Unity space is built first (left-handed, the code's own math), then converted to glTF (z flipped).
import io, json, os, struct, sys
import numpy as np
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler

D = r"C:\Program Files (x86)\Steam\steamapps\common\Hardspace Shipbreaker\Shipbreaker_Data\StreamingAssets\aa\StandaloneWindows64"
BUNDLES = ["hab-spacetruck_assets_all_4db9764421019c328c24309868301e80.bundle",
           "player-tools_assets_all_b76c76ea123590c4b6e0a9092e7867d7.bundle",
           "portmorrigan_assets_all_b5ad7967471bba041371c73bbd825885.bundle"]
TRUCK = "Assets/Content/Art/Ships/Kitbash/LynxTruck/Prefabs/MAS_LynxTruck_Base.prefab"
CUTTER = "Assets/Content/Art/Props/Constructed/CuttingTool/Prefabs/PRF_CuttingTool_02.prefab"
GRAPPLE = "Assets/Content/Art/Structures/Kitbash/Hab/Models/PRF_Hab_Prop_WorkbenchTool_GrappleGun.prefab"
LAMP = "Assets/Content/Art/Structures/Kitbash/Bay/Prefabs/PRF_Bay_ElevatorGrain_FloodLight.prefab"
OUT = sys.argv[1] if len(sys.argv) > 1 else "SpaceTowTruck_Beulah.glb"

# the mod's settings (defaults, as in the user's config)
TruckScale, TruckYaw = 2.0, 0.0
LegSpread, LegAft, LegDown = 2.0, 2.5, 20.0
ToolFit, ToolScale, ToolInset, GrapplerSplay, LampScale = 1.0, 2.5, 0.25, 12.0, 1.0

# ---- Unity math (same formulas as UnityEngine) --------------------------------------------------------------------------
def v3(x, y, z): return np.array([x, y, z], dtype=np.float64)
def norm(v): n = np.linalg.norm(v); return v / n if n > 1e-12 else v
def axis_angle(axis, deg):
    a = norm(np.asarray(axis, float)); t = np.radians(deg); c, s = np.cos(t), np.sin(t); x, y, z = a
    return np.array([[c + x*x*(1-c), x*y*(1-c) - z*s, x*z*(1-c) + y*s],
                     [y*x*(1-c) + z*s, c + y*y*(1-c), y*z*(1-c) - x*s],
                     [z*x*(1-c) - y*s, z*y*(1-c) + x*s, c + z*z*(1-c)]])
def euler(x, y, z): return axis_angle((0, 1, 0), y) @ axis_angle((1, 0, 0), x) @ axis_angle((0, 0, 1), z)   # Unity: Z, then X, then Y
def look_rotation(f, up):
    z = norm(f); x = norm(np.cross(up, z)); y = np.cross(z, x); return np.column_stack([x, y, z])
def from_to(a, b):
    a, b = norm(a), norm(b); c = np.cross(a, b); d = float(np.dot(a, b))
    if np.linalg.norm(c) < 1e-9:
        if d > 0: return np.eye(3)
        p = np.cross(a, v3(1, 0, 0)); p = p if np.linalg.norm(p) > 1e-6 else np.cross(a, v3(0, 1, 0))
        return axis_angle(p, 180)
    return axis_angle(c, np.degrees(np.arctan2(np.linalg.norm(c), d)))
def quat_to_mat(q):
    x, y, z, w = q
    return np.array([[1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)], [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)], [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)]])
def trs(t):     # a Unity Transform's local matrix (4x4)
    m = np.eye(4); m[:3, :3] = quat_to_mat((t.m_LocalRotation.x, t.m_LocalRotation.y, t.m_LocalRotation.z, t.m_LocalRotation.w)) * \
        np.array([t.m_LocalScale.x, t.m_LocalScale.y, t.m_LocalScale.z])
    m[:3, 3] = (t.m_LocalPosition.x, t.m_LocalPosition.y, t.m_LocalPosition.z); return m

# ---- the game's assets ----------------------------------------------------------------------------------------------------
env = UnityPy.load(*[os.path.join(D, b) for b in BUNDLES])

def comps(go):
    for c in go.m_Components:
        try: yield (c.component if hasattr(c, "component") else c).read()
        except Exception: pass
def transform_of(go):
    for c in comps(go):
        if c.object_reader.type.name == "Transform": return c
def find(go_root, name):
    stack = [transform_of(go_root)]
    while stack:
        t = stack.pop(); go = t.m_GameObject.read()
        if go.m_Name == name: return go, t
        stack += [c.read() for c in t.m_Children]
    raise KeyError(name)
def path_matrix(root_t, t):     # root.worldToLocal * t.localToWorld
    chain = []
    while True:
        chain.append(t)
        if t.object_reader.path_id == root_t.object_reader.path_id: break
        t = t.m_Father.read()
    m = np.eye(4)
    for x in reversed(chain[:-1]): m = m @ trs(x)
    return m

TEX_CACHE = {}
def texture_png(mat):
    try:
        for k, te in mat.m_SavedProperties.m_TexEnvs:
            name = k if isinstance(k, str) else getattr(k, "name", str(k))
            if name in ("_BaseColorMap", "_MainTex", "_BaseMap") and te.m_Texture and te.m_Texture.path_id:
                tex = te.m_Texture.read()
                if tex.m_Name in TEX_CACHE: return TEX_CACHE[tex.m_Name]
                img = tex.image.convert("RGBA"); buf = io.BytesIO(); img.save(buf, "PNG")
                TEX_CACHE[tex.m_Name] = (tex.m_Name, buf.getvalue()); return TEX_CACHE[tex.m_Name]
    except Exception as e:
        print("  no texture for", mat.m_Name, e)
    return None

def mesh_and_mat(go):
    mesh = mat = None
    for c in comps(go):
        tn = c.object_reader.type.name
        if tn == "MeshFilter": mesh = c.m_Mesh.read()
        if tn == "MeshRenderer" and c.m_Materials: mat = c.m_Materials[0].read()
    h = MeshHandler(mesh); h.process()
    V = np.array(h.m_Vertices, dtype=np.float64)
    N = np.array(h.m_Normals, dtype=np.float64) if h.m_Normals else None
    UV = np.array(h.m_UV0, dtype=np.float64) if h.m_UV0 else None
    tris = []
    for sub in h.get_triangles(): tris += list(sub)
    T = np.array(tris, dtype=np.int64).reshape(-1, 3)
    aabb = mesh.m_LocalAABB
    center = v3(aabb.m_Center.x, aabb.m_Center.y, aabb.m_Center.z); ext = v3(aabb.m_Extent.x, aabb.m_Extent.y, aabb.m_Extent.z)
    return dict(name=mesh.m_Name, V=V, N=N, UV=UV, T=T, center=center, ext=ext, mat=mat)

truck_go = env.container[TRUCK].read()
truck = mesh_and_mat(find(truck_go, "SM_LynxTruck_Base")[0])
cutter_root = env.container[CUTTER].read()
cutter = mesh_and_mat(cutter_root)
rail_go, rail_t = find(cutter_root, "SM_CuttingToolRail_04")
rail = mesh_and_mat(rail_go)
rail_place = path_matrix(transform_of(cutter_root), rail_t)
grapple = mesh_and_mat(find(env.container[GRAPPLE].read(), "SM_Hab_Prop_WorkbenchTool_GrappleGun")[0])
lamp = mesh_and_mat(find(env.container[LAMP].read(), "SM_Bay_ElevatorGrain_FloodLight")[0])
print("truck", truck["V"].shape, truck["T"].shape, "bounds center", truck["center"], "extent", truck["ext"])

# ---- TowArms.Build: limbs split out of the truck mesh -----------------------------------------------------------------
DEFS = [
    dict(name="RightArm", kind="arm", pivot=v3(-11.94, -2.125, 4.04),
         pieces=[v3(-11.918, -2.121, 4.026), v3(-11.626, -2.208, 4.907), v3(-12.721, -2.302, 1.551)], hide=[], mount=[]),
    dict(name="LeftArm", kind="arm", pivot=v3(-12.24, -3.705, -2.15),
         pieces=[v3(-12.223, -3.699, -2.167), v3(-12.799, -3.648, -0.624)],
         hide=[v3(-13.47, -3.396, 1.922), v3(-13.247, -3.611, 1.242)], mount=[]),
    dict(name="LeftLeg", kind="leg", pivot=v3(-8.995, -4.208, -0.798),
         pieces=[v3(-9.025, -4.559, -1.502), v3(-9.0, -4.835, -2.201), v3(-10.455, -4.852, -2.207)],
         mount=[v3(-8.995, -4.208, -0.798), v3(-8.995, -3.837, -0.803)],
         hide=[v3(-12.314, -4.682, -2.241), v3(-11.788, -4.855, -2.169)]),
    dict(name="RightLeg", kind="leg", pivot=v3(-8.995, -4.209, 1.161),
         pieces=[v3(-9.025, -4.432, 1.916), v3(-9.0, -4.583, 2.651), v3(-10.455, -4.598, 2.66)],
         mount=[v3(-8.995, -4.209, 1.161), v3(-8.995, -3.837, 1.166)],
         hide=[v3(-12.314, -4.425, 2.664), v3(-11.788, -4.608, 2.624)]),
]
TOL = 0.05
LEG_BACK = euler(0, 180, 0)

V, T = truck["V"], truck["T"]
keys = np.round(V * 1000).astype(np.int64)
_, weld = np.unique(keys, axis=0, return_inverse=True); weld = weld.ravel()
parent = np.arange(weld.max() + 1)
def root(x):
    while parent[x] != x:
        parent[x] = parent[parent[x]]; x = parent[x]
    return x
for a, b, c in T:
    ra = root(weld[a]); parent[root(weld[b])] = ra; parent[root(weld[c])] = ra
roots = np.array([root(weld[t[0]]) for t in T])
labels, piece_of = np.unique(roots, return_inverse=True)
count = len(labels)
middles = np.zeros((count, 3)); n = np.zeros(count)
for p in range(count):
    vs = np.unique(T[piece_of == p].ravel()); middles[p] = V[vs].mean(axis=0); n[p] = len(vs)
limb_of = np.full(count, -1)
found = [0] * len(DEFS)
for p in range(count):
    for a, d in enumerate(DEFS):
        for w in d["pieces"]:
            if np.sum((middles[p] - w) ** 2) < TOL * TOL: limb_of[p] = a; found[a] += 1
        for w in d["hide"]:
            if np.sum((middles[p] - w) ** 2) < TOL * TOL: limb_of[p] = -2 - a
        for w in d["mount"]:
            if np.sum((middles[p] - w) ** 2) < TOL * TOL: limb_of[p] = -1000 - a
print("pieces", count, "limbs found", found, "of", [len(d["pieces"]) for d in DEFS])

hull_t, limb_t, mount_t = [], [[] for _ in DEFS], [[] for _ in DEFS]
for i, tri in enumerate(T):
    a = limb_of[piece_of[i]]
    if a <= -1000:
        o = -1000 - a; (mount_t[o] if found[o] == len(DEFS[o]["pieces"]) else hull_t).append(tri); continue
    if a <= -2:
        o = -2 - a
        if found[o] == len(DEFS[o]["pieces"]): continue
        a = -1
    (limb_t[a] if a >= 0 and found[a] == len(DEFS[a]["pieces"]) else hull_t).append(tri)

def end_thickness(tris, pivot, rest):
    L = np.linalg.norm(rest)
    if L < 1e-4: return 0.0
    axis = rest / L
    u = norm(np.cross(axis, v3(1, 0, 0) if abs(axis[1]) > 0.9 else v3(0, 1, 0))); w = np.cross(axis, u)
    d = V[np.array(tris).ravel()] - pivot
    along = d @ axis / L; sel = (along >= 0.6) & (along <= 0.9)
    if not sel.any(): return 0.0
    a, b = d[sel] @ u, d[sel] @ w
    return ((a.max() - a.min()) + (b.max() - b.min())) * 0.5

parts = []       # (name, model-space vertices, normals, uvs, triangles, source mesh dict)
def add(name, src, Vm, Nm, tris): parts.append(dict(name=name, V=Vm, N=Nm, T=np.array(tris, dtype=np.int64).reshape(-1, 3), src=src))

limbs = {}
for a, d in enumerate(DEFS):
    if found[a] != len(d["pieces"]): print("  !", d["name"], "not found"); continue
    shift = v3(LegAft, 0, np.sign(d["pivot"][2] - 0.18) * LegSpread) if d["kind"] == "leg" else v3(0, 0, 0)
    pivot_pos = d["pivot"] + shift
    used = np.array(limb_t[a]).ravel()
    far_i = used[np.argmax(np.sum((V[used] - d["pivot"]) ** 2, axis=1))]
    rest = V[far_i] - d["pivot"]
    R = np.eye(3)
    if d["kind"] == "leg":
        b0 = norm(LEG_BACK @ rest); f0 = norm(v3(b0[0], 0, b0[2])); d0 = np.radians(LegDown)
        R = from_to(b0, norm(f0 * np.cos(d0) + v3(0, -1, 0) * np.sin(d0))) @ LEG_BACK
    tip_R = look_rotation(norm(rest), v3(-1, 0, 0) if abs(norm(rest)[1]) > 0.9 else v3(0, 1, 0))
    # the limb's own mesh: pivot + R (v - pivot)
    Vm = pivot_pos + (V - d["pivot"]) @ R.T
    Nm = truck["N"] @ R.T if truck["N"] is not None else None
    add("Truck_" + d["name"], truck, Vm, Nm, limb_t[a])
    if mount_t[a]: add("Truck_" + d["name"] + "Mount", truck, V + shift, truck["N"], mount_t[a])
    limbs[d["name"]] = dict(pivot=pivot_pos, R=R, tip=rest, tipR=tip_R, thick=end_thickness(limb_t[a], d["pivot"], rest), kind=d["kind"])
add("Truck_Hull", truck, V, truck["N"], hull_t)
hull_tris = np.array(hull_t)

# ---- TowTools.Fit / Mount / Splay: the tools on the limbs' tips -------------------------------------------------------
def back_thickness(m):
    b_min = m["center"] - m["ext"]; size = 2 * m["ext"]
    sel = m["V"][:, 2] <= b_min[2] + size[2] * 0.25
    if not sel.any(): return min(size[0], size[1])
    p = m["V"][sel]; return ((p[:, 0].max() - p[:, 0].min()) + (p[:, 1].max() - p[:, 1].min())) * 0.5

def limb_to_model(l, local_pts, local_rot):   # a point / rotation in the limb tip's frame -> truck model space
    return l["pivot"] + (l["tip"] + local_pts @ l["tipR"].T) @ l["R"].T, l["R"] @ l["tipR"] @ local_rot

def mount(limb_name, m, fallback, splay_side=0.0, extra=None, extra_place=None):
    l = limbs[limb_name]
    bc, be = m["center"], m["ext"]; size = 2 * be
    back = back_thickness(m)
    s = l["thick"] * max(0.05, ToolFit) / back if l["thick"] > 0 and back > 1e-4 else fallback / TruckScale
    pos = -s * v3(bc[0], bc[1], bc[2] - be[2]) - v3(0, 0, 1) * (size[2] * s * min(1, max(0, ToolInset)))
    rot = np.eye(3)
    if splay_side:
        turn = axis_angle((0, 1, 0), splay_side * max(-60, min(60, GrapplerSplay)))
        pos = turn @ pos; rot = turn @ rot
    def place(mesh, inner):   # inner: 4x4 in the tool's frame
        loc = (mesh["V"] @ inner[:3, :3].T + inner[:3, 3]) * s
        pts, R = limb_to_model(l, pos + loc @ rot.T, rot)
        nrm = None
        if mesh["N"] is not None:
            nm = mesh["N"] @ np.linalg.inv(inner[:3, :3]).T
            nrm = nm @ (l["R"] @ l["tipR"] @ rot).T
        return pts, nrm
    return place, s

for limb_name, m, label, fb, side in (("RightArm", cutter, "Scalpel", ToolScale, 0), ("LeftArm", cutter, "Saw", ToolScale, 0),
                                      ("LeftLeg", grapple, "Grappler", ToolScale * 2, 1.0), ("RightLeg", grapple, "Grappler", ToolScale * 2, -1.0)):
    if limb_name not in limbs: continue
    place, s = mount(limb_name, m, fb, side)
    pts, nrm = place(m, np.eye(4)); add(f"{label}_{limb_name}", m, pts, nrm, m["T"])
    if label == "Saw":
        pts, nrm = place(rail, rail_place); add("SawRail_LeftArm", rail, pts, nrm, rail["T"])
    print(f"  {label} on {limb_name}: scale {s:.3f}, {2 * m['ext'][2] * s * TruckScale:.1f} m long")

# ---- TowLights.Build / Housings / Flush ---------------------------------------------------------------------------------
HEAD = [v3(-10.6, 0.3, -3.4), v3(-10.6, 0.3, 3.4)]
FX, FZ, FY = [-9, -5, -1, 3, 7, 11], [-4, 0, 4], -4.6
SIDE_HEIGHTS = [-2.4, -2.1, -1.8, -1.5, -1.2, -0.9, -0.6, -0.3, 0, -3, -3.6]
A, B, C = V[hull_tris[:, 0]], V[hull_tris[:, 1]], V[hull_tris[:, 2]]
E1, E2 = B - A, C - A
def hit_hull(frm, d):
    d = norm(d); p = np.cross(d, E2); det = np.einsum("ij,ij->i", E1, p)
    ok = np.abs(det) > 1e-8; inv = np.where(ok, 1 / np.where(ok, det, 1), 0)
    q = frm - A; u = np.einsum("ij,ij->i", q, p) * inv
    w = np.cross(q, E1); vv = (w @ d) * inv; t = np.einsum("ij,ij->i", E2, w) * inv
    good = ok & (u >= 0) & (u <= 1) & (vv >= 0) & (u + vv <= 1) & (t > 1e-4)
    if not good.any(): return None
    i = np.where(good)[0][np.argmin(t[good])]
    nrm = norm(np.cross(E1[i], E2[i])); nrm = -nrm if nrm @ d > 0 else nrm
    return frm + d * t[i], nrm

# Per-lamp changes (the user's, in Blender): rows 1-6 fore to aft, P port (-Z), S starboard (+Z), C center.
#   y:    the one height its side cast is made at (tucked under the overhang, as P2 / P3)
#   fwd:  slid forward until its front side is flush with the hull ahead
#   aft:  slid aft until its back face is flush with this plane (model x: the rear bumper)
#   off:  no lamp there
REAR_BUMPER_X = 12.59
BELL_Z = -0.547          # the engine bell's middle across (model units; the truck's middle is 0)
SPEC = {"P1": dict(y=-2.6), "S1": dict(y=-2.6), "P4": dict(y=-2.6),
        "P5": dict(fwd=True), "S5": dict(fwd=True),
        # S6 placed by hand in Blender (TheExpanse/Towing/Blender/untitled.blend: its housing moved (-5.176, 1.393, -3.656) m in
        # Blender from (12.43, -2.346, 3.362) model units), under the rear bumper; P6 its mirror across the truck's middle
        # S6 / P6 centered on the engine bell (its middle at model z BELL_Z), as far apart as the hand-placed S6 was from the
        # truck's middle
        "S6": dict(at=(12.43 - 1.393 / 2, -2.346 - 3.656 / 2, BELL_Z + (3.362 - 5.176 / 2))),
        "P6": dict(at=(12.43 - 1.393 / 2, -2.346 - 3.656 / 2, BELL_Z - (3.362 - 5.176 / 2))), "C6": dict(off=True)}
lights = []
for p in HEAD: lights.append(dict(kind="Headlight", tag="H", pos=p.copy(), dir=v3(-1, 0, 0), onto=v3(1, 0, 0), head=True, angle=50, range=400, lumens=60000, spec={}))
for i, x in enumerate(FX):
    for z in FZ:
        tag = ("P" if z < 0 else "S" if z > 0 else "C") + str(i + 1)
        spec = SPEC.get(tag, {})
        if spec.get("off"): continue
        lights.append(dict(kind="Floodlight", tag=tag, pos=v3(x, FY, z), dir=v3(0, -1, 0), onto=v3(0, 1, 0) if z == 0 else norm(v3(0, 1, np.sign(z))),
                           head=False, angle=130, range=120, lumens=12000, spec=spec))
lb_min = lamp["center"] - lamp["ext"]; lb_max = lamp["center"] + lamp["ext"]; lsize = 2 * lamp["ext"]
s_l = max(0.05, LampScale) / TruckScale
hull_bounds_min, hull_bounds_max = V[np.unique(hull_tris)].min(axis=0), V[np.unique(hull_tris)].max(axis=0)
moved = 0
for L in lights:
    d = L["dir"]; L["R"] = look_rotation(d, v3(-1, 0, 0) if abs(d[1]) > 0.9 else v3(0, 1, 0))
    was, onto, res = L["pos"].copy(), L["onto"], None
    if "at" in L["spec"]:            # placed by hand: exactly there
        L["pos"] = np.array(L["spec"]["at"], dtype=np.float64); onto = v3(0, 0, 0); res = "placed"
    if onto[2] != 0:
        side = np.sign(onto[2]); outside = max(hull_bounds_max[2] + 3, -hull_bounds_min[2] + 3); first = None
        heights = [L["spec"]["y"]] if "y" in L["spec"] else SIDE_HEIGHTS
        for y in heights:
            h = hit_hull(v3(was[0], y, side * outside), v3(0, 0, -side))
            if h is None: continue
            first = first or h
            if abs(h[1][2]) < 0.95 and "y" not in L["spec"]: continue
            res = h; break
        if res is None and first is not None: res = first
    if res is None: res = hit_hull(was - onto * (10 if L["head"] else 0.5), onto)
    if res is not None and res != "placed":
        point, nrm = res; depth = lb_max[1] * s_l
        half = v3(lsize[0] * s_l * 0.5, lsize[2] * s_l * 0.5, depth * 0.5); R = L["R"]
        extent = abs(R[:, 0] @ nrm) * half[0] + abs(R[:, 1] @ nrm) * half[1] + abs(R[:, 2] @ nrm) * half[2]
        L["pos"] = point + nrm * extent - R @ v3(0, 0, -depth * 0.5); moved += 1
        # slid along the truck (model x) to a face ahead or a plane behind, by its box's reach along x
        reach_x = abs(R[0, 0]) * half[0] + abs(R[0, 1]) * half[1] + abs(R[0, 2]) * half[2]
        center = L["pos"] + R @ v3(0, 0, -depth * 0.5)
        if L["spec"].get("fwd"):
            ahead = hit_hull(center, v3(-1, 0, 0))
            if ahead is not None: center[0] = ahead[0][0] + reach_x
        if "aft" in L["spec"]: center[0] = L["spec"]["aft"] - reach_x
        L["pos"] = center - R @ v3(0, 0, -depth * 0.5)
    print(f"  {L['tag']}: {np.round(L['pos'], 3)}")
    # the housing under the light: Euler(90,0,0), scale s, face at the light
    Rh = euler(90, 0, 0)
    hpos = -v3(0, 0, 1) * (lb_max[1] * s_l) + Rh @ (-v3(lamp["center"][0], 0, lamp["center"][2]) * s_l)
    pts = L["pos"] + (hpos + (lamp["V"] * s_l) @ Rh.T) @ L["R"].T
    nrm = lamp["N"] @ (L["R"] @ Rh).T if lamp["N"] is not None else None
    add(f"LampHousing_{L['kind']}_{len([p for p in parts if p['name'].startswith('LampHousing')])+1:02d}", lamp, pts, nrm, lamp["T"])
print(f"  {len(lights)} lights, {moved} moved flush onto the hull")

# ---- the truck's own transform (TowTruck.Build), its middle at the origin ------------------------------------------------
R_truck = euler(0, TruckYaw, 0) @ euler(0, 90, 0)
offset = -(R_truck @ (truck["center"] * TruckScale))
def to_world(p): return (p * TruckScale) @ R_truck.T + offset
def dir_world(d): return norm(d @ R_truck.T) if d.ndim == 1 else d @ R_truck.T

# ---- glTF (.glb): Unity (left-handed) -> glTF (right-handed): z flipped, triangle winding reversed --------------------------
def to_gltf(p): q = np.array(p, dtype=np.float64); q[..., 2] *= -1; return q
blob = bytearray(); views = []; accessors = []
def push(data, target=None):
    while len(blob) % 4: blob.append(0)
    off = len(blob); blob.extend(data); v = dict(buffer=0, byteOffset=off, byteLength=len(data))
    if target: v["target"] = target
    views.append(v); return len(views) - 1
def accessor(arr, comp, typ, target, minmax=False):
    a = np.ascontiguousarray(arr); vi = push(a.tobytes(), target)
    acc = dict(bufferView=vi, componentType=comp, count=int(a.shape[0]), type=typ)
    if minmax: acc["min"] = a.min(axis=0).tolist(); acc["max"] = a.max(axis=0).tolist()
    accessors.append(acc); return len(accessors) - 1

images, textures, materials, mat_index = [], [], [], {}
def material(src):
    mat = src["mat"]; key = mat.m_Name if mat is not None else "none"
    if key in mat_index: return mat_index[key]
    m = dict(name=key, pbrMetallicRoughness=dict(metallicFactor=0.3, roughnessFactor=0.6), doubleSided=True)
    png = texture_png(mat) if mat is not None else None
    if png:
        vi = push(png[1]); images.append(dict(name=png[0], bufferView=vi, mimeType="image/png"))
        textures.append(dict(source=len(images) - 1)); m["pbrMetallicRoughness"]["baseColorTexture"] = dict(index=len(textures) - 1)
    materials.append(m); mat_index[key] = len(materials) - 1; return mat_index[key]

meshes, nodes = [], []
for p in parts:
    used = np.unique(p["T"].ravel()); remap = -np.ones(len(p["V"]), dtype=np.int64); remap[used] = np.arange(len(used))
    pos = to_gltf(to_world(p["V"][used])).astype(np.float32)
    attrs = dict(POSITION=accessor(pos, 5126, "VEC3", 34962, True))
    if p["N"] is not None:
        nn = to_gltf(dir_world(p["N"][used])); nn /= np.maximum(np.linalg.norm(nn, axis=1, keepdims=True), 1e-9)
        attrs["NORMAL"] = accessor(nn.astype(np.float32), 5126, "VEC3", 34962)
    src = p["src"]
    if src["UV"] is not None:
        uv = src["UV"][used][:, :2].copy(); uv[:, 1] = 1 - uv[:, 1]; attrs["TEXCOORD_0"] = accessor(uv.astype(np.float32), 5126, "VEC2", 34962)
    idx = remap[p["T"]][:, [0, 2, 1]].astype(np.uint32).ravel()
    prim = dict(attributes=attrs, indices=accessor(idx.reshape(-1, 1), 5125, "SCALAR", 34963), material=material(src))
    meshes.append(dict(name=p["name"], primitives=[prim])); nodes.append(dict(name=p["name"], mesh=len(meshes) - 1))

def quat_from_mat(m):
    t = np.trace(m)
    if t > 0: s = np.sqrt(t + 1) * 2; return [(m[2, 1] - m[1, 2]) / s, (m[0, 2] - m[2, 0]) / s, (m[1, 0] - m[0, 1]) / s, 0.25 * s]
    i = int(np.argmax(np.diag(m)))
    if i == 0: s = np.sqrt(1 + m[0, 0] - m[1, 1] - m[2, 2]) * 2; return [0.25 * s, (m[0, 1] + m[1, 0]) / s, (m[0, 2] + m[2, 0]) / s, (m[2, 1] - m[1, 2]) / s]
    if i == 1: s = np.sqrt(1 + m[1, 1] - m[0, 0] - m[2, 2]) * 2; return [(m[0, 1] + m[1, 0]) / s, 0.25 * s, (m[1, 2] + m[2, 1]) / s, (m[0, 2] - m[2, 0]) / s]
    s = np.sqrt(1 + m[2, 2] - m[0, 0] - m[1, 1]) * 2; return [(m[0, 2] + m[2, 0]) / s, (m[1, 2] + m[2, 1]) / s, 0.25 * s, (m[1, 0] - m[0, 1]) / s]
light_defs = []
for i, L in enumerate(lights):
    pos = to_gltf(to_world(L["pos"])); d = to_gltf(dir_world(L["dir"]))
    z = -norm(d); up = np.array([0, 1, 0.0]) if abs(z[1]) < 0.9 else np.array([1, 0, 0.0])
    x = norm(np.cross(up, z)); y = np.cross(z, x)
    light_defs.append(dict(name=L["kind"], type="spot", color=[1, 0.96, 0.88] if L["head"] else [0.92, 0.95, 1], intensity=L["lumens"] / (4 * np.pi),
                           range=L["range"], spot=dict(innerConeAngle=0.0, outerConeAngle=float(np.radians(L["angle"] / 2)))))
    nodes.append(dict(name=f"{L['kind']}_{i + 1:02d}", translation=pos.tolist(), rotation=[float(v) for v in quat_from_mat(np.column_stack([x, y, z]))],
                      extensions=dict(KHR_lights_punctual=dict(light=i))))

root_node = dict(name="SpaceTowTruck_Beulah", children=list(range(len(nodes))))
nodes.append(root_node)
gltf = dict(asset=dict(version="2.0", generator="TheExpanse offline truck build"), scene=0,
            scenes=[dict(name="Space Tow Truck", nodes=[len(nodes) - 1])], nodes=nodes, meshes=meshes, materials=materials,
            accessors=accessors, bufferViews=views, buffers=[dict(byteLength=0)], extensionsUsed=["KHR_lights_punctual"],
            extensions=dict(KHR_lights_punctual=dict(lights=light_defs)))
if images: gltf["images"] = images; gltf["textures"] = textures
while len(blob) % 4: blob.append(0)
gltf["buffers"][0]["byteLength"] = len(blob)
js = json.dumps(gltf).encode()
while len(js) % 4: js += b" "
with open(OUT, "wb") as f:
    f.write(struct.pack("<III", 0x46546C67, 2, 12 + 8 + len(js) + 8 + len(blob)))
    f.write(struct.pack("<II", len(js), 0x4E4F534A)); f.write(js)
    f.write(struct.pack("<II", len(blob), 0x004E4942)); f.write(blob)
print("wrote", OUT, f"{os.path.getsize(OUT) / 1e6:.1f} MB:", len(parts), "meshes,", len(lights), "lights,", len(images), "textures")
