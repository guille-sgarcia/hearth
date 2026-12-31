# Evening and rivalry checks

Compared `c8448b4f` with `036b91a1` (the same simulation as `819c42a7`). The two tests use `Worlds.CreateLane`, the original layout. I also ran both measurements with `Worlds.CreateFurnishedLane`, the new game layout. Each comparison uses seeds 601–620 on both sides. The two layouts reuse the same seeds; they are not 40 independent observations.

## Evening

For each seed, run the 300 minutes from 17:00 once without a trait and once per trait, as in `OneEveningChangesHowTheySpendTime`. Minutes moved are half the sum of the absolute differences between activity totals. Noise compares each control with the next control, wrapping at the end. Extra talk is the signed change in conversation minutes for gossip.

| Mean minutes | Original, next → looks | Furnished, next → looks |
| --- | ---: | ---: |
| Control noise | 67.15 → 76.75 | 50.70 → 47.65 |
| Jealous | 98.35 → 104.00 | 97.80 → 104.00 |
| Vain | 115.80 → 109.90 | 103.00 → 103.05 |
| Forgiving | 91.25 → 93.95 | 96.95 → 98.20 |
| Grudge-holder | 86.85 → 92.05 | 73.10 → 75.30 |
| Gossip | 76.70 → 82.25 | 78.95 → 71.20 |
| Gossip extra talk | +9.35 → +6.80 | +7.45 → +16.40 |

All five means exceed noise. The original six test seeds give **−1.2 minutes** of extra talk on looks. The fresh panel gives a paired change in extra talk of −2.55 ± 18.65 minutes on the original layout and +8.95 ± 10.12 furnished (approximate 95% intervals, paired t, 19 degrees of freedom). There is no consistent direction; the uncertainty is too large to claim equivalence.

**Proposal:** keep the paired comparisons, the `moved > noise` criterion and positive extra talk. Retain the six original seeds and add a larger panel fixed before the next run. Use all pairs of controls to estimate noise so it does not depend on seed ordering. Report the paired extra-talk interval alongside the mean.

## Three weeks

`RomanceFeudTests.Measure(seed, 21)` with every agent a resident. Counts are transitions across 20 lanes, not the number of active bonds at the end.

| Event | Original, next → looks | Furnished, next → looks |
| --- | ---: | ---: |
| Crushes | 59 → 59 | 57 → 68 |
| Flirting | 57 → 62 | 61 → 67 |
| Dating | 34 → 38 | 39 → 40 |
| Partners | 27 → 32 | 27 → 27 |
| Living together | 18 → 14 | 10 → 12 |
| Breakups | 1 → 1 | 3 → 4 |
| New rivalries | 7 → 8 | 6 → 6 |
| Enemies | 0 → 0 | 0 → 1 |
| Mended | 7 → 7 | 6 → 6 |

Seven original lanes and six furnished lanes had a rivalry on each revision. The rates were 0.35 → 0.40 and 0.30 → 0.30 per lane. Even the baseline falls below the test's implied target of 0.50 on both fresh panels. The original twelve test seeds produced **3 rivalries on looks**, below the required 6.

**Proposal:** test feud formation and repair with a controlled encounter, and measure the frequency separately over a larger predeclared panel. Report both the per-lane rate and the share of lanes with any rivalry, with uncertainty calculated by resampling matched lanes. Keep the existing limit pending a decision on whether 0.50 per lane is a gameplay requirement or a regression proxy. No balance rules or thresholds were changed for either result.
