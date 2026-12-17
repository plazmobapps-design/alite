"""Generate mission art for the mechanic contracts through the local WebForgeNeo API.
Usage: python tools/gen_mission_art.py [--force]"""
import base64, io, json, os, sys, urllib.request
from PIL import Image

API = "http://127.0.0.1:7860/sdapi/v1/txt2img"
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Missions")
STYLE = ("photorealistic, cinematic film still, shot on 35mm, realistic lighting, practical effects, "
         "high detail, sharp focus, no text, no letters, no watermark")
NEG = ("illustration, painting, drawing, cartoon, anime, comic, sketch, digital art, concept art, book cover, "
       "3d render, cgi, plastic, text, letters, watermark, logo, signature, frame, border, blurry, deformed, "
       "sailing ship, sails, mast, galleon, ocean, sea, water, waves, boat")
REAL_NEG = ("illustration, painting, drawing, cartoon, anime, comic, sketch, digital art, concept art, book cover, "
            "3d render, cgi, plastic, text, letters, watermark, logo, signature, frame, border, blurry, deformed")

ART = {
    "mission_signal": [
        "a lone small starfighter drifting in a dark nebula, faint concentric radar rings and a glowing distress beacon far away, triangulation lines of light",
        "cockpit view of a spaceship scanner screen with a pulsing search circle over a star field, tiny beacon light in the distance",
    ],
    "mission_runner": [
        "a sleek angular jet-like starship with glowing engines escaping into a swirling blue hyperspace vortex, laser bolts from a pursuing starfighter, metal hull, no sails",
        "a fleeing spaceship leaving a glowing ion wake trail toward a distant star, pursuing fighter behind it",
    ],
    "mission_shepherd": [
        "a huge slow cargo freighter flying toward an orbital space station, small escort fighter beside it, raiders approaching",
        "a convoy freighter under attack by small pirate fighters, defensive laser fire, planet below",
    ],
    "mission_rockambush": [
        "a dense asteroid field in deep space, a dark angular starfighter half hidden behind a giant grey rock, faint shimmering cloaking field outline, metal hull",
        "a spaceship flying slowly through floating boulders, a hidden enemy ship emerging from behind an asteroid",
    ],
    "mission_toll": [
        "three menacing angular raider starfighters with red running lights blocking the path of a small boxy cargo spacecraft in orbit above a planet, tense standoff in outer space",
        "jettisoned cargo canisters floating in space while pirate fighters circle a trader ship",
    ],
    "mission_silent": [
        "a dark smuggler spaceship gliding silently with engines dimmed past police patrol ships with searchlight beams",
        "white police starfighters in orbit sweeping outer space with cones of blue scanning light, a black stealth spacecraft slipping between them, stars and planet",
    ],
    "mission_beacons": [
        "a chain of three glowing navigation beacons floating in deep space, light trails connecting them, small ship approaching the first",
        "an ancient alien beacon pylon emitting a coded light pulse in a purple nebula",
    ],
    "mission_tow": [
        "a small spaceship towing a battered derelict escape capsule with a glowing tractor beam toward a distant space station",
        "a tractor beam pulling a wrecked hull section through space, scavenger ships approaching in the background",
    ],
    "mission_recon": [
        "view through a spacecraft cockpit targeting reticle of a huge sleek grey star cruiser with glowing engine banks far away in outer space, surveillance mood",
        "a long-range camera lens view of a mysterious warship near a gas giant, surveillance mood",
    ],
    "mission_race": [
        "a sleek small starfighter racing through a chain of huge glowing golden checkpoint rings floating in outer space, motion blur, engine glow, planet in the background",
        "cockpit view of a starship diving through a glowing neon ring gate in deep space, a winding line of more rings ahead, stars streaking",
    ],
    "mission_mining": [
        "a small mining spaceship firing a red mining laser at a large grey asteroid, rock fragments and glowing ore chunks flying apart in outer space, metal hull",
        "glowing orange ore fragments drifting in space after an asteroid explosion, a spaceship approaching to collect them, planet in the background",
    ],
    "mission_debris": [
        "a small starfighter carefully threading through a dense tumbling field of wreckage, broken hull plates and boulders in outer space, a tiny blinking beacon in the middle",
        "the shattered remains of a large starship drifting in space, twisted metal debris everywhere, a lone pilot ship searching with a spotlight",
    ],
    "mission_capture": [
        "a damaged smoking spaceship with sparking engines drifting dead in space, a second ship approaching slowly with a glowing blue tractor beam, surrender",
        "a spaceship towing a captured disabled starfighter with a bright tractor beam toward a distant orbital space station",
    ],
    "mission_decoy": [
        "three identical angular starfighters flying in tight formation through outer space, one of them highlighted by a red targeting scanner bracket",
        "view through a spaceship cockpit scanner screen showing three identical ships, scan lines sweeping across them, deep space",
    ],
    "mission_tail": [
        "a small dark starship following a distant courier ship at long range through outer space, the courier's engine glow far ahead, stealthy mood",
        "two spaceships secretly meeting in the shadow of a gas giant, exchanging a small package with a tractor beam, seen from far away",
    ],
    "mission_doublecross": [
        "a sleek armed cargo ship hovering face to face with a menacing broker gunship and two escort fighters in outer space, tense negotiation, red running lights",
        "a shady broker in a dark spaceship cockpit lit by green screens, offering a deal over a video comm, sci-fi noir",
    ],
    "mission_outpost": [
        "a hexagonal metal mining outpost built into a floating asteroid in outer space, attacked by small raider starfighters, laser fire, starfield background",
        "a small space outpost with glowing windows in an asteroid belt, explosions and laser fire around it",
    ],
}

def gen(prompt, seed, style=STYLE, neg=None):
    payload = {
        "prompt": f"{prompt}, {style}",
        "negative_prompt": neg if neg is not None else NEG,
        "steps": 8, "sampler_name": "Euler", "scheduler": "Beta",
        "cfg_scale": 1.0, "distilled_cfg_scale": 3.0,
        "width": 512, "height": 512, "seed": seed,
        "override_settings": {"sd_model_checkpoint": "BigLoveEryn1_fp8.safetensors [d965a4b2dc]"},
    }
    req = urllib.request.Request(API, data=json.dumps(payload).encode(), headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=600) as r:
        data = json.loads(r.read())
    return Image.open(io.BytesIO(base64.b64decode(data["images"][0]))).convert("RGB")

def run(art, out, seed=7100, style=STYLE, neg=None):
    force = "--force" in sys.argv
    for key, prompts in art.items():
        for i, p in enumerate(prompts):
            name = key + ("" if i == 0 else f"_{i + 1}") + ".jpg"
            path = os.path.join(out, name)
            seed += 1
            if os.path.exists(path) and not force:
                continue
            for attempt in range(4):
                try:
                    img = gen(p, seed, style, neg)
                    break
                except Exception as ex:  # the server occasionally drops a connection under load
                    print("retry", name, ex, flush=True)
                    import time; time.sleep(8)
            else:
                raise SystemExit("failed " + name)
            img.save(path, quality=90)
            print("saved", name, flush=True)
    print("done")


if __name__ == "__main__":
    run(ART, OUT)
