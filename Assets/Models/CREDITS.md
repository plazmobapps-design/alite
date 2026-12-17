# Model credits

All models are CC0 1.0 (public domain) by Quaternius (https://quaternius.com).

- `Enemies/`: Enemy_Trilobite, Enemy_QuadShell, Enemy_EyeDrone from the **Sci-Fi Essentials Kit** (free version). Textures were downscaled to 1024².
- `Guns/`: Gun_Rifle and Gun_Sniper from the **Sci-Fi Essentials Kit** (ORM maps downscaled to 1024²), and Gun_Shotgun (Shotgun_1) from the **Ultimate Gun Pack**.
- `Mechs/`: George, Leela, Mike, Stan from the **Animated Mech Pack**.
  - Converted from FBX with FBX2glTF 0.9.7.
  - Then run through `tools/raylib_bake.py`: it sets the bind pose from the inverse bind matrices, removes scale from the skeleton and resamples every clip for every joint, which is what raylib 5.5's skinning needs.
  - Textures were downscaled to 1024².
