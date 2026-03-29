/*
 * u6inject - Unity 6 IL2CPP BepInEx injector for macOS
 *
 * Unity 6 changed how GameAssembly is loaded: UnityPlayer no longer
 * statically links to it or imports il2cpp_init via PLT. Instead it
 * uses dlopen/dlsym at runtime. UnityDoorstop 4.5.0 hooks dlsym via
 * PLT patching on UnityPlayer, which fails on Unity 6.
 *
 * DYLD_INTERPOSE cannot intercept dlsym/dlopen (they're dyld internals).
 *
 * This injector uses _dyld_register_func_for_add_image to detect when
 * GameAssembly.dylib is loaded. When detected, it patches il2cpp_init
 * with an inline trampoline that first calls the original, then
 * bootstraps CoreCLR and invokes BepInEx's Doorstop.Entrypoint.Start().
 *
 * Usage: DYLD_INSERT_LIBRARIES=libu6inject.dylib <game_executable>
 * Environment variables (same as doorstop):
 *   DOORSTOP_CLR_RUNTIME_CORECLR_PATH - path to libcoreclr.dylib
 *   DOORSTOP_CLR_CORLIB_DIR           - path to dotnet corlib dir
 *   DOORSTOP_TARGET_ASSEMBLY          - path to BepInEx.Unity.IL2CPP.dll
 */

#include <dirent.h>
#include <dlfcn.h>
#include <mach-o/dyld.h>
#include <mach/mach.h>
#include <pthread.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/mman.h>
#include <unistd.h>

static int s_verbose = -1;
static int is_verbose(void) {
    if (s_verbose < 0) s_verbose = (getenv("U6INJECT_VERBOSE") != NULL);
    return s_verbose;
}
#define LOG(fmt, ...) do { if (is_verbose()) fprintf(stderr, "[u6inject] " fmt "\n", ##__VA_ARGS__); } while(0)
#define LOG_ALWAYS(fmt, ...) fprintf(stderr, "[u6inject] " fmt "\n", ##__VA_ARGS__)

/* --- CoreCLR function pointers --- */

typedef int (*coreclr_initialize_fn)(
    const char *exe_path,
    const char *app_domain_friendly_name,
    int property_count,
    const char **property_keys,
    const char **property_values,
    void **host_handle,
    unsigned int *domain_id);

typedef int (*coreclr_create_delegate_fn)(
    void *host_handle,
    unsigned int domain_id,
    const char *assembly_name,
    const char *type_name,
    const char *method_name,
    void **delegate);

/* --- State --- */

static bool s_bootstrapped = false;

/* --- Helpers --- */

static char *get_directory(const char *path) {
    const char *last_sep = strrchr(path, '/');
    if (!last_sep) return strdup(".");
    size_t len = (size_t)(last_sep - path);
    char *dir = malloc(len + 1);
    memcpy(dir, path, len);
    dir[len] = '\0';
    return dir;
}

static char *get_filename_no_ext(const char *path) {
    const char *base = strrchr(path, '/');
    base = base ? base + 1 : path;
    const char *dot = strrchr(base, '.');
    size_t len = dot ? (size_t)(dot - base) : strlen(base);
    char *name = malloc(len + 1);
    memcpy(name, base, len);
    name[len] = '\0';
    return name;
}

/* --- CoreCLR Bootstrap --- */

