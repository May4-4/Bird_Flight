"""Mise en page et texte d'une référence, sur des captures à 2 images/s.

Usage : python -P scripts/mesure_mise_en_page.py <video> <sortie.json>

Par capture :
  - panneaux : nombre de colonnes séparées par une couture verticale nette (écran partagé)
  - carton   : fond quasi noir uniforme
  - flou     : netteté (variance du laplacien) très basse
  - texte    : pixels blancs peu saturés groupés en lignes -> hauteur, position, alignement
"""
import json
import sys
from pathlib import Path

import cv2
import numpy as np


def coutures(g):
    """Colonnes où une arête verticale traverse >85 % de la hauteur, droite et fixe."""
    gx = np.abs(cv2.Sobel(g, cv2.CV_32F, 1, 0, ksize=3))
    h, w = g.shape
    fort = (gx > 40).mean(axis=0)
    cols = [x for x in range(int(w * 0.08), int(w * 0.92)) if fort[x] > 0.85]
    # regrouper les colonnes voisines
    groupes = []
    for x in cols:
        if groupes and x - groupes[-1][-1] <= 3:
            groupes[-1].append(x)
        else:
            groupes.append([x])
    return [int(np.mean(gp)) for gp in groupes]


def lignes_texte(f):
    """Composantes blanches (texte incrusté) -> lignes."""
    h, w = f.shape[:2]
    hsv = cv2.cvtColor(f, cv2.COLOR_BGR2HSV)
    m = ((hsv[..., 2] > 215) & (hsv[..., 1] < 35)).astype(np.uint8)
    # le texte est bordé de pixels sombres ou contrasté : on garde les blancs dont
    # le voisinage immédiat est nettement plus sombre (évite ciel / murs blancs)
    sombre = cv2.erode((hsv[..., 2] < 170).astype(np.uint8), None)
    voisin = cv2.dilate(sombre, np.ones((7, 7), np.uint8))
    n, lab, st, _ = cv2.connectedComponentsWithStats(m, 8)
    comp = []
    for i in range(1, n):
        x, y, cw, ch, a = st[i]
        if not (h * 0.012 < ch < h * 0.12 and cw < w * 0.2 and a > 8):
            continue
        zone = voisin[y:y + ch, x:x + cw]
        if zone.mean() < 0.25:
            continue
        rempl = a / (cw * ch)
        if rempl > 0.85:  # blocs pleins = pas des lettres
            continue
        comp.append((x, y, cw, ch))
    if len(comp) < 4:
        return []
    # grouper par ligne (centre vertical)
    comp.sort(key=lambda c: c[1] + c[3] / 2)
    lignes = []
    for c in comp:
        cy = c[1] + c[3] / 2
        if lignes and abs(cy - lignes[-1]["cy"]) < max(c[3], lignes[-1]["h"]) * 0.6:
            L = lignes[-1]
            L["c"].append(c)
            L["cy"] = np.mean([k[1] + k[3] / 2 for k in L["c"]])
            L["h"] = np.median([k[3] for k in L["c"]])
        else:
            lignes.append({"c": [c], "cy": cy, "h": c[3]})
    out = []
    for L in lignes:
        if len(L["c"]) < 4:
            continue
        xs = [k[0] for k in L["c"]]
        xe = [k[0] + k[2] for k in L["c"]]
        hs = sorted(k[3] for k in L["c"])
        out.append({
            "x0": min(xs) / w, "x1": max(xe) / w, "cy": float(L["cy"]) / h,
            "hauteur_majuscule_px": float(np.percentile(hs, 90)),
            "hauteur_x_px": float(np.median(hs)),
            "nb_glyphes": len(L["c"]),
        })
    return out


