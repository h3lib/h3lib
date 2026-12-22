// Adding apps to a vendo (Footlong.VendOS).
//
// An app is a copy of the FivR app (the simplest one) with its App fields changed: name, colour,
// icon. Its view keeps FivR's Background, hides FivR's Image and reuses FivR's "Text (TMP)" for a
// text page. Nothing is added or removed: swapping the component or adding new UI crashed VendOS.Start.
//
// Call these from a VendOS.Start hook, BEFORE calling orig: VendOS picks the app up with the
// others while it starts.
//
//   void hook_start(void* self, const MethodInfo* m) {
//       h3lib::vendo::AppSpec spec{"MYAPP", {0.2f, 0.6f, 0.3f, 1}, logo_sprite, "Hello"};
//       h3lib::vendo::add_app(self, spec);
//       orig_start(self, m);
//   }
#pragma once

#include <string>

#include "h3lib/il2cpp.hpp"
#include "h3lib/unity.hpp"

namespace h3lib::vendo {

// Looks up every class, method and field used below; logs what is missing. Call from load().
bool init();

struct AppSpec {
    const char* name;        // App._appName and the GameObject's name
    Color color;             // App._appColor
    Il2CppObject* icon;      // Sprite for App._appIcon, or null to keep FivR's
    std::string text;        // TextMeshPro rich text for the page; empty leaves FivR's text alone
};

// Everything below in one go. Returns the app (the FivR component on the copy), or null if it
// failed or an app named spec.name is already there.
Il2CppObject* add_app(void* vendos, const AppSpec& spec);

// --- the steps add_app takes, for mods that need to stop or log in between -------------------

Il2CppObject* app_container(void* vendos);              // VendOS._appContainer; logs if null
bool has_app(Il2CppObject* container, const char* name);  // a direct child with that name
// Copies FivR under its own parent, right after it, and names the GameObject. Returns the copy.
Il2CppObject* copy_fivr(Il2CppObject* container, const char* name);
// Sets App._appName (the string is kept alive) and App._appColor.
void set_name_color(Il2CppObject* app, const char* name, Color color);
Il2CppObject* get_icon(Il2CppObject* app);
void set_icon(Il2CppObject* app, Il2CppObject* sprite);
// Hides the view's Image, disables FivR's HighFiveCounter (it would overwrite the text with the
// high-five count) and the FivR component (its Update reacts to slaps), stretches the reused text over the view with a 5% margin, white,
// top-left, font size taken from the vendo's first text (6 if none). Returns that font size.
float set_text_page(void* vendos, Il2CppObject* app, const std::string& text);

// --- sprites ------------------------------------------------------------------------------------

// A Sprite from RGBA pixels, bottom row first (Unity's order). The texture is RGBA32 with
// mipmaps, and its CPU copy is dropped after upload (Apply(true, true)), like the game's own icons:
// a readable single-mip ARGB32 texture from LoadImage crashed Unity when used as an app icon.
// Width and height should be powers of two. The texture, pixel array and sprite are held with GC
// handles that are never freed. Returns null on failure.
Il2CppObject* make_sprite(int width, int height, const Color32* pixels);

}  // namespace h3lib::vendo
