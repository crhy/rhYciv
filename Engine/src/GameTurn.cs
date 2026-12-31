using System;
using System.Linq;
using RhyCiv.Engine.Advances;
using RhyCiv.Engine.Enums;
using RhyCiv.Engine.Production;
using Model.Constants;
using Model.Core.Cities;
using Model.Core.Player;

namespace RhyCiv.Engine
{
    public static class GameTurn
    {
        /// <summary>
        /// Updates the stats of all cities for the active player's turn.
        /// </summary>
        /// <param name="game">The game instance.</param>
        /// <param name="player">The active player.</param>
        /// <remarks>
        /// This method performs the following actions for each city:
        /// - Updates food storage and city size based on surplus/deficit
        /// - Handles civil disorder and "We Love the King Day" events
        /// - Manages production and item completion
        /// - Collects taxes and pays for city improvements
        /// - Contributes to research progress
        /// </remarks>
        public static void CitiesTurn(this Game game, IPlayer player)
        {
            var activeCiv = game.GetActiveCiv;
            var rules = game.Rules;
            
            var foodRows = rules.Cosmic.RowsFoodBox;
            var shieldRows = rules.Cosmic.RowsShieldBox;

            // A city that starves to nothing removes itself from this list, so walk a
            // snapshot: enumerating the live collection threw the moment any city was
            // lost to famine during its owner's turn.
            foreach (var city in activeCiv.Cities.ToList())
            {
                if (city.Size <= 0 || !activeCiv.Cities.Contains(city))
                {
                    continue;
                }

                city.ImprovementSold = false;
                city.ProductionChanged = false;

                // One turn of production belongs to a city at its founding even if
                // it starts in disorder (#166). The grant is decided the first time
                // the city is processed, whichever way that turn goes, so a city
                // that is merely at risk on turn one and only riots later gets no
                // second free turn.
                var firstTurnProduction = city.FirstTurnProductionDue;
                city.FirstTurnProductionDue = false;

                // Change food in storage
                city.FoodInStorage += city.SurplusHunger;

                var shields = city.Production;

                //TODO: Combine these calls
                var tax = city.GetTax();
                var science = city.GetScience();

                // Change city size
                if (city.FoodInStorage < 0)
                {
                    city.FoodInStorage = 0;
                    Starve(game, city, player);
                }
                else if (city.SurplusHunger < 0 && city.FoodInStorage + city.SurplusHunger < 0)
                {
                    player.FoodShortage(city);
                }
                else
                {
                    var maxFood = (city.Size + 1) * foodRows;
                    if (city.FoodInStorage >= maxFood)
                    {
                        if (city.CanGrow(rules))
                        {
                            // GrowCity reports the square itself, so the size drawn
                            // beside the city's name follows it up.
                            city.GrowCity(game);
                            city.ResetFoodStorage(foodRows);
                        }
                        else
                        {
                            // Civ II keeps the food box full and stalls the city
                            // until an Aqueduct / Sewer System is built.
                            city.FoodInStorage = maxFood;
                            player.CityGrowthHalted(city);
                        }
                    }
                }

                var happiness = city.CalculateHappiness(game);
                if (happiness.UnhappyCitizens > 0)
                {
                    if (city.WeLoveKingDay)
                    {
                        player.WeLoveTheKingCanceled(city);
                        city.WeLoveKingDay = false;
                    }

                    if (happiness.IsInDisorder)
                    {
                        player.CivilDisorder(city);
                        city.CivilDisorder = true;
                        if (!firstTurnProduction)
                        {
                            continue;
                        }

                        // The founding turn falls through once so its shields are
                        // banked below; tax, science and upkeep are still skipped
                        // further down, before they are collected.
                    }
                    else if (city.CivilDisorder)
                    {
                        city.CivilDisorder = false;
                        player.OrderRestored(city);
                    }

                }
                else
                {
                    if (city.CivilDisorder)
                    {
                        city.CivilDisorder = false;
                        player.OrderRestored(city);
                    }

                    if (happiness.CanCelebrate(city.Size))
                    {
                        if (!city.WeLoveKingDay)
                        {
                            player.WeLoveTheKingStarted(city);
                        }

                        city.WeLoveKingDay = true;
                    }
                }

                if (!ProductionPossibilities.ProductionValid(city))
                {
                    var newItem = ProductionPossibilities.AutoNext(city);

                    player.CantProduce(city, newItem);

                    if (newItem != null)
                    {
                        city.ItemInProduction = newItem;
                    }
                }

                var shieldsBefore = city.ShieldsProgress;
                city.ShieldsProgress += DifficultyRules.ShieldsBanked(game, city, shields);

                // Scaffolds going up, and a rival about to win the race. Reported
                // from here because this is the only place the work actually
                // advances, and reported as crossings of a mark so each piece of
                // news arrives exactly once.
                WonderProgress.ReportProgress(game, city, shieldsBefore);


                // RULES.txt costs are already shields: Warriors 10, Temple 40,
                // Cure for Cancer 600, exactly as Civ II charges. Multiplying by the
                // shield box's row count made everything ten times its price, so a
                // city producing a handful of shields a turn never finished anything.
                if (city.ShieldsProgress >= DifficultyRules.ProductionCost(game, city, city.ItemInProduction.Cost))
                {
                    var completedWonder = WonderProgress.WonderUnderConstruction(city);
                    if (city.ItemInProduction.CompleteProduction(city, rules))
                    {
                        city.ShieldsProgress = 0;

                        var government = rules.Governments[city.Owner.Government];
                        city.SetUnitSupport(government);
                        city.CalculateOutput(city.Owner.Government, game);

                        // Something has appeared on the square, and building a
                        // settler has taken a citizen off the city as well, so the
                        // map's idea of this tile is out of date either way. Without
                        // this a city that made a settler kept its old size beside
                        // its name until the next time the square happened to be
                        // redrawn.
                        game.UpdateTiles([city.Location]);

                        GrantWonderCompletionAdvances(game, city, player);

                        var completed = city.ItemInProduction;
                        player.CityProductionComplete(city);

                        // A building cannot be built twice. Leaving it in production
                        // meant next turn found it invalid, said so, and swapped in
                        // something the player never chose (#185). The player
                        // hears it was built and can change what follows; a
                        // computer player has already chosen for itself above.
                        if (ReferenceEquals(city.ItemInProduction, completed) &&
                            !ProductionPossibilities.ProductionValid(city))
                        {
                            city.ItemInProduction = ProductionPossibilities.DefaultNext(city) ?? completed;
                        }

                        // A wonder is the world's business, not just its owner's:
                        // everybody hears about it, nobody can build it again, and
                        // whoever was racing for it has lost.
                        if (completedWonder != null)
                        {
                            WonderProgress.Completed(game, city, completedWonder);
                        }
                    }
                }

                if (happiness.IsInDisorder)
                {
                    // Reached only on the founding turn's one fall-through: the
                    // shields above are kept, and the city's income still stops
                    // with the riot as it does on every other turn in disorder.
                    continue;
                }

                activeCiv.Money += tax;

                foreach (var cityImprovement in city.Improvements)
                {
                    // A. Smith's Trading Co. covers every building that costs one gold.
                    if (WonderFunctions.PaysUpkeepFor(activeCiv, cityImprovement.Upkeep))
                    {
                        continue;
                    }

                    if (cityImprovement.Upkeep > 0)
                    {
                        if (activeCiv.Money >= cityImprovement.Upkeep)
                        {
                            activeCiv.Money -= cityImprovement.Upkeep;
                        }
                        else
                        {
                            //Sell it !!
                            city.SellImprovement(cityImprovement);
                            activeCiv.Money += cityImprovement.GetSaleValue(rules);
                            player.CantMaintain(city, cityImprovement);
                        }
                    }
                }

                if (science > 0)
                {
                    activeCiv.Science += science;
                }
            }

            PollutionFunctions.ResolveCityPollution(game, activeCiv, player);

            ResolveResearch(game, player);
        }

