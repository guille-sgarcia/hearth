using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Hearth.Anim;
using Hearth.Audio;
using Xunit;

namespace Hearth.Tests.Anim;

public class VoiceSynthTests
{
    [Fact]
    public void VoiceIdentityIsSteadyAndReflectsAgeFrameAndBuild()
    {
        var a1 = VoiceIdentity.For("ada", "adult", "feminine", height: 0.45, weight: 0.4, chest: 0.45);
        var a2 = VoiceIdentity.For("ada", "adult", "feminine", height: 0.45, weight: 0.4, chest: 0.45);
        Assert.Equal(a1, a2);

        var fem = VoiceIdentity.For("same", "adult", "feminine", height: 0.5, weight: 0.5);
        var masc = VoiceIdentity.For("same", "adult", "masculine", height: 0.5, weight: 0.5);
        Assert.True(fem.BaseF0 > masc.BaseF0 * 1.45f, $"Expected feminine F0 ({fem.BaseF0}) > 1.45x masculine ({masc.BaseF0})");
        Assert.True(fem.FormantScale > masc.FormantScale * 1.10f);

        var small = VoiceIdentity.For("build", "adult", "masculine", height: 0.1, weight: 0.2, chest: 0.2, shoulders: 0.2);
        var large = VoiceIdentity.For("build", "adult", "masculine", height: 0.9, weight: 0.8, chest: 0.8, shoulders: 0.8);
        Assert.True(large.BaseF0 < small.BaseF0);
        Assert.True(large.FormantScale < small.FormantScale);

        var infant = VoiceIdentity.For("kid", "infant", "feminine");
        var child = VoiceIdentity.For("kid", "child", "feminine");
        var young = VoiceIdentity.For("kid", "young", "feminine");
        var elder = VoiceIdentity.For("kid", "elder", "feminine");
        Assert.True(infant.BaseF0 > child.BaseF0 && child.BaseF0 > young.BaseF0);
        Assert.True(infant.FormantScale > child.FormantScale && child.FormantScale > young.FormantScale);
        Assert.True(elder.Rate < young.Rate);
        Assert.True(elder.Jitter > young.Jitter);
    }

    [Fact]
    public void VoiceIdentityKeyRefreshesWhenAgeFrameOrAnyBuildSliderChanges()
    {
        string baseKey = VoiceIdentity.KeyOf("adult", "feminine", 0.5, 0.4, 0.4, 0.5, 0.5);
        Assert.NotEqual(baseKey, VoiceIdentity.KeyOf("elder", "feminine", 0.5, 0.4, 0.4, 0.5, 0.5));
        Assert.NotEqual(baseKey, VoiceIdentity.KeyOf("adult", "masculine", 0.5, 0.4, 0.4, 0.5, 0.5));
        Assert.NotEqual(baseKey, VoiceIdentity.KeyOf("adult", "feminine", 0.8, 0.4, 0.4, 0.5, 0.5));
        Assert.NotEqual(baseKey, VoiceIdentity.KeyOf("adult", "feminine", 0.5, 0.7, 0.4, 0.5, 0.5));
        Assert.NotEqual(baseKey, VoiceIdentity.KeyOf("adult", "feminine", 0.5, 0.4, 0.8, 0.5, 0.5));
        Assert.NotEqual(baseKey, VoiceIdentity.KeyOf("adult", "feminine", 0.5, 0.4, 0.4, 0.8, 0.5));
        Assert.NotEqual(baseKey, VoiceIdentity.KeyOf("adult", "feminine", 0.5, 0.4, 0.4, 0.5, 0.8));
    }

    [Fact]
    public void VoiceRateScalesUtteranceDuration()
    {
        var baseVoice = VoiceIdentity.For("rate-test", "adult", "feminine", 0.5, 0.5);
        var slow = baseVoice with { Rate = 0.80f };
        var fast = baseVoice with { Rate = 1.20f };
        var plan = SpeechLanguage.Plan(ProsodyKind.Neutral, 333u);

        var aSlow = VoiceSynth.Speak(slow, plan);
        var aFast = VoiceSynth.Speak(fast, plan);

        float ratio = aSlow.DurationSec / aFast.DurationSec;
        Assert.InRange(ratio, 1.38f, 1.55f); // expected ~1.20 / 0.80 = 1.50 (with small fixed tail)
    }

