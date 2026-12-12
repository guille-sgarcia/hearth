using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hearth.Core.Creator;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;
using static Hearth.Core.Creator.Fakes;

namespace Hearth.Core.Tests.Creator;

/// <summary>test/creator-labels.test.ts.</summary>
public class CreatorLabelsTests
{
    /// <summary>Words that belong to another game's creator. None of them may reach a player.</summary>
    static readonly Regex[] DENY =
    {
        new(@"\bSims?\b"), new(@"\bCAS\b"), new(@"\bCreate[- ]a[- ]Sim\b", RegexOptions.IgnoreCase), new("\\bPlumbob", RegexOptions.IgnoreCase),
        new("\\bSimoleon", RegexOptions.IgnoreCase), new(@"\bMaxis\b", RegexOptions.IgnoreCase), new(@"\bTownies?\b", RegexOptions.IgnoreCase),
        new(@"\bGallery\b", RegexOptions.IgnoreCase), new("\\bLlama", RegexOptions.IgnoreCase), new(@"\bSul ?Sul\b", RegexOptions.IgnoreCase),
        new(@"\bSimlish\b", RegexOptions.IgnoreCase), new(@"\bWillow ?Creek\b", RegexOptions.IgnoreCase), new(@"\bNewcrest\b", RegexOptions.IgnoreCase),
        new(@"\bCAS[- ]?Full ?Edit", RegexOptions.IgnoreCase),
    };

    static Regex? Offending(string s) => DENY.FirstOrDefault((re) => re.IsMatch(s));

    /// <summary>Every string inside a value (delegates are skipped).</summary>
    internal static List<string> Strings(object? v, List<string>? output = null, HashSet<object>? seen = null)
    {
        output ??= new List<string>();
        seen ??= new HashSet<object>(ReferenceEqualityComparer.Instance);
        switch (v)
        {
            case null: break;
            case string s: output.Add(s); break;
            case Delegate: break;
            case IDictionary dict:
                if (!seen.Add(v)) break;
                foreach (DictionaryEntry e in dict) { Strings(e.Key, output, seen); Strings(e.Value, output, seen); }
                break;
            case IEnumerable list:
                if (!seen.Add(v)) break;
                foreach (var x in list) Strings(x, output, seen);
                break;
            default:
            {
                var t = v.GetType();
                if (t.IsPrimitive || t.IsEnum || v is decimal) break;
                if (!seen.Add(v)) break;
                foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (p.GetIndexParameters().Length > 0 || p.Name == "EqualityContract") continue;
                    Strings(p.GetValue(v), output, seen);
                }
                foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance)) Strings(f.GetValue(v), output, seen);
                break;
            }
        }
        return output;
    }

    [Fact]
    public void EveryUiLabelIsNonEmptyAndFreeOfBorrowedNames()
    {
        var labels = CreatorLabels.AllLabels();
        Assert.True(labels.Count > 150, $"{labels.Count} labels");
        foreach (var l in labels)
        {
            Assert.True(l.Trim().Length > 0, "empty label");
            Assert.True(Offending(l) == null, l);
        }
    }

    [Fact]
    public void FixtureItemsAndPresetsUseOriginalNames()
    {
        foreach (var item in HarnessFixture.FIXTURE_CATALOGUE.Items) Assert.True(Offending(item.Label) == null, item.Label);
        foreach (var s in Strings(HarnessFixture.FIXTURE_PRESETS)) Assert.True(Offending(s) == null, s);
    }

    [Fact]
    public void EveryDrawerTheViewmodelBuildsStaysClean()
    {
        var s = new FakeSession(new[] { FakeMember(), FakeMember("Ben", "Marsh", "masculine") });
        var ctx = Vm.Ctx(s.Draft().Members, dev: true);
        var flags = SessionFlags.Of(s);
        var checkedCount = 0;
        foreach (var zone in Zones.ZONES)
        {
            foreach (var tab in CreatorVM.TABS[zone])
            {
                var draft = s.Draft() with { View = s.Draft().View with { Zone = zone, Tab = tab.Id } };
                var vm = CreatorVM.BuildVM(draft, flags, UiState.Initial(), ctx);
                foreach (var str in Strings(vm)) Assert.True(Offending(str) == null, $"{zone}/{tab.Id}: {str}");
                checkedCount++;
            }
        }
        Assert.True(checkedCount > 20);
    }

    [Fact]
    public void TheCreatorsSourceTextHasNoBorrowedNames()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "core", "Creator"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var folders = new[] { Path.Combine(dir!.FullName, "core", "Creator"), Path.Combine(dir.FullName, "src", "Creator") }.Where(Directory.Exists).ToList();
        var files = folders.SelectMany((d) => Directory.GetFiles(d)).Where((f) => f.EndsWith(".cs") || f.EndsWith(".tscn")).ToList();
        Assert.NotEmpty(files);
        foreach (var f in files)
        {
            // (The code's own namespace, Hearth.Core.Sim, is not a word a player sees.)
            var text = Regex.Replace(File.ReadAllText(f), @"\bSim\.|\.Sim\b", "");
            foreach (var re in DENY) Assert.False(re.IsMatch(text), $"{Path.GetFileName(f)} matches {re}");
        }
    }
}

