using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Menu;
using Hearth.View;
using Control = Godot.Control;

namespace Hearth.Build;

public partial class BuildPreview
{
    bool _gateRunning;

    async void RunGateVerification()
    {
        if (_gateRunning) return;
        _gateRunning = true;
        int pass = 0, fail = 0;

        void Check(string name, bool ok, string detail = "")
        {
            if (ok) { pass++; GD.Print($"[gate] PASS {name}{(detail.Length > 0 ? $" ({detail})" : "")}"); }
            else { fail++; GD.Print($"[gate] FAIL {name}{(detail.Length > 0 ? $" ({detail})" : "")}"); }
        }

        async System.Threading.Tasks.Task Frames(int n = 3)
        {
            for (var i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        void MouseMove(Vector2 p)
        {
            Input.ParseInputEvent(new InputEventMouseMotion { Position = p, GlobalPosition = p });
            Input.FlushBufferedEvents();
        }
        void MouseClick(Vector2 p, bool press)
        {
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = press, Position = p, GlobalPosition = p });
            Input.FlushBufferedEvents();
        }
        void PressKey(Key key, bool shift = false)
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = key, Pressed = true, ShiftPressed = shift });
            Input.ParseInputEvent(new InputEventKey { Keycode = key, Pressed = false, ShiftPressed = shift });
            Input.FlushBufferedEvents();
        }

        try
        {
            // Open an empty plot (Alder) with generous marks in BOTH Economy and Agent purse so every drag/room/copy/roof/2-floor test runs on clean ground.
            BuildLife.PursePort(_world).Refund(500);
            var plot = HomePlots.Sites[0];
            var emptyPlot = new HouseholdModel
            {
                ResidencePlaceId = plot.Id,
                AdoptedStructureId = plot.Id,
            };
            _build.Enter(_world, GetNode<Camera3D>("PlayCamera"), GetNode<LaneView>("LaneView"), emptyPlot);
            await Frames(5);
            var cx = Math.Round((plot.MinX + plot.MaxX) / 2.0);
            var cz = Math.Round((plot.MinZ + plot.MaxZ) / 2.0);
            // Frame slightly south of the build area so all test points (cz-4 .. cz) sit cleanly in the upper viewport, well above BuildShelf.
            _build.Camera.Focus = new Vector3((float)cx, 1.2f, (float)cz + 2.5f);
            _build.Camera.Yaw = 0f;
            _build.Camera.Distance = 16f;
            _build.Camera.Pitch = 0.85f;
            _build.Camera.Snap();
            await Frames(3);

            // ---- A1: Fast room drag — price shown at release MUST equal price charged ----
            _build.Choose("room");
            await Frames(2);
            var p0 = _build.ScreenOf(new Vec2(cx - 2, cz - 3));
            var p1 = _build.ScreenOf(new Vec2(cx, cz - 1));
            var p2 = _build.ScreenOf(new Vec2(cx + 1, cz));
            var purseBefore = _build.Money;
            MouseMove(p0);
            MouseClick(p0, true);
            await Frames(1);
            MouseMove(p1);
            MouseMove(p2);
            await Frames(1);
            var shownBeforeRelease = _build.Slip?.Cost ?? double.NaN;
            MouseClick(p2, false);
            await Frames(2);
            var charged = purseBefore - _build.Money;
            Check("A1_fast_drag_price_matches_charge",
                charged > 0 && !double.IsNaN(shownBeforeRelease) && Math.Abs(charged - shownBeforeRelease) <= 0.01,
                $"shown={shownBeforeRelease:0.#}, charged={charged:0.#}");

            // A1a2: Fast release at a LARGER rectangle without a preceding MouseMotion MUST NOT overcharge:
            // it must show the updated price first and wait for a confirming click.
            _build.Undo();
            await Frames(2);
            _build.Choose("room");
            await Frames(2);
            var q0 = _build.ScreenOf(new Vec2(cx - 3, cz - 4));
            var qSmall = _build.ScreenOf(new Vec2(cx - 1, cz - 2));
            var qBig = _build.ScreenOf(new Vec2(cx + 1, cz));
            var purseBeforeJump = _build.Money;
            MouseMove(q0);
            MouseClick(q0, true);
            await Frames(1);
            MouseMove(qSmall);
            await Frames(1);
            var smallQuote = _build.Slip?.Cost ?? double.NaN;
            // Release directly at qBig without moving there first!
            MouseClick(qBig, false);
            await Frames(2);
            var chargedOnJump = purseBeforeJump - _build.Money;
            var updatedQuote = _build.Slip?.Cost ?? double.NaN;
            Check("A1_fast_jump_refuses_overcharge_and_updates_slip",
                chargedOnJump <= 0.01 && updatedQuote > smallQuote,
                $"small={smallQuote:0.#}, updated={updatedQuote:0.#}, chargedOnJump={chargedOnJump:0.#}");
            // Second click at qBig confirms and charges exactly updatedQuote.
            MouseClick(qBig, true);
            MouseClick(qBig, false);
            await Frames(2);
            var chargedOnConfirm = purseBeforeJump - _build.Money;
            Check("A1_confirm_click_charges_exact_updated_quote",
                Math.Abs(chargedOnConfirm - updatedQuote) <= 0.01 && chargedOnConfirm > 0,
                $"updated={updatedQuote:0.#}, charged={chargedOnConfirm:0.#}");

            // A1b: Undo while lamp slip is active refreshes Slip.Have immediately.
            // Place a lamp first so Undo changes the purse while keeping the room!
            var lampCell = new Vec2(cx - 1.5, cz - 2.0);
            _build.Choose("lamp");
            await Frames(2);
            MouseMove(_build.ScreenOf(lampCell));
            await Frames(8);
            MouseClick(_build.ScreenOf(lampCell), true);
            MouseClick(_build.ScreenOf(lampCell), false);
            await Frames(2);
            var lampCell2 = new Vec2(cx - 0.5, cz - 2.0);
            MouseMove(_build.ScreenOf(lampCell2));
            await Frames(8);
            var haveBeforeUndo = _build.Slip?.Have ?? -1;
            _build.Undo();
            await Frames(2);
            var haveAfterUndo = _build.Slip?.Have ?? -1;
            Check("A1_undo_refreshes_active_slip",
                haveAfterUndo > haveBeforeUndo && Math.Abs(haveAfterUndo - _build.Money) < 0.01,
                $"before={haveBeforeUndo:0}, after={haveAfterUndo:0}, money={_build.Money:0}");
            // Restore the room if Undo removed it so A2, A4, B6, B7, B9, and A5 run on a real roofed room.
            if (_build.Session.Model.Walls.Count == 0) _build.Redo();
            _build.ClearHand();
            await Frames(2);

            // ---- A2: Delete never removes an object on another floor or at an invisible cursor ----
            var derivedRooms = Rooms.DeriveRooms(_build.Session.Model, 0);
            lampCell = derivedRooms.Count > 0 ? Edit.Snap(Geom.Centroid(derivedRooms[0].Polygon)) : lampCell;
            var lampCard = Cards.Find("lamp-plain") ?? Cards.Find("bed-plain")!;
            var placedLamp = Validate.TryAddFurniture(_build.Session.Model, new FurniturePiece
            {
                Id = "gate-lamp-0", Kind = lampCard.Kind!, Catalog = lampCard.Catalog, Position = lampCell, Rotation = 0,
                Footprint = lampCard.Footprint ?? new Footprint(0.4, 0.4), Story = 0, Paid = lampCard.Price,
            });
            Check("A2_setup_placed_lamp", placedLamp.Ok, placedLamp.Ok ? $"{lampCard.Id}@{lampCell.X:0.#},{lampCell.Z:0.#}" : string.Join(";", (placedLamp.Issues ?? new()).Select((i) => i.Message)));
            if (placedLamp.Ok) { _build.Session.Replace(placedLamp.Value); _build.Household.Sync(placedLamp.Value); }
            _build.SetLevel(0);
            await Frames(2);
            var lampScreen = _build.ScreenOf(lampCell);
            MouseMove(lampScreen);
            MouseClick(lampScreen, true);
            MouseClick(lampScreen, false);
            await Frames(2);
            // Switch upstairs and press Delete: downstairs lamp MUST survive!
            _build.SetLevel(1);
            await Frames(2);
            PressKey(Key.Delete);
            await Frames(2);
            Check("A2_delete_does_not_remove_other_floor", _build.Session.Model.Furniture.Any((f) => f.Id == "gate-lamp-0"));
            _build.SetLevel(0);
            await Frames(2);

            // Stale cursor + mouse elsewhere + Delete must NOT delete at cursor.
            PressKey(Key.Right);
            await Frames(1);
            var emptyScreen = _build.ScreenOf(new Vec2(cx + 3, cz + 3));
            MouseMove(emptyScreen);
            await Frames(1);
            var countBeforeDel = _build.Session.Model.Furniture.Count;
            PressKey(Key.Delete);
            await Frames(2);
            Check("A2_delete_does_not_use_stale_cursor_in_mouse_mode", _build.Session.Model.Furniture.Count == countBeforeDel);

            // ---- A3: Every category tab reachable by centre-click at 100%, 115%, 130% text ----
            foreach (var scale in new[] { 1.0, 1.15, 1.3 })
            {
                Prefs.Now.TextSize = scale;
                Prefs.Save();
                await Frames(4);
                var allHit = true;
                var failedCat = "";
                foreach (var (id, label, _) in Cards.Categories)
                {
                    var node = _build.Hud.FindChild(label, true, false) as Control;
                    if (node == null || !node.IsVisibleInTree()) { allHit = false; failedCat = $"{label}(missing)"; break; }
                    var rect = node.GetGlobalRect();
                    var center = (rect.Position + rect.Size / 2) * _build.Hud.Scale;
                    MouseMove(center);
                    MouseClick(center, true);
                    MouseClick(center, false);
                    await Frames(2);
                    if (_build.Category != id) { allHit = false; failedCat = $"{label}->got:{_build.Category}"; break; }
                }
                Check($"A3_all_11_categories_clickable_{scale:0.00}", allHit, failedCat);
            }
            Prefs.Now.TextSize = 1.0;
            Prefs.Save();
            await Frames(3);

            // ---- A4: Moving an existing piece with walls up cuts roof ----
            _build.SetWalls("up");
            _build.ChooseHand("move");
            await Frames(2);
            var grabScreen = _build.ScreenOf(lampCell);
            MouseMove(grabScreen);
            MouseClick(grabScreen, true);
            await Frames(2);
            var roofsHiddenWhileMoving = true;
            var roofCount = 0;
            foreach (var child in _build.Household.GetChildren())
                if (child is Node3D n && n.HasMeta("hearth_build") && n.GetMeta("hearth_build").AsString() == "roof")
                {
                    roofCount++;
                    if (n.Visible) roofsHiddenWhileMoving = false;
                }
            MouseClick(grabScreen, false);
            await Frames(2);
            Check("A4_move_with_walls_up_cuts_roof", roofCount > 0 && roofsHiddenWhileMoving, $"roofs={roofCount}");
            _build.SetWalls("cut");
            await Frames(2);

            // ---- B6: One planner — copy room, foundation, terrain, outside-lot, opening replacement ----
            _build.Choose("copy");
            await Frames(2);
            var copyPt = _build.ScreenOf(lampCell);
            MouseMove(copyPt);
            await Frames(3);
            var copyRoomHit = Edit.RoomAt(_build.Session.Model, lampCell, 0);
            var copyRes = copyRoomHit != null ? Revise.TryCopyRoom(_build.Session.Model, copyRoomHit.Id) : null;
            var allR = Rooms.DeriveRooms(_build.Session.Model, 0);
            Check("B6_copy_room_shows_quote", _build.Slip != null && _build.Slip.Cost > 0,
                $"cost={_build.Slip?.Cost ?? -1:0} tool={_build.Tool?.Id} hand={_build.Hand} room={copyRoomHit?.Id ?? "null"} copyOk={copyRes?.Ok} copyTotal={(copyRes?.Ok == true ? BuildQuote.Of(_build.Session.Model, copyRes.Value).Total : -1):0}");

            _build.Choose("foundation");
            await Frames(2);
            MouseMove(_build.ScreenOf(lampCell));
            await Frames(3);
            Check("B6_foundation_shows_quote", _build.Slip != null && Math.Abs(_build.Slip.Cost) > 0, $"cost={_build.Slip?.Cost ?? 0:0}");

            _build.Choose("terrain");
            await Frames(2);
            MouseMove(_build.ScreenOf(lampCell));
            await Frames(3);
            Check("B6_terrain_shows_quote", _build.Slip != null && _build.Slip.Cost > 0, $"cost={_build.Slip?.Cost ?? 0:0}");

            // Opening replacement: add Porch window on the north wall (clearly visible from south-looking camera), hover with Garden window -> Fits == true and Cost == 0!
            var northWall = _build.Session.Model.Walls.Where((w) => Stories.StoryOf(w.Story) == 0).OrderBy((w) => (w.A.Z + w.B.Z) / 2).First();
            var midWall = new Vec2((northWall.A.X + northWall.B.X) / 2, (northWall.A.Z + northWall.B.Z) / 2);
            var porchWin = Joinery.Card("window-porch").Make("gate-win-1", northWall.Id, Geom.Dist(northWall.A, northWall.B) / 2);
            var addedWin = Validate.TryAddOpening(_build.Session.Model, porchWin);
            if (addedWin.Ok) { _build.Session.Replace(addedWin.Value); _build.Household.Sync(addedWin.Value); }
            _build.Choose("window-garden");
            await Frames(2);
            var winScreen = _build.ScreenOf(midWall, 1.3);
            if (_build.Hud.PointerOnShelf(winScreen))
            {
                _build.Camera.Focus = new Vector3((float)midWall.X, 1.2f, (float)midWall.Z);
                _build.Camera.Snap();
                await Frames(2);
                winScreen = _build.ScreenOf(midWall, 1.3);
            }
            MouseMove(winScreen);
            await Frames(3);
            var winRay = _build.RayAt(winScreen);
            var winHit = winRay is { } wr ? Edit.HitWall(_build.Session.Model, wr, 0) : null;
            Check("B6_window_replacement_preview_fits_for_zero",
                _build.Slip != null && _build.Slip.Fits && Math.Abs(_build.Slip.Cost) < 0.01,
                $"fits={_build.Slip?.Fits}, cost={_build.Slip?.Cost ?? -1:0}, tool={_build.Tool?.Id}, addedWin={addedWin.Ok}, hit={winHit?.WallId}@{winHit?.Along:0.##}, win={winScreen.X:0},{winScreen.Y:0}, lastMouse={_build.LastMouse.X:0},{_build.LastMouse.Y:0}");

            _build.Choose("lamp");
            await Frames(2);
            MouseMove(_build.ScreenOf(new Vec2(cx + 25, cz + 25)));
            await Frames(6);
            Check("B6_outside_lot_preview_refuses", _build.Slip == null || !_build.Slip.Fits, _build.Slip?.Line ?? "offscreen");
            _build.ClearHand();
            await Frames(2);

            // ---- B7: DimTag never overlaps BuildSlip, Toasts never overlap Checklist ----
            _build.Choose("loveseat");
            await Frames(2);
            MouseMove(_build.ScreenOf(lampCell));
            await Frames(8);
            var slipCtrl = _build.Hud.FindChild("BuildSlip", true, false) as Control;
            var dimCtrl = _build.Hud.FindChild("DimTag", true, false) as Control;
            var noDimOverlap = slipCtrl == null || dimCtrl == null || !slipCtrl.Visible || !dimCtrl.Visible
                || !slipCtrl.GetGlobalRect().Intersects(dimCtrl.GetGlobalRect());
            Check("B7_dim_tag_clear_of_slip", noDimOverlap);

            _build.Toast("Editing Alder House");
            await Frames(2);
            var toastsCtrl = _build.Hud.FindChild("BuildToasts", true, false) as Control;
            var checklistCtrl = _build.Hud.FindChild("HomeChecklist", true, false) as Control;
            var noToastChecklistOverlap = toastsCtrl == null || checklistCtrl == null || !checklistCtrl.Visible
                || !toastsCtrl.GetGlobalRect().Intersects(checklistCtrl.GetGlobalRect());
            Check("B7_toasts_clear_of_checklist", noToastChecklistOverlap);
            _build.ClearHand();
            await Frames(2);

            // ---- B9: Tab switches 3 regions, arrows don't pan camera, second Escape closes exit confirm ----
            _build.SetRegion(BuildMode.BuildRegion.World);
            await Frames(2);
            var camBefore = _build.Camera.Focus;
            PressKey(Key.Right);
            PressKey(Key.Up);
            await Frames(3);
            Check("B9_arrows_do_not_pan_camera", _build.Camera.Focus.DistanceTo(camBefore) < 0.01f, $"delta={_build.Camera.Focus.DistanceTo(camBefore):0.###}");

            PressKey(Key.Tab);
            await Frames(2);
            var r1 = _build.Region;
            PressKey(Key.Tab);
            await Frames(2);
            var r2 = _build.Region;
            PressKey(Key.Tab);
            await Frames(2);
            var r3 = _build.Region;
            Check("B9_tab_cycles_three_regions", r1 == BuildMode.BuildRegion.Shelf && r2 == BuildMode.BuildRegion.Tools && r3 == BuildMode.BuildRegion.World, $"{r1}->{r2}->{r3}");

            PressKey(Key.Escape);
            await Frames(2);
            var openedConfirm = _build.Hud.ConfirmOpen;
            PressKey(Key.Escape);
            await Frames(2);
            var closedConfirm = !_build.Hud.ConfirmOpen;
            Check("B9_second_escape_closes_confirm", openedConfirm && closedConfirm, $"open={openedConfirm}, closed={closedConfirm}");

            // ---- B10: the slip names R only for what it does to the thing held ----
            _build.Choose("bed");
            var turned = _build.TurnHint;
            _build.Choose("terrain");
            var shaped = _build.TurnHint;
            _build.Choose("path");
            var straight = _build.TurnHint;
            _build.ClearHand();
            await Frames(2);
            Check("B10_hint_names_turning_only_where_it_turns", turned.Contains("turn") && shaped.Length > 0 && !shaped.Contains("turn") && straight == "", $"bed '{turned}', ground '{shaped}', path '{straight}'");

            // ---- A5: 80-piece house roof-edit timing (14 REAL alternating hip/gable commits verified by form flip + revision) ----
            var big = Model.CloneModel(_build.Session.Model);
            for (var i = 0; i < 80; i++)
            {
                var x = cx - 2.6 + (i % 10) * 0.35;
                var z = cz - 3.6 + (i / 10) * 0.35;
                big.Furniture.Add(new FurniturePiece
                {
                    Id = $"bench-lamp-{i}", Kind = lampCard.Kind!, Catalog = lampCard.Catalog, Position = new Vec2(x, z), Rotation = 0,
                    Footprint = new Footprint(0.3, 0.3), Story = 0, Paid = 0,
                });
            }
            _build.Session.Replace(big);
            _build.Household.Sync(big);
            await Frames(3);
            // Warm first toggle so shader/kit cache is primed, then time 14 alternating hip/gable commits.
            _build.ToggleRoofForm();
            await Frames(2);
            var roofMs = new List<double>();
            var flips = 0;
            for (var i = 0; i < 14; i++)
            {
                var prevForm = _build.Session.Model.Roofs.FirstOrDefault()?.Form ?? "";
                var sw = System.Diagnostics.Stopwatch.StartNew();
                _build.ToggleRoofForm();
                sw.Stop();
                var nextForm = _build.Session.Model.Roofs.FirstOrDefault()?.Form ?? "";
                if (nextForm != prevForm) flips++;
                roofMs.Add(sw.Elapsed.TotalMilliseconds);
                await Frames(1);
            }
            roofMs.Sort();
            var med = roofMs[roofMs.Count / 2];
            var p95 = roofMs[Math.Min(roofMs.Count - 1, (int)Math.Floor(roofMs.Count * 0.95))];
            var worst = roofMs[^1];
            Check("A5_80_piece_roof_edits_under_50ms", flips == 14 && worst < 50.0, $"flips={flips}/14 median={med:0.00}ms p95={p95:0.00}ms worst={worst:0.00}ms");
        }
        catch (Exception ex)
        {
            fail++;
            GD.Print($"[gate] FAIL exception: {ex}");
        }

        GD.Print($"[gate] SUMMARY: {pass} passed, {fail} failed");
        WayOut.Quit(GetTree(), fail > 0 ? 1 : 0);
        var pid = OS.GetProcessId();
        _ = System.Threading.Tasks.Task.Delay(10000).ContinueWith(_ => OS.Kill(pid));
    }
}
