"""baseball_mocap.py: real ballplayers' motion -> the baseball moves (BaseballHero), baked to Unity/Assets/Scripts/Baseball/BaseballMocap.Data.cs.

Source: the CMU Graphics Lab Motion Capture Database (mocap.cs.cmu.edu; "The data used in this project was obtained from mocap.cs.cmu.edu.
The database was created with funding from NSF EIA-0196217."; free for research and commercial use, not to be resold), in B. Hahne's
MotionBuilder-friendly BVH conversion (github.com/Shriinivas/cmubvh). Fetch the trials into blender/cmubaseball/ (gitignored):
124_01/02 baseball pitch, 124_07 baseball swing, 124_11 two-foot jump, 140_01 get up face down (and the others listed in CLIPS).

Each move is cut from its trial, its events found (front foot down, release, contact ...) and retimed onto the game's own clock for
that move (the swing's 0..1 with contact at .5, the delivery's seconds with the ball out at BaseballPitch.Windup, the throw's 0..1 with
the release at ThrowRelease ...). Every sample becomes one BaseballHero.Pose: the hips' offset and turn/lean/roll, the chest's turn,
bend and roll above them, each foot's ball (where it pivots), heel and toe turn and knee direction, each hand's reach from its
shoulder in arm lengths with the elbow's direction, and which way the fingers and the palm face. Lengths are in leg lengths (hip
joint to the ground) so the hero scales them by its own legs; reaches in arm lengths. Frames: Unity's (x right, y up, z ahead,
left-handed; the BVH's x is mirrored), in the move's own frame (see each move).

python3 blender/scripts/baseball_mocap.py            bake the C# data from the Tripo moves (one set per rigged Tripo body)
python3 blender/scripts/baseball_mocap.py cmu        bake it from the CMU trials instead (the same set for both bodies)
python3 blender/scripts/baseball_mocap.py report swing Hips,HipsYaw [female]   print a move's events and samples
"""
import math, os, sys
import numpy as np

REPO = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
CMU = os.path.join(REPO, 'blender', 'cmubaseball')
TRIPO = os.path.join(REPO, 'blender', 'tripobaseball')
OUT = os.path.join(REPO, 'Unity', 'Assets', 'Scripts', 'Baseball', 'BaseballMocap.Data.cs')


# ---------------------------------------------------------------------------------------------------------------- BVH
def _rot(axis, deg):
    a = math.radians(deg); c, s = math.cos(a), math.sin(a)
    if axis == 'X': return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])
    if axis == 'Y': return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
    return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]])


class Bvh:
    """A BVH file's skeleton and frames; world(f) = {joint: (position, rotation)} in the file's own (right-handed, y up) frame."""

    def __init__(self, path):
        head, motion = open(path).read().split('MOTION')
        self.names, self.parent, self.offset, self.channels, self.ends = [], [], [], [], {}
        cur = -1
        lines = [l.strip() for l in head.splitlines() if l.strip()]
        i = 0
        while i < len(lines):
            l = lines[i]
            if l.startswith(('ROOT', 'JOINT')):
                self.names.append(l.split()[1]); self.parent.append(cur); self.offset.append(np.zeros(3)); self.channels.append([])
                cur = len(self.names) - 1
            elif l.startswith('End Site'):
                self.ends[cur] = np.array([float(v) for v in lines[i + 2].split()[1:4]]); i += 4; continue
            elif l.startswith('OFFSET'): self.offset[cur] = np.array([float(v) for v in l.split()[1:4]])
            elif l.startswith('CHANNELS'): self.channels[cur] = l.split()[2:]
            elif l == '}': cur = self.parent[cur]
            i += 1
        rows = motion.strip().splitlines()
        self.frames = int(rows[0].split()[1]); self.fps = 1 / float(rows[1].split()[2])
        self.data = np.array([[float(v) for v in r.split()] for r in rows[2:2 + self.frames]])
        self._cache = {}

    def world(self, f):
        if f in self._cache: return self._cache[f]
        row, c = self.data[f], 0
        pos, rot, out = [None] * len(self.names), [None] * len(self.names), {}
        for j, n in enumerate(self.names):
            R, t = np.eye(3), self.offset[j].copy()
            for ch in self.channels[j]:
                v = row[c]; c += 1
                if ch.endswith('position'): t['XYZ'.index(ch[0])] += v
                else: R = R @ _rot(ch[0], v)
            p = self.parent[j]
            if p < 0: pos[j], rot[j] = t, R
            else: pos[j], rot[j] = pos[p] + rot[p] @ t, rot[p] @ R
            out[n] = (pos[j], rot[j])
        for j, e in self.ends.items(): out[self.names[j] + '_end'] = (pos[j] + rot[j] @ e, rot[j])
        self._cache[f] = out
        return out


