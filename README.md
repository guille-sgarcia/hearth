# Glass panels · first look

[Game at 8fdd1cda](https://github.com/guille-sgarcia/hearth/commit/8fdd1cda05dcd24cf2872a511725488addcc97f4) · [Play script](https://github.com/guille-sgarcia/hearth/blob/8fdd1cda05dcd24cf2872a511725488addcc97f4/game/scripts/glass-panels.txt)

Full frames from a running game. The directory shows family before the social stage. Jonah’s two bars show how each person feels about the other. Change look opens his wardrobe.

The previous directory used `Life.PairLabel` (“Acquaintance”) without checking `Family.Relation` (“Brother”). Only the display priority changed. These captures use the shared glass at `fb82e1f0` unchanged.

Both runs passed all 163 steps. Two things to review:

- At 720p with the largest text, two goal choices fit before scrolling. A notice can still move left of the panel when there is no room above it (see noon Goals).
- First opens still exceeded the 8 ms frame target. The slowest frame was 33.3 ms during Mood at 1080p. HUD script time peaked at 5.7 ms across panel opens; the rest of the frame needs profiling.

## 1280 × 720

| View | Noon | Night | Largest text |
|---|---|---|---|
| People | [![noon-people](1280x720/noon-people.jpg)](1280x720/noon-people.jpg) | [![night-people](1280x720/night-people.jpg)](1280x720/night-people.jpg) | [![large-people](1280x720/large-people.jpg)](1280x720/large-people.jpg) |
| Jonah | [![noon-person](1280x720/noon-person.jpg)](1280x720/noon-person.jpg) | [![night-person](1280x720/night-person.jpg)](1280x720/night-person.jpg) | [![large-person](1280x720/large-person.jpg)](1280x720/large-person.jpg) |
| Mood | [![noon-mood](1280x720/noon-mood.jpg)](1280x720/noon-mood.jpg) | [![night-mood](1280x720/night-mood.jpg)](1280x720/night-mood.jpg) | [![large-mood](1280x720/large-mood.jpg)](1280x720/large-mood.jpg) |
| Needs | [![noon-needs](1280x720/noon-needs.jpg)](1280x720/noon-needs.jpg) | [![night-needs](1280x720/night-needs.jpg)](1280x720/night-needs.jpg) | [![large-needs](1280x720/large-needs.jpg)](1280x720/large-needs.jpg) |
| Goals | [![noon-goals](1280x720/noon-goals.jpg)](1280x720/noon-goals.jpg) | [![night-goals](1280x720/night-goals.jpg)](1280x720/night-goals.jpg) | [![large-goals](1280x720/large-goals.jpg)](1280x720/large-goals.jpg) |
| Change look | [![noon-outfits](1280x720/noon-outfits.jpg)](1280x720/noon-outfits.jpg) | — | — |

## 1920 × 1080

| View | Noon | Night | Largest text |
|---|---|---|---|
| People | [![noon-people](1920x1080/noon-people.jpg)](1920x1080/noon-people.jpg) | [![night-people](1920x1080/night-people.jpg)](1920x1080/night-people.jpg) | [![large-people](1920x1080/large-people.jpg)](1920x1080/large-people.jpg) |
| Jonah | [![noon-person](1920x1080/noon-person.jpg)](1920x1080/noon-person.jpg) | [![night-person](1920x1080/night-person.jpg)](1920x1080/night-person.jpg) | [![large-person](1920x1080/large-person.jpg)](1920x1080/large-person.jpg) |
| Mood | [![noon-mood](1920x1080/noon-mood.jpg)](1920x1080/noon-mood.jpg) | [![night-mood](1920x1080/night-mood.jpg)](1920x1080/night-mood.jpg) | [![large-mood](1920x1080/large-mood.jpg)](1920x1080/large-mood.jpg) |
| Needs | [![noon-needs](1920x1080/noon-needs.jpg)](1920x1080/noon-needs.jpg) | [![night-needs](1920x1080/night-needs.jpg)](1920x1080/night-needs.jpg) | [![large-needs](1920x1080/large-needs.jpg)](1920x1080/large-needs.jpg) |
| Goals | [![noon-goals](1920x1080/noon-goals.jpg)](1920x1080/noon-goals.jpg) | [![night-goals](1920x1080/night-goals.jpg)](1920x1080/night-goals.jpg) | [![large-goals](1920x1080/large-goals.jpg)](1920x1080/large-goals.jpg) |
| Change look | [![noon-outfits](1920x1080/noon-outfits.jpg)](1920x1080/noon-outfits.jpg) | — | — |
