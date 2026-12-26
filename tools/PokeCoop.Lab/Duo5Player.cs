using PokeCoop.Core.Emulation; using PokeCoop.Core.Pokemon;

/// <summary>Partagé par le banc et l’application d’essai.</summary>
public static class Duo5Player
{
    /// <summary>Joueur au hasard, à l'écran tactile : wild % d'erreurs.</summary>
    public static Func<DuoPhase, bool, InputState> Player(int seed, int wild)
    {
        var r = new Random(seed); InputState k = default; int left = 0;
        return (phase, ready) =>
        {
            if (ready) return default; if (left-- > 0) return left > 6 ? k : default; left = 11 + r.Next(3); int d = r.Next(100); if (phase == DuoPhase.Free && r.Next(10) < 7) return k = new(PadButtons.A);
            InputState Tap(int x, int y) => new(PadButtons.None, true, (byte)x, (byte)y);
            // Les mêmes endroits servent à attaquer, choisir l'attaque, la cible ou un remplaçant.
            return k = d < wild ? r.Next(8) switch { 0 => Tap(30, 168), 1 => Tap(128, 180), 2 => Tap(225, 168), 3 => new(PadButtons.B), 4 => new(PadButtons.Down), 5 => new(PadButtons.Right), _ => Tap(r.Next(256), r.Next(192)) }
                : r.Next(20) switch { < 6 => Tap(128, 96), < 10 => Tap(64, 62), < 12 => Tap(190, 62), < 14 => Tap(190, 32), 14 => Tap(64, 25), < 17 => Tap(240, 172), _ => new(PadButtons.A) };
        };
    }
}
