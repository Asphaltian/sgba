using Sandbox.UI;

namespace Emulotl;

public sealed class ButtonGlyph : Panel
{
	private const float Size = 36f;
	private const float KeyRadius = 7f;
	private const float KeyPadding = 10f;
	private const float FontSize = 23f;
	private const int FontWeight = 600;
	private const float LineWidth = 3f;
	private const string UnboundName = "?";

	[Parameter] public string Action { get; set; }

	private Texture _face;
	private Texture _source;
	private string _name;
	private float _scale;

	public override void Tick()
	{
		base.Tick();

		string name = Input.GetButtonOrigin( Action ) ?? UnboundName;
		Texture source = Input.GetGlyph( Action, InputGlyphSize.Small, false );
		if ( name == _name && source == _source && ScaleToScreen == _scale )
			return;

		_name = name;
		_source = source;
		_scale = ScaleToScreen;

		_face?.Dispose();
		_face = Input.UsingController ? DrawButton( name, source?.ResourcePath ?? string.Empty ) : DrawKey( name );
		Style.SetBackgroundImage( _face );
		Style.Width = _face.Width / _scale;
		Style.Height = _face.Height / _scale;
	}

	public override void OnDeleted()
	{
		base.OnDeleted();
		_face?.Dispose();
	}

	private Texture DrawKey( string name )
	{
		TextRendering.Scope text = TextFor( name );
		float height = MathF.Round( Size * _scale );
		float width = MathF.Max( height, MathF.Ceiling( text.Measure().x + KeyPadding * 2f * _scale ) );

		using var shape = new Bitmap( (int)width, (int)height );
		shape.SetFill( Color.White );
		shape.DrawRoundRect( shape.Rect, new Margin( KeyRadius * _scale ) );

		using var mark = new Bitmap( shape.Width, shape.Height );
		mark.DrawText( text, mark.Rect, TextFlag.Center | TextFlag.DontClip );
		return Cut( shape, mark );
	}

	private Texture DrawButton( string name, string source )
	{
		int size = (int)MathF.Round( Size * _scale );
		using var shape = new Bitmap( size, size );
		shape.SetFill( Color.White );
		shape.DrawCircle( shape.Center, size * 0.5f );

		using var mark = new Bitmap( size, size );
		mark.SetPen( Color.White, LineWidth * _scale );
		DrawMark( mark, name, source );
		return Cut( shape, mark );
	}

	private void DrawMark( Bitmap mark, string name, string source )
	{
		bool isPlayStation = source.Contains( "/playstation/" );
		switch ( name )
		{
			case nameof( GamepadCode.A ) when isPlayStation:
				DrawLine( mark, -6f, -6f, 6f, 6f );
				DrawLine( mark, -6f, 6f, 6f, -6f );
				break;
			case nameof( GamepadCode.B ) when isPlayStation:
				mark.DrawCircle( mark.Center, 7f * _scale );
				break;
			case nameof( GamepadCode.SwitchLeftMenu ) when isPlayStation:
				DrawLine( mark, 0f, -6f, 0f, 6f );
				DrawLine( mark, -8f, -4f, -4f, 5f );
				DrawLine( mark, 8f, -4f, 4f, 5f );
				break;
			case nameof( GamepadCode.SwitchLeftMenu ) when source.Contains( "/switch/" ):
				DrawLine( mark, -7.5f, 0f, 7.5f, 0f );
				break;
			case nameof( GamepadCode.SwitchLeftMenu ):
				mark.DrawLines( At( mark, -5f, 3f ), At( mark, -7.5f, 3f ), At( mark, -7.5f, -7f ), At( mark, 3f, -7f ), At( mark, 3f, -5f ) );
				mark.DrawRect( new Rect( At( mark, -2f, -2f ), new Vector2( 9.5f, 9f ) * _scale ) );
				break;
			default:
				mark.DrawText( TextFor( name ), mark.Rect, TextFlag.Center | TextFlag.DontClip );
				break;
		}
	}

	private void DrawLine( Bitmap mark, float x0, float y0, float x1, float y1 ) => mark.DrawLine( At( mark, x0, y0 ), At( mark, x1, y1 ) );

	private Vector2 At( Bitmap mark, float x, float y ) => mark.Center + new Vector2( x, y ) * _scale;

	private TextRendering.Scope TextFor( string name ) => new( name, Color.White, FontSize * _scale, UiFont.Family, FontWeight );

	private static Texture Cut( Bitmap shape, Bitmap mark )
	{
		Color[] pixels = shape.GetPixels();
		Color[] cut = mark.GetPixels();
		for ( int i = 0; i < pixels.Length; i++ )
			pixels[i] = Color.White.WithAlpha( pixels[i].a * (1f - cut[i].a) );

		shape.SetPixels( pixels );
		return shape.ToTexture( false );
	}
}
