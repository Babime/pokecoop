using System.Buffers.Binary;
using PokeCoop.Core.Emulation;
using PokeCoop.Core.Pokemon;
using PokeCoop.Core.Roms;

namespace PokeCoop.Pokemon.Jeux;

public sealed partial class RadicalRed
{
    const int Groups = 0x3526A8;
    // Groupes de Rouge Feu reconnus dans cette révision. Les autres cartes du hack restent fermées.
    static readonly byte[] MapCounts = [5, 128, 65, 66, 4, 6, 8, 10, 6, 8, 20, 10, 8, 2, 10, 4, 2, 2, 2, 1, 1, 2, 2, 3, 2, 3, 2, 1, 1, 1, 1, 7, 5, 5, 8, 8, 5, 5, 1, 1, 1, 2, 1];

    static uint Header(RomImage image, byte group, byte map) => group < MapCounts.Length && map < MapCounts[group]
        ? image.Gba32(image.U32(Groups + group * 4) + map * 4u) : 0;

    public override ITravelGame? Travel(RomIdentity rom) => Known(rom) ? new Journey(this, new RomImage(rom.Path)) : null;

    internal static bool Closed(byte group, byte map) => (group, map) switch
    {
        (0, _) or (1, >= 4 and <= 29 or 46 or 58 or >= 63 and <= 71 or >= 75 and <= 80) => true, // câble, bateau, ascenseurs, parc, Ligue
        // Étages ajoutés par le hack : seuls ceux qui ont des Pokémon sauvages sont connus.
        (1, 124) or (2, 60 or 61 or 64) => true,
        (2, <= 11) or (3, >= 50 and <= 53) or (10, 6) or (11, 0) => true, // Tour, cartes inutilisées, ascenseur, entrée du parc
        (18, 1) or (27 or 29, 0) or (31, 5) => true,
        (5, 5) or (6, 6) or (7, 4) or (8, 1) or (9, 2) or (10, 13) or (11 or 12, 6) or (13, 1)
            or (14, 7) or (16 or 21, 1) or (31, 4) or (32, 1) or (33, 3) or (34 or 35, 2) or (36 or 37, 1) => true, // Club Câble
        _ => group >= MapCounts.Length || map >= MapCounts[group]
    };

    sealed class Journey(RadicalRed game, RomImage image) : ITravelGame
    {
        const uint Save = 0x03005008, Avatar = 0x02037078, Want = Box + 9, Step = Box + 10;
        public string Id => "radical-red-1";

        static bool InRam(uint a) => a is >= 0x02000000 and < 0x0203C000 && (a & 3) == 0;
        public bool Ready(IGameMemory m) => Installed(m) && game.FieldClear(m) == true && InRam(m.U32(Save))
            && m.U8(Avatar + 6) == 0 && m.U8(Avatar + 3) != 1 && m.U8(Avatar + 5) < 16;

        public string? Stuck(IGameMemory m)
        {
            uint s = m.U32(Save);
            return InRam(s) && (Closed(m.U8(s + 4), m.U8(s + 5)) || (m.U8(s + 0xFE0) & 1) != 0)
                ? "Sors de cette zone avant de te déplacer." : null;
        }

        public byte[]? Here(IGameMemory m, out string? problem)
        {
            problem = null;
            if (!Ready(m)) return null;
            uint s = m.U32(Save), me = 0x02036E38 + m.U8(Avatar + 5) * 36u;
            byte[] b = [1, (byte)(m.U8(me + 24) & 15), m.U8(s + 4), m.U8(s + 5), m.U8(me + 11), 0, 0, 0, 0, 0];
            if (m.Read(s, b.AsSpan(6)) && Stuck(m) == null && Valid(b)) return b;
            problem = "Personne ne peut te rejoindre ici.";
            return null;
        }

        bool Walkable(byte group, byte map, int x, int y)
        {
            if (Closed(group, map) || x < 0 || y < 0) return false;
            uint layout = image.Gba32(Header(image, group, map));
            if (!image.IsGba(layout, 16)) return false;
            uint w = image.Gba32(layout), h = image.Gba32(layout + 4), blocks = image.Gba32(layout + 12);
            return w is > 0 and <= 512 && h is > 0 and <= 512 && x < w && y < h
                && image.IsGba(blocks, (int)(w * h * 2)) && (image.Gba(blocks + 2 * ((uint)y * w + (uint)x), 2)[1] & 12) == 0;
        }

        public bool Valid(byte[] b) => b is [1, >= 1 and <= 4, _, _, _, 0, _, _, _, _]
            && (b[4] >> 4) == (b[4] & 15)
            && Walkable(b[2], b[3], BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(6)), BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(8)));

        public bool HasHome(IGameMemory m)
        {
            uint s = m.U32(Save);
            return InRam(s) && Walkable(m.U8(s + 28), m.U8(s + 29), m.S16(s + 32), m.S16(s + 34));
        }

        public bool Go(IGameMemory m, byte[]? spot)
        {
            if (!Ready(m) || Stuck(m) != null || Phase(m) != TravelPhase.None) return false;
            if (spot == null) { if (!HasHome(m)) return false; }
            else if (!Valid(spot) || !m.Write(Box + 12, [spot[2], spot[3], spot[1], spot[4], spot[6], spot[7], spot[8], spot[9]])) return false;
            return m.W8(Want, spot == null ? (byte)2 : (byte)1);
        }

        public TravelPhase Phase(IGameMemory m) => !Installed(m) ? TravelPhase.None : m.U8(Want) != 0 ? TravelPhase.Asked :
            m.U8(Step) switch { 1 or 2 => TravelPhase.Moving, 3 => TravelPhase.Arrived, _ => TravelPhase.None };

        public void Clear(IGameMemory m)
        {
            if (Installed(m) && m.U8(Step) is 0 or 3) m.Write(Want, [0, 0]);
        }
    }
}
