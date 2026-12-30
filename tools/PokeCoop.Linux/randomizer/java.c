/* Le « java.exe » que PokeCoop trouve sous Linux. Sous Wine, il lance le Java de Linux à la place de celui de Windows.
 *
 * Pourquoi : l'outil range les types des Pokémon selon l'identité des objets de Java. Java pour Windows, lancé par Wine,
 * ne donne pas le même ordre que sur un vrai Windows ; Java pour Linux, recalé par Boot.java, si.
 *
 * Wine ne donne ni numéro de processus ni tubes aux programmes Linux qu'il lance. L'échange passe donc par des fichiers,
 * dans un dossier temporaire : args (dossier courant puis arguments, un par ligne), sortie, erreurs, code, et battement,
 * que ce programme change sans arrêt. Quand il s'arrête (PokeCoop annule), le script « lancer » arrête Java.
 */
#include <windows.h>
#include <shellapi.h>
#include <stdio.h>

#define LANCEUR L"Z:\\opt\\pokecoop\\randomizer\\lancer"

typedef char *(CDECL *UnixName)(const WCHAR *);
static UnixName unix_name;
static WCHAR box[MAX_PATH];

static int fail(const char *text) { fprintf(stderr, "PokeCoop : %s (erreur %lu)\n", text, GetLastError()); return 1; }

static HANDLE in_box(const WCHAR *name, DWORD access, DWORD how)
{
    WCHAR path[MAX_PATH * 2]; wsprintfW(path, L"%s\\%s", box, name);
    return CreateFileW(path, access, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, how, 0, NULL);
}

static BOOL put(HANDLE file, const char *text) { DWORD n; return WriteFile(file, text, (DWORD)strlen(text), &n, NULL) && WriteFile(file, "\n", 1, &n, NULL); }

/* « Z:\home\... » devient « /home/... ». Le reste passe tel quel. */
static BOOL put_arg(HANDLE file, const WCHAR *arg, BOOL force)
{
    if (force || (arg[0] && arg[1] == ':' && (arg[2] == '\\' || arg[2] == '/')))
    {
        char *name = unix_name(arg); BOOL ok = name && put(file, name);
        if (name) HeapFree(GetProcessHeap(), 0, name);
        return ok;
    }
    char text[32768]; if (wcspbrk(arg, L"\r\n") || !WideCharToMultiByte(CP_UTF8, 0, arg, -1, text, sizeof text, NULL, NULL)) return FALSE;
    return put(file, text);
}

/* Recopie ce que Java a écrit depuis la dernière fois. */
static void relay(HANDLE from, DWORD to)
{
    char buffer[8192]; DWORD n, m;
    if (from != INVALID_HANDLE_VALUE) while (ReadFile(from, buffer, sizeof buffer, &n, NULL) && n) WriteFile(GetStdHandle(to), buffer, n, &m, NULL);
}

int main(void)
{
    unix_name = (UnixName)(void *)GetProcAddress(GetModuleHandleW(L"kernel32"), "wine_get_unix_file_name");
    if (!unix_name) return fail("ce java.exe ne sert que sous Linux, avec Wine");
    int count; WCHAR **args = CommandLineToArgvW(GetCommandLineW(), &count);
    WCHAR temp[MAX_PATH], here[32768];
    if (!args || !GetTempPathW(MAX_PATH - 60, temp) || !GetCurrentDirectoryW(32768, here)) return fail("dossier temporaire introuvable");
    wsprintfW(box, L"%spokecoop-java-%lu-%lu", temp, GetCurrentProcessId(), GetTickCount());
    if (!CreateDirectoryW(box, NULL)) return fail("dossier temporaire impossible a creer");

    HANDLE file = in_box(L"args", GENERIC_WRITE, CREATE_NEW); BOOL ok = file != INVALID_HANDLE_VALUE && put_arg(file, here, TRUE);
    for (int i = 1; ok && i < count; i++) ok = put_arg(file, args[i], FALSE);
    if (file != INVALID_HANDLE_VALUE) CloseHandle(file);
    if (!ok) return fail("arguments illisibles");
    HANDLE beat = in_box(L"battement", GENERIC_WRITE, CREATE_NEW); put(beat, "0");

    char *box_name = unix_name(box); WCHAR box_wide[MAX_PATH * 2], line[MAX_PATH * 4];
    MultiByteToWideChar(CP_UTF8, 0, box_name, -1, box_wide, MAX_PATH * 2); wsprintfW(line, L"\"%s\" \"%s\"", LANCEUR, box_wide);
    STARTUPINFOW si = { .cb = sizeof si }; PROCESS_INFORMATION pi;
    if (!CreateProcessW(LANCEUR, line, NULL, NULL, FALSE, 0, NULL, NULL, &si, &pi)) return fail("Java pour Linux ne se lance pas");

    HANDLE out = INVALID_HANDLE_VALUE, err = INVALID_HANDLE_VALUE, code = INVALID_HANDLE_VALUE;
    for (DWORD turn = 1;; turn++)
    {
        /* L'ordre compte : une fois « code » présent, tout est écrit, et un dernier passage suffit. */
        code = in_box(L"code", GENERIC_READ, OPEN_EXISTING);
        if (out == INVALID_HANDLE_VALUE) out = in_box(L"sortie", GENERIC_READ, OPEN_EXISTING);
        if (err == INVALID_HANDLE_VALUE) err = in_box(L"erreurs", GENERIC_READ, OPEN_EXISTING);
        relay(out, STD_OUTPUT_HANDLE); relay(err, STD_ERROR_HANDLE);
        if (code != INVALID_HANDLE_VALUE) break;
        if (out == INVALID_HANDLE_VALUE && turn > 300) return fail("Java pour Linux ne repond pas");
        char text[16]; sprintf(text, "%lu", turn); SetFilePointer(beat, 0, NULL, FILE_BEGIN); put(beat, text);
        Sleep(100);
    }
    char text[16] = ""; DWORD n; ReadFile(code, text, sizeof text - 1, &n, NULL);
    CloseHandle(code); CloseHandle(out); CloseHandle(err); CloseHandle(beat);
    const WCHAR *names[] = { L"args", L"battement", L"sortie", L"erreurs", L"code" };
    for (int i = 0; i < 5; i++) { WCHAR path[MAX_PATH * 2]; wsprintfW(path, L"%s\\%s", box, names[i]); DeleteFileW(path); }
    RemoveDirectoryW(box);
    return n ? atoi(text) : 1;
}