class TripoClip:
    """A Tripo motion on a rigged Tripo body (blender/scripts/baseball_tripo_dump.py's npz) read as a Bvh: the same names (Mixamo's
    are the CMU conversion's), frame 0 the rig's T-pose rest, metres instead of centimetres (every length is in leg lengths)."""

    def __init__(self, path, mirror=False):
        z = np.load(path)
        self.names = [str(n) for n in z['names']]
        self.parent = [int(p) for p in z['parent']]
        self.pos, self.rotm = z['pos'], z['rot']
        if mirror:   # the other hand's move: left and right swap, x flips (a left-handed swing -> a right-handed one)
            sw = lambda n: n.replace('Left', '#').replace('Right', 'Left').replace('#', 'Right')
            self.names = [sw(n) for n in self.names]
            M = np.diag([-1.0, 1, 1])
            self.pos = self.pos * np.array([-1.0, 1, 1]); self.rotm = M @ self.rotm @ M
        # turn the whole clip about the upright so the rest pose faces +z as the CMU actors' T pose does (his right toward -x
        # before U's mirror): M() then measures turns from a body facing the same way, as the move frames expect
        ix0 = {n: j for j, n in enumerate(self.names)}
        r = self.pos[0, ix0['RightArm']] - self.pos[0, ix0['LeftArm']]
        a = math.atan2(r[2], r[0]) - math.atan2(0, -1)
        c, s_ = math.cos(a), math.sin(a)
        Q = np.array([[c, 0, s_], [0, 1, 0], [-s_, 0, c]])
        self.pos = self.pos @ Q.T; self.rotm = Q @ self.rotm
        self.fps = float(z['fps']); self.frames = self.pos.shape[0]
        rest = self.pos[0]
        self.offset = [rest[j] - (rest[p] if p >= 0 else 0) for j, p in enumerate(self.parent)]
        ix = {n: j for j, n in enumerate(self.names)}
        self.alias = {'LeftToeBase_end': ix['LeftToe_End'], 'RightToeBase_end': ix['RightToe_End'],
                      'LThumb_end': ix['LeftHandThumb4'], 'RThumb_end': ix['RightHandThumb4']}
        self._cache = {}

    def world(self, f):
        if f in self._cache: return self._cache[f]
        out = {n: (self.pos[f, j], self.rotm[f, j]) for j, n in enumerate(self.names)}
        for k, j in self.alias.items(): out[k] = (self.pos[f, j], self.rotm[f, j])
        self._cache[f] = out
        return out


def U(v):
    """BVH (right-handed) -> Unity (left-handed): mirror x. The actor's left stays the hero's left."""
    return np.array([-v[0], v[1], v[2]])


def unit(v):
    n = np.linalg.norm(v)
    return v / n if n > 1e-9 else v


# ---------------------------------------------------------------------------------------------------------------- a trial
class Trial:
    def __init__(self, name, mirror=False):
        self.name = name
        # 'tripo/<sex>/<move>': a Tripo motion on that rigged Tripo body; else a CMU trial
        self.b = TripoClip(os.path.join(TRIPO, name[6:] + '.npz'), mirror) if name.startswith('tripo/') else Bvh(os.path.join(CMU, name + '.bvh'))
        self.fps = self.b.fps
        o = dict(zip(self.b.names, self.b.offset))
        # leg = hip joint .. knee .. ankle, + the ankle's height standing; arm = shoulder .. elbow .. wrist
        self.thigh = (np.linalg.norm(o['LeftLeg']) + np.linalg.norm(o['RightLeg'])) / 2
        self.shin = (np.linalg.norm(o['LeftFoot']) + np.linalg.norm(o['RightFoot'])) / 2
        self.arm = (np.linalg.norm(o['LeftForeArm']) + np.linalg.norm(o['LeftHand']) + np.linalg.norm(o['RightForeArm']) + np.linalg.norm(o['RightHand'])) / 2
        t = self.b.world(0)
        self.rest = {n: r for n, (p, r) in t.items()}
        # the ground: the toes' tips, low over the whole trial
        tips = [min(self.b.world(f)['LeftToeBase_end'][0][1], self.b.world(f)['RightToeBase_end'][0][1]) for f in range(1, self.b.frames, 4)]
        self.ground = float(np.percentile(tips, 3))
        ankles = [self.b.world(f)['LeftFoot'][0][1] - self.ground for f in range(1, self.b.frames, 4)]
        self.ankleH = float(np.percentile(ankles, 10))
        balls = [self.b.world(f)['LeftToeBase'][0][1] - self.ground for f in range(1, self.b.frames, 4)]
        self.ballH = float(np.percentile(balls, 10))
        self.leg = self.thigh + self.shin + self.ankleH
        # each foot's line (ankle -> ball) in the T pose (frame 0)
        self.hipsStand = self.leg - o['LeftUpLeg'][1]      # the hips over straight legs
        self.foot0 = {s: U(t[s + 'ToeBase'][0] - t[s + 'Foot'][0]) for s in ('Left', 'Right')}

    def P(self, f, j):
        """Joint j's position at frame f (Unity axes, file units, the ground at y = 0)."""
        p = U(self.b.world(f)[j][0]); p[1] -= self.ground
        return p

    def M(self, f, j):
        """Joint j's turn since the T pose (Unity axes), as a function on directions."""
        R = self.b.world(f)[j][1] @ self.rest[j].T
        return lambda v: U(R @ U(v))


