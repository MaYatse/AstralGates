using HybridSdfEngine.SDF.Tracing;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AstralGates.Checks;

internal static partial class FrameBenchmarks
{
    private sealed class ComparisonReport : IDisposable
    {
        private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
        private readonly StreamWriter _frames, _summary;

        public ComparisonReport()
        {
            string run = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            string directory = Directory.CreateDirectory(Path.Combine("out", "benchmarks", run)).FullName;
            _frames = File.CreateText(Path.Combine(directory, "frames.jsonl"));
            _summary = File.CreateText(Path.Combine(directory, "summary.csv"));
            _summary.WriteLine("scene,profile,hz,diagnostics,outputWidth,outputHeight,warmup,frames,medianMs,p95Ms,late,worstFrame,worstMs,fps,finalScale,primary,secondary,shadows,steps,nodes,analytic,fields,normalFields,limits,shadowLimits,prepMs,intersectionWorkerMs,shadowWorkerMs,materialWorkerMs,finalRgbMae,finalGlassMae,finalRgbHash");
            Console.WriteLine($"Reports: {directory}");
            Console.WriteLine("scene             profile   Hz diagnostics median ms   P95 ms      late   worst frame    RGB MAE  glass MAE");
        }

        public void Write(Trial trial, Result result)
        {
            var scene = trial.Scene;
            foreach (var sample in result.Samples)
            {
                var item = new { Scene = scene.Name, trial.Profile, trial.Hz, trial.Diagnostics,
                    OutputWidth = scene.Width, OutputHeight = scene.Height, Sample = sample };
                _frames.WriteLine(JsonSerializer.Serialize(item, Json));
            }
            _frames.Flush();

            var rows = result.Samples[trial.Skip..];
            var ordered = rows.OrderBy(r => r.Cost.TotalMs).ToArray();
            double median = (ordered[(rows.Length - 1) / 2].Cost.TotalMs + ordered[rows.Length / 2].Cost.TotalMs) / 2;
            double p95 = ordered[(int)Math.Ceiling(rows.Length * 0.95) - 1].Cost.TotalMs;
            int late = rows.Count(r => r.Cost.TotalMs > FrameBudget.DefaultTargetMs);
            var worst = ordered[^1];
            string ratio = $"{late}/{rows.Length}";
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{scene.Name,-17} {trial.Profile,-9} {trial.Hz,2} {trial.Diagnostics,-11} {median,8:F3} {p95,8:F3} {ratio,9} {worst.Frame,13} {result.Error?.Rgb,10:F6} {result.Error?.Glass,10:F6}"));

            var rays = rows.Where(r => r.Rays.HasValue).Select(r => r.Rays!.Value).ToArray();
            double? Mean(Func<TraceSnapshot, long> selector) =>
                rays.Length == 0 ? null : rays.Average(selector);
            bool timers = trial.Diagnostics == Instrumentation.Timings;
            object?[] fields = [
                scene.Name, trial.Profile, trial.Hz, trial.Diagnostics, scene.Width, scene.Height,
                trial.Skip, rows.Length, median, p95, late, worst.Frame, worst.Cost.TotalMs, rows.Length / result.Seconds,
                rows[^1].Applied.Scale, Mean(r => r.Primary), Mean(r => r.Secondary), Mean(r => r.Shadows),
                Mean(r => r.SdfSteps), Mean(r => r.BvhNodes), Mean(r => r.AnalyticTests), Mean(r => r.FieldCalls),
                Mean(r => r.NormalFieldCalls), Mean(r => r.StepLimits),
                Mean(r => r.ShadowStepLimits), rows.Average(r => r.Cost.PrepareMs),
                timers ? rays.Average(r => r.IntersectionMs) : null, timers ? rays.Average(r => r.ShadowMs) : null,
                timers ? rays.Average(r => r.MaterialMs) : null, result.Error?.Rgb, result.Error?.Glass, result.Hash
            ];
            _summary.WriteLine(string.Join(',', fields.Select(f => Convert.ToString(f, CultureInfo.InvariantCulture))));
            _summary.Flush();
        }

        public void Dispose()
        {
            _frames.Dispose();
            _summary.Dispose();
        }
    }
}
