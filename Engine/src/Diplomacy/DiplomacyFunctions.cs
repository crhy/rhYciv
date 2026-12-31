using System;
using System.Collections.Generic;
using System.Linq;
using RhyCiv.Engine.Advances;
using Model.Core;
using Model.Core.Mapping;
using Model.Core.Player;
using Model.Core.Units;
using RhyCiv.Engine.MapObjects;

namespace RhyCiv.Engine.Diplomacy;

/// <summary>
/// What one civilisation is to another: whether they have met, whether they are
/// at war, and what they think of each other.
/// <para>
/// The data for all of this was already carried in a save and shown to Lua
/// scripts -- contact, cease-fire, peace, alliance, embassy, vendetta,
/// reputation, attitude -- and not one of those flags was ever set or read by the
/// game itself. Civilisations met by walking into each other's units and there
/// was nothing to be done about it: no talking, no treaties, no way to stop a
/// war or to start one deliberately.
/// </para>
/// </summary>
public static class DiplomacyFunctions
{
    /// <summary>
    /// Where an attitude starts. Civ II's scale runs from hostility to worship;
    /// this is the middle of it, where a civilisation has no particular opinion.
    /// </summary>
    public const int NeutralAttitude = 50;

    /// <summary>How warmly a civilisation must feel to agree to each treaty.</summary>
    private const int CeaseFireAttitude = 25;

    /// <summary>
    /// How many turns a cease-fire lasts unless tribute extends it. Civ II's manual
    /// says "approximately 16"; the owner, playing the original, finds they end far
    /// sooner, and five is their ruling until measured (docs/CIV2-RULES-RESEARCH.md).
    /// </summary>
    public const int CeaseFireDuration = 5;
    private const int PeaceAttitude = 45;

    /// <summary>
    /// How warmly a civilisation must feel to agree to trade its picture of the
    /// world. A map trade is cheaper than an alliance and about as cheap as a peace
    /// treaty: what is given away is ground already walked, which cannot be turned
    /// against the receiver, so an acquaintance is enough -- a cold leader is not.
    /// </summary>
    private const int WorldMapTradeAttitude = 45;

    private const int AllianceAttitude = 75;

    /// <summary>
    /// How warmly a court must feel towards the proposer before it will trade
    /// knowledge. An exchange asks less of a friendship than a treaty does -- it
    /// costs the receiver nothing and leaves them knowing more -- so anyone down
    /// to Uncooperative will deal, and Icy or colder will not. That colder half
    /// is Civ II's "we have no interest in exchanging knowledge at this time".
    /// </summary>
    private const int ExchangeAttitude = 34;

    /// <summary>
    /// The relation from one civilisation towards another, created on demand.
    /// Relations are held per civilisation rather than per pair, so both sides are
    /// updated together by everything in here.
    /// </summary>
    public static Relation Between(Civilization from, Civilization to)
    {
        if (from.Relations.Length <= to.Id)
        {
            var grown = new Relation?[to.Id + 1];
            Array.Copy(from.Relations, grown, from.Relations.Length);
            from.Relations = grown;
        }

        return from.Relations[to.Id] ??= new Relation();
    }

    public static bool HaveMet(Civilization a, Civilization b) => Between(a, b).Contact;

    /// <summary>
    /// What stands between two civilisations when something has been signed
    /// between them, and nothing when nothing has.
    /// <para>
    /// <see cref="Between"/> invents an empty relation on the spot, which is right
    /// for anything about to write into it and wrong for anything only reading: a
    /// screen that asks what the treaty is would otherwise sign one, and a report
    /// asked twice would not be the same report twice. This is the read-only half
    /// of the same accessor, spelled the way the Lua treaty proxy already reads
    /// (<see cref="TreatiesProxy"/>).
    /// </para>
    /// </summary>
    public static Relation? StandingBetween(Civilization from, Civilization to) =>
        to.Id >= 0 && to.Id < from.Relations.Length ? from.Relations[to.Id] : null;

    /// <summary>
    /// Whether these two are at war. The barbarians always are, with everyone: they
    /// never sign anything, so there is never a war to declare. Reading their
    /// (empty) relation instead said they were at peace, and their first attack
    /// "declared war" on the player (#181).
    /// </summary>
    public static bool AtWar(Civilization a, Civilization b) =>
        a.PlayerType == PlayerType.Barbarians || b.PlayerType == PlayerType.Barbarians || Between(a, b).War;

