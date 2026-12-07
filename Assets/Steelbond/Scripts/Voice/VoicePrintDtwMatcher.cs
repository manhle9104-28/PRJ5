using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Steelbond.Voice
{
    [Serializable]
    public class VoicePrintSample
    {
        public int FrameCount;
        public int BandCount = VoicePrintDtwMatcher.FeatureDim; // 32 = 16 Log-Mel + 16 Delta
        public float DurationSeconds;
        public float[] FlatFeatures; // Length = FrameCount * BandCount (L2-normalized per frame)
    }

    [Serializable]
    public class SavedVoiceActionRecord
    {
        public string ActionId;
        public string SpokenPhrase;
        public int[] ComboSteps;
        public List<VoicePrintSample> Samples = new List<VoicePrintSample>();
    }

    [Serializable]
    public class VoiceProfileDiskData
    {
        public int Version = 4;
        public string PreferredMicName = string.Empty;
        public float VoiceThreshold01 = 0.065f;
        public float NoiseFloor01 = 0.015f;
        public bool RapidChainMode = true;
        public List<SavedVoiceActionRecord> Actions = new List<SavedVoiceActionRecord>();
    }

    public struct AudioSignalQuality
    {
        public bool IsValidSpeech;
        public float ActiveDurationSeconds;
        public float PeakRms;
        public float MeanRms;
        public float SnrRatio;
        public float ZeroCrossingRate;
        public float SpectralFlatness;
        public int FirstActiveSample;
        public int ActiveSampleCount;
        public string RejectReason;
    }

    public struct DtwMatchResult
    {
        public bool Matched;
        public string ActionId;
        public float Confidence01;
        public float BestDistance;
        public float SecondBestDistance;
        public float Margin;
        public float ZScore;
        public string RejectionReason;
    }

    /// <summary>
    /// Wave 11 100% Offline Language-Independent Voice Print Matcher:
    /// - Pre-Emphasis + 512-pt Radix-2 FFT + 16-Band Log-Mel + 16-Band First-Order Delta (32-dim spectral velocity)
    /// - Utterance CMVN + per-frame L2 normalization
    /// - Sakoe-Chiba Band-Constrained DTW with +/-45% speaking-speed tolerance
    /// - Z-score & 2nd-best margin rejection to block unrelated out-of-vocabulary speech
    /// - Spectral Flatness + ZCR + Voiced Duration gate to reject keyboard clicks & broadband fan noise
    /// </summary>
    public class VoicePrintDtwMatcher
    {
        public const int SampleRate = 16000;
        public const int FftSize = 512;
        public const int HopSize = 256;
        public const int MelBands = 16;
        public const int FeatureDim = 32; // 16 Log-Mel + 16 Delta
        public const int MaxFeatureFrames = 64;
        public const int MaxSamplesPerAction = 3;

        private readonly float[] _hannWindow = new float[FftSize];
        private readonly float[][] _melFilterBank; // [MelBands][FftSize/2 + 1]
        private readonly float[] _fftReal = new float[FftSize];
        private readonly float[] _fftImag = new float[FftSize];
        private readonly float[] _powerSpec = new float[FftSize / 2 + 1];
        private readonly Dictionary<string, List<VoicePrintSample>> _samplesByAction =
            new Dictionary<string, List<VoicePrintSample>>(StringComparer.OrdinalIgnoreCase);

        // Reusable DTW DP & candidate distance scratch buffers (zero per-call GC)
        private readonly float[] _dtwPrev = new float[MaxFeatureFrames + 2];
        private readonly float[] _dtwCurr = new float[MaxFeatureFrames + 2];
        private readonly List<float> _candidateDistances = new List<float>(32);

        public VoicePrintDtwMatcher()
        {
            for (int i = 0; i < FftSize; i++)
            {
                _hannWindow[i] = 0.5f * (1f - Mathf.Cos(2f * Mathf.PI * i / (FftSize - 1)));
            }
            _melFilterBank = BuildMelFilterBank(SampleRate, FftSize, MelBands, 120f, 7200f);
        }

        public int TotalSampleCount
        {
            get
            {
                int total = 0;
                foreach (var kv in _samplesByAction)
                {
                    if (kv.Value != null) total += kv.Value.Count;
                }
                return total;
            }
        }

        public int GetSampleCount(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return 0;
            return _samplesByAction.TryGetValue(actionId, out var list) && list != null ? list.Count : 0;
        }

        public List<VoicePrintSample> GetSamples(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return null;
            return _samplesByAction.TryGetValue(actionId, out var list) ? list : null;
        }

        public void SetSamples(string actionId, List<VoicePrintSample> samples)
        {
            if (string.IsNullOrEmpty(actionId)) return;
            var clean = new List<VoicePrintSample>();
            if (samples != null)
            {
                for (int i = 0; i < samples.Count && clean.Count < MaxSamplesPerAction; i++)
                {
                    var s = samples[i];
                    if (s != null && s.FrameCount >= 4 && s.BandCount == FeatureDim &&
                        s.FlatFeatures != null && s.FlatFeatures.Length == s.FrameCount * FeatureDim)
                    {
                        clean.Add(s);
                    }
                }
            }
            _samplesByAction[actionId] = clean;
        }

        public int AddSample(string actionId, VoicePrintSample sample)
        {
            if (string.IsNullOrEmpty(actionId) || sample == null || sample.FrameCount < 4) return GetSampleCount(actionId);

            if (!_samplesByAction.TryGetValue(actionId, out var list) || list == null)
            {
                list = new List<VoicePrintSample>(MaxSamplesPerAction);
                _samplesByAction[actionId] = list;
            }

            if (list.Count >= MaxSamplesPerAction)
            {
                list.RemoveAt(0);
            }
            list.Add(sample);
            return list.Count;
        }

        public void ClearSamples(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return;
            if (_samplesByAction.TryGetValue(actionId, out var list) && list != null)
            {
                list.Clear();
            }
        }

        public void ClearAllSamples()
        {
            _samplesByAction.Clear();
        }

        /// <summary>
        /// Evaluates anti-click / speaker-bleed / broadband-noise quality on a raw 16kHz PCM slice:
        /// rejects sharp keyboard clicks (&lt;95-110ms), flat broadband noise (spectral flatness &gt; 0.72),
        /// high-frequency electrical/click ZCR (&gt; 0.48), low-SNR hum, or excessively long bumps (&gt; 1.45s).
        /// </summary>
        public AudioSignalQuality AnalyzeSignalQuality(
            float[] pcmSamples,
            int sampleCount,
            float noiseFloorRms,
            float minDurationSec = 0.105f,
            float maxDurationSec = 1.48f)
        {
            var q = new AudioSignalQuality { IsValidSpeech = false, RejectReason = string.Empty };
            if (pcmSamples == null || sampleCount < FftSize)
            {
                q.RejectReason = "Quá ngắn (<32ms)";
                return q;
            }

            int rawFrames = 1 + (sampleCount - FftSize) / HopSize;
            if (rawFrames < 3)
            {
                q.RejectReason = "Click ngắn (<64ms)";
                return q;
            }

            float[] frameRms = new float[rawFrames];
            float peakRms = 0f;
            for (int f = 0; f < rawFrames; f++)
            {
                int off = f * HopSize;
                double sumSq = 0.0;
                for (int i = 0; i < FftSize; i++)
                {
                    float s = pcmSamples[off + i];
                    sumSq += s * s;
                }
                float rms = Mathf.Sqrt((float)(sumSq / FftSize));
                frameRms[f] = rms;
                if (rms > peakRms) peakRms = rms;
            }

            float floor = Mathf.Max(noiseFloorRms, 0.002f);
            float vadThresh = Mathf.Max(floor * 1.55f, peakRms * 0.14f);
            vadThresh = Mathf.Max(vadThresh, 0.004f);

            int first = -1;
            int last = -1;
            float activeRmsSum = 0f;
            int activeRmsCnt = 0;

            for (int f = 0; f < rawFrames; f++)
            {
                if (frameRms[f] >= vadThresh)
                {
                    if (first < 0) first = f;
                    last = f;
                    activeRmsSum += frameRms[f];
                    activeRmsCnt++;
                }
            }

            q.PeakRms = peakRms;
            if (first < 0 || activeRmsCnt == 0)
            {
                q.RejectReason = "Không đủ năng lượng giọng";
                return q;
            }

            float meanRms = activeRmsSum / activeRmsCnt;
            q.MeanRms = meanRms;
            q.SnrRatio = meanRms / floor;

            int activeFrames = last - first + 1;
            // Measure strictly voiced span (excluding silence padding) so a 35ms keyboard click cannot fool duration!
            float voicedDuration = (activeFrames * HopSize) / (float)SampleRate;
            q.ActiveDurationSeconds = voicedDuration;

            int s0 = Mathf.Max(0, (first - 1) * HopSize);
            int s1 = Mathf.Min(sampleCount, (last + 1) * HopSize + FftSize);
            q.FirstActiveSample = s0;
            q.ActiveSampleCount = Mathf.Max(0, s1 - s0);

            if (voicedDuration < minDurationSec)
            {
                q.RejectReason = $"Click/tiếng động quá ngắn ({voicedDuration * 1000f:0}ms)";
                return q;
            }
            if (voicedDuration > maxDurationSec)
            {
                q.RejectReason = $"Nhiễu nền kéo dài ({voicedDuration:0.00}s)";
                return q;
            }
            if (q.SnrRatio < 1.75f || peakRms < 0.008f)
            {
                q.RejectReason = $"Tín hiệu yếu (SNR {q.SnrRatio:0.0}x)";
                return q;
            }

            // Compute Zero-Crossing Rate across active PCM span
            int crossings = 0;
            int zStart = first * HopSize;
            int zEnd = Mathf.Min(sampleCount - 1, last * HopSize + FftSize - 1);
            int zLen = Mathf.Max(1, zEnd - zStart);
            for (int i = zStart + 1; i <= zEnd; i++)
            {
                if ((pcmSamples[i] >= 0f && pcmSamples[i - 1] < 0f) ||
                    (pcmSamples[i] < 0f && pcmSamples[i - 1] >= 0f))
                {
                    crossings++;
                }
            }
            q.ZeroCrossingRate = crossings / (float)zLen;

            // Compute Welch-averaged Spectral Flatness across up to 12 evenly sampled active frames
            // (Eliminates single-frame periodogram variance: white noise -> ~0.88-0.95, voiced speech -> ~0.04-0.30!)
            int evalFrames = Mathf.Min(activeFrames, 12);
            int specBins = FftSize / 2 + 1;
            int binLow = 4;  // ~125 Hz
            int binHigh = specBins - 8; // ~7750 Hz
            int binSpan = Mathf.Max(1, binHigh - binLow + 1);

            for (int k = binLow; k <= binHigh; k++) _powerSpec[k] = 0f;

            for (int ef = 0; ef < evalFrames; ef++)
            {
                int fIdx = evalFrames == 1
                    ? first
                    : first + Mathf.RoundToInt(ef * ((activeFrames - 1) / (float)(evalFrames - 1)));
                int off = Mathf.Clamp(fIdx * HopSize, 0, sampleCount - FftSize);

                for (int i = 0; i < FftSize; i++)
                {
                    _fftReal[i] = pcmSamples[off + i] * _hannWindow[i];
                    _fftImag[i] = 0f;
                }
                ComputeRadix2Fft(_fftReal, _fftImag, FftSize);

                for (int k = binLow; k <= binHigh; k++)
                {
                    _powerSpec[k] += (_fftReal[k] * _fftReal[k] + _fftImag[k] * _fftImag[k]) / FftSize;
                }
            }

            double logSum = 0.0;
            double arithSum = 0.0;
            for (int k = binLow; k <= binHigh; k++)
            {
                double avgP = (_powerSpec[k] / evalFrames) + 1e-12;
                logSum += Math.Log(avgP);
                arithSum += avgP;
            }
            double geomMean = Math.Exp(logSum / binSpan);
            double arithMean = arithSum / binSpan;
            q.SpectralFlatness = (float)Math.Min(1.0, geomMean / Math.Max(arithMean, 1e-12));

            if (q.SpectralFlatness > 0.72f)
            {
                q.RejectReason = $"Nhiễu trắng/quạt gió (Flatness {q.SpectralFlatness:0.00})";
                return q;
            }
            if (q.ZeroCrossingRate > 0.48f)
            {
                q.RejectReason = $"Nhiễu cao tần/click (ZCR {q.ZeroCrossingRate:0.00})";
                return q;
            }

            q.IsValidSpeech = true;
            return q;
        }

        /// <summary>
        /// Extracts a VAD-trimmed, CMVN-normalized 32-dim (16 Log-Mel + 16 Delta) VoicePrintSample from 16kHz PCM.
        /// </summary>
        public VoicePrintSample ExtractVoicePrint(float[] pcmSamples, int sampleCount, float noiseFloorRms)
        {
            if (pcmSamples == null || sampleCount < FftSize) return null;

            int rawFrameCount = 1 + (sampleCount - FftSize) / HopSize;
            if (rawFrameCount < 4) return null;

            float[] frameRms = new float[rawFrameCount];
            float peakRms = 0f;
            for (int f = 0; f < rawFrameCount; f++)
            {
                int offset = f * HopSize;
                double sumSq = 0.0;
                for (int i = 0; i < FftSize; i++)
                {
                    float s = pcmSamples[offset + i];
                    sumSq += s * s;
                }
                float rms = Mathf.Sqrt((float)(sumSq / FftSize));
                frameRms[f] = rms;
                if (rms > peakRms) peakRms = rms;
            }

            float vadThresh = Mathf.Max(noiseFloorRms * 1.55f, peakRms * 0.14f);
            vadThresh = Mathf.Max(vadThresh, 0.004f);
            if (peakRms < vadThresh) return null;

            int firstFrame = -1;
            int lastFrame = -1;
            for (int f = 0; f < rawFrameCount; f++)
            {
                if (frameRms[f] >= vadThresh)
                {
                    if (firstFrame < 0) firstFrame = f;
                    lastFrame = f;
                }
            }

            if (firstFrame < 0) return null;
            firstFrame = Mathf.Max(0, firstFrame - 2);
            lastFrame = Mathf.Min(rawFrameCount - 1, lastFrame + 2);

            int activeFrames = lastFrame - firstFrame + 1;
            if (activeFrames < 4) return null;

            float activeDuration = (activeFrames * HopSize + FftSize) / (float)SampleRate;
            if (activeDuration < 0.095f) return null;

            int outFrames = Mathf.Min(activeFrames, MaxFeatureFrames);
            float[] mel = new float[outFrames * MelBands];

            for (int of = 0; of < outFrames; of++)
            {
                int srcFrame = outFrames == activeFrames
                    ? firstFrame + of
                    : firstFrame + Mathf.FloorToInt(of * (activeFrames / (float)outFrames));
                srcFrame = Mathf.Clamp(srcFrame, 0, rawFrameCount - 1);

                ExtractSingleFrameLogMel(pcmSamples, srcFrame * HopSize, mel, of * MelBands);
            }

            // Per-band Utterance CMVN across the 16 Log-Mel bands
            for (int b = 0; b < MelBands; b++)
            {
                float mean = 0f;
                for (int f = 0; f < outFrames; f++) mean += mel[f * MelBands + b];
                mean /= outFrames;

                float varSum = 0f;
                for (int f = 0; f < outFrames; f++)
                {
                    float d = mel[f * MelBands + b] - mean;
                    varSum += d * d;
                }
                float std = Mathf.Sqrt(varSum / outFrames) + 0.15f;

                for (int f = 0; f < outFrames; f++)
                {
                    mel[f * MelBands + b] = (mel[f * MelBands + b] - mean) / std;
                }
            }

            // Build 32-dim matrix: [16 Log-Mel | 16 First-Order Delta spectral velocity]
            float[] flat32 = new float[outFrames * FeatureDim];
            for (int f = 0; f < outFrames; f++)
            {
                int fPrev = Mathf.Max(0, f - 1);
                int fNext = Mathf.Min(outFrames - 1, f + 1);
                int dstRow = f * FeatureDim;
                int melRow = f * MelBands;
                int prevRow = fPrev * MelBands;
                int nextRow = fNext * MelBands;

                float normSq = 0f;
                for (int b = 0; b < MelBands; b++)
                {
                    float mVal = mel[melRow + b];
                    float dVal = 0.62f * (mel[nextRow + b] - mel[prevRow + b]);
                    flat32[dstRow + b] = mVal;
                    flat32[dstRow + MelBands + b] = dVal;
                    normSq += mVal * mVal + dVal * dVal;
                }

                float invNorm = normSq > 1e-6f ? 1f / Mathf.Sqrt(normSq) : 0f;
                for (int k = 0; k < FeatureDim; k++)
                {
                    flat32[dstRow + k] *= invNorm;
                }
            }

            return new VoicePrintSample
            {
                FrameCount = outFrames,
                BandCount = FeatureDim,
                DurationSeconds = activeDuration,
                FlatFeatures = flat32
            };
        }

        /// <summary>
        /// Matches an extracted 32-dim utterance against all stored VoicePrintSamples via +/-45% speed-tolerant DTW,
        /// with 2nd-best margin & Z-score ambiguity rejection.
        /// </summary>
        public DtwMatchResult MatchUtterance(VoicePrintSample liveSample, float minConfidence01 = 0.56f)
        {
            var result = new DtwMatchResult
            {
                Matched = false,
                Confidence01 = 0f,
                BestDistance = 99f,
                SecondBestDistance = 99f,
                RejectionReason = string.Empty
            };

            if (liveSample == null || liveSample.FrameCount < 4 || liveSample.BandCount != FeatureDim)
            {
                result.RejectionReason = "Mẫu rỗng";
                return result;
            }

            string bestAction = null;
            float bestDist = float.MaxValue;
            float secondBestDist = float.MaxValue;
            _candidateDistances.Clear();

            foreach (var kv in _samplesByAction)
            {
                var list = kv.Value;
                if (list == null || list.Count == 0) continue;

                float actionBest = float.MaxValue;
                for (int i = 0; i < list.Count; i++)
                {
                    float d = ComputeDtwDistance(liveSample, list[i]);
                    if (d < actionBest) actionBest = d;
                }

                if (actionBest < 50f)
                {
                    _candidateDistances.Add(actionBest);
                }

                if (actionBest < bestDist)
                {
                    secondBestDist = bestDist;
                    bestDist = actionBest;
                    bestAction = kv.Key;
                }
                else if (actionBest < secondBestDist)
                {
                    secondBestDist = actionBest;
                }
            }

            if (string.IsNullOrEmpty(bestAction) || bestDist > 1.9f)
            {
                result.RejectionReason = "Không khớp mẫu nào";
                return result;
            }

            // Compute Z-score separation across registered actions
            float zScore = 2.0f;
            if (_candidateDistances.Count >= 3)
            {
                float mean = 0f;
                for (int i = 0; i < _candidateDistances.Count; i++) mean += _candidateDistances[i];
                mean /= _candidateDistances.Count;

                float vSum = 0f;
                for (int i = 0; i < _candidateDistances.Count; i++)
                {
                    float diff = _candidateDistances[i] - mean;
                    vSum += diff * diff;
                }
                float std = Mathf.Sqrt(vSum / _candidateDistances.Count);
                zScore = std > 0.005f ? (mean - bestDist) / std : 0f;
            }

            float conf = Mathf.Clamp01(1f - (bestDist / 0.78f));
            float margin = secondBestDist < 10f ? Mathf.Max(0f, secondBestDist - bestDist) : 0.30f;

            result.ActionId = bestAction;
            result.BestDistance = bestDist;
            result.SecondBestDistance = secondBestDist;
            result.Confidence01 = conf;
            result.Margin = margin;
            result.ZScore = zScore;

            if (conf < minConfidence01)
            {
                result.RejectionReason = $"Độ khớp thấp ({conf * 100f:0}%)";
                return result;
            }

            // Reject ambiguous out-of-vocabulary speech where best and runner-up are nearly tied
            if (_candidateDistances.Count >= 2 && bestDist > 0.24f && margin < 0.032f)
            {
                result.RejectionReason = $"Lệnh mơ hồ (margin {margin:0.000})";
                return result;
            }

            if (_candidateDistances.Count >= 3 && bestDist > 0.28f && zScore < 0.75f)
            {
                result.RejectionReason = $"Ngoài tập lệnh (Z={zScore:0.00})";
                return result;
            }

            result.Matched = true;
            return result;
        }

        private float ComputeDtwDistance(VoicePrintSample a, VoicePrintSample b)
        {
            if (a == null || b == null || a.FlatFeatures == null || b.FlatFeatures == null) return 99f;
            if (a.BandCount != FeatureDim || b.BandCount != FeatureDim) return 99f;

            int n = a.FrameCount;
            int m = b.FrameCount;
            if (n < 4 || m < 4) return 99f;

            // +/-45% speaking-speed tolerance (speed 0.55x .. 1.45x -> ratio down to 0.42)
            float lenRatio = Mathf.Min(a.DurationSeconds, b.DurationSeconds) /
                             Mathf.Max(0.05f, Mathf.Max(a.DurationSeconds, b.DurationSeconds));
            if (lenRatio < 0.40f) return 99f;

            int band = Mathf.Max(12, Mathf.Abs(n - m) + Mathf.CeilToInt(Mathf.Max(n, m) * 0.30f));
            const float inf = 1e9f;

            for (int j = 0; j <= m; j++) _dtwPrev[j] = inf;
            _dtwPrev[0] = 0f;

            float[] featA = a.FlatFeatures;
            float[] featB = b.FlatFeatures;

            for (int i = 1; i <= n; i++)
            {
                int rowA = (i - 1) * FeatureDim;
                int jStart = Mathf.Max(1, i - band);
                int jEnd = Mathf.Min(m, i + band);

                for (int j = 0; j <= m; j++) _dtwCurr[j] = inf;

                for (int j = jStart; j <= jEnd; j++)
                {
                    int rowB = (j - 1) * FeatureDim;
                    float dot = 0f;
                    for (int k = 0; k < FeatureDim; k++)
                    {
                        dot += featA[rowA + k] * featB[rowB + k];
                    }
                    float cost = Mathf.Clamp(1f - dot, 0f, 2f);

                    float prevMin = _dtwPrev[j - 1];
                    if (_dtwPrev[j] < prevMin) prevMin = _dtwPrev[j];
                    if (_dtwCurr[j - 1] < prevMin) prevMin = _dtwCurr[j - 1];

                    _dtwCurr[j] = cost + prevMin;
                }

                for (int j = 0; j <= m; j++) _dtwPrev[j] = _dtwCurr[j];
            }

            float normalizedDist = _dtwPrev[m] / (n + m);
            float durPenalty = (1f - lenRatio) * 0.032f;
            return normalizedDist + durPenalty;
        }

        private void ExtractSingleFrameLogMel(float[] pcm, int offset, float[] dest, int destOffset)
        {
            float prev = offset > 0 ? pcm[offset - 1] : pcm[offset];
            for (int i = 0; i < FftSize; i++)
            {
                float cur = pcm[offset + i];
                float preEmph = cur - 0.95f * prev;
                prev = cur;
                _fftReal[i] = preEmph * _hannWindow[i];
                _fftImag[i] = 0f;
            }

            ComputeRadix2Fft(_fftReal, _fftImag, FftSize);

            int specBins = FftSize / 2 + 1;
            for (int k = 0; k < specBins; k++)
            {
                float re = _fftReal[k];
                float im = _fftImag[k];
                _powerSpec[k] = (re * re + im * im) / FftSize;
            }

            for (int b = 0; b < MelBands; b++)
            {
                float[] weights = _melFilterBank[b];
                float energy = 0f;
                for (int k = 0; k < specBins; k++)
                {
                    if (weights[k] > 0f) energy += _powerSpec[k] * weights[k];
                }
                dest[destOffset + b] = Mathf.Log(1f + energy * 120f);
            }
        }

        private static void ComputeRadix2Fft(float[] real, float[] imag, int n)
        {
            int j = 0;
            for (int i = 1; i < n; i++)
            {
                int bit = n >> 1;
                while ((j & bit) != 0)
                {
                    j ^= bit;
                    bit >>= 1;
                }
                j ^= bit;

                if (i < j)
                {
                    float tr = real[i]; real[i] = real[j]; real[j] = tr;
                    float ti = imag[i]; imag[i] = imag[j]; imag[j] = ti;
                }
            }

            for (int len = 2; len <= n; len <<= 1)
            {
                float ang = -2f * Mathf.PI / len;
                float wlenR = Mathf.Cos(ang);
                float wlenI = Mathf.Sin(ang);
                int half = len >> 1;

                for (int i = 0; i < n; i += len)
                {
                    float wr = 1f;
                    float wi = 0f;
                    for (int k = 0; k < half; k++)
                    {
                        int u = i + k;
                        int v = u + half;
                        float vr = real[v] * wr - imag[v] * wi;
                        float vi = real[v] * wi + imag[v] * wr;

                        real[v] = real[u] - vr;
                        imag[v] = imag[u] - vi;
                        real[u] += vr;
                        imag[u] += vi;

                        float nextWr = wr * wlenR - wi * wlenI;
                        wi = wr * wlenI + wi * wlenR;
                        wr = nextWr;
                    }
                }
            }
        }

        private static float[][] BuildMelFilterBank(int sampleRate, int fftSize, int numBands, float minHz, float maxHz)
        {
            float melMin = HzToMel(minHz);
            float melMax = HzToMel(maxHz);
            int specBins = fftSize / 2 + 1;

            int[] binPoints = new int[numBands + 2];
            for (int i = 0; i < binPoints.Length; i++)
            {
                float mel = Mathf.Lerp(melMin, melMax, i / (float)(numBands + 1));
                float hz = MelToHz(mel);
                binPoints[i] = Mathf.Clamp(Mathf.FloorToInt((fftSize + 1) * hz / sampleRate), 0, specBins - 1);
            }

            float[][] bank = new float[numBands][];
            for (int b = 0; b < numBands; b++)
            {
                bank[b] = new float[specBins];
                int left = binPoints[b];
                int center = Mathf.Max(left + 1, binPoints[b + 1]);
                int right = Mathf.Max(center + 1, binPoints[b + 2]);
                right = Mathf.Min(right, specBins - 1);

                for (int k = left; k < center && k < specBins; k++)
                {
                    bank[b][k] = (k - left) / (float)Mathf.Max(1, center - left);
                }
                for (int k = center; k <= right && k < specBins; k++)
                {
                    bank[b][k] = (right - k) / (float)Mathf.Max(1, right - center);
                }
                if (center < specBins && bank[b][center] <= 0f)
                {
                    bank[b][center] = 1f;
                }
            }

            return bank;
        }

        private static float HzToMel(float hz) => 2595f * Mathf.Log10(1f + hz / 700f);
        private static float MelToHz(float mel) => 700f * (Mathf.Pow(10f, mel / 2595f) - 1f);

        public static string DefaultProfilePath =>
            Path.Combine(Application.persistentDataPath, "steelbond_voice_profile.json");

        public static bool SaveProfileToDisk(VoiceProfileDiskData data, out string error)
        {
            error = string.Empty;
            try
            {
                string path = DefaultProfilePath;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                string json = JsonUtility.ToJson(data, true);
                File.WriteAllText(path, json);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static VoiceProfileDiskData LoadProfileFromDisk()
        {
            try
            {
                string path = DefaultProfilePath;
                if (!File.Exists(path)) return null;
                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json)) return null;
                return JsonUtility.FromJson<VoiceProfileDiskData>(json);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
