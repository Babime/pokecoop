#include <assert.h>
#include <stddef.h>
#include <string.h>

#include "../../tools/experience-gba/experience.c"

volatile u32 settings, gBattleControllerExecFlags;
u32 gBattleTypeFlags;
u8 gBattleScripting[40], battle[200], *gBattleStruct = battle;
u8 gPlayerParty[6][100], gBattleBufferA[4][512], save[0x3D88], *gSaveBlock1Ptr = save;
u8 gPartyMenu[20];
s32 gBattleMoveDamage;
u16 gExpShareExp, gSpecialVar_ItemId, gPartnerTrainerId;
const u32 gBattleScriptingCommandsTable[0x40] = { 0 };
const u8 gSpeciesInfo[412][28] = { {0} };
const u32 gExperienceTables[8][101] = { [0] = { [13] = 1000, [14] = 1200 } };

static u32 mons[6][64], awarded[6], calls[6];
static u8 sent, finished;
static u16 base, heldPart, itemConsumed;

u32 GetMonData3(u8 *mon, int field, void *result)
{
    assert(result == NULL && field >= 0 && field < 64);
    return mons[(mon - &gPlayerParty[0][0]) / 100][field];
}

u8 IsTradedMon(u8 *mon) { (void)mon; return 0; }
u8 GetItemHoldEffect(u16 item) { return item == 182 ? 25 : 0; }

/* Fake cartridge callbacks. They record only the dispatch inputs and outputs used by the patch. */
void Cmd_getexp(void)
{
    u8 *state = gBattleScripting + 0x1C;
    u8 *slot = battle + 0x10;
    u8 *mask = battle + 0x53;
    if (*state == 1)
    {
        *slot = 0;
        *mask = sent;
        gExpShareExp = heldPart;
        *state = 2;
    }
    if (gBattleControllerExecFlags)
        return;
    if (*state == 2)
    {
        u32 value = (*mask & 1 ? base : 0) + (mons[*slot][12] == 182 ? gExpShareExp : 0);
        *mask >>= 1;
        *state = 5;
        gBattleMoveDamage = 0;
        if (value && mons[*slot][56] < 100 && mons[*slot][57])
        {
            gBattleMoveDamage = value;
            *state = 3;
            gBattleBufferA[0][0] = 16;
            gBattleBufferA[0][2] = 13;
            gBattleBufferA[0][56] = value;
            gBattleControllerExecFlags = 1;
        }
    }
    else if (*state == 3)
    {
        assert(gBattleMoveDamage >= 0);
        if (gBattleMoveDamage)
            calls[*slot]++;
        mons[*slot][25] += gBattleMoveDamage;
        awarded[*slot] += gBattleMoveDamage;
        if (mons[*slot][25] >= 1000 && mons[*slot][56] < 13)
            mons[*slot][56] = 13;
        *state = 5;
        gBattleMoveDamage = 0;
    }
    else if (*state == 5)
        *state = ++*slot < 6 ? 2 : 6;
    else if (*state == 6)
        finished = 1;
}

void ItemUseCB_RareCandy(u8 task, Task next)
{
    (void)task;
    (void)next;
    if (gSpecialVar_ItemId)
    {
        itemConsumed++;
        mons[gPartyMenu[9]][56]++;
    }
}

static void SetUp(void)
{
    memset(mons, 0, sizeof(mons));
    memset(awarded, 0, sizeof(awarded));
    memset(calls, 0, sizeof(calls));
    for (unsigned i = 0; i < 6; i++)
    {
        mons[i][11] = 1;
        mons[i][25] = 900;
        mons[i][56] = 12;
        mons[i][57] = 25;
    }
    mons[2][12] = 182;
    mons[3][57] = 0;
    mons[4][45] = 1;
    mons[5][11] = 0;
    mons[5][57] = 0;
    sent = 2;
    base = 125;
    heldPart = 88;
    gBattleTypeFlags = 0;
    gBattleControllerExecFlags = 0;
}

static void DefeatFoe(void)
{
    gBattleScripting[0x1C] = 1;
    finished = 0;
    for (unsigned frame = 0; !finished && frame < 60; frame++)
    {
        AwardExperience();
        if (gBattleControllerExecFlags)
        {
            assert((u32)gBattleMoveDamage == (u32)(gBattleBufferA[0][56] | gBattleBufferA[0][57] << 8));
            u8 slot = battle[0x10];
            u32 before = awarded[slot];
            AwardExperience();
            assert(awarded[slot] == before);
            gBattleControllerExecFlags = 0;
        }
    }
    assert(finished && gExpShareExp == heldPart);
}

int main(void)
{
    SetUp();
    settings = 0x58500000 | 50;
    DefeatFoe();
    assert(awarded[0] == 62 && awarded[1] == 125 && awarded[2] == 88);
    assert(!awarded[3] && !awarded[4] && !awarded[5]);
    assert(calls[0] == 1 && calls[1] == 1 && calls[2] == 1);
    DefeatFoe();
    assert(calls[0] == 2 && calls[1] == 2 && calls[2] == 2);

    SetUp();
    settings = 0x58500000 | 100;
    sent = 3; /* Both active battlers retain the native award. */
    DefeatFoe();
    assert(awarded[0] == 125 && awarded[1] == 125 && awarded[2] == 125 && calls[2] == 1);

    SetUp();
    settings = 0x58500000 | 49;
    DefeatFoe();
    assert(awarded[0] == 0 && awarded[1] == 125 && awarded[2] == 88);

    SetUp();
    settings = 0x58500000 | (13 << 8) | 100;
    mons[1][56] = 15;
    mons[1][25] = 1400;
    DefeatFoe();
    DefeatFoe();
    assert(awarded[0] == 100 && mons[0][56] == 13 && mons[0][25] == 1000);
    assert(awarded[1] == 0 && mons[1][56] == 15 && mons[1][25] == 1400);
    assert(awarded[2] == 100 && mons[2][56] == 13 && mons[2][25] == 1000);

    SetUp();
    settings = 0x58500000 | (13 << 8);
    DefeatFoe();
    assert(awarded[0] == 0 && awarded[1] == 100 && awarded[2] == 88);
    gSpecialVar_ItemId = 68;
    gPartyMenu[9] = 1;
    UseRareCandy(0, NULL);
    assert(itemConsumed == 0 && mons[1][56] == 13 && gSpecialVar_ItemId == 68);
    gPartyMenu[9] = 0;
    UseRareCandy(0, NULL);
    assert(itemConsumed == 1 && mons[0][56] == 13);
    return 0;
}
