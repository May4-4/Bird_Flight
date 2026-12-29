"""Trouve les polices des dessins : celles de Windows, sinon les plus proches installées (Linux, avec fontconfig)."""
import shutil
import subprocess
from pathlib import Path

PROCHES = {"seguisb.ttf": "Segoe UI,Selawik,Open Sans,DejaVu Sans:semibold",
           "segoeuib.ttf": "Segoe UI,Selawik,Open Sans,DejaVu Sans:bold",
           "cambriaz.ttf": "Cambria,Caladea,DejaVu Serif:bold:italic",
           "segoeprb.ttf": "Segoe Print,Comic Neue,DejaVu Sans:bold"}


def trouver(fichier):
    windows = Path("C:/Windows/Fonts") / fichier
    if windows.exists():
        return str(windows)
    if not shutil.which("fc-match"):
        raise SystemExit(f"police {fichier} introuvable : installer fontconfig (fc-match)")
    return subprocess.run(["fc-match", "-f", "%{file}", PROCHES[fichier]], capture_output=True, text=True, check=True).stdout
