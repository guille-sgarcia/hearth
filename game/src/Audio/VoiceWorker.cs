using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace Hearth.Audio;

/// <summary>One synthesis request handed off from the main thread to <see cref="VoiceWorker"/>.</summary>
public readonly record struct VoiceJob(
    string AgentId,
    VoiceProfile Profile,
    UtterancePlan? Plan,
    VoiceReactionKind? Reaction,
    uint Seed,
    float X,
    float Y,
    float Z,
    float GainDb,
    bool IsReaction,
    bool IsBackchannel,
    bool IsVip,
    string? PartnerId,
    double ConversationStamp,
    float Priority,
    long Generation,
    long AgentVersion);

/// <summary>A completed background voice synthesis ready for instant main-thread playback.</summary>
public readonly record struct ReadyVoice(
    VoiceJob Job,
    SynthesizedVoice Voice);

/// <summary>
/// Single bounded background worker thread for <see cref="VoiceSynth"/>. Keeps all DSP off the render
/// thread so starting speech takes well under 0.5 ms on the main thread, reuses one
/// <see cref="VoiceSynth.Workspace"/> across all jobs, enforces a strict pending queue bound, and
/// supports instant global (<see cref="CancelAll"/> / <see cref="ResetWorld"/>), per-agent
/// (<see cref="CancelAgent"/> / <see cref="PruneAgent"/>) cancellation, and safe shutdown.
/// Godot-free so it is tested directly in <c>dotnet test</c>.
/// </summary>
public sealed class VoiceWorker : IDisposable
{
    public const int DefaultMaxPending = 6;

    readonly int _maxPending;
    readonly object _lock = new();
    readonly List<VoiceJob> _pending = new();
    readonly ConcurrentQueue<ReadyVoice> _ready = new();
    readonly Dictionary<string, long> _agentVersions = new();
    readonly HashSet<string> _inFlight = new();
    readonly AutoResetEvent _wake = new(false);
    readonly Thread _thread;
    readonly VoiceSynth.Workspace _workspace = new();
    long _generation = 1;
    volatile bool _disposed;

    public VoiceWorker(int maxPending = DefaultMaxPending)
    {
        _maxPending = Math.Max(1, maxPending);
        _thread = new Thread(Loop)
        {
            IsBackground = true,
            Priority = ThreadPriority.BelowNormal,
            Name = "Hearth voice synth",
        };
        _thread.Start();
    }

    public long Generation => Volatile.Read(ref _generation);

    public int PendingCount
    {
        get { lock (_lock) return _pending.Count + _inFlight.Count; }
    }

    /// <summary>Number of tracked per-agent version entries (tested to confirm no leak across loads/departures).</summary>
    public int TrackedAgentCount
    {
        get { lock (_lock) return _agentVersions.Count; }
    }

    public bool IsAgentBusy(string agentId)
    {
        lock (_lock)
        {
            if (_inFlight.Contains(agentId)) return true;
            for (int i = 0; i < _pending.Count; i++)
                if (_pending[i].AgentId == agentId) return true;
            return false;
        }
    }

    /// <summary>
    /// Enqueue a speech or reaction synthesis job without blocking. Deduplicates per agent and
    /// drops the lowest-priority queued item if the bounded queue is full.
    /// </summary>
    public bool TryEnqueue(
        string agentId,
        in VoiceProfile profile,
        UtterancePlan? plan,
        VoiceReactionKind? reaction,
        uint seed,
        float x, float y, float z,
        float gainDb,
        bool isReaction,
        bool isBackchannel,
        string? partnerId,
        float priority,
        bool isVip = false,
        double conversationStamp = -1)
    {
        if (_disposed) return false;
        lock (_lock)
        {
            if (_disposed) return false;
            for (int i = _pending.Count - 1; i >= 0; i--)
                if (_pending[i].AgentId == agentId) _pending.RemoveAt(i);

            if (_pending.Count >= _maxPending)
            {
                int worst = 0;
                for (int i = 1; i < _pending.Count; i++)
                    if (_pending[i].Priority < _pending[worst].Priority) worst = i;
                if (!isVip && _pending[worst].Priority >= priority) return false;
                if (isVip && _pending[worst].IsVip && _pending[worst].Priority >= priority) return false;
                _pending.RemoveAt(worst);
            }

            long ver = _agentVersions.TryGetValue(agentId, out var prev) ? prev + 1 : 1;
            _agentVersions[agentId] = ver;
            _pending.Add(new VoiceJob(
                agentId, profile, plan, reaction, seed,
                x, y, z, gainDb, isReaction, isBackchannel, isVip, partnerId, conversationStamp,
                priority, _generation, ver));
        }
        SignalWake();
        return true;
    }