def main():
    video, sortie = Path(sys.argv[1]), Path(sys.argv[2])
    cap = cv2.VideoCapture(str(video))
    fps = cap.get(cv2.CAP_PROP_FPS) or 30
    W = int(cap.get(cv2.CAP_PROP_FRAME_WIDTH)); H = int(cap.get(cv2.CAP_PROP_FRAME_HEIGHT))
    pas = int(round(fps / 2))
    caps = []
    i = 0
    while True:
        ok, f = cap.read()
        if not ok:
            break
        if i % pas == 0:
            g = cv2.cvtColor(f, cv2.COLOR_BGR2GRAY)
            small = cv2.resize(g, (640, int(640 * H / W)))
            # netteté du décor seul : on masque le texte blanc et son contour (ombre)
            hsv = cv2.cvtColor(cv2.resize(f, (640, small.shape[0])), cv2.COLOR_BGR2HSV)
            txt = ((hsv[..., 2] > 200) & (hsv[..., 1] < 40)).astype(np.uint8)
            txt = cv2.dilate(txt, np.ones((9, 9), np.uint8))
            # flou = plus aucune arête franche : 99e centile du gradient (le jeu low-poly
            # a peu de texture mais des arêtes vives ; un fond flouté n'en a plus)
            gx = cv2.Sobel(small, cv2.CV_32F, 1, 0); gy = cv2.Sobel(small, cv2.CV_32F, 0, 1)
            mag = np.hypot(gx, gy)
            net = float(np.percentile(mag[txt == 0], 99)) if (txt == 0).sum() > 1000 else float(np.percentile(mag, 99))
            carton = bool(g.mean() < 12 and np.percentile(g, 85) < 20)
            cs = coutures(small)
            caps.append({"t": round(i / fps, 2), "nettete": round(net, 1), "carton_noir": carton,
                         "coutures_x": [round(c / 640, 3) for c in cs], "panneaux": len(cs) + 1,
                         "texte": lignes_texte(f)})
        i += 1
    cap.release()

    n = len(caps)
    nets = np.array([c["nettete"] for c in caps])
    seuil_flou = np.percentile(nets, 50) * 0.4
    for c in caps:
        c["flou"] = bool(c["nettete"] < seuil_flou and not c["carton_noir"])
    avec_texte = [c for c in caps if c["texte"]]
    toutes = [L for c in avec_texte for L in c["texte"]]

    def align(L):
        centre = (L["x0"] + L["x1"]) / 2
        if abs(centre - 0.5) < 0.04:
            return "centre"
        return "gauche" if centre < 0.5 else "droite"

    res = {
        "video": video.name, "resolution": [W, H], "captures": n,
        "part_ecran_partage": round(sum(c["panneaux"] > 1 for c in caps) / n, 3),
        "panneaux_max": max(c["panneaux"] for c in caps),
        "part_cartons_noirs": round(sum(c["carton_noir"] for c in caps) / n, 3),
        "part_flou": round(sum(c["flou"] for c in caps) / n, 3),
        "part_flou_avec_texte": round(sum(c["flou"] and bool(c["texte"]) for c in caps) / max(1, sum(c["flou"] for c in caps)), 3),
        "part_captures_avec_texte": round(len(avec_texte) / n, 3),
        "texte": {
            "hauteur_majuscule_px_mediane": round(float(np.median([L["hauteur_majuscule_px"] for L in toutes])), 1) if toutes else None,
            "hauteur_majuscule_pct_hauteur": round(float(np.median([L["hauteur_majuscule_px"] for L in toutes])) / H * 100, 2) if toutes else None,
            "position_verticale_mediane_pct": round(float(np.median([L["cy"] for L in toutes])) * 100, 1) if toutes else None,
            "alignements": {a: sum(align(L) == a for L in toutes) for a in ("gauche", "centre", "droite")},
            "marge_gauche_pct_mediane": round(float(np.median([L["x0"] for L in toutes if align(L) == "gauche"])) * 100, 1)
            if any(align(L) == "gauche" for L in toutes) else None,
            "texte_sur_carton_noir": sum(c["carton_noir"] for c in avec_texte),
            "texte_sur_flou": sum(c["flou"] for c in avec_texte),
            "texte_sur_image": sum(not c["carton_noir"] and not c["flou"] for c in avec_texte),
        },
        "captures_detail": caps,
    }
    sortie.write_text(json.dumps(res, ensure_ascii=False, indent=1), encoding="utf-8")
    print(json.dumps({k: v for k, v in res.items() if k != "captures_detail"}, ensure_ascii=False))


if __name__ == "__main__":
    main()