    /// <summary>
    /// Whether something stands between these two: a cease-fire, a peace treaty or
    /// an alliance. What it means in play is that neither side's forces will attack
    /// the other of their own accord.
    /// </summary>
    public static bool UnderTreaty(Civilization a, Civilization b)
    {
        var relation = Between(a, b);
        return relation.CeaseFire || relation.Peace || relation.Alliance;
    }

    public static bool Allied(Civilization a, Civilization b) => Between(a, b).Alliance;

    public static bool HasEmbassyWith(Civilization observer, Civilization host) =>
        Between(observer, host).Embassy;

    /// <summary>
    /// What <paramref name="from"/> thinks of <paramref name="to"/>, on Civ II's
    /// hundred-point scale.
    /// </summary>
    public static int Attitude(Civilization from, Civilization to)
    {
        if (from.Attitude.Length <= to.Id)
        {
            var grown = new int[to.Id + 1];
            Array.Fill(grown, NeutralAttitude);
            Array.Copy(from.Attitude, grown, from.Attitude.Length);
            from.Attitude = grown;
        }

        // A civilisation that has never had an opinion recorded has no opinion.
        return from.Attitude[to.Id] == 0 ? NeutralAttitude : from.Attitude[to.Id];
    }

    /// <summary>
    /// What a civilisation's court thinks of another, in Civ II's own words.
    /// </summary>
    /// <remarks>
    /// Civ II scores attitude out of a hundred and reports it as one of nine
    /// ranks, best to worst: Worshipful, Enthusiastic, Cordial, Receptive,
    /// Neutral, Uncooperative, Icy, Hostile, Enraged. Its Foreign Minister prints
    /// the word beside each civilisation, and players read it the way they read a
    /// weather forecast -- Uncooperative in particular is the warning that an
    /// attack may be coming.
    ///
    /// This game had five words of its own invention, two of which ("friendly",
    /// "uneasy") do not appear in Civ II at all, so a player who knew the original
    /// could not read the state of a relationship from it.
    /// </remarks>
    public static string AttitudeName(Civilization from, Civilization to) => Attitude(from, to) switch
    {
        >= 89 => "Worshipful",
        >= 78 => "Enthusiastic",
        >= 67 => "Cordial",
        >= 56 => "Receptive",
        >= 45 => "Neutral",
        >= 34 => "Uncooperative",
        >= 23 => "Icy",
        >= 12 => "Hostile",
        _ => "Enraged"
    };

    /// <summary>
    /// The treaty in force between two civilisations, as the Foreign Minister
    /// names it.
    /// </summary>
    public static string StandingName(Civilization us, Civilization them) =>
        Between(us, them) switch
        {
            { Alliance: true } => "Alliance",
            { Peace: true } => "Peace",
            { CeaseFire: true } => "Cease-Fire",
            { War: true } => "War",
            _ => "No Treaty"
        };

    /// <summary>
    /// A civilisation as its own line in the Foreign Minister's list: who they are,
    /// and the four facts that decide what they will do.
    /// <para>
    /// Civ II gives each civilisation one line carrying the leader, then what they
    /// think of us, the treaty in force, whether we have an embassy, and their
    /// treasury behind it:
    ///
    ///   Consul Ishmael of the Babylonians (Worshipful, Alliance, No Embassy, $1,234)
    ///
    /// The treasury is the fourth fact: it is what they can afford to put up as
    /// tribute, and what a gift of gold can be asked of them, so the player reads it
    /// before deciding whether to deal. It is formatted with thousands separators so
    /// it reads like Civ II's own numbers.
    /// </para>
    /// </summary>
    public static string ForeignMinisterLine(Civilization civ, Civilization us)
    {
        var embassy = HasEmbassyWith(us, civ) ? "Embassy" : "No Embassy";
        return $"{civ.LeaderTitle} {civ.LeaderName} of the {civ.TribeName} " +
               $"({AttitudeName(civ, us)}, " +
               $"{StandingName(us, civ)}, {embassy}, ${civ.Money:N0})";
    }

    public static void AdjustAttitude(Civilization from, Civilization to, int change)
    {
        var attitude = Math.Clamp(Attitude(from, to) + change, 1, 100);
        from.Attitude[to.Id] = attitude;
    }

    /// <summary>
    /// Two civilisations have seen each other for the first time. Told to both, and
    /// only ever once: everything else in diplomacy needs somebody to have met.
    /// </summary>
    public static bool MakeContact(IGame game, Civilization a, Civilization b)
    {
        if (a == b || !a.Alive || !b.Alive || Between(a, b).Contact)
        {
            return false;
        }

        Between(a, b).Contact = true;
        Between(b, a).Contact = true;

        game.Players[a.Id].ContactMade(b);
        game.Players[b.Id].ContactMade(a);
        return true;
    }

