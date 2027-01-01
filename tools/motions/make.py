# SPDX-License-Identifier: Apache-2.0
"""Writes the movements for two of scarlett-gestures (bazaar/scarlett-gestures/motions/*.bvh) from the scenes of this file, and the one of scarlett-lab.

    python make.py                 writes them
    python make.py --look out.png  and draws what each one looks like (needs Pillow)

Nobody was recorded for them: each scene says where the hips, the hands and the feet are at some moments, in metres, and the rest of the body is
worked out. Both people of a scene are in the same world, so their hands meet: the first one is at the origin and looks to +Y. Needs numpy.
"""
import math
import os
import sys

import numpy as np

FPS = 30
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '..', '..', 'bazaar', 'scarlett-gestures', 'motions')
LAB = os.path.join(HERE, '..', '..', 'bazaar', 'scarlett-lab', 'motions')

# x to the right, y ahead, z up. Arms open, palms down.
REST = {
    'Hips': (None, (0, 0, .95)), 'Spine': ('Hips', (0, 0, 1.05)), 'Spine1': ('Spine', (0, 0, 1.21)), 'Neck': ('Spine1', (0, 0, 1.47)), 'Head': ('Neck', (0, .01, 1.56)),
    'Head_End': ('Head', (0, .01, 1.74)),
}
for side, x in (('Left', -1), ('Right', 1)):
    REST |= {f'{side}Shoulder': ('Spine1', (.03 * x, 0, 1.42)), f'{side}Arm': (f'{side}Shoulder', (.17 * x, 0, 1.42)), f'{side}ForeArm': (f'{side}Arm', (.45 * x, 0, 1.42)),
             f'{side}Hand': (f'{side}ForeArm', (.71 * x, 0, 1.42)), f'{side}Hand_End': (f'{side}Hand', (.88 * x, 0, 1.42))}
for side, x in (('Left', -1), ('Right', 1)):
    REST |= {f'{side}UpLeg': ('Hips', (.09 * x, 0, .91)), f'{side}Leg': (f'{side}UpLeg', (.09 * x, 0, .49)), f'{side}Foot': (f'{side}Leg', (.09 * x, 0, .08)),
             f'{side}ToeBase': (f'{side}Foot', (.09 * x, .13, .02)), f'{side}ToeBase_End': (f'{side}ToeBase', (.09 * x, .20, .02))}
REST = {k: (p, np.array(v, float)) for k, (p, v) in REST.items()}
NAMES = list(REST)


def unit(v):
    n = np.linalg.norm(v)
    return v / n if n > 1e-9 else np.array([0., 0., 1.])


def turn(axis, degrees):
    a = math.radians(degrees)
    c, s = math.cos(a), math.sin(a)
    return {'x': np.array([[1, 0, 0], [0, c, -s], [0, s, c]]), 'y': np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]]), 'z': np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]])}[axis]


def sides(along, other):
    """Three sides: one along a limb, and another one as near as can be to a second direction."""
    a = unit(along)
    b = unit(other - a * np.dot(a, other))
    return np.column_stack([a, b, np.cross(a, b)])


def reach(start, goal, one, two, pole):
    """Where the elbow or the knee is. What is too far is only pointed at."""
    d = goal - start
    far = min(max(np.linalg.norm(d), abs(one - two) + .02), (one + two) * .995)
    d = unit(d)
    along = (one * one - two * two + far * far) / (2 * far)
    side = unit(pole - d * np.dot(pole, d))
    return start + d * along + side * math.sqrt(max(0, one * one - along * along)), start + d * far


class Pose(dict):
    """Everything that can be said of a moment. What is not said stays as it was."""
    USUAL = dict(hips=(0, 0, .93), yaw=0, pitch=0, roll=0, bend=2, twist=0, side=0, nod=0, look=0,
                 rhand=(.27, .06, .82), lhand=(-.27, .06, .82), rpalm=(-1, 0, 0), lpalm=(1, 0, 0), relbow=(.25, -1, -.2), lelbow=(-.25, -1, -.2),
                 rfoot=(.12, .0, .08), lfoot=(-.12, .0, .08), rtoe=0, ltoe=0, rknee=(.1, 1, 0), lknee=(-.1, 1, 0))


