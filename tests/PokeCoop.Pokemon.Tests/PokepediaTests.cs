namespace PokeCoop.Pokemon.Tests;

public class PokepediaTests
{
    [Theory, InlineData("Pikachu", "Pikachu"), InlineData("M. Mime", "M._Mime"), InlineData("Nidoran♀", "Nidoran%E2%99%80"), InlineData("Évoli", "%C3%89voli"), InlineData("Porygon-Z", "Porygon-Z")]
    public void Chaque_espece_a_sa_page(string name, string page) => Assert.Equal("https://www.pokepedia.fr/" + page, Pokepedia.Url(name));
    [Theory, InlineData(""), InlineData(null), InlineData("Pika"), InlineData("../autre"), InlineData("https://exemple.fr")]
    public void Un_nom_inconnu_n_ouvre_rien(string? name) => Assert.Null(Pokepedia.Url(name));
}
