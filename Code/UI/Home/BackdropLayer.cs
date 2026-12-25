using Sandbox.UI;
using Sandbox.Utility;

namespace Emulotl;

public sealed class BackdropLayer : Panel
{
	private const float FadeSeconds = 0.25f;
	private const float MaxStep = 1f / 30f;

	private float _progress;

	public Texture Texture { get; }
	public bool IsOpaque => _progress >= 1f;

	public BackdropLayer( Texture texture, bool isCover, bool fade )
	{
		Texture = texture;
		_progress = fade ? 0f : 1f;

		AddClass( texture is null ? "home-backdrop-layer" : "home-backdrop-layer art" );
		SetClass( "cover", isCover );
		Style.SetBackgroundImage( texture );
		Style.Opacity = _progress;
	}

	public void Advance()
	{
		if ( IsOpaque )
			return;

		_progress = MathF.Min( _progress + MathF.Min( RealTime.Delta, MaxStep ) / FadeSeconds, 1f );
		Style.Opacity = Easing.QuadraticOut( _progress );
	}
}