static void bootstrap_bepinex(void) {
    if (s_bootstrapped) return;
    s_bootstrapped = true;

    const char *coreclr_path = getenv("DOORSTOP_CLR_RUNTIME_CORECLR_PATH");
    const char *corlib_dir = getenv("DOORSTOP_CLR_CORLIB_DIR");
    const char *target_assembly = getenv("DOORSTOP_TARGET_ASSEMBLY");

    if (!coreclr_path || !corlib_dir || !target_assembly) {
        LOG_ALWAYS("Missing env vars (DOORSTOP_CLR_RUNTIME_CORECLR_PATH, "
            "DOORSTOP_CLR_CORLIB_DIR, DOORSTOP_TARGET_ASSEMBLY)");
        return;
    }

    LOG("CoreCLR path: %s", coreclr_path);
    LOG("Corlib dir:   %s", corlib_dir);
    LOG("Target:       %s", target_assembly);

    void *coreclr_handle = dlopen(coreclr_path, RTLD_NOW | RTLD_LOCAL);
    if (!coreclr_handle) {
        LOG_ALWAYS("Failed to load CoreCLR: %s", dlerror());
        return;
    }
    LOG("Loaded CoreCLR at %p", coreclr_handle);

    coreclr_initialize_fn coreclr_init =
        (coreclr_initialize_fn)dlsym(coreclr_handle, "coreclr_initialize");
    coreclr_create_delegate_fn coreclr_delegate =
        (coreclr_create_delegate_fn)dlsym(coreclr_handle, "coreclr_create_delegate");

    if (!coreclr_init || !coreclr_delegate) {
        LOG_ALWAYS("Failed to find CoreCLR exports");
        dlclose(coreclr_handle);
        return;
    }

    char *target_dir = get_directory(target_assembly);
    char *target_name = get_filename_no_ext(target_assembly);

    /* Include mod dir and interop dir in APP_PATHS so CoreCLR can find mod DLLs */
    const char *mod_dir_for_paths = getenv("U6INJECT_MOD_DIR");
    const char *interop_dir = getenv("U6INJECT_INTEROP_DIR");
    size_t app_paths_len = strlen(corlib_dir) + 1 + strlen(target_dir) + 1;
    if (mod_dir_for_paths) app_paths_len += strlen(mod_dir_for_paths) + 1;
    if (interop_dir) app_paths_len += strlen(interop_dir) + 1;
    char *app_paths = malloc(app_paths_len);
    snprintf(app_paths, app_paths_len, "%s:%s", corlib_dir, target_dir);
    if (mod_dir_for_paths) { strcat(app_paths, ":"); strcat(app_paths, mod_dir_for_paths); }
    if (interop_dir) { strcat(app_paths, ":"); strcat(app_paths, interop_dir); }

    LOG("APP_PATHS: %s", app_paths);
    LOG("Assembly name: %s", target_name);

    char exe_path[1024];
    uint32_t exe_size = sizeof(exe_path);
    if (_NSGetExecutablePath(exe_path, &exe_size) != 0) {
        strcpy(exe_path, "/usr/bin/unknown");
    }

    /*
     * BepInEx computes GameRootPath by going 4 levels up from the exe path:
     *   <root>/<Game>.app/Contents/MacOS/<exe> → <root>
     * So DOORSTOP_PROCESS_PATH must be the full executable path.
     */
    LOG("Process path: %s", exe_path);

    setenv("DOORSTOP_INITIALIZED", "TRUE", 1);
    setenv("DOORSTOP_INVOKE_DLL_PATH", target_assembly, 1);
    setenv("DOORSTOP_MANAGED_FOLDER_DIR", corlib_dir, 1);
    setenv("DOORSTOP_PROCESS_PATH", exe_path, 1);
    setenv("DOORSTOP_DLL_SEARCH_DIRS", app_paths, 1);

    /*
     * Build TRUSTED_PLATFORM_ASSEMBLIES: CoreCLR needs the full list
     * of assemblies that can be loaded. Include everything from both
     * the corlib dir and the BepInEx core dir.
     */
    char tpa_list[65536];
    tpa_list[0] = '\0';
    size_t tpa_pos = 0;

    const char *tpa_dirs[] = { corlib_dir, target_dir };
    for (int d = 0; d < 2; d++) {
        char find_cmd[2048];
        snprintf(find_cmd, sizeof(find_cmd),
                 "find '%s' -maxdepth 1 -name '*.dll' 2>/dev/null", tpa_dirs[d]);
        FILE *fp = popen(find_cmd, "r");
        if (fp) {
            char line[1024];
            while (fgets(line, sizeof(line), fp)) {
                size_t len = strlen(line);
                if (len > 0 && line[len - 1] == '\n') line[--len] = '\0';
                if (len == 0) continue;
                if (tpa_pos > 0 && tpa_pos < sizeof(tpa_list) - 1)
                    tpa_list[tpa_pos++] = ':';
                size_t copy = sizeof(tpa_list) - tpa_pos - 1;
                if (len < copy) copy = len;
                memcpy(tpa_list + tpa_pos, line, copy);
                tpa_pos += copy;
            }
            pclose(fp);
        }
    }
    tpa_list[tpa_pos] = '\0';

    const char *prop_keys[] = { "APP_PATHS", "TRUSTED_PLATFORM_ASSEMBLIES" };
    const char *prop_values[] = { app_paths, tpa_list };

    void *host_handle = NULL;
    unsigned int domain_id = 0;
    int result = coreclr_init(
        exe_path, "BepInEx Domain",
        2, prop_keys, prop_values,
        &host_handle, &domain_id);

    if (result != 0) {
        LOG_ALWAYS("CoreCLR initialize failed: 0x%08x", result);
        goto cleanup;
    }
    LOG("CoreCLR initialized (domain %u)", domain_id);

    void (*startup)(void) = NULL;
    result = coreclr_delegate(
        host_handle, domain_id,
        target_name, "Doorstop.Entrypoint", "Start",
        (void **)&startup);

    if (result != 0) {
        LOG_ALWAYS("Failed to create delegate: 0x%08x", result);
        goto cleanup;
    }

    LOG("Invoking Doorstop.Entrypoint.Start()");
    startup();
    LOG_ALWAYS("BepInEx bootstrap complete");

    /* Load mod plugins directly (bypasses chainloader which needs Dobby) */
    /* Load mod config (which mods are enabled/disabled) */
    const char *mod_dir = getenv("U6INJECT_MOD_DIR");
    LOG("U6INJECT_MOD_DIR = %s", mod_dir ? mod_dir : "(null)");

    /* Read mods.cfg — format: ModName=true/false, one per line */
    /* Mods not listed in config default to enabled */
    #define MAX_DISABLED 32
    char disabled_mods[MAX_DISABLED][256];
    int disabled_count = 0;

    if (mod_dir) {
        char cfg_path[2048];
        snprintf(cfg_path, sizeof(cfg_path), "%s/mods.cfg", mod_dir);
        FILE *cfg = fopen(cfg_path, "r");
        if (cfg) {
            char line[512];
            while (fgets(line, sizeof(line), cfg)) {
                /* Skip comments and empty lines */
                if (line[0] == '#' || line[0] == '\n' || line[0] == '\r')
                    continue;
                /* Parse ModName=false */
                char *eq = strchr(line, '=');
                if (!eq) continue;
                *eq = '\0';
                char *val = eq + 1;
                /* Trim whitespace/newline from value */
                size_t vlen = strlen(val);
                while (vlen > 0 && (val[vlen-1] == '\n' || val[vlen-1] == '\r' || val[vlen-1] == ' '))
                    val[--vlen] = '\0';
                /* Trim whitespace from key */
                char *key = line;
                while (*key == ' ') key++;
                size_t klen = strlen(key);
                while (klen > 0 && key[klen-1] == ' ') key[--klen] = '\0';

                if (strcmp(val, "false") == 0 && disabled_count < MAX_DISABLED) {
                    strncpy(disabled_mods[disabled_count], key, 255);
                    disabled_mods[disabled_count][255] = '\0';
                    LOG("Mod disabled by config: %s", key);
                    disabled_count++;
                }
            }
            fclose(cfg);
        } else {
            LOG("No mods.cfg found — all mods enabled by default");
        }
    }

    if (mod_dir) {
        DIR *dir = opendir(mod_dir);
        if (!dir) {
            LOG_ALWAYS("Failed to open mod dir: %s", mod_dir);
        } else {
            struct dirent *entry;
            while ((entry = readdir(dir)) != NULL) {
                const char *name = entry->d_name;
                size_t nlen = strlen(name);
                if (nlen < 5 || strcmp(name + nlen - 4, ".dll") != 0)
                    continue;

                /* Extract assembly name (filename without .dll) */
                char asm_name[256];
                strncpy(asm_name, name, sizeof(asm_name) - 1);
                asm_name[sizeof(asm_name) - 1] = '\0';
                char *dot = strrchr(asm_name, '.');
                if (dot) *dot = '\0';

                /* Check if disabled in config */
                int is_disabled = 0;
                for (int d = 0; d < disabled_count; d++) {
                    if (strcmp(asm_name, disabled_mods[d]) == 0) {
                        is_disabled = 1;
                        break;
                    }
                }
                if (is_disabled) {
                    LOG("Skipping disabled mod: %s", asm_name);
                    continue;
                }

                char dll_path[2048];
                snprintf(dll_path, sizeof(dll_path), "%s/%s", mod_dir, name);
                LOG("Found mod DLL: %s (assembly: %s)", dll_path, asm_name);

                /* Convention: namespace matches assembly name */
                char type_name[512];
                snprintf(type_name, sizeof(type_name), "%s.DirectLoad", asm_name);

                void (*mod_load)(void) = NULL;
                int mod_result = coreclr_delegate(
                    host_handle, domain_id,
                    asm_name, type_name, "Init",
                    (void **)&mod_load);

                if (mod_result == 0 && mod_load) {
                    LOG("Invoking %s.DirectLoad.Init()", asm_name);
                    mod_load();
                    LOG_ALWAYS("Mod %s loaded successfully", asm_name);
                } else {
                    LOG("No DirectLoad.Init() in %s (0x%08x), skipping", asm_name, mod_result);
                }
            }
            closedir(dir);
        }
    }

cleanup:
    free(target_dir);
    free(target_name);
    free(app_paths);
}

