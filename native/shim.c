// libmelvormods.dylib (macOS, DYLD_INSERT_LIBRARIES) / libmelvormods.so (Linux, LD_PRELOAD). Attaches to the .NET runtime Godot already
// started (hostfxr "already initialized" path) and calls MelvorMods.Core.Bootstrap.NativeEntry().
#include <dlfcn.h>
#include <stdarg.h>
#include <pthread.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>
#include <unistd.h>

typedef int (*init_fn)(const char *runtime_config, const void *params, void **handle);
typedef int (*get_delegate_fn)(void *handle, int type, void **delegate);
typedef int (*close_fn)(void *handle);
typedef int (*load_fn)(const char *asm_path, const char *type_name, const char *method, const char *delegate_type, void *reserved, void **out);

#ifdef __APPLE__
#define LIBEXT "dylib"
#else
#define LIBEXT "so"
#endif

#define HDT_LOAD_ASSEMBLY_AND_GET_FUNCTION_POINTER 5
#define UNMANAGEDCALLERSONLY_METHOD ((const char *)-1)

static char home[1024], logpath[1100];

static void logf_(const char *fmt, ...) {
    FILE *f = fopen(logpath, "a"); if (!f) return;
    time_t t = time(NULL); fprintf(f, "%ld [shim] ", (long)t);
    va_list ap; va_start(ap, fmt); vfprintf(f, fmt, ap); va_end(ap);
    fputc('\n', f); fclose(f);
}

static void *worker(void *arg) {
    (void)arg;
    const char *game_dir = getenv("MELVOR_GAME_DATA_DIR");   // dir holding hostfxr + runtimeconfig
    if (!game_dir) { logf_("MELVOR_GAME_DATA_DIR not set"); return NULL; }
    char path[1400];

    // wait for Godot to bring up coreclr
    void *clr = NULL;
    for (int i = 0; i < 1200 && !clr; i++) {
        snprintf(path, sizeof path, "%s/libcoreclr." LIBEXT "", game_dir);
        clr = dlopen(path, RTLD_NOLOAD | RTLD_NOW);
        if (!clr) usleep(100000);
    }
    if (!clr) { logf_("coreclr never loaded"); return NULL; }
    logf_("coreclr loaded; letting runtime settle");
    sleep(3);

    snprintf(path, sizeof path, "%s/libhostfxr." LIBEXT "", game_dir);
    void *fxr = dlopen(path, RTLD_NOW);
    if (!fxr) { logf_("dlopen hostfxr failed: %s", dlerror()); return NULL; }
    init_fn init = dlsym(fxr, "hostfxr_initialize_for_runtime_config");
    get_delegate_fn getd = dlsym(fxr, "hostfxr_get_runtime_delegate");
    close_fn closef = dlsym(fxr, "hostfxr_close");
    if (!init || !getd || !closef) { logf_("hostfxr exports missing"); return NULL; }

    char cfg[1500]; snprintf(cfg, sizeof cfg, "%s/GamesByMalcs.Melvor2.runtimeconfig.json", game_dir);
    void *handle = NULL;
    int rc = init(cfg, NULL, &handle);
    logf_("hostfxr_initialize_for_runtime_config rc=0x%x", rc);
    if (rc > 2 || rc < 0) handle = NULL;   // fall back to the active context (NULL handle)
    load_fn load = NULL;
    rc = getd(handle, HDT_LOAD_ASSEMBLY_AND_GET_FUNCTION_POINTER, (void **)&load);
    logf_("get_runtime_delegate rc=0x%x", rc);
    if (handle) closef(handle);
    if (rc != 0 || !load) return NULL;

    char core[1400]; snprintf(core, sizeof core, "%s/core/MelvorMods.Core.dll", home);
    int (*entry)(void) = NULL;
    rc = load(core, "MelvorMods.Core.Bootstrap, MelvorMods.Core", "NativeEntry", UNMANAGEDCALLERSONLY_METHOD, NULL, (void **)&entry);
    logf_("load_assembly_and_get_function_pointer rc=0x%x", rc);
    if (rc != 0 || !entry) return NULL;
    logf_("NativeEntry -> %d", entry());
    return NULL;
}

__attribute__((constructor)) static void shim_init(void) {
    const char *h = getenv("MELVOR_MODS_HOME");
    if (h) snprintf(home, sizeof home, "%s", h);
    else snprintf(home, sizeof home, "%s/melvor-mods-runtime", getenv("HOME"));
    snprintf(logpath, sizeof logpath, "%s/shim.log", home);
    pthread_t t; pthread_attr_t a; pthread_attr_init(&a); pthread_attr_setdetachstate(&a, PTHREAD_CREATE_DETACHED);
    pthread_create(&t, &a, worker, NULL);
}