def moments(keys):
    """(second, {...}) one after the other, into one pose for each frame."""
    full, last = [], dict(Pose.USUAL)
    for t, said in keys:
        last = {**last, **said}
        full.append((t, {k: np.array(v, float) for k, v in last.items()}))
    frames = []
    for f in range(int(round(full[-1][0] * FPS)) + 1):
        t = f / FPS
        i = max(0, min(len(full) - 2, sum(1 for k, _ in full if k <= t + 1e-9) - 1))
        (a, was), (b, will) = full[i], full[i + 1]
        u = min(1, max(0, (t - a) / (b - a)))
        u = u * u * (3 - 2 * u)
        frames.append({k: was[k] * (1 - u) + will[k] * u for k in was})
    return frames


def body(p, place):
    """How every joint is turned in the scene, and where it is. place: x, y and where that person looks at the beginning."""
    face = turn('z', place[2])
    here = np.array([place[0], place[1], 0.])
    to = lambda v: here + face @ v
    world = {'Hips': face @ turn('z', p['yaw']) @ turn('x', -p['pitch']) @ turn('y', p['roll'])}
    at = {'Hips': to(p['hips'])}

    def hang(name):
        up, spot = REST[name]
        at[name] = at[up] + world[up] @ (spot - REST[up][1])

    half = turn('z', p['twist'] / 2) @ turn('x', -p['bend'] / 2) @ turn('y', p['side'] / 2)
    hang('Spine'); world['Spine'] = world['Hips'] @ half
    hang('Spine1'); world['Spine1'] = world['Spine'] @ half
    hang('Neck'); world['Neck'] = world['Spine1'] @ turn('z', p['look'] * .4) @ turn('x', -p['nod'] * .4)
    hang('Head'); world['Head'] = world['Neck'] @ turn('z', p['look'] * .6) @ turn('x', -p['nod'] * .6)
    hang('Head_End')
    for side, k, x in (('Left', 'l', -1), ('Right', 'r', 1)):
        goal = to(p[k + 'hand'])
        hang(side + 'Shoulder')
        # The collar bone goes a little with the arm.
        raw = unit(goal - at[side + 'Shoulder'])
        lift = max(0, float(np.dot(raw, world['Spine1'] @ np.array([0, 0, 1.]))))
        ahead = max(0, float(np.dot(raw, world['Spine1'] @ np.array([0, 1., 0]))))
        world[side + 'Shoulder'] = world['Spine1'] @ turn('y', -x * 22 * lift) @ turn('z', x * 14 * ahead)
        hang(side + 'Arm')
        elbow, hand = reach(at[side + 'Arm'], goal, .28, .26, face @ p[k + 'elbow'])
        up, low = elbow - at[side + 'Arm'], hand - elbow
        rest = np.array([x, 0, 0.])
        # An elbow bends towards the front of an open arm.
        world[side + 'Arm'] = sides(up, low if np.linalg.norm(np.cross(unit(up), unit(low))) > .05 else -(face @ p[k + 'elbow'])) @ sides(rest, np.array([0, 1., 0])).T
        bare = sides(low, -up if np.linalg.norm(np.cross(unit(up), unit(low))) > .05 else -(face @ p[k + 'elbow'])) @ sides(rest, np.array([0, 1., 0])).T
        palm = sides(low, face @ p[k + 'palm']) @ sides(rest, np.array([0, 0, -1.])).T
        # Half of the turn of a hand is of the forearm.
        spin = bare.T @ palm
        angle = math.degrees(math.atan2(spin[2, 1] - spin[1, 2], spin[1, 1] + spin[2, 2]))
        at[side + 'ForeArm'] = elbow
        world[side + 'ForeArm'] = bare @ turn('x', angle * .5)
        at[side + 'Hand'] = hand
        world[side + 'Hand'] = palm
        hang(side + 'Hand_End')
        hang(side + 'UpLeg')
        knee, foot = reach(at[side + 'UpLeg'], to(p[k + 'foot']), .42, .41, face @ turn('z', p['yaw']) @ p[k + 'knee'])
        ahead = face @ turn('z', p['yaw']) @ p[k + 'knee']
        for name, one, two in ((side + 'UpLeg', at[side + 'UpLeg'], knee), (side + 'Leg', knee, foot)):
            at[name] = one
            world[name] = sides(two - one, ahead) @ sides(np.array([0, 0, -1.]), np.array([0, 1., 0])).T
        at[side + 'Foot'] = foot
        world[side + 'Foot'] = face @ turn('z', p['yaw']) @ turn('x', p[k + 'toe'])
        hang(side + 'ToeBase'); world[side + 'ToeBase'] = world[side + 'Foot']
        hang(side + 'ToeBase_End')
    return world, at


