/* PokeCoop code. The original game owns the award loop and all writes to Pokémon. */
typedef unsigned char u8;
typedef unsigned short u16;
typedef unsigned int u32;
typedef int s32;

enum {
    PARTY_SIZE = 6, MON_SIZE = 100, MAX_LEVEL = 100, SPECIES_COUNT = 412,
    MON_BAD_EGG = 4, MON_SPECIES = 11, MON_ITEM = 12, MON_EXP = 25,
    MON_EGG = 45, MON_LEVEL = 56, MON_HP = 57,
    STATE = 0x1C, RECIPIENT = 0x10, SENT_IN = 0x53,
    TRAINER = 1 << 3, PARTNER = 1 << 22, LINK = (1 << 1) | (1 << 25),
    PARTNER_PLAYER = 0xC03, PRINT_STRING = 16, EXP_MESSAGE = 13, EXP_NUMBER = 56
};

extern volatile u32 settings;
extern u32 gBattleTypeFlags;
extern volatile u32 gBattleControllerExecFlags;
extern u8 gBattleScripting[], *gBattleStruct, gPlayerParty[PARTY_SIZE][MON_SIZE];
extern u8 gBattleBufferA[4][512], *gSaveBlock1Ptr;
extern s32 gBattleMoveDamage;
extern u16 gExpShareExp;
extern u16 gSpecialVar_ItemId, gPartnerTrainerId;
extern u8 gPartyMenu[];
extern const u8 gSpeciesInfo[SPECIES_COUNT][28];
extern const u32 gExperienceTables[8][101];
extern void Cmd_getexp(void);
extern u32 GetMonData3(u8 *mon, int field, void *result);
extern u8 IsTradedMon(u8 *mon);
extern u8 GetItemHoldEffect(u16 item);
typedef void (*Task)(u8);
extern void ItemUseCB_RareCandy(u8 task, Task next);

/* PokeCoop writes the displaced first instructions of the detoured function here. */
__attribute__((section(".slots"), aligned(4), used)) static const u32 slot_candy[10] = { 0 };
#ifdef __arm__
#define NATIVE_CANDY ((void (*)(u8, Task))((u32)slot_candy | 1))
#else
#define NATIVE_CANDY ItemUseCB_RareCandy /* tests/experience-gba/native.c */
#endif

static u32 Field(u8 *mon, int field) { return GetMonData3(mon, field, (void *)0); }

static u32 Limit(u8 *mon, u32 species, u32 level, u32 cap, u32 amount)
{
    if (!cap)
        return amount;
    if (level >= cap)
        return 0;
    u32 growth = gSpeciesInfo[species][0x13];
    if (growth >= 8)
        return 0;
    u32 current = Field(mon, MON_EXP);
    u32 target = gExperienceTables[growth][cap];
    u32 available = target > current ? target - current : 0;
    return amount < available ? amount : available;
}

static u32 NativeItemShare(u8 *mon, u16 share)
{
    if (!share)
        return 0;
    u16 item = Field(mon, MON_ITEM);
    /* The e-Reader berry uses its saved effect, just like the native command. */
    u8 effect = item == 175 ? gSaveBlock1Ptr[0x3226] : GetItemHoldEffect(item);
    if (effect != 25)
        return 0;
    u32 amount = share;
    if (gBattleTypeFlags & TRAINER)
        amount = amount * 3 / 2;
    if (IsTradedMon(mon))
        amount = amount * 3 / 2;
    return amount;
}

static void SetAward(u32 amount)
{
    gBattleMoveDamage = (s32)amount;
    /* The original command already queued its text. Update only its numeric field. */
    for (unsigned battler = 0; battler < 4; battler += 2)
    {
        u8 *msg = gBattleBufferA[battler];
        if ((gBattleControllerExecFlags & (1u << battler)) &&
            msg[0] == PRINT_STRING && msg[2] == EXP_MESSAGE && !msg[3])
        {
            msg[EXP_NUMBER] = amount;
            msg[EXP_NUMBER + 1] = amount >> 8;
            msg[EXP_NUMBER + 2] = 0;
            msg[EXP_NUMBER + 3] = 0;
        }
    }
}