    /// <summary>
    /// War, declared or fallen into. Any treaty between the two is torn up, and
    /// tearing one up is remembered: a civilisation that breaks a treaty is trusted
    /// less by everybody, which is what reputation is for.
    /// </summary>
    public static void DeclareWar(IGame game, Civilization aggressor, Civilization victim)
    {
        // The barbarians are not a party to any of this. They sign nothing, declare
        // nothing and are never at peace, so there is no state to record and nobody
        // to tell: a horde falling on a city is not a diplomatic event. This used to
        // run for them like anybody else, which put "the barbarians have declared
        // war" in front of the player -- something the original never says, because
        // in Civ II they are always at war with everyone and it is never announced.
        if (aggressor.PlayerType == PlayerType.Barbarians ||
            victim.PlayerType == PlayerType.Barbarians)
        {
            return;
        }

        var betrayal = UnderTreaty(aggressor, victim);

        // Being attacked by somebody is certainly meeting them, but it has to be a
        // meeting and not just a flag: setting Contact here directly meant the two
        // were in contact without either being told, so the player found themselves
        // at war with a civilisation they had never been introduced to, receiving
        // cease-fire offers from people they had never seen.
        MakeContact(game, aggressor, victim);

        foreach (var (from, to) in new[] { (aggressor, victim), (victim, aggressor) })
        {
            var relation = Between(from, to);
            relation.War = true;
            relation.CeaseFire = false;
            relation.Peace = false;
            relation.Alliance = false;
        }

        AdjustAttitude(victim, aggressor, -30);

        if (!betrayal)
        {
            return;
        }

        Between(victim, aggressor).Vendetta = true;
        aggressor.Betrayals += BlackMarksPerBetrayal;

        // Word gets round. Everybody who has met the aggressor thinks less of them
        // for breaking their word, which is what makes a treaty worth anything.
        foreach (var onlooker in game.AllCivilizations.Where(civ =>
                     civ != aggressor && civ.Alive && HaveMet(civ, aggressor)))
        {
            AdjustAttitude(onlooker, aggressor, -10);
        }
    }

    /// <summary>Stops the shooting without settling anything.</summary>
    public static void AgreeCeaseFire(IGame game, Civilization a, Civilization b)
    {
        SetTreaty(a, b, ceaseFire: true, peace: false, alliance: false);
        RenewCeaseFire(game, a, b);
        AdjustAttitude(a, b, 5);
        AdjustAttitude(b, a, 5);
    }

    public static void AgreePeace(Civilization a, Civilization b)
    {
        SetTreaty(a, b, ceaseFire: false, peace: true, alliance: false);
        AdjustAttitude(a, b, 10);
        AdjustAttitude(b, a, 10);
    }

    public static void FormAlliance(Civilization a, Civilization b)
    {
        SetTreaty(a, b, ceaseFire: false, peace: true, alliance: true);
        AdjustAttitude(a, b, 15);
        AdjustAttitude(b, a, 15);
    }

    /// <summary>
    /// Gold demanded from a court that fears or dislikes the demander. The receiver
    /// pays a tenth of its treasury, and tribute paid by either side restarts a
    /// cease-fire's count (docs/CIV2-RULES-RESEARCH.md). Returns what was paid.
    /// </summary>
    public static int DemandTribute(IGame game, Civilization proposer, Civilization receiver)
    {
        var paid = Math.Min(receiver.Money, Math.Max(1, receiver.Money / 10));
        receiver.Money -= paid;
        proposer.Money += paid;
        AdjustAttitude(receiver, proposer, 5);
        // Tribute paid by either side restarts a cease-fire's count; RenewCeaseFire
        // does nothing when there is no cease-fire to renew.
        RenewCeaseFire(game, proposer, receiver);
        return paid;
    }

    /// <summary>
    /// Material or military help called on an ally. The ally sends a fifth of its
    /// treasury. Returns what was sent.
    /// </summary>
    public static int DemandHelp(Civilization demander, Civilization ally)
    {
        var sent = Math.Min(ally.Money, Math.Max(1, ally.Money / 5));
        ally.Money -= sent;
        demander.Money += sent;
        AdjustAttitude(ally, demander, 5);
        return sent;
    }

