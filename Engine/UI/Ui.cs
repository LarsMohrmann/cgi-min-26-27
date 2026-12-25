using System.Globalization;
using Engine.OpenGL;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Engine.UI;

public enum TextAlign { Left, Center, Right }

// The look of the UI: 9-slice graphics and colors. The button graphic should be light gray,
// it is tinted with the colors of the states.
public sealed class UiSkin
{
    public required NineSlice Panel { get; init; }
    public required NineSlice Button { get; init; }

    public Vector4 PanelColor { get; init; } = new(1.0f, 1.0f, 1.0f, 1.0f);
    public Vector4 ButtonColor { get; init; } = new(0.22f, 0.28f, 0.40f, 1.0f);
    public Vector4 HoverColor { get; init; } = new(0.30f, 0.38f, 0.55f, 1.0f);
    public Vector4 PressedColor { get; init; } = new(0.16f, 0.21f, 0.30f, 1.0f);
    public Vector4 AccentColor { get; init; } = new(0.30f, 0.65f, 1.0f, 1.0f);
    public Vector4 TextColor { get; init; } = new(0.95f, 0.96f, 1.0f, 1.0f);
    public float TextSize { get; init; } = 26.0f;
}

// Immediate mode UI (the idea of Dear ImGui): there are no button objects. Every frame the program
// simply asks "is there a button here, and was it clicked?":
//
//   ui.Begin(canvas, MouseState, ClientSize);                 // in Update
//   if (ui.Button(UiRect.At(Anchor.BottomRight, new(240, 64), new(20, 20)), "Start")) StartGame();
//   ui.Slider(UiRect.Row(100, 48, 20), "Exposure", ref exposure, 0, 4);
//   ui.End();
//
//   spriteBatch.Begin(canvas); ui.Draw(spriteBatch); spriteBatch.End();   // in Render
//
// The state lives in the program (exposure above), not in the UI. Begin..End handles the mouse and
// collects what has to be drawn (a "draw list"); Draw only draws it, so Render changes no state.
// The text of a widget identifies it (for the mouse): use different texts within one frame.
public sealed class Ui
{
    private enum CommandKind { NineSlice, Image, Text }

    // one entry of the draw list
    private readonly record struct Command(CommandKind Kind, Box2 Rect, Vector4 Color,
        NineSlice? Slice = null, Texture? Texture = null, string? Text = null, float TextSize = 0, TextStyle? Style = null);

    private readonly List<Command> _commands = new();

    // the rectangles of the open panels; UiRects are resolved relative to the innermost one
    private readonly Stack<Box2> _parents = new();

    // the widget the left mouse button was pressed on (as long as the button is held)
    private string? _activeId;

    private Vector2 _mouse;
    private bool _mouseDown, _mousePressed, _mouseReleased;

    public Ui(Font font, UiSkin skin)
    {
        Font = font ?? throw new ArgumentNullException(nameof(font));
        Skin = skin ?? throw new ArgumentNullException(nameof(skin));
    }

    public Font Font { get; set; }
    public UiSkin Skin { get; set; }

    // Draws the UI as if there were no mouse (nothing is highlighted), e.g. for screenshots: even an
    // invisible window knows where the mouse is.
    public bool IgnoreMouse { get; set; }

    // Mouse position in canvas units.
    public Vector2 MousePosition => _mouse;

    // Is the mouse over a panel or widget? (e.g. to ignore clicks into the 3D scene)
    public bool IsMouseOverUi { get; private set; }

    public void Begin(Canvas canvas, MouseState mouse, Vector2i clientSize)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(mouse);
        _commands.Clear();
        _parents.Clear();
        _parents.Push(canvas.Rect);
        IsMouseOverUi = false;

