"""Essai : silhouettes d'oiseaux dessinées par le calcul (petit squelette 3D, plumes en polygones), sillage lumineux.
Usage : python -X utf8 -P oiseaux.py image <espece> <t> <sortie.png> [clair]   |   video <espece> <sortie.mp4>"""
import sys, subprocess, math
from pathlib import Path
import cv2, numpy as np
sys.path.insert(0, str(Path(__file__).resolve().parents[3] / "scripts"))
from monter import trouver_ffmpeg
L, H, FPS, SS = 1920, 1080, 30, 2
bvr = lambda h: np.array([int(h[i:i + 2], 16) for i in (5, 3, 1)], float)
SOMBRE, LOIN, SILLAGE = bvr("#14222C"), bvr("#22374560"[:7]), bvr("#FFF1C9")
lis = lambda a, b, x: (lambda k: k * k * (3 - 2 * k))(np.clip((x - a) / (b - a), 0, 1))

ESPECES = {
    # héron : ailes larges et arquées, cou replié en S, pattes qui dépassent, battement ample et lent
    "heron": dict(b=.95, corde=[(0, .36), (.3, .42), (.62, .38), (1, .06)], pw=.55, avant=.28, arriere=.30, pli=.75, A=.62, base=.12, courbe=.75, vrille=.25,
                  plumes=10, lp=.60, wp=.15, ouvre=1.25, creux=.012,
                  corps=[(-.34, .0, .035), (-.15, .0, .08), (.08, .0, .10), (.24, .01, .085), (.35, -.05, .062), (.43, -.03, .05), (.43, .03, .042), (.49, .06, .046)],
                  bec=[(.52, .06, .030), (.62, .052, .018), (.78, .04, .004)], pattes=[(-.26, -.02, .028), (-.50, -.03, .014), (-.70, -.035, .014), (-.80, -.03, .010)],
                  queue=[(-.24, .06), (-.42, .10), (-.45, .0), (-.42, -.10), (-.24, -.06)], f=1.55),
    # hirondelle : ailes en faucille, queue à longs filets, rafales de battements puis glissés
    "hirondelle": dict(b=.42, corde=[(0, .30), (.5, .25), (.75, .16), (1, .03)], pw=.62, avant=.35, arriere=.62, pli=.75, A=.95, base=.08, courbe=.55, vrille=.35,
                       plumes=9, lp=.92, wp=.085, ouvre=1.05, creux=.012,
                       corps=[(-.42, .0, .028), (-.25, .0, .065), (-.02, .0, .105), (.18, .01, .105), (.31, .03, .088), (.38, .035, .07)],
                       bec=[(.42, .03, .035), (.485, .022, .006)], pattes=[],
                       queue=[(-.30, .035), (-.60, .10), (-1.02, .20), (-.62, .035), (-.52, .0), (-.62, -.035), (-1.02, -.20), (-.60, -.10), (-.30, -.035)], f=5.2)}