# ---------------------------------------------------------------------------------------------------------------- one pose
FIELDS = ['Hips', 'HipsYaw', 'Lean', 'HipsRoll', 'ChestYaw', 'ChestPitch', 'ChestRoll',
          'BallL', 'BallR', 'HeelL', 'HeelR', 'ToeL', 'ToeR', 'KneeL', 'KneeR',
          'ReachL', 'ReachR', 'ElbowL', 'ElbowR', 'FingersL', 'PalmL', 'FingersR', 'PalmR']
VEC = {'Hips', 'BallL', 'BallR', 'KneeL', 'KneeR', 'ReachL', 'ReachR', 'ElbowL', 'ElbowR', 'FingersL', 'PalmL', 'FingersR', 'PalmR'}


def yaw_of_right(r):
    return math.degrees(math.atan2(-r[2], r[0]))


def tilt(u, yaw):
    """(pitch forward, roll to the left) of an up vector in the frame turned `yaw` degrees."""
    a = math.radians(yaw)
    f, r = np.array([math.sin(a), 0, math.cos(a)]), np.array([math.cos(a), 0, -math.sin(a)])
    u = unit(u)
    return math.degrees(math.atan2(u @ f, u[1])), math.degrees(math.asin(np.clip(-(u @ r), -1, 1)))


class Frame:
    """A move's own frame: origin (file units, ground) and its x axis (right); z = ahead."""

    def __init__(self, origin, xaxis):
        x = np.array([xaxis[0], 0, xaxis[2]]); self.x = unit(x)
        self.z = np.cross(self.x, [0, 1, 0]); self.o = np.array([origin[0], 0, origin[2]])

    def p(self, v): d = v - self.o; return np.array([d @ self.x, d[1], d @ self.z])
    def d(self, v): return np.array([v @ self.x, v[1], v @ self.z])


def pose(tr, f, fr):
    """Frame f of trial tr as a Pose, in move frame fr. Lengths in leg lengths."""
    P = lambda j: fr.p(tr.P(f, j))
    D = fr.d
    L = tr.leg
    o = {}
    hip = (P('LeftUpLeg') + P('RightUpLeg')) / 2
    hips = P('Hips')
    o['Hips'] = (hips - np.array([0, tr.hipsStand, 0])) / L
    mh, mc = tr.M(f, 'Hips'), tr.M(f, 'Spine1')
    rh, uh = D(mh([1, 0, 0])), D(mh([0, 1, 0]))
    rc, uc = D(mc([1, 0, 0])), D(mc([0, 1, 0]))
    o['HipsYaw'] = yaw_of_right(rh)
    o['Lean'], o['HipsRoll'] = tilt(uh, o['HipsYaw'])
    o['ChestYaw'] = o['HipsYaw'] + ((yaw_of_right(rc) - o['HipsYaw'] + 180) % 360 - 180)
    cp, cr = tilt(uc, o['ChestYaw'])
    ip, ir = tilt(uh, o['ChestYaw'])     # what the hips' tilt already gives the chest
    o['ChestPitch'], o['ChestRoll'] = cp - ip, cr - ir
    for s, k in (('Left', 'L'), ('Right', 'R')):
        ankle, ball = P(s + 'Foot'), P(s + 'ToeBase')
        fv, f0 = ball - ankle, tr.foot0[s]
        o['Ball' + k] = np.array([ball[0], ball[1] - tr.ballH, ball[2]]) / L
        pitch = math.degrees(math.atan2(-fv[1], math.hypot(fv[0], fv[2])))
        pitch0 = math.degrees(math.atan2(-f0[1], math.hypot(f0[0], f0[2])))
        o['Heel' + k] = pitch - pitch0
        # the heading off the foot's own side axis (still good when the foot stands up on its toes); 0 = as the T pose stands it
        o['Toe' + k] = yaw_of_right(D(tr.M(f, s + 'Foot')([1, 0, 0])))
        o['Knee' + k] = unit(P(s + 'Leg') - P(s + 'UpLeg'))
        sh, el, wr = P(s + 'Arm'), P(s + 'ForeArm'), P(s + 'Hand')
        o['Reach' + k] = (wr - sh) / tr.arm
        o['Elbow' + k] = unit(el - sh)
        fing = unit(P(s + 'HandIndex1') - wr)
        thumb = unit(P(('LThumb' if s == 'Left' else 'RThumb') + '_end') - wr)
        palm = np.cross(fing, thumb) if s == 'Left' else np.cross(thumb, fing)
        # (in Unity's mirrored axes the cross products swap sides: the left palm is thumb x fingers)
        palm = -palm
        o['Fingers' + k], o['Palm' + k] = fing, unit(palm - (palm @ fing) * fing)
    o['_hip'] = hip / L
    o['_wristL'], o['_wristR'] = P('LeftHand') / L, P('RightHand') / L
    o['_shL'], o['_shR'] = P('LeftArm') / L, P('RightArm') / L
    return o


