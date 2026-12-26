namespace Racing;

// The menu before the race: a few rows with choices. It only knows what is selected; Hud.cs draws it and
// RacingGame.cs asks the keyboard.
internal sealed class Menu(params (string Title, string[] Choices)[] rows)
{
    private readonly int[] _choice = new int[rows.Length];

    public int RowCount => rows.Length;
    public int SelectedRow { get; private set; }

    public string Title(int row) => rows[row].Title;
    public string Text(int row) => rows[row].Choices[_choice[row]];

    // The number of the selected choice of a row
    public int this[int row]
    {
        get => _choice[row];
        set => _choice[row] = Math.Clamp(value, 0, rows[row].Choices.Length - 1);
    }

    // After the last row comes the first one again, the same for the choices
    public void MoveRow(int step) => SelectedRow = (SelectedRow + step + rows.Length) % rows.Length;

    public void Change(int step)
    {
        int count = rows[SelectedRow].Choices.Length;
        _choice[SelectedRow] = (_choice[SelectedRow] + step + count) % count;
    }
}
