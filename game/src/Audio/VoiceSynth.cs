using System;

namespace Hearth.Audio;

/// <summary>
/// A synthesized voice buffer together with its synchronized 50 Hz mouth-animation envelope
/// (normalized loudness, lip rounding, lip width) so <see cref="Hearth.Anim.Babble"/> follows
/// the actual sound rather than guessing.
/// </summary>
public sealed record SynthesizedVoice(
    short[] Pcm16,
    int SampleRate,
    float[] Loudness,
    float[] Round,
    float[] Wide,
    float EnvelopeHz,
    float DurationSec)
{
    /// <summary>Sample the synchronized mouth parameters at playback time <paramref name="seconds"/>.</summary>
    public (float Loudness, float Round, float Wide) SampleMouth(float seconds)
    {
        if (Loudness.Length == 0 || seconds < 0 || seconds >= DurationSec) return (0, 0, 0);
        float idx = seconds * EnvelopeHz;
        int i0 = Math.Clamp((int)idx, 0, Loudness.Length - 1);
        int i1 = Math.Min(i0 + 1, Loudness.Length - 1);
        float f = idx - i0;
        return (
            Loudness[i0] + (Loudness[i1] - Loudness[i0]) * f,
            Round[i0] + (Round[i1] - Round[i0]) * f,
            Wide[i0] + (Wide[i1] - Wide[i0]) * f);
    }
}

/// <summary>
/// Pure-C# Klatt-inspired formant synthesizer for Hearth's invented spoken language and non-verbal
/// voice reactions (laugh, giggle, sigh, gasp, sob, yawn, hum, grumble, baby cry, baby coo).
/// Uses a smooth Rosenberg/LF-style glottal pulse with natural jitter &amp; shimmer, aspiration noise,
/// a 4-formant cascade vocal tract resonator, consonant burst/fricative synthesis, and subtle early
/// room warmth. Godot-free so it can be verified acoustically in <c>dotnet test</c>.
/// </summary>
public static class VoiceSynth
{
    public const int DefaultSampleRate = 22050;
    public const float EnvelopeRateHz = 50f;

    /// <summary>Synthesize a planned invented-language utterance for <paramref name="voice"/>.</summary>
    public static SynthesizedVoice Speak(in VoiceProfile voice, UtterancePlan plan, int sampleRate = DefaultSampleRate)
    {
        float totalDur = MathF.Max(0.18f, plan.TotalDurationSec + 0.08f);
        int totalSamples = (int)MathF.Ceiling(totalDur * sampleRate);
        var buf = new float[totalSamples];

        int envLen = Math.Max(1, (int)MathF.Ceiling(totalDur * EnvelopeRateHz));
        var roundTrack = new float[envLen];
        var wideTrack = new float[envLen];

        var tract = new VocalTract(sampleRate, voice.Seed ^ 0x517CC1B7u);
        int cursor = (int)(0.015f * sampleRate);

        for (int si = 0; si < plan.Syllables.Length; si++)
        {
            var syl = plan.Syllables[si];
            var vTarget = VoiceIdentity.Vowel(syl.Vowel);
            var gTarget = syl.GlideVowel != null ? VoiceIdentity.Vowel(syl.GlideVowel) : vTarget;

            // Scale formants by speaker's vocal tract length (with anatomical F1 factor).
            var (vf1, vf2, vf3, vf4) = ScaleFormants(vTarget, voice);
            var (gf1, gf2, gf3, gf4) = ScaleFormants(gTarget, voice);

            int sylSamples = Math.Max(64, (int)(syl.DurationSec * sampleRate));
            int onsetSamples = OnsetSamples(syl.Onset, sylSamples, sampleRate);
            int codaSamples = CodaSamples(syl.Coda, sylSamples, sampleRate);
            int vowelSamples = Math.Max(48, sylSamples - onsetSamples - codaSamples);

            float f0Start = voice.BaseF0 * syl.PitchStartMul;
            float f0Peak = voice.BaseF0 * syl.PitchPeakMul;
            float f0End = voice.BaseF0 * syl.PitchEndMul;
            float breath = Math.Clamp(voice.Breathiness * plan.BreathMul + syl.BreathAdd, 0.02f, 0.55f);
            float tension = Math.Clamp(plan.TensionMul * syl.Tension, 0.5f, 1.6f);

            // 1. Onset consonant
            if (onsetSamples > 0)
            {
                RenderConsonant(buf, ref cursor, onsetSamples, syl.Onset, true, vf1, vf2, vf3, vf4, vTarget,
                    f0Start, voice, breath, tension, syl.Loudness * plan.GainMul, tract, roundTrack, wideTrack, sampleRate);
            }

            // 2. Vowel nucleus (with smooth diphthong glide and natural syllable loudness arc)
            float prevF1 = OnsetLocusF1(syl.Onset, vf1);
            float prevF2 = OnsetLocusF2(syl.Onset, vf2, voice.FormantScale);
            int transSamples = Math.Min(vowelSamples / 3, (int)(0.032f * sampleRate));

            for (int i = 0; i < vowelSamples && cursor < totalSamples; i++, cursor++)
            {
                float u = (float)i / Math.Max(1, vowelSamples - 1);
                // Natural pitch arc: start -> peak around 38% -> end.
                float f0 = u < 0.38f
                    ? Lerp(f0Start, f0Peak, SmoothStep(u / 0.38f))
                    : Lerp(f0Peak, f0End, SmoothStep((u - 0.38f) / 0.62f));

                // Co-articulation from onset consonant into vowel, then optional diphthong glide.
                float glideU = syl.GlideVowel != null ? SmoothStep(Math.Clamp((u - 0.35f) / 0.55f, 0, 1)) : 0f;
                float tf1 = Lerp(vf1, gf1, glideU);
                float tf2 = Lerp(vf2, gf2, glideU);
                float tf3 = Lerp(vf3, gf3, glideU);
                float tf4 = Lerp(vf4, gf4, glideU);

                if (i < transSamples && syl.Onset != ConsonantKind.None)
                {
                    float tu = SmoothStep((float)i / Math.Max(1, transSamples));
                    tf1 = Lerp(prevF1, tf1, tu);
                    tf2 = Lerp(prevF2, tf2, tu);
                }

                // Soft syllable amplitude envelope (attack 16ms, gentle tail taper).
                float att = MathF.Min(1f, i / MathF.Max(1f, 0.016f * sampleRate));
                float rel = MathF.Min(1f, (vowelSamples - 1 - i) / MathF.Max(1f, 0.024f * sampleRate));
                float amp = MathF.Sqrt(att * rel) * syl.Loudness * plan.GainMul;

                float b1 = vTarget.B1 * (1f + breath * 1.1f);
                float b2 = vTarget.B2 * (1f + breath * 0.7f);
                float b3 = vTarget.B3;
                float b4 = vTarget.B4;

                buf[cursor] += tract.StepVoiced(f0, tf1, tf2, tf3, tf4, b1, b2, b3, b4, voice, breath, tension, 0f) * amp;

                int ei = Math.Clamp((int)(cursor * EnvelopeRateHz / sampleRate), 0, envLen - 1);
                float rVal = Lerp(vTarget.Round, gTarget.Round, glideU);
                float wVal = Lerp(vTarget.Wide, gTarget.Wide, glideU);
                if (rVal > roundTrack[ei]) roundTrack[ei] = rVal;
                if (wVal > wideTrack[ei]) wideTrack[ei] = wVal;
            }

            // 3. Optional coda consonant
            if (codaSamples > 0)
            {
                RenderConsonant(buf, ref cursor, codaSamples, syl.Coda, false, gf1, gf2, gf3, gf4, gTarget,
                    f0End, voice, breath, tension, syl.Loudness * plan.GainMul * 0.78f, tract, roundTrack, wideTrack, sampleRate);
            }

            // 4. Pause after syllable / word boundary (filter ring-down so zero clicks!)
            int pauseSamples = (int)(syl.PauseAfterSec * sampleRate);
            for (int i = 0; i < pauseSamples && cursor < totalSamples; i++, cursor++)
            {
                buf[cursor] += tract.StepSilence();
            }
        }

        // Tail ring-down
        while (cursor < totalSamples)
            buf[cursor++] += tract.StepSilence();

        return Finalize(buf, roundTrack, wideTrack, sampleRate, targetPeakDb: -3.5f, roomWet: 0.14f);
    }