    /// <summary>Cancel any pending or in-flight synthesis for <paramref name="agentId"/>.</summary>
    public void CancelAgent(string agentId)
    {
        lock (_lock)
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
                if (_pending[i].AgentId == agentId) _pending.RemoveAt(i);
            _agentVersions[agentId] = (_agentVersions.TryGetValue(agentId, out var prev) ? prev : 0) + 1;
        }
    }

    /// <summary>Cancel and remove a departed agent's entry so <c>_agentVersions</c> never leaks.</summary>
    public void PruneAgent(string agentId)
    {
        lock (_lock)
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
                if (_pending[i].AgentId == agentId) _pending.RemoveAt(i);
            _agentVersions.Remove(agentId);
        }
    }

    /// <summary>Cancel every pending, in-flight, and undrained completed job (pause, skip, fast pace).</summary>
    public void CancelAll()
    {
        lock (_lock)
        {
            _pending.Clear();
            Interlocked.Increment(ref _generation);
        }
        while (_ready.TryDequeue(out _)) { }
    }

    /// <summary>Full world reset (save load / new game): cancels all work and clears per-agent version state.</summary>
    public void ResetWorld()
    {
        lock (_lock)
        {
            _pending.Clear();
            _agentVersions.Clear();
            Interlocked.Increment(ref _generation);
        }
        while (_ready.TryDequeue(out _)) { }
    }

    /// <summary>Dequeue the next still-valid completed synthesis on the main thread (non-blocking).</summary>
    public bool TryDequeueReady(out ReadyVoice item)
    {
        while (_ready.TryDequeue(out var next))
        {
            if (IsJobValid(next.Job))
            {
                item = next;
                return true;
            }
        }
        item = default;
        return false;
    }

    bool IsJobValid(in VoiceJob job)
    {
        if (_disposed || job.Generation != Volatile.Read(ref _generation)) return false;
        lock (_lock)
        {
            return _agentVersions.TryGetValue(job.AgentId, out var ver) && ver == job.AgentVersion;
        }
    }

    void SignalWake()
    {
        try { _wake.Set(); }
        catch (ObjectDisposedException) { }
    }

    void Loop()
    {
        while (!_disposed)
        {
            VoiceJob job;
            bool hasJob = false;
            lock (_lock)
            {
                if (_pending.Count > 0)
                {
                    int best = 0;
                    for (int i = 1; i < _pending.Count; i++)
                        if (_pending[i].Priority > _pending[best].Priority) best = i;
                    job = _pending[best];
                    _pending.RemoveAt(best);
                    _inFlight.Add(job.AgentId);
                    hasJob = true;
                }
                else
                {
                    job = default;
                }
            }

            if (!hasJob)
            {
                try { _wake.WaitOne(25); }
                catch (ObjectDisposedException) { break; }
                continue;
            }

            try
            {
                if (IsJobValid(job))
                {
                    Func<bool> cancelled = () => !IsJobValid(job);
                    SynthesizedVoice synth = job.Plan != null
                        ? VoiceSynth.Speak(job.Profile, job.Plan, VoiceSynth.DefaultSampleRate, _workspace, cancelled, emitBytesOnly: true)
                        : VoiceSynth.Reaction(job.Profile, job.Reaction ?? VoiceReactionKind.Sigh, job.Seed, VoiceSynth.DefaultSampleRate, _workspace, cancelled, emitBytesOnly: true);

                    if (synth.DurationSec > 0f && IsJobValid(job))
                        _ready.Enqueue(new ReadyVoice(job, synth));
                }
            }
            catch
            {
                // Background audio synthesis must never crash the host process.
            }
            finally
            {
                lock (_lock) _inFlight.Remove(job.AgentId);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ResetWorld();
        SignalWake();
        // Only dispose _wake once the background thread has cleanly exited (never race WaitOne on timeout).
        bool joined = !_thread.IsAlive || _thread.Join(2000);
        if (joined) _wake.Dispose();
    }
}
