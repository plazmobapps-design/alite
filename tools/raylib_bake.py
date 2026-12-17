"""Rewrites a skinned glb so raylib 5.5 plays it correctly.

raylib takes each joint's bind pose from the node hierarchy (not the inverse bind matrices), ignores nodes above
the joints when animating, skips child offsets when composing a parent's scale, and leaves unkeyed joints at the
node rest pose. So: every joint's rest TRS becomes its true bind pose (from the IBMs, in the space raylib puts the
vertices in: mesh node world), the scale is pulled out of the chain, and every clip is resampled at 30 fps with
explicit translation + rotation channels for every joint, computed with standard glTF semantics.
"""
import json, struct, sys
import numpy as np

def q2m(q):
    x, y, z, w = q
    return np.array([[1 - 2*(y*y + z*z), 2*(x*y - z*w), 2*(x*z + y*w)],
                     [2*(x*y + z*w), 1 - 2*(x*x + z*z), 2*(y*z - x*w)],
                     [2*(x*z - y*w), 2*(y*z + x*w), 1 - 2*(x*x + y*y)]])

def m2q(m):
    t = np.trace(m)
    if t > 0:
        s = np.sqrt(t + 1.0) * 2; w = 0.25 * s
        x = (m[2, 1] - m[1, 2]) / s; y = (m[0, 2] - m[2, 0]) / s; z = (m[1, 0] - m[0, 1]) / s
    elif m[0, 0] > m[1, 1] and m[0, 0] > m[2, 2]:
        s = np.sqrt(1.0 + m[0, 0] - m[1, 1] - m[2, 2]) * 2
        w = (m[2, 1] - m[1, 2]) / s; x = 0.25 * s; y = (m[0, 1] + m[1, 0]) / s; z = (m[0, 2] + m[2, 0]) / s
    elif m[1, 1] > m[2, 2]:
        s = np.sqrt(1.0 + m[1, 1] - m[0, 0] - m[2, 2]) * 2
        w = (m[0, 2] - m[2, 0]) / s; x = (m[0, 1] + m[1, 0]) / s; y = 0.25 * s; z = (m[1, 2] + m[2, 1]) / s
    else:
        s = np.sqrt(1.0 + m[2, 2] - m[0, 0] - m[1, 1]) * 2
        w = (m[1, 0] - m[0, 1]) / s; x = (m[0, 2] + m[2, 0]) / s; y = (m[1, 2] + m[2, 1]) / s; z = 0.25 * s
    q = np.array([x, y, z, w]); return q / np.linalg.norm(q)

def trs(t, r, s):
    m = np.eye(4); m[:3, :3] = q2m(r) * np.array(s)[None, :]; m[:3, 3] = t; return m

def split(m):
    """World matrix -> (uniform scale, rotation 3x3, translation)."""
    lin = m[:3, :3]
    s = np.cbrt(abs(np.linalg.det(lin)))
    r = lin / s
    u, _, vt = np.linalg.svd(r); r = u @ vt   # re-orthonormalise
    return s, r, m[:3, 3].copy()

def slerp(a, b, f):
    a = np.array(a); b = np.array(b)
    d = np.dot(a, b)
    if d < 0: b = -b; d = -d
    if d > 0.9995: q = a + (b - a) * f; return q / np.linalg.norm(q)
    th = np.arccos(d); return (np.sin((1 - f) * th) * a + np.sin(f * th) * b) / np.sin(th)

