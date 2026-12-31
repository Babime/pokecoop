using System.Buffers.Binary;
using System.Numerics;
using PokeCoop.Core.Emulation;
using PokeCoop.Pokemon.Experience;

namespace PokeCoop.Pokemon.Jeux;

public sealed partial class RadicalRed
{
    public override IGameExperience? Experience(bool prepared) => prepared ? new ExperienceSettings(Name) : null;

    sealed class ExperienceSettings(string name) : IGameExperience
    {
        public string GameName => name;
        public string StateRevision => "";
        public int ReadBadges(IGameMemory m)
        {
            uint save = m.U32(0x03005008);
            return save is >= 0x02000000 and < 0x0203C000 ? BitOperations.PopCount(m.U8(save + 0xFE4)) : 0;
        }

        public void Silence(IGameMemory m) { } // Aucun détour actif dans la partie synchrone.

        public bool Apply(IGameMemory m, int share, int cap)
        {
            cap = Math.Clamp(cap, 0, 100);
            uint options = (uint)(cap << 8 | Gen3Experience.NormalizeShare(share));
            Span<byte> data = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(data, options == 0 ? 0 : 0x58500000 | options);
            if (!m.Write(Box + 20, data)) return false;
            if (cap != 0 && (m.U8(0x03003529) & 2) != 0 && (m.U32(0x02022B4C) & 0x02000002) == 0)
                LimitPending(m, (uint)cap);
            return true;
        }

        // Reprise après le calcul du gain, avant la fin de la barre d'expérience.
        // Radical Red transmet un montant sur 32 bits (commande 25, puis tâche).
        static void LimitPending(IGameMemory m, uint cap)
        {
            if (m.U8(0x02023FE0) != 5) return;
            uint flags = m.U32(0x02023BC8);
            for (int i = 0; i <= 2; i += 2)
            {
                uint b = 0x02022BC4 + (uint)i * 512;
                if ((flags & (1u << i)) != 0 && m.U8(b) == 25) Limit(m, cap, m.U8(b + 1), b + 2);
            }
            for (uint t = 0x03005090; t < 0x03005310; t += 40)
                if (m.U8(t + 4) == 1 && m.U32(t) is 0x09094295 or 0x0909411D)
                    Limit(m, cap, m.U16(t + 8), t + 14);
        }

        static void Limit(IGameMemory m, uint cap, uint slot, uint address)
        {
            if (slot >= 6) return;
            uint mon = 0x02024284 + slot * 100;
            uint species = m.U16(mon + 32);
            if (species is 0 or > SpeciesCount) return;
            uint growth = m.U8(0x097B98EC + 28 * species + 19);
            if (growth >= 6) return;
            uint ceiling = m.U32(0x0915514C + 1024 * growth + cap * 4);
            uint exp = m.U32(mon + 36);
            if (ceiling == 0 && m.U8(mon + 84) < cap) return;
            uint allowed = m.U8(mon + 84) < cap && exp < ceiling ? ceiling - exp : 0;
            if (m.U32(address) > allowed) m.Write(address, BitConverter.GetBytes(allowed));
        }
    }
}