# ---------------------------------------------------------------------------------------------------------------- a move
LAYOUT = [('Hips', 3), ('HipsYaw', 1), ('Lean', 1), ('HipsRoll', 1), ('ChestYaw', 1), ('ChestPitch', 1), ('ChestRoll', 1),
          ('BallL', 3), ('BallR', 3), ('HeelL', 1), ('HeelR', 1), ('ToeL', 1), ('ToeR', 1), ('KneeL', 3), ('KneeR', 3),
          ('ReachL', 3), ('ReachR', 3), ('ElbowL', 3), ('ElbowR', 3), ('FingersL', 3), ('PalmL', 3), ('FingersR', 3), ('PalmR', 3),
          ('_wristL', 3), ('_wristR', 3)]
STRIDE = sum(n for _, n in LAYOUT)
ANGLES = {'HipsYaw', 'ChestYaw', 'ToeL', 'ToeR'}


def channels(tr, frames, fr):
    """The pose channels over a run of frames (one row per frame), yaws unwrapped, smoothed a touch (sigma 1 frame)."""
    rows = []
    for f in frames:
        o = pose(tr, f, fr)
        rows.append(np.concatenate([np.atleast_1d(np.asarray(o[k], float)) for k, _ in LAYOUT]))
    a = np.array(rows)
    c = 0
    for k, n in LAYOUT:
        if k in ANGLES: a[:, c] = np.degrees(np.unwrap(np.radians(a[:, c])))
        c += n
    g = np.exp(-.5 * np.arange(-3, 4) ** 2); g /= g.sum()
    pad = np.pad(a, ((3, 3), (0, 0)), mode='edge')
    return np.array([(pad[i:i + 7] * g[:, None]).sum(0) for i in range(len(a))])


def monotone(xs, ys):
    """A smooth curve through (xs, ys) that never turns back (Fritsch-Carlson)."""
    xs, ys = np.asarray(xs, float), np.asarray(ys, float)
    d = np.diff(ys) / np.diff(xs)
    m = np.concatenate([[d[0]], (d[:-1] + d[1:]) / 2, [d[-1]]])
    for i in range(len(d)):
        if d[i] == 0: m[i] = m[i + 1] = 0; continue
        a, b = m[i] / d[i], m[i + 1] / d[i]
        if a * a + b * b > 9: t = 3 / math.hypot(a, b); m[i], m[i + 1] = t * a * d[i], t * b * d[i]

    def f(x):
        i = int(np.clip(np.searchsorted(xs, x) - 1, 0, len(xs) - 2))
        h = xs[i + 1] - xs[i]; u = (x - xs[i]) / h
        h00, h10, h01, h11 = 2 * u ** 3 - 3 * u ** 2 + 1, u ** 3 - 2 * u ** 2 + u, -2 * u ** 3 + 3 * u ** 2, u ** 3 - u ** 2
        return h00 * ys[i] + h10 * h * m[i] + h01 * ys[i + 1] + h11 * h * m[i + 1]
    return f


def sample(chan, f0, frame):
    """Channels at a fractional frame (linear between the captured frames)."""
    x = np.clip(frame - f0, 0, len(chan) - 1.001); i = int(x); u = x - i
    return chan[i] * (1 - u) + chan[i + 1] * u


def get(row, key):
    c = 0
    for k, n in LAYOUT:
        if k == key: return row[c:c + n] if n > 1 else row[c]
        c += n


def put(row, key, v):
    c = 0
    for k, n in LAYOUT:
        if k == key:
            row[c:c + n] = v; return
        c += n


def wrist_speed(tr, side, f):
    return np.linalg.norm(tr.P(f + 1, side + 'Hand') - tr.P(f - 1, side + 'Hand')) / tr.leg * tr.fps / 2


class Move:
    def __init__(self, name, doc, times, rows): self.name, self.doc, self.times, self.rows = name, doc, np.asarray(times), np.asarray(rows)


def retimed(tr, fr, events, clock, f0, f1):
    """Samples on the move's clock: `events` pins clock values to captured frames, a monotone curve between them."""
    chan = grounded(channels(tr, range(f0, f1 + 1), fr))
    warp = monotone([c for c, _ in events], [f for _, f in events])
    return [sample(chan, f0, warp(c)) for c in clock], chan


def grounded(chan):
    """The floor as this stretch of the trial stands on it: the balls of the feet at 0 where they are planted (the trial's floor
    estimate is off by a few centimetres here and there)."""
    low = np.percentile([min(get(r, 'BallL')[1], get(r, 'BallR')[1]) for r in chan], 8)
    for r in chan:
        for k in ('Hips', 'BallL', 'BallR', '_wristL', '_wristR'):
            v = get(r, k).copy(); v[1] -= low; put(r, k, v)
    return chan


