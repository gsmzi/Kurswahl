"""Zeichnet die Programmsymbole der Kurswahl (Lehrer- und Schuelerprogramm) als .ico.

Aufruf: python build/icon/symbol_zeichnen.py
Ergebnis: src/GsmKurswahl.TeacherApp/kurswahl.ico und src/GsmKurswahl.StudentApp/kurswahl-schueler.ico
Motiv: Wahlzettel mit angekreuzten Feldern, Farben aus dem Schullogo.
"""
from pathlib import Path
from PIL import Image, ImageDraw

NAVY = (30, 40, 125, 255)
GRAU = (188, 189, 191, 255)
WEISS = (255, 255, 255, 255)
GOLD = (242, 178, 51, 255)
GROESSEN = [16, 20, 24, 32, 40, 48, 64, 128, 256]
STAMM = Path(__file__).resolve().parents[2]


def zeichnen(px, hintergrund, blatt, farbe, haken):
    s = 8  # Ueberabtastung fuer glatte Kanten
    n = px * s
    bild = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(bild)
    u = n / 32  # Raster: 32 Einheiten
    klein = px <= 24
    d.rounded_rectangle([0.5 * u, 0.5 * u, 31.5 * u, 31.5 * u], radius=7 * u, fill=hintergrund)
    # Blatt
    bx0, by0, bx1, by1 = (6 * u, 4 * u, 26 * u, 28 * u) if not klein else (5 * u, 3.5 * u, 27 * u, 28.5 * u)
    d.rounded_rectangle([bx0, by0, bx1, by1], radius=2.2 * u, fill=blatt)
    zeilen = [(9.5, True), (16, True), (22.5, False)] if not klein else [(10, True), (21, True)]
    kasten = 4.6 * u if not klein else 6.5 * u
    for y, an in zeilen:
        ky = y * u - kasten / 2
        kx = bx0 + 2.6 * u
        breite = max(1.0 * u, 1.3 * s) if not klein else 1.6 * u
        d.rounded_rectangle([kx, ky, kx + kasten, ky + kasten], radius=0.9 * u, outline=farbe, width=int(breite))
        lx = kx + kasten + 2.4 * u
        dicke = 2.0 * u if not klein else 2.8 * u
        d.rounded_rectangle([lx, y * u - dicke / 2, bx1 - 2.6 * u, y * u + dicke / 2], radius=dicke / 2, fill=GRAU if an else (220, 221, 223, 255))
        if an:
            w = 1.7 * u if not klein else 2.3 * u
            p = [(kx + 0.9 * u, ky + kasten * 0.52), (kx + kasten * 0.42, ky + kasten - 0.6 * u), (kx + kasten + 1.6 * u, ky - 1.6 * u)]
            d.line(p, fill=haken, width=int(w), joint="curve")
            for q in p:
                d.ellipse([q[0] - w / 2, q[1] - w / 2, q[0] + w / 2, q[1] + w / 2], fill=haken)
    return bild.resize((px, px), Image.LANCZOS)


def speichern(ziel, **farben):
    bilder = [zeichnen(px, **farben) for px in GROESSEN]
    bilder[-1].save(ziel, format="ICO", sizes=[(b.width, b.height) for b in bilder], append_images=bilder[:-1])
    print(ziel)


speichern(STAMM / "src/GsmKurswahl.TeacherApp/kurswahl.ico", hintergrund=NAVY, blatt=WEISS, farbe=NAVY, haken=GOLD)
speichern(STAMM / "src/GsmKurswahl.StudentApp/kurswahl-schueler.ico", hintergrund=GOLD, blatt=WEISS, farbe=NAVY, haken=NAVY)
