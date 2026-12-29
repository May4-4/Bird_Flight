"""Essai : image fixe du toucan (toucan_intro.mp4, 28,0 s) avec sillage projeté depuis le CSV et nouveau style de schéma.
Masque obtenu par GrabCut (image fixe seulement : pour un film il faut la passe « masque » de Unity)."""
import csv, math, sys
from pathlib import Path
import cv2, numpy as np
from PIL import Image, ImageDraw, ImageFont
sys.path.insert(0, str(Path(__file__).resolve().parent))
from oiseaux import sillage, bvr, L, H, SILLAGE
import oiseaux
D = list(csv.DictReader(open("../intro/toucan_intro.csv", encoding="utf8"), delimiter=";"))
T = 28; I = T * 30; d = {k: (v if k == "phase" else float(v)) for k, v in D[I].items()}
src = cv2.imread("src_28.png").astype(np.uint8)

class CamU:                                      # caméra Unity : repère main gauche, cap autour de y, pente vers le bas
    def __init__(s, d):
        s.p = np.array([d["cam_x"], d["cam_y"], d["cam_z"]]); a, e = math.radians(d["cam_cap"]), math.radians(d["cam_pente"])
        f = np.array([math.sin(a) * math.cos(e), -math.sin(e), math.cos(a) * math.cos(e)]); r = np.array([math.cos(a), 0, -math.sin(a)])
        s.M = np.stack([r, np.cross(f, r), f]); s.f = H / 2 / math.tan(math.radians(d["fov"]) / 2)
    def __call__(s, P):
        q = (np.atleast_2d(P) - s.p) @ s.M.T; z = np.maximum(q[:, 2:], .05)
        return np.hstack([L / 2 + q[:, :1] * s.f / z, H / 2 - q[:, 1:2] * s.f / z]), z[:, 0]
cam = CamU(d)
xyz = lambda i: np.array([float(D[i][k]) for k in "xyz"])
print("contrôle projection corps", cam(xyz(I))[0], d["corps_px"], d["corps_py"])
pts = np.array([xyz(i) for i in range(I - 400, I + 1)])
px, z = cam(pts); dedans = (px[:, 0] > 0); n = int(np.argmax(dedans))
print("secondes de sillage visibles :", (400 - n) / 30, " longueur visible (m) :", np.linalg.norm(np.diff(pts[n:], axis=0), axis=1).sum())

# masque
m = np.full((H, L), cv2.GC_BGD, np.uint8); m[250:720, 480:1180] = cv2.GC_PR_BGD
sombre = (src.max(2) < 62); m[250:720, 500:1130][sombre[250:720, 500:1130]] = cv2.GC_PR_FGD
hsv = cv2.cvtColor(src, cv2.COLOR_BGR2HSV); bec = (hsv[..., 0] < 28) & (hsv[..., 1] > 170) & (hsv[..., 2] > 170)
z0 = np.zeros((H, L), bool); z0[520:640, 1040:1160] = True; m[bec & z0] = cv2.GC_FGD
z0[:] = False; z0[510:595, 960:1050] = True; m[z0 & (src.max(2) > 100)] = cv2.GC_PR_FGD
rouge = ((hsv[..., 0] < 9) | (hsv[..., 0] > 172)) & (hsv[..., 1] > 150) & (hsv[..., 2] > 75); X_ = np.arange(L)[None] ; m[rouge & (X_ < 1040)] = cv2.GC_BGD
cv2.grabCut(src, m, None, np.zeros((1, 65)), np.zeros((1, 65)), 6, cv2.GC_INIT_WITH_MASK)
M = np.isin(m, (1, 3)).astype(np.uint8); nb, lab, st, _ = cv2.connectedComponentsWithStats(M); M = (lab == 1 + np.argmax(st[1:, 4])).astype(np.uint8)
a = cv2.GaussianBlur(M.astype(np.float32), (0, 0), .9)[..., None]
cv2.imwrite("masque_28.png", (a * 255).astype(np.uint8))