# ---- the batter (124_07, the first swing): right-handed; his frame: the pitcher at -x, the plate at +z
def swing():
    tr = Trial('124_07')
    st = 262
    fl, frt = tr.P(st, 'LeftFoot'), tr.P(st, 'RightFoot')
    fr = Frame((fl + frt) / 2, -(fl - frt))
    # the front foot's kick up and down, the hips firing, contact (the hips brace: their turn stalls), the wrap and the finish
    events = [(0, 250), (.2, 294), (.28, 318), (.4, 328), (.5, 340), (.6, 354), (.78, 376), (1, 405)]
    clock = np.linspace(0, 1, 81)
    rows, _ = retimed(tr, fr, events, clock, 240, 420)
    return Move('Swing', 'the swing, 0 stance .. .5 contact .. 1 finish', clock, rows)


# ---- the pitcher (124_02, the first pitch): his frame: home plate at +z, the pivot (right) foot at z = -.18. The capture winds up
# with a rocker step back; the game's delivery is quicker (the ball out 1.15 s in), so it goes from the set (feet together, side on)
# straight into the leg lift where the rocker step brings the foot back past the same spot, blended over the first quarter second.
def delivery():
    tr = Trial('124_02')
    set_f, start = 120, 280
    lift = max(range(300, 370), key=lambda f: tr.P(f, 'LeftToeBase')[1])
    strike = next(f for f in range(lift, 460) if tr.P(f, 'LeftToeBase')[1] - tr.P(set_f, 'LeftToeBase')[1] < .03 * tr.leg)
    # the ball goes as the hand comes through a little in front of the head (its speed peaks later, on the way down)
    release = next(f for f in range(strike, strike + 40) if tr.P(f, 'RightHand')[2] > tr.P(f, 'Head')[2] + .2 * tr.leg)
    down = next(f for f in range(release + 20, 560) if tr.P(f, 'RightToeBase')[1] - tr.P(set_f, 'RightToeBase')[1] < .03 * tr.leg)
    rb = tr.P(set_f, 'RightToeBase')
    fr = Frame(rb + np.array([0, 0, .18 * tr.leg]), np.array([1.0, 0, 0]))
    # (the lift to the release at the capture's own speed: the arm comes through as fast as it really did)
    events = [(0, start), (.55, lift), (1.15, release), (1.9, down + 12)]
    clock = np.linspace(0, 1.9, 77)
    rows, chan = retimed(tr, fr, events, clock, set_f - 10, down + 30)
    hold = chan[set_f - (set_f - 10)]
    for k, c in enumerate(clock):
        w = smooth(c / .25)
        rows[k] = hold * (1 - w) + rows[k] * w
    print('delivery: lift', lift, 'strike', strike, 'release', release, 'field', down, file=sys.stderr)
    return Move('Delivery', 'the pitching delivery, seconds: the set at 0, the leg lift, the foot down, the ball out at 1.15 (BaseballPitch.Windup), fielding at 1.9', clock, rows), (tr, release, strike)


def smooth(x):
    x = min(1.0, max(0.0, x))
    return x * x * (3 - 2 * x)


# ---- a fielder's throw (the same arm: the stride, the arm cocked, the release, the follow through): +z = the target. A fielder
# steps rather than kicks, so the front foot stays low until it lands.
def throw(tr, release, strike, xaxis=(1.0, 0, 0)):
    t0, t1 = release - round(.42 * tr.fps), min(tr.b.frames - 11, release + round(.36 * tr.fps))
    hz0 = tr.P(t0, 'Hips'); hz1 = tr.P(t1, 'Hips')
    o = hz0 + (hz1 - hz0) * .35          # the travel shared before and after the root (the body gathers back after)
    fr = Frame(o, np.array(xaxis))
    events = [(0, t0), (.54, release), (1, t1)]
    clock = np.linspace(0, 1, 41)
    rows, _ = retimed(tr, fr, events, clock, t0 - 10, t1 + 10)
    ks = (strike - t0) / (release - t0) * .54
    for r, c in zip(rows, clock):
        b = get(r, 'BallL').copy(); b[1] *= .3 + .7 * smooth(c / ks); put(r, 'BallL', b)
    return Move('Throw', 'the throw, 0 .. the ball out at .54 (ThrowRelease) .. 1', clock, rows)


def spin(r, deg, about):
    """A sample turned `deg` about the upright through `about` (the frame's x, z)."""
    a = math.radians(deg); c, s_ = math.cos(a), math.sin(a)
    turn = lambda v: np.array([v[0] * c + v[2] * s_, v[1], -v[0] * s_ + v[2] * c])
    for k, n in LAYOUT:
        if n != 3: continue
        v = get(r, k).copy()
        if k in ('Hips', 'BallL', 'BallR', '_wristL', '_wristR'):
            d = v - np.array([about[0], 0, about[1]]); d = turn(d); v = d + np.array([about[0], 0, about[1]])
        else: v = turn(v)
        put(r, k, v)
    for k in ANGLES: put(r, k, get(r, k) + deg)