/// <summary>
/// test/creator-review-fixes.test.ts: padlocks in a whole shuffle, per-member undoable outfit marks,
/// saved styles and "Apply to", the Eyes tab's parts, the pump's dropped request, plainLook's memo,
/// the library cache and an atomic Done.
/// </summary>
public class CreatorReviewFixesTests
{
    static readonly Wearing AT = new() { Occasion = "everyday", Outfit = "everyday-1" };
    static Catalogue CAT => LookData.CATALOGUE;
    static VMContext Ctx(ISession s) => Vm.Ctx(s.Draft().Members, cat: CAT);
    static Member Cur(ISession s) => s.Draft().Members[(int)s.Draft().View.Member];
    static Outfit Worn(ISession s) => LookProject.OutfitOf(Cur(s).Look, new Wearing { Occasion = s.Draft().View.Occasion, Outfit = s.Draft().View.Outfit });
    static string J<TV>(TV v) => JsJson.Stringify(v);

    /// <summary>The TS run: ops first, then the view.</summary>
    static void Run(ISession s, VmAction a)
    {
        foreach (var op in a.Ops ?? Array.Empty<Op>()) s.Dispatch(op);
        if (a.View != null) s.Dispatch(new Op.ViewOp(a.View));
    }

    static CreatorSession Ash() => new(CreatorDraft.MembersOf(Worlds.CreateWorld(1), "ash"));

    [Fact]
    public void ALockedCurrentOutfitSurvivesAShuffleOfEveryOutfit()
    {
        var whole = new HashSet<string>(LookRandom.RANDOM_PARTS.Where((p) => p != "currentOutfit"));
        for (var seed = 1; seed <= 12; seed++)
        {
            var b = LookRandom.RandomLook(CAT, new RngStream(seed).Next);
            var after = LookRandom.Randomize(b, whole, AT, CAT, new RngStream(seed + 50).Next, true, new HashSet<string> { "currentOutfit" });
            Assert.Equal(J(b.Outfits["everyday"][0]), J(after.Outfits["everyday"][0]));
            // (the other outfits are still shuffled)
            Assert.NotSame(b.Outfits["formal"][0].Wear, after.Outfits["formal"][0].Wear);
        }
    }