    [Fact]
    public void HalvingPlanGainLowersOutputBySixDecibels()
    {
        var voice = VoiceIdentity.For("gain-test", "adult", "masculine", 0.5, 0.5);
        var fullPlan = SpeechLanguage.Plan(ProsodyKind.Neutral, 555u) with { GainMul = 1.0f };
        var halfPlan = fullPlan with { GainMul = 0.5f };

        var full = VoiceSynth.Speak(voice, fullPlan);
        var half = VoiceSynth.Speak(voice, halfPlan);

        static double RmsDb(short[] pcm)
        {
            double ms = pcm.Average(s => (s / 32768.0) * (s / 32768.0));
            return 10.0 * Math.Log10(Math.Max(ms, 1e-12));
        }

        double dropDb = RmsDb(full.Pcm16) - RmsDb(half.Pcm16);
        Assert.InRange(dropDb, 5.75, 6.25); // 20 * log10(2) = 6.02 dB
    }

    [Fact]
    public void ProsodyContoursMatchIntent()
    {
        var q = SpeechLanguage.Plan(ProsodyKind.Question, 101);
        var qLast = q.Syllables[^1];
        Assert.True(qLast.PitchEndMul > qLast.PitchStartMul * 1.25f, "Questions should rise strongly on the final syllable");

        var angry = SpeechLanguage.Plan(ProsodyKind.Angry, 101);
        var sad = SpeechLanguage.Plan(ProsodyKind.Sad, 101);
        Assert.True(angry.GainMul > sad.GainMul * 1.4f, "Anger should be louder than sadness");
        Assert.True(angry.RateMul > sad.RateMul * 1.3f, "Anger should be faster/shorter than sadness");
        Assert.True(angry.TotalDurationSec < sad.TotalDurationSec * 0.95f, "Angry utterances should be shorter than sad ones");

        var sadFirst = sad.Syllables[0];
        var sadLast = sad.Syllables[^1];
        Assert.True(sadLast.PitchEndMul < sadFirst.PitchStartMul * 0.82f, "Sadness should fall across the phrase");

        Assert.Equal(ProsodyKind.Angry, SpeechLanguage.ClassifyProsody("small_talk", "fight", "content", 0.5, "", true, 1));
        Assert.Equal(ProsodyKind.Sad, SpeechLanguage.ClassifyProsody("small_talk", "apology", "content", 0.5, "", true, 1));
        Assert.Equal(ProsodyKind.Tender, SpeechLanguage.ClassifyProsody("flirt", "chat", "content", 0.3, "", true, 1));
        Assert.Equal(ProsodyKind.Angry, SpeechLanguage.ClassifyProsody("joke", "chat", "content", 0.3, "offends", false, 1));
        Assert.Equal(ProsodyKind.Cheerful, SpeechLanguage.ClassifyProsody("joke", "chat", "content", 0.3, "lands", false, 1));
    }

    [Fact]
    public void SpeechSynthesisProducesCleanNonClippingAudioAndMouthEnvelope()
    {
        var voice = VoiceIdentity.For("jonah", "adult", "masculine", height: 0.65, weight: 0.55);
        var ws = new VoiceSynth.Workspace();
        foreach (var kind in Enum.GetValues<ProsodyKind>())
        {
            var plan = SpeechLanguage.Plan(kind, 42u + (uint)kind);
            var audio = VoiceSynth.Speak(voice, plan, workspace: ws);
            Assert.True(audio.Pcm16.Length > VoiceSynth.DefaultSampleRate / 4);
            Assert.True(audio.DurationSec > 0.25f);
            Assert.Equal(audio.Pcm16.Length * 2, audio.Bytes.Length);

            int peak = 0;
            double sumSq = 0;
            foreach (var s in audio.Pcm16)
            {
                int a = Math.Abs((int)s);
                if (a > peak) peak = a;
                double f = s / 32768.0;
                sumSq += f * f;
            }
            double rms = Math.Sqrt(sumSq / audio.Pcm16.Length);
            Assert.True(peak < 32600, $"{kind} clipped: peak={peak}");
            Assert.InRange(rms, 0.03, 0.45);

            Assert.True(audio.Loudness.Length >= 10);
            Assert.True(audio.Loudness.Max() > 0.7f);
            Assert.True(audio.Loudness.Min() < 0.35f);
        }
    }