        _mouse = canvas.WindowToCanvas(mouse.Position, clientSize);
        _mouseDown = mouse.IsButtonDown(MouseButton.Left);
        _mousePressed = mouse.IsButtonPressed(MouseButton.Left);
        _mouseReleased = mouse.IsButtonReleased(MouseButton.Left);
        if (IgnoreMouse)
        {
            _mouse = new Vector2(float.NegativeInfinity);   // outside of every rectangle
            _mouseDown = _mousePressed = _mouseReleased = false;
        }
    }

    public void End()
    {
        if (_parents.Count != 1) throw new InvalidOperationException("BeginPanel without EndPanel.");
        if (!_mouseDown) _activeId = null;
    }

    // Draws the draw list of the last Begin..End. Call between SpriteBatch.Begin and End.
    public void Draw(SpriteBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        foreach (Command command in _commands)
        {
            switch (command.Kind)
            {
                case CommandKind.NineSlice:
                    batch.DrawNineSlice(command.Slice!, command.Rect, command.Color);
                    break;
                case CommandKind.Image:
                    batch.Draw(command.Texture!, command.Rect, command.Color);
                    break;
                case CommandKind.Text:
                    batch.DrawText(Font, command.Text!, command.Rect.Min, command.TextSize, command.Color, command.Style);
                    break;
            }
        }
    }

    // A panel with background; all elements until EndPanel are placed relative to it.
    public void BeginPanel(UiRect rect)
    {
        Box2 box = Place(rect);
        _commands.Add(new Command(CommandKind.NineSlice, box, Skin.PanelColor, Slice: Skin.Panel));
        if (box.ContainsInclusive(_mouse)) IsMouseOverUi = true;
        _parents.Push(box);
    }

    public void EndPanel()
    {
        if (_parents.Count <= 1) throw new InvalidOperationException("EndPanel without BeginPanel.");
        _parents.Pop();
    }

    // Text in a rectangle, vertically centered.
    public void Label(UiRect rect, string text, TextAlign align = TextAlign.Left, float? size = null,
                      Vector4? color = null, TextStyle? style = null)
    {
        AddText(Place(rect), text, align, size ?? Skin.TextSize, color ?? Skin.TextColor, style);
    }

    // A texture stretched to the rectangle.
    public void Image(UiRect rect, Texture texture, Vector4? color = null)
    {
        ArgumentNullException.ThrowIfNull(texture);
        _commands.Add(new Command(CommandKind.Image, Place(rect), color ?? Vector4.One, Texture: texture));
    }

    // true in the frame in which the button was clicked.
    public bool Button(UiRect rect, string text)
    {
        Box2 box = Place(rect);
        bool clicked = HandleMouse(text, box, out bool hover, out bool held);

        Vector4 color = held ? Skin.PressedColor : hover ? Skin.HoverColor : Skin.ButtonColor;
        _commands.Add(new Command(CommandKind.NineSlice, box, color, Slice: Skin.Button));
        AddText(box, text, TextAlign.Center, Skin.TextSize, Skin.TextColor, null);
        return clicked;
    }

    // A checkbox with text; true in the frame in which the value changed.
    public bool Toggle(UiRect rect, string text, ref bool value)
    {
        Box2 box = Place(rect);
        bool clicked = HandleMouse(text, box, out bool hover, out bool held);
        if (clicked) value = !value;

        // a square box at the left, filled with the accent color when switched on
        float boxSize = box.Size.Y * 0.75f;
        var check = new Box2(box.Min.X, box.Center.Y - boxSize / 2, box.Min.X + boxSize, box.Center.Y + boxSize / 2);
        Vector4 color = held ? Skin.PressedColor : hover ? Skin.HoverColor : Skin.ButtonColor;
        _commands.Add(new Command(CommandKind.NineSlice, check, color, Slice: Skin.Button));
        if (value)
        {
            float inset = boxSize * 0.22f;
            var mark = new Box2(check.Min + new Vector2(inset), check.Max - new Vector2(inset));
            _commands.Add(new Command(CommandKind.NineSlice, mark, Skin.AccentColor, Slice: Skin.Button));
        }

        var textBox = new Box2(check.Max.X + boxSize * 0.4f, box.Min.Y, box.Max.X, box.Max.Y);
        AddText(textBox, text, TextAlign.Left, Skin.TextSize, Skin.TextColor, null);
        return clicked;
    }

    // A horizontal slider between min and max that shows its value; true while the value changes.
    public bool Slider(UiRect rect, string text, ref float value, float min, float max, string format = "0.00")
    {
        Box2 box = Place(rect);
        HandleMouse(text, box, out bool hover, out bool held);

        float oldValue = value;
        if (held)
        {
            // the mouse position along the slider is the new value (0 = left edge, 1 = right edge)
            float t = Math.Clamp((_mouse.X - box.Min.X) / box.Size.X, 0.0f, 1.0f);
            value = min + t * (max - min);
        }

        // the track, the filled part up to the value, and the text on top
        Vector4 color = hover || held ? Skin.HoverColor : Skin.ButtonColor;
        _commands.Add(new Command(CommandKind.NineSlice, box, color, Slice: Skin.Button));
        float fill = Math.Clamp((value - min) / (max - min), 0.0f, 1.0f);
        if (fill > 0)
        {
            var filled = new Box2(box.Min, new Vector2(box.Min.X + fill * box.Size.X, box.Max.Y));
            _commands.Add(new Command(CommandKind.NineSlice, filled, Skin.AccentColor * new Vector4(1, 1, 1, 0.8f), Slice: Skin.Button));
        }
        AddText(box, $"{text}: {value.ToString(format, CultureInfo.InvariantCulture)}", TextAlign.Center, Skin.TextSize, Skin.TextColor, null);
        return value != oldValue;
    }

    private Box2 Place(UiRect rect) => rect.Resolve(_parents.Peek());

    // The mouse logic of all widgets: pressing the left button on a widget makes it "active" (it owns the
    // mouse until the button is released, even if the mouse leaves it - important for sliders).
    // A click = released while still over the widget it was pressed on.
    private bool HandleMouse(string id, Box2 box, out bool hover, out bool held)
    {
        hover = box.ContainsInclusive(_mouse) && (_activeId == null || _activeId == id);
        if (hover) IsMouseOverUi = true;
        if (hover && _mousePressed) _activeId = id;

        held = _activeId == id && _mouseDown;
        return _activeId == id && _mouseReleased && hover;
    }

    // Text aligned in a rectangle and vertically centered: a line is "size" high (see Font).
    private void AddText(Box2 box, string text, TextAlign align, float size, Vector4 color, TextStyle? style)
    {
        Vector2 textSize = Font.MeasureText(text, size);
        float x = align switch
        {
            TextAlign.Center => box.Center.X - textSize.X / 2,
            TextAlign.Right => box.Max.X - textSize.X,
            _ => box.Min.X
        };
        float y = box.Center.Y - textSize.Y / 2;
        _commands.Add(new Command(CommandKind.Text, new Box2(x, y, x + textSize.X, y + textSize.Y), color,
            Text: text, TextSize: size, Style: style));
    }
}