        /// <summary>
        /// A city whose food store has run dry.
        /// <para>
        /// Civ II eats a settler before it eats a citizen: a city supporting
        /// Settlers or Engineers disbands one of them, and only loses a population
        /// point when it has none to give up. That is what makes over-building
        /// settlers survivable, and it was missing -- the city went straight to
        /// losing a citizen while the settlers that were eating its food carried on
        /// as though nothing had happened.
        /// </para>
        /// </summary>
        private static void Starve(Game game, City city, IPlayer player)
        {
            var settler = city.SupportedUnits
                .FirstOrDefault(unit => !unit.Dead && unit.AiRole == AiRoleType.Settle);

            if (settler == null)
            {
                city.ShrinkCity(game);
                game.UpdateTiles([city.Location]);
                player.CityDecrease(city);
                return;
            }

            settler.Dead = true;
            city.SetUnitSupport(game.Rules.Governments[city.Owner.Government]);
            city.CalculateOutput(city.Owner.Government, game);
            player.UnitLost(settler, null);
        }

        /// <summary>
        /// Civ II's Darwin's Voyage delivers two immediate technology advances the
        /// moment it is completed. It is a one-off, so it is resolved here at the
        /// point of construction rather than from a per-turn hook.
        /// </summary>
        private static void GrantWonderCompletionAdvances(Game game, City city, IPlayer player)
        {
            if (city.ItemInProduction is not BuildingProductionOrder
                {
                    Improvement.Type: (int)ImprovementType.DarwinVoyage
                })
            {
                return;
            }

            for (var i = 0; i < 2; i++)
            {
                var options = AdvanceFunctions.CalculateAvailableResearch(game, city.Owner);
                if (options.Count == 0)
                {
                    break;
                }

                var advance = options
                    .OrderByDescending(a => a.AIvalue)
                    .ThenBy(a => a.Index)
                    .First();

                game.GiveAdvance(advance.Index, city.Owner);
                player.NotifyAdvanceResearched(advance.Index);
            }
        }

