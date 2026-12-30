using System;
using System.Linq;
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

        // Feminine vs masculine frame: distinct F0 and vocal tract length.
        var fem = VoiceIdentity.For("same", "adult", "feminine", height: 0.5, weight: 0.5);
        var masc = VoiceIdentity.For("same", "adult", "masculine", height: 0.5, weight: 0.5);
        Assert.True(fem.BaseF0 > masc.BaseF0 * 1.45f, $"Expected feminine F0 ({fem.BaseF0}) > 1.45x masculine ({masc.BaseF0})");
        Assert.True(fem.FormantScale > masc.FormantScale * 1.10f);

        // Larger build -> deeper voice & longer vocal tract.
        var small = VoiceIdentity.For("build", "adult", "masculine", height: 0.1, weight: 0.2, chest: 0.2, shoulders: 0.2);
        var large = VoiceIdentity.For("build", "adult", "masculine", height: 0.9, weight: 0.8, chest: 0.8, shoulders: 0.8);
        Assert.True(large.BaseF0 < small.BaseF0);
        Assert.True(large.FormantScale < small.FormantScale);

        // Life stages: infant > child > adult; elder slower & higher tremor than young adult.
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

        // Topic/tone/emotion/reaction mapping.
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
        foreach (var kind in Enum.GetValues<ProsodyKind>())
        {
            var plan = SpeechLanguage.Plan(kind, 42u + (uint)kind);
            var audio = VoiceSynth.Speak(voice, plan);
            Assert.True(audio.Pcm16.Length > VoiceSynth.DefaultSampleRate / 4);
            Assert.True(audio.DurationSec > 0.25f);

            // Check no clipping (peak below 32700) and real audible RMS energy.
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
            Assert.InRange(rms, 0.04, 0.45);

            // Mouth envelope follows loudness and covers the full duration.
            Assert.True(audio.Loudness.Length >= 10);
            Assert.True(audio.Loudness.Max() > 0.7f);
            Assert.True(audio.Loudness.Min() < 0.35f);
        }
    }

    [Fact]
    public void AllTenVoiceReactionsSynthesizeCleanly()
    {
        var voice = VoiceIdentity.For("adele", "adult", "feminine", height: 0.45, weight: 0.45);
        foreach (var kind in Enum.GetValues<VoiceReactionKind>())
        {
            var audio = VoiceSynth.Reaction(voice, kind, 77u + (uint)kind);
            Assert.True(audio.Pcm16.Length > VoiceSynth.DefaultSampleRate / 5, $"{kind} too short");
            int peak = audio.Pcm16.Max(s => Math.Abs((int)s));
            double rms = Math.Sqrt(audio.Pcm16.Average(s => (s / 32768.0) * (s / 32768.0)));
            Assert.True(peak < 32600, $"{kind} clipped: peak={peak}");
            Assert.True(rms > 0.025, $"{kind} silent: rms={rms}");
        }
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

        // Driving silence closes the mouth smoothly.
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
        // Basic spectral centroid/band check: /i/ has strong high-F2 (~2300 Hz), /u/ has low F1+F2 (<1100 Hz), /a/ has strong F1+F2 (~750-1350 Hz).
        var voice = VoiceIdentity.For("ref", "adult", "masculine", height: 0.5, weight: 0.5);
        var vi = VoiceSynth.Vowel(voice, "i", 0.5f);
        var vu = VoiceSynth.Vowel(voice, "u", 0.5f);
        var va = VoiceSynth.Vowel(voice, "a", 0.5f);

        double BandEnergy(SynthesizedVoice v, double loHz, double hiHz)
        {
            // Simple DFT energy in [loHz, hiHz] over the steady middle 1024 samples.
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

        // /i/ must have much more energy in F2 band (1900-2700 Hz) relative to low band than /u/.
        double ratioI = BandEnergy(vi, 1900, 2700) / (BandEnergy(vi, 200, 1200) + 1e-9);
        double ratioU = BandEnergy(vu, 1900, 2700) / (BandEnergy(vu, 200, 1200) + 1e-9);
        Assert.True(ratioI > ratioU * 3.0, $"Expected /i/ F2 ratio ({ratioI:F3}) >> /u/ ({ratioU:F3})");

        // /a/ must have much more energy in F1-F2 mid band (650-1500 Hz) relative to low-F1 (<500 Hz) than /u/.
        double ratioA = BandEnergy(va, 650, 1500) / (BandEnergy(va, 150, 500) + 1e-9);
        double ratioUa = BandEnergy(vu, 650, 1500) / (BandEnergy(vu, 150, 500) + 1e-9);
        Assert.True(ratioA > ratioUa * 2.0, $"Expected /a/ mid-band ratio ({ratioA:F3}) >> /u/ ({ratioUa:F3})");
    }
}
