using Godot;

namespace MelvorMods.Host;

internal static class Ui
{
    /// <summary>Opaque dark panel background so text stays readable over the game.</summary>
    public static StyleBoxFlat Solid() => new()
    {
        BgColor = new Color(0.09f, 0.10f, 0.13f, 1f),
        BorderColor = new Color(0.38f, 0.40f, 0.50f, 1f),
        BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
        CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
    };
}