/* --- Inline hook for il2cpp_init --- */

/*
 * We save the original bytes of il2cpp_init, write a JMP to our hook,
 * and when our hook is called we restore the original bytes, call the
 * real function, re-patch, then bootstrap BepInEx.
 *
 * Architecture-specific:
 *   x86_64: 14-byte absolute jump (FF 25 00 00 00 00 + 8-byte addr)
 *   arm64:  16-byte sequence (ADRP+ADD or LDR+BR, we use LDR literal+BR)
 */

#if defined(__x86_64__)
#define HOOK_SIZE 14
#elif defined(__aarch64__)
#define HOOK_SIZE 16
#else
#error "Unsupported architecture"
#endif

static uint8_t s_original_bytes[HOOK_SIZE];
static void *s_il2cpp_init_addr = NULL;
static int hooked_il2cpp_init(const char *domain_name);

static bool make_writable(void *addr, size_t len) {
    uintptr_t page = (uintptr_t)addr & ~(uintptr_t)(getpagesize() - 1);
    size_t page_len = ((uintptr_t)addr + len) - page + getpagesize() - 1;
    page_len &= ~(uintptr_t)(getpagesize() - 1);
    return mprotect((void *)page, page_len, PROT_READ | PROT_WRITE | PROT_EXEC) == 0;
}

