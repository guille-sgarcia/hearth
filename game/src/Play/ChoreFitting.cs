using System;
using Godot;
using Hearth.Anim;

namespace Hearth.Play;

/// <summary>
/// A piece with doors at work: <c>Door</c> or <c>DoorLow</c> swings with the hand that opens it, and a machine set going turns
/// its <c>Load</c> for a while after they have left it. (art/fittings: the hinge is each door's own middle, the front of a
/// machine toward its +X, of a fridge toward its +Z.)
/// </summary>
public sealed partial class ChoreFitting : Fitting
{
    /// <summary>How far a door goes (radians), and how long a machine is seen to run (seconds).</summary>
    const float Wide = 1.9f, Runs = 40;
    readonly Node3D? _door, _load;
    readonly float _way = -1;
    float _open, _going, _want, _run, _turn, _speed, _idle;

    public ChoreFitting(Node3D piece)
    {
        Name = "Doors in use";
        _door = piece.FindChild("Door", true, false) as Node3D;
        if (_door is null) (_door, _way) = (piece.FindChild("DoorLow", true, false) as Node3D, 1);
        _load = piece.FindChild("Load", true, false) as Node3D;
    }

    /// <summary>This frame of someone at it: the move under way and how far on that is.</summary>
    public void Drive(string move, float round)
    {
        _idle = 0;
        _want = Answers.Door(move, round);
        if (_want > 0.02f) _run = 0;
        if (Answers.Starts(move, round)) _run = Runs;
    }

    public override void CarryOn(Fitting old)
    {
        if (old is ChoreFitting was) (_open, _going, _want, _run, _turn, _speed, _idle) = (was._open, was._going, was._want, was._run, was._turn, was._speed, was._idle);
    }
    public override string State => $"door {_open:0.00}, runs {_run:0.0} s, drum {_speed:0.0}";

    public override bool Step(float dt)
    {
        // (Left as it was: it falls to.)
        if (_idle > 0.1f) _want = 0;
        _idle += dt;
        if (_door != null && dt > 0)
        {
            var spring = new Spring(_open) { Velocity = _going };
            _open = Math.Clamp(spring.Step(_want, _idle > 0.1f ? 0.16f : 0.05f, dt), 0, 1);
            _going = spring.Velocity;
            _door.Rotation = new Vector3(0, _way * _open * Wide, 0);
            Moved(_open > 0.004f);
        }
        if (_load != null)
        {
            _run = MathF.Max(0, _run - dt);
            _speed = Mathf.MoveToward(_speed, _run > 0 ? 4.6f : 0, dt * 2.2f);
            // (One way for a while, a rest, and the other.)
            float way = MathF.Sin(_run * MathF.Tau / 16);
            if (_speed > 0.01f) { _turn = (_turn + _speed * Math.Clamp(way * 3, -1, 1) * dt) % MathF.Tau; _load.Rotation = new Vector3(_turn, 0, 0); }
        }
        return _idle > 0.5f && _open < 0.004f && _run <= 0 && _speed < 0.01f;
    }

    public override void _ExitTree()
    {
        Moved(false);
        if (_door != null && IsInstanceValid(_door)) _door.Rotation = Vector3.Zero;
    }
}
