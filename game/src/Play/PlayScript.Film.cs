using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;

namespace Hearth.Play;

/// <summary>
/// Filming what people do, for looking at it (docs/acts.md): each step is one strip of small pictures, a sheet of its own in HEARTH_SHOTS.
/// <code>
/// build open|done
/// lay SHELF_ID x,z[,degrees]                      in build mode: stand a piece there, unpaid
/// perform NAME WHO OBJECT OFFER [n= ms= yaw= pitch= dist= from= up= wide=]
///                                                 WHO, stood by the piece (or from=METRES off it), takes that offer; filmed from the first step on
/// next WHO                                        in the next perform WHO comes after them: stood waiting a little way off, with the same offer on their list
/// during N given ...                             that, at the Nth picture of the next film (new clothes in the middle of it)
/// alone WHO,WHO...                                everybody else out on the lane, for good
/// strip NAME WHO [same]                           whatever WHO is at, filmed
/// attend KIND WHO,WHO...                          a happening of that kind on the Green, those stood round it
/// slow MS                                         from here on, every frame that takes longer is printed (0: no more)
/// shift WHO                                       at work, at their own workplace, now
/// </code>
/// yaw is off the line from the piece to where it is used from (degrees); 90 is a profile.
/// </summary>
public partial class PlayScript
{
    async Task<string?> Film(string step)
    {
        var words = step.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var set = words.Where((w) => w.Contains('=')).Select((w) => w.Split('=')).ToDictionary((w) => w[0], (w) => (float)Num(w[1]));
        var w = words.Where((x) => !x.Contains('=')).ToArray();
        float Of(string key, float usual) => set.GetValueOrDefault(key, usual);
        switch (w[0])
        {
            case "build":
                if (w[1] == "open") { _build.Open(); for (var i = 0; i < 600 && _build.Build is not { Active: true }; i++) await Frames(1); await Frames(20); }
                else { _build.Build.Done(); for (var i = 0; i < 600 && _build.Active; i++) await Frames(1); await Frames(60); }
                return _build.Build is { Active: true } == (w[1] == "open") ? null : "build mode did not follow";
            case "lay":
            {
                var at = w[2].Split(',').Select(Num).ToArray();
                return _build.Build is { Active: true } build ? build.Lay(w[1], new Vec2(at[0], at[1]), at.Length > 2 ? at[2] * Math.PI / 180 : 0) : "not in build mode";
            }
            // (Nobody else at the pieces, or coming to them.)
            case "alone":
                _alone = w[1].Split(',');
                // (Whoever comes later is drawn too, under a cap on figures: say it before a child is given.)
                if (_people.MaxFigures < 1000) _people.MaxFigures += _alone.Length;
                return await _session.Sim.Ask<string?>((world) => { Send(world); return null; });
            case "next": _after = w[1]; return null;
            case "during": _during = ((int)Num(w[1]), string.Join(' ', words[3..])); return null;
            case "slow": _slow = Num(w[1]); _slowAt = 0; return null;
            case "attend": return await _session.Sim.Ask<string?>((world) => Attend(world, w[1], w[2].Split(',')));
            case "shift": return await _session.Sim.Ask<string?>((world) => AtWork(world, w[1]));
            case "perform":
            {
                _filmed = w[2];
                Vector3 aim = default;
                float way = 0;
                var wrong = await _session.Sim.Ask<string?>((world) =>
                {
                    if (Named(world, w[2]) is not { } who) return "nobody of that name";
                    var piece = world.Objects.FirstOrDefault((o) => o.Id == w[3]) ?? world.Objects.LastOrDefault((o) => o.Id.StartsWith(w[3], StringComparison.Ordinal));
                    if (piece == null) return $"no such piece; there are {string.Join(" ", world.Objects.Where((o) => o.Id.StartsWith("raised", StringComparison.Ordinal)).Select((o) => o.Id))}";
                    _filmedAt = piece.Id;
                    if (_alone != null) Send(world);
                    Clear(world, who);
                    double dx = piece.UseX - piece.X, dz = piece.UseZ - piece.Z, len = Math.Max(1e-3, Math.Sqrt(dx * dx + dz * dz)), back = Of("from", 0);
                    (who.X, who.Z, who.Story) = (piece.UseX + dx / len * back, piece.UseZ + dz / len * back, piece.Story ?? 0);
                    way = (float)Math.Atan2(dx, dz);
                    aim = new Vector3((float)(piece.UseX * 0.6 + piece.X * 0.4), 0, (float)(piece.UseZ * 0.6 + piece.Z * 0.4));
                    return null;
                });
                if (wrong != null) return wrong;
                _people.FilmAct = w.Length > 5 ? string.Join(' ', w[5..]) : null;
                _people.FilmRoll = set.TryGetValue("roll", out var roll) ? roll : null;
                // (The picture first, the walls out of it, and then the doing: its beginning is what is looked at too.)
                // (Hands can only be on a thing that is drawn where the sim has it.)
                if (_people.Beds?.Drawn(w[3]) is { } drawn)
                {
                    var spot = drawn.GlobalPosition;
                    var stands = await _session.Sim.Ask((world) => world.Objects.FirstOrDefault((o) => o.Id == w[3]) is { } o ? new Vector2((float)o.X, (float)o.Z) : new Vector2(spot.X, spot.Z));
                    if (stands.DistanceTo(new Vector2(spot.X, spot.Z)) > 0.2f) GD.Print($"Script: {w[3]} is drawn at {spot.X:0.00},{spot.Z:0.00}, the sim has it at {stands.X:0.00},{stands.Y:0.00}");
                }
                else GD.Print($"Script: {w[3]} has no node of its own");
                _look(aim);
                _camera.Yaw = way + Mathf.DegToRad(Of("yaw", 75));
                Frame(Of);
                await Frames(30);
                // (Asked again if something else took them first: a film of nobody shows nothing.)
                for (var tries = 0; tries < 4; tries++)
                {
                    wrong = await _session.Sim.Ask<string?>((world) =>
                    {
                        var who = Named(world, w[2])!;
                        var piece = world.Objects.FirstOrDefault((o) => o.Id == w[3]) ?? world.Objects.Last((o) => o.Id.StartsWith(w[3], StringComparison.Ordinal));
                        foreach (var other in world.Agents.Where((a) => a != who && a.Action?.ObjectId == piece.Id).ToList()) Clear(world, other);
                        Clear(world, who);
                        (who.X, who.Z) = (piece.UseX + Math.Sin(way) * Of("from", 0), piece.UseZ + Math.Cos(way) * Of("from", 0));
                        // (The sim switches a lamp from anywhere, at once: here a hand goes to it.)
                        if (ObjectActions.OffersFor(piece).FirstOrDefault((o) => o.Id == w[4]) is { Light: not null } light)
                        {
                            Channels.Place(Channels.EnsureChannels(who), new Hearth.Core.Sim.Action { Type = "use", ObjectId = piece.Id, Verb = "work", Clip = "work", Remaining = 2, Stage = "enter", StageTime = 0, Label = light.Label });
                            Channels.Mirror(who);
                            _ = Switch(piece.Id, light);
                            return null;
                        }
                        var asked = Actions.QueueUse(world, who, piece.Id, w[4]);
                        return asked.Ok ? null : asked.Reason;
                    });
                    if (wrong != null) { await Frames(40); continue; }
                    string? now = null;
                    for (var i = 0; i < 90 + 120 * Of("from", 0) && now != "use" && (now != "go" || i < 30 || Of("from", 0) == 0); i++) { await Frames(1); now = await _session.Sim.Ask<string?>((world) => Named(world, w[2])?.Action?.Type); }
                    // (On the way to it is good enough, with a way to go.)
                    if (now == "use" || now == "go" && Of("from", 0) > 0) break;
                    wrong = $"they are at {now ?? "nothing"} instead";
                }
                if (wrong == null && _after is { } later)
                {
                    _after = null;
                    wrong = await _session.Sim.Ask<string?>((world) =>
                    {
                        if (Named(world, later) is not { } second || (world.Objects.FirstOrDefault((o) => o.Id == w[3]) ?? world.Objects.LastOrDefault((o) => o.Id.StartsWith(w[3], StringComparison.Ordinal))) is not { } piece) return "nobody to come after them";
                        Clear(world, second);
                        (second.X, second.Z, second.Story) = (piece.UseX + 1.1 * Math.Sin(way) + 0.7 * Math.Cos(way), piece.UseZ + 1.1 * Math.Cos(way) - 0.7 * Math.Sin(way), piece.Story ?? 0);
                        second.Yaw = way + Math.PI;
                        second.Queue = new List<QueuedUse> { ObjectActions.ToQueued(piece, ObjectActions.OffersFor(piece).First((o) => o.Id == w[4])) };
                        return null;
                    });
                }
                return wrong ?? await Strip(w[1], Of);
            }
            case "strip":
            {
                _filmed = w[2];
                if (_people.DrawnAt(w[2]) is not { } at) return "nobody of that name is drawn";
                _look(at);
                if (set.ContainsKey("yaw")) _camera.Yaw = (_people.Of(w[2])?.Rotation.Y ?? 0) + Mathf.DegToRad(set["yaw"]);
                Frame(Of);
                await Frames(20);
                return await Strip(w[1], Of);
            }
        }
        return "no such step";
    }

