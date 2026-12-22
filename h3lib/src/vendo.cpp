#include "h3lib/vendo.hpp"

#include <cstring>
#include <vector>

#include "h3lib/gc.hpp"
#include "h3lib/hook.hpp"
#include "h3lib/log.hpp"

namespace h3lib::vendo {

using namespace h3lib::il2cpp;

namespace {

Il2CppClass *c_fivr, *c_tmp_text, *c_texture2d, *c_color32, *c_high_five_counter;

const MethodInfo *m_instantiate_parent, *m_set_name, *m_get_name, *m_get_component_in_children, *m_get_game_object,
    *m_get_transform, *m_set_active, *m_get_parent, *m_get_child, *m_child_count, *m_get_sibling, *m_set_sibling,
    *m_anchor_min, *m_anchor_max, *m_offset_min, *m_offset_max, *m_set_text, *m_get_font_size, *m_set_font_size,
    *m_set_color, *m_set_alignment, *m_texture_ctor, *m_set_pixels32, *m_apply, *m_sprite_create, *m_sprite_texture, *m_set_enabled;

Field<Il2CppObject*> f_app_container;  // VendOS._appContainer
Field<Il2CppString*> f_app_name;       // App._appName
Field<Color> f_app_color;              // App._appColor
Field<Il2CppObject*> f_app_icon;       // App._appIcon

bool g_ready;

std::string name_of(Il2CppObject* obj) {
    Il2CppString* s = call<Il2CppString*>(m_get_name, obj);
    return s ? to_std(s) : "?";
}

// FivR.Update watches the player's hands and high-fives the page when it's slapped. Skip it for our
// copies. (Disabling the component instead, as h3lib 0.1.3 did, takes the app off the home screen.)
std::vector<void*> g_no_high_fives;
void (*g_orig_fivr_update)(void*, const MethodInfo*);

void hook_fivr_update(void* self, const MethodInfo* m) {
    for (void* app : g_no_high_fives)
        if (app == self) return;
    g_orig_fivr_update(self, m);
}

void stop_high_fives(Il2CppObject* app) {
    if (!g_orig_fivr_update && !hook(find_method(c_fivr, "Update", {}), hook_fivr_update, g_orig_fivr_update)) return;
    // Kept alive so that its address never becomes another FivR's.
    g_no_high_fives.push_back(keep_forever(app));
    H3LIB_LOGI("  turned off FivR's high-five detection");
}

int child_count(Il2CppObject* t) { return call<int>(m_child_count, t); }
Il2CppObject* child(Il2CppObject* t, int i) { return call<Il2CppObject*>(m_get_child, t, i); }

}  // namespace

bool init() {
    if (g_ready) return true;
    if (!il2cpp::init()) return false;

    Il2CppClass* vendos = find_class("Footlong.VendOS", "VendOS");
    Il2CppClass* app = find_class("Footlong.VendOS", "App");
    c_fivr = find_class("Footlong.VendOS.FivR", "FivR");
    c_tmp_text = find_class("TMPro", "TMP_Text");
    c_texture2d = find_class("UnityEngine", "Texture2D");
    c_color32 = find_class("UnityEngine", "Color32");
    Il2CppClass* game_object = find_class("UnityEngine", "GameObject");
    Il2CppClass* object = find_class("UnityEngine", "Object");
    Il2CppClass* component = find_class("UnityEngine", "Component");
    Il2CppClass* transform = find_class("UnityEngine", "Transform");
    Il2CppClass* rect = find_class("UnityEngine", "RectTransform");
    Il2CppClass* sprite = find_class("UnityEngine", "Sprite");
    Il2CppClass* behaviour = find_class("UnityEngine", "Behaviour");
    c_high_five_counter = find_class("Footlong.VendOS.FivR", "HighFiveCounter");
    if (!behaviour || !c_high_five_counter || !vendos || !app || !c_fivr || !c_tmp_text || !c_texture2d || !c_color32 || !game_object || !object ||
        !component || !transform || !rect || !sprite) {
        return false;
    }

    m_instantiate_parent =
        find_method(object, "Instantiate", {"UnityEngine.Object", "UnityEngine.Transform", "System.Boolean"});
    m_set_name = find_method(object, "set_name", {"System.String"});
    m_get_name = find_method(object, "get_name", {});
    m_get_component_in_children = find_method(component, "GetComponentInChildren", {"System.Type", "System.Boolean"});
    m_get_game_object = find_method(component, "get_gameObject", {});
    m_get_transform = find_method(component, "get_transform", {});
    m_set_active = find_method(game_object, "SetActive", {"System.Boolean"});
    m_get_parent = find_method(transform, "get_parent", {});
    m_get_child = find_method(transform, "GetChild", {"System.Int32"});
    m_child_count = find_method(transform, "get_childCount", {});
    m_get_sibling = find_method(transform, "GetSiblingIndex", {});
    m_set_sibling = find_method(transform, "SetSiblingIndex", {"System.Int32"});
    m_anchor_min = find_method(rect, "set_anchorMin", {"UnityEngine.Vector2"});
    m_anchor_max = find_method(rect, "set_anchorMax", {"UnityEngine.Vector2"});
    m_offset_min = find_method(rect, "set_offsetMin", {"UnityEngine.Vector2"});
    m_offset_max = find_method(rect, "set_offsetMax", {"UnityEngine.Vector2"});
    m_set_text = find_method(c_tmp_text, "set_text", {"System.String"});
    m_get_font_size = find_method(c_tmp_text, "get_fontSize", {});
    m_set_font_size = find_method(c_tmp_text, "set_fontSize", {"System.Single"});
    m_set_color = find_method(c_tmp_text, "set_color", {"UnityEngine.Color"});
    m_set_alignment = find_method(c_tmp_text, "set_alignment", {"TMPro.TextAlignmentOptions"});
    m_texture_ctor =
        find_method(c_texture2d, ".ctor", {"System.Int32", "System.Int32", "UnityEngine.TextureFormat", "System.Boolean"});
    m_set_pixels32 = find_method(c_texture2d, "SetPixels32", {"UnityEngine.Color32[]"});
    m_apply = find_method(c_texture2d, "Apply", {"System.Boolean", "System.Boolean"});
    m_sprite_create = find_method(sprite, "Create", {"UnityEngine.Texture2D", "UnityEngine.Rect", "UnityEngine.Vector2"});
    m_sprite_texture = find_method(sprite, "get_texture", {});
    m_set_enabled = find_method(behaviour, "set_enabled", {"System.Boolean"});

    f_app_container = find_field<Il2CppObject*>(vendos, "_appContainer");
    f_app_name = find_field<Il2CppString*>(app, "_appName");
    f_app_color = find_field<Color>(app, "_appColor");
    f_app_icon = find_field<Il2CppObject*>(app, "_appIcon");

    g_ready = m_instantiate_parent && m_set_name && m_get_name && m_get_component_in_children && m_get_game_object &&
              m_get_transform && m_set_active && m_get_parent && m_get_child && m_child_count && m_get_sibling &&
              m_set_sibling && m_anchor_min && m_anchor_max && m_offset_min && m_offset_max && m_set_text &&
              m_get_font_size && m_set_font_size && m_set_color && m_set_alignment && m_texture_ctor &&
              m_set_pixels32 && m_apply && m_sprite_create && m_sprite_texture && m_set_enabled && f_app_container && f_app_name &&
              f_app_color && f_app_icon;
    return g_ready;
}

Il2CppObject* app_container(void* vendos) {
    Il2CppObject* container = f_app_container.get(vendos);
    if (!container) H3LIB_LOGE("VendOS has no _appContainer");
    return container;
}

bool has_app(Il2CppObject* container, const char* name) {
    int n = child_count(container);
    for (int i = 0; i < n; i++)
        if (name_of(child(container, i)) == name) return true;
    return false;
}

Il2CppObject* copy_fivr(Il2CppObject* container, const char* name) {
    Il2CppObject* fivr = call<Il2CppObject*>(m_get_component_in_children, container, type_of(c_fivr), true);
    if (!fivr) {
        H3LIB_LOGE("no FivR app to copy");
        return nullptr;
    }
    Il2CppObject* fivr_t = call<Il2CppObject*>(m_get_transform, fivr);
    Il2CppObject* parent = call<Il2CppObject*>(m_get_parent, fivr_t);

    // Same parent; worldPositionStays=false keeps FivR's local position and scale.
    Il2CppObject* copy = call<Il2CppObject*>(m_instantiate_parent, nullptr, fivr, parent, false);
    if (!copy) return nullptr;
    Il2CppObject* copy_go = call<Il2CppObject*>(m_get_game_object, copy);
    Il2CppObject* copy_t = call<Il2CppObject*>(m_get_transform, copy);
    call(m_set_name, copy_go, str(name));
    std::optional<int> idx = invoke<int>(m_get_sibling, fivr_t);
    int next = idx ? *idx + 1 : 0;
    call(m_set_sibling, copy_t, next);
    return copy;
}

void set_name_color(Il2CppObject* app, const char* name, Color color) {
    f_app_name.set(app, keep_forever(str(name)));
    f_app_color.set(app, color);
}

Il2CppObject* get_icon(Il2CppObject* app) { return f_app_icon.get(app); }

void set_icon(Il2CppObject* app, Il2CppObject* sprite) { f_app_icon.set(app, sprite); }

float set_text_page(void* vendos, Il2CppObject* app, const std::string& text) {
    // Text size from another text on the vendo.
    Il2CppObject* sample = call<Il2CppObject*>(m_get_component_in_children, vendos, type_of(c_tmp_text), true);
    float size = 6;
    if (sample) {
        if (auto s = invoke<float>(m_get_font_size, sample)) size = *s;
    }

    // FivR's view: Background, Image (the hand), Text (TMP). Keep the background, hide the image.
    Il2CppObject* app_t = call<Il2CppObject*>(m_get_transform, app);
    int n = child_count(app_t);
    for (int i = 0; i < n; i++) {
        Il2CppObject* c = child(app_t, i);
        std::string name = name_of(c);
        H3LIB_LOGI("  view child '%s'", name.c_str());
        if (name == "Image") {
            if (Il2CppObject* go = call<Il2CppObject*>(m_get_game_object, c)) call(m_set_active, go, false);
        }
    }

    // FivR's HighFiveCounter writes the high-five count into that same text in its Start, which runs
    // after this and would replace the page with "1". A disabled behaviour never gets Start.
    if (Il2CppObject* counter =
            call<Il2CppObject*>(m_get_component_in_children, app, type_of(c_high_five_counter), true)) {
        call(m_set_enabled, counter, false);
        H3LIB_LOGI("  disabled FivR's HighFiveCounter");
    }

    stop_high_fives(app);

    Il2CppObject* tmp = call<Il2CppObject*>(m_get_component_in_children, app, type_of(c_tmp_text), true);
    if (!tmp) {
        H3LIB_LOGE("FivR copy has no text to reuse");
        return size;
    }
    Il2CppObject* t = call<Il2CppObject*>(m_get_transform, tmp);
    // Fill the view with a 5% margin; anchors are fractions, so this doesn't depend on canvas scale.
    call(m_anchor_min, t, Vector2{0.05f, 0.05f});
    call(m_anchor_max, t, Vector2{0.95f, 0.95f});
    call(m_offset_min, t, Vector2{0, 0});
    call(m_offset_max, t, Vector2{0, 0});

    call(m_set_font_size, tmp, size);
    call(m_set_color, tmp, Color{1, 1, 1, 1});
    call(m_set_alignment, tmp, 257);  // TextAlignmentOptions.TopLeft
    call(m_set_text, tmp, str(text.c_str()));
    return size;
}

Il2CppObject* add_app(void* vendos, const AppSpec& spec) {
    if (!g_ready) {
        H3LIB_LOGE("vendo::add_app before vendo::init succeeded");
        return nullptr;
    }
    Il2CppObject* container = app_container(vendos);
    if (!container || has_app(container, spec.name)) return nullptr;
    Il2CppObject* app = copy_fivr(container, spec.name);
    if (!app) return nullptr;
    set_name_color(app, spec.name, spec.color);
    if (spec.icon) set_icon(app, spec.icon);
    if (!spec.text.empty()) set_text_page(vendos, app, spec.text);
    return app;
}

Il2CppObject* make_sprite(int width, int height, const Color32* pixels) {
    Il2CppObject* tex = keep_forever(api::object_new(c_texture2d));
    int format = 4;  // TextureFormat.RGBA32
    if (!invoke<void>(m_texture_ctor, tex, width, height, format, true)) return nullptr;

    Il2CppArray* arr = keep_forever(api::array_new(c_color32, static_cast<uintptr_t>(width) * height));
    memcpy(array_data<Color32>(arr), pixels, sizeof(Color32) * width * height);
    call(m_set_pixels32, tex, arr);
    call(m_apply, tex, true, true);  // updateMipmaps, makeNoLongerReadable

    Rect r = {0, 0, static_cast<float>(width), static_cast<float>(height)};
    Il2CppObject* sprite = keep_forever(call<Il2CppObject*>(m_sprite_create, nullptr, tex, r, Vector2{0.5f, 0.5f}));
    if (!sprite) return nullptr;
    if (call<Il2CppObject*>(m_sprite_texture, sprite) != tex) {
        H3LIB_LOGE("sprite doesn't point back at its texture; not using it");
        return nullptr;
    }
    return sprite;
}

}  // namespace h3lib::vendo
