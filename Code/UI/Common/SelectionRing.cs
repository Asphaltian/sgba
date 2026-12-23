using Sandbox.UI;

namespace Emulotl;

public sealed class SelectionRing : Panel
{
	private const float SecondsPerTurn = 5.2f;
	private const float StrokeWidth = 6f;

	private static readonly Color Bright = new( 0.373f, 0.82f, 1f );
	private static readonly Color Base = new( 0.075f, 0.592f, 1f );
	private static readonly Color Deep = new( 0f, 0.357f, 1f );

	[Parameter] public bool Active { get; set; } = true;
	[Parameter] public float Gap { get; set; }
	[Parameter] public float Alpha { get; set; } = 1f;

	public SelectionRing()
	{
		Style.Position = PositionMode.Absolute;
		Style.Left = 0f;
		Style.Top = 0f;
		Style.Width = Length.Percent( 100 );
		Style.Height = Length.Percent( 100 );
		Style.PointerEvents = PointerEvents.None;
		Style.ZIndex = 2;
	}

	public override void OnDraw( Painter painter )
	{
		if ( !Active || Alpha <= 0f || Parent?.ComputedStyle is not { } style )
			return;

		float stroke = MathF.Max( 1f, MathF.Round( StrokeWidth * ScaleToScreen ) );
		float outset = Gap > 0f ? MathF.Round( Gap * ScaleToScreen ) + stroke : 0f;

		Rect border = Parent.Box.Rect;
		border.Position -= Box.Rect.Position;
		if ( border.Width <= stroke * 2f || border.Height <= stroke * 2f )
			return;

		using var scope = painter.Scope();
		painter.Opacity = Alpha;
		painter.Fill = Fill.None;
		painter.Stroke = Stroke.Solid( Fill.ConicGradient( -360f * (RealTime.Now / SecondsPerTurn % 1f) )
			.WithStop( 0f, Base )
			.WithStop( 0.14f, Bright )
			.WithStop( 0.28f, Base )
			.WithStop( 0.45f, Deep )
			.WithStop( 0.62f, Base )
			.WithStop( 0.78f, Bright )
			.WithStop( 1f, Base ), stroke ).WithAlignment( Stroke.StrokeAlignment.Inside );

		painter.Rect( border.Grow( outset ), new Painter.CornerRadii(
			Corner( style.BorderTopLeftRadius, border, outset ),
			Corner( style.BorderTopRightRadius, border, outset ),
			Corner( style.BorderBottomRightRadius, border, outset ),
			Corner( style.BorderBottomLeftRadius, border, outset ) ) );
	}

	private static Vector2 Corner( Length? radius, Rect border, float outset )
	{
		float limit = MathF.Min( border.Width, border.Height );
		float pixels = MathF.Min( radius?.GetPixels( limit ) ?? 0f, limit * 0.5f );
		return new Vector2( pixels > 0f ? pixels + outset : 0f );
	}
}