void AwardExperience(void)
{
    u32 config = settings;
    u32 cap = (config >> 8) & 0xFF;
    u32 share = config & 0xFF;
    if (share < 50 || share > 100)
        share = 0;
    if (cap > MAX_LEVEL)
        cap = 0;
    if ((config >> 16) != 0x5850 || (!share && !cap) || (gBattleTypeFlags & LINK))
    {
        Cmd_getexp();
        return;
    }

    u8 *state = &gBattleScripting[STATE];
    if (*state == 1 && !gBattleControllerExecFlags)
    {
        /* State 1 counts native recipients. Defer its state 2 fall-through to below. */
        gBattleControllerExecFlags = 1;
        Cmd_getexp();
        gBattleControllerExecFlags = 0;
    }
    if ((*state != 2 && *state != 3) || gBattleControllerExecFlags)
    {
        Cmd_getexp();
        return;
    }

    u8 slot = gBattleStruct[RECIPIENT];
    /* In a two-player battle, tools/duo-gba has already skipped the other player's slots. */
    if (slot >= ((gBattleTypeFlags & PARTNER) && gPartnerTrainerId != PARTNER_PLAYER ? 3 : PARTY_SIZE))
    {
        Cmd_getexp();
        return;
    }
    u8 *mon = gPlayerParty[slot];
    u32 species = Field(mon, MON_SPECIES);
    u32 level = Field(mon, MON_LEVEL);
    if (!species || species >= SPECIES_COUNT || !level || level > MAX_LEVEL ||
        !Field(mon, MON_HP) || Field(mon, MON_BAD_EGG) || Field(mon, MON_EGG))
    {
        Cmd_getexp();
        return;
    }

    if (*state == 3)
    {
        u32 amount = gBattleMoveDamage > 0 ? (u32)gBattleMoveDamage : 0;
        gBattleMoveDamage = (s32)Limit(mon, species, level, cap, amount);
        if (!gBattleMoveDamage)
            *state = 5; /* No award to emit. Let the original iterator advance. */
        Cmd_getexp();
        return;
    }

    if (share && !(gBattleStruct[SENT_IN] & 1) && level < MAX_LEVEL && (!cap || level < cap))
    {
        u32 itemShare = NativeItemShare(mon, gExpShareExp);
        u16 savedShare = gExpShareExp;
        /* The native command consumes this low bit. Other slots and foes are unchanged. */
        gBattleStruct[SENT_IN] |= 1;
        gExpShareExp = 0;
        Cmd_getexp();
        gExpShareExp = savedShare;
        if (*state == 3)
        {
            u32 full = (u32)gBattleMoveDamage;
            u32 amount = full * share / 100;
            if (full && !amount)
                amount = 1;
            if (itemShare > amount)
                amount = itemShare;
            SetAward(Limit(mon, species, level, cap, amount));
        }
        return;
    }

    Cmd_getexp();
    if (*state == 3 && cap)
        SetAward(Limit(mon, species, level, cap, (u32)gBattleMoveDamage));
}

void UseRareCandy(u8 task, Task next)
{
    u32 config = settings;
    u32 cap = (config >> 8) & 0xFF;
    u8 slot = gPartyMenu[9];
    if ((config >> 16) != 0x5850 || !cap || cap > MAX_LEVEL || slot >= PARTY_SIZE ||
        Field(gPlayerParty[slot], MON_LEVEL) < cap)
    {
        NATIVE_CANDY(task, next);
        return;
    }

    /* ITEM_NONE makes the native item effect report failure without consuming the candy. */
    u16 item = gSpecialVar_ItemId;
    gSpecialVar_ItemId = 0;
    NATIVE_CANDY(task, next);
    gSpecialVar_ItemId = item;
}

/* Read by PokeCoop, which installs the hooks. Same table as tools/duo-gba. */
typedef struct { u32 kind; const void *at, *to, *back; } Hook;
extern const u32 gBattleScriptingCommandsTable[];

__attribute__((section(".table"), used))
const struct { u32 magic, version, count; volatile u32 *mailbox; Hook hooks[2]; } gTable =
{
    0x32505850, 2, 2, &settings,
    {
        { 2, &gBattleScriptingCommandsTable[0x23], AwardExperience, Cmd_getexp },
        { 0, ItemUseCB_RareCandy, UseRareCandy, slot_candy },
    }
};
