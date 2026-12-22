using System;

namespace H3Lib;

// Keeps a game object alive and findable across frames: the game's garbage collector doesn't see
// the nint pointers a mod holds, but it does see a GC handle. Dispose frees the handle.
//
//   var keep = new GcHandle(sprite);   ...   nint s = keep.Target;   ...   keep.Dispose();
//
// For an object the mod needs for the rest of the game, GcHandle.KeepForever(obj).
public sealed unsafe class GcHandle : IDisposable
{
    nint _handle;

    public GcHandle(nint obj, bool pinned = false)
    {
        _handle = obj == 0 ? 0 : Il2Cpp.Api.gchandle_new(obj, pinned);
    }

    // The object, or 0 once freed.
    public nint Target => _handle == 0 ? 0 : Il2Cpp.Api.gchandle_get_target(_handle);

    public void Dispose()
    {
        if (_handle != 0) Il2Cpp.Api.gchandle_free(_handle);
        _handle = 0;
    }

    public static nint KeepForever(nint obj)
    {
        if (obj != 0) Il2Cpp.Api.gchandle_new(obj, false);
        return obj;
    }
}
