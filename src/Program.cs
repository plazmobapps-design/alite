using System.Numerics;
using Raylib_cs;

namespace Alite;

public static class Program
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    /// <summary>
    /// The game is built as a windowed app (no console). For command-line modes, attach to the console of the
    /// terminal that launched us so --verify / --smoke-test output is still visible, unless output is redirected.
    /// </summary>
    private static void AttachParentConsoleForCli()
    {
        if (!OperatingSystem.IsWindows()) return;
        if (GetStdHandle(-11) != IntPtr.Zero) return; // stdout already redirected to a file/pipe
        if (!AttachConsole(-1)) return;               // launched from Explorer: nothing to attach to
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
        Console.SetError(new StreamWriter(Console.OpenStandardError()) { AutoFlush = true });
        Console.WriteLine();
    }

    public static int Main(string[] args)
    {
        if (args.Length > 0) AttachParentConsoleForCli();
        string baseDir = AppContext.BaseDirectory;
        string shipsPath = Path.Combine(baseDir, "Assets", "ships");   // only its folder (Assets) is used now: the fleet is built in code
        string savesDir = Path.Combine(baseDir, "saves");

        if (args.Contains("--surface-shots"))
            return RenderSurfaceShots();

        if (args.Contains("--create-mission-saves"))
        {
            int flagIdx = Array.IndexOf(args, "--create-mission-saves");
            string outDir = (flagIdx + 1 < args.Length && !args[flagIdx + 1].StartsWith('-'))
                ? args[flagIdx + 1]
                : savesDir;
            return GenerateAllMissionTestSaves(outDir);
        }

        if (args.Contains("--balance"))
        {
            // Difficulty probe: seconds a motionless, non-firing Cobra survives (average of 5 runs, capped at 300 s)
            var bps = ShipBlueprintLoader.LoadBuiltIn();
            var lave = GalaxyGenerator.GenerateGalaxy(0)[7];
            var groups = new (string name, ShipType[] ships)[]
            {
                ("1 Gnat", [ShipType.Sidewinder]),
                ("1 Scorpion", [ShipType.Krait]),
                ("1 Hornet", [ShipType.Mamba]),
                ("2 pirates", [ShipType.Sidewinder, ShipType.Krait]),
                ("3 pirates", [ShipType.Sidewinder, ShipType.Krait, ShipType.Mamba]),
                ("1 Kryll", [ShipType.Thargoid]),
            };
            foreach (var (name, ships) in groups)
            {
                var line = $"{name,-14}";
                foreach (var d in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
                {
                    float sum = 0f;
                    for (int r = 0; r < 5; r++) sum += SittingDuckSeconds(bps, lave, d, ships, 300f);
                    line += $"  {DifficultyRules.Label(d)}: {sum / 5f,5:F0}s";
                }
                Console.WriteLine(line);
            }
            return 0;
        }

        if (args.Contains("--verify"))
        {
            return RunVerification(shipsPath, savesDir);
        }

        int demoIdx = Array.IndexOf(args, "--audio-demo");
        if (demoIdx >= 0)
        {
            string outPath = demoIdx + 1 < args.Length ? args[demoIdx + 1] : "audio_demo.wav";
            var st = AudioSynth.RenderDemoWav(outPath);
            Console.WriteLine($"Wrote {Path.GetFullPath(outPath)}  peak={st.Peak:F3} rms={st.Rms:F3} clipped={st.Clipped:P3} nan={st.NaN}");
            return 0;
        }
        int dumpIdx = Array.IndexOf(args, "--dump-ship");
        if (dumpIdx >= 0 && dumpIdx + 1 < args.Length)
        {
            var bps = ShipBlueprintLoader.LoadBuiltIn();
            var bp = bps[Enum.Parse<ShipType>(args[dumpIdx + 1])];
            Console.WriteLine($"{bp.Name}: {bp.Vertices.Length} verts, {bp.Edges.Length} edges, {bp.Faces.Length} faces");
            for (int v = 0; v < bp.Vertices.Length; v++)
                Console.WriteLine($"  v{v}: {bp.Vertices[v].Position} faces {bp.Vertices[v].Face1},{bp.Vertices[v].Face2},{bp.Vertices[v].Face3},{bp.Vertices[v].Face4}");
            for (int e = 0; e < bp.Edges.Length; e++)
                Console.WriteLine($"  e{e}: v{bp.Edges[e].Vertex1}-v{bp.Edges[e].Vertex2} faces {bp.Edges[e].Face1},{bp.Edges[e].Face2}");
            for (int f = 0; f < bp.Faces.Length; f++)
            {
                var n = bp.Faces[f].Normal;
                var nu = n.LengthSquared() > 0 ? Vector3.Normalize(n) : n;
                var poly = bp.FacePolygons[f];
                float d0 = poly.Length > 0 ? Vector3.Dot(nu, bp.Vertices[poly[0]].Position) : 0;
                float err = poly.Length > 0 ? poly.Max(i => MathF.Abs(Vector3.Dot(nu, bp.Vertices[i].Position) - d0)) : 0;
                Console.WriteLine($"  f{f}: n={nu} poly=[{string.Join(",", poly)}] inset=[{string.Join(",", bp.FaceInsetQuads[f])}] planarErr={err:F2}");
            }
            return 0;
        }

        int cmpIdx = Array.IndexOf(args, "--ship-compare");
        if (cmpIdx >= 0)
        {
            var types = args.Skip(cmpIdx + 2).Where(a => !a.StartsWith('-')).Select(Enum.Parse<ShipType>).ToArray();
            return RenderShipCompare(shipsPath, cmpIdx + 1 < args.Length ? args[cmpIdx + 1] : "ship_compare.png", types);
        }

        int sheetIdx = Array.IndexOf(args, "--ship-sheet");
        if (sheetIdx >= 0)
            return RenderShipSheet(shipsPath, sheetIdx + 1 < args.Length ? args[sheetIdx + 1] : "ship_sheet.png",
                sheetIdx + 2 < args.Length ? Enum.Parse<ShipType>(args[sheetIdx + 2]) : null);

        bool smokeTest = args.Contains("--smoke-test");
        return RunGame(shipsPath, savesDir, smokeTest);
    }

    private static int RunVerification(string shipsPath, string savesDir)
    {
        Console.WriteLine("=== ALITE VERIFICATION SUITE ===");

        // 1. Build & validate the built-in fleet (33 core classes + 4 extended stations + 6 extended spacecraft + 11 original designs + 5 special-dock stations = 59 total)
        var blueprints = ShipBlueprintLoader.LoadBuiltIn();
        Assert(blueprints.Count == 59, $"Expected 59 ships & stations, got {blueprints.Count}");
        Assert(blueprints[ShipType.CobraMk3].Name == "Drifter Mk III", "Player hull name mismatch");
        foreach (var (t, b) in blueprints)
        {
            Assert(b.Faces.Length >= 4 && b.Edges.Length >= 6, $"{t} hull is degenerate ({b.Faces.Length} faces, {b.Edges.Length} edges)");
            Assert(b.FacePolygons.All(fp => fp.Length >= 3), $"{t} has a face with fewer than 3 corners");
        }
        Assert(blueprints[ShipType.Viper].DefaultNewbFlags != 0 && blueprints[ShipType.Sidewinder].DefaultNewbFlags != 0, "NPC role flags missing");
        Console.WriteLine($"[PASS] Blueprints loaded: {blueprints.Count} ship & station classes verified.");

        // 2. Build & validate the built-in Alite font (96 glyphs)
        var font = BitmapFont.CreateBuiltIn();
        Assert(font.GlyphCountLoaded == 96, $"Expected 96 glyphs, got {font.GlyphCountLoaded}");
        bool hasPixelInA = false;
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
                if (font.IsPixelSet('A', x, y)) hasPixelInA = true;
        Assert(hasPixelInA, "Glyph 'A' should have lit pixels");
        Console.WriteLine($"[PASS] Alite font built: {font.GlyphCountLoaded} glyphs verified.");

        // 3. Verify Galaxy 0..7 generation & classic Labe neighborhood
        var galaxy0 = GalaxyGenerator.GenerateGalaxy(0);
        Assert(galaxy0.Length == 256, "Galaxy must have 256 systems");
        Assert(galaxy0[0].Name == "TYBEDIED" && galaxy0[0].X == 2 && galaxy0[0].Y == 90,
            $"System 0 expected TYBEDIED (2,90), got {galaxy0[0].Name} ({galaxy0[0].X},{galaxy0[0].Y})");
        var lave = galaxy0[7];
        Assert(lave.Name == "LABE" && lave.X == 20 && lave.Y == 173,
            $"System 7 expected LABE (20,173), got {lave.Name} ({lave.X},{lave.Y})");

        string[] expectedNeighbors = ["LIESTY", "DISA", "ZOONKE", "RYEDKUAT"];
        foreach (var nName in expectedNeighbors)
        {
            var ns = Array.Find(galaxy0, s => s.Name == nName);
            Assert(ns != null, $"Expected neighbor {nName} in Galaxy 0");
            double d = StarSystem.DistanceLightYears(lave, ns!);
            Assert(d > 0.0 && d <= 7.0, $"{nName} should be within 7.0 LY of Labe, got {d:F1}");
        }

        var galaxy1 = GalaxyGenerator.GenerateGalaxy(1);
        Assert(galaxy1[0].Name != galaxy0[0].Name, "Galaxy 1 must differ from Galaxy 0");
        Console.WriteLine($"[PASS] Galaxy 0 verified: #0={galaxy0[0].Name}, #7={lave.Name} (TL={lave.DisplayTechLevel}, {lave.EconomyName}, {lave.GovernmentName}).");

        // 4. Verify Market & Equipment math
        var market = MarketDatabase.GenerateMarket(lave, 0x1A);
        Assert(market.Length == 17, "Expected 17 commodities");
        Assert(MarketDatabase.Equipment.Length == 16, "Expected 16 equipment entries");
        Console.WriteLine($"[PASS] Market & Equipment verified (Labe Food = {MarketDatabase.FormatCredits(market[0].PriceTenths)}, Avail={market[0].Available}t).");

        // 5. Verify Commander Save/Load round-trip (including Male & Female profiles)
        var cmd = CommanderState.CreateDefault("NOVA", CommanderGender.Female);
        cmd.CashTenths = 4250;
        cmd.CargoHold[0] = 5;
        string tmpSave = Path.Combine(savesDir, "_verify_tmp.json");
        cmd.SaveToFile(tmpSave);
        var reloaded = CommanderState.LoadFromFile(tmpSave);
        File.Delete(tmpSave);
        Assert(reloaded.CashTenths == 4250 && reloaded.CargoHold[0] == 5 && reloaded.Name == "NOVA" && reloaded.Gender == CommanderGender.Female,
            "Commander save/load mismatch");
        Console.WriteLine("[PASS] Commander JSON save/load round-trip (Male/Female) verified.");

        // 6. Verify Backface Culling, Face Polygons, UVs & Mount Points across all 33 blueprints
        foreach (var bp in blueprints.Values)
        {
            Assert(bp.BoundingRadius >= 16f, $"{bp.Name} BoundingRadius must be >= 16");
            Assert(bp.FacePolygons.Length == bp.Faces.Length, $"{bp.Name} FacePolygons count mismatch");
            Assert(bp.FaceUVs.Length == bp.Faces.Length, $"{bp.Name} FaceUVs count mismatch");
            for (int f = 0; f < bp.Faces.Length; f++)
            {
                if (bp.Faces[f].Normal.LengthSquared() > 1e-4f)
                {
                    Assert(bp.FacePolygons[f].Length >= 3, $"{bp.Name} face {f} has < 3 polygon vertices");
                    Assert(bp.FaceUVs[f].Length == bp.FacePolygons[f].Length, $"{bp.Name} face {f} UV count mismatch");
                }
            }
        }
        var cobra = blueprints[ShipType.CobraMk3];
        var viper = blueprints[ShipType.Viper];
        Assert(cobra.EngineMounts.Length == 2 && cobra.PortWingtip.HasValue && cobra.StarboardWingtip.HasValue,
            "Drifter Mk III should have twin engine mounts and port/starboard wingtips");
        Assert(viper.EngineMounts.Length == 2 && viper.PortWingtip.HasValue && viper.StarboardWingtip.HasValue,
            "Marshal should have twin engine mounts and port/starboard wingtips");
        ShipType[] allStations =
        [
            ShipType.Coriolis, ShipType.Dodo,
            ShipType.Orbis, ShipType.Ocellus,
            ShipType.HexagonOutpost, ShipType.Bastion
        ];
        foreach (var stType in allStations)
        {
            var stBp = blueprints[stType];
            Assert(stBp.BoundingRadius >= 120f, $"{stBp.Name} BoundingRadius expected >= 120");
            Assert(stBp.FaceInsetQuads[0].Length == 4, $"{stBp.Name} face 0 should have 4-vertex docking slot inset");
            Assert(stBp.EngineMounts.Length == 0, $"{stBp.Name} should have 0 engine mounts");
            bool[] vis = SpaceWorld.ComputeVisibleFaces(stBp, new Vector3(0, 0, -500), Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
            Assert(vis[0], $"{stBp.Name} face 0 (+Z docking slot) should be visible when station is at -500 Z");
            bool anyRearCulled = false;
            for (int f = 1; f < stBp.Faces.Length; f++)
            {
                if (stBp.Faces[f].Normal.Z < -10f && !vis[f]) { anyRearCulled = true; break; }
            }
            Assert(anyRearCulled, $"{stBp.Name} rear face (-Z) should be culled when station is at -500 Z");
        }
        var seenStations = new HashSet<ShipType>();
        foreach (var s in galaxy0) seenStations.Add(SpaceWorld.GetStationTypeForSystem(s));
        Assert(seenStations.Count == allStations.Length, $"Expected all {allStations.Length} station classes in Galaxy 0, got {seenStations.Count}");

        ShipType[] newShips =
        [
            ShipType.EagleMk2, ShipType.Vulture, ShipType.ImperialCourier,
            ShipType.KraitMk2, ShipType.ImperialClipper, ShipType.FederalCorvette,
            ShipType.MuleFreighter, ShipType.WaspInterceptor, ShipType.CorsairGunship, ShipType.Lancer,
            ShipType.MantaLiner, ShipType.OmegaWraith, ShipType.VaultBarge
        ];
        foreach (var nt in newShips)
        {
            var nb = blueprints[nt];
            Assert(nb.Vertices.Length >= 8 && nb.Faces.Length >= 6, $"{nb.Name} mesh too small");
            Assert(nb.EngineMounts.Length >= 2, $"{nb.Name} should have >= 2 engine mounts");
            Assert(nb.PortWingtip.HasValue && nb.StarboardWingtip.HasValue, $"{nb.Name} should have port/starboard wingtips");
            // Strict planarity & convexity validation
            for (int f = 0; f < nb.Faces.Length; f++)
            {
                float d = nb.Faces[f].Normal.Length();
                Assert(d > 0.5f, $"{nb.Name} face {f} has zero normal");
                Vector3 nUnit = nb.Faces[f].Normal / d;
                for (int v = 0; v < nb.Vertices.Length; v++)
                {
                    float proj = Vector3.Dot(nUnit, nb.Vertices[v].Position);
                    Assert(proj <= d + 0.1f, $"{nb.Name} vertex {v} violates convexity on face {f} ({proj:F2} > {d:F2})");
                }
            }
            bool[] visFront = SpaceWorld.ComputeVisibleFaces(nb, new Vector3(0, 0, -400), Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
            Assert(visFront.Any(x => x) && visFront.Any(x => !x), $"{nb.Name} front view culling failed");
        }
        foreach (var st in new[] { ShipType.PersephoneWreck, ShipType.SeedSpire, ShipType.AstralMonolith, ShipType.StarLeviathan })
        {
            var sb = blueprints[st];
            Assert(sb.Faces.Length >= 6 && sb.FacePolygons.All(f => f.Length >= 3), $"{sb.Name} story hull mesh invalid");
            Assert(sb.EngineMounts.Length == 0 && ShipBlueprintLoader.IsEnginelessStoryHull(st), $"{sb.Name} should have no engines");
        }
        // Every convex-built hull (stations, extended + original ships, alloy plate) must be a closed surface:
        // each polygon edge shared by exactly two faces - a missing face leaves edges used only once.
        foreach (var (ct, cb) in blueprints.Where(kv => (int)kv.Key >= (int)ShipType.Orbis || kv.Key == ShipType.AlloyPlate))
        {
            var edgeUse = new Dictionary<(int, int), int>();
            foreach (var poly in cb.FacePolygons)
                for (int k = 0; k < poly.Length; k++)
                {
                    int a = poly[k], b = poly[(k + 1) % poly.Length];
                    var key = a < b ? (a, b) : (b, a);
                    edgeUse[key] = edgeUse.GetValueOrDefault(key) + 1;
                }
            var open = edgeUse.Where(kv => kv.Value != 2).Select(kv => kv.Key).ToList();
            Assert(open.Count == 0, $"{cb.Name} hull is not closed: edges {string.Join(" ", open.Take(6))} used != 2 times (missing faces)");
        }
        // Goat-soup planet descriptions keep the original sentence structure; only the system names changed
        Assert(lave.Description == "Labe is most famous for its vast rain forests and the Labian tree grub.",
            $"Labe description should keep the classic sentence, got: {lave.Description}");
        Assert(galaxy0.All(g => g.Description.Length > 10 && g.Description.EndsWith('.') && !g.Description.Contains("  ")), "Every planet needs a clean description");
        Console.WriteLine($"[PASS] Planet descriptions: e.g. {galaxy0[129].Name}: {galaxy0[129].Description}");

        // Bartenders: every species keeps bar somewhere, crews rotate shifts, and names/personalities vary widely
        {
            var keepers = new List<BartenderProfile>();
            var speciesSeen = new HashSet<string>();
            int rotating = 0;
            foreach (var bsys in galaxy0)
            {
                var k0 = BartenderRoster.ForStation(bsys, 0, 0);
                var k1 = BartenderRoster.ForStation(bsys, 0, 2);
                if (k0.Name != k1.Name) rotating++;
                keepers.Add(k0); keepers.Add(k1);
                for (int sd = 0; sd < 4; sd++) keepers.Add(BartenderRoster.Generate(bsys, bsys.Index * 31 + sd));
            }
            foreach (var kp in keepers)
            {
                speciesSeen.Add(kp.SpeciesLabel);
                Assert(kp.Name.Length > 2 && kp.Appearance.Length > 10 && kp.SignatureDrink.Length > 2 && kp.Backstory.Length > 10, $"Incomplete bartender {kp.Name}");
                Assert(!kp.GreetClean.Contains("{") || kp.GreetClean.Contains("{name}"), $"Bad bartender greeting template: {kp.GreetClean}");
            }
            Assert(speciesSeen.Count >= 9, $"Expected bartenders of all 9 galaxy species, saw {speciesSeen.Count}: {string.Join(",", speciesSeen)}");
            Assert(keepers.Select(x => x.Personality).Distinct().Count() == 8, "All 8 bartender personalities should appear");
            int distinctNames = keepers.Select(x => x.Name).Distinct().Count();
            Assert(distinctNames >= 700, $"Expected >= 700 distinct bartender names in Galaxy 1, got {distinctNames}");
            Assert(rotating >= galaxy0.Length / 2, $"Most stations should rotate bartenders between shifts ({rotating}/{galaxy0.Length})");
            // Every keeper maps to a generated portrait file; both genders appear
            var portraitKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "thargoids_warden" };
            foreach (var race in AssetGallery.ExpectedRaceKeys.Where(rk => rk != "thargoids"))
                foreach (var pk in BartenderRoster.PersonaKeys)
                    foreach (var g in new[] { "m", "f" })
                        portraitKeys.Add($"{race}_{pk}_{g}");
            Assert(portraitKeys.Count == 145, $"Expected 145 bartender portrait keys, got {portraitKeys.Count}");
            foreach (var kp in keepers)
                Assert(portraitKeys.Contains(kp.PortraitKey), $"Bartender {kp.Name} has unknown portrait key {kp.PortraitKey}");
            Assert(keepers.Any(x => x.IsFemale) && keepers.Any(x => !x.IsFemale), "Bartenders should be both male and female");
            string btDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Bartenders");
            var btFiles = Directory.Exists(btDir)
                ? Directory.GetFiles(btDir, "*.jpg").Select(f => AssetGallery.NormalizeBaseKey(Path.GetFileNameWithoutExtension(f))).ToHashSet(StringComparer.OrdinalIgnoreCase)
                : [];
            var missingPortraits = portraitKeys.Where(k => !btFiles.Contains(k)).ToList();
            Assert(missingPortraits.Count == 0, $"Missing bartender portraits: {string.Join(", ", missingPortraits.Take(8))}{(missingPortraits.Count > 8 ? $" (+{missingPortraits.Count - 8} more)" : "")}");

            var warden = BartenderRoster.WardenKeeper(galaxy0[0], 5);
            Assert(warden.SpeciesLabel.Contains("Kryll"), "Post-Bridge Warden bartender should be a Kryll");
            Console.WriteLine($"[PASS] Bartenders: {speciesSeen.Count} species, 8 personalities, {distinctNames} distinct names, {rotating}/{galaxy0.Length} stations rotate shifts.");
        }

        // Remastered hulls: every eligible type has a valid, much denser mesh that stays close to the Classic silhouette
        int remastered = 0;
        foreach (var (rt, rb) in blueprints)
        {
            var dm = HullRemaster.GetAlways(rt);
            if (HullRemaster.KeepsClassicHull(rt)) { Assert(dm == null, $"{rb.Name} should keep its Classic hull"); continue; }
            Assert(dm != null, $"{rb.Name} has no Remastered hull");
            remastered++;
            Assert(dm!.PolyCount >= rb.FacePolygons.Count(f => f.Length >= 3) * 2, $"{rb.Name} Remastered hull is not detailed enough ({dm.PolyCount} polys)");
            for (int f = 0; f < dm.PolyCount; f++)
            {
                Assert(dm.Polys[f].Length >= 3 && dm.Polys[f].All(i => i >= 0 && i < dm.Verts.Length), $"{rb.Name} Remastered poly {f} invalid");
                Assert(MathF.Abs(dm.Normals[f].Length() - 1f) < 1e-3f && dm.UVs[f].Length == dm.Polys[f].Length, $"{rb.Name} Remastered poly {f} bad normal/UVs");
            }
            float maxR = dm.Verts.Max(v => v.Length());
            Assert(maxR <= rb.BoundingRadius * 1.3f, $"{rb.Name} Remastered hull pokes too far out ({maxR:F0} vs {rb.BoundingRadius:F0})");
        }
        var cobraDm = HullRemaster.GetAlways(ShipType.CobraMk3)!;
        Assert(cobraDm.PolyCount >= blueprints[ShipType.CobraMk3].Faces.Length * 10, "Remastered Drifter should have 10x the Classic polygons");
        Assert(cobraDm.Surfaces.Contains(DetailSurface.Glass) && cobraDm.Surfaces.Contains(DetailSurface.Dark) && cobraDm.EngineZShift < 0f,
            "Remastered Drifter should have a cockpit canopy, nacelle throats and shifted engine glows");
        Console.WriteLine($"[PASS] {remastered} Remastered hulls generated (Drifter: {cobraDm.PolyCount} polys vs {blueprints[ShipType.CobraMk3].Faces.Length} Classic faces).");
        Assert(blueprints.Count == Enum.GetValues<ShipType>().Length, $"Every ShipType needs a blueprint ({blueprints.Count}/{Enum.GetValues<ShipType>().Length})");
        Console.WriteLine($"[PASS] All {blueprints.Count} hulls, 6 space station classes, {newShips.Length} extended spacecraft, 4 story set-pieces & convex backface culling verified.");

        // 7. Verify all collision systems (Player<->Ship, Station Hull vs Slot, Planet, Sun, Ship<->Ship, Swept Missile)
        RunCollisionVerification(blueprints, lave);
        Console.WriteLine("[PASS] All 7 collision physics & docking checks verified.");

        // 8. Verify long-range visibility projection & initial encounter distances
        float cobraProjAt1500 = SpaceWorld.ComputeProjectedRadius(blueprints[ShipType.CobraMk3].BoundingRadius, 1500f, 800f);
        Assert(cobraProjAt1500 > 35f, $"Expected Drifter projected radius > 35px at 1500m, got {cobraProjAt1500:F1}");
        using (var visAudio = new AudioSynth())
        {
            var visWorld = new SpaceWorld(blueprints, visAudio);
            visWorld.LaunchFromStation(lave);
            Assert(visWorld.Entities.Where(e => !e.IsStation).All(e => e.Position.Length() >= 1400f),
                "Expected launch traffic to cruise outside immediate hull range (>= 1400m)");
            visWorld.ToggleThirdPerson();
            Assert(visWorld.IsThirdPerson, "ToggleThirdPerson should enable 3rd-person chase camera");
            visWorld.ToggleThirdPerson();
            Assert(!visWorld.IsThirdPerson && visWorld.View == CockpitView.Front, "ToggleThirdPerson should restore Front cockpit view");
            visWorld.EnterSystemAfterHyperspace(lave);
            var st = visWorld.Entities.First(e => e.IsStation);
            float stDist = st.Position.Length();
            Assert(stDist >= 25200f && stDist <= 100800f,
                $"Expected post-hyperspace station 1-4 min away (25200-100800m), got {stDist:F0}m");
            Assert(Vector3.Distance(visWorld.GetCompassTarget(), st.Position) < 1f,
                "Compass should always track the current system station");
            Assert(visWorld.Entities.Any(e => !e.IsStation && e.Position.Length() >= 2000f && e.Position.Length() <= 4800f),
                "Expected ships spawned at long sensor range (2000-4800m) on system entry");
            var safeSys = Array.Find(galaxy0, s => s.Government >= 6)!;
            visWorld.EnterSystemAfterHyperspace(safeSys);
            Assert(!visWorld.Entities.Any(e => e.Hostile),
                $"High-security {safeSys.GovernmentName} ({safeSys.Name}) should not spawn arrival pirates");
            var legCmd = CommanderState.CreateDefault();
            legCmd.LegalScore = 10;
            legCmd.DecayLegalScoreOnHyperspace();
            Assert(legCmd.LegalScore == 5, "Expected LegalScore halving on hyperspace jump");
            legCmd.DecayLegalScoreOnHyperspace();
            legCmd.DecayLegalScoreOnHyperspace();
            Assert(legCmd.Status == LegalStatus.Clean, "Expected LegalStatus to clear after successive hyperspace jumps");

            // Alert Condition semantics: Green in empty space, Yellow for distant hostile, Red for close hostile
            visWorld.Entities.Clear();
            Assert(visWorld.GetCondition() == AlertCondition.Green, "Empty space should be Condition Green");
            var farHostile = visWorld.SpawnShip(ShipType.Sidewinder, new Vector3(0, 0, 5000f), hostile: true);
            Assert(visWorld.GetCondition() == AlertCondition.Yellow, "Distant hostile (5000m) should be Condition Yellow, not Red");
            farHostile.Position = new Vector3(0, 0, 2400f);
            Assert(visWorld.GetCondition() == AlertCondition.Red, "Close hostile (< 3000m) should trigger Condition Red");
        }
        Console.WriteLine("[PASS] Long-range projection & encounter visibility verified.");

        // 9. Verify shader visual profiles (Realistic & Vibrant) & 3D skybox quaternion lockstep
        var laveReal = SpaceShaders.GetSystemVisualProfile(lave.Seed0, lave.Seed1, lave.Economy, lave.TechLevel, lave.Population, GraphicsStyle.Realistic);
        var laveVibr = SpaceShaders.GetSystemVisualProfile(lave.Seed0, lave.Seed1, lave.Economy, lave.TechLevel, lave.Population, GraphicsStyle.Vibrant);
        Assert(laveReal.Biome == 0 || laveReal.Biome == 5, $"Labe should get lush/exotic biome, got {laveReal.Biome}");
        Assert(laveReal.SkyColorA != laveVibr.SkyColorA, "Realistic and Vibrant profiles should have distinct palettes");
        for (byte ec = 0; ec < 8; ec++)
        {
            var pr = SpaceShaders.GetSystemVisualProfile(0x1234, 0x5678, ec, 8, 40, GraphicsStyle.Realistic);
            var pv = SpaceShaders.GetSystemVisualProfile(0x1234, 0x5678, ec, 8, 40, GraphicsStyle.Vibrant);
            Assert(pr.SkyColorA.Length() > 0.1f && pr.SunCore.Length() > 0.5f && pv.SkyColorA.Length() > 0.1f, $"Invalid visual profile for economy {ec}");
        }
        using (var rotAudio = new AudioSynth())
        {
            var rotWorld = new SpaceWorld(blueprints, rotAudio);
            rotWorld.LaunchFromStation(lave);
            Vector3 initDir = Vector3.Normalize(rotWorld.PlanetPos);
            rotWorld.ApplyWorldRotation(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.7f));
            rotWorld.ApplyWorldRotation(Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.45f));
            Vector3 rotatedByQuat = Vector3.Transform(initDir, rotWorld.WorldToPlayerRotation);
            float dot = Vector3.Dot(Vector3.Normalize(rotWorld.PlanetPos), Vector3.Normalize(rotatedByQuat));
            Assert(dot > 0.999f, $"Skybox quaternion drifted from PlanetPos (dot={dot:F4})");
        }
        Console.WriteLine("[PASS] System shader profiles & 3D skybox quaternion lockstep verified.");

        // 10. Verify propulsion rear-visibility order & ion contrail emission
        Assert(SpaceWorld.IsRearPropulsionVisible(Vector3.UnitZ), "Ship flying away (+Z) should expose rear propulsion");
        Assert(!SpaceWorld.IsRearPropulsionVisible(-Vector3.UnitZ), "Ship flying head-on (-Z) should occlude nozzles");
        using (var trAudio = new AudioSynth())
        {
            var trWorld = new SpaceWorld(blueprints, trAudio);
            trWorld.LaunchFromStation(lave);
            for (int f = 0; f < 4; f++)
                trWorld.Update(0.02f, cmd, lave, (_, _) => { }, () => { }, () => { });
            Assert(trWorld.ThrusterTrails.Count > 0, "Expected moving ships to emit ion contrail particles");
        }
        Console.WriteLine("[PASS] Propulsion visibility & ion contrails verified.");

        // 11. Verify all 124 image assets (7x race variations, 3x biome variations, stations, goods, equip) and resolvers
        string assetsDir = Path.GetDirectoryName(shipsPath)!;
        string racesDir = Path.Combine(assetsDir, "Races");
        string bgDir = Path.Combine(assetsDir, "Backgrounds");
        foreach (string rk in AssetGallery.ExpectedRaceKeys)
        {
            foreach (string suffix in new[] { "", "_2", "_3", "_4", "_5", "_6", "_7" })
            {
                string f = Path.Combine(racesDir, rk + suffix + ".jpg");
                Assert(File.Exists(f) && new FileInfo(f).Length > 5000, $"Missing or empty race image: {f}");
            }
        }
        foreach (string bk in AssetGallery.ExpectedBiomeKeys)
        {
            foreach (string suffix in new[] { "", "_2", "_3" })
            {
                string f = Path.Combine(bgDir, bk + suffix + ".jpg");
                Assert(File.Exists(f) && new FileInfo(f).Length > 5000, $"Missing or empty biome image: {f}");
            }
        }
        foreach (string sk in AssetGallery.ExpectedStationBackgroundKeys)
        {
            string f = Path.Combine(bgDir, sk + ".jpg");
            Assert(File.Exists(f) && new FileInfo(f).Length > 5000, $"Missing or empty station background image: {f}");
        }
        string goodsDir = Path.Combine(assetsDir, "Goods");
        string equipDir = Path.Combine(assetsDir, "Equip");
        foreach (string gk in AssetGallery.ExpectedGoodKeys)
        {
            string f = Path.Combine(goodsDir, gk + ".jpg");
            Assert(File.Exists(f) && new FileInfo(f).Length > 1500, $"Missing or empty good icon: {f}");
        }
        foreach (string ek in AssetGallery.ExpectedEquipKeys)
        {
            string f = Path.Combine(equipDir, ek + ".jpg");
            Assert(File.Exists(f) && new FileInfo(f).Length > 1500, $"Missing or empty equip icon: {f}");
        }
        string cmdDir = Path.Combine(assetsDir, "Commanders");
        foreach (string ck in AssetGallery.ExpectedCommanderKeys)
        {
            string f = Path.Combine(cmdDir, ck + ".jpg");
            Assert(File.Exists(f) && new FileInfo(f).Length > 5000, $"Missing or empty commander portrait: {f}");
        }
        string barsDir = Path.Combine(assetsDir, "Bars");
        foreach (string bk in AssetGallery.ExpectedClassicBarKeys)
        {
            foreach (string suffix in new[] { "", "_2", "_3", "_4", "_5" })
            {
                string f = Path.Combine(barsDir, bk + suffix + ".jpg");
                Assert(File.Exists(f) && new FileInfo(f).Length > 5000, $"Missing or empty classic bar interior: {f}");
            }
        }
        foreach (string bk in AssetGallery.ExpectedAlienBarKeys)
        {
            foreach (string suffix in new[] { "", "_2", "_3", "_4" })
            {
                string f = Path.Combine(barsDir, bk + suffix + ".jpg");
                Assert(File.Exists(f) && new FileInfo(f).Length > 5000, $"Missing or empty alien bar interior: {f}");
            }
        }
        string missionsDir = Path.Combine(assetsDir, "Missions");
        foreach (string mk in AssetGallery.ExpectedGenericMissionKeys)
        {
            foreach (string suffix in new[] { "", "_2", "_3", "_4" })
            {
                string f = Path.Combine(missionsDir, mk + suffix + ".jpg");
                Assert(File.Exists(f) && new FileInfo(f).Length > 5000, $"Missing or empty generic mission art: {f}");
            }
        }
        foreach (string mk in AssetGallery.ExpectedMechanicMissionKeys)
        {
            foreach (string suffix in new[] { "", "_2" })
            {
                string f = Path.Combine(missionsDir, mk + suffix + ".jpg");
                Assert(File.Exists(f) && new FileInfo(f).Length > 5000, $"Missing or empty mechanic mission art: {f}");
            }
        }
        foreach (string mk in AssetGallery.ExpectedUniqueMissionKeys)
        {
            string f = Path.Combine(missionsDir, mk + ".jpg");
            Assert(File.Exists(f) && new FileInfo(f).Length > 5000, $"Missing or empty unique mission art: {f}");
        }
        foreach (var gender in new[] { CommanderGender.Male, CommanderGender.Female })
        {
            string pfx = gender == CommanderGender.Female ? "female_" : "male_";
            var tc = CommanderState.CreateDefault("TEST", gender);

            tc.LegalScore = 0;
            tc.KillPoints = 0;   Assert(AssetGallery.ResolveCommanderKey(tc) == pfx + "rookie", "Clean rookie key mismatch");
            tc.KillPoints = 35;  Assert(AssetGallery.ResolveCommanderKey(tc) == pfx + "trader", "Clean trader key mismatch");
            tc.KillPoints = 600; Assert(AssetGallery.ResolveCommanderKey(tc) == pfx + "veteran", "Clean veteran key mismatch");
            tc.KillPoints = 6500;Assert(AssetGallery.ResolveCommanderKey(tc) == pfx + "elite", "Clean elite key mismatch");

            tc.LegalScore = 10;
            tc.KillPoints = 0;   Assert(AssetGallery.ResolveCommanderKey(tc) == pfx + "offender_rookie", "Offender rookie key mismatch");
            tc.KillPoints = 35;  Assert(AssetGallery.ResolveCommanderKey(tc) == pfx + "offender", "Offender trader key mismatch");
            tc.KillPoints = 600; Assert(AssetGallery.ResolveCommanderKey(tc) == pfx + "offender_veteran", "Offender veteran key mismatch");
            tc.KillPoints = 6500;Assert(AssetGallery.ResolveCommanderKey(tc) == pfx + "offender_elite", "Offender elite key mismatch");

            tc.LegalScore = 60;
            tc.KillPoints = 0;   Assert(AssetGallery.ResolveCommanderKey(tc) == pfx + "fugitive_rookie", "Fugitive rookie key mismatch");
            tc.KillPoints = 35;  Assert(AssetGallery.ResolveCommanderKey(tc) == pfx + "fugitive_trader", "Fugitive trader key mismatch");
            tc.KillPoints = 600; Assert(AssetGallery.ResolveCommanderKey(tc) == pfx + "fugitive", "Fugitive veteran key mismatch");
            tc.KillPoints = 6500;Assert(AssetGallery.ResolveCommanderKey(tc) == pfx + "fugitive_elite", "Fugitive elite key mismatch");
        }
        using (var scaleAudio = new AudioSynth())
        {
            var scaleWorld = new SpaceWorld(blueprints, scaleAudio);
            scaleWorld.LaunchFromStation(lave);
            float laveR = scaleWorld.PlanetRadius;
            Assert(laveR >= 4200f && scaleWorld.SunRadius > laveR,
                $"Expected monumental PlanetRadius/SunRadius, got {laveR}/{scaleWorld.SunRadius}");
            Assert(scaleWorld.PlanetPos.Length() > laveR * 2f,
                $"Planet should sit at monumental orbital distance, got {scaleWorld.PlanetPos.Length():F0}");
            // Simulate turning nose toward the Sun (which puts the launched Planet behind the ship)
            scaleWorld.SunPos = new Vector3(0f, 0f, scaleWorld.SunPos.Length());
            scaleWorld.PlanetPos = new Vector3(0f, 0f, -scaleWorld.PlanetPos.Length());
            for (int j = 0; j < 4 && scaleWorld.SunPos.Length() >= scaleWorld.SunRadius + 6800f; j++)
                scaleWorld.InSystemJumpNow(cmd);
            Assert(scaleWorld.SunPos.Length() < scaleWorld.SunRadius + 6800f,
                $"Aiming toward Sun + [J] should reach solar corona within 4 jumps (dist={scaleWorld.SunPos.Length():F0}, sunR={scaleWorld.SunRadius:F0})");
            scaleWorld.EnterSystemAfterHyperspace(lave);
            scaleWorld.Entities.RemoveAll(e => !e.IsStation);
            float startZ = scaleWorld.PlanetPos.Z;
            Assert(scaleWorld.InSystemJumpNow(cmd) && scaleWorld.PlanetPos.Z < startZ - 3000f,
                "In-system jump should cross thousands of meters toward monumental planet");
            var gasGiantSys = Array.Find(galaxy0, s => SpaceShaders.GetSystemVisualProfile(s.Seed0, s.Seed1, s.Economy, s.TechLevel, s.Population).Biome == 1);
            Assert(gasGiantSys != null, "Expected a Gas Giant system in Galaxy 0");
            scaleWorld.LaunchFromStation(gasGiantSys!);
            Assert(scaleWorld.PlanetRadius > laveR && scaleWorld.PlanetRadius >= 9500f,
                $"Gas Giant should exceed terrestrial PlanetRadius ({scaleWorld.PlanetRadius} vs {laveR})");
        }
        using (var mAudio = new AudioSynth())
        {
            var mWorld = new SpaceWorld(blueprints, mAudio);
            Assert(!mWorld.MouseSteerEnabled, "Mouse steer should start disabled by default");
            mWorld.ToggleMouseSteer();
            Assert(mWorld.MouseSteerEnabled, "ToggleMouseSteer should enable mouse steering");
            mWorld.ToggleMouseSteer();
            Assert(!mWorld.MouseSteerEnabled, "Second ToggleMouseSteer should disable mouse steering");
        }
        Assert(AssetGallery.ResolveRaceKey("Kryll") == "thargoids", "Kryll species resolver mismatch");
        Assert(AssetGallery.NormalizeBaseKey("felines_2") == "felines", "NormalizeBaseKey failed on felines_2");
        Assert(AssetGallery.NormalizeBaseKey("biome_gas_giant_3") == "biome_gas_giant", "NormalizeBaseKey failed on biome_gas_giant_3");
        bool[] seenRaceVariants = new bool[7];
        bool[] seenBiomeVariants = new bool[3];
        bool[] seenBarVariants = new bool[5];
        var seenAlienBars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in galaxy0)
        {
            string rk = AssetGallery.ResolveRaceKey(s.Species);
            string bk = AssetGallery.ResolveBiomeBackgroundKey(s);
            string mk = AssetGallery.ResolveMarketBackgroundKey(s);
            string ek = AssetGallery.ResolveEquipBackgroundKey(s);
            string bark = AssetGallery.ResolveBarKey(s, SpaceWorld.GetStationTypeForSystem(s));
            if (AssetGallery.ExpectedAlienBarKeys.Contains(bark))
                seenAlienBars.Add(bark);
            int rv = AssetGallery.ResolveRaceVariantIndex(s, 7);
            int bv = AssetGallery.ResolveBiomeVariantIndex(s, 3);
            int barv = AssetGallery.ResolveBarVariantIndex(s, 5);
            seenRaceVariants[rv] = true;
            seenBiomeVariants[bv] = true;
            seenBarVariants[barv] = true;
            Assert(File.Exists(Path.Combine(racesDir, rk + ".jpg")), $"Unresolved race file for {s.Name}: {rk}");
            Assert(File.Exists(Path.Combine(bgDir, bk + ".jpg")), $"Unresolved biome file for {s.Name}: {bk}");
            Assert(File.Exists(Path.Combine(bgDir, mk + ".jpg")), $"Unresolved market file for {s.Name}: {mk}");
            Assert(File.Exists(Path.Combine(bgDir, ek + ".jpg")), $"Unresolved equip file for {s.Name}: {ek}");
            Assert(File.Exists(Path.Combine(barsDir, bark + ".jpg")), $"Unresolved bar file for {s.Name}: {bark}");
        }
        Assert(seenRaceVariants.All(x => x), "Not all 7 race variants covered across Galaxy 0");
        Assert(seenBiomeVariants.All(x => x), "Not all 3 biome variants covered across Galaxy 0");
        Assert(seenBarVariants.All(x => x), "Not all 5 bar variants covered across Galaxy 0");
        Assert(seenAlienBars.Count == 3, $"Not all 3 alien bar archetypes hit across Galaxy 0 (got {seenAlienBars.Count})");
        Console.WriteLine("[PASS] All 269 JPG assets (races, biomes, stations, goods, equip, 24 commanders, 37 bars, 84 missions/stories) verified.");

        // 12. Verify Station Bar, Unified Mission Engine, Main Story, Trumbles & JSON Persistence
        {
            var mCmd = CommanderState.CreateDefault("NOVA", CommanderGender.Female);
            mCmd.CashTenths = 70000;
            mCmd.CargoHold[0] = 5; // Food for Trumbles test
            var homeOffers = MissionEngine.GenerateBarOffers(mCmd, lave, galaxy0);
            Assert(!homeOffers.Any(o => o.IsStory), "Act I must not be offered (not even as a teaser) to a fresh commander at Labe");
            mCmd.JumpsMade = MissionEngine.MainActOneMinJumps;
            mCmd.MissionsCompleted = MissionEngine.MainActOneMinMissions;
            Assert(!MissionEngine.GenerateBarOffers(mCmd, lave, galaxy0).Any(o => o.IsStory), "Act I must never start in the home port");
            var awayPort = galaxy0.Where(s => s.Index != lave.Index)
                .OrderBy(s => (s.X - lave.X) * (s.X - lave.X) + (s.Y - lave.Y) * (s.Y - lave.Y)).First();
            mCmd.CurrentSystemIndex = awayPort.Index;
            var offers = MissionEngine.GenerateBarOffers(mCmd, awayPort, galaxy0);
            Assert(offers.Any(o => o.IsStory && o.StoryAct == 1), "Expected Story Act 1 offer away from home after a few jumps and contracts");
            Assert(offers.Any(o => o.IsTrumbleOffer), "Expected Trumble offer when wealthy in Bar");
            Assert(offers.Count(o => !o.IsStory && !o.IsSpecial) >= 2, "Expected procedural side contracts in Bar");

            var storyOffer = offers.First(o => o.IsStory);
            Assert(MissionEngine.AcceptOffer(mCmd, storyOffer, out _), "Failed to accept Story Act 1");
            int targetIdx = storyOffer.MissionTemplate!.TargetSystemIndex;

            // Accept Trumbles, multiply on hyperspace eating Food, then bake out near Sun
            var trOffer = offers.First(o => o.IsTrumbleOffer);
            Assert(MissionEngine.AcceptOffer(mCmd, trOffer, out _) && mCmd.TrumbleCount == 1, "Failed to buy Trumble");

            using var mAudio = new AudioSynth();
            var mWorld = new SpaceWorld(blueprints, mAudio);
            mCmd.CurrentSystemIndex = targetIdx;
            mWorld.EnterSystemAfterHyperspace(galaxy0[targetIdx]);
            MissionEngine.OnSystemEntered(mCmd, galaxy0[targetIdx], galaxy0, mWorld, isWitchspace: false); mWorld.ActivateAllMissionSites();
            Assert(mCmd.TrumbleCount > 1 && mCmd.CargoHold[0] < 5, "Trumbles should multiply and eat Food on hyperspace");

            mWorld.SunPos = new Vector3(0f, 0f, -mWorld.SunRadius * 4f);
            Assert(!mWorld.CanTimeSkipToSun(mCmd), "CanTimeSkipToSun must be false when facing away from Sun");
            mWorld.SunPos = new Vector3(0f, 0f, mWorld.SunRadius * 4f);
            Assert(mWorld.CanTimeSkipToSun(mCmd), "CanTimeSkipToSun should be true when facing Sun with Trumbles/mission");
            Assert(mWorld.TryTimeSkipToSun(mCmd) && MathF.Abs(mWorld.SunPos.Length() - (mWorld.SunRadius + 1800f)) < 5f,
                "TryTimeSkipToSun should place ship at SunRadius + 1800m corona");
            mWorld.SunPos = new Vector3(0f, 0f, mWorld.SunRadius + 80f);
            for (int f = 0; f < 80 && mCmd.TrumbleCount > 0; f++)
                mWorld.Update(0.05f, mCmd, galaxy0[targetIdx], (_, _) => { }, () => { }, () => { });
            Assert(mCmd.TrumbleCount == 0 && mWorld.CabinTemp >= 85f, "Skimming Sun should clear Trumbles");
            Assert(mWorld.PendingEventDebriefs.Count == 1
                && mWorld.PendingEventDebriefs[0].ReturnToClosestStationOnAccept
                && mWorld.PendingEventDebriefs[0].ArtKey == "mission_trumble",
                "Clearing Trumbles should queue Trumble debrief popup with station-return action");
            Assert(mWorld.WarpToClosestStation(), "WarpToClosestStation should succeed");
            var retStation = mWorld.Entities.FirstOrDefault(e => e.IsStation);
            Assert(retStation != null && retStation.Position.Length() < 2500f && retStation.Position.Z > 0f && mWorld.CabinTemp <= 25f,
                "WarpToClosestStation should place ship safely ahead of closest station and cool cabin");
            mWorld.PendingEventDebriefs.Clear();

            // Turn in Story Act 1 at target station -> advances to Act 2 & emits MissionCompletionRecord debrief
            var act1Records = new List<MissionCompletionRecord>();
            MissionEngine.OnDocked(mCmd, galaxy0[targetIdx], mWorld, act1Records);
            Assert(mCmd.StoryAct == 2 && mCmd.MissionsCompleted == MissionEngine.MainActOneMinMissions + 1, $"Expected StoryAct 2 after turn-in, got {mCmd.StoryAct}");
            Assert(act1Records.Count == 1 && !string.IsNullOrWhiteSpace(act1Records[0].WhatHappened)
                && !string.IsNullOrWhiteSpace(act1Records[0].Explanation) && act1Records[0].RewardLines.Count >= 1,
                "Expected populated MissionCompletionRecord on turn-in");

            // Test 5 Side-Story Arcs (Romance, Metaphysical, Derelict Station Zero, Crimson Heist, Rift Leviathan)
            var sCmd = CommanderState.CreateDefault("JASON", CommanderGender.Male);
            sCmd.CashTenths = 10000;
            // A rookie must not be offered any side-story arc - the bartender only hints at them
            var rookieOffers = MissionEngine.GenerateBarOffers(sCmd, lave, galaxy0);
            Assert(!rookieOffers.Any(o => MissionEngine.SideArcIds.Contains(o.StoryArcId)), "Rookie commander should not be offered side-story arcs");
            Assert(MissionEngine.GetBartenderInfo(sCmd, lave, galaxy0).RumorText.Contains("REQUIRES"), "Bartender should hint at locked arcs and what they need");
            // Give the test pilot a veteran career (Competent rating + Fuel Scoops) so every arc opens
            sCmd.KillPoints = 200;
            sCmd.HasFuelScoops = true;
            var sOffers = MissionEngine.GenerateBarOffers(sCmd, lave, galaxy0);
            string[] expectedArcs = ["ROMANCE", "METAPHYSICAL", "DERELICT", "HEIST", "LEVIATHAN"];
            foreach (string arc in expectedArcs)
                Assert(sOffers.Any(o => o.StoryArcId == arc && o.ArcChapter == 1), $"Expected Story Arc '{arc}' Ch.1 offer in Labe bar");

            // Advance Derelict Ch.1 -> Ch.2, enter target system, verify IsDerelictStation != IsStation & scan completes
            var der1 = sOffers.First(o => o.StoryArcId == "DERELICT");
            Assert(MissionEngine.AcceptOffer(sCmd, der1, out _), "Failed to accept Derelict Ch.1");
            int der1Target = der1.MissionTemplate!.TargetSystemIndex;
            using var sAudio = new AudioSynth();
            var sWorld = new SpaceWorld(blueprints, sAudio);
            sCmd.CurrentSystemIndex = der1Target;
            sWorld.EnterSystemAfterHyperspace(galaxy0[der1Target]);
            MissionEngine.OnSystemEntered(sCmd, galaxy0[der1Target], galaxy0, sWorld, isWitchspace: false); sWorld.ActivateAllMissionSites();
            MissionEngine.OnDocked(sCmd, galaxy0[der1Target], sWorld);
            Assert(sCmd.DerelictAct == 2, $"Expected DerelictAct 2 after Ch.1 turn-in, got {sCmd.DerelictAct}");

            // Chapter 2 is paced: locked teaser until 2 more jumps have been made
            var paced = MissionEngine.GenerateBarOffers(sCmd, galaxy0[der1Target], galaxy0);
            Assert(paced.Any(o => o.StoryArcId == "DERELICT" && o.ArcChapter == 2 && o.IsLocked && o.LockReason.Contains("JUMP")),
                "Derelict Ch.2 should show as a locked teaser right after Ch.1 (story pacing)");
            Assert(!MissionEngine.AcceptOffer(sCmd, paced.First(o => o.StoryArcId == "DERELICT"), out _), "Locked teaser must not be acceptable");
            sCmd.JumpsMade += MissionEngine.ArcChapterCooldownJumps;
            Assert(MissionEngine.GenerateBarOffers(sCmd, galaxy0[der1Target], galaxy0)
                    .Any(o => o.StoryArcId == "DERELICT" && o.ArcChapter == 2 && o.IsLocked && o.LockReason.Contains("CONTRACT")),
                "Derelict Ch.2 should also wait for another contract");
            sCmd.MissionsCompleted += MissionEngine.ArcChapterContractsBetween;

            var sOffers2 = MissionEngine.GenerateBarOffers(sCmd, galaxy0[der1Target], galaxy0);
            var der2 = sOffers2.First(o => o.StoryArcId == "DERELICT" && o.ArcChapter == 2);
            Assert(MissionEngine.AcceptOffer(sCmd, der2, out _), "Failed to accept Derelict Ch.2");
            int der2Target = der2.MissionTemplate!.TargetSystemIndex;
            sCmd.CurrentSystemIndex = der2Target;
            sWorld.EnterSystemAfterHyperspace(galaxy0[der2Target]);
            MissionEngine.OnSystemEntered(sCmd, galaxy0[der2Target], galaxy0, sWorld, isWitchspace: false); sWorld.ActivateAllMissionSites();
            Assert(sWorld.Entities.Count(e => e.IsStation) == 1, "System must keep exactly 1 real dockable IsStation");
            var derelictEnt = sWorld.Entities.FirstOrDefault(e => e.IsDerelictStation && !e.IsStation);
            Assert(derelictEnt != null, "Derelict Ch.2 did not spawn IsDerelictStation in space");
            derelictEnt!.Position = new Vector3(0f, 0f, 350f);
            for (int f = 0; f < 40 && !der2.MissionTemplate.IsReadyToTurnIn; f++)
                MissionEngine.OnSpaceUpdate(0.1f, sCmd, sWorld);
            Assert(der2.MissionTemplate.IsReadyToTurnIn, "Scanning IsDerelictStation within <680m did not complete Ch.2 scan");
            MissionEngine.OnDocked(sCmd, galaxy0[der2Target], sWorld);
            Assert(sCmd.DerelictAct == 3, $"Expected DerelictAct 3, got {sCmd.DerelictAct}");

            // Complete Ch.3/Ch.5 for Derelict, Romance (Ch.5!), Metaphysical, Heist, Leviathan -> verify all 5 permanent perks + finale art & save/load
            foreach (var (arcId, chTarget, chStartSetter) in new (string, int, Action<CommanderState>)[]
            {
                ("DERELICT", 3, c => c.DerelictAct = 3),
                ("ROMANCE", 5, c => { c.RomanceAct = 5; c.RomancePartner = "LYRA VANCE"; }),
                ("METAPHYSICAL", 3, c => c.MetaphysicalAct = 3),
                ("HEIST", 3, c => c.HeistAct = 3),
                ("LEVIATHAN", 3, c => c.LeviathanAct = 3)
            })
            {
                chStartSetter(sCmd);
                sCmd.JumpsMade += MissionEngine.ArcChapterCooldownJumps;
                sCmd.MissionsCompleted += MissionEngine.ArcChapterContractsBetween;
                var arcOffers = MissionEngine.GenerateBarOffers(sCmd, galaxy0[sCmd.CurrentSystemIndex], galaxy0);
                var chEnd = arcOffers.First(o => o.StoryArcId == arcId && o.ArcChapter == chTarget);
                Assert(MissionEngine.AcceptOffer(sCmd, chEnd, out _), $"Failed to accept {arcId} Ch.{chTarget}");
                chEnd.MissionTemplate!.IsReadyToTurnIn = true;
                chEnd.MissionTemplate.GroundDone = true;   // its ground leg (if any) is covered by the ground tests
                var endRecs = new List<MissionCompletionRecord>();
                MissionEngine.OnDocked(sCmd, galaxy0[chEnd.TargetSystemIndex], sWorld, endRecs);
                if (arcId == "ROMANCE")
                {
                    Assert(endRecs.Count == 1 && endRecs[0].ArtKey == "story_romance_finale_lyra",
                        $"Expected Romance Ch.5 finale sensual portrait art, got {endRecs.FirstOrDefault()?.ArtKey}");
                }
            }
            Assert(sCmd.HasRomancePerk && sCmd.HasAstralPerk && sCmd.HasDerelictRelic && sCmd.HasCrimsonVaultLoot && sCmd.HasVoidHarmonyPerk,
                "Expected all 5 side-story perks unlocked after final chapter turn-ins");

            // Test Naval Energy Unit boost & Ending choices + JSON persistence round-trip
            MissionEngine.ApplyEndingChoice(mCmd, "BRIDGE", out _);
            Assert(mCmd.HasNavalEnergyUnit && mCmd.StoryAct == 8 && mCmd.StoryEnding == "BRIDGE", "Bridge ending mismatch");
            mCmd.HasRomancePerk = sCmd.HasRomancePerk;
            mCmd.HasAstralPerk = sCmd.HasAstralPerk;
            mCmd.HasDerelictRelic = sCmd.HasDerelictRelic;
            mCmd.HasCrimsonVaultLoot = sCmd.HasCrimsonVaultLoot;
            mCmd.HasVoidHarmonyPerk = sCmd.HasVoidHarmonyPerk;
            mCmd.RomancePartner = sCmd.RomancePartner;
            string mTmpSave = Path.Combine(savesDir, "_verify_missions_tmp.json");
            mCmd.SaveToFile(mTmpSave);
            var mReloaded = CommanderState.LoadFromFile(mTmpSave);
            File.Delete(mTmpSave);
            Assert(mReloaded.HasNavalEnergyUnit && mReloaded.StoryEnding == "BRIDGE" && mReloaded.MissionsCompleted == MissionEngine.MainActOneMinMissions + 1
                && mReloaded.HasRomancePerk && mReloaded.HasAstralPerk && mReloaded.HasDerelictRelic
                && mReloaded.HasCrimsonVaultLoot && mReloaded.HasVoidHarmonyPerk,
                "Commander mission/story save round-trip failed");
        }
        Console.WriteLine("[PASS] Station Bar, Main Story, 5 Side-Story Arcs, Derelict Station, Perks & Trumbles verified.");

        // 13. Verify all ready-to-play Mission Test Save Files in savesDir
        foreach (string expectedSave in ExpectedMissionSaveFiles)
        {
            string fullPath = Path.Combine(savesDir, expectedSave);
            Assert(File.Exists(fullPath), $"Missing mission test save file: {fullPath}");
            var loaded = CommanderState.LoadFromFile(fullPath);
            Assert(loaded.CurrentSystemIndex >= 0 && loaded.CurrentSystemIndex < 256, $"Invalid system in {expectedSave}");
            Assert(loaded.SelectedSystemIndex >= 0 && loaded.SelectedSystemIndex < 256, $"Invalid target in {expectedSave}");
            if (expectedSave.Contains("ending_choice"))
                Assert(loaded.PendingEndingChoice, $"{expectedSave} should have PendingEndingChoice = true");
            else if (expectedSave.Contains("surface_"))
                Assert(loaded.HasHumanTeleport && SpaceWorld.SystemHasLandingSite(galaxy0[loaded.CurrentSystemIndex]), $"{expectedSave} should have a teleport unit at a surface-site system");
            else if (expectedSave.Contains("_ground_"))
                Assert(loaded.HasHumanTeleport && loaded.ActiveMissions.Any(m => m.GroundTask != SurfaceTask.None && m.GroundSystemIndex == loaded.CurrentSystemIndex),
                    $"{expectedSave} should be docked at its ground-op world with a teleport unit");
            else if (expectedSave.Contains("trumbles"))
                Assert(loaded.TrumbleCount > 0 && loaded.CargoHold[0] > 0, $"{expectedSave} should have Trumbles + Food cargo");
            else
                Assert(loaded.ActiveMissions.Count >= 1, $"{expectedSave} should have an accepted mission");
        }
        Console.WriteLine($"[PASS] All {ExpectedMissionSaveFiles.Length} mission test save files verified.");

        RunContractVerification(blueprints, galaxy0);
        RunSpecialDockVerification(blueprints, galaxy0, assetsDir);
        RunDialogueVerification(blueprints, galaxy0);
        RunJumpVerification(blueprints, galaxy0);
        RunMistVerification(blueprints, galaxy0);
        RunWitchspaceVerification(blueprints, galaxy0);
        RunDifficultyVerification(blueprints, galaxy0);
        RunMissionJumpVerification(galaxy0);

        RunHyperspaceCountdownVerification(blueprints, galaxy0);
        Console.WriteLine("[PASS] Hyperspace 3-second countdown, abort & deferred fuel verified.");

        var fight = RunDogfightSimulation(blueprints, lave, seconds: 90f);
        Console.WriteLine($"       Dogfight sim 90s x4 attackers: rams={fight.Rams}, attack passes={fight.Passes}, time hugging <250m={fight.HugFraction:P1}, closest={fight.Closest:F0}m");
        Console.WriteLine($"       break-offs={fight.BreakOffs}, firing solution={fight.FiringFraction:P1}, avg range={fight.AvgRange:F0}m, states: {fight.StateMix}");
        Assert(fight.Rams <= 2, $"Enemy AI rammed the player {fight.Rams} times in 90s (expected <= 2)");
        Assert(fight.Passes >= 8, $"Enemy AI made only {fight.Passes} attack passes in 90s (expected >= 8)");
        Assert(fight.HugFraction < 0.12f, $"Enemy AI hugged the player {fight.HugFraction:P1} of the time (expected < 12%)");
        // Worst case: player charges head-on at full throttle straight at each fighter type
        foreach (var hType in new[] { ShipType.Sidewinder, ShipType.Viper, ShipType.Python, ShipType.Thargon, ShipType.Cougar })
        {
            using var hAudio = new AudioSynth();
            var hCmd = CommanderState.CreateDefault();
            var hWorld = new SpaceWorld(blueprints, hAudio);
            hWorld.LaunchFromStation(lave);
            hWorld.Entities.Clear();
            hWorld.DebugInvulnerable = true;
            hWorld.PlanetPos = new Vector3(0f, 0f, 2_000_000f);
            hWorld.SunPos = new Vector3(0f, 2_000_000f, 0f);
            var foe = hWorld.SpawnShip(hType, new Vector3(0f, 0f, 2600f), hostile: true);
            for (int f = 0; f < 600; f++)
            {
                hWorld.Speed = hWorld.MaxPlayerSpeed;
                hWorld.Update(0.02f, hCmd, lave, (_, _) => { }, () => { }, () => { });
                foe.Energy = foe.Blueprint.MaxEnergy;
            }
            Assert(hWorld.PlayerShipCollisionCount == 0, $"{hType} rammed a head-on charging player ({hWorld.PlayerShipCollisionCount} hits)");
        }
        Console.WriteLine("[PASS] Dogfight AI: attack runs, break-offs & collision avoidance verified.");

        RunSurfaceVerification(blueprints, galaxy0);
        RunGroundMissionVerification(blueprints, galaxy0);

        string demoWav = Path.Combine(Path.GetTempPath(), "alite_audio_verify.wav");
        var aud = AudioSynth.RenderDemoWav(demoWav);
        try { File.Delete(demoWav); } catch { /* temp file */ }
        Assert(!aud.NaN, "Audio synth produced NaN samples");
        Assert(aud.Peak > 0.15f && aud.Rms > 0.02f, $"Audio synth output too quiet (peak={aud.Peak:F3}, rms={aud.Rms:F3})");
        Assert(aud.Clipped < 0.001f, $"Audio synth clipping {aud.Clipped:P2} of samples");
        Console.WriteLine($"[PASS] Stereo synth: all SFX, engine hum, countdown, music render cleanly (peak={aud.Peak:F2}, no clipping).");

        Console.WriteLine("ALL VERIFICATIONS PASSED");
        return 0;
    }

    private static CommanderState CommanderAtTier(int tier)
    {
        var c = CommanderState.CreateDefault("TIER" + tier);
        c.MissionsCompleted = (CommanderState.StandingThresholds[tier - 1] + 4) / 5;
        c.CargoCapacityTonnes = 35;
        c.HasFuelScoops = true;
        return c;
    }

    /// <summary>Hermit rocks, palaces, hulks and bazaars: placement, clamp docking, launch, menus and minigames.</summary>
    private static int ChoiceIndex(DialogueSession s, string labelStart)
    {
        var vis = s.VisibleChoices();
        for (int i = 0; i < vis.Count; i++)
            if (vis[i].Label.StartsWith(labelStart, StringComparison.Ordinal)) return i;
        return -1;
    }

    /// <summary>Docking computer from every side: it must route around the station, never through it.</summary>
    internal static (int docked, int crashed, string report) RunAutopilotDockingProbe(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, StarSystem sys)
    {
        using var audio = new AudioSynth();
        int docked = 0, crashed = 0;
        var report = new System.Text.StringBuilder();
        var starts = new (string name, Func<SpaceEntity, Vector3> dir, float dist)[]
        {
            ("front far",   st => st.Nose, 2500f),
            ("behind far",  st => -st.Nose, 2500f),
            ("behind near", st => -st.Nose, 0f),
            ("left side",   st => -st.Side, 1200f),
            ("right side",  st => st.Side, 1200f),
            ("above",       st => st.Roof, 1200f),
            ("below",       st => -st.Roof, 1200f),
            ("behind-up",   st => Vector3.Normalize(-st.Nose + st.Roof * 0.4f), 900f),
        };
        foreach (var (name, dirFn, d0) in starts)
        {
            var cmd = CommanderState.CreateDefault("AUTO");
            cmd.HasDockingComputer = true;
            var w = new SpaceWorld(blueprints, audio);
            w.EnterSystemAfterHyperspace(sys);
            w.LaunchFromStation(sys);
            w.Entities.RemoveAll(e => !e.IsStation);
            var st = w.Entities.First(e => e.IsStation);
            float dist = d0 > 0f ? d0 : st.Blueprint.BoundingRadius + 260f;
            // Put the player at dir*dist from the station (the world is player-centred, so move the station)
            st.Position = -dirFn(st) * dist;
            st.PrevPosition = st.Position;
            w.Speed = 0f;
            w.DockingComputerActive = true;
            int c0 = w.CollisionCount;
            bool ok = false;
            float t = 0f;
            for (; t < 180f && !ok; t += 0.05f)
            {
                w.Update(0.05f, cmd, sys, (_, _) => { }, () => ok = true, () => { });
                if (w.CollisionCount > c0) break;
            }
            bool crash = w.CollisionCount > c0;
            if (ok && !crash) docked++;
            if (crash) crashed++;
            report.Append($"{name}: {(crash ? $"CRASHED at {t:F1}s dist={st.Position.Length():F0} R={st.Blueprint.BoundingRadius:F0} slotZ={w.DebugSlotZ(st):F0} msg={w.StatusMessage}" : ok ? $"docked {t:F0}s" : "timeout")}; ");
        }
        return (docked, crashed, report.ToString());
    }

    private static void RunSurfaceVerification(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, StarSystem[] galaxy)
    {
        // Sites: rocky worlds only, roughly 3 in 5 of them
        int sites = galaxy.Count(SpaceWorld.SystemHasLandingSite);
        Assert(galaxy.Where(SpaceWorld.SystemHasLandingSite).All(sy => SpaceWorld.PlanetBiome(sy) != 1), "Gas giants must not have surface sites");
        Assert(sites > galaxy.Length / 4 && sites < galaxy.Length * 3 / 4, $"Surface sites on {sites}/{galaxy.Length} systems");
        var tele = MarketDatabase.Equipment.Single(e => e.Id == EquipmentId.HumanTeleport);
        Assert(tele.PriceTenths == 30000, "Human Teleport Unit costs 3000 Cr");

        var siteSys = galaxy.First(SpaceWorld.SystemHasLandingSite);
        using (var sAudio = new AudioSynth())
        {
            var w = new SpaceWorld(blueprints, sAudio);
            w.LaunchFromStation(siteSys);
            Assert(w.HasLandingSite, "Site system should place a landing site");
            Assert(MathF.Abs(Vector3.Distance(w.LandingSitePos, w.PlanetPos) - w.PlanetRadius) < 1f, "Site sits on the planet surface");
            Assert(!w.CanTeleportDown, $"Teleport must not lock from the station ({w.LandingSiteDistance:F0} m)");
            w.MoveToLandingSiteForTest(1500f);
            Assert(w.CanTeleportDown && MathF.Abs(w.LandingSiteDistance - 1500f) < 1f, "Teleport locks 1.5 km above the site");
            w.ApplyWorldRotation(Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(0.3f, 1f, 0.2f)), 0.8f));
            Assert(MathF.Abs(w.LandingSiteDistance - 1500f) < 1f && MathF.Abs(Vector3.Distance(w.LandingSitePos, w.PlanetPos) - w.PlanetRadius) < 1f,
                "Site turns with the world");
            var giant = galaxy.First(sy => SpaceWorld.PlanetBiome(sy) == 1);
            w.EnterSystemAfterHyperspace(giant);
            Assert(!w.HasLandingSite && !w.CanTeleportDown, "Gas giant: no site");
            w.EnterSystemAfterHyperspace(siteSys, witchspaceMisjump: true);
            Assert(!w.HasLandingSite, "Witchspace: no site");
        }

        var cmd = CommanderState.CreateDefault("GROUNDER", CommanderGender.Female);
        cmd.HasHumanTeleport = true;
        cmd.CurrentSystemIndex = siteSys.Index;
        static void Run(SurfaceExpedition ex, float seconds, SurfaceInput input)
        {
            for (float t = 0f; t < seconds && !ex.Finished; t += 0.02f) ex.Update(0.02f, input);
        }

        // Terrain agrees with its grid and the pad is flat
        var ex = new SurfaceExpedition(siteSys, cmd, seedOverride: 3);
        var ter = ex.Terrain;
        int g = 40;
        float vx = -SurfaceTerrain.Half + g * SurfaceTerrain.Cell, vz = -SurfaceTerrain.Half + 70 * SurfaceTerrain.Cell;
        Assert(MathF.Abs(ter.HeightAt(vx, vz) - ter.Heights[70 * SurfaceTerrain.N + g]) < 0.01f, "Height samples match the mesh grid");
        float padH = ter.HeightAt(0f, 0f);
        Assert(MathF.Abs(ter.HeightAt(6f, -5f) - padH) < 0.6f, "Pad area is flat");
        Assert(ex.AtPad && ex.TimeLeft == SurfaceExpedition.MaxTime && ex.Relics.Count >= 3 && ex.AliveEnemies >= 4,
            $"Expedition starts at the pad with relics and hostiles ({ex.Relics.Count} relics, {ex.AliveEnemies} hostiles)");
        Assert(ex.Props.Any(pp => pp.Kind == SurfacePropKind.Pillar), "Ruins ring the relic caches");

        // Walk forward: the player moves and stays on the ground
        ex.Enemies.Clear();
        Run(ex, 2f, new SurfaceInput { Move = new Vector2(0f, 1f) });
        Assert(ex.Pos.Z > 8f && MathF.Abs(ex.Pos.Y - ter.HeightAt(ex.Pos.X, ex.Pos.Z)) < 0.3f, $"Walking moves the commander along the ground ({ex.Pos})");
        // Mouse right turns right
        float yaw0 = ex.Yaw;
        Run(ex, 0.02f, new SurfaceInput { Look = new Vector2(0.3f, 0f) });
        Assert(Vector3.Dot(ex.FlatForward, new Vector3(-MathF.Cos(yaw0), 0f, MathF.Sin(yaw0))) > 0.2f, "Look right turns toward screen-right");

        // Shooting a crawler dead
        ex.BeamInTimer = 0f;
        var crawler = ex.SpawnEnemy(SurfaceEnemyKind.Crawler, ex.Pos.X + 3f, ex.Pos.Z + 14f);
        for (int i = 0; i < 400 && crawler.Alive; i++)
        {
            Vector3 d = crawler.Center - ex.Eye;
            ex.Yaw = MathF.Atan2(d.X, d.Z);
            ex.Pitch = MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length());
            ex.Heat = 0f;
            ex.Update(0.02f, new SurfaceInput { Fire = true });
        }
        Assert(!crawler.Alive && ex.Kills == 1 && ex.BountyCashTenths > 0, "Rifle kills a crawler and pays its bounty");

        // Overheat
        ex.Heat = 0f;
        bool overheated = false;
        for (int i = 0; i < 200 && !overheated; i++) { ex.Update(0.02f, new SurfaceInput { Fire = true, Look = new Vector2(0f, 0.01f) }); overheated |= ex.Overheated; }
        Assert(overheated, "Continuous fire overheats the rifle");

        // Enemy bolt hits
        float hp0 = ex.Hp;
        ex.Bolts.Add(new SurfaceBolt { Pos = ex.Pos + new Vector3(0f, 1f, 1.5f), Vel = new Vector3(0f, 0f, -30f), Life = 2f, Damage = 9f });
        Run(ex, 0.3f, default);
        Assert(ex.Hp < hp0 && ex.DamageFlash > 0f, "Drone bolts hurt");

        // Relic pickup
        var relic = ex.Relics[0];
        ex.Pos = relic.Pos;
        Run(ex, 0.05f, default);
        Assert(relic.Taken && ex.RelicsTaken == 1 && ex.RelicCashTenths == relic.ValueTenths, "Walking onto a cache secures the relic");

        // Recall away from the pad is refused
        Run(ex, 0.05f, new SurfaceInput { Recall = true });
        Assert(ex.End == SurfaceEnd.None, "Can't beam up away from the pad");

        // The basin walls hold
        ex.Pos = new Vector3(SurfaceTerrain.Half - 60f, 0f, 0f) with { Y = ter.HeightAt(SurfaceTerrain.Half - 60f, 0f) };
        ex.Yaw = MathF.PI * 0.5f;   // facing +X
        Run(ex, 30f, new SurfaceInput { Move = new Vector2(0f, 1f), Sprint = true });
        Assert(ex.Pos.X <= SurfaceTerrain.Half - 13.9f, "Basin walls keep the commander in");

        // Ten-minute limit: auto-recall keeps the haul
        long cash0 = cmd.CashTenths;
        ex.TimeLeft = 0.5f;
        Run(ex, 4f, default);
        Assert(ex.End == SurfaceEnd.TimeUp && ex.Finished, $"Clock runs out into an auto-recall ({ex.End})");
        long haul = ex.TotalCashTenths;
        string sum = ex.ApplyResult(cmd, siteSys.Index);
        Assert(cmd.CashTenths == cash0 + haul && cmd.SurfaceExpeditions == 1 && sum.Contains("EXPEDITION COMPLETE"), "Haul is banked after the recall");
        Assert(!SurfaceExpedition.RelicsReady(cmd, siteSys.Index), "Site's relics need time to come back");
        var clean = new SurfaceExpedition(siteSys, cmd, seedOverride: 4);
        Assert(!clean.RelicsAvailable && clean.Relics.Count == 0 && clean.AliveEnemies > 0, "Picked-clean site still has hostiles but no relics");
        cmd.JumpsMade += 5;
        Assert(SurfaceExpedition.RelicsReady(cmd, siteSys.Index), "Relics return after 5 jumps");

        // Beaming up at the pad ends the trip at once
        var ex2 = new SurfaceExpedition(siteSys, cmd, seedOverride: 6);
        Run(ex2, 0.05f, new SurfaceInput { Recall = true });
        Assert(ex2.End == SurfaceEnd.Recalled, "[Z] on the pad beams up");
        Run(ex2, 2f, default);
        Assert(ex2.Finished, "Beam-out completes");

        // Death: emergency recall, haul lost, medical fee
        var ex3 = new SurfaceExpedition(siteSys, cmd, seedOverride: 7);
        ex3.BeamInTimer = 0f;
        ex3.Pos = ex3.Relics[0].Pos;
        Run(ex3, 0.05f, default);
        Assert(ex3.RelicsTaken == 1, "Grabbed a relic before dying");
        ex3.Enemies.Clear();
        for (int i = 0; i < 3; i++) ex3.SpawnEnemy(SurfaceEnemyKind.Crawler, ex3.Pos.X + 0.5f * i, ex3.Pos.Z + 1f);
        Run(ex3, 30f, default);
        Assert(ex3.End == SurfaceEnd.Died && ex3.Finished, $"Crawlers can kill the commander ({ex3.End}, hp {ex3.Hp:F0})");
        long cash1 = cmd.CashTenths;
        ex3.ApplyResult(cmd, siteSys.Index);
        Assert(cmd.CashTenths == cash1 - Math.Min(cash1, 500L), "Death loses the haul and costs a medical fee");

        // Abort from the pause menu
        var ex4 = new SurfaceExpedition(siteSys, cmd, seedOverride: 8);
        ex4.Pos = ex4.Relics[0].Pos;
        Run(ex4, 0.05f, default);
        ex4.Abort();
        Run(ex4, 2f, default);
        long cash2 = cmd.CashTenths;
        ex4.ApplyResult(cmd, siteSys.Index);
        Assert(ex4.End == SurfaceEnd.Aborted && cmd.CashTenths == cash2, "Abort leaves the haul behind");

        // Liquids: lava burns, the frozen lake holds, the pad is always dry
        foreach (int lb in new[] { 0, 3, 4, 5 })
        {
            var ls = galaxy.First(sy => SpaceWorld.SystemHasLandingSite(sy) && SpaceWorld.PlanetBiome(sy) == lb);
            var lx = new SurfaceExpedition(ls, cmd, seedOverride: 9);
            Assert(lx.Terrain.HasLiquid && lx.Terrain.LiquidLevel < lx.PadPos.Y - 1f, $"Biome {lb} has a lake below the pad");
            Assert(!lx.InLiquid(lx.Pos), $"Biome {lb}: pad is dry");
            Vector3? wet = null;
            for (float zz = -250f; zz < 250f && wet == null; zz += 4f)
                for (float xx = -250f; xx < 250f && wet == null; xx += 4f)
                    if (lx.Terrain.HeightAt(xx, zz) < lx.Terrain.LiquidLevel - 0.3f) wet = new Vector3(xx, lx.Terrain.HeightAt(xx, zz), zz);
            Assert(wet != null, $"Biome {lb}: lake exists");
            if (lb == 3)
                Assert(MathF.Abs(lx.Terrain.WalkHeightAt(wet!.Value.X, wet.Value.Z) - lx.Terrain.LiquidLevel) < 0.01f && !lx.InLiquid(wet.Value), "Frozen lake is walkable");
            if (lb == 4)
            {
                lx.BeamInTimer = 0f;
                lx.Enemies.Clear();
                lx.Pos = wet!.Value;
                Run(lx, 1f, default);
                Assert(lx.Hp < 90f, $"Lava burns ({lx.Hp:F0})");
            }
        }

        // Interiors: connected, reachable, solid walls, and the flow field leads back to the door
        var zx = new SurfaceExpedition(siteSys, cmd, seedOverride: 12);
        zx.BeamInTimer = 0f;
        foreach (var inter in new[] { zx.Factory, zx.Cave })
        {
            string nm = inter.Kind.ToString();
            Assert(inter.FloorCells >= 60, $"{nm}: enough floor ({inter.FloorCells} cells)");
            Assert(!inter.SolidAt(inter.EntrancePos.X, inter.EntrancePos.Z) && !inter.SolidAt(inter.RelicPos.X, inter.RelicPos.Z), $"{nm}: entrance and relic are on open floor");
            Assert(Vector2.Distance(new(inter.EntrancePos.X, inter.EntrancePos.Z), new(inter.ExitPos.X, inter.ExitPos.Z)) < inter.Cell * 1.6f, $"{nm}: exit is right by the entrance");
            Assert(inter.CeilAt(inter.EntrancePos.X, inter.EntrancePos.Z) - inter.FloorAt(inter.EntrancePos.X, inter.EntrancePos.Z) > 2.4f, $"{nm}: headroom at the entrance");
            inter.UpdateFlow(inter.EntrancePos);
            Vector3 walker = inter.RelicPos;
            for (int i = 0; i < 2000 && Vector2.Distance(new(walker.X, walker.Z), new(inter.EntrancePos.X, inter.EntrancePos.Z)) > inter.Cell; i++)
            {
                Vector3 fd = inter.FlowDir(walker);
                if (fd == Vector3.Zero) fd = Vector3.Normalize(inter.EntrancePos - walker);
                walker = inter.Collide(walker + fd * 0.3f, 0.4f);
            }
            Assert(Vector2.Distance(new(walker.X, walker.Z), new(inter.EntrancePos.X, inter.EntrancePos.Z)) <= inter.Cell, $"{nm}: flow field leads from the relic back to the door");
            Assert(!inter.LineOfSight(new Vector3(inter.Cell * 0.5f, 1.5f, inter.EntrancePos.Z), new Vector3(inter.W * inter.Cell - 1f, 1.5f, inter.EntrancePos.Z)) || inter.Kind == SurfaceZone.Cave,
                $"{nm}: walls block sight across the building");
            int solidI = -1, solidJ = -1;
            for (int j = 1; j < inter.H - 1 && solidI < 0; j++)
                for (int i = 1; i < inter.W - 1; i++)
                    if (!inter.IsOpen(i, j) && (inter.IsOpen(i - 1, j) || inter.IsOpen(i + 1, j))) { solidI = i; solidJ = j; break; }
            // A body overlapping the wall face from the open side gets pushed back out
            bool fromLeft = inter.IsOpen(solidI - 1, solidJ);
            float face = fromLeft ? solidI * inter.Cell : (solidI + 1) * inter.Cell;
            Vector3 overlap = new(face + (fromLeft ? -0.15f : 0.15f), 1f, (solidJ + 0.5f) * inter.Cell);
            Vector3 pushed = inter.Collide(overlap, 0.4f);
            Assert(MathF.Abs(pushed.X - face) >= 0.39f && !inter.SolidAt(pushed.X, pushed.Z), $"{nm}: collision pushes a body out of the wall");
            Assert(inter.Raycast(inter.EntrancePos + new Vector3(0f, 1.6f, 0f), -Vector3.UnitY, 10f) < 2f, $"{nm}: floor stops rays");
        }

        // Doors: walk into the factory, back out, into the cave
        zx.Pos = zx.FactoryDoor with { Y = ter.WalkHeightAt(zx.FactoryDoor.X, zx.FactoryDoor.Z) };
        zx.Pos = zx.FactoryDoor with { Y = zx.Terrain.WalkHeightAt(zx.FactoryDoor.X, zx.FactoryDoor.Z) };
        Run(zx, 0.05f, default);
        Assert(zx.UsePrompt.Contains("FACTORY"), $"Door prompt by the factory ('{zx.UsePrompt}')");
        zx.Update(0.02f, new SurfaceInput { Use = true });
        Assert(zx.Zone == SurfaceZone.Factory && zx.Interior == zx.Factory && Vector3.Distance(zx.Pos, zx.Factory.EntrancePos) < 1.5f, "[E] at the door walks into the factory");
        Assert(zx.AliveEnemies > 0 && zx.Enemies.Any(e => e.Alive && e.Zone == SurfaceZone.Factory && e.Kind == SurfaceEnemyKind.Brute), "Factory is guarded, the Brute holds the core");
        Assert(zx.Relics.Any(r => r.Zone == SurfaceZone.Factory && r.Kind == 1) && zx.Relics.Any(r => r.Zone == SurfaceZone.Cave && r.Kind == 2), "Reactor core and crystal heart wait inside");
        zx.Hp = 100f;
        zx.Pos = zx.Factory.ExitPos;
        zx.Update(0.02f, new SurfaceInput { Use = true });
        Assert(zx.Zone == SurfaceZone.Surface && Vector2.Distance(new(zx.Pos.X, zx.Pos.Z), new(zx.FactoryDoor.X, zx.FactoryDoor.Z)) < 5f, "[E] at the exit goes back outside the factory");
        zx.Pos = zx.CaveMouth;
        zx.Update(0.02f, new SurfaceInput { Use = true });
        Assert(zx.Zone == SurfaceZone.Cave && zx.Enemies.Any(e => e.Alive && e.Zone == SurfaceZone.Cave && e.Kind == SurfaceEnemyKind.Swarmer), "Cave mouth leads into a nest");
        zx.Hp = 100f;
        var coreRelic = zx.Relics.First(r => r.Zone == SurfaceZone.Cave);
        long beforeHeart = zx.RelicCashTenths;
        zx.Pos = coreRelic.Pos;
        Run(zx, 0.05f, default);
        Assert(coreRelic.Taken && zx.RelicCashTenths == beforeHeart + coreRelic.ValueTenths, "Crystal heart can be taken");
        zx.Pos = zx.Cave.ExitPos;
        zx.Update(0.02f, new SurfaceInput { Use = true });
        Assert(zx.Zone == SurfaceZone.Surface, "Back out of the cave");

        // Weapons on the pad against fixed sentry turrets
        var wx = new SurfaceExpedition(siteSys, cmd, seedOverride: 13);
        wx.BeamInTimer = 0f;
        wx.Enemies.Clear();
        wx.Pos = wx.PadPos;
        wx.Yaw = 0f;
        wx.Pitch = -0.04f;
        SurfaceEnemy Turret(float d)
        {
            var e = wx.SpawnEnemy(SurfaceEnemyKind.Turret, wx.Pos.X, wx.Pos.Z + d);
            e.Pos = new Vector3(wx.Pos.X, wx.Pos.Y + 0.1f, wx.Pos.Z + d);
            e.FireCd = 999f;
            return e;
        }
        var t1 = Turret(7f);
        var t2 = Turret(12f);
        Run(wx, 0.05f, new SurfaceInput { SelectWeapon = 4 });
        Assert(wx.Weapon == SurfaceWeapon.Rail && wx.SwitchTimer > 0f, "Key 4 picks the rail gun");
        Run(wx, 0.4f, default);
        int rail0 = wx.Ammo[3];
        Run(wx, 0.04f, new SurfaceInput { Fire = true });
        Assert(wx.Ammo[3] == rail0 - 1 && t1.Hp < t1.MaxHp && t2.Hp < t2.MaxHp, $"Rail slug pierces both turrets ({t1.Hp:F0}/{t2.Hp:F0})");
        Assert(wx.Fx.Any(f => f.Kind == 7), "Rail leaves a beam");
        t1.Hp = t1.MaxHp; t2.Hp = t2.MaxHp;
        Run(wx, 0.05f, new SurfaceInput { SelectWeapon = 2 });
        Run(wx, 1.6f, default);
        int sc0 = wx.Ammo[1];
        Run(wx, 0.04f, new SurfaceInput { Fire = true });
        Assert(wx.Weapon == SurfaceWeapon.Scatter && wx.Ammo[1] == sc0 - 1 && t1.MaxHp - t1.Hp > 2f * (t2.MaxHp - t2.Hp),
            $"Scatter pellets mostly stop at the first body ({wx.Weapon}, ammo {wx.Ammo[1]}/{sc0}, {t1.Hp:F0}/{t1.MaxHp:F0}, {t2.Hp:F0}/{t2.MaxHp:F0})");
        t1.Alive = false;
        t2.Hp = t2.MaxHp;
        Run(wx, 0.05f, new SurfaceInput { SelectWeapon = 3 });
        Run(wx, 1.0f, default);
        Run(wx, 0.04f, new SurfaceInput { Fire = true });
        Assert(wx.Bolts.Any(b => b.Kind == 3), "Plasma launcher fires a bolt");
        Run(wx, 1.2f, default);
        Assert(t2.Hp < t2.MaxHp && !wx.Bolts.Any(b => b.Kind == 3) && wx.Fx.Any(f => f.Kind == 4), $"Plasma bolt detonates on the turret ({t2.Hp:F0}/{t2.MaxHp:F0})");
        wx.Ammo[2] = 0;
        Run(wx, 1.2f, new SurfaceInput { Fire = true });
        Assert(wx.Weapon == SurfaceWeapon.Laser, "Empty launcher falls back to the laser rifle");
        wx.Update(0.02f, new SurfaceInput { CycleWeapon = 1 });
        Assert(wx.Weapon == SurfaceWeapon.Scatter, "Wheel skips to the next loaded weapon");
        int ammoBefore = wx.Ammo[1];
        var crate = new SurfacePickup { Zone = SurfaceZone.Surface, Kind = 0, Pos = wx.Pos };
        wx.Pickups.Add(crate);
        Run(wx, 0.05f, default);
        Assert(crate.Taken && wx.Ammo[1] > ammoBefore, "Ammo crate refills");
        wx.Hp = 40f;
        var kit = new SurfacePickup { Zone = SurfaceZone.Surface, Kind = 2, Pos = wx.Pos };
        wx.Pickups.Add(kit);
        Run(wx, 0.05f, default);
        Assert(kit.Taken && wx.Hp > 80f, "Med kit heals");

        // Every enemy type runs its AI in every zone without falling through the world
        foreach (var zone in new[] { SurfaceZone.Surface, SurfaceZone.Factory, SurfaceZone.Cave })
        {
            var ax = new SurfaceExpedition(siteSys, cmd, seedOverride: 14);
            ax.BeamInTimer = 0f;
            if (zone != SurfaceZone.Surface) ax.EnterZone(zone);
            ax.Enemies.Clear();
            Vector3 c0 = zone == SurfaceZone.Surface ? ax.Pos + new Vector3(0f, 0f, 14f) : ax.Interior!.RelicPos;
            foreach (var kind in Enum.GetValues<SurfaceEnemyKind>())
                ax.SpawnEnemy(kind, c0.X, c0.Z, zone);
            for (int i = 0; i < 300; i++) { ax.Hp = 100f; ax.Update(0.02f, default); }
            foreach (var e in ax.Enemies.Where(e => e.Alive))
            {
                float floor = ax.FloorAt(e.Pos.X, e.Pos.Z);
                Assert(float.IsFinite(e.Pos.X) && e.Pos.Y >= floor - 0.6f, $"{zone}: {e.Kind} stays above the floor ({e.Pos.Y:F1} vs {floor:F1})");
                if (zone != SurfaceZone.Surface) Assert(!ax.Interior!.SolidAt(e.Pos.X, e.Pos.Z), $"{zone}: {e.Kind} stays out of the walls");
            }
        }

        // Humanoids and the sniper: tracers, charge-up, cloaked stalkers
        var hx = new SurfaceExpedition(siteSys, cmd, seedOverride: 15);
        hx.BeamInTimer = 0f;
        hx.Enemies.Clear();
        hx.Pos = hx.PadPos;
        var raider = hx.SpawnEnemy(SurfaceEnemyKind.Raider, hx.Pos.X + 12f, hx.Pos.Z);
        raider.FireCd = 0f;
        Assert(raider.IsHumanoid && !raider.Flies, "Raiders are humanoid troopers");
        for (int i = 0; i < 50 && !hx.Bolts.Any(b => b.Kind == 6); i++) { hx.Hp = 100f; hx.Update(0.02f, default); }
        Assert(hx.Bolts.Any(b => b.Kind == 6), "Raider opens up with tracer bursts");
        hx.Enemies.Clear();
        hx.Bolts.Clear();
        // Pick a spot 25 m out with a clear view of the commander
        Vector3 sp = hx.Pos + new Vector3(25f, 0f, 0f);
        for (float ang = 0f; ang < MathF.Tau; ang += 0.3f)
        {
            Vector3 c = hx.Pos + new Vector3(MathF.Cos(ang) * 25f, 0f, MathF.Sin(ang) * 25f);
            c.Y = hx.Terrain.WalkHeightAt(c.X, c.Z);
            if (hx.LineOfSightWorld(c + new Vector3(0f, 1.15f, 0f), hx.Eye)) { sp = c; break; }
        }
        var sniper = hx.SpawnEnemy(SurfaceEnemyKind.Sniper, sp.X, sp.Z);
        sniper.FireCd = 0f;
        sniper.AwareTimer = 10f;
        float maxCharge = 0f;
        for (int i = 0; i < 150 && !hx.Bolts.Any(b => b.Kind == 5); i++) { hx.Hp = 100f; hx.Update(0.02f, default); maxCharge = MathF.Max(maxCharge, sniper.Charge); }
        Assert(maxCharge > 0.5f && hx.Bolts.Any(b => b.Kind == 5), $"Sniper charges ({maxCharge:F2}) then fires");
        var stalker = hx.SpawnEnemy(SurfaceEnemyKind.Stalker, hx.Pos.X + 30f, hx.Pos.Z + 30f);
        Assert(stalker.Cloak > 0.5f, "Stalkers start cloaked");
        hx.DamageEnemy(stalker, 1f);
        Assert(stalker.Charge > 0f && stalker.Aware, "Hitting a stalker breaks its cloak and alerts it");

        // Kryll incursion: mothership, kryllings, artefact
        var tx = new SurfaceExpedition(siteSys, cmd, seedOverride: 16);
        tx.BeamInTimer = 0f;
        tx.Enemies.Clear();
        var thg = tx.SpawnThargoidIncursion();
        Assert(thg.Kind == SurfaceEnemyKind.Thargoid && thg.Flies && thg.IsAlien && tx.ThargoidArrived, "Kryll drops in");
        Assert(tx.Enemies.Count(e => e.Kind == SurfaceEnemyKind.Thargon) == 2, "It brings two kryllings");
        Assert(thg.Pos.Y - tx.Terrain.HeightAt(thg.Pos.X, thg.Pos.Z) > 6f, "Kryll hovers high");
        for (int i = 0; i < 25; i++) { tx.Hp = 100f; tx.Update(0.02f, default); }
        Assert(tx.Enemies.Count(e => e.Kind == SurfaceEnemyKind.Thargon && e.Alive) == 3, "Kryll launches more kryllings");
        int relicsBefore = tx.Relics.Count;
        tx.DamageEnemy(thg, 1e6f);
        Assert(!thg.Alive && tx.Enemies.All(e => e.Kind != SurfaceEnemyKind.Thargon || !e.Alive), "Killing the mothership silences its kryllings");
        Assert(tx.Relics.Count == relicsBefore + 1 && tx.Relics[^1].Kind == 3, "Kryll drops an artefact");
        var art = tx.Relics[^1];
        tx.Pos = art.Pos;
        Run(tx, 0.05f, default);
        Assert(art.Taken, "Artefact can be picked up");
        var late = new SurfaceExpedition(siteSys, cmd, seedOverride: 17);
        if (late.ThargoidAt >= 0f)
        {
            late.BeamInTimer = 0f;
            late.Elapsed = late.ThargoidAt + 0.1f;
            Run(late, 0.1f, default);
            Assert(late.ThargoidArrived && late.Enemies.Any(e => e.Kind == SurfaceEnemyKind.Thargoid), "Incursion arrives on schedule");
        }

        // War mechs: close in, fire laser bursts, punch at close range; they guard the factory too
        var mx = new SurfaceExpedition(siteSys, cmd, seedOverride: 18);
        mx.BeamInTimer = 0f;
        mx.Enemies.Clear();
        mx.Pos = mx.PadPos;
        var mech = mx.SpawnEnemy(SurfaceEnemyKind.Mech, mx.Pos.X + 16f, mx.Pos.Z);
        mech.AwareTimer = 5f; mech.FireCd = 0f;
        Assert(!mech.IsHumanoid && !mech.Flies && mech.Label == "WAR MECH", "War mech is its own ground walker");
        for (int i = 0; i < 60 && !mx.Bolts.Any(); i++) { mx.Hp = 100f; mx.Update(0.02f, default); }
        Assert(mx.Bolts.Any(), "War mech fires on the commander");
        mech.Pos = mx.Pos + new Vector3(2f, 0f, 0f); mech.AttackCd = 0f; mx.Bolts.Clear();
        float hpBefore = mx.Hp = 100f;
        for (int i = 0; i < 5; i++) mx.Update(0.02f, default);
        Assert(mx.Hp < hpBefore - 8f, "War mech punches up close");
        Assert(new SurfaceExpedition(siteSys, cmd, seedOverride: 11).Enemies.Any(e => e.Kind == SurfaceEnemyKind.Mech && e.Zone == SurfaceZone.Factory)
            || new SurfaceExpedition(siteSys, cmd, seedOverride: 12).Enemies.Any(e => e.Kind == SurfaceEnemyKind.Mech), "War mechs are deployed");

        // Rigged model files ship next to the exe (procedural models stand in if they're missing)
        string md = Path.Combine(AppContext.BaseDirectory, "Assets", "Models");
        string[] modelFiles = ["Enemies/Enemy_Trilobite.gltf", "Enemies/Enemy_QuadShell.gltf", "Enemies/Enemy_EyeDrone.gltf",
            "Mechs/Mech_George.glb", "Mechs/Mech_Leela.glb", "Mechs/Mech_Mike.glb", "Mechs/Mech_Stan.glb",
            "Guns/Gun_Rifle.gltf", "Guns/Gun_Shotgun.glb", "Guns/Gun_Sniper.gltf"];
        foreach (var f in modelFiles) Assert(File.Exists(Path.Combine(md, f)), $"Model file {f} present");

        // Save round-trip keeps the unit and cooldowns
        string tmp = Path.Combine(Path.GetTempPath(), "alite_surface_verify.json");
        cmd.SaveToFile(tmp);
        var back = CommanderState.LoadFromFile(tmp);
        try { File.Delete(tmp); } catch { /* temp */ }
        Assert(back.HasHumanTeleport && back.SurfaceExpeditions == cmd.SurfaceExpeditions && back.SurfaceRelicsReadyAtJump.Count == 1, "Save keeps the teleport unit and site cooldowns");

        Console.WriteLine($"[PASS] Ground expeditions: {sites} surface sites, teleport lock, terrain, four weapons, factory & cave, 13 enemy types (rigged models), war mechs, Kryll incursion, relics, recall, death & abort verified.");
    }

    private static void RunGroundMissionVerification(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, StarSystem[] galaxy)
    {
        var lave = galaxy[7];
        using var audio = new AudioSynth();
        static void Tick(SurfaceExpedition ex, SurfaceInput input) => ex.Update(0.02f, input);
        static void Run(SurfaceExpedition ex, float seconds, SurfaceInput input)
        {
            for (float t = 0f; t < seconds && !ex.Finished; t += 0.02f) ex.Update(0.02f, input);
        }
        static void BeamUp(SurfaceExpedition ex)
        {
            if (ex.Zone != SurfaceZone.Surface) ex.EnterZone(SurfaceZone.Surface);
            ex.Pos = ex.PadPos;
            ex.Hp = 100f;
            Tick(ex, new SurfaceInput { Recall = true });
            Run(ex, 3f, default);
        }
        // Does the on-foot job the way a player would: walk onto the item, [E] at captives and charge points, shoot targets
        static void DoObjective(SurfaceExpedition ex, SurfaceObjective o)
        {
            switch (o.Task)
            {
                case SurfaceTask.Retrieve or SurfaceTask.Rescue or SurfaceTask.Sabotage:
                    foreach (var p in ex.ObjectivePoints.Where(p => p.Owner == o))
                    {
                        if (ex.Zone != p.Zone) ex.EnterZone(p.Zone);
                        ex.Pos = p.Pos;
                        ex.Hp = 100f;
                        Tick(ex, new SurfaceInput { Use = true });
                        Assert(p.Done, $"{o.Task} point at {p.Pos} in {p.Zone} could not be used");
                    }
                    break;
                case SurfaceTask.Eliminate:
                    Assert(o.Target is { Alive: true, MissionTarget: true, Kind: SurfaceEnemyKind.Heavy } && o.Target.MaxHp > 600f && o.Target.Label == o.Label,
                        "Named target is a tough, labelled heavy trooper");
                    ex.DamageEnemy(o.Target, 1e6f);
                    break;
                case SurfaceTask.BugHunt:
                    Assert(ex.ThargoidAt is >= 25f and <= 45f, $"Bug hunt schedules the Kryll early ({ex.ThargoidAt:F0}s)");
                    if (ex.Zone != SurfaceZone.Surface) ex.EnterZone(SurfaceZone.Surface);
                    ex.Elapsed = ex.ThargoidAt + 0.1f;
                    ex.Hp = 100f;
                    Tick(ex, default);
                    var t = ex.Enemies.First(e => e.Kind == SurfaceEnemyKind.Thargoid && e.Alive);
                    ex.DamageEnemy(t, 1e6f);
                    break;
                case SurfaceTask.Purge:
                    foreach (var e in ex.Enemies.Where(e => e.Alive && e.Kind != SurfaceEnemyKind.Thargon).Take(o.Need).ToList()) ex.DamageEnemy(e, 1e6f);
                    ex.Hp = 100f;
                    Tick(ex, default);
                    break;
            }
            Assert(o.Complete, $"{o.Task} objective did not complete ({o.Have}/{o.Need})");
        }
        static void CheckPoints(SurfaceExpedition ex)
        {
            foreach (var p in ex.ObjectivePoints)
            {
                if (p.Zone == SurfaceZone.Surface)
                    Assert(MathF.Abs(p.Pos.Y - ex.Terrain.HeightAt(p.Pos.X, p.Pos.Z)) < 0.8f && MathF.Abs(p.Pos.X) < SurfaceTerrain.Half - 20f && MathF.Abs(p.Pos.Z) < SurfaceTerrain.Half - 20f,
                        $"{p.Owner.Task} point sits on the ground inside the basin");
                else
                {
                    var inter = p.Zone == SurfaceZone.Factory ? ex.Factory : ex.Cave;
                    Assert(!inter.SolidAt(p.Pos.X, p.Pos.Z) && MathF.Abs(p.Pos.Y - inter.FloorAt(p.Pos.X, p.Pos.Z)) < 0.3f, $"{p.Owner.Task} point is on the {p.Zone} floor, not in a wall (solid={inter.SolidAt(p.Pos.X, p.Pos.Z)} y={p.Pos.Y:F2} floor={inter.FloorAt(p.Pos.X, p.Pos.Z):F2} at {p.Pos.X:F1},{p.Pos.Z:F1} cell={inter.Cell})");
                }
            }
        }

        // 1. Every ground contract: rocky target, free teleport unit, docking blocked until the job is done, site beacon, full run, payout
        int sitesAdded = 0;
        foreach (var cat in MissionEngine.GroundCategories)
        {
            for (int seed = 1; seed <= 4; seed++)
            {
                var c = CommanderAtTier(4);
                c.HasHumanTeleport = false;
                var o = MissionEngine.BuildContractOfCategory(c, lave, galaxy, cat, seed * 31)!;
                Assert(o?.MissionTemplate != null, $"{cat} failed to generate");
                var m = o!.MissionTemplate!;
                var site = galaxy[m.TargetSystemIndex];
                Assert(m.GroundTask != SurfaceTask.None && m.GroundIsPrimary && m.GroundSystemIndex == site.Index && MissionEngine.CanHostGroundOp(site),
                    $"{cat} needs a ground task on a rocky world");
                Assert(m.BriefingText.Contains("GROUND OP") && m.Objective == MissionObjectiveKind.TravelToSystem, $"{cat} briefing explains the ground op");
                Assert(MissionEngine.AcceptOffer(c, o, out string msg) && c.HasHumanTeleport && msg.Contains("TELEPORT"), $"{cat}: accepting fits a teleport unit ({msg})");

                var w = new SpaceWorld(blueprints, audio);
                long cash0 = c.CashTenths;
                MissionEngine.OnDocked(c, site, w);
                Assert(c.ActiveMissions.Contains(m) && c.CashTenths == cash0, $"{cat}: docking must not pay before the ground job");
                Assert(m.GetShortHudStatus(site.Index).Contains("TELEPORT DOWN") && m.GetShortHudStatus(lave.Index).Contains("GROUND OP"), $"{cat}: HUD points at the ground op");
                try
                {
                    SpaceWorld.MissionSiteRule = s => MissionEngine.GroundTaskIn(c, s.Index) != null;
                    w.LaunchFromStation(site);
                    Assert(w.HasLandingSite, $"{cat}: the mission world gets a landing site");
                    if (!SpaceWorld.SystemHasLandingSite(site)) sitesAdded++;
                }
                finally { SpaceWorld.MissionSiteRule = null; }

                c.CurrentSystemIndex = site.Index;
                var ex = new SurfaceExpedition(site, c, seedOverride: 20 + seed);
                ex.BeamInTimer = 0f;
                Assert(ex.Objectives.Count == 1 && ex.Objectives[0].MissionId == m.MissionId && ex.Objectives[0].Task == m.GroundTask
                    && ex.Message.StartsWith("GROUND OP"), $"{cat}: expedition builds the objective");
                CheckPoints(ex);
                DoObjective(ex, ex.Objectives[0]);
                BeamUp(ex);
                Assert(ex.Finished && ex.End == SurfaceEnd.Recalled, $"{cat}: beam-up from the pad");
                string sum = ex.ApplyResult(c, site.Index);
                Assert(m.GroundDone && m.IsReadyToTurnIn && sum.Contains("GROUND OP DONE") && MissionEngine.GroundTaskIn(c, site.Index) == null, $"{cat}: result marks the mission ({sum})");
                long cash1 = c.CashTenths;
                MissionEngine.OnDocked(c, site, w);
                Assert(!c.ActiveMissions.Contains(m) && c.CashTenths >= cash1 + m.RewardCreditsTenths, $"{cat}: pays out after the ground job");
            }
        }

        // 2. A retrieved item is lost if you die; freed captives are not
        {
            var c = CommanderAtTier(3);
            var m = MissionEngine.BuildContractOfCategory(c, lave, galaxy, MissionCategory.GroundRetrieval, 5)!.MissionTemplate!;
            c.ActiveMissions.Add(m);
            c.CurrentSystemIndex = m.GroundSystemIndex;
            var ex = new SurfaceExpedition(galaxy[m.GroundSystemIndex], c, seedOverride: 40);
            ex.BeamInTimer = 0f;
            DoObjective(ex, ex.Objectives[0]);
            Assert(ex.Objectives[0].Complete && ex.Objectives[0].NeedsExtraction, "Item picked up");
            ex.Hp = -100f;
            Run(ex, 4f, default);
            string sum = ex.ApplyResult(c, m.GroundSystemIndex);
            Assert(ex.End == SurfaceEnd.Died && !m.GroundDone && !m.IsReadyToTurnIn && sum.Contains("LOST"), $"Dying loses the item ({sum})");

            var r = MissionEngine.BuildContractOfCategory(c, lave, galaxy, MissionCategory.HostageRescue, 6)!.MissionTemplate!;
            c.ActiveMissions.Add(r);
            var rx = new SurfaceExpedition(galaxy[r.GroundSystemIndex], c, seedOverride: 41);
            rx.BeamInTimer = 0f;
            var ro = rx.Objectives.Single(o => o.MissionId == r.MissionId);
            Assert(ro.Need >= 2 && rx.ObjectivePoints.Count(p => p.Owner == ro) == ro.Need, "One captive per hostage");
            DoObjective(rx, ro);
            rx.Hp = -100f;
            Run(rx, 4f, default);
            rx.ApplyResult(c, r.GroundSystemIndex);
            Assert(r.GroundDone && r.IsReadyToTurnIn, "Freed captives count even if the commander is dragged out half-dead");
        }

        // 3. Existing contracts with a ground leg: both parts needed
        var legCats = new[] { MissionCategory.BlackBoxSalvage, MissionCategory.SearchAndRescue, MissionCategory.PirateNest, MissionCategory.ProspectingSurvey, MissionCategory.Assassination };
        int legs = 0;
        foreach (var cat in legCats)
        {
            var c = CommanderAtTier(3);
            c.LegalScore = 20;
            var from = cat == MissionCategory.Assassination ? galaxy.First(s => s.Government == 0) : lave;
            MissionInstance? m = null;
            int plain = 0;
            for (int seed = 0; seed < 40; seed++)
            {
                var t = MissionEngine.BuildContractOfCategory(c, from, galaxy, cat, seed)!.MissionTemplate!;
                if (t.GroundTask == SurfaceTask.None) plain++;
                else m ??= t;
            }
            Assert(m != null && plain > 0, $"{cat}: some contracts get a ground leg, some don't (plain {plain}/40)");
            Assert(!m!.GroundIsPrimary && m.GroundSystemIndex == m.TargetSystemIndex && m.BriefingText.Contains("GROUND OP"), $"{cat}: ground leg at the target world");
            legs++;
            Assert(MissionEngine.AcceptOffer(c, new BarPatronOffer { MissionTemplate = m, OfferId = m.MissionId }, out _), $"{cat}: accept");
            m.IsReadyToTurnIn = true;   // space part done
            var w = new SpaceWorld(blueprints, audio);
            MissionEngine.OnDocked(c, galaxy[m.TurnInSystemIndex], w);
            Assert(c.ActiveMissions.Contains(m) && m.GetShortHudStatus(m.TurnInSystemIndex == m.GroundSystemIndex ? lave.Index : m.GroundSystemIndex).Contains(m.GroundSystemIndex == m.TurnInSystemIndex ? "GROUND OP" : "TELEPORT"),
                $"{cat}: space part alone doesn't finish it");
            c.CurrentSystemIndex = m.GroundSystemIndex;
            var ex = new SurfaceExpedition(galaxy[m.GroundSystemIndex], c, seedOverride: 50);
            ex.BeamInTimer = 0f;
            CheckPoints(ex);
            DoObjective(ex, ex.Objectives.Single());
            BeamUp(ex);
            ex.ApplyResult(c, m.GroundSystemIndex);
            long cash = c.CashTenths;
            MissionEngine.OnDocked(c, galaxy[m.TurnInSystemIndex], w);
            Assert(!c.ActiveMissions.Contains(m) && c.CashTenths > cash, $"{cat}: both parts done -> paid");
        }

        // 4. Story chapters with a ground leg
        int storyLegs = 0;
        foreach (int act in new[] { 2, 4, 6 })
        {
            var c = CreateEquippedTestCommander($"ACT{act}_GROUND");
            c.StoryAct = act;
            var o = MissionEngine.GenerateBarOffers(c, galaxy[c.CurrentSystemIndex], galaxy).FirstOrDefault(x => x.IsStory && x.StoryAct == act);
            Assert(o?.MissionTemplate != null, $"Act {act} offer");
            var m = o!.MissionTemplate!;
            bool rocky = MissionEngine.CanHostGroundOp(galaxy[m.TargetSystemIndex]);
            Assert(rocky == (m.GroundTask != SurfaceTask.None), $"Act {act}: ground leg exactly when the target world is rocky");
            if (rocky)
            {
                Assert(o.DetailText.Contains("GROUND OP"), $"Act {act} briefing names the ground op");
                storyLegs++;
            }
        }
        Assert(storyLegs >= 2, $"Story acts with a ground leg: {storyLegs}");

        // 5. Saves keep the ground job
        {
            var c = CommanderAtTier(2);
            var o = MissionEngine.BuildContractOfCategory(c, lave, galaxy, MissionCategory.GroundSabotage, 9)!;
            MissionEngine.AcceptOffer(c, o, out _);
            string tmp = Path.Combine(Path.GetTempPath(), "alite_ground_verify.json");
            c.SaveToFile(tmp);
            var back = CommanderState.LoadFromFile(tmp);
            try { File.Delete(tmp); } catch { /* temp */ }
            var bm = back.ActiveMissions.Single();
            var om = o.MissionTemplate!;
            Assert(bm.GroundTask == om.GroundTask && bm.GroundSystemIndex == om.GroundSystemIndex && bm.GroundZone == om.GroundZone
                && bm.GroundCount == om.GroundCount && bm.GroundLabel == om.GroundLabel && bm.GroundIsPrimary && !bm.GroundDone, "Save keeps the ground job");
            Assert(new MissionInstance().GroundSystemIndex == -1 && !MissionEngine.GroundPending(new MissionInstance()), "Old saves: no ground job");
        }

        Console.WriteLine($"[PASS] Ground missions: {MissionEngine.GroundCategories.Length} on-foot contracts, {legs} contracts and {storyLegs} story acts with ground legs, item loss on death, mission landing sites (+{sitesAdded}) verified.");
    }

    private static void RunMissionJumpVerification(StarSystem[] galaxy)
    {
        var lave = galaxy[7];
        var cmd = CommanderState.CreateDefault("HOPPER", CommanderGender.Female);
        cmd.CurrentSystemIndex = lave.Index;
        // Main story: act N lies N jumps from the giver, the finale is in the next galaxy
        for (int act = 1; act <= 6; act++)
        {
            cmd.StoryAct = act;
            var o = MissionEngine.BuildStoryOffer(cmd, lave, galaxy);
            Assert(o?.MissionTemplate != null, $"Story act {act} offer missing");
            var t = galaxy[o!.MissionTemplate!.TargetSystemIndex];
            int j = MissionEngine.JumpsBetween(lave, t, galaxy);
            Assert(j == act && o.MissionTemplate.JumpsAway == act, $"Story act {act} should be {act} jumps away, got {j} ({t.Name})");
            Assert(o.SummaryTag.Contains(MissionEngine.JumpsLabel(act)), $"Story act {act} offer should say {MissionEngine.JumpsLabel(act)}");
            Console.WriteLine($"  Story act {act}: {t.Name}, {j} jump(s), {StarSystem.DistanceLightYears(lave, t):F1} LY direct");
        }
        cmd.StoryAct = 7;
        var fin = MissionEngine.BuildStoryOffer(cmd, lave, galaxy);
        Assert(fin?.MissionTemplate != null, "Story finale offer missing");
        var fm = fin!.MissionTemplate!;
        Assert(fm.GalaxyNumber == 1 && fm.JumpsAway == -1 && fin.SummaryTag.Contains("NEXT GALAXY"), "Story finale must lie in the next galaxy");
        var g2 = GalaxyGenerator.GenerateGalaxy(1);
        Assert(MissionEngine.JumpsBetween(g2[0], g2[fm.TargetSystemIndex], g2) == 1, "Finale should be one jump from the galactic arrival point");
        Assert(MissionEngine.AcceptOffer(cmd, fin, out _) && cmd.HasGalacticHyperdrive, "Accepting the finale must fit a galactic hyperdrive");
        Console.WriteLine($"  Story act 7: galaxy 2, {fm.TargetSystemName}");

        // Contracts and side arcs: 1..3 jumps, and every distance actually turns up
        var seen = new int[4];
        var c2 = CommanderState.CreateDefault("HOPPER2", CommanderGender.Male);
        c2.KillPoints = 2000;
        foreach (var sys in galaxy.Take(80))
        {
            c2.CurrentSystemIndex = sys.Index;
            foreach (var o in MissionEngine.GenerateBarOffers(c2, sys, galaxy))
            {
                if (o.MissionTemplate == null || o.IsStory || o.IsSpecial) continue;
                int j = o.MissionTemplate.JumpsAway;
                Assert(j >= 1 && j <= 3, $"Contract {o.Headline} is {j} jumps away (want 1-3)");
                Assert(MissionEngine.JumpsBetween(sys, galaxy[o.TargetSystemIndex], galaxy) == j, "Contract jump count must match the route");
                seen[j]++;
            }
        }
        Assert(seen[1] > 0 && seen[2] > 0 && seen[3] > 0, $"Contracts should span 1-3 jumps (seen {seen[1]}/{seen[2]}/{seen[3]})");
        Console.WriteLine($"  Contracts by jumps: 1={seen[1]} 2={seen[2]} 3={seen[3]}");
        Console.WriteLine("Mission jump distances: OK");
    }

    private static void RunDifficultyVerification(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, StarSystem[] galaxy)
    {
        var levels = new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard };
        for (int i = 1; i < levels.Length; i++)
        {
            Difficulty a = levels[i - 1], b = levels[i];
            Assert(DifficultyRules.IncomingDamage(b) > DifficultyRules.IncomingDamage(a)
                && DifficultyRules.EnemyHull(b) > DifficultyRules.EnemyHull(a)
                && DifficultyRules.EnemyFireInterval(b) < DifficultyRules.EnemyFireInterval(a)
                && DifficultyRules.EncounterInterval(b) < DifficultyRules.EncounterInterval(a)
                && DifficultyRules.RewardMult(b) > DifficultyRules.RewardMult(a), $"{b} should be harder and pay more than {a}");
        }
        Assert(DifficultyRules.IncomingDamage(Difficulty.Easy) == 1f && DifficultyRules.RewardMult(Difficulty.Easy) == 1f
            && DifficultyRules.EnemyHull(Difficulty.Easy) == 1f, "Easy is the original balance");

        // Old saves (no Difficulty field) load as Easy; a chosen difficulty survives save/load
        string tmp = Path.Combine(Path.GetTempPath(), $"alite_diff_{Environment.ProcessId}.json");
        var hard = CommanderState.CreateDefault("HARDY");
        hard.Difficulty = Difficulty.Hard;
        hard.SaveToFile(tmp);
        Assert(CommanderState.LoadFromFile(tmp).Difficulty == Difficulty.Hard, "Difficulty should be saved with the commander");
        var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(tmp))!.AsObject();
        node.Remove("Difficulty");
        File.WriteAllText(tmp, node.ToJsonString());
        Assert(CommanderState.LoadFromFile(tmp).Difficulty == Difficulty.Easy, "Saves from before difficulty load as Easy");
        File.Delete(tmp);

        // Rewards: identical cantina, Hard pays ~60% more than Easy
        var lave = galaxy[7];
        long Pay(Difficulty d)
        {
            var c = CommanderState.CreateDefault("PAY");
            c.Difficulty = d;
            return MissionEngine.GenerateBarOffers(c, lave, galaxy).Where(o => o.MissionTemplate != null).Sum(o => o.MissionTemplate!.RewardCreditsTenths);
        }
        long easyPay = Pay(Difficulty.Easy), hardPay = Pay(Difficulty.Hard);
        double ratio = hardPay / (double)Math.Max(1, easyPay);
        Assert(easyPay > 0 && ratio > 1.5 && ratio < 1.7, $"Hard contracts should pay ~1.6x Easy ({easyPay} vs {hardPay}, x{ratio:F2})");

        // Combat: tougher enemies, more damage taken, bigger bounties
        using var audio = new AudioSynth();
        var w = new SpaceWorld(blueprints, audio);
        w.EnterSystemAfterHyperspace(lave);
        w.LaunchFromStation(lave);
        var hc = CommanderState.CreateDefault("HARDY");
        hc.Difficulty = Difficulty.Hard;
        w.Update(0.02f, hc, lave, (_, _) => { }, () => { }, () => { });
        Assert(MathF.Abs(w.IncomingDamageScale - DifficultyRules.IncomingDamage(Difficulty.Hard)) < 0.01f, $"Hard should scale incoming damage ({w.IncomingDamageScale})");
        hc.HasShieldEnhancer = true;
        w.Update(0.02f, hc, lave, (_, _) => { }, () => { }, () => { });
        Assert(MathF.Abs(w.IncomingDamageScale - DifficultyRules.IncomingDamage(Difficulty.Hard) * 0.7f) < 0.01f, $"Shield Enhancer should cut incoming damage by 30% ({w.IncomingDamageScale})");
        hc.HasShieldEnhancer = false;
        w.Update(0.02f, hc, lave, (_, _) => { }, () => { }, () => { });
        var enh = MarketDatabase.Equipment.Single(e => e.Id == EquipmentId.ShieldEnhancer);
        Assert(enh.PriceTenths == 40000, "Shield Enhancer costs 4000 Cr");
        var krait = w.SpawnShip(ShipType.Krait, new Vector3(0f, 0f, 3000f), hostile: true);
        Assert(MathF.Abs(krait.Energy - krait.Blueprint.MaxEnergy * DifficultyRules.EnemyHull(Difficulty.Hard)) < 1f, "Hard enemies have tougher hulls");
        var rock = w.SpawnShip(ShipType.Asteroid, new Vector3(0f, 500f, 3000f), hostile: false);
        Assert(MathF.Abs(rock.Energy - rock.Blueprint.MaxEnergy) < 1f, "Rocks are not hardened");
        long cash0 = hc.CashTenths;
        w.KillForTest(krait, hc);
        Assert(hc.CashTenths - cash0 == DifficultyRules.ScaleReward(krait.Blueprint.BountyTenths, Difficulty.Hard), "Hard bounties pay more");
        // Ship-model option cycles Remastered -> Classic -> Wireframe and keeps the shaded choice under Wireframe
        bool rem0 = HullRemaster.UseRemastered, wf0 = HullRemaster.WireframeShips;
        HullRemaster.ModelChoice = 0;
        Assert(HullRemaster.ModelChoice == 0 && HullRemaster.UseRemastered && !HullRemaster.WireframeShips, "Remastered model choice");
        HullRemaster.ModelChoice = 1;
        Assert(HullRemaster.ModelChoice == 1 && !HullRemaster.UseRemastered && !HullRemaster.WireframeShips, "Classic model choice");
        HullRemaster.ModelChoice = 2;
        Assert(HullRemaster.ModelChoice == 2 && HullRemaster.WireframeShips && HullRemaster.Get(ShipType.CobraMk3) == null, "Wireframe model choice");
        Assert((HullRemaster.ModelChoice + 1) % 3 == 0, "[I] cycles back to Remastered after Wireframe");
        HullRemaster.UseRemastered = rem0; HullRemaster.WireframeShips = wf0;

        // Autosave on dock goes to its own file, never over the manual "{name}.json" save
        Assert(CommanderState.AutosaveFileName("Jameson") == "jameson_autosave.json"
            && CommanderState.AutosaveFileName("Jameson") != "jameson.json", "Autosave must use its own file name");
        Assert(!CommanderState.AutosaveFileName("A/B:C?").Any(ch => Path.GetInvalidFileNameChars().Contains(ch)), "Autosave name must be a valid file name");
        string autoTmp = Path.Combine(Path.GetTempPath(), CommanderState.AutosaveFileName($"auto{Environment.ProcessId}"));
        hard.SaveToFile(autoTmp);
        Assert(CommanderState.LoadFromFile(autoTmp).Difficulty == Difficulty.Hard, "Autosaves load like manual saves");
        File.Delete(autoTmp);

        // Death: the Cobra explodes on screen for a few seconds before the game hands over to the title
        {
            var dw = new SpaceWorld(blueprints, audio);
            dw.EnterSystemAfterHyperspace(lave);
            dw.LaunchFromStation(lave);
            dw.Entities.RemoveAll(e => !e.IsStation);
            var dc = CommanderState.CreateDefault("DOOMED");
            bool died = false;
            for (int i = 0; i < 4; i++) dw.EnergyBanks[i] = 0f;
            dw.Update(0.02f, dc, lave, (_, _) => { }, () => { }, () => died = true);
            Assert(dw.IsDying && !died && dw.IsThirdPerson, "Destruction should start the death sequence (chase cam), not cut to the title");
            Assert(dw.MistClouds.Count >= 10 && dw.Entities.Count(e => e.Type == ShipType.AlloyPlate) >= 8 && dw.Explosions.Count > 30,
                "The Drifter should blow apart: fireballs, sparks and tumbling hull plates");
            Assert(!dw.BeginHyperspaceCountdown(lave.Index + 1, false, lave, galaxy[lave.Index + 1], 0), "No hyperspace from a wreck");
            for (float t = 0f; t < 2f; t += 0.05f) dw.Update(0.05f, dc, lave, (_, _) => { }, () => { }, () => died = true);
            Assert(dw.IsDying && !died, "The explosion should play for a few seconds");
            for (float t = 0f; t < SpaceWorld.DeathSequenceSeconds; t += 0.05f) dw.Update(0.05f, dc, lave, (_, _) => { }, () => { }, () => died = true);
            Assert(died && !dw.IsDying, "After the explosion the game hands over to the title as before");
        }

        // Docking computer from every side of the station: route around, never through
        var ap = RunAutopilotDockingProbe(blueprints, lave);
        Assert(ap.crashed == 0 && ap.docked == 8, $"Docking computer must dock from every side without hitting the station: {ap.report}");
        Console.WriteLine($"Docking computer: {ap.report}");

        // Balance: a pilot who just sits there must die on Normal and Hard (Hard faster), but survives on Easy
        var duo = new[] { ShipType.Sidewinder, ShipType.Krait };
        float easyT = SittingDuckSeconds(blueprints, lave, Difficulty.Easy, duo, 150f);
        float normT = (SittingDuckSeconds(blueprints, lave, Difficulty.Normal, duo, 300f) + SittingDuckSeconds(blueprints, lave, Difficulty.Normal, duo, 300f)) / 2f;
        float hardT = (SittingDuckSeconds(blueprints, lave, Difficulty.Hard, duo, 300f) + SittingDuckSeconds(blueprints, lave, Difficulty.Hard, duo, 300f)) / 2f;
        Assert(easyT >= 150f, $"Easy keeps the original forgiving balance (died after {easyT:F0}s)");
        Assert(normT < 150f, $"Normal: two pirates must be able to kill a pilot who just sits there (took {normT:F0}s)");
        Assert(hardT < normT && hardT < 60f, $"Hard must be deadlier than Normal ({hardT:F0}s vs {normT:F0}s)");
        Console.WriteLine($"Difficulty: Easy = original; sitting duck vs 2 pirates dies in {normT:F0}s (Normal) / {hardT:F0}s (Hard); contracts x{ratio:F2} pay on Hard; saved per commander.");
    }

    private static void RunWitchspaceVerification(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, StarSystem[] galaxy)
    {
        using var audio = new AudioSynth();
        var lave = galaxy[7];
        var dest = galaxy.Where(s => s.Index != lave.Index).OrderBy(s => StarSystem.DistanceLightYears(lave, s)).First();

        // The roll: about 4% of normal jumps misjump, galactic jumps never
        var roll = new SpaceWorld(blueprints, audio);
        roll.EnterSystemAfterHyperspace(lave);
        roll.LaunchFromStation(lave);
        int mis = 0, galMis = 0;
        for (int i = 0; i < 4000; i++)
        {
            roll.StartHyperspace(dest.Index, false, lave, dest);
            if (roll.PendingMisjump) mis++;
            roll.StartHyperspace(lave.Index, true, lave, null);
            if (roll.PendingMisjump) galMis++;
        }
        Assert(mis is > 100 and < 230 && galMis == 0, $"Misjumps should be ~4% of normal jumps and never galactic ({mis}/4000, galactic {galMis})");

        // A forced misjump: the tunnel glitches, then the ship drops into witchspace among Thargoids
        var cmd = CommanderState.CreateDefault("LOST");
        var w = new SpaceWorld(blueprints, audio);
        w.EnterSystemAfterHyperspace(lave);
        w.LaunchFromStation(lave);
        w.ForceNextMisjump = true;
        w.StartHyperspace(dest.Index, false, lave, dest);
        Assert(w.PendingMisjump, "Forced misjump should be pending during the tunnel");
        bool arrived = false;
        for (int k = 0; k < 100 && !arrived; k++)
            w.Update(0.05f, cmd, lave, (idx, gal) => { w.EnterSystemAfterHyperspace(galaxy[idx], w.PendingMisjump); arrived = true; }, () => { }, () => { });
        Assert(arrived && w.InWitchspace && !w.PendingMisjump, "The misjump should drop the ship into witchspace");
        var raiders = w.Entities.Where(e => SpaceWorld.HasThargoidMist(e.Type) && e.Hostile).ToList();
        Assert(raiders.Count == 3, $"Witchspace should hold a Kryll ambush ({raiders.Count})");
        Assert(w.PlanetPos.Length() > 500000f && w.SunPos.Length() > 500000f, "No planet or sun in witchspace");
        Assert(w.MistClouds.Count >= 14, "Witchspace should be full of drifting green gas");
        Assert(!w.TryEmergencyJump(dest), "No emergency jump while Kryll are around");
        Assert(!w.InSystemJumpNow(cmd), "The in-system jump drive has nothing to lock onto in witchspace");

        long cash0 = cmd.CashTenths;
        long bounties = raiders.Sum(r => (long)r.Blueprint.BountyTenths);
        foreach (var r in raiders) w.KillForTest(r, cmd);
        int alien = w.Entities.Count(e => e.IsCanister && e.CommodityIndex == SpaceWorld.AlienItemsIndex);
        Assert(alien >= 5, $"Kryll kills in witchspace should leave alien items (2 per Kryll, 1 per Krylling; got {alien})");
        for (int k = 0; k < 60; k++) w.Update(0.05f, cmd, dest, (_, _) => { }, () => { }, () => { });
        long bonus = cmd.CashTenths - cash0 - bounties;
        Assert(w.WitchspaceCleared && cmd.WitchspaceSurvived == 1, "Clearing witchspace should be recorded");
        Assert(bonus > 0 && bonus <= SpaceWorld.WitchspaceBonusTenths, $"Clearing witchspace pays a standing-scaled GalCop bonus ({bonus})");

        int fuel0 = cmd.FuelTenths;
        Assert(w.TryEmergencyJump(dest) && w.IsHyperspaceCountingDown, "Once clear, H starts the free emergency jump");
        bool out1 = false, misAgain = true;
        for (int k = 0; k < 200 && !out1; k++)
            w.Update(0.05f, cmd, dest, (idx, gal) => { misAgain = w.PendingMisjump; w.EnterSystemAfterHyperspace(galaxy[idx], w.PendingMisjump); out1 = idx == dest.Index; }, () => { }, () => { });
        Assert(out1 && !misAgain && !w.InWitchspace && cmd.FuelTenths == fuel0, "The emergency jump is free, never misjumps and reaches the intended system");

        // After the Bridge ending, Wardens may meet you instead
        var cw = CommanderState.CreateDefault("BRIDGED");
        cw.StoryEnding = "BRIDGE";
        var ww = new SpaceWorld(blueprints, audio) { StoryEndingForPoi = "BRIDGE", ForceWardens = true };
        ww.EnterSystemAfterHyperspace(dest, witchspaceMisjump: true);
        ww.Update(0.05f, cw, dest, (_, _) => { }, () => { }, () => { });
        Assert(ww.WitchspaceWardens && ww.Hail?.Kind == HailKind.Warden, "Wardens should hail in witchspace after the Bridge");
        Assert(!ww.Entities.Any(e => e.Hostile), "Wardens do not attack");
        Assert(ww.AnswerHail(2) && ww.Entities.Any(e => e.IsCanister && e.CommodityIndex == SpaceWorld.AlienItemsIndex), "A Warden gift is alien items");
        Assert(ww.AnswerHail(0), "Ask the Wardens for the way out");
        for (int k = 0; k < 160; k++) ww.Update(0.05f, cw, dest, (_, _) => { }, () => { }, () => { });
        Assert(ww.WitchspaceCleared && cw.WitchspaceSurvived == 1 && !ww.Entities.Any(e => e.Hostile), "The Wardens guide you out peacefully");

        var nw = new SpaceWorld(blueprints, audio) { ForceWardens = true };
        nw.EnterSystemAfterHyperspace(dest, witchspaceMisjump: true);
        Assert(!nw.WitchspaceWardens && nw.Entities.Count(e => e.Hostile) == 3, "Without the Bridge ending it is always an ambush");
        Console.WriteLine($"Witchspace: {mis / 40.0:F1}% misjumps, ambush + alien items + bonus, free emergency jump, Bridge Wardens.");
    }

    private static void RunMistVerification(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, StarSystem[] galaxy)
    {
        using var audio = new AudioSynth();
        var cmd = CommanderState.CreateDefault("MISTY");
        var w = new SpaceWorld(blueprints, audio);
        w.EnterSystemAfterHyperspace(galaxy[7]);
        w.Entities.RemoveAll(e => !e.IsStation);

        Assert(SpaceWorld.HasThargoidMist(ShipType.Thargoid) && SpaceWorld.HasThargoidMist(ShipType.Thargon)
            && !SpaceWorld.HasThargoidMist(ShipType.Viper), "Only Kryll-family craft wear the green mist");

        var viper = w.SpawnShip(ShipType.Viper, new Vector3(0f, 0f, 1500f), hostile: false);
        int sparks0 = w.Explosions.Count;
        w.DestroyMissionEntity(viper, cmd);
        Assert(w.MistClouds.Count >= 5 && w.Explosions.Count - sparks0 >= 36 && w.Shockwaves.Count >= 2,
            $"A ship kill should be a layered explosion (clouds {w.MistClouds.Count}, sparks {w.Explosions.Count - sparks0}, rings {w.Shockwaves.Count})");
        Assert(w.MistClouds.Any(m => m.Delay > 0f), "Bigger kills should have delayed secondary blasts");
        Assert(!w.MistClouds.Any(m => m.Color == SpaceWorld.ThargoidMistColor), "A human ship leaves no Kryll mist");
        w.MistClouds.Clear();

        var thargoid = w.SpawnShip(ShipType.Thargoid, new Vector3(200f, 0f, 1800f), hostile: false);
        w.DestroyMissionEntity(thargoid, cmd);
        int MistIdx() => w.MistClouds.FindIndex(m => m.Color == SpaceWorld.ThargoidMistColor);
        Assert(MistIdx() >= 0, "A destroyed Kryll should leave a glowing mist cloud");
        Assert(w.MistClouds.Where(m => m.Color != SpaceWorld.ThargoidMistColor).All(m => m.Color.Y >= m.Color.X),
            "Kryll explosions burn green, not orange");
        var cloud = w.MistClouds[MistIdx()];
        var (r0, i0) = SpaceWorld.MistCloudState(cloud);
        Assert(Vector3.Distance(cloud.Pos, new Vector3(200f, 0f, 1800f)) < 1f, "The cloud forms where the Kryll died");

        for (int k = 0; k < 100; k++) w.Update(0.05f, cmd, galaxy[7], (_, _) => { }, () => { }, () => { });   // 5 s
        Assert(MistIdx() >= 0, "The cloud should linger for a while");
        var (r1, i1) = SpaceWorld.MistCloudState(w.MistClouds[MistIdx()]);
        Assert(r1 > r0 * 1.5f && i1 > 0.1f, $"The cloud should spread out while still glowing (r {r0:F0}->{r1:F0}, i {i1:F2})");

        w.ApplyWorldRotation(Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI));
        Assert(w.MistClouds[MistIdx()].Pos.Z < 0f, "Clouds turn with the world like every other object");

        for (int k = 0; k < 220; k++) w.Update(0.05f, cmd, galaxy[7], (_, _) => { }, () => { }, () => { });   // +11 s
        Assert(w.MistClouds.Count == 0, "The cloud should fade away");

        // Damage smoke: a healthy ship stays clean, a wrecked one trails hot red smoke behind it
        var healthy = w.SpawnShip(ShipType.Viper, new Vector3(-300f, 0f, 1600f), hostile: false);
        var wreck = w.SpawnShip(ShipType.Python, new Vector3(300f, 0f, 1600f), hostile: false);
        healthy.Speed = wreck.Speed = 0f;
        wreck.Energy = wreck.Blueprint.MaxEnergy * 0.15f;
        for (int k = 0; k < 40; k++)
        {
            healthy.Speed = wreck.Speed = 0f;
            healthy.Energy = healthy.Blueprint.MaxEnergy;
            w.Update(0.05f, cmd, galaxy[7], (_, _) => { }, () => { }, () => { });
        }
        var smoke = w.MistClouds.Where(m => m.Color == SpaceWorld.SmokeHot).ToList();
        Assert(smoke.Count >= 5, $"A badly damaged ship should trail smoke ({smoke.Count} puffs)");
        Assert(smoke.All(m => Vector3.Distance(m.Pos, wreck.Position) < Vector3.Distance(m.Pos, healthy.Position)),
            "Only the damaged ship smokes");
        Assert(smoke.All(m => m.ColorEnd.X > m.ColorEnd.Y * 3f), "Damage smoke is red");
        w.Entities.Remove(healthy); w.Entities.Remove(wreck);

        w.SpawnMistCloud(Vector3.UnitZ * 900f, 300f, new Vector3(1f, 0.3f, 0.2f), life: 5f);
        w.EnterSystemAfterHyperspace(galaxy[7]);
        Assert(w.MistClouds.Count == 0, "Arriving in a new system clears old clouds");
        Console.WriteLine("Glow mist: Kryll aura, layered explosions, red damage smoke; clouds spread, drift with the world and fade.");
    }

    private static void RunJumpVerification(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, StarSystem[] galaxy)
    {
        using var audio = new AudioSynth();
        var lave = galaxy[7];
        var cmd = CommanderState.CreateDefault("JUMPER");
        SpaceWorld Fresh()
        {
            var w = new SpaceWorld(blueprints, audio);
            w.EnterSystemAfterHyperspace(lave);
            w.Entities.RemoveAll(e => !e.IsStation);
            return w;
        }
        int Run(SpaceWorld w, CommanderState c, out bool sawInterdiction)
        {
            sawInterdiction = false;
            int frames = 0;
            while (w.InSystemJumpActive && frames++ < 400)
            {
                w.UpdateInSystemJump(0.02f, c, lave);
                sawInterdiction |= w.InSystemJumpInterdicted;
            }
            return frames;
        }

        // A clean jump: nothing moves while spooling, the world moves during the tunnel, it completes in ~2.3 s
        var w1 = Fresh();
        float z0 = w1.PlanetPos.Z;
        Assert(w1.TryInSystemJump(cmd, lave, forceInterdict: false) && w1.InSystemJumpActive, "J should start the jump sequence");
        w1.UpdateInSystemJump(0.5f, cmd, lave);
        Assert(MathF.Abs(w1.PlanetPos.Z - z0) < 1f, "Nothing should move while the drive spools");
        Assert(audio.IsSpoolSounding, "The drive whine should play while spooling");
        w1.UpdateInSystemJump(0.45f, cmd, lave);
        Assert(!audio.IsSpoolSounding, "The spool whine must stop once the ship enters the tunnel");
        int frames = Run(w1, cmd, out bool inter1);
        Assert(!w1.InSystemJumpActive && !inter1 && w1.PlanetPos.Z < z0 - 3000f, $"A clean jump should carry the ship thousands of metres (moved {z0 - w1.PlanetPos.Z:F0})");
        Assert(frames * 0.02f < SpaceWorld.JumpSpoolSeconds + SpaceWorld.JumpTransitSeconds + 0.2f, "The jump sequence should take a couple of seconds");
        Assert(!w1.Entities.Any(e => e.AttackReason == "INTERDICTION"), "A clean jump spawns nobody");
        float fullJump = z0 - w1.PlanetPos.Z;

        // Cancel while spooling
        var w2 = Fresh();
        float z2 = w2.PlanetPos.Z;
        w2.TryInSystemJump(cmd, lave, forceInterdict: false);
        w2.UpdateInSystemJump(0.3f, cmd, lave);
        Assert(!w2.TryInSystemJump(cmd, lave) && !w2.InSystemJumpActive && MathF.Abs(w2.PlanetPos.Z - z2) < 1f, "Pressing J again while spooling cancels the jump");
        Assert(!audio.IsSpoolSounding, "Cancelling must silence the spool whine");

        // Interdiction: pulled out part-way, raiders appear and attack
        var w3 = Fresh();
        float z3 = w3.PlanetPos.Z;
        Assert(w3.TryInSystemJump(cmd, lave, forceInterdict: true), "Interdicted jump should still start");
        Run(w3, cmd, out bool inter3);
        float moved = z3 - w3.PlanetPos.Z;
        var raiders = w3.Entities.Where(e => e.AttackReason == "INTERDICTION").ToList();
        Assert(inter3 && raiders.Count >= 1 && raiders.All(r => r.Hostile && r.Position.Length() < 2600f), "Interdiction should drop hostile raiders right next to you");
        Assert(moved > 500f && moved < fullJump * 0.8f, $"Interdiction should cut the jump short (moved {moved:F0} of {fullJump:F0})");
        Assert(!audio.IsSpoolSounding, "An interdiction must silence the spool whine");
        Assert(!w3.TryInSystemJump(cmd, lave, forceInterdict: false), "Raiders close by mass-lock the jump drive");

        // Mass-lock abort during the spool also silences it
        var w4 = Fresh();
        w4.TryInSystemJump(cmd, lave, forceInterdict: false);
        w4.UpdateInSystemJump(0.2f, cmd, lave);
        w4.SpawnShip(ShipType.Krait, new Vector3(0, 0, 900f), hostile: false);
        w4.UpdateInSystemJump(0.05f, cmd, lave);
        Assert(!w4.InSystemJumpActive && !audio.IsSpoolSounding, "A mass-lock abort must stop the jump and its whine");

        // Cooldown: right after an interdiction, the next jumps can't be interdicted (natural roll only)
        int interdictedAfter = 0;
        var w5 = Fresh();
        w5.TryInSystemJump(cmd, lave, forceInterdict: true);
        Run(w5, cmd, out _);
        for (int j = 0; j < SpaceWorld.InterdictionCooldownJumps; j++)
        {
            w5.Entities.RemoveAll(e => !e.IsStation);
            if (!w5.TryInSystemJump(cmd, galaxy.First(g => g.Government == 0))) break;
            Run(w5, cmd, out bool again);
            if (again) interdictedAfter++;
        }
        Assert(interdictedAfter == 0, "No interdiction during the cooldown after one");

        // Odds: rare in safe systems, likelier in anarchies
        var safe = galaxy.First(g => g.Government == 7);
        var lawless = galaxy.First(g => g.Government == 0);
        Assert(SpaceWorld.InterdictionChance(safe) <= 0.031f && SpaceWorld.InterdictionChance(lawless) > 0.07f && SpaceWorld.InterdictionChance(lawless) < 0.09f,
            "Interdiction should be a small chance, higher in lawless space");
        Console.WriteLine($"In-system jump: spool + tunnel ({fullJump:F0} m), cancel, interdiction ({raiders.Count} raider(s), {moved:F0} m) OK");
    }

    private static void RunDialogueVerification(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, StarSystem[] galaxy)
    {
        var sys = galaxy[7];
        string[] personas = [.. BartenderRoster.PersonaKeys, "warden"];

        // Every keeper personality builds a well-formed tree (every choice leads somewhere real)
        foreach (string p in personas)
        {
            var cmd = CommanderState.CreateDefault("TALKER");
            var bt = new BartenderInfo
            {
                BartenderName = "Test " + p, PortraitKey = p == "warden" ? "thargoids_warden" : $"human_{p}_m",
                SignatureDrink = "Labe Sunrise", Farewell = "Bye.", RumorText = "Nothing new."
            };
            Assert(MissionEngine.PersonaKeyOf(bt) == p, $"Persona key should parse for {p}");
            var tree = MissionEngine.BuildBartenderConversation(cmd, sys, galaxy, bt);
            foreach (var node in tree.Nodes.Values)
                foreach (var c in node.Choices)
                    Assert(c.Next == null || tree.Nodes.ContainsKey(c.Next), $"{p}: choice '{c.Label}' in '{node.Id}' leads to missing node '{c.Next}'");
            foreach (string need in new[] { "start", "drink", "intel", "trade", "about", "special", "secret" })
                Assert(tree.Nodes.ContainsKey(need), $"{p}: conversation lacks node '{need}'");
            var s = new DialogueSession(tree, new DialogueContext { Cmd = cmd, System = sys, Systems = galaxy });
            Assert(s.CurrentText.Length > 10 && ChoiceIndex(s, "Anything you don't") < 0, $"{p}: secrets must stay hidden from strangers");

            // Every reachable node renders text without unfilled tokens
            foreach (var node in tree.Nodes.Values)
            {
                string txt = node.TextFn != null ? node.TextFn(new DialogueContext { Cmd = CommanderState.CreateDefault("PROBE"), System = sys, Systems = galaxy }) : node.Text;
                Assert(!string.IsNullOrWhiteSpace(txt) && !txt.Contains('{'), $"{p}: node '{node.Id}' has empty or unfilled text");
            }
        }

        // Real keepers across the galaxy resolve to their actual personality
        {
            var cmd = CommanderState.CreateDefault("CENSUS");
            var found = new HashSet<string>();
            foreach (var g in galaxy.Take(80))
            {
                var real = MissionEngine.GetBartenderInfo(cmd, g, galaxy);
                string pk = MissionEngine.PersonaKeyOf(real);
                Assert(BartenderRoster.PersonaKeys.Contains(pk) && real.PortraitKey.Contains("_" + pk + "_"), $"{real.BartenderName} ({real.PortraitKey}) parsed as '{pk}'");
                found.Add(pk);
            }
            Assert(found.Count == BartenderRoster.PersonaKeys.Length, $"All personalities should appear among real keepers (got {found.Count})");
        }

        // Memory, drinks, rapport and secrets with one keeper
        {
            var cmd = CommanderState.CreateDefault("REGULAR");
            cmd.CashTenths = 5000;
            var bt = new BartenderInfo { BartenderName = "Old Grim", PortraitKey = "human_veteran_m", SignatureDrink = "Rum", Farewell = "Fly straight." };
            string key = MissionEngine.BartenderMemoryKey(cmd, sys, bt);
            var s1 = new DialogueSession(MissionEngine.BuildBartenderConversation(cmd, sys, galaxy, bt), new DialogueContext { Cmd = cmd, System = sys, Systems = galaxy });
            string firstOpener = s1.CurrentText;
            Assert(s1.Choose(ChoiceIndex(s1, "Buy a")) && cmd.CashTenths == 5000 - MissionEngine.BarDrinkCostTenths, "Buying a drink should cost 5 CR");
            Assert(DialogueMemory.Recall(cmd, key + ":rapport") == 1, "A drink should build rapport");
            s1.Choose(ChoiceIndex(s1, "Back"));
            int again = ChoiceIndex(s1, "Buy a");
            Assert(s1.DisabledReason(s1.VisibleChoices()[again]) != null && !s1.Choose(again), "Only one drink per visit counts");

            cmd.JumpsMade++;
            var s2 = new DialogueSession(MissionEngine.BuildBartenderConversation(cmd, sys, galaxy, bt), new DialogueContext { Cmd = cmd, System = sys, Systems = galaxy });
            Assert(s2.CurrentText != firstOpener && DialogueMemory.Recall(cmd, key + ":met") == 2, "A keeper should remember you on the next visit");
            s2.Choose(ChoiceIndex(s2, "Buy a"));
            s2.Choose(ChoiceIndex(s2, "Back"));
            int sec = ChoiceIndex(s2, "Anything you don't");
            Assert(sec >= 0, "Two drinks over two visits should unlock the keeper's secret");
            int missiles = cmd.Missiles;
            s2.Choose(sec);
            Assert(cmd.Missiles == Math.Min(4, missiles + 1) || missiles >= 4, "The veteran's secret gives a missile");
            s2.Choose(ChoiceIndex(s2, "Back"));
            s2.Choose(ChoiceIndex(s2, "Goodbye"));
            Assert(s2.Ended && s2.Ctx.Outcome.Contains("Fly straight"), "Goodbye should end the talk with the farewell");

            // Memory survives save/load
            string path = Path.Combine(Path.GetTempPath(), $"_verify_dialogue_{Environment.ProcessId}.json");
            cmd.SaveToFile(path);
            var loaded = CommanderState.LoadFromFile(path);
            File.Delete(path);
            Assert(DialogueMemory.Recall(loaded, key + ":met") == 2 && DialogueMemory.Recall(loaded, key + ":rapport") == 2, "Conversation memory must persist in saves");
        }

        // Favours: the pirate code and the navy fixer
        {
            var cmd = CommanderState.CreateDefault("ROGUE");
            cmd.CashTenths = 5000;
            var bt = new BartenderInfo { BartenderName = "Red Maren", PortraitKey = "human_pirate_f", SignatureDrink = "Rotgut", Farewell = "Shields up." };
            var s = new DialogueSession(MissionEngine.BuildBartenderConversation(cmd, sys, galaxy, bt), new DialogueContext { Cmd = cmd, System = sys, Systems = galaxy });
            s.Choose(ChoiceIndex(s, "Teach me"));
            Assert(ChoiceIndex(s, "Repeat it back") < 0, "The pirate won't teach a stranger");
            s.Choose(ChoiceIndex(s, "Back"));
            s.Choose(ChoiceIndex(s, "Buy a"));
            s.Choose(ChoiceIndex(s, "Back"));
            s.Choose(ChoiceIndex(s, "Teach me"));
            Assert(s.Choose(ChoiceIndex(s, "Repeat it back")) && DialogueMemory.Recall(cmd, DialogueMemory.PirateCode) == 2, "A drink later, the pirate code is learned (2 uses)");

            var off = CommanderState.CreateDefault("CROOK");
            off.CashTenths = 5000;
            off.LegalScore = 20;
            var nb = new BartenderInfo { BartenderName = "Cmdr Hale", PortraitKey = "human_navy_m", SignatureDrink = "Rum", Farewell = "Dismissed." };
            var ns = new DialogueSession(MissionEngine.BuildBartenderConversation(off, sys, galaxy, nb), new DialogueContext { Cmd = off, System = sys, Systems = galaxy });
            ns.Choose(ChoiceIndex(ns, "Can you put"));
            Assert(ns.Choose(ChoiceIndex(ns, "Pay for the favour")) && off.LegalScore == 20 - MissionEngine.NavyFixAmount && off.CashTenths == 5000 - MissionEngine.NavyFixCostTenths,
                "The navy fixer should trim the record for 100 CR");
        }

        // Act I is a scene: talking to Mara Vance, then taking the shard, accepts the job
        {
            var cmd = CommanderState.CreateDefault("SCENE");
            cmd.JumpsMade = 3;
            cmd.MissionsCompleted = 2;
            var away = galaxy.First(g => g.Index != 7 && MissionEngine.IsMainActOneReady(cmd, g, out _) && MissionEngine.PickReachableNeighbor(g, galaxy, 7.0) != null);
            cmd.CurrentSystemIndex = away.Index;
            var offer = MissionEngine.GenerateBarOffers(cmd, away, galaxy).FirstOrDefault(o => o.IsStory);
            Assert(offer != null && MissionEngine.HasStoryScene(offer), "Act I should be offered as a conversation scene");
            Assert(offer!.MissionTemplate!.RewardCreditsTenths == 2000 && offer.SummaryTag.Contains(MarketDatabase.FormatCredits(2000)),
                $"A rookie's Act I reward should be a third of 600 CR (got {MarketDatabase.FormatCredits(offer.MissionTemplate.RewardCreditsTenths)}, '{offer.SummaryTag}')");
            var tree = MissionEngine.BuildStoryScene(cmd, offer);
            foreach (var node in tree.Nodes.Values)
                foreach (var c in node.Choices)
                    Assert(c.Next == null || tree.Nodes.ContainsKey(c.Next), $"Act I scene: '{c.Label}' leads nowhere");
            var s = new DialogueSession(tree, new DialogueContext { Cmd = cmd, System = away, Systems = galaxy });
            s.Choose(ChoiceIndex(s, "Who's asking"));
            s.Choose(ChoiceIndex(s, "What's the Persephone"));
            s.Choose(ChoiceIndex(s, "What do you need"));
            Assert(s.CurrentText.Contains(offer.TargetSystemName), "Mara should name the delivery system");
            s.Choose(ChoiceIndex(s, "I'll carry"));
            Assert(s.Ended && s.Ctx.AcceptedJob, "Taking the shard should accept Act I");
            Assert(MissionEngine.AcceptOffer(cmd, offer, out _) && cmd.ActiveMissions.Any(m => m.IsStory), "The accepted scene should start the story mission");
        }

        // Reward scale: a third for rookies, full for legends, rising in between
        {
            var sc = MissionEngine.RewardScaleByTier;
            Assert(MathF.Abs(sc[0] - 1f / 3f) < 0.001f && sc[^1] == 1f, "Rewards should start at 1/3 and reach full pay at Legend");
            for (int i = 1; i < sc.Length; i++) Assert(sc[i] > sc[i - 1], "Rewards must grow with standing");
        }

        // Space hails
        using var audio = new AudioSynth();
        SpaceWorld NewWorld(out StarSystem at)
        {
            at = galaxy.First(g => g.Government <= 2 && g.Index != 7);
            var w = new SpaceWorld(blueprints, audio);
            w.EnterSystemAfterHyperspace(at);
            return w;
        }

        {   // Pirate: paying the toll sends them away; they hold fire while talking
            var w = NewWorld(out var at);
            var cmd = CommanderState.CreateDefault("HAILED");
            cmd.CashTenths = 4000;
            var pirate = w.SpawnShip(ShipType.Krait, new Vector3(0, 0, 4000), hostile: true, "PIRATE RAID");
            var hail = w.OpenHail(HailKind.Pirate, pirate, cmd, at);
            Assert(hail != null && pirate.HoldFire && w.Hail == hail, "A pirate hail should open and the raider hold fire");
            Assert(w.OpenHail(HailKind.Trader, pirate, cmd, at) == null, "Only one channel at a time");
            Assert(ChoiceIndex(hail!.Session, "Jettison") < 0, "No cargo, no jettison option");
            long toll = SpaceWorld.PirateTollTenths(cmd);
            Assert(w.AnswerHail(ChoiceIndex(hail.Session, "Pay the")) && cmd.CashTenths == 4000 - toll && !pirate.Hostile && pirate.DepartTimer > 0f, "Paying the toll should buy them off");
            for (int i = 0; i < 200; i++) w.UpdateHails(0.05f);
            Assert(w.Hail == null && !w.Entities.Contains(pirate), "Bought-off pirates should leave and the channel close");
        }
        {   // Pirate: cargo jettison, pirate code, silence
            var w = NewWorld(out var at);
            var cmd = CommanderState.CreateDefault("HAULER");
            cmd.CargoHold[0] = 6;
            var pirate = w.SpawnShip(ShipType.Mamba, new Vector3(0, 0, 4000), hostile: true);
            var hail = w.OpenHail(HailKind.Pirate, pirate, cmd, at)!;
            Assert(w.AnswerHail(ChoiceIndex(hail.Session, "Jettison")) && cmd.CargoHold[0] == 3, "Jettison should hand over half the cargo");
            for (int i = 0; i < 200; i++) w.UpdateHails(0.05f);

            var cmd2 = CommanderState.CreateDefault("CODER");
            DialogueMemory.Remember(cmd2, DialogueMemory.PirateCode, 2);
            var p2 = w.SpawnShip(ShipType.Krait, new Vector3(0, 0, 4000), hostile: true);
            var h2 = w.OpenHail(HailKind.Pirate, p2, cmd2, at)!;
            Assert(w.AnswerHail(ChoiceIndex(h2.Session, "\"The black flag")) && !p2.Hostile && DialogueMemory.Recall(cmd2, DialogueMemory.PirateCode) == 1, "The pirate code should work and use up a charge");
            for (int i = 0; i < 200; i++) w.UpdateHails(0.05f);

            var p3 = w.SpawnShip(ShipType.Krait, new Vector3(0, 0, 4000), hostile: true);
            w.OpenHail(HailKind.Pirate, p3, cmd2, at);
            for (int i = 0; i < 25 / 0.05f + 5; i++) w.UpdateHails(0.05f);
            Assert(w.Hail == null && p3.Hostile && !p3.HoldFire, "Ignoring a pirate hail means a fight");
        }
        {   // Police: pay the fine; scrambler; failed bribe
            var w = NewWorld(out var at);
            var cmd = CommanderState.CreateDefault("WANTED");
            cmd.CashTenths = 20000;
            cmd.LegalScore = 12;
            var cop = w.SpawnShip(ShipType.Viper, new Vector3(0, 0, 4500), hostile: true);
            var hail = w.OpenHail(HailKind.Police, cop, cmd, at)!;
            Assert(ChoiceIndex(hail.Session, "Spoof") < 0, "No scrambler, no spoofing");
            long fine = SpaceWorld.PoliceFineTenths(cmd);
            Assert(w.AnswerHail(ChoiceIndex(hail.Session, "Pay the")) && cmd.LegalScore == 0 && cmd.CashTenths == 20000 - fine && !cop.Hostile, "Paying the fine should clear the record");
            for (int i = 0; i < 200; i++) w.UpdateHails(0.05f);

            var cmd2 = CommanderState.CreateDefault("GHOST");
            cmd2.LegalScore = 60;
            DialogueMemory.Remember(cmd2, DialogueMemory.Scrambler, 1);
            var cop2 = w.SpawnShip(ShipType.Viper, new Vector3(0, 0, 4500), hostile: true);
            var h2 = w.OpenHail(HailKind.Police, cop2, cmd2, at)!;
            Assert(ChoiceIndex(h2.Session, "Pay the") < 0, "Fugitives get no fine option");
            Assert(w.AnswerHail(ChoiceIndex(h2.Session, "Spoof")) && !cop2.Hostile && !DialogueMemory.Has(cmd2, DialogueMemory.Scrambler), "The scrambler fools one patrol");
        }
        {   // Trader: fuel and piracy
            var w = NewWorld(out var at);
            var cmd = CommanderState.CreateDefault("THIRSTY");
            cmd.FuelTenths = 30;
            var tr = w.SpawnShip(ShipType.Python, new Vector3(0, 0, 5000), hostile: false);
            var hail = w.OpenHail(HailKind.Trader, tr, cmd, at)!;
            Assert(!tr.HoldFire, "Friendly traders have nothing to hold");
            Assert(w.AnswerHail(ChoiceIndex(hail.Session, "Sell me some fuel")) && cmd.FuelTenths == 30 + SpaceWorld.TraderFuelTenths, "Traders can sell a little fuel");
            for (int i = 0; i < 200; i++) w.UpdateHails(0.05f);
            var tr2 = w.SpawnShip(ShipType.Boa, new Vector3(0, 0, 5000), hostile: false);
            var h2 = w.OpenHail(HailKind.Trader, tr2, cmd, at)!;
            Assert(w.AnswerHail(ChoiceIndex(h2.Session, "Drop your cargo")) && cmd.LegalScore == 5 && tr2.DepartTimer > 0f, "Robbing a trader is piracy (+5 record) and they run");
        }
        // Banter pools: plenty of lines, no unfilled tokens, no immediate repeats, every personality can chat
        {
            var cmd = CommanderState.CreateDefault("JOKER");
            var ctx = new DialogueContext { Cmd = cmd, System = sys, Systems = galaxy, Rng = new Random(5) };
            Assert(Banter.Jokes.Length >= 50 && Banter.Rumours.Length >= 50 && Banter.FakeNews.Length >= 50, "Banter pools should be generous");
            foreach (var (pool, fn) in new (string, Func<DialogueContext, string>)[] { ("joke", Banter.Joke), ("rumour", Banter.Rumour), ("news", Banter.News) })
            {
                var seen = new HashSet<string>();
                string prev = "";
                for (int i = 0; i < 25; i++)
                {
                    string line = fn(ctx);
                    Assert(line.Length > 15 && !line.Contains('{') && line != prev, $"{pool} line {i} bad or repeated: {line}");
                    seen.Add(line);
                    prev = line;
                }
                Assert(seen.Count >= 20, $"{pool} should cycle through its pool (saw {seen.Count})");
            }
            foreach (string p in personas)
                Assert(Banter.Chat(p, ctx).Length > 10, $"{p} needs small talk");
            var bt = new BartenderInfo { BartenderName = "Chatty", PortraitKey = "human_gossip_f", SignatureDrink = "Fizz", Farewell = "Bye!" };
            var s = new DialogueSession(MissionEngine.BuildBartenderConversation(cmd, sys, galaxy, bt), ctx);
            s.Choose(ChoiceIndex(s, "Just chat"));
            s.Choose(ChoiceIndex(s, "Tell me a joke"));
            string j1 = s.CurrentText;
            Assert(ChoiceIndex(s, "Another one") < 0, "One joke per keeper per visit - no 'another one'");
            s.Choose(ChoiceIndex(s, "Something else"));
            s.Choose(ChoiceIndex(s, "Tell me a joke"));
            Assert(s.CurrentText != j1 && s.CurrentText.Contains("one joke for tonight"), "Asking again the same visit should get a refusal");
            s.Choose(ChoiceIndex(s, "Something else"));
            s.Choose(ChoiceIndex(s, "What's on the news"));
            Assert(s.CurrentText.Contains("GALNET"), "The news feed should read out a headline");
            s.Choose(ChoiceIndex(s, "Something else"));
            s.Choose(ChoiceIndex(s, "Any wild rumours"));
            string r1 = s.CurrentText;
            s.Choose(ChoiceIndex(s, "Something else"));
            s.Choose(ChoiceIndex(s, "Any wild rumours"));
            Assert(s.CurrentText != r1 && s.CurrentText.Contains("next jump"), "One rumour per keeper per visit");
            cmd.JumpsMade++;
            var s2 = new DialogueSession(MissionEngine.BuildBartenderConversation(cmd, sys, galaxy, bt), ctx);
            s2.Choose(ChoiceIndex(s2, "Just chat"));
            s2.Choose(ChoiceIndex(s2, "Tell me a joke"));
            Assert(s2.CurrentText != j1 && !s2.CurrentText.Contains("one joke for tonight"), "After a jump the keeper has a new joke");
        }
        Console.WriteLine("Dialogues: 9 keeper personalities, Act I scene, pirate/police/trader hails, rookie rewards at 1/3 OK");
    }

    private static void RunSpecialDockVerification(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, StarSystem[] galaxy, string assetsDir)
    {
        string interiors = Path.Combine(assetsDir, "Interiors");
        foreach (string k in AssetGallery.ExpectedInteriorKeys)
            foreach (string sfx in new[] { "", "_2" })
                Assert(File.Exists(Path.Combine(interiors, k + sfx + ".jpg")), $"Missing interior art {k}{sfx}");
        foreach (string k in AssetGallery.ExpectedHostKeys)
            Assert(File.Exists(Path.Combine(interiors, k + ".jpg")), $"Missing host portrait {k}");

        // Distribution across Galaxy 1
        var counts = new Dictionary<PoiKind, int>();
        foreach (var s in galaxy) { var k = PointsOfInterest.ForSystem(s); counts[k] = counts.GetValueOrDefault(k) + 1; }
        Assert(PointsOfInterest.ForSystem(galaxy[7]) == PoiKind.None, "Labe keeps the classic start (no special dock)");
        int with = galaxy.Length - counts.GetValueOrDefault(PoiKind.None);
        Assert(with > galaxy.Length * 0.35 && with < galaxy.Length * 0.65, $"About half the systems should have a special dock (got {with}/{galaxy.Length})");
        foreach (var k in new[] { PoiKind.HermitCave, PoiKind.NoblePalace, PoiKind.AbandonedHulk, PoiKind.NomadBazaar })
            Assert(counts.GetValueOrDefault(k) >= 10, $"Too few {k} in Galaxy 1 ({counts.GetValueOrDefault(k)})");
        Assert(galaxy.All(s => PointsOfInterest.ForSystem(s, "") != PoiKind.WardenHive && PointsOfInterest.ForSystem(s, "PURGE") != PoiKind.WardenHive),
            "Warden hives must not exist before the Bridge ending");
        int hives = galaxy.Count(s => PointsOfInterest.ForSystem(s, "BRIDGE") == PoiKind.WardenHive);
        Assert(hives >= 5 && galaxy.Where(s => PointsOfInterest.ForSystem(s, "BRIDGE") == PoiKind.WardenHive).All(s => s.Government <= 1),
            $"After the Bridge ending, some lawless systems should host Warden hives (got {hives})");

        using var audio = new AudioSynth();
        foreach (var kind in new[] { PoiKind.HermitCave, PoiKind.NoblePalace, PoiKind.AbandonedHulk, PoiKind.NomadBazaar, PoiKind.WardenHive })
        {
            string ending = kind == PoiKind.WardenHive ? "BRIDGE" : "";
            var sys = galaxy.First(s => PointsOfInterest.ForSystem(s, ending) == kind);
            var cmd = CommanderState.CreateDefault("DOCKER");
            cmd.StoryEnding = ending;
            cmd.CurrentSystemIndex = sys.Index;
            var w = new SpaceWorld(blueprints, audio) { StoryEndingForPoi = ending };
            w.EnterSystemAfterHyperspace(sys);
            var site = w.PoiSite;
            Assert(site != null && !site.Activated && w.SystemPoi == kind, $"{kind}: special dock site missing at {sys.Name}");
            var st = w.Entities.First(e => e.IsStation);
            Vector3 sp = w.GetMissionSitePosition(site!);
            Assert(sp.Length() > 9000f && Vector3.Distance(sp, st.Position) > 8000f, $"{kind}: dock should be away from arrival and station");

            // Fly there with the jump drive (it drops out near the site), then clamp-dock
            for (int j = 0; j < 40 && !site!.Activated; j++)
            {
                Vector3 d = Vector3.Normalize(w.GetMissionSitePosition(site));
                Vector3 axis = Vector3.Cross(d, Vector3.UnitZ);
                float ang = MathF.Acos(Math.Clamp(Vector3.Dot(d, Vector3.UnitZ), -1f, 1f));
                if (axis.LengthSquared() > 1e-8f) w.ApplyWorldRotation(Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), ang));
                w.Entities.RemoveAll(e => !e.IsStation && e.PoiKind == PoiKind.None);   // no mass-lock from traffic in this test
                if (!w.InSystemJumpNow(cmd)) break;
                w.UpdateMissionSites();
            }
            Assert(site!.Activated && w.PoiEntity != null, $"{kind}: flying to the site should reveal the dock");
            var poi = w.PoiEntity!;
            poi.Position = new Vector3(0f, 0f, poi.Blueprint.BoundingRadius + 300f);
            w.Speed = 30f;
            bool docked = false;
            var outcome = SimulationOutcome.None;
            for (int f = 0; f < 60 && outcome != SimulationOutcome.Docked; f++)
                outcome = w.Update(0.05f, cmd, sys, (_, _) => { }, () => docked = true, () => { });
            Assert(outcome == SimulationOutcome.Docked && docked && w.IsDocked && w.DockedPoi == kind, $"{kind}: slow approach should clamp-dock");

            w.Launch(sys);
            Assert(!w.IsDocked && w.DockedPoi == PoiKind.None && w.PoiEntity != null, $"{kind}: launch should leave from the special dock");
            float back = w.PoiEntity!.Position.Length();
            Assert(back < 1600f && w.PoiEntity.Position.Z < 0f && !w.InSafeZone, $"{kind}: the dock should be just behind after launch ({back:0} m)");
        }

        // Menus and minigames
        {
            var hs = galaxy.First(s => PointsOfInterest.ForSystem(s) == PoiKind.HermitCave);
            var c = CommanderState.CreateDefault("HERMIT");
            c.CashTenths = 50000;
            c.CargoHold[6] = 3;
            int legal = c.LegalScore;
            var v = PoiEngine.Begin(c, hs, galaxy, PoiKind.HermitCave, seed: 5);
            Assert(PoiEngine.Options(v, c).Count >= 5 && v.HostName.Length > 0 && v.HostKey.StartsWith("host_hermit_"), "Hermit menu/host missing");
            long cash = c.CashTenths;
            PoiEngine.Choose(v, c, "fence");
            Assert(c.CargoHold[6] == 0 && c.CashTenths > cash && c.LegalScore == legal, "Fencing contraband should pay with no legal effect");
            c.FuelTenths = 10;
            PoiEngine.Choose(v, c, "ice");
            Assert(c.FuelTenths == c.MaxFuelTenths, "Ice-mine refuel should fill the tank");
            PoiEngine.Choose(v, c, "ore");
            Assert(c.CargoHold[12] >= 1, "Hermit ore should load minerals");
            PoiEngine.Choose(v, c, "tale");
            Assert(v.LastResult.Length > 20, "The hermit should have something to say");

            Assert(BonesGame.Score([4, 4, 4]) > BonesGame.Score([6, 6, 5]) && BonesGame.Score([2, 2, 1]) > BonesGame.Score([6, 5, 4]), "Bones ranking: triple > pair > total");
            for (int round = 0; round < 20; round++)
            {
                PoiEngine.StartBones(v, c, 500);
                long before = c.CashTenths;
                v.Bones!.Hold[0] = true;
                v.Bones.Reroll();
                PoiEngine.StandBones(v, c);
                var b = v.Bones;
                long expected = b.Outcome > 0 ? 500L * b.Outcome : b.Outcome < 0 ? -500L : 0;
                Assert(c.CashTenths - before == expected, "Bones payout must match the outcome");
                Assert((BonesGame.Score(b.Player) > BonesGame.Score(b.Host)) == (b.Outcome > 0), "Bones winner must be the higher score");
                v.Bones = null;
            }
        }
        {
            var ps = galaxy.First(s => PointsOfInterest.ForSystem(s) == PoiKind.NoblePalace);
            var c = CommanderState.CreateDefault("COURTIER");
            c.CashTenths = 100000;
            c.LegalScore = 30;
            var v = PoiEngine.Begin(c, ps, galaxy, PoiKind.NoblePalace, seed: 9);
            PoiEngine.Choose(v, c, "pardon");
            Assert(c.LegalScore == 0 && c.CashTenths == 100000 - 30 * 250, "Tribute should buy a pardon");
            PoiEngine.Choose(v, c, "audience");
            var a = v.Audience!;
            while (!a.Done) a.Answer(a.Mood switch { NobleMood.Vain => 0, NobleMood.Stern => 1, _ => 2 });
            long cash = c.CashTenths;
            PoiEngine.FinishAudience(v, c);
            Assert(a.Score == 3 && c.CashTenths > cash && v.Audience == null, "A perfect audience should be rewarded");
            Assert(!PoiEngine.Options(v, c).First(o => o.Id == "audience").Enabled && PoiEngine.CooldownLeft(c, ps, "audience") == 8, "Audiences go on cooldown");
            string save = Path.Combine(Path.GetTempPath(), "_verify_poi.json");
            c.SaveToFile(save);
            var re = CommanderState.LoadFromFile(save);
            File.Delete(save);
            Assert(PoiEngine.CooldownLeft(re, ps, "audience") == 8, "Special-dock cooldowns must survive save/load");

            var c2 = CommanderState.CreateDefault("BOOR");
            var v2 = PoiEngine.Begin(c2, ps, galaxy, PoiKind.NoblePalace, seed: 3);
            PoiEngine.Choose(v2, c2, "audience");
            var a2 = v2.Audience!;
            while (!a2.Done) a2.Answer(a2.Mood switch { NobleMood.Vain => 1, NobleMood.Stern => 2, _ => 0 });
            PoiEngine.FinishAudience(v2, c2);
            Assert(a2.Score == 0 && PoiEngine.CooldownLeft(c2, ps, "audience") == 15, "A bad audience gets you thrown out for longer");
        }
        {
            var hs = galaxy.First(s => PointsOfInterest.ForSystem(s) == PoiKind.AbandonedHulk);
            int lostRuns = 0, goodRuns = 0;
            for (int seed = 0; seed < 30; seed++)
            {
                var c = CommanderState.CreateDefault("CRAWLER");
                var v = PoiEngine.Begin(c, hs, galaxy, PoiKind.AbandonedHulk, seed: seed);
                PoiEngine.Choose(v, c, "crawl");
                var g = v.Crawl!;
                int steps = seed % 2 == 0 ? 3 : 99;   // cautious vs greedy
                for (int i = 0; i < steps && !g.Done; i++) g.Enter(i % 3);
                if (!g.Done) g.Return();
                int loot = g.LootTotalTonnes;
                int cargoBefore = c.UsedCargoTonnes;
                PoiEngine.FinishCrawl(v, c);
                if (g.Lost) { lostRuns++; Assert(loot == 0 && c.UsedCargoTonnes == cargoBefore, "A failed crawl must lose the loot"); }
                else { goodRuns++; Assert(c.UsedCargoTonnes == cargoBefore + Math.Min(loot, c.CargoCapacityTonnes), "Crawl loot should be stowed"); }
                Assert(PoiEngine.CooldownLeft(c, hs, "crawl") == 12, "The hulk is stripped for a while after a crawl");
            }
            Assert(lostRuns > 0 && goodRuns > 0, $"Crawls should be winnable and losable (won {goodRuns}, lost {lostRuns})");
        }
        {
            var bs = galaxy.First(s => PointsOfInterest.ForSystem(s) == PoiKind.NomadBazaar);
            var c = CommanderState.CreateDefault("HAGGLER");
            c.CashTenths = 500000;
            var v = PoiEngine.Begin(c, bs, galaxy, PoiKind.NomadBazaar, seed: 11);
            PoiEngine.Choose(v, c, "haggle");
            var h = v.Haggle!;
            Assert(h.Items.Count == 3 && h.Items.All(i => i.MinTenths < i.AskTenths), "Bazaar should offer 3 negotiable lots");
            var first = h.Items[0];
            int held = c.CargoHold[first.Commodity];
            PoiEngine.HaggleOffer(v, c, 0, 1f);
            Assert(first.Sold && c.CargoHold[first.Commodity] == held + first.Tonnes, "Paying the asking price always buys");
            var second = h.Items[1];
            long ask0 = second.AskTenths;
            for (int i = 0; i < 3 && !second.Sold && !second.Refused; i++) PoiEngine.HaggleOffer(v, c, 1, 0.5f);
            Assert(second.Sold || second.Refused || second.AskTenths < ask0, "Lowballing should move the price or the merchant's patience");
            c.CargoHold[0] = 5;
            PoiEngine.Choose(v, c, "sellall");
            Assert(c.UsedCargoTonnes == 0, "The caravan should buy all cargo");
        }
        {
            var ws = galaxy.First(s => PointsOfInterest.ForSystem(s, "BRIDGE") == PoiKind.WardenHive);
            var c = CommanderState.CreateDefault("BRIDGER");
            c.StoryEnding = "BRIDGE";
            c.CashTenths = 100000;
            var v = PoiEngine.Begin(c, ws, galaxy, PoiKind.WardenHive, seed: 4);
            Assert(v.HostKey == "host_warden" && v.Title.StartsWith("HIVE OF THE") && PoiEngine.Options(v, c).Count == 4, "Warden hive host/menu missing");
            c.FuelTenths = 5;
            PoiEngine.Choose(v, c, "glow");
            Assert(c.FuelTenths == c.MaxFuelTenths && c.CashTenths == 100000, "The Wardens refuel for free");
            PoiEngine.Choose(v, c, "alien");
            int bought = c.CargoHold[16];
            Assert(bought is > 0 and <= 3, "Wardens should sell up to 3t of alien items");
            long cash = c.CashTenths;
            PoiEngine.Choose(v, c, "alien");
            Assert(c.CargoHold[16] == 0 && c.CashTenths > cash, "Wardens should buy alien items back");

            // Resonance: sing it back perfectly
            PoiEngine.Choose(v, c, "resonance");
            var g = v.Resonance!;
            Assert(g.Showing && g.Sequence.Count == 3, "Resonance starts by singing three notes");
            g.Update(0.1f);
            Assert(g.SoundingGlyph == g.Sequence[0], "The first note should sound first");
            g.Press((g.Sequence[0] + 1) % 4);
            Assert(!g.Done, "Presses during the song are ignored");
            while (!g.Done)
            {
                g.SkipShow();
                foreach (int note in g.Sequence.ToList()) g.Press(note);
            }
            Assert(!g.Failed && g.RoundsCleared == ResonanceGame.MaxRounds, "A perfect performance should clear every verse");
            long before = c.CashTenths;
            PoiEngine.FinishResonance(v, c);
            Assert(c.CashTenths > before && c.CargoHold[16] > 0 && PoiEngine.CooldownLeft(c, ws, "resonance") == 6, "A full song earns credits, alien items and a rest");

            var v2 = PoiEngine.Begin(c, ws, galaxy, PoiKind.WardenHive, seed: 8);
            v2.Resonance = new ResonanceGame(new Random(8));
            v2.Resonance.SkipShow();
            v2.Resonance.Press((v2.Resonance.Sequence[0] + 1) % 4);
            Assert(v2.Resonance.Done && v2.Resonance.Failed && v2.Resonance.RoundsCleared == 0, "A wrong note ends the song");
        }
        Console.WriteLine($"[PASS] Special docks: {with} of {galaxy.Length} systems (hermit {counts[PoiKind.HermitCave]}, palace {counts[PoiKind.NoblePalace]}, hulk {counts[PoiKind.AbandonedHulk]}, bazaar {counts[PoiKind.NomadBazaar]}; {hives} Warden hives after the Bridge); clamp dock, launch, menus and 5 minigames verified.");
    }

    private static void RunContractVerification(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, StarSystem[] galaxy)
    {
        var lave = galaxy[7];

        // Standing tiers
        for (int t = 1; t <= 5; t++)
            Assert(CommanderAtTier(t).StandingTier == t, $"CommanderAtTier({t}) should have standing tier {t}");
        Assert(MissionEngine.ContractSlotsForTier(1) == 3 && MissionEngine.ContractSlotsForTier(5) == 5, "Contract slots should grow 3 -> 5 with standing");

        // Every category at every tier: valid, readable, fully-substituted briefings
        var cats = Enum.GetValues<MissionCategory>().Where(c => MissionEngine.IsProceduralContract(new MissionInstance { Category = c })).ToArray();
        Assert(cats.Length == 38, $"Expected 38 procedural contract types (15 classic + 17 mechanic + 6 ground), got {cats.Length}");
        var anarchy = galaxy.First(s => s.Government == 0);
        foreach (var cat in cats)
        {
            long pay1 = 0, pay5 = 0;
            int host1 = 0, host5 = 0;
            for (int t = 1; t <= 5; t++)
            {
                var c = CommanderAtTier(t);
                if (cat == MissionCategory.Assassination) c.LegalScore = 20; // offered to pilots with a record
                for (int seed = 0; seed < 6; seed++)
                {
                    var o = MissionEngine.BuildContractOfCategory(c, cat == MissionCategory.Assassination ? anarchy : lave, galaxy, cat, seed * 7919 + t);
                    Assert(o != null && o.MissionTemplate != null, $"{cat} T{t} failed to generate");
                    var m = o!.MissionTemplate!;
                    Assert(m.Category == cat && m.Tier == t, $"{cat} T{t} has wrong category/tier");
                    Assert(m.BriefingText.Length is > 60 and <= 520, $"{cat} T{t} briefing length {m.BriefingText.Length} out of range: {m.BriefingText}");
                    Assert(!m.BriefingText.Contains('{') && !m.SuccessText.Contains('{') && !m.Title.Contains('{'), $"{cat} T{t} has an unfilled token: {m.BriefingText} / {m.SuccessText}");
                    Assert(m.RewardCreditsTenths > 0 && !string.IsNullOrWhiteSpace(m.Title) && !string.IsNullOrWhiteSpace(m.SuccessText), $"{cat} T{t} missing reward/title/success");
                    Assert(m.TargetSystemIndex != lave.Index || cat == MissionCategory.Assassination, $"{cat} T{t} targets its own origin");
                    if (t == 1) { pay1 += m.RewardCreditsTenths; host1 += MissionEngine.HostileCount(m); }
                    if (t == 5) { pay5 += m.RewardCreditsTenths; host5 += MissionEngine.HostileCount(m); }
                }
            }
            Assert(pay5 > pay1 * 4, $"{cat}: tier-5 pay ({pay5}) should be > 4x tier-1 pay ({pay1})");
            Assert(host5 >= host1, $"{cat}: tier-5 danger ({host5}) should be >= tier-1 ({host1})");
        }

        // Variety across the galaxy at Seasoned standing
        var seen = new HashSet<MissionCategory>();
        var briefs = new HashSet<string>();
        var c3 = CommanderAtTier(3);
        foreach (var sys in galaxy)
            foreach (var o in MissionEngine.BuildContractOffers(c3, sys, galaxy))
            {
                seen.Add(o.MissionTemplate!.Category);
                briefs.Add(o.DetailText);
            }
        Assert(seen.Count >= 13, $"Expected >= 13 contract types across Galaxy 1 bars, saw {seen.Count}");
        Assert(briefs.Count >= 900, $"Expected highly varied briefings across Galaxy 1, got {briefs.Count} distinct");
        Console.WriteLine($"       Contracts: {cats.Length} types, {seen.Count} seen in Galaxy 1 bars at Seasoned standing, {briefs.Count} distinct briefings");

        using var audio = new AudioSynth();
        SpaceWorld Arrive(CommanderState c, MissionInstance m)
        {
            var w = new SpaceWorld(blueprints, audio);
            var target = galaxy[m.TargetSystemIndex];
            w.EnterSystemAfterHyperspace(target);
            w.Entities.RemoveAll(e => !e.IsStation);
            MissionEngine.OnSystemEntered(c, target, galaxy, w, isWitchspace: false);
            w.ActivateAllMissionSites();
            return w;
        }
        MissionInstance Accept(CommanderState c, MissionCategory cat, int seed)
        {
            var o = MissionEngine.BuildContractOfCategory(c, lave, galaxy, cat, seed)!;
            Assert(MissionEngine.AcceptOffer(c, o, out string msg), $"Could not accept {cat}: {msg}");
            return o.MissionTemplate!;
        }

        // Mission sites: the encounter waits out in the system, marked, and wakes when the commander flies there
        {
            var c = CommanderAtTier(5);
            var m = Accept(c, MissionCategory.BountyHunt, 11);
            var w = new SpaceWorld(blueprints, audio);
            var target = galaxy[m.TargetSystemIndex];
            w.EnterSystemAfterHyperspace(target);
            w.Entities.RemoveAll(e => !e.IsStation);
            c.CurrentSystemIndex = target.Index;
            MissionEngine.OnSystemEntered(c, target, galaxy, w, isWitchspace: false);
            Assert(!w.Entities.Any(e => e.MissionId == m.MissionId), "Mission ships must not spawn at the hyperspace exit");
            var site = w.MissionSites.SingleOrDefault(s => s.MissionId == m.MissionId);
            Assert(site != null && !site.Activated && site.Kind == MissionSiteKind.Remote, "Bounty should get a remote mission site");
            Vector3 sp0 = w.GetMissionSitePosition(site!);
            var st = w.Entities.First(e => e.IsStation);
            Assert(sp0.Length() > SpaceWorld.MissionSiteRevealRange + 2500f && Vector3.Distance(sp0, st.Position) > 8000f,
                $"Mission site should be well away from arrival and station (arrival {sp0.Length():0}m, station {Vector3.Distance(sp0, st.Position):0}m)");
            MissionEngine.OnSpaceUpdate(0.05f, c, w);
            Assert(!site!.Activated && !m.IsReadyToTurnIn, "A far site must stay dormant");

            // Turning in place must not move the site; then the jump drive should drop out next to it
            w.ApplyWorldRotation(Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1.1f));
            Vector3 sp1 = w.GetMissionSitePosition(site);
            Assert(MathF.Abs(sp1.Length() - sp0.Length()) < 1f, "Site range must not change when the ship only rotates");
            for (int j = 0; j < 30 && !site.Activated; j++)
            {
                Vector3 d = Vector3.Normalize(w.GetMissionSitePosition(site));
                Vector3 axis = Vector3.Cross(d, Vector3.UnitZ);
                float ang = MathF.Acos(Math.Clamp(Vector3.Dot(d, Vector3.UnitZ), -1f, 1f));
                if (axis.LengthSquared() > 1e-8f) w.ApplyWorldRotation(Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), ang));
                if (!w.InSystemJumpNow(c)) break;
                MissionEngine.OnSpaceUpdate(0.05f, c, w);
            }
            Assert(site.Activated, "Jumping toward the site should drop out next to it and wake the encounter");
            float near = w.GetMissionSitePosition(site).Length();
            Assert(near > 2500f && near < SpaceWorld.MissionSiteRevealRange, $"Jump drive should stop short of the site (stopped at {near:0}m)");
            Assert(w.Entities.Count(e => e.MissionId == m.MissionId) == m.EscortCount + 1, "Woken site should hold the target and its wingmen");

            // Docking without finishing: the encounter is still out there after launch
            w.LaunchFromStation(target);
            Assert(!w.MissionSites.Any(s => !s.IsPoi), "Launch must clear old mission sites");
            MissionEngine.OnLaunched(c, target, w);
            Assert(w.MissionSites.Any(s => s.MissionId == m.MissionId && !s.Activated), "Launching in the target system should re-mark the unfinished encounter");
            Console.WriteLine($"       Mission site: {sp0.Length() / 1000f:0.0} km from arrival, woke at {near:0} m");
        }

        // Mechanic contracts: every type generates with art, briefing and pay
        {
            var c = CommanderAtTier(5);
            foreach (var cat in MissionEngine.MechanicCategories)
            {
                var o = MissionEngine.BuildContractOfCategory(c, lave, galaxy, cat, 21);
                Assert(o?.MissionTemplate != null, $"{cat} contract failed to generate");
                var mm = o!.MissionTemplate!;
                Assert(mm.RewardCreditsTenths > 0 && mm.BriefingText.Length > 40 && !mm.BriefingText.Contains('{'), $"{cat} briefing/pay broken: {mm.BriefingText}");
                Assert(AssetGallery.ExpectedMechanicMissionKeys.Contains(mm.MissionArtKey), $"{cat} uses unexpected art {mm.MissionArtKey}");
                Assert(MissionEngine.IsProceduralContract(mm), $"{cat} should count as a procedural contract");
            }
            var t5 = MissionEngine.BuildContractOffers(c, lave, galaxy);
            Console.WriteLine($"       Mechanic contracts: {MissionEngine.MechanicCategories.Length} types generate (tier-5 Labe bar: {string.Join(", ", t5.Select(x => x.MissionTemplate!.Category))})");
        }

        void Tick(CommanderState c, SpaceWorld w, float seconds, float dt = 0.1f)
        {
            for (float t = 0f; t < seconds; t += dt) MissionEngine.OnSpaceUpdate(dt, c, w);
        }
        List<SpaceEntity> Ships(SpaceWorld w, MissionInstance m) => w.Entities.Where(e => e.MissionId == m.MissionId).ToList();

        // Signal trace: rough search area that shrinks with each bearing taken from a new position
        {
            var c = CommanderAtTier(3);
            var m = Accept(c, MissionCategory.SignalTrace, 3);
            var w = new SpaceWorld(blueprints, audio);
            var target = galaxy[m.TargetSystemIndex];
            w.EnterSystemAfterHyperspace(target);
            w.Entities.RemoveAll(e => !e.IsStation);
            c.CurrentSystemIndex = target.Index;
            MissionEngine.OnSystemEntered(c, target, galaxy, w, isWitchspace: false);
            var site = w.MissionSites.Single(s => s.MissionId == m.MissionId);
            float u0 = site.Uncertainty;
            Assert(u0 > 5000f && site.EstimateOffset.Length() > 100f, "Signal site should start as a wide, offset search area");
            w.Speed = 300f;
            Tick(c, w, 4f);
            Assert(site.Uncertainty == u0, "No bearing may be taken at speed");
            w.Speed = 60f;
            Tick(c, w, 3f);
            float u1 = site.Uncertainty;
            Assert(u1 < u0 * 0.6f, $"A bearing at low speed should shrink the search area ({u0:0} -> {u1:0})");
            Tick(c, w, 4f);
            Assert(site.Uncertainty == u1, "A second bearing from the same spot must not count");
            int fixes = 1;
            for (int j = 0; j < 8 && site.Uncertainty > 0f; j++)
            {
                w.ApplyWorldRotation(Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.9f));
                Assert(w.InSystemJumpNow(c), "Jump drive should work during a signal search");
                Tick(c, w, 3f);
                fixes++;
            }
            Assert(site.Uncertainty == 0f && site.EstimateOffset == Vector3.Zero, $"Repeated bearings should pinpoint the signal (left {site.Uncertainty:0} m)");
            Console.WriteLine($"       Signal trace: pinpointed after {fixes} bearings");
        }

        // Runner bounty: spools a jump when pressed, escapes along its trail, and is found again there
        {
            var c = CommanderAtTier(4);
            var m = Accept(c, MissionCategory.RunnerBounty, 4);
            Assert(m.TrailSystemIndices.Count >= 1, "Runner needs a jump trail");
            int firstTarget = m.TargetSystemIndex;
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            var runner = Ships(w, m).Single(e => e.Callsign == m.TargetCallsign);
            runner.Position = new Vector3(0f, 0f, 1200f);
            Tick(c, w, 20f, 0.25f);
            Assert(m.TrailStep == 1 && m.TargetSystemIndex == m.TrailSystemIndices[0] && m.TargetSystemIndex != firstTarget, "Runner should jump to the first trail system");
            Assert(!Ships(w, m).Any(), "The runner and its wing leave the system when it jumps");
            var w2 = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            var r2 = Ships(w2, m).Single(e => e.Callsign == m.TargetCallsign);
            w2.DestroyMissionEntity(r2, c);
            Assert(m.IsReadyToTurnIn, "Killing the runner after following the wake should complete the contract");
        }

        // Convoy shepherd: the freighter flies to the station; it counts once she is in the docking queue
        {
            var c = CommanderAtTier(3);
            var m = Accept(c, MissionCategory.ConvoyShepherd, 5);
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            var f = Ships(w, m).Single(e => e.IsMissionProtectee);
            Tick(c, w, 7f);
            Assert(f.Speed > 50f, "The convoy should get under way");
            Assert(Ships(w, m).Any(e => e.Hostile), "The first raider wave should arrive");
            var st = w.Entities.First(e => e.IsStation);
            f.Position = st.Position + Vector3.UnitX * 2000f;
            Tick(c, w, 0.2f);
            Assert(m.IsReadyToTurnIn, "The convoy reaching the station should complete the shepherd job");
        }

        // Escort: 1-3 raider waves, and the raiders really shoot the freighter as well as you
        {
            var c = CommanderAtTier(3);
            var waveCounts = new HashSet<int>();
            for (int sd = 1; sd < 40; sd++)
                waveCounts.Add(MissionEngine.BuildContractOfCategory(c, lave, galaxy, MissionCategory.ConvoyShepherd, sd)!.MissionTemplate!.WaveCount);
            Assert(waveCounts.SetEquals([1, 2, 3]), $"Escort jobs should have 1-3 waves (saw {string.Join(",", waveCounts)})");
            var m = Accept(c, MissionCategory.ConvoyShepherd, 5);
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            w.DebugInvulnerable = true;
            var sys = galaxy[m.TargetSystemIndex];
            var f = Ships(w, m).Single(e => e.IsMissionProtectee);
            for (int k = 0; k < 160; k++) w.Update(0.05f, c, sys, (_, _) => { }, () => { }, () => { });
            Assert(Ships(w, m).Any(e => e.Hostile && e.PreyEntityId == f.Id), "Part of the raider wave should go for the freighter");
            float e0 = f.Energy;
            for (int k = 0; k < 900 && f.Energy >= e0 && w.Entities.Contains(f); k++) w.Update(0.05f, c, sys, (_, _) => { }, () => { }, () => { });
            Assert(f.Energy < e0, "Raiders should actually shoot the escorted freighter");
            Assert(m.ProtecteeHullPct < 100f, "Freighter hull % should track the damage");
            Console.WriteLine($"       Escort: waves {string.Join("/", waveCounts.Order())}, freighter hull {m.ProtecteeHullPct:0}% after the first raid");
        }

        // Distress call: a trader under attack hails for help; kill the raiders and it pays
        {
            var c = CommanderAtTier(3);
            var w = new SpaceWorld(blueprints, audio);
            w.EnterSystemAfterHyperspace(lave);
            w.Entities.RemoveAll(e => !e.IsStation);
            w.DebugInvulnerable = true;
            var v = w.SpawnDistressCall(lave, c);
            Assert(v != null && w.DistressActive && w.Hail?.Kind == HailKind.Distress, "Distress call should spawn a victim and open a MAYDAY hail");
            var atk = w.DistressAttackers.ToList();
            Assert(atk.Count is >= 1 and <= 3 && atk.All(a => a.Hostile && a.PreyEntityId == v!.Id), "1-3 pirates should be attacking the trader");
            Assert(w.AnswerHail(0), "MAYDAY hail should be answerable");
            Assert(w.Hail != null, "Being shot must not cut the MAYDAY hail short");
            v!.Energy = 2000f;   // keep it alive for the test
            float e0 = v.Energy;
            for (int k = 0; k < 900 && v.Energy >= e0; k++) w.Update(0.05f, c, lave, (_, _) => { }, () => { }, () => { });
            Assert(v.Energy < e0, "Pirates should damage the trader");
            long cash = c.CashTenths, reward = w.DistressRewardTenths;
            Assert(reward > 0, "Distress call should promise a reward");
            foreach (var a in w.DistressAttackers.ToList()) w.DestroyMissionEntity(a, c);
            w.Update(0.05f, c, lave, (_, _) => { }, () => { }, () => { });
            Assert(!w.DistressActive && c.CashTenths >= cash + reward, "Killing every raider should pay the reward");
            var v2 = w.SpawnDistressCall(lave, c)!;
            var atk2 = w.DistressAttackers.ToList();
            w.DestroyMissionEntity(v2, c);
            w.Update(0.05f, c, lave, (_, _) => { }, () => { }, () => { });
            Assert(!w.DistressActive && atk2.Where(a => w.Entities.Contains(a)).All(a => a.PreyEntityId < 0), "A lost trader ends the call and its raiders turn on you");
            Console.WriteLine($"       Distress call: {atk.Count} raider(s), reward {MarketDatabase.FormatCredits(reward)}");
        }

        // Ring race: rings in order against the clock; missed rings don't count; timeout resets the course
        {
            var c = CommanderAtTier(2);
            var m = Accept(c, MissionCategory.RingRace, 4);
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            Tick(c, w, 0.2f);
            Assert(w.RaceMissionId == m.MissionId && w.RaceRings.Count == m.RequiredCount && w.RaceTimeLimit > 20f, "Arriving should lay out the race course");
            Assert(w.RaceRings[0].Pos.Z > 1500f, "Ring 1 should be ahead of the ship");
            void Fly(RaceRing r, float lateral)
            {
                Vector3 u = Vector3.Normalize(Vector3.Cross(r.Normal, MathF.Abs(r.Normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
                r.Pos = r.Normal * 5f - u * lateral;
                w.StepRaceForTest(0.05f);
                r.Pos = -r.Normal * 5f - u * lateral;
                w.StepRaceForTest(0.05f);
            }
            Fly(w.RaceRings[0], w.RaceRings[0].Radius * 2f);
            Assert(w.RaceNextRing == 0 && !w.RaceRunning, "Flying past a ring must not count");
            Fly(w.RaceRings[0], 0f);
            Assert(w.RaceNextRing == 1 && w.RaceRunning, "Ring 1 should start the clock");
            w.StepRaceForTest(w.RaceTimeLimit + 1f);
            Assert(w.RaceNextRing == 0 && !w.RaceRunning && w.RaceAttempts == 1, "Running out of time should reset the course");
            long purse = m.RewardCreditsTenths;
            foreach (var r in w.RaceRings.ToList()) Fly(r, r.Radius * 0.5f);
            Assert(w.RaceFinishTime.HasValue, "Passing every ring should finish the race");
            Tick(c, w, 0.1f);
            Assert(m.IsReadyToTurnIn && w.RaceRings.Count == 0, "Finishing should complete the contract and clear the course");
            Assert(m.RewardCreditsTenths > purse, "A fast finish should pay the gold bonus");
            Console.WriteLine($"       Ring race: {m.RequiredCount} rings, ring radius {MissionEngine.RaceRingRadius(m.Tier):0} m");
        }

        // Main Story: Act III is the Warden's ring-race trial, Act V an escort of the defector's Python
        {
            var c = CommanderAtTier(4);
            c.StoryAct = 3;
            var o3 = MissionEngine.BuildStoryOffer(c, lave, galaxy)!;
            Assert(MissionEngine.AcceptOffer(c, o3, out _), "Could not accept Act III");
            var m3 = o3.MissionTemplate!;
            Assert(m3.Category == MissionCategory.RingRace && m3.IsStory, "Act III should be a ring race");
            var w3 = Arrive(c, m3);
            c.CurrentSystemIndex = m3.TargetSystemIndex;
            Tick(c, w3, 0.2f);
            Assert(w3.RaceMissionId == m3.MissionId && w3.RaceRings.Count == m3.RequiredCount, "Act III should lay out the Warden's ring course");
            void FlyRing(RaceRing r)
            {
                r.Pos = r.Normal * 5f; w3.StepRaceForTest(0.05f);
                r.Pos = -r.Normal * 5f; w3.StepRaceForTest(0.05f);
            }
            FlyRing(w3.RaceRings[0]);
            Tick(c, w3, 0.1f);
            Assert(Ships(w3, m3).Count(e => e.Hostile) >= 2, "Omega hunters should chase you once the trial starts");
            foreach (var r in w3.RaceRings.Skip(1).ToList()) FlyRing(r);
            Tick(c, w3, 0.1f);
            Assert(m3.IsReadyToTurnIn, "Finishing the trial should complete Act III");
            MissionEngine.OnDocked(c, galaxy[c.CurrentSystemIndex], w3);
            Assert(c.StoryAct == 4, $"Act III turn-in should advance the story (act {c.StoryAct})");

            c.StoryAct = 5;
            c.CurrentSystemIndex = lave.Index;
            var o5 = MissionEngine.BuildStoryOffer(c, lave, galaxy)!;
            Assert(MissionEngine.AcceptOffer(c, o5, out _), "Could not accept Act V");
            var m5 = o5.MissionTemplate!;
            Assert(m5.Category == MissionCategory.ConvoyShepherd && m5.HasProtectee && m5.WaveCount == 3, "Act V should be a 3-wave escort");
            var w5 = Arrive(c, m5);
            c.CurrentSystemIndex = m5.TargetSystemIndex;
            var py = Ships(w5, m5).Single(e => e.IsMissionProtectee);
            Assert(py.Type == ShipType.Python, "Act V escorts the defector's Bison");
            for (int wave = 1; wave <= 3; wave++)
            {
                Tick(c, w5, 9f);
                if (wave < 3) foreach (var r in Ships(w5, m5).Where(e => e.Hostile).ToList()) w5.DestroyMissionEntity(r, c);
            }
            var boss = Ships(w5, m5).SingleOrDefault(e => e.Callsign == MissionEngine.StoryEscortBossCallsign);
            Assert(boss != null && boss.Type == ShipType.FederalCorvette && boss.PreyEntityId == py.Id, "The final wave should bring the Omega Corvette after the Bison");
            Assert(!m5.IsReadyToTurnIn, "Killing waves alone must not finish the escort");
            py.Position = w5.Entities.First(e => e.IsStation).Position + Vector3.UnitX * 2000f;
            Tick(c, w5, 0.1f);
            Assert(m5.IsReadyToTurnIn, "Reaching safe space should complete Act V");
            MissionEngine.OnDocked(c, galaxy[c.CurrentSystemIndex], w5);
            Assert(c.StoryAct == 6, $"Act V turn-in should advance the story (act {c.StoryAct})");
            Console.WriteLine("       Main story: Act III ring-race trial and Act V escort both complete and advance");
        }

        // Mining claim: break rocks, ore fragments are magnetised into the hopper, claim jumpers at half
        {
            var c = CommanderAtTier(3);
            var m = Accept(c, MissionCategory.MiningContract, 3);
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            w.DebugInvulnerable = true;
            var sys = galaxy[m.TargetSystemIndex];
            Assert(w.Entities.Count(e => e.Type == ShipType.Asteroid) >= 7, "Mining claim needs a rock field");
            Assert(MissionEngine.WantsMissionOre(c), "An unfinished mining claim in this system wants ore");
            var rock = w.Entities.First(e => e.Type == ShipType.Asteroid);
            w.DestroyMissionEntity(rock, c);
            foreach (var b in w.Entities.Where(e => e.Type == ShipType.Boulder).ToList()) w.DestroyMissionEntity(b, c);
            var spl = w.Entities.FirstOrDefault(e => e.Type == ShipType.Splinter);
            Assert(spl != null, "Breaking rocks should leave ore fragments");
            spl!.Position = new Vector3(0f, 0f, 25f);
            spl.PrevPosition = spl.Position;
            w.Update(0.02f, c, sys, (_, _) => { }, () => { }, () => { });
            Assert(m.CurrentCount == 1, "Flying through a fragment should put ore in the hopper (no fuel scoops needed)");
            while (m.CurrentCount * 2 < m.RequiredCount) MissionEngine.OnOreScooped(c, w);
            Tick(c, w, 0.1f);
            Assert(Ships(w, m).Count(e => e.Hostile) == m.EscortCount, "Claim jumpers should arrive at half the quota");
            while (!m.IsReadyToTurnIn) MissionEngine.OnOreScooped(c, w);
            Assert(m.CurrentCount == m.RequiredCount, "Filling the quota completes the claim");
        }

        // Debris run: the flight recorder sits inside a tumbling rock field
        {
            var c = CommanderAtTier(3);
            var m = Accept(c, MissionCategory.DebrisRun, 4);
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            w.DebugInvulnerable = true;
            Assert(w.Entities.Count(e => e.IsRock) >= 30, "Debris run needs a dense debris field");
            Assert(w.Entities.Count(e => e.IsRock && e.Speed > 1f) >= 30, "The debris should be moving");
            var pod = Ships(w, m).Single(e => e.IsCanister);
            pod.Position = new Vector3(0f, 0f, 40f);
            pod.PrevPosition = pod.Position;
            w.Update(0.02f, c, galaxy[m.TargetSystemIndex], (_, _) => { }, () => { }, () => { });
            Assert(m.IsReadyToTurnIn, "Scooping the flight recorder completes the run");
        }

        // Capture alive: disable to surrender (a killing shot is spared once), tow it in; killing the prisoner fails
        {
            var c = CommanderAtTier(3);
            var m = Accept(c, MissionCategory.CaptureAlive, 5);
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            var t = Ships(w, m).Single(e => e.Callsign == m.ProtecteeCallsign);
            Assert(t.Hostile, "The fugitive fights back");
            t.Energy = t.Blueprint.MaxEnergy * 0.2f;
            Tick(c, w, 0.1f);
            Assert(t.IsMissionProtectee && !t.Hostile && t.Speed == 0f, "Below 30% hull the fugitive should surrender");
            t.Position = new Vector3(0f, 0f, 150f);
            w.Speed = 40f;
            Tick(c, w, 2f);
            Assert(w.TowSpeedCap > 0f, "Coming alongside slowly should lock the tow");
            w.Entities.First(e => e.IsStation).Position = new Vector3(0f, 0f, 3000f);
            Tick(c, w, 0.1f);
            Assert(m.IsReadyToTurnIn && w.TowSpeedCap == 0f, "Towing the prisoner to the station completes the capture");

            var c2 = CommanderAtTier(3);
            var m2 = Accept(c2, MissionCategory.CaptureAlive, 6);
            var w2 = Arrive(c2, m2);
            c2.CurrentSystemIndex = m2.TargetSystemIndex;
            var t2 = Ships(w2, m2).Single(e => e.Callsign == m2.ProtecteeCallsign);
            t2.Energy = -5f;
            Assert(MissionEngine.TrySpareCaptureTarget(c2, t2, w2) && t2.Energy > 0f && t2.IsMissionProtectee, "A killing shot should make it surrender instead (once)");
            Assert(!MissionEngine.TrySpareCaptureTarget(c2, t2, w2), "A surrendered prisoner is not spared again");
            w2.DestroyMissionEntity(t2, c2);
            Assert(!c2.ActiveMissions.Contains(m2), "Killing the prisoner fails the capture");
        }

        // Decoy bounty: three identical suspects, scan to find the real one; killing a decoy is a crime
        {
            var c = CommanderAtTier(3);
            var m = Accept(c, MissionCategory.DecoyBounty, 7);
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            var sus = Ships(w, m);
            Assert(sus.Count == 3 && sus.All(e => e.IsScanTarget && !e.Hostile && e.Type == m.TargetShipType), "Three identical, peaceful suspects");
            string real = "SUSPECT " + "ABC"[m.WaveCount];
            var fake = sus.First(e => e.Callsign != real);
            var realShip = sus.Single(e => e.Callsign == real);
            foreach (var e in sus) e.Position = new Vector3(6000f, 0f, 6000f);
            fake.Position = new Vector3(0f, 0f, 300f);
            fake.Speed = 0f;
            w.Speed = 0f;
            w.DebugInvulnerable = true;
            for (int k = 0; k < 40; k++) w.Update(0.05f, c, galaxy[m.TargetSystemIndex], (_, _) => { }, () => { }, () => { });
            Assert(w.ScanPulsesPlayed >= 3 && w.ActiveScanKind == ScanSoundKind.Ship, $"Scanning a ship should play sonar pulses ({w.ScanPulsesPlayed})");
            Assert(SpaceWorld.ScanSoundKindFor(w.SpawnShip(ShipType.Thargoid, new Vector3(0f, 0f, 9000f), hostile: false)) == ScanSoundKind.Alien
                && SpaceWorld.ScanSoundKindFor(w.SpawnShip(ShipType.Shuttle, new Vector3(0f, 0f, 9500f), hostile: false)) == ScanSoundKind.Structure,
                "Kryll get the alien scan voice, probes the structure voice");
            Tick(c, w, 4f);
            Assert(fake.Callsign == "CLEARED CIVILIAN" && !fake.IsScanTarget && !m.IsReadyToTurnIn, "Scanning a decoy clears it");
            int legal = c.LegalScore;
            w.DestroyMissionEntity(fake, c);
            Assert(c.LegalScore >= legal + 25 && !m.IsReadyToTurnIn, "Killing a decoy is a crime and doesn't count");
            realShip.Position = new Vector3(0f, 0f, 300f);
            Tick(c, w, 4f);
            Assert(realShip.Callsign == m.TargetCallsign && realShip.Hostile, "Scanning the real one reveals it");
            w.DestroyMissionEntity(realShip, c);
            Assert(m.IsReadyToTurnIn, "Killing the revealed target completes the bounty");
        }

        // Tail the courier: keep 1.5-5.5 km; at the meeting choose report or blackmail
        {
            var c = CommanderAtTier(3);
            var m = Accept(c, MissionCategory.TailCourier, 8);
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            var cour = Ships(w, m).Single(e => e.Callsign == m.ProtecteeCallsign);
            cour.Position = new Vector3(0f, 0f, 3000f);
            Tick(c, w, MissionEngine.TailDistance / MissionEngine.TailCourierSpeed + 2f);
            Assert(Ships(w, m).Any(e => e.Callsign == m.EscortCallsign), "The courier should reach its meeting");
            Assert(w.Hail?.Kind == HailKind.Intel, "GalCop Intel should call at the meeting");
            long fee = m.RewardCreditsTenths;
            int legal = c.LegalScore;
            Assert(w.AnswerHail(1), "Blackmail choice should be available");
            Assert(m.IsReadyToTurnIn && m.RewardCreditsTenths > fee && c.LegalScore >= legal + 20, "Blackmail pays more and is a crime");
            Assert(Ships(w, m).Any(e => e.Callsign == m.EscortCallsign && e.Hostile), "The blackmailed contact comes after you");

            var c2 = CommanderAtTier(3);
            var m2 = Accept(c2, MissionCategory.TailCourier, 9);
            var w2 = Arrive(c2, m2);
            c2.CurrentSystemIndex = m2.TargetSystemIndex;
            Ships(w2, m2).Single(e => e.Callsign == m2.ProtecteeCallsign).Position = new Vector3(0f, 0f, 800f);
            Tick(c2, w2, MissionEngine.TailSpotSeconds + 1f);
            Assert(!c2.ActiveMissions.Contains(m2), "Tailing too close gets you spotted");
        }

        // Double-cross: the broker offers more for the cargo; selling brings enforcers, refusing brings a fight
        {
            var c = CommanderAtTier(3);
            var m = Accept(c, MissionCategory.DoubleCross, 10);
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            var broker = Ships(w, m).Single(e => e.Callsign == m.ProtecteeCallsign);
            broker.Position = new Vector3(0f, 0f, 3000f);
            Tick(c, w, 0.1f);
            Assert(w.Hail?.Kind == HailKind.Broker, "The broker should hail with an offer");
            long cash = c.CashTenths, offer = MissionEngine.DoubleCrossOfferTenths(m);
            Assert(w.AnswerHail(0), "Selling should be available");
            Assert(c.CashTenths == cash + offer && !c.ActiveMissions.Contains(m) && c.BetrayalHunterWaves == MissionEngine.DoubleCrossHunterWaves,
                "Selling pays the broker's price, drops the delivery and sets enforcers on you");
            var w2 = new SpaceWorld(blueprints, audio);
            w2.EnterSystemAfterHyperspace(lave);
            w2.Entities.RemoveAll(e => !e.IsStation);
            MissionEngine.OnSystemEntered(c, lave, galaxy, w2, isWitchspace: false);
            Assert(w2.Entities.Count(e => e.Callsign == "ENFORCER" && e.Hostile) == 2 && c.BetrayalHunterWaves == MissionEngine.DoubleCrossHunterWaves - 1,
                "Enforcers should wait for you on the next arrival");

            var c2 = CommanderAtTier(3);
            var m2 = Accept(c2, MissionCategory.DoubleCross, 11);
            var w3 = Arrive(c2, m2);
            c2.CurrentSystemIndex = m2.TargetSystemIndex;
            Ships(w3, m2).Single(e => e.Callsign == m2.ProtecteeCallsign).Position = new Vector3(0f, 0f, 3000f);
            Tick(c2, w3, 0.1f);
            Assert(w3.AnswerHail(1), "Refusing should be available");
            Assert(c2.ActiveMissions.Contains(m2) && Ships(w3, m2).All(e => e.Hostile), "Refusing keeps the delivery and the broker's crew opens fire");
            MissionEngine.OnDocked(c2, galaxy[m2.TargetSystemIndex], w3);
            Assert(!c2.ActiveMissions.Contains(m2), "Docking at the client completes the loyal delivery");
            Console.WriteLine("       New contracts: mining, debris run, capture alive, decoy bounty, tail courier, double-cross all verified");
        }

        // Rock ambush: cloaked, off the scanner, decloaks when you get close
        {
            var c = CommanderAtTier(4);
            var m = Accept(c, MissionCategory.RockAmbush, 6);
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            var amb = Ships(w, m);
            Assert(amb.Count == m.RequiredCount && amb.All(e => e.IsCloaked && e.HiddenFromScanner && !e.Hostile), "Ambushers should hide cloaked");
            Assert(w.Entities.Count(e => e.IsRock) >= 10, "The ambush needs a rock field");
            amb[0].Position = new Vector3(0f, 0f, 800f);
            Tick(c, w, 0.2f);
            Assert(amb[0].Hostile && !amb[0].IsCloaked && !amb[0].HiddenFromScanner, "Flying close should flush the ambusher out");
            foreach (var e in amb) w.DestroyMissionEntity(e, c);
            Assert(m.IsReadyToTurnIn, "Killing every ambusher completes the contract");
        }

        // Pirate toll: stop dead to pay (-40%), or refuse and fight (+30% if you win)
        {
            var c = CommanderAtTier(3);
            var m = Accept(c, MissionCategory.PirateToll, 7);
            long fee = m.RewardCreditsTenths;
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            int ti = 0;
            foreach (var e in Ships(w, m)) e.Position = new Vector3(-600f + 600f * ti++, 0f, 2500f);   // we're at the toll gate
            w.Speed = 0f;
            Tick(c, w, 3.5f);
            Assert(m.TollPaid && m.RewardCreditsTenths == (long)(fee * 0.6), "Stopping should pay the toll and cut the fee by 40%");
            Assert(Ships(w, m).All(e => !e.Hostile), "Paid collectors must not attack");

            var c2 = CommanderAtTier(3);
            var m2 = Accept(c2, MissionCategory.PirateToll, 8);
            long fee2 = m2.RewardCreditsTenths;
            var w2 = Arrive(c2, m2);
            c2.CurrentSystemIndex = m2.TargetSystemIndex;
            w2.Speed = 250f;
            Tick(c2, w2, 26f, 0.5f);
            Assert(Ships(w2, m2).All(e => e.Hostile), "Ignoring the demand should make the collectors attack");
            foreach (var e in Ships(w2, m2)) w2.DestroyMissionEntity(e, c2);
            Tick(c2, w2, 0.2f);
            Assert(!m2.TollPaid && m2.RewardCreditsTenths == (long)(fee2 * 1.3), "Beating the toll gate should add 30% to the fee");
        }

        // Customs run: fast and in a picket's nose gets you scanned; slow and out of the cone stays clean
        {
            var c = CommanderAtTier(3);
            var m = Accept(c, MissionCategory.CustomsRun, 9);
            long fee = m.RewardCreditsTenths;
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            var pickets = Ships(w, m);
            foreach (var p in pickets) { p.Position = new Vector3(0f, 0f, 9000f); }
            var watcher = pickets[0];
            watcher.Position = new Vector3(0f, 0f, 1200f);
            watcher.Nose = -Vector3.UnitZ; watcher.Side = -Vector3.UnitX; watcher.Roof = Vector3.UnitY;
            w.Speed = 40f;
            watcher.Nose = Vector3.UnitZ; watcher.Side = Vector3.UnitX;   // looking away
            Tick(c, w, 3f);
            Assert(!m.CustomsBusted, "Slow and out of the picket's cone should stay unseen");
            watcher.Nose = -Vector3.UnitZ; watcher.Side = -Vector3.UnitX;
            w.Speed = 350f;
            int legal = c.LegalScore;
            Tick(c, w, 8f);
            Assert(m.CustomsBusted && m.RewardCreditsTenths == fee / 2 && c.LegalScore > legal && watcher.Hostile, "Fast inside the cone should get you scanned and busted");
        }

        // Beacon chain: each scan reveals the next waypoint; the last one completes it
        {
            var c = CommanderAtTier(3);
            var m = Accept(c, MissionCategory.BeaconChain, 10);
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            for (int step = 0; step < m.RequiredCount && !m.IsReadyToTurnIn; step++)
            {
                w.ActivateAllMissionSites();
                var b = w.Entities.First(e => e.MissionId == m.MissionId && e.IsScanTarget);
                b.Position = new Vector3(0f, 0f, 300f);
                Tick(c, w, 7f);
                foreach (var e in Ships(w, m).Where(e => !e.IsScanTarget && e.Hostile)) w.DestroyMissionEntity(e, c);
                if (!m.IsReadyToTurnIn)
                    Assert(w.MissionSites.Any(s => s.MissionId == m.MissionId && !s.Activated), $"Beacon {step + 1} should reveal the next waypoint");
            }
            Assert(m.IsReadyToTurnIn && m.CurrentCount == m.RequiredCount, $"Scanning all {m.RequiredCount} beacons should finish the chain");
        }

        // Salvage tow: lock at low speed, speed capped and jump drive locked, delivered near the station
        {
            var c = CommanderAtTier(3);
            var m = Accept(c, MissionCategory.SalvageTow, 11);
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            var wreck = Ships(w, m).Single(e => e.IsMissionProtectee);
            wreck.Position = new Vector3(0f, 0f, 150f);
            w.Speed = 200f;
            Tick(c, w, 2f);
            Assert(w.TowSpeedCap == 0f, "The tow must not lock at speed");
            w.Speed = 50f;
            Tick(c, w, 2f);
            Assert(w.TowSpeedCap == MissionEngine.TowSpeedCap && w.MaxPlayerSpeed == MissionEngine.TowSpeedCap, "Tow should lock and cap speed");
            Assert(!w.InSystemJumpNow(c), "Jump drive must be offline while towing");
            var st = w.Entities.First(e => e.IsStation);
            st.Position = new Vector3(0f, 0f, 3500f);
            Tick(c, w, 0.2f);
            Assert(m.IsReadyToTurnIn && w.TowSpeedCap == 0f, "Hauling the wreck to the station should complete the tow");
        }

        // Recon: hold the target in the forward view at range; getting close blows your cover; killing it fails
        {
            var c = CommanderAtTier(3);
            var m = Accept(c, MissionCategory.ReconSurvey, 12);
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            var t = Ships(w, m).Single(e => e.Callsign == m.TargetCallsign);
            t.Position = new Vector3(0f, 0f, 500f);
            Tick(c, w, 0.2f);
            Assert(Ships(w, m).Where(e => e.IsMissionEscort).All(e => e.Hostile), "Crowding the target should alert its pickets");
            t.Position = new Vector3(0f, 0f, 2200f);
            t.Speed = 0f;
            w.View = CockpitView.Front;
            Tick(c, w, MissionEngine.ReconSeconds + 1f);
            Assert(m.IsReadyToTurnIn, "Holding the target in view at 1.2-4 km should complete the recording");

            var c2 = CommanderAtTier(3);
            var m2 = Accept(c2, MissionCategory.ReconSurvey, 13);
            var w2 = Arrive(c2, m2);
            c2.CurrentSystemIndex = m2.TargetSystemIndex;
            w2.DestroyMissionEntity(Ships(w2, m2).Single(e => e.Callsign == m2.TargetCallsign), c2);
            Assert(!c2.ActiveMissions.Contains(m2), "Destroying the recon target should fail the contract");
        }

        // Outpost defence: waves keep coming until every raider is down
        {
            var c = CommanderAtTier(4);
            var m = Accept(c, MissionCategory.OutpostDefense, 14);
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            Assert(Ships(w, m).Any(e => e.IsMissionProtectee && e.Type == ShipType.HexagonOutpost), "An outpost should be there to defend");
            int waves = 0;
            for (int guard = 0; guard < 10 && !m.IsReadyToTurnIn; guard++)
            {
                var raiders = Ships(w, m).Where(e => e.Hostile).ToList();
                if (raiders.Count > 0) waves++;
                foreach (var r in raiders) w.DestroyMissionEntity(r, c);
                Tick(c, w, 7f);
            }
            Assert(m.IsReadyToTurnIn && waves == m.WaveCount, $"Expected {m.WaveCount} waves before the outpost is safe, saw {waves}");
        }

        // Bounty: wingmen don't count, the named target does
        {
            var c = CommanderAtTier(5);
            var m = Accept(c, MissionCategory.BountyHunt, 11);
            var w = Arrive(c, m);
            var escorts = w.Entities.Where(e => e.MissionId == m.MissionId && e.IsMissionEscort).ToList();
            var boss = w.Entities.Single(e => e.MissionId == m.MissionId && !e.IsMissionEscort);
            Assert(escorts.Count == m.EscortCount && m.EscortCount >= 1, $"Tier-5 bounty should spawn its {m.EscortCount} wingmen");
            w.DestroyMissionEntity(escorts[0], c);
            Assert(!m.IsReadyToTurnIn && m.CurrentCount == 0, "Killing a wingman must not complete the bounty");
            w.DestroyMissionEntity(boss, c);
            Assert(m.IsReadyToTurnIn, "Killing the bounty target should complete the objective");
        }

        // Search & rescue: every pod spawns and must be scooped
        {
            var c = CommanderAtTier(3);
            var m = Accept(c, MissionCategory.SearchAndRescue, 5);
            var w = Arrive(c, m);
            var pods = w.Entities.Where(e => e.MissionId == m.MissionId && e.IsCanister).ToList();
            Assert(pods.Count == m.RequiredCount && pods.All(p => p.Type == ShipType.EscapePod), $"Expected {m.RequiredCount} escape pods, got {pods.Count}");
            foreach (var p in pods.Take(pods.Count - 1)) MissionEngine.OnCanisterScooped(c, p, w);
            Assert(!m.IsReadyToTurnIn, "Rescue should not complete until every pod is scooped");
            MissionEngine.OnCanisterScooped(c, pods[^1], w);
            Assert(m.IsReadyToTurnIn, "Rescue should complete once all pods are scooped");
        }

        // Pirate nest: asteroid field + the full raider count
        {
            var c = CommanderAtTier(4);
            var m = Accept(c, MissionCategory.PirateNest, 3);
            var w = Arrive(c, m);
            Assert(w.Entities.Count(e => e.MissionId == m.MissionId && e.Hostile) == m.RequiredCount, "Pirate nest should spawn every raider");
            Assert(w.Entities.Count(e => e.IsRock) >= 3, "Pirate nest should be hidden in an asteroid field");
        }

        // Convoy: the freighter takes fire from nearby raiders; losing it fails the contract
        {
            var c = CommanderAtTier(5);
            var m = Accept(c, MissionCategory.ConvoyEscort, 9);
            var w = Arrive(c, m);
            var prot = w.Entities.Single(e => e.IsMissionProtectee);
            Assert(!prot.Hostile && prot.Callsign == m.ProtecteeCallsign, "Convoy freighter should spawn friendly with its name");
            foreach (var r in w.Entities.Where(e => e.MissionId == m.MissionId && e.Hostile)) r.Position = prot.Position + new Vector3(0f, 0f, 400f);
            for (int f = 0; f < 6000 && c.ActiveMissions.Contains(m); f++)
            {
                foreach (var r in w.Entities.Where(e => e.MissionId == m.MissionId && e.Hostile)) r.Position = prot.Position + new Vector3(0f, 0f, 400f);
                MissionEngine.OnSpaceUpdate(0.05f, c, w);
            }
            Assert(!c.ActiveMissions.Contains(m) && c.MissionsFailed == 1, "Losing the convoy freighter should fail the contract");
        }

        // Assassination: pays, but GalCop notices
        {
            var c = CommanderAtTier(3);
            c.LegalScore = 0;
            var o = MissionEngine.BuildContractOfCategory(c, anarchy, galaxy, MissionCategory.Assassination, 2)!;
            Assert(MissionEngine.AcceptOffer(c, o, out _), "Could not accept assassination");
            var m = o.MissionTemplate!;
            m.IsReadyToTurnIn = true;
            m.GroundDone = true;
            var w = new SpaceWorld(blueprints, audio);
            long cash0 = c.CashTenths;
            MissionEngine.OnDocked(c, galaxy[m.TargetSystemIndex], w);
            Assert(c.CashTenths > cash0 && c.LegalScore >= m.RewardLegalPenalty && c.Status != LegalStatus.Clean,
                "Assassination should pay and add its legal penalty");
        }

        // A rookie's bar: Act I, contracts, no arcs; Supernova needs Established standing
        {
            var rookie = CommanderState.CreateDefault("ROOKIE");
            var offers = MissionEngine.GenerateBarOffers(rookie, lave, galaxy);
            Assert(offers.Count(o => MissionEngine.IsProceduralContract(o.MissionTemplate ?? new MissionInstance { IsStory = true })) == 3, "Rookie should see exactly 3 contracts");
            Assert(offers.All(o => o.MissionTemplate == null || o.MissionTemplate.Category != MissionCategory.ClassicSupernova), "Supernova evacuation should need Established standing");
            Assert(!offers.Any(o => o.IsStory), "A rookie at home must not see the main story yet");
            Assert(MissionEngine.GetBartenderInfo(rookie, lave, galaxy).RumorText.Contains("fly first"), "The bartender should hint at the main story");
        }

        // Main story pacing: the next act waits one jump, and Act III needs Established standing
        {
            var c = CommanderState.CreateDefault("PACE");
            c.StoryAct = 3;
            var locked = MissionEngine.GenerateBarOffers(c, lave, galaxy).FirstOrDefault(o => o.IsStory);
            Assert(locked != null && locked.IsLocked && locked.LockReason.Contains("ESTABLISHED"), "Act III should be locked for a rookie with a reason");
            c.MissionsCompleted = 5;
            var open = MissionEngine.GenerateBarOffers(c, lave, galaxy).FirstOrDefault(o => o.IsStory);
            Assert(open != null && !open.IsLocked, "Act III should open at Established standing");
            c.MainActReadyAtMissions = c.MissionsCompleted + 2;
            var paced = MissionEngine.GenerateBarOffers(c, lave, galaxy).FirstOrDefault(o => o.IsStory);
            Assert(paced != null && paced.IsLocked && paced.LockReason.Contains("2 MORE CONTRACTS"), "Main story should wait for contracts between acts");
            c.MissionsCompleted += 2;
            c.ArcReadyAtJump["MAIN"] = c.JumpsMade + 4;
            paced = MissionEngine.GenerateBarOffers(c, lave, galaxy).FirstOrDefault(o => o.IsStory);
            Assert(paced != null && paced.IsLocked && paced.LockReason.Contains("4 MORE HYPERSPACE JUMPS"), "Main story should wait for jumps between acts");
            c.JumpsMade += 4;
            Assert(!MissionEngine.GenerateBarOffers(c, lave, galaxy).First(o => o.IsStory).IsLocked, "Main story act should reopen after the wait");
            int totalJumps = 0, totalJobs = 0;
            for (int a = 1; a <= 6; a++) { totalJumps += MissionEngine.MainActCooldownJumps(a); totalJobs += MissionEngine.MainActContractsBetween(a); }
            Console.WriteLine($"       Main story pacing: >= {totalJumps} jumps and {totalJobs} extra contracts between Act I and Act VII");
        }

        // Main story demands: Act I hounds must die before docking counts; Act IV bodyguards don't count; long jammed scans
        {
            var c = CommanderState.CreateDefault("DEMAND");
            c.JumpsMade = MissionEngine.MainActOneMinJumps;
            c.MissionsCompleted = MissionEngine.MainActOneMinMissions;
            var away = galaxy.First(s => s.Index != lave.Index && s.Index != MissionEngine.HomeSystemIndex);
            c.CurrentSystemIndex = away.Index;
            var o = MissionEngine.GenerateBarOffers(c, away, galaxy).First(x => x.IsStory && !x.IsLocked);
            Assert(o.DetailText.Contains("hounds"), "Act I briefing should mention the hounds");
            Assert(MissionEngine.AcceptOffer(c, o, out _), "Could not accept Act I");
            var m = c.ActiveMissions.Single(x => x.IsStory);
            var w = Arrive(c, m);
            c.CurrentSystemIndex = m.TargetSystemIndex;
            var hounds = w.Entities.Where(e => e.MissionId == m.MissionId && e.Hostile).ToList();
            Assert(hounds.Count == 2 && !m.IsReadyToTurnIn, $"Act I should spawn 2 hounds and not be ready on arrival (hounds={hounds.Count}, ready={m.IsReadyToTurnIn})");
            MissionEngine.OnSpaceUpdate(0.05f, c, w);
            Assert(!m.IsReadyToTurnIn, "Act I must not complete while hounds are alive");
            foreach (var h in hounds) w.DestroyMissionEntity(h, c);
            MissionEngine.OnSpaceUpdate(0.05f, c, w);
            Assert(m.IsReadyToTurnIn, "Act I should be ready after the hounds are destroyed");

            var c4 = CommanderAtTier(5);
            c4.StoryAct = 4;
            var o4 = MissionEngine.GenerateBarOffers(c4, lave, galaxy).First(x => x.IsStory && !x.IsLocked);
            Assert(MissionEngine.AcceptOffer(c4, o4, out _), "Could not accept Act IV");
            var m4 = c4.ActiveMissions.Single(x => x.IsStory);
            var w4 = Arrive(c4, m4);
            var outriders = w4.Entities.Where(e => e.MissionId == m4.MissionId && e.IsMissionEscort).ToList();
            Assert(outriders.Count == 2, $"Act IV should field 2 outriders, got {outriders.Count}");
            foreach (var e in outriders) w4.DestroyMissionEntity(e, c4);
            Assert(!m4.IsReadyToTurnIn, "Killing Act IV outriders must not complete the act");

            // Act VI: the Seed Spire grows out of a Reaper hive that keeps launching drones
            var c6 = CommanderAtTier(5);
            c6.StoryAct = 6;
            var o6 = MissionEngine.GenerateBarOffers(c6, lave, galaxy).First(x => x.IsStory && !x.IsLocked);
            Assert(MissionEngine.AcceptOffer(c6, o6, out _), "Could not accept Act VI");
            var m6 = c6.ActiveMissions.Single(x => x.IsStory);
            var w6 = Arrive(c6, m6);
            c6.CurrentSystemIndex = m6.TargetSystemIndex;
            var hive = w6.Entities.SingleOrDefault(e => e.MissionId == m6.MissionId && e.Type == ShipType.ThargoidHive);
            Assert(hive != null && hive.Callsign == "REAPER HIVE" && !hive.Hostile, "Act VI should feature the Reaper hive");
            int drones0 = w6.Entities.Count(e => e.MissionId == m6.MissionId && e.Type == ShipType.Thargon);
            foreach (var e in w6.Entities.Where(e => e.MissionId == m6.MissionId && e.Hostile).ToList()) w6.DestroyMissionEntity(e, c6);
            for (float t = 0f; t < MissionEngine.ReaperHiveWaveSeconds + 1f; t += 0.25f) MissionEngine.OnSpaceUpdate(0.25f, c6, w6);
            int drones1 = w6.Entities.Count(e => e.MissionId == m6.MissionId && e.Type == ShipType.Thargon);
            Assert(drones0 >= 1 && drones1 >= 2, $"The Reaper hive should launch new drones (start {drones0}, after wave {drones1})");
            w4.DestroyMissionEntity(w4.Entities.Single(e => e.MissionId == m4.MissionId && e.Hostile), c4);
            Assert(m4.IsReadyToTurnIn, "Destroying the Garrotte should complete Act IV");

            Assert(MissionEngine.ScanSecondsFor(new MissionInstance { StoryArcId = "MAIN", StoryAct = 6 }) >= 7.5f
                && MissionEngine.ScanSecondsFor(new MissionInstance()) <= 3f, "Story scans should be longer than contract scans");
        }
    }

    private readonly record struct DogfightStats(int Rams, int Passes, float HugFraction, float Closest, int BreakOffs, float FiringFraction, float AvgRange, string StateMix);

    /// <summary>
    /// Headless dogfight: 4 attackers vs an invulnerable player flying a weaving course. Measures how often the AI
    /// rams the player, how many distinct attack passes it makes, and how much time it spends glued to the player.
    /// </summary>
    /// <summary>
    /// Balance probe: the player sits still (no steering, no shooting) while <paramref name="attackers"/> attack.
    /// Returns seconds until the ship is destroyed, or <paramref name="maxSeconds"/> if it survives.
    /// </summary>
    internal static float SittingDuckSeconds(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, StarSystem sys,
        Difficulty difficulty, ShipType[] attackers, float maxSeconds)
    {
        using var audio = new AudioSynth();
        var cmd = CommanderState.CreateDefault("DUCK");
        cmd.Difficulty = difficulty;
        var world = new SpaceWorld(blueprints, audio);
        world.LaunchFromStation(sys);
        world.Entities.Clear();
        world.PlanetPos = new Vector3(0f, 0f, 2_000_000f);
        world.SunPos = new Vector3(0f, 2_000_000f, 0f);
        world.Speed = 60f;
        world.Difficulty = difficulty;
        for (int i = 0; i < attackers.Length; i++)
            world.SpawnShip(attackers[i], new Vector3(-500f + i * 400f, 80f * i, 1600f + i * 150f), hostile: true);
        const float dt = 0.02f;
        for (float t = 0f; t < maxSeconds; t += dt)
        {
            world.Speed = 60f;
            bool died = false;
            world.Update(dt, cmd, sys, (_, _) => { }, () => { }, () => died = true);
            if (died || world.TotalEnergyFraction <= 0.001f) return t;
        }
        return maxSeconds;
    }

    private static DogfightStats RunDogfightSimulation(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, StarSystem sys, float seconds)
    {
        using var audio = new AudioSynth();
        var cmd = CommanderState.CreateDefault();
        var world = new SpaceWorld(blueprints, audio);
        world.LaunchFromStation(sys);
        world.Entities.Clear();
        world.DebugInvulnerable = true;
        world.PlanetPos = new Vector3(0f, 0f, 2_000_000f);
        world.SunPos = new Vector3(0f, 2_000_000f, 0f);

        var attackers = new List<SpaceEntity>
        {
            world.SpawnShip(ShipType.Sidewinder, new Vector3(600f, 100f, 1500f), hostile: true),
            world.SpawnShip(ShipType.Viper, new Vector3(-800f, -200f, 1200f), hostile: true),
            world.SpawnShip(ShipType.Mamba, new Vector3(0f, 400f, -1400f), hostile: true),
            world.SpawnShip(ShipType.AspMk2, new Vector3(1200f, 0f, 600f), hostile: true),
        };
        var ids = attackers.Select(a => a.Id).ToHashSet();
        var wasClose = new Dictionary<int, bool>();
        int passes = 0, hugFrames = 0, frames = 0, firingFrames = 0;
        float closest = float.MaxValue, rangeSum = 0f;
        var stateFrames = new Dictionary<AiState, int>();

        const float dt = 0.02f;
        int total = (int)(seconds / dt);
        for (int f = 0; f < total; f++)
        {
            float t = f * dt;
            // Player weaves: alternating pitch/roll turns and straight legs, varying throttle
            world.Speed = 140f + 120f * (0.5f + 0.5f * MathF.Sin(t * 0.23f));
            float pitch = (t % 14f) < 8f ? 0.55f * MathF.Sin(t * 0.7f) : 0f;
            float roll = 0.35f * MathF.Sin(t * 0.31f);
            world.ApplyWorldRotation(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll * dt) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch * dt));

            world.Update(dt, cmd, sys, (_, _) => { }, () => { }, () => { });

            foreach (var e in world.Entities)
            {
                if (!ids.Contains(e.Id)) continue;
                e.Energy = e.Blueprint.MaxEnergy; // keep every attacker in the fight for the whole run
                float d = e.Position.Length();
                closest = MathF.Min(closest, d - e.Blueprint.BoundingRadius - SpaceWorld.PlayerRadius);
                if (d < 250f + e.Blueprint.BoundingRadius) hugFrames++;
                if (d < 1800f && Vector3.Dot(e.Nose, -e.Position / d) > 0.93f) firingFrames++;
                rangeSum += d;
                stateFrames[e.Ai] = stateFrames.GetValueOrDefault(e.Ai) + 1;
                frames++;
                bool close = wasClose.TryGetValue(e.Id, out bool c) && c;
                if (!close && d < 700f) wasClose[e.Id] = true;
                else if (close && d > 950f) { wasClose[e.Id] = false; passes++; }
            }
        }

        int breakOffs = world.Entities.Where(e => ids.Contains(e.Id)).Sum(e => e.AiBreakOffs);
        string mix = string.Join(" ", stateFrames.OrderBy(k => k.Key).Select(k => $"{k.Key}={(float)k.Value / Math.Max(1, frames):P0}"));
        return new DogfightStats(world.PlayerShipCollisionCount, passes, frames > 0 ? (float)hugFrames / frames : 0f, closest,
            breakOffs, frames > 0 ? (float)firingFrames / frames : 0f, frames > 0 ? rangeSum / frames : 0f, mix);
    }

    private static void RunHyperspaceCountdownVerification(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, StarSystem[] systems)
    {
        using var audio = new AudioSynth();
        var cmd = CommanderState.CreateDefault();
        var world = new SpaceWorld(blueprints, audio);
        var cur = systems[cmd.CurrentSystemIndex];
        var dest = systems.First(s => s.Index != cur.Index && StarSystem.DistanceLightYears(cur, s) <= 7.0);
        world.LaunchFromStation(cur);
        world.Entities.Clear();
        world.DebugInvulnerable = true;
        int jumps = 0;
        void Step(float secs)
        {
            for (float t = 0f; t < secs; t += 0.02f)
                world.Update(0.02f, cmd, cur, (_, _) => jumps++, () => { }, () => { });
        }

        // Docked: refused
        world.IsDocked = true;
        Assert(!world.BeginHyperspaceCountdown(dest.Index, false, cur, dest, 20), "Countdown must not start while docked");
        world.IsDocked = false;

        // Start -> abort: no fuel used, no jump
        int fuel0 = cmd.FuelTenths;
        Assert(world.BeginHyperspaceCountdown(dest.Index, false, cur, dest, 20), "Countdown failed to start in flight");
        Assert(world.IsHyperspaceCountingDown && world.HyperspaceTimer <= 0f, "Countdown should run before the tunnel opens");
        Step(1.5f);
        Assert(world.IsHyperspaceCountingDown && world.HyperspaceTimer <= 0f, "Tunnel opened before the 3-second countdown ended");
        world.CancelHyperspaceCountdown();
        Assert(!world.IsHyperspaceCountingDown && cmd.FuelTenths == fuel0, "Abort must stop the countdown and refund nothing (no fuel taken)");
        Step(3.0f);
        Assert(world.HyperspaceTimer <= 0f && jumps == 0, "Aborted countdown must not jump");

        // Start -> let it run: tunnel opens at ~3s, fuel taken then, jump completes after the tunnel
        Assert(world.BeginHyperspaceCountdown(dest.Index, false, cur, dest, 20), "Countdown failed to restart");
        Step(2.9f);
        Assert(world.HyperspaceTimer <= 0f && cmd.FuelTenths == fuel0, "Fuel must not be deducted before the countdown engages");
        Step(0.2f);
        Assert(world.HyperspaceTimer > 0f && cmd.FuelTenths == fuel0 - 20, "Tunnel should open and fuel be deducted at the end of the countdown");
        Step(SpaceWorld.HyperspaceDuration + 0.2f);
        Assert(jumps == 1, "Hyperspace jump should complete after the tunnel");

        // Galactic drive is only consumed at engage, and kept on abort
        var gWorld = new SpaceWorld(blueprints, audio);
        gWorld.LaunchFromStation(cur);
        gWorld.Entities.Clear();
        cmd.HasGalacticHyperdrive = true;
        Assert(gWorld.BeginHyperspaceCountdown(cur.Index, true, cur, null, 0), "Galactic countdown failed to start");
        gWorld.CancelHyperspaceCountdown();
        Assert(cmd.HasGalacticHyperdrive, "Aborting galactic countdown must keep the drive");
    }

    private static void RunCollisionVerification(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, StarSystem lave)
    {
        using var silentAudio = new AudioSynth();
        var cmd = CommanderState.CreateDefault();

        // A. Player <-> Ship collision
        {
            var world = new SpaceWorld(blueprints, silentAudio);
            world.LaunchFromStation(lave);
            world.Entities.Clear();
            var sw = world.SpawnShip(ShipType.Sidewinder, new Vector3(0, 0, 20), hostile: false);
            world.Update(0.016f, cmd, lave, (_, _) => { }, () => { }, () => { });
            Assert(world.CollisionCount > 0, "Player<->Ship collision did not trigger");
            Assert(world.FrontShield < 100f || world.TotalEnergyFraction < 1f, "Player<->Ship collision did not apply shield/energy damage");
            Assert(world.Entities.Count == 0 || sw.Position.Length() >= sw.Blueprint.BoundingRadius + SpaceWorld.PlayerRadius,
                "Colliding ship was not separated or destroyed");
        }

        // B. Station Rear/Side Hull Collision (not aligned with docking slot)
        {
            var world = new SpaceWorld(blueprints, silentAudio);
            world.LaunchFromStation(lave);
            world.Entities.Clear();
            var cor = blueprints[ShipType.Coriolis];
            var st = new SpaceEntity
            {
                Id = 999,
                Type = ShipType.Coriolis,
                Blueprint = cor,
                Position = new Vector3(0, 0, 140),
                PrevPosition = new Vector3(0, 0, 140),
                Side = Vector3.UnitX,
                Roof = Vector3.UnitY,
                Nose = Vector3.UnitZ, // Slot faces +Z (AWAY from player)
                IsStation = true,
                Energy = cor.MaxEnergy
            };
            world.Entities.Add(st);
            var outcome = world.Update(0.016f, cmd, lave, (_, _) => { }, () => { }, () => { });
            Assert(outcome == SimulationOutcome.None, "Rear approach should NOT dock");
            Assert(world.CollisionCount > 0, "Station hull collision did not trigger");
            Assert(world.FrontShield < 100f, "Station hull collision did not damage FrontShield");
            Assert(st.Position.Length() >= cor.BoundingRadius + SpaceWorld.PlayerRadius, "Station was not pushed clear of player");
        }

        // C. Station Front Slot Fly-In Docking across ALL 6 station classes (no invisible sphere block!)
        foreach (ShipType stType in new[]
        {
            ShipType.Coriolis, ShipType.Dodo, ShipType.Orbis,
            ShipType.Ocellus, ShipType.HexagonOutpost, ShipType.Bastion
        })
        {
            var world = new SpaceWorld(blueprints, silentAudio);
            world.LaunchFromStation(lave);
            world.Entities.Clear();
            world.Speed = 160f;
            var bp = blueprints[stType];
            var st = new SpaceEntity
            {
                Id = 900 + (int)stType,
                Type = stType,
                Blueprint = bp,
                Position = new Vector3(0, 0, 360),
                PrevPosition = new Vector3(0, 0, 360),
                Side = -Vector3.UnitX,
                Roof = Vector3.UnitY,
                Nose = -Vector3.UnitZ, // Slot faces -Z (TOWARD player)
                RollRate = 0.25f,
                IsStation = true,
                Energy = bp.MaxEnergy
            };
            world.Entities.Add(st);
            bool dockedCallback = false;
            bool enteredBay = false;
            SimulationOutcome outcome = SimulationOutcome.None;
            for (int f = 0; f < 180 && outcome != SimulationOutcome.Docked; f++)
            {
                outcome = world.Update(0.03f, cmd, lave, (_, _) => { }, () => dockedCallback = true, () => { });
                if (world.IsDockingInProgress) enteredBay = true;
            }
            Assert(world.CollisionCount == 0, $"{bp.Name} blocked front docking corridor with hull collision");
            Assert(enteredBay, $"{bp.Name} never engaged physical docking bay sequence");
            Assert(outcome == SimulationOutcome.Docked && dockedCallback, $"{bp.Name} docking bay sequence did not complete cleanly");
        }

        // D. Planet Surface Collision
        {
            var world = new SpaceWorld(blueprints, silentAudio);
            world.LaunchFromStation(lave);
            world.Entities.Clear();
            world.PlanetPos = new Vector3(0, 0, world.PlanetRadius + 5f);
            world.Update(0.016f, cmd, lave, (_, _) => { }, () => { }, () => { });
            Assert(world.CollisionCount > 0, "Planet collision did not trigger");
            Assert(world.FrontShield < 100f && world.TotalEnergyFraction < 1f, "Planet collision did not apply damage");
            Assert(world.PlanetPos.Length() > world.PlanetRadius + SpaceWorld.PlayerRadius, "Planet was not pushed clear");
        }

        // E. Sun Core Collision
        {
            var world = new SpaceWorld(blueprints, silentAudio);
            world.LaunchFromStation(lave);
            world.Entities.Clear();
            world.SunPos = new Vector3(0, 0, world.SunRadius + 5f);
            world.Update(0.016f, cmd, lave, (_, _) => { }, () => { }, () => { });
            Assert(world.CollisionCount > 0, "Sun collision did not trigger");
            Assert(world.CabinTemp >= 99f, "Sun collision did not spike CabinTemp");
            Assert(world.SunPos.Length() > world.SunRadius + SpaceWorld.PlayerRadius, "Sun was not pushed clear");
        }

        // F. Ship <-> Ship Separation
        {
            var world = new SpaceWorld(blueprints, silentAudio);
            world.LaunchFromStation(lave);
            world.Entities.Clear();
            var c1 = world.SpawnShip(ShipType.CobraMk3, new Vector3(0, 0, 1000), hostile: false);
            var c2 = world.SpawnShip(ShipType.CobraMk3, new Vector3(10, 0, 1000), hostile: false);
            world.Update(0.016f, cmd, lave, (_, _) => { }, () => { }, () => { });
            Assert(world.CollisionCount > 0, "Ship<->Ship collision did not trigger");
            Assert(Vector3.Distance(c1.Position, c2.Position) > 50f, "Overlapping ships were not separated");
        }

        // G. Swept Missile Hit
        {
            var world = new SpaceWorld(blueprints, silentAudio);
            world.LaunchFromStation(lave);
            world.Entities.Clear();
            world.Speed = 0f;
            var target = world.SpawnShip(ShipType.Viper, new Vector3(0, 0, 320), hostile: true);
            target.Speed = 0f;
            world.ArmOrToggleMissile();
            world.Update(0.016f, cmd, lave, (_, _) => { }, () => { }, () => { });
            Assert(world.MissileState == MissileLockState.Locked, "Missile did not lock onto Marshal");
            world.FireMissile(cmd);
            for (int f = 0; f < 40; f++)
            {
                world.Update(0.04f, cmd, lave, (_, _) => { }, () => { }, () => { });
                if (!world.Entities.Any(x => x.Id == target.Id)) break;
            }
            Assert(!world.Entities.Any(x => x.Id == target.Id), "Swept missile did not destroy Marshal");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException($"VERIFICATION FAILED: {message}");
    }

    private static readonly string[] ExpectedMissionSaveFiles =
    [
        "01_story_act1_ghost.json",
        "02_story_act2_persephone.json",
        "03_story_act3_warden.json",
        "04_story_act4_constrictor.json",
        "05_story_act5_mycoid.json",
        "06_story_act6_origin_key.json",
        "07_story_act7_cougar.json",
        "08_story_ending_choice.json",
        "09_romance_ch1_lyra.json",
        "10_romance_ch2_nebula.json",
        "11_romance_ch3_vow.json",
        "12_meta_ch1_cartographer.json",
        "13_meta_ch2_mirror.json",
        "14_meta_ch3_monolith.json",
        "15_derelict_ch1_signal.json",
        "16_derelict_ch2_silent_hull.json",
        "17_derelict_ch3_cryo_vault.json",
        "18_heist_ch1_casing.json",
        "19_heist_ch2_breach.json",
        "20_heist_ch3_jackpot.json",
        "21_leviathan_ch1_song.json",
        "22_leviathan_ch2_poachers.json",
        "23_leviathan_ch3_pearl.json",
        "24_classic_trumbles.json",
        "25_classic_thargoid_plans.json",
        "26_classic_supernova.json",
        "27_romance_ch4_aurora.json",
        "28_romance_ch5_dawn.json",
        "29_story_act3_race_here.json",
        "30_story_act5_escort_here.json",
        "31_contract_ring_race_here.json",
        "32_contract_escort_3waves_here.json",
        "33_contract_mining_here.json",
        "34_contract_debris_run_here.json",
        "35_contract_capture_alive_here.json",
        "36_contract_decoy_bounty_here.json",
        "37_contract_tail_courier_here.json",
        "38_contract_double_cross_here.json",
        "39_surface_teleport_here.json",
        "40_surface_earthlike_here.json",
        "41_surface_desert_here.json",
        "42_surface_ice_here.json",
        "43_surface_volcanic_here.json",
        "44_surface_exotic_here.json",
        "45_ground_raid_here.json",
        "46_ground_hostage_rescue_here.json",
        "47_ground_warlord_hit_here.json",
        "48_ground_bug_hunt_here.json",
        "49_ground_sabotage_here.json",
        "50_ground_site_purge_here.json"
    ];

    private static CommanderState CreateEquippedTestCommander(string name, CommanderGender gender = CommanderGender.Male, int galaxyNumber = 0, int systemIndex = 7)
    {
        var c = CommanderState.CreateDefault(name, gender);
        c.GalaxyNumber = galaxyNumber;
        c.CurrentSystemIndex = systemIndex;
        c.SelectedSystemIndex = systemIndex;
        c.CashTenths = 250000;          // 25,000.0 Cr
        c.FuelTenths = 70;              // Full 7.0 LY
        c.Missiles = 4;
        c.Lasers = [40, 25, 15, 15];    // Military Front, Beam Rear, Pulse Left/Right
        c.HasLargeCargoBay = true;
        c.CargoCapacityTonnes = 35;
        c.HasEcm = true;
        c.HasFuelScoops = true;
        c.HasEscapePod = true;
        c.HasEnergyBomb = true;
        c.HasEnergyUnit = true;
        c.HasDockingComputer = true;
        c.KillPoints = 200;             // Competent rank
        return c;
    }

    private static int GenerateAllMissionTestSaves(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var galaxy0 = GalaxyGenerator.GenerateGalaxy(0);
        var galaxy2 = GalaxyGenerator.GenerateGalaxy(2);

        static void AcceptAndSave(CommanderState c, StarSystem[] sysArr, Func<BarPatronOffer, bool> predicate, string path)
        {
            var offers = MissionEngine.GenerateBarOffers(c, sysArr[c.CurrentSystemIndex], sysArr);
            var offer = offers.FirstOrDefault(predicate)
                ?? throw new InvalidOperationException($"Could not locate matching offer for {Path.GetFileName(path)} at {sysArr[c.CurrentSystemIndex].Name}");
            if (!MissionEngine.AcceptOffer(c, offer, out string msg))
                throw new InvalidOperationException($"AcceptOffer failed for {Path.GetFileName(path)}: {msg}");
            c.SelectedSystemIndex = offer.MissionTemplate!.TargetSystemIndex;
            c.SaveToFile(path);
            Console.WriteLine($"[SAVE] {Path.GetFileName(path)} -> {offer.MissionTemplate.Title} (Target: {sysArr[c.SelectedSystemIndex].Name})");
        }

        // 1..7: Main Story Acts I..VII
        (int act, string file)[] mainActs =
        [
            (1, "01_story_act1_ghost.json"),
            (2, "02_story_act2_persephone.json"),
            (3, "03_story_act3_warden.json"),
            (4, "04_story_act4_constrictor.json"),
            (5, "05_story_act5_mycoid.json"),
            (6, "06_story_act6_origin_key.json"),
            (7, "07_story_act7_cougar.json")
        ];
        foreach (var (act, file) in mainActs)
        {
            var c = CreateEquippedTestCommander($"ACT{act}_TEST");
            c.StoryAct = act;
            if (act == 1)
            {
                // Act I is never offered in the home port: start next door, flown a little
                c.JumpsMade = MissionEngine.MainActOneMinJumps;
                c.MissionsCompleted = MissionEngine.MainActOneMinMissions;
                var lave0 = galaxy0[MissionEngine.HomeSystemIndex];
                c.CurrentSystemIndex = c.SelectedSystemIndex = galaxy0.Where(x => x.Index != lave0.Index)
                    .OrderBy(x => StarSystem.DistanceLightYears(lave0, x)).First().Index;
            }
            AcceptAndSave(c, galaxy0, o => o.IsStory && o.StoryAct == act, Path.Combine(outDir, file));
        }

        // 8: Act VII Ending Choice Modal (docked at Labe, press [B])
        {
            var c = CreateEquippedTestCommander("ENDING_TEST");
            c.StoryAct = 7;
            c.PendingEndingChoice = true;
            c.SaveToFile(Path.Combine(outDir, "08_story_ending_choice.json"));
            Console.WriteLine("[SAVE] 08_story_ending_choice.json -> Cantina [B] Ending Choice Ready");
        }

        // 9..11 & 27..28: Romance Ch 1..5
        (int ch, string file)[] romActs =
        [
            (1, "09_romance_ch1_lyra.json"),
            (2, "10_romance_ch2_nebula.json"),
            (3, "11_romance_ch3_vow.json"),
            (4, "27_romance_ch4_aurora.json"),
            (5, "28_romance_ch5_dawn.json")
        ];
        foreach (var (ch, file) in romActs)
        {
            var c = CreateEquippedTestCommander($"ROM{ch}_TEST");
            c.RomanceAct = ch;
            c.RomancePartner = "LYRA VANCE";
            AcceptAndSave(c, galaxy0, o => o.StoryArcId == "ROMANCE" && o.ArcChapter == ch, Path.Combine(outDir, file));
        }

        // 12..14: Metaphysical Ch 1..3
        (int ch, string file)[] metaActs = [(1, "12_meta_ch1_cartographer.json"), (2, "13_meta_ch2_mirror.json"), (3, "14_meta_ch3_monolith.json")];
        foreach (var (ch, file) in metaActs)
        {
            var c = CreateEquippedTestCommander($"META{ch}_TEST");
            c.MetaphysicalAct = ch;
            AcceptAndSave(c, galaxy0, o => o.StoryArcId == "METAPHYSICAL" && o.ArcChapter == ch, Path.Combine(outDir, file));
        }

        // 15..17: Abandoned Space Station Zero Ch 1..3
        (int ch, string file)[] derActs = [(1, "15_derelict_ch1_signal.json"), (2, "16_derelict_ch2_silent_hull.json"), (3, "17_derelict_ch3_cryo_vault.json")];
        foreach (var (ch, file) in derActs)
        {
            var c = CreateEquippedTestCommander($"STAT0_{ch}_TEST");
            c.DerelictAct = ch;
            AcceptAndSave(c, galaxy0, o => o.StoryArcId == "DERELICT" && o.ArcChapter == ch, Path.Combine(outDir, file));
        }

        // 18..20: Crimson Vault Heist Ch 1..3
        (int ch, string file)[] heistActs = [(1, "18_heist_ch1_casing.json"), (2, "19_heist_ch2_breach.json"), (3, "20_heist_ch3_jackpot.json")];
        foreach (var (ch, file) in heistActs)
        {
            var c = CreateEquippedTestCommander($"HEIST{ch}_TEST");
            c.HeistAct = ch;
            AcceptAndSave(c, galaxy0, o => o.StoryArcId == "HEIST" && o.ArcChapter == ch, Path.Combine(outDir, file));
        }

        // 21..23: Leviathan of the Rift Ch 1..3
        (int ch, string file)[] levActs = [(1, "21_leviathan_ch1_song.json"), (2, "22_leviathan_ch2_poachers.json"), (3, "23_leviathan_ch3_pearl.json")];
        foreach (var (ch, file) in levActs)
        {
            var c = CreateEquippedTestCommander($"RIFT{ch}_TEST");
            c.LeviathanAct = ch;
            AcceptAndSave(c, galaxy0, o => o.StoryArcId == "LEVIATHAN" && o.ArcChapter == ch, Path.Combine(outDir, file));
        }

        // 24: Classic Trumbles (6 Trumbles + 8t Food aboard, ready to jump to Liesty or launch!)
        {
            var c = CreateEquippedTestCommander("TRUMBLE_TEST", CommanderGender.Female);
            c.TrumbleBought = true;
            c.TrumbleCount = 6;
            c.CargoHold[0] = 8; // Food for Trumbles to eat on hyperspace
            var leesti = Array.Find(galaxy0, s => s.Name == "LIESTY") ?? galaxy0[0];
            c.SelectedSystemIndex = leesti.Index;
            c.SaveToFile(Path.Combine(outDir, "24_classic_trumbles.json"));
            Console.WriteLine($"[SAVE] 24_classic_trumbles.json -> 6 Trumbles + 8t Food (Target: {leesti.Name})");
        }

        // 25: Classic C64 Thargoid Plans in Galaxy 3 (Keerdi -> Virera)
        {
            var ceerdi = Array.Find(galaxy2, s => s.Name == "KEERDI") ?? Array.Find(galaxy2, s => s.DisplayTechLevel >= 8) ?? galaxy2[0];
            var c = CreateEquippedTestCommander("THARGPLAN_TEST", CommanderGender.Male, galaxyNumber: 2, systemIndex: ceerdi.Index);
            c.KillPoints = 300;
            AcceptAndSave(c, galaxy2, o => o.MissionTemplate?.Category == MissionCategory.ClassicThargoidPlans, Path.Combine(outDir, "25_classic_thargoid_plans.json"));
        }

        // 26: Classic Supernova Evacuation
        {
            var novaSys = Array.Find(galaxy0, s => ((s.Seed1 + s.Index) % 7) == 0) ?? galaxy0[0];
            var c = CreateEquippedTestCommander("SUPERNOVA_TEST", CommanderGender.Female, galaxyNumber: 0, systemIndex: novaSys.Index);
            AcceptAndSave(c, galaxy0, o => o.MissionTemplate?.Category == MissionCategory.ClassicSupernova, Path.Combine(outDir, "26_classic_supernova.json"));
        }

        // 29..32: new mission types, docked IN the target system - just launch and the mission starts
        static void SaveHere(CommanderState c, MissionInstance m, string path)
        {
            c.CurrentSystemIndex = m.TargetSystemIndex;
            c.SelectedSystemIndex = m.TargetSystemIndex;
            c.SaveToFile(path);
            Console.WriteLine($"[SAVE] {Path.GetFileName(path)} -> {m.Title} (docked at {m.TargetSystemName}, launch to start)");
        }
        foreach (var (act, file) in new[] { (3, "29_story_act3_race_here.json"), (5, "30_story_act5_escort_here.json") })
        {
            var c = CreateEquippedTestCommander($"ACT{act}_HERE");
            c.StoryAct = act;
            var o = MissionEngine.GenerateBarOffers(c, galaxy0[c.CurrentSystemIndex], galaxy0).First(x => x.IsStory && x.StoryAct == act && !x.IsLocked);
            if (!MissionEngine.AcceptOffer(c, o, out string msg)) throw new InvalidOperationException($"{file}: {msg}");
            SaveHere(c, o.MissionTemplate!, Path.Combine(outDir, file));
        }
        {
            var c = CreateEquippedTestCommander("RACE_HERE");
            var o = MissionEngine.BuildContractOfCategory(c, galaxy0[c.CurrentSystemIndex], galaxy0, MissionCategory.RingRace)!;
            if (!MissionEngine.AcceptOffer(c, o, out string msg)) throw new InvalidOperationException($"31: {msg}");
            SaveHere(c, o.MissionTemplate!, Path.Combine(outDir, "31_contract_ring_race_here.json"));
        }
        {
            var c = CreateEquippedTestCommander("ESCORT_HERE");
            BarPatronOffer? o = null;
            for (int seed = 1; seed < 200 && (o == null || o.MissionTemplate!.WaveCount != 3); seed++)
                o = MissionEngine.BuildContractOfCategory(c, galaxy0[c.CurrentSystemIndex], galaxy0, MissionCategory.ConvoyShepherd, seed);
            if (!MissionEngine.AcceptOffer(c, o!, out string msg)) throw new InvalidOperationException($"32: {msg}");
            SaveHere(c, o!.MissionTemplate!, Path.Combine(outDir, "32_contract_escort_3waves_here.json"));
        }

        foreach (var (cat, file) in new[]
        {
            (MissionCategory.MiningContract, "33_contract_mining_here.json"),
            (MissionCategory.DebrisRun, "34_contract_debris_run_here.json"),
            (MissionCategory.CaptureAlive, "35_contract_capture_alive_here.json"),
            (MissionCategory.DecoyBounty, "36_contract_decoy_bounty_here.json"),
            (MissionCategory.TailCourier, "37_contract_tail_courier_here.json"),
            (MissionCategory.DoubleCross, "38_contract_double_cross_here.json")
        })
        {
            var c = CreateEquippedTestCommander($"{cat}_HERE".ToUpperInvariant());
            c.MissionsCompleted = 12;   // Seasoned standing: bodyguards and scavengers show up
            var o = MissionEngine.BuildContractOfCategory(c, galaxy0[c.CurrentSystemIndex], galaxy0, cat)!;
            if (!MissionEngine.AcceptOffer(c, o, out string msg)) throw new InvalidOperationException($"{file}: {msg}");
            SaveHere(c, o.MissionTemplate!, Path.Combine(outDir, file));
        }

        {
            // Ground expedition: teleport unit fitted, docked at the nearest surface-site world with an equipment shop for it
            var lave = galaxy0[7];
            var siteSys = galaxy0.Where(sy => SpaceWorld.SystemHasLandingSite(sy) && sy.TechLevel >= 6)
                .OrderBy(sy => (sy.X - lave.X) * (sy.X - lave.X) + (sy.Y - lave.Y) * (sy.Y - lave.Y)).First();
            var c = CreateEquippedTestCommander("GROUNDER", CommanderGender.Female, 0, siteSys.Index);
            c.HasHumanTeleport = true;
            c.SaveToFile(Path.Combine(outDir, "39_surface_teleport_here.json"));
        }
        foreach (var (biome, file) in new[] { (0, "40_surface_earthlike_here.json"), (2, "41_surface_desert_here.json"),
            (3, "42_surface_ice_here.json"), (4, "43_surface_volcanic_here.json"), (5, "44_surface_exotic_here.json") })
        {
            // One ready-to-launch save per ground look: the nearest site world of that biome to Labe
            var lave = galaxy0[7];
            var siteSys = galaxy0.Where(sy => SpaceWorld.SystemHasLandingSite(sy) && SpaceWorld.PlanetBiome(sy) == biome)
                .OrderBy(sy => (sy.X - lave.X) * (sy.X - lave.X) + (sy.Y - lave.Y) * (sy.Y - lave.Y)).First();
            var c = CreateEquippedTestCommander($"GROUND_{biome}", CommanderGender.Female, 0, siteSys.Index);
            c.HasHumanTeleport = true;
            c.SaveToFile(Path.Combine(outDir, file));
        }

        foreach (var (cat, file) in new[]
        {
            (MissionCategory.GroundRetrieval, "45_ground_raid_here.json"),
            (MissionCategory.HostageRescue, "46_ground_hostage_rescue_here.json"),
            (MissionCategory.WarlordHit, "47_ground_warlord_hit_here.json"),
            (MissionCategory.BugHunt, "48_ground_bug_hunt_here.json"),
            (MissionCategory.GroundSabotage, "49_ground_sabotage_here.json"),
            (MissionCategory.SitePurge, "50_ground_site_purge_here.json")
        })
        {
            // Docked at the ground-op world: launch, follow the site arrow, press [Z] within 4.5 km
            var c = CreateEquippedTestCommander($"{cat}_HERE".ToUpperInvariant(), CommanderGender.Female);
            c.MissionsCompleted = 30;   // Veteran standing: bug hunts and bigger jobs are on the board
            var o = MissionEngine.BuildContractOfCategory(c, galaxy0[c.CurrentSystemIndex], galaxy0, cat)!;
            if (!MissionEngine.AcceptOffer(c, o, out string msg)) throw new InvalidOperationException($"{file}: {msg}");
            SaveHere(c, o.MissionTemplate!, Path.Combine(outDir, file));
        }

        Console.WriteLine($"GENERATED ALL {ExpectedMissionSaveFiles.Length} MISSION TEST SAVES IN {outDir}");
        return 0;
    }

    /// <summary>Dev tool: renders one first-person frame per ground biome to surface_&lt;biome&gt;.png (and a combat close-up).</summary>
    private static int RenderSurfaceShots()
    {
        Raylib.SetConfigFlags(ConfigFlags.Msaa4xHint);
        Raylib.InitWindow(1280, 720, "surface shots");
        Raylib.SetTargetFPS(60);
        using var font = BitmapFont.CreateBuiltIn();
        font.InitializeTexture();
        using var renderer = new SurfaceRenderer();
        var galaxy = GalaxyGenerator.GenerateGalaxy(0);
        var cmd = CommanderState.CreateDefault();
        string[] names = ["earthlike", "gasgiant", "desert", "ice", "volcanic", "exotic"];
        foreach (int biome in new[] { 0, 2, 3, 4, 5 })
        {
            var sys = galaxy.First(sy => SpaceWorld.SystemHasLandingSite(sy) && SpaceWorld.PlanetBiome(sy) == biome);
            var ex = new SurfaceExpedition(sys, cmd, seedOverride: 11);
            ex.BeamInTimer = 0f;
            var relic = ex.Relics[0];
            Vector3 start = relic.Pos * 0.78f;
            for (float k = 0.78f; k < 0.97f && ex.InLiquid(start with { Y = 0f }); k += 0.02f) start = relic.Pos * k;
            ex.Pos = start with { Y = ex.Terrain.WalkHeightAt(start.X, start.Z) };
            ex.Yaw = MathF.Atan2(relic.Pos.X - ex.Pos.X, relic.Pos.Z - ex.Pos.Z);
            ex.Pitch = -0.05f;
            ex.Enemies.Clear();
            Vector3 a1 = ex.Pos + ex.FlatForward * 14f + ex.Right * 3f;
            ex.SpawnEnemy(SurfaceEnemyKind.Crawler, a1.X, a1.Z);
            Vector3 a2 = ex.Pos + ex.FlatForward * 20f - ex.Right * 5f;
            ex.SpawnEnemy(SurfaceEnemyKind.Drone, a2.X, a2.Z);
            for (int frame = 0; frame < 40; frame++)
            {
                ex.Update(1f / 60f, new SurfaceInput { Fire = frame > 30 });
                ex.Enemies.ForEach(e => e.Hp = e.MaxHp);
                Raylib.BeginDrawing();
                Raylib.ClearBackground(Color.Black);
                renderer.Render(ex, new Rectangle(0, 0, 1280, 720), font);
                Raylib.EndDrawing();
            }
            Raylib.TakeScreenshot($"surface_{names[biome]}.png");
            // A wide look across the basin
            ex.Yaw += 2.2f;
            ex.Pitch = 0.08f;
            for (int frame = 0; frame < 3; frame++)
            {
                Raylib.BeginDrawing();
                renderer.Render(ex, new Rectangle(0, 0, 1280, 720), font);
                Raylib.EndDrawing();
            }
            Raylib.TakeScreenshot($"surface_{names[biome]}_wide.png");
            // Frame cost without the frame cap
            Raylib.SetTargetFPS(0);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int frame = 0; frame < 60; frame++)
            {
                ex.Update(1f / 60f, default);
                Raylib.BeginDrawing();
                renderer.Render(ex, new Rectangle(0, 0, 1280, 720), font);
                Raylib.EndDrawing();
            }
            Console.WriteLine($"{names[biome]}: {sw.Elapsed.TotalMilliseconds / 60:F2} ms/frame");
            Raylib.SetTargetFPS(60);
            renderer.Release();
        }
        RenderZoneShots(renderer, font, galaxy, cmd);
        Raylib.CloseWindow();
        return 0;
    }

    /// <summary>Factory, cave, Kryll, trooper line-up and weapon view-model screenshots.</summary>
    private static void RenderZoneShots(SurfaceRenderer renderer, BitmapFont font, StarSystem[] galaxy, CommanderState cmd)
    {
        void Shot(SurfaceExpedition ex, string name, int frames, bool simulate)
        {
            for (int frame = 0; frame < frames; frame++)
            {
                if (simulate) ex.Update(1f / 60f, SurfaceInput.None);
                ex.Hp = 100f;
                foreach (var e in ex.Enemies) { e.Hp = e.MaxHp; if (e.Kind == SurfaceEnemyKind.Stalker) { e.Charge = 5f; e.Cloak = 0f; } }
                Raylib.BeginDrawing();
                Raylib.ClearBackground(Color.Black);
                renderer.Render(ex, new Rectangle(0, 0, 1280, 720), font);
                Raylib.EndDrawing();
            }
            Raylib.TakeScreenshot($"surface_{name}.png");
        }
        void Face(SurfaceExpedition ex, Vector3 target, float pitch = -0.03f)
        {
            ex.Yaw = MathF.Atan2(target.X - ex.Pos.X, target.Z - ex.Pos.Z);
            ex.Pitch = pitch;
        }
        SurfaceEnemy Put(SurfaceExpedition ex, SurfaceEnemyKind kind, Vector3 at)
        {
            var e = ex.SpawnEnemy(kind, at.X, at.Z, ex.Zone);
            e.Yaw = MathF.Atan2(ex.Pos.X - e.Pos.X, ex.Pos.Z - e.Pos.Z);
            return e;
        }
        foreach (int biome in new[] { 0, 4 })
        {
            var sys = galaxy.First(sy => SpaceWorld.SystemHasLandingSite(sy) && SpaceWorld.PlanetBiome(sy) == biome);
            var ex = new SurfaceExpedition(sys, cmd, seedOverride: 11);
            ex.BeamInTimer = 0f;
            string tag = biome == 0 ? "" : "_volcanic";

            // Factory exterior
            ex.Enemies.Clear();
            Vector3 view = ex.FactoryDoor + ex.FactoryFacing * 26f + new Vector3(ex.FactoryFacing.Z, 0f, -ex.FactoryFacing.X) * 9f;
            ex.Pos = view with { Y = ex.Terrain.WalkHeightAt(view.X, view.Z) };
            Face(ex, ex.FactoryPos + new Vector3(0f, 5f, 0f), 0.05f);
            Vector3 side = new(ex.FactoryFacing.Z, 0f, -ex.FactoryFacing.X);
            Put(ex, SurfaceEnemyKind.Turret, ex.FactoryDoor + side * 8f);
            Put(ex, SurfaceEnemyKind.Raider, ex.FactoryDoor + ex.FactoryFacing * 8f - side * 3f);
            Shot(ex, "factory_outside" + tag, 4, false);

            // Cave mouth
            ex.Enemies.Clear();
            Vector3 cv = ex.CaveMouth + ex.CaveFacing * 15f;
            ex.Pos = cv with { Y = ex.Terrain.WalkHeightAt(cv.X, cv.Z) };
            Face(ex, ex.CaveMouth + new Vector3(0f, 3f, 0f), 0.02f);
            Shot(ex, "cave_outside" + tag, 4, false);

            // Kryll incursion
            ex.Enemies.Clear();
            ex.Pos = ex.PadPos + new Vector3(6f, 0f, 6f);
            ex.Pos = ex.Pos with { Y = ex.Terrain.WalkHeightAt(ex.Pos.X, ex.Pos.Z) };
            var th = ex.SpawnThargoidIncursion();
            Vector3 tp = ex.Pos + new Vector3(0f, 0f, 26f);
            th.Pos = tp with { Y = ex.Terrain.HeightAt(tp.X, tp.Z) + 9f };
            int k = 0;
            foreach (var e in ex.Enemies.Where(e => e.Kind == SurfaceEnemyKind.Thargon))
                e.Pos = th.Pos + new Vector3(k++ == 0 ? 5f : -4f, -4f, -8f);
            Face(ex, th.Pos, 0.25f);
            Shot(ex, "kryll" + tag, 4, false);

            // Trooper line-up on the surface
            ex.Enemies.Clear();
            Face(ex, ex.Pos + new Vector3(0f, 0f, 10f), -0.08f);
            Put(ex, SurfaceEnemyKind.Raider, ex.Pos + new Vector3(-2.6f, 0f, 7f));
            Put(ex, SurfaceEnemyKind.Sniper, ex.Pos + new Vector3(0f, 0f, 8f));
            Put(ex, SurfaceEnemyKind.Heavy, ex.Pos + new Vector3(2.8f, 0f, 7.5f));
            Put(ex, SurfaceEnemyKind.Spitter, ex.Pos + new Vector3(-6.5f, 0f, 11f));
            Put(ex, SurfaceEnemyKind.Stalker, ex.Pos + new Vector3(6.5f, 0f, 10f));
            Put(ex, SurfaceEnemyKind.Swarmer, ex.Pos + new Vector3(-1f, 0f, 4.5f));
            ex.SwitchWeapon(SurfaceWeapon.Scatter);
            ex.SwitchTimer = 0f;
            Shot(ex, "lineup" + tag, 4, false);

            // Troopers up close: aiming, firing, a kneeling sniper, one falling, one walking
            ex.Enemies.Clear();
            ex.Pitch = -0.06f;
            var ra = Put(ex, SurfaceEnemyKind.Raider, ex.Pos + new Vector3(-1.9f, 0f, 5.5f));
            ra.AwareTimer = 5f; ra.HasLos = true; ra.ShotFlash = 0.08f;
            var sn = Put(ex, SurfaceEnemyKind.Sniper, ex.Pos + new Vector3(0.6f, 0f, 7.5f));
            sn.AwareTimer = 5f; sn.Charge = 0.6f;
            var hy = Put(ex, SurfaceEnemyKind.Heavy, ex.Pos + new Vector3(2.9f, 0f, 5.8f));
            hy.AwareTimer = 5f; hy.ShotFlash = 0.05f;
            var wk = Put(ex, SurfaceEnemyKind.Raider, ex.Pos + new Vector3(-4.8f, 0f, 9f));
            wk.Home += new Vector3(1f, 0f, 0f);
            wk.Vel = new Vector3(3.5f, 0f, 0f); wk.Anim = 0.35f; wk.AwareTimer = 5f;
            var dd = Put(ex, SurfaceEnemyKind.Raider, ex.Pos + new Vector3(5.5f, 0f, 10f));
            dd.Alive = false; dd.DeadTime = 0.5f;
            Raylib.BeginDrawing();
            renderer.Render(ex, new Rectangle(0, 0, 1280, 720), font);
            Raylib.EndDrawing();
            for (int f2 = 0; f2 < 3; f2++)
            {
                Raylib.BeginDrawing();
                renderer.Render(ex, new Rectangle(0, 0, 1280, 720), font);
                Raylib.EndDrawing();
            }
            Raylib.TakeScreenshot($"surface_troopers{tag}.png");
            // Same group from the side
            Vector3 eyeSave = ex.Pos;
            ex.Pos = eyeSave + new Vector3(-7f, 0f, 7f);
            ex.Pos = ex.Pos with { Y = ex.Terrain.WalkHeightAt(ex.Pos.X, ex.Pos.Z) };
            Face(ex, eyeSave + new Vector3(0.5f, 0.6f, 7f), -0.02f);
            for (int f2 = 0; f2 < 3; f2++)
            {
                Raylib.BeginDrawing();
                renderer.Render(ex, new Rectangle(0, 0, 1280, 720), font);
                Raylib.EndDrawing();
            }
            Raylib.TakeScreenshot($"surface_troopers_side{tag}.png");
            ex.Pos = eyeSave;

            // Rigged model enemies: brute mech walking, crawlers (one running, one powered down) and an eye drone
            ex.Enemies.Clear();
            Face(ex, ex.Pos + new Vector3(0f, 1.5f, 10f), 0.02f);
            var br = Put(ex, SurfaceEnemyKind.Brute, ex.Pos + new Vector3(3.5f, 0f, 17f));
            br.Vel = new Vector3(0f, 0f, -2.2f); br.AwareTimer = 5f;
            var cr = Put(ex, SurfaceEnemyKind.Crawler, ex.Pos + new Vector3(-2.2f, 0f, 6.5f));
            cr.Vel = new Vector3(5f, 0f, -3f); cr.AwareTimer = 5f;
            var cr2 = Put(ex, SurfaceEnemyKind.Crawler, ex.Pos + new Vector3(1.2f, 0f, 5f));
            cr2.Alive = false; cr2.DeadTime = 0.9f;
            for (int mi = 0; mi < 4; mi++)
            {
                var mc = Put(ex, SurfaceEnemyKind.Mech, ex.Pos + new Vector3(-7.5f + mi * 2.6f, 0f, 12f + (mi % 2) * 1.5f));
                mc.AwareTimer = 5f;
                if (mi == 1) mc.Vel = new Vector3(0f, 0f, -2f);
            }
            var dr = Put(ex, SurfaceEnemyKind.Drone, ex.Pos + new Vector3(-4.5f, 0f, 10f));
            dr.Pos = dr.Pos with { Y = ex.Terrain.HeightAt(dr.Pos.X, dr.Pos.Z) + 3.2f };
            dr.Yaw = MathF.Atan2(ex.Pos.X - dr.Pos.X, ex.Pos.Z - dr.Pos.Z);
            for (int f2 = 0; f2 < 40; f2++)
            {
                Raylib.BeginDrawing();
                renderer.Render(ex, new Rectangle(0, 0, 1280, 720), font);
                Raylib.EndDrawing();
            }
            Raylib.TakeScreenshot($"surface_models{tag}.png");

            // The four war mechs up close: idle, walking, shooting, punching
            ex.Enemies.Clear();
            Face(ex, ex.Pos + new Vector3(0f, 1.2f, 10f), 0.0f);
            for (int mi = 0; mi < 4; mi++)
            {
                var mc = Put(ex, SurfaceEnemyKind.Mech, ex.Pos + new Vector3(-5.4f + mi * 3.6f, 0f, 8.5f + (mi % 2) * 1.2f));
                mc.Variant = mi;
                mc.AwareTimer = 5f;
                if (mi == 1) mc.Vel = new Vector3(0f, 0f, -2f);
            }
            for (int f2 = 0; f2 < 20; f2++)
            {
                if (f2 == 2) { ex.Enemies[2].FireCd = 2f; ex.Enemies[3].AttackCd = 1.5f; }
                Raylib.BeginDrawing();
                renderer.Render(ex, new Rectangle(0, 0, 1280, 720), font);
                Raylib.EndDrawing();
            }
            Raylib.TakeScreenshot($"surface_mechs{tag}.png");

            // Each weapon in hand
            ex.Enemies.Clear();
            ex.Pitch = -0.1f;
            foreach (var wpn in Enum.GetValues<SurfaceWeapon>())
            {
                ex.SwitchWeapon(wpn);
                ex.SwitchTimer = 0f;
                for (int f2 = 0; f2 < 3; f2++)
                {
                    Raylib.BeginDrawing();
                    renderer.Render(ex, new Rectangle(0, 0, 1280, 720), font);
                    Raylib.EndDrawing();
                }
                Raylib.TakeScreenshot($"surface_gun_{wpn.ToString().ToLowerInvariant()}{tag}.png");
            }

            // Ground-mission props: a captive, the secure case, charges (one armed) and a named target
            ex.Enemies.Clear();
            var oR = ex.AddObjective("SHOT_R", "SHOT", SurfaceTask.Rescue, SurfaceZone.Surface, "HOSTAGES", 1);
            var oC = ex.AddObjective("SHOT_C", "SHOT", SurfaceTask.Retrieve, SurfaceZone.Surface, "NAVY DATA CORE", 1);
            var oS = ex.AddObjective("SHOT_S", "SHOT", SurfaceTask.Sabotage, SurfaceZone.Surface, "DEMOLITION CHARGES", 2);
            var oE = ex.AddObjective("SHOT_E", "SHOT", SurfaceTask.Eliminate, SurfaceZone.Surface, "IRON MAGDA", 1);
            ex.Enemies.RemoveAll(e => !e.MissionTarget);
            Vector3 Gnd(Vector3 at) => at with { Y = ex.Terrain.WalkHeightAt(at.X, at.Z) };
            var cap = ex.ObjectivePoints.First(p => p.Owner == oR);
            cap.Pos = Gnd(ex.Pos + new Vector3(-2.4f, 0f, 4.4f)); cap.Yaw = MathF.PI * 0.6f;
            ex.ObjectivePoints.First(p => p.Owner == oC).Pos = Gnd(ex.Pos + new Vector3(1.9f, 0f, 5.2f));
            var chg = ex.ObjectivePoints.Where(p => p.Owner == oS).ToList();
            chg[0].Pos = Gnd(ex.Pos + new Vector3(3.4f, 0f, 3.6f)); chg[0].Done = true; chg[0].DoneAt = ex.Elapsed - 0.1f; oS.Have = 1;
            chg[1].Pos = Gnd(ex.Pos + new Vector3(-3.6f, 0f, 6.5f));
            oE.Target!.Pos = Gnd(ex.Pos + new Vector3(0.6f, 0f, 9.5f)); oE.Target.Home = oE.Target.Pos;
            oE.Target.Yaw = MathF.PI; oE.Target.AwareTimer = 5f; oE.Target.HasLos = true;
            Face(ex, ex.Pos + new Vector3(0f, 0f, 10f), -0.1f);
            for (int f2 = 0; f2 < 4; f2++)
            {
                Raylib.BeginDrawing();
                renderer.Render(ex, new Rectangle(0, 0, 1280, 720), font);
                Raylib.EndDrawing();
            }
            Raylib.TakeScreenshot($"surface_mission{tag}.png");
            ex.Objectives.Clear();
            ex.ObjectivePoints.Clear();
            ex.Enemies.Clear();

            // Factory interior: troopers in a hall, then the Brute
            ex.EnterZone(SurfaceZone.Factory);
            ex.ZoneFade = 0f;
            ex.Enemies.RemoveAll(e => e.Zone == SurfaceZone.Factory);
            var fi = ex.Factory;
            Vector3 fdir = new(MathF.Sin(ex.Yaw), 0f, MathF.Cos(ex.Yaw));
            Put(ex, SurfaceEnemyKind.Raider, ex.Pos + fdir * 7f + new Vector3(0f, 0f, 1.5f));
            Put(ex, SurfaceEnemyKind.Heavy, ex.Pos + fdir * 10f - new Vector3(0f, 0f, 2f));
            ex.SwitchWeapon(SurfaceWeapon.Rail);
            ex.SwitchTimer = 0f;
            ex.Pitch = -0.04f;
            Shot(ex, "factory_inside" + tag, 6, false);
            Vector3 boss = fi.BossSpot;
            Put(ex, SurfaceEnemyKind.Brute, boss);
            Vector3 bv = boss;
            for (int t = 0; t < 40; t++)
            {
                // Step back from the boss toward the entrance along open floor
                Vector3 to = Vector3.Normalize(fi.EntrancePos - bv) * 0.5f;
                Vector3 nx = bv + to;
                if (fi.SolidAt(nx.X, nx.Z)) break;
                bv = nx;
                if (Vector3.Distance(bv, boss) > 11f) break;
            }
            ex.Pos = bv with { Y = fi.FloorAt(bv.X, bv.Z) };
            Face(ex, boss + new Vector3(0f, 2.5f, 0f), 0.12f);
            ex.SwitchWeapon(SurfaceWeapon.Plasma);
            ex.SwitchTimer = 0f;
            Shot(ex, "factory_core" + tag, 6, false);

            // Cave interior
            ex.EnterZone(SurfaceZone.Surface);
            ex.EnterZone(SurfaceZone.Cave);
            ex.ZoneFade = 0f;
            ex.Enemies.RemoveAll(e => e.Zone == SurfaceZone.Cave);
            ex.Pitch = -0.05f;
            var ci = ex.Cave;
            Vector3 cdir = new(MathF.Sin(ex.Yaw), 0f, MathF.Cos(ex.Yaw));
            for (float d = 4f; d < 12f; d += 1f)
            {
                Vector3 q = ex.Pos + cdir * d;
                if (ci.SolidAt(q.X, q.Z)) break;
                if (d == 6f) Put(ex, SurfaceEnemyKind.Spitter, q);
                if (d == 9f) Put(ex, SurfaceEnemyKind.Stalker, q + new Vector3(0f, 0f, 0.6f));
                if (d == 5f) for (int s2 = 0; s2 < 3; s2++) Put(ex, SurfaceEnemyKind.Swarmer, q + new Vector3(s2 * 0.6f - 0.6f, 0f, 0.8f));
            }
            ex.SwitchWeapon(SurfaceWeapon.Laser);
            ex.SwitchTimer = 0f;
            Shot(ex, "cave_inside" + tag, 6, false);
            // Look toward the crystal heart from wherever its nearest open spot is
            Vector3 heart = ex.Relics.First(r => r.Zone == SurfaceZone.Cave).Pos;
            Vector3 hv = heart;
            for (int t = 0; t < 30; t++)
            {
                Vector3 nx = hv + Vector3.Normalize(ci.EntrancePos - hv) * 0.4f;
                if (ci.SolidAt(nx.X, nx.Z)) break;
                hv = nx;
                if (Vector3.Distance(hv, heart) > 7f) break;
            }
            ex.Pos = hv with { Y = ci.FloorAt(hv.X, hv.Z) };
            Face(ex, heart + new Vector3(0f, 1.2f, 0f), -0.05f);
            Shot(ex, "cave_heart" + tag, 4, false);
            renderer.Release();
        }
    }

    /// <summary>Dev tool: renders the original ship designs (front 3/4 and rear 3/4 views) to a PNG contact sheet.</summary>
    private static int RenderShipSheet(string shipsPath, string outPath, ShipType? single = null)
    {
        var blueprints = ShipBlueprintLoader.LoadBuiltIn();
        ShipType[] ships = single.HasValue
            ? [single.Value, single.Value]
            : Enum.GetValues<ShipType>().Where(t => (int)t >= 44).Prepend(ShipType.CobraMk3).ToArray();
        int Cell = single.HasValue ? 450 : 300;
        int Cols = single.HasValue ? 4 : 6;
        int rows = (ships.Length + Cols / 2 - 1) / (Cols / 2);
        Raylib.SetConfigFlags(ConfigFlags.HiddenWindow | ConfigFlags.Msaa4xHint);
        Raylib.InitWindow(Cell * Cols, Cell * rows, "ship sheet");
        using var shaders = new SpaceShaders();
        shaders.Initialize();
        using var font = BitmapFont.CreateBuiltIn();
        font.InitializeTexture();
        var rt = Raylib.LoadRenderTexture(Cell * Cols, Cell * rows);
        for (int pass = 0; pass < 3; pass++) // a few frames so shader state settles
        {
            Raylib.BeginTextureMode(rt);
            Raylib.ClearBackground(new Color(6, 8, 18, 255));
            for (int i = 0; i < ships.Length; i++)
            {
                var bp = blueprints[ships[i]];
                for (int view = 0; view < 2; view++)
                {
                    int col = (i % (Cols / 2)) * 2 + view, row = i / (Cols / 2);
                    var r = new Rectangle(col * Cell, row * Cell, Cell, Cell);
                    float yaw = view == 0 ? 0.65f : MathF.PI - 0.6f;
                    if (single.HasValue && i == 1) yaw = view == 0 ? MathF.PI - 0.25f : 0.25f;
                    float dist = bp.BoundingRadius * (single.HasValue ? 2.2f : 3.1f);
                    SpaceWorld.RenderBlueprintPreview(bp, r, yaw, single.HasValue && i == 1 ? 0.55f : 0.32f, dist, true, C64Palette.Cyan,
                        GraphicsStyle.Realistic, shaders, 1.3f);
                    if (view == 0) font.DrawText(bp.Name.ToUpperInvariant(), r.X + 8, r.Y + 8, 1, C64Palette.Yellow);
                    Raylib.DrawRectangleLinesEx(r, 1f, new Color(40, 40, 90, 255));
                }
            }
            Raylib.EndTextureMode();
        }
        Image img = Raylib.LoadImageFromTexture(rt.Texture);
        Raylib.ImageFlipVertical(ref img);
        Raylib.ExportImage(img, outPath);
        Raylib.UnloadImage(img);
        Raylib.UnloadRenderTexture(rt);
        Raylib.CloseWindow();
        Console.WriteLine($"Wrote {Path.GetFullPath(outPath)}");
        return 0;
    }

    /// <summary>Dev tool: each row is one ship - Classic vs Remastered, front 3/4 and rear 3/4.</summary>
    private static int RenderShipCompare(string shipsPath, string outPath, ShipType[] types)
    {
        var blueprints = ShipBlueprintLoader.LoadBuiltIn();
        if (types.Length == 0)
            types = [ShipType.CobraMk3, ShipType.Viper, ShipType.Python, ShipType.FederalCorvette, ShipType.Thargoid, ShipType.Coriolis];
        const int Cell = 360;
        Raylib.SetConfigFlags(ConfigFlags.HiddenWindow | ConfigFlags.Msaa4xHint);
        Raylib.InitWindow(Cell * 4, Cell * types.Length, "ship compare");
        using var shaders = new SpaceShaders();
        shaders.Initialize();
        using var font = BitmapFont.CreateBuiltIn();
        font.InitializeTexture();
        var rt = Raylib.LoadRenderTexture(Cell * 4, Cell * types.Length);
        for (int pass = 0; pass < 3; pass++)
        {
            Raylib.BeginTextureMode(rt);
            Raylib.ClearBackground(new Color(6, 8, 18, 255));
            for (int row = 0; row < types.Length; row++)
            {
                var bp = blueprints[types[row]];
                for (int col = 0; col < 4; col++)
                {
                    HullRemaster.UseRemastered = col % 2 == 1;
                    var r = new Rectangle(col * Cell, row * Cell, Cell, Cell);
                    float yaw = col < 2 ? 0.75f + MathF.PI : -0.6f;
                    SpaceWorld.RenderBlueprintPreview(bp, r, yaw, 0.35f, bp.BoundingRadius * 2.5f, true, C64Palette.Cyan,
                        GraphicsStyle.Realistic, shaders, 1.3f);
                    string label = (col % 2 == 1 ? "REMASTERED " : "CLASSIC ") + (HullRemaster.Get(bp.Type) is { } dm ? $"{dm.PolyCount} POLYS" : $"{bp.Faces.Length} FACES");
                    font.DrawText(col == 0 ? bp.Name.ToUpperInvariant() : "", r.X + 8, r.Y + 8, 1, C64Palette.Yellow);
                    font.DrawText(label, r.X + 8, r.Y + Cell - 18, 1, col % 2 == 1 ? C64Palette.LightGreen : C64Palette.LightGrey);
                    Raylib.DrawRectangleLinesEx(r, 1f, new Color(40, 40, 90, 255));
                }
            }
            Raylib.EndTextureMode();
        }
        HullRemaster.UseRemastered = true;
        Image img = Raylib.LoadImageFromTexture(rt.Texture);
        Raylib.ImageFlipVertical(ref img);
        Raylib.ExportImage(img, outPath);
        Raylib.UnloadImage(img);
        Raylib.UnloadRenderTexture(rt);
        Raylib.CloseWindow();
        Console.WriteLine($"Wrote {Path.GetFullPath(outPath)}");
        return 0;
    }

    /// <summary>Keyboard + mouse for the first-person ground mode (arrow keys turn for players without a mouse).</summary>
    private static SurfaceInput ReadSurfaceInput(float dt, bool ignoreMouse)
    {
        var input = new SurfaceInput();
        float fwd = 0f, strafe = 0f;
        if (Raylib.IsKeyDown(KeyboardKey.W)) fwd += 1f;
        if (Raylib.IsKeyDown(KeyboardKey.S)) fwd -= 1f;
        if (Raylib.IsKeyDown(KeyboardKey.D)) strafe += 1f;
        if (Raylib.IsKeyDown(KeyboardKey.A)) strafe -= 1f;
        if (Raylib.IsKeyDown(KeyboardKey.Up)) fwd += 1f;
        if (Raylib.IsKeyDown(KeyboardKey.Down)) fwd -= 1f;
        input.Move = new Vector2(strafe, fwd);
        Vector2 look = ignoreMouse ? Vector2.Zero : Raylib.GetMouseDelta() * new Vector2(0.0024f, -0.0024f);
        if (Raylib.IsKeyDown(KeyboardKey.Right)) look.X += 2.4f * dt;
        if (Raylib.IsKeyDown(KeyboardKey.Left)) look.X -= 2.4f * dt;
        if (Raylib.IsKeyDown(KeyboardKey.PageUp)) look.Y += 1.6f * dt;
        if (Raylib.IsKeyDown(KeyboardKey.PageDown)) look.Y -= 1.6f * dt;
        input.Look = look;
        input.Sprint = Raylib.IsKeyDown(KeyboardKey.LeftShift) || Raylib.IsKeyDown(KeyboardKey.RightShift);
        input.Jump = Raylib.IsKeyPressed(KeyboardKey.Space);
        input.Fire = Raylib.IsMouseButtonDown(MouseButton.Left) || Raylib.IsKeyDown(KeyboardKey.LeftControl) || Raylib.IsKeyDown(KeyboardKey.RightControl);
        input.Recall = Raylib.IsKeyPressed(KeyboardKey.Z);
        input.Use = Raylib.IsKeyPressed(KeyboardKey.E);
        if (Raylib.IsKeyPressed(KeyboardKey.One)) input.SelectWeapon = 1;
        if (Raylib.IsKeyPressed(KeyboardKey.Two)) input.SelectWeapon = 2;
        if (Raylib.IsKeyPressed(KeyboardKey.Three)) input.SelectWeapon = 3;
        if (Raylib.IsKeyPressed(KeyboardKey.Four)) input.SelectWeapon = 4;
        float wheel = Raylib.GetMouseWheelMove();
        if (Raylib.IsKeyPressed(KeyboardKey.Q) || wheel < -0.1f) input.CycleWeapon = 1;
        else if (wheel > 0.1f) input.CycleWeapon = -1;
        return input;
    }

    private static void PlaySurfaceEvents(SurfaceExpedition ex, AudioSynth audio)
    {
        foreach (var ev in ex.Events)
        {
            switch (ev.Sfx)
            {
                case SurfaceSfx.Fire: audio.PlayLaser(15); break;
                case SurfaceSfx.EnemyFire: audio.PlayEnemyLaser(ev.Pan, ev.Value); break;
                case SurfaceSfx.PlayerHit: audio.PlayShieldHit(); break;
                case SurfaceSfx.EnemyHit: audio.PlayHit(); break;
                case SurfaceSfx.EnemyDown: audio.PlayExplosion(ev.Pan, ev.Value); break;
                case SurfaceSfx.Pickup: audio.PlayScoop(); break;
                case SurfaceSfx.Tick: audio.PlayCountdownTick((int)ev.Value); break;
                case SurfaceSfx.Alert: audio.PlayAlert(); break;
                case SurfaceSfx.Teleport: audio.PlayMicroJump(); break;
                case SurfaceSfx.Objective: audio.PlayDockChime(); break;
                case SurfaceSfx.Plant: audio.PlayBeep(880f); break;
                case SurfaceSfx.Overheat: audio.PlayBeep(220f); break;
                case SurfaceSfx.Denied: audio.PlayBeep(300f); break;
                case SurfaceSfx.Shotgun: audio.PlayShotgun(); break;
                case SurfaceSfx.Plasma: audio.PlayPlasma(); break;
                case SurfaceSfx.Rail: audio.PlayRail(); break;
                case SurfaceSfx.Blast: audio.PlayBlast(ev.Pan); break;
                case SurfaceSfx.Spit: audio.PlaySpit(ev.Pan, ev.Value); break;
                case SurfaceSfx.Rocket: audio.PlayRocket(ev.Pan, ev.Value); break;
                case SurfaceSfx.Switch: audio.PlaySwitch(); break;
                case SurfaceSfx.Ammo: audio.PlayScoop(); break;
                case SurfaceSfx.Door: audio.PlayDoor(); break;
                case SurfaceSfx.Gunshot: audio.PlayGunshot(ev.Pan, ev.Value); break;
                case SurfaceSfx.SniperCharge: audio.PlaySniperCharge(ev.Pan); break;
                case SurfaceSfx.ThargoidFire: audio.PlayThargoidFire(ev.Pan, ev.Value); break;
                case SurfaceSfx.ThargoidArrive: audio.PlayThargoidArrive(ev.Pan); break;
            }
        }
    }

    /// <summary>Shrinks and centres the window if it is bigger than the monitor's work area.</summary>
    private static void FitWindowToMonitor()
    {
        int mon = Raylib.GetCurrentMonitor();
        int mw = Raylib.GetMonitorWidth(mon), mh = Raylib.GetMonitorHeight(mon);
        if (mw <= 0 || mh <= 0) return;
        int w = Raylib.GetScreenWidth(), h = Raylib.GetScreenHeight();
        int maxW = mw * 9 / 10, maxH = mh * 85 / 100;
        if (w <= maxW && h <= maxH) return;
        float k = MathF.Min((float)maxW / w, (float)maxH / h);
        w = (int)(w * k); h = (int)(h * k);
        Raylib.SetWindowSize(w, h);
        var mp = Raylib.GetMonitorPosition(mon);
        Raylib.SetWindowPosition((int)mp.X + (mw - w) / 2, (int)mp.Y + (mh - h) / 2);
    }

    /// <summary>Exclusive fullscreen at the monitor's native resolution.</summary>
    private static void EnterFullscreen()
    {
        if (Raylib.IsWindowFullscreen()) return;
        int mon = Raylib.GetCurrentMonitor();
        int mw = Raylib.GetMonitorWidth(mon), mh = Raylib.GetMonitorHeight(mon);
        if (mw > 0 && mh > 0) Raylib.SetWindowSize(mw, mh);
        Raylib.ToggleFullscreen();
    }

    /// <summary>Back to a maximized window (title bar and borders) that fits on the screen.</summary>
    private static void LeaveFullscreen()
    {
        if (!Raylib.IsWindowFullscreen()) return;
        Raylib.ToggleFullscreen();
        Raylib.SetWindowSize(1280, 800);
        int mon = Raylib.GetCurrentMonitor();
        var mp = Raylib.GetMonitorPosition(mon);
        Raylib.SetWindowPosition((int)mp.X + Math.Max(0, (Raylib.GetMonitorWidth(mon) - 1280) / 2), (int)mp.Y + Math.Max(30, (Raylib.GetMonitorHeight(mon) - 800) / 2));
        FitWindowToMonitor();
        Raylib.MaximizeWindow();
    }

    private static int RunGame(string shipsPath, string savesDir, bool smokeTest)
    {
        var blueprints = ShipBlueprintLoader.LoadBuiltIn();
        using var font = BitmapFont.CreateBuiltIn();
        using var audio = new AudioSynth();
        using var shaders = new SpaceShaders();
        var gallery = new AssetGallery();

        Raylib.SetConfigFlags(ConfigFlags.ResizableWindow | ConfigFlags.Msaa4xHint);
        Raylib.InitWindow(1280, 800, "ALITE");
        Raylib.SetExitKey(KeyboardKey.Null);
        Raylib.SetTargetFPS(60);
        var settings = smokeTest ? new GameSettings() : GameSettings.Load();
        FitWindowToMonitor();
        if (!smokeTest) { if (settings.StartFullscreen) EnterFullscreen(); else Raylib.MaximizeWindow(); }
        HullRemaster.UseRemastered = settings.RemasteredShips;
        HullRemaster.WireframeShips = settings.WireframeShips;
        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "icon.png");
        if (File.Exists(iconPath))
        {
            Image icon = Raylib.LoadImage(iconPath);
            Raylib.ImageFormat(ref icon, PixelFormat.UncompressedR8G8B8A8);
            Raylib.SetWindowIcon(icon);
            Raylib.UnloadImage(icon);
        }

        font.InitializeTexture();
        audio.Initialize();
        shaders.Initialize();
        gallery.Initialize(Path.Combine(AppContext.BaseDirectory, "Assets"));

        if (smokeTest && !shaders.IsReady)
            throw new InvalidOperationException("SMOKE TEST FAILED: GLSL shaders did not compile/link.");
        if (smokeTest && gallery.InteriorCount != 17)
            throw new InvalidOperationException($"SMOKE TEST FAILED: expected 17 special-dock images, loaded {gallery.InteriorCount}.");
        if (smokeTest && gallery.BartenderCount != 146)
            throw new InvalidOperationException($"SMOKE TEST FAILED: expected 146 bartender portraits, loaded {gallery.BartenderCount}.");
        if (smokeTest && (gallery.RaceCount != 70 || gallery.BackgroundCount != 23 || gallery.GoodCount != 17 || gallery.EquipCount != 16 || gallery.CommanderCount != 24 || gallery.BarCount != 37 || gallery.MissionCount != 98))
            throw new InvalidOperationException($"SMOKE TEST FAILED: Expected 70/23/17/16/24/37/98 assets, got {gallery.RaceCount}/{gallery.BackgroundCount}/{gallery.GoodCount}/{gallery.EquipCount}/{gallery.CommanderCount}/{gallery.BarCount}/{gallery.MissionCount}.");

        var cmd = CommanderState.CreateDefault();
        var systems = GalaxyGenerator.GenerateGalaxy(cmd.GalaxyNumber);
        SpaceWorld.MissionSiteRule = s => MissionEngine.GroundTaskIn(cmd, s.Index) != null;
        var currentMarket = MarketDatabase.GenerateMarket(systems[cmd.CurrentSystemIndex], cmd.MarketFluctuation);
        var world = new SpaceWorld(blueprints, audio, shaders);
        world.VisualStyle = settings.VisualStyle;
        var hud = new HudRenderer(font, blueprints, shaders, gallery);
        hud.ShowScanlines = settings.CrtScanlines;
        hud.SelectedStartDifficulty = settings.DefaultDifficulty;
        audio.Muted = settings.Muted;
        void SaveSettings() { if (!smokeTest) settings.Save(); }
        // Alt+Enter: fullscreen <-> maximized window (with its title bar)
        void CheckFullscreenToggle()
        {
            if (!Raylib.IsKeyPressed(KeyboardKey.Enter) || !(Raylib.IsKeyDown(KeyboardKey.LeftAlt) || Raylib.IsKeyDown(KeyboardKey.RightAlt))) return;
            if (Raylib.IsWindowFullscreen()) LeaveFullscreen(); else EnterFullscreen();
            settings.StartFullscreen = Raylib.IsWindowFullscreen();
            SaveSettings();
        }
        void Autosave()
        {
            if (smokeTest) return;
            try
            {
                Directory.CreateDirectory(savesDir);
                cmd.SaveToFile(Path.Combine(savesDir, CommanderState.AutosaveFileName(cmd.Name)));
                hud.SetSaveBanner($"AUTOSAVED TO {CommanderState.AutosaveFileName(cmd.Name).ToUpperInvariant()}");
                if (string.IsNullOrEmpty(world.StatusMessage)) world.SetMessage("DOCKED - GAME AUTOSAVED", 2.5f);
            }
            catch (Exception)
            {
                // Read-only saves folder: docking still works, there's just no autosave
            }
        }

        GameScreen screen = GameScreen.Title;
        GameScreen settingsReturn = GameScreen.Space;
        bool settingsFromTitle = false;
        bool paused = false;

        int smokeFrame = 0;
        SurfaceExpedition? surface = null;
        using var surfaceRenderer = new SurfaceRenderer();

        while (!Raylib.WindowShouldClose())
        {
            float dt = Raylib.GetFrameTime();
            world.StoryEndingForPoi = cmd.StoryEnding;
            if (dt <= 0f) dt = 1f / 60f;

            audio.Update();
            hud.Tick(dt);

            if (smokeTest)
            {
                smokeFrame++;
                if (smokeFrame == 3)
                {
                    world.LaunchFromStation(systems[cmd.CurrentSystemIndex]);
                    // Put both Planet and Sun in front of the camera so both shaders execute live
                    world.PlanetPos = new Vector3(-world.PlanetRadius * 0.55f, -world.PlanetRadius * 0.25f, world.PlanetRadius * 2.6f);
                    world.SunPos = new Vector3(world.SunRadius * 3.2f, world.SunRadius * 1.1f, world.SunRadius * 5.5f);
                    world.VisualStyle = GraphicsStyle.Realistic;
                    screen = GameScreen.Space;
                    // Two waiting mission sites: one ahead (HUD diamond) and one behind (edge arrow + rim blip)
                    world.CreateMissionSite("SMOKE-A", "SCAN SITE", MissionSiteKind.Remote, new Vector3(2600f, 900f, 16000f), [], Vector3.Zero, "");
                    world.CreateMissionSite("SMOKE-B", "COMBAT ZONE", MissionSiteKind.Remote, new Vector3(-14000f, -2000f, -9000f), [], Vector3.Zero, "");
                }
                else if (smokeFrame == 5)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_sites.png");
                }
                else if (smokeFrame == 6)
                {
                    HullRemaster.UseRemastered = false; // render a couple of frames with Classic hulls
                }
                else if (smokeFrame == 8)
                {
                    HullRemaster.UseRemastered = true;
                    world.VisualStyle = GraphicsStyle.Vibrant;
                    world.View = CockpitView.ThirdPerson;
                }
                else if (smokeFrame == 13)
                {
                    world.VisualStyle = GraphicsStyle.Wireframe;
                    world.View = CockpitView.Front;
                }
                else if (smokeFrame == 14)
                {
                    // Render the 3-2-1 hyperspace countdown overlay for a couple of frames
                    world.VisualStyle = GraphicsStyle.Realistic;
                    world.BeginHyperspaceCountdown(12, galactic: false, systems[cmd.CurrentSystemIndex], systems[12], 0);
                    if (!world.IsHyperspaceCountingDown) throw new InvalidOperationException("SMOKE TEST FAILED: hyperspace countdown did not start.");
                }
                else if (smokeFrame == 16)
                {
                    world.VisualStyle = GraphicsStyle.Realistic;
                    world.StartHyperspace(12, galactic: false, systems[cmd.CurrentSystemIndex], systems[12]);
                }
                else if (smokeFrame == 22)
                {
                    // Cancel hyperspace timer cleanly for remaining UI screens
                    world.LaunchFromStation(systems[cmd.CurrentSystemIndex]);
                    screen = GameScreen.GalacticChart;
                }
                else if (smokeFrame == 24) screen = GameScreen.ShortRangeChart;
                else if (smokeFrame == 26)
                {
                    world.IsDocked = true;
                    screen = GameScreen.Bar;
                }
                else if (smokeFrame == 28)
                {
                    // Optional visual check: ALITE_SMOKE_SHOTS=1 saves cantina frames next to the exe
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_bar.png");
                    hud.BarSelectedIndex = 3; // a contract offer
                }
                else if (smokeFrame == 30)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_bar_contract.png");
                    hud.BarSelectedIndex = 0;
                    screen = GameScreen.Market;
                }
                else if (smokeFrame == 31) screen = GameScreen.Equip;
                else if (smokeFrame == 32)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_equip.png");
                    screen = GameScreen.PlanetData;
                }
                else if (smokeFrame == 34)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_planet.png");
                    screen = GameScreen.Status;
                }
                else if (smokeFrame == 36) screen = GameScreen.ShipViewer;
                else if (smokeFrame == 37) { world.IsDocked = true; world.DockedPoi = PoiKind.HermitCave; hud.ResetPoiVisit(); screen = GameScreen.Bar; }
                else if (smokeFrame == 38) { PoiEngine.StartBones(hud.CurrentPoiVisit!, cmd, 100); }
                else if (smokeFrame == 39)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_poi_cave.png");
                    world.DockedPoi = PoiKind.NoblePalace; hud.ResetPoiVisit();
                }
                else if (smokeFrame == 40) PoiEngine.Choose(hud.CurrentPoiVisit!, cmd, "audience");
                else if (smokeFrame == 41)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_poi_palace.png");
                    world.DockedPoi = PoiKind.AbandonedHulk; hud.ResetPoiVisit();
                }
                else if (smokeFrame == 42) { PoiEngine.Choose(hud.CurrentPoiVisit!, cmd, "crawl"); hud.CurrentPoiVisit!.Crawl!.Enter(0); }
                else if (smokeFrame == 43)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_poi_hulk.png");
                    world.DockedPoi = PoiKind.NomadBazaar; hud.ResetPoiVisit();
                }
                else if (smokeFrame == 44) PoiEngine.Choose(hud.CurrentPoiVisit!, cmd, "haggle");
                else if (smokeFrame == 45)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_poi_bazaar.png");
                    world.DockedPoi = PoiKind.WardenHive; hud.ResetPoiVisit();
                }
                else if (smokeFrame == 46) PoiEngine.Choose(hud.CurrentPoiVisit!, cmd, "resonance");
                else if (smokeFrame == 48)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_poi_hive.png");
                    world.DockedPoi = PoiKind.None; hud.ResetPoiVisit();
                }
                else if (smokeFrame == 50)
                {
                    screen = GameScreen.Bar;
                    hud.StartBartenderTalk(cmd, systems[cmd.CurrentSystemIndex], systems);
                }
                else if (smokeFrame == 52)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_bar_talk_root.png");
                    hud.BarTalk?.Choose(4);   // "Just chat."
                }
                else if (smokeFrame == 53) hud.BarTalk?.Choose(0);   // "Tell me a joke."
                else if (smokeFrame == 55)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_bar_talk.png");
                    hud.EndBarTalk();
                    world.LaunchFromStation(systems[cmd.CurrentSystemIndex]);
                    screen = GameScreen.Space;
                    var raider = world.SpawnShip(ShipType.Krait, new Vector3(300f, 120f, 4200f), hostile: true, "PIRATE RAID");
                    if (world.OpenHail(HailKind.Pirate, raider, cmd, systems[cmd.CurrentSystemIndex]) == null)
                        throw new InvalidOperationException("SMOKE TEST FAILED: pirate hail did not open.");
                }
                else if (smokeFrame == 58)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_hail.png");
                }
                else if (smokeFrame == 60)
                {
                    // In-system jump: spool-up, warp tunnel and an interdiction
                    world.ClearHail();
                    world.EnterSystemAfterHyperspace(systems[cmd.CurrentSystemIndex]);
                    world.Entities.RemoveAll(e => !e.IsStation);
                }
                else if (smokeFrame == 61)
                {
                    world.Entities.RemoveAll(e => !e.IsStation);
                    if (!world.TryInSystemJump(cmd, systems[cmd.CurrentSystemIndex], forceInterdict: false))
                        throw new InvalidOperationException($"SMOKE TEST FAILED: in-system jump did not start ({world.StatusMessage}, docked={world.IsDocked}, safe={world.InSafeZone}).");
                    world.UpdateInSystemJump(0.6f, cmd, systems[cmd.CurrentSystemIndex]);
                }
                else if (smokeFrame == 63)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_jump_spool.png");
                    world.UpdateInSystemJump(0.35f, cmd, systems[cmd.CurrentSystemIndex]);   // into the tunnel
                    world.UpdateInSystemJump(0.55f, cmd, systems[cmd.CurrentSystemIndex]);
                }
                else if (smokeFrame == 65)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_jump_tunnel.png");
                    world.UpdateInSystemJump(1.0f, cmd, systems[cmd.CurrentSystemIndex]);
                    world.UpdateInSystemJump(1.0f, cmd, systems[cmd.CurrentSystemIndex]);
                    world.Entities.RemoveAll(e => !e.IsStation);
                    world.TryInSystemJump(cmd, systems[cmd.CurrentSystemIndex], forceInterdict: true);
                    world.UpdateInSystemJump(0.95f, cmd, systems[cmd.CurrentSystemIndex]);
                    world.UpdateInSystemJump(0.75f, cmd, systems[cmd.CurrentSystemIndex]);
                    if (!world.InSystemJumpInterdicted) throw new InvalidOperationException("SMOKE TEST FAILED: interdiction did not trigger.");
                }
                else if (smokeFrame == 67)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_jump_interdict.png");
                }
                else if (smokeFrame == 69)
                {
                    // Glow mist: a Thargoid with its aura, plus the cloud a dead one leaves behind
                    world.CancelInSystemJump(silent: true);
                    world.EnterSystemAfterHyperspace(systems[cmd.CurrentSystemIndex]);
                    world.Entities.RemoveAll(e => !e.IsStation);
                    var dead = world.SpawnShip(ShipType.Thargoid, new Vector3(380f, -60f, 1500f), hostile: false);
                    world.DestroyMissionEntity(dead, cmd);
                    for (int k = 0; k < 60; k++) world.Update(0.02f, cmd, systems[cmd.CurrentSystemIndex], (_, _) => { }, () => { }, () => { });
                    world.Explosions.Clear();
                    world.Shockwaves.Clear();
                    var alive = world.SpawnShip(ShipType.Thargoid, new Vector3(-260f, 40f, 1000f), hostile: false);
                    alive.Speed = 0f;
                }
                else if (smokeFrame == 71)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_mist.png");
                    if (world.MistClouds.Count == 0) throw new InvalidOperationException("SMOKE TEST FAILED: no Kryll death mist.");
                }
                else if (smokeFrame == 73)
                {
                    // Red damage smoke trailing a wreck, and a kill caught mid-explosion
                    world.EnterSystemAfterHyperspace(systems[cmd.CurrentSystemIndex]);
                    world.Entities.RemoveAll(e => !e.IsStation);
                    var wreck = world.SpawnShip(ShipType.Python, new Vector3(-420f, 60f, 1300f), hostile: false);
                    wreck.Energy = wreck.Blueprint.MaxEnergy * 0.12f;
                    var sys0 = systems[cmd.CurrentSystemIndex];
                    for (int k = 0; k < 50; k++)
                    {
                        wreck.Nose = Vector3.UnitX; wreck.Speed = 90f;
                        world.Update(0.03f, cmd, sys0, (_, _) => { }, () => { }, () => { });
                    }
                    var victim = world.SpawnShip(ShipType.Krait, new Vector3(260f, -40f, 1000f), hostile: false);
                    world.DestroyMissionEntity(victim, cmd);
                    for (int k = 0; k < 9; k++)
                    {
                        wreck.Nose = Vector3.UnitX; wreck.Speed = 90f;
                        world.Update(0.03f, cmd, sys0, (_, _) => { }, () => { }, () => { });
                    }
                }
                else if (smokeFrame == 75)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_explosion.png");
                }
                else if (smokeFrame == 77)
                {
                    // Witchspace misjump: the glitching tunnel, then the green void with a Thargoid ambush
                    world.EnterSystemAfterHyperspace(systems[cmd.CurrentSystemIndex]);
                    world.Entities.RemoveAll(e => !e.IsStation);
                    world.ForceNextMisjump = true;
                    world.StartHyperspace(12, false, systems[cmd.CurrentSystemIndex], systems[12]);
                    for (int k = 0; k < 400 && world.HyperspaceTimer > 0.8f; k++) world.Update(0.05f, cmd, systems[cmd.CurrentSystemIndex], (_, _) => { }, () => { }, () => { });
                    if (!world.PendingMisjump) throw new InvalidOperationException("SMOKE TEST FAILED: misjump not pending.");
                }
                else if (smokeFrame == 79)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_misjump_tunnel.png");
                    var s0 = systems[cmd.CurrentSystemIndex];
                    for (int k = 0; k < 200 && world.HyperspaceTimer > 0f; k++)
                        world.Update(0.05f, cmd, s0, (_, _) => world.EnterSystemAfterHyperspace(s0, world.PendingMisjump), () => { }, () => { });
                    for (int k = 0; k < 30; k++) world.Update(0.03f, cmd, s0, (_, _) => { }, () => { }, () => { });
                    if (!world.InWitchspace) throw new InvalidOperationException($"SMOKE TEST FAILED: not in witchspace after misjump (timer={world.HyperspaceTimer}, pending={world.PendingMisjump}, msg={world.StatusMessage}).");
                }
                else if (smokeFrame == 82)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_witchspace.png");
                    cmd.WitchspaceSurvived = 1;
                    screen = GameScreen.Status;
                }
                else if (smokeFrame == 84)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_status.png");
                }
                else if (smokeFrame == 86)
                {
                    screen = GameScreen.Title;
                }
                else if (smokeFrame == 88)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_title.png");
                    screen = GameScreen.Settings;
                    settingsFromTitle = true;
                }
                else if (smokeFrame == 90)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_settings.png");
                    settingsFromTitle = false;
                    settingsReturn = GameScreen.Space;
                }
                else if (smokeFrame == 92)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_settings_flight.png");
                }
                else if (smokeFrame == 94)
                {
                    // Wireframe ship models over the shaded sky
                    HullRemaster.ModelChoice = 2;
                    screen = GameScreen.Space;
                    world.EnterSystemAfterHyperspace(systems[cmd.CurrentSystemIndex]);
                    world.Entities.RemoveAll(e => !e.IsStation);
                    var k1 = world.SpawnShip(ShipType.Krait, new Vector3(-150f, 20f, 520f), hostile: false);
                    var k2 = world.SpawnShip(ShipType.Python, new Vector3(260f, -40f, 900f), hostile: false);
                    k1.Speed = k2.Speed = 0f;
                }
                else if (smokeFrame == 96)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_wireframe_ships.png");
                    HullRemaster.ModelChoice = 0;
                }
                else if (smokeFrame == 98)
                {
                    // Player death: the Cobra explodes on the chase cam
                    world.EnterSystemAfterHyperspace(systems[cmd.CurrentSystemIndex]);
                    world.Entities.RemoveAll(e => !e.IsStation);
                    world.SpawnShip(ShipType.Krait, new Vector3(-300f, 60f, 900f), hostile: false).Speed = 0f;
                    for (int i = 0; i < 4; i++) world.EnergyBanks[i] = 0f;
                    for (int k = 0; k < 30; k++) world.Update(0.02f, cmd, systems[cmd.CurrentSystemIndex], (_, _) => { }, () => { }, () => { });
                    if (!world.IsDying) throw new InvalidOperationException("SMOKE TEST FAILED: death sequence did not start.");
                }
                else if (smokeFrame == 100)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_death_boom.png");
                    for (int k = 0; k < 60; k++) world.Update(0.02f, cmd, systems[cmd.CurrentSystemIndex], (_, _) => { }, () => { }, () => { });
                }
                else if (smokeFrame == 102)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_death_card.png");
                }
                else if (smokeFrame == 104)
                {
                    // Docking run: the slot tunnel instead of seeing through the station
                    world.EnterSystemAfterHyperspace(systems[cmd.CurrentSystemIndex]);
                    world.LaunchFromStation(systems[cmd.CurrentSystemIndex]);
                    world.Entities.RemoveAll(e => !e.IsStation);
                    for (int i = 0; i < 4; i++) world.EnergyBanks[i] = 100f;
                    if (!world.BeginDockingRunForTest()) throw new InvalidOperationException("SMOKE TEST FAILED: no station to dock with.");
                    for (int k = 0; k < 30; k++) world.Update(0.02f, cmd, systems[cmd.CurrentSystemIndex], (_, _) => { }, () => { }, () => { });
                }
                else if (smokeFrame == 106)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_dock_tunnel.png");
                    if (!world.CameraInsideDockingSlot) throw new InvalidOperationException("SMOKE TEST FAILED: camera not inside the docking slot during the run.");
                    for (int k = 0; k < 45; k++) world.Update(0.02f, cmd, systems[cmd.CurrentSystemIndex], (_, _) => { }, () => { }, () => { });
                }
                else if (smokeFrame == 108)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_dock_tunnel2.png");
                }
                else if (smokeFrame == 110)
                {
                    // Distress call: pirates attacking a trader, MAYDAY hail on screen
                    world.EnterSystemAfterHyperspace(systems[cmd.CurrentSystemIndex]);
                    world.Entities.RemoveAll(e => !e.IsStation);
                    world.DebugInvulnerable = true;
                    var dv = world.SpawnDistressCall(systems[cmd.CurrentSystemIndex], cmd)
                        ?? throw new InvalidOperationException("SMOKE TEST FAILED: distress call did not spawn.");
                    dv.Position = new Vector3(120f, 30f, 1500f);
                    foreach (var a in world.DistressAttackers) a.Position = dv.Position + new Vector3(-350f, 80f, 500f);
                    for (int k = 0; k < 40; k++) world.Update(0.02f, cmd, systems[cmd.CurrentSystemIndex], (_, _) => { }, () => { }, () => { });
                }
                else if (smokeFrame == 112)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_distress.png");
                    world.ClearHail();
                    // Ring race course ahead of the ship
                    world.EnterSystemAfterHyperspace(systems[cmd.CurrentSystemIndex]);
                    world.Entities.RemoveAll(e => !e.IsStation);
                    var race = MissionEngine.BuildContractOfCategory(cmd, systems[cmd.CurrentSystemIndex], systems, MissionCategory.RingRace)!.MissionTemplate!;
                    cmd.ActiveMissions.Add(race);
                    world.Speed = 0f;
                    world.BuildRaceCourse(race.MissionId, race.RequiredCount, MissionEngine.RaceRingRadius(2), 1.1f, 77);
                    foreach (var r in world.RaceRings) r.Pos.Z -= 1650f;
                }
                else if (smokeFrame == 114)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_race.png");
                    if (world.RaceRings.Count == 0) throw new InvalidOperationException("SMOKE TEST FAILED: race course vanished.");
                    cmd.ActiveMissions.RemoveAll(x => x.Category == MissionCategory.RingRace);
                    world.ClearRace();
                }
                else if (smokeFrame == 116)
                {
                    // Debris-field run: the flight recorder inside the tumbling rocks
                    world.EnterSystemAfterHyperspace(systems[cmd.CurrentSystemIndex]);
                    world.Entities.RemoveAll(e => !e.IsStation);
                    var dbr = MissionEngine.BuildContractOfCategory(cmd, systems[cmd.CurrentSystemIndex], systems, MissionCategory.DebrisRun)!.MissionTemplate!;
                    dbr.TargetSystemIndex = cmd.CurrentSystemIndex;
                    cmd.ActiveMissions.Add(dbr);
                    MissionEngine.OnSystemEntered(cmd, systems[cmd.CurrentSystemIndex], systems, world, isWitchspace: false);
                    world.ActivateAllMissionSites();
                    var pod = world.Entities.First(e => e.MissionId == dbr.MissionId && e.IsCanister);
                    Vector3 shift = pod.Position - new Vector3(0f, 0f, 1700f);
                    foreach (var e in world.Entities.Where(e => !e.IsStation)) e.Position -= shift;
                }
                else if (smokeFrame == 118)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_debris.png");
                    cmd.ActiveMissions.RemoveAll(x => x.Category == MissionCategory.DebrisRun);
                    world.Entities.RemoveAll(e => !e.IsStation);
                    world.DebugInvulnerable = false;
                }
                else if (smokeFrame == 120)
                {
                    // Ground expedition: the surface site from orbit, then the first-person view
                    int siteIdx = Array.FindIndex(systems, SpaceWorld.SystemHasLandingSite);
                    cmd.CurrentSystemIndex = siteIdx;
                    cmd.HasHumanTeleport = true;
                    world.LaunchFromStation(systems[siteIdx]);
                    world.Entities.RemoveAll(e => !e.IsStation);
                    world.MoveToLandingSiteForTest(1500f);
                    if (!world.CanTeleportDown) throw new InvalidOperationException("SMOKE TEST FAILED: landing site not in teleport range.");
                    world.Update(0.02f, cmd, systems[siteIdx], (_, _) => { }, () => { }, () => { });
                }
                else if (smokeFrame == 121)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_site.png");
                    surface = new SurfaceExpedition(systems[cmd.CurrentSystemIndex], cmd, seedOverride: 5);
                    surface.BeamInTimer = 0f;
                    var relic = surface.Relics.FirstOrDefault();
                    if (relic != null)
                    {
                        surface.Pos = new Vector3(relic.Pos.X * 0.8f, 0f, relic.Pos.Z * 0.8f);
                        surface.Pos = surface.Pos with { Y = surface.Terrain.HeightAt(surface.Pos.X, surface.Pos.Z) };
                        surface.Yaw = MathF.Atan2(relic.Pos.X - surface.Pos.X, relic.Pos.Z - surface.Pos.Z);
                    }
                    Vector3 ahead = surface.Pos + surface.FlatForward * 16f + surface.Right * 4f;
                    surface.SpawnEnemy(SurfaceEnemyKind.Crawler, ahead.X, ahead.Z);
                    Vector3 ahead2 = surface.Pos + surface.FlatForward * 22f - surface.Right * 6f;
                    surface.SpawnEnemy(SurfaceEnemyKind.Drone, ahead2.X, ahead2.Z);
                }
                else if (smokeFrame == 126)
                {
                    if (Environment.GetEnvironmentVariable("ALITE_SMOKE_SHOTS") == "1") Raylib.TakeScreenshot("smoke_surface.png");
                    if (surface == null) throw new InvalidOperationException("SMOKE TEST FAILED: surface expedition ended early.");
                    surface.EnterZone(SurfaceZone.Factory);
                    surface.SpawnThargoidIncursion();
                }
                else if (smokeFrame == 127)
                {
                    if (surface == null || surface.Zone != SurfaceZone.Factory) throw new InvalidOperationException("SMOKE TEST FAILED: factory interior did not open.");
                    surface.EnterZone(SurfaceZone.Surface);
                    surface.EnterZone(SurfaceZone.Cave);
                }
                else if (smokeFrame == 128)
                {
                    surface = null;
                    surfaceRenderer.Release();
                    Raylib.EnableCursor();
                }
                else if (smokeFrame >= 130) break;
            }

            // First-person ground expedition: owns the whole window and the input while it runs
            CheckFullscreenToggle();
            if (surface != null)
            {
                if (Raylib.IsKeyPressed(KeyboardKey.F10)) { audio.Muted = !audio.Muted; settings.Muted = audio.Muted; SaveSettings(); }
                if (surface.End == SurfaceEnd.None && (Raylib.IsKeyPressed(KeyboardKey.Escape) || Raylib.IsKeyPressed(KeyboardKey.P)))
                {
                    surface.Paused = !surface.Paused;
                    if (surface.Paused) Raylib.EnableCursor(); else Raylib.DisableCursor();
                }
                if (surface.Paused && Raylib.IsKeyPressed(KeyboardKey.Q))
                {
                    surface.Abort();
                    Raylib.DisableCursor();
                }
                SurfaceInput sIn = smokeTest ? new SurfaceInput { Fire = true } : ReadSurfaceInput(dt, surface.Elapsed < 0.15f);
                surface.Update(dt, sIn);
                PlaySurfaceEvents(surface, audio);
                int sw = Raylib.GetScreenWidth(), sh = Raylib.GetScreenHeight();
                Raylib.BeginDrawing();
                Raylib.ClearBackground(Color.Black);
                surfaceRenderer.Render(surface, new Rectangle(0, 0, sw, sh), font);
                hud.RenderScanlines(sw, sh);
                Raylib.EndDrawing();
                if (surface.Finished)
                {
                    string summary = surface.ApplyResult(cmd, cmd.CurrentSystemIndex);
                    surface = null;
                    surfaceRenderer.Release();
                    Raylib.EnableCursor();
                    world.SetMessage(summary, 6f);
                    audio.PlayHyperspaceArrival();
                    screen = GameScreen.Space;
                }
                continue;
            }

            bool modalFrozen = hud.HasMissionCompletionModal;

            // Global toggles
            if (!modalFrozen)
            {
                if (Raylib.IsKeyPressed(KeyboardKey.F10)) { audio.Muted = !audio.Muted; settings.Muted = audio.Muted; SaveSettings(); }
                if (Raylib.IsKeyPressed(KeyboardKey.F11)) { hud.ShowScanlines = !hud.ShowScanlines; settings.CrtScanlines = hud.ShowScanlines; SaveSettings(); }
                if (Raylib.IsKeyPressed(KeyboardKey.F12)) hud.ShowHelpOverlay = !hud.ShowHelpOverlay;
                if (Raylib.IsKeyPressed(KeyboardKey.Escape))
                {
                    if (hud.ShowHelpOverlay) hud.ShowHelpOverlay = false;
                    else if (screen == GameScreen.Bar && hud.BarLookAroundMode) hud.BarLookAroundMode = false;
                    else if (screen == GameScreen.Bar && hud.IsBarTalking) hud.EndBarTalk();
                    else if (screen == GameScreen.Settings) { screen = settingsFromTitle ? GameScreen.Title : settingsReturn; settingsFromTitle = false; }
                    else if (screen != GameScreen.Title && world.IsDocked) screen = GameScreen.Title;
                }
            }

            if (screen == GameScreen.Settings && settingsFromTitle)
            {
                audio.SetMusic(MusicTrack.EliteTheme);
                Raylib.BeginDrawing();
                Raylib.ClearBackground(C64Palette.DeepSpace);
                bool back = hud.RenderSettingsScreen(new Rectangle(0, 0, Raylib.GetScreenWidth(), Raylib.GetScreenHeight()),
                    settings, null, world, audio, fromTitle: true, SaveSettings);
                hud.RenderScanlines(Raylib.GetScreenWidth(), Raylib.GetScreenHeight());
                Raylib.EndDrawing();
                if (back) { screen = GameScreen.Title; settingsFromTitle = false; }
                continue;
            }

            if (screen == GameScreen.Title)
            {
                audio.SetMusic(MusicTrack.EliteTheme);
                Raylib.BeginDrawing();
                Raylib.ClearBackground(C64Palette.DeepSpace);

                int choice = hud.RenderTitleScreen(Raylib.GetScreenWidth(), Raylib.GetScreenHeight(), world.VisualStyle);
                if (hud.TitleDifficultyChanged)
                {
                    hud.TitleDifficultyChanged = false;
                    settings.DefaultDifficulty = hud.SelectedStartDifficulty;
                    SaveSettings();
                    audio.PlayBeep(760f);
                }
                hud.RenderScanlines(Raylib.GetScreenWidth(), Raylib.GetScreenHeight());
                Raylib.EndDrawing();

                if (choice == 0)
                {
                    cmd = CommanderState.CreateDefault(hud.CustomCommanderName, hud.SelectedStartGender);
                    cmd.Difficulty = hud.SelectedStartDifficulty;
                    systems = GalaxyGenerator.GenerateGalaxy(cmd.GalaxyNumber);
                    currentMarket = MarketDatabase.GenerateMarket(systems[cmd.CurrentSystemIndex], cmd.MarketFluctuation);
                    world.IsDocked = true;
                    world.DockedPoi = PoiKind.None;
                    audio.SetMusic(MusicTrack.None);
                    screen = GameScreen.Space;
                }
                else if (choice == 1)
                {
                    audio.SetMusic(MusicTrack.None);
                    world.IsDocked = true;
                    screen = GameScreen.CargoSave;
                }
                else if (choice == 2)
                {
                    audio.SetMusic(MusicTrack.None);
                    screen = GameScreen.ShipViewer;
                }
                else if (choice == 3)
                {
                    screen = GameScreen.Settings;
                    settingsFromTitle = true;
                }
                else if (choice == 4)
                {
                    break;
                }
                continue;
            }

            // Function-key screen switching (leave Status rename mode & Bar zoom cleanly on tab change)
            if (!modalFrozen)
            {
                if (Raylib.IsKeyPressed(KeyboardKey.F1))
                {
                    hud.StatusRenameActive = false;
                    hud.BarLookAroundMode = false;
                    if ((screen == GameScreen.Space || world.DockedPoi != PoiKind.None) && world.IsDocked)
                    {
                        world.Launch(systems[cmd.CurrentSystemIndex]);
                        MissionEngine.OnLaunched(cmd, systems[cmd.CurrentSystemIndex], world);
                    }
                    screen = GameScreen.Space;
                }
                if (Raylib.IsKeyPressed(KeyboardKey.F2)) { hud.StatusRenameActive = false; hud.BarLookAroundMode = false; screen = GameScreen.Market; }
                if (Raylib.IsKeyPressed(KeyboardKey.F3)) { hud.StatusRenameActive = false; hud.BarLookAroundMode = false; screen = GameScreen.Equip; }
                if (Raylib.IsKeyPressed(KeyboardKey.F4)) { hud.StatusRenameActive = false; hud.BarLookAroundMode = false; screen = GameScreen.ShipViewer; }
                if (Raylib.IsKeyPressed(KeyboardKey.F5)) { hud.StatusRenameActive = false; hud.BarLookAroundMode = false; screen = GameScreen.GalacticChart; }
                if (Raylib.IsKeyPressed(KeyboardKey.F6)) { hud.StatusRenameActive = false; hud.BarLookAroundMode = false; screen = GameScreen.ShortRangeChart; }
                if (Raylib.IsKeyPressed(KeyboardKey.F7)) { hud.StatusRenameActive = false; hud.BarLookAroundMode = false; screen = GameScreen.PlanetData; }
                if (Raylib.IsKeyPressed(KeyboardKey.F8)) { hud.BarLookAroundMode = false; screen = GameScreen.Status; }
                if (Raylib.IsKeyPressed(KeyboardKey.F9)) { hud.StatusRenameActive = false; hud.BarLookAroundMode = false; screen = GameScreen.CargoSave; }
                if (!hud.IsTextInputActive && !hud.ShowHelpOverlay && screen != GameScreen.ShipViewer && Raylib.IsKeyPressed(KeyboardKey.B))
                {
                    hud.StatusRenameActive = false;
                    screen = GameScreen.Bar;
                }

                if ((screen == GameScreen.Space || (world.DockedPoi != PoiKind.None && screen == GameScreen.Bar)) && world.IsDocked && Raylib.IsKeyPressed(KeyboardKey.Space))
                {
                    world.Launch(systems[cmd.CurrentSystemIndex]);
                    MissionEngine.OnLaunched(cmd, systems[cmd.CurrentSystemIndex], world);
                }

                // Combat & navigation hotkeys (when not typing in chart search or callsign)
                if (!hud.IsTextInputActive && !hud.ShowHelpOverlay)
                {
                // [Z] teleports down to a locked surface site; [P] is pause only
                if (Raylib.IsKeyPressed(KeyboardKey.Z) && !world.IsDocked && !paused && screen == GameScreen.Space)
                {
                    if (world.CanTeleportDown)
                    {
                        if (cmd.HasHumanTeleport)
                        {
                            surface = new SurfaceExpedition(systems[cmd.CurrentSystemIndex], cmd);
                            audio.PlayMicroJump();
                            Raylib.DisableCursor();
                        }
                        else
                        {
                            world.SetMessage("NO HUMAN TELEPORT UNIT FITTED - BUY ONE AT AN EQUIPMENT SHOP", 3f);
                            audio.PlayAlert();
                        }
                    }
                }
                if (Raylib.IsKeyPressed(KeyboardKey.P) && !world.IsDocked)
                {
                    paused = !paused;
                    world.SetMessage(paused ? "PAUSED" : "RESUMED", 1.2f);
                }
                if (Raylib.IsKeyPressed(KeyboardKey.I))
                {
                    HullRemaster.ModelChoice = (HullRemaster.ModelChoice + 1) % 3;
                    settings.RemasteredShips = HullRemaster.UseRemastered;
                    settings.WireframeShips = HullRemaster.WireframeShips;
                    if (!smokeTest) settings.Save();
                    world.SetMessage($"SHIP MODELS: {HullRemaster.ModelLabel}", 1.8f);
                }
                if (Raylib.IsKeyPressed(KeyboardKey.O) && screen == GameScreen.Space)
                {
                    world.VisualStyle = (GraphicsStyle)(((int)world.VisualStyle + 1) % 3);
                    settings.VisualStyle = world.VisualStyle;
                    if (!smokeTest) settings.Save();
                    string styleMsg = world.VisualStyle switch
                    {
                        GraphicsStyle.Realistic => "REALISTIC CINEMATIC SPACE",
                        GraphicsStyle.Vibrant   => "VIBRANT SCI-FI SPACE",
                        _ => "CLASSIC WIREFRAME"
                    };
                    world.SetMessage(styleMsg, 1.8f);
                }
                if (Raylib.IsKeyPressed(KeyboardKey.T)) world.ArmOrToggleMissile();
                if (Raylib.IsKeyPressed(KeyboardKey.U)) world.UnarmMissile();
                if (Raylib.IsKeyPressed(KeyboardKey.M)) world.FireMissile(cmd);
                if (Raylib.IsKeyPressed(KeyboardKey.E)) world.ActivateEcm(cmd);
                if (Raylib.IsKeyPressed(KeyboardKey.Tab)) world.ActivateEnergyBomb(cmd);
                if (Raylib.IsKeyPressed(KeyboardKey.C)) world.ToggleDockingComputer(cmd);
                if (Raylib.IsKeyPressed(KeyboardKey.J)) world.TryInSystemJump(cmd, systems[cmd.CurrentSystemIndex]);

                if (Raylib.IsKeyPressed(KeyboardKey.X) && !world.IsDocked && cmd.HasEscapePod)
                {
                    cmd.HasEscapePod = false;
                    Array.Clear(cmd.CargoHold, 0, cmd.CargoHold.Length);
                    world.IsDocked = true;
                    currentMarket = MarketDatabase.GenerateMarket(systems[cmd.CurrentSystemIndex], cmd.MarketFluctuation);
                    world.SetMessage("ESCAPE POD LAUNCHED - RETURNED TO STATION", 4.0f);
                    screen = GameScreen.Space;
                }

                if (Raylib.IsKeyPressed(KeyboardKey.H) && world.IsHyperspaceCountingDown)
                {
                    world.CancelHyperspaceCountdown();
                }
                else if (Raylib.IsKeyPressed(KeyboardKey.H) && world.HyperspaceTimer <= 0f
                    && world.TryEmergencyJump(systems[cmd.CurrentSystemIndex]))
                {
                    screen = GameScreen.Space;   // stranded in witchspace and clear: free jump on to the intended system
                }
                else if (Raylib.IsKeyPressed(KeyboardKey.H) && world.HyperspaceTimer <= 0f)
                {
                    var curSys = systems[cmd.CurrentSystemIndex];
                    var selSys = systems[cmd.SelectedSystemIndex];
                    double ly = StarSystem.DistanceLightYears(curSys, selSys);
                    int fuelNeed = Math.Max(1, (int)Math.Round(ly * 10.0 * (cmd.HasAstralPerk ? 0.85 : 1.0)));
                    if (selSys.Index == curSys.Index)
                        world.SetMessage("SELECT ANOTHER SYSTEM FIRST", 2.0f);
                    else if (fuelNeed > cmd.FuelTenths)
                    {
                        world.SetMessage("INSUFFICIENT FUEL FOR HYPERSPACE", 2.5f);
                        audio.PlayAlert();
                    }
                    else if (world.BeginHyperspaceCountdown(selSys.Index, galactic: false, curSys, selSys, fuelNeed))
                    {
                        // Fuel is deducted when the countdown engages, not now
                        screen = GameScreen.Space;
                    }
                }

                if (Raylib.IsKeyPressed(KeyboardKey.G) && world.IsHyperspaceCountingDown)
                {
                    world.CancelHyperspaceCountdown();
                }
                else if (Raylib.IsKeyPressed(KeyboardKey.G) && world.HyperspaceTimer <= 0f)
                {
                    if (!cmd.HasGalacticHyperdrive)
                    {
                        world.SetMessage("NO GALACTIC HYPERDRIVE FITTED", 2.0f);
                        audio.PlayAlert();
                    }
                    else if (world.BeginHyperspaceCountdown(cmd.CurrentSystemIndex, galactic: true, systems[cmd.CurrentSystemIndex], null, 0))
                    {
                        // Galactic drive is consumed when the countdown engages
                        screen = GameScreen.Space;
                    }
                }
            }
            }

            // Update 3D Space simulation (even while glancing at charts in flight; frozen during mission debrief modal)
            if (!paused && !hud.ShowHelpOverlay && !modalFrozen)
            {
                var outcome = world.Update(
                    dt,
                    cmd,
                    systems[cmd.CurrentSystemIndex],
                    onHyperspaceComplete: (targetIdx, isGalactic) =>
                    {
                        cmd.DecayLegalScoreOnHyperspace();
                        if (isGalactic)
                        {
                            cmd.GalaxyNumber = (cmd.GalaxyNumber + 1) % 8;
                            systems = GalaxyGenerator.GenerateGalaxy(cmd.GalaxyNumber);
                            cmd.CurrentSystemIndex = 0;
                            cmd.SelectedSystemIndex = 0;
                            cmd.FuelTenths = cmd.MaxFuelTenths;
                            currentMarket = MarketDatabase.GenerateMarket(systems[0], cmd.MarketFluctuation);
                            world.EnterSystemAfterHyperspace(systems[0], witchspaceMisjump: false);
                            MissionEngine.OnSystemEntered(cmd, systems[0], systems, world, isWitchspace: false);
                        }
                        else
                        {
                            cmd.CurrentSystemIndex = targetIdx;
                            cmd.SelectedSystemIndex = targetIdx;
                            cmd.MarketFluctuation = (byte)((cmd.MarketFluctuation + 17) & 0xFF);
                            currentMarket = MarketDatabase.GenerateMarket(systems[targetIdx], cmd.MarketFluctuation);
                            bool misjump = world.PendingMisjump;   // rolled when the tunnel engaged (SpaceWorld.MisjumpChance)
                            world.EnterSystemAfterHyperspace(systems[targetIdx], misjump);
                            MissionEngine.OnSystemEntered(cmd, systems[targetIdx], systems, world, isWitchspace: misjump);
                        }
                    },
                    onDocked: () =>
                    {
                        if (world.DockedPoi != PoiKind.None)
                        {
                            // Special dock: no GalCop paperwork - straight into the interior
                            hud.ResetPoiVisit();
                            screen = GameScreen.Bar;
                            Autosave();
                            return;
                        }
                        var completedRecords = new List<MissionCompletionRecord>();
                        MissionEngine.OnDocked(cmd, systems[cmd.CurrentSystemIndex], world, completedRecords);
                        hud.EnqueueMissionCompletions(completedRecords);
                        currentMarket = MarketDatabase.GenerateMarket(systems[cmd.CurrentSystemIndex], cmd.MarketFluctuation);
                        screen = GameScreen.Space;
                        Autosave();   // after mission payouts, so the autosave includes them
                    },
                    onPlayerDied: () =>
                    {
                        world.IsDocked = true;
                        world.DockedPoi = PoiKind.None;
                        var deadDifficulty = cmd.Difficulty;
                        cmd = CommanderState.CreateDefault(hud.CustomCommanderName, hud.SelectedStartGender);
                        cmd.Difficulty = deadDifficulty;   // the replacement commander keeps the chosen difficulty
                        systems = GalaxyGenerator.GenerateGalaxy(cmd.GalaxyNumber);
                        currentMarket = MarketDatabase.GenerateMarket(systems[cmd.CurrentSystemIndex], cmd.MarketFluctuation);
                        world.SetMessage("GAME OVER - COMMANDER RESTORED AT LABE", 4.5f);
                        screen = GameScreen.Title;
                    });
                if (world.PendingEventDebriefs.Count > 0)
                {
                    hud.EnqueueMissionCompletions(world.PendingEventDebriefs);
                    world.PendingEventDebriefs.Clear();
                }
            }

            // Render Frame
            int winW = Raylib.GetScreenWidth();
            int winH = Raylib.GetScreenHeight();
            hud.GetLayout(winW, winH, out Rectangle topBar, out Rectangle viewport, out Rectangle dashboard);

            Raylib.BeginDrawing();
            Raylib.ClearBackground(C64Palette.Black);

            GameScreen? tabClick = hud.RenderTopBar(topBar, screen, world, audio.Muted);
            if (!modalFrozen && tabClick.HasValue)
            {
                if (tabClick.Value != GameScreen.Status) hud.StatusRenameActive = false;
                if (tabClick.Value != GameScreen.GalacticChart) hud.ChartSearchActive = false;
                if (tabClick.Value != GameScreen.Bar) hud.BarLookAroundMode = false;
                if (tabClick.Value == GameScreen.Space && screen == GameScreen.Space && world.IsDocked)
                {
                    world.Launch(systems[cmd.CurrentSystemIndex]);
                    MissionEngine.OnLaunched(cmd, systems[cmd.CurrentSystemIndex], world);
                }
                if (tabClick.Value == GameScreen.Settings && screen != GameScreen.Settings) { settingsReturn = screen; settingsFromTitle = false; }
                screen = tabClick.Value;
                audio.PlayBeep(640f);
            }

            GameScreen renderScreen = screen;
            if (world.IsDocked && world.DockedPoi != PoiKind.None
                && screen is GameScreen.Space or GameScreen.Bar or GameScreen.Market or GameScreen.Equip)
            {
                hud.RenderInteriorScreen(viewport, cmd, systems[cmd.CurrentSystemIndex], systems, world, audio);
                renderScreen = GameScreen.Title;   // nothing else to draw this frame
            }
            switch (renderScreen)
            {
                case GameScreen.Space:
                    if (world.IsDocked)
                        hud.RenderDockedStationView(viewport, cmd, systems[cmd.CurrentSystemIndex], world.VisualStyle, () =>
                        {
                            screen = GameScreen.Bar;
                            audio.PlayBeep(640f);
                        });
                    else
                    {
                        world.RenderSpaceViewport(viewport, cmd, font);
                        hud.RenderHailPanel(viewport, world, audio);
                    }
                    break;
                case GameScreen.Bar:
                    hud.RenderBarScreen(viewport, cmd, systems, world, audio);
                    break;
                case GameScreen.Market:
                    hud.RenderMarketScreen(viewport, cmd, systems[cmd.CurrentSystemIndex], currentMarket, audio);
                    break;
                case GameScreen.Equip:
                    hud.RenderEquipScreen(viewport, cmd, systems[cmd.CurrentSystemIndex], world.IsDocked, audio);
                    break;
                case GameScreen.ShipViewer:
                    hud.RenderShipViewer(viewport, dt);
                    break;
                case GameScreen.GalacticChart:
                    hud.RenderGalacticChart(viewport, cmd, systems, audio);
                    break;
                case GameScreen.ShortRangeChart:
                    hud.RenderShortRangeChart(viewport, cmd, systems, audio);
                    break;
                case GameScreen.PlanetData:
                    hud.RenderPlanetDataScreen(viewport, cmd, systems);
                    break;
                case GameScreen.Status:
                    hud.RenderStatusScreen(viewport, cmd, systems[cmd.CurrentSystemIndex], world);
                    break;
                case GameScreen.Settings:
                    if (hud.RenderSettingsScreen(viewport, settings, cmd, world, audio, fromTitle: false, SaveSettings))
                        screen = settingsReturn;
                    break;
                case GameScreen.CargoSave:
                    hud.RenderCargoAndSaveScreen(viewport, cmd, savesDir, loaded =>
                    {
                        cmd = loaded;
                        systems = GalaxyGenerator.GenerateGalaxy(cmd.GalaxyNumber);
                        currentMarket = MarketDatabase.GenerateMarket(systems[cmd.CurrentSystemIndex], cmd.MarketFluctuation);
                        world.IsDocked = true;
                        world.DockedPoi = PoiKind.None;
                        if (cmd.PendingEndingChoice)
                            world.SetMessage($"LOADED {cmd.Name} - OPEN CANTINA [B] FOR FINAL ENDING CHOICE", 5.0f);
                        else if (cmd.ActiveMissions.Count > 0)
                            world.SetMessage($"LOADED {cmd.ActiveMissions[0].Title} - PRESS [H] TO JUMP", 5.0f);
                        else if (cmd.TrumbleCount > 0)
                            world.SetMessage($"LOADED TRUMBLES ({cmd.TrumbleCount}) - LAUNCH [F1] OR JUMP [H]", 5.0f);
                        else
                            world.SetMessage($"LOADED COMMANDER {cmd.Name}", 3.0f);
                    }, audio);
                    break;
            }

            // Floating flight status banner (the special-dock interior has its own header)
            if (!string.IsNullOrEmpty(world.StatusMessage) && renderScreen != GameScreen.Title && renderScreen != GameScreen.Settings && !(renderScreen == GameScreen.Bar && world.IsDocked))
            {
                font.DrawTextCentered(world.StatusMessage, viewport.X + viewport.Width * 0.5f, viewport.Y + 14, 2, C64Palette.Yellow);
            }

            hud.RenderDashboard(dashboard, world, cmd, systems[cmd.CurrentSystemIndex]);
            hud.RenderHelpOverlay(winW, winH);
            if (modalFrozen)
                hud.RenderMissionCompletionModal(winW, winH, audio, accepted =>
                {
                    if (accepted.ReturnToClosestStationOnAccept)
                        world.WarpToClosestStation();
                });
            hud.RenderScanlines(winW, winH);

            Raylib.EndDrawing();
        }

        gallery.Dispose();
        Raylib.CloseWindow();
        return 0;
    }
}
