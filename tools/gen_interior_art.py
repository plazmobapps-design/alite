"""Interior backgrounds and host portraits for the special docks (hermit cave, palace, hulk, bazaar).
Usage: python tools/gen_interior_art.py [--force]"""
import os
from gen_mission_art import run, STYLE, REAL_NEG

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Interiors")
SCENE = STYLE
PORTRAIT = ("head and shoulders portrait, looking at camera, photorealistic, cinematic film still, shot on 85mm, "
            "realistic lighting, detailed skin and texture, shallow depth of field, no text, no watermark")

SCENES = {
    "interior_cave": [
        "interior of a hollowed-out asteroid cave dwelling, rough rock walls, hanging lanterns, crates of ore, a small docked spaceship through a rock airlock, cosy cluttered hermit home",
        "a glittering crystal cave inside an asteroid, workbench with mining tools, a kettle on a stove, warm lamplight against cold blue crystals",
    ],
    "interior_palace": [
        "grand throne hall of an orbital space palace, marble columns, golden banners, huge window showing a planet, guards in ceremonial armour",
        "luxurious zero-gravity palace garden inside a space station, floating fountains, exotic plants, a gilded audience chamber, planet view",
    ],
    "interior_derelict": [
        "dark abandoned spaceship corridor, flickering emergency lights, floating debris, broken bulkhead doors, frost on the walls, eerie",
        "derelict starship cargo bay, scattered crates, torn cables hanging, a single torch beam cutting through dust, eerie silence",
    ],
    "interior_hive": [
        "interior of an alien hive station, organic curved octagonal chambers, glowing green bioluminescent veins, crystalline pillars, mist, vast and calm, no creatures",
        "a vast alien cathedral-like hive hall, hexagonal and octagonal cells glowing soft green and violet, floating crystal nodes, organic architecture, peaceful",
    ],
    "interior_bazaar": [
        "bustling space bazaar inside a nomad freighter, colourful market stalls, hanging fabrics, alien goods, lanterns, crowded",
        "night market in the hold of a giant caravan spaceship, neon signs without letters, spice sacks, strange gadgets on tables",
    ],
}
HOSTS = {
    "host_hermit_m": ["an old bearded male asteroid miner hermit with goggles on his forehead, weathered face, patched spacesuit, lantern light"],
    "host_hermit_f": ["an old female asteroid miner hermit with wild grey hair, goggles, weathered face, patched spacesuit, lantern light"],
    "host_noble_m": ["a proud male space duke in an ornate high-collared uniform with gold embroidery, regal, palace background"],
    "host_noble_f": ["a regal female space duchess in an ornate gown with a jewelled circlet, elegant, palace background"],
    "host_merchant_m": ["a cheerful male nomad space merchant with a turban of bright cloth and many rings, market stall background"],
    "host_warden": ["portrait of an insect-like alien creature with a glossy dark green chitin exoskeleton, large glowing compound eyes, long antennae, segmented mandibles, no nose, no human face, a small glowing translator device clipped to its carapace, calm, soft green bioluminescent light"],
    "host_merchant_f": ["a shrewd female nomad space merchant with a colourful headscarf and brass jewellery, market stall background"],
}

if __name__ == "__main__":
    run(SCENES, OUT, seed=8200, style=SCENE, neg=REAL_NEG)
    run(HOSTS, OUT, seed=8300, style=PORTRAIT, neg=REAL_NEG)