    void Frame(Func<string, float, float> of)
    {
        _camera.Pitch = of("pitch", 0.35f); _camera.TargetDistance = of("dist", 3.1f); _camera.Nearest = 1; _camera.SightMask = 0; _camera.Snap();
    }

    /// <summary>The middle of the picture, so many times and so far apart, side by side on one sheet.</summary>
    async Task<string?> Strip(string name, Func<string, float, float> of)
    {
        int count = (int)of("n", 16), every = (int)of("ms", 480), wide = (int)of("wide", 300), across = 8;
        var sheet = Image.CreateEmpty(across * wide, (count + across - 1) / across * wide, false, Image.Format.Rgb8);
        // (By the sim's own clock: on a busy machine it goes slower, and the pictures with it.)
        double next = 0, passed = 0;
        _filming = true;
        for (var i = 0; i < count;)
        {
            await Frames(1);
            if ((passed += GetProcessDeltaTime() * 1000 * (_session.Sim.Pace > 0 ? _session.Sim.Pace : 1)) < next) continue;
            next += every;
            if (_during is { } what && what.At <= i + 1) { _during = null; if (await Given(what.Given) is { } wrong) return wrong; }
            if (await _session.Sim.Ask((world) => Named(world, _filmed) is { } a ? (a.Id, $"{a.Action?.Type} {a.Action?.Clip} {a.Action?.Stage}, talks with {Channels.LiveTalk(a)?.PartnerId ?? "nobody"}") : ("", "")) is { Item1: not "" } now && _people.Of(now.Item1) is { } body)
                GD.Print($"Film: {name} {i + 1}: {now.Item2}; {body.Kind}, {body.Anim.Acts.Move}, {string.Join('+', body.Anim.Shots.Playing.Select((x) => x.Clip.Name))}; {(_filmedAt is { } piece ? _people.AtWork(piece) : "")}");
            var all = GetViewport().GetTexture().GetImage();
            all.Convert(Image.Format.Rgb8);
            int side = (int)(all.GetHeight() * of("crop", 0.86f));
            var part = all.GetRegion(new Rect2I((all.GetWidth() - side) / 2, (int)((all.GetHeight() - side) * of("up", 0.5f)), side, side));
            part.Resize(wide, wide, Image.Interpolation.Bilinear);
            sheet.BlitRect(part, new Rect2I(0, 0, wide, wide), new Vector2I(i % across * wide, i / across * wide));
            i++;
        }
        _filming = false;
        var folder = System.Environment.GetEnvironmentVariable("HEARTH_SHOTS") ?? ProjectSettings.GlobalizePath("user://");
        sheet.SaveJpg(System.IO.Path.Combine(folder, name + ".jpg"), 0.88f);
        return null;
    }

