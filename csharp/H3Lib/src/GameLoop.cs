using System;
using System.Runtime.InteropServices;

namespace H3Lib;

// Runs your code every frame while there is a player, wherever they are.
//
//   GameLoop.EveryFrame(() => ...);
//
// An exception is logged and stops that function from being called again, so it can't fill the log.
public static unsafe class GameLoop
{
    static readonly object adding = new();
    // Replaced, never changed: a mod may add while the game's thread goes through it.
    static volatile Action[] actions = [];
    static delegate* unmanaged<nint, nint, void> origUpdate;

    public static void EveryFrame(Action action)
    {
        lock (adding)
        {
            actions = [.. actions, action];
            if (origUpdate == null)
                Hook.Install(H3Game.Footlong.Player.Methods.Update,
                    (delegate* unmanaged<nint, nint, void>)&UpdateHook, o => origUpdate = (delegate* unmanaged<nint, nint, void>)o);
        }
    }

    [UnmanagedCallersOnly]
    static void UpdateHook(nint self, nint method)
    {
        origUpdate(self, method);
        foreach (Action action in actions)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Log.Error("in an every-frame function; it won't run again", e);
                lock (adding) actions = Array.FindAll(actions, a => a != action);
            }
        }
    }
}
