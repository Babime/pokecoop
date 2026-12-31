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
