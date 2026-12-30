#!/bin/sh
# Recompile java.exe et Boot.class, après un changement de java.c ou Boot.java (Ubuntu) :
#   sudo apt install gcc-mingw-w64-x86-64 openjdk-21-jdk-headless && sh compiler.sh
# Les deux fichiers sont dans le dépôt : fabriquer le paquet ne demande ni compilateur ni Linux.
set -e
cd "$(dirname "$0")"
x86_64-w64-mingw32-gcc -Os -Wall -Wextra -s -mwindows -Wl,--no-insert-timestamp -o java.exe java.c -lshell32
javac --release 21 -g:none Boot.java
sha256sum java.c Boot.java java.exe Boot.class > compile.txt
