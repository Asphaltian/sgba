using Sandbox.UI;

namespace Emulotl;

public sealed class ViewMoreCard : Panel
{
	private static readonly Color FaceColor = new( 0.98f, 0.985f, 0.995f, 0.98f );
	private static readonly Color IconColor = new( 0.22f, 0.24f, 0.28f, 1f );

	public override void OnDraw( Painter painter )
	{
		Rect bounds = painter.Bounds;
		float diameter = MathF.Min( bounds.Width, bounds.Height );
		if ( diameter <= 0f )
			return;

		painter.Stroke = Stroke.None;
		painter.Fill = FaceColor;
		painter.Circle( bounds.Center, diameter * 0.5f );

		float iconSize = diameter * 0.42f;
		float gap = iconSize * 0.1f;
		float cellSize = (iconSize - gap) * 0.5f;
		Vector2 origin = bounds.Center - iconSize * 0.5f;

		painter.Fill = Fill.None;
		painter.Stroke = Stroke.Solid( IconColor, diameter * 0.032f ).WithAlignment( Stroke.StrokeAlignment.Inside );
		for ( int row = 0; row < 2; row++ )
		{
			for ( int column = 0; column < 2; column++ )
			{
				var cell = origin + new Vector2( column, row ) * (cellSize + gap);
				painter.Rect( new Rect( cell, new Vector2( cellSize ) ), diameter * 0.018f );
			}
		}
	}
}
