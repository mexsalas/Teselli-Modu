using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace YorungeGezintisi
{
    public enum Stage { Boarding, Party, Attack, Leaving, Vacsuit }

    public class QuestPart_Excursion : QuestPartActivable
    {
        public Pawn noble, host;
        public Faction empire;
        public MapParent homeParent;
        public int theme;

        WorldObject_Station station;
        TransportShip homeShip, stationShip;
        List<TransportShip> guestShips = new List<TransportShip>();
        List<TransportShip> assignedShips = new List<TransportShip>();
        List<Pawn> travellers = new List<Pawn>();
        List<Pawn> guests = new List<Pawn>();
        List<Pawn> guards = new List<Pawn>();
        List<Pawn> pirates = new List<Pawn>();
        Stage stage;
        bool populated, arrived, speechStarted, speechDone, attacked, shuttleExpired;
        int nextCheck, boardingDeadline, speechTick, speechEnd, nextLine,
            attackTick, rescueTick, guestDeadline, vacsuitDeadline, giftGoodwill;
        int dropTick, boardTick, boardEarliest, nextStrike;
        bool boardingOpen;
        List<Pawn> strikers = new List<Pawn>();
        List<Pawn> medics = new List<Pawn>();
        List<Pawn> keepers = new List<Pawn>();
        List<TransportShip> pirateShips = new List<TransportShip>();
        Faction raiderFaction;
        bool assaulting, hostagesTaken, captureStarted, captureDone, nobleTaken, hostTaken;
        int rallyTick, nextHunt, captureDeadline;

        static int Now => Find.TickManager.TicksGame;

        Map StationMap => station != null && !station.Destroyed && station.HasMap ? station.Map : null;

        Map HomeMap => homeParent != null && homeParent.HasMap ? homeParent.Map : Find.AnyPlayerHomeMap;

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                if (station != null && !station.Destroyed) yield return station;
                if (noble != null) yield return noble;
            }
        }

        public override IEnumerable<Faction> InvolvedFactions
        {
            get { if (empire != null) yield return empire; }
        }

        public override bool QuestPartReserves(Pawn p) => p == host;

        public override bool QuestPartReserves(TransportShip ship) => ship == homeShip || ship == stationShip;

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            Map home = HomeMap;
            if (home == null || !CreateStation())
            {
                Log.Error("[Yorunge Gezintisi] Istasyon olusturulamadi.");
                quest.End(QuestEndOutcome.InvalidPreAcceptance);
                return;
            }

            List<Thing> gear = new List<Thing>
            {
                MakeGear(ThingDefOf.Apparel_Vacsuit),
                MakeGear(ThingDefOf.Apparel_VacsuitHelmet)
            };
            homeShip = MakeShip(empire, gear);
            Arrive(homeShip, home, DropCellFinder.GetBestShuttleLandingSpot(home, empire));
            Unload(homeShip);
            Wait(homeShip, ShuttleMode.ToStation);
            homeShip.Start();

            boardingDeadline = Now + Ayar.Day;
            stage = Stage.Boarding;
            string msg = "YG_ShuttleArrived".Translate(noble.LabelShort);
            Messages.Message(msg, noble, MessageTypeDefOf.PositiveEvent);
        }

        static Thing MakeGear(ThingDef def)
        {
            Thing t = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
            t.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Good, ArtGenerationContext.Outsider);
            return t;
        }

        bool CreateStation()
        {
            PlanetLayer orbit = Find.WorldGrid.Orbit;
            if (orbit == null) return false;
            PlanetTile tile;
            if (!TileFinder.TryFindNewSiteTile(out tile, 1, 10, canBeSpace: true, layer: orbit)
                && !TileFinder.TryFindTileWithDistance(orbit.GetClosestTile_NewTemp(HomeMap.Tile), 1, 10, out tile,
                    t => !Find.WorldObjects.AnyWorldObjectAt(t)))
                return false;

            station = (WorldObject_Station)WorldObjectMaker.MakeWorldObject(
                DefDatabase<WorldObjectDef>.GetNamed("YG_OrbitalStation"));
            station.theme = theme;
            station.Tile = tile;
            station.SetFaction(empire);
            string venue = ("YG_Venue" + theme).Translate();
            station.Name = venue.CapitalizeFirst();
            station.doorsAlwaysOpenForPlayerPawns = true;
            Find.WorldObjects.Add(station);
            return true;
        }

        // ---- Mekik yardimcilari ----

        static TransportShip MakeShip(Faction faction, List<Thing> contents)
        {
            Thing shuttle = ThingMaker.MakeThing(ThingDefOf.Shuttle);
            if (faction != null) shuttle.SetFaction(faction);
            return TransportShipMaker.MakeTransportShip(TransportShipDefOf.Ship_Shuttle, contents, shuttle);
        }

        static void Arrive(TransportShip ship, Map map, IntVec3 cell)
        {
            ShipJob_Arrive job = (ShipJob_Arrive)ShipJobMaker.MakeShipJob(ShipJobDefOf.Arrive);
            job.mapParent = map.Parent;
            job.cell = cell;
            job.factionForArrival = ship.shipThing.Faction;
            ship.AddJob(job);
        }

        static void Unload(TransportShip ship)
        {
            ShipJob_Unload job = (ShipJob_Unload)ShipJobMaker.MakeShipJob(ShipJobDefOf.Unload);
            job.dropMode = TransportShipDropMode.All;
            job.unforbidAll = true;
            ship.AddJob(job);
        }

        void Wait(TransportShip ship, ShuttleMode mode)
        {
            ShipJob_Excursion job = (ShipJob_Excursion)ShipJobMaker.MakeShipJob(
                DefDatabase<ShipJobDef>.GetNamed("YG_ExcursionWait"));
            job.mode = mode;
            job.quest = quest;
            job.showGizmos = true;
            ship.AddJob(job);

            CompShuttle comp = ship.ShuttleComp;
            comp.acceptColonists = true;
            if (mode == ShuttleMode.Vacsuit)
            {
                comp.permitShuttle = false;
                comp.requiredItems = new List<ThingDefCount>
                {
                    new ThingDefCount(ThingDefOf.Apparel_Vacsuit, 1),
                    new ThingDefCount(ThingDefOf.Apparel_VacsuitHelmet, 1)
                };
            }
            else comp.permitShuttle = true;
        }

        static void SendAway(TransportShip ship, bool ejectItems = false)
        {
            if (ship == null || ship.Disposed || !ship.ShipExistsAndIsSpawned) return;
            ThingOwner inner = ship.TransporterComp.innerContainer;
            foreach (Thing t in inner.ToList())
            {
                Pawn p = t as Pawn;
                if (p != null ? p.Faction != Faction.OfPlayer : !ejectItems) continue;
                Thing dropped;
                inner.TryDrop(t, ship.shipThing.Position, ship.shipThing.Map, ThingPlaceMode.Near, out dropped);
            }
            ship.ForceJob(ShipJobDefOf.FlyAway);
        }

        // ---- Dugmeler ----

        public void TryLaunch(ShipJob_Excursion job)
        {
            TransportShip ship = job.transportShip;
            List<Pawn> pawns = ship.TransporterComp.innerContainer.OfType<Pawn>().ToList();

            if (job.mode == ShuttleMode.ToStation)
            {
                if (!pawns.Contains(noble))
                {
                    Reject("YG_NeedNoble".Translate(noble.LabelShort));
                    return;
                }
                if (pawns.Count > 2 || pawns.Any(p => !job.Allows(p)))
                {
                    Reject("YG_BadPassenger".Translate());
                    return;
                }
                LongEventHandler.QueueLongEvent(() => DepartToStation(ship), "YG_Travelling", false, null);
            }
            else
            {
                if (pawns.Count == 0)
                {
                    Reject("YG_NoPassenger".Translate());
                    return;
                }
                Pawn left = travellers.FirstOrDefault(p => !p.Dead && p.MapHeld == StationMap
                    && !pawns.Contains(p));
                if (left != null)
                {
                    Reject("YG_LeftBehind".Translate(left.LabelShort));
                    return;
                }
                List<Thing> cargo = ship.TransporterComp.innerContainer.ToList();
                foreach (Thing t in cargo) ship.TransporterComp.innerContainer.Remove(t);
                SendAway(ship);
                GoHome(cargo);
            }
        }

        static void Reject(string text)
        {
            Messages.Message(text, MessageTypeDefOf.RejectInput, false);
        }

        void DepartToStation(TransportShip ship)
        {
            // Once harita uretilir: hata olursa yolcular evdeki mekikte guvende kalir
            Map map = GetOrGenerateMapUtility.GetOrGenerateMap(station.Tile, station.def.overrideMapSize.Value, station.def);
            if (map == null) return;
            if (!populated) Populate(map);

            ThingOwner inner = ship.TransporterComp.innerContainer;
            List<Thing> cargo = new List<Thing>();
            float giftValue = 0f;
            foreach (Thing t in inner.ToList())
            {
                inner.Remove(t);
                if (t is Pawn || Util.IsVacGear(t.def)) cargo.Add(t);
                else
                {
                    giftValue += t.MarketValue * t.stackCount;
                    t.Destroy();
                }
            }
            foreach (Pawn p in cargo.OfType<Pawn>())
            {
                Util.CareFor(p);
                travellers.Add(p);
            }

            TransportShip trip = MakeShip(empire, cargo);
            Arrive(trip, map, Yer.PlayerPad(map));
            Unload(trip);
            trip.AddJob(ShipJobDefOf.FlyAway);
            trip.Start();
            SendAway(ship);
            homeShip = null;
            stage = Stage.Party;

            giftGoodwill = Mathf.Min(20, (int)(giftValue / 100f));
            if (giftGoodwill > 0)
            {
                Util.Goodwill(empire, giftGoodwill);
                string msg = "YG_Gifts".Translate(giftGoodwill);
                Messages.Message(msg, MessageTypeDefOf.PositiveEvent);
            }
            CameraJumper.TryJump(Yer.PlayerPad(map), map);
        }

        // ---- Istasyon ----

        void Populate(Map map)
        {
            populated = true;
            speechTick = Now + 5 * Ayar.Hour;
            attackTick = Rand.Chance(Ayar.AttackChance) && PirateFaction() != null
                ? Now + Rand.Range(3 * Ayar.Hour, 6 * Ayar.Hour) : -1;

            if (host != null && !host.Dead && !host.Spawned)
            {
                if (Find.WorldPawns.Contains(host)) Find.WorldPawns.RemovePawn(host);
                GenSpawn.Spawn(host, Yer.Speaker(map), map);
                guests.Add(host);
            }

            string[] nobleKinds = { "Empire_Royal_NobleWimp", "Empire_Royal_Yeoman", "Empire_Royal_Knight",
                "Empire_Royal_Praetor", "Empire_Royal_Baron" };
            IntVec3[] rooms = { Yer.Hall(map), Yer.East(map), Yer.West(map), Yer.Lobby(map), Yer.SafeRoom(map) };
            List<Pawn>[] inRoom = { new List<Pawn>(), new List<Pawn>(), new List<Pawn>(), new List<Pawn>(), new List<Pawn>() };
            if (host != null && host.Spawned) inRoom[0].Add(host);

            for (int i = 0; i < 11; i++)
            {
                Pawn p = SpawnNear(Util.MakePawn(
                    Util.Kind(nobleKinds.RandomElement(), PawnKindDefOf.Empire_Royal_NobleWimp), empire),
                    rooms[i % 3], map);
                guests.Add(p);
                inRoom[i % 3].Add(p);
            }

            Faction outlander = Find.FactionManager.FirstFactionOfDef(FactionDefOf.OutlanderCivil);
            if (outlander != null && !outlander.HostileTo(Faction.OfPlayer) && !outlander.HostileTo(empire))
                for (int i = 0; i < 4; i++)
                {
                    Pawn p = SpawnNear(Util.MakePawn(
                        Util.Kind("Town_Councilman", PawnKindDefOf.Villager), outlander), rooms[3], map);
                    guests.Add(p);
                    inRoom[3].Add(p);
                }
            for (int r = 0; r < 4; r++) Gather(inRoom[r], rooms[r], 7f, 10f);

            // Muhafizlar: cogu Janissary, bir kismi Katafrak, cok azi Trooper
            int[] posts = { 0, 0, 0, 0, 1, 1, 1, 2, 2, 2, 3, 3, 4, 4 };
            List<Pawn>[] guardPost = { new List<Pawn>(), new List<Pawn>(), new List<Pawn>(), new List<Pawn>(), new List<Pawn>() };
            for (int i = 0; i < posts.Length; i++)
            {
                PawnKindDef kind = i % 14 == 13 ? PawnKindDefOf.Empire_Fighter_Trooper
                    : i % 3 == 2 ? PawnKindDefOf.Empire_Fighter_Cataphract : PawnKindDefOf.Empire_Fighter_Janissary;
                Pawn p = SpawnNear(Util.MakePawn(kind, empire), rooms[posts[i]], map);
                guards.Add(p);
                guardPost[posts[i]].Add(p);
            }
            for (int r = 0; r < 5; r++) Gather(guardPost[r], rooms[r], 8f, 25f);

            string title = "YG_ArrivedTitle".Translate();
            string text = "YG_Arrived".Translate(host.LabelShort);
            Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.PositiveEvent,
                new TargetInfo(Yer.Hall(map), map), empire);
        }

        static Pawn SpawnNear(Pawn p, IntVec3 center, Map map)
        {
            IntVec3 cell = CellFinder.RandomClosewalkCellNear(center, map, 10);
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        static void LeaveLord(Pawn p)
        {
            p.GetLord()?.Notify_PawnLost(p, PawnLostCondition.LeftVoluntarily);
        }

        // Verilen piyonlari (faction basina) bir noktada toplar
        static void Gather(List<Pawn> pawns, IntVec3 point, float wander, float defend)
        {
            List<Pawn> able = pawns.Where(p => p != null && p.Spawned && !p.Dead && !p.Downed
                && p.Faction != Faction.OfPlayer && !p.IsPrisoner).ToList();
            foreach (IGrouping<Faction, Pawn> group in able.GroupBy(p => p.Faction).ToList())
            {
                List<Pawn> list = group.ToList();
                foreach (Pawn p in list) LeaveLord(p);
                LordMaker.MakeNewLord(group.Key, new LordJob_DefendPoint(point, wander, defend, false, false),
                    list[0].Map, list);
            }
        }

        public override void QuestPartTick()
        {
            if (Now < nextCheck) return;
            nextCheck = Now + 60;

            if (empire == null || empire.HostileTo(Faction.OfPlayer))
            {
                quest.End(QuestEndOutcome.Fail);
                return;
            }

            if (stage == Stage.Vacsuit) TickVacsuit();
            else if (stage == Stage.Boarding) TickBoarding();
            else TickStation();
        }

        void TickBoarding()
        {
            if (noble == null || noble.Dead)
            {
                quest.End(QuestEndOutcome.Fail);
                return;
            }

            // Oyuncu kendi mekigiyle istasyona geldiyse
            Map map = StationMap;
            if (map != null && map.mapPawns.FreeColonistsSpawnedCount > 0)
            {
                if (!populated) Populate(map);
                SendAway(homeShip, true);
                homeShip = null;
                stage = Stage.Party;
                return;
            }

            if (!shuttleExpired && Now > boardingDeadline)
            {
                shuttleExpired = true;
                SendAway(homeShip, true);
                string msg = "YG_ShuttleGone".Translate();
                Messages.Message(msg, MessageTypeDefOf.NegativeEvent);
            }
            if (Now > boardingDeadline + 2 * Ayar.Day)
            {
                Util.Goodwill(empire, Ayar.DeclineGoodwill);
                quest.End(QuestEndOutcome.Fail);
            }
        }

        void TickStation()
        {
            Map map = StationMap;
            if (map == null)
            {
                quest.End(QuestEndOutcome.Fail);
                return;
            }

            foreach (Pawn p in map.mapPawns.FreeColonistsSpawned)
            {
                arrived = true;
                if (!travellers.Contains(p)) travellers.Add(p);
            }
            travellers.RemoveAll(p => p == null);

            if (arrived)
            {
                if (travellers.All(p => p.Dead))
                {
                    quest.End(QuestEndOutcome.Fail);
                    return;
                }
                // Kendi mekigiyle ayrildilar
                if (travellers.All(p => p.Dead || p.MapHeld != map))
                {
                    SendAway(stationShip);
                    Finish();
                    quest.End(noble.Dead || nobleTaken ? QuestEndOutcome.Fail : QuestEndOutcome.Success);
                    return;
                }
            }

            if (stage == Stage.Party) TickParty(map);
            else if (stage == Stage.Attack) TickAttack(map);
            else if (stage == Stage.Leaving) TickLeaving(map);

            if (attacked)
            {
                TickRaiders(map);
                TickReinforcements(map);
                TickStrikers(map);
                TickMedics(map);
                TickHostages(map);
                TickCapture(map);
            }
        }

        void TickParty(Map map)
        {
            if (attackTick > 0 && Now >= attackTick)
            {
                StartAttack(map);
                return;
            }

            if (!speechStarted && Now >= speechTick)
            {
                speechStarted = true;
                speechEnd = Now + Ayar.Hour;
                Gather(guests.Where(p => p != host).ToList(), Yer.Audience(map), 4f, 8f);
                if (host != null) Gather(new List<Pawn> { host }, Yer.Speaker(map), 0.5f, 3f);
                string title = "YG_SpeechTitle".Translate();
                string text = "YG_SpeechStart".Translate(host.LabelShort);
                Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.NeutralEvent,
                    new TargetInfo(Yer.Lectern(map), map), empire);
                JoinCeremony(map);
            }
            else if (speechStarted && !speechDone)
            {
                if (Now >= nextLine && host != null && host.Spawned && !host.Downed)
                {
                    nextLine = Now + 300;
                    string line = ("YG_Speech" + Rand.RangeInclusive(1, 4)).Translate();
                    MoteMaker.ThrowText(host.DrawPos + new Vector3(0f, 0f, 0.8f), map, line, 4f);
                }
                // Saldiri planlandiysa konusma bitse de parti surer
                if (Now >= speechEnd && attackTick <= 0)
                {
                    speechDone = true;
                    FinishCeremony(map);
                    BeginDeparture(map, "YG_DepartureTitle", "YG_Departure");
                }
            }
        }

        void JoinCeremony(Map map)
        {
            foreach (Pawn p in travellers.Where(x => x != null && x.Spawned && x.Map == map
                && !x.Downed && !x.Drafted && x.Awake()).ToList())
            {
                IntVec3 cell = CellFinder.RandomClosewalkCellNear(Yer.Audience(map), map, 3);
                p.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, cell), JobTag.Misc);
                p.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Wait, Ayar.Hour), JobTag.Misc, true);
            }
        }

        // Oyunun torenlerindeki gibi: once kalite hesaplanir, sonuc kaliteye gore secilir
        void FinishCeremony(Map map)
        {
            IntVec3 lectern = Yer.Lectern(map);
            int crowd = guests.Count(p => p != null && p != host && p.Spawned && p.Map == map
                && !p.Downed && p.Position.InHorDistOf(lectern, 22f));
            int social = host?.skills?.GetSkill(SkillDefOf.Social)?.Level ?? 0;

            float basic = 0.2f;
            float speaker = 0.3f * social / 20f;
            float audience = 0.25f * Mathf.Min(1f, crowd / 10f);
            float gifts = 0.2f * giftGoodwill / 20f;
            float stand = lectern.GetThingList(map).Any(t => t.def.defName == "Lectern") ? 0.05f : 0f;
            float quality = Mathf.Clamp01(basic + speaker + audience + gifts + stand);

            // 0 kotu, 1 siradan, 2 guzel, 3 destansi
            float[] weights =
            {
                Mathf.Max(0.02f, 0.35f - 0.4f * quality),
                Mathf.Max(0.05f, 0.55f - 0.45f * quality),
                0.15f + 0.5f * quality,
                Mathf.Max(0.02f, 0.6f * quality * quality)
            };
            int result = Enumerable.Range(0, 4).RandomElementByWeight(i => weights[i]);

            string[] thoughts = { "YG_CeremonyTerrible", "YG_CeremonyDull", "YG_CeremonyGood", "YG_CeremonyEpic" };
            ThoughtDef memory = DefDatabase<ThoughtDef>.GetNamedSilentFail(thoughts[result]);
            List<Pawn> attendees = travellers.Where(p => p != null && !p.Dead && !p.Downed && p.Spawned
                && p.Map == map && p.Awake() && p.Position.InHorDistOf(lectern, 22f)).ToList();
            if (memory != null)
                foreach (Pawn p in attendees) p.needs?.mood?.thoughts.memories.TryGainMemory(memory);

            string outcome = ("YG_Result" + result).Translate();
            string title = "YG_CeremonyTitle".Translate(outcome.CapitalizeFirst());
            string text = "YG_CeremonyText".Translate(Percent(quality), Percent(basic), Percent(speaker),
                Percent(audience), Percent(gifts), Percent(stand), outcome);
            string names = string.Join(", ", attendees.Select(p => p.LabelShort).ToArray());
            string who = attendees.Count > 0
                ? (string)"YG_Attendees".Translate(names)
                : (string)"YG_NoAttendees".Translate();
            LetterDef letter = result >= 2 ? LetterDefOf.PositiveEvent
                : result == 1 ? LetterDefOf.NeutralEvent : LetterDefOf.NegativeEvent;
            Find.LetterStack.ReceiveLetter(title, text + "\n\n" + who, letter,
                new TargetInfo(lectern, map), empire);
        }

        static int Percent(float f) => Mathf.RoundToInt(f * 100f);

        static Faction PirateFaction()
        {
            List<Faction> options = new List<Faction>();
            foreach (string name in new[] { "PirateYttakin", "PirateWaster" })
            {
                FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(name);
                Faction f = def == null ? null : Find.FactionManager.FirstFactionOfDef(def);
                if (f != null && !f.defeated) options.Add(f);
            }
            Faction result;
            return options.TryRandomElement(out result) ? result : null;
        }

        void StartAttack(Map map)
        {
            attackTick = -1;
            Faction faction = PirateFaction();
            if (faction == null) return;

            List<Pawn> raiders = PawnGroupMakerUtility.GeneratePawns(new PawnGroupMakerParms
            {
                groupKind = PawnGroupKindDefOf.Combat,
                faction = faction,
                points = Mathf.Clamp(quest.points * 3f, 4500f, 8000f),
                tile = map.Tile
            }).ToList();
            if (raiders.Count == 0) return;
            // Fraksiyonun en guclu savascilarindan ek bir vurucu ekip
            List<PawnKindDef> elite = faction.def.pawnGroupMakers
                .Where(g => g.kindDef == PawnGroupKindDefOf.Combat)
                .SelectMany(g => g.options).Select(o => o.kind).Distinct()
                .OrderByDescending(k => k.combatPower).Take(3).ToList();
            if (elite.Count > 0)
                for (int i = 0; i < 8; i++) raiders.Add(Util.MakePawn(elite.RandomElement(), faction));
            pirates.AddRange(raiders);

            for (int i = 0; i < 6; i++)
            {
                List<Thing> load = raiders.Where((p, n) => n % 6 == i).Cast<Thing>().ToList();
                if (load.Count == 0) continue;
                TransportShip ship = MakeShip(faction, load);
                Arrive(ship, map, Yer.RaidPad(map, i));
                Unload(ship);
                ship.AddJob(ShipJobDefOf.FlyAway);
                ship.Start();
            }

            attacked = true;
            raiderFaction = faction;
            rallyTick = Now + 1500;
            speechDone = true;
            stage = Stage.Attack;
            dropTick = Now + Rand.Range(Ayar.Hour * 3 / 4, Ayar.Hour * 3 / 2);
            rescueTick = Now + Rand.Range(3 * Ayar.Hour, 5 * Ayar.Hour);
            if (noble != null && !noble.Dead && noble.MapHeld == map)
            {
                ThoughtDef scared = DefDatabase<ThoughtDef>.GetNamedSilentFail("YG_Attacked");
                if (scared != null) noble.needs?.mood?.thoughts.memories.TryGainMemory(scared);
            }
            Gather(guests, Yer.SafeRoom(map), 5f, 7f);
            Gather(guards, Yer.Hall(map), 8f, 30f);

            string title = "YG_AttackTitle".Translate();
            string text = "YG_Attack".Translate();
            Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.ThreatBig,
                new TargetInfo(Yer.RaidPad(map, 0), map), faction);
        }

        // Korsanlar inince guvertede toplanir, sonra birlikte iceri saldirir
        void TickRaiders(Map map)
        {
            pirates.RemoveAll(p => p == null || p.Dead || p.Destroyed);
            if (captureStarted) return;
            if (!assaulting && Now >= rallyTick)
            {
                assaulting = true;
                foreach (Pawn p in pirates.Where(x => x.Spawned).ToList()) LeaveLord(p);
            }

            List<Pawn> idle = pirates.Where(p => Active(p, map) && !p.IsPrisoner
                && p.Faction != Faction.OfPlayer && p.GetLord() == null).ToList();
            if (idle.Count > 0)
            {
                if (!assaulting) Gather(idle, Yer.Rally(map), 5f, 14f);
                else
                {
                    Lord lord = map.lordManager.lords.FirstOrDefault(l => l.faction == idle[0].Faction
                        && l.LordJob is LordJob_AssaultColony);
                    if (lord != null)
                        foreach (Pawn p in idle) lord.AddPawn(p);
                    else
                        LordMaker.MakeNewLord(idle[0].Faction, new LordJob_AssaultColony(idle[0].Faction,
                            canKidnap: false, canTimeoutOrFlee: false, sappers: false, useAvoidGridSmart: false,
                            canSteal: false), map, idle);
                }
            }

            if (!assaulting || Now < nextHunt) return;
            nextHunt = Now + 300;
            List<Pawn> soldiers = Fighters().Concat(travellers.Where(t => t?.equipment?.Primary != null))
                .Where(p => Active(p, map)).ToList();
            if (soldiers.Count == 0) return;
            // Dortte ucu askerlere yuklenir, kalani oyunun normal saldiri davranisini surdurur
            foreach (Pawn raider in pirates.Where(p => p.thingIDNumber % 4 != 0 && Active(p, map)
                && !p.InMentalState && !keepers.Contains(p)).ToList())
            {
                Pawn current = raider.CurJob?.targetA.Thing as Pawn;
                if (current != null && (soldiers.Contains(current)
                    || Active(current, map) && current.Position.InHorDistOf(raider.Position, 6f))) continue;
                Charge(raider, soldiers, map);
            }
        }

        static void Charge(Pawn attacker, List<Pawn> targets, Map map)
        {
            Pawn target = targets.OrderBy(x => x.Position.DistanceToSquared(attacker.Position)).First();
            Verb verb = attacker.TryGetAttackVerb(target);
            Job job;
            if (verb == null || verb.IsMeleeAttack)
                job = JobMaker.MakeJob(JobDefOf.AttackMelee, target);
            else if (attacker.Position.InHorDistOf(target.Position, verb.verbProps.range)
                && GenSight.LineOfSight(attacker.Position, target.Position, map, true))
                job = JobMaker.MakeJob(JobDefOf.AttackStatic, target);
            else
                job = JobMaker.MakeJob(JobDefOf.Goto,
                    CellFinder.RandomClosewalkCellNear(target.Position, map, 5));
            job.expiryInterval = 400;
            job.canBashDoors = true;
            attacker.jobs.StartJob(job, JobCondition.InterruptForced);
        }

        // ---- Rehine ve kacirma ----

        IEnumerable<Pawn> Fighters() => guards.Concat(strikers).Concat(medics);

        // Havada/mekikte gelmekte olanlar da sayilir
        bool Defended(Map map) => Fighters().Any(p => p != null && !p.Dead && !p.Downed && p.MapHeld == map);

        static HediffDef Bonds => DefDatabase<HediffDef>.GetNamed("YG_Restrained");

        static void Restrain(Pawn p)
        {
            if (p.Dead || p.health.hediffSet.HasHediff(Bonds)) return;
            LeaveLord(p);
            p.health.AddHediff(Bonds);
        }

        static void Unrestrain(Pawn p)
        {
            if (p == null || p.Dead) return;
            Hediff h = p.health.hediffSet.GetFirstHediffOfDef(Bonds);
            if (h != null) p.health.RemoveHediff(h);
        }

        void FreeHostages()
        {
            foreach (Pawn p in guests.Concat(travellers).ToList()) Unrestrain(p);
            hostagesTaken = false;
        }

        // Askerler tukenince birkac korsan soylularin saklandigi yere girip rehin alir
        void TickHostages(Map map)
        {
            if (captureStarted) return;
            List<Pawn> raiders = pirates.Where(p => Active(p, map)).ToList();
            if (raiders.Count == 0)
            {
                if (hostagesTaken) FreeHostages();
                return;
            }
            if (!assaulting || Defended(map)) return;

            keepers.RemoveAll(k => !Active(k, map));
            if (keepers.Count == 0)
            {
                keepers = raiders.OrderBy(p => p.Position.DistanceToSquared(Yer.SafeRoom(map))).Take(4).ToList();
                Gather(keepers, Yer.SafeRoom(map), 4f, 9f);
            }
            foreach (Pawn p in guests.Where(g => Active(g, map) && g.Faction != Faction.OfPlayer).ToList())
            {
                if (!keepers.Any(k => k.Position.InHorDistOf(p.Position, 9f))) continue;
                Restrain(p);
                if (hostagesTaken) continue;
                hostagesTaken = true;
                string title = "YG_HostageTitle".Translate();
                string text = "YG_HostageText".Translate();
                Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.ThreatBig,
                    new TargetInfo(p.Position, map), raiderFaction);
            }
        }

        // Iki destek dalgasi da yenilirse korsan mekikleri gelir
        void StartCapture(Map map)
        {
            captureStarted = true;
            captureDeadline = Now + 2 * Ayar.Hour;
            boardingOpen = false;
            guestDeadline = -1;
            foreach (TransportShip ship in guestShips)
            {
                SendAway(ship);
                if (!assignedShips.Contains(ship)) assignedShips.Add(ship);
            }
            Gather(pirates.Where(p => Active(p, map)).ToList(), Yer.Hall(map), 12f, 60f);

            for (int i = 0; i < 2; i++)
            {
                TransportShip ship = MakeShip(raiderFaction, null);
                Arrive(ship, map, Yer.RaidPad(map, i));
                ShipJob_WaitTime wait = (ShipJob_WaitTime)ShipJobMaker.MakeShipJob(ShipJobDefOf.WaitTime);
                wait.duration = 6 * Ayar.Hour;
                wait.showGizmos = false;
                ship.AddJob(wait);
                ship.AddJob(ShipJobDefOf.FlyAway);
                ship.Start();
                pirateShips.Add(ship);
            }
            string title = "YG_CaptureTitle".Translate();
            string text = "YG_CaptureText".Translate();
            Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.ThreatBig,
                new TargetInfo(Yer.RaidPad(map, 0), map), raiderFaction);
        }

        void TickCapture(Map map)
        {
            if (captureDone || stage != Stage.Leaving) return;
            if (!captureStarted)
            {
                if (dropTick < 0 && Now > rescueTick + 1500 && !Defended(map)
                    && pirates.Any(p => Active(p, map))) StartCapture(map);
                return;
            }

            List<Pawn> raiders = pirates.Where(p => Active(p, map) && !p.InMentalState).ToList();
            List<TransportShip> landed = pirateShips.Where(x => x != null && !x.Disposed
                && x.ShipExistsAndIsSpawned && x.shipThing.Spawned).ToList();
            if (raiders.Count == 0)
            {
                AbortCapture(map, landed);
                return;
            }
            if (landed.Count == 0) return;

            List<Pawn> targets = guests.Where(p => p != null && !p.Dead && p.Spawned && p.Map == map
                && p.Faction != Faction.OfPlayer).ToList();
            bool nobleHere = noble != null && !noble.Dead && noble.Spawned && noble.Map == map;
            // Savunmasiz: yere dusmus ya da silahsiz
            if (nobleHere && (noble.Downed || noble.equipment?.Primary == null)) targets.Add(noble);

            JobDef carry = DefDatabase<JobDef>.GetNamed("YG_CarryCaptive");
            List<Pawn> busy = raiders.Where(p => p.CurJobDef == carry).ToList();
            List<Pawn> claimed = busy.Select(p => p.CurJob.targetA.Thing as Pawn).ToList();
            foreach (Pawn raider in raiders.Except(busy).ToList())
            {
                Pawn target = targets.Where(t => !claimed.Contains(t)
                        && raider.CanReach(t, PathEndMode.ClosestTouch, Danger.Deadly, true))
                    .OrderBy(t => t.Position.DistanceToSquared(raider.Position)).FirstOrDefault();
                if (target == null) continue;
                claimed.Add(target);
                Restrain(target);
                Thing shuttle = landed.OrderBy(x => x.shipThing.Position.DistanceToSquared(target.Position))
                    .First().shipThing;
                Job job = JobMaker.MakeJob(carry, target, shuttle);
                job.count = 1;
                job.canBashDoors = true;
                raider.jobs.StartJob(job, JobCondition.InterruptForced);
            }

            bool waiting = targets.Count > 0 || nobleHere
                || pirates.Any(p => p.carryTracker?.CarriedThing is Pawn);
            if (!waiting || Now > captureDeadline) FinishCapture(map);
        }

        // Korsanlar temizlenirse mekikteki esirler kurtulur
        void AbortCapture(Map map, List<TransportShip> landed)
        {
            captureDone = true;
            foreach (TransportShip ship in landed)
            {
                ThingOwner inner = ship.TransporterComp.innerContainer;
                foreach (Thing t in inner.ToList())
                {
                    Thing dropped;
                    inner.TryDrop(t, ship.shipThing.Position, map, ThingPlaceMode.Near, out dropped);
                }
                ship.ForceJob(ShipJobDefOf.FlyAway);
            }
            FreeHostages();
            boardingOpen = true;
        }

        void FinishCapture(Map map)
        {
            captureDone = true;
            Pawn kidnapper = pirates.FirstOrDefault(p => !p.Dead);
            foreach (Pawn p in pirates.Where(x => x.Spawned && x.carryTracker?.CarriedThing is Pawn).ToList())
            {
                Thing dropped;
                p.carryTracker.TryDropCarriedThing(p.Position, ThingPlaceMode.Near, out dropped);
            }
            List<Pawn> taken = new List<Pawn>();
            foreach (TransportShip ship in pirateShips)
            {
                if (ship == null || ship.Disposed || !ship.ShipExistsAndIsSpawned) continue;
                ThingOwner inner = ship.TransporterComp.innerContainer;
                foreach (Pawn p in inner.OfType<Pawn>().ToList())
                {
                    inner.Remove(p);
                    taken.Add(p);
                }
                ship.ForceJob(ShipJobDefOf.FlyAway);
            }
            foreach (Pawn p in pirates.Where(x => Active(x, map)).ToList())
            {
                LeaveLord(p);
                p.DeSpawn();
                Find.WorldPawns.PassToWorld(p);
            }
            FreeHostages();
            hostTaken = host != null && taken.Contains(host);
            foreach (Pawn p in taken)
            {
                Unrestrain(p);
                if (p != noble) Find.WorldPawns.PassToWorld(p);
            }
            boardingOpen = true;

            if (!taken.Contains(noble))
            {
                string title = "YG_RaidedTitle".Translate();
                string text = "YG_Raided".Translate();
                Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.NegativeEvent,
                    new TargetInfo(Yer.PlayerPad(map), map), raiderFaction);
                return;
            }
            nobleTaken = true;
            travellers.Remove(noble);
            Util.CareFor(noble);
            raiderFaction.kidnapped.Kidnap(noble, kidnapper);
            ChoiceLetter_Ransom.Send(noble, raiderFaction);
        }

        void TickReinforcements(Map map)
        {
            List<Pawn> idle = guards.Where(p => p != null && p.Spawned && p.Map == map && !p.Dead
                && !p.Downed && p.GetLord() == null).ToList();
            if (idle.Count > 0) Gather(idle, Yer.Hall(map), 8f, 30f);
        }

        void TickAttack(Map map)
        {
            if (dropTick > 0 && Now >= dropTick)
            {
                dropTick = -1;
                DropSupport(map);
            }
            if (Now >= rescueTick) BeginDeparture(map, "YG_RescueTitle", "YG_Rescue", true);
        }

        static bool Active(Pawn p, Map map) =>
            p != null && !p.Dead && !p.Downed && p.Spawned && p.Map == map;

        // 1. dalga: drop pod ile korsanlarin yanina inen askerler
        void DropSupport(Map map)
        {
            List<Pawn> targets = pirates.Where(p => Active(p, map)).ToList();
            IntVec3 anchor = Yer.Hall(map);
            for (int i = 0; i < 10; i++)
            {
                if (i % 5 == 0 && targets.Count > 0) anchor = targets.RandomElement().Position;
                Pawn p = Util.MakePawn(i % 5 == 4 ? PawnKindDefOf.Empire_Fighter_Trooper
                    : PawnKindDefOf.Empire_Fighter_Janissary, empire);
                IntVec3 cell;
                if (!CellFinder.TryFindRandomCellNear(anchor, map, 9, c => c.Standable(map)
                    && map.reachability.CanReach(c, anchor, PathEndMode.OnCell,
                        TraverseParms.For(TraverseMode.PassDoors)), out cell))
                    cell = anchor;
                ActiveTransporterInfo pod = new ActiveTransporterInfo();
                pod.innerContainer.TryAdd(p);
                pod.openDelay = 60;
                pod.leaveSlag = false;
                DropPodUtility.MakeDropPodAt(cell, map, pod, empire);
                strikers.Add(p);
            }
            string title = "YG_DropTitle".Translate();
            string text = "YG_Drop".Translate();
            Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.PositiveEvent,
                new TargetInfo(anchor, map), empire);
        }

        // Drop pod askerleri dogrudan korsanlara saldirir
        void TickStrikers(Map map)
        {
            if (Now < nextStrike) return;
            nextStrike = Now + 180;
            List<Pawn> able = strikers.Where(p => Active(p, map) && !p.InMentalState).ToList();
            List<Pawn> lordless = able.Where(p => p.GetLord() == null).ToList();
            if (lordless.Count > 0) Gather(lordless, Yer.Hall(map), 8f, 45f);
            List<Pawn> targets = pirates.Where(p => Active(p, map)).ToList();
            if (targets.Count == 0) return;

            foreach (Pawn soldier in able)
            {
                Pawn current = soldier.CurJob?.targetA.Thing as Pawn;
                if (current != null && targets.Contains(current)) continue;
                Charge(soldier, targets, map);
            }
        }

        IEnumerable<Pawn> Patients(Map map) => guests.Concat(travellers).Where(p => p != null && !p.Dead
            && p.Spawned && p.Map == map && p.health.HasHediffsNeedingTend());

        Pawn MakeMedic()
        {
            Pawn p = Util.MakePawn(PawnKindDefOf.Empire_Fighter_Janissary, empire);
            for (int i = 0; i < 10 && p.WorkTagIsDisabled(WorkTags.Caring); i++)
            {
                Find.WorldPawns.PassToWorld(p, PawnDiscardDecideMode.Discard);
                p = Util.MakePawn(PawnKindDefOf.Empire_Fighter_Janissary, empire);
            }
            SkillRecord skill = p.skills?.GetSkill(SkillDefOf.Medicine);
            if (skill != null) skill.Level = 16;
            if (p.story != null) p.story.Title = "sağlıkçı";
            return p;
        }

        // Saglikcilar yarali soylulari sirayla tedavi eder
        void TickMedics(Map map)
        {
            List<Pawn> able = medics.Where(p => Active(p, map) && !p.InMentalState).ToList();
            if (able.Count == 0) return;
            List<Pawn> lordless = able.Where(p => p.GetLord() == null).ToList();
            if (lordless.Count > 0) Gather(lordless, Yer.SafeRoom(map), 5f, 10f);

            JobDef tend = DefDatabase<JobDef>.GetNamed("YG_FieldTend");
            List<Pawn> taken = able.Where(m => m.CurJobDef == tend)
                .Select(m => m.CurJob.targetA.Thing as Pawn).ToList();
            foreach (Pawn medic in able.Where(m => m.CurJobDef != tend))
            {
                if (pirates.Any(p => Active(p, map) && p.Position.InHorDistOf(medic.Position, 10f))) continue;
                Pawn patient = Patients(map)
                    .Where(p => !taken.Contains(p) && medic.CanReach(p, PathEndMode.Touch, Danger.Deadly))
                    .OrderByDescending(p => p.Downed)
                    .ThenBy(p => p.Position.DistanceToSquared(medic.Position)).FirstOrDefault();
                if (patient == null) continue;
                taken.Add(patient);
                medic.jobs.StartJob(JobMaker.MakeJob(tend, patient), JobCondition.InterruptForced);
            }
        }

        List<Thing> HeavyTroops(int count)
        {
            List<Thing> troops = new List<Thing>();
            for (int i = 0; i < count; i++)
            {
                Pawn p = Util.MakePawn(PawnKindDefOf.Empire_Fighter_Cataphract, empire);
                troops.Add(p);
                guards.Add(p);
            }
            return troops;
        }

        // Yurumeyecek durumdaki misafirler mekige tasinir
        void OpenBoarding()
        {
            boardingOpen = true;
            FreeHostages();
            foreach (TransportShip ship in guestShips)
            {
                if (ship == null || !ship.ShipExistsAndIsSpawned) continue;
                foreach (Pawn p in ship.ShuttleComp.requiredPawns
                    .Where(x => x != null && !x.Dead && x.Spawned && x.Downed).ToList())
                {
                    p.DeSpawn();
                    if (!ship.TransporterComp.innerContainer.TryAdd(p)) Find.WorldPawns.PassToWorld(p);
                }
            }
        }

        void BeginDeparture(Map map, string titleKey, string textKey, bool rescue = false)
        {
            stage = Stage.Leaving;
            boardingOpen = !rescue;
            boardEarliest = Now + Ayar.Hour / 2;
            boardTick = Now + Ayar.Hour * 3 / 2;
            guestDeadline = Now + (rescue ? Ayar.Hour * 9 / 2 : 4 * Ayar.Hour);

            // Kurtarmada 3 saglikci ve agir askerler mekiklerden iner
            List<Thing> crew = null;
            if (rescue)
            {
                crew = HeavyTroops(2);
                for (int i = 0; i < 3; i++)
                {
                    Pawn m = MakeMedic();
                    medics.Add(m);
                    crew.Add(m);
                }
            }
            stationShip = MakeShip(empire, crew);
            Arrive(stationShip, map, Yer.PlayerPad(map));
            if (rescue) Unload(stationShip);
            Wait(stationShip, ShuttleMode.ToHome);
            stationShip.Start();

            List<Pawn> leaving = guests.Where(p => p != null && p.Spawned && !p.Dead && (rescue || !p.Downed)
                && p.Faction != Faction.OfPlayer && !p.IsPrisoner).ToList();
            int pad = 0;
            foreach (IGrouping<Faction, Pawn> group in leaving.GroupBy(p => p.Faction).ToList())
            {
                if (pad > 2) break;
                List<Pawn> list = group.ToList();
                int perShip = pad == 0 && list.Count > 4 ? (list.Count + 1) / 2 : list.Count;
                for (int start = 0; start < list.Count && pad <= 2; start += perShip)
                {
                    List<Pawn> load = list.Skip(start).Take(perShip).ToList();
                    TransportShip ship = MakeShip(group.Key,
                        rescue && group.Key == empire ? HeavyTroops(2) : null);
                    Arrive(ship, map, Yer.GuestPad(map, pad++));
                    if (rescue) Unload(ship);
                    ShipJob_WaitTime wait = (ShipJob_WaitTime)ShipJobMaker.MakeShipJob(ShipJobDefOf.WaitTime);
                    wait.duration = (rescue ? 5 : 3) * Ayar.Hour;
                    wait.leaveImmediatelyWhenSatisfied = true;
                    wait.showGizmos = false;
                    ship.AddJob(wait);
                    ship.AddJob(ShipJobDefOf.FlyAway);
                    ship.ShuttleComp.requiredPawns = load;
                    ship.ShuttleComp.acceptColonists = false;
                    ship.Start();
                    guestShips.Add(ship);
                }
            }

            string title = titleKey.Translate();
            string text = textKey.Translate();
            Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.PositiveEvent,
                new TargetInfo(Yer.PlayerPad(map), map), empire);
        }

        void TickLeaving(Map map)
        {
            bool clear = !attacked || !pirates.Any(p => Active(p, map));
            bool ready = clear
                ? Now >= boardTick || Now >= boardEarliest && !Patients(map).Any()
                : Now >= boardTick + 2 * Ayar.Hour && Defended(map);
            if (!boardingOpen && !(captureStarted && !captureDone) && ready) OpenBoarding();

            if (boardingOpen) foreach (TransportShip ship in guestShips)
            {
                if (ship == null || assignedShips.Contains(ship) || !ship.ShipExistsAndIsSpawned
                    || !ship.shipThing.Spawned) continue;
                assignedShips.Add(ship);
                List<Pawn> load = ship.ShuttleComp.requiredPawns
                    .Where(p => p != null && p.Spawned && !p.Dead && !p.Downed).ToList();
                if (load.Count == 0) continue;
                foreach (Pawn p in load) LeaveLord(p);
                LordMaker.MakeNewLord(load[0].Faction, new LordJob_ExitOnShuttle(ship.shipThing, false), map, load);
            }

            // Takilip kalan misafirler icin guvenlik agi
            if (guestDeadline > 0 && Now > guestDeadline)
            {
                guestDeadline = -1;
                foreach (TransportShip ship in guestShips) SendAway(ship);
                foreach (Pawn p in guests.Where(x => x != null && x.Spawned && !x.Downed
                    && x.Faction != Faction.OfPlayer && !x.IsPrisoner).ToList())
                {
                    LeaveLord(p);
                    p.DeSpawn();
                    Find.WorldPawns.PassToWorld(p);
                }
            }

            // Butun yolcular bayilmissa Imparatorluk onlari eve tasir
            List<Pawn> here = travellers.Where(p => !p.Dead && p.MapHeld == map).ToList();
            if (attacked && boardingOpen && here.Count > 0 && here.All(p => p.Spawned && p.Downed))
            {
                List<Thing> cargo = here.Cast<Thing>().ToList();
                foreach (Pawn p in here) p.DeSpawn();
                SendAway(stationShip);
                GoHome(cargo);
            }
        }

        // ---- Donus ----

        // Soylu olduyse ya da kacirildiysa geri verilecek giysi yok
        bool SuitGone => noble == null || noble.Dead || nobleTaken;

        void GoHome(List<Thing> cargo)
        {
            Map home = HomeMap;
            foreach (Pawn p in cargo.OfType<Pawn>()) Util.CareFor(p);

            homeShip = MakeShip(empire, cargo);
            Arrive(homeShip, home, DropCellFinder.GetBestShuttleLandingSpot(home, empire));
            Unload(homeShip);
            Wait(homeShip, ShuttleMode.Vacsuit);
            homeShip.Start();
            stationShip = null;
            stage = Stage.Vacsuit;
            vacsuitDeadline = Now + 2 * Ayar.Day;
            Finish();

            if (!SuitGone)
            {
                string title = "YG_HomeTitle".Translate();
                string text = "YG_Home".Translate();
                Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.PositiveEvent, noble, empire);
            }
            CameraJumper.TryJump(home.Center, home);
        }

        // Odul ve istasyonu kapatma
        void Finish()
        {
            if (noble != null && !noble.Dead && !nobleTaken)
            {
                Util.Goodwill(empire, Ayar.SuccessGoodwill);
                noble.royalty?.GainFavor(empire, 4);
            }
            if (station != null && !station.Destroyed) station.removable = true;
        }

        void TickVacsuit()
        {
            if (homeShip == null || homeShip.Disposed)
            {
                quest.End(QuestEndOutcome.Success);
                return;
            }
            // Yolcular ve yukler inene kadar bekle
            if (!homeShip.ShipExistsAndIsSpawned || !(homeShip.curJob is ShipJob_Excursion)) return;

            ThingOwner inner = homeShip.TransporterComp.innerContainer;
            bool loaded = inner.Any(t => t.def == ThingDefOf.Apparel_Vacsuit)
                && inner.Any(t => t.def == ThingDefOf.Apparel_VacsuitHelmet)
                && !inner.Any(t => t is Pawn);
            bool late = (SuitGone || Now > vacsuitDeadline) && !inner.Any(t => t is Pawn);
            if (!loaded && !late) return;

            if (!loaded && !SuitGone)
            {
                Util.Goodwill(empire, -5);
                string msg = "YG_VacsuitLost".Translate();
                Messages.Message(msg, MessageTypeDefOf.NegativeEvent);
            }
            SendAway(homeShip);
            homeShip = null;
            quest.End(noble != null && !noble.Dead && !nobleTaken ? QuestEndOutcome.Success : QuestEndOutcome.Fail);
        }

        public override void Cleanup()
        {
            base.Cleanup();
            foreach (Pawn p in travellers.ToList()) Unrestrain(p);

            // Davet reddedildi ya da suresi doldu
            if (!quest.EverAccepted)
            {
                if (empire != null && !empire.HostileTo(Faction.OfPlayer))
                    Util.Goodwill(empire, Ayar.DeclineGoodwill);
                return;
            }

            if (stage == Stage.Boarding || stage == Stage.Vacsuit) SendAway(homeShip, stage == Stage.Boarding);
            if (station != null && !station.Destroyed)
            {
                station.removable = true;
                if (!station.HasMap) station.Destroy();
            }
            if (attacked && !hostTaken && host != null && !host.Dead && !empire.HostileTo(Faction.OfPlayer)
                && Rand.Chance(Ayar.ApologyChance))
                Current.Game.GetComponent<ApologyComponent>().Schedule(host.Name.ToStringShort);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref noble, "noble", true);
            Scribe_References.Look(ref host, "host", true);
            Scribe_References.Look(ref empire, "empire");
            Scribe_References.Look(ref homeParent, "homeParent");
            Scribe_References.Look(ref station, "station");
            Scribe_References.Look(ref homeShip, "homeShip");
            Scribe_References.Look(ref stationShip, "stationShip");
            Scribe_Collections.Look(ref guestShips, "guestShips", LookMode.Reference);
            Scribe_Collections.Look(ref assignedShips, "assignedShips", LookMode.Reference);
            Scribe_Collections.Look(ref travellers, "travellers", LookMode.Reference);
            Scribe_Collections.Look(ref guests, "guests", LookMode.Reference);
            Scribe_Collections.Look(ref guards, "guards", LookMode.Reference);
            Scribe_Collections.Look(ref pirates, "pirates", LookMode.Reference);
            Scribe_Values.Look(ref theme, "theme");
            Scribe_Values.Look(ref stage, "stage");
            Scribe_Values.Look(ref populated, "populated");
            Scribe_Values.Look(ref arrived, "arrived");
            Scribe_Values.Look(ref speechStarted, "speechStarted");
            Scribe_Values.Look(ref speechDone, "speechDone");
            Scribe_Values.Look(ref attacked, "attacked");
            Scribe_Values.Look(ref shuttleExpired, "shuttleExpired");
            Scribe_Values.Look(ref boardingDeadline, "boardingDeadline");
            Scribe_Values.Look(ref speechTick, "speechTick");
            Scribe_Values.Look(ref speechEnd, "speechEnd");
            Scribe_Values.Look(ref attackTick, "attackTick");
            Scribe_Values.Look(ref rescueTick, "rescueTick");
            Scribe_Values.Look(ref guestDeadline, "guestDeadline");
            Scribe_Values.Look(ref vacsuitDeadline, "vacsuitDeadline");
            Scribe_Values.Look(ref giftGoodwill, "giftGoodwill");
            Scribe_Values.Look(ref dropTick, "dropTick");
            Scribe_Values.Look(ref boardTick, "boardTick");
            Scribe_Values.Look(ref boardEarliest, "boardEarliest");
            Scribe_Values.Look(ref boardingOpen, "boardingOpen");
            Scribe_Collections.Look(ref strikers, "strikers", LookMode.Reference);
            Scribe_Collections.Look(ref medics, "medics", LookMode.Reference);
            Scribe_Collections.Look(ref keepers, "keepers", LookMode.Reference);
            Scribe_Collections.Look(ref pirateShips, "pirateShips", LookMode.Reference);
            Scribe_References.Look(ref raiderFaction, "raiderFaction");
            Scribe_Values.Look(ref assaulting, "assaulting");
            Scribe_Values.Look(ref hostagesTaken, "hostagesTaken");
            Scribe_Values.Look(ref captureStarted, "captureStarted");
            Scribe_Values.Look(ref captureDone, "captureDone");
            Scribe_Values.Look(ref nobleTaken, "nobleTaken");
            Scribe_Values.Look(ref hostTaken, "hostTaken");
            Scribe_Values.Look(ref rallyTick, "rallyTick");
            Scribe_Values.Look(ref captureDeadline, "captureDeadline");

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (guestShips == null) guestShips = new List<TransportShip>();
                if (assignedShips == null) assignedShips = new List<TransportShip>();
                if (travellers == null) travellers = new List<Pawn>();
                if (guests == null) guests = new List<Pawn>();
                if (guards == null) guards = new List<Pawn>();
                if (pirates == null) pirates = new List<Pawn>();
                if (strikers == null) strikers = new List<Pawn>();
                if (medics == null) medics = new List<Pawn>();
                if (keepers == null) keepers = new List<Pawn>();
                if (pirateShips == null) pirateShips = new List<TransportShip>();
            }
        }
    }

    public class JobDriver_FieldTend : JobDriver
    {
        Pawn Patient => job.targetA.Thing as Pawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => Patient == null || !Patient.Spawned || Patient.Dead);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil work = Toils_General.Wait(360, TargetIndex.A);
            work.AddPreInitAction(() =>
            {
                if (Patient.Faction != Faction.OfPlayer && !Patient.Downed)
                    PawnUtility.ForceWait(Patient, 360, pawn);
            });
            work.WithProgressBarToilDelay(TargetIndex.A);
            yield return work;
            yield return Toils_General.Do(() =>
            {
                if (!pawn.Position.InHorDistOf(Patient.Position, 1.9f)) return;
                TendUtility.DoTend(pawn, Patient,
                    ThingMaker.MakeThing(ThingDefOf.MedicineUltratech) as Medicine);
            });
        }
    }

    // Korsan, esir soyluyu mekigine tasir
    public class JobDriver_CarryCaptive : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOnDestroyedOrNull(TargetIndex.B);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
            yield return Toils_General.Do(() =>
            {
                ThingOwner into = job.targetB.Thing.TryGetComp<CompTransporter>()?.innerContainer;
                if (into != null && pawn.carryTracker.CarriedThing != null)
                    pawn.carryTracker.innerContainer.TryTransferToContainer(pawn.carryTracker.CarriedThing, into);
            });
        }
    }

    // Fidye mektubu: odenirse soylu tasima kapsuluyle eve birakilir
    public class ChoiceLetter_Ransom : ChoiceLetter
    {
        public Pawn captive;
        public Faction captors;
        public int fee;

        public static void Send(Pawn captive, Faction captors)
        {
            int fee = Mathf.Clamp(Mathf.RoundToInt(captive.MarketValue * 1.5f / 50f) * 50, 2500, 5000);
            ChoiceLetter_Ransom letter = (ChoiceLetter_Ransom)LetterMaker.MakeLetter(
                "YG_RansomTitle".Translate(), "YG_RansomText".Translate(captive.LabelShort, captors.Name, fee),
                DefDatabase<LetterDef>.GetNamed("YG_Ransom"), captors);
            letter.captive = captive;
            letter.captors = captors;
            letter.fee = fee;
            letter.StartTimeout(10 * Ayar.Day);
            Find.LetterStack.ReceiveLetter(letter);
        }

        bool StillHeld => captive != null && !captive.Dead && captors != null
            && captors.kidnapped.KidnappedPawnsListForReading.Contains(captive);

        static IEnumerable<Thing> Silver(Map map) => map.listerThings.ThingsOfDef(ThingDefOf.Silver)
            .Where(t => !t.IsForbidden(Faction.OfPlayer) && !t.Position.Fogged(map));

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                if (ArchivedOnly)
                {
                    yield return Option_Close;
                    yield break;
                }
                Map map = Find.AnyPlayerHomeMap;
                DiaOption pay = new DiaOption("YG_RansomPay".Translate(fee));
                pay.action = () => Pay(map);
                pay.resolveTree = true;
                if (!StillHeld || map == null) pay.Disable("YG_RansomGone".Translate());
                else if (Silver(map).Sum(t => t.stackCount) < fee) pay.Disable("YG_RansomPoor".Translate());
                yield return pay;

                DiaOption refuse = new DiaOption("YG_RansomRefuse".Translate());
                refuse.action = () => Find.LetterStack.RemoveLetter(this);
                refuse.resolveTree = true;
                yield return refuse;
                yield return Option_Postpone;
            }
        }

        void Pay(Map map)
        {
            int left = fee;
            foreach (Thing stack in Silver(map).ToList())
            {
                int take = Mathf.Min(left, stack.stackCount);
                stack.SplitOff(take).Destroy();
                left -= take;
                if (left <= 0) break;
            }
            captors.kidnapped.RemoveKidnappedPawn(captive);
            if (Find.WorldPawns.Contains(captive)) Find.WorldPawns.RemovePawn(captive);
            IntVec3 spot = DropCellFinder.TradeDropSpot(map);
            DropPodUtility.DropThingsNear(spot, map, new List<Thing> { captive }, canRoofPunch: false);
            ThoughtDef memory = DefDatabase<ThoughtDef>.GetNamedSilentFail("YG_Captivity");
            if (memory != null) captive.needs?.mood?.thoughts.memories.TryGainMemory(memory);
            if (captive.needs?.mood != null) captive.needs.mood.CurLevel = 0.15f;
            Find.LetterStack.RemoveLetter(this);
            string title = "YG_ReturnedTitle".Translate();
            string text = "YG_Returned".Translate(captive.LabelShort);
            Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.NeutralEvent, new TargetInfo(spot, map));
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref captive, "ygCaptive", true);
            Scribe_References.Look(ref captors, "ygCaptors");
            Scribe_Values.Look(ref fee, "ygFee");
        }
    }
}
