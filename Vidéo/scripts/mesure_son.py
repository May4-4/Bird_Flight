"""Mesure le son à partir des pistes séparées par Demucs (voix / reste).

Usage : python -P scripts/mesure_son.py <vocals.wav> <no_vocals.wav> <coupes.json> <sortie.json>
  coupes.json : sortie de mesure_style.py (pour relier les bruitages aux coupes)

Mesures :
  - niveau voix et niveau musique (LUFS court terme approx. en dBFS RMS), pendant la voix
  - écart voix -> musique (de combien la musique est sous la voix)
  - BPM de la musique seule (tempo global + stabilité)
  - bruitages : attaques fortes et brèves de la piste sans voix, hors grille rythmique,
    et lesquelles tombent sur une coupe (+/- 0,25 s)
"""
import json
import sys

import librosa
import numpy as np


def db(x):
    return 20 * np.log10(np.maximum(x, 1e-9))


def main():
    voc_p, mus_p, coupes_p, out_p = sys.argv[1:5]
    sr = 22050
    v, _ = librosa.load(voc_p, sr=sr, mono=True)
    m, _ = librosa.load(mus_p, sr=sr, mono=True)
    n = min(len(v), len(m)); v, m = v[:n], m[:n]
    hop, win = 512, 2048
    rv = librosa.feature.rms(y=v, frame_length=win, hop_length=hop)[0]
    rm = librosa.feature.rms(y=m, frame_length=win, hop_length=hop)[0]
    t = librosa.frames_to_time(np.arange(len(rv)), sr=sr, hop_length=hop)

    # voix active : au-dessus de -45 dBFS et 25 dB au-dessus du plancher de la piste voix
    dv, dm = db(rv), db(rm)
    plancher = np.percentile(dv, 10)
    voix = (dv > max(-45, plancher + 20))
    # lissage 0,3 s
    k = int(0.3 * sr / hop)
    voix = np.convolve(voix.astype(float), np.ones(k) / k, "same") > 0.5
    mus_on = dm > -60

    res = {"part_temps_voix": round(float(voix.mean()), 3),
           "part_temps_musique": round(float(mus_on.mean()), 3)}
    if voix.any():
        res["voix_rms_dbfs_mediane"] = round(float(np.median(dv[voix])), 1)
        res["musique_rms_dbfs_pendant_voix"] = round(float(np.median(dm[voix])), 1)
        res["musique_sous_voix_db"] = round(res["musique_rms_dbfs_pendant_voix"] - res["voix_rms_dbfs_mediane"], 1)
        if (~voix & mus_on).sum() > 20:
            res["musique_rms_dbfs_hors_voix"] = round(float(np.median(dm[~voix & mus_on])), 1)
            res["ducking_db"] = round(res["musique_rms_dbfs_pendant_voix"] - res["musique_rms_dbfs_hors_voix"], 1)
    res["musique_rms_dbfs_mediane"] = round(float(np.median(dm[mus_on])), 1) if mus_on.any() else None

    # BPM de la musique seule
    oenv = librosa.onset.onset_strength(y=m, sr=sr, hop_length=hop)
    tempo, beats = librosa.beat.beat_track(onset_envelope=oenv, sr=sr, hop_length=hop)
    tempo = float(np.atleast_1d(tempo)[0])
    loc = librosa.feature.tempo(onset_envelope=oenv, sr=sr, hop_length=hop, aggregate=None)
    # autocorrélation : pic principal entre 60 et 180 BPM
    ac = librosa.autocorrelate(oenv, max_size=int(4 * sr / hop))
    lags = np.arange(len(ac)) * hop / sr
    ok = (lags > 60 / 180) & (lags < 60 / 60)
    bpm_ac = 60 / lags[ok][np.argmax(ac[ok])]
    res["bpm_beat_track"] = round(tempo, 1)
    res["bpm_autocorrelation"] = round(float(bpm_ac), 1)
    res["bpm_local_mediane"] = round(float(np.median(loc)), 1)
    res["bpm_local_iqr"] = [round(float(np.percentile(loc, 25)), 1), round(float(np.percentile(loc, 75)), 1)]
    beat_t = librosa.frames_to_time(beats, sr=sr, hop_length=hop)

    # bruitages : attaques très au-dessus du flux local (fenêtre 4 s), courtes
    on = librosa.onset.onset_detect(onset_envelope=oenv, sr=sr, hop_length=hop, backtrack=False)
    w = int(4 * sr / hop)
    med_loc = np.array([np.median(oenv[max(0, i - w):i + w]) for i in range(len(oenv))])
    std_loc = np.array([np.std(oenv[max(0, i - w):i + w]) for i in range(len(oenv))])
    coupes = json.load(open(coupes_p, encoding="utf-8"))["coupes"]
    tc = np.array(coupes["coupes_seches"] + [f["noir_a"] for f in coupes["fondus_noir"]] + [f["debut"] for f in coupes["fondus_noir"]])
    sfx = []
    for f in on:
        if oenv[f] < med_loc[f] + 3.5 * std_loc[f] or oenv[f] < 3 * np.median(oenv):
            continue
        tf = float(t[min(f, len(t) - 1)])
        # brièveté : l'énergie retombe de 6 dB en moins de 0,4 s
        seg = dm[f:f + int(0.4 * sr / hop)]
        bref = len(seg) > 2 and (seg.max() - seg[-1]) > 6
        sur_temps = len(beat_t) > 0 and np.min(np.abs(beat_t - tf)) < 0.05
        sur_coupe = len(tc) > 0 and np.min(np.abs(tc - tf)) < 0.25
        sfx.append({"t": round(tf, 2), "force_x_mediane": round(float(oenv[f] / np.median(oenv)), 1),
                    "bref": bool(bref), "sur_le_temps": bool(sur_temps), "sur_une_coupe": bool(sur_coupe)})
    res["attaques_fortes"] = sfx
    res["nb_attaques_fortes"] = len(sfx)
    res["nb_sur_coupe"] = sum(s["sur_une_coupe"] for s in sfx)
    res["nb_hors_temps"] = sum(not s["sur_le_temps"] for s in sfx)
    # coupes avec une attaque forte (whoosh/impact) à moins de 0,25 s
    res["part_coupes_avec_attaque"] = round(float(np.mean([np.min(np.abs(np.array([s["t"] for s in sfx]) - c)) < 0.25
                                                           for c in tc])) if len(sfx) and len(tc) else 0, 3)
    json.dump(res, open(out_p, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print(json.dumps({k: v for k, v in res.items() if k != "attaques_fortes"}, ensure_ascii=False))
    for s in sfx:
        print("  ", s)


if __name__ == "__main__":
    main()
