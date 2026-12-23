using Sandbox.UI;

namespace Emulotl;

public sealed class ViewMoreCard : Panel
{
	private const float PressSeconds = 0.3f;
	private const float SquareSeconds = 0.2f;
	private const float SquareDelay = 0.03f;
	private const float SquareDip = 0.3f;
	private const float RiseFraction = 0.15f;

	private static readonly Color FaceColor = new( 0.98f, 0.985f, 0.995f, 0.98f );
	private static readonly Color IconColor = new( 0.22f, 0.24f, 0.28f, 1f );
	private static readonly Color FlashColor = new( 0.6f, 0.62f, 0.66f, 0.98f );

	[Parameter] public bool Pressed { get; set; }

	private RealTimeSince _sincePressed = float.MaxValue;
	private bool _wasPressed;

	public override void Tick()
	{
		base.Tick();

		if ( Pressed && !_wasPressed )
			_sincePressed = 0f;

		_wasPressed = Pressed;
	}

	public override void OnDraw( Painter painter )
	{
		Rect bounds = painter.Bounds;
		float diameter = MathF.Min( bounds.Width, bounds.Height );
		if ( diameter <= 0f )
			return;

		painter.Stroke = Stroke.None;
		painter.Fill = Color.Lerp( FaceColor, FlashColor, Flash( _sincePressed ) );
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
				float size = cellSize * (1f - SquareDip * Dip( _sincePressed - (row * 2 + column) * SquareDelay ));
				var cell = origin + new Vector2( column, row ) * (cellSize + gap) + (cellSize - size) * 0.5f;
				painter.Rect( new Rect( cell, new Vector2( size ) ), diameter * 0.018f );
			}
		}
	}

	private static float Flash( float seconds )
	{
		float time = (seconds / PressSeconds).Clamp( 0f, 1f );
		return time < RiseFraction ? time / RiseFraction : 1f - (time - RiseFraction) / (1f - RiseFraction);
	}

	private static float Dip( float seconds )
	{
		float time = (seconds / SquareSeconds).Clamp( 0f, 1f );
		if ( time < RiseFraction )
			return time / RiseFraction;

		float fall = (time - RiseFraction) / (1f - RiseFraction);
		return (1f - fall) * (1f - fall);
	}
}
