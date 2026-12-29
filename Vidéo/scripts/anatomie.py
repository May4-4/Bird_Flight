"""Partie 3 : anatomie dessinée sur le toucan filmé dans Unity (fond transparent).

python -X utf8 -P scripts/anatomie.py DOSSIER_IMAGES SORTIE debut fin [pas]   -> images i%04d.jpg
Tous les temps sont ceux de l'extrait ; sa seconde 0 est la seconde 37,1 de voix_intro_v2.wav (début de la partie 3).
"""
import glob
import sys
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, str(Path(__file__).resolve().parent))  # « python -P » ne l'ajoute pas
import polices  # noqa: E402

cv2.setNumThreads(2)
L, H, IPS, DUREE = 1920, 1080, 30, 17.65
hexa = lambda h: np.array([int(h[i:i + 2], 16) for i in (5, 3, 1)], np.float32)      # BGR
OS, FRAIS, USE, POUMON, MUSCLE, FOND = map(hexa, ("#FFF4DC", "#D8F6FF", "#8FA3B0", "#F2A7B8", "#D9734E", "#12222E"))
CIEL = hexa("#3E86B5"), hexa("#8CC3DE")
POLICE = ImageFont.truetype(polices.trouver("seguisb.ttf"), 50)


def l(a, b, t):
    k = np.clip((t - a) / (b - a), 0, 1)
    return k * k * (3 - 2 * k)


def fenetre(a, b, c, d, t):
    return l(a, b, t) * (1 - l(c, d, t))


# instants de la voix : « os creux » 2,8 ; « réserves d'air » 6,7 ; « expire » 10 ; « pectoraux » 14


def lisse(pts, n=24, ferme=True):
    p = np.array(pts, float)
    q = np.vstack([p[-1], p, p[:2]]) if ferme else np.vstack([p[0], p, p[-1]])
    u = np.linspace(0, 1, n, endpoint=False)[:, None]
    return np.vstack([.5 * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u ** 2 + (3 * b - a - 3 * c + d) * u ** 3)
                      for a, b, c, d in zip(q[:-3], q[1:-2], q[2:-1], q[3:])])


ARRIERE = [(6, 47), (16, 62), (32, 69), (47, 62), (50, 47), (41, 34), (24, 30), (10, 36)]
AVANT = [(77, 58), (84, 69), (94, 70), (99, 59), (93, 48), (82, 47)]
POUMONS = [(50, 72), (55, 81), (66, 83), (75, 77), (73, 69), (62, 65), (53, 66)]
PECTORAL = [(45, 17), (60, 28), (78, 35), (92, 32), (97, 20), (89, 8), (74, 3), (58, 7)]
CONDUIT = [(150, 88), (128, 82), (104, 78), (90, 75), (76, 74)]


def gonfle(pts, k):
    p = np.array(pts, float)
    c = p.mean(0)
    return c + (p - c) * k