    static Agent? Named(World world, string who) => world.Agents.FirstOrDefault((a) => a.Id == who) ?? world.Agents.FirstOrDefault((a) => a.Name.StartsWith(who, StringComparison.OrdinalIgnoreCase));

    string[]? _alone;
    string? _after;
    (int At, string Given)? _during;
    string _filmed = "";
    /// <summary>The piece they were asked to use, by its full name.</summary>
    string? _filmedAt;

    /// <summary>The light itself, as the hand is at the switch.</summary>
    async Task Switch(string id, ObjectOffer offer)
    {
        await ToSignal(GetTree().CreateTimer(ObjectActions.ENTER_SECONDS["work"]), SceneTreeTimer.SignalName.Timeout);
        await _session.Sim.Ask((world) => ObjectActions.ApplyOffer(world.Objects.First((o) => o.Id == id), offer));
    }

    void Send(World world)
    {
        var n = 0;
        foreach (var other in world.Agents.Where((a) => !_alone!.Contains(a.Id) && !_alone!.Contains(a.Name.Split(' ')[0].ToLowerInvariant())))
        {
            Clear(world, other);
            (other.X, other.Z, other.Story) = (-34 + 1.5 * n++, 0, 0);
        }
    }

    static void Clear(World world, Agent who)
    {
        Actions.CancelAction(world, who);
        who.Queue = new List<QueuedUse>();
        who.Carried = null;
        who.ThinkAt = Life.Now(world) + 240;
        world.Society.Groups.RemoveAll((g) => g.MemberIds.Contains(who.Id));
    }

