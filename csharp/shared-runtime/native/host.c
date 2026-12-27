// Starts one .NET runtime in the game and hands over to Host.dll. An experiment, see README.md.
#include <android/log.h>
#include <dirent.h>
#include <dlfcn.h>
#include <errno.h>
#include <fcntl.h>
#include <pthread.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <time.h>
#include <unistd.h>

#define PACKAGE "com.rustltd.h3vr2"
#define FROM "/sdcard/ModData/" PACKAGE "/h3rt"
#define TO "/data/data/" PACKAGE "/files/h3rt"   // libraries can't be opened from /sdcard

#define say(...) __android_log_print(ANDROID_LOG_INFO, "SharedRt", __VA_ARGS__)

typedef struct {
    const char* id;
    const char* version;
    uint64_t version_long;
} CModInfo;

static double now(void) {
    struct timespec t;
    clock_gettime(CLOCK_MONOTONIC, &t);
    return t.tv_sec * 1000.0 + t.tv_nsec / 1e6;
}

static bool ends(const char* name, const char* with) {
    size_t n = strlen(name), w = strlen(with);
    return n > w && strcmp(name + n - w, with) == 0;
}

static bool copy(const char* name) {
    static char buffer[1 << 16];
    char a[512], b[512];
    snprintf(a, sizeof a, FROM "/%s", name);
    snprintf(b, sizeof b, TO "/%s", name);
    int in = open(a, O_RDONLY | O_CLOEXEC), out = open(b, O_WRONLY | O_CREAT | O_TRUNC | O_CLOEXEC, 0700);
    bool ok = in >= 0 && out >= 0;
    ssize_t n = 0;
    while (ok && (n = read(in, buffer, sizeof buffer)) > 0) ok = write(out, buffer, n) == n;
    if (!ok || n < 0) say("%s can't be copied: %s", name, strerror(errno));
    if (in >= 0) close(in);
    if (out >= 0) close(out);
    return ok && n == 0;
}

static void mono_says(const char* domain, const char* level, const char* message, int fatal, void* data) {
    (void)data;
    say("mono %s %s%s: %s", domain ? domain : "", level ? level : "", fatal ? " FATAL" : "", message);
}

static void* on_a_thread(void* function) {
    say("a thread of the game's calls into C#");
    ((void (*)(void))function)();
    return NULL;
}

static bool start(void) {
    double began = now();
    mkdir(TO, 0700);

    size_t room = 1 << 16, used = 0;
    char* assemblies = malloc(room);
    assemblies[0] = 0;
    DIR* dir = opendir(FROM);
    if (!dir) { say("no " FROM); return false; }
    for (struct dirent* e; (e = readdir(dir));) {
        if (ends(e->d_name, ".so") && !copy(e->d_name)) return false;
        if (ends(e->d_name, ".dll")) used += snprintf(assemblies + used, room - used, "%s" FROM "/%s", used ? ":" : "", e->d_name);
        if (used >= room) { say("too many files"); return false; }
    }
    closedir(dir);
    say("files copied after %.0f ms", now() - began);

    void* mono = dlopen(TO "/libcoreclr.so", RTLD_NOW | RTLD_LOCAL);
    if (!mono) { say("dlopen: %s", dlerror()); return false; }
#define GET(type, name, ...) type (*name)(__VA_ARGS__) = (type (*)(__VA_ARGS__))dlsym(mono, #name); if (!name) { say("no " #name); return false; }
    GET(int, monovm_initialize, int, const char**, const char**)
    GET(void, mono_trace_set_log_handler, void*, void*)
    GET(void, mono_trace_set_level_string, const char*)
    GET(void, mono_set_signal_chaining, int)
    GET(void, mono_set_crash_chaining, int)
    GET(void*, mono_jit_init, const char*)
    GET(void*, mono_domain_assembly_open, void*, const char*)
    GET(void*, mono_assembly_get_image, void*)
    GET(void*, mono_class_from_name, void*, const char*, const char*)
    GET(void*, mono_class_get_method_from_name, void*, const char*, int)
    GET(void*, mono_runtime_invoke, void*, void*, void**, void**)
    GET(void*, mono_string_new, void*, const char*)
    GET(void*, mono_object_to_string, void*, void**)
    GET(char*, mono_string_to_utf8, void*)

    const char* keys[] = { "TRUSTED_PLATFORM_ASSEMBLIES", "NATIVE_DLL_SEARCH_DIRECTORIES", "System.Globalization.Invariant" };
    const char* values[] = { assemblies, TO, "true" };
    mono_trace_set_log_handler((void*)mono_says, NULL);
    mono_trace_set_level_string("warning");
    int result = monovm_initialize(3, keys, values);
    say("monovm_initialize: %d after %.0f ms", result, now() - began);
    if (result) return false;
    // The game's own handlers for crashes come after Mono's.
    mono_set_signal_chaining(1);
    mono_set_crash_chaining(1);
    void* domain = mono_jit_init("h3");
    say(".NET started: %s, after %.0f ms", domain ? "yes" : "no", now() - began);
    if (!domain) return false;

    void* assembly = mono_domain_assembly_open(domain, FROM "/Host.dll");
    void* type = assembly ? mono_class_from_name(mono_assembly_get_image(assembly), "SharedRuntime", "Host") : NULL;
    void* method = type ? mono_class_get_method_from_name(type, "Start", 2) : NULL;
    if (!method) { say("no Host.Start: assembly %p, class %p", assembly, type); return false; }
    void* function = NULL;
    void* arguments[] = { mono_string_new(domain, FROM "/mods"), &function };
    void* thrown = NULL;
    mono_runtime_invoke(method, NULL, arguments, &thrown);
    if (thrown) {
        void* again = NULL;
        void* text = mono_object_to_string(thrown, &again);
        say("Host.Start threw: %s", text && !again ? mono_string_to_utf8(text) : "?");
        return false;
    }
    say("Host.Start is done after %.0f ms", now() - began);
    pthread_t thread;
    if (function && pthread_create(&thread, NULL, on_a_thread, function) == 0) pthread_detach(thread);
    return true;
}

__attribute__((visibility("default"))) void setup(CModInfo* info) {
    info->id = "sharedrt";
    info->version = "0.0.1";
    info->version_long = 0;
}

__attribute__((visibility("default"))) void load(void) {
    if (!start()) say("FAILED");
}

__attribute__((visibility("default"))) void late_load(void) { }