static void write_jump(void *from, void *to) {
    uint8_t *p = (uint8_t *)from;
#if defined(__x86_64__)
    /* FF 25 00 00 00 00 = jmp [rip+0] ; followed by 8-byte target address */
    p[0] = 0xFF;
    p[1] = 0x25;
    p[2] = 0x00;
    p[3] = 0x00;
    p[4] = 0x00;
    p[5] = 0x00;
    *(uint64_t *)(p + 6) = (uint64_t)to;
#elif defined(__aarch64__)
    /* LDR X16, #8; BR X16; <8-byte address> */
    uint32_t *insn = (uint32_t *)p;
    insn[0] = 0x58000050; /* LDR X16, [PC, #8] */
    insn[1] = 0xD61F0200; /* BR X16 */
    *(uint64_t *)(p + 8) = (uint64_t)to;
#endif
}

static void restore_original(void) {
    memcpy(s_il2cpp_init_addr, s_original_bytes, HOOK_SIZE);
}

static void install_hook(void) {
    write_jump(s_il2cpp_init_addr, (void *)hooked_il2cpp_init);
}

static int hooked_il2cpp_init(const char *domain_name) {
    LOG("il2cpp_init(\"%s\") intercepted!", domain_name);

    /* Restore original bytes so we can call the real function */
    restore_original();

    /* Call the real il2cpp_init */
    int (*real_init)(const char *) = (int (*)(const char *))s_il2cpp_init_addr;
    int result = real_init(domain_name);
    LOG("il2cpp_init returned %d", result);

    /* Don't re-install hook — we only need to intercept once */

    /* Now bootstrap BepInEx */
    bootstrap_bepinex();
    return result;
}

/* --- dyld image callback --- */

static void on_image_added(const struct mach_header *mh, intptr_t slide) {
    (void)slide;

    /* Find the image name for this mach_header */
    uint32_t count = _dyld_image_count();
    const char *image_name = NULL;
    for (uint32_t i = 0; i < count; i++) {
        if (_dyld_get_image_header(i) == mh) {
            image_name = _dyld_get_image_name(i);
            break;
        }
    }

    if (!image_name) return;

    /* Log all loaded images to understand the loading order */
    if (strstr(image_name, "GameAssembly") ||
        strstr(image_name, "Unity") ||
        strstr(image_name, "Twilight") ||
        strstr(image_name, "u6inject")) {
        LOG("Image loaded: %s", image_name);
    }

    if (s_il2cpp_init_addr) return; /* already hooked */
    if (!strstr(image_name, "GameAssembly")) return;

    LOG("*** GameAssembly detected! ***");

    /* Open the already-loaded library to get a dlsym handle */
    void *handle = dlopen(image_name, RTLD_NOW | RTLD_NOLOAD);
    if (!handle) {
        LOG_ALWAYS("Failed to get handle for GameAssembly: %s", dlerror());
        return;
    }

    void *init_addr = dlsym(handle, "il2cpp_init");
    dlclose(handle);

    if (!init_addr) {
        LOG_ALWAYS("il2cpp_init not found in GameAssembly!");
        return;
    }

    LOG("Found il2cpp_init at %p, installing inline hook...", init_addr);

    s_il2cpp_init_addr = init_addr;

    /* Save original bytes */
    memcpy(s_original_bytes, init_addr, HOOK_SIZE);

    /* Make the page writable */
    if (!make_writable(init_addr, HOOK_SIZE)) {
        LOG_ALWAYS("Failed to make il2cpp_init writable (mprotect failed)");
        s_il2cpp_init_addr = NULL;
        return;
    }

    /* Write the jump */
    install_hook();
    LOG("Inline hook installed successfully");
}

/* --- Entry point --- */

__attribute__((constructor))
static void u6inject_init(void) {
    LOG("Loaded (Unity 6 IL2CPP BepInEx injector)");

    /* Register callback for when new images (dylibs) are loaded.
     * This also fires immediately for all already-loaded images. */
    _dyld_register_func_for_add_image(on_image_added);

    LOG("Registered image load callback, waiting for GameAssembly...");
}
