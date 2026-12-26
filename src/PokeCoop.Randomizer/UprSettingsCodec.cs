using System.Buffers.Binary;
using System.Text;

namespace PokeCoop.Randomizer;

/// <summary>
/// Portage du format de Settings.java (UPR-FVX v1.6.3, version 429) :
/// "429" + base64(69 octets de réglages, longueur + nom de ROM, CRC32 gros-boutiste, 4 zéros).
/// </summary>
internal static class UprSettingsCodec
{
    public const int Version = 429;
    private const int DataLength = 69;

    private static readonly string[] Types =
    [
        "NORMAL", "FIGHTING", "FLYING", "GRASS", "WATER", "FIRE", "ROCK", "GROUND", "PSYCHIC", "BUG",
        "DRAGON", "ELECTRIC", "GHOST", "POISON", "ICE", "STEEL", "DARK", "FAIRY",
    ];

    // Ordre de ExpCurve.fromByte.
    private static readonly string[] ExpCurves = ["MEDIUM_FAST", "ERRATIC", "FLUCTUATING", "MEDIUM_SLOW", "FAST", "SLOW"];

    // Booléens : "octet.bit=clé".
    private static readonly (int Byte, int Bit, string Key)[] Bools = ParseBools(
        "0.0=changeImpossibleEvolutions 0.1=updateMoves 0.2=updateMovesLegacy 0.3=randomizeTrainerNames 0.4=randomizeTrainerClassNames " +
        "0.5=makeEvolutionsEasier 0.6=removeTimeBasedEvolutions 0.7=estimateLevelForEvolutionImprovements " +
        "1.0=baseStatsFollowEvolutions 1.4=standardizeEXPCurves 1.5=updateBaseStats 1.6=baseStatsFollowMegaEvolutions 1.7=assignEvoStatsRandomly " +
        "2.6=typesFollowMegaEvolutions 2.7=dualTypeOnly " +
        "3.2=allowWonderGuard 3.3=abilitiesFollowEvolutions 3.4=banTrappingAbilities 3.5=banNegativeAbilities 3.6=banBadAbilities 3.7=abilitiesFollowMegaEvolutions " +
        "4.4=randomizeStartersHeldItems 4.5=banBadRandomStarterHeldItems 4.6=allowStarterAltFormes " +
        "11.4=startWithGuaranteedMoves 11.5=reorderDamagingMoves 12.7=movesetsForceGoodDamaging " +
        "15.4=keepWildEvolutionFamilies 15.7=splitWildZoneByEncounterTypes " +
        "16.1=similarStrengthEncounters 16.2=catchEmAllEncounters 17.3=keepWildTypeThemes " +
        "18.0=useTimeBasedEncounters 18.1=useMinimumCatchRate 18.2=blockWildLegendaries 18.3=randomizeWildPokemonHeldItems " +
        "18.4=banBadRandomWildPokemonHeldItems 18.5=balanceShakingGrass " +
        "19.4=limitMainGameLegendaries 19.5=limit600 19.6=allowStaticAltFormes 19.7=swapStaticMegaEvos " +
        "20.5=tmLevelUpMoveSanity 20.6=keepFieldMoveTMs 21.0=fullHMCompat 21.1=tmsFollowEvolutions 21.2=tutorFollowEvolutions 22.7=tmsForceGoodDamaging " +
        "23.5=tutorLevelUpMoveSanity 23.6=keepFieldMoveTutors 24.7=tutorsForceGoodDamaging " +
        "25.2=randomizeInGameTradesItems 25.3=randomizeInGameTradesIVs 25.4=randomizeInGameTradesNicknames 25.5=randomizeInGameTradesOTs " +
        "26.3=banBadRandomFieldItems " +
        "27.0=randomizeMovePowers 27.1=randomizeMoveAccuracies 27.2=randomizeMovePPs 27.3=randomizeMoveTypes 27.4=randomizeMoveCategory " +
        "27.5=correctStaticMusic 27.6=randomizeMoveNames " +
        "28.2=evosSimilarStrength 28.3=evosSameTyping 28.4=evosMaxThreeStages 28.5=evosForceChange 28.6=evosAllowAltFormes " +
        "29.0=trainersUsePokemonOfSimilarStrength 29.1=rivalCarriesStarterThroughout 29.2=trainersMatchTypingDistribution " +
        "29.3=trainersBlockLegendaries 29.4=trainersBlockEarlyWonderGuard 29.5=swapTrainerMegaEvos 29.6=shinyChance 29.7=trainersAvoidDuplicates " +
        "39.3=banBadRandomShopItems 39.4=banRegularShopItems 39.5=banOPShopItems 39.7=guaranteeEvolutionItems " +
        "41.3=blockBrokenMovesetMoves 41.4=blockBrokenTMMoves 41.5=blockBrokenTutorMoves 41.6=allowTrainerAlternateFormes 41.7=allowWildAltFormes " +
        "42.7=weighDuplicateAbilitiesTogether 43.6=evolutionMovesForAll 43.7=guaranteeXItems " +
        "44.6=randomizeTotemHeldItems 44.7=allowTotemAltFormes " +
        "50.0=randomizeHeldItemsForBossTrainerPokemon 50.1=randomizeHeldItemsForImportantTrainerPokemon 50.2=randomizeHeldItemsForRegularTrainerPokemon " +
        "50.3=consumableItemsOnlyForTrainerPokemon 50.4=sensibleItemsOnlyForTrainerPokemon 50.5=highestLevelOnlyGetsItemsForTrainerPokemon " +
        "50.6=ensureTwoAbilities 50.7=trainersUseLocalPokemon " +
        "51.2=banBadRandomPickupItems 51.3=banIrregularAltFormes " +
        "53.6=startersNoLegendaries 53.7=startersNoDualTypes " +
        "55.2=pokemonPalettesFollowTypes 55.3=pokemonPalettesFollowEvolutions 55.4=pokemonPalettesShinyFromNormal " +
        "56.5=inverseTypesRandomImmunities 56.6=updateTypeEffectiveness " +
        "57.0=evosForceGrowth 57.1=evosNoConvergence 57.2=adjustEvolutionLevels " +
        "61.0=diverseTypesForBossTrainers 61.1=diverseTypesForImportantTrainers 61.2=diverseTypesForRegularTrainers " +
        "61.3=betterBossTrainerMovesets 61.4=betterImportantTrainerMovesets 61.5=betterRegularTrainerMovesets " +
        "63.0=trainersEvolveTheirPokemon 63.1=banPrematureEvos " +
        "64.0=balanceShopPrices 64.1=addCheapRareCandiesToShops " +
        "65.0=randomizeIntroMon 65.1=raceMode 65.3=limitPokemon " +
        "67.4=bstFollowEvolutions 67.5=bstShuffleSwapLegendaries");

