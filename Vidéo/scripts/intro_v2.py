"""Nouvelle introduction (parties 1 à 10), calée sur exports/_travail/voix_intro_v2.wav : le temps t est celui de la voix.

  python -X utf8 -P scripts/intro_v2.py preparer VUES              recadre et étalonne les vues du toucan et de l'humain (Unity)
  python -X utf8 -P scripts/intro_v2.py images VUES ANATOMIE SORTIE debut fin [pas]
VUES : f%04d.png et p*.csv filmés dans Unity, fond transparent.
  0-47 profil, un battement ; 48-95 le même, trois quarts dessous ; 120-167 le même, de dos ;
  168-207 humain, bras de -78 à +78 degrés ; 208-239 plané, la caméra passe du profil au dessous.
"""
import glob
import json
import math
import subprocess
import sys
from functools import lru_cache
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, str(Path(__file__).resolve().parent))
from anatomie import CIEL, FOND, Toile, fenetre, hexa, l, lisse  # noqa: E402

RACINE = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(RACINE / "exports/_travail/essais_da"))
import oiseaux  # noqa: E402
import polices  # noqa: E402

L, H, IPS, FIN = 1920, 1080, 30, 150.2
VERT, BLEU, ROUGE, GRIS, JAUNE = map(hexa, ("#78EB6E", "#46BEFF", "#FF5A5A", "#DDE1E6", "#FFC83C"))
TRAIT, ANCIEN, BLANC, NOIR, LUMIERE = map(hexa, ("#FFF1C9", "#F4F1EA", "#FFFFFF", "#14222C", "#FFE7A8"))
GRAS, ITAL = polices.trouver("seguisb.ttf"), polices.trouver("cambriaz.ttf")
VUES = ANATOMIE = None
v2 = lambda *a: np.array(a, float)
mel = lambda a, b, k: a + (b - a) * k


# ---------------------------------------------------------------- vues filmées
joueur = lambda i: 168 <= i < 208 or 3000 <= i < 4000


def preparer(dos, i0=0, i1=9999):
    """Vues 1000 : profil ; 2000 : trois quarts (240 poses par battement) ; 3000 : joueur (0,5°) ; 4000 : caméra du plané."""
    P = {}
    for f in glob.glob(dos + "/p*.csv"):
        for r in open(f):
            v = [float(x) for x in r.split(";")]
            P[int(v[0])] = (np.array(v[2:]).reshape(-1, 2) * 2).tolist()
    info = {}
    for i, p in P.items():
        if not i0 <= i < i1:
            continue
        a = cv2.imread(f"{dos}/f{i:04d}.png", -1)
        x, y, w, h = cv2.boundingRect((a[..., 3] > 3).astype(np.uint8))
        x, y, w, h = max(x - 4, 0), max(y - 4, 0), w + 8, h + 8
        a = a[y:y + h, x:x + w].astype(np.float32) / 255
        m = a[..., 3:]
        if joueur(i):
            c = np.ones_like(a[..., :3]) * NOIR / 255
        else:
            c = np.clip(a[..., :3] / np.maximum(m, .02) * 1.7, 0, 1) ** .6
        cv2.imwrite(f"{dos}/c{i:04d}.png", np.round(np.dstack([c * m, m]) * 255).astype(np.uint8))
        info[i] = [x, y, p]
    json.dump(info, open(f"{dos}/vues{i0}.json", "w"))


@lru_cache(1)
def infos():
    return {int(k): (v[0], v[1], np.array(v[2])) for f in glob.glob(VUES + "/vues*.json") for k, v in json.load(open(f)).items()}


@lru_cache(24)
def vue(i, k):
    """Vue i réduite d'un facteur k (alpha prémultiplié)."""
    a = cv2.imread(f"{VUES}/c{i:04d}.png", -1)
    if k < 1:
        a = cv2.resize(a, None, fx=k, fy=k, interpolation=cv2.INTER_AREA)
    return a.astype(np.float32) / 255


class Pose:
    """Une vue posée dans l'image : ancre (px de la vue) en pos, échelle, rotation en degrés (positif : sens horaire)."""

    def __init__(s, i, pos, ech, rot=0, ancre=None):
        s.i, s.ech = i, ech
        x, y, p = infos()[i]
        s.p = p
        c, n = math.cos(math.radians(rot)), math.sin(math.radians(rot))
        s.R = np.array([[c, -n], [n, c]]) * ech
        s.an = p[3 if joueur(i) else 8] if ancre is None else np.array(ancre, float)
        s.pos, s.xy = np.array(pos, float), np.array([x, y], float)

    def px(s, q):
        return s.pos + s.R @ (np.array(q, float) - s.an)

    def os(s, k):
        return s.px(s.p[k])

    def main(s, k):
        """Paume : un peu plus loin que le poignet. k : 2 ou 7."""
        return s.os(k) + (s.os(k) - s.os(k - 1)) * .30

    def poser(s, im, a=1., ombre=0., moitie=0):
        """ombre : 0 couleurs, 1 silhouette ; moitie : -1 garde la gauche, +1 la droite."""
        if a <= .01:
            return s
        k = max(.05, min(1, math.ceil(s.ech * 1.15 * 20) / 20))
        v = vue(s.i, k)
        h, w = v.shape[:2]
        A = s.R / k
        b = s.pos + s.R @ (s.xy - s.an)
        co = np.array([[0, 0], [w, 0], [w, h], [0, h]]) @ A.T + b
        x0, y0 = np.maximum(np.floor(co.min(0)), 0).astype(int)
        x1, y1 = np.minimum(np.ceil(co.max(0)) + 1, (L, H)).astype(int)
        if x1 <= x0 or y1 <= y0:
            return s
        r = cv2.warpAffine(v, np.c_[A, b - (x0, y0)], (int(x1 - x0), int(y1 - y0)), flags=cv2.INTER_LINEAR)
        if moitie:
            c = int(round(s.pos[0])) - x0
            r = r.copy()
            if moitie < 0:
                r[:, max(c, 0):] = 0
            else:
                r[:, :max(c, 0)] = 0
        m = r[..., 3:] * a
        c = r[..., :3] * 255 * a
        if ombre:
            c = c * (1 - ombre) + NOIR * m * ombre
        z = im[y0:y1, x0:x1]
        z *= 1 - m
        z += c
        return s


battement = lambda ph, base=1000: base + int(round((ph % 1) * 240)) % 240
humain_i = lambda deg: 3000 + int(np.clip(round((deg + 78) * 2), 0, 312))
PLANE_DOS = 120 + 35                                                             # ailes étendues, vues de dos


# ---------------------------------------------------------------- dessin
@lru_cache(1)
def fond_ciel():
    d = np.linspace(0, 1, H, dtype=np.float32)[:, None, None]
    return (CIEL[0] * (1 - d) + CIEL[1] * d) * np.ones((1, L, 1), np.float32)


