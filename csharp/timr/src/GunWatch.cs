using System.Collections.Generic;
using H3Lib;
using FirearmBase = H3Game.Footlong.FirearmBase;
using UnityEngine = H3Game.UnityEngine;

namespace Timr;

// Notices shots from guns in the player's hands. The game calls FirearmBase.Fire directly, so a Hook
// doesn't see it, but each gun notes the frame of its last shot (for its sound). Two barrels fired in
// one frame are one shot.
sealed unsafe class GunWatch
{
    readonly Dictionary<nint, int> _lastShot = [];
    GcHandle? _guns;   // the game's array of guns, which keeps them readable
    int _nextSearch;

    // The frame a held gun last fired in, if that is new. Call every frame.
    public int? NewShot(int frame)
    {
        if (frame >= _nextSearch) Search(frame);
        int? shot = null;
        nint guns = _guns!.Target;
        for (int i = 0; i < Il2Cpp.ArrayLength(guns); i++)
        {
            var gun = new FirearmBase(Il2Cpp.ArrayData<nint>(guns)[i]);
            int last = gun.lastFireAudioFrame;
            if (!_lastShot.TryGetValue(gun, out int before)) before = last;
            _lastShot[gun] = last;
            if (last != before && UnityEngine.Object.IsNativeObjectAlive(gun) && gun.IsHeld()) shot = last;
        }
        return shot;
    }

    // Guns come and go; look for new ones twice a second or so.
    void Search(int frame)
    {
        _nextSearch = frame + 40;
        nint found = UnityEngine.Object.FindObjectsByType(FirearmBase.GameClass.TypeObject, UnityEngine.FindObjectsSortMode.None);
        var fresh = new GcHandle(found);
        _guns?.Dispose();
        _guns = fresh;
        var there = new HashSet<nint>(new System.Span<nint>(Il2Cpp.ArrayData<nint>(found), (int)Il2Cpp.ArrayLength(found)).ToArray());
        foreach (nint gone in new List<nint>(_lastShot.Keys))
            if (!there.Contains(gone)) _lastShot.Remove(gone);
    }

    // Forget everything, so that shots fired while nobody was watching don't count.
    public void Reset()
    {
        _lastShot.Clear();
        _nextSearch = 0;
    }
}