    /// <summary>
    /// An apology offered after an injury. Words cannot undo an injury, but they can
    /// decide whether it becomes a feud: the one injured thinks better of the
    /// apologiser, and the apologiser thinks better of them.
    /// </summary>
    public static void OfferApology(Civilization us, Civilization them)
    {
        AdjustAttitude(them, us, 15);
        AdjustAttitude(us, them, 5);
    }

    /// <summary>Whether one civilisation is the weaker power against another.</summary>
    public static bool WeakerThan(Civilization civ, Civilization other) =>
        RelativeStrength(civ, other) < 1.0;

    private static void SetTreaty(Civilization a, Civilization b, bool ceaseFire, bool peace, bool alliance)
    {
        foreach (var (from, to) in new[] { (a, b), (b, a) })
        {
            var relation = Between(from, to);
            relation.Contact = true;
            relation.War = false;
            relation.Vendetta = false;
            relation.CeaseFire = ceaseFire;
            if (!ceaseFire)
            {
                relation.CeaseFireTurn = -1;
            }
            relation.Peace = peace;
            relation.Alliance = alliance;
        }
    }

    /// <summary>
    /// A cease-fire lasts <see cref="CeaseFireDuration"/> turns, and tribute paid
    /// by either side starts that count again.
    /// </summary>
    public static void RenewCeaseFire(IGame game, Civilization a, Civilization b)
    {
        if (!Between(a, b).CeaseFire && !Between(b, a).CeaseFire)
        {
            return;
        }

        var expiresTurn = game.TurnNumber + CeaseFireDuration;
        Between(a, b).CeaseFire = true;
        Between(a, b).CeaseFireTurn = expiresTurn;
        Between(b, a).CeaseFire = true;
        Between(b, a).CeaseFireTurn = expiresTurn;
    }

    /// <summary>
    /// Ends cease-fires whose time has come. A peace or alliance is not touched:
    /// only the temporary agreement expires.
    /// </summary>
    public static void ExpireCeaseFires(IGame game)
    {
        foreach (var civ in game.AllCivilizations)
        {
            if (!civ.Alive)
            {
                continue;
            }

            for (var other = 0; other < game.AllCivilizations.Count; other++)
            {
                var relation = Between(civ, game.AllCivilizations[other]);
                if (civ == game.AllCivilizations[other])
                {
                    continue;
                }

                if (!relation.CeaseFire)
                {
                    continue;
                }

                // The expiry turn is not saved, so a cease-fire read back from a
                // save (or set by any other route) starts its count now
                // rather than never ending.
                if (relation.CeaseFireTurn < 0)
                {
                    relation.CeaseFireTurn = game.TurnNumber + CeaseFireDuration;
                    continue;
                }

                if (game.TurnNumber < relation.CeaseFireTurn)
                {
                    continue;
                }

                relation.CeaseFire = false;
                relation.CeaseFireTurn = -1;
            }
        }
    }

    /// <summary>A diplomat has opened an embassy, which is one-way.</summary>
    public static void EstablishEmbassy(Civilization observer, Civilization host)
    {
        Between(observer, host).Contact = true;
        Between(host, observer).Contact = true;
        Between(observer, host).Embassy = true;
    }

    /// <summary>
    /// The treaties one civilisation can offer another, given where they stand.
    /// <para>
    /// A map trade is offered only when there is something to trade: each side has
    /// to hold at least one square or city the other does not, otherwise the two
    /// pictures are the same picture and the offer is empty.
    /// </para>
    /// <para>
    /// An exchange of knowledge is offered only where both courts hold an advance
    /// the other lacks; a trade that would move one way only is already covered by
    /// the gift of knowledge.
    /// </para>
    /// </summary>
    public static IEnumerable<Proposal> AvailableProposals(IGame game, Civilization from, Civilization to)
    {
        var relation = Between(from, to);

        if (relation.War)
        {
            yield return Proposal.CeaseFire;
        }
        else
        {
            if (!relation.Peace && !relation.Alliance)
            {
                yield return Proposal.Peace;
            }
            else if (!relation.Alliance)
            {
                yield return Proposal.Alliance;
            }

            yield return Proposal.DeclareWar;
        }

        // Civ II's threats: gold demanded from a court that fears or dislikes us,
        // help called on an ally, and an apology offered after an injury (#174).
        yield return Proposal.DemandTribute;
        if (relation.Alliance)
        {
            yield return Proposal.DemandHelp;
        }
        if (relation.War)
        {
            yield return Proposal.Apologize;
        }

        yield return Proposal.GiveGold;
        yield return Proposal.GiveTechnology;

        var (fromWouldGain, toWouldGain) = MapsEachSideWouldGain(game, from, to);
        if (fromWouldGain > 0 && toWouldGain > 0)
        {
            yield return Proposal.ShareWorldMaps;
        }
        // Civ II's parley offers an exchange as well as a gift, and raises it only
        // where both courts have something the other has never learned: a trade
        // that would move one way only is already covered by the gift above.
        if (EachHoldsSomethingTheOtherLacks(game, from, to))
        {
            yield return Proposal.ExchangeKnowledge;
        }
    }