    /// <summary>
    /// Synthesize a steady isolated vowel (used for acoustic formant chart calibration and unit tests).
    /// </summary>
    public static SynthesizedVoice Vowel(in VoiceProfile voice, string symbol, float durationSec = 0.55f, int sampleRate = DefaultSampleRate)
    {
        var vt = VoiceIdentity.Vowel(symbol);
        var (f1, f2, f3, f4) = ScaleFormants(vt, voice);
        int n = Math.Max(128, (int)(durationSec * sampleRate));
        var buf = new float[n];
        int envLen = Math.Max(1, (int)MathF.Ceiling(durationSec * EnvelopeRateHz));
        var roundTrack = new float[envLen];
        var wideTrack = new float[envLen];
        Array.Fill(roundTrack, vt.Round);
        Array.Fill(wideTrack, vt.Wide);

        var tract = new VocalTract(sampleRate, voice.Seed ^ 0x12345678u);
        for (int i = 0; i < n; i++)
        {
            float att = MathF.Min(1f, i / (0.025f * sampleRate));
            float rel = MathF.Min(1f, (n - 1 - i) / (0.040f * sampleRate));
            buf[i] = tract.StepVoiced(voice.BaseF0, f1, f2, f3, f4, vt.B1, vt.B2, vt.B3, vt.B4, voice, voice.Breathiness * 0.7f, 1f, 0f) * att * rel;
        }
        return Finalize(buf, roundTrack, wideTrack, sampleRate, targetPeakDb: -3.0f, roomWet: 0.0f);
    }

    /// <summary>
    /// Synthesize one of the 10 non-verbal voice reactions in <paramref name="voice"/>'s own vocal tract
    /// (zero chipmunk pitch-shifting; laughs, sighs, gasps, sobs, yawns, hums, grumbles, baby cry &amp; coo).
    /// </summary>
    public static SynthesizedVoice Reaction(in VoiceProfile voice, VoiceReactionKind kind, uint seed, int sampleRate = DefaultSampleRate)
    {
        var rng = new SpeechLanguage.XorShift(seed == 0 ? 0xCAFEBABEu : seed);
        switch (kind)
        {
            case VoiceReactionKind.Laugh:
                return SynthLaugh(voice, giggle: false, rng, sampleRate);
            case VoiceReactionKind.Giggle:
                return SynthLaugh(voice, giggle: true, rng, sampleRate);
            case VoiceReactionKind.Sigh:
                return SynthSigh(voice, rng, sampleRate);
            case VoiceReactionKind.Gasp:
                return SynthGasp(voice, rng, sampleRate);
            case VoiceReactionKind.Sob:
                return SynthSob(voice, rng, sampleRate);
            case VoiceReactionKind.Yawn:
                return SynthYawn(voice, rng, sampleRate);
            case VoiceReactionKind.Hum:
                return SynthHum(voice, rng, sampleRate);
            case VoiceReactionKind.Grumble:
                return SynthGrumble(voice, rng, sampleRate);
            case VoiceReactionKind.BabyCry:
                return SynthBabyCry(voice, rng, sampleRate);
            case VoiceReactionKind.BabyCoo:
                return SynthBabyCoo(voice, rng, sampleRate);
            default:
                return SynthSigh(voice, rng, sampleRate);
        }
    }

    // ---- Reaction synthesizers -------------------------------------------------------------------

