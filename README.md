# ALITE

![Alite: fighting a pirate near a planet](docs/screenshots/combat.png)

**Alite** is a free, open source 3D space trading and combat game written in **C# (.NET 10)** and **Raylib-cs**.
It is a fan-made, non-commercial homage to **Elite** (1984) by **Ian Bell and David Braben**: trade between star
systems, fight pirates, take contracts, upgrade your ship and follow a branching story. With a Human Teleport
Unit you can also beam down to planet surfaces and fight on foot in first person: factories, caves, war mechs
and Kryll incursions.

> **We don't hide where this comes from.** The original *Elite* is our guide. Alite was built on its logic and design,
> followed as faithfully as we could, and then enriched with new ships, missions, docks, a story and remastered
> graphics. See [Credits and respect](#credits-and-respect) below.
>
> Alite is an independent fan project. It is not affiliated with or endorsed by Ian Bell, David Braben,
> Acornsoft, Firebird or Frontier Developments. It contains none of the original game's binary data: all ship designs,
> fonts and artwork are original to this project (the ground-mode 3D models are CC0 work by Quaternius).

## Download and play
| Windows (64-bit) | Linux (64-bit) |
|---|---|
| **[⬇ Download Alite for Windows](https://github.com/plazmobapps-design/alite/releases/latest/download/Alite-win-x64.zip)** | **[⬇ Download Alite for Linux](https://github.com/plazmobapps-design/alite/releases/latest/download/Alite-linux-x64.zip)** |
| Unzip anywhere, then double-click `Alite.exe`. | Unzip, then run `sh run.sh`. |

Nothing else to install: everything the game needs is inside the zip. The Windows build isn't code-signed, so the
first time Windows may say "Windows protected your PC". Click **More info**, then **Run anyway**.
All versions are on the [Releases page](https://github.com/plazmobapps-design/alite/releases).

## Screenshots
| | |
|---|---|
| ![A ringed planet seen just after launch](docs/screenshots/ringed-planet.png) | ![Combat with a pirate Bison](docs/screenshots/combat.png) |
| ![An incoming hail near a planet](docs/screenshots/hail.png) | ![Haggling in the Nomad Bazaar](docs/screenshots/bazaar.png) |
| ![Talking to an alien bartender in the cantina](docs/screenshots/cantina.png) | ![Dice with the hermit in a Hollow Rock cave](docs/screenshots/hermit-dice.png) |
| ![The hyperspace tunnel](docs/screenshots/hyperspace.png) | ![A ring race](docs/screenshots/ring-race.png) |
| ![On foot: four war mechs on an outpost world](docs/screenshots/ground-mechs.png) | ![On foot: a Kryll incursion over the outpost](docs/screenshots/ground-kryll.png) |

## Features
- **59 original ship and station classes**, all built procedurally in code (`src/ShipBlueprintLoader.cs`), from the
  player's **Drifter Mk III** to the alien **Kryll**. No external game data is loaded.
- **Built-in 8x8 pixel font** (`src/AliteFont.cs`), editable as ASCII art.
- **Full 8-galaxy procedural universe** (2,048 star systems).
- **17-commodity market (`QQ23`) & 14-item equipment bay (`PRXS`)** with tech-level availability and Front/Rear/Left/Right laser mounts.
- **3D spaceflight & combat**: 4 cockpit views, station docking (manual or Docking Computer), missiles + E.C.M., sun fuel scooping, cargo canister scooping, Police Marshals, pirates, and Kryll witchspace ambushes.
- **Real-time SID-style software synthesizer**: laser/explosion/ECM/hyperspace SFX, Title Theme, and *The Blue Danube* during auto-docking.
- **Mission sites**: mission encounters wait out in the target system instead of at the hyperspace exit. Kill, scan, salvage and convoy jobs sit 10-30 km off the station lane; delivery ambushes sit on the lane. Each waiting site is a pink diamond in the front view (edge arrow when off-screen), an `M` blip on the scanner rim and a pink `MSN` compass. It wakes within 6 km, and the in-system jump drive drops out ~4.5 km short of it. Unfinished encounters are re-marked when you launch in that system.
- **Ten mechanic contracts** on top of the classic jobs, each with its own WebForgeNeo art (`Assets/Missions/mission_<type>[_2].jpg`, regenerate with `python tools/gen_mission_art.py`):
  - **Signal Trace**: the site starts as a wide search circle. Slow below 120 m/s for a bearing, move 2 km, take another, then scan the source.
  - **Runner Bounty**: the target spools a hyperdrive when pressed. If it escapes, its wake leads to the next system on its trail.
  - **Escort** (formerly Convoy Shepherd): meet a slow freighter 12 km out on the station lane and protect it through **1-3 raider waves** (the briefing says how many) until it reaches safe space 2.6 km from the station. About half of each wave makes real gun runs on the freighter and the rest come for you; a raider you shoot turns on you. The freighter slows to 60 m/s while under attack, and the HUD shows the wave number and the freighter's hull %. Pay rises with the number of waves.
  - **Mining Claim**: a field of 7 asteroids. Shoot them apart (rocks split into boulders, then ore fragments) and fly through the fragments, which go straight into an ore hopper with no fuel scoops or hold space needed. The quota is 5-9 tonnes. Claim jumpers attack when you are half full.
  - **Debris Field Run**: a flight recorder sits in the middle of about 34 slowly tumbling rocks. Every hit costs shields, so fly in slowly and scoop it. Wreck pickers show up at higher standing.
  - **Take Alive**: knock the fugitive below 30% hull and it surrenders. A killing laser shot also makes it surrender instead, but only once. Stop shooting, come within 260 m below 90 m/s to lock the tow, and haul it to the station. Kill the prisoner and the contract fails. It may have a bodyguard.
  - **Which One? (decoy bounty)**: three identical ships, and only one is the wanted pilot. Scan them within 550 m: decoys show as CLEARED CIVILIAN, and the real one is revealed and fights. Killing a decoy is a crime (+25 legal) and doesn't count, though killing the real one unscanned still pays.
  - **Tail the Courier**: stay 1.5-5.5 km behind it for about 9 km. Too close for 3 s and it spots you; too far for 8 s and you lose it. At the meeting GalCop Intel calls: **report** it (normal fee and legal relief) or **blackmail** them yourself (1.8x pay, a crime, and their contact attacks you).
  - **Double-Cross (sealed cargo)**: a broker meets you on the station lane and offers 1.7x your fee for the cargo. **Sell**: you are paid now, the delivery is gone, and enforcer squads wait for you at your next 2 system arrivals. **Refuse**: the broker and two guards open fire, and the delivery continues when you dock.
  - **Ring Race**: a winding course of 9-13 checkpoint rings starts 2.2 km ahead when you arrive. The clock starts at ring 1. Fly through every ring in order before the time runs out: the next ring pulses yellow, an edge arrow points to it, and the race clock sits at the bottom of the view. Missing a ring means turning back for it, and running out of time resets the course so you can try again. Rings shrink at higher standing, and the time limit is looser on Easy. Finishing within 80% of the limit is a gold time worth +30%. Art: `mission_race[_2].jpg`.
  - **Rock Ambush**: cloaked ambushers hide in a rock field, invisible to the scanner, and decloak inside 1 km.
  - **Pirate Toll**: stop dead to pay (-40% fee) or refuse and fight (+30% if you wipe them out).
  - **Customs Run**: Marshal pickets sweep scan cones. Fly slow and stay out of their noses, or get busted (half pay, legal record).
  - **Beacon Chain**: each scanned beacon reveals the next waypoint; the last one is guarded.
  - **Salvage Tow**: lock a tow below 90 m/s. Speed is capped at 180 and the jump drive is offline until you reach the station.
  - **Recon Survey**: hold the target in the forward view at 1.2-4 km for 12 s. Within 900 m you're spotted, and killing it fails the job.
  - **Outpost Defence**: protect a mining outpost through successive raider waves.
- **Special docks**: about half the systems (never Labe) also have a non-GalCop place to dock, shown as a teal `P` on the scanner, a marker in the view, and under SPECIAL DOCK on the F7 data screen. Fly within ~9 km to reveal it, then hold below 80 m/s close in and the docking clamps pull you in. Inside you get an interior screen (art in `Assets/Interiors`, regenerate with `python tools/gen_interior_art.py`) instead of the bar:
  - **Hollow Rock cave**: *Hermit's Bones* dice (hold, re-roll once, beat the hermit), cheap ore, no-questions contraband fencing, half-price ice fuel, and tips about other special docks.
  - **Noble Palace**: a *Royal Audience* where you read the noble's mood and answer to match (moods shift), tribute pardons, and luxury sales at +50%.
  - **Abandoned Hulk**: a *Salvage Crawl* through the decks with an oxygen budget (run out and you lose the loot), safe airlock salvage, and the captain's log.
  - **Nomad Bazaar**: *haggling* over rare lots (each merchant has a hidden floor and limited patience), fortunes, and sell-everything.
  - **Warden Hive** (only after the Bridge ending, in about a third of lawless systems): free witchspace refuelling, alien-item trading, Warden lore, and *Resonance*, where the hive sings a growing sequence of four glyph-tones and you sing it back. Six verses earns credits and alien items.
  - Launching puts you just outside the special dock. Activity cooldowns are counted in jumps and saved.
  - Each kind has its own station hull: **Hermit's Hollow** (a big cratered rock), **Palace Crown** (ivory-and-gold spire), **Derelict Hauler** (rusted freighter with a sheared bow) and **Caravan Bazaar** (saffron market drum with a lantern belt).
- **Kryll Hive** station (green honeycomb hull): in Main Story Act VI the Seed Spire grows out of a hostile **Reaper Hive** that launches fresh Krylling drones every ~22 s while you scan. After the Bridge ending, peaceful **Warden Hives** become dockable.
- **Glow mist**: Kryll, Kryllings, Kryll Hives and the Seed Spire sit inside a drifting, swirling green haze (a volumetric noise shader). It dims as they lose hull and flares when hit, and a destroyed Kryll leaves a spreading cloud that lingers for about 14 s. `SpawnMistCloud` puts a cloud of any colour anywhere. Not drawn in Wireframe style.
- **Damage smoke and explosions**: ships below about 55% hull trail glowing red smoke that thickens (with sparks) as they near death. Kills are layered: a white-hot flash, a rolling fireball with delayed secondary blasts, spark streaks, two shockwaves and smoke that cools from red to soot. Close kills shake the cockpit. Kryll burn green, and rocks burst into dust.
- **Docking bay interior**: flying into the slot, you see a lit docking tunnel instead of seeing through the station: hazard-striped entry rim, ribs and guide lights sliding past, and the hangar ahead with ceiling light banks and parked ships. The docking run eases to a stop in the hangar instead of carrying you through the hull.
- **Docking computer** now works from any side of the station. If the straight line would cross the hull, it swings around the station on a safe arc, lines up on the slot axis, and flies straight in. It's tested from 8 starting positions (front, behind, sides, above, below).
- **Death sequence**: when your ship is destroyed, the camera swings out to a chase view and you watch the Drifter blow apart: a flash, chained fireballs, tumbling hull plates and smoke. Then "YOUR SHIP HAS BEEN DESTROYED" appears with your rank, and the screen fades to black before the title. An escape pod still saves you instantly.
- **Witchspace misjumps** (4% of normal hyperspace jumps; galactic jumps never misjump): late in the tunnel it glitches green and the alarm sounds, then you drop out into witchspace. That's a green void full of drifting gas, with no planet, sun or station, and Kryll attack.
  - Kryll kills drop **Alien Items** canisters (2 per Kryll in witchspace, 1 per Krylling) to scoop and sell.
  - Clearing the ambush pays a GalCop bonus (500 Cr at full standing, scaled like mission pay) and arms a free **emergency jump [H]** to the system you were heading for. It never misjumps again.
  - After the **Bridge** ending, Kryll Wardens usually meet you there instead: they talk, may gift alien items, and show you the way out.
  - Misjumps survived appear under JUMPS on the status screen.
- **Difficulty (Easy / Normal / Hard)**: choose it on the title screen for a new commander, or change it on the SETTINGS screen while docked (never in flight). It is saved with each commander; saves from before this feature load as Easy.
  - **Easy** is the original balance.
  - **Normal**: 2.25x damage taken (+3.5 per enemy hit), shields and energy recharge at 52% and pause for 2.75 s after each hit, enemies aim better and fire faster, +25% enemy hull, more missiles and encounters. Rewards +25%.
  - **Hard**: 3.5x damage taken (+6 per hit), recharge at 30% with a 4.5 s pause, deadly aim and rapid fire, +55% enemy hull, twice the missiles, frequent raids. Rewards +60%.
  - Balance probe: `Alite --balance` prints how long a pilot who doesn't move or shoot survives. Against two pirates that's roughly 50 s on Normal, 18 s on Hard, and indefinitely on Easy.
  - Rewards cover contracts, story pay, bounties and the witchspace bonus.
- **Settings screen** (the **SET** tab in the top bar, or SETTINGS on the title menu): difficulty, spaceship models (Remastered / Classic / Wireframe: classic vector hulls, even with shaded space), graphics and shaders (Realistic / Vibrant / Wireframe = no shaders), CRT scanlines and sound. Use the mouse, or Up/Down plus Left/Right; Esc goes back. Choices are saved in `settings.json`.
- **In-system jump (J)**: the drive spools for about a second (J again cancels; a ship closing within 1.6 km aborts it), then the ship rides a short warp tunnel and drops out with a flash. There is no instant "zoom". A small chance of **interdiction** (about 3% in safe systems up to about 8% in anarchies, never twice within 5 jumps): raiders rip you out part-way with a red flash and a hull jolt, then attack from close range, which also mass-locks the drive until you deal with them.
- **Conversations**: press **T** at the bar (or click TALK) to talk to the keeper. Choose replies with **1-6** or the mouse; **Esc** ends the talk.
  - Each of the 9 personalities (veteran, gossip, paranoid lookout, philosopher, retired pirate, ex-navy, merchant, romantic, Kryll Warden) has its own voice, a special topic and a secret.
  - Keepers remember you: visits, drinks bought (one per visit builds rapport), and what you told them. Two drinks over two visits unlock their secret.
  - Favours carry into flight: the pirate's **old code** (2 uses), the paranoid's **transponder scrambler** (40 CR, 1 use) and the navy officer's **patrol captain's name** (1 use).
  - **Just chat** for pure fun: 50 jokes, 50 wild rumours and 50 fake GALNET headlines. Each keeper tells one joke, one rumour and one headline per visit; jump somewhere and come back for new ones, plus small talk in each keeper's voice. Traders in flight share gossip too, and you can try telling a pirate a joke (one in five laughs and leaves).
  - Main Story **Act I** opens as a scene with Dr. Mara Vance instead of a plain accept button.
- **Space hails**: pirates, GalCop patrols and traders hail you on arrival. Answer with **1-5** within 20 s (view keys are disabled while the channel is open). Hostile callers hold fire until you answer; silence or shooting at them starts the fight.
  - **Pirate**: jettison half your cargo, pay a toll, use the old code, bluff (better odds with more kills), or fight.
  - **GalCop**: pay the fine (clears your record), spoof the transponder, name-drop the captain, bribe (fails sometimes, +5 record), or run. Fugitives get no fine option.
  - **Trader**: swap news, buy 2 LY of fuel, rob them (piracy, +5 record), or wish them well.
- **Shield Enhancer** (equipment, 4000 Cr, tech level 6+): an energy shield enhancer that cuts all incoming damage by 30%. It stacks with the Station Zero Alloy perk and with the difficulty damage setting. It is listed on the status screen as SHIELD ENHANCER (-30% DAMAGE).
- **Distress calls** (random encounter, about 1 in 6 outside witchspace): a trader 3.5-4.5 km out is under attack by 1-3 pirates (up to 3 in lawless systems) and hails you with a MAYDAY. Kill every raider while it is still alive and it pays a reward (scaled by standing and difficulty), plus kill points and a little legal relief. If it dies, the raiders come for you. The pirates really shoot the trader, which is shown as `MAYDAY <SHIP>`.
- **Main Story set pieces**: **Act III, "The Warden's Trial"**, is a ring race of 11 rings. An Omega Condor and an Omega Wraith drop in behind you when the clock starts, and finishing in time earns the Warden's handshake. **Act V** is an escort: you bring the defector Kaelen's Bison into the station's safe space through 3 Omega waves, and the last wave brings the Union Corvette "Omega Inquisitor", which goes for the Bison while its Wraith comes for you. If the Bison dies the act fails, and you can take it again from a Cantina.
- **Scanner sounds**: close-range scans pulse while they build, faster and higher-pitched as the lock firms up, and end with a signature sound. There are three voices: **ships** get a sonar ping and a two-bell confirm; **Kryll and alien life** (Kryll, the Seed Spire, the Monolith, the Leviathan) get a warbling two-voice answer with a breathy hiss and an eerie falling chord; **structures and objects** (probes, beacons, wrecks, derelict stations, canisters) get square-wave data chirps and a rising arpeggio. A jammed story scan adds static. `--audio-demo` renders all three after the Blue Danube, from about 38.6 s.
- **Mission distances**: the Main Story moves further out with every act. Act I is 1 hyperspace jump from where you take it, Act II is 2 jumps, and so on up to Act VI at 6 jumps. The finale, Act VII, is in the **next galaxy**: accepting it fits a free Galactic Hyperdrive, and the target is one jump past the arrival point. Side-arc chapters go 1, 2, then 3 jumps out. Contracts are 1-3 jumps away; each extra jump adds 35% pay and more time on courier and medical timers. Offers show the jump count (`2 JUMPS | 11.3 LY`), and every hop is at most 7 LY, so you may need fuel on the way.
- **Mission rewards scale with standing**: a Rookie earns 1/3 of the old rates, rising to full pay at Legend (Established 45%, Seasoned 60%, Veteran 80%). This applies to every contract, story act, side arc and classic mission.
- **Commander Save/Load** in JSON (`saves\`). Every dock (GalCop station or special dock) also **autosaves** to `saves\<name>_autosave.json`, apart from your manual save, after mission payouts. It shows in the F9 load list as `<NAME>_AUTOSAVE`.
- **Ground expeditions (first person)**: buy a **Human Teleport Unit** (equipment, 3000 Cr, tech level 7+). Rocky planets have one **surface site** each (about half the systems; gas giants have none, and Planet Data lists it under SURFACE SITE). In flight the site is a green beacon on the planet with its distance. Come within 4.5 km and press **[Z]** to beam down. You land on the teleport pad in first person with a laser rifle, and you have **10 minutes**:
  - Each site is a mountain-ringed basin whose look follows the planet: earth-like, desert dunes, ice with snow, volcanic with lava cracks, or a hazy exotic world with crystals. Rocks, ruins and wrecks are scattered across it.
  - Relic caches (3-5, each ringed by ruined pillars, with a gold light beam) pay 90-240 Cr each. A site's relics come back 5 jumps after you take them.
  - **Factory and cave**: every site also has an abandoned automated **factory** (a big hall near the pad, door lamps lit) and a **cave** in the basin wall. Stand at the door and press **[E]** to go in, and press [E] at the lit exit to come back out.
    - The factory is a set of halls and corridors with machines, conveyors, vats and lamps. It is guarded by sentry turrets, raider squads, drones and a heavy trooper. The **Brute mech** holds the **reactor core** (400-600 Cr).
    - The cave is a winding tunnel network lit by glowing crystals. It is home to swarmer nests, acid spitters, cloaked stalkers and crawlers. The **crystal heart** at the far end pays 300-450 Cr.
    - Indoors there is no sun: a helmet flashlight, the interior lamps and crystals are the only light.
  - **Enemies** (12 types):
    - **Drones** fire red bolts and **crawlers** charge into melee.
    - **Sentry turrets** fire four-shot bursts.
    - **Spitters** lob acid that splashes, and **swarmers** come in fast packs of small biters.
    - **Stalkers** are nearly invisible until they strike or get hit.
    - The **Brute mech** fires homing rockets and stomps when you get close.
    - **Humanoid troopers**: **raiders** fire tracer bursts and strafe; **snipers** keep their distance and paint you with a red laser sight for 1.6 s before a heavy shot; **heavies** carry armour, a shotgun up close and a grenade launcher at range.
    - **Kryll incursion**: on most expeditions (more on Hard and in anarchies), 1-2.5 minutes in, a **Kryll** tears out of witchspace. It is an octagonal mothership hovering high above the basin. It circles you, fires green pulse bursts that splash, and launches **kryllings** (darting drones that ram you) every 9 s, up to 4. Destroy it (300 Cr bounty) and its kryllings fall silent, and it drops a **Kryll artefact** worth 500 Cr.
    - Every kill pays a bounty, and reinforcements arrive outside every 60 s (45 s on Hard).
  - **Weapons** (keys **1-4**, **mouse wheel** or **Q** to cycle):
    - **Laser rifle**: unlimited, but it overheats after about 3 s of fire.
    - **Scatter gun**: 9 pellets, deadly up close, 16 shells to start (max 40).
    - **Plasma launcher**: slow green bolts with a 5 m blast, 6 cells (max 16).
    - **Rail gun**: a slug that pierces every body in line, 4 slugs (max 10).
    - Ammo crates lie around the basin and inside, enemies drop ammo cells, big ones drop **med kits** (+45 health). An empty weapon falls back to the rifle.
  - Health recovers slowly after 5 s without damage.
  - Press [Z] on the pad (it has a cyan uplink beam) to beam up with the haul. When the clock runs out you are recalled automatically and keep the haul. If you go down, the emergency recall loses the haul and charges a 50 Cr medical fee. **ESC** or **P** pauses, and **Q** in the pause menu aborts without the haul.
  - Controls on foot: **WASD** move, **mouse** look (or arrows / PgUp / PgDn), **left click / Ctrl** fire, **1-4 / wheel / Q** weapon, **E** use doors, **Shift** sprint, **Space** jump.
  - Difficulty scales enemy damage, toughness and payouts. The ship waits safely in orbit while you are down.
  - **Graphics**:
    - **Lighting**: per-pixel GLSL lighting (sun, sky/ground ambient, rim light, eight point lights for muzzle flashes, blasts, bolts, relics, lamps, crystals and the pad, plus a helmet flashlight spot indoors).
    - **Real-time sun shadows**: a 2048² shadow map covers 150 m around you, following you as you move. Troopers, creatures, the Kryll, trees, rocks, ruins, the factory and mission props all cast soft (filtered) shadows on the ground, on each other and on your gun. Farther out the baked shadows take over.
    - **Materials**: tiling texture sets generated at load time, each with a normal map and roughness. The ground gets a set per biome: grass and soil with pebbles, wind-rippled sand, snow crust, cracked basalt, or spongy alien moss. There is also layered rock with fractures (cliffs, boulders, cave walls), riveted metal plates (the factory inside and out, wrecks, the pad) and bark. They tint the biome's own colours rather than replace them, and fade out with distance so they don't visibly repeat.
    - **Rigged enemy models**: animated glTF models with their own normal, roughness/metal and glow maps, posed every frame (walk, run, attack, flinch, power-down). The crawler is a four-legged bladed walker, the brute mech a towering trilobite walker, and the drone a hovering eye. A new **war mech** comes in four looks (George, Leela, Mike, Stan): it plods in, fires three-shot laser bursts and punches up close. Models from Quaternius' Sci-Fi Essentials Kit and Animated Mech Pack (CC0). If the files are missing, the procedural models stand in.
    - **Weapon models**: the guns in your hands are textured sci-fi models from the same kit. The laser is a rifle with a sight, the scatter gun a pump shotgun with glowing shell lights, the plasma launcher a chunky cut-down rifle frame with a glowing glass plasma cell and a ringed emitter and the rail gun a scoped long rifle. Their glow strips show the laser's heat, the plasma charge and whether the gun is loaded.
    - **Interiors**: factory panels with seams and hazard stripes, cave rock with displaced walls, triplanar detail and bump, stalactites, glowing crystals and fungus, dark fog.
    - **Terrain**: a smooth heightfield with soft shadows baked from the terrain and from every rock, ruin and tree, plus ambient occlusion and close-up bump detail.
    - **Sky**: procedural, with clouds, a sun halo, stars on thin-atmosphere worlds, and a moon or a ringed gas giant hanging overhead.
    - **Vegetation**: swaying grass and per-biome flora: pines and broadleaf trees, saguaro cacti, snow pines and ice spires, charred trees and steam vents, glowing giant mushrooms and tendrils.
    - **Lakes**: water, lava (burns), acid (burns) or a walkable frozen lake.
    - **Models**: drones (spinning rotors), crawlers, spitters and stalkers on animated legs, a walking Brute mech, jointed troopers (separate pelvis, armoured torso, helmeted head, arms, legs, boots and a per-type weapon: assault rifle, long rifle with scope, rotary cannon) posed by a skeleton: they turn and aim at you, walk with planted feet, kneel to aim (snipers), kick back with a muzzle flash when firing, flinch when hit and crumple backward when killed, the Kryll saucer and kryllings, turrets, pickups, the factory building and cave arch. All four weapons are modelled in first person with arms; the rifle coil glows from cyan to orange as it heats up, and weapons dip out and back in when you switch.
    - **Post-processing**: bloom, grading, vignette, film grain, and colour fringing when you're hit.
    - **Dev tool**: `ElitePC --surface-shots` renders every biome, the factory and cave inside and out, a Kryll, a line-up of enemies and the ground-mission props to `surface_*.png`.
  - **Ground missions** (an objective panel top-left lists the jobs; cyan markers and radar blips show where they are, and a marker over the factory or cave door says when the job is inside):
    - **Retrieve**: pick up a secure case and beam it up from the pad. If you go down or abort, it is lost.
    - **Rescue**: kneeling captives in orange coveralls. Press **[E]** next to one and it is teleported to your ship at once, so freed captives count even if you have to be recalled.
    - **Eliminate**: a named commander in red-trimmed heavy armour (about 3x the toughness), with bodyguards.
    - **Sabotage**: press **[E]** at each marked point to arm a charge; the charges blink red and blow when you leave. Survey beacons work the same way.
    - **Bug hunt**: a Kryll is guaranteed to arrive 25-45 s in; destroy it.
    - **Purge**: kill a set number of hostiles in one trip.
    - **Six new contracts** in the Cantina, all on rocky worlds: **Ground Raid** (retrieve), **Hostage Rescue**, **Ground Hit** (a named warlord), **Bug Hunt** (Seasoned+), **Sabotage** (plant charges in a factory) and **Clear the Site** (purge). They pay well, and accepting one fits a free **Human Teleport Unit** if you have none. Fly to the target world, follow the site arrow, press [Z], do the job, beam up, then dock there to get paid.
    - **Existing missions with a ground leg**: about half of **Salvage** (cockpit voice recorder in the wreck field), **Search & Rescue** (survivors held on the ground), **Pirate Nest** (the gang's warlord in a factory), **Prospecting** (survey beacons in the caves) and **Wet Work** (the target's fixer) contracts add one, for extra pay. Story chapters too, when the target is a rocky world: **Act II** (the Persephone flight log, in the caves), **Act IV** (charges in Omega's warhead lab), **Act VI** (a Reaper mothership), **Station Zero III** (two cryo sleepers), **Crimson Vault II** (the vault keycards), **Leviathan II** (the rift hunters' chief) and the classic **Kryll Plans** (a cipher key). Both parts must be done before the mission can be turned in; the HUD switches to `TELEPORT DOWN [Z]` or `GROUND OP @ <SYSTEM>` when only the ground part is left.
    - A mission world without a natural surface site gets a landing beacon while the job is open. Test saves `45`-`50_ground_*_here.json` start docked at the job's world.
- **Distress calls** (random encounter, about 1 in 6 outside witchspace): a trader 3.5-4.5 km out is under attack by 1-3 pirates (up to 3 in lawless systems) and hails you with a MAYDAY. Kill every raider while it is still alive and it pays a reward (scaled by standing and difficulty), plus kill points and a little legal relief. If it dies, the raiders come for you. The pirates really shoot the trader, which is shown as `MAYDAY <SHIP>`.
- **Main Story set pieces**: **Act III, "The Warden's Trial"**, is a ring race of 11 rings. An Omega Vulture and an Omega Wraith drop in behind you when the clock starts, and finishing in time earns the Warden's handshake. **Act V** is an escort: you bring the defector Kaelen's Bison into the station's safe space through 3 Omega waves, and the last wave brings the Union Corvette "Omega Inquisitor", which goes for the Bison while its Wraith comes for you. If the Bison dies the act fails, and you can take it again from a Cantina.
- **Scanner sounds**: close-range scans pulse while they build, faster and higher-pitched as the lock firms up, and end with a signature sound. There are three voices: **ships** get a sonar ping and a two-bell confirm; **Kryll and alien life** (Kryll, the Seed Spire, the Monolith, the Leviathan) get a warbling two-voice answer with a breathy hiss and an eerie falling chord; **structures and objects** (probes, beacons, wrecks, derelict stations, canisters) get square-wave data chirps and a rising arpeggio. A jammed story scan adds static. `--audio-demo` renders all three after the Blue Danube, from about 38.6 s.
- **Mission distances**: the Main Story moves further out with every act. Act I is 1 hyperspace jump from where you take it, Act II is 2 jumps, and so on up to Act VI at 6 jumps. The finale, Act VII, is in the **next galaxy**: accepting it fits a free Galactic Hyperdrive, and the target is one jump past the arrival point. Side-arc chapters go 1, 2, then 3 jumps out. Contracts are 1-3 jumps away; each extra jump adds 35% pay and more time on courier and medical timers. Offers show the jump count (`2 JUMPS | 11.3 LY`), and every hop is at most 7 LY, so you may need fuel on the way.
- **Mission rewards scale with standing**: a Rookie earns 1/3 of the old rates, rising to full pay at Legend (Established 45%, Seasoned 60%, Veteran 80%). This applies to every contract, story act, side arc and classic mission.
- **Commander Save/Load** in JSON (`saves\`). Every dock (GalCop station or special dock) also **autosaves** to `saves\<name>_autosave.json`, apart from your manual save, after mission payouts. It shows in the F9 load list as `<NAME>_AUTOSAVE`.

## Build & Run
```powershell
dotnet build Alite.csproj -c Release
dotnet run --project Alite.csproj -c Release
```

### Distribution build
Run `.\publish.ps1` to build a ready-to-copy release:

| Command | Output | Start with |
|---|---|---|
| `.\publish.ps1` | `Distro\` (Windows x64) | `Alite.exe` |
| `.\publish.ps1 -Platform linux` | `Distro-linux\` (Linux x64) | `sh run.sh` |
| `.\publish.ps1 -Platform all` | both | |

Each contains the game, its DLLs (including the native raylib library) and all assets. The story saves are left out; the game creates `saves/` on the first save. A fresh distro has no `settings.json`, so it starts with the remastered ship models and realistic space (toggle ship models with **I** and the space style with **O** in flight).

.NET is **not** bundled: players need the [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) installed. On Linux they also need a desktop with OpenGL 3.3 drivers and working sound. Files copied from Windows lose the executable bit, which is why `run.sh` is there: `sh run.sh` works either way (or `chmod +x Alite run.sh` once). The Linux build has not been tested on a Linux machine yet.

## Verification
```powershell
dotnet run --project Alite.csproj -c Release -- --verify
dotnet run --project Alite.csproj -c Release -- --smoke-test
dotnet run --project Alite.csproj -c Release -- --audio-demo audio_demo.wav
```
`--audio-demo` renders every sound effect, the engine hum, the hyperspace countdown and both music tracks to a stereo WAV you can listen to.

The game builds as a windowed Windows app (`WinExe`) with its own icon (`Assets/icon.ico`), so double-clicking `Alite.exe` opens only the game window, without a command prompt. Command-line modes (`--verify`, `--smoke-test`, `--audio-demo`) still print to the terminal that launched them.

**Ship models:** press **I** to switch between **Remastered** (high-detail hulls with bevelled armour plates, recessed panels, engine nacelles, cockpit canopies and gun barrels; asteroids become lumpy cratered rocks; generated from the base hulls) and **Classic** (the low-poly base hulls). The Wireframe style (O) always uses Classic. Both choices are remembered in `settings.json` next to the exe. `--ship-compare [path] [ShipType...]` renders Classic vs Remastered side by side.

`--ship-sheet [path] [ShipType]` renders the ship designs (front and rear views, with engine nozzles and exhaust colours) to a PNG contact sheet, or close-ups of one ship (e.g. `CobraMk3` for the Drifter Mk III; enum names are still the legacy ones). `--dump-ship ShipType` prints a hull's vertices, edges and face polygons with planarity errors.

## Controls
- **W / S** or **Up / Down**: Pitch dive / climb
- **A / D** or **Left / Right**: Roll left / right
- **Space / Shift** or **Mouse Wheel**: Throttle up / down
- **Ctrl / F / Left-Click (with Mouse Steer)**: Fire laser
- **1 / 2 / 3 / 4**: Front / Rear / Left / Right view
- **V / O**: Toggle mouse steering / Cycle graphics style (Realistic Cinematic -> Vibrant Sci-Fi -> Classic Wireframe)
- **T / M / U**: Target / Fire / Unarm missile
- **E**: Activate E.C.M.
- **Tab**: Energy bomb
- **C**: Docking computer (inside station safe zone)
- **J**: In-system fast jump
- **H / G**: Hyperspace / Galactic hyperspace — 3-second countdown while you keep flying; press again to abort (fuel / drive only used when the jump engages)
- **F1 – F9**: Launch/Space, Market, Equip, 33-Ship Viewer, Galactic Chart, Short-Range Chart, Planet Data, Status, Cargo & Save
- **F10 / F11 / F12**: Mute audio / Toggle CRT scanlines / Help overlay (all also on the **SET** settings screen)
- **Alt+Enter**: Fullscreen / window. The game opens in a maximized window that fills your screen (title bar and taskbar stay visible). **SETTINGS > DISPLAY MODE** picks **WINDOW**, **BORDERLESS** (a borderless window over the whole screen) or **FULLSCREEN** (real fullscreen at your screen's native resolution); Alt+Enter switches between window and fullscreen. The game remembers your choice.
- **P**: Pause
- **Z**: Teleport down when a surface site is locked (Human Teleport Unit); on the ground, beam up from the pad
- **On foot**: WASD move, mouse look, left click fire, 1-4 / wheel weapons, E use, Shift sprint, Space jump, Z beam up, Esc or P pause

## License
- **Code**: GNU General Public License v3.0 or later (GPL-3.0-or-later), see [`LICENSE`](LICENSE). You may use,
  study, share and change it, but anything you distribute that is based on it must also be released under the GPL,
  with its source code.
- **Artwork** in `Assets/` (AI-generated images, icons): CC BY-NC 4.0, see [`ASSETS-LICENSE.md`](ASSETS-LICENSE.md).
- **3D models** in `Assets/Models/` (ground-mode enemies, war mechs and weapons) are CC0 1.0 by Quaternius, see [`Assets/Models/CREDITS.md`](Assets/Models/CREDITS.md).
- *The Blue Danube* (Johann Strauss II, 1866) is in the public domain; the in-game rendition is synthesised by this project.

## Credits and respect
- **Elite** (1984) was created by **Ian Bell and David Braben** and first published by Acornsoft. The Commodore 64
  version was published by Firebird. *Elite* is a trademark of Frontier Developments plc. Alite would not exist without their work,
  and we thank them for a game that has inspired players and programmers for forty years.
- **Mark Moxon's** fully documented disassembly of the original source code (https://elite.bbcelite.com) was our
  reference for understanding how the original game works.
- **Oolite** showed how a respectful, open source tribute can live alongside the original.
- The procedural galaxy still uses the original seed logic, so the map has the same shape. Alite has its own name
  table, so the systems have new names that echo the old ones (Lave is now Labe, Diso is Disa, Leesti is Liesty).
  The planet descriptions still use the classic sentence patterns.

## Takedown pledge
This is a free, non-profit project made out of respect for the original. **If the creators or rights holders of *Elite*
(or anyone whose work is concerned) feel that Alite causes them any problem, we will change it or take it down
immediately, no questions asked.** Please open an issue on this repository or contact the maintainers, and we will act on it right away.
