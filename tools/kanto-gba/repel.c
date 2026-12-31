// Repousse permanent de PokeCoop pour Rouge Feu et Vert Feuille en français.
typedef unsigned char u8;
typedef unsigned int u32;
typedef struct { u8 bytes[100]; } Mon;

extern Mon gPlayerParty[6];
extern u32 GetMonData(Mon *mon, u32 field, void *out);
extern u8 IsWildLevelAllowedByRepel(u8 level);

enum { MonEgg = 45, MonLevel = 56, MonHp = 57 };
#define ENABLED (*(volatile u8 *)0x0203FF40)
#define MAGIC 0x3150524B

__attribute__((section(".slots"), aligned(4), used))
static const u32 original[10] = { 0 };

static u8 Repel(u8 level)
{
    if (ENABLED != 0xA7)
        return ((u8 (*)(u8))((u32)original | 1))(level);

    for (u32 i = 0; i < 6; i++)
    {
        Mon *mon = &gPlayerParty[i];
        if (GetMonData(mon, MonHp, 0) && !GetMonData(mon, MonEgg, 0))
            return level >= GetMonData(mon, MonLevel, 0);
    }

    return 0;
}

__attribute__((section(".table"), used))
const struct
{
    u32 magic, version, count, mailbox;
    struct { u32 kind; const void *at, *to, *back; } hook;
} table = { MAGIC, 1, 1, (u32)&ENABLED, { 0, IsWildLevelAllowedByRepel, Repel, original } };
