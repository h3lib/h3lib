// Logging under one tag per mod.
//
// The tag is defined by the mod (H3LIB_MOD in mod.hpp sets it), so library messages such as
// "class X.Y not found" show up under the mod that hit them.
#pragma once

#include <android/log.h>

namespace h3lib {
extern const char* const kLogTag;
}

#define H3LIB_LOGI(...) __android_log_print(ANDROID_LOG_INFO, ::h3lib::kLogTag, __VA_ARGS__)
#define H3LIB_LOGW(...) __android_log_print(ANDROID_LOG_WARN, ::h3lib::kLogTag, __VA_ARGS__)
#define H3LIB_LOGE(...) __android_log_print(ANDROID_LOG_ERROR, ::h3lib::kLogTag, __VA_ARGS__)

#ifndef H3LIB_NO_SHORT_LOG
#define LOGI H3LIB_LOGI
#define LOGW H3LIB_LOGW
#define LOGE H3LIB_LOGE
#endif
