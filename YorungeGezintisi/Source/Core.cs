using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.Grammar;

namespace YorungeGezintisi
{
    public static class Ayar
    {
        public const int Hour = 2500;
        public const int Day = 60000;
        public const float AttackChance = 0.5f;
        public const float ApologyChance = 0.6f;
        public const int SuccessGoodwill = 12;
        public const int DeclineGoodwill = -8;
    }

    public static class Util
    {
        public static Faction Empire => Find.FactionManager.FirstFactionOfDef(FactionDefOf.Empire);

        public static BiomeDef StationBiome => DefDatabase<BiomeDef>.GetNamedSilentFail("YG_StationBiome");

        public static bool HasTitle(Pawn p, Faction empire, string minTitle)
        {
            RoyalTitleDef min = DefDatabase<RoyalTitleDef>.GetNamedSilentFail(minTitle);
            RoyalTitleDef current = p.royalty?.GetCurrentTitle(empire);
            return min != null && current != null && current.seniority >= min.seniority;
        }

        public static bool IsVacGear(ThingDef d) =>
            d == ThingDefOf.Apparel_Vacsuit || d == ThingDefOf.Apparel_VacsuitHelmet;

        public static void Goodwill(Faction f, int amount)
        {
            if (f != null && amount != 0) f.TryAffectGoodwillWith(Faction.OfPlayer, amount);
        }

