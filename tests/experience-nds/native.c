/* Compile with any C99 compiler for a 32-bit or 64-bit PC: cc -std=c99 native.c && ./a.out */
#include <assert.h>
#include <stddef.h>
#include <stdio.h>
#include <string.h>

#define NATIVE_TEST
#include "../../tools/experience-nds/experience.c"

volatile u32 config;
static u8 storage[6][0x200], enemy[0x200];
static u32 egg[6], hp[6], took[6], tookCount, passPower = 100;

static u32 Index(void *mon) { return (u32)(((u8 *)mon - storage[0]) / sizeof storage[0]); }
u32 Divide(u32 value, u32 by) { return by ? value / by : value; }
u32 PassPowerExp(u32 amount) { return amount * passPower / 100; }
u32 LevelExp(u16 species, u16 form, u16 level) { assert(species == 7 && form == 3); return level * level * level; }
u32 PartyParam(void *mon, u32 what, void *result)
{
    assert(!result);
    return what == PARAM_EGG ? egg[Index(mon)] : ((BattleMon *)mon)->level;
}
u32 IsFainted(BattleMon *mon) { return !hp[Index(mon)]; }
u32 ConfrontedCount(BattleMon *mon) { assert((u8 *)mon == enemy); return tookCount; }
u32 ConfrontedId(BattleMon *mon, u8 index) { assert((u8 *)mon == enemy && index < tookCount); return took[index]; }
u32 MonId(BattleMon *mon) { return Index(mon); }

static BattleParty party;
static Award awards[6];

static void Reset(u32 share, u32 cap, u32 level)
{
    config = share || cap ? 0x58500000u | cap << 8 | share : 0;
    memset(awards, 0, sizeof awards); memset(egg, 0, sizeof egg);
    party.count = 6; tookCount = 1; took[0] = 0; passPower = 100;
    for (int i = 0; i < 6; i++)
    {
        BattleMon *mon = (BattleMon *)storage[i];
        party.mons[i] = mon; mon->source = mon; mon->species = 7; storage[i][0x141] = 3;
        mon->level = level; mon->exp = level * level * level; hp[i] = 1;
    }
}
static u32 Split(u32 total, u32 able)
{
    AwardFrame frame = { NULL, &party, (BattleMon *)enemy };
    return ShareExperience(total, able, awards, &frame);
}

int main(void)
{
    /* Off: the original division, and nobody else is touched. */
    Reset(0, 0, 10); assert(Split(200, 1) == 200);
    for (int i = 0; i < 6; i++) assert(!awards[i].exp);
    config = 0xFFFFFFFF; assert(Split(200, 1) == 200 && !awards[1].exp); /* foreign memory is not a setting */

    /* Two participants keep a half each; the bench gets the chosen part of one half. */
    Reset(75, 0, 10); tookCount = 2; took[1] = 4; assert(Split(201, 2) == 100);
    assert(!awards[0].exp && !awards[4].exp && awards[1].exp == 75 && awards[5].exp == 75);

    /* Excluded: fainted, egg, level 100, at or above the cap. A held Exp. Share keeps the better award. */
    Reset(50, 20, 10); hp[1] = 0; egg[2] = 1; party.mons[3]->level = 100; party.mons[4]->level = 20; awards[5].exp = 80;
    Split(100, 1); assert(!awards[1].exp && !awards[2].exp && !awards[3].exp && !awards[4].exp && awards[5].exp == 80);
    Reset(100, 0, 10); awards[5].exp = 80; Split(100, 1); assert(awards[5].exp == 100);

    /* Never zero, never outside a short party, nothing to share when no participant is able. */
    Reset(50, 0, 10); party.count = 3; Split(1, 1); assert(awards[2].exp == 1 && !awards[3].exp);
    Reset(50, 0, 10); assert(Split(100, 0) == 100 && !awards[1].exp);

    /* The gain stops exactly at the cap, after every bonus, with MultiXP off as well. */
    Reset(0, 12, 10); BattleMon *mon = party.mons[0];
    assert(LimitExperience(100, mon) == 100 && LimitExperience(50000, mon) == 12 * 12 * 12 - 1000);
    passPower = 200; assert(LimitExperience(300, mon) == 600 && LimitExperience(400, mon) == 728);
    mon->level = 12; assert(!LimitExperience(300, mon)); mon->level = 40; assert(!LimitExperience(300, mon));
    Reset(100, 0, 10); assert(LimitExperience(50000, party.mons[0]) == 50000);

    /* Rare Candy: refused like at level 100, only from the cap. */
    Reset(0, 12, 11); assert(CandyLevel(storage[0], PARAM_LEVEL, NULL) == 11);
    party.mons[0]->level = 12; assert(CandyLevel(storage[0], PARAM_LEVEL, NULL) == 100);
    party.mons[0]->level = 30; assert(CandyLevel(storage[0], PARAM_LEVEL, NULL) == 100);
    Reset(70, 0, 30); assert(CandyLevel(storage[0], PARAM_LEVEL, NULL) == 30);
    puts("OK");
    return 0;
}