        private static void ResolveResearch(Game game, IPlayer player)
        {
            var activeCiv = game.GetActiveCiv;
            if (activeCiv.Cities.Count == 0)
            {
                return;
            }

            if (activeCiv.ReseachingAdvance < 0)
            {
                var researchPossibilities = AdvanceFunctions.CalculateAvailableResearch(game, activeCiv);
                if (researchPossibilities.Count > 0)
                {
                    player.SelectNewAdvance(researchPossibilities);
                }
                return;
            }

            var currentScienceCost = AdvanceFunctions.CalculateScienceCost(game, activeCiv);
            if (currentScienceCost > 0 && activeCiv.Science >= currentScienceCost)
            {
                var completedAdvance = activeCiv.ReseachingAdvance;
                game.GiveAdvance(completedAdvance, activeCiv);
                activeCiv.Science = Math.Max(0, activeCiv.Science - currentScienceCost);

                // The first civilisation to discover Philosophy takes two
                // advances with it for free, and every other civilisation is
                // told somebody got there first. Both belong at the
                // completed-advance moment rather than inside GiveAdvance:
                // Philosophy taken with a diplomat or kept from a conquered
                // city neither pays out nor speaks. Whether the advance was
                // already in somebody else's hands before this completion
                // decides which of the two happens: a first discovery pays
                // and tells the world, anything later -- a second discovery,
                // or an older save that knows the advance but not who found
                // it -- only tells the civilisation that just completed it,
                // naming nobody the record cannot identify.
                if (game.IsPhilosophy(completedAdvance))
                {
                    var philosophy = AdvanceFunctions.PhilosophyIndex(game.Rules);
                    var alreadyKnown = philosophy is not null && game.AllCivilizations.Any(other =>
                        other.Id != activeCiv.Id && other.Alive &&
                        AdvanceFunctions.HasTech(other, philosophy.Value));

                    if (!alreadyKnown && game.PhilosophyDiscoveredBy(activeCiv))
                    {
                        game.PhilosophyFreeAdvanceGrant(activeCiv);
                        foreach (var other in game.AllCivilizations)
                        {
                            if (other.Id == activeCiv.Id || !other.Alive)
                            {
                                continue;
                            }

                            if (game.PhilosophyDiscoveredNotice(other) is { } notice)
                            {
                                game.Players[other.Id].AdvanceDiscoveredByRival(notice);
                            }
                        }
                    }
                    else if (game.PhilosophyDiscoveredNotice(activeCiv) is { } notice)
                    {
                        player.AdvanceDiscoveredByRival(notice);
                    }
                }

                // What to research next has to be worked out after the advance is
                // granted, so its own unlocks are on the list. Both of these push a
                // window and the last one pushed is the one the player meets first,
                // so the discovery goes second: announce the advance, then ask what
                // follows it, rather than asking before saying what was found.
                var researchPossibilities = AdvanceFunctions.CalculateAvailableResearch(game, activeCiv);
                if (researchPossibilities.Count > 0)
                {
                    player.SelectNewAdvance(researchPossibilities);
                }

                player.NotifyAdvanceResearched(completedAdvance);
            }
        }
    }
}