def aile(e, p, amp, cote):
    """Polygones 3D d'une aile (repère de l'oiseau : x avant, y haut, z côté). p : phase, 0 = aile haute, 0..pi = abaissement."""
    bat, monte = math.sin(p) * amp, max(0., -math.sin(p)) * amp
    n, b, pw = 16, e["b"], e["pw"]
    s = np.linspace(0, 1, n)
    ang = e["A"] * amp * math.cos(p) + e["base"] + (.10 * (1 - amp))            # épaule
    pos, q = np.zeros((n, 3)), np.array([.13, .04, .05])
    dirs = []
    for i, si in enumerate(s):
        bras = 1 - lis(pw - .15, pw + .15, si)
        th = ang + e["courbe"] * bat * si ** 1.6 * .6 - .55 * monte * lis(.25, 1, si) - .28 * lis(.3, 1, si) * (1 - .3 * amp)   # l'air plie la main
        sw = -(e["avant"] + .25 * monte) * bras + (e["arriere"] + e["pli"] * monte) * (1 - bras)
        d = np.array([-math.sin(sw), math.cos(sw) * math.sin(th), math.cos(sw) * math.cos(th)])
        if i: q = q + d * b / (n - 1)
        pos[i] = q; dirs.append(d)
    dirs = np.array(dirs)
    corde = np.interp(s, *zip(*e["corde"]))
    tw = e["vrille"] * bat * s
    rec = np.stack([-np.cos(tw), np.sin(tw) * .9, 0 * tw], 1)                   # vers le bord de fuite
    fuite = pos + rec * (corde * (1 - e["creux"] / .3 * np.abs(np.sin(s * math.pi * 9))))[:, None]
    polys = [np.vstack([pos, fuite[::-1]])]
    # main : éventail de grandes plumes, du bout de l'aile vers l'arrière
    N = e["plumes"]
    for k in range(N):
        f = k / (N - 1)
        i = int(round((1 - .40 * f) * (n - 1)))
        r, d, rr = pos[i], dirs[-1], rec[i]
        a = (.10 + e["ouvre"] * f) * (1 - .25 * monte)
        v = d * math.cos(a) + rr * math.sin(a); v /= np.linalg.norm(v)
        v = v + np.array([0, .22 * bat * (1 - f), 0])                          # les plumes fléchissent
        lg = e["lp"] * b * (1 - .42 * f ** .8) if e["b"] > .6 else e["lp"] * b * 1.55 * (1 - .66 * f ** .75)
        w = e["wp"] * (1 if e["b"] > .6 else 1.)
        lat = rr - v * (rr @ v) / (v @ v); lat /= np.linalg.norm(lat) + 1e-9
        c = np.linspace(0, 1, 8)
        demi = w * .5 * np.sqrt(np.clip(1 - c ** 3.2, 0, 1)) * (.8 + .4 * c)
        axe = r + np.outer(c * lg, v) + np.outer(c ** 2 * lg * .10, rr)
        polys.append(np.vstack([axe - lat * demi[:, None], (axe + lat * demi[:, None])[::-1]]))
    m = np.array([1, 1, cote])
    return [q * m for q in polys]


def rot(cap, pente, roulis):
    cy, sy, cp, sp, cr, sr = math.cos(cap), math.sin(cap), math.cos(pente), math.sin(pente), math.cos(roulis), math.sin(roulis)
    R = np.array([[cy, 0, -sy], [0, 1, 0], [sy, 0, cy]]) @ np.array([[cp, -sp, 0], [sp, cp, 0], [0, 0, 1]]) @ np.array([[1, 0, 0], [0, cr, -sr], [0, sr, cr]])
    return R


class Camera:
    def __init__(s, pos, vise, fov):
        s.pos = np.array(pos, float); a = np.array(vise, float) - s.pos; a /= np.linalg.norm(a)
        d = np.cross(a, [0, 1, 0]); d /= np.linalg.norm(d); s.M = np.stack([d, np.cross(d, a), a]); s.f = H / 2 / math.tan(math.radians(fov) / 2)

    def __call__(s, P):
        q = (np.atleast_2d(P) - s.pos) @ s.M.T
        z = np.maximum(q[:, 2:], .05)
        return np.hstack([L / 2 + q[:, :1] * s.f / z, H / 2 - q[:, 1:2] * s.f / z]), z[:, 0]