    // Énumérations à un bit par valeur : "clé octet VALEUR:bit ...".
    private static readonly (string Key, int Byte, (string Value, int Bit)[] Values)[] Enums =
    [
        E("baseStatisticsMod", 1, "UNCHANGED:3 SHUFFLE:2 RANDOM:1"),
        E("speciesTypesMod", 2, "UNCHANGED:2 RANDOM_FOLLOW_EVOLUTIONS:0 COMPLETELY_RANDOM:1"),
        E("abilitiesMod", 3, "UNCHANGED:0 RANDOMIZE:1"),
        E("startersMod", 4, "UNCHANGED:2 CUSTOM:0 COMPLETELY_RANDOM:1 RANDOM_WITH_TWO_EVOLUTIONS:3 RANDOM_BASIC:7"),
        E("movesetsMod", 11, "UNCHANGED:2 RANDOM_PREFER_SAME_TYPE:1 COMPLETELY_RANDOM:0 METRONOME_ONLY:3"),
        E("trainersMod", 13, "UNCHANGED:0 RANDOM:1 DISTRIBUTED:2 MAINPLAYTHROUGH:3 TYPE_THEMED:4 TYPE_THEMED_ELITE4_GYMS:5 KEEP_THEMED:6 KEEP_THEME_OR_PRIMARY:7"),
        E("wildPokemonZoneMod", 15, "NONE:1 ENCOUNTER_SET:2 MAP:6 NAMED_LOCATION:5 GAME:3"),
        E("wildPokemonTypeMod", 17, "NONE:0 RANDOM_THEMES:2 KEEP_PRIMARY:1"),
        E("wildPokemonEvolutionMod", 17, "NONE:4 BASIC_ONLY:5 KEEP_STAGE:6"),
        E("staticPokemonMod", 19, "UNCHANGED:0 RANDOM_MATCHING:1 COMPLETELY_RANDOM:2 SIMILAR_STRENGTH:3"),
        E("tmsMod", 20, "UNCHANGED:4 RANDOM:3"),
        E("tmsHmsCompatibilityMod", 20, "UNCHANGED:2 RANDOM_PREFER_TYPE:1 COMPLETELY_RANDOM:0 FULL:7"),
        E("moveTutorMovesMod", 23, "UNCHANGED:4 RANDOM:3"),
        E("moveTutorsCompatibilityMod", 23, "UNCHANGED:2 RANDOM_PREFER_TYPE:1 COMPLETELY_RANDOM:0 FULL:7"),
        E("inGameTradesMod", 25, "UNCHANGED:6 RANDOMIZE_GIVEN:1 RANDOMIZE_GIVEN_AND_REQUESTED:0"),
        E("fieldItemsMod", 26, "UNCHANGED:2 SHUFFLE:1 RANDOM:0 RANDOM_EVEN:4"),
        E("evolutionsMod", 28, "UNCHANGED:0 RANDOM:1 RANDOM_EVERY_LEVEL:7"),
        E("shopItemsMod", 39, "UNCHANGED:2 SHUFFLE:1 RANDOM:0"),
        E("expCurveMod", 41, "LEGENDARIES:0 STRONG_LEGENDARIES:1 ALL:2"),
        E("auraMod", 43, "UNCHANGED:3 RANDOM:4 SAME_STRENGTH:5"),
        E("totemPokemonMod", 44, "UNCHANGED:0 RANDOM:1 SIMILAR_STRENGTH:2"),
        E("allyPokemonMod", 44, "UNCHANGED:3 RANDOM:4 SIMILAR_STRENGTH:5"),
        E("pickupItemsMod", 51, "UNCHANGED:1 RANDOM:0"),
        E("startersTypeMod", 53, "NONE:0 FIRE_WATER_GRASS:1 TRIANGLE:2 UNIQUE:3 SINGLE_TYPE:4"),
        E("pokemonPalettesMod", 55, "UNCHANGED:0 RANDOM:1"),
        E("typeEffectivenessMod", 56, "UNCHANGED:0 RANDOM:1 RANDOM_BALANCED:2 KEEP_IDENTITIES:3 INVERSE:4"),
        E("battleStyleModification", 62, "UNCHANGED:0 RANDOM:1 SINGLE_STYLE:2"),
        E("battleStyle", 62, "SINGLE_BATTLE:3 DOUBLE_BATTLE:4 TRIPLE_BATTLE:5 ROTATION_BATTLE:6"),
        E("bstMod", 67, "UNCHANGED:0 RANDOM_BUFF_NERF:1 SHUFFLE:2 RANDOM:3"),
    ];

