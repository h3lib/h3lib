using System.Collections.Generic;
using System.Linq;

namespace Timr;

public enum State { Ready, Waiting, Running, Done, TooEarly }

public enum Signal { None, Start, Par }

// The timer itself, without the game: it is told the time (in seconds) and about each shot.
public sealed class ShotTimer
{
    readonly List<double> _shots = [];
    double _beep, _par, _end;
    int _stopAfter;
    bool _parGiven;

    public State State { get; private set; }

    // Seconds from the beep to each shot.
    public IReadOnlyList<double> Shots => _shots;

    // delay: until the beep. par: a second beep this long after the first (0: none).
    // stopAfter: ends by itself after this many shots (0: runs until Stop).
    public void Start(double now, double delay, double par, int stopAfter)
    {
        _shots.Clear();
        _beep = now + delay;
        _par = par;
        _stopAfter = stopAfter;
        _parGiven = par <= 0;
        State = State.Waiting;
    }

    // Call every frame; says when to beep.
    public Signal Tick(double now)
    {
        if (State == State.Waiting && now >= _beep)
        {
            _beep = now;   // times count from the beep that is heard
            State = State.Running;
            return Signal.Start;
        }
        if (State == State.Running && !_parGiven && now >= _beep + _par)
        {
            _parGiven = true;
            return Signal.Par;
        }
        return Signal.None;
    }

    public void Shot(double now)
    {
        if (State == State.Waiting) State = State.TooEarly;
        if (State != State.Running) return;
        _shots.Add(now - _beep);
        if (_stopAfter > 0 && _shots.Count >= _stopAfter) Stop(now);
    }

    public void Stop(double now)
    {
        if (State == State.Running)
        {
            _end = now - _beep;
            State = State.Done;
        }
        else if (State == State.Waiting) State = State.Ready;
    }

    // What the clock shows: running time, then the time of the last shot.
    public double Clock(double now) => State switch
    {
        State.Running => now - _beep,
        State.Done => _shots.Count > 0 ? _shots[^1] : _end,
        _ => 0,
    };

    // Time between shot i and the one before it.
    public double Split(int i) => _shots[i] - _shots[i - 1];

    public double? BestSplit => _shots.Count < 2 ? null : Enumerable.Range(1, _shots.Count - 1).Min(Split);
    public double? AverageSplit => _shots.Count < 2 ? null : (_shots[^1] - _shots[0]) / (_shots.Count - 1);
}
