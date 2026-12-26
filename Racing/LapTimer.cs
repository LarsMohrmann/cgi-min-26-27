namespace Racing;

// Measures the laps of one car. A lap only counts if the whole track was driven forwards.
internal sealed class LapTimer(Track track)
{
    private readonly List<double> _laps = new();
    private double _start = double.NaN;

    public IReadOnlyList<double> Laps => _laps;
    public double Current { get; private set; }
    public double? Last => _laps.Count > 0 ? _laps[^1] : null;
    public double? Best => _laps.Count > 0 ? _laps.Min() : null;
    public int LapNumber => _laps.Count + 1;

    public void Update(Car car, double time)
    {
        if (double.IsNaN(_start))
        {
            if (car.TotalDistance < 0) return;      // still in front of the start line
            _start = time;
        }
        Current = time - _start;
        if (car.TotalDistance < (double)track.Length * LapNumber) return;
        _laps.Add(Current);
        _start = time;
        Current = 0;
    }

    public static string Format(double? seconds) =>
        seconds is double s ? FormattableString.Invariant($"{(int)s / 60}:{s % 60:00.00}") : "-:--.--";
}
