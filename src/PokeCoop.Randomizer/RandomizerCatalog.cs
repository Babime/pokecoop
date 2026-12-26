namespace PokeCoop.Randomizer;

public enum FieldKind { Bool, Choice, Int }

public sealed record RandomizerChoice(string Value, string Label);

public sealed record RandomizerField(
    string Key, string Group, string Label, string Help, FieldKind Kind, string Default,
    IReadOnlyList<RandomizerChoice> Choices, int Min, int Max, int[] Generations);

/// <summary>Tous les réglages présentés au joueur (générations 1 à 5).</summary>
public static class RandomizerCatalog
{
    public static IReadOnlyList<RandomizerField> Fields { get; } = Build();

    private static readonly Dictionary<string, RandomizerField> ByKey = Fields.ToDictionary(f => f.Key);

    public static RandomizerField? Find(string key) => ByKey.GetValueOrDefault(key);

    private static List<RandomizerField> Build()
    {
        var list = new List<RandomizerField>();
        var group = "";

        static int[] Gens(string g) => g.Select(c => c - '0').ToArray();
        void B(string key, string label, string help, bool def = false, string gens = "12345") =>
            list.Add(new(key, group, label, help, FieldKind.Bool, def ? "true" : "false", [], 0, 0, Gens(gens)));
        // options : "VALEUR=Libellé|VALEUR=Libellé" ; la première est la valeur par défaut sauf si "def" est donné.
        void C(string key, string label, string help, string options, string? def = null, string gens = "12345")
        {
            var choices = options.Split('|').Select(o => o.Split('=', 2)).Select(p => new RandomizerChoice(p[0], p[1])).ToArray();
            list.Add(new(key, group, label, help, FieldKind.Choice, def ?? choices[0].Value, choices, 0, 0, Gens(gens)));
        }
        void I(string key, string label, string help, int min, int max, int def = 0, string gens = "12345") =>
            list.Add(new(key, group, label, help, FieldKind.Int, def.ToString(), [], min, max, Gens(gens)));

        const string Unchanged = "UNCHANGED=Inchangé";
        const string TypeNames = "NONE=Au hasard|NORMAL=Normal|FIGHTING=Combat|FLYING=Vol|GRASS=Plante|WATER=Eau|FIRE=Feu|ROCK=Roche|GROUND=Sol|PSYCHIC=Psy|BUG=Insecte|DRAGON=Dragon|ELECTRIC=Électrik|GHOST=Spectre|POISON=Poison|ICE=Glace|STEEL=Acier|DARK=Ténèbres";

        group = "Général";
        B("limitPokemon", "Limiter les générations", "N'utilise que les Pokémon des générations cochées ci-dessous (au moins une doit exister dans le jeu).", gens: "2345");
        B("gen1", "Pokémon de la 1re génération", "Autorise les Pokémon de Kanto quand la limite est active.", true, "2345");
        B("gen2", "Pokémon de la 2e génération", "Autorise les Pokémon de Johto quand la limite est active.", true, "2345");
        B("gen3", "Pokémon de la 3e génération", "Autorise les Pokémon de Hoenn quand la limite est active.", true, "345");
        B("gen4", "Pokémon de la 4e génération", "Autorise les Pokémon de Sinnoh quand la limite est active.", true, "45");
        B("gen5", "Pokémon de la 5e génération", "Autorise les Pokémon d'Unys quand la limite est active.", true, "5");
        B("allowEvolutionaryRelatives", "Garder les familles d'évolution", "Autorise aussi les évolutions et pré-évolutions d'autres générations.", true, "2345");
        B("banIrregularAltFormes", "Bannir les formes spéciales", "Écarte les formes alternatives inhabituelles.", gens: "345");

        group = "Starters";
        C("startersMod", "Starters", "Choisit comment les trois Pokémon de départ sont remplacés.",
            $"{Unchanged}|CUSTOM=Choix personnalisé|COMPLETELY_RANDOM=Au hasard|RANDOM_WITH_TWO_EVOLUTIONS=Au hasard, avec deux évolutions|RANDOM_BASIC=Au hasard, forme de base");
        I("customStarter1", "Starter 1 (numéro du Pokédex)", "Utilisé avec le choix personnalisé ; 0 = au hasard.", 0, 649);
        I("customStarter2", "Starter 2 (numéro du Pokédex)", "Utilisé avec le choix personnalisé ; 0 = au hasard.", 0, 649);
        I("customStarter3", "Starter 3 (numéro du Pokédex)", "Utilisé avec le choix personnalisé ; 0 = au hasard.", 0, 649);
        C("startersTypeMod", "Types des starters", "Impose une règle sur les types des starters tirés au hasard.",
            "NONE=Libre|FIRE_WATER_GRASS=Feu, eau et plante|TRIANGLE=Triangle de types|UNIQUE=Types tous différents|SINGLE_TYPE=Un seul type");
        C("startersSingleType", "Type unique des starters", "Type commun quand la règle « un seul type » est choisie.", TypeNames);
        B("startersNoDualTypes", "Starters à un seul type", "Interdit les starters à double type.");
        B("startersNoLegendaries", "Pas de starter légendaire", "Interdit les légendaires parmi les starters.");
        I("startersBSTMinimum", "Total de stats minimum", "Les starters ont au moins ce total de stats de base ; 0 = pas de limite.", 0, 800);
        I("startersBSTMaximum", "Total de stats maximum", "Les starters ont au plus ce total de stats de base ; 0 = pas de limite.", 0, 800);
        B("randomizeStartersHeldItems", "Objet tenu au hasard", "Le starter tient un objet aléatoire.", gens: "234");
        B("banBadRandomStarterHeldItems", "Bannir les objets inutiles", "Évite les objets sans intérêt sur le starter.", gens: "234");

        group = "Pokémon sauvages";
        B("randomizeWildPokemon", "Randomiser les Pokémon sauvages", "Change les Pokémon rencontrés dans la nature.");
        C("wildPokemonZoneMod", "Répartition", "Définit à quelle échelle un même Pokémon est toujours remplacé par le même.",
            "ENCOUNTER_SET=Par zone de rencontre|NONE=Chaque emplacement au hasard|MAP=Par carte|NAMED_LOCATION=Par lieu|GAME=Même remplacement dans tout le jeu");
        B("splitWildZoneByEncounterTypes", "Séparer herbe, eau, pêche", "Traite chaque mode de rencontre à part.");
        B("similarStrengthEncounters", "Force proche", "Remplace chaque Pokémon par un autre de puissance comparable.");
        B("catchEmAllEncounters", "Attrapez-les tous", "Fait apparaître le plus grand nombre possible d'espèces différentes.");
        C("wildPokemonTypeMod", "Types par zone", "Règle les types des Pokémon d'une même zone.",
            "NONE=Libre|RANDOM_THEMES=Un thème de type par zone|KEEP_PRIMARY=Garder le type principal");
        B("keepWildTypeThemes", "Garder les zones à thème", "Les zones qui n'avaient qu'un type en gardent un.");
        C("wildPokemonEvolutionMod", "Stade d'évolution", "Limite le stade d'évolution des sauvages.",
            "NONE=Libre|BASIC_ONLY=Formes de base seulement|KEEP_STAGE=Même stade qu'à l'origine");
        B("keepWildEvolutionFamilies", "Garder les familles", "Une famille d'évolution est remplacée par une autre famille.");
        B("blockWildLegendaries", "Pas de légendaires sauvages", "Empêche les légendaires d'apparaître dans la nature.", true);
        B("useMinimumCatchRate", "Faciliter la capture", "Garantit un taux de capture minimal.");
        I("minimumCatchRateLevel", "Niveau de facilité de capture", "1 = un peu plus facile, 5 = capture presque assurée.", 1, 5, 1);
        I("wildLevelModifier", "Niveaux des sauvages (%)", "Augmente ou diminue leur niveau en pourcentage.", -50, 100);
        B("randomizeWildPokemonHeldItems", "Objets tenus au hasard", "Change les objets que les sauvages peuvent tenir.", gens: "2345");
        B("banBadRandomWildPokemonHeldItems", "Bannir les objets inutiles", "Évite les objets sans intérêt.", gens: "2345");
        B("useTimeBasedEncounters", "Rencontres selon l'heure ou la saison", "Randomise séparément chaque moment de la journée ou saison.", gens: "245");
        B("balanceShakingGrass", "Équilibrer les herbes remuantes", "Ajuste les niveaux des rencontres spéciales.", gens: "5");

        group = "Dresseurs";
        C("trainersMod", "Équipes des dresseurs", "Choisit comment les équipes des dresseurs, rivaux et boss sont remplacées.",
            $"{Unchanged}|RANDOM=Au hasard|DISTRIBUTED=Au hasard, bien réparties|MAINPLAYTHROUGH=Bien réparties sur l'aventure (5G)|TYPE_THEMED=Thème de type|TYPE_THEMED_ELITE4_GYMS=Thème pour arènes et Conseil 4|KEEP_THEMED=Garder les thèmes d'origine|KEEP_THEME_OR_PRIMARY=Garder thème ou type principal");
        B("rivalCarriesStarterThroughout", "Le rival garde son starter", "Le starter du rival le suit et évolue pendant toute l'aventure.");
        B("trainersUsePokemonOfSimilarStrength", "Force proche", "Remplace chaque Pokémon par un autre de puissance comparable.");
        B("trainersMatchTypingDistribution", "Respecter la répartition des types", "Les types rares le restent chez les dresseurs.");
        B("trainersBlockLegendaries", "Pas de légendaires", "Empêche les dresseurs d'utiliser des légendaires.", true);
        B("trainersUseLocalPokemon", "Pokémon locaux seulement", "Les dresseurs n'utilisent que des Pokémon trouvables dans le jeu.");
        B("trainersBlockEarlyWonderGuard", "Pas de Garde Mystik au début", "Évite des combats impossibles en début de partie.", true, "345");
        B("trainersAvoidDuplicates", "Éviter les doublons", "Évite deux fois le même Pokémon dans une équipe.");
        B("trainersEvolveTheirPokemon", "Faire évoluer leurs Pokémon", "Les Pokémon de haut niveau sont évolués.");
        I("trainersLevelModifier", "Niveaux des dresseurs (%)", "Augmente ou diminue leur niveau en pourcentage.", -50, 100);
        I("eliteFourUniquePokemonNumber", "Pokémon uniques du Conseil 4", "Nombre de Pokémon propres à chaque membre du Conseil 4.", 0, 2, gens: "345");
        I("additionalBossTrainerPokemon", "Pokémon en plus : boss", "Ajoute des Pokémon aux champions, au Conseil 4 et au Maître.", 0, 5, gens: "345");
        I("additionalImportantTrainerPokemon", "Pokémon en plus : rivaux", "Ajoute des Pokémon aux rivaux et personnages importants.", 0, 5, gens: "345");
        I("additionalRegularTrainerPokemon", "Pokémon en plus : dresseurs", "Ajoute des Pokémon aux dresseurs ordinaires.", 0, 5, gens: "345");
        B("diverseTypesForBossTrainers", "Types variés : boss", "Évite les équipes d'un seul type chez les boss.");
        B("diverseTypesForImportantTrainers", "Types variés : rivaux", "Évite les types répétés chez les rivaux.");
        B("diverseTypesForRegularTrainers", "Types variés : dresseurs", "Évite les types répétés chez les dresseurs ordinaires.");
        B("betterBossTrainerMovesets", "Meilleures attaques : boss", "Les boss ont des attaques mieux choisies.", gens: "345");
        B("betterImportantTrainerMovesets", "Meilleures attaques : rivaux", "Les rivaux ont des attaques mieux choisies.", gens: "345");
        B("betterRegularTrainerMovesets", "Meilleures attaques : dresseurs", "Les dresseurs ont des attaques mieux choisies.", gens: "345");
        B("randomizeHeldItemsForBossTrainerPokemon", "Objets tenus : boss", "Les Pokémon des boss tiennent un objet.", gens: "345");
        B("randomizeHeldItemsForImportantTrainerPokemon", "Objets tenus : rivaux", "Les Pokémon des rivaux tiennent un objet.", gens: "345");
        B("randomizeHeldItemsForRegularTrainerPokemon", "Objets tenus : dresseurs", "Les Pokémon des dresseurs tiennent un objet.", gens: "345");
        B("consumableItemsOnlyForTrainerPokemon", "Seulement des objets à usage unique", "Limite les objets tenus aux consommables.", gens: "345");
        B("sensibleItemsOnlyForTrainerPokemon", "Seulement des objets utiles", "Choisit des objets adaptés au Pokémon.", gens: "345");
        B("highestLevelOnlyGetsItemsForTrainerPokemon", "Objet pour le plus fort seulement", "Seul le Pokémon de plus haut niveau tient un objet.", gens: "345");
        B("randomizeTrainerNames", "Noms des dresseurs au hasard", "Change les noms des dresseurs.");
        B("randomizeTrainerClassNames", "Catégories de dresseurs au hasard", "Change les titres comme « Gamin » ou « Topdresseur ».");
        B("shinyChance", "Chance de chromatiques", "Certains Pokémon adverses peuvent être chromatiques.", gens: "345");

        group = "Statiques et cadeaux";
        C("staticPokemonMod", "Statiques et cadeaux", "Remplace les Pokémon fixes : légendaires, cadeaux, fossiles.",
            $"{Unchanged}|RANDOM_MATCHING=Légendaire contre légendaire|COMPLETELY_RANDOM=Au hasard|SIMILAR_STRENGTH=Force proche");
        B("limitMainGameLegendaries", "Limiter les légendaires de l'histoire", "Évite un légendaire trop fort pendant l'aventure principale.", gens: "345");
        B("limit600", "Limiter à 600 de stats", "Évite les statiques dépassant 600 de total.");
        I("staticLevelModifier", "Niveaux des statiques (%)", "Augmente ou diminue leur niveau en pourcentage.", -50, 100);
        B("correctStaticMusic", "Adapter la musique", "La musique du combat suit le nouveau Pokémon.", gens: "345");

        group = "Stats";
        C("bstMod", "Total des stats de base", "Modifie la puissance globale de chaque Pokémon.",
            $"{Unchanged}|RANDOM_BUFF_NERF=Bonus ou malus au hasard|SHUFFLE=Mélangé entre Pokémon|RANDOM=Au hasard");
        I("bstBuffNerfMaxPercentage", "Bonus ou malus maximal (%)", "Ampleur maximale du bonus ou malus.", 0, 100, 10);
        B("bstFollowEvolutions", "Total suivant les évolutions", "Une famille garde une progression cohérente.");
        B("bstShuffleSwapLegendaries", "Mélanger aussi les légendaires", "Les légendaires participent au mélange des totaux.");
        C("baseStatisticsMod", "Répartition des stats", "Redistribue PV, Attaque, Défense, etc.",
            $"{Unchanged}|SHUFFLE=Mélangée|RANDOM=Au hasard");
        B("baseStatsFollowEvolutions", "Stats suivant les évolutions", "Les évolutions gardent le profil de leur base.");
        B("assignEvoStatsRandomly", "Gains d'évolution au hasard", "Les points gagnés en évoluant sont répartis au hasard.");
        B("updateBaseStats", "Stats des jeux récents", "Applique les stats revues par les générations suivantes.");
        I("updateBaseStatsToGeneration", "Stats de la génération", "Génération dont les stats sont reprises.", 6, 9, 9);
        B("standardizeEXPCurves", "Uniformiser l'expérience", "Tous les Pokémon montent au même rythme.");
        C("selectedEXPCurve", "Courbe d'expérience", "Rythme commun quand l'expérience est uniformisée.",
            "MEDIUM_FAST=Moyenne rapide|FAST=Rapide|MEDIUM_SLOW=Moyenne lente|SLOW=Lente|ERRATIC=Erratique|FLUCTUATING=Fluctuante");
        C("expCurveMod", "Exceptions d'expérience", "Indique quels légendaires gardent la courbe lente.",
            "LEGENDARIES=Légendaires lents|STRONG_LEGENDARIES=Seuls les plus forts lents|ALL=Aucune exception");

        group = "Types";
        C("speciesTypesMod", "Types des Pokémon", "Change les types de chaque espèce.",
            $"{Unchanged}|RANDOM_FOLLOW_EVOLUTIONS=Au hasard, suivant les évolutions|COMPLETELY_RANDOM=Totalement au hasard");
        B("dualTypeOnly", "Toujours deux types", "Chaque Pokémon reçoit un double type.");

        group = "Talents";
        C("abilitiesMod", "Talents", "Donne des talents au hasard.", $"{Unchanged}|RANDOMIZE=Au hasard", gens: "345");
        B("allowWonderGuard", "Autoriser Garde Mystik", "Garde Mystik peut être tiré.", true, "345");
        B("abilitiesFollowEvolutions", "Talents suivant les évolutions", "Une famille garde les mêmes talents.", gens: "345");
        B("banTrappingAbilities", "Bannir les talents qui retiennent", "Écarte Piège Sable, Marque Ombre, Magnépiège.", gens: "345");
        B("banNegativeAbilities", "Bannir les talents négatifs", "Écarte les talents qui pénalisent leur porteur.", gens: "345");
        B("banBadAbilities", "Bannir les talents inutiles", "Écarte les talents presque sans effet.", gens: "345");
        B("weighDuplicateAbilitiesTogether", "Regrouper les talents jumeaux", "Des talents identiques ne comptent qu'une fois au tirage.", gens: "345");
        B("ensureTwoAbilities", "Toujours deux talents", "Chaque espèce a deux talents différents.", gens: "345");

        group = "Évolutions";
        C("evolutionsMod", "Évolutions", "Change en quoi les Pokémon évoluent.",
            $"{Unchanged}|RANDOM=Au hasard|RANDOM_EVERY_LEVEL=Une nouvelle espèce à chaque niveau");
        B("evosSimilarStrength", "Force proche", "L'évolution tirée a une puissance comparable à l'originale.");
        B("evosSameTyping", "Garder le type", "L'évolution partage un type avec la base.");
        B("evosMaxThreeStages", "Trois stades au maximum", "Évite les chaînes d'évolution sans fin.");
        B("evosForceChange", "Forcer un changement", "Aucune évolution ne reste comme à l'origine.");
        B("evosForceGrowth", "Toujours plus fort", "Une évolution a toujours de meilleures stats.");
        B("evosNoConvergence", "Pas d'évolutions communes", "Deux Pokémon n'évoluent pas vers le même.");
        B("adjustEvolutionLevels", "Ajuster les niveaux d'évolution", "Le niveau requis dépend de la puissance obtenue.");
        B("changeImpossibleEvolutions", "Évolutions sans échange", "Les évolutions par échange deviennent possibles seul.", true);
        B("estimateLevelForEvolutionImprovements", "Niveaux estimés", "Choisit le niveau de remplacement selon la puissance du Pokémon.");
        B("makeEvolutionsEasier", "Évolutions plus faciles", "Abaisse les niveaux et conditions trop élevés.");
        I("makeEvolutionsEasierLvl", "Niveau d'évolution maximal", "Niveau visé par les évolutions plus faciles.", 20, 65, 40);
        B("removeTimeBasedEvolutions", "Évolutions sans horaire", "Supprime les conditions de jour ou de nuit.", gens: "2345");

        group = "Attaques apprises";
        C("movesetsMod", "Attaques apprises par niveau", "Change les attaques que les Pokémon apprennent.",
            $"{Unchanged}|RANDOM_PREFER_SAME_TYPE=Au hasard, plutôt du même type|COMPLETELY_RANDOM=Totalement au hasard|METRONOME_ONLY=Métronome uniquement");
        B("startWithGuaranteedMoves", "Plusieurs attaques au départ", "Chaque Pokémon commence avec plusieurs attaques.");
        I("guaranteedMoveCount", "Nombre d'attaques au départ", "Entre 2 et 4.", 2, 4, 2);
        B("reorderDamagingMoves", "Attaques de plus en plus fortes", "Les attaques offensives arrivent par puissance croissante.");
        B("movesetsForceGoodDamaging", "Garantir de bonnes attaques", "Une part des attaques apprises fait de vrais dégâts.");
        I("movesetsGoodDamagingPercent", "Part de bonnes attaques (%)", "Pourcentage d'attaques offensives correctes.", 0, 100, 30);
        B("blockBrokenMovesetMoves", "Bannir les attaques déséquilibrées", "Écarte Sonicboom, Draco-Rage et les attaques trop puissantes.");
        B("evolutionMovesForAll", "Attaque à chaque évolution", "Chaque évolution apprend une nouvelle attaque.", gens: "5");

        group = "Attaques";
        B("randomizeMovePowers", "Puissance au hasard", "Change la puissance des attaques.");
        B("randomizeMoveAccuracies", "Précision au hasard", "Change la précision des attaques.");
        B("randomizeMovePPs", "PP au hasard", "Change le nombre d'utilisations.");
        B("randomizeMoveTypes", "Type au hasard", "Change le type des attaques.");
        B("randomizeMoveCategory", "Physique ou spéciale au hasard", "Change la catégorie des attaques.", gens: "45");
        B("randomizeMoveNames", "Noms au hasard", "Invente de nouveaux noms d'attaques.");
        B("updateMoves", "Attaques des jeux récents", "Applique les valeurs revues par les générations suivantes.");
        I("updateMovesToGeneration", "Attaques de la génération", "Génération dont les valeurs sont reprises.", 2, 9, 9);

        group = "CT et CS";
        C("tmsMod", "Contenu des CT", "Change l'attaque contenue dans chaque CT.", $"{Unchanged}|RANDOM=Au hasard");
        C("tmsHmsCompatibilityMod", "Qui peut apprendre les CT et CS", "Change la compatibilité des Pokémon.",
            $"{Unchanged}|RANDOM_PREFER_TYPE=Au hasard, plutôt selon le type|COMPLETELY_RANDOM=Totalement au hasard|FULL=Tout le monde apprend tout");
        B("tmLevelUpMoveSanity", "Cohérence avec les niveaux", "Un Pokémon peut apprendre en CT ce qu'il apprend par niveau.");
        B("tmsFollowEvolutions", "Suivre les évolutions", "Une évolution garde la compatibilité de sa base.");
        B("keepFieldMoveTMs", "Garder les CT de terrain", "Les CT utiles hors combat ne changent pas.");
        B("fullHMCompat", "CS pour tous", "Tous les Pokémon peuvent apprendre les CS.");
        B("tmsForceGoodDamaging", "Garantir de bonnes CT", "Une part des CT fait de vrais dégâts.");
        I("tmsGoodDamagingPercent", "Part de bonnes CT (%)", "Pourcentage de CT offensives correctes.", 0, 100, 30);
        B("blockBrokenTMMoves", "Bannir les attaques déséquilibrées", "Écarte les attaques trop fortes des CT.");

        group = "Maîtres des capacités";
        C("moveTutorMovesMod", "Attaques enseignées", "Change ce qu'enseignent les maîtres des capacités.", $"{Unchanged}|RANDOM=Au hasard", gens: "2345");
        C("moveTutorsCompatibilityMod", "Qui peut apprendre", "Change la compatibilité avec les maîtres.",
            $"{Unchanged}|RANDOM_PREFER_TYPE=Au hasard, plutôt selon le type|COMPLETELY_RANDOM=Totalement au hasard|FULL=Tout le monde apprend tout", gens: "2345");
        B("tutorLevelUpMoveSanity", "Cohérence avec les niveaux", "Un Pokémon peut apprendre auprès du maître ce qu'il apprend par niveau.", gens: "2345");
        B("tutorFollowEvolutions", "Suivre les évolutions", "Une évolution garde la compatibilité de sa base.", gens: "2345");
        B("keepFieldMoveTutors", "Garder les attaques de terrain", "Les attaques utiles hors combat ne changent pas.", gens: "2345");
        B("tutorsForceGoodDamaging", "Garantir de bonnes attaques", "Une part des attaques enseignées fait de vrais dégâts.", gens: "2345");
        I("tutorsGoodDamagingPercent", "Part de bonnes attaques (%)", "Pourcentage d'attaques offensives correctes.", 0, 100, 30, "2345");
        B("blockBrokenTutorMoves", "Bannir les attaques déséquilibrées", "Écarte les attaques trop fortes.", gens: "2345");

        group = "Échanges";
        C("inGameTradesMod", "Échanges avec les personnages", "Change les Pokémon échangés dans le jeu.",
            $"{Unchanged}|RANDOMIZE_GIVEN=Pokémon reçu au hasard|RANDOMIZE_GIVEN_AND_REQUESTED=Reçu et demandé au hasard");
        B("randomizeInGameTradesNicknames", "Surnoms au hasard", "Change le surnom du Pokémon reçu.");
        B("randomizeInGameTradesOTs", "Dresseur d'origine au hasard", "Change le nom du dresseur d'origine.", gens: "2345");
        B("randomizeInGameTradesIVs", "IV au hasard", "Change les valeurs cachées du Pokémon reçu.", gens: "2345");
        B("randomizeInGameTradesItems", "Objet tenu au hasard", "Change l'objet tenu par le Pokémon reçu.", gens: "2345");

        group = "Objets au sol";
        C("fieldItemsMod", "Objets à ramasser", "Change les objets trouvés sur le terrain.",
            $"{Unchanged}|SHUFFLE=Mélangés|RANDOM=Au hasard|RANDOM_EVEN=Au hasard, répartis équitablement");
        B("banBadRandomFieldItems", "Bannir les objets inutiles", "Évite les objets sans intérêt.");

        group = "Boutiques";
        C("shopItemsMod", "Articles des boutiques", "Change ce que vendent les boutiques spécialisées.", $"{Unchanged}|SHUFFLE=Mélangés|RANDOM=Au hasard");
        B("banBadRandomShopItems", "Bannir les objets inutiles", "Évite les objets sans intérêt.");
        B("banRegularShopItems", "Pas d'articles courants", "Évite de doubler les objets vendus partout.");
        B("banOPShopItems", "Pas d'objets trop puissants", "Écarte les objets qui cassent l'équilibre ou l'économie.");
        B("guaranteeEvolutionItems", "Objets d'évolution garantis", "Les objets d'évolution restent achetables.");
        B("guaranteeXItems", "Objets de combat garantis", "Attaque +, Défense +, etc. restent achetables.");
        B("balanceShopPrices", "Prix équilibrés", "Ajuste les prix des objets mis en vente.");
        B("addCheapRareCandiesToShops", "Super Bonbons pas chers", "Ajoute des Super Bonbons à bas prix.", gens: "345");

        group = "Ramassage";
        C("pickupItemsMod", "Talent Ramassage", "Change les objets obtenus avec Ramassage.", $"{Unchanged}|RANDOM=Au hasard", gens: "345");
        B("banBadRandomPickupItems", "Bannir les objets inutiles", "Évite les objets sans intérêt.", gens: "345");

        group = "Efficacité des types";
        C("typeEffectivenessMod", "Table des types", "Change quels types sont forts contre quels types.",
            $"{Unchanged}|RANDOM=Au hasard|RANDOM_BALANCED=Au hasard, équilibrée|KEEP_IDENTITIES=Au hasard, en gardant l'esprit|INVERSE=Inversée");
        B("inverseTypesRandomImmunities", "Immunités au hasard", "En table inversée, ajoute des immunités au hasard.");
        B("updateTypeEffectiveness", "Table des jeux récents", "Applique la table de la 6e génération.");

        group = "Palettes";
        C("pokemonPalettesMod", "Couleurs des Pokémon", "Change les couleurs des Pokémon.", $"{Unchanged}|RANDOM=Au hasard", gens: "12345");
        B("pokemonPalettesFollowTypes", "Couleurs selon le type", "Les couleurs évoquent le type du Pokémon.");
        B("pokemonPalettesFollowEvolutions", "Couleurs suivant les évolutions", "Une famille garde des couleurs proches.");
        B("pokemonPalettesShinyFromNormal", "Chromatiques d'après l'original", "La version chromatique reprend les couleurs normales d'origine.", gens: "345");

        group = "Bonus et confort";
        B("randomizeIntroMon", "Pokémon de l'introduction", "Change le Pokémon montré au début du jeu.");
        foreach (var t in Tweak.All)
            B("tweak." + t.Id, t.Label, t.Help, gens: t.Generations);

        return list;
    }
}

