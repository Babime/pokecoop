/* IREO v0. Names from https://github.com/fuddlesworth/pokebw2 (config/b2_us); each address was compared with IREO. */
Divide = 0x0208D868;
PassPowerExp = 0x020137F1;
LevelExp = 0x0201D5B5;
PartyParam = 0x0201CCF9;
IsFainted = 0x021BB369;
ConfrontedCount = 0x021BC605;
ConfrontedId = 0x021BC60D;
MonId = 0x021BAC41;
config = 0x023D8004;

/* Unused end of main RAM, just after the 32 KiB reserved by tools/duo-nds. */
SECTIONS
{
    . = 0x023D8000;
    .text : { KEEP(*(.entry)) *(.text*) *(.rodata*) }
    /DISCARD/ : { *(.comment) *(.ARM.attributes) *(.note*) }
    .data : { *(.data*) *(.bss*) *(COMMON) }
    ASSERT(SIZEOF(.data) == 0, "Les réglages sont les seules données persistantes en RAM.")
    ASSERT(SIZEOF(.text) <= 0x400, "Programme trop grand.")
}
