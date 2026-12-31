# "Is this person locked in?"

One question, asked in one way: `Law.Kept(world, id)` (held for a hearing, or in jail; not on parole). It is asked at the gates everybody has to pass, so that no single place can forget it.

## The gates
| Gate | What it stops for somebody in a cell |
|---|---|
| `Simulate.MaybeDecide` through `Plots.Holds` | choosing anything to do |
| `Commute.Today` | setting out for work, being late for it, plans that depend on a shift |
| `Shift.BeginShift`, `Jobs.SettleRunningShifts` | a shift, and pay for one that runs by itself |
| `Happenings.HostGathering` | hosting anything, and being on any list of guests: parties, suppers, birthdays, weddings, dates, walks, farewells |
| `SocialStories.NeedsSpace` | being sought out, greeted, asked a question, introduced or confessed to |
| `SocialOffers.PerformSocial` | starting or joining a talk with somebody outside |
| `Careers.HasPoliceRank` | any police work, and being counted as an officer |
| `Family.GrownAt` | being the grown-up at home: children, sitters, guardians, arrests |
| `Jail.Taken` | on the way in: their own events are called off, they come off guest lists, meetings and visits fall through, the day's work is closed without a review, a baby is put down |

## Every place that picks somebody for something
| Place | Asks? |
|---|---|
| `Lodging.Work` (hired, retired), `Life.WorkStanding` (taken back after two days) | yes, itself |
| `Lodging.MoveOut` | yes, itself |
| `Lodging.Newcomer`, `Settle` | picks strangers, or whoever `MoveOut` gave it |
| `Happenings.FriendsOf`, `MaybeHost` | yes, itself |
| `LifeGoals.HostOne`, `Family` birthdays, `SocialStories` weddings and dates, `Appointments`, `Partnership`, `PlayerQuestions`, `RankChoices` fairs | through `HostGathering` |
| `Passing.Mourn` (who holds the farewell, who comes) | yes, itself, and through `HostGathering` |
| `Passing.HandOver` (who is played next) | somebody free first; somebody locked in only if there is nobody else |
| `Passing.Guardian`, `Care.Helper` | yes, itself |
| `Decisions` (seek company), `Actions.Town` (talk at an event), `Workday` (greetings), `Partnership.Confession`, `PlayerQuestions` | through `NeedsSpace` |
| `Chatter.Joining` | through `PerformSocial`; and nobody is within reach of a cell |
| `Wants` (whom to see, whom to get to know) | yes, itself |
| `Selling` (a neighbour's repair), `Upkeep`, `HomePurse.Treat` (who spends for a home) | yes, itself: somebody else of the household |
| `PoliceDay.Recruit`, `Board`, the officers | through `HasPoliceRank`; and nobody with a conviction or on parole is taken on |
| `PoliceRound.Contacts` | leaves them out of the calls; they can still be asked in the cell (`Detecting.Ask`) |
| `Aftermath.Minute` (who finds somebody) | yes, itself |
| `Aftermath.Hush` (who asks for marks, and who is paid) | yes, itself, on both sides |
| `Hearings.Call`, `Jail.Call` (visitors), `Scrapes.Could`, `Plots.Forbidden` | yes, itself |
| `Expect` (a child on the way) | yes, itself, in `Hindrance`, which asking and answering both go through; an open question is dropped by `Jail.Taken` |
| `Passing.TakeIn` (children who need a home) | yes: whoever is grown, of that home and locked in, is written down to have them back (`Custody.Children`), whoever sent the children away |
| `Passing.HandOver` (whom play goes on with) | yes: last of all; and never whoever did it while there is anybody else (`Crime.Unanswered`) |
| Moving in together, breaking up | the first needs a talk. A partner may leave somebody in jail; that moves the one who is free, or a cell-mate's address, never the person |
| Witnesses (`Sight.Sees`) | nothing: a cell has walls |
| Moods, grief, opinions, memories, gossip already heard, birthdays, ageing, dying | nothing: those go on in there too |
| Costs, purses, heads at the table, rooms, clothes, drawing, saving, walking round people | nothing: no choice of a person |
