/* PokeCoop code for Pokémon Black Version 2 (IREO v0) and Pokémon Black in French (IRBF v0). It replaces four calls of the original game.
 * The game keeps its award loop, its level-up loop and every write to a Pokémon. */
typedef unsigned char u8;
typedef unsigned short u16;
typedef unsigned int u32;

enum {
    PARTY_SIZE = 6, MAX_LEVEL = 100,
    PARAM_EGG = 0x4C, PARAM_LEVEL = 0x9E,
    CONFIG_TAG = 0x5850
};

/* Prefix of the battle copy of a Pokémon. */
typedef struct { void *source; u32 pad4, exp; u16 species, pad14; u32 pad16[2]; u8 level; } BattleMon;
typedef struct { BattleMon *mons[PARTY_SIZE]; u8 count; } BattleParty;
/* The game skips a slot whose exp is zero: no award, no EV and no message. */
typedef struct { u32 exp; u8 bonus, effort[6], pad; } Award;
/* Locals of AddExpAndEVs at the replaced division. */
typedef struct { void *server; BattleParty *party; BattleMon *fainted; } AwardFrame;

#ifndef NATIVE_TEST
_Static_assert(__builtin_offsetof(BattleMon, exp) == 8 && __builtin_offsetof(BattleMon, species) == 0x0C &&
    __builtin_offsetof(BattleMon, level) == 0x18 && __builtin_offsetof(BattleParty, count) == 0x18 &&
    sizeof(Award) == 12, "game structures");
#endif

extern u32 Divide(u32 value, u32 by);
extern u32 PassPowerExp(u32 amount);
extern u32 LevelExp(u16 species, u16 form, u16 level);
extern u32 PartyParam(void *mon, u32 what, void *result);
extern u32 IsFainted(BattleMon *mon);
extern u32 ConfrontedCount(BattleMon *mon);
extern u32 ConfrontedId(BattleMon *mon, u8 index);
extern u32 MonId(BattleMon *mon);

/* Written by PokeCoop before every frame: tag, level cap (0: none), share (0: off). */
extern volatile u32 config;

static u32 Cap(void)
{
    u32 value = config, cap = (value >> 8) & 0xFF;
    return (value >> 16) == CONFIG_TAG && cap <= MAX_LEVEL ? cap : 0;
}

static u32 Share(void)
{
    u32 value = config, share = value & 0xFF;
    return (value >> 16) == CONFIG_TAG && share >= 50 && share <= 100 ? share : 0;
}

static u32 Took(BattleMon *fainted, u32 id)
{
    u32 count = ConfrontedCount(fainted);
    for (u32 i = 0; i < count; i++)
        if (ConfrontedId(fainted, i) == id)
            return 1;
    return 0;
}

/* Replaces the division by the number of able participants. The game adds the result to each of them,
 * then applies level scaling, trade, Lucky Egg and Pass Power bonuses to every nonzero slot. */
__attribute__((used)) u32 ShareExperience(u32 total, u32 able, Award *awards, AwardFrame *frame)
{
    u32 part = Divide(total, able), share = Share(), cap = Cap();
    if (!share || !able)
        return part;
    u32 amount = Divide((part ? part : 1) * share, 100);
    if (!amount)
        amount = 1;
    u32 count = frame->party->count;
    for (u32 i = 0; i < count && i < PARTY_SIZE; i++)
    {
        BattleMon *mon = frame->party->mons[i];
        if (mon->level >= MAX_LEVEL || (cap && mon->level >= cap) || IsFainted(mon) ||
            PartyParam(mon->source, PARAM_EGG, (void *)0) || Took(frame->fainted, MonId(mon)))
            continue;
        /* An Exp. Share holder keeps the better of its two awards, never both. */
        if (awards[i].exp < amount)
            awards[i].exp = amount;
    }
    return part;
}

/* Replaces the last multiplier. Only the gain is bounded, before the game adds it. */
__attribute__((used)) u32 LimitExperience(u32 amount, BattleMon *mon)
{
    u32 cap = Cap();
    amount = PassPowerExp(amount);
    if (!cap)
        return amount;
    if (mon->level >= cap)
        return 0;
    u32 target = LevelExp(mon->species, ((u8 *)mon)[0x141], cap);
    u32 room = target > mon->exp ? target - mon->exp : 0;
    return amount < room ? amount : room;
}

/* Replaces the level read by the "can use" and "use" steps of a Rare Candy. The game already refuses it,
 * and keeps the item, at level 100. */
u32 CandyLevel(void *mon, u32 what, void *result)
{
    u32 level = PartyParam(mon, what, result), cap = Cap();
    return cap && level >= cap ? MAX_LEVEL : level;
}

#ifndef NATIVE_TEST
__attribute__((naked)) void ShareHook(void)
{
    __asm__("push {r4, lr}\n mov r2, r5\n add r3, sp, #8\n bl ShareExperience\n pop {r4, pc}");
}

__attribute__((naked)) void LimitHook(void)
{
    __asm__("push {r4, lr}\n mov r1, r7\n bl LimitExperience\n pop {r4, pc}");
}

/* Read by Gen5Experience.cs. The second word is `config`. */
__attribute__((section(".entry"), used))
const struct
{
    u32 magic, config;
    void (*share)(void);
    void (*limit)(void);
    u32 (*candy)(void *, u32, void *);
} hooks = { 0x35505850, 0, ShareHook, LimitHook, CandyLevel };
#endif