@lru_cache(1)
def nuages():
    """Voiles de nuages, périodiques en largeur : ils défilent et donnent la vitesse."""
    g, W = np.random.default_rng(7), 2 * L
    s = np.zeros((H, W), np.float32)
    for n, p in ((3, 1.), (6, .6), (12, .34), (24, .18), (48, .09)):
        q = g.random((n * 2, n)).astype(np.float32)
        q = np.hstack([q, q, q])
        z = cv2.resize(q, (W * 3, H), interpolation=cv2.INTER_CUBIC)[:, W:2 * W]
        s += p * z
    s = (s - s.min()) / np.ptp(s)
    y = np.linspace(0, 1, H)[:, None]
    a = np.clip((s - .54) / .30, 0, 1) ** 1.3 * (.18 + .55 * np.exp(-((y - .72) / .28) ** 2))
    return a.astype(np.float32)


def ciel(dx=0., dy=0., voile=1.):
    im = fond_ciel().copy()
    n = nuages()
    x = int(round(dx)) % n.shape[1]
    b = np.concatenate([n[:, x:], n[:, :x]], 1)[:, :L]
    if dy:
        b = cv2.warpAffine(b, np.float32([[1, 0, 0], [0, 1, dy]]), (L, H), borderMode=cv2.BORDER_REFLECT)
    im += (BLANC - im) * (b * voile * .75)[..., None]
    return im


def police(chemin, corps):
    return _police(chemin, int(corps))


@lru_cache(32)
def _police(chemin, corps):
    return ImageFont.truetype(chemin, corps)


def texte(im, morceaux, pos, corps=52, coul=BLANC, a=1., pol=GRAS, fond=True):
    """morceaux : texte, ou liste de textes et de ("indice", "x") ; centré sur pos."""
    if a <= .01:
        return
    morceaux = [morceaux] if isinstance(morceaux, str) else morceaux
    f, fi = police(pol, corps), police(pol, corps * .62)
    larg = sum((f if isinstance(m, str) else fi).getlength(m if isinstance(m, str) else m[1]) for m in morceaux)
    w, h = int(larg) + 48, int(corps * 1.52)
    k = Image.new("L", (w, h))
    d, x = ImageDraw.Draw(k), 24.
    for m in morceaux:
        ff, s = (f, m) if isinstance(m, str) else (fi, m[1])
        d.text((x, h * .5 + corps * .35 + (0 if isinstance(m, str) else corps * .2)), s, font=ff, fill=255, anchor="ls")
        x += ff.getlength(s)
    x0, y0 = int(np.clip(pos[0] - w / 2, 12, L - w - 12)), int(np.clip(pos[1] - h / 2, 12, H - h - 12))
    z = im[y0:y0 + h, x0:x0 + w]
    if fond:
        c = Image.new("L", (w, h))
        ImageDraw.Draw(c).rounded_rectangle((0, 0, w - 1, h - 1), 16, fill=255)
        z += (FOND - z) * (np.asarray(c)[..., None] / 255) * a * .78
    z += (coul - z) * (np.asarray(k)[..., None] / 255) * a


def fleche(im, o, v, coul, a=1., e=22, vide=False):
    """Force : flèche pleine. Vitesse (vide) : contour épais. Contour sombre partout."""
    n = float(np.hypot(*v))
    if a <= .01 or n < 14:
        return
    o, u = np.array(o, float), np.array(v, float) / n
    q, t = v2(-u[1], u[0]), min(56., n * .62)
    c = np.array([o + q * e / 2, o + u * (n - t) + q * e / 2, o + u * (n - t) + q * t * .52, o + u * n,
                  o + u * (n - t) - q * t * .52, o + u * (n - t) - q * e / 2, o - q * e / 2])
    T = Toile(im)
    ferme = np.vstack([c, c[:1]])
    T.ligne(ferme, FOND, a * .8, 13)
    if vide:
        T.ligne(ferme, coul, a, 6)
    else:
        T.forme(c, coul * .97, a, coul, 2)


