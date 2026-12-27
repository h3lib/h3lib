// A small app for a real Quest: does the .NET of the mod H3Lib run there? It does what a mod loader does with libh3lib.so, which is
// built from the same host.c but starts Check.dll. The window is yellow while it works, then green or red. Venture runs vtest_main,
// without a window.
#define _GNU_SOURCE
#include <android/log.h>
#include <android/native_activity.h>
#include <android/native_window.h>
#include <dlfcn.h>
#include <errno.h>
#include <fcntl.h>
#include <pthread.h>
#include <semaphore.h>
#include <signal.h>
#include <stdarg.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <sys/system_properties.h>
#include <time.h>
#include <unistd.h>
#include "../../h3lib-mod/native/stub.h"

static FILE* report_file;
static atomic_int failed, done;

static void line(bool ok, const char* form, ...) {
    char text[1024];
    va_list rest;
    va_start(rest, form);
    vsnprintf(text, sizeof text, form, rest);
    va_end(rest);
    if (!ok) failed++;
    __android_log_print(ok ? ANDROID_LOG_INFO : ANDROID_LOG_ERROR, "QuestCheck", "%s%s", ok ? "" : "FAILED: ", text);
    if (report_file) {
        fprintf(report_file, "%s%s\n", ok ? "" : "FAILED: ", text);
        fflush(report_file);
    }
}

static void report(int ok, const char* text) { line(ok, "%s", text); }

static double now(void) {
    struct timespec t;
    clock_gettime(CLOCK_MONOTONIC, &t);
    return t.tv_sec * 1000.0 + t.tv_nsec / 1e6;
}

// ---- What the game's garbage collector does: SIGPWR stops a thread inside the handler, SIGXCPU lets it go on

static sem_t stopped;
static atomic_int stop_count;

static void on_stop(int number) {
    (void)number;
    int before = errno;
    sigset_t others;
    sigfillset(&others);
    sigdelset(&others, SIGXCPU);
    atomic_fetch_add(&stop_count, 1);
    sem_post(&stopped);
    sigsuspend(&others);
    errno = before;
}

static void on_go(int number) { (void)number; }

static void take_signals(void) {
    struct sigaction stop = { .sa_handler = on_stop, .sa_flags = SA_RESTART }, go = { .sa_handler = on_go, .sa_flags = SA_RESTART };
    sigfillset(&stop.sa_mask);
    sigfillset(&go.sa_mask);
    sigaction(SIGPWR, &stop, NULL);
    sigaction(SIGXCPU, &go, NULL);
}

static bool still_ours(void) {
    struct sigaction stop, go;
    sigaction(SIGPWR, NULL, &stop);
    sigaction(SIGXCPU, NULL, &go);
    return stop.sa_handler == on_stop && go.sa_handler == on_go;
}

enum { THREADS = 4 };
static void (*storm_work)(void);
static atomic_bool storm_over;
static atomic_int storm_calls;

static void* storm_thread(void* unused) {
    (void)unused;
    while (!storm_over) { storm_work(); storm_calls++; }
    return NULL;
}

// Threads of the "game" call C# all the time and are stopped and let go some hundred times a second. Gives how often, or -1 if one didn't stop.
static int storm(void (*work)(void), int milliseconds, int* calls) {
    pthread_t threads[THREADS];
    storm_work = work;
    storm_over = false;
    storm_calls = 0;
    int began = stop_count;
    double over = now() + milliseconds;
    bool ok = true;
    for (int i = 0; i < THREADS; i++) pthread_create(&threads[i], NULL, storm_thread, NULL);
    while (ok && now() < over) {
        for (int i = 0; i < THREADS; i++) pthread_kill(threads[i], SIGPWR);
        struct timespec until;
        clock_gettime(CLOCK_REALTIME, &until);
        until.tv_sec += 5;
        for (int i = 0; i < THREADS && ok; i++) while (sem_timedwait(&stopped, &until) != 0) if (errno != EINTR) { ok = false; break; }
        usleep(300);
        for (int i = 0; i < THREADS; i++) pthread_kill(threads[i], SIGXCPU);
        usleep(3000);
    }
    storm_over = true;
    if (!ok) return -1;
    for (int i = 0; i < THREADS; i++) pthread_join(threads[i], NULL);
    *calls = storm_calls;
    return stop_count - began;
}

// Check.cs has the same.
typedef struct {
    void (*report)(int ok, const char* text);
    int (*storm)(void (*work)(void), int milliseconds, int* calls);
    int (*still_ours)(void);
    int finished;
} Host;

static int still_ours_int(void) { return still_ours(); }

static const char* property(const char* name) {
    static char value[4][PROP_VALUE_MAX];
    static int at;
    char* v = value[at++ & 3];
    if (__system_property_get(name, v) <= 0) strcpy(v, "?");
    return v;
}

