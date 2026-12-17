using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Sentakki.Objects;
using static System.FormattableString;

namespace osu.Game.Rulesets.Sentakki.Beatmaps.Formats;

/// <summary>
/// Alternative simai encoder that encodes the chart in idiomatic simai, using the beats and divisor notation of simai.
///
/// This encoder lossy due to osu/sentakki hitobjects not necessarily lining up to subbeats perfectly due to mapper error or floating-point error.
/// In practice this is not noticable as all notes will have at most 5ms deviation from their true timing.
///
/// The resulting simai chart is fully compatible with Majdata and AstroDX.
/// </summary>
// ReSharper disable once UnusedMember.Global
public class QuantizedSimaiBeatmapEncoder : SimaiBeatmapEncoder
{
    public QuantizedSimaiBeatmapEncoder(IBeatmap<SentakkiHitObject> beatmap)
        : base(beatmap)
    {
    }

    private List<HitObject> getFinalHitObjects()
    {
        List<HitObject> hitobjects = [.. Beatmap.HitObjects];

        var slideGroups = hitobjects.OfType<Slide>().GroupBy(s => (s.Lane, s.StartTime)).ToList();

        foreach (var slideGroup in slideGroups)
        {
            foreach (var slide in slideGroup)
                hitobjects.Remove(slide);

            bool isBreak = slideGroup.Any(s => s.Break);
            bool isEx = slideGroup.Any(s => s.Ex);
            var tapType = slideGroup.Min(s => s.TapType);

            var slideBodies = slideGroup.SelectMany(s => s.SlideInfoList);
            var samples = slideGroup.SelectMany(s => s.Samples);

            hitobjects.Add(new Slide
            {
                StartTime = slideGroup.Key.StartTime,
                Lane = slideGroup.Key.Lane,
                Samples = [.. samples],
                SlideInfoList = [.. slideBodies],
                Break = isBreak,
                Ex = isEx,
                TapType = tapType
            });
        }

        return [.. hitobjects.OrderBy(s => s.StartTime)];
    }

    protected override string CreateSimaiChart()
    {
        if (Beatmap.HitObjects.Count == 0)
            return "E";

        List<IMaidataUnit> maidataUnits = [];
        var ho = getFinalHitObjects();

        var timingGroups =
            ho.GroupBy(h => h.StartTime)
              .Select(g => new
              {
                  Time = g.Key,
                  HitObjects = g.ToList()
              })
              .GroupBy(g => Beatmap.ControlPointInfo.TimingPointAt(g.Time)).Select(g => new
              {
                  TimingPoint = g.Key,
                  HitObjectGroups = g.ToList()
              }).OrderBy(g => g.TimingPoint.Time).ToList();

        double currentTime = 0;

        for (int i = 0; i < timingGroups.Count; ++i)
        {
            TimingControlPoint timingPoint = timingGroups[i].TimingPoint;

            var hitObjectGroups = timingGroups[i].HitObjectGroups;

            double bpm = timingPoint.BPM;

            double timeUntilTimingPoint = timingPoint.Time - currentTime;

            if (timeUntilTimingPoint > 0)
            {
                // First timing point, any time before this is lead in time
                if (i == 0)
                {
                    maidataUnits.Add(new BeatTimeUnit(timeUntilTimingPoint));
                    maidataUnits.Add(new BeatUnit());
                    currentTime = timingPoint.Time;
                }
                else
                {
                    var prevTimingPoint = timingGroups[i - 1].TimingPoint;
                    var beatsUntilTimingPoint = AsFraction(timeUntilTimingPoint, prevTimingPoint.BeatLength);

                    double accountedFor = (beatsUntilTimingPoint.wholes + beatsUntilTimingPoint.numerator / (double)beatsUntilTimingPoint.denominator) * prevTimingPoint.BeatLength;

                    maidataUnits.AddRange(generatePaddingBeats(beatsUntilTimingPoint));
                    currentTime += accountedFor;
                }
            }

            maidataUnits.Add(new BpmUnit(bpm));

            foreach (var hitObjectGroup in hitObjectGroups)
            {
                // Handle time before hitObject time
                double timeUntilCurrent = hitObjectGroup.Time - currentTime;

                var beatsUntilCurrent = AsFraction(timeUntilCurrent, timingPoint.BeatLength);

                maidataUnits.AddRange(generatePaddingBeats(beatsUntilCurrent));

                double accountedFor = (beatsUntilCurrent.wholes + beatsUntilCurrent.numerator / (double)beatsUntilCurrent.denominator) * timingPoint.BeatLength;

                currentTime += accountedFor;

                StringBuilder hitObjectGroupBuilder = new StringBuilder();

                var effectControlPoint = Beatmap.ControlPointInfo.EffectPointAt(hitObjectGroup.Time);

                // This is locked in
                for (int k = 0; k < hitObjectGroup.HitObjects.Count; ++k)
                {
                    var hitObject = hitObjectGroup.HitObjects[k];

                    string hitObjectString = hitObject switch
                    {
                        Tap t => TapToString(t),
                        Hold h => HoldToString(h),
                        Slide s => SlideToString(s),
                        Touch tc => TouchToString(tc, effectControlPoint.KiaiMode && Math.Abs(effectControlPoint.Time - tc.StartTime) < 5),
                        TouchHold th => TouchHoldToString(th, effectControlPoint.KiaiMode && Math.Abs(effectControlPoint.Time - th.EndTime) < 5),
                        _ => ""
                    };
                    hitObjectGroupBuilder.Append(hitObjectString);
                    if (k < hitObjectGroup.HitObjects.Count - 1)
                        hitObjectGroupBuilder.Append('/');
                }

                maidataUnits.Add(new HitObjectCollectionUnit(hitObjectGroupBuilder.ToString()));
            }
        }

        List<IMaidataUnit> cleanMaiDataUnits = [];
        double currentBpm = 0;
        int currentDivisor = 0;

        foreach (var unit in maidataUnits)
        {
            // We attempt to immediately discard redundant timing points
            switch (unit)
            {
                case BpmUnit b:
                    if (currentBpm == b.Bpm)
                        continue;

                    currentBpm = b.Bpm;
                    currentDivisor = 1;

                    break;

                case DivisorUnit d:
                    if (currentDivisor == d.Divisor)
                        continue;

                    currentDivisor = d.Divisor;
                    break;

                case BeatTimeUnit:
                    currentDivisor = 0;
                    currentBpm = 0;
                    break;
            }

            if (cleanMaiDataUnits.Count > 0 && cleanMaiDataUnits[^1] is HitObjectCollectionUnit previousHoc)
            {
                switch (unit)
                {
                    // Merge hitobject collections without a beat in between
                    // This may happen due to the notes being at less 5 ms away from each other, which is beyond the precision of this encoder, and therefore the encoder doesn't generate padding beats
                    case HitObjectCollectionUnit currentHoc:
                        cleanMaiDataUnits[^1] = new HitObjectCollectionUnit(
                            $"{previousHoc.CollectionString}/{currentHoc.CollectionString}"
                        );
                        continue;

                    // Ensure all timing units are before hitObject units
                    case DivisorUnit or BeatTimeUnit or BpmUnit:
                        cleanMaiDataUnits[^1] = unit;
                        cleanMaiDataUnits.Add(previousHoc);
                        continue;
                }
            }

            cleanMaiDataUnits.Add(unit);
        }

        StringBuilder maichartBuilder = new StringBuilder();
        foreach (var item in cleanMaiDataUnits)
            maichartBuilder.Append(item);

        maichartBuilder.Append(",\nE");

        return maichartBuilder.ToString();
    }

