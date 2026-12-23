namespace HybridSdfEngine.Render;

public sealed partial class FrameBudget
{
    private const string Adaptive = "$adaptive", Secondary = "$secondary";
    private readonly Dictionary<string, int> _reductions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _ineffective = new(StringComparer.Ordinal);
    private readonly Stack<string> _steps = new();
    private RenderProfile? _profile;
    private PassMetrics[] _passes = [];
    private int _availableSecondary, _trialFrames;
    private double _baseline, _trialMs;
    internal int QualityVersion { get; private set; }
    public int SecondaryReduction { get; private set; }
    public IReadOnlyList<PassMetrics> LastPasses => _passes;

    internal void Bind(RenderProfile profile)
    {
        if (ReferenceEquals(_profile, profile)) return;
        if (_profile != null) Reset();
        _profile = profile;
    }

    internal void Report(PassMetrics[] passes, int secondary)
    {
        _passes = passes;
        _availableSecondary = secondary;
    }

    internal int Quality(IRenderPass pass) =>
        Math.Max(0, pass.QualityLevels - 1 - _reductions.GetValueOrDefault(pass.Name));

    private void ResetPasses()
    {
        _reductions.Clear();
        _steps.Clear();
        _ineffective.Clear();
        _trialFrames = SecondaryReduction = _availableSecondary = 0;
        _passes = [];
        QualityVersion++;
    }

    private string? TraceControl(bool adaptive)
    {
        if (adaptive && AdaptivePercent > 0 && !_ineffective.Contains(Adaptive)) return Adaptive;
        return _availableSecondary > 0 && !_ineffective.Contains(Secondary) ? Secondary : null;
    }

    private string? MostExpensive(bool adaptive)
    {
        string? trace = TraceControl(adaptive);
        string? choice = _passes.Length == 0 ? trace : null;
        double max = 0;
        for (int i = 0; i < _passes.Length; i++)
        {
            var pass = _passes[i];
            if (pass.Milliseconds <= max) continue;
            string? candidate = pass.Quality > 0 ? pass.Name : null;
            if (i == 0 && _profile?.Passes[0] is TracePass) candidate = trace;
            if (candidate == null || _ineffective.Contains(candidate)) continue;
            max = pass.Milliseconds;
            choice = candidate;
        }
        return choice;
    }

    private bool ReducePass(bool adaptive, double renderMs)
    {
        var name = MostExpensive(adaptive);
        if (name == null) return false;
        LastDecision = BudgetDecision.ReducePass;
        DecisionPass = name;
        _steps.Push(name);
        Change(name, 1);
        _baseline = renderMs;
        _trialFrames = DownFrames;
        _trialMs = 0;
        return true;
    }

    // Undo an ineffective trial once, then try another control instead of oscillating.
    private bool CheckTrial(double renderMs)
    {
        if (_trialFrames == 0) return false;
        _trialMs += renderMs;
        DecisionPass = _steps.Peek();
        LastDecision = BudgetDecision.TrialRunning;
        if (--_trialFrames != 0) return false;
        LastDecision = BudgetDecision.TrialKept;
        if (_trialMs < _baseline * DownFrames) return false;
        LastDecision = BudgetDecision.TrialReverted;
        _ineffective.Add(DecisionPass);
        RestorePass();
        ClearStreaks();
        return true;
    }

    private void RestorePass()
    {
        if (_steps.TryPop(out var name)) Change(name, -1);
        else _ineffective.Clear();
    }

    private void Change(string name, int direction)
    {
        if (name == Adaptive) AdaptivePercent -= direction * AdaptiveStep;
        else if (name == Secondary) SecondaryReduction += direction;
        else _reductions[name] = _reductions.GetValueOrDefault(name) + direction;
        QualityVersion++;
    }
}
