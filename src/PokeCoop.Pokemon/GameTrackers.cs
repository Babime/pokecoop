using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;
namespace PokeCoop.Pokemon;

/// <summary>Choisit le lecteur de partie adapté à la ROM. Une ROM inconnue donne un lecteur muet, jamais une exception.</summary>
public static class GameTrackers
{
    public static IGameTracker Create(IGameMemory memory, RomIdentity rom)
    {
        try
        {
            IGameTracker? t = rom.System switch
            {
                GameSystem.GameBoyAdvance => Gen3Tracker.TryCreate(memory, rom),
                GameSystem.NintendoDS => DsTracker.TryCreate(memory, rom),
                GameSystem.GameBoy or GameSystem.GameBoyColor => GbTracker.TryCreate(memory, rom),
                _ => null,
            };
            return t == null ? new NullTracker(rom.Title) : new SafeTracker(t, rom.Title);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { return new NullTracker(rom.Title); }
    }

    internal static TrackerSnapshot Empty(string name, int gen = 0, TrackerSupport support = TrackerSupport.None) =>
        new(name, gen, support, false, "", 0, 0, 0, 0, 0, false, null, [], null);
}

sealed class NullTracker(string name) : IGameTracker
{
    readonly TrackerSnapshot _s = GameTrackers.Empty(name);
    public TrackerSnapshot Update(long frame) => _s;
    public bool TryProject(MapPosition other, int w, int h, out float x, out float y) { x = y = 0; return false; }
    public SpriteImage? CaptureAvatar() => null;
    public bool TryFaint(uint monKey) => false;
}

/// <summary>Le suivi est un confort : une donnée de jeu inattendue ne doit jamais interrompre l'émulation.</summary>
sealed class SafeTracker(IGameTracker inner, string name) : IGameTracker
{
    TrackerSnapshot _last = GameTrackers.Empty(name);
    int _faults;
    public TrackerSnapshot Update(long frame)
    {
        if (_faults > 50) return _last;
        try { return _last = inner.Update(frame); }
        catch (Exception) { if (++_faults > 50) _last = GameTrackers.Empty(name); return _last; }
    }
    public bool TryProject(MapPosition other, int w, int h, out float x, out float y)
    {
        x = y = 0; if (_faults > 50) return false;
        try { return inner.TryProject(other, w, h, out x, out y); } catch (Exception) { return false; }
    }
    public SpriteImage? CaptureAvatar() { try { return _faults > 50 ? null : inner.CaptureAvatar(); } catch (Exception) { return null; } }
    public bool TryFaint(uint monKey) { try { return _faults <= 50 && inner.TryFaint(monKey); } catch (Exception) { return false; } }
}