    /// <summary>The treaties one civilisation can offer another, given where they stand.</summary>
    public static IEnumerable<Proposal> AvailableProposals(Civilization from, Civilization to) =>
        AvailableProposals(Between(from, to));

    /// <summary>
    /// The same list, read off a relation that has already been found.
    /// <para>
    /// Split out so the Foreign Advisor can offer what it would be worth putting
    /// to a civilisation without <see cref="Between"/> signing a relation between
    /// two that have never dealt (#174).
    /// </para>
    /// </summary>
    public static IEnumerable<Proposal> AvailableProposals(Relation relation)
    {
        if (relation.War)
        {
            yield return Proposal.CeaseFire;
        }
        else
        {
            if (!relation.Peace && !relation.Alliance)
            {
                yield return Proposal.Peace;
            }
            else if (!relation.Alliance)
            {
                yield return Proposal.Alliance;
            }

            yield return Proposal.DeclareWar;
        }

        yield return Proposal.DemandTribute;
        if (relation.Alliance)
        {
            yield return Proposal.DemandHelp;
        }
        if (relation.War)
        {
            yield return Proposal.Apologize;
        }

        yield return Proposal.GiveGold;
        yield return Proposal.GiveTechnology;
    }

    /// <summary>
    /// Both sides put their picture of the world on the table and take what the
    /// other one has of it.
    /// <para>
    /// Civ II's "Have a proposal to make" list carries "ask to share world maps", and
    /// the answer is a sentence with a reason in it: "Very well, we shall share the
    /// knowledge of geography with you". There is something real to exchange because
    /// each civilisation sees the map as its own memory of it --
    /// <see cref="Tile.PlayerKnowledge"/> holds one record per civilisation per
    /// square, and <see cref="City.WhoKnowsAboutIt"/> one flag per city -- so the
    /// ground one side walked and the other never reached is worth trading.
    /// </para>
    /// <para>
    /// A record is only refreshed for a civilisation that can currently see the
    /// square, so a picture can be out of date without anybody knowing. The better
    /// picture is the current one, and where neither is current neither is better:
    /// two out-of-date records are swapped for nothing. An accurate record of an
    /// empty square is not traded for a blank either -- both sides already know there
    /// is nothing there, and counting that as a gift would make every unexplored
    /// ocean an offer.
    /// </para>
    /// </summary>
    public static int ShareWorldMaps(IGame game, Civilization a, Civilization b)
    {
        var (toA, toB) = TradeWorldMaps(game, a, b, apply: true);
        return toA + toB;
    }

    /// <summary>
    /// What each side would get out of the trade, without making the trade. The
    /// Foreign Ministry quotes these numbers before the player commits, and
    /// <see cref="AvailableProposals"/> offers the trade only when both are above
    /// zero.
    /// </summary>
    public static (int toA, int toB) MapsEachSideWouldGain(IGame game, Civilization a, Civilization b) =>
        TradeWorldMaps(game, a, b, apply: false);

