"""Rend la démo à partir de montage/timeline.json.

Usage : python -P scripts/monter.py <sortie.mp4> [--brouillon] [--plans 9,10] [--final]
  --brouillon : 960x540, encodage rapide
  --plans     : seulement ces plans (contrôle d'un raccord)
  --final     : refuse de rendre s'il reste un plan « manquant » ou si la durée est fausse
Les rushs ne sont jamais modifiés.

Champs facultatifs d'un plan « rush » dans timeline.json :
  son      : fenêtres de nettoyage du son (voir scripts/nettoyer.py) ; tous les rushs passent par ce nettoyage
  enchaine : durée du fondu enchaîné (image et son) avec le plan précédent, un rush qui continue dessous ;
             les durées et les horaires ne changent pas
  hi_ajoutes : [{t, src, de, a, niveau}], « Hi » de la joueuse pris dans un rush au casque (voix isolée par Demucs) et posé
             à la seconde t du plan ; niveau : RMS maximal sur 60 ms, en dB
  gain     : dB appliqués au son du plan
  masquer  : [x, y, l, h, durée] en pixels du rush, efface le curseur de la souris (pas un élément du jeu)
  loupes   : [{t, d, zone: [x, y, l, h] du rush, vers: [x, y, largeur]}], agrandissement encadré des pixels du rush
             « sombre »: true met un fond foncé sous les chiffres du rush ; « ciel »: [[début, fin], ...] quand le ciel est derrière
Un plan « film » est une vidéo déjà montée et muette : {fichier, de, a, fond}. « fond » décrit le son posé dessous (voir fond_sonore()).
Un plan « tableau » est l'animation à la craie de scripts/tableau.py (durée et phrases dans timeline.json).
La voix off est décrite par le champ « voix » de timeline.json (voir scripts/voix.py).
Un carton peut porter « ambiance » : {pos, niveau, entree, sortie}, la boucle d'ambiance du jeu prolongée sous le carton
(pos : seconde de la boucle ; niveau : 1,9 = celui des rushs E ; entree, sortie : fondus en secondes).
Une note « fixe » reste en bas à gauche pendant tout le plan.
Une note peut porter « annonce » : une ligne au-dessus de la catégorie.
"""
import argparse
import json
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))  # « python -P » ne l'ajoute pas
import nettoyer  # noqa: E402
import numpy as np  # noqa: E402
import tableau  # noqa: E402
import voix  # noqa: E402
import soundfile  # noqa: E402
from scipy.signal import butter, sosfiltfilt  # noqa: E402

RACINE = Path(__file__).resolve().parent.parent
# Le niveau du jeu est un gain unique (voix.gain_jeu) : loudnorm remonterait le vent et le fond des passages calmes.
FPS = 30


def trouver_ffmpeg():
    """ffmpeg du PATH, sinon celui installé par winget."""
    winget = Path(os.environ.get("LOCALAPPDATA", "")) / "Microsoft/WinGet/Packages"
    trouve = shutil.which("ffmpeg") or next(map(str, winget.glob("Gyan.FFmpeg*/*/bin/ffmpeg.exe")), None)
    if not trouve:
        raise SystemExit("ffmpeg introuvable")
    return trouve


FFMPEG = trouver_ffmpeg()
COULEURS = {"INFO": "FFFFFF", "VISUEL": "7CE38B", "SON": "FFC857", "HAPTIQUE": "FF8FA3", "VOIX": "7CC7FF"}
# mêmes étiquettes de couleur partout : sinon le lecteur réinitialise l'image entre un carton et un rush
COULEUR = "setparams=range=tv:color_primaries=bt709:color_trc=bt709:colorspace=bt709"
CADRES = {
    "plein": "scale=1920:1080,setsar=1",
    # partie utile de la vue carrée en plein écran : HUD et viseur entiers, un peu de ciel et de sol en moins
    "carre_plein": "crop=1034:582:442:282,scale=1920:1080:flags=lanczos,setsar=1",
    "large": "crop=1806:1016:0:40,scale=1920:1080,setsar=1",
    # vue carrée calée à droite sur son propre fond flouté : marge gauche de 850 px pour les notes et la loupe
    "carre": ("crop=1034:1044:442:36,split[f][j];[f]scale=1920:1080,gblur=sigma=40,eq=brightness=-0.18[f2];"
              "[j]scale=-2:1080[j2];[f2][j2]overlay=W-w:0,setsar=1"),
}