def dessiner(masques, e, etat, cam):
    """Ajoute l'oiseau aux deux masques (partie lointaine, partie proche), suréchantillonnés."""
    P, R, p, amp = etat
    t3 = lambda q: P + q @ R.T
    poly = lambda m, q: cv2.fillPoly(m, [np.round(cam(t3(q))[0] * SS * 16).astype(np.int32)], 255, cv2.LINE_AA, 4)
    loin = -1 if (cam.pos - P) @ (R @ [0, 0, 1]) > 0 else 1
    def chaine(m, c):
        pts, z = cam(t3(np.array([(x, y, 0) for x, y, _ in c]))); r = np.array([k[2] for k in c]) * cam.f / z
        u = np.linspace(0, len(c) - 1, 40); i = np.arange(len(c))
        xs, ys, rs = (np.interp(u, i, v) for v in (pts[:, 0], pts[:, 1], r))
        for a in range(39):
            v = np.array([xs[a + 1] - xs[a], ys[a + 1] - ys[a]]); n = np.array([-v[1], v[0]]) / (np.linalg.norm(v) + 1e-6)
            A, B = np.array([xs[a], ys[a]]), np.array([xs[a + 1], ys[a + 1]])
            cv2.fillPoly(m, [np.round(np.array([A + n * rs[a], B + n * rs[a + 1], B - n * rs[a + 1], A - n * rs[a]]) * SS * 16).astype(np.int32)], 255, cv2.LINE_AA, 4)
            cv2.circle(m, tuple(int(v) for v in A * SS * 16), int(max(rs[a], .4) * SS * 16), 255, -1, cv2.LINE_AA, 4)
    for q in aile(e, p, amp, loin): poly(masques[0], q)
    q = np.array([(x, 0, z) for x, z in e["queue"]]); poly(masques[1], q)
    for c in ("corps", "bec", "pattes"):
        if e[c]: chaine(masques[1], e[c])
    for q in aile(e, p, amp, -loin): poly(masques[1], q)


def ciel(clair):
    y = np.linspace(0, 1, H)
    arr = [(0, "#9CC0D3"), (.6, "#DCEBF2"), (1, "#F6EEDC")] if clair else [(0, "#2F5673"), (.45, "#5F8CA6"), (.78, "#C9CDBE"), (1, "#F0CFA0")]
    c = np.stack([np.interp(y, [a for a, _ in arr], [bvr(h)[k] for _, h in arr]) for k in range(3)], 1)
    im = np.repeat(c[:, None], L, 1)
    X, Y = np.meshgrid(np.arange(L), np.arange(H))
    s = np.exp(-(((X - 1350) / 620) ** 2 + ((Y - 900) / 330) ** 2))[..., None]
    im = im + (np.array([200, 235, 255.]) - im) * s * .55
    return im + np.random.default_rng(1).normal(0, 1.2, (H, L, 1))              # grain : évite les bandes du dégradé


def sillage(im, pts3, cam, force=1., large=1.):
    """Trait de lumière : fin au loin dans le passé, halo additif. Il montre un chemin, pas de l'air."""
    if len(pts3) < 3: return im
    pts, z = cam(pts3)
    m = np.zeros((H, L), np.uint8); n = len(pts)
    coeur = np.zeros((H, L), np.float32)
    for i in range(n - 1):
        k = (i + 1) / n
        w = max(1, int(round(large * (1.5 + 5.5 * k) * min(3.2, 6 / z[i]) ** .6)))
        cv2.line(coeur, tuple(int(v * 16) for v in pts[i]), tuple(int(v * 16) for v in pts[i + 1]), float(k ** 1.3), w, cv2.LINE_AA, 4)
    halo = cv2.GaussianBlur(coeur, (0, 0), 16) * 1.5 + cv2.GaussianBlur(coeur, (0, 0), 5) * .6
    a = np.clip(halo * .55 * force, 0, 1)[..., None]
    im = im + (np.array([120, 205, 255.]) - im) * a * .55
    a = np.clip(cv2.GaussianBlur(coeur, (0, 0), 1) * force, 0, 1)[..., None]
    return im + (SILLAGE - im) * a


# ------------------------------------------------------------------ mise en scène
def heron(t):
    e = ESPECES["heron"]; ph = 2 * math.pi * e["f"] * t + .4
    x = -2.9 + 1.75 * t
    P = np.array([x, .05 * math.sin(ph + 2.6) + .10 * t, 0.0])                  # le corps monte quand l'aile s'abaisse
    return P, rot(0, .03, .03 * math.sin(t)), ph - .22 * math.sin(ph), 1.       # abaissement un peu plus long que la remontée


def cam_heron(t): return Camera((1.9 + .35 * t, -1.35, 3.5), (-1.15 + .95 * t, .10, 0), 33)