class Toile:
    def __init__(s, im):
        s.im = im

    def forme(s, pts, coul, a, bord=None, ep=6, halo=0):
        if a <= .01:
            return
        x0, y0 = np.maximum(pts.min(0) - 70, 0).astype(int)
        x1, y1 = np.minimum(pts.max(0) + 70, (L, H)).astype(int)
        if x1 <= x0 or y1 <= y0:
            return
        p = np.round((pts - (x0, y0)) * 16).astype(np.int32)
        z = s.im[y0:y1, x0:x1]
        m = np.zeros(z.shape[:2], np.uint8)
        cv2.fillPoly(m, [p], 255, cv2.LINE_AA, 4)
        if halo:
            g = cv2.GaussianBlur(m, (0, 0), 22)[..., None] / 255
            z += (coul - z) * g * a * halo
        prof = cv2.GaussianBlur(m, (0, 0), 16)[..., None] / 255                   # volume : bord plus clair que le centre
        t = coul * (1.12 - .34 * prof)
        z += (np.minimum(t, 255) - z) * (m[..., None] / 255) * a
        if bord is not None:
            b = np.zeros_like(m)
            cv2.polylines(b, [p], True, 255, ep, cv2.LINE_AA, 4)
            z += (bord - z) * (b[..., None] / 255) * min(1, a * 1.25)

    def ligne(s, pts, coul, a, ep):
        if a <= .01:
            return
        m = np.zeros((H, L), np.uint8)
        cv2.polylines(m, [np.round(pts * 16).astype(np.int32)], False, 255, ep, cv2.LINE_AA, 4)
        x, y, w, h = cv2.boundingRect(m)
        z, k = s.im[y:y + h, x:x + w], m[y:y + h, x:x + w, None] / 255
        z += (coul - z) * k * a

    def points(s, chemin, coul, a, avance, n=16, r=10):
        if a <= .01:
            return
        d = np.r_[0, np.cumsum(np.hypot(*np.diff(chemin, axis=0).T))]
        for k in range(n):
            u = (k / n + avance) % 1
            x, y = np.interp(u * d[-1], d, chemin[:, 0]), np.interp(u * d[-1], d, chemin[:, 1])
            f = a * min(1, 6 * u, 6 * (1 - u))
            for rr, ff in ((r * 2.1, .22), (r, 1)):
                an = np.linspace(0, 2 * np.pi, 20)
                s.forme(np.c_[x + rr * np.cos(an), y + rr * np.sin(an)], coul, f * ff)


def etiquette(im, texte, pos, cibles, coul, a):
    if a <= .01:
        return im
    b = POLICE.getbbox(texte)
    w, h = b[2] + 44, 76
    x, y = int(pos[0]), int(pos[1])
    t = Toile(im)
    for c in cibles:
        dep = np.array([np.clip(c[0], x + 10, x + w - 10), y if c[1] < y else y + h], float)
        t.ligne(np.array([dep, c]), coul, a, 5)
        an = np.linspace(0, 2 * np.pi, 24)
        t.forme(np.c_[c[0] + 11 * np.cos(an), c[1] + 11 * np.sin(an)], coul, a)
    c = Image.new("L", (w, h))
    ImageDraw.Draw(c).rounded_rectangle((0, 0, w - 1, h - 1), 20, fill=255)
    f = np.asarray(c)[..., None] / 255
    g = Image.new("L", (w, h))
    ImageDraw.Draw(g).text((22, 3), texte, font=POLICE, fill=255)
    z = im[y:y + h, x:x + w]
    z += (FOND * .8 - z) * f * a * .82
    z += (coul - z) * (np.asarray(g)[..., None] / 255) * a
    return im


