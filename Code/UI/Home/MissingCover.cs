using Sandbox.UI;

namespace Emulotl;

public sealed class MissingCover : Panel
{
	private const float DiscScale = 0.54f;
	private const float IconScale = 0.57f;

	private static readonly Color DiscColor = new( 0.933f, 0.933f, 0.933f, 0.95f );
	private static readonly Color IconColor = new( 0.365f, 0.373f, 0.4f );

	public override void OnDraw( Painter painter )
	{
		Rect bounds = painter.Bounds;
		float diameter = MathF.Round( MathF.Min( bounds.Width, bounds.Height ) * DiscScale );
		if ( diameter < 1f )
			return;

		painter.Stroke = Stroke.None;
		painter.Fill = DiscColor;
		painter.Circle( bounds.Center, diameter * 0.5f );

		painter.TextStyle = new TextStyle( "Material Icons", diameter * IconScale / ScaleToScreen, IconColor ) { Alignment = TextFlag.Center };
		painter.Text( "question_mark", bounds );
	}
}
