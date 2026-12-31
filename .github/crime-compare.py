# Temporary, goes with the crime-measure workflow. "trim": the lane without this branch gets only the same letting-go
# when somebody leaves. "plain": this branch with the police branch's own pay grades and hiring put back as they were.
import re,sys
def sub(p,a,b,n=1):
    s=open(p,encoding='utf-8').read(); assert s.count(a)==n,(p,a,s.count(a)); open(p,'w',encoding='utf-8').write(s.replace(a,b))
S='game/core/Sim/'
LET='''    internal static void LetGo(World world)
    {
        if (world.Life is not { } state) return;
        var ids = new HashSet<string>(world.Agents.Select((agent) => agent.Id));
        var homes = new HashSet<string>(world.Households.Select((home) => home.Id));
        foreach (var bond in state.Bonds)
        {
            if (bond.Mover != null && !ids.Contains(bond.Mover)) bond.Mover = null;
            if (bond.LeftHome != null && !homes.Contains(bond.LeftHome)) bond.LeftHome = null;
        }
        WorksSave.Clean(world, state, ids, homes);
        HomePurse.Clean(state, homes);
        foreach (var renovation in state.Renovations ?? new()) renovation.Seen.RemoveAll((id) => !ids.Contains(id));
        if (state.Meals != null && state.Meals.RemoveAll((meal) => !homes.Contains(meal.HouseholdId)) > 0 && state.Meals.Count == 0) state.Meals = null;
    }

'''
def trim(note):
    sub(S+'Life/LifeSave.cs','    public static void CleanWorld(World world)\n',note+LET+'    public static void CleanWorld(World world)\n')
    a='other.Life?.Wants.RemoveAll((want) => want.Target == id);\n'
    sub(S+'Family/Passing.cs',a,a+'        LifeSave.LetGo(world);\n')
    a='            world.Life?.Tidy.Remove(from!.Id);\n'
    sub(S+'Life/Bonds.cs',a,a+'            LifeSave.LetGo(world);\n')
if sys.argv[1]=='trim': trim('')
if sys.argv[1]=='own': trim('''    /// <summary>
    /// Somebody has left the lane, or a home has emptied: what still names them is let go at once, by the same rules as
    /// loading, so a game that is loaded goes on exactly like the one that kept running.
    /// </summary>
''')
if sys.argv[1]=='plain':
    C=S+'Work/Careers.cs'
    sub(C,'(careerId == Police ? 0.035 : careerId is "clinic" or "stall-keeper" ? 0.045 : 0.07)','0.07')
    sub(C,', Rung("organiser", "Market organiser", 10), Rung("chair", "Market chair", 13)','')
    sub(C,', Rung("rounds-lead", "Rounds lead", 15), Rung("clinic-director", "Clinic director", 17)','')
    sub(S+'Life/Life.cs','if (newDay) PoliceDay.Recruit(world);','')
    sub(S+'Work/WorkExperience.cs','ExperienceNeeded(string career, double next) => career switch','ExperienceNeeded(string career, double next) => 0; static int Unused(string career, double next) => career switch')
    s=open(C,encoding='utf-8').read(); print('sites',s.count('Workplaces.AllSites'))
    i=s.index('Life.Hash(world, career.Id, "opening", week)'); j=s.rindex('Workplaces.AllSites',0,i)
    open(C,'w',encoding='utf-8').write(s[:j]+'Workplaces.WORK_SITES'+s[j+len('Workplaces.AllSites'):])
    sub(S+'Layout.cs','            .Concat(Station.Pieces.Select(p => p.Bounds))\n','')
    sub(S+'Layout.cs','            .Concat(Station.Pieces.Select(_ => (string?)null))\n','')
    sub(S+'Layout.cs','if (DistanceToAabb(x, z, Station.Chunk.Bounds) == 0) return Station.Chunk;','')
    sub(S+'Workplaces.cs','WORK_SITES.Append(Station.Site).ToArray()','WORK_SITES')
    sub(S+'StreetMap.cs','if (to.X > 68 &&','if (to.X > 1e9 &&')
    sub(S+'Actions.Progress.cs','if (x is > 76 and < 84 &&','if (x is > 1e9 and < 2e9 &&')
