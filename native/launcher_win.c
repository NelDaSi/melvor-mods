// MelvorModsLauncher.exe – the Windows counterpart of scripts/launch.sh. Starts Melvor2.exe with the same
// environment launch.sh sets, then loads melvormods.dll (native/shim_win.c) into it with
// CreateRemoteThread + LoadLibraryW. Windows has no DYLD_INSERT_LIBRARIES / LD_PRELOAD, so this replaces it.
// Nothing is written into the Steam install. Steam must be running.
//
// Game folder: MELVOR_GAME_DIR, else <home>\game.txt (written by scripts/deploy.ps1), else the default Steam path.
// Extra command-line arguments are passed on to the game.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <tlhelp32.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <time.h>
#include <wchar.h>

#define STEAM_APP_ID L"3218350"
#define GAME_EXE L"Melvor2.exe"
#define GAME_DATA_SUBDIR L"data_GamesByMalcs.Melvor2_windows_x86_64"
#define DEFAULT_GAME_DIR L"C:\\Program Files (x86)\\Steam\\steamapps\\common\\Melvor Idle 2"
#define TITLE L"Melvor Mods"

static wchar_t home[MAX_PATH], logpath[MAX_PATH + 16];

static void logf_(const char *fmt, ...) {
    FILE *f = _wfopen(logpath, L"a"); if (!f) return;
    fprintf(f, "%lld [launcher] ", (long long)time(NULL));
    va_list ap; va_start(ap, fmt); vfprintf(f, fmt, ap); va_end(ap);
    fputc('\n', f); fclose(f);
}

static void fail(const wchar_t *msg) {
    logf_("%ls", msg);
    MessageBoxW(NULL, msg, TITLE, MB_OK | MB_ICONERROR);
}

static int file_exists(const wchar_t *p) {
    DWORD a = GetFileAttributesW(p);
    return a != INVALID_FILE_ATTRIBUTES && !(a & FILE_ATTRIBUTE_DIRECTORY);
}

static int process_running(const wchar_t *exe) {
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if (snap == INVALID_HANDLE_VALUE) return 0;
    PROCESSENTRY32W pe = { sizeof pe }; int found = 0;
    for (BOOL ok = Process32FirstW(snap, &pe); ok && !found; ok = Process32NextW(snap, &pe))
        found = _wcsicmp(pe.szExeFile, exe) == 0;
    CloseHandle(snap);
    return found;
}

// Has the new process's loader mapped kernel32 yet? (LoadLibraryW must exist in it before we call it there.)
static int has_kernel32(DWORD pid) {
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE, pid);
    if (snap == INVALID_HANDLE_VALUE) return 0;
    MODULEENTRY32W me = { sizeof me }; int found = 0;
    for (BOOL ok = Module32FirstW(snap, &me); ok && !found; ok = Module32NextW(snap, &me))
        found = _wcsicmp(me.szModule, L"kernel32.dll") == 0;
    CloseHandle(snap);
    return found;
}

static int read_game_txt(wchar_t *out, DWORD cap) {
    wchar_t p[MAX_PATH + 16]; swprintf(p, MAX_PATH + 16, L"%ls\\game.txt", home);
    FILE *f = _wfopen(p, L"r, ccs=UTF-8"); if (!f) return 0;
    int ok = fgetws(out, (int)cap, f) != NULL; fclose(f);
    if (!ok) return 0;
    size_t n = wcslen(out);
    while (n && (out[n - 1] == L'\n' || out[n - 1] == L'\r' || out[n - 1] == L' ' || out[n - 1] == L'\\')) out[--n] = 0;
    return n > 0;
}