    static SynthesizedVoice SynthLaugh(in VoiceProfile voice, bool giggle, SpeechLanguage.XorShift rng, int sr)
    {
        int bouts = giggle ? rng.Range(5, 7) : rng.Range(4, 6);
        float pulseDur = giggle ? rng.RangeF(0.085f, 0.115f) : rng.RangeF(0.135f, 0.175f);
        float gapDur = giggle ? rng.RangeF(0.045f, 0.065f) : rng.RangeF(0.055f, 0.085f);
        float total = bouts * (pulseDur + gapDur) + 0.14f;
        int n = (int)(total * sr);
        var buf = new float[n];
        int envLen = Math.Max(1, (int)MathF.Ceiling(total * EnvelopeRateHz));
        var roundT = new float[envLen];
        var wideT = new float[envLen];

        var vt = VoiceIdentity.Vowel(giggle ? "i" : (rng.NextFloat() < 0.65f ? "a" : "aw"));
        var (f1, f2, f3, f4) = ScaleFormants(vt, voice);
        var tract = new VocalTract(sr, voice.Seed ^ rng.Next());
        int cur = (int)(0.015f * sr);

        for (int b = 0; b < bouts; b++)
        {
            float frac = (float)b / Math.Max(1, bouts - 1);
            float f0Base = voice.BaseF0 * (giggle ? (1.42f - 0.18f * frac) : (1.28f - 0.30f * frac));
            float loud = (1f - 0.35f * frac) * (b == 0 ? 0.92f : 1f);
            int pSamp = (int)(pulseDur * sr);
            int hSamp = Math.Min(pSamp / 3, (int)(0.032f * sr));

            // Initial breathy /h/ puff of "ha!" / "hee!"
            for (int i = 0; i < hSamp && cur < n; i++, cur++)
            {
                float u = (float)i / Math.Max(1, hSamp);
                buf[cur] += tract.StepAspiration(f1, f2, f3, f4, vt.B1 * 1.6f, vt.B2 * 1.4f, vt.B3, vt.B4) * (0.55f * loud * MathF.Sin(u * MathF.PI));
            }
            for (int i = 0; i < pSamp - hSamp && cur < n; i++, cur++)
            {
                float u = (float)i / Math.Max(1, pSamp - hSamp - 1);
                float f0 = f0Base * (1.06f - 0.16f * u + (giggle && b == bouts - 1 ? 0.14f * u : 0f));
                float env = MathF.Sin(MathF.Pow(u, 0.7f) * MathF.PI);
                buf[cur] += tract.StepVoiced(f0, f1, f2, f3, f4, vt.B1 * 1.15f, vt.B2, vt.B3, vt.B4, voice, 0.20f, 1.05f, 0f) * env * loud;
                int ei = Math.Clamp((int)(cur * EnvelopeRateHz / sr), 0, envLen - 1);
                roundT[ei] = MathF.Max(roundT[ei], vt.Round);
                wideT[ei] = MathF.Max(wideT[ei], giggle ? 0.7f : 0.45f);
            }
            int gSamp = (int)(gapDur * sr);
            for (int i = 0; i < gSamp && cur < n; i++, cur++)
                buf[cur] += tract.StepAspiration(f1, f2, f3, f4, vt.B1 * 1.8f, vt.B2 * 1.5f, vt.B3, vt.B4) * 0.08f * loud;
        }
        while (cur < n) buf[cur++] += tract.StepSilence();
        return Finalize(buf, roundT, wideT, sr, targetPeakDb: -4.0f, roomWet: 0.16f);
    }

    static SynthesizedVoice SynthSigh(in VoiceProfile voice, SpeechLanguage.XorShift rng, int sr)
    {
        float dur = rng.RangeF(0.95f, 1.30f);
        int n = (int)(dur * sr);
        var buf = new float[n];
        int envLen = Math.Max(1, (int)MathF.Ceiling(dur * EnvelopeRateHz));
        var roundT = new float[envLen];
        var wideT = new float[envLen];

        var vt = VoiceIdentity.Vowel("uh");
        var (f1, f2, f3, f4) = ScaleFormants(vt, voice);
        var tract = new VocalTract(sr, voice.Seed ^ rng.Next());
        int inhale = (int)(0.16f * sr);

        for (int i = 0; i < n; i++)
        {
            if (i < inhale)
            {
                float u = (float)i / Math.Max(1, inhale);
                buf[i] = tract.StepAspiration(f1 * 0.9f, f2 * 1.05f, f3, f4, 160, 180, 220, 260) * 0.22f * MathF.Sin(u * MathF.PI);
            }
            else
            {
                float u = (float)(i - inhale) / Math.Max(1, n - inhale - 1);
                float f0 = voice.BaseF0 * (1.02f - 0.34f * MathF.Pow(u, 0.8f));
                float airEnv = MathF.Sin(MathF.Pow(u, 0.65f) * MathF.PI) * MathF.Exp(-u * 0.8f);
                // Single vocal-tract step with high breathiness for natural airy sigh.
                float sig = tract.StepVoiced(f0, f1 * (1.05f - 0.15f * u), f2, f3, f4, 125, 145, 190, 250, voice, 0.58f, 0.62f, 0f);
                buf[i] = sig * airEnv;
                int ei = Math.Clamp((int)(i * EnvelopeRateHz / sr), 0, envLen - 1);
                roundT[ei] = 0.22f;
            }
        }
        return Finalize(buf, roundT, wideT, sr, targetPeakDb: -7.5f, roomWet: 0.18f);
    }

    static SynthesizedVoice SynthGasp(in VoiceProfile voice, SpeechLanguage.XorShift rng, int sr)
    {
        float dur = rng.RangeF(0.32f, 0.44f);
        int n = (int)(dur * sr);
        var buf = new float[n];
        int envLen = Math.Max(1, (int)MathF.Ceiling(dur * EnvelopeRateHz));
        var roundT = new float[envLen];
        var wideT = new float[envLen];

        var vt = VoiceIdentity.Vowel("a");
        var (f1, f2, f3, f4) = ScaleFormants(vt, voice);
        var tract = new VocalTract(sr, voice.Seed ^ rng.Next());

        for (int i = 0; i < n; i++)
        {
            float u = (float)i / Math.Max(1, n - 1);
            // Sharp intake with rising pitch and sudden catch (single tract step, high breathiness).
            float env = MathF.Pow(MathF.Sin(MathF.Min(1f, u * 1.15f) * MathF.PI), 0.7f) * (u > 0.82f ? MathF.Max(0, (1f - u) / 0.18f) : 1f);
            float f0 = voice.BaseF0 * (1.10f + 0.45f * u);
            float sig = tract.StepVoiced(f0, f1 * 1.05f, f2 * 0.98f, f3, f4, 135, 155, 195, 250, voice, 0.75f, 1.15f, 0f);
            buf[i] = sig * env;
            int ei = Math.Clamp((int)(i * EnvelopeRateHz / sr), 0, envLen - 1);
            roundT[ei] = 0.35f;
        }
        return Finalize(buf, roundT, wideT, sr, targetPeakDb: -5.5f, roomWet: 0.15f);
    }

