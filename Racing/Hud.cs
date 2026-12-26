using Engine.UI;
using OpenTK.Mathematics;
using Painting;

namespace Racing;

// Draws all texts and the map on the screen: during the race, the results, and the menu.
internal sealed class Hud(Font font, Canvas canvas) : IDisposable
{
    private static readonly Vector4 White = Vector4.One, Yellow = new(1, 0.8f, 0.2f, 1), Green = new(0.4f, 1, 0.4f, 1), Gray = new(0.72f, 0.77f, 0.85f, 1);
    private static readonly Vector4 Panel = new(0.05f, 0.07f, 0.12f, 0.82f);
    private static readonly TextStyle Outline = new() { OutlineWidth = 0.18f };

    // on the map, in the order of the racers
    private static readonly Vector4[] CarColors =
        [new(0.95f, 0.15f, 0.1f, 1), new(0.25f, 0.45f, 1, 1), new(1, 0.8f, 0.2f, 1), new(0.2f, 0.75f, 0.35f, 1), new(0.6f, 0.35f, 0.85f, 1), new(0.15f, 0.75f, 0.72f, 1)];

    private readonly SpriteBatch _batch = new();

    public void DrawRace(Race race, Track track, string difficulty, bool botDrives, PaintingStyle style)
    {
        _batch.Begin(canvas);
        LapTimer timer = race.Player.Timer;
        Text($"LAP {Math.Min(timer.LapNumber, race.Laps)}/{race.Laps}", 40, 30, 44, Yellow);
        Text(LapTimer.Format(timer.Current), 40, 78, 64, White);
        Text($"last {LapTimer.Format(timer.Last)}    best {LapTimer.Format(timer.Best)}", 40, 150, 30, White);
        Text($"{race.PositionOf(race.Player)}", 40, 200, 120, Yellow);
        Text($"/ {race.Racers.Count}", 110, 262, 48, White);

        if (race.Phase == RacePhase.Countdown)
        {
            int count = (int)MathF.Ceiling((float)-race.Time);
            if (count <= 3) Centered($"{count}", canvas.Width / 2, 300, 260, Yellow);
        }
        else if (race.Time < 1.2) Centered("GO!", canvas.Width / 2, 300, 260, Green);
        else if (race.Phase == RacePhase.Finished) DrawResults(race, $"{track.Name}, {difficulty}");

        Right($"{MathF.Abs(race.Player.Car.Speed) * 3.6f:0}", canvas.Height - 170, 120, White);
        Right("km/h", canvas.Height - 62, 34, Yellow);
        if (botDrives) Text("test driver (B)", 40, canvas.Height - 100, 30, Yellow);
        Text($"V = look: {StyleName(style)}", 40, canvas.Height - 60, 30, White);

        DrawMap(track, new Vector2(canvas.Width - 160, 150), 230, race);
        _batch.End();
    }

    private void DrawResults(Race race, string title)
    {
        var center = new Vector2(canvas.Width / 2, 520);
        _batch.DrawRectangle(new Box2(center - new Vector2(420, 310), center + new Vector2(420, 310)), Panel);
        int place = race.PositionOf(race.Player);
        Centered(place == 1 ? "YOU WIN!" : $"FINISHED {place}.", center.X, 225, 84, Yellow);
        Centered(title, center.X, 318, 32, Gray);
        IReadOnlyList<Racer> standings = race.Standings;
        for (int i = 0; i < standings.Count; i++)
        {
            float y = 375 + i * 58;
            Vector4 color = standings[i].IsPlayer ? Yellow : White;
            _batch.DrawText(font, $"{i + 1}", new Vector2(center.X - 340, y), 44, color);
            _batch.DrawText(font, standings[i].Name, new Vector2(center.X - 260, y), 44, color);
            _batch.DrawText(font, LapTimer.Format(standings[i].FinishTime), new Vector2(center.X + 150, y), 44, color);
        }
        Centered("Enter = menu     R = race again", center.X, 755, 34, White);
    }

    public void DrawMenu(Menu menu, Track track, PaintingStyle style)
    {
        _batch.Begin(canvas);
        float left = canvas.Width / 2 - 800;
        _batch.DrawRectangle(new Box2(left, 110, left + 900, 970), Panel);
        Text("LOW POLY RACING", left + 60, 150, 92, Yellow);
        for (int row = 0; row < menu.RowCount; row++)
        {
            float y = 340 + row * 135;
            bool isSelected = row == menu.SelectedRow;
            if (isSelected) _batch.DrawRectangle(new Box2(left + 40, y - 14, left + 860, y + 106), new Vector4(1, 0.8f, 0.2f, 0.16f));
            Text(menu.Title(row), left + 70, y, 30, isSelected ? Yellow : Gray);
            Text(menu.Text(row), left + 130, y + 32, 58, White);
            if (!isSelected) continue;
            Text("<", left + 72, y + 32, 58, Yellow);
            Text(">", left + 790, y + 32, 58, Yellow);
        }
        Text("Enter = start", left + 70, 785, 54, Green);
        Text($"arrow keys = select     Escape = quit     V = look: {StyleName(style)}", left + 70, 880, 30, Gray);

        // the selected track
        _batch.DrawRectangle(new Box2(left + 940, 110, left + 1600, 800), Panel);
        DrawMap(track, new Vector2(left + 1270, 400), 500, null);
        Centered(FormattableString.Invariant($"{track.Name}, {track.Length / 1000:0.0} km"), left + 1270, 710, 44, White);
        _batch.End();
    }

    // The track from above, north is up; size: of the longer side on the screen
    private void DrawMap(Track track, Vector2 center, float size, Race? race)
    {
        (Vector2 min, Vector2 max) = track.Bounds;
        float scale = size / MathF.Max(max.X - min.X, max.Y - min.Y), dot = MathF.Max(1, size / 260);
        Vector2 ToMap(Vector3 p) => center + (p.Xz - (min + max) / 2) * scale;
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < track.PointCount; i += 2)
                Dot(ToMap(track.Point(i)), (pass == 0 ? 4.5f : 2.5f) * dot, pass == 0 ? new Vector4(0, 0, 0, 0.7f) : White);
        Dot(ToMap(track.Point(0)), 5 * dot, Yellow);
        if (race is null) return;
        for (int i = race.Racers.Count - 1; i >= 0; i--) Dot(ToMap(race.Racers[i].Car.Position), i == 0 ? 8 : 6, CarColors[i]);
    }

    private static string StyleName(PaintingStyle style) => style == PaintingStyle.None ? "normal" : style.ToString().ToLowerInvariant();

    private void Dot(Vector2 center, float size, Vector4 color) =>
        _batch.DrawRectangle(new Box2(center - new Vector2(size), center + new Vector2(size)), color);

    private void Text(string text, float x, float y, float size, Vector4 color) =>
        _batch.DrawText(font, text, new Vector2(x, y), size, color, Outline);

    private void Right(string text, float y, float size, Vector4 color) =>
        Text(text, canvas.Width - 40 - font.MeasureText(text, size).X, y, size, color);

    private void Centered(string text, float x, float y, float size, Vector4 color) =>
        Text(text, x - font.MeasureText(text, size).X / 2, y, size, color);

    public void Dispose() => _batch.Dispose();
}