def duree(p):
    return p["a"] - p["de"] if "de" in p else p["duree"]


def h(t):
    c = round(t * 100)
    return f"{c // 360000}:{c // 6000 % 60:02d}:{c // 100 % 60:02d}.{c % 100:02d}"


def ass(p, chemin):
    bgr = lambda x: f"&H00{x[4:6]}{x[2:4]}{x[0:2]}"
    lignes = ["[Script Info]", "ScriptType: v4.00+", "PlayResX: 1920", "PlayResY: 1080", "", "[V4+ Styles]",
              "Format: Name,Fontname,Fontsize,PrimaryColour,OutlineColour,BackColour,Bold,BorderStyle,Outline,Shadow,"
              "Alignment,MarginL,MarginR,MarginV,Encoding",
              "Style: Carton,Segoe UI,96,&H00FFFFFF,&H00000000,&H00000000,0,1,0,0,5,80,80,80,1",
              # majuscules : environ 0,53 x le corps (82 -> 43 px, 56 -> 29 px) ; BorderStyle 4 = un seul fond sombre
              "Style: Note,Segoe UI,82,&H00FFFFFF,&H60101010,&H60101010,-1,4,0,18,7,50,50,44,1",
              "Style: Loupe,Segoe UI,56,&H00FFFFFF,&H00202020,&H80000000,-1,1,3,0,1,0,0,0,1",
              "", "[Events]", "Format: Layer,Start,End,Style,Text"]
    if p["type"] in ("carton", "manquant"):
        lignes.append(f"Dialogue: 0,{h(0)},{h(duree(p))},Carton,{{\\fad(300,300)}}{p['texte']}")
    for n in p.get("notes", []):
        entete = f"{{\\fs56}}{n['annonce'].upper()}\\N{{\\r}}" if n.get("annonce") else ""
        if n["cat"] != "INFO":
            entete += f"{{\\fs56\\c{bgr(COULEURS[n['cat']])}}}{n['cat']}\\N{{\\r}}"
        # « fixe » : mention permanente en bas à gauche, sans fondu, sur une autre couche que les notes
        style = "{\\an1}" if n.get("fixe") else "{\\fad(200,200)}"
        lignes.append(f"Dialogue: {int(bool(n.get('fixe')))},{h(n['t'])},{h(n['t'] + n['d'])},Note,{style}{entete}{n['txt']}")
    for l in p.get("loupes", []):
        x, y, _ = l["vers"]
        lignes.append(f"Dialogue: 0,{h(l['t'])},{h(l['t'] + l['d'])},Loupe,{{\\pos({x},{y - 8})}}Compteur du jeu, agrandi")
    chemin.write_text("\n".join(lignes), encoding="utf-8-sig")


def image(p, fin):
    """Graphe vidéo d'un rush : curseur effacé, cadrage, loupes, puis textes."""
    prep = ""
    if p.get("masquer"):
        x, y, l, ht, jusqu = p["masquer"]
        prep = f"delogo=x={x}:y={y}:w={l}:h={ht}:enable='lt(t,{jusqu})',"
    loupes = p.get("loupes", [])
    if not loupes:
        return f"[0:v]{prep}{CADRES[p['cadre']]},{fin}"
    g = f"[0:v]{prep}split={len(loupes) + 1}[base]" + "".join(f"[l{i}]" for i in range(len(loupes)))
    g += f";[base]{CADRES[p['cadre']]}[c0]"
    for i, l in enumerate(loupes):
        x, y, lz, hz = l["zone"]
        xv, yv, lv = l["vers"]
        # « sombre » : fond foncé, chiffres blancs. Le rouge seul sépare le blanc du ciel ; seuil plus haut quand le ciel est blanc
        fonce, niveaux = "", ""
        if l.get("sombre"):
            clair = "+".join(f"between(t,{u},{v})" for u, v in l.get("ciel", [])) or "0"
            fonce = "format=gbrp,colorchannelmixer=rr=1:rg=0:rb=0:gr=1:gg=0:gb=0:br=1:bg=0:bb=0,"
            for bas, pente, quand in ((190, 4.6, f"not({clair})"), (222, 7.7, clair)):
                niveaux += "lutrgb=" + ":".join(f"{c}='clip((val-{bas})*{pente},20,255)'" for c in "rgb") + f":enable='{quand}',"
        g += (f";[l{i}]crop={lz}:{hz}:{x}:{y},{fonce}scale={lv}:-2:flags=lanczos,{niveaux}setsar=1,pad=iw+12:ih+12:6:6:white[z{i}]"
              f";[c{i}][z{i}]overlay={xv}:{yv}:enable='between(t,{l['t']},{l['t'] + l['d']})'[c{i + 1}]")
    return f"{g};[c{len(loupes)}]{fin}"