    static SynthesizedVoice SynthSob(in VoiceProfile voice, SpeechLanguage.XorShift rng, int sr)
    {
        int cycles = rng.Range(2, 3);
        float cycDur = 0.62f;
        float total = cycles * cycDur + 0.18f;
        int n = (int)(total * sr);
        var buf = new float[n];
        int envLen = Math.Max(1, (int)MathF.Ceiling(total * EnvelopeRateHz));
        var roundT = new float[envLen];
        var wideT = new float[envLen];

        var vt = VoiceIdentity.Vowel("uh");
        var (f1, f2, f3, f4) = ScaleFormants(vt, voice);
        var tract = new VocalTract(sr, voice.Seed ^ rng.Next());
        int cur = 0;

        for (int c = 0; c < cycles; c++)
        {
            int hitch = (int)(0.16f * sr);
            int wail = (int)(0.40f * sr);
            int rest = (int)(0.06f * sr);
            // Quick trembling sniff/intake hitch
            for (int i = 0; i < hitch && cur < n; i++, cur++)
            {
                float u = (float)i / Math.Max(1, hitch);
                buf[cur] += tract.StepAspiration(f1 * 0.85f, f2 * 1.1f, f3, f4, 150, 170, 200, 240) * 0.42f * MathF.Sin(u * MathF.PI);
            }
            // Mournful falling wail with vocal tremor (6.5 Hz)
            for (int i = 0; i < wail && cur < n; i++, cur++)
            {
                float u = (float)i / Math.Max(1, wail - 1);
                float t = (float)i / sr;
                float tremor = 1f + 0.045f * MathF.Sin(2f * MathF.PI * 6.5f * t);
                float f0 = voice.BaseF0 * (1.18f - 0.36f * u) * tremor;
                float env = MathF.Sin(MathF.Pow(u, 0.65f) * MathF.PI) * (1f - 0.15f * c);
                buf[cur] += tract.StepVoiced(f0, f1 * (0.95f - 0.1f * u), f2 * 0.92f, f3, f4, 100, 120, 170, 230, voice, 0.32f, 0.85f, 0.30f) * env;
                int ei = Math.Clamp((int)(cur * EnvelopeRateHz / sr), 0, envLen - 1);
                roundT[ei] = 0.25f;
            }
            for (int i = 0; i < rest && cur < n; i++, cur++) buf[cur] += tract.StepSilence();
        }
        while (cur < n) buf[cur++] += tract.StepSilence();
        return Finalize(buf, roundT, wideT, sr, targetPeakDb: -5.5f, roomWet: 0.18f);
    }

    static SynthesizedVoice SynthYawn(in VoiceProfile voice, SpeechLanguage.XorShift rng, int sr)
    {
        float dur = rng.RangeF(1.30f, 1.65f);
        int n = (int)(dur * sr);
        var buf = new float[n];
        int envLen = Math.Max(1, (int)MathF.Ceiling(dur * EnvelopeRateHz));
        var roundT = new float[envLen];
        var wideT = new float[envLen];

        var va = VoiceIdentity.Vowel("a");
        var vaw = VoiceIdentity.Vowel("aw");
        var (a1, a2, a3, a4) = ScaleFormants(va, voice);
        var (w1, w2, w3, w4) = ScaleFormants(vaw, voice);
        var tract = new VocalTract(sr, voice.Seed ^ rng.Next());

        for (int i = 0; i < n; i++)
        {
            float u = (float)i / Math.Max(1, n - 1);
            // Wide mouth stretch rising in middle then relaxing downward.
            float stretch = MathF.Sin(u * MathF.PI);
            float f0 = voice.BaseF0 * (0.95f + 0.24f * MathF.Sin(u * MathF.PI * 0.9f) - 0.32f * MathF.Pow(u, 1.6f));
            float f1 = Lerp(w1 * 0.85f, a1 * 1.12f, stretch);
            float f2 = Lerp(w2, a2 * 0.92f, stretch);
            float f3 = Lerp(w3, a3, stretch);
            float f4 = Lerp(w4, a4, stretch);
            float env = MathF.Pow(stretch, 0.75f);
            float sig = tract.StepVoiced(f0, f1, f2, f3, f4, 118, 135, 185, 245, voice, 0.46f, 0.70f, 0f);
            buf[i] = sig * env;
            int ei = Math.Clamp((int)(i * EnvelopeRateHz / sr), 0, envLen - 1);
            roundT[ei] = 0.35f * stretch;
        }
        return Finalize(buf, roundT, wideT, sr, targetPeakDb: -6.0f, roomWet: 0.16f);
    }