# ---------------------------------------------------------------- the scenes: (second, what changes), for each one of both

def same(keys, **more):
    return [(t, dict(said)) for t, said in keys] + [(more['end'], dict(Pose.USUAL))]


def highfive():
    d = .96
    one = same([(0, {}), (.42, dict(rhand=(.34, -.02, 1.62), rpalm=(0, 1, .1), relbow=(.9, -.5, -.6), twist=-14, bend=0, look=8, hips=(0, -.02, .92))),
                (.66, dict(rhand=(.02, d / 2 - .035, 1.70), rpalm=(0, 1, 0), relbow=(.8, -.3, -.8), twist=12, bend=5, look=0, hips=(0, .05, .935), nod=-6)),
                (.74, dict(rhand=(.02, d / 2 - .045, 1.69))), (1.0, dict(rhand=(.24, .30, 1.45), twist=4, hips=(0, .02, .93)))], end=1.6)
    return one, one, d


def fistbump():
    d = 1.06
    one = same([(0, {}), (.45, dict(rhand=(.22, .16, 1.16), rpalm=(0, 0, -1), relbow=(.7, -1, -.5), twist=-8, nod=6)),
                (.72, dict(rhand=(.0, d / 2 - .095, 1.22), twist=10, bend=5, hips=(0, .03, .925))), (.86, dict(rhand=(.0, d / 2 - .105, 1.22))),
                (1.1, dict(rhand=(.20, .22, 1.12), twist=0, hips=(0, 0, .93), nod=0))], end=1.7)
    return one, one, d


def handshake():
    d = .98
    up, down = dict(rhand=(.0, d / 2 - .09, 1.10)), dict(rhand=(.0, d / 2 - .09, 1.01))
    one = same([(0, {}), (.55, dict(**down, rpalm=(-1, 0, .1), relbow=(.5, -1, -.6), twist=12, bend=6, nod=4, hips=(0, .02, .925))), (.75, up), (.95, down), (1.15, up), (1.35, down), (1.55, up), (1.75, down)], end=2.5)
    return one, one, d


def hug():
    d = .92
    near = .235                       # how much each one comes nearer
    other = d - near                  # where the hips of the other one are then
    arms = dict(rhand=(-.10, other + .10, 1.45), rpalm=(0, -1, 0), relbow=(.9, .1, .3), lhand=(.10, other + .08, 1.12), lpalm=(0, -1, 0), lelbow=(-1, .1, -.5))
    step = dict(hips=(.05, near, .925), rfoot=(.13, near - .02, .08), lfoot=(-.11, near + .03, .08))
    one = same([(0, {}), (.5, dict(rhand=(.50, .30, 1.38), lhand=(-.50, .30, 1.15), rpalm=(-.5, 1, 0), lpalm=(.5, 1, 0), relbow=(1, -.3, -.4), lelbow=(-1, -.3, -.4), hips=(.02, near * .4, .925), rfoot=(.12, near * .6, .14))),
                (1.0, dict(**arms, **step, bend=9, side=6, look=34, nod=12)), (1.6, {}), (1.75, dict(rhand=(-.10, other + .17, 1.45))), (1.9, dict(rhand=(-.10, other + .10, 1.45))),
                (2.05, dict(rhand=(-.10, other + .17, 1.45))), (2.2, dict(rhand=(-.10, other + .10, 1.45))), (2.9, {}),
                (3.4, dict(rhand=(.42, .32, 1.20), lhand=(-.42, .32, 1.05), hips=(.01, near * .4, .925), bend=3, side=0, look=0, nod=0, lfoot=(-.12, near * .4, .13), rfoot=(.12, .05, .08)))], end=3.9)
    return one, one, d


