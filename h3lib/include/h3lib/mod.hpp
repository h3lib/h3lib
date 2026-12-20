// Mod basics: the Scotland2 setup() export, log tag, ModData paths.
#pragma once

#include <cstdint>
#include <string>

#include "h3lib/log.hpp"

struct CModInfo {
    const char* id;
    const char* version;
    uint64_t version_long;
};

// Defines the log tag and the setup() export. Put it once in the mod, at global scope:
//
//   H3LIB_MOD("modr", "0.2.0", "MODR")
//
// The mod still defines load() and late_load() itself (with H3LIB_EXPORT).
#define H3LIB_EXPORT extern "C" __attribute__((visibility("default")))

#define H3LIB_MOD(ID, VERSION, TAG)                          \
    const char* const h3lib::kLogTag = TAG;                  \
    H3LIB_EXPORT void setup(CModInfo* info) {                \
        info->id = ID;                                       \
        info->version = VERSION;                             \
        info->version_long = 0;                              \
    }

namespace h3lib {

// /sdcard/ModData/com.rustltd.h3vr2
const std::string& mod_data();
// mod_data() + "/" + rel
std::string mod_data(const std::string& rel);

// Whole file, or "" if it can't be read.
std::string read_file(const std::string& path);

}  // namespace h3lib