GRAS, ITAL = "C:/Windows/Fonts/seguisb.ttf", "C:/Windows/Fonts/cambriaz.ttf"
def texte(im, s, x, y, corps, coul, police=GRAS):
    f = ImageFont.truetype(police, corps); b = f.getbbox(s); w, h = b[2] - b[0] + 44, b[3] - b[1] + 28
    k = Image.new("RGBA", (w, h), (0, 0, 0, 0)); g = ImageDraw.Draw(k); g.rounded_rectangle((0, 0, w - 1, h - 1), 12, fill=(0x12, 0x22, 0x2E, 191))
    g.text((22 - b[0], 14 - b[1]), s, font=f, fill=tuple(int(v) for v in coul[::-1]) + (255,))
    k = np.array(k).astype(float); x, y = int(x - w / 2), int(y - h / 2); al = k[..., 3:] / 255
    im[y:y + h, x:x + w] = im[y:y + h, x:x + w] * (1 - al) + k[..., 2::-1] * al
def fleche(im, o, v, coul, e=14, pleine=True):
    S = 4; n = np.linalg.norm(v); u = v / n; q = np.array([-u[1], u[0]]); t = 46
    c = np.array([o + q * e / 2, o + u * (n - t) + q * e / 2, o + u * (n - t) + q * t * .5, o + v, o + u * (n - t) - q * t * .5, o + u * (n - t) - q * e / 2, o - q * e / 2])
    k = np.zeros((H * S // 2, L * S // 2), np.uint8); P = [np.round(c * S / 2 * 16).astype(np.int32)]
    ombre = k.copy(); cv2.polylines(ombre, P, True, 255, 12, cv2.LINE_AA, 4); cv2.fillPoly(ombre, P, 255, cv2.LINE_AA, 4)
    cv2.fillPoly(k, P, 255, cv2.LINE_AA, 4) if pleine else cv2.polylines(k, P, True, 255, 7, cv2.LINE_AA, 4)
    f = lambda z: cv2.resize(z, (L, H), interpolation=cv2.INTER_AREA)[..., None] / 255.
    im[:] = im + (bvr("#12222E") - im) * f(ombre) * (.6 if pleine else .45); im[:] = im + (coul - im) * f(k)

def schema(im):
    v = lambda n: np.array([d[n + "_px"], d[n + "_py"]]); c = v("corps"); ex, ey = v("axeX") - c, v("axeY") - c; ex, ey = ex / np.linalg.norm(ex), ey / np.linalg.norm(ey)
    vert, bleu = bvr("#78EB6E"), bvr("#46BEFF")
    fleche(im, c, ey * 255, vert); texte(im, "porter", *(c + ey * 300), 44, vert)
    o = v("tete") + ex * 165; fleche(im, o, ex * 215, bleu); texte(im, "propulser", *(o + ex * 330 + (20, 0)), 44, bleu)

for nom in ("decor", "decor_adouci", "ciel_clair", "ciel_soutenu"):
    if nom.startswith("ciel"):
        fond = oiseaux.ciel(nom == "ciel_clair")
    else:
        fond = src.astype(float)
        if nom == "decor_adouci":                # brume et désaturation : ce que donnerait un brouillard léger
            g = fond.mean(2, keepdims=True); fond = g + (fond - g) * .45; y = np.linspace(0, 1, H)[:, None, None]
            k = .62 * np.exp(-((y - .40) / .30) ** 2) + .18; fond = fond + (bvr("#DCEBF2") - fond) * k
    im = sillage(fond, pts, cam, force=1.0, large=1.35)
    im = im + (src - im) * a
    if nom != "decor":                            # liseré clair côté ciel, imité en 2D
        bord = np.clip(cv2.GaussianBlur(1 - a[..., 0], (0, 0), 3) * a[..., 0] * 2, 0, 1); haut = np.roll(a[..., 0], 5, 0); lis_ = np.clip(a[..., 0] - haut, 0, 1) * bord
        im = im + (np.array([235, 245, 255.]) - im) * lis_[..., None] * .55
    cv2.imwrite(f"sans_schema_{nom}.png", np.clip(im, 0, 255).astype(np.uint8))
    schema(im); cv2.imwrite(f"toucan_{nom}.png", np.clip(im, 0, 255).astype(np.uint8))
