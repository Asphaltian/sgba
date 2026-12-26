using Sandbox.UI;

namespace Emulotl;

public sealed class ButtonGlyph : Panel
{
	private const float Size = 36f;
	private const float KeyRadius = 7f;
	private const float KeyPadding = 10f;
	private const float LetterSize = 25f;
	private const float WordSize = 20f;
	private const float StickLetterSize = 18f;
	private const int FontWeight = 600;
	private const float LineWidth = 3f;
	private const float Gamma = 2.2f;
	private const string UnboundName = "?";

	private enum Vendor
	{
		Xbox,
		PlayStation,
		Nintendo,
	}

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
		using Bitmap face = Input.UsingController ? DrawButton( name, GetVendor( source?.ResourcePath ?? string.Empty ) ) : DrawKey( name );
		_face = ToTexture( face );
		Style.SetBackgroundImage( _face );
		Style.Width = _face.Width / _scale;
		Style.Height = _face.Height / _scale;
	}

	public override void OnDeleted()
	{
		base.OnDeleted();
		_face?.Dispose();
	}

	private static Vendor GetVendor( string source ) => source.Contains( "/playstation/" ) ? Vendor.PlayStation : source.Contains( "/switch/" ) ? Vendor.Nintendo : Vendor.Xbox;

	private static Vector2 GetDirection( string name ) => name switch
	{
		"Up" or nameof( GamepadCode.DpadNorth ) => new Vector2( 0f, -1f ),
		"Down" or nameof( GamepadCode.DpadSouth ) => new Vector2( 0f, 1f ),
		"Left" or nameof( GamepadCode.DpadWest ) => new Vector2( -1f, 0f ),
		"Right" or nameof( GamepadCode.DpadEast ) => new Vector2( 1f, 0f ),
		_ => Vector2.Zero,
	};

	private Bitmap DrawKey( string name )
	{
		Vector2 direction = GetDirection( name );
		TextRendering.Scope text = TextFor( name, name.Length > 1 ? WordSize : LetterSize );
		float height = MathF.Round( Size * _scale );
		float width = direction != Vector2.Zero ? height : MathF.Max( height, MathF.Ceiling( text.Measure().x + KeyPadding * 2f * _scale ) );

		Bitmap face = new( (int)width, (int)height );
		face.SetFill( Color.White );
		face.DrawRoundRect( face.Rect, new Margin( KeyRadius * _scale ) );

		if ( direction != Vector2.Zero )
			DrawTriangle( face, Vector2.Zero, direction, 14f );
		else
			face.DrawText( text, face.Rect, TextFlag.Center | TextFlag.DontClip );
		return face;
	}

	private Bitmap DrawButton( string name, Vendor vendor )
	{
		int size = (int)MathF.Round( Size * _scale );
		Bitmap face = new( size, size );
		face.SetFill( Color.White );
		switch ( name )
		{
			case nameof( GamepadCode.SwitchLeftBumper ):
				DrawTab( face, Pick( vendor, "LB", "L1", "L" ), new Rect( -18f, -15f, 36f, 30f ), new Margin( 9f, 2f, 2f, 2f ) );
				break;
			case nameof( GamepadCode.SwitchRightBumper ):
				DrawTab( face, Pick( vendor, "RB", "R1", "R" ), new Rect( -18f, -15f, 36f, 30f ), new Margin( 2f, 9f, 2f, 2f ) );
				break;
			case nameof( GamepadCode.LeftTrigger ):
				DrawTab( face, Pick( vendor, "LT", "L2", "ZL" ), new Rect( -18f, -18f, 36f, 36f ), new Margin( 16f, 9f, 2f, 2f ) );
				break;
			case nameof( GamepadCode.RightTrigger ):
				DrawTab( face, Pick( vendor, "RT", "R2", "ZR" ), new Rect( -18f, -18f, 36f, 36f ), new Margin( 9f, 16f, 2f, 2f ) );
				break;
			case nameof( GamepadCode.LeftJoystickButton ):
				DrawStickPress( face, "L" );
				break;
			case nameof( GamepadCode.RightJoystickButton ):
				DrawStickPress( face, "R" );
				break;
			case nameof( GamepadCode.DpadNorth ) or nameof( GamepadCode.DpadSouth ) or nameof( GamepadCode.DpadWest ) or nameof( GamepadCode.DpadEast ):
				DrawPad( face, GetDirection( name ) );
				break;
			default:
				face.DrawCircle( face.Center, size * 0.5f );
				face.SetPen( Color.Black, LineWidth * _scale );
				DrawMark( face, name, vendor );
				break;
		}

		return face;
	}

	private static string Pick( Vendor vendor, string xbox, string playStation, string nintendo ) => vendor switch
	{
		Vendor.PlayStation => playStation,
		Vendor.Nintendo => nintendo,
		_ => xbox,
	};

	private void DrawTab( Bitmap face, string name, Rect rect, Margin corners )
	{
		face.DrawRoundRect( At( face, rect ), corners * _scale );
		face.DrawText( TextFor( name, name.Length > 1 ? WordSize : LetterSize ), face.Rect, TextFlag.Center | TextFlag.DontClip );
	}

	private void DrawPad( Bitmap face, Vector2 direction )
	{
		Margin corners = new( 1.5f * _scale );
		face.DrawRoundRect( At( face, new Rect( -6.5f, -18f, 13f, 36f ) ), corners );
		face.DrawRoundRect( At( face, new Rect( -18f, -6.5f, 36f, 13f ) ), corners );
		DrawTriangle( face, direction * 11.5f, direction, 8.5f );
	}

	private void DrawStickPress( Bitmap face, string name )
	{
		face.DrawRoundRect( At( face, new Rect( -9f, 8f, 18f, 10f ) ), new Margin( 3f * _scale ) );
		face.DrawArc( At( face, new Rect( -18f, -12f, 36f, 27f ) ), 0f, 360f );

		face.SetPen( Color.Black, 1.5f * _scale );
		face.DrawArc( At( face, new Rect( -15.25f, -9.25f, 30.5f, 21.5f ) ), 0f, 360f );
		face.DrawText( TextFor( name, StickLetterSize ), At( face, new Rect( -18f, -5.5f, 36f, 18f ) ), TextFlag.Center | TextFlag.DontClip );

		Vector2[] arrow =
		[
			At( face, -2.5f, -18f ),
			At( face, 2.5f, -18f ),
			At( face, 2.5f, -13.5f ),
			At( face, 7f, -13.5f ),
			At( face, 0f, -6.5f ),
			At( face, -7f, -13.5f ),
			At( face, -2.5f, -13.5f ),
		];
		face.SetPen( Color.Black, 3f * _scale );
		face.DrawPolygon( arrow );
		face.SetFill( Color.White );
		face.DrawPolygon( arrow );
	}

	private void DrawMark( Bitmap face, string name, Vendor vendor )
	{
		switch ( name, vendor )
		{
			case (nameof( GamepadCode.A ), Vendor.PlayStation):
				DrawLine( face, -6f, -6f, 6f, 6f );
				DrawLine( face, -6f, 6f, 6f, -6f );
				break;
			case (nameof( GamepadCode.B ), Vendor.PlayStation):
				face.DrawCircle( face.Center, 7f * _scale );
				break;
			case (nameof( GamepadCode.X ), Vendor.PlayStation):
				face.DrawRect( At( face, new Rect( -6f, -6f, 12f, 12f ) ) );
				break;
			case (nameof( GamepadCode.Y ), Vendor.PlayStation):
				face.DrawPolygon( [At( face, 0f, -8f ), At( face, 7.5f, 5f ), At( face, -7.5f, 5f )] );
				break;
			case (nameof( GamepadCode.SwitchLeftMenu ), Vendor.PlayStation):
				DrawLine( face, 0f, -6f, 0f, 6f );
				DrawLine( face, -8f, -4f, -4f, 5f );
				DrawLine( face, 8f, -4f, 4f, 5f );
				break;
			case (nameof( GamepadCode.SwitchLeftMenu ), Vendor.Nintendo):
				DrawLine( face, -8f, 0f, 8f, 0f );
				break;
			case (nameof( GamepadCode.SwitchLeftMenu ), _):
				face.DrawLines( At( face, -5f, 3f ), At( face, -7.5f, 3f ), At( face, -7.5f, -7f ), At( face, 3f, -7f ), At( face, 3f, -5f ) );
				face.DrawRect( At( face, new Rect( -2f, -2f, 9.5f, 9f ) ) );
				break;
			case (nameof( GamepadCode.SwitchRightMenu ), Vendor.Nintendo):
				DrawLine( face, -8f, 0f, 8f, 0f );
				DrawLine( face, 0f, -8f, 0f, 8f );
				break;
			case (nameof( GamepadCode.SwitchRightMenu ), _):
				DrawLine( face, -8f, -6f, 8f, -6f );
				DrawLine( face, -8f, 0f, 8f, 0f );
				DrawLine( face, -8f, 6f, 8f, 6f );
				break;
			default:
				face.DrawText( TextFor( name, LetterSize ), face.Rect, TextFlag.Center | TextFlag.DontClip );
				break;
		}
	}

	private void DrawTriangle( Bitmap face, Vector2 center, Vector2 direction, float width )
	{
		Vector2 along = direction * width * 0.4f;
		Vector2 side = new Vector2( -direction.y, direction.x ) * width * 0.5f;
		face.SetFill( Color.Black );
		face.DrawPolygon( [At( face, center + along ), At( face, center - along + side ), At( face, center - along - side )] );
	}

	private void DrawLine( Bitmap face, float x0, float y0, float x1, float y1 ) => face.DrawLine( At( face, x0, y0 ), At( face, x1, y1 ) );

	private Vector2 At( Bitmap face, float x, float y ) => At( face, new Vector2( x, y ) );

	private Vector2 At( Bitmap face, Vector2 point ) => face.Center + point * _scale;

	private Rect At( Bitmap face, Rect rect ) => new( At( face, rect.Position ), rect.Size * _scale );

	private TextRendering.Scope TextFor( string name, float size ) => new( name, Color.Black, size * _scale, UiFont.Family, FontWeight );

	private static Texture ToTexture( Bitmap face )
	{
		Color[] pixels = face.GetPixels();
		foreach ( ref Color pixel in pixels.AsSpan() )
			pixel = Color.White.WithAlpha( pixel.a * MathF.Pow( pixel.r, Gamma ) );

		face.SetPixels( pixels );
		return face.ToTexture( false );
	}
}
