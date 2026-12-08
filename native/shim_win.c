// melvormods.dll – the Windows counterpart of shim.c. Loaded into Melvor2.exe by MelvorModsLauncher.exe
// (native/launcher_win.c, CreateRemoteThread + LoadLibraryW). Attaches to the .NET runtime Godot already
// started (hostfxr "already initialized" path) and calls MelvorMods.Core.Bootstrap.NativeEntry().
// Same flow as shim.c; the differences are Win32 APIs and hostfxr's char_t being wchar_t on Windows.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdarg.h>
#include <stdio.h>
#include <time.h>
#include <wchar.h>

typedef int (__cdecl *init_fn)(const wchar_t *runtime_config, const void *params, void **handle);
typedef int (__cdecl *get_delegate_fn)(void *handle, int type, void **delegate);
typedef int (__cdecl *close_fn)(void *handle);
typedef int (__stdcall *load_fn)(const wchar_t *asm_path, const wchar_t *type_name, const wchar_t *method,
                                 const wchar_t *delegate_type, void *reserved, void **out);

#define HDT_LOAD_ASSEMBLY_AND_GET_FUNCTION_POINTER 5
#define UNMANAGEDCALLERSONLY_METHOD ((const wchar_t *)-1)
#define GAME_DATA_SUBDIR L"data_GamesByMalcs.Melvor2_windows_x86_64"

static wchar_t home[MAX_PATH], logpath[MAX_PATH + 16];

static void logf_(const char *fmt, ...) {
    FILE *f = _wfopen(logpath, L"a"); if (!f) return;
    fprintf(f, "%lld [shim] ", (long long)time(NULL));
    va_list ap; va_start(ap, fmt); vfprintf(f, fmt, ap); va_end(ap);
    fputc('\n', f); fclose(f);
}

// MELVOR_GAME_DATA_DIR (set by the launcher), else <folder of Melvor2.exe>\data_..._windows_x86_64
static int game_data_dir(wchar_t *out, DWORD cap) {
    DWORD n = GetEnvironmentVariableW(L"MELVOR_GAME_DATA_DIR", out, cap);
    if (n > 0 && n < cap) return 1;
    n = GetModuleFileNameW(NULL, out, cap);
    if (n == 0 || n >= cap) return 0;
    wchar_t *slash = wcsrchr(out, L'\\'); if (!slash) return 0;
    slash[1] = 0;
    return wcscat_s(out, cap, GAME_DATA_SUBDIR) == 0;
}

static DWORD WINAPI worker(LPVOID arg) {
    (void)arg;
    wchar_t game_dir[MAX_PATH], path[MAX_PATH * 2];
    if (!game_data_dir(game_dir, MAX_PATH)) { logf_("could not work out the game data folder"); return 0; }
    logf_("injected into pid %lu; game data: %ls", GetCurrentProcessId(), game_dir);

    // wait for Godot to bring up coreclr
    HMODULE clr = NULL;
    for (int i = 0; i < 1200 && !clr; i++) {
        clr = GetModuleHandleW(L"coreclr.dll");
        if (!clr) Sleep(100);
    }
    if (!clr) { logf_("coreclr never loaded"); return 0; }
    logf_("coreclr loaded; letting runtime settle");
    Sleep(3000);

    HMODULE fxr = GetModuleHandleW(L"hostfxr.dll");
    if (!fxr) {
        swprintf(path, MAX_PATH * 2, L"%ls\\hostfxr.dll", game_dir);
        fxr = LoadLibraryW(path);
    }
    if (!fxr) { logf_("loading hostfxr failed: error %lu", GetLastError()); return 0; }
    init_fn init = (init_fn)GetProcAddress(fxr, "hostfxr_initialize_for_runtime_config");
    get_delegate_fn getd = (get_delegate_fn)GetProcAddress(fxr, "hostfxr_get_runtime_delegate");
    close_fn closef = (close_fn)GetProcAddress(fxr, "hostfxr_close");
    if (!init || !getd || !closef) { logf_("hostfxr exports missing"); return 0; }

    swprintf(path, MAX_PATH * 2, L"%ls\\GamesByMalcs.Melvor2.runtimeconfig.json", game_dir);
    void *handle = NULL;
    int rc = init(path, NULL, &handle);
    logf_("hostfxr_initialize_for_runtime_config rc=0x%x", rc);
    if (rc > 2 || rc < 0) handle = NULL;   // fall back to the active context (NULL handle)
    load_fn load = NULL;
    rc = getd(handle, HDT_LOAD_ASSEMBLY_AND_GET_FUNCTION_POINTER, (void **)&load);
    logf_("get_runtime_delegate rc=0x%x", rc);
    if (handle) closef(handle);
    if (rc != 0 || !load) return 0;

    swprintf(path, MAX_PATH * 2, L"%ls\\core\\MelvorMods.Core.dll", home);
    int (__stdcall *entry)(void) = NULL;
    rc = load(path, L"MelvorMods.Core.Bootstrap, MelvorMods.Core", L"NativeEntry", UNMANAGEDCALLERSONLY_METHOD, NULL, (void **)&entry);
    logf_("load_assembly_and_get_function_pointer rc=0x%x", rc);
    if (rc != 0 || !entry) return 0;
    logf_("NativeEntry -> %d", entry());
    return 0;
}

BOOL WINAPI DllMain(HINSTANCE inst, DWORD reason, LPVOID reserved) {
    (void)reserved;
    if (reason != DLL_PROCESS_ATTACH) return TRUE;
    DisableThreadLibraryCalls(inst);
    DWORD n = GetEnvironmentVariableW(L"MELVOR_MODS_HOME", home, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) {
        wchar_t profile[MAX_PATH];
        n = GetEnvironmentVariableW(L"USERPROFILE", profile, MAX_PATH);
        if (n == 0 || n >= MAX_PATH) return TRUE;
        swprintf(home, MAX_PATH, L"%ls\\melvor-mods-runtime", profile);
    }
    swprintf(logpath, MAX_PATH + 16, L"%ls\\shim.log", home);
    // Nothing heavy under the loader lock: the real work runs on its own thread.
    HANDLE t = CreateThread(NULL, 0, worker, NULL, 0, NULL);
    if (t) CloseHandle(t);
    return TRUE;
}