    // Niveaux en % : octet signé décalé de 28, plus un bit "activé" (octet 63) sauf pour les évolutions.
    private static readonly (string Key, int Byte, int FlagBit)[] Levels =
    [
        ("trainersEvolutionLevelModifier", 14, -1),
        ("trainersLevelModifier", 38, 2),
        ("wildLevelModifier", 40, 3),
        ("totemLevelModifier", 45, 4),
        ("staticLevelModifier", 49, 5),
    ];

    // Entiers occupant des bits d'un octet : clé, octet, décalage, largeur, valeur de base.
    private static readonly (string Key, int Byte, int Shift, int Width, int Base)[] Numbers =
    [
        ("guaranteedMoveCount", 11, 6, 2, 2),
        ("movesetsGoodDamagingPercent", 12, 0, 7, 0),
        ("tmsGoodDamagingPercent", 22, 0, 7, 0),
        ("tutorsGoodDamagingPercent", 24, 0, 7, 0),
        ("additionalBossTrainerPokemon", 42, 1, 3, 0),
        ("additionalImportantTrainerPokemon", 42, 4, 3, 0),
        ("additionalRegularTrainerPokemon", 43, 0, 3, 0),
        ("updateBaseStatsToGeneration", 46, 0, 8, 0),
        ("updateMovesToGeneration", 47, 0, 8, 0),
        ("eliteFourUniquePokemonNumber", 52, 0, 3, 0),
        ("minimumCatchRateLevel", 52, 3, 3, 1),
        ("makeEvolutionsEasierLvl", 66, 0, 7, 0),
        ("bstBuffNerfMaxPercentage", 68, 0, 8, 0),
    ];

