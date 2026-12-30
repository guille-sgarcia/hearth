import sys,re
S="game/core/Sim/"
M={
"roundcorner":[(S+"Actions.Progress.cs","RoundCorner(world, agent, action, target)) return;","false && RoundCorner(world, agent, action, target)) return;")],
"busyapproach":[(S+"Actions.Progress.cs","JsMath.Hypot(other.X - agent.X, other.Z - agent.Z) < Bodies.BodyClearance(agent.Appearance, other.Appearance) + 0.2);\n            if (blocked != null)","JsMath.Hypot(other.X - agent.X, other.Z - agent.Z) < Bodies.BodyClearance(agent.Appearance, other.Appearance) + 0.2);\n            if (blocked != null && agent.X > 1e9)")],
"sinkwall":[(S+"BuildLife.cs","if (sink && model.Walls.Any","if (sink && model.Walls.Count > 99999 && model.Walls.Any")],
"sinkspace":[(S+"Town/Furnish.cs","if (!sink) return true;","if (!sink || model.Walls.Count < 99999) return true;")],
"passonlane":[(S+"Actions.Progress.cs","action.Stuck > .3 && PassOnLane","action.Stuck > 1e9 && PassOnLane")],
"pullup":[(S+"Actions.Progress.cs","if (distance <= 1.75 && Bodies","if (distance <= -1 && Bodies")],
"wait":[(S+"Actions.Intents.cs","        if (world.Clock.Minute < job.Start)\n        {\n            Take(","        if (world.Clock.Minute < job.Start - 1e9)\n        {\n            Take("),(S+"Actions.Intents.cs","else if (world.Clock.Minute < job.End) Shift","else if (world.Clock.Minute < job.End) Shift")],
"noteorder":[(S+"Actions.Intents.cs","if (late < 0 || late >= elapsed) return;","if (late < 1e9 || late >= elapsed) return;")],
"kitchen":[(S+"Decisions.cs","motives.Hunger < 26 && !options","motives.Hunger < -1 && !options")],
"errands":[(S+"Decisions.cs","            picked = ErrandsFirst(world, agent, motives, options, picked);\n","")],
"reminderfoot":[(S+"Commute.cs","var walk = Plan(world, agent, job, onFoot: true);","var walk = Plan(world, agent, job, onFoot: false);")],
"lead20":[(S+"Commute.cs","var lead = Math.Max(COMMUTE_LEAD_MINUTES, 5 * Math.Ceiling((minutes + (onFoot ? 10 : 18)) / 5));","var lead = COMMUTE_LEAD_MINUTES;")],
"afterwork":[(S+"Decisions.cs","var afterWork = Rhythm.On(world) &&","var afterWork = world.Clock.Day < 0 && Rhythm.On(world) &&")],
"leavein":[(S+"Decisions.cs","if (leaveIn > 0 && intent.Type is not","if (leaveIn > 1e9 && intent.Type is not")],
"stepaside":[(S+"Actions.Progress.cs","if (Rhythm.On(world) && JsMath.Hypot(x - blocker.X","if (blocker.X > 1e9 && JsMath.Hypot(x - blocker.X"),(S+"Actions.Progress.cs","if (Rhythm.On(world) && JsMath.Hypot(cx - blocker.X","if (blocker.X > 1e9 && JsMath.Hypot(cx - blocker.X")],
"residentearly":[(S+"Actions.Intents.cs","minute < job.Start - 120 ||","minute < job.Start + 1e9 ||")],
"watch":[(S+"Actions.Progress.cs","if (onThis || walkingThere || Autonomy.PlayingSelf(agent) &&","if (onThis || walkingThere || agent.X > 1e9 && Autonomy.PlayingSelf(agent) &&")],
"headoutearly":[(S+"Live/Autonomy.cs","consider(12, new","consider(-999, new")],
"due":[(S+"Decisions.cs","dueAtWork = !(leaveIn > 0);","dueAtWork = true;")],
"capback":[(S+"Grid.cs","                (start, goal) = (goal, start);\n                backwards = true;\n                break;","                break;")],
# variants to bring the morning back
"v-oneway":[(S+"Decisions.cs","2 * WalkMinutes(world, agent, intent) + 15 > leaveIn) return;","(intent.Type == \"seek\" ? 1 : 2) * WalkMinutes(world, agent, intent) + 15 > leaveIn) return;")],
"v-morning":[(S+"Decisions.cs","if (afterWork) score += Weathers.IsSheltered(agent.X, agent.Z) ? 4 : 8;","if (afterWork) score += Weathers.IsSheltered(agent.X, agent.Z) ? 4 : 8;\n                else if (Rhythm.On(world) && !world.LifeOff && world.Clock.Minute < 660 && !Weathers.IsSheltered(other.X, other.Z)) score += 12;")],
}
M["v-both"]=M["v-oneway"]+M["v-morning"]
for f,a,b in M[sys.argv[1]]:
    s=open(f).read(); assert s.count(a)==1,(sys.argv[1],f,s.count(a),a); open(f,"w").write(s.replace(a,b))