CLES = np.array([(-7, .6, -9), (-3.2, .2, -4.6), (.4, -.2, -1.2), (2.2, .1, 1.0), (.6, .8, 2.0), (-1.6, .7, .6), (-2.4, .3, -2.4), (-.4, .5, -5.4), (4.2, 1.3, -8.5)], float)
def _chemin():
    from scipy.interpolate import CubicSpline
    d = np.r_[0, np.cumsum(np.linalg.norm(np.diff(CLES, axis=0), axis=1) ** .75)]
    s = CubicSpline(d, CLES); u = np.linspace(0, d[-1], 4000); p = s(u)
    l = np.r_[0, np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))]
    return l, p
LONG, PTS = _chemin()
def pos_h(t): return np.array([np.interp((t + .02) / 3.1 * LONG[-1], LONG, PTS[:, k]) for k in range(3)])


def hirondelle(t):
    e = ESPECES["hirondelle"]; dt = .06
    a, b, c = pos_h(t - dt), pos_h(t), pos_h(t + dt)
    v = (c - a) / (2 * dt); acc = (c - 2 * b + a) / dt ** 2; vh = math.hypot(v[0], v[2])
    lat = (acc[2] * v[0] - acc[0] * v[2]) / (vh + 1e-6)
    # rafales : bat pour relancer, glisse dans le virage
    amp = max(1 - lis(.75, .95, t), lis(1.75, 1.95, t))
    ph = 2 * math.pi * e["f"] * t
    return b, rot(math.atan2(v[2], v[0]), math.atan2(v[1], vh), float(np.clip(math.atan(lat / 9.8 * .8), -1.25, 1.25))), ph, float(amp)


def cam_hir(t): return Camera((.3, -.5, 6.2), .32 * pos_h(t) + np.array([0, .1, 0]), 46)


SCENES = {"heron": (heron, cam_heron, 1, .9), "hirondelle": (hirondelle, cam_hir, 7, 1.6)}


def image(nom, t, fond):
    f, cam_, sous, _ = SCENES[nom]; e = ESPECES[nom]; cam = cam_(t)
    im = fond.copy()
    im = sillage(im, np.array([f(u)[0] for u in np.linspace(max(-.4, t - 1.5), t, 260)]), cam, large=1. if nom == "heron" else .8)
    A = [np.zeros((H, L), np.float32), np.zeros((H, L), np.float32)]
    for k in range(sous):                                                       # flou de mouvement : obturateur ouvert la moitié de l'image
        m = [np.zeros((H * SS, L * SS), np.uint8) for _ in A]
        u = t + (k / max(sous, 1) - .5) * .35 / FPS
        dessiner(m, e, f(u), cam)
        for a, b in zip(A, m): a += cv2.resize(b, (L, H), interpolation=cv2.INTER_AREA).astype(np.float32) / 255 / sous
    for a, coul in ((A[0], LOIN), (A[1], SOMBRE)): im = im + (coul - im) * a[..., None]
    return np.clip(im, 0, 255).astype(np.uint8)


if __name__ == "__main__":
    if sys.argv[1] == "image":
        cv2.imwrite(sys.argv[4], image(sys.argv[2], float(sys.argv[3]), ciel("clair" in sys.argv)))
    else:
        ff = subprocess.Popen([trouver_ffmpeg(), "-v", "error", "-y", "-f", "rawvideo", "-pix_fmt", "bgr24", "-s", f"{L}x{H}", "-r", "30", "-i", "-",
                               "-vf", "scale=out_color_matrix=bt709:out_range=tv,format=yuv420p", "-c:v", "libx264", "-crf", "16", "-preset", "fast", "-colorspace", "bt709",
                               "-color_primaries", "bt709", "-color_trc", "bt709", sys.argv[3]], stdin=subprocess.PIPE)
        fond = ciel(False)
        for i in range(90): ff.stdin.write(image(sys.argv[2], i / FPS, fond).tobytes())
        ff.stdin.close(); ff.wait()