    /// <summary>
    /// Walks the board once and counts what each side would take, applying it when
    /// asked. One pass over the squares and one over the cities, so offering the
    /// trade costs no more than reading the map.
    /// </summary>
    private static (int toA, int toB) TradeWorldMaps(IGame game, Civilization a, Civilization b, bool apply)
    {
        var toA = 0;
        var toB = 0;

        foreach (var map in game.Maps)
        {
            foreach (var tile in map.Tile)
            {
                if (tile == null)
                {
                    continue;
                }

                // Read both pictures before writing either: a civilisation must never
                // be handed its own record back because the other side was just given
                // one of it.
                var knownA = EntryFor(tile, a.Id);
                var knownB = EntryFor(tile, b.Id);
                var staleA = tile.KnowledgeIsStale(a.Id);
                var staleB = tile.KnowledgeIsStale(b.Id);

                if (BetterPicture(knownA, staleA, knownB, staleB))
                {
                    toB++;
                    if (apply)
                    {
                        Record(tile, b.Id, CopyOf(knownA));
                    }
                }

                if (BetterPicture(knownB, staleB, knownA, staleA))
                {
                    toA++;
                    if (apply)
                    {
                        Record(tile, a.Id, CopyOf(knownB));
                    }
                }
            }
        }

        var longest = Math.Max(a.Id, b.Id) + 1;
        foreach (var city in game.AllCities)
        {
            var knowsA = city.WhoKnowsAboutIt.Length > a.Id && city.WhoKnowsAboutIt[a.Id];
            var knowsB = city.WhoKnowsAboutIt.Length > b.Id && city.WhoKnowsAboutIt[b.Id];

            if (knowsA == knowsB)
            {
                continue;
            }
            if (knowsA)
            {
                toB++;
            }
            else
            {
                toA++;
            }

            if (!apply)
            {
                continue;
            }

            var flags = city.WhoKnowsAboutIt;
            if (flags.Length < longest)
            {
                var grown = new bool[longest];
                Array.Copy(flags, grown, flags.Length);
                city.WhoKnowsAboutIt = grown;
                flags = grown;
            }

            // Only these two flags are touched; what a third civilisation believes
            // about the place is none of this pair's business.
            flags[a.Id] = true;
            flags[b.Id] = true;
        }

        return (toA, toB);
    }

    private static PlayerTile? EntryFor(Tile tile, int civilizationId)
    {
        var knowledge = tile.PlayerKnowledge;
        return knowledge != null && civilizationId < knowledge.Length ? knowledge[civilizationId] : null;
    }

    /// <summary>
    /// Whether one civilisation's record of a square is worth giving to another:
    /// the receiver has nothing, or the giver is current where the receiver is not.
    /// Two current records, and two out-of-date ones, are no one's to give away.
    /// A record that says nothing is not given to a civilisation that also says
    /// nothing, which is the same belief by another name.
    /// </summary>
    private static bool BetterPicture(PlayerTile? giver, bool giverIsStale,
        PlayerTile? receiver, bool receiverIsStale)
    {
        if (giver == null || (!SaysSomething(giver) && (receiver == null || !SaysSomething(receiver))))
        {
            return false;
        }

        if (receiver == null)
        {
            return true;
        }

        return !giverIsStale && receiverIsStale;
    }

    /// <summary>What a record of a square is worth trading for: something on it.</summary>
    private static bool SaysSomething(PlayerTile? known) =>
        known != null && (known.CityHere != null || known.Improvements.Count > 0);

    /// <summary>
    /// A copy of one civilisation's record of a square, for the other to keep. Never
    /// the same object: two civilisations that shared one record would go on editing
    /// each other's memory every time either was told about the ground again.
    /// </summary>
    private static PlayerTile CopyOf(PlayerTile known)
    {
        return new PlayerTile
        {
            CityHere = known.CityHere == null ? null : new CityInfo
            {
                Name = known.CityHere.Name,
                Size = known.CityHere.Size,
                OwnerId = known.CityHere.OwnerId
            },
            Improvements = known.Improvements
                .Select(built => new ConstructedImprovement
                {
                    Improvement = built.Improvement,
                    Level = built.Level,
                    Group = built.Group
                })
                .ToList()
        };
    }

    /// <summary>
    /// Files one civilisation's record of a square, growing the board's knowledge
    /// of it when the civilisation is new to that square.
    /// </summary>
    private static void Record(Tile tile, int civilizationId, PlayerTile copy)
    {
        var knowledge = tile.PlayerKnowledge;
        if (knowledge == null || knowledge.Length <= civilizationId)
        {
            var grown = new PlayerTile[civilizationId + 1];
            if (knowledge != null)
            {
                Array.Copy(knowledge, grown, knowledge.Length);
            }

            tile.PlayerKnowledge = grown;
        }

        tile.PlayerKnowledge![civilizationId] = copy;
    }


    /// <summary>
    /// Whether each of these two holds at least one advance the other lacks, which
    /// is what makes an exchange worth putting on the menu at all.
    /// </summary>
    private static bool EachHoldsSomethingTheOtherLacks(IGame game, Civilization a, Civilization b)
    {
        var advances = game.Rules?.Advances;
        if (advances == null)
        {
            return false;
        }

        return advances.Any(advance =>
            AdvanceFunctions.HasTech(a, advance.Index) && !AdvanceFunctions.HasTech(b, advance.Index)) &&
        advances.Any(advance =>
            AdvanceFunctions.HasTech(b, advance.Index) && !AdvanceFunctions.HasTech(a, advance.Index));
    }