    [Fact]
    public void ReRollingTheCurrentOutfitKeepsLockedAccessories()
    {
        var changed = 0;
        for (var seed = 1; seed <= 12; seed++)
        {
            var b = LookRandom.RandomLook(CAT, new RngStream(seed).Next);
            var after = LookRandom.Randomize(b, new HashSet<string> { "currentOutfit" }, AT, CAT, new RngStream(seed + 9).Next, true, new HashSet<string> { "accessories" });
            Assert.Equal(J(b.Outfits["everyday"][0].Acc), J(after.Outfits["everyday"][0].Acc));
            if (J(after.Outfits["everyday"][0].Wear) != J(b.Outfits["everyday"][0].Wear)) changed++;
        }
        Assert.True(changed > 0);
    }

    [Fact]
    public void TheShuffleButtonPassesTheClothesPadlockToTheSession()
    {
        var s = Ash();
        s.Dispatch(new Op.ViewOp(new ViewPatch { Zone = "clothes", Tab = "top" }));
        var ui = UiState.Initial() with { Locks = new[] { "currentOutfit" } };
        var before = J(Worn(s));
        var formal = J(Cur(s).Look.Outfits["formal"]);
        Run(s, Vm.Of(s, ui, Ctx(s)).Shuffle.Run(77));
        Assert.Equal(before, J(Worn(s)));
        Assert.NotEqual(formal, J(Cur(s).Look.Outfits["formal"]));
    }

    [Fact]
    public void OutfitMarksAreKeptPerMember()
    {
        var s = Ash();
        Assert.Equal("Mira", Cur(s).First);
        s.Dispatch(new Op.Edit(new LookEdit.OutfitRename("formal", "formal-1", "Gala")));
        Assert.Contains("occasion:formal", s.Touched());
        s.Dispatch(new Op.ViewOp(new ViewPatch { Member = 1 }));
        Assert.Equal("Jonah", Cur(s).First);
        Assert.DoesNotContain("occasion:formal", s.Touched());
        var formal = J(Cur(s).Look.Outfits["formal"]);
        s.Dispatch(new Op.Edit(new LookEdit.Frame("feminine", s.Touched())));
        Assert.NotEqual(formal, J(Cur(s).Look.Outfits["formal"]));
    }

    [Fact]
    public void OutfitMarksArePartOfUndo()
    {
        var s = Ash();
        s.Dispatch(new Op.Edit(new LookEdit.OutfitRename("party", "party-1", "Out")));
        Assert.Contains("occasion:party", s.Touched());
        s.Undo();
        Assert.DoesNotContain("occasion:party", s.Touched());
        s.Redo();
        Assert.Contains("occasion:party", s.Touched());
        // ...and the world never sees them.
        Assert.All(s.Commit(), (m) => Assert.Null(m.Touched));
    }

    static LookV2 AshLook() => CreatorDraft.MembersOf(Worlds.CreateWorld(1), "ash")[0].Look;

    [Fact]
    public void ASavedStyleRespectsApplyTo()
    {
        var l = AshLook();
        var style = new SavedLook { Kind = "styled", Id = "s", Name = "S", Styled = LookLibrary.StyledFrom(l, new Wearing { Occasion = "party", Outfit = "party-1" }) };
        var at = AT;
        var here = CreatorVM.ApplySavedAction(style, l, at, where: "here");
        var st = Assert.IsType<LookEdit.Styled>(Vm.EditOf(here.Ops![0]));
        Assert.Equal(J(at), J(st.Where));
        // The style's party outfit goes on the outfit on show.
        Assert.Equal(new[] { "everyday" }, st.Value.Outfits.Keys);
        Assert.False(string.IsNullOrEmpty(here.Toast));
        var all = CreatorVM.ApplySavedAction(style, l, at, where: "all");
        Assert.Null(Assert.IsType<LookEdit.Styled>(Vm.EditOf(all.Ops![0])).Where);
        Assert.Equal("party", all.View?.Occasion);
    }

