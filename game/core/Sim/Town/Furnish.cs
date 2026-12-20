using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// What the lane's sparse houses lack for a whole day: a bed for Cedar and a second one for Birch
/// (two people, one bed), and a sink in the houses without one. Each piece is an existing Sculta
/// prop (<see cref="Piece.Model"/>, under <c>models/props</c>) the view draws where the sim puts it.
/// They are kept in saves as build mode's raised pieces are (the layout does not know them).
/// </summary>
public static class Furnish
{
    public sealed record Piece(string Id, string Kind, string ChunkId, string Label, double X, double Z, double UseX, double UseZ, double Sx, double Sz, string Model)
    {
        /// <summary>Facing its use point, as the layout's pieces do.</summary>
        public double Yaw => Math.Atan2(UseX - X, UseZ - Z);
    }

    public static readonly IReadOnlyList<Piece> PIECES = new Piece[]
    {
        new("cedar-bed", "bed", "cedar-house", "Cedar bed", -24.75, 10.85, -24.75, 9.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("cedar-sink", "sink", "cedar-house", "Cedar sink", -33.65, 9.6, -32.85, 9.6, 0.44, 0.54, "bathroom/pedestal-sink.glb"),
        new("birch-bed-2", "bed", "birch-house", "Birch spare bed", -17.25, 10.85, -17.25, 9.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("willow-sink", "sink", "willow-house", "Willow sink", -7.35, -15.0, -8.15, -15.0, 0.44, 0.54, "bathroom/pedestal-sink.glb"),
        new("moss-sink", "sink", "moss-house", "Moss sink", -24.35, -15.5, -25.15, -15.5, 0.44, 0.54, "bathroom/pedestal-sink.glb"),
        new("orchard-sink", "sink", "orchard-house", "Orchard sink", 31.65, -15.5, 30.85, -15.5, 0.44, 0.54, "bathroom/pedestal-sink.glb"),
    };

    static readonly string[] KEYS = { "id", "kind", "chunkId", "label", "x", "z", "yaw", "useX", "useZ", "block", "servings", "fixture", "lit", "occupantId" };

    public static Piece? PieceById(string id) => PIECES.FirstOrDefault((piece) => piece.Id == id);

    /// <summary>Put in any piece a lived-in house lacks (a house with nobody in it stays as it is).</summary>
    public static void Ensure(World world)
    {
        foreach (var piece in PIECES)
        {
            if (world.Objects.Any((obj) => obj.Id == piece.Id)) continue;
            // Cleared in build mode: it stays gone.
            if (world.Building is { } shell && shell.AdoptedStructureId == piece.ChunkId && Builtins.Cleared(shell, piece.Id)) continue;
            if (!world.Households.Any((home) => home.HomeChunkId == piece.ChunkId && home.MemberIds.Count > 0)) continue;
            world.Objects.Add(JsJson.WithKeys(new SimObject
            {
                Id = piece.Id,
                Kind = piece.Kind,
                ChunkId = piece.ChunkId,
                Label = piece.Label,
                X = piece.X,
                Z = piece.Z,
                Yaw = piece.Yaw,
                UseX = piece.UseX,
                UseZ = piece.UseZ,
                Block = new Block(piece.Sx, piece.Sz),
                Servings = null,
                Fixture = piece.Kind,
                Lit = null,
                OccupantId = null,
            }, KEYS));
        }
    }
}
