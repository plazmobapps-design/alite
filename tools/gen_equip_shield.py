"""Generate the Energy Shield Enhancer equipment icon (128x128) through the local WebForgeNeo API.
Usage: python tools/gen_equip_shield.py [seed]"""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gen_mission_art import gen

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Equip", "equip_14_shield_enhancer.jpg")
PROMPT = ("product shot of a compact sci-fi spaceship shield generator module, hexagonal metal casing with copper rings, "
          "glowing translucent blue hexagonal energy dome field around it, centered, isolated on pure black background")
STYLE = "photorealistic studio product photo, dramatic rim lighting, high detail, sharp focus, no text, no letters, no watermark"
seed = int(sys.argv[1]) if len(sys.argv) > 1 else 8141
img = gen(PROMPT, seed, style=STYLE)
img.resize((128, 128)).save(OUT, quality=90)
img.save(os.path.join(os.path.dirname(OUT), "..", "..", "obj", "shield_preview.png"))
print("saved", OUT)
