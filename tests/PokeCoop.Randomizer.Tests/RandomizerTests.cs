using System.IO.Compression;

namespace PokeCoop.Randomizer.Tests;

public class SettingsTests
{
    // Chaînes écrites par UPR-FVX 1.6.3 lui-même (ligne « Settings string » de ses journaux).
    public static readonly TheoryData<string> FromTool = new()
    {
        "429GQICBhIAAAAAAAABHgLkAgARCAQJAR4JHgEBDwIQHwAAAAAAAAjkAeQBAAgJ5AkJAOQAAQABAAICAAAAAAAJAAAAKAEKCFBva2VDb29wFrTZQAAAAAA=",
        "429IQgEBQgAAAAAAAACqEDkBAYRBggUAR4UHkACAAEbHwAAAAAEAAjuBOQJAAgJ5AkJAOQAAghEAAEBAAAAAAAJBAAAKAEKCFBva2VDb29wdL8RLwAAAAA=",
        "429AQgEBQIAAAAAAAAEHgLkBAIRAgIUAB4UHkAEAAERPwAAAAAAAAjkBOQBAAgJ5AkJAOQAAhABAAEBAAI6AAAJAAAAKAEKCFBva2VDb29wV5tCugAAAAA=",
    };

    [Theory]
    [MemberData(nameof(FromTool))]
    public void Strings_written_by_the_tool_round_trip(string settings)
    {
        // Octet pour octet, sauf la limite de générations (30-33), que l'outil réécrit selon la ROM, et donc le CRC.
        static byte[] Comparable(string s)
        {
            var data = Convert.FromBase64String(s[3..])[..^8];
            data.AsSpan(30, 4).Clear();
            return data;
        }
        Assert.Equal(Comparable(settings), Comparable(RandomizerSettings.FromUprString(settings).ToUprString()));
    }

    [Fact]
    public void Every_preset_round_trips()
    {
        Assert.Equal(5, Presets.All.Count);
        foreach (var preset in Presets.All)
        {
            var back = RandomizerSettings.FromUprString(preset.Settings.ToUprString());
            Assert.All(preset.Settings.Values, kv => Assert.Equal(kv.Value, back.Values[kv.Key]));
        }
    }

    [Fact]
    public void Every_field_round_trips_with_a_non_default_value()
    {
        foreach (var field in RandomizerCatalog.Fields)
        {
            var s = new RandomizerSettings();
            // Réglages dont dépend l'écriture de certains champs.
            if (field.Key.StartsWith("gen") || field.Key == "allowEvolutionaryRelatives") s.Set("limitPokemon", true);
            var value = field.Kind switch
            {
                FieldKind.Bool => field.Default == "true" ? "false" : "true",
                FieldKind.Choice => field.Choices.First(c => c.Value != field.Default).Value,
                _ => field.Default == field.Max.ToString() ? field.Min.ToString() : field.Max.ToString(),
            };
            s.Set(field.Key, value);
            var back = RandomizerSettings.FromUprString(s.ToUprString());
            Assert.True(back[field.Key] == value, $"{field.Key} : {value} relu {back[field.Key]}");
        }
    }

    [Fact]
    public void Catalog_is_consistent()
    {
        Assert.Equal(RandomizerCatalog.Fields.Count, RandomizerCatalog.Fields.Select(f => f.Key).Distinct().Count());
        Assert.All(RandomizerCatalog.Fields, f =>
        {
            Assert.NotEmpty(f.Label);
            Assert.NotEmpty(f.Help);
            Assert.All(f.Generations, g => Assert.InRange(g, 1, 5));
            Assert.Equal(f.Default, new RandomizerSettings()[f.Key]);
            if (f.Kind == FieldKind.Choice) Assert.Contains(f.Choices, c => c.Value == f.Default);
            if (f.Kind == FieldKind.Int) Assert.InRange(int.Parse(f.Default), f.Min, f.Max);
        });
    }

    [Fact]
    public void Json_and_rnqs_are_read_back()
    {
        var s = Presets.All[2].Settings;
        Assert.Equal(s.ToUprString(), RandomizerSettings.FromJson(s.ToJson()).ToUprString());
        Assert.Equal("false", RandomizerSettings.FromJson("""{"inconnu":"1","startersMod":"N'IMPORTE"}""")["randomizeWildPokemon"]);

        var data = System.Text.Encoding.UTF8.GetBytes(s.ToUprString()[3..]);
        var file = Path.GetTempFileName();
        try
        {
            byte[] header = [0, 0, 429 >> 8, 429 & 255, 0, 0, (byte)(data.Length >> 8), (byte)data.Length];
            File.WriteAllBytes(file, [.. header, .. data]);
            Assert.Equal(s.ToUprString(), RandomizerSettings.FromRnqsFile(file).ToUprString());
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void Bad_strings_are_rejected_with_a_message()
    {
        var good = new RandomizerSettings().ToUprString();
        Assert.Throws<RandomizerException>(() => RandomizerSettings.FromUprString("abc"));
        Assert.Throws<RandomizerException>(() => RandomizerSettings.FromUprString("430" + good[3..]));
        Assert.Throws<RandomizerException>(() => RandomizerSettings.FromUprString("322" + good[3..]));
        Assert.Throws<RandomizerException>(() => RandomizerSettings.FromUprString(good[..10] + (good[10] == 'A' ? 'B' : 'A') + good[11..]));
    }
}

public class ServiceTests
{
    [Fact]
    public void Seeds_are_stable_and_differ_per_player()
    {
        Assert.Equal(Seeds.ForPlayer(42, "ana"), Seeds.ForPlayer(42, "ana"));
        Assert.NotEqual(Seeds.ForPlayer(42, "ana"), Seeds.ForPlayer(42, "bo"));
        Assert.NotEqual(Seeds.ForPlayer(42, "ana"), Seeds.ForPlayer(43, "ana"));
        Assert.InRange(Seeds.New(), 0, (1L << 48) - 1);
    }

    [Fact]
    public async Task Missing_component_and_foreign_zip_are_refused()
    {
        var dir = Directory.CreateTempSubdirectory("upr-test").FullName;
        try
        {
            var service = new RandomizerService(Path.Combine(dir, "upr"));
            Assert.False(service.IsInstalled);
            await Assert.ThrowsAsync<RandomizerException>(() =>
                service.RunAsync("a.gba", "b.gba", new RandomizerSettings(), 1, null, default));
            var zip = Path.Combine(dir, "faux.zip");
            File.WriteAllText(zip, "pas le bon");
            Assert.Throws<RandomizerException>(() => service.InstallFromZip(zip));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Extraction_refuses_paths_leaving_the_folder()
    {
        var dir = Directory.CreateTempSubdirectory("upr-test").FullName;
        try
        {
            var zip = Path.Combine(dir, "a.zip");
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
                archive.CreateEntry("../dehors.txt");
            Assert.Throws<RandomizerException>(() => RandomizerService.ExtractSafely(zip, Path.Combine(dir, "out")));
            Assert.False(File.Exists(Path.Combine(dir, "dehors.txt")));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("Could not load x; UNSUPPORTED_ROM", "ne reconnaît pas")]
    [InlineData("at com.uprfvx.romio.romio.RomOpener.openRomFile(RomOpener.java:119)", "ROM hack")]
    [InlineData("Randomized successfully!", "n'a pas pu appliquer")]
    public void Tool_errors_become_French(string console, string expected) =>
        Assert.Contains(expected, RandomizerService.Explain(console));
}