    /// <summary>
    /// The mutual trade Civ II's parley asks for: each court takes what the other
    /// knows and keeps what it has. Unlike the one-way gift of knowledge nothing
    /// is given up, which is why it is offered only when both sides would gain.
    /// <para>
    /// Advances cross in ascending index order, so the same pair of civilisations
    /// always trades in the same sequence however the ruleset happens to hold them.
    /// </para>
    /// </summary>
    /// <returns>The indices that changed hands; empty when there was nothing to trade.</returns>
    public static List<int> ExchangeKnowledge(IGame game, Civilization a, Civilization b)
    {
        var exchanged = new List<int>();

        foreach (var advance in game.Rules.Advances.OrderBy(advance => advance.Index))
        {
            var index = advance.Index;
            var aHolds = AdvanceFunctions.HasTech(a, index);
            var bHolds = AdvanceFunctions.HasTech(b, index);

            // Both know it, or neither does: either way there is nothing to move,
            // and an advance neither side holds is never given to both.
            if (aHolds == bHolds)
            {
                continue;
            }
            var receiver = aHolds ? b : a;
            game.GiveAdvance(index, receiver);

            // GiveAdvance refuses an advance whose group the receiving leader has
            // barred. Recording such an index as exchanged would put something in
            // the log and on the screen that never happened.
            if (AdvanceFunctions.HasTech(receiver, index))
            {
                exchanged.Add(index);
            }
        }

        return exchanged;
    }

    /// <summary>
    /// Black marks against a civilisation's name. Civ II gives two for every
    /// treaty broken and lets one fade every twenty-four turns times the
    /// difficulty, so a reputation is slow to lose and slower to rebuild.
    /// </summary>
    public static int BlackMarks(Civilization civ) => civ.Betrayals;

    /// <summary>Black marks earned by one treaty broken, as in Civ II.</summary>
    public const int BlackMarksPerBetrayal = 2;

    /// <summary>
    /// The point at which nobody expects a civilisation to keep its word. Civ II
    /// puts it plainly: against an atrocious reputation the computer players feel
    /// no obligation to honour cease-fires or treaties either.
    /// </summary>
    public const int AtrociousReputation = 8;

    /// <summary>What a reputation is called, for the diplomacy screen.</summary>
    public static string ReputationName(Civilization civ) => BlackMarks(civ) switch
    {
        0 => "spotless",
        <= 2 => "honourable",
        <= 4 => "questionable",
        <= 6 => "dishonourable",
        < AtrociousReputation => "poor",
        _ => "atrocious"
    };

    /// <summary>
    /// Lets one black mark fade. Civ II uses twenty-four turns times the difficulty
    /// level, so a treacherous reign is remembered for a very long time on the
    /// harder levels.
    /// </summary>
    public static void FadeReputations(IGame game)
    {
        var period = 24 * Math.Max(1, game.DifficultyLevel);
        if (game.TurnNumber <= 0 || game.TurnNumber % period != 0)
        {
            return;
        }

        foreach (var civ in game.AllCivilizations.Where(civ => civ.Betrayals > 0))
        {
            civ.Betrayals--;
        }
    }

    /// <summary>
    /// Whether a computer civilisation would tear up a treaty and attack.
    /// <para>
    /// Civ II's computer players are not bound by their treaties, and this is the
    /// single most-reported thing about playing against them. What governs it is
    /// not their leader's temperament but the balance of power and the standing of
    /// the civilisation opposite: no attack comes while their attitude is above
    /// neutral, and below it they turn on the weak, and on anyone whose economy has
    /// eclipsed theirs. A civilisation whose own word is worthless gets no
    /// protection from a treaty at all.
    /// </para>
    /// </summary>
    public static bool WouldBreakTreaty(IGame game, Civilization aggressor, Civilization victim)
    {
        if (!UnderTreaty(aggressor, victim))
        {
            return true;
        }

        if (aggressor.PlayerType == PlayerType.Barbarians)
        {
            // The barbarians sign nothing and honour nothing.
            return true;
        }

        // A civilisation holding warheads it has gone out of its way to build is
        // not waiting for a reason. This is Civ II's most famous accident and it is
        // kept deliberately: Gandhi's India, having built the bomb, will use it on
        // people it is at peace with.
        if (Ai.AiPersonality.WantsTheBomb(aggressor) && HasWarheads(aggressor))
        {
            return game.Random.Next(100) < NuclearImpatience;
        }

        // Nobody else moves against a civilisation they still think well of.
        var attitude = Attitude(aggressor, victim);
        if (attitude > NeutralAttitude)
        {
            return false;
        }

        var strength = RelativeStrength(aggressor, victim);

        // Two temptations, both of them Civ II's: a neighbour too weak to hold what
        // they have, and a neighbour who has pulled so far ahead that waiting only
        // makes it worse.
        var opportunity = strength >= WeakEnoughToAttack;
        var jealousy = strength <= FarEnoughAheadToFear;
        var worthless = BlackMarks(victim) >= AtrociousReputation;

        if (!opportunity && !jealousy && !worthless)
        {
            return false;
        }

        // How far below neutral they have sunk decides how likely it is in any
        // given turn, so a treaty with a cooling neighbour buys time rather than
        // safety.
        var chance = Math.Clamp(NeutralAttitude - attitude, 1, 50);
        if (worthless)
        {
            chance *= 2;
        }

        return game.Random.Next(100) < chance;
    }

