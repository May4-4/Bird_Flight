"""Contrôle la base de connaissances et le lien entre chaque phrase du texte et ses sources.

Usage : python -X utf8 -P scripts/sources.py    (code de sortie 1 s'il reste une erreur)
"""
import json
import re
import sys
from pathlib import Path

RACINE = Path(__file__).resolve().parent.parent
STATUTS, AVIS = {"sûr", "nuancé", "douteux", "rejeté"}, {"conforme", "à nuancer", "à corriger", "récit"}
EXCLUS = ("sternum",)


def phrases(chemin):
    """Phrases dites : les paragraphes numérotés « **1.** … » du fichier de narration."""
    t = chemin.read_text(encoding="utf8")
    t = " ".join(p for p in re.split(r"\n\s*\n", t) if re.match(r"\*\*\d+\.\*\*", p.strip()))
    t = re.sub(r"\s+", " ", re.sub(r"\*\*\d+\.\*\*", " ", t)).strip()
    return [p.strip() for p in re.split(r"(?<=[.!?])\s+", t) if p.strip()]


def main():
    base = json.loads((RACINE / "connaissances/faits.json").read_text(encoding="utf8"))
    trace = json.loads((RACINE / "connaissances/tracabilite.json").read_text(encoding="utf8"))
    err, faits = [], {}
    for f in base["faits"]:
        if f["id"] in faits:
            err.append(f"{f['id']} : identifiant en double")
        faits[f["id"]] = f
        if f["statut"] not in STATUTS:
            err.append(f"{f['id']} : statut inconnu « {f['statut']} »")
        if f["source"] not in base["sources"]:
            err.append(f"{f['id']} : source inconnue « {f['source']} »")
        if f["source"] in ("CERIMES", "CURIO") and not re.fullmatch(r"(\d+:)?\d{1,2}:\d{2}", f.get("debut", "")):
            err.append(f"{f['id']} : horaire manquant ou mal écrit")
        if not f.get("url"):
            err.append(f"{f['id']} : lien ou fichier manquant")
    texte = phrases(RACINE / trace["texte"])
    suivi = {re.sub(r"\s+", " ", p["phrase"]).strip(): p for p in trace["phrases"]}
    for p in texte:
        if any(m in p.lower() for m in EXCLUS) or re.search(r"\d", p):
            err.append(f"mot ou chiffre exclu : {p}")
        s = suivi.pop(p, None)
        if s is None:
            err.append(f"phrase sans suivi : {p}")
            continue
        if s["avis"] not in AVIS:
            err.append(f"avis inconnu « {s['avis']} » : {p}")
        if s["avis"] == "conforme" and not s["faits"]:
            err.append(f"conforme sans source : {p}")
        for i in s["faits"]:
            if i not in faits:
                err.append(f"fait inconnu {i} : {p}")
            elif s["avis"] == "conforme" and faits[i]["statut"] in ("douteux", "rejeté"):
                err.append(f"conforme mais {i} est {faits[i]['statut']} : {p}")
    err += [f"suivi d'une phrase absente du texte : {p}" for p in suivi]
    n = lambda a: sum(p["avis"] == a for p in trace["phrases"])
    print(f"{len(faits)} faits, {len(texte)} phrases ; " + ", ".join(f"{a} : {n(a)}" for a in sorted(AVIS)))
    print("\n".join(err) if err else "Contrôle réussi.")
    sys.exit(bool(err))


if __name__ == "__main__":
    main()
