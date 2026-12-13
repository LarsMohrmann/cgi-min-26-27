using Engine.OpenGL;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace Engine.UI;

// Draws many textured rectangles (quads) in 2D with few draw calls: sprites, 9-slice graphics and text.
// Draw... only collects the four corners of each quad in a list. Only when the texture (or the text
// style) changes, the list is full or End() is called, all collected quads go to the GPU together in
// one draw call ("batching"). A text with 500 letters is one draw call instead of 500.
//
//   batch.Begin(canvas);
//   batch.Draw(texture, rect, color);
//   batch.DrawText(font, "Hello", position, 40, color);
//   batch.End();
//
// Positions and sizes are in canvas units (see Canvas), origin top left, y down.
// Draw after the 3D image is finished (after DeferredRendering.EndFrame()): the UI must not be tone
// mapped, get bloom or be blurred by FXAA. The colors are written unchanged (no gamma correction).
//
// The SpriteBatch does not use the OpenGlRenderer: its vertices change every frame (dynamic buffer),
// a Mesh is created once and never changes.
public sealed class SpriteBatch : IDisposable
{
    // per vertex: position (2), texture coordinate (2), color (4)
    private const int FloatsPerVertex = 8;

    private readonly ShaderProgram _spriteShader;
    private readonly ShaderProgram _textShader;
    private readonly Texture _whitePixel = Texture.FromColor(255, 255, 255);
    private readonly int _maxQuads;
    private readonly float[] _vertices;
    private int _vertexArray;
    private int _vertexBuffer;
    private int _indexBuffer;

    // what all quads in the list have in common: only quads with the same state can be drawn together
    private readonly record struct BatchState(Texture Texture, bool IsText, float OutlineWidth, Vector4 OutlineColor, float Softness);

    private BatchState? _state;
    private int _quadCount;
    private Canvas? _canvas;

    // Number of draw calls between the last Begin and End (to see what batching saves).
    public int DrawCalls { get; private set; }

