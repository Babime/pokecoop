/* BPEE v0. Addresses from https://github.com/pret/pokeemerald/tree/symbols. */
Cmd_getexp = 0x0804A32D;
GetMonData = 0x0806A519;
IsTradedMon = 0x0806E8A9;
GetItemHoldEffect = 0x080D74DD;
ItemUseCB_RareCandy = 0x081B7405;
gBattleTypeFlags = 0x02022FEC;
gBattleBufferA = 0x02023064;
gBattleControllerExecFlags = 0x02024068;
gBattleMoveDamage = 0x020241F0;
gExpShareExp = 0x02024402;
gBattleScripting = 0x02024474;
gBattleStruct = 0x0202449C;
gPlayerParty = 0x020244EC;
gSpecialVar_ItemId = 0x0203CE7C;
gPartyMenu = 0x0203CEC8;
gSaveBlock1Ptr = 0x03005D8C;
gExperienceTables = 0x0831F72C;
gSpeciesInfo = 0x083203CC;
settings = 0x0203FFEC;

SECTIONS
{
    . = 0x08FF8000;
    .text : { KEEP(*(.entry)) *(.text*) *(.rodata*) }
    /DISCARD/ : { *(.comment) *(.ARM.attributes) *(.note*) }
    .data : { *(.data*) *(.bss*) *(COMMON) }
    ASSERT(SIZEOF(.data) == 0, "Les réglages sont les seules données persistantes en RAM.")
}