# ---- the leap at the wall (124_05, a jump shot: a dip, up off both feet with both hands high): +z = the way he faces as he
# leaves the ground. The game lifts the root, so the lift off the ground comes out, and so do the drift and the turn in the air.
def leap():
    tr = Trial('124_05')
    feet = lambda f: min(tr.P(f, 'LeftToeBase')[1], tr.P(f, 'RightToeBase')[1])
    start = 354
    floor = feet(start)
    off = next(f for f in range(start, 420) if feet(f) > floor + .04 * tr.leg)
    land = next(f for f in range(off + 10, 480) if feet(f) < floor + .02 * tr.leg)
    peak = max(range(off, land), key=lambda f: tr.P(f, 'Hips')[1])
    fr = Frame(tr.P(off, 'Hips'), tr.M(off, 'Hips')([1, 0, 0]))
    events = [(0, start), (.2, off), (.53, peak), (.86, land), (1, land + 32)]
    clock = np.linspace(0, 1, 41)
    rows, chan = retimed(tr, fr, events, clock, start - 5, land + 45)
    warp = monotone([c for c, _ in events], [f for _, f in events])
    h0 = get(sample(chan, start - 5, off), 'Hips'); y0 = get(sample(chan, start - 5, off), 'HipsYaw')
    hl = get(sample(chan, start - 5, land), 'Hips'); yl = get(sample(chan, start - 5, land), 'HipsYaw')
    for r, c in zip(rows, clock):
        f = warp(c)
        lift = max(0, min(get(r, 'BallL')[1], get(r, 'BallR')[1])) if off < f < land + 4 else 0
        for k in ('Hips', 'BallL', 'BallR', '_wristL', '_wristR'):
            v = get(r, k).copy(); v[1] -= lift; put(r, k, v)
        if f > off:
            hz = get(r, 'Hips') if f < land else hl
            yaw = get(r, 'HipsYaw') if f < land else yl
            for k in ('Hips', 'BallL', 'BallR', '_wristL', '_wristR'):
                v = get(r, k).copy(); v[0] -= hz[0] - h0[0]; v[2] -= hz[2] - h0[2]; put(r, k, v)
            spin(r, -(yaw - y0), (h0[0], h0[2]))
    print('leap: off', off, 'peak', peak, 'land', land, file=sys.stderr)
    return Move('Leap', 'the leap, 0 .. off the ground at .2 .. the peak .53 .. down at .86 .. 1 (the root is lifted by the game)', clock, rows)


# ---- the get-up from flat on the front (140_01): keys, +z = where the head pointed, the origin where he ends up standing
def getup():
    tr = Trial('140_01')
    head = tr.P(100, 'Head') - tr.P(100, 'Hips')
    fwd = np.array([head[0], 0, head[2]])
    end = 560
    o = (tr.P(end, 'LeftToeBase') + tr.P(end, 'RightToeBase')) / 2
    fr = Frame(o, np.cross([0, 1, 0], fwd))
    keys = [150, 250, 325, 400, 475, 560]
    chan = grounded(channels(tr, range(140, 571), fr))
    rows = [chan[k - 140] for k in keys]
    return Move('GetUp', 'up off the front: flat, the push, the hips back over the knees, a foot under, rising, standing (keys)', np.linspace(0, 1, len(keys)), rows)


# ---------------------------------------------------------------------------------------------------------------- Tripo moves
# The same moves made in Tripo (text to motion, and its pitch_baseball preset) and retargeted onto the rigged Tripo bodies (male
# 01a22e31-4bcd..., female 01a22e31-5868...): blender/tripobaseball/<sex>/<move>.glb, dumped to .npz by baseball_tripo_dump.py.
# Their events are found in the motion itself (the frames differ per body), then retimed onto the same game clocks as above.
def facing(tr, f, fr):
    """How far the chest has turned from facing +z toward -x (degrees; + = toward the pitcher for a batter's frame)."""
    right = tr.P(f, 'RightArm') - tr.P(f, 'LeftArm')
    d = fr.d(np.cross(right, [0, 1, 0]))
    return math.degrees(math.atan2(-d[0], d[2]))


def tswing(sex):
    """Tripo text motion 'A person swings a baseball bat with full power, twisting the whole body': feet planted, a full coil
    back and the turn through; contact where the chest has come back square to the plate and the hands are fastest."""
    tr = Trial(f'tripo/{sex}/swing3', mirror=True)   # Tripo made it a left-handed swing: mirrored to the game's right-handed batter
    n = tr.b.frames
    fl, frt = tr.P(2, 'LeftFoot'), tr.P(2, 'RightFoot')
    fr = Frame((fl + frt) / 2, -(fl - frt))
    a = [facing(tr, f, fr) for f in range(n)]
    load = min(range(2, n - 10), key=lambda f: a[f])
    finish = max(range(load, n), key=lambda f: a[f])
    assert a[finish] > a[load] + 90 and a[load] < -30, f'not a right-handed swing: load {a[load]:.0f} finish {a[finish]:.0f}'
    spd = {f: wrist_speed(tr, 'Right', f) for f in range(load, finish)}
    contact = max(spd, key=spd.get)
    start = max(2, load - round(.6 * tr.fps))
    events = [(0, start), (.2, load), (.28, load + .25 * (contact - load)), (.4, load + .6 * (contact - load)), (.5, contact),
              (.6, contact + .25 * (finish - contact)), (.78, contact + .65 * (finish - contact)), (1, finish)]
    print(f'{sex} swing: start {start} load {load} ({a[load]:.0f} deg) contact {contact} ({a[contact]:.0f}) finish {finish} ({a[finish]:.0f})', file=sys.stderr)
    clock = np.linspace(0, 1, 81)
    rows, _ = retimed(tr, fr, events, clock, 1, n - 1)
    return Move('Swing', 'the swing, 0 stance .. .5 contact .. 1 finish', clock, rows)