    /// <summary>
    /// The chance per turn that a nuclear power with warheads in hand decides a
    /// treaty is no longer interesting.
    /// </summary>
    private const int NuclearImpatience = 40;

    private static bool HasWarheads(Civilization civ) =>
        civ.Units.Any(unit => !unit.Dead && Ai.AiPersonality.IsNuclearMissile(unit.TypeDefinition));

    /// <summary>
    /// How much stronger the aggressor must be before a weak neighbour becomes a
    /// target, and how far ahead a rival must get before they are feared instead.
    /// </summary>
    private const double WeakEnoughToAttack = 1.5;
    private const double FarEnoughAheadToFear = 0.6;

    /// <summary>
    /// Whether a computer civilisation agrees to what is being put to it.
    /// <para>
    /// It weighs how it feels about the proposer against how the war is going: a
    /// civilisation that is losing will take a cease-fire it would otherwise
    /// refuse, and one that is winning will not. An alliance is asked of a friend
    /// or not at all, and an exchange of knowledge asks less of a friendship than
    /// a treaty does, since it costs the receiver nothing and leaves them knowing
    /// more.
    /// </para>
    /// </summary>
    public static bool WouldAccept(IGame game, Civilization proposer, Civilization receiver, Proposal proposal)
    {
        var attitude = Attitude(receiver, proposer);
        var standing = RelativeStrength(receiver, proposer);

        return proposal switch
        {
            // Losing badly is itself an argument.
            Proposal.CeaseFire => attitude >= CeaseFireAttitude || standing < 0.6,
            Proposal.Peace => attitude >= PeaceAttitude && standing < 1.6,
            Proposal.Alliance => attitude >= AllianceAttitude,
            Proposal.ShareWorldMaps => attitude >= WorldMapTradeAttitude,
            Proposal.ExchangeKnowledge => attitude >= ExchangeAttitude,
            // A court pays tribute when it is the weaker power, or when it dislikes
            // the demander enough to buy peace; an ally sends help when it thinks at
            // least well enough of the demander to trade knowledge; an apology is
            // always heard, costing nothing.
            Proposal.DemandTribute => standing < 1.0 || attitude < NeutralAttitude,
            Proposal.DemandHelp => attitude >= ExchangeAttitude,
            _ => true
        };
    }

    /// <summary>
    /// How one civilisation's forces compare with another's, as a ratio. Power
    /// ratings are recalculated every other turn; a civilisation with none yet is
    /// treated as an equal.
    /// </summary>
    private static double RelativeStrength(Civilization civ, Civilization other)
    {
        var mine = civ.PowerRating.LastOrDefault();
        var theirs = other.PowerRating.LastOrDefault();

        if (mine <= 0 || theirs <= 0)
        {
            return 1;
        }

        return (double)mine / theirs;
    }

    /// <summary>Something one civilisation can put to another.</summary>
    public enum Proposal
    {
        CeaseFire,
        Peace,
        Alliance,
        DeclareWar,
        GiveGold,
        GiveTechnology,
        ShareWorldMaps,
        ExchangeKnowledge,

        /// <summary>Gold demanded from a court that fears or dislikes the demander.</summary>
        DemandTribute,

        /// <summary>Help called on an ally.</summary>
        DemandHelp,

        /// <summary>An apology offered after an injury.</summary>
        Apologize
    }
}
