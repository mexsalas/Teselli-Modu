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

        public static IntVec3 PlayerPad(Map m) => At(m, 0, -17);
        public static IntVec3 GuestPad(Map m, int i) =>
            i == 0 ? At(m, -15, -17) : i == 1 ? At(m, 15, -17) : At(m, 0, -28);
        public static IntVec3 RaidPad(Map m, int i) =>
            i == 0 ? At(m, -20, -28) : i == 1 ? At(m, 20, -28) : At(m, -28, -6);
        public static IntVec3 RescuePad(Map m) => At(m, 28, -6);
        public static IntVec3 Hall(Map m) => At(m, 0, 4);
        public static IntVec3 Audience(Map m) => At(m, 0, 8);
        public static IntVec3 Lectern(Map m) => At(m, 0, 15);
        public static IntVec3 Speaker(Map m) => At(m, 0, 16);
        public static IntVec3 SafeRoom(Map m) => At(m, 0, 24);
    }

    public class GenStep_Station : GenStep
    {
        public override int SeedPart => 918273;

        public override void Generate(Map map, GenStepParams parms)
        {
            int theme = (map.Parent as WorldObject_Station)?.theme ?? 0;

            foreach (IntVec3 c in map.AllCells)
                map.terrainGrid.SetTerrain(c, TerrainDefOf.Space);
            Floor(map, -34, -34, 34, 30, TerrainDefOf.OrbitalPlatform);
            Floor(map, -18, -6, 18, 20, TerrainDefOf.MetalTile);
            Floor(map, -8, 20, 8, 27, TerrainDefOf.MetalTile);

            Walls(map, -18, -6, 18, 20);
            Walls(map, -8, 20, 8, 27);
            foreach (int x in new[] { -9, 0, 9 }) Door(map, x, -6);
            Door(map, -18, 4);
            Door(map, 18, 4);
            Door(map, 0, 20);

            ThingDef lamp = ThingDefOf.TorchLamp;
            foreach (int x in new[] { -16, -3, 3, 16 })
                foreach (int z in new[] { -4, 7, 18 })
                    Fuel(Place(map, lamp, x, z, null));
            Fuel(Place(map, lamp, -6, 25, null));
            Fuel(Place(map, lamp, 6, 25, null));

            Place(map, DefDatabase<ThingDef>.GetNamedSilentFail("Lectern"), 0, 15, ThingDefOf.WoodLog, Rot4.South);
            Place(map, ThingDefOf.Column, -5, 15, Marble);
            Place(map, ThingDefOf.Column, 5, 15, Marble);

            // Konuklara yemek ve tibbi malzeme
            Stack(map, ThingDefOf.MealSurvivalPack, -5, 22, 10);
            Stack(map, ThingDefOf.MealSurvivalPack, -4, 22, 10);
            Stack(map, ThingDefOf.MedicineIndustrial, 4, 22, 15);

            if (theme == 0) Restaurant(map);
            else if (theme == 1) Museum(map);
            else Hotel(map);

            MapGenerator.PlayerStartSpot = Yer.PlayerPad(map);
        }

        static ThingDef Marble => DefDatabase<ThingDef>.GetNamedSilentFail("BlocksMarble");

        static void Restaurant(Map map)
        {
            foreach (int x in new[] { -13, -7, 6, 12 })
                foreach (int z in new[] { 0, 6 })
                    Table(map, x, z);
            foreach (int x in new[] { -15, -14, -13, 13, 14, 15 })
                Stack(map, ThingDefOf.MealFine, x, 13, 10);
        }

        static void Museum(Map map)
        {
            ThingDef large = DefDatabase<ThingDef>.GetNamedSilentFail("SculptureLarge");
            ThingDef gold = DefDatabase<ThingDef>.GetNamedSilentFail("Gold");
            int i = 0;
            foreach (int x in new[] { -13, -7, 7, 13 })
                foreach (int z in new[] { 0, 7 })
                {
                    Thing art = Make(large, i++ % 3 == 0 ? gold : Marble);
                    if (art == null) continue;
                    art.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Excellent, ArtGenerationContext.Outsider);
                    GenSpawn.Spawn(art, Yer.At(map, x, z), map);
                    Place(map, ThingDefOf.Column, x - 2, z, Marble);
                }
        }

        static void Hotel(Map map)
        {
            foreach (int z in new[] { -2, 8 })
                foreach (int x in new[] { -15, -11, 11, 15 })
                    Place(map, ThingDefOf.RoyalBed, x, z, ThingDefOf.WoodLog, Rot4.North);
            Table(map, -6, 2);
            Table(map, 5, 2);
        }

        static void Table(Map map, int x, int z)
        {
            Place(map, ThingDefOf.Table2x2c, x, z, ThingDefOf.WoodLog);
            Place(map, ThingDefOf.DiningChair, x, z - 1, ThingDefOf.WoodLog, Rot4.North);
            Place(map, ThingDefOf.DiningChair, x + 1, z + 2, ThingDefOf.WoodLog, Rot4.South);
            Place(map, ThingDefOf.DiningChair, x - 1, z + 1, ThingDefOf.WoodLog, Rot4.East);
            Place(map, ThingDefOf.DiningChair, x + 2, z, ThingDefOf.WoodLog, Rot4.West);
        }

        static void Floor(Map map, int x1, int z1, int x2, int z2, TerrainDef terrain)
        {
            for (int x = x1; x <= x2; x++)
                for (int z = z1; z <= z2; z++)
                    map.terrainGrid.SetTerrain(Yer.At(map, x, z), terrain);
        }

        static void Walls(Map map, int x1, int z1, int x2, int z2)
        {
            for (int x = x1; x <= x2; x++)
            {
                Place(map, ThingDefOf.Wall, x, z1, Marble);
                Place(map, ThingDefOf.Wall, x, z2, Marble);
            }
            for (int z = z1 + 1; z < z2; z++)
            {
                Place(map, ThingDefOf.Wall, x1, z, Marble);
                Place(map, ThingDefOf.Wall, x2, z, Marble);
            }
        }

        static void Door(Map map, int x, int z)
        {
            Place(map, ThingDefOf.Door, x, z, ThingDefOf.Steel);
        }

        static Thing Make(ThingDef def, ThingDef stuff)
        {
            if (def == null) return null;
            return ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff ?? GenStuff.DefaultStuffFor(def) : null);
        }

        static Thing Place(Map map, ThingDef def, int x, int z, ThingDef stuff, Rot4? rot = null)
        {
            Thing t = Make(def, stuff);
            if (t == null) return null;
            if (def.CanHaveFaction && Util.Empire != null) t.SetFactionDirect(Util.Empire);
            return GenSpawn.Spawn(t, Yer.At(map, x, z), map, rot ?? Rot4.North);
        }

        static void Stack(Map map, ThingDef def, int x, int z, int count)
        {
            Thing t = Make(def, null);
            if (t == null) return;
            t.stackCount = count < def.stackLimit ? count : def.stackLimit;
            GenSpawn.Spawn(t, Yer.At(map, x, z), map);
        }

        static void Fuel(Thing t)
        {
            t?.TryGetComp<CompRefuelable>()?.Refuel(999f);
        }
    }
}
