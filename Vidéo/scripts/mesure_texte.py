"""Mesure le texte incrusté sur des images choisies, avec une image annotée pour vérifier.

Usage : python -P scripts/mesure_texte.py <video> <dossier_sortie> t1[:x0,y0,x1,y1] t2 ...
  (zone facultative en fractions de l'image, pour isoler le texte d'un décor blanc)
Sort : hauteur des majuscules (lettre la plus haute sans jambage), hauteur d'x,
épaisseur de trait (graisse), position et alignement de chaque ligne.
"""
import json
import sys
from pathlib import Path

import cv2
import numpy as np


def mesure(f, zone):
    H, W = f.shape[:2]
    x0, y0, x1, y1 = (int(zone[0] * W), int(zone[1] * H), int(zone[2] * W), int(zone[3] * H))
    roi = f[y0:y1, x0:x1]
    hsv = cv2.cvtColor(roi, cv2.COLOR_BGR2HSV)
    m = ((hsv[..., 2] > 190) & (hsv[..., 1] < 45)).astype(np.uint8)
    n, lab, st, _ = cv2.connectedComponentsWithStats(m, 8)
    comps = [tuple(st[i][:4]) + (st[i][4],) for i in range(1, n)
             if 4 <= st[i][3] <= H * 0.2 and st[i][2] <= W * 0.15 and st[i][4] >= 6]
    comps.sort(key=lambda c: c[1] + c[3] / 2)
    lignes = []
    for c in comps:
        cy = c[1] + c[3] / 2
        for L in lignes:
            if abs(cy - L["cy"]) < max(6, L["h"] * 0.7):
                L["c"].append(c); L["cy"] = np.mean([k[1] + k[3] / 2 for k in L["c"]])
                L["h"] = np.median([k[3] for k in L["c"]]); break
        else:
            lignes.append({"c": [c], "cy": cy, "h": c[3]})
    res = []
    for L in lignes:
        if len(L["c"]) < 3:
            continue
        cs = L["c"]
        top = min(k[1] for k in cs); bot = max(k[1] + k[3] for k in cs)
        hs = np.array([k[3] for k in cs])
        # épaisseur de trait : 2 * aire / périmètre approx -> via distance transform
        sub = (lab[top:bot, :] > 0).astype(np.uint8)
        dt = cv2.distanceTransform(sub, cv2.DIST_L2, 3)
        trait = float(2 * np.percentile(dt[dt > 0], 90)) if (dt > 0).any() else 0
        lx0 = min(k[0] for k in cs) + x0; lx1 = max(k[0] + k[2] for k in cs) + x0
        res.append({"y_haut_px": int(top + y0), "y_bas_px": int(bot + y0),
                    "x0_px": int(lx0), "x1_px": int(lx1),
                    "hauteur_majuscule_px": float(np.percentile(hs, 85)),
                    "hauteur_x_px": float(np.percentile(hs, 35)),
                    "epaisseur_trait_px": round(trait, 1),
                    "centre_x_pct": round((lx0 + lx1) / 2 / W * 100, 1),
                    "centre_y_pct": round((top + bot) / 2 / H * 100 + y0 / H * 100 * 0, 1) if False else round(((top + bot) / 2 + y0) / H * 100, 1),
                    "marge_gauche_pct": round(lx0 / W * 100, 1), "nb_glyphes": len(cs)})
    return res, (x0, y0, x1, y1)


def main():
    video, dossier = Path(sys.argv[1]), Path(sys.argv[2])
    dossier.mkdir(parents=True, exist_ok=True)
    cap = cv2.VideoCapture(str(video))
    W = cap.get(cv2.CAP_PROP_FRAME_WIDTH); H = cap.get(cv2.CAP_PROP_FRAME_HEIGHT)
    tout = []
    for arg in sys.argv[3:]:
        t, _, z = arg.partition(":")
        zone = [float(v) for v in z.split(",")] if z else [0, 0, 1, 1]
        cap.set(cv2.CAP_PROP_POS_MSEC, float(t) * 1000)
        ok, f = cap.read()
        if not ok:
            continue
        lig, (x0, y0, x1, y1) = mesure(f, zone)
        a = f.copy()
        cv2.rectangle(a, (x0, y0), (x1 - 1, y1 - 1), (255, 0, 255), 1)
        for L in lig:
            cv2.rectangle(a, (L["x0_px"], L["y_haut_px"]), (L["x1_px"], L["y_bas_px"]), (0, 255, 255), 1)
            cv2.putText(a, f'{L["hauteur_majuscule_px"]:.0f}px', (L["x1_px"] + 4, L["y_bas_px"]),
                        cv2.FONT_HERSHEY_SIMPLEX, 0.45, (0, 255, 255), 1)
        cv2.imwrite(str(dossier / f"{video.stem}_{t}.jpg"), a)
        tout.append({"t": float(t), "zone": zone, "lignes": lig})
    (dossier / f"{video.stem}_texte.json").write_text(json.dumps({"video": video.name, "resolution": [W, H], "mesures": tout},
                                                                ensure_ascii=False, indent=1), encoding="utf-8")
    for m in tout:
        for L in m["lignes"]:
            print(f'{video.stem} t={m["t"]}: maj {L["hauteur_majuscule_px"]:.0f}px ({L["hauteur_majuscule_px"]/H*100:.1f}% H) '
                  f'x {L["hauteur_x_px"]:.0f}px trait {L["epaisseur_trait_px"]}px  centre x {L["centre_x_pct"]}% y {L["centre_y_pct"]}% '
                  f'marge g {L["marge_gauche_pct"]}% glyphes {L["nb_glyphes"]}')


if __name__ == "__main__":
    main()