/// <summary>Petites modifications « MiscTweak » de l'outil ; Bit = valeur dans la chaîne de réglages.</summary>
internal sealed record Tweak(int Bit, string Id, string Generations, string Label, string Help)
{
    public static readonly Tweak[] All =
    [
        new(3, "fastestText", "12345", "Texte le plus rapide", "Les dialogues défilent à la vitesse maximale."),
        new(18, "runWithoutRunningShoes", "345", "Courir dès le début", "Pas besoin d'attendre les Chaussures de Sport."),
        new(4, "runningShoes", "3", "Courir à l'intérieur", "La course fonctionne aussi dans les bâtiments."),
        new(19, "fasterHpAndExpBars", "4", "Barres de PV et d'EXP rapides", "Les jauges se remplissent plus vite."),
        new(23, "reusableTMs", "1234", "CT réutilisables", "Les CT ne disparaissent plus après usage."),
        new(24, "forgettableHMs", "12345", "CS oubliables", "Les attaques CS peuvent être remplacées."),
        new(8, "fastEggHatching", "2345", "Éclosion rapide", "Les œufs éclosent presque aussitôt."),
        new(7, "nationalDex", "345", "Pokédex national au début", "Le Pokédex complet est disponible dès le départ."),
        new(25, "noEVYields", "345", "Aucun gain d'EV", "Les combats ne donnent plus de points d'effort."),
        new(16, "balanceStaticLevels", "35", "Niveaux des statiques équilibrés", "Lisse le niveau de certains Pokémon fixes ou cadeaux."),
        new(12, "luckyEgg", "2345", "Bannir l'Œuf Chance", "Aucun objet aléatoire ne sera l'Œuf Chance."),
        new(13, "freeLuckyEgg", "5", "Pas d'Œuf Chance offert", "Retire l'Œuf Chance donné gratuitement."),
        new(14, "maniacItems", "5", "Bannir les objets à revendre", "Écarte les gros objets de valeur du Maniaque."),
        new(9, "forceChallengeMode", "5", "Mode Défi forcé", "Active le mode difficile de Noir 2 et Blanc 2."),
        new(22, "disableLowHpMusic", "5", "Couper l'alarme de PV bas", "Plus de musique d'urgence en combat."),
        new(0, "bwPatch", "12", "Gain d'EXP façon Noir/Blanc", "Applique le correctif d'expérience."),
        new(10, "lowerCaseNames", "1234", "Noms en minuscules", "Écrit « Bulbizarre » au lieu de « BULBIZARRE »."),
        new(5, "pcPotion", "13", "Objet du PC au hasard", "Change la Potion rangée dans le PC au départ."),
        new(11, "catchingTutorial", "1234", "Tutoriel de capture au hasard", "Change le Pokémon de la démonstration."),
        new(20, "fastDistortionWorld", "4", "Monde Distorsion rapide", "Accélère ce passage de Platine."),
        new(21, "updateRotomFormeTyping", "4", "Types des formes de Motisma", "Applique les types des jeux suivants."),
        new(1, "nerfXAcc", "1", "Précision + affaiblie", "Corrige l'objet Précision + de la 1re génération."),
        new(2, "critRateFix", "1", "Coups critiques corrigés", "Corrige le calcul des coups critiques."),
        new(6, "pikachuEvo", "1", "Pikachu peut évoluer", "Autorise l'évolution dans Pokémon Jaune."),
    ];
}
