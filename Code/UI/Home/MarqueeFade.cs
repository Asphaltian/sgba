using Sandbox.UI;

namespace Emulotl;

public sealed class MarqueeFade : Panel
{
	private const float FadeLength = 32f;

	private static readonly Color Surface = Color.White;

	public float Travelled { get; set; }
	public float Remaining { get; set; }

	public MarqueeFade()
	{
		Style.Position = PositionMode.Absolute;
		Style.Left = 0f;
		Style.Top = 0f;
		Style.Width = Length.Percent( 100 );
		Style.Height = Length.Percent( 100 );
		Style.PointerEvents = PointerEvents.None;
		Style.ZIndex = 1;
	}

	public override void OnDraw( Painter painter )
	{
		Rect bounds = painter.Bounds;
		float length = FadeLength * ScaleToScreen;
		float left = (MathF.Min( Travelled, Remaining ) / FadeLength).Clamp( 0f, 1f );

		using var scope = painter.Scope();
		painter.Stroke = Stroke.None;
		DrawEdge( painter, new Rect( bounds.Left, bounds.Top, length, bounds.Height ), bounds.Left, bounds.Left + length, left );
		DrawEdge( painter, new Rect( bounds.Right - length, bounds.Top, length, bounds.Height ), bounds.Right, bounds.Right - length, 1f );
	}

	private static void DrawEdge( Painter painter, Rect rect, float solid, float clear, float alpha )
	{
		painter.Fill = Fill.LinearGradient( new Vector2( solid, rect.Top ), new Vector2( clear, rect.Top ), Surface.WithAlpha( alpha ), Surface.WithAlpha( 0f ) );
		painter.Rect( rect );
	}
}
