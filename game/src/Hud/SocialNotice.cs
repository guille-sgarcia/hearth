using Godot;
using Hearth.Core.Sim;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>Keep the same buttons (and keyboard focus) between simulation captures.</summary>
internal sealed class SocialNotice
{
    readonly GameHud hud;
    readonly VBoxContainer body = Column(8);
    public PanelContainer Root { get; } = Make<PanelContainer>("MenuPanel", "SocialNotice");
    QuestionView? question;
    MeetingReminder? reminder;
    string? work;

    public SocialNotice(GameHud hud)
    {
        this.hud = hud;
        Root.Visible = false;
        Root.AddChild(body);
    }

    public void Paint(HudState state)
    {
        if (state.Question == question && state.Reminder == reminder && state.WorkReminder == work) return;
        (question, reminder) = (state.Question, state.Reminder);
        work = state.WorkReminder;
        Clear(body);
        Root.Visible = question != null || reminder != null || work != null;
        if (question is { } q)
        {
            body.AddChild(Text("BodyLabel", q.Line, wrap: true));
            var answers = Row(8);
            answers.AddChild(Button("MenuPill", "Yes", () => hud.Post(new HudCommand.SocialReply(q.Until, true))));
            answers.AddChild(Button("MenuPill", "No", () => hud.Post(new HudCommand.SocialReply(q.Until, false))));
            body.AddChild(answers);
        }
        if (work != null) body.AddChild(Text("BodyLabel", work, wrap: true));
        if (reminder is { } r)
        {
            body.AddChild(Text("BodyLabel", r.Line, wrap: true));
            body.AddChild(Button("MenuPill", "Go to it", () => hud.Post(new HudCommand.GoToMeeting(r.EventId))));
        }
    }

    public void Layout(Vector2 size)
    {
        if (!Root.Visible) return;
        Root.Size = new Vector2(Mathf.Min(370, size.X - 32), 0);
        Root.Position = new((size.X - Root.Size.X) / 2, 92);
    }
}