    private interface IMaidataUnit
    {
        string ToString();
    }

    private record struct BeatUnit : IMaidataUnit
    {
        public override readonly string ToString() => ",";
    }

    private readonly record struct BpmUnit(double Bpm) : IMaidataUnit
    {
        public override string ToString() => Invariant($"\n({Bpm})");
    }

    private readonly record struct DivisorUnit(int Divisor) : IMaidataUnit
    {
        public override string ToString() => Invariant($"\n{{{Divisor}}}");
    }

    // ReSharper disable once NotAccessedPositionalProperty.Local
    private readonly record struct BeatTimeUnit(double BeatLength) : IMaidataUnit
    {
        public override string ToString() => Invariant($"\n({tempo}){{{divisor}}}");

        private readonly double tempo = 60000 / BeatLength;
        private const int divisor = 4;
    }

    private readonly record struct HitObjectCollectionUnit(string CollectionString) : IMaidataUnit
    {
        public override string ToString() => CollectionString;
    }

    // Source: Algorithm To Convert A Decimal To A Fraction - John Kennedy (rkennedy@ix.netcom.com)
    // https://web.archive.org/web/20111027100847/http://homepage.smc.edu/kennedy_john/DEC2FRAC.pdf
    // Lightly adjusted to output whole numbers separately.
    // The accuracy is chosen so that the fraction will deviate from x by at most two decimal places.
    // x = interval / BeatLength, so in practice you wouldn't need too many decimal places
    public static (int wholes, int numerator, int denominator) AsFraction(double interval, double beatLength, double maxError = 1.0)
    {
        double x = interval / beatLength;

        if (x == 0)
            return (0, 0, 1);

        int sign = Math.Sign(x);
        x = Math.Abs(x);

        int n = (int)Math.Floor(x);
        x -= n;

        double maxFractionalError = maxError / beatLength;

        if (x < maxFractionalError) // 1 ms of error
            return new(sign * n, 0, 1);

        if ((x - 1) > -maxFractionalError)
            return (sign * (n + 1), 0, 1);

        double z = x;
        int previousDenominator = 0;
        int denominator = 1;
        int numerator;

        do
        {
            z = 1.0 / (z - (int)z);
            int temp = denominator;
            denominator = denominator * (int)z + previousDenominator;
            previousDenominator = temp;
            numerator = Convert.ToInt32(x * denominator);
        } while (Math.Abs(x - numerator / (double)denominator) > maxFractionalError && z != (int)z);

        return (n * sign, numerator * sign, denominator);
    }

    private List<IMaidataUnit> generatePaddingBeats((int wholes, int numerator, int denominator) fraction)
    {
        List<IMaidataUnit> result = [];

        if (fraction.wholes > 0)
        {
            result.Add(new DivisorUnit(4));

            for (int i = 0; i < fraction.wholes; ++i)
                result.Add(new BeatUnit());
        }

        if (fraction.numerator > 0)
        {
            result.Add(new DivisorUnit(fraction.denominator * 4));

            for (int i = 0; i < fraction.numerator; ++i)
                result.Add(new BeatUnit());
        }

        return result;
    }
}
