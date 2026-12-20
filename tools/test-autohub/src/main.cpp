// TEST ONLY: presses "load slot 0" on the start screen, so unattended runs on the simulator reach
// the hub (where the vendo mods do their work). Never install this for real play.
//
// About 5 s after the menu starts updating, presses the first saved (not "new game") slot button
// once. Log tag "TestAutoHub".

#include "h3lib/h3lib.hpp"

H3LIB_MOD("testautohub", "0.1.2", "TestAutoHub")

using namespace h3lib;
using namespace h3lib::il2cpp;

namespace {

// SaveSlotButtonNew is what the player presses; its LoadSlot() does everything a click does.
// The buttons are found with Object.FindObjectsOfType(Type, Boolean) when it's time to press:
// hooking their Redraw doesn't work, the menu calls it directly.
Il2CppClass* c_button;
const MethodInfo* m_button_load;
const MethodInfo* m_find_objects;
Field<bool> f_is_new_game;  // SaveSlotButtonNew._isNewGame
void (*orig_update)(void*, const MethodInfo*);
int g_frames;
bool g_done;

void press_slot() {
    Il2CppArray* found = call<Il2CppArray*>(m_find_objects, nullptr, type_of(c_button), false);
    size_t n = found ? *reinterpret_cast<uintptr_t*>(reinterpret_cast<char*>(found) + 24) : 0;
    auto** buttons = found ? array_data<Il2CppObject*>(found) : nullptr;
    Il2CppObject* pick = nullptr;
    for (size_t i = 0; i < n; i++) {
        bool is_new = f_is_new_game.get(buttons[i]);
        LOGI("slot button %zu: %p new_game=%d", i, buttons[i], is_new);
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
    if (g_done || ++g_frames < 360) return;  // ~5 s at 72 Hz
    g_done = true;
    press_slot();
}

bool install() {
    if (!il2cpp::init()) return false;
    Il2CppClass* menu = find_class("Footlong", "MainMenuController");
    Il2CppClass* object = find_class("UnityEngine", "Object");
    c_button = find_class("Footlong", "SaveSlotButtonNew");
    m_button_load = find_method(c_button, "LoadSlot", {});
    m_find_objects = find_method(object, "FindObjectsOfType", {"System.Type", "System.Boolean"});
    f_is_new_game = find_field<bool>(c_button, "_isNewGame");
    if (!m_button_load || !m_find_objects || !f_is_new_game) return false;
    return hook(find_method(menu, "Update", {}), hook_update, orig_update);
}

}  // namespace

H3LIB_EXPORT void load() {
    if (install()) LOGI("hooked MainMenuController.Update");
    else LOGE("setup failed, mod inactive");
}

H3LIB_EXPORT void late_load() {}
