// MODR for H3VR2: a VendOS app that lists the installed mods.
//
// Just before each VendOS starts, we copy its FivR app (h3lib::vendo does the copying), name it
// MODR, give it its own logo and colour, hide FivR's hand image and reuse its text for the mod list.
// VendOS then picks it up with the other apps when it starts.
//
// All Unity calls go through il2cpp_runtime_invoke, so a wrong guess about the game shows up as a
// logged exception rather than a crash. Log tag: "MODR".

#include <dirent.h>

#include <cstring>
#include <string>
#include <vector>

#include "h3lib/h3lib.hpp"

#define MOD_ID "modr"
#define MOD_VERSION "0.2.4"

H3LIB_MOD(MOD_ID, MOD_VERSION, "MODR")

using namespace h3lib;
using namespace h3lib::il2cpp;

namespace {

// --- sprite diagnostics (logged for comparing our logo with FivR's icon) ---------------------

const MethodInfo *m_get_name, *m_sprite_texture, *m_sprite_packed, *m_sprite_ppu;
const MethodInfo *m_tex_w, *m_tex_h, *m_tex_mips, *m_tex_gfmt, *m_tex_readable, *m_tex2d_format;

std::string name_of(Il2CppObject* obj) {
    Il2CppString* s = m_get_name ? call<Il2CppString*>(m_get_name, obj) : nullptr;
    return s ? to_std(s) : "?";
}

// Logs what Unity thinks of a sprite and its texture, to compare ours with FivR's.
void describe_sprite(const char* label, Il2CppObject* sprite) {
    if (!sprite) {
        LOGI("%s: no sprite", label);
        return;
    }
    auto i = [](const MethodInfo* m, Il2CppObject* o) {
        std::optional<int> v = m && o ? invoke<int>(m, o) : std::nullopt;
        return v.value_or(-1);
    };
    auto b = [](const MethodInfo* m, Il2CppObject* o) {
        std::optional<bool> v = m && o ? invoke<bool>(m, o) : std::nullopt;
        return v ? (int)*v : -1;
    };
    float ppu = m_sprite_ppu ? invoke<float>(m_sprite_ppu, sprite).value_or(-1) : -1;
    Il2CppObject* tex = m_sprite_texture ? call<Il2CppObject*>(m_sprite_texture, sprite) : nullptr;
    LOGI("%s: sprite '%s' packed=%d ppu=%.1f; texture '%s' %dx%d format=%d graphicsFormat=%d mips=%d readable=%d",
         label, name_of(sprite).c_str(), b(m_sprite_packed, sprite), ppu, tex ? name_of(tex).c_str() : "-",
         i(m_tex_w, tex), i(m_tex_h, tex), i(m_tex2d_format, tex), i(m_tex_gfmt, tex), i(m_tex_mips, tex),
         b(m_tex_readable, tex));
}

void lookup_diagnostics() {
    Il2CppClass* object = find_class("UnityEngine", "Object");
    Il2CppClass* sprite = find_class("UnityEngine", "Sprite");
    Il2CppClass* texture = find_class("UnityEngine", "Texture");
    Il2CppClass* texture2d = find_class("UnityEngine", "Texture2D");
    m_get_name = find_method(object, "get_name", {});
    m_sprite_texture = find_method(sprite, "get_texture", {});
    m_sprite_packed = find_method(sprite, "get_packed", {});
    m_sprite_ppu = find_method(sprite, "get_pixelsPerUnit", {});
    m_tex_w = find_method(texture, "get_width", {});
    m_tex_h = find_method(texture, "get_height", {});
    m_tex_mips = find_method(texture, "get_mipmapCount", {});
    m_tex_gfmt = find_method(texture, "get_graphicsFormat", {});
    m_tex_readable = find_method(texture, "get_isReadable", {});
    m_tex2d_format = find_method(texture2d, "get_format", {});
}

// --- the logo --------------------------------------------------------------------------------

// White "MODR" in 5x7 block letters, drawn straight into pixels.
// 0.1.7 showed FivR's icon is a 1024x256 compressed texture with mipmaps and no CPU copy, while ours
// (LoadImage from a PNG) was 384x96 ARGB32, one mip level, readable, and putting ours on the button
// crashed Unity on the next frame. vendo::make_sprite makes RGBA32 with mipmaps, CPU copy dropped.
constexpr int kLogoW = 512, kLogoH = 128;

void draw_logo(Color32* px) {
    static const char* const kFont[4][7] = {
        {"10001", "11011", "10101", "10101", "10001", "10001", "10001"},  // M
        {"01110", "10001", "10001", "10001", "10001", "10001", "01110"},  // O
        {"11110", "10001", "10001", "10001", "10001", "10001", "11110"},  // D
        {"11110", "10001", "10001", "11110", "10100", "10010", "10001"},  // R
    };
    const int scale = 12, gap = 2;
    const int text_w = (4 * 5 + 3 * gap) * scale;
    const int x0 = (kLogoW - text_w) / 2, y0 = (kLogoH - 7 * scale) / 2;
    memset(px, 0, sizeof(Color32) * kLogoW * kLogoH);
    for (int ch = 0; ch < 4; ch++) {
        for (int ry = 0; ry < 7; ry++) {
            for (int rx = 0; rx < 5; rx++) {
                if (kFont[ch][ry][rx] != '1') continue;
                int lx = x0 + ch * (5 + gap) * scale + rx * scale;
                int ly = y0 + (6 - ry) * scale;  // Unity textures start at the bottom row
                for (int y = ly; y < ly + scale; y++)
                    for (int x = lx; x < lx + scale; x++) px[y * kLogoW + x] = {255, 255, 255, 255};
            }
        }
    }
}

Il2CppObject* make_logo_sprite() {
    static std::vector<Color32> pixels(kLogoW * kLogoH);
    draw_logo(pixels.data());
    return vendo::make_sprite(kLogoW, kLogoH, pixels.data());
}

// --- mod list ---------------------------------------------------------------------------------

// Good enough for mod.json: the first "key": "value" string.
std::string json_string(const std::string& json, const char* key) {
    std::string k = std::string("\"") + key + "\"";
    size_t p = json.find(k);
    if (p == std::string::npos) return {};
    p = json.find(':', p + k.size());
    if (p == std::string::npos) return {};
    p = json.find('"', p);
    if (p == std::string::npos) return {};
    size_t e = json.find('"', p + 1);
    return e == std::string::npos ? std::string() : json.substr(p + 1, e - p - 1);
}

std::vector<std::string> list_dir(const std::string& path, const char* suffix) {
    std::vector<std::string> out;
    if (DIR* d = opendir(path.c_str())) {
        while (dirent* e = readdir(d)) {
            std::string n = e->d_name;
            if (n == "." || n == "..") continue;
            if (suffix && (n.size() < strlen(suffix) || n.compare(n.size() - strlen(suffix), strlen(suffix), suffix)))
                continue;
            out.push_back(n);
        }
        closedir(d);
    }
    return out;
}

std::string escape(const std::string& s) {  // keep TMP from reading mod text as rich-text tags
    std::string o;
    for (char c : s) o += c == '<' ? std::string("<noparse><</noparse>") : std::string(1, c);
    return o;
}

std::string build_mod_list() {
    const std::string& base = mod_data();
    std::string loaded_dirs[] = {base + "/Modloader/early_mods/", base + "/Modloader/mods/"};
    std::vector<std::string> loaded;
    for (auto& d : loaded_dirs)
        for (auto& f : list_dir(d, ".so")) loaded.push_back(f);

    std::string text = "<size=140%><b>Installed mods</b></size>\n\n";
    std::vector<std::string> described;
    int count = 0;
    for (auto& dir : list_dir(base + "/Mods", nullptr)) {
        std::string json = read_file(base + "/Mods/" + dir + "/mod.json");
        if (json.empty()) continue;
        std::string name = json_string(json, "name"), version = json_string(json, "version"),
                    author = json_string(json, "author");
        // modFiles: ["libx.so"] - the first quoted string after the key.
        std::string so = json_string(json, "modFiles");
        bool on = false;
        for (auto& f : loaded) on |= f == so;
        described.push_back(so);
        text += on ? "<color=#7CFC7C>ON </color> " : "<color=#888888>OFF</color> ";
        text += "<b>" + escape(name.empty() ? dir : name) + "</b>";
        if (!version.empty()) text += "  v" + escape(version);
        if (!author.empty()) text += "  <color=#AAAAAA>by " + escape(author) + "</color>";
        text += "\n";
        count++;
    }
    for (auto& f : loaded) {  // loaded files with no manifest in Mods/
        bool known = false;
        for (auto& d : described) known |= d == f;
        if (known) continue;
        text += "<color=#7CFC7C>ON </color> " + escape(f) + "  <color=#AAAAAA>(no mod.json)</color>\n";
        count++;
    }
    if (count == 0) text += "No mods found in " + base + "\n";
    text += "\n<color=#AAAAAA>MODR " MOD_VERSION "</color>";
    return text;
}

// --- building the app -----------------------------------------------------------------------
//
// h3lib::vendo::add_app does all of this in one call; MODR takes the steps one by one so the debug
// switch in <ModData>/modr.cfg can stop after any of them: step=N (1 copy FivR, 2 name+colour,
// 3 logo, 4 mod list text; default 4) and assign=0 (keep FivR's icon). Read on every vendo start.

void add_modr(void* vendos) {
    Il2CppObject* container = vendo::app_container(vendos);
    if (!container || vendo::has_app(container, "MODR")) return;

    Il2CppObject* copy = vendo::copy_fivr(container, "MODR");
    if (!copy) return;

    Config cfg = Config::load(mod_data("modr.cfg"));
    int step = cfg.get_int("step", 4);
    step = step < 1 ? 1 : step > 4 ? 4 : step;
    LOGI("step %d (1 copy, 2 name+colour, 3 logo, 4 text)", step);
    if (step < 2) {
        LOGI("MODR added to VendOS %p at step 1", vendos);
        return;
    }

    // The copy keeps its FivR component (FivR is an App); only its App fields change.
    vendo::set_name_color(copy, "MODR", Color{0.45f, 0.22f, 0.78f, 1.0f});
    if (step < 3) {
        LOGI("MODR added to VendOS %p at step 2", vendos);
        return;
    }

    // Logo on the button unless modr.cfg says assign=0. Both icons are logged for comparison.
    describe_sprite("FivR icon", vendo::get_icon(copy));
    Il2CppObject* logo = make_logo_sprite();
    describe_sprite("MODR logo", logo);
    if (logo && cfg.get_int("assign", 1) != 0) {
        LOGI("assigning MODR logo");
        vendo::set_icon(copy, logo);
    }
    if (step < 4) {
        LOGI("MODR added to VendOS %p at step 3", vendos);
        return;
    }

    float size = vendo::set_text_page(vendos, copy, build_mod_list());
    LOGI("MODR added to VendOS %p (text size %.1f)", vendos, size);
}

// --- hook -----------------------------------------------------------------------------------

void (*orig_start)(void*, const MethodInfo*);

void hook_start(void* self, const MethodInfo* method) {
    add_modr(self);
    orig_start(self, method);
}

bool install() {
    if (!vendo::init()) return false;
    lookup_diagnostics();
    Il2CppClass* vendos = find_class("Footlong.VendOS", "VendOS");
    // Chains with Sandbox Vendo's hook on the same method: each calls the pointer it found.
    return hook(find_method(vendos, "Start", {}), hook_start, orig_start);
}

}  // namespace

H3LIB_EXPORT void load() {
    h3lib::GameThread known;
    if (install()) {
        LOGI("hooked VendOS.Start");
    } else {
        LOGE("setup failed, mod inactive");
    }
}

H3LIB_EXPORT void late_load() {}
