using Godot;

namespace Foundry;

/// <summary>Lightweight procedural engineer sprite; movement and collision are driven by Main.</summary>
public partial class PlayerCharacter : Node2D
{
    private Vector2 _facing = Vector2.Down;
    private double _walkClock;
    public bool Moving { get; private set; }

    public void SetMotion(Vector2 direction, double delta)
    {
        Moving = direction.LengthSquared() > 0.001f;
        if (Moving) { _facing = direction.Normalized(); _walkClock += delta * 11.0; }
        else _walkClock = 0;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float step = Moving ? Mathf.Sin((float)_walkClock) * 2.2f : 0;
        // Ground shadow and boots
        DrawEllipse(new Vector2(0, 10), new Vector2(10, 5), new Color(0, 0, 0, 0.28f));
        DrawRect(new Rect2(-7 + step, 2, 5, 7), new Color("#30343a"));
        DrawRect(new Rect2(2 - step, 2, 5, 7), new Color("#30343a"));
        // Backpack, body, head and helmet
        DrawRect(new Rect2(-10, -8, 20, 16), new Color("#394f43"));
        DrawRect(new Rect2(-8, -10, 16, 18), new Color("#b46b3f"));
        DrawRect(new Rect2(-7, -18, 14, 12), new Color("#e0b58a"));
        DrawRect(new Rect2(-9, -21, 18, 7), new Color("#d7a83e"));
        DrawRect(new Rect2(-7, -24, 14, 4), new Color("#edc95d"));
        Vector2 eye = _facing * 2.5f;
        DrawCircle(new Vector2(-3, -13) + eye, 1.1f, new Color("#252a2d"));
        DrawCircle(new Vector2(3, -13) + eye, 1.1f, new Color("#252a2d"));
        DrawRect(new Rect2(-10, -8, 20, 16), new Color(0, 0, 0, 0), false, 1);
    }

    private void DrawEllipse(Vector2 center, Vector2 radius, Color color)
    {
        DrawSetTransform(center, 0, radius);
        DrawCircle(Vector2.Zero, 1, color);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