    static string? Attend(World world, string kind, string[] ids)
    {
        var all = ids.Select((id) => world.Agents.FirstOrDefault((a) => a.Id == id)).OfType<Agent>().ToList();
        foreach (var old in world.Town!.Events.Where((e) => e.HostId == all[0].Id)) old.State = "over";
        if (Happenings.HostGathering(world, all[0].Id, kind, kind, world.Clock.Day, Math.Floor(world.Clock.Minute), world.Clock.Minute + 120, "cinder-green", all.Skip(1).Select((a) => a.Id)) is not { } party) return "already hosting";
        Happenings.Advance(world);
        for (var i = 0; i < all.Count; i++)
        {
            var turn = i * 0.9 - 0.45 * (all.Count - 1);
            Clear(world, all[i]);
            (all[i].X, all[i].Z, all[i].Story) = (party.X + 1.7 * Math.Sin(turn), party.Z + 1.7 * Math.Cos(turn), 0);
            all[i].Yaw = turn + Math.PI;
            Channels.Place(Channels.EnsureChannels(all[i]), new Hearth.Core.Sim.Action { Type = "linger", EventId = party.Id, Remaining = 60, Label = party.Title });
            Channels.Mirror(all[i]);
            all[i].SocialCooldown = 240;
        }
        return null;
    }

    static string? AtWork(World world, string id)
    {
        if (world.Agents.FirstOrDefault((a) => a.Id == id) is not { } who || Jobs.JobFor(id) is not { } job || Workplaces.WorkSiteById(job.WorkplaceId) is not { } site) return "no job";
        Clear(world, who);
        (who.X, who.Z, who.Story) = (site.UseX, site.UseZ, 0);
        Shift.BeginShift(who, job.WorkplaceId, world);
        return null;
    }
}
