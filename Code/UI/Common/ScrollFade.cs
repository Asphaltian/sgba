using Sandbox.UI;

namespace Emulotl;

public sealed class ScrollFade : Panel
{
	public const float FadeLength = 48f;

	private static readonly Color Surface = new( 0.949f, 0.957f, 0.969f );

	public ScrollFade()
	{
		Style.Position = PositionMode.Absolute;
		Style.Left = 0f;
		Style.Top = 0f;
		Style.Width = Length.Percent( 100 );
		Style.Height = Length.Percent( 100 );
		Style.PointerEvents = PointerEvents.None;
		Style.ZIndex = 2;
	}

	public static void ShowRow( Panel list, int row, int count )
	{
		if ( !list.IsValid() )
			return;

		float view = list.Box.Rect.Height;
		float rowHeight = (list.ScrollSize.y + view) / count;
		float top = row * rowHeight;
		float scroll = list.ScrollOffset.y;
		float margin = FadeLength * list.ScaleToScreen;
		if ( rowHeight + margin * 2f < view )
			list.ScrollTo( new Vector2( 0f, scroll.Clamp( top + rowHeight + margin - view, top - margin ) ) );
	}

	public override void OnDraw( Painter painter )
	{
		int index = SiblingIndex;
		if ( index < 1 || Parent.GetChild( index - 1 ) is not { } scroll )
			return;

		Rect view = scroll.Box.Rect;
		view.Position -= Box.Rect.Position;
		float length = MathF.Round( FadeLength * ScaleToScreen );
		if ( length < 1f || view.Height < length * 2f )
			return;

		float above = (scroll.ScrollOffset.y / length).Clamp( 0f, 1f );
		float below = ((scroll.ScrollSize.y - scroll.ScrollOffset.y) / length).Clamp( 0f, 1f );
		using var scope = painter.Scope();
		painter.Stroke = Stroke.None;

		if ( above > 0f )
			DrawEdge( painter, new Rect( view.Left, view.Top, view.Width, length ), view.Top, view.Top + length, above );

		if ( below > 0f )
			DrawEdge( painter, new Rect( view.Left, view.Bottom - length, view.Width, length ), view.Bottom, view.Bottom - length, below );
	}

	private static void DrawEdge( Painter painter, Rect rect, float solid, float clear, float alpha )
	{
		painter.Fill = Fill.LinearGradient( new Vector2( rect.Left, solid ), new Vector2( rect.Left, clear ), Surface.WithAlpha( alpha ), Surface.WithAlpha( 0f ) );
		painter.Rect( rect );
	}
}
