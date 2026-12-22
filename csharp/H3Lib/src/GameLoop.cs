using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace H3Lib;

// Runs your code every frame while there is a player, wherever they are.
//
//   GameLoop.EveryFrame(() => ...);
//
// An exception is logged and stops that function from being called again, so it can't fill the log.
public static unsafe class GameLoop
{
    static readonly List<Action> actions = new();
    static delegate* unmanaged<nint, nint, void> origUpdate;

    public static void EveryFrame(Action action)
    {
        actions.Add(action);
        if (origUpdate == null)
            origUpdate = (delegate* unmanaged<nint, nint, void>)Hook.Install(H3Game.Footlong.Player.Methods.Update,
                (delegate* unmanaged<nint, nint, void>)&UpdateHook);
    }

    [UnmanagedCallersOnly]
    static void UpdateHook(nint self, nint method)
    {
        origUpdate(self, method);
        for (int i = 0; i < actions.Count; i++)
        {
            try
            {
                actions[i]();
            }
            catch (Exception e)
            {
                Log.Error("in an every-frame function; it won't run again", e);
                actions.RemoveAt(i--);
            }
        }
    }
}