    [Fact]
    public void ASavedOutfitForAnotherOccasionIsSelectedAndRefusedWhenThatOccasionIsFull()
    {
        var l = AshLook();
        var saved = new SavedLook { Kind = "outfit", Id = "o", Name = "O", Occasion = "party", Outfit = new OutfitPart() };
        var ok = CreatorVM.ApplySavedAction(saved, l, AT);
        Assert.Equal("party", ok.SelectNew);
        Assert.Single(ok.Ops!);
        var full = JsJson.CloneExact(l);
        full.Outfits["party"] = Enumerable.Range(0, LookSlots.MAX_OUTFITS).Select((i) =>
        {
            var o = JsJson.CloneExact(l.Outfits["party"][0]);
            o.Id = $"party-{i + 1}";
            return o;
        }).ToList();
        var no = CreatorVM.ApplySavedAction(saved, full, AT);
        Assert.Null(no.Ops);
        Assert.Contains("Going out", no.Toast);
    }

    sealed class CountingStore : ILibraryStore
    {
        public string? Text;
        public int Reads;
        public string? Read() { Reads++; return Text; }
        public void Write(string text) => Text = text;
    }

    [Fact]
    public void TheLibraryIsReadOnceUntilItIsWritten()
    {
        var store = new CountingStore();
        LookLibrary.SaveToLibrary(store, SavedLook.Person("A", AshLook()), DateTimeOffset.FromUnixTimeMilliseconds(0));
        store.Reads = 0;
        var a = CreatorLibrary.Entries(store, CAT);
        var b = CreatorLibrary.Entries(store, CAT);
        Assert.Same(a, b);
        Assert.Equal(1, store.Reads);
        CreatorLibrary.Forget(store);
        Assert.Single(CreatorLibrary.Entries(store, CAT));
        Assert.Equal(2, store.Reads);
    }

    [Fact]
    public void TheEyesTabCoversEyeShapeAndColourOtherTabsKeepTheirOnePart()
    {
        Assert.Equal(new[] { "eyeShape", "eyes" }, CreatorVM.PartsFor("face", "eyes"));
        Assert.Equal(new[] { CreatorVM.PartFor("face", "nose")! }, CreatorVM.PartsFor("face", "nose"));
        Assert.Equal(new[] { "currentOutfit" }, CreatorVM.PartsFor("clothes", "top"));
        Assert.Empty(CreatorVM.PartsFor("looks", "library"));
    }

    [Fact]
    public void TheEyesTabsDicePadlockAndResetActOnBoth()
    {
        var s = Ash();
        s.Dispatch(new Op.ViewOp(new ViewPatch { Zone = "face", Tab = "eyes" }));
        var c = Ctx(s);
        var ui = UiState.Initial();
        var dice = Vm.Of(s, ui, c).Drawer.Shuffle!(5);
        Assert.Equal(new[] { "eyeShape", "eyes" }, Assert.IsType<Op.Randomize>(dice.Ops![0]).Parts);
        var before = JsJson.CloneExact(Cur(s).Look.Person);
        Run(s, dice);
        var after = Cur(s).Look.Person;
        Assert.Contains(LookRandom.EYE_SHAPE_KEYS, (k) => after.Shape[k] != before.Shape[k]);
        // Only the eyes: the nose and jaw stay.
        foreach (var k in ShapeKeys.FACE_KEYS) if (!LookRandom.EYE_SHAPE_KEYS.Contains(k)) Assert.Equal(before.Shape[k], after.Shape[k]);
        // Reset puts both back.
        var vm = Vm.Of(s, ui, c);
        Assert.True(vm.Drawer.CanReset);
        Run(s, vm.Drawer.Reset!);
        Assert.Equal(J(before.Shape), J(Cur(s).Look.Person.Shape));
        Assert.Equal(J(before.Eyes), J(Cur(s).Look.Person.Eyes));
        // The padlock locks both, and a whole shuffle then keeps the eyes while the face changes.
        ui = ui.With(Vm.Of(s, ui, c).Drawer.ToggleLock!.Ui);
        Assert.Contains("eyeShape", ui.Locks);
        Assert.Contains("eyes", ui.Locks);
        Assert.True(Vm.Of(s, ui, c).Drawer.Locked);
        Run(s, Vm.Of(s, ui, c).Shuffle.Run(99));
        var whole = Cur(s).Look.Person;
        foreach (var k in LookRandom.EYE_SHAPE_KEYS) Assert.Equal(before.Shape[k], whole.Shape[k]);
        Assert.Equal(J(before.Eyes), J(whole.Eyes));
        Assert.Contains(ShapeKeys.FACE_KEYS, (k) => !LookRandom.EYE_SHAPE_KEYS.Contains(k) && whole.Shape[k] != before.Shape[k]);
        // Unlocking takes both off.
        ui = ui.With(Vm.Of(s, ui, c).Drawer.ToggleLock!.Ui);
        Assert.DoesNotContain(ui.Locks, (p) => p == "eyes" || p == "eyeShape");
    }

