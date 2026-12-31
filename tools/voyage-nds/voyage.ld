/* Juste après le programme d'expérience (tools/experience-nds), dans la mémoire que le jeu n'utilise pas. */
SECTIONS
{
    . = 0x023D8400;
    .text : { KEEP(*(.box)) *(.text*) *(.rodata*) }
    /DISCARD/ : { *(.comment) *(.ARM.attributes) *(.note*) }
    .data : { *(.data*) *(.bss*) *(COMMON) }
    ASSERT(SIZEOF(.data) == 0, "Tout ce qui change est dans la boîte.")
    ASSERT(SIZEOF(.text) <= 0x400, "Programme trop grand.")
}