int WINAPI wWinMain(HINSTANCE inst, HINSTANCE prev, PWSTR cmdline, int show) {
    (void)inst; (void)prev; (void)show;
    DWORD n = GetEnvironmentVariableW(L"MELVOR_MODS_HOME", home, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) {
        wchar_t profile[MAX_PATH];
        n = GetEnvironmentVariableW(L"USERPROFILE", profile, MAX_PATH);
        if (n == 0 || n >= MAX_PATH) { MessageBoxW(NULL, L"USERPROFILE is not set.", TITLE, MB_OK | MB_ICONERROR); return 1; }
        swprintf(home, MAX_PATH, L"%ls\\melvor-mods-runtime", profile);
    }
    swprintf(logpath, MAX_PATH + 16, L"%ls\\shim.log", home);

    wchar_t game_dir[MAX_PATH], exe[MAX_PATH * 2], data_dir[MAX_PATH * 2], dll[MAX_PATH * 2], loaded[MAX_PATH * 2];
    n = GetEnvironmentVariableW(L"MELVOR_GAME_DIR", game_dir, MAX_PATH);
    if ((n == 0 || n >= MAX_PATH) && !read_game_txt(game_dir, MAX_PATH)) wcscpy_s(game_dir, MAX_PATH, DEFAULT_GAME_DIR);
    swprintf(exe, MAX_PATH * 2, L"%ls\\" GAME_EXE, game_dir);
    swprintf(data_dir, MAX_PATH * 2, L"%ls\\" GAME_DATA_SUBDIR, game_dir);
    swprintf(dll, MAX_PATH * 2, L"%ls\\melvormods.dll", home);

    wchar_t msg[MAX_PATH * 3];
    if (!file_exists(exe)) { swprintf(msg, MAX_PATH * 3, L"Melvor Idle 2 not found:\n%ls\n\nRun scripts\\deploy.ps1 again or set MELVOR_GAME_DIR.", exe); fail(msg); return 1; }
    if (!file_exists(dll)) { swprintf(msg, MAX_PATH * 3, L"Mod loader not installed:\n%ls\n\nRun scripts\\deploy.ps1 first.", dll); fail(msg); return 1; }
    if (process_running(GAME_EXE)) { fail(L"Melvor Idle 2 is already running. Quit it first, then start Melvor Mods again."); return 1; }
    if (!process_running(L"steam.exe")) { fail(L"Start Steam first, then start Melvor Mods again."); return 1; }

    // Same environment as launch.sh. Without SteamAppId the game relaunches itself through Steam (without mods).
    SetEnvironmentVariableW(L"SteamAppId", STEAM_APP_ID);
    SetEnvironmentVariableW(L"SteamGameId", STEAM_APP_ID);
    SetEnvironmentVariableW(L"MELVOR_MODS_HOME", home);
    SetEnvironmentVariableW(L"MELVOR_GAME_DATA_DIR", data_dir);
    swprintf(loaded, MAX_PATH * 2, L"%ls\\loaded.txt", home);
    DeleteFileW(loaded);

    // Steam starts the game with "--rendering-driver d3d12" (its launch option). Without it Godot falls back to
    // Vulkan, whose swapchain cannot be rebuilt after the window is minimized on Windows: the picture freezes
    // ("Couldn't create Vulkan swapchain") while the game keeps running. Pass the same driver unless one is given.
    const wchar_t *driver = wcsstr(cmdline, L"--rendering-driver") ? L"" : L" --rendering-driver d3d12";
    size_t cl_cap = wcslen(exe) + wcslen(cmdline) + wcslen(driver) + 8;
    wchar_t *cl = (wchar_t *)calloc(cl_cap, sizeof(wchar_t));
    if (!cl) return 1;
    swprintf(cl, cl_cap, L"\"%ls\"%ls%ls%ls", exe, cmdline[0] ? L" " : L"", cmdline, driver);

    STARTUPINFOW si = { sizeof si }; PROCESS_INFORMATION pi = { 0 };
    if (!CreateProcessW(exe, cl, NULL, NULL, FALSE, 0, NULL, game_dir, &si, &pi)) {
        swprintf(msg, MAX_PATH * 3, L"Could not start the game (error %lu).", GetLastError()); fail(msg); return 1;
    }
    logf_("started %ls pid %lu", exe, pi.dwProcessId);

    // Wait until the game's loader has mapped kernel32 (a few ms), then inject. Timing is not critical:
    // the shim itself waits for coreclr, and also works if coreclr is already up.
    int ready = 0;
    for (int i = 0; i < 200 && !ready; i++) {
        if (WaitForSingleObject(pi.hProcess, 0) == WAIT_OBJECT_0) break;
        ready = has_kernel32(pi.dwProcessId);
        if (!ready) Sleep(25);
    }
    if (!ready) { fail(L"The game exited or never finished starting; mods were not loaded."); return 1; }

    size_t bytes = (wcslen(dll) + 1) * sizeof(wchar_t);
    void *remote = VirtualAllocEx(pi.hProcess, NULL, bytes, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (!remote || !WriteProcessMemory(pi.hProcess, remote, dll, bytes, NULL)) {
        swprintf(msg, MAX_PATH * 3, L"Could not write into the game process (error %lu); mods were not loaded.", GetLastError()); fail(msg); return 1;
    }
    // kernel32 is mapped at the same address in every process of this boot, so our LoadLibraryW is theirs too.
    LPTHREAD_START_ROUTINE loadlib = (LPTHREAD_START_ROUTINE)GetProcAddress(GetModuleHandleW(L"kernel32.dll"), "LoadLibraryW");
    HANDLE t = CreateRemoteThread(pi.hProcess, NULL, 0, loadlib, remote, 0, NULL);
    if (!t) { swprintf(msg, MAX_PATH * 3, L"Could not load the mod loader into the game (error %lu).", GetLastError()); fail(msg); return 1; }
    WaitForSingleObject(t, 15000);
    DWORD code = 0; GetExitCodeThread(t, &code);
    CloseHandle(t);
    VirtualFreeEx(pi.hProcess, remote, 0, MEM_RELEASE);
    if (code == 0) { fail(L"LoadLibraryW failed inside the game: melvormods.dll was not loaded (see shim.log)."); return 1; }
    logf_("melvormods.dll loaded into pid %lu", pi.dwProcessId);

    CloseHandle(pi.hThread); CloseHandle(pi.hProcess); free(cl);
    return 0;
}
