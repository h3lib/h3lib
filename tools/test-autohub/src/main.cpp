// TEST ONLY: starts the game from the start screen, so unattended runs on the simulator reach the
// hub (where the vendo mods do their work). Never install this for real play.
//
// Starting is two presses, as for a player: about 5 s after the menu starts updating it presses
// the first saved (not "new game") slot button; the slot's tween then shows the StartupOptions
// panel, and 3 s later it presses that panel's Continue, which loads the hub. It also logs the
// code offsets of the methods involved, for disassembly. Log tag "TestAutoHub".

#include <dlfcn.h>

#include "h3lib/h3lib.hpp"

H3LIB_MOD("testautohub", "0.3.0", "TestAutoHub")

using namespace h3lib;
using namespace h3lib::il2cpp;

namespace {

constexpr int kPressFrame = 360;          // ~5 s at 72 Hz

Il2CppClass* c_button;
const MethodInfo* m_button_load;
const MethodInfo* m_menu_load;     // MainMenuController.LoadSlot(Int32)
const MethodInfo* m_menu_lambda;   // MainMenuController.<LoadSlot>b__14_0()
const MethodInfo* m_find_objects;
const MethodInfo* m_is_loading;    // FLSceneManager.get_IsLoadingNewScene (static)
Field<bool> f_is_new_game;  // SaveSlotButtonNew._isNewGame
Field<int> f_slot;          // SaveSlotButtonNew._slot
void (*orig_update)(void*, const MethodInfo*);
void (*orig_menu_load)(void*, int, const MethodInfo*);
void (*orig_lambda)(void*, const MethodInfo*);
int g_frames;
bool g_pressed, g_continued;
int g_options_frames, g_tries;
void (*orig_options_update)(void*, const MethodInfo*);
Il2CppClass* c_options;
const MethodInfo* m_continue;  // StartupOptions.Continue()

void log_offset(const char* what, const MethodInfo* m) {
    if (!m) return;
    Dl_info info{};
    if (dladdr(m->methodPointer, &info) && info.dli_fbase)
        LOGI("code %s: %s+0x%lx", what, info.dli_fname,
             (unsigned long)(reinterpret_cast<char*>(m->methodPointer) - reinterpret_cast<char*>(info.dli_fbase)));
    else
        LOGI("code %s: %p (no dladdr)", what, m->methodPointer);
}

void hook_menu_load(void* self, int slot, const MethodInfo* m) {
    LOGI("MainMenuController.LoadSlot(%d) called", slot);
    orig_menu_load(self, slot, m);
    LOGI("MainMenuController.LoadSlot(%d) returned", slot);
}

void hook_lambda(void* self, const MethodInfo* m) {
    LOGI("<LoadSlot>b__14_0 fired");
    orig_lambda(self, m);
    LOGI("<LoadSlot>b__14_0 returned");
}

void press_slot() {
    Il2CppArray* found = call<Il2CppArray*>(m_find_objects, nullptr, type_of(c_button), false);
    size_t n = found ? *reinterpret_cast<uintptr_t*>(reinterpret_cast<char*>(found) + 24) : 0;
    auto** buttons = found ? array_data<Il2CppObject*>(found) : nullptr;
    Il2CppObject* pick = nullptr;
    for (size_t i = 0; i < n; i++) {
        bool is_new = f_is_new_game.get(buttons[i]);
        LOGI("slot button %zu: %p slot=%d new_game=%d", i, buttons[i], f_slot.get(buttons[i]), is_new);
        if (!pick && !is_new) pick = buttons[i];
    }
    if (!pick && n) pick = buttons[0];
    if (!pick) {
        LOGE("no slot buttons found");
        return;
    }
    LOGI("pressing slot button %p after %d frames", pick, g_frames);
    if (invoke<void>(m_button_load, pick)) LOGI("SaveSlotButtonNew.LoadSlot() returned");
}

void hook_update(void* self, const MethodInfo* m) {
    orig_update(self, m);
    if (!g_pressed && ++g_frames >= kPressFrame) {
        g_pressed = true;
        press_slot();
    }
}

// Second press: the slot's tween ends in the lambda, which hides the menu (so MainMenuController
// stops updating) and shows the StartupOptions panel; its Continue button loads the hub. So this
// ticks from StartupOptions.Update: from 3 s after the panel appears, once a second, up to 15 tries.
void hook_options_update(void* self, const MethodInfo* m) {
    orig_options_update(self, m);
    if (g_continued || g_tries >= 15) return;
    if (++g_options_frames < 216 || g_options_frames % 72) return;
    ++g_tries;
    if (call<bool>(m_is_loading, nullptr)) {
        LOGI("scene already loading; not pressing Continue");
        g_continued = true;
        return;
    }
    LOGI("pressing StartupOptions.Continue on %p (try %d)", self, g_tries);
    if (invoke<void>(m_continue, self)) LOGI("StartupOptions.Continue() returned");
    g_continued = call<bool>(m_is_loading, nullptr);
    LOGI("IsLoadingNewScene=%d", g_continued);
}

bool install() {
    if (!il2cpp::init()) return false;
    Il2CppClass* menu = find_class("Footlong", "MainMenuController");
    Il2CppClass* object = find_class("UnityEngine", "Object");
    Il2CppClass* scenes = find_class("Footlong", "FLSceneManager");
    c_button = find_class("Footlong", "SaveSlotButtonNew");
    c_options = find_class("Footlong", "StartupOptions");
    if (!c_options || !menu || !object || !scenes || !c_button) return false;
    m_button_load = find_method(c_button, "LoadSlot", {});
    m_menu_load = find_method(menu, "LoadSlot", {"System.Int32"});
    m_menu_lambda = find_method(menu, "<LoadSlot>b__14_0", {});
    m_find_objects = find_method(object, "FindObjectsOfType", {"System.Type", "System.Boolean"});
    m_is_loading = find_method(scenes, "get_IsLoadingNewScene", {});
    m_continue = find_method(c_options, "Continue", {});
    f_is_new_game = find_field<bool>(c_button, "_isNewGame");
    f_slot = find_field<int>(c_button, "_slot");
    if (!m_continue || !m_button_load || !m_menu_load || !m_menu_lambda || !m_find_objects || !m_is_loading ||
        !f_is_new_game || !f_slot)
        return false;

    log_offset("SaveSlotButtonNew.LoadSlot()", m_button_load);
    log_offset("MainMenuController.LoadSlot(Int32)", m_menu_load);
    log_offset("MainMenuController.<LoadSlot>b__14_0()", m_menu_lambda);
    log_offset("MainMenuController.Update()", find_method(menu, "Update", {}));
    log_offset("FLSceneManager.SceneTransitionAsync(SceneDef, Boolean, Boolean)",
               find_method(scenes, "SceneTransitionAsync",
                           {"Footlong.Content.SceneDef", "System.Boolean", "System.Boolean"}));

    // Hooked before the lambda's delegate is made, so the delegate picks up the hook.
    if (!hook(m_menu_lambda, hook_lambda, orig_lambda)) return false;
    if (!hook(m_menu_load, hook_menu_load, orig_menu_load)) return false;
    if (!hook(find_method(c_options, "Update", {}), hook_options_update, orig_options_update)) return false;
    return hook(find_method(menu, "Update", {}), hook_update, orig_update);
}

}  // namespace

H3LIB_EXPORT void load() {
    if (install()) LOGI("hooked MainMenuController.Update, LoadSlot and <LoadSlot>b__14_0");
    else LOGE("setup failed, mod inactive");
}

H3LIB_EXPORT void late_load() {}