    static SynthesizedVoice SynthHum(in VoiceProfile voice, SpeechLanguage.XorShift rng, int sr)
    {
        // Warm closed-lip 4-note pentatonic hum (nasalized low F1/muted upper formants).
        float[] intervals = { 1.0f, 1.122f, 1.260f, 1.059f }; // do - re - mi - gentle settle
        if ((rng.Next() & 1) == 0) intervals = new[] { 1.0f, 1.189f, 1.122f, 1.0f };
        float noteDur = 0.36f;
        float total = intervals.Length * noteDur + 0.16f;
        int n = (int)(total * sr);
        var buf = new float[n];
        int envLen = Math.Max(1, (int)MathF.Ceiling(total * EnvelopeRateHz));
        var roundT = new float[envLen];
        var wideT = new float[envLen];

        var tract = new VocalTract(sr, voice.Seed ^ rng.Next());
        float f1 = 280f * voice.F1Scale;
        float f2 = 1080f * voice.FormantScale;
        float f3 = 2250f * voice.FormantScale;
        float f4 = 3300f * voice.FormantScale;

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            float notePos = t / noteDur;
            int ni = Math.Clamp((int)notePos, 0, intervals.Length - 1);
            int nextNi = Math.Min(ni + 1, intervals.Length - 1);
            float nf = notePos - ni;
            float ratio = nf > 0.78f ? Lerp(intervals[ni], intervals[nextNi], SmoothStep((nf - 0.78f) / 0.22f)) : intervals[ni];
            float f0 = voice.BaseF0 * 1.05f * ratio;
            float att = MathF.Min(1f, t / 0.06f);
            float rel = MathF.Min(1f, (total - t) / 0.14f);
            buf[i] = tract.StepVoiced(f0, f1, f2, f3, f4, 70, 140, 220, 280, voice, 0.06f, 0.78f, 0.85f) * att * rel;
        }
        return Finalize(buf, roundT, wideT, sr, targetPeakDb: -7.5f, roomWet: 0.18f);
    }

    static SynthesizedVoice SynthGrumble(in VoiceProfile voice, SpeechLanguage.XorShift rng, int sr)
    {
        float dur = rng.RangeF(0.62f, 0.84f);
        int n = (int)(dur * sr);
        var buf = new float[n];
        int envLen = Math.Max(1, (int)MathF.Ceiling(dur * EnvelopeRateHz));
        var roundT = new float[envLen];
        var wideT = new float[envLen];

        var vt = VoiceIdentity.Vowel("uh");
        var (f1, f2, f3, f4) = ScaleFormants(vt, voice);
        var tract = new VocalTract(sr, voice.Seed ^ rng.Next());

        // Low, muttered two-bump "hmm-mrr" with rougher vocal folds.
        for (int i = 0; i < n; i++)
        {
            float u = (float)i / Math.Max(1, n - 1);
            float bump = u < 0.42f ? MathF.Sin(u / 0.42f * MathF.PI) : 0.85f * MathF.Sin((u - 0.42f) / 0.58f * MathF.PI);
            float f0 = voice.BaseF0 * (0.86f - 0.16f * u + 0.06f * bump);
            float nasal = u < 0.35f ? 0.65f : 0.35f;
            buf[i] = tract.StepVoiced(f0, f1 * 0.82f, f2 * 0.88f, f3, f4, 90, 120, 180, 240, voice, 0.10f, 1.25f, nasal) * bump;
            int ei = Math.Clamp((int)(i * EnvelopeRateHz / sr), 0, envLen - 1);
            roundT[ei] = 0.2f * bump;
        }
        return Finalize(buf, roundT, wideT, sr, targetPeakDb: -6.0f, roomWet: 0.14f);
    }

    static SynthesizedVoice SynthBabyCry(in VoiceProfile baseVoice, SpeechLanguage.XorShift rng, int sr)
    {
        // Always ensure infant vocal tract parameters even if caller passed an adult voice.
        var baby = baseVoice.BaseF0 > 320f ? baseVoice : VoiceIdentity.For($"baby-{baseVoice.Seed}", "infant", "feminine");
        int wails = rng.Range(2, 3);
        float wailDur = 0.68f, breathDur = 0.22f;
        float total = wails * (wailDur + breathDur) + 0.10f;
        int n = (int)(total * sr);
        var buf = new float[n];
        int envLen = Math.Max(1, (int)MathF.Ceiling(total * EnvelopeRateHz));
        var roundT = new float[envLen];
        var wideT = new float[envLen];

        var vt = VoiceIdentity.Vowel("ae");
        var (f1, f2, f3, f4) = ScaleFormants(vt, baby);
        var tract = new VocalTract(sr, baby.Seed ^ rng.Next());
        int cur = 0;

        for (int w = 0; w < wails; w++)
        {
            int wSamp = (int)(wailDur * sr);
            int bSamp = (int)(breathDur * sr);
            for (int i = 0; i < wSamp && cur < n; i++, cur++)
            {
                float u = (float)i / Math.Max(1, wSamp - 1);
                float t = (float)i / sr;
                // Classic infant cry melody: quick rise then sustained arched descent with gentle vibrato.
                float arc = u < 0.22f ? Lerp(0.92f, 1.18f, SmoothStep(u / 0.22f)) : Lerp(1.18f, 0.88f, SmoothStep((u - 0.22f) / 0.78f));
                float f0 = baby.BaseF0 * arc * (1f + 0.022f * MathF.Sin(2f * MathF.PI * 6.8f * t));
                float env = MathF.Min(1f, u / 0.10f) * MathF.Min(1f, (1f - u) / 0.15f);
                buf[cur] += tract.StepVoiced(f0, f1 * 0.96f, f2 * 0.95f, f3, f4, 105, 135, 195, 280, baby, 0.12f, 1.20f, 0.15f) * env;
                int ei = Math.Clamp((int)(cur * EnvelopeRateHz / sr), 0, envLen - 1);
                wideT[ei] = 0.55f * env;
            }
            for (int i = 0; i < bSamp && cur < n; i++, cur++)
            {
                float u = (float)i / Math.Max(1, bSamp);
                buf[cur] += tract.StepAspiration(f1 * 0.96f, f2 * 0.95f, f3, f4, 170, 200, 240, 300) * 0.25f * MathF.Sin(u * MathF.PI);
            }
        }
        while (cur < n) buf[cur++] += tract.StepSilence();
        return Finalize(buf, roundT, wideT, sr, targetPeakDb: -4.5f, roomWet: 0.18f);
    }

    static SynthesizedVoice SynthBabyCoo(in VoiceProfile baseVoice, SpeechLanguage.XorShift rng, int sr)
    {
        var baby = baseVoice.BaseF0 > 320f ? baseVoice : VoiceIdentity.For($"baby-{baseVoice.Seed}", "infant", "feminine");
        float total = 1.15f;
        int n = (int)(total * sr);
        var buf = new float[n];
        int envLen = Math.Max(1, (int)MathF.Ceiling(total * EnvelopeRateHz));
        var roundT = new float[envLen];
        var wideT = new float[envLen];

        var vu = VoiceIdentity.Vowel("u");
        var va = VoiceIdentity.Vowel("a");
        var (u1, u2, u3, u4) = ScaleFormants(vu, baby);
        var (a1, a2, a3, a4) = ScaleFormants(va, baby);
        var tract = new VocalTract(sr, baby.Seed ^ rng.Next());

        // Two sweet melodic glides: "oo-aa" ... "goo"
        (float Start, float Dur, float PitchLo, float PitchHi, bool RoundToOpen)[] coos =
        {
            (0.05f, 0.42f, 0.90f, 1.18f, true),
            (0.60f, 0.40f, 0.96f, 1.24f, false),
        };

        foreach (var c in coos)
        {
            int s0 = (int)(c.Start * sr);
            int len = (int)(c.Dur * sr);
            for (int i = 0; i < len && s0 + i < n; i++)
            {
                float u = (float)i / Math.Max(1, len - 1);
                float g = c.RoundToOpen ? SmoothStep(u) : 1f - SmoothStep(u);
                float f1 = Lerp(u1, a1, g), f2 = Lerp(u2, a2, g), f3 = Lerp(u3, a3, g), f4 = Lerp(u4, a4, g);
                float f0 = baby.BaseF0 * 0.95f * Lerp(c.PitchLo, c.PitchHi, MathF.Sin(u * MathF.PI * 0.85f));
                float env = MathF.Sin(u * MathF.PI);
                buf[s0 + i] += tract.StepVoiced(f0, f1, f2, f3, f4, 95, 120, 175, 250, baby, 0.16f, 0.72f, 0f) * env;
                int ei = Math.Clamp((int)((s0 + i) * EnvelopeRateHz / sr), 0, envLen - 1);
                roundT[ei] = MathF.Max(roundT[ei], Lerp(0.85f, 0.15f, g));
            }
        }
        return Finalize(buf, roundT, wideT, sr, targetPeakDb: -6.5f, roomWet: 0.18f);
    }

    // ---- Consonant rendering ---------------------------------------------------------------------

    static void RenderConsonant(
        float[] buf, ref int cursor, int samples, ConsonantKind c, bool isOnset,
        float vf1, float vf2, float vf3, float vf4, VowelTarget vt,
        float f0, in VoiceProfile voice, float breath, float tension, float amp,
        VocalTract tract, float[] roundTrack, float[] wideTrack, int sr)
    {
        int n = buf.Length;
        int envLen = roundTrack.Length;
        for (int i = 0; i < samples && cursor < n; i++, cursor++)
        {
            float u = (float)i / Math.Max(1, samples - 1);
            float s = 0f;
            switch (c)
            {
                case ConsonantKind.P or ConsonantKind.T or ConsonantKind.K:
                {
                    // Voiceless stop: silent closure -> short shaped burst -> brief VOT aspiration.
                    if (u < 0.58f) s = tract.StepSilence();
                    else if (u < 0.76f)
                    {
                        float bu = (u - 0.58f) / 0.18f;
                        float burstFreq = c == ConsonantKind.P ? 900f : c == ConsonantKind.T ? 3600f : 2100f;
                        s = tract.StepFricative(burstFreq, burstFreq * 0.45f) * 0.55f * MathF.Sin(bu * MathF.PI);
                    }
                    else
                    {
                        float au = (u - 0.76f) / 0.24f;
                        s = tract.StepAspiration(vf1, vf2, vf3, vf4, vt.B1 * 1.5f, vt.B2 * 1.3f, vt.B3, vt.B4) * 0.45f * (1f - 0.5f * au);
                    }
                    break;
                }
                case ConsonantKind.B or ConsonantKind.D or ConsonantKind.G:
                {
                    // Voiced stop: soft low voice bar during closure -> gentle release burst.
                    if (u < 0.70f)
                        s = tract.StepVoiced(f0 * 0.92f, 220f, 900f, 2200f, 3300f, 90, 180, 250, 300, voice, 0.04f, 0.8f, 0.7f) * 0.24f;
                    else
                    {
                        float bu = (u - 0.70f) / 0.30f;
                        float burstFreq = c == ConsonantKind.B ? 800f : c == ConsonantKind.D ? 3200f : 1900f;
                        s = tract.StepFricative(burstFreq, burstFreq * 0.5f) * 0.26f * MathF.Sin(bu * MathF.PI)
                          + tract.StepVoiced(f0, Lerp(280f, vf1, bu), Lerp(OnsetLocusF2(c, vf2, voice.FormantScale), vf2, bu), vf3, vf4, vt.B1, vt.B2, vt.B3, vt.B4, voice, breath, tension, 0f) * 0.65f * bu;
                    }
                    break;
                }
                case ConsonantKind.S or ConsonantKind.Sh or ConsonantKind.F:
                {
                    float center = c == ConsonantKind.S ? 5400f : c == ConsonantKind.Sh ? 2900f : 3800f;
                    float bw = c == ConsonantKind.S ? 1400f : c == ConsonantKind.Sh ? 1100f : 2600f;
                    float gain = c == ConsonantKind.F ? 0.26f : 0.36f;
                    s = tract.StepFricative(center, bw) * gain * MathF.Sin(u * MathF.PI);
                    break;
                }
                case ConsonantKind.V:
                {
                    float env = MathF.Sin(u * MathF.PI);
                    s = tract.StepFricative(3200f, 2200f) * 0.18f * env
                      + tract.StepVoiced(f0 * 0.96f, 280f, 1100f, 2300f, 3400f, 95, 160, 220, 280, voice, 0.08f, 0.85f, 0.4f) * 0.55f * env;
                    break;
                }
                case ConsonantKind.H:
                {
                    s = tract.StepAspiration(vf1, vf2, vf3, vf4, vt.B1 * 1.5f, vt.B2 * 1.4f, vt.B3, vt.B4) * 0.48f * MathF.Sin(u * MathF.PI);
                    break;
                }
                case ConsonantKind.M or ConsonantKind.N:
                {
                    float nf2 = (c == ConsonantKind.M ? 1050f : 1650f) * voice.FormantScale;
                    float env = isOnset ? MathF.Sqrt(MathF.Min(1f, u / 0.25f)) : MathF.Sqrt(MathF.Min(1f, (1f - u) / 0.3f));
                    s = tract.StepVoiced(f0, 270f * voice.F1Scale, nf2, 2350f * voice.FormantScale, 3400f * voice.FormantScale, 70, 140, 210, 270, voice, 0.05f, 0.85f, 0.82f) * 0.72f * env;
                    break;
                }
                case ConsonantKind.L or ConsonantKind.R or ConsonantKind.W or ConsonantKind.Y:
                {
                    float t = isOnset ? SmoothStep(u) : 1f - SmoothStep(u);
                    float cf1 = (c == ConsonantKind.W ? 320f : c == ConsonantKind.Y ? 300f : c == ConsonantKind.L ? 360f : 420f) * voice.F1Scale;
                    float cf2 = (c == ConsonantKind.W ? 720f : c == ConsonantKind.Y ? 2250f : c == ConsonantKind.L ? 1050f : 1280f) * voice.FormantScale;
                    float cf3 = (c == ConsonantKind.R ? 1680f : 2550f) * voice.FormantScale;
                    float env = MathF.Min(1f, MathF.Min(u, 1f - u) * 5f + 0.35f);
                    s = tract.StepVoiced(f0, Lerp(cf1, vf1, t), Lerp(cf2, vf2, t), Lerp(cf3, vf3, t), vf4, vt.B1, vt.B2, vt.B3, vt.B4, voice, breath, tension, 0f) * 0.85f * env;
                    if (c == ConsonantKind.W)
                    {
                        int ei = Math.Clamp((int)(cursor * EnvelopeRateHz / sr), 0, envLen - 1);
                        roundTrack[ei] = MathF.Max(roundTrack[ei], 0.82f * (1f - t));
                    }
                    else if (c == ConsonantKind.Y)
                    {
                        int ei = Math.Clamp((int)(cursor * EnvelopeRateHz / sr), 0, envLen - 1);
                        wideTrack[ei] = MathF.Max(wideTrack[ei], 0.65f * (1f - t));
                    }
                    break;
                }
            }
            buf[cursor] += s * amp;
        }
    }

    static int OnsetSamples(ConsonantKind c, int sylSamples, int sr) => c switch
    {
        ConsonantKind.None => 0,
        ConsonantKind.P or ConsonantKind.T or ConsonantKind.K => Math.Min(sylSamples / 3, (int)(0.052f * sr)),
        ConsonantKind.B or ConsonantKind.D or ConsonantKind.G => Math.Min(sylSamples / 3, (int)(0.044f * sr)),
        ConsonantKind.S or ConsonantKind.Sh or ConsonantKind.F or ConsonantKind.V => Math.Min(sylSamples / 3, (int)(0.058f * sr)),
        ConsonantKind.H => Math.Min(sylSamples / 4, (int)(0.042f * sr)),
        ConsonantKind.M or ConsonantKind.N => Math.Min(sylSamples / 3, (int)(0.048f * sr)),
        _ => Math.Min(sylSamples / 3, (int)(0.046f * sr)),
    };

    static int CodaSamples(ConsonantKind c, int sylSamples, int sr) => c switch
    {
        ConsonantKind.None => 0,
        ConsonantKind.S => Math.Min(sylSamples / 4, (int)(0.050f * sr)),
        _ => Math.Min(sylSamples / 4, (int)(0.044f * sr)),
    };

    static float OnsetLocusF1(ConsonantKind c, float vf1) => c switch
    {
        ConsonantKind.P or ConsonantKind.B or ConsonantKind.M or ConsonantKind.T or ConsonantKind.D or ConsonantKind.N or ConsonantKind.K or ConsonantKind.G => MathF.Min(vf1, 300f),
        _ => vf1,
    };

    static float OnsetLocusF2(ConsonantKind c, float vf2, float scale) => c switch
    {
        ConsonantKind.P or ConsonantKind.B or ConsonantKind.M or ConsonantKind.W or ConsonantKind.F or ConsonantKind.V => 850f * scale,
        ConsonantKind.T or ConsonantKind.D or ConsonantKind.N or ConsonantKind.S or ConsonantKind.L => 1720f * scale,
        ConsonantKind.K or ConsonantKind.G => MathF.Min(2300f * scale, vf2 * 1.12f),
        _ => vf2,
    };

    static (float F1, float F2, float F3, float F4) ScaleFormants(in VowelTarget v, in VoiceProfile voice) =>
        (v.F1 * voice.F1Scale, v.F2 * voice.FormantScale, v.F3 * voice.FormantScale, v.F4 * voice.FormantScale);

    // ---- Post-processing, subtle room warmth, normalization & loudness envelope -------------------

    static SynthesizedVoice Finalize(float[] buf, float[] roundTrack, float[] wideTrack, int sr, float targetPeakDb, float roomWet)
    {
        int n = buf.Length;
        // 1. Subtle early room reflections (11ms, 19ms, 31ms) so voice sounds warm and grounded in space.
        if (roomWet > 0f)
        {
            var wet = new float[n];
            int d1 = (int)(0.011f * sr), d2 = (int)(0.019f * sr), d3 = (int)(0.031f * sr);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float r = 0f;
                if (i >= d1) r += buf[i - d1] * 0.45f;
                if (i >= d2) r += buf[i - d2] * 0.32f;
                if (i >= d3) r += buf[i - d3] * 0.22f;
                lp += (r - lp) * 0.25f;
                wet[i] = lp;
            }
            for (int i = 0; i < n; i++) buf[i] += wet[i] * roomWet;
        }

        // 2. DC blocker + gentle warm low-pass rolloff (avoid any harsh digital sizzle above 5.8 kHz).
        float dcX = 0f, dcY = 0f, lp1 = 0f;
        float lpAlpha = Math.Clamp(2f * MathF.PI * 5600f / (sr + 2f * MathF.PI * 5600f), 0.05f, 0.98f);
        for (int i = 0; i < n; i++)
        {
            float y = buf[i] - dcX + 0.995f * dcY;
            dcX = buf[i];
            dcY = y;
            lp1 += (y - lp1) * lpAlpha;
            buf[i] = lp1;
        }

        // 3. Soft-knee peak normalization (never clips).
        float peak = 1e-6f;
        for (int i = 0; i < n; i++)
        {
            float a = MathF.Abs(buf[i]);
            if (a > peak) peak = a;
        }
        float targetLin = MathF.Pow(10f, targetPeakDb / 20f);
        float scale = targetLin / peak;

        var pcm = new short[n];
        for (int i = 0; i < n; i++)
        {
            float v = MathF.Tanh(buf[i] * scale * 1.05f) / MathF.Tanh(1.05f) * targetLin;
            v = Math.Clamp(v, -0.98f, 0.98f);
            buf[i] = v;
            pcm[i] = (short)MathF.Round(v * 32767f);
        }

        // 4. Compute 50 Hz normalized loudness envelope directly from the finalized audio samples.
        int envLen = roundTrack.Length;
        var loudTrack = new float[envLen];
        int hop = Math.Max(1, (int)(sr / EnvelopeRateHz));
        float maxRms = 1e-5f;
        for (int e = 0; e < envLen; e++)
        {
            int start = e * hop;
            int end = Math.Min(n, start + hop);
            double sum = 0;
            for (int i = start; i < end; i++) sum += buf[i] * buf[i];
            float rms = MathF.Sqrt((float)(sum / Math.Max(1, end - start)));
            loudTrack[e] = rms;
            if (rms > maxRms) maxRms = rms;
        }
        float smooth = 0f;
        for (int e = 0; e < envLen; e++)
        {
            // Perceptual compression so speech syllables map cleanly to 0..1 jaw aperture.
            float norm = Math.Clamp(loudTrack[e] / MathF.Max(maxRms, 0.05f), 0f, 1f);
            float shaped = MathF.Pow(norm, 0.65f);
            smooth += (shaped - smooth) * (shaped > smooth ? 0.65f : 0.40f);
            loudTrack[e] = Math.Clamp(smooth, 0f, 1f);
        }

        return new SynthesizedVoice(pcm, sr, loudTrack, roundTrack, wideTrack, EnvelopeRateHz, (float)n / sr);
    }

    static float Lerp(float a, float b, float t) => a + (b - a) * t;
    static float SmoothStep(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    // ---- Stateful Klatt-style Vocal Tract DSP ----------------------------------------------------

    sealed class VocalTract
    {
        readonly float _sr;
        SpeechLanguage.XorShift _rng;
        float _phase;
        float _vibPhase;
        float _jitterWalk;
        float _shimmerWalk;
        float _cycleJitter = 1f;
        float _cycleShimmer = 1f;
        float _prevGlottal;
        float _tiltState;
        float _warmState;

        Resonator _r1, _r2, _r3, _r4, _rNasal, _rFric;
        float _lf1 = 500f, _lf2 = 1500f, _lf3 = 2500f, _lf4 = 3500f;

        public VocalTract(int sr, uint seed)
        {
            _sr = sr;
            _rng = new SpeechLanguage.XorShift(seed == 0 ? 0x13579BDFu : seed);
        }

        public float StepVoiced(
            float f0, float f1, float f2, float f3, float f4,
            float b1, float b2, float b3, float b4,
            in VoiceProfile voice, float breath, float tension, float nasal)
        {
            // Subtle natural vibrato + low-pass jitter walk (eliminates robotic buzz).
            _vibPhase += 2f * MathF.PI * voice.VibratoRate / _sr;
            if (_vibPhase > 2f * MathF.PI) _vibPhase -= 2f * MathF.PI;
            float vib = 1f + voice.VibratoDepth * MathF.Sin(_vibPhase);

            float instF0 = Math.Clamp(f0 * vib * _cycleJitter, 55f, 750f);
            _phase += instF0 / _sr;
            if (_phase >= 1f)
            {
                _phase -= 1f;
                _jitterWalk = _jitterWalk * 0.55f + (RandSigned() * voice.Jitter);
                _shimmerWalk = _shimmerWalk * 0.55f + (RandSigned() * voice.Shimmer);
                _cycleJitter = Math.Clamp(1f + _jitterWalk, 0.94f, 1.06f);
                _cycleShimmer = Math.Clamp(1f + _shimmerWalk, 0.88f, 1.12f);
            }

            // Rosenberg-B smooth glottal pulse (warm human voice, never buzzy sawtooth).
            float oq = Math.Clamp(voice.OpenQuotient / MathF.Sqrt(tension), 0.36f, 0.82f);
            float alpha = 0.72f; // asymmetry: gentler opening, crisper closing
            float tp = oq * alpha;
            float g;
            if (_phase < tp)
            {
                float u = _phase / tp;
                g = 0.5f * (1f - MathF.Cos(MathF.PI * u));
            }
            else if (_phase < oq)
            {
                float u = (_phase - tp) / MathF.Max(1e-4f, oq - tp);
                g = MathF.Cos(0.5f * MathF.PI * u);
            }
            else
            {
                g = 0f;
            }

            // Differentiated glottal flow (= flow derivative + lip radiation physics).
            float dg = (g - _prevGlottal) * (_sr / MathF.Max(120f, instF0) * 0.08f) * _cycleShimmer;
            _prevGlottal = g;

            // Spectral tilt low-pass (preserves crisp F2/F3 front vowels while staying warm).
            float tiltCut = Math.Clamp(4200f * tension / MathF.Max(0.30f, voice.SpectralTilt * 1.9f), 1600f, 7500f);
            float tiltA = 2f * MathF.PI * tiltCut / (_sr + 2f * MathF.PI * tiltCut);
            _tiltState += (dg - _tiltState) * tiltA;

            // Mix glottal aspiration noise (modulated gently by glottal open phase, like real breath!).
            float asp = RandSigned() * breath * (0.45f + 0.55f * g);
            float exc = _tiltState + asp;

            // 4-formant cascade vocal tract (physically accurate relative formant amplitudes).
            float nyqLimit = _sr * 0.44f;
            _lf1 = MathF.Min(f1, nyqLimit);
            _lf2 = MathF.Min(f2, nyqLimit);
            _lf3 = MathF.Min(f3, nyqLimit);
            _lf4 = MathF.Min(f4, nyqLimit);
            float y = _r1.Step(exc, _lf1, b1, _sr);
            y = _r2.Step(y, _lf2, b2, _sr);
            y = _r3.Step(y, _lf3, b3, _sr);
            y = _r4.Step(y, _lf4, b4, _sr);

            // Optional nasal murmur branch for /m/, /n/, hum, sob.
            if (nasal > 0.01f)
            {
                float nm = _rNasal.Step(exc, 275f * voice.F1Scale, 75f, _sr) * 1.4f;
                y = y * (1f - nasal * 0.72f) + nm * nasal;
            }

            // Gentle chest warmth (~220 Hz low-pass blend, light enough not to mask F2).
            _warmState += (y - _warmState) * (2f * MathF.PI * 220f / _sr);
            return y + _warmState * (voice.Warmth * 0.08f);
        }

        public float StepAspiration(float f1, float f2, float f3, float f4, float b1, float b2, float b3, float b4)
        {
            float nyqLimit = _sr * 0.44f;
            float exc = RandSigned() * 0.6f;
            float y = _r1.Step(exc, MathF.Min(f1, nyqLimit), b1, _sr);
            y = _r2.Step(y, MathF.Min(f2, nyqLimit), b2, _sr);
            y = _r3.Step(y, MathF.Min(f3, nyqLimit), b3, _sr);
            y = _r4.Step(y, MathF.Min(f4, nyqLimit), b4, _sr);
            return y;
        }

        public float StepFricative(float centerHz, float bandwidthHz)
        {
            float nyqLimit = _sr * 0.45f;
            return _rFric.Step(RandSigned(), MathF.Min(centerHz, nyqLimit), bandwidthHz, _sr) * 0.65f;
        }

        public float StepSilence()
        {
            float y = _r1.Step(0f, _lf1, 140f, _sr);
            y = _r2.Step(y, _lf2, 180f, _sr);
            y = _r3.Step(y, _lf3, 220f, _sr);
            y = _r4.Step(y, _lf4, 260f, _sr);
            return y;
        }

        float RandSigned() => _rng.NextFloat() * 2f - 1f;
    }

    /// <summary>Klatt 2nd-order digital resonator (unity peak/DC-stable cascade section).</summary>
    struct Resonator
    {
        float _y1, _y2;

        public float Step(float x, float freqHz, float bwHz, float sr)
        {
            float r = MathF.Exp(-MathF.PI * MathF.Max(20f, bwHz) / sr);
            float c = -r * r;
            float b = 2f * r * MathF.Cos(2f * MathF.PI * MathF.Max(40f, freqHz) / sr);
            float a = 1f - b - c;
            float y = a * x + b * _y1 + c * _y2;
            _y2 = _y1;
            _y1 = y;
            return y;
        }
    }
}
