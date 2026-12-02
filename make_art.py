#!/usr/bin/env python3
"""Remakes Assets/app.ico (the exe's icon) from Assets/icon.png (1024 x 1024). Run it after changing icon.png.
The rest of Assets/ is kept as drawn: panel.png (720 x 1240, the art down the window's left side) and
icons/*.svg, whose shapes are copied by hand into MainWindow.xaml as the Icon... geometries.
Oswald-SemiBold.ttf was cut at weight 600 from the mod's variable Oswald (WPF can't pick a weight out of a
variable font). Needs Pillow. Run: python make_art.py"""
from pathlib import Path
from PIL import Image

ASSETS = Path(__file__).resolve().parent / "Assets"

if __name__ == "__main__":
    Image.open(ASSETS / "icon.png").save(ASSETS / "app.ico", sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (256, 256)])
    print("wrote", ASSETS / "app.ico")