def dance():
    """A box step that begins again: the one who leads goes ahead while the other one goes back."""
    d, beat = .72, .42
    lead = dict(lhand=(-.52, .36, 1.42), lpalm=(0, 1, -.2), lelbow=(-.9, -.4, -.7), rhand=(.06, d + .02, 1.22), rpalm=(0, -1, 0), relbow=(1, .1, -.2), look=12)
    goes = dict(rhand=(.52, d - .36, 1.42), rpalm=(0, 1, -.2), relbow=(.9, -.4, -.7), lhand=(-.20, d - .03, 1.40), lpalm=(0, -.3, -1), lelbow=(-1, .0, -.4), look=-12)
    way = [(0, 0), (0, .24), (.22, .24), (.22, .24), (.22, 0), (0, 0), (0, 0)]

    def person(sign, hold):
        keys = []
        feet = {'l': [0, 0], 'r': [0, 0]}
        for i, (x, y) in enumerate(way):
            x, y = x * sign, y * sign
            first = 'l' if (i % 2 == 1) == (sign > 0) else 'r'
            if i > 0:
                if i == 3 or i == 6: first = 'r' if first == 'l' else 'l'
                feet[first] = [x, y]
                if i in (3, 6): feet = {'l': [x, y], 'r': [x, y]}
            low = .905 if i % 3 == 1 else .935
            shift = lambda v: (v[0] + x, v[1] + y, v[2] + (low - .93))
            said = dict(hips=(x, y, low), side=(-4 if i % 2 else 4), lfoot=(-.10 + feet['l'][0], feet['l'][1], .08), rfoot=(.10 + feet['r'][0], feet['r'][1], .08), **{k: v for k, v in hold.items() if not k.endswith('hand')},
                        lhand=shift(hold['lhand']), rhand=shift(hold['rhand']))
            keys.append((i * beat * 1.0, said))
            if i < len(way) - 1:
                nx, ny = way[i + 1][0] * sign, way[i + 1][1] * sign
                lifted = 'l' if ((i + 1) % 2 == 1) == (sign > 0) else 'r'
                mid = dict(said)
                foot = mid[lifted + 'foot']
                mid[lifted + 'foot'] = ((foot[0] + nx + (-.10 if lifted == 'l' else .10)) / 2, (foot[1] + ny) / 2, .12)
                mid['hips'] = ((x + nx) / 2, (y + ny) / 2, .925)
                mid['lhand'], mid['rhand'] = [(hold[h][0] + (x + nx) / 2, hold[h][1] + (y + ny) / 2, hold[h][2]) for h in ('lhand', 'rhand')]
                keys.append(((i + .5) * beat, mid))
        keys[-1][1].update({k: v for k, v in keys[0][1].items()})
        return keys
    return person(1, lead), person(-1, goes), d


