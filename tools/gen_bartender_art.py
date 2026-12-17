"""Bartender portraits (9 species x 8 personalities x 2 genders + 2 Thargoid Wardens), photorealistic.
Usage: python tools/gen_bartender_art.py [--force]"""
import os
from gen_mission_art import run, REAL_NEG

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Bartenders")
STYLE = ("waist-up portrait behind the bar of a dim space station cantina, bottles and neon behind, looking at camera, "
         "photorealistic, cinematic film still, shot on 85mm, realistic lighting, detailed skin and texture, "
         "shallow depth of field, no text, no watermark")

RACES = {
    "birds": "avian alien with a real bird head: feathered face, round avian eyes, long curved beak, iridescent feathers covering head and neck, no human face",
    "felines": "cat-like alien with real fur, a feline face, whiskers and pointed ears",
    "frogs": "amphibian alien with a realistic tree-frog head, glistening mottled green and brown skin, wide lipless mouth, bulging golden eyes, wildlife-photo realism, not cartoon",
    "human_colonials": "human space colonist",
    "humanoids": "humanoid alien with pale blue-grey skin, a subtly ridged brow and softly glowing cybernetic eyes",
    "insects": "insectoid alien with a glossy chitin exoskeleton, compound eyes and long antennae",
    "lizards": "reptilian lizard-like alien with green scales and amber slit-pupil eyes",
    "lobsters": "crustacean alien with a lobster head: segmented red-orange shell, two eye stalks, long antennae and mandible mouthparts, heavy pincer claws resting on the bar, no human face, no horns",
    "rodents": "rodent-like alien with soft fur, whiskers, large round ears and prominent front teeth",
}
PERSONAS = {
    "veteran": "a grizzled war veteran with scars, wearing an old military jacket with faded medals",
    "gossip": "a chatty, amused bartender in a colourful outfit, leaning on the bar",
    "paranoid": "a nervous bartender glancing sideways, hooded coat, a pistol on the belt",
    "philosopher": "a calm, thoughtful bartender in simple robes with small reading spectacles",
    "pirate": "a roguish bartender with a smirk, battered leather coat, scar and earrings",
    "navy": "a former navy officer in a crisp uniform, upright and stern",
    "merchant": "a shrewd bartender with a knowing smile, fine embroidered waistcoat and rings",
    "romantic": "a warm, dreamy bartender with a soft smile, candlelight, a flower on the lapel",
}

ART = {}
for race, rdesc in RACES.items():
    for persona, pdesc in PERSONAS.items():
        for g, gdesc in (("m", "male"), ("f", "female")):
            ART[f"{race}_{persona}_{g}"] = [f"a {gdesc} {rdesc}, {pdesc}"]
ART["thargoids_warden_1"] = ["a serene insect-like alien with a glossy dark green chitin exoskeleton, large glowing compound eyes and antennae, pouring a glowing green drink, translator device on its carapace, bioluminescent green light"]
ART["thargoids_warden_2"] = ["an elder insect-like alien with a dark green carapace streaked with silver, compound eyes and long antennae, polishing a crystal glass, translator device glowing on its chest, soft green light"]

if __name__ == "__main__":
    import sys
    only = [a for a in sys.argv[1:] if not a.startswith("--")]
    art = {k: v for k, v in ART.items() if not only or any(k.startswith(o) for o in only)}
    seed_arg = next((int(a.split("=")[1]) for a in sys.argv if a.startswith("--seed=")), 9700)
    run(art, OUT, seed=9300 if not only else seed_arg, style=STYLE, neg=REAL_NEG + ", human face, human skin")