    /// <summary>Réglages du format sans équivalent dans le catalogue (6G/7G ou inutiles).</summary>
    public static readonly (string Key, string Value)[] HiddenDefaults =
    [
        ("updateMovesLegacy", "false"), ("baseStatsFollowMegaEvolutions", "false"), ("typesFollowMegaEvolutions", "false"),
        ("abilitiesFollowMegaEvolutions", "false"), ("allowStarterAltFormes", "false"), ("allowStaticAltFormes", "false"),
        ("swapStaticMegaEvos", "false"), ("evosAllowAltFormes", "false"), ("swapTrainerMegaEvos", "false"),
        ("allowTrainerAlternateFormes", "false"), ("allowWildAltFormes", "false"), ("randomizeTotemHeldItems", "false"),
        ("allowTotemAltFormes", "false"), ("totemPokemonMod", "UNCHANGED"), ("allyPokemonMod", "UNCHANGED"),
        ("auraMod", "UNCHANGED"), ("totemLevelModifier", "0"), ("trainersEvolutionLevelModifier", "0"),
        ("banPrematureEvos", "false"), ("raceMode", "false"), ("battleStyleModification", "UNCHANGED"),
        ("battleStyle", "SINGLE_BATTLE"), ("gen6", "false"), ("gen7", "false"), ("romName", "PokeCoop"),
    ];

    public static string Encode(RandomizerSettings s)
    {
        var d = new byte[DataLength];
        foreach (var (i, bit, key) in Bools)
            if (s.Bool(key)) d[i] |= (byte)(1 << bit);
        foreach (var (key, i, values) in Enums)
        {
            var value = s[key];
            var match = Array.Find(values, v => v.Value == value);
            if (match.Value is null) throw new ArgumentException($"Valeur invalide pour {key} : {value}");
            d[i] |= (byte)(1 << match.Bit);
        }
        // Java écrit ce bit quand la randomisation des sauvages est désactivée.
        if (!s.Bool("randomizeWildPokemon")) d[15] |= 1;
        foreach (var (key, i, shift, width, @base) in Numbers)
        {
            var max = (1 << width) - 1;
            d[i] |= (byte)(Math.Clamp(s.Int(key) - @base, 0, max) << shift);
        }
        foreach (var (key, i, flagBit) in Levels)
        {
            var v = Math.Clamp(s.Int(key), -100, 155);
            d[i] = unchecked((byte)(v - 28));
            if (flagBit >= 0 && v != 0) d[63] |= (byte)(1 << flagBit);
        }
        for (var n = 0; n < 3; n++)
            BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(5 + 2 * n), (ushort)Math.Clamp(s.Int($"customStarter{n + 1}"), 0, 0xFFFF));