    [Fact]
    public void AllTenVoiceReactionsSynthesizeCleanly()
    {
        var voice = VoiceIdentity.For("adele", "adult", "feminine", height: 0.45, weight: 0.45);
        var ws = new VoiceSynth.Workspace();
        foreach (var kind in Enum.GetValues<VoiceReactionKind>())
        {
            var audio = VoiceSynth.Reaction(voice, kind, 77u + (uint)kind, workspace: ws);
            Assert.True(audio.Pcm16.Length > VoiceSynth.DefaultSampleRate / 5, $"{kind} too short");
            int peak = audio.Pcm16.Max(s => Math.Abs((int)s));
            double rms = Math.Sqrt(audio.Pcm16.Average(s => (s / 32768.0) * (s / 32768.0)));
            Assert.True(peak < 32600, $"{kind} clipped: peak={peak}");
            Assert.True(rms > 0.025, $"{kind} silent: rms={rms}");
        }
    }

    [Fact]
    public void VoiceWorkerSynthesizesOffMainThreadUnderHalfMillisecond()
    {
        using var worker = new VoiceWorker(maxPending: 6);
        var v1 = VoiceIdentity.For("mira", "adult", "feminine");
        var v2 = VoiceIdentity.For("jonah", "adult", "masculine");
        var v3 = VoiceIdentity.For("tess", "young", "feminine");
        var p1 = SpeechLanguage.Plan(ProsodyKind.Question, 1001);
        var p2 = SpeechLanguage.Plan(ProsodyKind.Neutral, 1002);
        var p3 = SpeechLanguage.Plan(ProsodyKind.Cheerful, 1003);

        // Warm JIT on one job before timing steady-state main-thread enqueue + dequeue.
        worker.TryEnqueue("warm", v1, p1, null, 1, 0, 0, 0, -2, false, false, null, 1f);
        var warmDeadline = Stopwatch.StartNew();
        while (!worker.TryDequeueReady(out _) && warmDeadline.ElapsedMilliseconds < 2000) Thread.Sleep(1);

        // (The best of five rounds: the main thread is often sent away for a moment on a busy machine, but a hand-over that really waits for the voice does so every time.)
        double best = double.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            uint at = 11 + (uint)round * 10;
            var sw = Stopwatch.StartNew();
            bool taken = worker.TryEnqueue("mira", v1, p1, null, at, 0, 1.6f, 0, -2, false, false, "jonah", 3f)
                & worker.TryEnqueue("jonah", v2, p2, null, at + 1, 1, 1.6f, 0, -2, false, false, "mira", 2f)
                & worker.TryEnqueue("tess", v3, p3, null, at + 2, 2, 1.6f, 0, -2, false, false, null, 1f);
            sw.Stop();
            Assert.True(taken);
            double handoffMs = sw.Elapsed.TotalMilliseconds;

            var ready = new List<ReadyVoice>();
            var wait = Stopwatch.StartNew();
            while (ready.Count < 3 && wait.ElapsedMilliseconds < 3000)
            {
                var dsw = Stopwatch.StartNew();
                int had = ready.Count;
                while (worker.TryDequeueReady(out var item)) ready.Add(item);
                dsw.Stop();
                if (ready.Count > had) handoffMs += dsw.Elapsed.TotalMilliseconds;
                if (ready.Count < 3) Thread.Sleep(2);
            }

            Assert.Equal(3, ready.Count);
            foreach (var r in ready)
            {
                Assert.True(r.Voice.DurationSec > 0.5f);
                Assert.True(r.Voice.Bytes.Length > 10000);
                Assert.True(r.Voice.Loudness.Length > 10);
            }
            best = Math.Min(best, handoffMs / 3.0);
        }
        Assert.True(best < 0.5, $"Main-thread handoff took {best:F3} ms/phrase in the best of five rounds (target < 0.5 ms)");
    }

    [Fact]
    public void VoiceWorkerCancelsStaleJobsAndBoundsQueue()
    {
        using var worker = new VoiceWorker(maxPending: 3);
        var voice = VoiceIdentity.For("cancel", "adult", "masculine");
        var plan = SpeechLanguage.Plan(ProsodyKind.Sad, 9001);

        // Enqueue 10 jobs for distinct agents, then immediately CancelAll().
        for (int i = 0; i < 10; i++)
            worker.TryEnqueue($"a{i}", voice, plan, null, (uint)i, 0, 0, 0, -2, false, false, null, i);
        Assert.True(worker.PendingCount <= 4); // maxPending (3) + at most 1 currently in-flight

        worker.CancelAll();
        Thread.Sleep(40);
        Assert.False(worker.TryDequeueReady(out _));

        // Duplicate enqueue for same agent replaces previous queued job.
        worker.TryEnqueue("dup", voice, plan, null, 1, 0, 0, 0, -2, false, false, null, 1f);
        worker.TryEnqueue("dup", voice, plan, null, 2, 0, 0, 0, -2, false, false, null, 2f);
        worker.CancelAgent("dup");
        Thread.Sleep(40);
        Assert.False(worker.TryDequeueReady(out _));
    }

    [Fact]
    public void VoiceWorkerResetsAgentVersionsOnWorldChangeAndDisposesCleanlyMidSpeech()
    {
        var worker = new VoiceWorker(maxPending: 6);
        var voice = VoiceIdentity.For("reset", "adult", "feminine");
        var plan = SpeechLanguage.Plan(ProsodyKind.Sad, 7001);

        for (int i = 0; i < 6; i++)
            worker.TryEnqueue($"npc-{i}", voice, plan, null, (uint)i, 0, 0, 0, -2, false, false, null, i);
        Assert.True(worker.TrackedAgentCount >= 5);

        worker.PruneAgent("npc-0");
        Assert.True(worker.TrackedAgentCount < 6);

        // World change clears _agentVersions completely (zero leak across loads).
        worker.ResetWorld();
        Assert.Equal(0, worker.TrackedAgentCount);

        // Enqueue 3 phrases and immediately Dispose mid-synthesis: must exit cleanly with zero exceptions.
        for (int i = 0; i < 3; i++)
            worker.TryEnqueue($"quit-{i}", voice, plan, null, (uint)(100 + i), 0, 0, 0, -2, false, false, null, 2f);
        var sw = Stopwatch.StartNew();
        worker.Dispose();
        sw.Stop();
        Assert.True(sw.ElapsedMilliseconds < 2000, $"Worker shutdown took {sw.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void BabbleFollowsDrivenAudioLoudness()
    {
        var b = new Babble(11);
        b.Drive(0.95f, round: 0.8f, wide: 0.0f);
        Assert.True(b.HasDrive);
        (float Jaw, float Round, float Wide) open = default;
        for (int i = 0; i < 8; i++)
        {
            b.Drive(0.95f, round: 0.8f, wide: 0.0f);
            open = b.Step(1 / 60f);
        }
        Assert.True(open.Jaw > 0.55f, $"Expected open jaw when loud, got {open.Jaw}");
        Assert.True(open.Round > 0.55f, $"Expected rounded lips, got {open.Round}");

        (float Jaw, float Round, float Wide) quiet = open;
        for (int i = 0; i < 12; i++)
        {
            b.Drive(0.0f, round: 0.0f, wide: 0.0f);
            quiet = b.Step(1 / 60f);
        }
        Assert.True(quiet.Jaw < 0.08f, $"Expected closed jaw when quiet, got {quiet.Jaw}");
        Assert.True(b.Pausing);
    }

    [Fact]
    public void SynthesizedVowelsDifferentiateF1AndF2Spectrum()
    {
        var voice = VoiceIdentity.For("ref", "adult", "masculine", height: 0.5, weight: 0.5);
        var vi = VoiceSynth.Vowel(voice, "i", 0.5f);
        var vu = VoiceSynth.Vowel(voice, "u", 0.5f);
        var va = VoiceSynth.Vowel(voice, "a", 0.5f);

        double BandEnergy(SynthesizedVoice v, double loHz, double hiHz)
        {
            int n = 1024;
            int off = Math.Max(0, (v.Pcm16.Length - n) / 2);
            double energy = 0;
            int kLo = Math.Max(1, (int)(loHz * n / v.SampleRate));
            int kHi = Math.Min(n / 2 - 1, (int)(hiHz * n / v.SampleRate));
            for (int k = kLo; k <= kHi; k++)
            {
                double re = 0, im = 0;
                double w = 2 * Math.PI * k / n;
                for (int i = 0; i < n; i++)
                {
                    double win = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1));
                    double x = (v.Pcm16[off + i] / 32768.0) * win;
                    re += x * Math.Cos(w * i);
                    im -= x * Math.Sin(w * i);
                }
                energy += re * re + im * im;
            }
            return energy;
        }

        double ratioI = BandEnergy(vi, 1900, 2700) / (BandEnergy(vi, 200, 1200) + 1e-9);
        double ratioU = BandEnergy(vu, 1900, 2700) / (BandEnergy(vu, 200, 1200) + 1e-9);
        Assert.True(ratioI > ratioU * 3.0, $"Expected /i/ F2 ratio ({ratioI:F3}) >> /u/ ({ratioU:F3})");

        double ratioA = BandEnergy(va, 650, 1500) / (BandEnergy(va, 150, 500) + 1e-9);
        double ratioUa = BandEnergy(vu, 650, 1500) / (BandEnergy(vu, 150, 500) + 1e-9);
        Assert.True(ratioA > ratioUa * 2.0, $"Expected /a/ mid-band ratio ({ratioA:F3}) >> /u/ ({ratioUa:F3})");
    }

    [Fact]
    public void RuntimeVoiceShowcaseProducesCleanWavsUnderFiveMegabytes()
    {
        var ws = new VoiceSynth.Workspace();
        int sr = VoiceSynth.DefaultSampleRate;

        // 1. Two-person ~15s conversation across multiple emotions (Mira fem adult <-> Jonah masc adult)
        var mira = VoiceIdentity.For("mira", "adult", "feminine", height: 0.48, weight: 0.42, chest: 0.50);
        var jonah = VoiceIdentity.For("jonah", "adult", "masculine", height: 0.68, weight: 0.58, chest: 0.62);
        var convParts = new List<short[]>();
        void AddClip(SynthesizedVoice v, float gapSec, float gain = 1f)
        {
            var scaled = new short[v.Pcm16.Length];
            for (int i = 0; i < v.Pcm16.Length; i++)
                scaled[i] = (short)Math.Clamp((int)MathF.Round(v.Pcm16[i] * gain), -32000, 32000);
            convParts.Add(scaled);
            if (gapSec > 0) convParts.Add(new short[(int)(gapSec * sr)]);
        }

        AddClip(VoiceSynth.Speak(mira, SpeechLanguage.Plan(ProsodyKind.Question, 2001), sr, ws), 0.30f);
        AddClip(VoiceSynth.Speak(jonah, SpeechLanguage.Plan(ProsodyKind.Neutral, 2002), sr, ws), 0.28f);
        AddClip(VoiceSynth.Speak(mira, SpeechLanguage.Plan(ProsodyKind.Gossip, 2003), sr, ws), 0.22f);
        AddClip(VoiceSynth.Reaction(jonah, VoiceReactionKind.Gasp, 2004, sr, ws), 0.16f, gain: 0.62f);
        AddClip(VoiceSynth.Speak(jonah, SpeechLanguage.Plan(ProsodyKind.Cheerful, 2005), sr, ws), 0.20f);
        AddClip(VoiceSynth.Reaction(mira, VoiceReactionKind.Laugh, 2006, sr, ws), 0.30f, gain: 0.72f);
        AddClip(VoiceSynth.Speak(jonah, SpeechLanguage.Plan(ProsodyKind.Angry, 2007), sr, ws), 0.32f);
        AddClip(VoiceSynth.Speak(mira, SpeechLanguage.Plan(ProsodyKind.Sad, 2008), sr, ws), 0.34f);
        AddClip(VoiceSynth.Speak(jonah, SpeechLanguage.Plan(ProsodyKind.Tender, 2009), sr, ws), 0.30f);
        AddClip(VoiceSynth.Reaction(mira, VoiceReactionKind.Sigh, 2010, sr, ws), 0.22f, gain: 0.72f);
        AddClip(VoiceSynth.Speak(mira, SpeechLanguage.Plan(ProsodyKind.Tender, 2011), sr, ws), 0.28f);
        AddClip(VoiceSynth.Speak(jonah, SpeechLanguage.Plan(ProsodyKind.Cheerful, 2012), sr, ws), 0.20f);
        var conversation = Concat(convParts);
        float convSec = (float)conversation.Length / sr;
        Assert.InRange(convSec, 13.5f, 18.5f);

        // 2. Young vs Elder voices side by side
        var young = VoiceIdentity.For("tess", "young", "feminine", height: 0.46, weight: 0.40);
        var elder = VoiceIdentity.For("soren", "elder", "masculine", height: 0.62, weight: 0.56, chest: 0.60);
        var youngAndElder = Concat(new[]
        {
            VoiceSynth.Speak(young, SpeechLanguage.Plan(ProsodyKind.Cheerful, 2101), sr, ws).Pcm16,
            new short[(int)(0.45f * sr)],
            VoiceSynth.Speak(elder, SpeechLanguage.Plan(ProsodyKind.Neutral, 2102), sr, ws).Pcm16,
        });

        // 3. Child voice
        var child = VoiceIdentity.For("pip", "child", "feminine", height: 0.45, weight: 0.45);
        var childClip = Concat(new[]
        {
            VoiceSynth.Speak(child, SpeechLanguage.Plan(ProsodyKind.Question, 2201), sr, ws).Pcm16,
            new short[(int)(0.30f * sr)],
            VoiceSynth.Speak(child, SpeechLanguage.Plan(ProsodyKind.Cheerful, 2202), sr, ws).Pcm16,
        });

        // 4. Laugh (feminine + masculine)
        var laughClip = Concat(new[]
        {
            VoiceSynth.Reaction(mira, VoiceReactionKind.Laugh, 2301, sr, ws).Pcm16,
            new short[(int)(0.35f * sr)],
            VoiceSynth.Reaction(jonah, VoiceReactionKind.Laugh, 2302, sr, ws).Pcm16,
        });

        // 5. Cry (adult sob + baby cry + baby coo)
        var baby = VoiceIdentity.For("baby-1", "infant", "feminine");
        var cryClip = Concat(new[]
        {
            VoiceSynth.Reaction(mira, VoiceReactionKind.Sob, 2401, sr, ws).Pcm16,
            new short[(int)(0.40f * sr)],
            VoiceSynth.Reaction(baby, VoiceReactionKind.BabyCry, 2402, sr, ws).Pcm16,
            new short[(int)(0.35f * sr)],
            VoiceSynth.Reaction(baby, VoiceReactionKind.BabyCoo, 2403, sr, ws).Pcm16,
        });

        var files = new (string Name, short[] Pcm)[]
        {
            ("conversation-15s.wav", conversation),
            ("voice-young-and-elder.wav", youngAndElder),
            ("voice-child.wav", childClip),
            ("reaction-laugh.wav", laughClip),
            ("reaction-cry.wav", cryClip),
        };

        long totalBytes = 0;
        bool export = Environment.GetEnvironmentVariable("HEARTH_EXPORT_VOICE_SAMPLES") == "1";
        string? outDir = export ? FindRuntimeAudioDir() : null;
        if (outDir != null) Directory.CreateDirectory(outDir);

        foreach (var (name, pcm) in files)
        {
            int peak = pcm.Max(s => Math.Abs((int)s));
            Assert.True(peak > 3000 && peak < 32600, $"{name} peak out of bounds: {peak}");
            var wavBytes = EncodeWav16Mono(pcm, sr);
            totalBytes += wavBytes.Length;
            Assert.Equal("RIFF", Encoding.ASCII.GetString(wavBytes, 0, 4));
            Assert.Equal("WAVE", Encoding.ASCII.GetString(wavBytes, 8, 4));
            if (outDir != null) File.WriteAllBytes(Path.Combine(outDir, name), wavBytes);
        }

        Assert.True(totalBytes < 5L * 1024 * 1024, $"Runtime WAV set exceeded 5 MB: {totalBytes} bytes");
    }

    static short[] Concat(IEnumerable<short[]> parts)
    {
        int len = parts.Sum(p => p.Length);
        var outArr = new short[len];
        int at = 0;
        foreach (var p in parts) { Array.Copy(p, 0, outArr, at, p.Length); at += p.Length; }
        return outArr;
    }

    static byte[] EncodeWav16Mono(short[] pcm, int sr)
    {
        int dataBytes = pcm.Length * 2;
        using var ms = new MemoryStream(44 + dataBytes);
        using var bw = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true);
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)1); // mono
        bw.Write(sr);
        bw.Write(sr * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);
        for (int i = 0; i < pcm.Length; i++) bw.Write(pcm[i]);
        return ms.ToArray();
    }

    static string FindRuntimeAudioDir()
    {
        var dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8 && dir != null; i++)
        {
            var docs = Path.Combine(dir, "docs", "swarm", "sound");
            if (Directory.Exists(docs)) return Path.Combine(docs, "runtime");
            dir = Directory.GetParent(dir)?.FullName;
        }
        return Path.Combine(Directory.GetCurrentDirectory(), "docs", "swarm", "sound", "runtime");
    }
}