def run(src, dst, fps=30.0):
    d = open(src, 'rb').read()
    jlen = struct.unpack_from('<I', d, 12)[0]
    g = json.loads(d[20:20 + jlen])
    blen = struct.unpack_from('<I', d, 20 + jlen)[0]
    binb = bytearray(d[28 + jlen: 28 + jlen + blen])

    def read_acc(i):
        a = g['accessors'][i]; bv = g['bufferViews'][a['bufferView']]
        n = {'SCALAR': 1, 'VEC3': 3, 'VEC4': 4, 'MAT4': 16}[a['type']]
        assert a['componentType'] == 5126
        off = bv.get('byteOffset', 0) + a.get('byteOffset', 0)
        stride = bv.get('byteStride', n * 4)
        return np.array([struct.unpack_from('<%df' % n, binb, off + k * stride) for k in range(a['count'])])

    nodes = g['nodes']
    parent = {c: i for i, n in enumerate(nodes) for c in n.get('children', [])}
    def local(i): n = nodes[i]; return trs(n.get('translation', [0, 0, 0]), n.get('rotation', [0, 0, 0, 1]), n.get('scale', [1, 1, 1]))
    def world_rest(i):
        m = local(i)
        while i in parent: i = parent[i]; m = local(i) @ m
        return m

    skin = g['skins'][0]
    joints = skin['joints']
    jset = set(joints)
    ibm = read_acc(skin['inverseBindMatrices']).reshape(-1, 4, 4).transpose(0, 2, 1)   # column-major
    mesh_node = next(i for i, n in enumerate(nodes) if n.get('skin') == 0)
    A_mesh = world_rest(mesh_node)
    jparent = {j: parent.get(j) for j in joints}
    above = {}   # world of the non-joint ancestors of each root joint
    for j in joints:
        if jparent[j] not in jset:
            p = jparent[j]; above[j] = world_rest(p) if p is not None else np.eye(4)

    # Bind pose in raylib's vertex space
    bind = {j: A_mesh @ np.linalg.inv(ibm[k]) for k, j in enumerate(joints)}

    def to_locals(worlds):
        out = {}
        for j in joints:
            s, r, t = split(worlds[j])
            p = jparent[j]
            if p in jset:
                sp, rp, tp = split(worlds[p])
                out[j] = (rp.T @ (t - tp), m2q(rp.T @ r), 1.0)
            else:
                out[j] = (t, m2q(r), 1.0)   # the chain's uniform scale cancels in W * inv(B); raylib mishandles it
        return out

    rest = to_locals(bind)
    for j, (t, q, s) in rest.items():
        nodes[j]['translation'] = [float(x) for x in t]
        nodes[j]['rotation'] = [float(x) for x in q]
        nodes[j]['scale'] = [float(s)] * 3

    # Resample every clip with glTF semantics (original rests for unkeyed joints)
    orig = json.loads(d[20:20 + jlen])['nodes']
    def olocal_trs(i): n = orig[i]; return list(n.get('translation', [0, 0, 0])), list(n.get('rotation', [0, 0, 0, 1])), list(n.get('scale', [1, 1, 1]))
    new_anims = []
    extra = bytearray()
    new_views, new_accs = [], []
    base_view = len(g['bufferViews']); base_acc = len(g['accessors'])

    def add_acc(arr, typ, with_minmax=False):
        nonlocal extra
        arr = np.asarray(arr, dtype=np.float32)
        while (len(binb) + len(extra)) % 4: extra.append(0)
        off = len(binb) + len(extra)
        extra += arr.tobytes()
        new_views.append({'buffer': 0, 'byteOffset': off, 'byteLength': arr.nbytes})
        acc = {'bufferView': base_view + len(new_views) - 1, 'componentType': 5126, 'count': int(arr.shape[0]), 'type': typ}
        if with_minmax: acc['min'] = [float(arr.min())]; acc['max'] = [float(arr.max())]
        new_accs.append(acc)
        return base_acc + len(new_accs) - 1

    seen = set()
    for an in g.get('animations', []):
        name = an.get('name', '')
        short = name.split('|', 1)[-1]
        if short in seen: continue
        seen.add(short)
        tracks = {}
        tmax = 0.0
        for ch in an['channels']:
            sm = an['samplers'][ch['sampler']]
            ts = read_acc(sm['input'])[:, 0]; vs = read_acc(sm['output'])
            tracks[(ch['target']['node'], ch['target']['path'])] = (ts, vs)
            tmax = max(tmax, float(ts[-1]))
        nfr = max(2, int(round(tmax * fps)) + 1)
        times = np.linspace(0.0, tmax, nfr)
        def sample(node, path, t, default):
            tr = tracks.get((node, path))
            if tr is None: return default
            ts, vs = tr
            if t <= ts[0]: return list(vs[0])
            if t >= ts[-1]: return list(vs[-1])
            k = int(np.searchsorted(ts, t)) - 1
            f = (t - ts[k]) / max(ts[k + 1] - ts[k], 1e-9)
            if path == 'rotation': return list(slerp(vs[k], vs[k + 1], f))
            return list(vs[k] + (vs[k + 1] - vs[k]) * f)
        per_t = {j: [] for j in joints}
        per_r = {j: [] for j in joints}
        for t in times:
            worlds = {}
            def wj(j):
                if j in worlds: return worlds[j]
                ot, orr, os_ = olocal_trs(j)
                m = trs(sample(j, 'translation', t, ot), sample(j, 'rotation', t, orr), sample(j, 'scale', t, os_))
                p = jparent[j]
                m = (wj(p) if p in jset else above[j]) @ m
                worlds[j] = m; return m
            for j in joints: wj(j)
            loc = to_locals(worlds)
            for j in joints:
                per_t[j].append(loc[j][0]); per_r[j].append(loc[j][1])
        tin = add_acc(times.reshape(-1, 1), 'SCALAR', True)
        samplers, channels = [], []
        for j in joints:
            rq = np.array(per_r[j])
            for k in range(1, len(rq)):
                if np.dot(rq[k], rq[k - 1]) < 0: rq[k] = -rq[k]
            for path, data, typ in (('translation', np.array(per_t[j]), 'VEC3'), ('rotation', rq, 'VEC4')):
                samplers.append({'input': tin, 'output': add_acc(data, typ), 'interpolation': 'LINEAR'})
                channels.append({'sampler': len(samplers) - 1, 'target': {'node': j, 'path': path}})
        new_anims.append({'name': short, 'samplers': samplers, 'channels': channels})

    g['animations'] = new_anims
    g['bufferViews'] += new_views
    g['accessors'] += new_accs
    # Nodes above the root joints no longer matter to raylib; make them identity so other viewers agree
    for j in joints:
        p = jparent[j]
        while p is not None and p not in jset:
            nodes[p]['translation'] = [0, 0, 0]; nodes[p]['rotation'] = [0, 0, 0, 1]; nodes[p]['scale'] = [1, 1, 1]
            p = parent.get(p)
    binb += extra
    while len(binb) % 4: binb.append(0)
    g['buffers'][0]['byteLength'] = len(binb)
    js = json.dumps(g, separators=(',', ':')).encode()
    js += b' ' * ((4 - len(js) % 4) % 4)
    out = bytearray(b'glTF') + struct.pack('<II', 2, 12 + 8 + len(js) + 8 + len(binb))
    out += struct.pack('<I', len(js)) + b'JSON' + js + struct.pack('<I', len(binb)) + b'BIN\x00' + binb
    open(dst, 'wb').write(out)
    print(dst, 'joints', len(joints), 'clips', len(new_anims), 'bytes', len(out))

if __name__ == '__main__':
    run(sys.argv[1], sys.argv[2])
