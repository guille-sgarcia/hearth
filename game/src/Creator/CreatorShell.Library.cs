using System;
using System.Linq;
using Godot;
using Hearth.Core.Creator;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;
using Hearth.Hud;

namespace Hearth.Creator;

/// <summary>ui/library-panel.ts: saved people, outfits and styles. Save, use, add as a new person, copy as text, paste, delete.</summary>
public partial class CreatorShell
{
    (Member Member, Wearing At) Here()
    {
        var d = session.Draft();
        var m = d.Members[(int)Math.Min(d.View.Member, d.Members.Count - 1)];
        return (m, new Wearing { Occasion = d.View.Occasion, Outfit = d.View.Outfit });
    }

    /// <summary>Ask for a name and save the person, the current outfit or the style.</summary>
    void SaveFlow(string kind)
    {
        if (store == null) { Toast(CreatorText.LibNoStore); return; }
        var (m, at) = Here();
        var who = $"{m.First} {m.Family}".Trim();
        var outfit = LookProject.OutfitOf(m.Look, at);
        var occ = CreatorLabels.OCCASION_LABELS.TryGetValue(at.Occasion, out var ol) ? ol : at.Occasion;
        var label = kind == "person" ? CreatorText.LibSavePerson : kind == "outfit" ? CreatorText.LibSaveOutfit : CreatorText.LibSaveStyle;
        var suggestion = kind == "person" ? who : kind == "outfit" ? $"{occ}: {outfit.Name ?? who}" : $"{who}, style";
        Prompt(label, CreatorText.LibName, suggestion, CreatorText.Save, (name) =>
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            try
            {
                var entry = kind == "person" ? SavedLook.Person(name.Trim(), JsJson.CloneExact(m.Look), who)
                    : kind == "outfit" ? SavedLook.OfOutfit(name.Trim(), at.Occasion, OutfitPart.Of(outfit))
                    : SavedLook.OfStyled(name.Trim(), LookLibrary.StyledFrom(m.Look, at));
                LookLibrary.SaveToLibrary(store, entry, DateTimeOffset.Now);
                CreatorLibrary.Forget(store);
                Toast(CreatorText.LibSaved);
            }
            catch
            {
                Toast(CreatorText.LibUnavailable);
            }
            Run(VmAction.NONE);
        });
    }

    Control LibraryPanel()
    {
        var col = HudParts.Column(10);
        var kinds = HudParts.Row(2);
        foreach (var (k, label) in new[] { ("person", CreatorText.LibPeople), ("outfit", CreatorText.LibOutfits), ("styled", CreatorText.LibStyles) })
        {
            var id = k;
            kinds.AddChild(Btn("CrSeg", label, () => { libKind = id; if (lastVm != null) RenderDrawer(lastVm); }, $"lib:kind:{k}", null, libKind == k));
        }
        col.AddChild(Seg(kinds));
        if (store == null)
        {
            col.AddChild(HudParts.Text("CrNote", CreatorText.LibNoStore, true));
            return col;
        }
        var saveLabel = libKind == "person" ? CreatorText.LibSavePerson : libKind == "outfit" ? CreatorText.LibSaveOutfit : CreatorText.LibSaveStyle;
        var kind = libKind;
        col.AddChild(IconButton("CrPrimary", "save", saveLabel, () => SaveFlow(kind), null, $"lib:save:{libKind}"));

        if (libKind == "styled")
        {
            col.AddChild(Head(CreatorText.StyledApplyTo));
            var row = HudParts.Row(2);
            foreach (var (id, label) in new[] { ("all", CreatorText.StyledAll), ("here", CreatorText.StyledHere) })
            {
                var w = id;
                row.AddChild(Btn("CrSeg", label, () => Run(new VmAction { Ui = new UiPatch { StyledWhere = w } }), $"lib:where:{id}", null, ui.StyledWhere == id));
            }
            col.AddChild(Seg(row));
        }

        var (m, at) = Here();
        var entries = CreatorLibrary.Entries(store, cat).Where((e) => e.Kind == libKind).ToList();
        if (entries.Count == 0) col.AddChild(HudParts.Text("CrNote", CreatorText.LibEmpty));
        foreach (var e in entries)
        {
            var panel = new PanelContainer { ThemeTypeVariation = "CrRow" };
            var row = HudParts.Row(6);
            panel.AddChild(row);
            var icon = new TileIcon(null, Array.Empty<string>(), false);
            var framing = TilePictures.SavedFraming(e.Kind);
            icon.ShowsAs(TilePainter.On(framing) * 0.8f);
            if (TilePictures.LookWith(m.Look, at, cat, e) is { } wears)
                icon.Picture = Pictures.Get(wears, framing, (tex) => { if (IsInstanceValid(icon)) icon.Picture = tex; });
            row.AddChild(icon);
            var text = HudParts.Column(0);
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            text.AddChild(HudParts.Text("CrValue", e.Name));
            string when = "";
            if (DateTimeOffset.TryParse(e.SavedAt, out var t)) when = t.LocalDateTime.ToString("d", Neutral.Own);
            var sub = e.Kind == "outfit" && e.Occasion != null && CreatorLabels.OCCASION_LABELS.TryGetValue(e.Occasion, out var ol) ? ol : when;
            text.AddChild(HudParts.Text("CrSmall", sub));
            row.AddChild(text);
            var entry = e;
            row.AddChild(Btn("CrSoft", CreatorText.LibApply, () => Run(CreatorVM.ApplySavedAction(entry, m.Look, at, false, ui.StyledWhere)), $"lib:use:{e.Id}"));
            if (e.Kind == "person")
                row.AddChild(IconButton("CrIcon", "person", "", () => Run(CreatorVM.ApplySavedAction(entry, m.Look, at, true)), CreatorText.LibAddMember, $"lib:add:{e.Id}"));
            row.AddChild(IconButton("CrIcon", "copy", "", () =>
            {
                string exported;
                try { exported = LookLibrary.ExportLook(entry); }
                catch { Toast(CreatorText.LibUnavailable); return; }
                DisplayServer.ClipboardSet(exported);
                Toast(CreatorText.LibCopied);
            }, CreatorText.LibExport, $"lib:export:{e.Id}"));
            row.AddChild(IconButton("CrIcon", "trash", "", () => Confirm(CreatorText.Fmt(CreatorText.LibDeleteQ, entry.Name), CreatorText.LibDeleteBody, CreatorText.ConfirmDelete, true, () =>
            {
                try { LookLibrary.RemoveFromLibrary(store, entry.Id); }
                catch { Toast(CreatorText.LibUnavailable); }
                CreatorLibrary.Forget(store);
                Run(VmAction.NONE);
            }), CreatorText.LibDelete, $"lib:delete:{e.Id}"));
            col.AddChild(panel);
        }

        // Paste a look (import).
        col.AddChild(Head(CreatorText.LibImport));
        var area = new TextEdit { ThemeTypeVariation = "CrArea", PlaceholderText = CreatorText.LibImportHint, CustomMinimumSize = new Vector2(0, 64), WrapMode = TextEdit.LineWrappingMode.Boundary };
        area.SetMeta("fk", "lib:import");
        col.AddChild(area);
        var go = HudParts.Row(6);
        go.AddChild(Btn("CrSoft", CreatorText.LibImportGo, () => Import(area.Text), "lib:import:go"));
        col.AddChild(go);
        return col;
    }

    /// <summary>Add pasted text (hearth-look:…) to the library.</summary>
    public void Import(string text)
    {
        if (store == null) { Toast(CreatorText.LibNoStore); return; }
        var res = LookLibrary.ImportLook(text.Trim(), cat);
        if (res is LibraryError err) { Toast(err.Error); return; }
        try
        {
            LookLibrary.SaveToLibrary(store, (SavedLook)res, DateTimeOffset.Now);
            CreatorLibrary.Forget(store);
            Toast(CreatorText.LibSaved);
            Run(new VmAction { Ui = new UiPatch() });
        }
        catch
        {
            Toast(CreatorText.LibUnavailable);
        }
    }

    /// <summary>The library drawer, showing one kind (for previews).</summary>
    public void ShowLibrary(string kind = "person")
    {
        libKind = kind;
        if (lastVm != null) Run(lastVm.GoZone("looks") with { View = new ViewPatch { Zone = "looks", Tab = "library", Framing = "full" } });
    }
}

/// <summary>The library's one JSON text in a file (user://looks.json), the game's stand-in for localStorage.</summary>
public sealed class FileLibraryStore : ILibraryStore
{
    readonly string path;

    public FileLibraryStore(string path = "user://looks.json") => this.path = path;

    public string? Read()
    {
        if (!FileAccess.FileExists(path)) return null;
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        return f?.GetAsText();
    }

    public void Write(string text)
    {
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Write) ?? throw new InvalidOperationException($"cannot write {path}");
        f.StoreString(text);
    }
}