def main():
    dos, but, i0, i1 = sys.argv[1], sys.argv[2], int(sys.argv[3]), int(sys.argv[4])
    pas = int(sys.argv[5]) if len(sys.argv) > 5 else 1
    P = {}
    for f in glob.glob(dos + "/p*.csv"):
        for r in open(f):
            v = [float(x) for x in r.split(";")]
            P[int(v[0])] = (v[1], np.array(v[2:]).reshape(-1, 2) * 1.5)
    lit = lambda k: cv2.resize(cv2.imread(f"{dos}/f{k:04d}.png", -1), (L, H), interpolation=cv2.INTER_AREA).astype(np.float32) / 255
    deg = np.linspace(0, 1, H, dtype=np.float32)[:, None, None]
    ciel = (CIEL[0] * (1 - deg) + CIEL[1] * deg) * np.ones((1, L, 1), np.float32)
    for i in range(i0, min(i1, int(DUREE * IPS)), pas):
        t = i / IPS
        a, (ph, pts) = lit(i), P[i]
        nuit = fenetre(.4, 2.3, 16.1, 17.4, t)
        m = a[..., 3:]
        c = 255 * np.clip(a[..., :3] / np.maximum(m, .02) * 1.7, 0, 1) ** .6
        gris = c.mean(2, keepdims=True)
        rayon = FOND * 1.25 + gris * np.array([.40, .31, .22], np.float32)                     # toucan assombri, bleuté
        fond = ciel * (1 - nuit) + FOND * nuit
        im = (fond * (1 - m) + (c * (1 - nuit) + rayon * nuit) * m).astype(np.float32)
        flou = cv2.GaussianBlur(m[..., 0], (0, 0), 7)[..., None]                       # liseré clair autour du corps
        im += (FRAIS - im) * np.clip(m * (1 - flou) * 1.5, 0, 1) * nuit * .55
        o, ex, ey = pts[8], pts[9] - pts[8], pts[10] - pts[8]
        pose = lambda q: o + (-2.5 + 3.1 * np.atleast_2d(q)[:, :1] / 100) * ex + (-1.2 + 1.85 * np.atleast_2d(q)[:, 1:] / 100) * ey
        T = Toile(im)
        ech = np.hypot(*ex) / 254

        # squelette discret, puis un os qui s'éclaire et s'ouvre
        ga = fenetre(1.8, 2.8, 15.9, 16.8, t)
        ep, cou, main_ = pts[0], pts[1], pts[2]
        va = fenetre(2.6, 3.2, 5.9, 6.6, t)
        ouvre = l(3.1, 4.0, t)
        T.ligne(lisse([pose((0, 80))[0], pose((30, 86))[0], pose((65, 89))[0], pts[5], pts[6]], ferme=False), OS, ga * .30, int(13 * ech))
        T.ligne(np.array([cou, main_]), OS, ga * .30, int(17 * ech))

        def os_(A, B, larg):
            d = B - A
            n_ = np.array([-d[1], d[0]]) / np.hypot(*d)
            prof = [(0, 1.5), (.06, 1.75), (.14, 1.15), (.3, .9), (.5, .82), (.7, .9), (.86, 1.15), (.94, 1.7), (1, 1.45)]
            return lisse([A + d * q + n_ * w * larg for q, w in prof] + [A + d * q - n_ * w * larg for q, w in prof[::-1]], 10)
        T.forme(os_(ep, cou, 24 * ech), OS, max(ga * .42, va), halo=.45 * va)
        if va > .01:
            A, B = ep + (cou - ep) * .17, ep + (cou - ep) * .83
            T.forme(os_(A, B, 13 * ech * ouvre + .1), FOND * .75, va * ouvre)
            T.points(np.array([A, B]), FRAIS, va * ouvre, .35 * t, 7, 5 * ech)

        # respiration : deux soufflets, un poumon qui ne change pas de taille
        r = fenetre(6.2, 6.8, 12.3, 13.0, t)
        plein = fenetre(6.9, 9.3, 9.8, 12.1, t)
        insp, expi = fenetre(6.7, 7.1, 9.2, 9.6, t), fenetre(9.7, 10.1, 12.1, 12.6, t)
        reste = fenetre(12.3, 13.0, 15.9, 16.8, t) * .16
        ar = lisse(pose(gonfle(ARRIERE, .66 + .34 * plein)))
        av = lisse(pose(gonfle(AVANT, .66 + .34 * plein)))
        po = lisse(pose(POUMONS))
        T.forme(ar, FRAIS * .82, r * .50 + reste, FRAIS, int(6 * ech) + 1)
        T.forme(av, USE, r * .55 + reste, USE * 1.25, int(6 * ech) + 1)
        T.forme(po, POUMON, r * .92 + reste, POUMON * 1.08, int(6 * ech) + 1)
        for q in (-3.6, -1.2, 1.2, 3.6):                                              # parabronches : fins tubes parallèles
            T.ligne(lisse(pose([(54.5 + abs(q) * .5, 73 + q), (63, 75 + q), (72.5 - abs(q) * .5, 74.5 + q)]), ferme=False), POUMON * .55, r * .8, max(2, int(5 * ech)))
        tube = lisse(np.vstack([pts[7] + (pts[6] - pts[7]) * .3, pts[6], pts[5], pose(CONDUIT[2:])]), ferme=False)
        T.ligne(tube, USE * .75, r * .55, int(30 * ech))
        entre = lisse(np.vstack([tube[::12], pose([(60, 60), (45, 54), (28, 50)])]), ferme=False)
        T.points(entre, FRAIS, insp, .62 * (t - 6.7), 17, 10 * ech)
        T.points(lisse(pose([(60, 74), (74, 72), (88, 60)]), ferme=False), USE * 1.15, insp, .8 * (t - 6.7), 5, 9 * ech)
        T.points(lisse(pose([(20, 48), (38, 56), (52, 70), (64, 75)]), ferme=False), FRAIS, expi, .8 * (t - 9.7), 10, 10 * ech)
        T.points(lisse(np.vstack([pose([(88, 59), (98, 73)]), tube[::12][::-1][1:]]), ferme=False), USE * 1.15, expi, .7 * (t - 9.7), 10, 9 * ech)

        # pectoraux : se contractent quand l'aile s'abaisse (phase .5 -> 1)
        pe = fenetre(12.8, 13.5, 15.9, 16.8, t)
        con = np.sin(np.pi * np.clip((ph - .5) / .5, 0, 1)) if t > 12.9 else 0
        q = np.array(PECTORAL, float)
        q[:, 1] = 23 + (q[:, 1] - 19) * (1 + .28 * con)
        q[:, 0] = 78 + (q[:, 0] - 78) * (1 - .10 * con)
        T.ligne(np.array([pose((84, 30))[0], ep + (cou - ep) * .16]), MUSCLE * .9 + 20, pe * .85, int(26 * ech))
        T.forme(lisse(pose(q)), MUSCLE * (1 + .22 * con), pe * .93, MUSCLE * 1.25, int(6 * ech) + 1, halo=.35 * con)
        for f in np.linspace(.18, .82, 5):                                            # fibres, vers l'épaule
            bas, haut = np.array([48 + 45 * f, 23 - 14 * np.sin(np.pi * f)]), np.array([62 + 30 * f, 29 + 5 * np.sin(np.pi * f)])
            T.ligne(lisse(np.vstack([pose(bas), pose((bas + haut) / 2 + (1.5, 0)), pose(haut)]), ferme=False), MUSCLE * .62, pe * .7, max(3, int(6 * ech)))

        im = T.im
        milieu = ep + (cou - ep) * .62
        etiquette(im, "os creux (légers)", (milieu[0] + 250, milieu[1] - 50), [milieu], OS, fenetre(3.1, 3.6, 5.8, 6.3, t))
        ea = fenetre(6.9, 7.4, 12.2, 12.7, t)
        g_, d_ = pose((28, 38))[0], pose((90, 52))[0]
        etiquette(im, "sacs aériens postérieurs", (g_[0] - 430, H - 130), [g_], FRAIS, ea)
        etiquette(im, "sacs aériens antérieurs", (d_[0] - 130, H - 130), [d_], FRAIS, ea)
        etiquette(im, "parabronches (poumon)", (pose((97, 0))[0][0] + 60, pose((0, 128))[0][1] - 60), [pose((68, 78))[0]], POUMON, ea)
        etiquette(im, "inspiration", (L - 400, 40), [], OS, fenetre(6.9, 7.3, 9.3, 9.6, t))
        etiquette(im, "expiration", (L - 400, 40), [], OS, fenetre(9.7, 10.1, 12.2, 12.6, t))
        etiquette(im, "pectoraux", (pose((74, 0))[0][0] - 130, min(H - 100, pose((0, -28))[0][1])), [pose((74, 12))[0]], MUSCLE * 1.25, fenetre(13.7, 14.2, 15.8, 16.4, t))
        im = np.clip(im, 0, 255).astype(np.uint8)
        open(f"{but}/i{i:04d}.jpg", "wb").write(cv2.imencode(".jpg", im, [1, 95])[1].tobytes())


if __name__ == "__main__":
    main()
