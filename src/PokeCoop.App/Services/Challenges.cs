using PokeCoop.Pokemon;
namespace PokeCoop.App.Services;
static class Challenges { public static ChallengeEngine New(bool sharedLevelCap = true) => new() { SharedLevelCap = sharedLevelCap }; }
