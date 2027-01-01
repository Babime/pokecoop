/* Bout de la mémoire principale que le jeu n'utilise jamais : juste sous la zone réservée à l'autre processeur. */
SECTIONS
{
  . = DEFINED(PLACE) ? PLACE : 0x023D0000;
  .text : { KEEP(*(.table)) KEEP(*(.slots)) *(.text*) *(.rodata*) }
  /DISCARD/ : { *(.comment) *(.ARM.attributes) *(.note*) }
  .data : { *(.data*) *(.bss*) *(COMMON) }
  ASSERT(SIZEOF(.data) == 0, "pas de variable ici : tout va dans la boîte aux lettres")
  ASSERT(SIZEOF(.text) <= (DEFINED(PLACE) ? 0x1000 : 0x1E00), "programme trop grand")
}