def tdelivery(sex):
    """Tripo's pitch_baseball preset: the set, the knee lift, the stride, the ball out, the follow through bent over."""
    tr = Trial(f'tripo/{sex}/pitchpreset')
    n = tr.b.frames
    set_f = 2
    toe = lambda f, s: tr.P(f, s + 'ToeBase')
    lift = max(range(set_f, n // 2), key=lambda f: toe(f, 'Left')[1])
    strike = next(f for f in range(lift, n) if toe(f, 'Left')[1] - toe(set_f, 'Left')[1] < .03 * tr.leg)
    home = toe(strike, 'Left') - toe(set_f, 'Right'); home[1] = 0; home = unit(home)
    xaxis = np.cross([0, 1, 0], home)
    fr = Frame(toe(set_f, 'Right') + home * .18 * tr.leg, xaxis)
    release = next(f for f in range(strike, n) if fr.p(tr.P(f, 'RightHand'))[2] > fr.p(tr.P(f, 'Head'))[2] + .2 * tr.leg)
    start = max(set_f, lift - round(.55 * tr.fps))
    down = min(n - 2, release + round(.75 * tr.fps))
    events = [(0, start), (.55, lift), (1.15, release), (1.9, down)]
    clock = np.linspace(0, 1.9, 77)
    rows, chan = retimed(tr, fr, events, clock, set_f, n - 1)
    hold = chan[0]
    for k, c in enumerate(clock):
        w = smooth(c / .25)
        rows[k] = hold * (1 - w) + rows[k] * w
    print(f'{sex} delivery: lift', lift, 'strike', strike, 'release', release, 'field', down, file=sys.stderr)
    return Move('Delivery', 'the pitching delivery, seconds: the set at 0, the leg lift, the foot down, the ball out at 1.15 (BaseballPitch.Windup), fielding at 1.9', clock, rows), (tr, release, strike, xaxis)


def tleap(sex):
    """Tripo text motion: a dip, up off both feet reaching both arms high for the ball, down on both feet."""
    tr = Trial(f'tripo/{sex}/leap')
    n = tr.b.frames
    feet = lambda f: min(tr.P(f, 'LeftToeBase')[1], tr.P(f, 'RightToeBase')[1])
    floor = feet(2)
    off = next(f for f in range(2, n) if feet(f) > floor + .04 * tr.leg)
    land = next(f for f in range(off + 4, n) if feet(f) < floor + .02 * tr.leg)
    peak = max(range(off, land), key=lambda f: tr.P(f, 'Hips')[1])
    start = max(2, off - round(.5 * tr.fps)); end = min(n - 2, land + round(1 * tr.fps))
    fr = Frame(tr.P(off, 'Hips'), tr.M(off, 'Hips')([1, 0, 0]))
    events = [(0, start), (.2, off), (.53, peak), (.86, land), (1, end)]
    clock = np.linspace(0, 1, 41)
    rows, chan = retimed(tr, fr, events, clock, 1, n - 1)
    warp = monotone([c for c, _ in events], [f for _, f in events])
    at = lambda f: sample(chan, 1, f)
    h0, y0 = get(at(off), 'Hips'), get(at(off), 'HipsYaw'); hl, yl = get(at(land), 'Hips'), get(at(land), 'HipsYaw')
    for r, c in zip(rows, clock):
        f = warp(c)
        lift = max(0, min(get(r, 'BallL')[1], get(r, 'BallR')[1])) if off < f < land + 4 else 0
        for k in ('Hips', 'BallL', 'BallR', '_wristL', '_wristR'):
            v = get(r, k).copy(); v[1] -= lift; put(r, k, v)
        if f > off:
            hz = get(r, 'Hips') if f < land else hl
            yaw = get(r, 'HipsYaw') if f < land else yl
            for k in ('Hips', 'BallL', 'BallR', '_wristL', '_wristR'):
                v = get(r, k).copy(); v[0] -= hz[0] - h0[0]; v[2] -= hz[2] - h0[2]; put(r, k, v)
            spin(r, -(yaw - y0), (h0[0], h0[2]))
    print(f'{sex} leap: start', start, 'off', off, 'peak', peak, 'land', land, file=sys.stderr)
    return Move('Leap', 'the leap, 0 .. off the ground at .2 .. the peak .53 .. down at .86 .. 1 (the root is lifted by the game)', clock, rows)


def tgetup(sex):
    """Tripo text motion: flat on the front, the push, the hips back over the knees, a foot under, standing."""
    tr = Trial(f'tripo/{sex}/getup')
    n = tr.b.frames
    head = tr.P(2, 'Head') - tr.P(2, 'Hips')
    fwd = np.array([head[0], 0, head[2]])
    hy = [tr.P(f, 'Hips')[1] for f in range(n)]
    stand = next((f for f in range(n // 2, n) if hy[f] > .97 * max(hy)), n - 2)
    o = (tr.P(stand, 'LeftToeBase') + tr.P(stand, 'RightToeBase')) / 2
    fr = Frame(o, np.cross([0, 1, 0], fwd))
    rise0 = next(f for f in range(2, n) if hy[f] > hy[2] + .05 * tr.leg)
    keys = [int(round(x)) for x in np.linspace(rise0, stand, 5)]
    keys = [2] + keys
    chan = grounded(channels(tr, range(1, n), fr))
    rows = [chan[k - 1] for k in keys]
    print(f'{sex} getup: keys', keys, file=sys.stderr)
    return Move('GetUp', 'up off the front: flat, the push, the hips back over the knees, a foot under, rising, standing (keys)', np.linspace(0, 1, len(keys)), rows)


def tripo_moves(sex):
    # THE SWING IS A REAL BATTER'S (12-08): seven Tripo swing takes (text to motion; there is no batting preset) never keep both
    # hands together on a bat (0.8-1.5 arm lengths apart against a real batter's 0.3-0.5), barely stride and turn the shoulders
    # with the hips, so the arms could not hold the bat without twisting. The swing's body is the CMU batter (124_07: stance,
    # stride, hips leading, the back heel up), sized to each hero; the arms are put on the bat by BaseballHero.GripBat.
    d, pitch = tdelivery(sex)
    return [swing(), d, throw(*pitch), tleap(sex), tgetup(sex)]


def emit(groups, source):
    """groups: (class name, moves) per body: MocapData (the male heroes') and MocapDataFemale."""
    out = ['// <auto-generated> by blender/scripts/baseball_mocap.py from ' + source + '.',
           '// Do not edit: change the script and bake again.',
           'namespace GolfArcade.Baseball', '{', '    public sealed partial class BaseballHero', '    {']
    for cls, moves in groups:
        out += ['        /// The captured moves: for each, its clock (the move\'s own: see BaseballHero.Mocap) and Stride floats a sample, laid out as',
                '        /// ' + ', '.join(f'{k}{"(" + str(n) + ")" if n > 1 else ""}' for k, n in LAYOUT) + '.',
                f'        static class {cls}', '        {', f'            public const int Stride = {STRIDE};']
        for m in moves:
            out.append(f'            /// {m.doc}')
            out.append(f'            public static readonly float[] {m.name}T = {{ ' + ', '.join(num(t, 4) for t in m.times) + ' };')
            out.append(f'            public static readonly float[] {m.name} =')
            out.append('            {')
            for r in m.rows:
                out.append('                ' + ', '.join(num(v, 1 if abs(v) > 20 else 3) for v in r) + ',')
            out.append('            };')
        out.append('        }')
    out += ['    }', '}', '']
    open(OUT, 'w').write('\n'.join(out))
    print('wrote', OUT, sum(len(m.rows) for _, ms in groups for m in ms), 'samples')


def num(v, d):
    s = f'{v:.{d}f}'.rstrip('0').rstrip('.')
    if s in ('-0', ''): s = '0'
    s = s.replace('0.', '.', 1) if s.startswith('0.') else s.replace('-0.', '-.', 1)
    return s + 'f'


if __name__ == '__main__':
    # default: the Tripo moves on the rigged Tripo bodies, one set per body; `cmu` bakes the CMU trials (both bodies the same)
    args = sys.argv[1:]
    cmu = 'cmu' in args; args = [a for a in args if a != 'cmu']
    if cmu:
        d, pitch = delivery()
        male = [swing(), d, throw(*pitch), leap(), getup()]; female = male
        source = 'the CMU Graphics Lab Motion Capture Database (mocap.cs.cmu.edu, created with funding from NSF EIA-0196217)'
    else:
        male, female = tripo_moves('male'), tripo_moves('female')
        source = 'Tripo motions retargeted onto the rigged Tripo bodies (blender/tripobaseball, baseball_tripo_dump.py)'
    if len(args) > 1 and args[0] == 'report':
        for m in (female if len(args) > 3 and args[3] == 'female' else male):
            if m.name.lower() != args[1].lower(): continue
            for t, r in zip(m.times, m.rows):
                print(f'{t:5.3f}', ' '.join(f'{k}={np.round(get(r, k), 2).tolist()}' for k in args[2].split(',')))
    else:
        emit([('MocapData', male), ('MocapDataFemale', female)], source)
