using System;
using System.Security.Cryptography;
using System.Text;
using CoreLook = Hearth.Core.Sim.Appearance;

namespace Hearth.People;

/// <summary>
/// The name a portrait is kept and shipped under (Play/FaceStudio): the art, whose it is and the look their figure is cut for
/// (<see cref="ResidentLook"/>, with the years they are drawn at). No engine here, so that a test can ask whether everyone's is shipped.
/// </summary>
public static class PortraitName
{
    /// <summary>Goes up when the art changes: the pictures on disk are then made anew.</summary>
    public const int Art = 3;

    /// <param name="stage">The stage and years they are drawn at ("adult:28").</param>
    /// <param name="step">How coarsely the figure is cut: 1 is as shipped.</param>
    public static string Of(CoreLook look, string id, string stage, int step = 1) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{Art}{(step == 1 ? "" : $"/{step}")}|{id}|{stage}|{ResidentLook.Of(look, id, stage).ToJson()}")))[..20].ToLowerInvariant();
}
