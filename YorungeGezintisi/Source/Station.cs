using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace YorungeGezintisi
{
    public class WorldObject_Station : SpaceMapParent
    {
        public int theme;
        public bool removable;

        public override MapGeneratorDef MapGeneratorDef => def.mapGenerator;

        public override BiomeDef Biome => Util.StationBiome;

        public override bool ShouldRemoveMapNow(out bool alsoRemoveWorldObject)
        {
            alsoRemoveWorldObject = true;
            // Oyuncunun kendi mekigi istasyondaysa harita silinmez
            return removable && !Map.mapPawns.AnyPawnBlockingMapRemoval
                && Map.listerThings.ThingsOfDef(ThingDefOf.PassengerShuttle).Count == 0;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref theme, "ygTheme");
            Scribe_Values.Look(ref removable, "ygRemovable");
        }
    }

    // Harita merkezine gore konumlar
    public static class Yer
    {
        public static IntVec3 At(Map map, int x, int z) => map.Center + new IntVec3(x, 0, z);

        public static IntVec3 PlayerPad(Map m) => At(m, 0, -50);
        public static IntVec3 GuestPad(Map m, int i) =>
            i == 0 ? At(m, -13, -50) : i == 1 ? At(m, 13, -50) : At(m, -13, -63);
        public static IntVec3 RaidPad(Map m, int i)
        {
            int[] x = { -37, 37, -37, 37, -25, 25 };
            int[] z = { -50, -50, -63, -63, -63, -63 };
            return At(m, x[i], z[i]);
        }
        public static IntVec3 RescuePad(Map m, int i) => At(m, i == 0 ? -25 : 25, -50);
        public static IntVec3 Rally(Map m) => At(m, 0, -45);
        public static IntVec3 Hall(Map m) => At(m, 0, 0);
        public static IntVec3 East(Map m) => At(m, 36, 0);
        public static IntVec3 West(Map m) => At(m, -36, 0);
        public static IntVec3 Lobby(Map m) => At(m, 0, -28);
        public static IntVec3 Audience(Map m) => At(m, 0, 3);
        public static IntVec3 Lectern(Map m) => At(m, 0, 11);
        public static IntVec3 Speaker(Map m) => At(m, 0, 13);
        public static IntVec3 SafeRoom(Map m) => At(m, 0, 34);
    }

    // Plan: merkeze gore hucreler. F oda, C koridor, W duvar, D kapi, O acik guverte
    public class GenStep_Station : GenStep
    {
        public override int SeedPart => 918273;

        Map map;
        Dictionary<IntVec3, char> plan;
        Dictionary<IntVec3, TerrainDef> floors;
        TerrainDef carpet, marble;
        ThingDef wallStuff, artStuff;

        public override void Generate(Map m, GenStepParams parms)
        {
            map = m;
            plan = new Dictionary<IntVec3, char>();
            floors = new Dictionary<IntVec3, TerrainDef>();
            int theme = (map.Parent as WorldObject_Station)?.theme ?? 0;

            marble = DefDatabase<TerrainDef>.GetNamedSilentFail("TileMarble") ?? TerrainDefOf.MetalTile;
            carpet = DefDatabase<TerrainDef>.AllDefsListForReading.Where(d => d.defName.StartsWith("Carpet"))
                .ToList().RandomElementWithFallback(TerrainDefOf.WoodPlankFloor);
            wallStuff = Def(new[] { "BlocksMarble", "BlocksSlate", "BlocksSandstone" }.RandomElement())
                ?? ThingDefOf.Steel;
            artStuff = Def(new[] { "BlocksMarble", "Gold", "Silver" }.RandomElement()) ?? ThingDefOf.Steel;
            TerrainDef wing = theme == 0 ? TerrainDefOf.WoodPlankFloor : theme == 1 ? marble : carpet;

            // Odalar (kosegen kesimli) ve koridorlar
            Room(0, 0, 17, 17, 10, marble);
            Room(0, -28, 10, 8, 6, marble);
            Room(0, 34, 10, 9, 8, carpet);
            Corridor(0, -22, 0, -15);
            Corridor(0, -41, 0, -34);
            Corridor(0, 15, 0, 27);
            foreach (int s in new[] { -1, 1 })
            {
                Room(36 * s, 0, 12, 15, 8, wing);
                Room(34 * s, 30, 9, 9, 7, TerrainDefOf.WoodPlankFloor);
                Corridor(15 * s, 0, 26 * s, 0);
                Corridor(34 * s, 13, 34 * s, 23);
                Corridor(8 * s, -28, 38 * s, -28);
                Corridor(36 * s, -41, 36 * s, -13);
                if (theme == 2) Suites(36 * s);
            }
            Deck();
            Seal();

            // Bolme kapilari
            Bulkhead(0, -18, true);
            Bulkhead(0, -37, true);
            Bulkhead(0, 21, true);
            foreach (int s in new[] { -1, 1 })
            {
                Bulkhead(20 * s, 0, false);
                Bulkhead(34 * s, 18, true);
                Bulkhead(16 * s, -28, false);
                Bulkhead(36 * s, -20, true);
                Bulkhead(36 * s, -37, true);
            }

            Build();
            Atrium();
            LobbyAndVip();
            Corridors();
            if (theme == 0) Restaurant();
            else if (theme == 1) Museum();
            else Hotel();

            MapGenerator.PlayerStartSpot = Yer.PlayerPad(map);
        }

        // ---- Plan ----

        void Room(int cx, int cz, int rx, int rz, int cut, TerrainDef floor)
        {
            System.Func<int, int, bool> inside = (dx, dz) => System.Math.Abs(dx) <= rx && System.Math.Abs(dz) <= rz
                && System.Math.Abs(dx) + System.Math.Abs(dz) <= rx + rz - cut;
            for (int dx = -rx; dx <= rx; dx++)
                for (int dz = -rz; dz <= rz; dz++)
                {
                    if (!inside(dx, dz)) continue;
                    IntVec3 c = new IntVec3(cx + dx, 0, cz + dz);
                    bool edge = GenAdj.AdjacentCells.Any(d => !inside(dx + d.x, dz + d.z));
                    plan[c] = edge ? 'W' : 'F';
                    floors[c] = floor;
                }
        }

        void Corridor(int x1, int z1, int x2, int z2)
        {
            bool horizontal = z1 == z2;
            for (int x = System.Math.Min(x1, x2); x <= System.Math.Max(x1, x2); x++)
                for (int z = System.Math.Min(z1, z2); z <= System.Math.Max(z1, z2); z++)
                    for (int o = -2; o <= 2; o++)
                    {
                        IntVec3 c = horizontal ? new IntVec3(x, 0, z + o) : new IntVec3(x + o, 0, z);
                        plan[c] = 'C';
                        floors[c] = o == 0 ? carpet : TerrainDefOf.MetalTile;
                    }
        }

        void Deck()
        {
            for (int x = -46; x <= 46; x++)
                for (int z = -69; z <= -41; z++)
                {
                    if (System.Math.Abs(x) > 41 && (z > -46 || z < -64)) continue;
                    IntVec3 c = new IntVec3(x, 0, z);
                    if (!plan.ContainsKey(c)) plan[c] = 'O';
                }
        }

        // Zeminin acikta kalan her kenarina duvar
        void Seal()
        {
            foreach (IntVec3 c in plan.Where(p => p.Value == 'F' || p.Value == 'C').Select(p => p.Key).ToList())
                foreach (IntVec3 d in GenAdj.AdjacentCells)
                    if (!plan.ContainsKey(c + d)) plan[c + d] = 'W';
        }

        void Bulkhead(int x, int z, bool acrossX)
        {
            for (int o = -2; o <= 2; o++)
            {
                IntVec3 c = acrossX ? new IntVec3(x + o, 0, z) : new IntVec3(x, 0, z + o);
                plan[c] = o == 0 || o == 1 ? 'D' : 'W';
            }
        }

        // Otel: kanadi odalara boler
        void Suites(int cx)
        {
            for (int dx = -11; dx <= 11; dx++)
                foreach (int z in new[] { -4, 4 })
                    Partition(new IntVec3(cx + dx, 0, z), dx == -8 || dx == 0 || dx == 8 ? 'D' : 'W');
            for (int dz = 5; dz <= 14; dz++)
                foreach (int dx in new[] { -4, 4 })
                {
                    Partition(new IntVec3(cx + dx, 0, dz), 'W');
                    Partition(new IntVec3(cx + dx, 0, -dz), 'W');
                }
        }

        void Partition(IntVec3 c, char kind)
        {
            char current;
            if (plan.TryGetValue(c, out current) && current == 'F') plan[c] = kind;
        }

        // ---- Insaat ----

        void Build()
        {
            foreach (IntVec3 c in map.AllCells)
                map.terrainGrid.SetTerrain(c, TerrainDefOf.Space);
            foreach (IntVec3 rel in plan.Keys)
                for (int x = -2; x <= 2; x++)
                    for (int z = -2; z <= 2; z++)
                    {
                        IntVec3 c = map.Center + rel + new IntVec3(x, 0, z);
                        if (c.InBounds(map)) map.terrainGrid.SetTerrain(c, TerrainDefOf.OrbitalPlatform);
                    }
            foreach (KeyValuePair<IntVec3, TerrainDef> f in floors)
                map.terrainGrid.SetTerrain(map.Center + f.Key, f.Value);

            foreach (char kind in new[] { 'W', 'D' })
                foreach (IntVec3 rel in plan.Where(p => p.Value == kind).Select(p => p.Key))
                {
                    ThingDef def = kind == 'W' ? ThingDefOf.Wall : ThingDefOf.Door;
                    Spawn(Make(def, kind == 'W' ? wallStuff : ThingDefOf.Steel), map.Center + rel, Rot4.North);
                }
        }

        static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamedSilentFail(name);

        static Thing Make(ThingDef def, ThingDef stuff)
        {
            if (def == null) return null;
            return ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff ?? GenStuff.DefaultStuffFor(def) : null);
        }

        Thing Spawn(Thing t, IntVec3 cell, Rot4 rot)
        {
            if (t == null) return null;
            if (t.def.CanHaveFaction && Util.Empire != null) t.SetFactionDirect(Util.Empire);
            return GenSpawn.Spawn(t, cell, map, rot);
        }

        // Duvar, kapi onu ya da baska esya ustune koymaz
        bool Free(ThingDef def, IntVec3 cell, Rot4 rot, bool corridor)
        {
            foreach (IntVec3 c in GenAdj.OccupiedRect(cell, rot, def.size))
            {
                char kind;
                if (!plan.TryGetValue(c - map.Center, out kind)) return false;
                if (kind != 'F' && !(corridor && kind == 'C')) return false;
                if (c.GetThingList(map).Count > 0) return false;
                foreach (IntVec3 d in GenAdj.CardinalDirections)
                {
                    char next;
                    if (plan.TryGetValue(c + d - map.Center, out next) && next == 'D') return false;
                }
            }
            return true;
        }

        Thing Put(ThingDef def, int x, int z, ThingDef stuff = null, Rot4? rot = null, bool corridor = false)
        {
            Rot4 r = rot ?? Rot4.North;
            IntVec3 cell = Yer.At(map, x, z);
            if (def == null || !Free(def, cell, r, corridor)) return null;
            Thing t = Spawn(Make(def, stuff), cell, r);
            t?.TryGetComp<CompRefuelable>()?.Refuel(999f);
            return t;
        }

        Thing Put(string def, int x, int z, ThingDef stuff = null, Rot4? rot = null) =>
            Put(Def(def), x, z, stuff, rot);

        void Art(string size, int x, int z, bool corridor = false)
        {
            Thing t = Put(Def(size), x, z, artStuff, null, corridor);
            t?.TryGetComp<CompQuality>()?.SetQuality(
                (QualityCategory)Rand.RangeInclusive((int)QualityCategory.Good, (int)QualityCategory.Masterwork),
                ArtGenerationContext.Outsider);
        }

        void Lamp(int x, int z) => Put(ThingDefOf.TorchLamp, x, z, null, null, true);

        void Stack(string name, int x, int z, int count)
        {
            Thing t = Put(Def(name), x, z);
            if (t != null) t.stackCount = count < t.def.stackLimit ? count : t.def.stackLimit;
        }

        void TableSet(int x, int z)
        {
            ThingDef wood = ThingDefOf.WoodLog;
            Put(ThingDefOf.Table2x2c, x, z, wood);
            Put(ThingDefOf.DiningChair, x, z - 1, wood, Rot4.North);
            Put(ThingDefOf.DiningChair, x + 1, z + 2, wood, Rot4.South);
            Put(ThingDefOf.DiningChair, x - 1, z + 1, wood, Rot4.East);
            Put(ThingDefOf.DiningChair, x + 2, z, wood, Rot4.West);
        }

        void Atrium()
        {
            for (int x = -1; x <= 1; x++)
                for (int z = -16; z <= 12; z++)
                    map.terrainGrid.SetTerrain(Yer.At(map, x, z), carpet);
            Put("Lectern", 0, 11, ThingDefOf.WoodLog, Rot4.South);
            foreach (int s in new[] { -1, 1 })
            {
                Put(ThingDefOf.Column, 4 * s, 13, wallStuff);
                Put(ThingDefOf.Column, 10 * s, 9, wallStuff);
                Put(ThingDefOf.Column, 12 * s, -4, wallStuff);
                Put(ThingDefOf.Column, 6 * s, -12, wallStuff);
                foreach (int z in new[] { -2, 0, 2, 4, 6 })
                    foreach (int x in new[] { 3, 5, 7 })
                        Put(ThingDefOf.DiningChair, x * s, z, ThingDefOf.WoodLog, Rot4.North);
                Art("SculptureGrand", 11 * s, -9);
                Art("SculptureGrand", 8 * s, 12);
                Art("SculptureLarge", 13 * s, 3);
                Lamp(14 * s, -2);
                Lamp(12 * s, 8);
                Lamp(4 * s, -15);
                Lamp(2 * s, 14);
            }
        }

        void LobbyAndVip()
        {
            foreach (int s in new[] { -1, 1 })
            {
                Art("SculptureLarge", 6 * s, -32);
                Put("Table1x2c", 6 * s, -25, ThingDefOf.WoodLog);
                Put("Armchair", 5 * s, -25);
                Lamp(8 * s, -30);
                Lamp(4 * s, -23);

                Put("Armchair", 4 * s, 34, null, s < 0 ? Rot4.East : Rot4.West);
                Put("Armchair", 4 * s, 37, null, s < 0 ? Rot4.East : Rot4.West);
                Art("SculptureLarge", 6 * s, 38);
                Art("SculptureSmall", 8 * s, 34);
                Lamp(7 * s, 30);
                Lamp(3 * s, 41);
            }
            Put(ThingDefOf.Throne, 0, 40, null, Rot4.South);
            Put("Table2x2c", -1, 34, ThingDefOf.WoodLog);
            for (int x = -6; x <= -4; x++) Stack("MealSurvivalPack", x, 29, 10);
            for (int x = 4; x <= 6; x++) Stack("MedicineIndustrial", x, 29, 10);
        }

        void Corridors()
        {
            foreach (int s in new[] { -1, 1 })
            {
                foreach (int x in new[] { 12, 22, 31 })
                {
                    Lamp(x * s, -26);
                    Art("SculptureSmall", (x - 3) * s, -30, true);
                }
                Lamp(34 * s, -34);
                Lamp(38 * s, -23);
                Lamp(23 * s, 2);
                Lamp(32 * s, 16);
                Art("SculptureSmall", 23 * s, -2, true);
                Lamp(2 * s, 24);
            }
        }

        void Restaurant()
        {
            foreach (int dx in new[] { -8, -3, 4 })
                foreach (int z in new[] { -10, -5, 3, 8 })
                    TableSet(36 + dx, z);

            foreach (int dx in new[] { -6, 4 })
                foreach (int z in new[] { -8, 6 })
                {
                    Put("Table2x4c", -36 + dx, z, ThingDefOf.WoodLog);
                    for (int i = -1; i <= 2; i++)
                    {
                        Put(ThingDefOf.DiningChair, -36 + dx - 1, z + i, ThingDefOf.WoodLog, Rot4.East);
                        Put(ThingDefOf.DiningChair, -36 + dx + 2, z + i, ThingDefOf.WoodLog, Rot4.West);
                    }
                }
            Art("SculptureGrand", -36, 0);

            // Mutfak ve bar
            foreach (int x in new[] { 30, 34, 38 }) Put("ElectricStove", x, 36);
            for (int x = 29; x <= 39; x += 2)
            {
                Stack("MealFine", x, 27, 10);
                Stack("MealFine", x, 25, 10);
            }
            Lamp(27, 31);
            Lamp(41, 31);
            Put("BilliardsTable", -35, 30, ThingDefOf.WoodLog);
            foreach (int z in new[] { 25, 35 })
                for (int x = -40; x <= -28; x += 3) Put("Armchair", x, z, null, z < 30 ? Rot4.North : Rot4.South);
            Lamp(-41, 30);
            Lamp(-27, 30);
        }

        void Museum()
        {
            foreach (int s in new[] { -1, 1 })
            {
                Art("SculptureGrand", 36 * s, 0);
                foreach (int z in new[] { -10, -5, 4, 9 })
                {
                    Art("SculptureLarge", 36 * s - 8, z);
                    Art("SculptureLarge", 36 * s + 7, z);
                }
                foreach (int dx in new[] { -4, 4 })
                    foreach (int z in new[] { -9, -4, 4, 9 })
                        Put(ThingDefOf.Column, 36 * s + dx, z, wallStuff);
                for (int x = 28; x <= 40; x += 4)
                    for (int z = 25; z <= 35; z += 5)
                        Art(z == 30 ? "SculptureLarge" : "SculptureSmall", x * s, z);
                Lamp(36 * s - 10, 2);
                Lamp(36 * s + 10, 2);
                Lamp(36 * s, 12);
                Lamp(41 * s, 30);
            }
        }

        void Hotel()
        {
            ThingDef wood = ThingDefOf.WoodLog;
            foreach (int s in new[] { -1, 1 })
            {
                int cx = 36 * s;
                foreach (int dx in new[] { -8, 7 })
                    foreach (int zs in new[] { -1, 1 })
                    {
                        Put(ThingDefOf.RoyalBed, cx + dx, 9 * zs, wood);
                        Put("Dresser", cx + dx - 1, 6 * zs, wood);
                        Put("EndTable", cx + dx + 2, 9 * zs, wood);
                        Lamp(cx + dx + 2, 6 * zs);
                    }
                Put("Armchair", cx - 3, 8, null, Rot4.East);
                Put("Armchair", cx + 3, -8, null, Rot4.West);
                Lamp(cx - 10, 0);
                Lamp(cx + 10, 0);
                Art("SculptureSmall", cx - 4, 3);
                Art("SculptureSmall", cx + 4, -3);
            }

            // Salon ve revir
            Put("BilliardsTable", 34, 30, wood);
            for (int x = 29; x <= 39; x += 3) Put("Armchair", x, 36, null, Rot4.South);
            Lamp(27, 31);
            Lamp(41, 31);
            foreach (int x in new[] { -39, -36, -32, -29 }) Put("HospitalBed", x, 34);
            for (int x = -37; x <= -31; x++) Stack("MedicineIndustrial", x, 25, 5);
            Lamp(-41, 29);
            Lamp(-27, 29);
        }
    }
}