    public SpriteBatch(int maxQuads = 4096)
    {
        _maxQuads = maxQuads;
        _vertices = new float[maxQuads * 4 * FloatsPerVertex];
        _spriteShader = ShaderSource.FromEmbeddedResources(typeof(SpriteBatch), "sprite.vert.glsl", "sprite.frag.glsl").Compile();
        _textShader = ShaderSource.FromEmbeddedResources(typeof(SpriteBatch), "sprite.vert.glsl", "sdf_text.frag.glsl").Compile();

        // the indices never change: two triangles per quad (0, 1, 2 and 2, 3, 0)
        var indices = new uint[maxQuads * 6];
        for (uint quad = 0; quad < maxQuads; quad++)
        {
            uint first = quad * 4;
            indices[quad * 6 + 0] = first;
            indices[quad * 6 + 1] = first + 1;
            indices[quad * 6 + 2] = first + 2;
            indices[quad * 6 + 3] = first + 2;
            indices[quad * 6 + 4] = first + 3;
            indices[quad * 6 + 5] = first;
        }

        _vertexArray = GL.GenVertexArray();
        _vertexBuffer = GL.GenBuffer();
        _indexBuffer = GL.GenBuffer();
        GL.BindVertexArray(_vertexArray);

        // DynamicDraw: the content is replaced every frame
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vertexBuffer);
        GL.BufferData(BufferTarget.ArrayBuffer, _vertices.Length * sizeof(float), IntPtr.Zero, BufferUsageHint.DynamicDraw);
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, _indexBuffer);
        GL.BufferData(BufferTarget.ElementArrayBuffer, indices.Length * sizeof(uint), indices, BufferUsageHint.StaticDraw);

        int stride = FloatsPerVertex * sizeof(float);
        GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, stride, 0);
        GL.EnableVertexAttribArray(0);
        GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, stride, 2 * sizeof(float));
        GL.EnableVertexAttribArray(1);
        GL.VertexAttribPointer(2, 4, VertexAttribPointerType.Float, false, stride, 4 * sizeof(float));
        GL.EnableVertexAttribArray(2);

        GL.BindVertexArray(0);
        GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
    }

    // Starts drawing onto the screen: 2D, alpha blending, no depth test.
    public void Begin(Canvas canvas)
    {
        _canvas = canvas ?? throw new ArgumentNullException(nameof(canvas));
        _quadCount = 0;
        _state = null;
        DrawCalls = 0;

        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        GL.Viewport(0, 0, canvas.FramebufferWidth, canvas.FramebufferHeight);
        GL.Disable(EnableCap.DepthTest);
        GL.Disable(EnableCap.CullFace);     // the y axis points down: the quads are seen from the back
        GL.Enable(EnableCap.Blend);
        GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
    }

    // Draws the rest and restores the 3D state of the renderer.
    public void End()
    {
        Flush();
        _canvas = null;
        GL.Disable(EnableCap.Blend);
        GL.Enable(EnableCap.DepthTest);
        GL.Enable(EnableCap.CullFace);
    }

    // The whole texture into a rectangle.
    public void Draw(Texture texture, Box2 rect, Vector4 color)
    {
        ArgumentNullException.ThrowIfNull(texture);
        Draw(texture, rect, new Box2(0, 0, texture.Width, texture.Height), color);
    }

    // A part of the texture (source, in texture pixels, origin top left as in an image editor) into a rectangle.
    // This is how single images are taken from a sprite sheet.
    public void Draw(Texture texture, Box2 rect, Box2 source, Vector4 color)
    {
        ArgumentNullException.ThrowIfNull(texture);
        AddQuad(new BatchState(texture, false, 0, Vector4.Zero, 0), rect, source, color);
    }

    // A rectangle in one color.
    public void DrawRectangle(Box2 rect, Vector4 color) => Draw(_whitePixel, rect, color);

    // A 9-slice graphic stretched to the rectangle: 9 quads (see NineSlice).
    public void DrawNineSlice(NineSlice slice, Box2 rect, Vector4 color)
    {
        ArgumentNullException.ThrowIfNull(slice);
        Texture texture = slice.Texture;

        // the borders on the canvas; if the rectangle is too small for them, they are made smaller
        float left = slice.Left * slice.BorderScale, right = slice.Right * slice.BorderScale;
        float top = slice.Top * slice.BorderScale, bottom = slice.Bottom * slice.BorderScale;
        float shrinkX = Math.Min(1.0f, rect.Size.X / Math.Max(left + right, 0.0001f));
        float shrinkY = Math.Min(1.0f, rect.Size.Y / Math.Max(top + bottom, 0.0001f));

        // the four cut positions on the canvas and in the texture, horizontally and vertically
        float[] x = [rect.Min.X, rect.Min.X + left * shrinkX, rect.Max.X - right * shrinkX, rect.Max.X];
        float[] y = [rect.Min.Y, rect.Min.Y + top * shrinkY, rect.Max.Y - bottom * shrinkY, rect.Max.Y];
        float[] u = [0, slice.Left, texture.Width - slice.Right, texture.Width];
        float[] v = [0, slice.Top, texture.Height - slice.Bottom, texture.Height];

        for (int row = 0; row < 3; row++)
            for (int column = 0; column < 3; column++)
            {
                var part = new Box2(x[column], y[row], x[column + 1], y[row + 1]);
                var source = new Box2(u[column], v[row], u[column + 1], v[row + 1]);
                Draw(texture, part, source, color);
            }
    }

    // Text at a position (top left corner of the first line); '\n' starts a new line.
    // size = height of the letters in canvas units (see Font).
    public void DrawText(Font font, string text, Vector2 position, float size, Vector4 color, TextStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(text);

        // the shadow is the same text, moved, in the shadow color and blurred, drawn first (= behind)
        if (style != null && style.ShadowOffset != Vector2.Zero)
        {
            var shadowState = new BatchState(font.Atlas, true, style.OutlineWidth, style.ShadowColor, style.ShadowSoftness);
            AddText(font, text, position + style.ShadowOffset, size, style.ShadowColor, shadowState);
        }

        var state = new BatchState(font.Atlas, true, style?.OutlineWidth ?? 0, style?.OutlineColor ?? Vector4.Zero, 0);
        AddText(font, text, position, size, color, state);
    }

    private void AddText(Font font, string text, Vector2 position, float size, Vector4 color, BatchState state)
    {
        // the pen moves along the baseline, which is "Ascent" below the top of the line
        var pen = new Vector2(position.X, position.Y + font.Ascent * size);
        for (int i = 0; i < text.Length; i++)
        {
            char character = text[i];
            if (character == '\n')
            {
                pen = new Vector2(position.X, pen.Y + font.GetLineHeight(size));
                continue;
            }

            Font.Glyph glyph = font.GetGlyph(character);
            if (glyph.Size.X > 0)   // a space only moves the pen
            {
                Vector2 topLeft = pen + glyph.Offset * size;
                AddQuad(state, new Box2(topLeft, topLeft + glyph.Size * size), glyph.AtlasRect, color);
            }
            pen.X += glyph.Advance * size;
            if (i + 1 < text.Length) pen.X += font.GetKerning(character, text[i + 1]) * size;
        }
    }

    private void AddQuad(BatchState state, Box2 rect, Box2 source, Vector4 color)
    {
        if (_canvas == null) throw new InvalidOperationException("Call Begin() first.");

        // another texture or style: first draw what has been collected so far
        if (_state != state || _quadCount == _maxQuads) Flush();
        _state = state;

        // texture pixels (origin top left) -> texture coordinates (0..1, origin bottom left,
        // because the textures are flipped on load)
        Texture texture = state.Texture;
        float u0 = source.Min.X / texture.Width, u1 = source.Max.X / texture.Width;
        float vTop = 1.0f - source.Min.Y / texture.Height, vBottom = 1.0f - source.Max.Y / texture.Height;

        int i = _quadCount * 4 * FloatsPerVertex;
        WriteVertex(ref i, rect.Min.X, rect.Min.Y, u0, vTop, color);       // top left
        WriteVertex(ref i, rect.Min.X, rect.Max.Y, u0, vBottom, color);    // bottom left
        WriteVertex(ref i, rect.Max.X, rect.Max.Y, u1, vBottom, color);    // bottom right
        WriteVertex(ref i, rect.Max.X, rect.Min.Y, u1, vTop, color);       // top right
        _quadCount++;
    }

    private void WriteVertex(ref int i, float x, float y, float u, float v, Vector4 color)
    {
        _vertices[i++] = x;
        _vertices[i++] = y;
        _vertices[i++] = u;
        _vertices[i++] = v;
        _vertices[i++] = color.X;
        _vertices[i++] = color.Y;
        _vertices[i++] = color.Z;
        _vertices[i++] = color.W;
    }

    // One draw call for all collected quads.
    private void Flush()
    {
        if (_quadCount == 0 || _state is not BatchState state || _canvas == null) return;

        ShaderProgram shader = state.IsText ? _textShader : _spriteShader;
        shader.Use();
        shader.SetMatrix4("uProjection", _canvas.ProjectionMatrix);
        if (state.IsText)
        {
            shader.SetTexture("uFontAtlas", state.Texture, 0);
            shader.SetFloat("uOutlineWidth", state.OutlineWidth);
            shader.SetVector4("uOutlineColor", state.OutlineColor);
            shader.SetFloat("uSoftness", state.Softness);
        }
        else
        {
            shader.SetTexture("uTexture", state.Texture, 0);
        }

        // only the used part of the vertex buffer is replaced
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vertexBuffer);
        GL.BufferSubData(BufferTarget.ArrayBuffer, IntPtr.Zero, _quadCount * 4 * FloatsPerVertex * sizeof(float), _vertices);
        GL.BindBuffer(BufferTarget.ArrayBuffer, 0);

        GL.BindVertexArray(_vertexArray);
        GL.DrawElements(PrimitiveType.Triangles, _quadCount * 6, DrawElementsType.UnsignedInt, 0);
        GL.BindVertexArray(0);

        DrawCalls++;
        _quadCount = 0;
    }

    public void Dispose()
    {
        _spriteShader.Dispose();
        _textShader.Dispose();
        _whitePixel.Dispose();
        if (_indexBuffer != 0) GL.DeleteBuffer(_indexBuffer);
        if (_vertexBuffer != 0) GL.DeleteBuffer(_vertexBuffer);
        if (_vertexArray != 0) GL.DeleteVertexArray(_vertexArray);
        _indexBuffer = _vertexBuffer = _vertexArray = 0;
    }
}