def fondu(p, q):
    """Fondu de son entre deux plans voisins : nul si le rush continue, long vers un carton muet."""
    if "de" not in p or q is None or "de" not in q:
        return 0.4
    if q.get("enchaine") or p.get("enchaine"):
        return 0.001 if q.get("enchaine") else 0.03
    return 0.001 if q.get("src") == p.get("src") and min(abs(p["a"] - q["de"]), abs(q["a"] - p["de"])) < 0.01 else 0.03


def fond_sonore(p, tl, reste):
    """Son d'un plan « film », plus « reste » secondes pour le fondu enchaîné suivant : extraits de vol d'un rush sans voix
    (vent baissé et ambiance du jeu), raccordés par des fondus. « fond » : {src, extraits: [[début, fin], ...], fondu, gain, entree}"""
    f, sr = p["fond"], nettoyer.SR
    n, m = round((duree(p) + reste) * sr), round(f["fondu"] * sr)
    monte = np.sin(np.linspace(0, np.pi / 2, m))[:, None]
    y = np.zeros((0, 2))
    for de, a in f["extraits"]:
        x = nettoyer.propre({"src": f["src"], "de": de, "a": a, "son": {"sans_voix": True}}, tl)[0]
        if len(y):
            x[:m] = x[:m] * monte + y[-m:] * monte[::-1]
            y = y[:-m]
        y = np.concatenate([y, x])
    if len(y) < n:
        raise SystemExit(f"plan {p['id']} : {len(y) / sr:.1f} s de fond pour {n / sr:.1f} s")
    return y[:n] * 10 ** (f["gain"] / 20) * np.clip(np.arange(n) / sr / f["entree"], 0, 1)[:, None]


def poser_hi(y, p, tl):
    """Ajoute au son du plan les « Hi » de la joueuse venus d'un autre rush (champ « hi_ajoutes »)."""
    passe_haut = butter(4, 120, "high", fs=nettoyer.SR, output="sos")
    for hi in p.get("hi_ajoutes", []):
        d, d0 = nettoyer.separer.pistes(hi["src"], RACINE / tl["rushs"][hi["src"]], hi["de"], hi["a"])
        v = sosfiltfilt(passe_haut, soundfile.read(d / "vocals.wav")[0], axis=0)
        x = v[round((hi["de"] - d0) * nettoyer.SR):round((hi["a"] - d0) * nettoyer.SR)].mean(1)
        n = round(0.06 * nettoyer.SR)
        x = x * 10 ** (hi["niveau"] / 20) / np.sqrt(np.convolve(x ** 2, np.ones(n) / n, "valid").max())
        x = voix.fondre(x, entree=0.008, sortie=0.04)
        i = round(hi["t"] * nettoyer.SR)
        y[i:i + len(x)] += x[:, None]


def queue(q, e, tl, tmp):
    """Suite du plan q pendant e secondes, pour le fondu enchaîné : entrées ffmpeg et son nettoyé."""
    if q["type"] == "film":
        return ["-ss", str(q["a"]), "-t", str(e + 0.2), "-i", str(RACINE / q["fichier"])], fond_sonore(q, tl, e)[-round(e * nettoyer.SR):]
    suite = {**q, "de": q["a"] - 6, "a": q["a"] + e}
    y = nettoyer.propre(suite, tl)[0][-round(e * nettoyer.SR):] * 10 ** (q.get("gain", 0) / 20)
    return ["-ss", str(q["a"]), "-t", str(e + 0.2), "-i", str(RACINE / tl["rushs"][q["src"]])], y