// A loader copies a mod into the app's own folder and opens it there, as nothing can be opened from /sdcard.
static bool copy(const char* from, const char* to) {
    int in = open(from, O_RDONLY | O_CLOEXEC), out = open(to, O_WRONLY | O_CREAT | O_TRUNC | O_CLOEXEC, 0700);
    static char part[1 << 16];
    ssize_t n = -1;
    while (in >= 0 && out >= 0 && (n = read(in, part, sizeof part)) > 0) if (write(out, part, n) != n) { n = -1; break; }
    if (in >= 0) close(in);
    if (out >= 0) close(out);
    return n == 0;
}

static void run(const char* reports) {
    static Host host = { report, storm, still_ours_int, 0 };
    char path[512], environment[32];
    if (reports) {
        snprintf(path, sizeof path, "%s/report.txt", reports);
        report_file = fopen(path, "w");
    }
    line(true, "%s %s, Android %s (API %s), Horizon OS %s, pages of %ld bytes", property("ro.product.manufacturer"), property("ro.product.model"),
        property("ro.build.version.release"), property("ro.build.version.sdk"), property("ro.vros.build.version"), sysconf(_SC_PAGESIZE));
    line(true, "build %s", property("ro.build.display.id"));

    sem_init(&stopped, 0, 0);
    take_signals();
    Dl_info me;
    dladdr((void*)run, &me);
    snprintf(path, sizeof path, "%s", me.dli_fname);
    char* slash = strrchr(path, '/');
    if (slash) snprintf(slash + 1, sizeof path - (slash + 1 - path), "libh3lib.so");
    mkdir(HOME, 0771);
    if (!copy(path, HOME "/libh3lib.so")) line(false, "%s can't be copied to " HOME ": %s", path, strerror(errno));
    void* mod = dlopen(HOME "/libh3lib.so", RTLD_NOW | RTLD_LOCAL);
    if (!mod) { line(false, "a library in the app's own folder can't be opened: %s", dlerror()); goto end; }
    line(true, "ok: a library in the app's own folder can be opened");
    void (*setup)(CModInfo*) = (void (*)(CModInfo*))dlsym(mod, "setup");
    void (*load)(void) = (void (*)(void))dlsym(mod, "load"), (*late_load)(void) = (void (*)(void))dlsym(mod, "late_load");
    CModInfo info = { 0 };
    snprintf(environment, sizeof environment, "%llx", (unsigned long long)(uintptr_t)&host);
    setenv(STUBS, environment, 1);
    setup(&info);
    double began = now();
    load();
    line(true, "load() took %.0f ms with the checks in it", now() - began);
    line(host.finished, "all checks in C# were run");
    line(still_ours(), "the signals 30 and 24 still go to the game's collector");
    late_load();
end:
    line(true, "done, %d failed", failed);
    done = 1;
}

// ---- The window

static ANativeWindow* window;
static pthread_mutex_t window_lock = PTHREAD_MUTEX_INITIALIZER;

static void paint(void) {
    pthread_mutex_lock(&window_lock);
    if (window) {
        ANativeWindow_setBuffersGeometry(window, 64, 64, WINDOW_FORMAT_RGBX_8888);
        ANativeWindow_Buffer buffer;
        if (ANativeWindow_lock(window, &buffer, NULL) == 0) {
            uint32_t color = !done ? 0xff20c0f0 : failed ? 0xff2020d0 : 0xff40a020;   // blue, green, red from the top byte down
            for (int y = 0; y < buffer.height; y++)
                for (int x = 0; x < buffer.width; x++) ((uint32_t*)buffer.bits)[y * buffer.stride + x] = color;
            ANativeWindow_unlockAndPost(window);
        }
    }
    pthread_mutex_unlock(&window_lock);
}

static void on_window(ANativeActivity* activity, ANativeWindow* to) { (void)activity; window = to; paint(); }

static void on_no_window(ANativeActivity* activity, ANativeWindow* from) {
    (void)activity; (void)from;
    pthread_mutex_lock(&window_lock);
    window = NULL;
    pthread_mutex_unlock(&window_lock);
}

static void* worker(void* reports) {
    run(reports);
    paint();
    return NULL;
}

EXPORT void ANativeActivity_onCreate(ANativeActivity* activity, void* saved, size_t size) {
    (void)saved; (void)size;
    activity->callbacks->onNativeWindowCreated = on_window;
    activity->callbacks->onNativeWindowDestroyed = on_no_window;
    static bool began;
    if (began) return;
    began = true;
    if (activity->internalDataPath && strcmp(activity->internalDataPath, HOME) != 0)
        line(true, "note: this app's folder is %s, and H3Lib uses " HOME, activity->internalDataPath);
    pthread_attr_t big;
    pthread_attr_init(&big);
    pthread_attr_setstacksize(&big, 8 << 20);
    pthread_t thread;
    pthread_create(&thread, &big, worker, activity->externalDataPath ? strdup(activity->externalDataPath) : NULL);
}

EXPORT int vtest_main(void) {
    run(NULL);
    return failed;
}