        // Sans limite demandée, tout est autorisé (l'outil applique la restriction dans tous les cas).
        var restrictions = -1;
        if (s.Bool("limitPokemon"))
        {
            restrictions = s.Bool("allowEvolutionaryRelatives") ? 1 : 0;
            for (var g = 1; g <= 7; g++)
                if (s.Bool($"gen{g}")) restrictions |= 1 << g;
        }
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(30), restrictions);

        var tweaks = 0;
        foreach (var t in Tweak.All)
            if (s.Bool("tweak." + t.Id)) tweaks |= 1 << t.Bit;
        BinaryPrimitives.WriteInt32BigEndian(d.AsSpan(34), tweaks);

        d[48] = (byte)Math.Max(0, Array.IndexOf(ExpCurves, s["selectedEXPCurve"]));
        d[54] = (byte)(Array.IndexOf(Types, s["startersSingleType"]) + 1);

        int bstMin = Math.Clamp(s.Int("startersBSTMinimum"), 0, 0xFFF), bstMax = Math.Clamp(s.Int("startersBSTMaximum"), 0, 0xFFF);
        d[58] = (byte)(((bstMin >> 8) & 0x0F) + ((bstMax >> 4) & 0xF0));
        d[59] = (byte)bstMin;
        d[60] = (byte)bstMax;

        var name = Encoding.ASCII.GetBytes(s["romName"]);
        if (name.Length > 255) name = name[..255];
        var output = new byte[DataLength + 1 + name.Length + 8];
        d.CopyTo(output, 0);
        output[DataLength] = (byte)name.Length;
        name.CopyTo(output, DataLength + 1);
        var crcAt = output.Length - 8;
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(crcAt), Crc32.Of(output.AsSpan(0, crcAt)));
        return Version + Convert.ToBase64String(output);
    }

    public static RandomizerSettings Decode(string settingsString)
    {
        var text = settingsString.Trim();
        if (text.Length < 4 || !int.TryParse(text.AsSpan(0, 3), out var version))
            throw new RandomizerException("Cette chaîne de réglages n'est pas valide.");
        CheckVersion(version);
        return DecodeData(text[3..]);
    }

    public static RandomizerSettings ReadRnqs(string path)
    {
        var info = new FileInfo(path);
        if (info.Length is < 8 or > 65536) throw new RandomizerException("Ce fichier de réglages .rnqs n'est pas valide.");
        var bytes = File.ReadAllBytes(path);
        CheckVersion(BinaryPrimitives.ReadInt32BigEndian(bytes));
        var length = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(4));
        if (length < 0 || length > bytes.Length - 8) throw new RandomizerException("Ce fichier de réglages .rnqs est tronqué.");
        return DecodeData(Encoding.UTF8.GetString(bytes, 8, length));
    }

    /// <summary>Écrit un fichier .rnqs, lisible par Universal Pokémon Randomizer FVX.</summary>
    public static void WriteRnqs(RandomizerSettings s, string path)
    {
        var text = Encoding.UTF8.GetBytes(Encode(s)[3..]);
        var bytes = new byte[8 + text.Length];
        BinaryPrimitives.WriteInt32BigEndian(bytes, Version);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(4), text.Length);
        text.CopyTo(bytes, 8);
        Core.Storage.AtomicFile.Write(path, bytes);
    }

    private static void CheckVersion(int version)
    {
        if (version > Version)
            throw new RandomizerException("Ces réglages viennent d'une version plus récente du randomizer.");
        if (version < Version)
            throw new RandomizerException("Ces réglages viennent d'une ancienne version du randomizer. Ouvre-les puis réenregistre-les avec la version 1.6.3.");
    }

    private static RandomizerSettings DecodeData(string base64)
    {
        byte[] d;
        try { d = Convert.FromBase64String(base64); }
        catch (FormatException) { throw new RandomizerException("Cette chaîne de réglages n'est pas valide."); }

        if (d.Length < DataLength + 9 || d.Length != DataLength + 9 + d[DataLength] ||
            BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(d.Length - 8)) != Crc32.Of(d.AsSpan(0, d.Length - 8)))
            throw new RandomizerException("Cette chaîne de réglages est abîmée (somme de contrôle fausse).");

        var s = new RandomizerSettings();
        bool Bit(int i, int bit) => (d[i] & (1 << bit)) != 0;
        foreach (var (i, bit, key) in Bools) s.Set(key, Bit(i, bit));
        foreach (var (key, i, values) in Enums)
        {
            var match = Array.Find(values, v => Bit(i, v.Bit));
            s.Set(key, match.Value ?? values[0].Value);
        }
        s.Set("randomizeWildPokemon", !Bit(15, 0));
        foreach (var (key, i, shift, width, @base) in Numbers)
            s.Set(key, ((d[i] >> shift) & ((1 << width) - 1)) + @base);
        foreach (var (key, i, flagBit) in Levels)
            s.Set(key, flagBit < 0 || Bit(63, flagBit) ? unchecked((sbyte)d[i]) + 28 : 0);
        for (var n = 0; n < 3; n++)
            s.Set($"customStarter{n + 1}", BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(5 + 2 * n)));

        var restrictions = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(30));
        if (s.Bool("limitPokemon") && restrictions != -1)
        {
            s.Set("allowEvolutionaryRelatives", (restrictions & 1) != 0);
            for (var g = 1; g <= 7; g++) s.Set($"gen{g}", (restrictions & (1 << g)) != 0);
        }

        var tweaks = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(34));
        foreach (var t in Tweak.All) s.Set("tweak." + t.Id, (tweaks & (1 << t.Bit)) != 0);

        s.Set("selectedEXPCurve", d[48] < ExpCurves.Length ? ExpCurves[d[48]] : ExpCurves[0]);
        var type = (d[54] & 0x1F) - 1;
        s.Set("startersSingleType", type >= 0 && type < Types.Length - 1 ? Types[type] : "NONE");
        s.Set("startersBSTMinimum", ((d[58] & 0x0F) << 8) + d[59]);
        s.Set("startersBSTMaximum", ((d[58] & 0xF0) << 4) + d[60]);
        s.Set("romName", Encoding.ASCII.GetString(d, DataLength + 1, d[DataLength]));
        return s;
    }

    private static (int, int, string)[] ParseBools(string spec) => spec
        .Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(item =>
        {
            var p = item.Split('.', '=');
            return (int.Parse(p[0]), int.Parse(p[1]), p[2]);
        })
        .ToArray();

    private static (string, int, (string, int)[]) E(string key, int index, string values) =>
        (key, index, values.Split(' ').Select(v => v.Split(':')).Select(p => (p[0], int.Parse(p[1]))).ToArray());
}

internal static class Crc32
{
    private static readonly uint[] Table = Enumerable.Range(0, 256).Select(i =>
    {
        var c = (uint)i;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    public static uint Of(ReadOnlySpan<byte> data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in data) c = Table[(byte)(c ^ b)] ^ (c >> 8);
        return ~c;
    }
}