        public static Pawn MakePawn(PawnKindDef kind, Faction faction) =>
            PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false));

        public static PawnKindDef Kind(string defName, PawnKindDef fallback) =>
            DefDatabase<PawnKindDef>.GetNamedSilentFail(defName) ?? fallback;

        // Yol boyunca yemek ve tibbi bakim
        public static void CareFor(Pawn p)
        {
            if (p.needs?.food != null) p.needs.food.CurLevel = p.needs.food.MaxLevel;
            if (p.needs?.rest != null) p.needs.rest.CurLevel = p.needs.rest.MaxLevel;
            foreach (Hediff h in p.health.hediffSet.hediffs.Where(x => x.TendableNow()).ToList())
                h.Tended(0.7f, 0.7f);
        }
    }

    [StaticConstructorOnStartup]
    public static class Startup
    {
        static Startup()
        {
            new Harmony("mexsa.yorunge").PatchAll();
            Log.Message("[Yorunge Gezintisi] yuklendi.");
        }
    }

    [HarmonyPatch(typeof(CompShuttle), nameof(CompShuttle.IsAllowed))]
    static class ShuttleAllowPatch
    {
        static void Postfix(CompShuttle __instance, Thing t, ref bool __result)
        {
            ShipJob_Excursion job = __instance.shipParent?.curJob as ShipJob_Excursion;
            if (job != null && job.mode != ShuttleMode.Vacsuit) __result = job.Allows(t);
        }
    }

    [HarmonyPatch(typeof(Map), nameof(Map.Biome), MethodType.Getter)]
    static class StationBiomePatch
    {
        static void Postfix(Map __instance, ref BiomeDef __result)
        {
            if (__instance.info != null && __instance.info.parent is WorldObject_Station)
                __result = Util.StationBiome ?? __result;
        }
    }

    public enum ShuttleMode { ToStation, ToHome, Vacsuit }

    // Mekigin bekleme isi: kendi "Firlat" / "Eve don" dugmesini gosterir
    public class ShipJob_Excursion : ShipJob_Wait
    {
        public ShuttleMode mode;
        public Quest quest;

        protected override bool ShouldEnd => false;

        public bool Allows(Thing t)
        {
            Pawn p = t as Pawn;
            if (p == null) return true;
            if (mode == ShuttleMode.ToHome) return p.Faction == Faction.OfPlayer;
            QuestPart_Excursion part = Part;
            return part != null && (p == part.noble
                || (p.IsColonist && !p.IsSlave && Util.HasTitle(p, part.empire, "Knight")));
        }

        QuestPart_Excursion Part => quest?.PartsListForReading.OfType<QuestPart_Excursion>().FirstOrDefault();

        public override IEnumerable<Gizmo> GetJobGizmos()
        {
            if (mode == ShuttleMode.Vacsuit) yield break;
            string label = (mode == ShuttleMode.ToStation ? "YG_Launch" : "YG_GoHome").Translate();
            string desc = (mode == ShuttleMode.ToStation ? "YG_LaunchDesc" : "YG_GoHomeDesc").Translate();
            yield return new Command_Action
            {
                defaultLabel = label,
                defaultDesc = desc,
                icon = SendCommandTex,
                action = () => Part?.TryLaunch(this)
            };
        }

        protected override void SendAway() { }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref mode, "ygMode");
            Scribe_References.Look(ref quest, "ygQuest");
        }
    }

    public class QuestNode_Excursion : QuestNode
    {
        static bool TryFindNoble(Faction empire, out Pawn noble) =>
            Find.Maps.Where(m => m.IsPlayerHome)
                .SelectMany(m => m.mapPawns.FreeColonistsSpawned)
                .Where(p => !p.Downed && !p.IsQuestLodger() && Util.HasTitle(p, empire, "Praetor"))
                .TryRandomElement(out noble);

        protected override bool TestRunInt(Slate slate)
        {
            if (!ModsConfig.RoyaltyActive || !ModsConfig.OdysseyActive) return false;
            Faction empire = Util.Empire;
            if (empire == null || empire.HostileTo(Faction.OfPlayer)) return false;
            if (Find.QuestManager.QuestsListForReading.Any(q => q.root?.defName == "YG_OrbitalExcursion"
                    && (q.State == QuestState.NotYetAccepted || q.State == QuestState.Ongoing)))
                return false;
            Pawn noble;
            return TryFindNoble(empire, out noble);
        }

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Faction empire = Util.Empire;
            Pawn noble;
            if (!TryFindNoble(empire, out noble)) return;

            Pawn host = Util.MakePawn(Util.Kind("Empire_Royal_Count", PawnKindDefOf.Empire_Royal_NobleWimp), empire);
            Find.WorldPawns.PassToWorld(host, PawnDiscardDecideMode.KeepForever);

            int theme = Rand.Range(0, 3);
            quest.AddPart(new QuestPart_Excursion
            {
                inSignalEnable = quest.InitiateSignal,
                noble = noble,
                host = host,
                empire = empire,
                homeParent = noble.Map.Parent,
                theme = theme
            });

            string venue = ("YG_Venue" + theme).Translate();
            string text = "YG_Invite".Translate(host.Name.ToStringFull, noble.Name.ToStringShort, venue);
            QuestGen.AddQuestDescriptionRules(new List<Rule> { new Rule_String("davetMetni", text) });
        }
    }

    // Olay yasandiysa birkac gun sonra gelen ozur hediyesi
    public class ApologyComponent : GameComponent
    {
        List<int> ticks = new List<int>();
        List<string> hosts = new List<string>();

        public ApologyComponent(Game game) { }

        public void Schedule(string hostName)
        {
            ticks.Add(Find.TickManager.TicksGame + Rand.Range(2 * Ayar.Day, 5 * Ayar.Day));
            hosts.Add(hostName);
        }

        public override void GameComponentTick()
        {
            if (Find.TickManager.TicksGame % 250 != 0) return;
            for (int i = ticks.Count - 1; i >= 0; i--)
            {
                if (Find.TickManager.TicksGame < ticks[i]) continue;
                Map map = Find.AnyPlayerHomeMap;
                if (map == null) continue;
                Deliver(map, hosts[i]);
                ticks.RemoveAt(i);
                hosts.RemoveAt(i);
            }
        }

        static void Deliver(Map map, string host)
        {
            List<Thing> things = new List<Thing>();
            switch (Rand.Range(0, 4))
            {
                case 0:
                    Add(things, ThingDefOf.Silver, Rand.Range(600, 1000));
                    break;
                case 1:
                    Add(things, ThingDefOf.MedicineUltratech, Rand.Range(5, 10));
                    break;
                case 2:
                    Add(things, ThingDefOf.MealFine, 20);
                    Add(things, ThingDefOf.MedicineIndustrial, 20);
                    break;
                default:
                    Add(things, DefDatabase<ThingDef>.GetNamedSilentFail("Gold"), Rand.Range(40, 70));
                    break;
            }
            IntVec3 spot = DropCellFinder.TradeDropSpot(map);
            DropPodUtility.DropThingsNear(spot, map, things, canRoofPunch: false);
            string title = "YG_ApologyTitle".Translate();
            string text = "YG_Apology".Translate(host);
            Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.PositiveEvent, new TargetInfo(spot, map));
        }

        static void Add(List<Thing> list, ThingDef def, int count)
        {
            if (def == null) return;
            while (count > 0)
            {
                Thing t = ThingMaker.MakeThing(def);
                t.stackCount = Mathf.Min(count, def.stackLimit);
                count -= t.stackCount;
                list.Add(t);
            }
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref ticks, "ygTicks", LookMode.Value);
            Scribe_Collections.Look(ref hosts, "ygHosts", LookMode.Value);
            if (ticks == null) ticks = new List<int>();
            if (hosts == null) hosts = new List<string>();
        }
    }
}
