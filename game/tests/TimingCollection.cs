using Xunit;

namespace Hearth.Core.Tests;

/// <summary>
/// Tests that assert a wall-clock budget. xUnit runs other collections in parallel; on a
/// two-core CI runner the week-long sim tests then take the CPU and a budget fails for want
/// of a core, not because the code got slower. This collection runs on its own.
/// </summary>
[CollectionDefinition("Timing", DisableParallelization = true)]
public class TimingCollection { }
