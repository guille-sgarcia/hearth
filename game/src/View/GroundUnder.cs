using Godot;

namespace Hearth.View;

/// <summary>
/// What rain and snow come down on round the camera: a height map of all that is drawn there. The engine draws it afresh
/// each time it moves (four milliseconds of a Medium frame in the rain, when it went with the camera), so it goes in strides.
/// </summary>
public sealed partial class GroundUnder : GpuParticlesCollisionHeightField3D
{
    /// <summary>How far the camera goes before it is looked at again (m), and after how many frames it is all the same, for what was built or opened since.</summary>
    const float Stride = 3f;
    const int Now = 300;
    int _since = Now, _turn;

    /// <param name="half">Half the side of the square things fall in round the camera.</param>
    public GroundUnder(float half, float height, ResolutionEnum resolution)
    {
        Name = "Ground";
        Size = new Vector3((half + Stride) * 2, height, (half + Stride) * 2);
        Resolution = resolution;
        UpdateMode = UpdateModeEnum.WhenMoved;
        TopLevel = true;
    }

    /// <summary>Something under it has changed.</summary>
    public void Look() => _since = Now;

    /// <summary>Every frame that something falls round here.</summary>
    public void Follow(Vector3 at)
    {
        var due = ++_since > Now;
        if (!due && new Vector2(at.X - GlobalPosition.X, at.Z - GlobalPosition.Z).Length() < Stride) return;
        // (In the same place too it must seem to have moved.)
        _turn ^= 1;
        GlobalPosition = at + new Vector3(0.01f * _turn, 0, 0);
        _since = 0;
    }
}
