using Sandbox.Rendering;
using Sandbox.UI;

namespace Emulotl;

public sealed class ScreenImage : Panel
{
	[Parameter]
	public Texture Texture { get; set; }

	[Parameter]
	public bool IsSmooth { get; set; }

	public override void OnDraw( Painter painter )
	{
		if ( !Texture.IsValid() )
			return;

		Vector2 available = painter.Bounds.Size;
		Vector2 native = Texture.Size;
		Vector2 size = (native * MathF.Min( available.x / native.x, available.y / native.y )).SnapToGrid( 1f );
		Vector2 position = ((available - size) * 0.5f).SnapToGrid( 1f );
		using var scope = painter.Scope();
		painter.Fill = Fill.Image( Texture, filter: IsSmooth ? FilterMode.Bilinear : FilterMode.Point );
		painter.Stroke = Stroke.None;
		painter.Rect( new Rect( position, size ) );
	}
}