    [Fact]
    public void AWaitingRequestTheFinishedBuildAlreadyCoversCanBeDroppedFromReady()
    {
        var built = new List<string>();
        IEnumerator<BuildStep<string>> Build(string look)
        {
            built.Add(look);
            yield return BuildStep<string>.Step("s");
            yield return BuildStep<string>.Finish(look);
        }
        Pump<string, string>? pump = null;
        pump = new Pump<string, string>(Build, (_, _) => pump!.Drop("b"), () => 1000);
        pump.Request("a");
        pump.Request("b");
        Assert.Equal(("a", "b"), pump.Queue());
        while (pump.Step()) { }
        Assert.Equal(new[] { "a" }, built);
        // drop(only) leaves any other waiting look alone
        pump.Request("c");
        pump.Request("d");
        Assert.False(pump.Drop("x"));
        Assert.Equal("d", pump.Queue().Waiting);
    }

    [Fact]
    public void PlainLookIsMadeOncePerFrameAndValidationHandsOutCopies()
    {
        var a = LookMigrate.PlainLook("feminine", CAT);
        Assert.Same(a, LookMigrate.PlainLook("feminine", CAT));
        Assert.NotSame(a, LookMigrate.PlainLook("masculine", CAT));
        var v = LookValidate.ValidateLook(null, CAT).Value;
        Assert.Equal(J(a), J(v));
        v.Person.Shape["height"] = 0.1;
        Assert.NotEqual(0.1, a.Person.Shape["height"]);
        var w = LookValidate.ValidateLook(JsJson.Parse<LookV2>("{\"v\":2,\"person\":{\"frame\":\"feminine\"},\"outfits\":{}}"), CAT).Value;
        w.Outfits["everyday"][0].Wear["top"] = new Pick { Id = "x" };
        Assert.NotEqual("x", a.Outfits["everyday"][0].Wear.Get("top")?.Id);
    }

    [Fact]
    public void DoneWritesNothingWhenOneMemberCannotBeCommitted()
    {
        var world = Worlds.CreateWorld(1);
        var members = CreatorDraft.MembersOf(world, "ash");
        var mira = world.Agents.First((a) => a.Id == members[0].AgentId);
        var was = J(new object?[] { mira.Look, mira.Appearance, mira.Name });
        members[0].Look.Person.Shape["muscle"] = 0.93;
        members[0] = members[0] with { First = "Changed" };
        var broken = members[1] with { Look = new LookV2 { Outfits = new OrderedMap<List<Outfit>>() } };
        var agents = world.Agents.Count;
        Assert.ThrowsAny<Exception>(() => CreatorDraft.CommitMembers(world, "ash", new[] { members[0], broken, members[0] with { AgentId = null, First = "New" } }));
        Assert.Equal(was, J(new object?[] { mira.Look, mira.Appearance, mira.Name }));
        Assert.Equal(agents, world.Agents.Count);
    }
}