def sillage(im, pts, a=1., large=9, coul=TRAIT, traine=True):
    """Chemin parcouru : trait de lumière qui s'efface vers le passé."""
    pts = np.array(pts, float)
    if len(pts) < 2 or a <= .01:
        return
    m = np.zeros((H, L), np.float32)
    n = len(pts)
    for i in range(n - 1):
        k = (i + 1) / n if traine else 1.
        cv2.line(m, tuple(int(q * 16) for q in pts[i]), tuple(int(q * 16) for q in pts[i + 1]), float(k), max(1, int(large * (.35 + .65 * k))), cv2.LINE_AA, 4)
    petit = cv2.resize(m, (L // 4, H // 4), interpolation=cv2.INTER_AREA)
    halo = cv2.resize(cv2.GaussianBlur(petit, (0, 0), 5), (L, H))
    im += (hexa("#FFD98A") - im) * np.clip(halo * .75 * a, 0, 1)[..., None]
    im += (coul - im) * np.clip(m * a, 0, 1)[..., None]


def tirets(im, pts, coul, a=1., e=8, plein=26, vide=20):
    pts = np.array(pts, float)
    if len(pts) < 2 or a <= .01:
        return
    d = np.r_[0, np.cumsum(np.hypot(*np.diff(pts, axis=0).T))]
    T, s = Toile(im), 0.
    while s < d[-1]:
        u = np.linspace(s, min(s + plein, d[-1]), 6)
        q = np.c_[np.interp(u, d, pts[:, 0]), np.interp(u, d, pts[:, 1])]
        T.ligne(q, FOND, a * .7, e + 6)
        T.ligne(q, coul, a, e)
        s += plein + vide


def disque(im, c, r, coul, a=1., halo=True):
    an = np.linspace(0, 2 * np.pi, 40)
    q = np.c_[c[0] + r * np.cos(an), c[1] + r * np.sin(an)]
    if halo:
        Toile(im).forme(q, coul, a, halo=.7)
    else:
        Toile(im).forme(q, coul, a)


def manette(im, c, a=1., r=17):
    disque(im, c, r + 5, FOND, a * .8, False)
    disque(im, c, r, JAUNE, a)


def cadre(im, img, x, y, a=1., bord=6):
    h, w = img.shape[:2]
    z = im[y - bord:y + h + bord, x - bord:x + w + bord]
    z += (BLANC - z) * a
    z = im[y:y + h, x:x + w]
    z += (img.astype(np.float32) - z) * a


# ---------------------------------------------------------------- oiseaux dessinés (partie 1)
E = oiseaux.ESPECES
E["heron"].update(corde=[(0, .34), (.3, .40), (.62, .40), (.85, .30), (1, .16)], creux=.004, wp=.19, lp=.52)
E["hirondelle"].update(b=.55, creux=.004,
                       queue=[(-.30, .035), (-.52, .09), (-.74, .15), (-.54, .035), (-.46, .0), (-.54, -.035), (-.74, -.15), (-.52, -.09), (-.30, -.035)])
E["moineau"] = dict(b=.40, corde=[(0, .30), (.4, .32), (.75, .25), (1, .12)], pw=.55, avant=.15, arriere=.22, pli=.9, A=1.05, base=.10, courbe=.5, vrille=.3,
                    plumes=8, lp=.62, wp=.10, ouvre=1.15, creux=.004,
                    corps=[(-.32, .02, .03), (-.18, .0, .09), (.02, -.02, .135), (.18, .0, .125), (.30, .07, .098), (.37, .085, .075)],
                    bec=[(.40, .08, .045), (.485, .065, .008)], pattes=[], queue=[(-.24, .05), (-.56, .075), (-.54, .0), (-.56, -.075), (-.24, -.05)], f=7.)
E["goeland"] = dict(b=.98, corde=[(0, .24), (.4, .25), (.7, .19), (1, .04)], pw=.48, avant=.24, arriere=.36, pli=.7, A=.55, base=.14, courbe=.55, vrille=.2,
                    plumes=7, lp=.36, wp=.10, ouvre=.62, creux=.003,
                    corps=[(-.34, .0, .035), (-.18, .0, .085), (.05, .0, .115), (.24, .02, .10), (.36, .045, .08), (.43, .05, .065)],
                    bec=[(.47, .045, .036), (.60, .03, .016), (.63, .012, .006)], pattes=[], queue=[(-.24, .07), (-.48, .12), (-.50, .0), (-.48, -.12), (-.24, -.07)], f=1.8)


def oiseau(im, nom, etat, cam, a=1., flou=1, repos=False):
    e = E[nom]
    if a <= .01:
        return
    for k in range(1):
        m = [np.zeros((H * 2, L * 2), np.uint8) for _ in range(2)]
        for u in range(flou):
            P, R, ph, amp = etat(u / max(flou, 1) - .5) if flou > 1 else etat(0)
            q = [np.zeros((H * 2, L * 2), np.uint8) for _ in range(2)] if flou > 1 else m
            if repos:
                garde, oiseaux.aile = oiseaux.aile, lambda *_: []
                oiseaux.dessiner(q, e, (P, R, ph, amp), cam)
                oiseaux.aile = garde
            else:
                oiseaux.dessiner(q, e, (P, R, ph, amp), cam)
            if flou > 1:
                for b, c in zip(m, q):
                    cv2.add(b, (c // flou), b)
    for b, coul in zip(m, (hexa("#223745"), NOIR)):
        x, y, w, h = cv2.boundingRect(b)
        if w == 0:
            continue
        x, y = x // 2 * 2, y // 2 * 2
        w, h = min((w + 3) // 2 * 2, 2 * L - x), min((h + 3) // 2 * 2, 2 * H - y)
        s = cv2.resize(b[y:y + h, x:x + w], (w // 2, h // 2), interpolation=cv2.INTER_AREA).astype(np.float32)[..., None] / 255
        z = im[y // 2:y // 2 + h // 2, x // 2:x // 2 + w // 2]
        z += (coul - z) * np.minimum(s * 1.02, 1) * a


CAM0 = oiseaux.Camera((0, 0, 5), (0, 0, 0), 38)                                   # 6,1 m sur 3,4 m à la profondeur 0
rot = oiseaux.rot


def moineau_envol(t):                                                             # quitte sa branche
    k = max(t - .42, 0)
    return v2(-1.55 + 2.0 * k ** 1.5, -.52 + 2.4 * k ** 1.15 - .25 * k * k, 0)


def goeland_bonds(t):                                                             # bonds d'élan, puis décolle
    x = -3.3 + 2.55 * t
    saut = abs(math.sin(math.pi * t / .48)) * .26 if t < 1.44 else 0
    return v2(x, -1.28 + saut + 1.5 * max(t - 1.44, 0) ** 1.4, 0)


def passe_moineau(t):                                                             # vol battu rapide
    return v2(-3.5 + 5.4 * t, .75 + .10 * math.sin(9 * t), 0)


def goeland_plane(t):
    return v2(-3.1 + .92 * t, .78 - .16 * t, 0)


def cam_goeland(u):
    """Vue d'en dessous, pour voir les deux ailes étendues."""
    d = -(goeland_plane(u) - goeland_plane(0))
    return oiseaux.Camera(d + v2(1.6, -2.7, 4.4), d, 38)


def etat(f, t, nom, amp=1., pente=None, roulis=0., phase=0.):
    e = E[nom]

    def g(du=0.):
        u = t + du * .35 / IPS
        a, b = f(u - .03), f(u + .03)
        v = (b - a) / .06
        p = math.atan2(v[1], max(abs(v[0]), .3)) * .5 if pente is None else pente
        return f(u), rot(0, p, roulis), 2 * math.pi * e["f"] * u + phase, amp
    return g


def partie1(t):
    im = ciel(40 * t)
    T = Toile(im)
    # moineau : envol soudain
    a = fenetre(-.5, -.1, 1.9, 2.3, t)
    if a > .01:
        br = CAM0(np.array([(-3.4, -.98, 0), (-2.6, -.80, 0), (-1.9, -.70, 0), (-1.2, -.68, 0)]))[0]
        for k, e in enumerate((26, 19, 12)):
            T.ligne(br[k:k + 2], NOIR, a, e)
        T.ligne(CAM0(np.array([(-2.4, -.76, 0), (-2.1, -.45, 0)]))[0], NOIR, a, 9)
        if t < 1.8:
            sillage(im, CAM0(np.array([moineau_envol(u) for u in np.linspace(max(.42, t - .8), max(t, .43), 40)]))[0], l(.45, .7, t) * a)
            oiseau(im, "moineau", etat(moineau_envol, t, "moineau", pente=.45, phase=-2.9 * 2 * math.pi), CAM0, a, 3 if t > .42 else 1, repos=t < .40)
    # goéland : bonds d'élan au ras du bas de l'image
    u = t - 1.25
    if 0 < u < 2.6:
        amp = .55 + .45 * l(1.3, 1.6, u)
        sillage(im, CAM0(np.array([goeland_bonds(q) for q in np.linspace(max(0, u - 1.1), u, 60)]))[0], .9)
        oiseau(im, "goeland", etat(goeland_bonds, u, "goeland", amp, pente=.10 + .22 * l(1.4, 1.8, u)), CAM0, 1, 2)
    # moineau : battements rapides
    u = t - 2.95
    if 0 < u < 1.4:
        sillage(im, CAM0(np.array([passe_moineau(q) for q in np.linspace(max(0, u - .5), u, 40)]))[0], .9)
        oiseau(im, "moineau", etat(passe_moineau, u, "moineau", pente=.03), CAM0, 1, 3)
    # héron : battements amples
    u = t - 3.75
    if 0 < u < 2.0:
        a, s = fenetre(3.75, 4.0, 5.3, 5.7, t), .15 + u * 1.05
        cam = oiseaux.Camera((1.5 + .35 * s, -1.0, 4.6), (-1.15 + .95 * s, .10, 0), 36)
        sillage(im, cam(np.array([oiseaux.heron(q)[0] * v2(1, .5, 1) for q in np.linspace(s - 1.3, s, 80)]))[0], a * .8)
        oiseau(im, "heron", lambda du: oiseaux.heron(s + du * .5 / IPS), cam, a, 1)
    # hirondelle : virage serré
    u = t - 5.2
    if 0 < u < 1.75:
        a, s = fenetre(5.2, 5.35, 6.6, 6.95, t), .62 + u * 1.25
        cam = oiseaux.Camera((.3, -.5, 5.4), .32 * oiseaux.pos_h(s) + v2(0, .1, 0), 46)
        sillage(im, cam(np.array([oiseaux.pos_h(q) for q in np.linspace(max(0, s - 1.1), s, 150)]))[0], a)
        oiseau(im, "hirondelle", lambda du: oiseaux.hirondelle(s + du * .4 / IPS), cam, a, 5)
    # goéland : long plané, qui devient le toucan
    u = t - 6.4
    if 0 < u < 4.2:
        a, cam = 1 - l(9.5, 10.1, t), cam_goeland(u)
        dec = cam(goeland_plane(0))[0][0] - CAM0(goeland_plane(u))[0][0]
        sillage(im, CAM0(np.array([goeland_plane(q) for q in np.linspace(max(-.3, u - 2.6), u, 80)]))[0] + dec, l(6.4, 7, t) * a)
        oiseau(im, "goeland", etat(goeland_plane, 0, "goeland", .06, pente=-.10, phase=1.2), cam, a)
    if t > 9.4:
        depart = cam_goeland(t - 6.4)(goeland_plane(0))[0][0]
        pos = mel(depart, v2(930, 560), l(9.6, 11.3, t))
        k = l(9.5, 10.1, t)
        ph = .735 + (t - 10.2) / 1.5 if t > 10.2 else .735
        i = 208 if t <= 10.2 else battement(ph)
        p = Pose(i, pos, mel(.34, .62, l(9.6, 11.3, t))).poser(im, k, 1 - l(10.0, 10.9, t))
        c = p.os(8)
        q = 1 - l(17.1, 17.6, t)
        n = 230 * l(11.1, 11.6, t)
        fleche(im, c + (0, 45), v2(0, n), ROUGE, l(11.1, 11.4, t) * q)
        texte(im, "poids", c + (0, 60 + n + 40), 52, ROUGE, l(11.2, 11.6, t) * q)
        n = 230 * l(12.3, 12.9, t) + 45 * fenetre(14.0, 14.5, 15.6, 16.0, t)
        fleche(im, c + (0, -45), v2(0, -n), VERT, l(12.3, 12.6, t) * q)
        texte(im, "portance", c + (165, -30 - n), 52, VERT, l(12.4, 12.8, t) * q)
    return im


# ---------------------------------------------------------------- partie 2 : battement, plané
def phase2(t):
    """0,5 : aile haute ; 1 : aile basse. L'abaissement est très ralenti pendant que la voix l'explique."""
    return float(np.interp(t, [17.5, 18.45, 22.2, 23.9, 25.1, 26.3, 27.5, 28.1], [.42, .50, .97, 1.5, 2.4, 3.3, 4.25, 4.735]))


def partie2(t):
    vit = 60 + 160 * l(23.5, 24.5, t)
    im = ciel(680 + 60 * (t - 17) + 160 * max(t - 24, 0), 0)
    k = l(30.9, 36.6, t)                                                          # le plané descend en pente douce
    pente = 11.
    d = v2(math.cos(math.radians(pente)), math.sin(math.radians(pente)))
    depart, centre = v2(640, 430), v2(930, 560)
    ce = mel(centre, depart, l(28.3, 30.8, t))
    pos = ce + d * 720 * (t - 31.0) / 5.6 * l(30.6, 31.6, t) if t > 30.6 else ce
    ech = mel(.72, .62, l(27.6, 30, t)) if t > 24 else mel(.62, .72, l(17.6, 18.6, t))
    if t < 28.1:
        i, r = battement(phase2(t)), 0
    else:
        i, r = 4000 + int(round(60 * l(28.2, 30.2, t))), pente * l(30.2, 31.4, t)
    if t > 30.6:
        n = (pos - ce) @ d
        sillage(im, [pos - d * q for q in np.linspace(n + 420, 40, 60)], l(31.2, 31.8, t))
    p = Pose(i, pos, ech, r).poser(im)
    c = p.os(8)
    ph = phase2(t) % 1
    bas = math.sin(math.pi * (ph - .5) / .5) if ph > .5 else 0                    # force de l'abaissement
    if t < 28:
        a = fenetre(18.7, 19.2, 27.0, 27.5, t)
        n = 95 + 215 * max(bas, 0)
        fleche(im, c + (0, -50), v2(0, -n), VERT, a)
        texte(im, "porter", c + (140, -35 - n), 52, VERT, fenetre(19.9, 20.3, 24.0, 24.5, t))
        o = p.os(7) + v2(235, 40)
        n = 300 * max(bas, 0)
        fleche(im, o, v2(n, 0), BLEU, a * l(20.6, 21.0, t))
        texte(im, "propulser", o + v2(150, -70), 52, BLEU, l(20.9, 21.3, t) * l(.05, .4, bas) * (1 - l(27.0, 27.5, t)))
    q = fenetre(28.6, 29.1, 32.9, 33.4, t)                                        # de profil, l'aile étendue se voit mal : médaillon vu de dos
    if q > .01:
        z = np.ones((H, L, 3), np.float32) * CIEL[0]
        Pose(PLANE_DOS, v2(330, 150 + 5 * math.sin(1.5 * t)), .50).poser(z)
        cadre(im, z[:300, :660].copy(), 1180, 90, q)
        texte(im, "vu de dos", v2(1510, 450), 46, BLANC, q)
    q = 1 - l(36.5, 36.9, t)
    fleche(im, c + (0, 40), v2(0, 235 * l(33.0, 33.5, t)), ROUGE, l(33.0, 33.2, t) * q)
    texte(im, "poids", c + (0, 325), 52, ROUGE, l(33.1, 33.5, t) * q)
    nn = v2(d[1], -d[0])
    fleche(im, c + nn * 40, nn * 235 * l(34.7, 35.2, t), VERT, l(34.7, 34.9, t) * q)
    texte(im, "portance", c + nn * 325, 52, VERT, l(34.8, 35.2, t) * q)
    return im


def partie3(t):
    i = int(np.clip(round((t - 37.1) * 30), 0, 528))
    return cv2.imread(f"{ANATOMIE}/i{i:04d}.jpg").astype(np.float32)


# ---------------------------------------------------------------- humain et ailes de lumière
def ailes_lumiere(im, p, a, plie, fane=0., t=0.):
    """Grandes plumes accrochées aux bras ; plie : elles fléchissent sous l'effort ; fane : elles partent en lumière."""
    if a <= .01:
        return
    T = Toile(im)
    g = np.random.default_rng(3)
    for s, (e, c, m) in ((1, (0, 1, 2)), (-1, (5, 6, 7))):
        E_, C_, M_ = p.os(e), p.os(c), p.os(m)
        dehors = np.sign(M_[0] - E_[0]) or s
        bras = np.array([E_, C_, M_])
        dl = np.r_[0, np.cumsum(np.hypot(*np.diff(bras, axis=0).T))]
        dv = (M_ - C_) / (np.hypot(*(M_ - C_)) + 1e-6)
        for k in range(15):
            f = k / 14
            o = v2(np.interp(f * dl[-1], dl, bras[:, 0]), np.interp(f * dl[-1], dl, bras[:, 1]))
            an = mel(1.45, .10, f ** 1.5)                                         # de « vers le bas » à « dans l'axe du bras »
            base = math.atan2(dv[1], dv[0] * dehors) * (.35 + .65 * f)
            w = v2(math.cos(base + an) * dehors, math.sin(base + an))
            lg = mel(150, 360, f ** 1.2)
            u = np.linspace(0, 1, 12)[:, None]
            axe = o + u * lg * w + v2(0, 1) * (u ** 2) * lg * .55 * plie
            la = v2(-w[1], w[0]) * 21 * np.sqrt(np.clip(np.sin(np.pi * np.clip(u * .9 + .1, 0, 1)), 0, 1))
            haut = v2(g.uniform(-60, 60), -g.uniform(120, 420)) * fane
            T.forme(np.vstack([axe - la, (axe + la)[::-1]]) + haut, LUMIERE, a * (1 - fane) ** 1.4 * .62, BLANC, 2)
    if 0 < fane < 1:
        for k in range(70):
            x, y = g.uniform(-560, 560), g.uniform(-330, 80)
            q = p.os(3) + v2(x + 30 * math.sin(3 * fane + k), y - 260 - 420 * fane * g.uniform(.4, 1.2))
            disque(im, q, g.uniform(3, 7), LUMIERE, a * math.sin(math.pi * fane) * .9, False)


def sol(im, y, a=1.):
    if y < H + 60:
        x = np.linspace(-40, L + 40, 60)
        c = np.c_[x, y + 26 * np.sin(x / 520) + 12 * np.sin(x / 190 + 1)]
        Toile(im).forme(np.vstack([c, [L + 40, H + 80], [-40, H + 80]]), NOIR * 1.5, a)


ECH_H = .62


def angle4(t):
    """Angle des bras (degrés) : il essaie de battre, se fatigue, retombe ; puis imite l'oiseau ; puis bras en T."""
    if t < 57.0:
        return mel(-70, 38, l(55.2, 56.9, t))
    if t < 60.9:
        u = t - 57.0
        return 38 - (1 - math.cos(2 * math.pi * u / 1.3)) / 2 * (88 - 12 * u)
    if t < 65.0:
        return mel(38, -62, l(62.2, 63.2, t))
    if t < 68.0:
        return mel(-62, 5 + 42 * math.cos(2 * math.pi * (t - 65.4) / 1.1), l(65.0, 65.6, t))
    return mel(5 + 42 * math.cos(2 * math.pi * (68 - 65.4) / 1.1), 0, l(68, 68.7, t))


def partie4(t):
    monte = l(68.2, 71.6, t)
    im = ciel(1500 + 25 * t, 560 * monte)
    y = 985 + 700 * monte ** 1.3
    sol(im, y)
    pieds = y + 12 if t < 68.2 else 997 + 60 * math.sin((t - 68.2) * 1.4) * monte - 90 * monte
    p = Pose(humain_i(angle4(t)), v2(960, pieds - .98 * 582 * ECH_H), ECH_H)
    v = (angle4(t + .05) - angle4(t - .05)) / .1
    a = l(55.6, 56.6, t)
    ailes_lumiere(im, p, a, np.clip(.15 - v / 420, -.15, .95) + .25 * l(58, 60.5, t), l(61.3, 62.9, t))
    # l'oiseau qu'il imite
    u = t - 64.9
    if 0 < u < 4.2:
        i = battement(.5 + (t - 65.4) / 1.1, 2000)
        Pose(i, v2(-150 + 560 * u, 215 - 20 * u + 10 * math.sin(6 * u)), .34).poser(im)
    p.poser(im)
    for k in (2, 7):
        manette(im, p.main(k), l(62.7, 63.2, t))
    return im


# ---------------------------------------------------------------- partie 5 : le bras et l'aile, puis les quatre forces
def partie5(t):
    im = ciel(3300 + 25 * t + 120 * max(t - 79.4, 0))
    a = 1 - l(79.3, 80.0, t)
    if a > .01:
        fat = l(76.7, 78.0, t)
        ang = mel(0, -58, fat) - 3 * math.sin(9 * t) * fenetre(75.2, 76.2, 77.0, 77.6, t)
        p = Pose(humain_i(ang), v2(545, 860), .94).poser(im, a)
        b = Pose(PLANE_DOS, v2(1370, 430 + 7 * math.sin(1.5 * t)), .82, 1.1 * math.sin(1.1 * t)).poser(im, a)
        for k in (2, 7):
            manette(im, p.main(k), l(77.9, 78.3, t) * a, 20)
        q = a * (1 - l(76.2, 76.8, t))
        d = b.os(2)
        T = Toile(im)
        T.ligne(np.array([v2(1560, 640), d + v2(60, 22)]), GRIS, q * l(72.9, 73.2, t), 5)
        texte(im, "plumes", v2(1560, 660), 52, BLANC, q * l(72.9, 73.3, t))
        c = b.os(8)
        # coupe de l'aile : profil bombé dessus, creux dessous, bord d'attaque à droite
        w = np.linspace(0, 1, 40)
        fl, ep = .13 * np.sin(np.pi * w ** .8), .11 * np.sqrt(w) * (1 - w) * 1.6
        prof = lambda y: np.c_[1610 - 330 * w, 235 - 330 * y]
        haut, bas = prof(fl + ep), prof(fl - ep * .45)
        q *= l(73.5, 73.9, t)
        T.ligne(np.array([v2(1445, 225), v2(1497, 412)]), GRIS, q, 4)
        T.forme(np.vstack([haut, bas[::-1]]), NOIR, q, BLANC, 3)
        T.ligne(haut[:max(2, int(40 * l(73.7, 74.4, t)))], VERT, q, 9)
        texte(im, "courbure", v2(1445, 110), 52, VERT, q)
    a = l(79.5, 80.2, t)
    if a > .01:
        p = Pose(battement(.5 + (t - 80) / 1.35), v2(930, 545), .66).poser(im, a)
        c, q = p.os(8), 1 - l(86.6, 87.1, t)
        av, ar = p.os(7) + v2(215, 35), p.os(4) + v2(-330, -5)
        for t0, o, v, nom, coul, dt in ((83.4, c + (0, -50), v2(0, -240), "portance", VERT, v2(0, -335)), (84.2, av, v2(235, 0), "poussée", BLEU, v2(120, -75)),
                                        (84.9, ar, v2(-235, 0), "résistance de l'air", GRIS, v2(-120, -75)), (85.7, c + (0, 50), v2(0, 240), "poids", ROUGE, v2(0, 335))):
            k = l(t0, t0 + .45, t)
            fleche(im, o, v * k, coul, l(t0, t0 + .15, t) * q)
            texte(im, nom, (c if v[0] == 0 else o) + dt, 52, coul, l(t0 + .05, t0 + .4, t) * q)
    return im


# ---------------------------------------------------------------- parties 6 et 7 : l'essai, le dosage
def saut(ancien, n=400):
    """Trajectoire d'un battement complet, en mètres, d'après le code du 8 décembre ou le code actuel."""
    x = y = vy = 0.
    dt, vx, pts = .01, 4., []
    for k in range(n):
        t = k * dt
        if ancien:
            if t < .3:
                vx, vy = vx + 10 * (1 - t / .3) * dt, vy + 20 * (1 - t / .3) * dt
            vy = max(vy - 6 * dt, -8)
        else:
            if t < .3:
                vx, vy = vx + 10 * dt, min(vy + 30 * dt, 5)
            vy = max(vy - 3 * dt, -8)
        x, y = x + vx * dt, y + vy * dt
        pts.append((x, y))
        if y < 0 and t > .4:
            break
    return np.array(pts)


@lru_cache(1)
def rush():
    """Les 11 secondes autorisées, recadrées sur l'image du jeu, sans son, en mémoire seulement."""
    f = RACINE / "rushs/2026-12-08 15-04-22.mkv"
    b = subprocess.run([oiseaux.trouver_ffmpeg(), "-v", "error", "-ss", "345", "-t", "11", "-i", str(f), "-an", "-vf",
                        "crop=538:562:870:125,setpts=PTS*7.2/11,fps=30,scale=720:752", "-f", "rawvideo", "-pix_fmt", "bgr24", "-"],
                       capture_output=True, check=True).stdout
    return np.frombuffer(b, np.uint8).reshape(-1, 752, 720, 3)


def partie6(t):
    im = ciel(3300 + 25 * 79.4 + 145 * (87 - 79.4) + 60 * (t - 87))
    a = fenetre(87.2, 87.8, 94.4, 94.9, t)
    r = rush()
    cadre(im, r[int(np.clip((t - 87.4) * 30, 0, len(r) - 1))], 1120, 150, a)
    texte(im, "un des premiers essais", v2(1480, 960), 48, BLANC, a)
    # la bosse d'un battement, vue de près
    s = saut(True)
    s = s / v2(s[-1, 0], s[:, 1].max())
    pts = v2(170, 660) + s * v2(760, -210)
    u = .5 * l(89.1, 90.9, t) + .5 * l(91.2, 93.4, t)
    n = max(2, int(u * len(pts)))
    T = Toile(im)
    T.ligne(np.array([v2(130, 660), v2(980, 660)]), BLANC, a * .35, 3)
    tirets(im, pts[:n], ANCIEN, a)
    c = pts[n - 1]
    ph = .5 + .5 * l(89.0, 89.9, t) + .92 * l(89.9, 91.0, t) + .012 * math.sin(3 * t)
    Pose(battement(ph), c + v2(0, -8), .30).poser(im, a)
    k = l(91.2, 91.8, t) * (1 - l(93.6, 94.1, t))
    fleche(im, c + v2(0, 55), v2(0, 165 * k), ROUGE, a * k)
    texte(im, "gravité", c + v2(0, 275), 50, ROUGE, a * k)
    return im


@lru_cache(1)
def casque_img():
    im = np.ones((330, 420, 3), np.float32) * CIEL[0] * .9
    p = Pose(168, v2(210, 640), .98)
    tete = p.os(4)
    p.pos += v2(210, 165) - tete
    z = np.ones((H, L, 3), np.float32) * CIEL[0]
    p.poser(z)
    im = z[:330, :420].copy()
    y = 150
    T = Toile(im_ := np.pad(im, ((0, H - 330), (0, L - 420), (0, 0))))
    r = Image.new("L", (420, 330))
    d = ImageDraw.Draw(r)
    d.rounded_rectangle((158, y - 34, 262, y + 26), 20, fill=255)
    m = np.asarray(r)[..., None] / 255
    im_[:330, :420] += (hexa("#E9EDF0") - im_[:330, :420]) * m
    r = Image.new("L", (420, 330))
    ImageDraw.Draw(r).rounded_rectangle((170, y - 22, 250, y + 14), 14, fill=255)
    im_[:330, :420] += (hexa("#22303A") - im_[:330, :420]) * (np.asarray(r)[..., None] / 255)
    return im_[:330, :420].copy()


def tableau_img(k):
    """Le tableau de valeurs, dessiné : les cases se remplissent, aucun chiffre lisible."""
    im = np.ones((330, 420, 3), np.float32) * hexa("#F7F4EC")
    im = np.pad(im, ((0, H - 330), (0, L - 420), (0, 0)))
    T = Toile(im)
    im[:62, :420] = hexa("#CFE3D2")
    for x in (0, 105, 210, 315):
        T.ligne(np.array([v2(x + 1, 0), v2(x + 1, 329)]), hexa("#8FA39A"), 1, 2)
    for y in range(62, 330, 53):
        T.ligne(np.array([v2(0, y), v2(420, y)]), hexa("#8FA39A"), 1, 2)
    for x, s in ((157, "a"), (262, "b"), (367, "g")):
        texte(im, s, v2(x, 30), 40, NOIR, 1, ITAL, False)
    g = np.random.default_rng(5)
    for c in range(20):
        if c / 20 > k:
            break
        x, y = 22 + 105 * (c % 4), 90 + 53 * (c // 4)
        q = np.c_[np.linspace(0, 58, 9), g.uniform(-9, 9, 9)] + (x, y)
        T.ligne(q, hexa("#3B5566"), .85, 4)
    return im[:330, :420].copy()


@lru_cache(1)
def chute_img():
    return ciel(900)[:330, :420].copy()


def partie7(t):
    im = ciel(3300 + 25 * 79.4 + 145 * 7.6 + 60 * (t - 87))
    # les deux rôles, puis leur dosage
    a = fenetre(94.8, 95.4, 102.2, 102.7, t)
    if a > .01:
        p = Pose(battement(.5 + (t - 95) / 1.4), v2(700, 590), .62).poser(im, a)
        c, d = p.os(8), l(99.6, 100.9, t)
        nv, nh = mel(210, 330, d), mel(210, 110, d)
        o = p.os(7) + v2(205, 35)
        fleche(im, c + (0, -45), v2(0, -nv * l(97.2, 97.7, t)), VERT, a * l(97.2, 97.4, t))
        fleche(im, o, v2(nh * l(98.0, 98.5, t), 0), BLEU, a * l(98.0, 98.2, t))
        texte(im, "porter", c + (0, -90 - nv), 52, VERT, a * l(97.3, 97.7, t))
        texte(im, "propulser", o + v2(110, -72), 52, BLEU, a * l(98.1, 98.5, t))
        q = a * l(99.7, 100.2, t)
        texte(im, ["Δv", ("i", "y"), " = b·F"], v2(1530, 330), 72, VERT, q, ITAL)
        texte(im, ["Δv", ("i", "x"), " = a·F"], v2(1530, 460), 72, BLEU, q, ITAL)
        texte(im, "b > a", v2(1530, 590), 72, BLANC, a * l(100.5, 100.9, t), ITAL)
        texte(im, "F : ampleur du geste", v2(1530, 705), 42, BLANC, q)
    # les essais : une vignette par verbe
    a = fenetre(102.4, 102.8, 109.1, 109.6, t)
    if a > .01:
        r = rush()
        X = [60, 520, 980, 1440]
        rec = l(108.3, 109.0, t)
        for k, t0 in enumerate((102.5, 104.9, 105.7, 107.4)):
            q = a * l(t0, t0 + .35, t)
            if q <= .01:
                continue
            y = int(375 - 30 * (1 - l(t0, t0 + .4, t)))
            if k == 0:
                v = casque_img()
            elif k == 1:
                v = r[int((t - t0) * 30 + 60) % len(r)][60:626]
                v = cv2.resize(v, (420, 330), interpolation=cv2.INTER_AREA)
            elif k == 2:
                v = tableau_img(l(105.8, 107.5, t))
            else:
                v = np.pad(chute_img(), ((0, H - 330), (0, L - 420), (0, 0)))
                u = l(107.4, 108.6, t)
                s = np.array([v2(60 + 250 * w, 120 - 150 * w + 330 * w * w) for w in np.linspace(0, max(u, .03), 30)])
                tirets(v, s, ANCIEN, 1, 6, 16, 12)
                Pose(battement(.25), s[-1], .13, 35 * u).poser(v)
                v = v[:330, :420]
            if k == 0 and t < 104.8:                                              # le casque d'abord en grand, puis il prend sa place
                g = 1 - l(104.0, 104.8, t)
                v = cv2.resize(v, None, fx=1 + .8 * g, fy=1 + .8 * g, interpolation=cv2.INTER_CUBIC)
                cadre(im, v, int(mel(X[0], 960 - v.shape[1] / 2, g)), int(mel(y, 560 - v.shape[0] / 2, g)), q)
                continue
            cadre(im, v, X[k], y, q)
        if rec > .01:                                                             # « et recommencer » : retour à la première vignette
            an = np.linspace(0, math.pi, 60)
            c = np.c_[960 + 690 * np.cos(an), 735 + 150 * np.sin(an)]
            n = max(3, int(60 * rec))
            sillage(im, c[:n], a, 11, traine=False)
            w = c[n - 1] - c[max(n - 4, 0)]
            w = w / (np.hypot(*w) + 1e-6)
            z = v2(-w[1], w[0])
            Toile(im).forme(np.array([c[n - 1] + w * 38, c[n - 1] + z * 24, c[n - 1] - z * 24]), TRAIT, a)
    # avant et après, à la même échelle
    a = fenetre(109.2, 109.7, 112.6, 113.1, t)
    if a > .01:
        av, ap = saut(True), saut(False)
        e = 58
        o = v2(190, 800)
        pa, pn = o + av * v2(e, -e), o + ap[:] * v2(e, -e)
        Toile(im).ligne(np.array([v2(130, 800), v2(1800, 800)]), BLANC, a * .35, 3)
        n = max(2, int(len(pa) * l(109.4, 110.2, t)))
        tirets(im, pa[:n], ANCIEN, a, 7, 14, 10)
        texte(im, "avant", v2(pa[-1, 0], 860), 46, ANCIEN, a * l(109.9, 110.3, t))
        u = l(109.6, 113.6, t)
        n = max(2, int(len(pn) * u))
        sillage(im, pn[:n], a, 11, traine=False)
        ph = .5 + .5 * l(109.4, 110.1, t) + .92 * l(110.1, 111.0, t) + (t - 111) * .55 * l(111, 111.6, t)
        Pose(battement(ph, 2000), pn[n - 1], .30).poser(im, a)
        texte(im, "après", v2(620, 480), 46, VERT, a * l(110.7, 111.1, t))
    return im


# ---------------------------------------------------------------- partie 8 : le geste et le vol
SOMMET = v2(1290, 330)


def angle8(t):
    haut, bas = 46, -66
    if t < 113.2:
        return mel(-70, haut, l(112.2, 113.1, t))
    for a, b in ((113.3, 114.2), (115.7, 116.6)):
        if t < b:
            return mel(haut, bas, l(a, b, t))
        if t < b + 1.3 and a < 115:
            return mel(bas, haut, l(b + .1, b + 1.2, t))
    if t < 128.7:
        return mel(bas, -78, l(116.8, 117.8, t))
    return mel(-78, 0, l(128.7, 129.6, t))


def montee(u):
    """Montée en deux battements, arrondie au sommet ; u de 0 à 1."""
    x = SOMMET[0] - 400 * (1 - u)
    return v2(x, SOMMET[1] + 470 * (1 - u) ** 2)


def chute(s):
    return SOMMET + v2(80 * s, 95 * s * s)


def plane(s):
    """Début de chute, puis les bras s'ouvrent et la descente ralentit jusqu'à la pente douce."""
    vy = lambda q: 135 * q if q < .75 else 44 + (101 - 44) * math.exp(-(q - .75) * 2.4)
    q = np.linspace(0, s, 40)
    return SOMMET + v2(mel(80, 98, l(.6, 2, s)) * s, np.trapezoid([vy(z) for z in q], q))


def partie8(t):
    im = ciel(3300 + 25 * 79.4 + 145 * 7.6 + 60 * (t - 87))
    a = l(112.9, 113.4, t) * (1 - l(133.9, 134.3, t))
    h = Pose(humain_i(angle8(t)), v2(330, 660), .64).poser(im, a)
    for k in (2, 7):
        manette(im, h.main(k), a, 16)
    U = np.linspace(0, 1, 70)
    u = .40 * l(113.4, 115.4, t) + .60 * l(115.8, 123.6, t)
    tc, tp = 126.3, 128.9
    if t < 128.5:
        c = montee(u)
        if t > tc:
            c = chute(min(t - tc, 2.2))
        ph = .5 + .5 * l(113.3, 114.2, t) + .5 * l(114.3, 115.5, t) + .5 * l(115.7, 116.6, t) + .22 * l(116.9, 118.2, t)
        i, r = battement(ph, 2000), 28 * l(tc + .3, tc + 1.6, t)
        q = a * (1 - l(128.2, 128.5, t))
    else:
        c = plane(max(t - tp, 0))
        i, r = (battement(mel(1.22, 1.735, l(129.0, 129.8, t)), 2000), 14 * fenetre(129, 129.5, 129.8, 130.8, t) + 5 * l(130.6, 131.5, t))
        q = a * l(128.5, 128.8, t)
    sillage(im, [montee(w * u) for w in U], a, 9, traine=False)
    if t > tc:
        s = min(t - tc, 2.2)
        tirets(im, [chute(w * s) for w in U], ANCIEN, a, 8)
    if t > tp:
        sillage(im, [plane(w * (t - tp)) for w in np.linspace(0, 1, 40)], a, 11, VERT * .6 + BLANC * .4, traine=False)
    p = Pose(i, c, .40, r).poser(im, q)
    # vitesses : contour et symbole
    f = fenetre(113.9, 114.3, 119.0, 119.6, t)
    k = .55 + .45 * max(fenetre(113.4, 114.2, 114.8, 115.6, t), fenetre(115.7, 116.5, 117.4, 119.4, t))
    fleche(im, c + (0, -60), v2(0, -230 * k), VERT, a * f, 20, True)
    texte(im, ["v", ("i", "y")], c + v2(85, -60 - 190 * k), 62, VERT, a * f, ITAL)
    f = fenetre(116.6, 117.0, 119.0, 119.6, t)
    fleche(im, c + v2(180, 30), v2(105, 0), BLEU, a * f, 20, True)
    texte(im, ["v", ("i", "x")], c + v2(235, -45), 62, BLEU, a * f, ITAL)
    if tc < t < 128.5:
        n = 60 + 80 * min(t - tc, 1.8)
        fleche(im, c + (0, 60), v2(0, n), VERT, q, 20, True)
        texte(im, ["v", ("i", "y")], c + v2(90, 60 + n * .6), 62, VERT, q, ITAL)
    disque(im, SOMMET, 13, BLANC, a * fenetre(127.0, 127.4, 133.4, 133.9, t))
    texte(im, "chute libre", v2(1690, 200), 52, BLANC, a * fenetre(126.6, 127.0, 128.6, 129.0, t))
    texte(im, ["dv", ("i", "y"), "/dt = −g"], v2(1690, 310), 68, VERT, a * fenetre(126.3, 126.7, 128.6, 129.0, t), ITAL)
    texte(im, "bras en T", v2(330, 280), 52, JAUNE, a * fenetre(128.9, 129.3, 133.4, 133.9, t))
    return im


# ---------------------------------------------------------------- partie 9 : tourner
def partie9(t):
    k = fenetre(134.6, 135.5, 139.8, 140.8, t)
    tour = l(134.9, 140.6, t)
    im = ciel(3300 + 25 * 79.4 + 145 * 7.6 + 60 * 47 + 1500 * tour)
    a = l(133.9, 134.4, t) * (1 - l(140.9, 141.4, t))
    T = Toile(im)
    T.ligne(np.array([v2(0, 640), v2(L, 640)]), BLANC, a * .75, 5)
    texte(im, "horizon droit", v2(1660, 590), 50, BLANC, a * fenetre(137.3, 137.7, 140.3, 140.8, t))
    c = v2(1130, 520)
    w = np.linspace(0, 1, 60)                                                     # le chemin parcouru, courbé vers la main basse
    sillage(im, np.c_[c[0] - 620 * tour * (1 - w) ** 2 - 60 * (1 - w), c[1] + 50 + 560 * (1 - w)], a, 12)
    Pose(PLANE_DOS, c + v2(0, 5 * math.sin(1.5 * t)), .62).poser(im, a)
    e = 26 * k
    h = v2(330, 700)
    g, d = Pose(humain_i(e), h, .62), Pose(humain_i(-e), h, .62)
    g.poser(im, a, 0, -1)
    d.poser(im, a, 0, 1)
    for p in (g, d):
        q = min((p.main(2), p.main(7)), key=lambda z: z[0]) if p is g else max((p.main(2), p.main(7)), key=lambda z: z[0])
        manette(im, q, a, 17)
    return im


# ---------------------------------------------------------------- partie 10 : on entre dans le jeu
JEU = {}


def partie10(t):
    if "cap" not in JEU:
        JEU["cap"], JEU["n"] = cv2.VideoCapture(str(RACINE / "exports/_travail/intro/toucan_intro.mp4")), None
    n = int(round((t - 140.9 + 161.2) * 30))
    if JEU["n"] is None or not 0 < n - JEU["n"] <= 12:
        JEU["cap"].set(cv2.CAP_PROP_POS_FRAMES, n)
    else:
        for _ in range(n - JEU["n"] - 1):
            JEU["cap"].grab()
    JEU["n"] = n
    ok, f = JEU["cap"].read()
    return f.astype(np.float32)


PARTIES = [(partie1, -1, 17.6, .1), (partie2, 17.6, 37.0, .2), (partie3, 37.0, 54.7, .35), (partie4, 54.7, 71.5, .4), (partie5, 71.5, 87.1, .4),
           (partie6, 87.1, 94.8, .2), (partie7, 94.8, 113.0, .2), (partie8, 113.0, 134.1, .2), (partie9, 134.1, 141.1, .2), (partie10, 141.1, 200, .5)]


def image(t):
    """Fondu court centré sur chaque changement de partie ; le ciel est continu dessous."""
    for k, (f, a, b, d) in enumerate(PARTIES):
        if a <= t < b:
            im = f(t)
            if t - a < d and k:
                q = l(a - d, a + d, t)
                im = PARTIES[k - 1][0](t) * (1 - q) + im * q
            elif k + 1 < len(PARTIES) and b - t < PARTIES[k + 1][3]:
                e = PARTIES[k + 1][3]
                q = l(b - e, b + e, t)
                im = im * (1 - q) + PARTIES[k + 1][0](t) * q
            return np.clip(im, 0, 255).astype(np.uint8)


def main():
    global VUES, ANATOMIE
    if sys.argv[1] == "preparer":
        return preparer(sys.argv[2], *map(int, sys.argv[3:5]))
    VUES, ANATOMIE, but, i0, i1 = sys.argv[2], sys.argv[3], sys.argv[4], int(sys.argv[5]), int(sys.argv[6])
    pas = int(sys.argv[7]) if len(sys.argv) > 7 else 1
    cv2.setNumThreads(2)
    for i in range(i0, min(i1, int(FIN * IPS)), pas):
        open(f"{but}/v{i:05d}.jpg", "wb").write(cv2.imencode(".jpg", image(i / IPS), [1, 94])[1].tobytes())


if __name__ == "__main__":
    main()