def retouche(p, t, entrees, source, nom):
    """Pose la zone retouchée (scripts/retoucher.py) sur le rush avant le cadrage. t : début de lecture dans le rush."""
    if not p.get("retouche"):
        return "", source
    r = p["retouche"]
    n = entrees.count("-i")
    entrees += ["-ss", f"{t - r['debut']:.3f}", "-i", str(RACINE / r["fichier"])]
    return f"{source}[{n}:v]overlay={r['x']}:{r['y']}:eof_action=pass:format=yuv420[{nom}];", f"[{nom}]"


def rendre(p, tl, tmp, brouillon):
    d = duree(p)
    ass(p, tmp / f"{p['id']}.ass")
    sortie = tmp / f"{p['id']:02d}.mkv"
    fin = f"subtitles={p['id']}.ass" + (",scale=960:540" if brouillon else "") + f",fps={FPS},format=yuv420p,{COULEUR}[v]"
    k = tl["plans"].index(p)
    # à gauche, l'ordre des plans est (précédent, p)
    f0 = fondu(p, tl["plans"][k - 1] if k else None) if not p.get("enchaine") else 0.001
    f1 = fondu(p, tl["plans"][k + 1] if k + 1 < len(tl["plans"]) else None)
    son = f"aresample=48000,aformat=channel_layouts=stereo,afade=t=in:d={f0},afade=t=out:st={d - f1:.3f}:d={f1}[a]"
    if p["type"] == "rush":
        entrees = ["-ss", str(p["de"]), "-t", str(d), "-i", str(RACINE / tl["rushs"][p["src"]])]
        y = nettoyer.propre(p, tl)[0] * 10 ** (p.get("gain", 0) / 20)
        poser_hi(y, p, tl)
        e = p.get("enchaine")
        if e:
            q = tl["plans"][k - 1]
            entree2, y2 = queue(q, e, tl, tmp)
            x = np.linspace(0, np.pi / 2, len(y2))[:, None]
            y[:len(y2)] = y[:len(y2)] * np.sin(x) + y2 * np.cos(x)
        soundfile.write(tmp / f"{p['id']}.wav", y, nettoyer.SR, subtype="FLOAT")
        entrees += ["-i", f"{p['id']}.wav"]
        pose, source = retouche(p, p["de"], entrees, "[0:v]", "r0")
        graphe = f"{pose}{image(p, fin).replace('[0:v]', source)};[1:a]{son}"
        if e:
            n = entrees.count("-i")
            entrees += entree2
            pose, source = retouche(q, q["a"], entrees, f"[{n}:v]", "r1")
            taille = "960:540" if brouillon else "1920:1080"
            commun = f"fps={FPS},format=yuv420p,settb=1/{FPS},setpts=N"
            graphe = (graphe.replace("[v]", "[v0]") + f";{pose}{source}{CADRES[q.get('cadre', 'plein')]},scale={taille},{commun},trim=end_frame={round(e * FPS)}[q0]"
                      f";[v0]{commun}[p0];[q0][p0]xfade=transition=fade:duration={e}:offset=0,format=yuv420p,{COULEUR}[v]")
    elif p["type"] == "film":
        soundfile.write(tmp / f"{p['id']}.wav", fond_sonore(p, tl, 0), nettoyer.SR, subtype="FLOAT")
        entrees = ["-ss", str(p["de"]), "-t", str(d), "-i", str(RACINE / p["fichier"]), "-i", f"{p['id']}.wav"]
        graphe = f"[0:v]setsar=1,{fin};[1:a]{son}"
    elif p["type"] == "tableau":
        entrees = ["-i", str(tableau.rendre(tl, p, FFMPEG)), "-f", "lavfi", "-t", str(d), "-i", "anullsrc=r=48000:cl=stereo"]
        graphe = f"[0:v]setsar=1,{fin};[1:a]{son}"
    else:
        fond = "0x7A1F1F" if p["type"] == "manquant" else "black"
        entrees = ["-f", "lavfi", "-t", str(d), "-i", f"color={fond}:s=1920x1080:r={FPS}",
                   "-f", "lavfi", "-t", str(d), "-i", "anullsrc=r=48000:cl=stereo"]
        if p.get("ambiance"):
            am = p["ambiance"]
            temps = np.arange(round(d * nettoyer.SR)) / nettoyer.SR
            env = np.clip(np.minimum(temps / am["entree"], (d - temps) / am["sortie"]), 0, 1)
            y = am["niveau"] * nettoyer.boucle()[0](temps + am["pos"]) * (env ** 1.5)[:, None]
            soundfile.write(tmp / f"{p['id']}.wav", y, nettoyer.SR, subtype="FLOAT")
            entrees[-6:] = ["-i", f"{p['id']}.wav"]
            son = "aresample=48000,aformat=channel_layouts=stereo[a]"
        graphe = f"[0:v]{fin};[1:a]{son}"
    subprocess.run([FFMPEG, "-v", "error", "-y", *entrees, "-filter_complex", graphe, "-map", "[v]", "-map", "[a]",
                    "-frames:v", str(round(d * FPS)), "-c:v", "libx264",
                    "-preset", "ultrafast" if brouillon else "medium", "-crf", "28" if brouillon else "18",
                    "-c:a", "pcm_f32le", str(sortie)], check=True, cwd=tmp)
    return sortie


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser()
    ap.add_argument("sortie")
    ap.add_argument("--brouillon", action="store_true")
    ap.add_argument("--final", action="store_true")
    ap.add_argument("--plans")
    o = ap.parse_args()
    tl = json.loads((RACINE / "montage/timeline.json").read_text(encoding="utf-8"))
    plans = tl["plans"]
    total = sum(map(duree, plans))
    print(f"durée prévue : {total:.2f} s (cible {tl['duree_cible_s']} s)")
    manquants = [p["id"] for p in plans if p["type"] == "manquant"]
    if manquants:
        print("plans manquants :", manquants)
    if not o.plans and total > tl["duree_max_s"]:
        raise SystemExit(f"rendu refusé : plus de {tl['duree_max_s']} s")
    if o.final and (manquants or o.plans or o.brouillon or abs(total - tl["duree_cible_s"]) > 2):
        raise SystemExit("rendu final refusé : plan manquant, durée hors cible ou option incompatible")
    if o.plans:
        choix = {int(x) for x in o.plans.split(",")}
        plans = [p for p in plans if p["id"] in choix]
    sortie = Path(o.sortie).resolve()
    if RACINE / "rushs" in sortie.parents or RACINE / "references" in sortie.parents:
        raise SystemExit("sortie interdite dans rushs/ ou references/")
    sortie.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as t:
        tmp = Path(t)
        t0 = 0.0
        morceaux = []
        for p in plans:
            print(f"plan {p['id']:>2} à {int(t0 // 60)}:{t0 % 60:05.2f}", flush=True)
            morceaux.append(rendre(p, tl, tmp, o.brouillon))
            t0 += duree(p)
        (tmp / "liste.txt").write_text("".join(f"file '{m.name}'\n" for m in morceaux), encoding="utf-8")
        subprocess.run([FFMPEG, "-v", "error", "-y", "-f", "concat", "-i", "liste.txt", "-map", "0:a",
                        "-c:a", "pcm_f32le", "jeu.wav"], check=True, cwd=tmp)
        jeu = soundfile.read(tmp / "jeu.wav")[0]
        soundfile.write(tmp / "mix.wav", voix.mixer(jeu, plans, tl, FFMPEG), voix.SR, subtype="FLOAT")
        subprocess.run([FFMPEG, "-v", "error", "-y", "-f", "concat", "-i", "liste.txt", "-i", "mix.wav",
                        "-map", "0:v", "-map", "1:a", "-c:v", "copy", "-af",
                        "aresample=192000,alimiter=limit=0.80:level=false:attack=2:release=60",
                        "-ar", "48000", "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", str(sortie)],
                       check=True, cwd=tmp)
    print("écrit :", sortie)


if __name__ == "__main__":
    main()