def shove():
    """One pushes, and the other one falls on the back and gets up."""
    d = .92
    push = [(0, {}), (.35, dict(rhand=(.20, .16, 1.28), lhand=(-.20, .16, 1.28), rpalm=(0, 1, 0), lpalm=(0, 1, 0), relbow=(.8, -1, -.5), lelbow=(-.8, -1, -.5), bend=-4, hips=(0, -.06, .91), rfoot=(.13, -.16, .08))),
            (.58, dict(rhand=(.15, .66, 1.30), lhand=(-.15, .66, 1.30), bend=16, hips=(0, .14, .89), lfoot=(-.12, .22, .08), nod=-8)), (.75, dict(rhand=(.17, .60, 1.28), lhand=(-.17, .60, 1.28))),
            (1.4, dict(rhand=(.28, .10, .86), lhand=(-.28, .10, .86), bend=4, hips=(0, .06, .93), rpalm=(-1, 0, 0), lpalm=(1, 0, 0), nod=12)), (4.4, dict(nod=14)), (5.0, dict(Pose.USUAL))]
    arms = lambda y, z, elbow=(.6, .2, 1): dict(rhand=(.46, y, z), lhand=(-.46, y, z), rpalm=(0, 0, -1), lpalm=(0, 0, -1), relbow=elbow, lelbow=(-elbow[0], elbow[1], elbow[2]))
    fall = [(0, {}), (.55, {}), (.70, dict(bend=-10, pitch=-8, hips=(0, -.10, .92), nod=14, rhand=(.45, .30, 1.20), lhand=(-.45, .30, 1.20), rpalm=(0, 0, -1), lpalm=(0, 0, -1), lfoot=(-.14, -.14, .10))),
            (1.05, dict(pitch=-34, hips=(0, -.42, .55), bend=10, rfoot=(.14, .05, .10), rtoe=18, ltoe=18, **arms(-.55, .55))),
            (1.28, dict(pitch=-58, hips=(0, -.52, .20), bend=18, nod=24, **arms(-.80, .20, (1, -.6, -.1)))),
            (1.55, dict(pitch=-82, hips=(0, -.55, .13), bend=6, nod=10, rfoot=(.15, .12, .08), lfoot=(-.15, -.02, .08), rtoe=8, ltoe=0, **arms(-.85, .11, (1, .4, -.3)))),
            (2.3, dict(nod=18, rhand=(.50, -.80, .15), lhand=(-.48, -.76, .13))),
            (2.85, dict(pitch=-30, hips=(0, -.55, .13), bend=26, nod=6, lfoot=(-.14, -.16, .08), rfoot=(.16, .02, .08), rhand=(.40, -.84, .28), lhand=(-.16, -.20, .46), lpalm=(0, 0, -1))),
            (3.3, dict(pitch=34, hips=(0, -.42, .40), bend=26, nod=-20, rfoot=(.15, -.30, .08), lfoot=(-.14, -.20, .08), rtoe=0, rhand=(.34, -.20, .36), lhand=(-.26, -.10, .46), relbow=(.6, -1, .2), lelbow=(-.6, -1, .2))),
            (3.85, dict(pitch=14, hips=(0, -.33, .78), bend=14, nod=-4, rhand=(.28, -.12, .74), lhand=(-.26, -.12, .74), rpalm=(-1, 0, 0), lpalm=(1, 0, 0))),
            (4.5, {**Pose.USUAL, 'hips': (0, -.26, .93), 'rhand': (.27, -.20, .82), 'lhand': (-.27, -.20, .82), 'rfoot': (.12, -.28, .08), 'lfoot': (-.12, -.22, .08)}),
            (4.8, dict(hips=(0, -.10, .925), rfoot=(.12, -.10, .12), lfoot=(-.12, -.18, .08), rhand=(.27, -.04, .82), lhand=(-.27, -.04, .82))), (5.1, dict(Pose.USUAL))]
    return push, fall, d


def check():
    """For the laboratory: one thing after another, each on its side, so that whoever looks can tell what is wrong."""
    down = dict(rhand=(.27, .06, .82), lhand=(-.27, .06, .82), rpalm=(-1, 0, 0), lpalm=(1, 0, 0), relbow=(.25, -1, -.2), lelbow=(-.25, -1, -.2))
    right = dict(rhand=(.24, .04, 1.94), rpalm=(0, 1, 0), relbow=(1, .1, 0))
    left = dict(lhand=(-.24, .04, 1.94), lpalm=(0, 1, 0), lelbow=(-1, .1, 0))
    cross = dict(rhand=(.72, .02, 1.42), lhand=(-.72, .02, 1.42), rpalm=(0, 0, -1), lpalm=(0, 0, -1), relbow=(0, -1, -.3), lelbow=(0, -1, -.3))
    ahead = dict(rhand=(.18, .50, 1.05), lhand=(-.18, .50, 1.05), rpalm=(0, 0, -1), lpalm=(0, 0, -1), relbow=(.6, 0, -1), lelbow=(-.6, 0, -1))
    low = dict(hips=(0, -.16, .58), bend=24, nod=-16, rfoot=(.15, .02, .08), lfoot=(-.15, .02, .08))
    return [(0, {}), (.6, right), (1.5, {}), (2.1, {**down, **left}), (3.0, {}), (3.7, cross), (4.5, {}), (5.3, {**ahead, **low}), (6.1, {}), (6.9, {**Pose.USUAL, 'look': 40}), (7.5, {}), (8.3, dict(look=-40)), (8.9, {}), (9.5, dict(Pose.USUAL))]


SCENES = dict(highfive=highfive, fistbump=fistbump, handshake=handshake, hug=hug, dance=dance, shove=shove)


# ---------------------------------------------------------------- the files

TO_FILE = np.array([[-1, 0, 0], [0, 0, 1], [0, 1, 0]], float)  # as nearly everybody writes them: Y up, and looking to +Z


def angles(m):
    """Z, X and Y, in the order in which they are written."""
    x = math.asin(max(-1, min(1, m[2, 1])))
    return [math.degrees(v) for v in (math.atan2(-m[0, 1], m[1, 1]), x, math.atan2(-m[2, 0], m[2, 2]))]


def text(frames):
    lines = ['HIERARCHY']
    order = []

    def joint(name, deep):
        up, spot = REST[name]
        tab = '\t' * deep
        end = name.endswith('_End')
        off = TO_FILE @ (spot - (REST[up][1] if up else spot)) * 100
        lines.extend([f'{tab}End Site' if end else f'{tab}{"JOINT" if up else "ROOT"} {name}', tab + '{', f'{tab}\tOFFSET {off[0]:.3f} {off[1]:.3f} {off[2]:.3f}'])
        if not end:
            order.append(name)
            lines.append(f'{tab}\tCHANNELS ' + ('3 ' if up else '6 Xposition Yposition Zposition ') + 'Zrotation Xrotation Yrotation')
        for other in NAMES:
            if REST[other][0] == name: joint(other, deep + 1)
        lines.append(tab + '}')

    joint('Hips', 0)
    lines += ['MOTION', f'Frames: {len(frames)}', f'Frame Time: {1 / FPS:.6f}']
    for world, at in frames:
        row = list(TO_FILE @ at['Hips'] * 100)
        for name in order:
            up = REST[name][0]
            local = world[up].T @ world[name] if up else world[name]
            row += angles(TO_FILE @ local @ TO_FILE.T)
        lines.append(' '.join(f'{v:.2f}'.replace('-0.00', '0.00') for v in row))
    return '\n'.join(lines) + '\n'


def scene(name):
    one, two, d = SCENES[name]()
    both = [body(p, (0, 0, 0)) for p in moments(one)], [body(p, (0, d, 180)) for p in moments(two)]
    # The ground of a movement is its lowest point: a hand under it would leave the whole body in the air.
    for who, frames in zip('ab', both):
        low, name_, at = min((spot[2], k, i) for i, (_, all_) in enumerate(frames) for k, spot in all_.items())
        if low < .005: raise SystemExit(f'{name}_{who}: {name_} is at {low:.3f} m, under the feet, at {at / FPS:.2f} s')
    return both


def look(path):
    from PIL import Image, ImageDraw
    shots, size = 9, 190
    sheet = Image.new('RGB', (shots * size, len(SCENES) * size * 2), (18, 20, 26))
    draw = ImageDraw.Draw(sheet)
    for r, name in enumerate(SCENES):
        both = scene(name)
        for c in range(shots):
            f = round(c * (len(both[0]) - 1) / (shots - 1))
            for view in range(2):
                left, top = c * size, (2 * r + view) * size
                for who, ink in zip(both, ((240, 150, 90), (110, 180, 250))):
                    at = who[min(f, len(who) - 1)][1]
                    flat = {k: (v[1] if view == 0 else v[0], v[2]) for k, v in at.items()}
                    dot = lambda k: (left + size / 2 + (flat[k][0] - (.45 if view == 0 else 0)) * 82, top + size - 14 - flat[k][1] * 88)
                    for k in NAMES:
                        up = REST[k][0]
                        if up: draw.line([dot(up), dot(k)], fill=ink if 'Left' not in k else tuple(v * 6 // 10 for v in ink), width=3)
                draw.line([(left, top + size - 14), (left + size, top + size - 14)], fill=(60, 64, 74))
                draw.text((left + 4, top + 4), f'{name} {f / FPS:.2f}s {"side" if view == 0 else "front"}', fill=(150, 155, 165))
    sheet.save(path)


if __name__ == '__main__':
    if '--look' in sys.argv: look(sys.argv[sys.argv.index('--look') + 1])
    os.makedirs(OUT, exist_ok=True)
    for name in SCENES:
        for frames, who in zip(scene(name), 'ab'):
            with open(os.path.join(OUT, f'{name}_{who}.bvh'), 'w', encoding='ascii', newline='\n') as file: file.write(text(frames))
        print(name, f'{(len(frames) - 1) / FPS:.2f} s')
    os.makedirs(LAB, exist_ok=True)
    frames = [body(p, (0, 0, 0)) for p in moments(check())]
    with open(os.path.join(LAB, 'check.bvh'), 'w', encoding='ascii', newline='\n') as file: file.write(text(frames))
